using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BCU.WinUI.Models;

/// <summary>Узел дерева правил: категория Winapp2 с вложенными записями.</summary>
public sealed partial class CleanerCategoryItem : ObservableObject
{
    private bool _isExpanded;

    public CleanerCategoryItem(string name, int order)
    {
        Name = name;
        Order = order;
        ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        SelectAllCommand = new RelayCommand(() => SetSelection(true));
        SelectNoneCommand = new RelayCommand(() => SetSelection(false));
        SelectDefaultsCommand = new RelayCommand(() =>
        {
            foreach (var entry in Entries) entry.IsSelected = entry.Entry.Default;
        });
    }

    public string Name { get; }
    public int Order { get; }
    public ObservableCollection<CleanerEntryItem> Entries { get; } = [];

    public ICommand ToggleCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand SelectDefaultsCommand { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public string Chevron => IsExpanded ? "▾" : "▸";
    public int Count => Entries.Count;
    public int SelectedCount => Entries.Count(x => x.IsSelected);
    public string CountsText => $"{SelectedCount}/{Count}";

    public bool IsSelected
    {
        get => Count > 0 && SelectedCount == Count;
        set => SetSelection(value);
    }

    private void SetSelection(bool selected)
    {
        foreach (var entry in Entries) entry.IsSelected = selected;
    }

    public void RefreshCounts()
    {
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(CountsText));
        OnPropertyChanged(nameof(IsSelected));
    }
}
