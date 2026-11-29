using System.Collections.ObjectModel;
using BCU.WinUI.Localization;
using System.Windows.Input;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BCU.WinUI.ViewModels;

public sealed class ApplicationsPageViewModel : ObservableObject
{
    private readonly InstalledAppsService _loader = new();
    private readonly UninstallService _uninstaller = new();
    private readonly AppState _state = App.State;
    private List<InstalledApp> _allApps = [];
    private string _searchText = "";
    private string _statusText = Loc.Get("L1F754496");
    private string _sortColumn = "Name";
    private bool _descending;
    private bool _isBusy;
    private int _progress;
    private InstalledApp? _currentApp;

    public ObservableCollection<InstalledApp> Apps { get; } = [];

    public ICommand LoadCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand InvertSelectionCommand { get; }
    public ICommand SortCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value)) ApplyFilter();
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public int Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    public InstalledApp? CurrentApp
    {
        get => _currentApp;
        set
        {
            if (SetProperty(ref _currentApp, value))
                OnPropertyChanged(nameof(HasCurrentApp));
        }
    }

    public bool HasCurrentApp => CurrentApp != null;

    public int SelectedCount => Apps.Count(a => a.IsSelected);

    public string SelectedSizeText
    {
        get
        {
            long bytes = Apps.Where(a => a.IsSelected).Sum(a => a.EstimatedSizeBytes);
            return bytes <= 0 ? "—" : bytes >= 1024L * 1024 * 1024
                ? Loc.Format("LACA07FFB", bytes / (1024.0 * 1024 * 1024))
                : Loc.Format("L63976663", bytes / (1024.0 * 1024));
        }
    }

    public ApplicationsPageViewModel()
    {
        LoadCommand = new AsyncRelayCommand(LoadAsync);
        SelectAllCommand = new RelayCommand(() => SetSelection(true));
        SelectNoneCommand = new RelayCommand(() => SetSelection(false));
        InvertSelectionCommand = new RelayCommand(() =>
        {
            foreach (var app in Apps) app.IsSelected = !app.IsSelected;
            NotifySelection();
        });
        SortCommand = new RelayCommand<string>(Sort);
    }

    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = Loc.Get("L30852392");

        var settings = _state.Settings.Current;
        var progress = new Progress<LoadProgress>(p =>
        {
            StatusText = p.Message;
            Progress = p.Percent;
        });

        try
        {
            _allApps = await _loader.LoadAsync(
                settings.IncludeStoreApps,
                settings.IncludeSystemComponents,
                settings.MeasureInstallFolders,
                progress);
            foreach (var app in _allApps) app.Comment = NotesService.Get(app.Id);
            _state.Apps = _allApps;
            ApplyFilter();
            StatusText = Loc.Format("L5B778BBB", _allApps.Count);
        }
        catch (Exception ex)
        {
            StatusText = Loc.Format("L47C2280B", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<List<UninstallResult>> UninstallSelectedAsync(IProgress<string>? log = null)
    {
        var selected = Apps.Where(a => a.IsSelected).ToList();
        var results = new UninstallResult[selected.Count];
        var silent = _state.Settings.Current.SilentUninstall;
        var maxConcurrent = Math.Clamp(_state.Settings.Current.MaxConcurrentUninstalls, 1, 8);

        using var gate = new SemaphoreSlim(maxConcurrent, maxConcurrent);
        var tasks = selected.Select(async (app, i) =>
        {
            await gate.WaitAsync();
            try
            {
                log?.Report(Loc.Format("LE5F99E37", app.Name, i + 1, selected.Count));
                results[i] = await _uninstaller.UninstallAsync(app, silent);
                log?.Report($"{app.Name}: {results[i].Message}");
            }
            catch (Exception ex)
            {
                results[i] = new UninstallResult(false, -1, ex.Message);
                log?.Report(Loc.Format("LBBCF6BA7", app.Name, ex.Message));
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);

        // Remove only apps whose uninstaller reported success.
        var removed = 0;
        for (var i = 0; i < selected.Count; i++)
        {
            if (!results[i].Success) continue;
            _allApps.Remove(selected[i]);
            Apps.Remove(selected[i]);
            removed++;
        }

        _state.Apps = _allApps;
        StatusText = Loc.Format("LA1008404", removed, selected.Count - removed);
        NotifySelection();
        return results.ToList();
    }

    public void SaveComment(InstalledApp app) => NotesService.Set(app.Id, app.Comment);

    public void Sort(string? column)
    {
        if (string.IsNullOrWhiteSpace(column)) return;
        if (_sortColumn == column) _descending = !_descending;
        else { _sortColumn = column; _descending = false; }

        var sorted = column switch
        {
            "Publisher" => _allApps.OrderBy(a => a.Publisher, StringComparer.OrdinalIgnoreCase),
            "Version" => _allApps.OrderBy(a => a.Version, StringComparer.OrdinalIgnoreCase),
            "Size" => _allApps.OrderBy(a => a.EstimatedSizeBytes),
            "Date" => _allApps.OrderBy(a => a.InstallDate),
            _ => _allApps.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
        };

        _allApps = (_descending ? sorted.Reverse() : sorted).ToList();
        ApplyFilter();
    }

    public void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedSizeText));
    }

    private void ApplyFilter()
    {
        var query = _searchText.Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? _allApps
            : _allApps.Where(a =>
                a.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Publisher.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Version.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Comment.Contains(query, StringComparison.OrdinalIgnoreCase));

        Apps.Clear();
        foreach (var app in filtered) Apps.Add(app);
        NotifySelection();
        StatusText = Loc.Format("LB7BDCB06", Apps.Count, _allApps.Count, SelectedCount, SelectedSizeText);
    }

    private void SetSelection(bool selected)
    {
        foreach (var app in Apps) app.IsSelected = selected;
        NotifySelection();
    }
}
