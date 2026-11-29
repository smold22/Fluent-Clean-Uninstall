using System.Diagnostics;

namespace BCU.WinUI.Services;

/// <summary>
/// Тихий запуск очистки из планировщика Windows: без диалогов, с журналом
/// в AppData и необязательным выключением компьютера после очистки.
/// </summary>
public static class ScheduledCleanService
{
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FCU", "scheduled.log");

    public static async Task RunAsync(bool shutdownAfter)
    {
        try
        {
            Write("Запуск запланированной очистки");
            var settings = App.State.Settings.Current;
            var enabled = settings.Winapp2EnabledEntries;
            var hasSavedSelection = enabled.Count > 0;

            var service = new Winapp2CleanerService();
            IProgress<LoadProgress> progress = new Progress<LoadProgress>(p => Write(p.Message));
            var entries = await service.LoadEntriesAsync(progress);
            var selected = entries
                .Where(x => hasSavedSelection
                    ? enabled.Contains(x.Name, StringComparer.OrdinalIgnoreCase)
                    : x.Default)
                .ToList();
            if (selected.Count == 0)
            {
                Write("Нет выбранных правил — очистка пропущена.");
                return;
            }
            if (selected.Count == 0)
            {
                Write("Выбранные правила не найдены в активных базах.");
                return;
            }

            var analyses = await service.AnalyzeEntriesAsync(selected, progress);
            var scans = analyses.Where(x => x.Scan.FilesToDelete.Count > 0 || x.Scan.RegistryToDelete.Count > 0)
                .Select(x => x.Scan).ToList();
            if (scans.Count == 0)
            {
                Write("Найденных объектов нет.");
                return;
            }

            var result = await service.CleanAnalysesAsync(scans, progress);
            Write($"Удалено: {result.Deleted} • освобождено: {result.Bytes} Б • ошибок: {result.Errors.Count}");
            foreach (var error in result.Errors.Take(10)) Write(error);
        }
        catch (Exception ex)
        {
            Write($"Ошибка: {ex.Message}");
        }
        finally
        {
            if (shutdownAfter)
            {
                Write("Выключение компьютера через 60 секунд.");
                try
                {
                    Process.Start(new ProcessStartInfo("shutdown", "/s /t 60 /c \"FCU: запланированная очистка завершена\"")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                }
                catch (Exception ex)
                {
                    Write($"Не удалось запустить выключение: {ex.Message}");
                }
            }
        }
    }

    private static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
        }
        catch { /* журнал не должен прерывать очистку */ }
    }
}
