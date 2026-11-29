using BCU.WinUI.Integration.Winapp2.Models;
using BCU.WinUI.Integration.Winapp2.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BCU.WinUI.Models;

/// <summary>
/// Выбираемая строка правила Winapp2. Хранит саму запись и состояние флажка,
/// не изменяя модель, общую с движком очистки.
/// </summary>
public sealed partial class Winapp2RuleItem : ObservableObject
{
    public Winapp2RuleItem(CleanerEntry entry)
    {
        Entry = entry;
        Category = CategoryResolver.TryMapLangSecRef(entry).Name;
    }

    public CleanerEntry Entry { get; }
    public string Name => Entry.Name;
    public string Category { get; }
    public string Warning => Entry.Warning ?? "";
    public string RuleDetails =>
        Loc.Format("L44F085A0", Entry.FileKeys.Count, Entry.RegKeys.Count);

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
