using System.IO;
using System.Text.Json;

namespace DuoListen;

public sealed class DeviceSettings
{
    public bool Enabled { get; set; }
    public int Volume { get; set; } = 100;
    public int DelayMs { get; set; }
}

public sealed class AppSettings
{
    public string? SourceId { get; set; }
    public bool MuteSource { get; set; } = true;
    public bool MakeSourceDefault { get; set; } = true;
    public bool ShowHandsFree { get; set; }
    /// <summary>Set while DuoListen holds a device at volume 0, so a crash can be undone at next launch.</summary>
    public SilencedDevice? Silenced { get; set; }
    public Dictionary<string, DeviceSettings> Devices { get; set; } = [];

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DuoListen", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* corrupt file: start fresh */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

public sealed record SilencedDevice(string Id, float Volume, bool Mute);
