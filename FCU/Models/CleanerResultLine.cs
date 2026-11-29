using BCU.WinUI.Integration.Winapp2.Models;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BCU.WinUI.Models;

/// <summary>Одна строка результата сканирования: файл или раздел реестра.</summary>
public sealed class CleanerResultLine : ObservableObject
{
    private bool _isSelected = true;

    public CleanerResultLine(CleanerEntryItem entry, string path, long bytes, RegistryItemToDelete? registry)
    {
        Entry = entry;
        Path = path;
        Bytes = bytes;
        Registry = registry;
    }

    public CleanerEntryItem Entry { get; }
    public string Path { get; }
    public long Bytes { get; }
    public RegistryItemToDelete? Registry { get; }
    public bool IsRegistry => Registry is not null;
    public string Kind => IsRegistry ? Loc.Get("LB543BD83") : Loc.Get("L94B8DF93");
    public string EntryName => Entry.Name;
    public string SizeText => SizeFormatter.Format(Bytes);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
