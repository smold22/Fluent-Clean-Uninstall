using System.Diagnostics;
using BCU.WinUI.Localization;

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
            Write(Loc.Get("LCD589566"));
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
                Write(Loc.Get("L5D9D721A"));
                return;
            }
            if (selected.Count == 0)
            {
                Write(Loc.Get("L3E84700A"));
                return;
            }

            var analyses = await service.AnalyzeEntriesAsync(selected, progress);
            var scans = analyses.Where(x => x.Scan.FilesToDelete.Count > 0 || x.Scan.RegistryToDelete.Count > 0)
                .Select(x => x.Scan).ToList();
            if (scans.Count == 0)
            {
                Write(Loc.Get("LD1762C72"));
                return;
            }

            var result = await service.CleanAnalysesAsync(scans, progress);
            Write(Loc.Format("LC843C016", result.Deleted, result.Bytes, result.Errors.Count));
            foreach (var error in result.Errors.Take(10)) Write(error);
        }
        catch (Exception ex)
        {
            Write(Loc.Format("L8C2A3EC2", ex.Message));
        }
        finally
        {
            if (shutdownAfter)
            {
                Write(Loc.Get("LA75187C4"));
                try
                {
                    Process.Start(new ProcessStartInfo("shutdown", Loc.Get("LD6E28D09"))
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                }
                catch (Exception ex)
                {
                    Write(Loc.Format("L22684A50", ex.Message));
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
