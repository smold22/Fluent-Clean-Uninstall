using BCU.WinUI.Integration.Winapp2.Models;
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
            if (SizeBytes < 1024) return $"{SizeBytes} Б";
            if (SizeBytes < 1024L * 1024) return $"{SizeBytes / 1024.0:F1} КБ";
            if (SizeBytes < 1024L * 1024 * 1024) return $"{SizeBytes / (1024.0 * 1024):F1} МБ";
            return $"{SizeBytes / (1024.0 * 1024 * 1024):F2} ГБ";
        }
    }

    public string TypeText => IsRegistryKey
        ? "Раздел реестра"
        : Directory.Exists(Path) ? "Папка" : File.Exists(Path) ? "Файл" : "Недоступно";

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
