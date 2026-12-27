using System.Text.Json;

namespace MonitorMux;

public class MonitorProfile
{
    // Spec-default MCCS input-source codes; overridden per-monitor once learned via "Read Current".
    public int Hdmi1Code { get; set; } = 0x11;
    public int Hdmi2Code { get; set; } = 0x12;

    // USB-C (DP Alt Mode) monitors typically report this input under the standard
    // DisplayPort-1 VCP code, but this varies by manufacturer just like HDMI 1/2.
    public int UsbcCode { get; set; } = 0x0F;
}

public class AppConfig
{
    public Dictionary<string, MonitorProfile> Profiles { get; set; } = new();

    /// <summary>Key of the monitor last picked in the window; tray commands act on it.</summary>
    public string? SelectedMonitor { get; set; }

    private static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonitorMux", "config.json");

    // Carried over from this app's previous name; lets anyone upgrading keep the input
    // codes they already learned for their monitors instead of re-learning them.
    private static string LegacyConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BenqInputSwitcher", "config.json");

    public static AppConfig Load() => Load(File.Exists(ConfigPath) ? ConfigPath : LegacyConfigPath);

    public static AppConfig Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json);
                if (cfg != null)
                    return cfg;
            }
        }
        catch (Exception)
        {
            // Config file missing/corrupt: fall back to defaults rather than fail startup.
        }

        return new AppConfig();
    }

    public bool Save() => Save(ConfigPath);

    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Codes for one monitor. A monitor with no profile of its own (first run after upgrading,
    /// or moved to another port) starts from the last codes saved for the same model.
    /// </summary>
    public MonitorProfile GetProfile(string key, string model)
    {
        if (Profiles.TryGetValue(key, out var profile) || Profiles.TryGetValue(model, out profile))
            return profile;

        return new MonitorProfile();
    }

    public void SetProfile(string key, string model, MonitorProfile profile)
    {
        Profiles[key] = profile;
        Profiles[model] = new MonitorProfile
        {
            Hdmi1Code = profile.Hdmi1Code,
            Hdmi2Code = profile.Hdmi2Code,
            UsbcCode = profile.UsbcCode,
        };
    }
}
