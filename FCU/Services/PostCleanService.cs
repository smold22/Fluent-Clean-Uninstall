using System.Diagnostics;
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
            progress?.Report($"Задача после очистки {i + 1}/{list.Count}: {command}");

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
                    ?? throw new InvalidOperationException("Не удалось запустить cmd.exe.");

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
                    errors.Add($"{command}: превышено время ожидания 30 с");
                    continue;
                }

                var output = (await outputTask).Trim();
                var error = (await errorTask).Trim();
                if (process.ExitCode != 0)
                    errors.Add($"{command}: {error} (код {process.ExitCode})");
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
