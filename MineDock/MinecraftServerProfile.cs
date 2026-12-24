using System.Text.Json;

internal sealed class MinecraftServerProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "My Minecraft Server";
    public string DirectoryPath { get; set; } = string.Empty;
    public string JarFileName { get; set; } = string.Empty;
    public string SoftwareName { get; set; } = string.Empty;
    public string SoftwareVersion { get; set; } = string.Empty;
    public int Port { get; set; } = 25565;
    public int MemoryMb { get; set; } = 4096;
    public string JavaPath { get; set; } = string.Empty;
    // CPU limit in percent of one vCPU. 0 means no limit.
    public int CpuLimitPercent { get; set; }
    public bool EulaAccepted { get; set; }

    public string JarPath => Path.Combine(DirectoryPath, JarFileName);
}

internal sealed class MinecraftServerProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string ServersDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MineDock",
        "Servers");

    private string ProfilesFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MineDock",
        "servers.json");

    public List<MinecraftServerProfile> Load()
    {
        if (!File.Exists(ProfilesFilePath))
        {
            return new List<MinecraftServerProfile>();
        }

        var json = File.ReadAllText(ProfilesFilePath);
        return JsonSerializer.Deserialize<List<MinecraftServerProfile>>(json, JsonOptions)
            ?? throw new InvalidDataException($"The server profile file '{ProfilesFilePath}' is empty or invalid.");
    }

    public void Save(IReadOnlyCollection<MinecraftServerProfile> profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilesFilePath)!);
        var json = JsonSerializer.Serialize(profiles, JsonOptions);
        var temporaryFilePath = ProfilesFilePath + ".tmp";
        File.WriteAllText(temporaryFilePath, json);
        File.Move(temporaryFilePath, ProfilesFilePath, true);
    }
}
