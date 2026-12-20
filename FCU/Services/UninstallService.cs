using System.ComponentModel;
using System.Diagnostics;
using BCU.WinUI.Localization;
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
            return new UninstallResult(false, -1, Loc.Get("L3A8B42A8"));

        try
        {
            return await StartAndWaitAsync(command.Command, command.Arguments, silent, token);
        }
        catch (OperationCanceledException)
        {
            return new UninstallResult(false, -1, Loc.Get("L87B8A31F"));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // Пользователь отменил запрос UAC.
            return new UninstallResult(false, ex.NativeErrorCode, Loc.Get("L87B8A31F"));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 740)
        {
            // Требуются права администратора: пробуем запустить с повышением через shell.
            try
            {
                return await StartElevatedAndWaitAsync(command.Command, command.Arguments, token);
            }
            catch (Win32Exception ex2) when (ex2.NativeErrorCode == 1223)
            {
                return new UninstallResult(false, ex2.NativeErrorCode, Loc.Get("L87B8A31F"));
            }
            catch (Exception ex2)
            {
                return new UninstallResult(false, -1, Loc.Format("LD0D508D7", ex2.Message));
            }
        }
        catch (Exception ex)
        {
            return new UninstallResult(false, -1, Loc.Format("LD0D508D7", ex.Message));
        }
    }

    private static async Task<UninstallResult> StartAndWaitAsync(string fileName, string arguments, bool silent, CancellationToken token)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = silent
        };

        using var process = Process.Start(psi);
        if (process == null)
            return new UninstallResult(false, -1, Loc.Get("L9FA188ED"));

        await process.WaitForExitAsync(token);
        var code = process.ExitCode;
        return new UninstallResult(code == 0, code, code == 0
            ? Loc.Get("LE1661163")
            : Loc.Format("LE6E2DBEE", code));
    }

    private static async Task<UninstallResult> StartElevatedAndWaitAsync(string fileName, string arguments, CancellationToken token)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Normal
        };

        using var process = Process.Start(psi);
        if (process == null)
            return new UninstallResult(false, -1, Loc.Get("L9FA188ED"));

        await process.WaitForExitAsync(token);
        var code = process.ExitCode;
        return new UninstallResult(code == 0, code, code == 0
            ? Loc.Get("LE1661163")
            : Loc.Format("LE6E2DBEE", code));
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
        if (string.IsNullOrWhiteSpace(command)) return ("", "");

        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            if (end > 1)
                return (command[1..end], command[(end + 1)..].Trim());
        }

        // Команда удаления часто хранится без кавычек и с пробелами в пути
        // (например: C:\Program Files\App\uninstall.exe /S).
        // Сначала ищем самый длинный существующий путь к исполняемому файлу.
        for (var i = 0; i < command.Length; i++)
        {
            if (command[i] != ' ') continue;
            var candidate = command[..i].TrimEnd();
            if (HasExecutableExtension(candidate) && File.Exists(candidate))
                return (candidate, command[(i + 1)..].Trim());
        }

        if (File.Exists(command))
            return (command, "");

        // Фолбэк по расширению (для команд вроде msiexec.exe /x {GUID}, где exe в PATH).
        for (var i = 0; i < command.Length; i++)
        {
            if (command[i] != ' ') continue;
            var candidate = command[..i].TrimEnd();
            if (HasExecutableExtension(candidate))
                return (candidate, command[(i + 1)..].Trim());
        }

        var firstSpace = command.IndexOf(' ');
        return firstSpace < 0
            ? (command, "")
            : (command[..firstSpace], command[(firstSpace + 1)..].Trim());
    }

    private static bool HasExecutableExtension(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".com", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".msi", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<UninstallResult> RemoveStoreAppAsync(InstalledApp app, CancellationToken token)
    {
        try
        {
            var manager = new PackageManager();
            var deployment = await manager.RemovePackageAsync(app.Id);
            var text = deployment.ErrorText;
            return string.IsNullOrEmpty(text)
                ? new UninstallResult(true, 0, Loc.Get("L8E1501B9"))
                : new UninstallResult(false, deployment.ExtendedErrorCode?.HResult ?? -1, text);
        }
        catch (Exception ex)
        {
            return new UninstallResult(false, -1, ex.Message);
        }
    }
}
