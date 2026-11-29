using System.Collections.ObjectModel;
using System.Windows.Input;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BCU.WinUI.ViewModels;

public enum JunkScanMode
{
    Leftovers,
    Winapp2
}

public sealed class JunkPageViewModel : ObservableObject
{
    private readonly JunkService _service = new();
    private readonly Winapp2CleanerService _winapp2 = new();
    private readonly AppState _state = App.State;

    private string _statusText = "Сканирование не выполнялось.";
    private string _rulesStatusText = "Правила ещё не загружены.";
    private bool _isBusy;
    private int _progress;
    private string _cleanResultMessage = "";
    private JunkItem? _currentItem;
    private JunkScanMode _mode;

    public ObservableCollection<JunkItem> Items { get; } = [];
    public ObservableCollection<Winapp2RuleItem> Rules { get; } = [];

    public ICommand ScanCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand CleanCommand { get; }
    public ICommand LoadRulesCommand { get; }
    public ICommand ReloadRulesCommand { get; }
    public ICommand SelectAllRulesCommand { get; }
    public ICommand SelectNoneRulesCommand { get; }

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

    public string CleanResultMessage
    {
        get => _cleanResultMessage;
        private set => SetProperty(ref _cleanResultMessage, value);
    }

    public JunkItem? CurrentItem
    {
        get => _currentItem;
        set => SetProperty(ref _currentItem, value);
    }

    public JunkScanMode Mode
    {
        get => _mode;
        private set
        {
            if (SetProperty(ref _mode, value))
            {
                OnPropertyChanged(nameof(IsWinapp2Mode));
                OnPropertyChanged(nameof(ModeIndex));
            }
        }
    }

    public int ModeIndex
    {
        get => Mode == JunkScanMode.Winapp2 ? 1 : 0;
        set
        {
            var newMode = value == 1 ? JunkScanMode.Winapp2 : JunkScanMode.Leftovers;
            if (Mode == newMode) return;

            Mode = newMode;
            var settings = _state.Settings.Current;
            settings.JunkMode = newMode == JunkScanMode.Winapp2 ? "Winapp2" : "Leftovers";
            _state.SaveSettings();

            Items.Clear();
            Rules.Clear();
            StatusText = newMode == JunkScanMode.Winapp2
                ? "Выберите правила Winapp2 и нажмите «Сканировать»."
                : "Сканирование не выполнялось.";
            if (newMode == JunkScanMode.Winapp2)
                _ = LoadRulesAsync();
        }
    }

    public bool IsWinapp2Mode => Mode == JunkScanMode.Winapp2;

    public int SelectedCount => Items.Count(x => x.IsSelected);

    public int SelectedRulesCount => Rules.Count(x => x.IsSelected);

    public string SelectedSizeText
    {
        get
        {
            long bytes = Items.Where(x => x.IsSelected).Sum(x => x.SizeBytes);
            return bytes <= 0 ? "—" : ScanResultFormat(bytes);
        }
    }

    public JunkPageViewModel()
    {
        Mode = _state.Settings.Current.JunkMode == "Winapp2"
            ? JunkScanMode.Winapp2
            : JunkScanMode.Leftovers;

        ScanCommand = new AsyncRelayCommand(ScanAsync);
        SelectAllCommand = new RelayCommand(() => SetSelection(true));
        SelectNoneCommand = new RelayCommand(() => SetSelection(false));
        CleanCommand = new AsyncRelayCommand(CleanAsync);
        LoadRulesCommand = new AsyncRelayCommand(() => LoadRulesAsync(false));
        ReloadRulesCommand = new AsyncRelayCommand(ReloadRulesAsync);
        SelectAllRulesCommand = new RelayCommand(() => SetRulesSelection(true));
        SelectNoneRulesCommand = new RelayCommand(() => SetRulesSelection(false));

        if (IsWinapp2Mode)
            _ = LoadRulesAsync();
    }

    public async Task LoadRulesAsync(bool forceReload = false)
    {
        if (IsBusy) return;
        if (!_winapp2.IsCacheCurrent || forceReload)
        {
            if (forceReload) _winapp2.Reset();
            Items.Clear();
            CurrentItem = null;
            StatusText = "Сканирование не выполнялось.";
        }

        IsBusy = true;
        RulesStatusText = "Загрузка правил…";
        var progress = new Progress<LoadProgress>(p =>
        {
            RulesStatusText = p.Message;
            Progress = p.Percent;
        });

        try
        {
            var entries = await _winapp2.LoadEntriesAsync(progress);
            var enabled = _state.Settings.Current.Winapp2EnabledEntries;
            var hasSavedSelection = enabled.Count > 0;

            Rules.Clear();
            foreach (var entry in entries)
            {
                Rules.Add(new Winapp2RuleItem(entry)
                {
                    IsSelected = hasSavedSelection
                        ? enabled.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)
                        : entry.Default
                });
            }

            RulesStatusText = $"Правил в базе: {_winapp2.TotalRules} • применимо к вашим программам: {Rules.Count} • выбрано: {SelectedRulesCount}";
            StatusText = RulesStatusText;
            OnPropertyChanged(nameof(SelectedRulesCount));
        }
        catch (Exception ex)
        {
            RulesStatusText = $"Ошибка загрузки правил: {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    private async Task ReloadRulesAsync()
    {
        await LoadRulesAsync(true);
    }

    public async Task ScanAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Items.Clear();

        var progress = new Progress<LoadProgress>(p =>
        {
            StatusText = p.Message;
            Progress = p.Percent;
        });

        try
        {
            if (IsWinapp2Mode)
            {
                if (Rules.Count == 0)
                    await LoadRulesAsync();

                var names = Rules.Where(x => x.IsSelected).Select(x => x.Name).ToList();
                if (names.Count == 0)
                {
                    StatusText = "Выберите хотя бы одно правило Winapp2.";
                    return;
                }

                var found = await _winapp2.AnalyzeAsync(names, progress);
                foreach (var item in found) Items.Add(item);
                NotifySelection();
                StatusText = $"Найдено объектов: {Items.Count} • Выбрано: {SelectedCount} • {SelectedSizeText}";
            }
            else
            {
                var found = await _service.ScanAsync(_state.Apps, progress);
                foreach (var item in found) Items.Add(item);
                NotifySelection();
                StatusText = $"Найдено объектов: {Items.Count} • Выбрано: {SelectedCount} • {SelectedSizeText}";
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка сканирования: {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    public async Task CleanAsync()
    {
        if (IsBusy) return;
        IsBusy = true;

        var progress = new Progress<LoadProgress>(p =>
        {
            StatusText = p.Message;
            Progress = p.Percent;
        });

        try
        {
            if (IsWinapp2Mode)
            {
                var result = await _winapp2.CleanSelectedAsync(Items.ToList(), progress);
                foreach (var item in Items.Where(x => x.IsSelected).ToList())
                    Items.Remove(item);

                StatusText = $"Удалено: {result.Deleted} • Освобождено: {ScanResultFormat(result.Bytes)} • Ошибок: {result.Errors.Count}";
                CleanResultMessage = result.Errors.Count == 0
                    ? $"Удалено объектов: {result.Deleted}. Освобождено: {ScanResultFormat(result.Bytes)}."
                    : $"Удалено: {result.Deleted}. Ошибок: {result.Errors.Count}.\n" + string.Join("\n", result.Errors.Take(5));
            }
            else
            {
                var result = await _service.CleanAsync(Items.ToList());
                foreach (var item in Items.Where(x => x.IsSelected).ToList())
                {
                    if (!Directory.Exists(item.Path) && !File.Exists(item.Path))
                        Items.Remove(item);
                }
                StatusText = $"Удалено: {result.Deleted} • Ошибок: {result.Errors.Count}";
                CleanResultMessage = result.Errors.Count == 0
                    ? $"Удалено объектов: {result.Deleted}."
                    : $"Удалено: {result.Deleted}. Ошибок: {result.Errors.Count}.\n" + string.Join("\n", result.Errors.Take(5));
            }
        }
        catch (Exception ex)
        {
            CleanResultMessage = $"Ошибка очистки: {ex.Message}";
            StatusText = CleanResultMessage;
        }
        finally
        {
            IsBusy = false;
            CurrentItem = null;
            NotifySelection();
        }
    }

    public void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedSizeText));
    }

    public void NotifyRuleSelection()
    {
        OnPropertyChanged(nameof(SelectedRulesCount));
        var settings = _state.Settings.Current;
        settings.Winapp2EnabledEntries = Rules.Where(x => x.IsSelected).Select(x => x.Name).ToList();
        _state.SaveSettings();
        RulesStatusText = $"Правил в базе: {_winapp2.TotalRules} • применимо: {Rules.Count} • выбрано: {SelectedRulesCount}";
    }

    private static string ScanResultFormat(long bytes)
    {
        if (bytes <= 0) return "0 Б";
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024L * 1024) return $"{bytes / 1024.0:F1} КБ";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} МБ";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} ГБ";
    }

    private void SetSelection(bool selected)
    {
        foreach (var item in Items) item.IsSelected = selected;
        NotifySelection();
    }

    private void SetRulesSelection(bool selected)
    {
        foreach (var rule in Rules) rule.IsSelected = selected;
        NotifyRuleSelection();
    }
}
