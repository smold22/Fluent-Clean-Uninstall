using BCU.WinUI.Integration.Winapp2.Models;
using BCU.WinUI.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BCU.WinUI.Models;

public partial class JunkItem : ObservableObject
{
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public string Reason { get; init; } = "";
    public long SizeBytes { get; init; }
    public bool IsRegistryKey { get; init; }

    // Winapp2 rule results use the same list as the leftover scanner.
    public string EntryName { get; init; } = "";
    public string Warning { get; init; } = "";
    public ScanResult? ScanResult { get; init; }
    public RegistryItemToDelete? RegistryItem { get; init; }
    public bool IsWinapp2Item => ScanResult is not null;

    private bool _isSelected = true;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string SizeText
    {
        get
        {
            if (SizeBytes <= 0) return "—";
            if (SizeBytes < 1024) return Loc.Format("L2330A84C", SizeBytes);
            if (SizeBytes < 1024L * 1024) return Loc.Format("LA3722AD4", SizeBytes / 1024.0);
            if (SizeBytes < 1024L * 1024 * 1024) return Loc.Format("L63976663", SizeBytes / (1024.0 * 1024));
            return Loc.Format("LACA07FFB", SizeBytes / (1024.0 * 1024 * 1024));
        }
    }

    public string TypeText => IsRegistryKey
        ? Loc.Get("LF107D1FC")
        : Directory.Exists(Path) ? Loc.Get("LBC5431B5") : File.Exists(Path) ? Loc.Get("L94B8DF93") : Loc.Get("L949AC1F2");

    public string ModifiedText
    {
        get
        {
            try
            {
                var info = IsRegistryKey ? null : new FileInfo(Path);
                return info != null && info.Exists
                    ? info.LastWriteTime.ToString("dd.MM.yyyy HH:mm")
                    : "—";
            }
            catch { return "—"; }
        }
    }
}
