using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

internal static class MachineLimits
{
    public const int MemoryCapPercent = 65;
    private static readonly Lazy<int> TotalMemoryMb = new(ReadTotalPhysicalMemoryMb);

    public static int TotalPhysicalMemoryMb => TotalMemoryMb.Value;

    // A server may use at most 65% of the PC's RAM. The value is rounded down and never below 512 MB.
    public static int MaxServerMemoryMb => Math.Max(512, (int)(TotalPhysicalMemoryMb * (MemoryCapPercent / 100.0)));

    // 100% CPU means one full core (1 vCPU).
    public static int VirtualCores => Math.Max(1, Environment.ProcessorCount);
    public static int MaxCpuLimitPercent => VirtualCores * 100;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private static int ReadTotalPhysicalMemoryMb()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
            {
                return (int)Math.Min(int.MaxValue, status.TotalPhys / 1048576UL);
            }
        }
        catch (Exception)
        {
        }

        return 8192;
    }
}

// Limits a process to a hard CPU share with a Windows Job Object.
internal sealed class ProcessCpuLimiter : IDisposable
{
    private const uint JobObjectCpuRateControlInformation = 15;
    private const uint CpuRateControlEnable = 0x1;
    private const uint CpuRateControlHardCap = 0x4;
    private IntPtr _handle;

    private ProcessCpuLimiter(IntPtr handle)
    {
        _handle = handle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CpuRateControlInfo
    {
        public uint ControlFlags;
        public uint CpuRate;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr jobAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, uint infoClass, IntPtr info, uint infoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    // limitPercent is measured in vCPU: 100% = one full core, 200% = two cores.
    public static ProcessCpuLimiter? TryApply(Process process, int limitPercent)
    {
        if (!OperatingSystem.IsWindows() || limitPercent <= 0) return null;
        var maxPercent = MachineLimits.MaxCpuLimitPercent;
        var clamped = Math.Clamp(limitPercent, 1, maxPercent);
        // CpuRate is a share of all cores together, in 1/10000 units.
        var rate = (uint)Math.Clamp((int)Math.Round(clamped * 10000.0 / maxPercent), 1, 10000);
        var job = IntPtr.Zero;
        var infoPointer = IntPtr.Zero;
        try
        {
            job = CreateJobObjectW(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return null;
            var info = new CpuRateControlInfo { ControlFlags = CpuRateControlEnable | CpuRateControlHardCap, CpuRate = rate };
            var length = (uint)Marshal.SizeOf<CpuRateControlInfo>();
            infoPointer = Marshal.AllocHGlobal((int)length);
            Marshal.StructureToPtr(info, infoPointer, false);
            if (!SetInformationJobObject(job, JobObjectCpuRateControlInformation, infoPointer, length))
            {
                CloseHandle(job);
                return null;
            }
            if (!AssignProcessToJobObject(job, process.Handle))
            {
                CloseHandle(job);
                return null;
            }
            return new ProcessCpuLimiter(job);
        }
        catch (Exception)
        {
            if (job != IntPtr.Zero) CloseHandle(job);
            return null;
        }
        finally
        {
            if (infoPointer != IntPtr.Zero) Marshal.FreeHGlobal(infoPointer);
        }
    }

    public void Dispose()
    {
        var handle = Interlocked.Exchange(ref _handle, IntPtr.Zero);
        if (handle != IntPtr.Zero) CloseHandle(handle);
    }
}

internal sealed record JavaRuntime(string DisplayName, string Path);

internal static class JavaLocator
{
    // Looks for common Java installs and tests each one, newest looking first is not needed; PATH and JAVA_HOME win.
    public static IReadOnlyList<JavaRuntime> FindAll()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                var full = Path.GetFullPath(path.Trim().Trim('"'));
                if (File.Exists(full) && seen.Add(full)) candidates.Add(full);
            }
            catch (Exception)
            {
            }
        }

        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome)) Add(Path.Combine(javaHome, "bin", "java.exe"));

        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var entry in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            Add(Path.Combine(entry, "java.exe"));
        }

        foreach (var root in GetSearchRoots())
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    Add(Path.Combine(directory, "bin", "java.exe"));
                }
            }
            catch (Exception)
            {
            }
        }

        var runtimes = new List<JavaRuntime>();
        foreach (var candidate in candidates)
        {
            var version = ReadVersion(candidate);
            if (version is null) continue;
            var folder = Path.GetDirectoryName(Path.GetDirectoryName(candidate)) ?? candidate;
            runtimes.Add(new JavaRuntime($"{version}  ·  {folder}", candidate));
        }

        return runtimes
            .OrderByDescending(runtime => runtime.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<string> GetSearchRoots()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        var vendors = new[] { "Java", "Eclipse Adoptium", "Eclipse Foundation", "AdoptOpenJDK", "Microsoft", "Zulu", "BellSoft", "Amazon Corretto", "Semeru", "GraalVM" };
        foreach (var vendor in vendors)
        {
            yield return Path.Combine(programFiles, vendor);
            yield return Path.Combine(programFilesX86, vendor);
            yield return Path.Combine(localPrograms, vendor);
        }
    }

    private static string? ReadVersion(string javaPath)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = javaPath,
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(startInfo);
            if (process is null) return null;
            var error = process.StandardError.ReadToEnd();
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(4000))
            {
                try { process.Kill(true); } catch { }
                return null;
            }
            var text = string.IsNullOrWhiteSpace(error) ? output : error;
            var match = Regex.Match(text, "version \"([^\"]+)\"");
            if (match.Success) return $"Java {match.Groups[1].Value}";
            var firstLine = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            return string.IsNullOrWhiteSpace(firstLine) ? null : firstLine;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

internal sealed class MinecraftServerController : IDisposable
{
    private Process? _process;
    private ProcessCpuLimiter? _cpuLimiter;
    private DateTime _startedAt;
    private TimeSpan _lastCpuTime;
    private DateTime _lastCpuSample;
    private double _lastCpuPercent;

    public event Action<string>? OutputReceived;
    public event Action? StateChanged;

    public bool IsRunning
    {
        get
        {
            if (_process is null)
            {
                return false;
            }

            try
            {
                return !_process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    public int? ProcessId => IsRunning ? _process!.Id : null;
    public TimeSpan Uptime => IsRunning ? DateTime.UtcNow - _startedAt : TimeSpan.Zero;
    public long MemoryBytes
    {
        get
        {
            try
            {
                if (!IsRunning) return 0;
                _process!.Refresh();
                return _process.WorkingSet64;
            }
            catch (InvalidOperationException)
            {
                return 0;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return 0;
            }
        }
    }

    // CPU usage of the Java process itself. 100% means one full core (1 vCPU).
    public double CpuPercent
    {
        get
        {
            try
            {
                if (!IsRunning)
                {
                    _lastCpuPercent = 0;
                    return 0;
                }
                var now = DateTime.UtcNow;
                var elapsed = now - _lastCpuSample;
                if (elapsed.TotalMilliseconds < 250) return _lastCpuPercent;

                _process!.Refresh();
                var cpuTime = _process.TotalProcessorTime;
                var percent = (cpuTime - _lastCpuTime).TotalMilliseconds / elapsed.TotalMilliseconds * 100;
                _lastCpuTime = cpuTime;
                _lastCpuSample = now;
                _lastCpuPercent = Math.Clamp(percent, 0, MachineLimits.MaxCpuLimitPercent);
                return _lastCpuPercent;
            }
            catch (InvalidOperationException)
            {
                return _lastCpuPercent;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return _lastCpuPercent;
            }
        }
    }

    public void Start(MinecraftServerProfile profile, string javaExecutable)
    {
        if (IsRunning)
        {
            throw new InvalidOperationException("A Minecraft server is already running.");
        }

        if (!File.Exists(profile.JarPath))
        {
            throw new FileNotFoundException("The selected server JAR was not found.", profile.JarPath);
        }

        if (!profile.EulaAccepted)
        {
            throw new InvalidOperationException("Accept the Minecraft EULA in server settings before starting the server.");
        }

        if (profile.MemoryMb < 512)
        {
            throw new InvalidOperationException("Server memory must be at least 512 MB.");
        }

        var memoryMb = Math.Min(profile.MemoryMb, MachineLimits.MaxServerMemoryMb);

        Directory.CreateDirectory(profile.DirectoryPath);
        File.WriteAllText(Path.Combine(profile.DirectoryPath, "eula.txt"), "# Accepted in MineDock\neula=true\n");
        UpdateServerPort(profile);

        var startInfo = new ProcessStartInfo
        {
            FileName = javaExecutable,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = profile.DirectoryPath,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add($"-Xms{memoryMb}M");
        startInfo.ArgumentList.Add($"-Xmx{memoryMb}M");
        foreach (var flag in OptimizedJvmFlags)
        {
            startInfo.ArgumentList.Add(flag);
        }
        startInfo.ArgumentList.Add("-jar");
        startInfo.ArgumentList.Add(profile.JarPath);
        startInfo.ArgumentList.Add("nogui");

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        ProcessCpuLimiter? limiter = null;
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) OutputReceived?.Invoke(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) OutputReceived?.Invoke(e.Data); };
        process.Exited += (_, _) =>
        {
            limiter?.Dispose();
            StateChanged?.Invoke();
        };

        var processStarted = false;
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("Java did not start the Minecraft server process.");
            }

            processStarted = true;
            _process = process;
            _startedAt = DateTime.UtcNow;
            _lastCpuSample = _startedAt;
            _lastCpuTime = TimeSpan.Zero;
            _lastCpuPercent = 0;
            _cpuLimiter = null;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            OutputReceived?.Invoke($"Starting {profile.Name} with Java: {javaExecutable}");
            OutputReceived?.Invoke($"Memory: {memoryMb} MB · optimized GC flags enabled");
            if (memoryMb < profile.MemoryMb)
            {
                OutputReceived?.Invoke($"Memory limit reduced to {memoryMb} MB: servers can use at most {MachineLimits.MemoryCapPercent}% of this PC's RAM.");
            }
            if (profile.CpuLimitPercent > 0)
            {
                var cpuLimit = Math.Clamp(profile.CpuLimitPercent, 1, MachineLimits.MaxCpuLimitPercent);
                limiter = ProcessCpuLimiter.TryApply(process, cpuLimit);
                _cpuLimiter = limiter;
                if (limiter is not null)
                {
                    OutputReceived?.Invoke($"CPU limit: {cpuLimit}% ({cpuLimit / 100.0:0.##} vCPU max) · 100% = 1 vCPU");
                }
                else
                {
                    OutputReceived?.Invoke($"CPU limit of {cpuLimit}% could not be applied on this system.");
                }
            }
            else
            {
                OutputReceived?.Invoke("CPU limit: none · 100% = 1 vCPU");
            }
            StateChanged?.Invoke();
        }
        catch
        {
            if (processStarted && !process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit();
            }

            process.Dispose();
            throw;
        }
    }

    // Tuned G1 flags for Minecraft servers (Aikar's flags). They reduce lag spikes and keep GC pauses short.
    private static readonly string[] OptimizedJvmFlags =
    {
        "-XX:+UseG1GC",
        "-XX:+ParallelRefProcEnabled",
        "-XX:MaxGCPauseMillis=200",
        "-XX:+UnlockExperimentalVMOptions",
        "-XX:+DisableExplicitGC",
        "-XX:+AlwaysPreTouch",
        "-XX:G1NewSizePercent=30",
        "-XX:G1MaxNewSizePercent=40",
        "-XX:G1HeapRegionSize=8M",
        "-XX:G1ReservePercent=20",
        "-XX:G1HeapWastePercent=5",
        "-XX:G1MixedGCCountTarget=4",
        "-XX:InitiatingHeapOccupancyPercent=15",
        "-XX:G1MixedGCLiveThresholdPercent=90",
        "-XX:G1RSetUpdatingPauseTimePercent=5",
        "-XX:SurvivorRatio=32",
        "-XX:+PerfDisableSharedMem",
        "-XX:MaxTenuringThreshold=1",
        "-Dusing.aikars.flags=https://mcflags.emc.gs",
        "-Daikars.new.flags=true"
    };

    private static void UpdateServerPort(MinecraftServerProfile profile)
    {
        var propertiesPath = Path.Combine(profile.DirectoryPath, "server.properties");
        var lines = File.Exists(propertiesPath)
            ? File.ReadAllLines(propertiesPath).ToList()
            : new List<string>();
        var portLineIndex = lines.FindIndex(line => line.StartsWith("server-port=", StringComparison.Ordinal));
        var portLine = $"server-port={profile.Port}";
        if (portLineIndex >= 0)
        {
            lines[portLineIndex] = portLine;
        }
        else
        {
            lines.Add(portLine);
        }

        File.WriteAllLines(propertiesPath, lines);
    }

    public void SendCommand(string command)
    {
        if (!IsRunning)
        {
            throw new InvalidOperationException("The server is not running.");
        }

        _process!.StandardInput.WriteLine(command);
        _process.StandardInput.Flush();
    }

    public async Task StopAsync()
    {
        var process = _process;
        if (process is null || process.HasExited)
        {
            StateChanged?.Invoke();
            return;
        }

        try
        {
            process.StandardInput.WriteLine("stop");
            process.StandardInput.Flush();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                await process.WaitForExitAsync();
                OutputReceived?.Invoke("Server did not stop in time and was terminated.");
            }
        }
        catch (IOException)
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                await process.WaitForExitAsync();
            }

            throw;
        }
        finally
        {
            var limiter = Interlocked.Exchange(ref _cpuLimiter, null);
            limiter?.Dispose();
            StateChanged?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_process is { HasExited: false })
        {
            _process.Kill(true);
        }

        var limiter = Interlocked.Exchange(ref _cpuLimiter, null);
        limiter?.Dispose();
        _process?.Dispose();
    }
}
