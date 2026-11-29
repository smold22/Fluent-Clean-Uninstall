using CommunityToolkit.Mvvm.ComponentModel;

namespace BCU.WinUI.Models;

public enum AppSource
{
    Registry,
    Store
}

public enum UninstallerKind
{
    Unknown,
    Msi,
    InnoSetup,
    Nsis,
    Store
}

public partial class InstalledApp : ObservableObject
{
    /// <summary>Stable identity: registry hive\key or AppX package full name.</summary>
    public string Id { get; set; } = "";

    public AppSource Source { get; set; }

    public string Name { get; set; } = "";

    public string Publisher { get; set; } = "";

    public string Version { get; set; } = "";

    public string InstallDate { get; set; } = "";

    public string InstallLocation { get; set; } = "";

    public string UninstallString { get; set; } = "";

    public string QuietUninstallString { get; set; } = "";

    public string ModifyString { get; set; } = "";

    public string IconPath { get; set; } = "";

    public string HelpLink { get; set; } = "";

    public string AboutLink { get; set; } = "";

    public string RegistryKeyName { get; set; } = "";

    public string RegistryPath { get; set; } = "";

    public bool IsSystemComponent { get; set; }

    public bool IsProtected { get; set; }

    public bool Is64Bit { get; set; }

    public UninstallerKind Kind { get; set; }

    public long EstimatedSizeBytes { get; set; }

    public string Comment { get; set; } = "";

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string SizeText => EstimatedSizeBytes <= 0
        ? "—"
        : EstimatedSizeBytes >= 1024L * 1024 * 1024
            ? $"{EstimatedSizeBytes / (1024.0 * 1024 * 1024):F2} ГБ"
            : $"{EstimatedSizeBytes / (1024.0 * 1024):F1} МБ";

    public string ArchitectureText => Is64Bit ? "64 бит" : "32 бит";

    public string KindText => Kind switch
    {
        UninstallerKind.Msi => "MSI",
        UninstallerKind.InnoSetup => "Inno Setup",
        UninstallerKind.Nsis => "NSIS",
        UninstallerKind.Store => "Microsoft Store",
        _ => "Другой"
    };

    public override string ToString() => Name;
}
