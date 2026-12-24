using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed class PlayitApiException : Exception
{
    public string Code { get; }

    public PlayitApiException(string code, string message) : base(message)
    {
        Code = code;
    }
}

internal sealed record PlayitTunnel(string Id, string Name, string LocalIp, int? LocalPort, string ProtocolType, string DisplayAddress, string? DisabledReason);

internal sealed record PlayitAgentData(string AgentId, IReadOnlyList<PlayitTunnel> Tunnels, bool HasPremium);

internal sealed class PlayitApiClient : IDisposable
{
    private const string BaseUrl = "https://api.playit.gg";
    private readonly HttpClient _http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MineDock/1.0 (Minecraft server manager)");
        return client;
    }

    public void Dispose() => _http.Dispose();

    public static string NewClaimCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();

    private async Task<JsonElement> PostAsync(string path, object? body, string? agentKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path);
        var json = body is null ? "{}" : JsonSerializer.Serialize(body);
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (!string.IsNullOrWhiteSpace(agentKey))
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Agent-Key " + agentKey.Trim());
        }

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode == 429)
        {
            throw new PlayitApiException("RateLimited", "playit.gg is receiving too many requests. Wait a minute and try again.");
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new PlayitApiException("EmptyResponse", $"playit.gg returned HTTP {(int)response.StatusCode} with an empty answer.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            throw new PlayitApiException("BadResponse", $"playit.gg returned an unexpected answer (HTTP {(int)response.StatusCode}).");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var statusProperty))
            {
                throw new PlayitApiException("BadResponse", "playit.gg returned an unexpected answer.");
            }

            var status = statusProperty.GetString() ?? string.Empty;
            root.TryGetProperty("data", out var data);
            if (status == "success")
            {
                return data.ValueKind == JsonValueKind.Undefined ? default : data.Clone();
            }
            if (status == "fail")
            {
                var code = data.ValueKind == JsonValueKind.String ? data.GetString() ?? "Failed" : "Failed";
                throw new PlayitApiException(code, "playit.gg refused the request: " + code + ".");
            }

            var message = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("message", out var messageProperty)
                ? messageProperty.GetString() ?? "error"
                : "error";
            var friendly = message switch
            {
                "InvalidAgentKey" => "The agent secret key is not valid. Link the account again or paste a new key.",
                _ => "playit.gg error: " + message + "."
            };
            throw new PlayitApiException(message, friendly);
        }
    }

    public async Task<string> StartClaimAsync(string code, CancellationToken cancellationToken)
    {
        var data = await PostAsync("/claim/setup", new { code, agent_type = "self-managed", version = "MineDock 1.0" }, null, cancellationToken).ConfigureAwait(false);
        return data.ValueKind == JsonValueKind.String ? data.GetString() ?? string.Empty : string.Empty;
    }

    public async Task<string?> TryExchangeClaimAsync(string code, CancellationToken cancellationToken)
    {
        try
        {
            var data = await PostAsync("/claim/exchange", new { code }, null, cancellationToken).ConfigureAwait(false);
            if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("secret_key", out var key))
            {
                return key.GetString();
            }
            return null;
        }
        catch (PlayitApiException exception) when (exception.Code is "NotAccepted" or "CodeNotFound")
        {
            return null;
        }
    }

    public async Task<PlayitAgentData> GetAgentDataAsync(string secret, CancellationToken cancellationToken)
    {
        var data = await PostAsync("/v1/agents/rundata", new { }, secret, cancellationToken).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Object)
        {
            throw new PlayitApiException("BadResponse", "playit.gg returned unexpected agent data.");
        }

        var agentId = data.TryGetProperty("agent_id", out var agentIdProperty) && agentIdProperty.ValueKind == JsonValueKind.String
            ? agentIdProperty.GetString() ?? string.Empty
            : string.Empty;
        var hasPremium = data.TryGetProperty("permissions", out var permissions)
            && permissions.ValueKind == JsonValueKind.Object
            && permissions.TryGetProperty("has_premium", out var premiumProperty)
            && premiumProperty.ValueKind == JsonValueKind.True;

        var tunnels = new List<PlayitTunnel>();
        if (data.TryGetProperty("tunnels", out var tunnelsProperty) && tunnelsProperty.ValueKind == JsonValueKind.Array)
        {
            foreach (var tunnel in tunnelsProperty.EnumerateArray())
            {
                if (tunnel.ValueKind != JsonValueKind.Object) continue;
                var id = ReadString(tunnel, "id");
                var name = ReadString(tunnel, "name");
                var protocol = ReadString(tunnel, "port_type");
                var address = ReadString(tunnel, "display_address");
                var disabled = tunnel.TryGetProperty("disabled_reason", out var disabledProperty) && disabledProperty.ValueKind == JsonValueKind.String
                    ? disabledProperty.GetString()
                    : null;
                var localIp = "127.0.0.1";
                int? localPort = null;
                if (tunnel.TryGetProperty("agent_config", out var config)
                    && config.ValueKind == JsonValueKind.Object
                    && config.TryGetProperty("fields", out var fields)
                    && fields.ValueKind == JsonValueKind.Array)
                {
                    foreach (var field in fields.EnumerateArray())
                    {
                        if (field.ValueKind != JsonValueKind.Object) continue;
                        var fieldName = ReadString(field, "name");
                        var fieldValue = ReadString(field, "value");
                        if (fieldName == "local_ip" && !string.IsNullOrEmpty(fieldValue)) localIp = fieldValue;
                        if (fieldName == "local_port" && int.TryParse(fieldValue, out var parsed)) localPort = parsed;
                    }
                }
                tunnels.Add(new PlayitTunnel(id, string.IsNullOrEmpty(name) ? "Tunnel" : name, localIp, localPort, protocol, address, disabled));
            }
        }

        return new PlayitAgentData(agentId, tunnels, hasPremium);
    }

    private static string ReadString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() ?? string.Empty
            : string.Empty;
    }

    public async Task<string> CreateTunnelAsync(string secret, string agentId, string name, int localPort, CancellationToken cancellationToken)
    {
        var body = new
        {
            name,
            protocol = new { type = "raw-ports", details = new { port_type = "tcp", port_count = 1, software_description = name } },
            origin = new
            {
                type = "agent",
                data = new
                {
                    agent_id = agentId,
                    config = new
                    {
                        fields = new[]
                        {
                            new { name = "local_ip", value = "127.0.0.1" },
                            new { name = "local_port", value = localPort.ToString() }
                        }
                    }
                }
            },
            endpoint = new { type = "region", details = new { region = "global", port = (int?)null } },
            enabled = true
        };
        var data = await PostAsync("/v1/tunnels/create", body, secret, cancellationToken).ConfigureAwait(false);
        if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("id", out var idProperty) && idProperty.ValueKind == JsonValueKind.String)
        {
            return idProperty.GetString() ?? string.Empty;
        }
        throw new PlayitApiException("BadResponse", "playit.gg did not return the new tunnel id.");
    }

    public async Task<IReadOnlyDictionary<string, string>> GetTunnelAddressesAsync(string secret, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, string>();
        var data = await PostAsync("/v1/tunnels/list", new { }, secret, cancellationToken).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("tunnels", out var tunnels)
            || tunnels.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var tunnel in tunnels.EnumerateArray())
        {
            if (tunnel.ValueKind != JsonValueKind.Object) continue;
            var id = ReadString(tunnel, "id");
            var address = ChooseAddress(tunnel);
            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(address))
            {
                result[id] = address;
            }
        }
        return result;
    }

    private static string ChooseAddress(JsonElement tunnel)
    {
        if (!tunnel.TryGetProperty("connect_addresses", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var fallback = string.Empty;
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) continue;
            var type = ReadString(entry, "type");
            if (!entry.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object) continue;
            var address = ReadString(value, "address");
            if (string.IsNullOrWhiteSpace(address)) continue;
            if (type == "domain") return address;
            if (type is "auto" or "addr4" or "addr6" && fallback.Length == 0) fallback = address;
        }
        return fallback;
    }

    public async Task DeleteTunnelAsync(string secret, string tunnelId, CancellationToken cancellationToken)
    {
        try
        {
            await PostAsync("/tunnels/delete", new { tunnel_id = tunnelId }, secret, cancellationToken).ConfigureAwait(false);
        }
        catch (PlayitApiException exception) when (exception.Code == "TunnelNotFound")
        {
        }
    }
}

internal sealed class PlayitAgentManager : IDisposable
{
    private static readonly HttpClient Http = CreateHttpClient();
    private readonly string _baseDirectory;
    private readonly object _sync = new();
    private Process? _process;

    public event Action? StateChanged;

    public string BinaryPath { get; }
    public string SecretPath { get; }
    public string CertDirectory { get; }
    public string LogPath { get; }

    public PlayitAgentManager()
    {
        _baseDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MineDock", "playit");
        SecretPath = Path.Combine(_baseDirectory, "agent-secret.txt");
        CertDirectory = Path.Combine(_baseDirectory, "certs");
        LogPath = Path.Combine(_baseDirectory, "playitd.log");
        BinaryPath = Path.Combine(_baseDirectory, Environment.Is64BitOperatingSystem ? "playitd.exe" : "playitd-x86.exe");
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MineDock/1.0 (Minecraft server manager)");
        return client;
    }

    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                try
                {
                    return _process is not null && !_process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }
        }
    }

    public bool IsBinaryInstalled
    {
        get
        {
            try
            {
                return File.Exists(BinaryPath) && new FileInfo(BinaryPath).Length > 500_000;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }

    public string? LoadSecret()
    {
        try
        {
            if (!File.Exists(SecretPath)) return null;
            var secret = File.ReadAllText(SecretPath).Trim();
            return secret.Length >= 32 ? secret : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void SaveSecret(string secret)
    {
        Directory.CreateDirectory(_baseDirectory);
        File.WriteAllText(SecretPath, secret.Trim());
    }

    public void ClearSecret()
    {
        try
        {
            if (File.Exists(SecretPath)) File.Delete(SecretPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public async Task EnsureBinaryAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (IsBinaryInstalled) return;
        Directory.CreateDirectory(_baseDirectory);
        progress?.Report("Checking the latest playit agent version…");
        var (downloadUrl, digest, tag) = await GetLatestBinaryAsync(cancellationToken).ConfigureAwait(false);
        progress?.Report($"Downloading playit agent {tag}…");
        var temporaryPath = BinaryPath + ".download";
        try
        {
            using var response = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var totalLength = response.Content.Headers.ContentLength ?? -1;
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var output = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long copied = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    copied += read;
                    if (totalLength > 0)
                    {
                        progress?.Report($"Downloading playit agent {tag}… {(int)(copied * 100 / totalLength)}%");
                    }
                }
            }

            var fileInfo = new FileInfo(temporaryPath);
            if (fileInfo.Length < 500_000)
            {
                throw new InvalidDataException("The downloaded playit agent file is too small.");
            }
            if (!string.IsNullOrEmpty(digest))
            {
                progress?.Report("Verifying the playit agent download…");
                await using var stream = File.OpenRead(temporaryPath);
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false)).ToLowerInvariant();
                if (!string.Equals(hash, digest, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("The playit agent download failed its security check.");
                }
            }
            if (File.Exists(BinaryPath)) File.Delete(BinaryPath);
            File.Move(temporaryPath, BinaryPath);
            progress?.Report("Playit agent installed.");
        }
        catch
        {
            try
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
            catch (IOException)
            {
            }
            throw;
        }
    }

    private static async Task<(string Url, string? Digest, string Tag)> GetLatestBinaryAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/playit-cloud/playit-agent/releases/latest");
        request.Headers.UserAgent.ParseAdd("MineDock/1.0 (Minecraft server manager)");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        var tag = root.TryGetProperty("tag_name", out var tagProperty) ? tagProperty.GetString() ?? "latest" : "latest";
        var arch = Environment.Is64BitOperatingSystem ? "x86_64" : "x86";
        var preferred = $"playitd-windows-{arch}-signed.exe";
        var fallback = $"playitd-windows-{arch}.exe";
        string? url = null;
        string? digest = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object) continue;
                var name = asset.TryGetProperty("name", out var nameProperty) ? nameProperty.GetString() : null;
                if (name != preferred && name != fallback) continue;
                var candidateUrl = asset.TryGetProperty("browser_download_url", out var urlProperty) ? urlProperty.GetString() : null;
                if (string.IsNullOrEmpty(candidateUrl)) continue;
                url = candidateUrl;
                digest = null;
                if (asset.TryGetProperty("digest", out var digestProperty) && digestProperty.ValueKind == JsonValueKind.String)
                {
                    var raw = digestProperty.GetString() ?? string.Empty;
                    if (raw.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) digest = raw[7..];
                }
                if (name == preferred) break;
            }
        }
        if (string.IsNullOrEmpty(url))
        {
            throw new InvalidOperationException("The official playit agent binary was not found in the latest release.");
        }
        return (url, digest, tag);
    }

    public void Start(string secret)
    {
        secret = secret.Trim();
        lock (_sync)
        {
            if (IsRunning) return;
            if (!IsBinaryInstalled) throw new InvalidOperationException("The playit agent is not installed yet.");
            if (secret.Length < 32) throw new InvalidOperationException("The playit agent key is not valid.");
            Directory.CreateDirectory(_baseDirectory);
            Directory.CreateDirectory(CertDirectory);
            try
            {
                if (File.Exists(LogPath)) File.Delete(LogPath);
            }
            catch (IOException)
            {
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = BinaryPath,
                WorkingDirectory = _baseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("--secret");
            startInfo.ArgumentList.Add(secret);
            startInfo.ArgumentList.Add("--cert-dir");
            startInfo.ArgumentList.Add(CertDirectory);
            startInfo.ArgumentList.Add("--log-path");
            startInfo.ArgumentList.Add(LogPath);

            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.Exited += (_, _) => StateChanged?.Invoke();
            try
            {
                if (!process.Start()) throw new InvalidOperationException("The playit agent did not start.");
            }
            catch
            {
                process.Dispose();
                throw;
            }
            _process = process;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        Process? process;
        lock (_sync)
        {
            process = _process;
            _process = null;
        }
        if (process is null) return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(3000);
            }
        }
        catch (Exception)
        {
        }
        process.Dispose();
        StateChanged?.Invoke();
    }

    public string? ReadLastLogError()
    {
        try
        {
            if (!File.Exists(LogPath)) return null;
            using var stream = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var length = (int)Math.Min(stream.Length, 8192);
            if (length <= 0) return null;
            stream.Seek(-length, SeekOrigin.End);
            var buffer = new byte[length];
            var read = 0;
            while (read < length)
            {
                var chunk = stream.Read(buffer, read, length - read);
                if (chunk <= 0) break;
                read += chunk;
            }
            var text = Encoding.UTF8.GetString(buffer, 0, read);
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            for (var i = lines.Length - 1; i >= 0; i--)
            {
                var line = lines[i].Trim();
                var index = line.IndexOf(" ERROR ", StringComparison.Ordinal);
                if (index < 0) continue;
                var message = line[(index + 7)..].Trim();
                return message.Length > 170 ? message[..170] + "…" : message;
            }
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
