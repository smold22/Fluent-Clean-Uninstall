using System.Diagnostics;
using System.Text.RegularExpressions;
using BCU.WinUI.Models;
using Windows.Management.Deployment;

namespace BCU.WinUI.Services;

public sealed record UninstallResult(bool Success, int ExitCode, string Message);

/// <summary>Starts the program's own uninstaller. Nothing is deleted by this app itself.</summary>
public sealed class UninstallService
{
    public async Task<UninstallResult> UninstallAsync(InstalledApp app, bool silent, CancellationToken token = default)
    {
        if (app.Source == AppSource.Store)
            return await RemoveStoreAppAsync(app, token);

        var command = BuildCommand(app, silent);
        if (string.IsNullOrWhiteSpace(command.Command))
            return new UninstallResult(false, -1, "Для этой программы не найдена команда удаления.");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = command.Command,
                Arguments = command.Arguments,
                UseShellExecute = false,
                CreateNoWindow = silent
            };

            using var process = Process.Start(psi);
            if (process == null)
                return new UninstallResult(false, -1, "Не удалось запустить деинсталлятор.");

            await process.WaitForExitAsync(token);
            var code = process.ExitCode;
            return new UninstallResult(code == 0, code, code == 0
                ? "Программа удалена. Перезагрузите компьютер, чтобы завершить очистку."
                : $"Деинсталлятор завершился с кодом {code}.");
        }
        catch (OperationCanceledException)
        {
            return new UninstallResult(false, -1, "Удаление отменено.");
        }
        catch (Exception ex)
        {
            return new UninstallResult(false, -1, $"Ошибка запуска: {ex.Message}");
        }
    }

    public void Modify(InstalledApp app)
    {
        var command = app.ModifyString;
        if (string.IsNullOrWhiteSpace(command)) command = app.UninstallString;
        if (string.IsNullOrWhiteSpace(command)) return;

        var (exe, args) = SplitCommand(command);
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
    }

    private static (string Command, string Arguments) BuildCommand(InstalledApp app, bool silent)
    {
        var command = silent && !string.IsNullOrWhiteSpace(app.QuietUninstallString)
            ? app.QuietUninstallString
            : app.UninstallString;

        if (string.IsNullOrWhiteSpace(command)) return ("", "");

        if (app.Kind == UninstallerKind.Msi && silent)
        {
            var guidMatch = Regex.Match(command, @"\{[0-9A-Fa-f]{8}-([0-9A-Fa-f]{4}-){3}[0-9A-Fa-f]{12}\}");
            var guid = guidMatch.Success ? guidMatch.Value : "";
            return ("msiexec.exe", $"/x {guid} /qn /norestart");
        }

        var (exe, args) = SplitCommand(command);
        if (!silent) return (exe, args);

        return app.Kind switch
        {
            UninstallerKind.InnoSetup => (exe, $"{args} /VERYSILENT /NORESTART".Trim()),
            UninstallerKind.Nsis => (exe, $"{args} /S".Trim()),
            _ => (exe, args)
        };
    }

    private static (string Command, string Arguments) SplitCommand(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            if (end > 1)
                return (command[1..end], command[(end + 1)..].Trim());
        }

        var firstSpace = command.IndexOf(' ');
        return firstSpace < 0
            ? (command, "")
            : (command[..firstSpace], command[(firstSpace + 1)..].Trim());
    }

    private static async Task<UninstallResult> RemoveStoreAppAsync(InstalledApp app, CancellationToken token)
    {
        try
        {
            var manager = new PackageManager();
            var deployment = await manager.RemovePackageAsync(app.Id);
            var text = deployment.ErrorText;
            return string.IsNullOrEmpty(text)
                ? new UninstallResult(true, 0, "Приложение Microsoft Store удалено.")
                : new UninstallResult(false, deployment.ExtendedErrorCode?.HResult ?? -1, text);
        }
        catch (Exception ex)
        {
            return new UninstallResult(false, -1, ex.Message);
        }
    }
}
