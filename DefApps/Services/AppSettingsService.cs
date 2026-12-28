using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace DefApps.Services;

public sealed class AppSettings
{
    public bool GuardEnabled { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool RunAtStartup { get; set; } = false;
}

public sealed class AppSettingsService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "DefApps";

    private static readonly string DefaultConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DefApps");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _settingsPath;

    public AppSettingsService(string? configDir = null)
    {
        string dir = configDir ?? DefaultConfigDir;
        _settingsPath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
        AppSettings settings;
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            else
            {
                settings = new AppSettings();
            }
        }
        catch
        {
            settings = new AppSettings();
        }

        // Sync startup checkbox with actual registry state
        settings.RunAtStartup = IsStartupEnabled();
        return settings;
    }

    public void Save(AppSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // Ignore persistence errors
        }
    }

    public static bool IsStartupEnabled()
    {
        try
        {
            using var rk = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return !string.IsNullOrWhiteSpace(rk?.GetValue(RunValueName) as string);
        }
        catch
        {
            return false;
        }
    }

    public static bool ApplyStartupRegistry(bool enable)
    {
        try
        {
            using var rk = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (rk is null) return false;

            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;
                rk.SetValue(RunValueName, $"\"{exePath}\" --minimized", RegistryValueKind.String);
            }
            else
            {
                rk.DeleteValue(RunValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
