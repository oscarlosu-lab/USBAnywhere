using System.Text;
using System.Text.Json;
using USBAnywhere.Models;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Linux.Services;

/// <summary>
/// Atomic JSON configuration and favorites persistence under XDG_CONFIG_HOME (~/.config/usbanywhere/config.json).
/// </summary>
public sealed class LinuxConfigService : IConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly string _configPath;

    public LinuxConfigService(string? configPath = null)
    {
        _configPath = string.IsNullOrWhiteSpace(configPath) ? GetDefaultConfigPath() : configPath;
    }

    public string ConfigPath => _configPath;

    public static string GetDefaultConfigPath()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var baseDir = !string.IsNullOrWhiteSpace(xdg)
            ? xdg
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(baseDir, "usbanywhere", "config.json");
    }

    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                return CreateDefaultConfig();
            }

            var json = File.ReadAllText(_configPath, Encoding.UTF8);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? CreateDefaultConfig();
            cfg.Favorites ??= new List<FavoriteDevice>();
            cfg.PairedServers ??= new List<PairedServerEntry>();
            return cfg;
        }
        catch
        {
            return CreateDefaultConfig();
        }
    }

    public void Save(AppConfig config)
    {
        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = _configPath + ".tmp";
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(tmpPath, json, Utf8NoBom);
        File.Move(tmpPath, _configPath, overwrite: true);
    }

    public void SetLanguage(string language)
    {
        var cfg = Load();
        cfg.Language = string.IsNullOrWhiteSpace(language) ? "en" : language.Trim();
        Save(cfg);
    }

    private static AppConfig CreateDefaultConfig()
    {
        return new AppConfig
        {
            Language = USBAnywhere.Services.LocalizationService.DetectSystemLanguage(),
            Theme = "dark",
            MinimizeToTray = true,
            AutoScanOnStart = true
        };
    }

    /// <summary>
    /// Resolves a saved favorite against live remote devices with twin-device disambiguation
    /// (Serial -> Revision -> Description -> single VID:PID) and port-swap detection.
    /// </summary>
    public static (UsbDevice? Match, bool BusIdRemapped) ResolveFavoriteTarget(
        FavoriteDevice fav,
        IReadOnlyList<UsbDevice> remoteDevices)
    {
        if (remoteDevices.Count == 0)
        {
            return (null, false);
        }

        var exactBus = remoteDevices.FirstOrDefault(d =>
            string.Equals(d.BusId, fav.BusId, StringComparison.OrdinalIgnoreCase));

        if (!fav.MatchByHardwareId || string.IsNullOrWhiteSpace(fav.HardwareId))
        {
            return (exactBus, false);
        }

        var targetVidPid = InputValidator.NormalizeVidPid(fav.HardwareId);
        var vidPidMatches = remoteDevices.Where(d =>
            !string.IsNullOrWhiteSpace(d.HardwareId) &&
            string.Equals(InputValidator.NormalizeVidPid(d.HardwareId), targetVidPid, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (vidPidMatches.Count == 0)
        {
            return (exactBus, false);
        }

        if (exactBus != null &&
            string.Equals(InputValidator.NormalizeVidPid(exactBus.HardwareId), targetVidPid, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(fav.DeviceSerial) ||
             string.Equals(exactBus.Serial, fav.DeviceSerial, StringComparison.OrdinalIgnoreCase)))
        {
            return (exactBus, false);
        }

        UsbDevice? selected = null;

        if (!string.IsNullOrWhiteSpace(fav.DeviceSerial))
        {
            selected = vidPidMatches.FirstOrDefault(d =>
                string.Equals(d.Serial, fav.DeviceSerial, StringComparison.OrdinalIgnoreCase));
        }

        if (selected == null && !string.IsNullOrWhiteSpace(fav.Revision))
        {
            selected = vidPidMatches.FirstOrDefault(d =>
                string.Equals(d.Revision, fav.Revision, StringComparison.OrdinalIgnoreCase));
        }

        if (selected == null && !string.IsNullOrWhiteSpace(fav.Description))
        {
            selected = vidPidMatches.FirstOrDefault(d =>
                string.Equals(d.Description, fav.Description, StringComparison.OrdinalIgnoreCase));
        }

        if (selected == null && vidPidMatches.Count == 1)
        {
            selected = vidPidMatches[0];
        }

        if (selected == null)
        {
            return (null, false);
        }

        bool remapped = !string.Equals(selected.BusId, fav.BusId, StringComparison.OrdinalIgnoreCase);
        return (selected, remapped);
    }
}
