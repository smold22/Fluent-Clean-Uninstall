using System.Diagnostics;
using BCU.WinUI.Localization;
using System.Text;

namespace BCU.WinUI.Services;

/// <summary>
/// Последовательное выполнение команд после очистки через cmd.exe /c.
/// Команды задаёт пользователь в настройках; вывод не показывает окна консоли.
/// </summary>
public static class PostCleanService
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);

    public static async Task<IReadOnlyList<string>> RunAsync(
        IEnumerable<string> commands,
        IProgress<string>? progress = null,
        CancellationToken token = default)
    {
        var errors = new List<string>();
        var list = commands
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .ToList();

        for (var i = 0; i < list.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var command = list[i];
            progress?.Report(Loc.Format("L47DA30CF", i + 1, list.Count, command));

            try
            {
                var info = new ProcessStartInfo("cmd.exe", "/c " + command)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using var process = Process.Start(info)
                    ?? throw new InvalidOperationException(Loc.Get("L284B542A"));

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(CommandTimeout);
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    errors.Add(Loc.Format("LB881DE40", command));
                    continue;
                }

                var output = (await outputTask).Trim();
                var error = (await errorTask).Trim();
                if (process.ExitCode != 0)
                    errors.Add(Loc.Format("LC893DC1E", command, error, process.ExitCode));
                else if (output.Length > 0)
                    progress?.Report(output);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors.Add($"{command}: {ex.Message}");
            }
        }

        return errors;
    }
}
