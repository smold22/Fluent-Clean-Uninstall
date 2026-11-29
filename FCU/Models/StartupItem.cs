using Microsoft.Win32;

namespace BCU.WinUI.Models;

public sealed class StartupItem
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Source { get; set; } = "";
    public string RegistryPath { get; set; } = "";
    public string RegistryValue { get; set; } = "";
    public string FilePath { get; set; } = "";
    public bool IsRegistry { get; set; }
    public bool IsEnabled { get; set; } = true;
    public RegistryHive RegistryHive { get; set; }
    public RegistryView RegistryView { get; set; }
}
