using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

internal sealed record McJarSoftware(string DisplayName, string Type, string Variant);

internal sealed class McJarFilesApiClient
{
    private static readonly HttpClient HttpClient = CreateHttpClient();
    private static readonly ConcurrentDictionary<string, (DateTimeOffset ExpiresAt, IReadOnlyList<string> Versions)> VersionCache = new();

    public static IReadOnlyList<McJarSoftware> SupportedSoftware { get; } =
    [
        new("Vanilla", "vanilla", "release"),
        new("Vanilla Snapshot", "vanilla", "snapshot"),
        new("Paper", "servers", "paper"),
        new("Purpur", "servers", "purpur"),
        new("Leaf", "servers", "leafmc"),
        new("Folia", "servers", "folia"),
        new("Fabric", "modded", "fabric"),
        new("Velocity Proxy", "proxies", "velocity")
    ];

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MineDock/1.0 (Minecraft server manager)");
        return client;
    }

    public async Task<IReadOnlyList<string>> GetVersionsAsync(McJarSoftware software, CancellationToken cancellationToken)
    {
        var cacheKey = $"{software.Type}/{software.Variant}";
        if (VersionCache.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow)
        {
            return cached.Versions;
        }

        var requestUrl = $"https://mcjarfiles.com/api/get-versions/{Uri.EscapeDataString(software.Type)}/{Uri.EscapeDataString(software.Variant)}";
        using var response = await HttpClient.GetAsync(requestUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessfulResponseAsync(response, cancellationToken).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

        JsonElement versionsElement;
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            versionsElement = document.RootElement;
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("versions", out var property))
        {
            versionsElement = property;
        }
        else
        {
            throw new InvalidDataException("MCJarFiles returned an unexpected version-list response.");
        }

        if (versionsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("MCJarFiles version list was not a JSON array.");
        }

        var versions = versionsElement.EnumerateArray()
            .Where(element => element.ValueKind == JsonValueKind.String)
            .Select(element => element.GetString()!)
            .Where(version => !string.IsNullOrWhiteSpace(version))
            .ToArray();
        if (versions.Length == 0)
        {
            throw new InvalidDataException("MCJarFiles did not return any available versions.");
        }

        VersionCache[cacheKey] = (DateTimeOffset.UtcNow.AddMinutes(15), versions);
        return versions;
    }

    public async Task DownloadJarAsync(
        McJarSoftware software,
        string version,
        string destinationPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var requestUrl = $"https://mcjarfiles.com/api/get-jar/{Uri.EscapeDataString(software.Type)}/{Uri.EscapeDataString(software.Variant)}/{Uri.EscapeDataString(version)}";
        using var response = await HttpClient.GetAsync(requestUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessfulResponseAsync(response, cancellationToken).ConfigureAwait(false);

        var destinationDirectory = Path.GetDirectoryName(destinationPath)
            ?? throw new InvalidOperationException("The JAR destination must include a parent directory.");
        Directory.CreateDirectory(destinationDirectory);
        var temporaryPath = destinationPath + ".download";

        try
        {
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (var destination = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long bytesCopied = 0;
                int bytesRead;
                while ((bytesRead = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                    bytesCopied += bytesRead;
                    if (response.Content.Headers.ContentLength is long totalLength && totalLength > 0)
                    {
                        progress?.Report(Math.Clamp((double)bytesCopied / totalLength, 0, 1));
                    }
                }
            }

            var fileInfo = new FileInfo(temporaryPath);
            if (fileInfo.Length < 4)
            {
                throw new InvalidDataException("MCJarFiles returned an empty or incomplete JAR file.");
            }

            var signature = new byte[4];
            await using (var validationStream = File.OpenRead(temporaryPath))
            {
                var bytesRead = await validationStream.ReadAsync(signature, cancellationToken).ConfigureAwait(false);
                if (bytesRead != signature.Length || signature[0] != (byte)'P' || signature[1] != (byte)'K')
                {
                    throw new InvalidDataException("The downloaded file is not a valid JAR/ZIP archive.");
                }
            }

            File.Move(temporaryPath, destinationPath, overwrite: false);
            progress?.Report(1);
        }
        catch
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            throw;
        }
    }

    private static async Task EnsureSuccessfulResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var summary = string.IsNullOrWhiteSpace(responseBody)
            ? response.ReasonPhrase
            : responseBody.Length > 400 ? responseBody[..400] : responseBody;
        throw new HttpRequestException(
            $"MCJarFiles API returned HTTP {(int)response.StatusCode} ({response.StatusCode}): {summary}",
            null,
            response.StatusCode);
    }
}
