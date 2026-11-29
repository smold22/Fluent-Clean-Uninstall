using System.Collections.ObjectModel;
using System.Windows.Input;
using BCU.WinUI.Integration.Winapp2.Models;
using BCU.WinUI.Integration.Winapp2.Services;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BCU.WinUI.ViewModels;

/// <summary>
/// Состояние полноценной страницы «Очистка»: дерево правил Winapp2, анализ
/// выбранных записей и выборочная очистка найденных файлов и ключей реестра.
/// </summary>
public sealed class CleanerPageViewModel : ObservableObject
{
    private readonly Winapp2CleanerService _service = new();
    private readonly AppState _state = App.State;

    private readonly List<CleanerEntryItem> _allEntries = [];
    private readonly List<Winapp2Analysis> _analyses = [];
    private CancellationTokenSource? _cts;

    private string _statusText = "Правила ещё не загружены.";
    private string _rulesStatusText = "Правила ещё не загружены.";
    private string _cleanResultMessage = "";
    private string _searchText = "";
    private CleanerEntryItem? _currentEntry;
    private bool _isBusy;
    private int _progress;

    public CleanerPageViewModel()
    {
        LoadCommand = new AsyncRelayCommand(() => LoadAsync());
        ReloadCommand = new AsyncRelayCommand(ReloadAsync);
        AnalyzeCommand = new AsyncRelayCommand(AnalyzeAsync);
        CleanCommand = new AsyncRelayCommand(CleanAsync);
        SelectAllCommand = new RelayCommand(() => SetSelection(true));
        SelectNoneCommand = new RelayCommand(() => SetSelection(false));
        SelectDefaultCommand = new RelayCommand(SelectDefaults);
        CancelCommand = new RelayCommand(Cancel);
    }

    public ObservableCollection<CleanerCategoryItem> Categories { get; } = [];
    public ObservableCollection<CleanerResultLine> Results { get; } = [];

    public ICommand LoadCommand { get; }
    public ICommand ReloadCommand { get; }
    public ICommand AnalyzeCommand { get; }
    public ICommand CleanCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand SelectDefaultCommand { get; }
    public ICommand CancelCommand { get; }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string RulesStatusText
    {
        get => _rulesStatusText;
        private set => SetProperty(ref _rulesStatusText, value);
    }

    public string CleanResultMessage
    {
        get => _cleanResultMessage;
        private set => SetProperty(ref _cleanResultMessage, value);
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

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value)) return;
            ApplyFilter();
        }
    }

    public int SelectedRulesCount => _allEntries.Count(x => x.IsSelected);

    public string SelectedRulesSizeText
    {
        get
        {
            var bytes = _allEntries.Where(x => x.IsSelected && x.Scan is not null)
                .Sum(x => x.Scan!.TotalBytes);
            return bytes <= 0 ? "—" : SizeFormatter.Format(bytes);
        }
    }

    public int SelectedResultCount => Results.Count(x => x.IsSelected);

    public string SelectedResultSizeText
    {
        get
        {
            var bytes = Results.Where(x => x.IsSelected).Sum(x => x.Bytes);
            return bytes <= 0 ? "—" : SizeFormatter.Format(bytes);
        }
    }

    public bool HasResults => Results.Count > 0;

    public CleanerEntryItem? CurrentEntry
    {
        get => _currentEntry;
        set
        {
            if (!SetProperty(ref _currentEntry, value)) return;
            OnPropertyChanged(nameof(CurrentEntryDetails));
        }
    }

    public string CurrentEntryDetails => CurrentEntry is null
        ? "Отметьте правило в дереве, чтобы увидеть его описание."
        : $"{CurrentEntry.Name}\n{CurrentEntry.Details}\n" +
          (CurrentEntry.HasWarning ? $"Предупреждение: {CurrentEntry.Warning}" : "Предупреждений нет.");

    public async Task LoadAsync(bool forceReload = false)
    {
        if (IsBusy) return;
        var stale = !_service.IsCacheCurrent;
        if (forceReload || stale)
        {
            if (forceReload) _service.Reset();
            _allEntries.Clear();
            _analyses.Clear();
            Results.Clear();
            CurrentEntry = null;
        }

        IsBusy = true;
        StatusText = "Загрузка правил…";
        var progress = NewProgress();
        try
        {
            var entries = await _service.LoadEntriesAsync(progress, _cts!.Token);
            var enabled = _state.Settings.Current.Winapp2EnabledEntries;
            var hasSavedSelection = enabled.Count > 0;

            _allEntries.Clear();
            foreach (var entry in entries)
            {
                var category = CategoryResolver.TryMapLangSecRef(entry);
                var item = new CleanerEntryItem(entry, category.Name, new CleanerCategoryItem(category.Name, category.Order))
                {
                    IsSelected = hasSavedSelection
                        ? enabled.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
                        : entry.Default
                };
                item.SelectionChanged += NotifySelection;
                _allEntries.Add(item);
            }

            ApplyFilter();
            UpdateRulesStatus();
            StatusText = $"Правила загружены: {_service.TotalRules} в базе, применимо: {_allEntries.Count}. Выберите правила и нажмите «Анализировать».";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Загрузка отменена.";
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка загрузки правил: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ReloadAsync() => await LoadAsync(true);

    private void ApplyFilter()
    {
        var query = _searchText.Trim();
        var groups = _allEntries
            .Where(x => query.Length == 0 ||
                        x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        x.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        x.Warning.Contains(query, StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.Category)
            .OrderBy(g => g.First().Owner.Order)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        Categories.Clear();
        foreach (var group in groups)
        {
            var info = CategoryResolver.TryMapLangSecRef(group.First().Entry);
            var category = new CleanerCategoryItem(info.Name, info.Order);
            foreach (var item in group)
            {
                item.Owner = category;
                category.Entries.Add(item);
            }
            Categories.Add(category);
        }
    }

    public async Task AnalyzeAsync()
    {
        await AnalyzeAsync(_allEntries.Where(x => x.IsSelected).ToList());
    }

    public async Task AnalyzeEntryAsync(CleanerEntryItem item)
    {
        await AnalyzeAsync([item]);
    }

    public async Task AnalyzeAsync(IReadOnlyList<CleanerEntryItem> targets)
    {
        if (IsBusy) return;
        if (targets.Count == 0)
        {
            StatusText = "Выберите хотя бы одно правило в дереве.";
            return;
        }

        IsBusy = true;
        Results.Clear();
        _analyses.Clear();
        foreach (var item in _allEntries)
        {
            item.SetResult(null);
        }
        OnPropertyChanged(nameof(HasResults));
        NotifyResults();

        var progress = NewProgress();
        try
        {
            var analyses = await _service.AnalyzeEntriesAsync(
                targets.Select(x => x.Entry), progress, _cts!.Token);
            var byEntry = targets.ToDictionary(x => x.Entry, x => x);

            foreach (var analysis in analyses)
            {
                _analyses.Add(analysis);
                var item = byEntry[analysis.Entry];
                var scan = analysis.Scan;
                item.SetResult(scan);

                foreach (var file in scan.FilesToDelete)
                {
                    Results.Add(new CleanerResultLine(
                        item, file,
                        scan.FileSizes.TryGetValue(file, out var size) ? size : 0,
                        null));
                }
                foreach (var registry in scan.RegistryToDelete)
                {
                    Results.Add(new CleanerResultLine(item, registry.ToString(), 0, registry));
                }
            }

            OnPropertyChanged(nameof(HasResults));
            NotifyResults();
            StatusText = $"Найдено объектов: {Results.Count} • Выбрано: {SelectedResultCount} • {SelectedResultSizeText}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Анализ отменён.";
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка анализа: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CleanAsync() => await CleanAsync(null);

    /// <summary>Очистка найденных объектов; при указании записи — только её результаты.</summary>
    public async Task CleanAsync(CleanerEntryItem? only)
    {
        if (IsBusy) return;
        if (Results.Count == 0)
        {
            StatusText = "Сначала выполните анализ.";
            return;
        }

        var scans = new List<ScanResult>();
        foreach (var analysis in _analyses.ToList())
        {
            if (only is not null && !ReferenceEquals(analysis.Entry, only.Entry)) continue;

            var lines = Results.Where(x => ReferenceEquals(x.Entry.Entry, analysis.Entry)).ToList();
            var selected = lines.Where(x => x.IsSelected).ToList();
            var scan = analysis.Scan;
            scan.FilesToDelete = selected.Where(x => !x.IsRegistry).Select(x => x.Path).ToList();
            scan.RegistryToDelete = selected.Where(x => x.IsRegistry).Select(x => x.Registry!).ToList();
            scan.TotalBytes = selected.Sum(x => x.Bytes);
            scans.Add(scan);
        }

        if (scans.All(x => x.FilesToDelete.Count == 0 && x.RegistryToDelete.Count == 0))
        {
            StatusText = "Отметьте объекты для удаления.";
            return;
        }

        IsBusy = true;
        var progress = NewProgress();
        try
        {
            var result = await _service.CleanAnalysesAsync(scans, progress, _cts!.Token);

            foreach (var line in Results.Where(x => x.IsSelected &&
                     (only is null || ReferenceEquals(x.Entry.Entry, only.Entry))).ToList())
            {
                Results.Remove(line);
            }
            foreach (var analysis in _analyses.ToList())
            {
                if (only is not null && !ReferenceEquals(analysis.Entry, only.Entry)) continue;
                var remaining = Results.Where(x => ReferenceEquals(x.Entry.Entry, analysis.Entry)).ToList();
                if (remaining.Count == 0)
                {
                    _analyses.Remove(analysis);
                    byEntryItem(analysis.Entry)?.SetResult(null);
                }
                else
                {
                    analysis.Scan.FilesToDelete = remaining.Where(x => !x.IsRegistry).Select(x => x.Path).ToList();
                    analysis.Scan.RegistryToDelete = remaining.Where(x => x.IsRegistry).Select(x => x.Registry!).ToList();
                    analysis.Scan.TotalBytes = remaining.Sum(x => x.Bytes);
                    byEntryItem(analysis.Entry)?.SetResult(analysis.Scan);
                }
            }

            StatusText = $"Удалено: {result.Deleted} • Освобождено: {SizeFormatter.Format(result.Bytes)} • Ошибок: {result.Errors.Count}";
            CleanResultMessage = result.Errors.Count == 0
                ? $"Удалено объектов: {result.Deleted}. Освобождено: {SizeFormatter.Format(result.Bytes)}."
                : $"Удалено: {result.Deleted}. Ошибок: {result.Errors.Count}.\n" + string.Join("\n", result.Errors.Take(5));
        }
        catch (OperationCanceledException)
        {
            StatusText = "Очистка отменена.";
        }
        catch (Exception ex)
        {
            CleanResultMessage = $"Ошибка очистки: {ex.Message}";
            StatusText = CleanResultMessage;
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(HasResults));
            NotifyResults();
        }
    }

    public void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedRulesCount));
        OnPropertyChanged(nameof(SelectedRulesSizeText));
        var settings = _state.Settings.Current;
        settings.Winapp2EnabledEntries = _allEntries.Where(x => x.IsSelected).Select(x => x.Name).ToList();
        _state.SaveSettings();
        UpdateRulesStatus();
    }

    /// <summary>Предупреждения выбранных правил, у которых есть найденные объекты.</summary>
    public IReadOnlyList<string> GetWarnings(CleanerEntryItem? only)
    {
        var entries = only is not null
            ? [only]
            : _allEntries.Where(x => x.IsSelected && Results.Any(r => ReferenceEquals(r.Entry, x))).ToArray();

        return entries.Where(x => x.HasWarning)
            .Select(x => $"{x.Name}\n{x.Warning}")
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Добавляет исключение FILE|PATH|REG и сразу включает их применение.</summary>
    public void AddGlobalExclusion(string rule)
    {
        var settings = _state.Settings.Current;
        if (!settings.Winapp2GlobalExclusions.Any(x => string.Equals(x, rule, StringComparison.OrdinalIgnoreCase)))
            settings.Winapp2GlobalExclusions.Add(rule);
        settings.Winapp2GlobalExclusionsEnabled = true;
        _state.SaveSettings();
        StatusText = $"Исключено: {rule}";
    }

    public void NotifyResults()
    {
        OnPropertyChanged(nameof(SelectedResultCount));
        OnPropertyChanged(nameof(SelectedResultSizeText));
        foreach (var category in Categories) category.RefreshCounts();
    }

    private CleanerEntryItem? byEntryItem(CleanerEntry entry) =>
        _allEntries.FirstOrDefault(x => ReferenceEquals(x.Entry, entry));

    private void SetSelection(bool selected)
    {
        foreach (var item in _allEntries)
        {
            item.IsSelected = selected;
        }
        NotifySelection();
    }

    private void SelectDefaults()
    {
        foreach (var item in _allEntries)
        {
            item.IsSelected = item.Entry.Default;
        }
        NotifySelection();
    }

    private void Cancel() => _cts?.Cancel();

    private Progress<LoadProgress> NewProgress()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        return new Progress<LoadProgress>(p =>
        {
            StatusText = p.Message;
            Progress = p.Percent;
        });
    }

    private void UpdateRulesStatus()
    {
        if (_service.TotalRules == 0) return;
        RulesStatusText = $"Правил в базе: {_service.TotalRules} • применимо: {_allEntries.Count} • выбрано: {SelectedRulesCount}";
    }
}
