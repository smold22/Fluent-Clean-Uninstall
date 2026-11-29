using BCU.WinUI.Integration.Winapp2.Models;
using BCU.WinUI.Localization;
using BCU.WinUI.Integration.Winapp2.Services;
using BCU.WinUI.Models;

namespace BCU.WinUI.Services;

/// <summary>
/// Мост между движком правил Winapp2 и списком остатков BCU.
/// Загружает базу правил, отбирает установленные приложения, анализирует
/// выбранные правила и передаёт результат очистки в общий список JunkItem.
/// </summary>
public sealed class Winapp2CleanerService
{
    private readonly Winapp2Parser _parser = new();
    private readonly DetectionService _detection = new();
    private readonly CleaningService _cleaner = new();
    private readonly CustomEntryService _custom = new();
    private readonly AppState _state = App.State;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    private List<CleanerEntry>? _cache;
    private int _totalRules;
    private string _revision = "";

    public string DatabasePath => DatabaseService.ResolvePaths(_state.Settings.Current).FirstOrDefault()
        ?? DatabaseService.BundledWinapp2Path;

    public IReadOnlyList<CleanerEntry> Entries => _cache ?? [];
    public int TotalRules => _totalRules;
    public bool DatabaseAvailable => DatabaseService.ResolvePaths(_state.Settings.Current).Count > 0;

    /// <summary>Признак устаревания кэша после смены базы в настройках.</summary>
    public bool IsCacheCurrent => _cache is not null &&
        _revision == DatabaseService.CurrentRevision(_state.Settings.Current);

    private IReadOnlyList<string>? GlobalExclusions =>
        _state.Settings.Current.Winapp2GlobalExclusionsEnabled
            ? _state.Settings.Current.Winapp2GlobalExclusions
            : null;

    public void Reset()
    {
        _cache = null;
        _totalRules = 0;
        _revision = "";
    }

    public async Task<IReadOnlyList<CleanerEntry>> LoadEntriesAsync(
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        await _loadLock.WaitAsync(token);
        try
        {
            var revision = DatabaseService.CurrentRevision(_state.Settings.Current);
            if (_cache is not null && _revision == revision) return _cache;

            var paths = DatabaseService.ResolvePaths(_state.Settings.Current);
            var merged = new Dictionary<string, CleanerEntry>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < paths.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new LoadProgress(
                    Loc.Format("L730875C8", Path.GetFileName(paths[i]), i + 1, paths.Count),
                    5 + (i + 1) * 40 / Math.Max(1, paths.Count)));

                // Поздний файл перекрывает одноимённое правило раннего.
                foreach (var entry in await _parser.ParseFileAsync(paths[i]))
                    merged[entry.Name] = entry;
            }

            _totalRules = merged.Count;
            var candidates = merged.Values.ToList();

            progress?.Report(new LoadProgress(Loc.Get("L90908253"), 55));
            var installed = await Task.Run(
                () => candidates.AsParallel().WithCancellation(token)
                    .Where(_detection.IsInstalled)
                    .ToList(),
                token);

            if (_state.Settings.Current.Winapp2CustomRulesEnabled)
            {
                progress?.Report(new LoadProgress(Loc.Get("L03CC22E6"), 80));
                var custom = await _custom.LoadEnabledEntriesAsync();
                foreach (var entry in custom)
                {
                    installed.RemoveAll(x => string.Equals(x.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
                    installed.Add(entry);
                }
            }

            _cache = installed
                .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _revision = revision;

            return _cache;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>Анализ произвольного набора записей для полноценной страницы очистки.</summary>
    public async Task<List<Winapp2Analysis>> AnalyzeEntriesAsync(
        IEnumerable<CleanerEntry> entries,
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        var list = entries.ToList();
        var result = new List<Winapp2Analysis>();
        for (var i = 0; i < list.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = list[i];
            progress?.Report(new LoadProgress(
                Loc.Format("L5E71A88A", entry.Name, i + 1, list.Count),
                list.Count == 0 ? 100 : (i + 1) * 100 / list.Count));

            var scan = await _cleaner.AnalyzeAsync(entry, GlobalExclusions, token: token);
            result.Add(new Winapp2Analysis { Entry = entry, Scan = scan });
        }

        return result;
    }

    /// <summary>Очистка уже проанализированных записей с записью в историю.</summary>
    public async Task<(int Deleted, long Bytes, List<string> Errors)> CleanAnalysesAsync(
        IEnumerable<ScanResult> scans,
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        var deleted = 0;
        long bytes = 0;
        var errors = new List<string>();
        var entryNames = new List<string>();
        var list = scans.Where(x => x.FilesToDelete.Count > 0 || x.RegistryToDelete.Count > 0).ToList();

        for (var i = 0; i < list.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var scan = list[i];
            progress?.Report(new LoadProgress(
                Loc.Format("LA24CB736", scan.Entry.Name, i + 1, list.Count),
                list.Count == 0 ? 100 : (i + 1) * 100 / list.Count));

            try
            {
                var result = await _cleaner.CleanAsync(
                    scan, GlobalExclusions, _state.Settings.Current.CookieDomainsToKeep, token: token);
                deleted += result.Count;
                bytes += result.Bytes;
                if (result.Count > 0) entryNames.Add(scan.Entry.Name);
            }
            catch (Exception ex)
            {
                errors.Add($"{scan.Entry.Name}: {ex.Message}");
            }
        }

        RecordHistory(deleted, bytes, entryNames);
        errors.AddRange(await RunPostCleanAsync(progress, token));
        return (deleted, bytes, errors);
    }

    private void RecordHistory(int deleted, long bytes, IEnumerable<string> entryNames)
    {
        if (deleted <= 0 || !_state.Settings.Current.CleanHistoryEnabled) return;
        var history = _state.Settings.Current.Winapp2History;
        history.Insert(0, new Winapp2HistoryRecord
        {
            Deleted = deleted,
            Bytes = bytes,
            Entries = entryNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        });
        if (history.Count > 50) history.RemoveRange(50, history.Count - 50);
        _state.SaveSettings();
    }

    private async Task<List<string>> RunPostCleanAsync(
        IProgress<LoadProgress>? progress,
        CancellationToken token)
    {
        var settings = _state.Settings.Current;
        if (!settings.PostCleanEnabled || settings.PostCleanCommands.Count == 0) return [];

        IProgress<string>? bridge = progress is null
            ? null
            : new Progress<string>(message => progress.Report(new LoadProgress(message, 100)));
        return [.. await PostCleanService.RunAsync(settings.PostCleanCommands, bridge, token)];
    }

    public async Task<List<JunkItem>> AnalyzeAsync(
        IEnumerable<string> entryNames,
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        var wanted = new HashSet<string>(entryNames, StringComparer.OrdinalIgnoreCase);
        var entries = (await LoadEntriesAsync(progress, token))
            .Where(x => wanted.Contains(x.Name))
            .ToList();

        var result = new List<JunkItem>();
        for (var i = 0; i < entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = entries[i];
            progress?.Report(new LoadProgress(
                Loc.Format("L5E71A88A", entry.Name, i + 1, entries.Count),
                entries.Count == 0 ? 100 : (i + 1) * 100 / entries.Count));

            var scan = await _cleaner.AnalyzeAsync(entry, GlobalExclusions, token: token);

            foreach (var file in scan.FilesToDelete)
            {
                result.Add(new JunkItem
                {
                    Path = file,
                    Name = Path.GetFileName(file),
                    Reason = entry.Name,
                    Warning = entry.Warning ?? "",
                    SizeBytes = scan.FileSizes.TryGetValue(file, out var size) ? size : 0,
                    EntryName = entry.Name,
                    ScanResult = scan
                });
            }

            foreach (var registry in scan.RegistryToDelete)
            {
                result.Add(new JunkItem
                {
                    Path = registry.ToString(),
                    Name = registry.ValueName ?? registry.KeyPath.Split('\\').Last(),
                    Reason = entry.Name,
                    Warning = entry.Warning ?? "",
                    SizeBytes = 0,
                    IsRegistryKey = true,
                    EntryName = entry.Name,
                    ScanResult = scan,
                    RegistryItem = registry
                });
            }
        }

        return result.OrderByDescending(x => x.SizeBytes).ToList();
    }

    public async Task<(int Deleted, long Bytes, List<string> Errors)> CleanSelectedAsync(
        IEnumerable<JunkItem> items,
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        var deleted = 0;
        long bytes = 0;
        var errors = new List<string>();
        var entryNames = new List<string>();

        var groups = items
            .Where(x => x.IsSelected && x.ScanResult is not null)
            .GroupBy(x => x.ScanResult!);

        var groupList = groups.ToList();
        for (var i = 0; i < groupList.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var group = groupList[i];
            var scan = group.Key;
            var scanned = group.ToList();

            scan.FilesToDelete = scanned
                .Where(x => !x.IsRegistryKey)
                .Select(x => x.Path)
                .ToList();
            scan.RegistryToDelete = scanned
                .Where(x => x.RegistryItem is not null)
                .Select(x => x.RegistryItem!)
                .ToList();
            scan.TotalBytes = scanned.Sum(x => x.SizeBytes);

            progress?.Report(new LoadProgress(
                Loc.Format("LA24CB736", scan.Entry.Name, i + 1, groupList.Count),
                groupList.Count == 0 ? 100 : (i + 1) * 100 / groupList.Count));

            try
            {
                var result = await _cleaner.CleanAsync(
                    scan, GlobalExclusions, _state.Settings.Current.CookieDomainsToKeep, token: token);
                deleted += result.Count;
                bytes += result.Bytes;
                if (result.Count > 0) entryNames.Add(scan.Entry.Name);
            }
            catch (Exception ex)
            {
                errors.Add($"{scan.Entry.Name}: {ex.Message}");
            }
        }

        RecordHistory(deleted, bytes, entryNames);
        errors.AddRange(await RunPostCleanAsync(progress, token));
        return (deleted, bytes, errors);
    }
}
