using System.Diagnostics;
using BCU.WinUI.Localization;
using System.Globalization;

namespace BCU.WinUI.Services;

/// <summary>
/// Управление задачей планировщика Windows для автоматической очистки.
/// Задача запускает этот же исполняемый файл с ключами --scheduled [--shutdown].
/// </summary>
public static class SchedulerService
{
    public const string TaskName = "FCU AutoClean";

    public static string FrequencyCommand =>
        $"\"{Environment.ProcessPath}\" --scheduled" +
        (App.State.Settings.Current.ModernSchedulerShutdownAfter ? " --shutdown" : "");

    public static async Task<bool> ExistsAsync()
    {
        var (exit, _) = await RunAsync("/Query", "/TN", TaskName);
        return exit == 0;
    }

    public static async Task<(int Exit, string Output)> InstallAsync()
    {
        var settings = App.State.Settings.Current;
        var time = settings.ModernSchedulerTime.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

        var arguments = new List<string> { "/Create", "/TN", TaskName, "/TR", FrequencyCommand };
        switch (settings.ModernSchedulerFrequency)
        {
            case "Weekly":
                arguments.AddRange(["/SC", "WEEKLY", "/D", "MON", "/ST", time]);
                break;
            case "Logon":
                arguments.AddRange(["/SC", "ONLOGON"]);
                break;
            default:
                arguments.AddRange(["/SC", "DAILY", "/ST", time]);
                break;
        }
        arguments.Add("/F");
        return await RunAsync([.. arguments]);
    }

    public static async Task<(int Exit, string Output)> RemoveAsync() =>
        await RunAsync("/Delete", "/TN", TaskName, "/F");

    private static async Task<(int Exit, string Output)> RunAsync(params string[] arguments)
    {
        try
        {
            var info = new ProcessStartInfo("schtasks.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in arguments)
                info.ArgumentList.Add(argument);

            using var process = Process.Start(info)
                ?? throw new InvalidOperationException(Loc.Get("L549894DB"));
            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var message = string.Join("\n", new[] { output.Trim(), error.Trim() }
                .Where(x => x.Length > 0));
            return (process.ExitCode, message);
        }
        catch (Exception ex)
        {
            return (1, ex.Message);
        }
    }
}
