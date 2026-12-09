using System.Text.Json;

namespace CctvMonitor.App;

internal sealed record MotionMonitorSettings(
    bool AlertsEnabled,
    int Sensitivity,
    int AlertCooldownSeconds)
{
    public static MotionMonitorSettings Default { get; } = new(true, 50, 10);
}

internal static class MotionSettingsStore
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CctvMonitor",
        "motion-monitor-settings.json");

    public static MotionMonitorSettings Load()
    {
        if (!File.Exists(SettingsPath))
        {
            return MotionMonitorSettings.Default;
        }

        var settings = JsonSerializer.Deserialize<MotionMonitorSettings>(File.ReadAllText(SettingsPath))
            ?? throw new InvalidDataException("The saved motion monitor settings are empty or invalid.");
        if (settings.Sensitivity is < 1 or > 100 ||
            settings.AlertCooldownSeconds is < 5 or > 60)
        {
            throw new InvalidDataException("The saved motion monitor settings contain invalid values.");
        }

        return settings;
    }

    public static void Save(MotionMonitorSettings settings)
    {
        if (settings.Sensitivity is < 1 or > 100 ||
            settings.AlertCooldownSeconds is < 5 or > 60)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "The motion monitor settings contain invalid values.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }
}
