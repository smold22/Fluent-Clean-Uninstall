using BCU.WinUI.Integration.Winapp2.Models;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BCU.WinUI.Models;

/// <summary>Строка правила в дереве очистки. Обёртка записи Winapp2 без изменения самой модели.</summary>
public sealed class CleanerEntryItem : ObservableObject
{
    private bool _isSelected;
    private string _sizeText = "";
    private bool _hasScan;

    public CleanerEntryItem(CleanerEntry entry, string category, CleanerCategoryItem owner)
    {
        Entry = entry;
        Category = category;
        Owner = owner;

        // В дереве длинное имя «Google Chrome → Кэш» читается как «Кэш».
        var prefix = category + " — ";
        ShortName = entry.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? entry.Name[prefix.Length..]
            : entry.Name;
    }

    public CleanerEntry Entry { get; }
    public CleanerCategoryItem Owner { get; set; }
    public string Category { get; }
    public string Name => Entry.Name;
    public string ShortName { get; }
    public string Warning => Entry.Warning ?? "";
    public bool HasWarning => !string.IsNullOrWhiteSpace(Warning);
    public string RawText => Entry.RawText;
    public bool IsCustom => Entry.IsCustom;

    public string Details =>
        (IsCustom ? Loc.Get("L6A150BC2") : "") +
        Loc.Format("LF0A24B94", Entry.FileKeys.Count, Entry.RegKeys.Count);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value)) return;
            Owner.RefreshCounts();
            SelectionChanged?.Invoke();
        }
    }

    public string SizeText
    {
        get => _sizeText;
        set => SetProperty(ref _sizeText, value);
    }

    public bool HasScan
    {
        get => _hasScan;
        set => SetProperty(ref _hasScan, value);
    }

    public ScanResult? Scan { get; set; }

    /// <summary>Уведомление модели представления об изменении выбора.</summary>
    public Action? SelectionChanged { get; set; }

    public void SetResult(ScanResult? scan)
    {
        Scan = scan;
        HasScan = scan is not null;
        SizeText = scan is null ? "" : SizeFormatter.Format(scan.TotalBytes);
    }
}
