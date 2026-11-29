using System.Diagnostics;
using BCU.WinUI.Models;
using Microsoft.Win32;

namespace BCU.WinUI.Services;

/// <summary>Reads, toggles, creates, runs and removes autostart entries from Run keys and Startup folders.</summary>
public sealed class StartupService
{
    public const string RunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOncePath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string WowRunPath = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRun = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedRun32 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    private const string DisabledSuffix = ".disabled";

    private static readonly string[] RunPaths = { RunPath, RunOncePath, WowRunPath };

    public List<StartupItem> Load()
    {
        var result = new List<StartupItem>();

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        foreach (var path in RunPaths)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(path);
                if (key == null) continue;

                foreach (var valueName in key.GetValueNames())
                {
                    var command = key.GetValue(valueName)?.ToString();
                    if (string.IsNullOrWhiteSpace(command)) continue;
                    result.Add(new StartupItem
                    {
                        Name = valueName,
                        Command = command,
                        Source = $"{(hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM")} \\ {path}",
                        RegistryPath = path,
                        RegistryValue = valueName,
                        RegistryHive = hive,
                        RegistryView = view,
                        IsEnabled = IsEnabledValue(hive, view, path, valueName),
                        IsRegistry = true
                    });
                }
            }
            catch { /* inaccessible key */ }
        }

        foreach (var (folder, source) in new[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Папка автозагрузки"),
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Общая папка автозагрузки")
        })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var disabled = file.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);
                var displayPath = disabled ? file[..^DisabledSuffix.Length] : file;
                result.Add(new StartupItem
                {
                    Name = Path.GetFileNameWithoutExtension(displayPath),
                    Command = displayPath,
                    Source = source,
                    FilePath = file,
                    IsEnabled = !disabled
                });
            }
        }

        return result.DistinctBy(x => x.Name + x.Command).OrderBy(x => x.Name).ToList();
    }

    public string? Toggle(StartupItem item, bool enabled)
    {
        try
        {
            if (item.IsRegistry)
            {
                var path = item.RegistryPath.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase)
                    ? ApprovedRun32 : ApprovedRun;
                using var baseKey = RegistryKey.OpenBaseKey(item.RegistryHive, item.RegistryView);
                using var key = baseKey.CreateSubKey(path, true);
                if (key == null) return "Не удалось открыть хранилище состояния автозагрузки.";
                byte[] state = enabled
                    ? [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]
                    : [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
                key.SetValue(item.RegistryValue, state, RegistryValueKind.Binary);
            }
            else
            {
                if (enabled && item.FilePath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    var restored = item.FilePath[..^DisabledSuffix.Length];
                    File.Move(item.FilePath, restored, true);
                    item.FilePath = restored;
                }
                else if (!enabled && !item.FilePath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    var disabledPath = item.FilePath + DisabledSuffix;
                    File.Move(item.FilePath, disabledPath, true);
                    item.FilePath = disabledPath;
                }
                item.Command = item.FilePath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                    ? item.FilePath[..^DisabledSuffix.Length] : item.FilePath;
            }

            item.IsEnabled = enabled;
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? Create(string name, string command, bool allUsers)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command))
            return "Укажите название и команду.";

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(
                allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(RunPath, true);
            key?.SetValue(name.Trim(), command.Trim(), RegistryValueKind.String);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? Remove(StartupItem item)
    {
        try
        {
            if (item.IsRegistry)
            {
                if (!item.IsEnabled)
                {
                    var path = item.RegistryPath.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase)
                        ? ApprovedRun32 : ApprovedRun;
                    using var stateBase = RegistryKey.OpenBaseKey(item.RegistryHive, item.RegistryView);
                    using var stateKey = stateBase.OpenSubKey(path, true);
                    stateKey?.DeleteValue(item.RegistryValue, false);
                }

                using var baseKey = RegistryKey.OpenBaseKey(item.RegistryHive, item.RegistryView);
                using var key = baseKey.OpenSubKey(item.RegistryPath, true);
                key?.DeleteValue(item.RegistryValue, false);
            }
            else if (File.Exists(item.FilePath))
            {
                File.Delete(item.FilePath);
            }
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public string? Run(StartupItem item)
    {
        try
        {
            var command = item.Command.Trim();
            string exe;
            string args;
            if (command.StartsWith('"'))
            {
                var end = command.IndexOf('"', 1);
                exe = end > 1 ? command[1..end] : command;
                args = end > 1 ? command[(end + 1)..].Trim() : "";
            }
            else
            {
                var split = command.IndexOf(' ');
                exe = split < 0 ? command : command[..split];
                args = split < 0 ? "" : command[(split + 1)..].Trim();
            }

            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static bool IsEnabledValue(RegistryHive hive, RegistryView view, string runPath, string valueName)
    {
        try
        {
            var path = runPath.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase)
                ? ApprovedRun32 : ApprovedRun;
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(path);
            if (key?.GetValue(valueName) is not byte[] data || data.Length == 0) return true;
            return data[0] != 3;
        }
        catch { return true; }
    }
}
