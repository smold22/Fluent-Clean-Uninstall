using BCU.WinUI.Models;

namespace BCU.WinUI.Services;

/// <summary>Shared in-memory state so pages and tools work with the same loaded list.</summary>
public sealed class AppState
{
    public SettingsService Settings { get; } = new();
    public List<InstalledApp> Apps { get; set; } = [];
    public string StatusText { get; set; } = "Готово";

    public AppState()
    {
        Settings.Load();
    }

    public void SaveSettings() => Settings.Save();
}
