using System.Diagnostics;
using BCU.WinUI.Localization;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32.SafeHandles;
using BCU.WinUI.Models;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace BCU.WinUI.Services;

public sealed record LoadProgress(string Message, int Percent);

/// <summary>
/// Reads installed applications from the same places the original BCU uses:
/// uninstall registry keys for desktop programs and the package manager for Store apps.
/// The scan is read-only until an uninstall is explicitly requested.
/// </summary>
public sealed class InstalledAppsService
{
    private static readonly string[] UninstallPaths =
    {
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    };

    public async Task<List<InstalledApp>> LoadAsync(
        bool includeStoreApps,
        bool includeSystemComponents,
        bool measureFolders,
        IProgress<LoadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var result = new List<InstalledApp>();
        progress?.Report(new LoadProgress(Loc.Get("L6E3E5ED2"), 10));
        var registryApps = await Task.Run(() => ReadRegistry(includeSystemComponents, measureFolders, cancellationToken), cancellationToken);
        result.AddRange(registryApps);

        if (includeStoreApps)
        {
            progress?.Report(new LoadProgress(Loc.Get("L018C396F"), 65));
            try
            {
                result.AddRange(await ReadStoreAppsAsync(cancellationToken));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Store app scan failed: {ex}");
            }
        }

        progress?.Report(new LoadProgress(Loc.Get("L561E5EA4"), 95));
        result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        progress?.Report(new LoadProgress(Loc.Get("L398C7D4F"), 100));
        return result;
    }

    private static List<InstalledApp> ReadRegistry(bool includeSystemComponents, bool measureFolders, CancellationToken token)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var apps = new List<InstalledApp>();

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                foreach (var path in UninstallPaths)
                {
                    token.ThrowIfCancellationRequested();
                    using var root = baseKey.OpenSubKey(path);
                    if (root == null) continue;

                    foreach (var keyName in root.GetSubKeyNames())
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            using var key = root.OpenSubKey(keyName);
                            if (key == null) continue;

                            var name = GetString(key, "DisplayName");
                            if (string.IsNullOrWhiteSpace(name)) continue;

                            // Updates and "language packs" are not applications.
                            if (!string.IsNullOrEmpty(GetString(key, "ParentKeyName")) ||
                                GetString(key, "ReleaseType") is { } release &&
                                release.Equals("Update", StringComparison.OrdinalIgnoreCase))
                                continue;

                            var uninstall = GetString(key, "UninstallString");
                            var system = GetInt(key, "SystemComponent") == 1;
                            if (!includeSystemComponents && system) continue;

                            var id = $"{(hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU")}\\{view}\\{path}\\{keyName}";
                            if (!seen.Add(id)) continue;

                            var icon = Expand(GetString(key, "DisplayIcon"));
                            var comma = icon.IndexOf(',');
                            if (comma > 0) icon = icon[..comma];

                            // Many uninstall keys omit InstallLocation but contain the app
                            // folder inside UninstallString or DisplayIcon.
                            var location = ResolveInstallLocation(
                                GetString(key, "InstallLocation"), uninstall, icon, keyName);

                            var app = new InstalledApp
                            {
                                Id = id,
                                Source = AppSource.Registry,
                                Name = name.Trim(),
                                Publisher = GetString(key, "Publisher"),
                                Version = GetString(key, "DisplayVersion"),
                                InstallDate = ResolveInstallDate(GetString(key, "InstallDate"), key, location, uninstall),
                                InstallLocation = location,
                                UninstallString = uninstall,
                                QuietUninstallString = GetString(key, "QuietUninstallString"),
                                ModifyString = GetString(key, "ModifyPath"),
                                IconPath = icon,
                                HelpLink = GetString(key, "HelpLink"),
                                AboutLink = GetString(key, "URLInfoAbout"),
                                RegistryKeyName = keyName,
                                RegistryPath = id,
                                IsSystemComponent = system,
                                Is64Bit = view == RegistryView.Registry64,
                                Kind = DetectKind(uninstall),
                                EstimatedSizeBytes = GetInt(key, "EstimatedSize") * 1024L,
                                IsProtected = GetString(key, "NoRemove") == "1"
                            };

                            var appKey = $"{app.Name}|{app.Publisher}|{app.UninstallString}";
                            if (!seenApps.Add(appKey)) continue;

                            if (app.EstimatedSizeBytes <= 0 && measureFolders && Directory.Exists(location))
                                app.EstimatedSizeBytes = FolderSize(location, token);

                            apps.Add(app);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                        {
                            Debug.WriteLine($"Skipping {keyName}: {ex.Message}");
                        }
                    }
                }
            }
        }

        return apps;
    }

    private static async Task<List<InstalledApp>> ReadStoreAppsAsync(CancellationToken token)
    {
        var manager = new PackageManager();
        var apps = new List<InstalledApp>();

        foreach (var package in manager.FindPackagesForUser(string.Empty))
        {
            token.ThrowIfCancellationRequested();
            if (package.IsFramework || package.IsResourcePackage) continue;

            var id = package.Id;
            var location = "";
            var logo = "";
            var installedDate = "";
            try
            {
                location = package.InstalledLocation?.Path ?? "";
                logo = package.Logo?.AbsolutePath ?? "";
                installedDate = package.InstalledDate.ToString("d.MM.yyyy", CultureInfo.InvariantCulture);
            }
            catch { /* some system packages deny access to their folders */ }

            apps.Add(new InstalledApp
            {
                Id = id.FullName,
                Source = AppSource.Store,
                Name = ResolveStoreName(package.DisplayName, id.Name, location),
                Publisher = string.IsNullOrWhiteSpace(package.PublisherDisplayName)
                    ? id.Publisher
                    : package.PublisherDisplayName,
                Version = $"{id.Version.Major}.{id.Version.Minor}.{id.Version.Build}.{id.Version.Revision}",
                InstallDate = installedDate,
                InstallLocation = location,
                IconPath = logo,
                Kind = UninstallerKind.Store,
                Is64Bit = true,
                IsProtected = package.IsBundle
            });
        }

        await Task.Run(() =>
        {
            foreach (var app in apps)
            {
                token.ThrowIfCancellationRequested();
                if (app.EstimatedSizeBytes <= 0 && Directory.Exists(app.InstallLocation))
                    app.EstimatedSizeBytes = FolderSize(app.InstallLocation, token);
            }
        }, token);

        return apps;
    }

    /// <summary>
    /// System components (for example FilePicker) may have an empty DisplayName and a GUID
    /// instead of a readable package name. Use their SystemApps folder to produce a name.
    /// </summary>
    private static string ResolveStoreName(string? displayName, string packageName, string installLocation)
    {
        var display = displayName?.Trim() ?? "";
        if (display.Length > 0 &&
            !display.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            return display;

        var name = packageName;
        var folder = Path.GetFileName(installLocation.TrimEnd('\\', '/'));
        var separator = folder.IndexOf('_');
        if (separator > 0) folder = folder[..separator];

        if (Guid.TryParse(name, out _) || string.IsNullOrWhiteSpace(name))
        {
            if (!string.IsNullOrWhiteSpace(folder)) name = folder;
        }

        const string prefix = "Microsoft.Windows.";
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            name = name[prefix.Length..];

        return name.Length > 0 ? name : Loc.Get("LAF084217");
    }

    /// <summary>
    /// Many uninstall keys omit InstallLocation, but the app folder can be recovered from
    /// UninstallString or DisplayIcon. This lets the size be measured instead of showing "—".
    /// </summary>
    private static string ResolveInstallLocation(
        string? registryLocation, string uninstallString, string iconPath, string keyName)
    {
        var location = Expand(registryLocation);
        if (Directory.Exists(location)) return location;

        foreach (var command in new[] { uninstallString, iconPath })
        {
            var path = FirstPathToken(command);
            if (!Path.IsPathRooted(path)) continue;

            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir) || IsGenericFolder(dir)) continue;
            if (string.Equals(dir.TrimEnd('\\', '/'), Path.GetPathRoot(dir)?.TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase)) continue;
            return dir;
        }

        var keyFolder = Path.GetInvalidFileNameChars()
            .Aggregate(keyName.Trim(), (current, c) => current.Replace(c, ' ')).Trim();
        if (keyFolder.Length > 2 && !Guid.TryParse(keyName, out _))
        {
            foreach (var root in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            })
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    var match = Directory.EnumerateDirectories(root).FirstOrDefault(x =>
                        string.Equals(Path.GetFileName(x), keyFolder, StringComparison.OrdinalIgnoreCase));
                    if (match != null) return match;
                }
                catch { /* root may be inaccessible */ }
            }
        }

        return location;
    }

    private static string FirstPathToken(string command)
    {
        var value = command.Trim();
        if (value.Length == 0) return "";
        if (value[0] == '"')
        {
            var end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : value.Trim('"');
        }

        // Unquoted paths often contain spaces ("C:\Program Files\App\uninstall.exe").
        // Prefer the shortest prefix that ends with .exe and actually exists.
        var exeEnd = value.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeEnd >= 0)
        {
            var exe = value[..(exeEnd + 4)].Trim();
            if (File.Exists(exe)) return exe;
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsWhiteSpace(value[i])) continue;
            var prefix = value[..i];
            if (File.Exists(prefix)) return prefix;
        }

        return value;
    }

    private static bool IsGenericFolder(string directory)
    {
        var lower = directory.TrimEnd('\\', '/').ToLowerInvariant();
        if (lower.Contains("\\windows\\") || lower.Contains("\\system32") ||
            lower.Contains("\\syswow64") || lower.Contains("\\package cache") ||
            lower.Contains("\\installer") || lower.Contains("\\common files") ||
            lower.Contains("\\difx") || lower.Contains("clicktorun"))
            return true;

        var leaf = Path.GetFileName(lower);
        return leaf is "installer" or "windows" or "system32" or "syswow64"
            or "common files" or "temp" or "package cache";
    }

    private static UninstallerKind DetectKind(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return UninstallerKind.Unknown;
        if (command.Contains("msiexec", StringComparison.OrdinalIgnoreCase)) return UninstallerKind.Msi;
        if (command.Contains("unins000", StringComparison.OrdinalIgnoreCase) ||
            command.Contains("InnoSetup", StringComparison.OrdinalIgnoreCase)) return UninstallerKind.InnoSetup;
        if (command.Contains("uninstall.exe", StringComparison.OrdinalIgnoreCase)) return UninstallerKind.Nsis;
        return UninstallerKind.Unknown;
    }

    private static string GetString(RegistryKey key, string name) =>
        key.GetValue(name) is string s ? s : key.GetValue(name)?.ToString() ?? "";

    private static int GetInt(RegistryKey key, string name) =>
        key.GetValue(name) is int i ? i : 0;

    private static string Expand(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));

    private static string ResolveInstallDate(
        string registryValue, RegistryKey key, string location, string uninstallString)
    {
        var date = FormatDate(registryValue);
        if (date.Length > 0) return date;

        // Keys without InstallDate still carry the registration timestamp.
        var keyDate = RegistryKeyLastWriteTime(key);
        if (keyDate is { Year: >= 1990 } keyTime)
            return keyTime.ToString("d.MM.yyyy", CultureInfo.InvariantCulture);

        if (Directory.Exists(location))
        {
            var created = Directory.GetCreationTime(location);
            if (created.Year >= 1990)
                return created.ToString("d.MM.yyyy", CultureInfo.InvariantCulture);
        }

        var executable = FirstPathToken(uninstallString);
        if (File.Exists(executable))
        {
            var created = File.GetCreationTime(executable);
            if (created.Year >= 1990)
                return created.ToString("d.MM.yyyy", CultureInfo.InvariantCulture);
        }

        return "";
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegQueryInfoKeyW")]
    private static extern int RegQueryInfoKey(
        SafeRegistryHandle hKey,
        StringBuilder? lpClass,
        out int lpcchClass,
        IntPtr lpReserved,
        out int lpcSubKeys,
        out int lpcbMaxSubKeyLen,
        out int lpcbMaxClassLen,
        out int lpcValues,
        out int lpcbMaxValueNameLen,
        out int lpcbMaxValueLen,
        out int lpcbSecurityDescriptor,
        out long lpftLastWriteTime);

    private static DateTime? RegistryKeyLastWriteTime(RegistryKey key)
    {
        try
        {
            var result = RegQueryInfoKey(key.Handle, null, out _, IntPtr.Zero,
                out _, out _, out _, out _, out _, out _, out _, out var fileTime);
            return result == 0 && fileTime > 0 ? DateTime.FromFileTime(fileTime) : null;
        }
        catch
        {
            return null;
        }
    }

    private static string FormatDate(string? value) =>
        value is { Length: 8 } && int.TryParse(value[..4], out var y) && y is >= 1 and <= 9999 &&
        int.TryParse(value[4..6], out var m) && int.TryParse(value[6..], out var d) && m is >= 1 and <= 12 && d is >= 1 and <= 31
            ? new DateTime(y, m, d).ToString("d.MM.yyyy", CultureInfo.InvariantCulture)
            : "";

    private static long FolderSize(string path, CancellationToken token)
    {
        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Take(50000))
            {
                token.ThrowIfCancellationRequested();
                total += new FileInfo(file).Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Partial size is better than none.
        }
        return total;
    }
}
