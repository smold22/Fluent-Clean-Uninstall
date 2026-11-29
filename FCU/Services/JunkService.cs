using System.Diagnostics;
using BCU.WinUI.Localization;
using System.IO.Compression;
using BCU.WinUI.Models;
using Microsoft.Win32;

namespace BCU.WinUI.Services;

/// <summary>
/// Conservative leftover scanner. It only reports candidates; deletion happens only for
/// entries the user explicitly checks, and never touches a folder that still has an
/// active uninstaller registry key.
/// </summary>
public sealed class JunkService
{
    /// <summary>
    /// Searches only for folders left by apps that have just been uninstalled.
    /// Folders with a still-existing uninstaller registry key are skipped.
    /// </summary>
    public async Task<List<JunkItem>> FindLeftoversAsync(
        IReadOnlyCollection<InstalledApp> apps,
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            progress?.Report(new LoadProgress(Loc.Get("LE8771115"), 20));
            var found = ScanAppFolders(apps, seen, token, skipInstalled: true, includeNested: true);
            progress?.Report(new LoadProgress(Loc.Get("L2B72FB65"), 70));
            found.AddRange(ScanAppFiles(apps, seen, token));
            progress?.Report(new LoadProgress(Loc.Get("L398C7D4F"), 100));
            return found.OrderByDescending(x => x.SizeBytes).ToList();
        }, token);
    }

    public async Task<List<JunkItem>> ScanAsync(
        IReadOnlyCollection<InstalledApp> apps,
        IProgress<LoadProgress>? progress = null,
        CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            var found = new List<JunkItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            progress?.Report(new LoadProgress(Loc.Get("LA0F24D5E"), 20));
            found.AddRange(ScanAppFolders(apps, seen, token, skipInstalled: false));

            progress?.Report(new LoadProgress(Loc.Get("L6F9C3E4B"), 70));
            foreach (var temp in new[]
            {
                Path.GetTempPath(),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
            })
            {
                token.ThrowIfCancellationRequested();
                if (!Directory.Exists(temp)) continue;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.TopDirectoryOnly).Take(300))
                    {
                        var info = new FileInfo(file);
                        if (DateTime.Now - info.LastWriteTime < TimeSpan.FromDays(7)) continue;
                        if (!seen.Add(file)) continue;
                        found.Add(new JunkItem
                        {
                            Path = file,
                            Name = info.Name,
                            Reason = Loc.Get("L9F15690F"),
                            SizeBytes = info.Length
                        });
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine($"Temp scan skipped: {ex.Message}");
                }
            }

            progress?.Report(new LoadProgress(Loc.Get("L398C7D4F"), 100));
            return found.OrderByDescending(x => x.SizeBytes).ToList();
        }, token);
    }

    public async Task<(int Deleted, List<string> Errors)> CleanAsync(
        IEnumerable<JunkItem> items,
        CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            var deleted = 0;
            var errors = new List<string>();
            foreach (var item in items.Where(x => x.IsSelected))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (Directory.Exists(item.Path) && !HasUninstallKey(item.Path))
                    {
                        Directory.Delete(item.Path, true);
                        deleted++;
                    }
                    else if (File.Exists(item.Path))
                    {
                        File.Delete(item.Path);
                        deleted++;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{item.Path}: {ex.Message}");
                }
            }
            return (deleted, errors);
        }, token);
    }

    /// <summary>Copies selected leftovers into a zip archive before they are deleted.</summary>
    public async Task<(int Count, List<string> Errors)> BackupAsync(
        IEnumerable<JunkItem> items,
        string archivePath,
        IProgress<string>? progress = null,
        CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            var count = 0;
            var errors = new List<string>();
            using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);

            foreach (var item in items.Where(x => x.IsSelected))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    progress?.Report(Loc.Format("LBC3BCD41", item.Name));

                    if (Directory.Exists(item.Path))
                    {
                        var parent = Path.GetDirectoryName(item.Path.TrimEnd(Path.DirectorySeparatorChar));
                        if (string.IsNullOrEmpty(parent)) continue;
                        foreach (var file in Directory.EnumerateFiles(item.Path, "*", SearchOption.AllDirectories).Take(20000))
                        {
                            var entryName = Path.GetRelativePath(parent, file).Replace('\\', '/');
                            archive.CreateEntryFromFile(file, entryName, CompressionLevel.Fastest);
                            count++;
                        }
                    }
                    else if (File.Exists(item.Path))
                    {
                        archive.CreateEntryFromFile(item.Path, Path.GetFileName(item.Path), CompressionLevel.Fastest);
                        count++;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{item.Path}: {ex.Message}");
                }
            }

            return (count, errors);
        }, token);
    }

    private static string[] GetScanRoots() =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Low")
    ];

    private static List<JunkItem> ScanAppFolders(
        IEnumerable<InstalledApp> apps,
        HashSet<string> seen,
        CancellationToken token,
        bool skipInstalled,
        bool includeNested = false)
    {
        var found = new List<JunkItem>();

        foreach (var app in apps)
        {
            token.ThrowIfCancellationRequested();
            var normal = Normalize(app.Name);
            if (normal.Length < 3) continue;

            foreach (var root in GetScanRoots())
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (var dir in Directory.EnumerateDirectories(root))
                    {
                        AddFolderCandidate(dir, app, normal, seen, skipInstalled, found, token);
                        if (!includeNested) continue;

                        // Many apps store data as %AppData%\Publisher\AppName.
                        try
                        {
                            foreach (var nested in Directory.EnumerateDirectories(dir))
                                AddFolderCandidate(nested, app, normal, seen, skipInstalled, found, token);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            Debug.WriteLine($"Nested scan skipped {dir}: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine($"Junk scan skipped {root}: {ex.Message}");
                }
            }
        }
        return found;
    }

    private static void AddFolderCandidate(
        string path, InstalledApp app, string normal, HashSet<string> seen,
        bool skipInstalled, List<JunkItem> found, CancellationToken token)
    {
        var name = Path.GetFileName(path);
        if (!FuzzyMatch(Normalize(name), normal)) return;
        if (!seen.Add(path)) return;
        if (IsOwnFolder(path)) return;
        if (skipInstalled && HasUninstallKey(path)) return;

        found.Add(new JunkItem
        {
            Path = path,
            Name = name,
            Reason = Loc.Format("L5BA6DCF7", app.Name),
            SizeBytes = SafeFolderSize(path, token),
            // Only exact name matches are pre-checked; similar folders need a human look.
            IsSelected = ExactName(name, app.Name)
        });
    }

    private static List<JunkItem> ScanAppFiles(
        IEnumerable<InstalledApp> apps, HashSet<string> seen, CancellationToken token)
    {
        var found = new List<JunkItem>();

        foreach (var app in apps)
        {
            token.ThrowIfCancellationRequested();
            var normal = Normalize(app.Name);
            if (normal.Length < 4) continue;

            foreach (var root in GetScanRoots())
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly).Take(400))
                    {
                        var name = Path.GetFileNameWithoutExtension(file);
                        if (!FuzzyMatch(Normalize(name), normal)) continue;
                        if (!seen.Add(file)) continue;
                        // Never offer FCU's own settings, logs or caches for deletion.
                        if (Normalize(name) == "fcu") continue;

                        found.Add(new JunkItem
                        {
                            Path = file,
                            Name = Path.GetFileName(file),
                            Reason = Loc.Format("LB089D045", app.Name),
                            SizeBytes = SafeFileSize(file),
                            IsSelected = ExactName(name, app.Name)
                        });
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine($"File scan skipped {root}: {ex.Message}");
                }
            }
        }
        return found;
    }

    private static long SafeFileSize(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    private static bool ExactName(string candidate, string appName) =>
        string.Equals(candidate.Trim(), appName.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Checks whether the app's own uninstall registry entry still exists.
    /// Used to include uninstalls whose exit code is non-zero but which actually removed the entry.
    /// </summary>
    public static bool RegistryKeyStillExists(InstalledApp app)
    {
        if (app.Source == AppSource.Store) return false;

        var parts = (app.RegistryPath ?? "").Split('\\');
        if (parts.Length >= 4)
        {
            RegistryHive? hive = parts[0].Equals("HKLM", StringComparison.OrdinalIgnoreCase)
                ? RegistryHive.LocalMachine
                : parts[0].Equals("HKCU", StringComparison.OrdinalIgnoreCase)
                    ? RegistryHive.CurrentUser
                    : null;
            var view = parts[1].Equals("Registry32", StringComparison.OrdinalIgnoreCase)
                ? RegistryView.Registry32
                : RegistryView.Registry64;
            var subKey = string.Join('\\', parts.Skip(2));

            if (hive is not null && !string.IsNullOrWhiteSpace(subKey))
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive.Value, view);
                    return baseKey.OpenSubKey(subKey) != null;
                }
                catch { /* fall through to the name-based lookup */ }
            }
        }

        if (string.IsNullOrWhiteSpace(app.RegistryKeyName)) return false;
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        foreach (var path in new[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var root = baseKey.OpenSubKey(path);
                if (root?.OpenSubKey(app.RegistryKeyName) != null) return true;
            }
            catch { /* keep looking */ }
        }
        return false;
    }

    private static bool HasUninstallKey(string folderPath)
    {
        var name = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar));
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
        using (var root = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
        {
            if (root == null) continue;
            foreach (var sub in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(sub);
                var location = key?.GetValue("InstallLocation")?.ToString() ?? "";
                if (string.Equals(location.TrimEnd('\\'), folderPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(name) && location.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static string Normalize(string value)
    {
        var chars = value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray();
        return new string(chars);
    }

    private static bool FuzzyMatch(string candidate, string appName)
    {
        if (candidate.Length < 4 || appName.Length < 4) return false;

        // Very short names such as "FCU" must not match every app starting with them.
        var shorter = Math.Min(candidate.Length, appName.Length);
        var longer = Math.Max(candidate.Length, appName.Length);
        var contained = candidate.Contains(appName) || appName.Contains(candidate);
        if (contained && shorter >= 6 && (double)shorter / longer >= 0.5) return true;

        return candidate.Length > 6 && appName.Length > 6 &&
               candidate[..6].Equals(appName[..6], StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOwnFolder(string path)
    {
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FCU"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FCU"),
            AppContext.BaseDirectory
        };
        return candidates
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Any(x => string.Equals(full, Path.GetFullPath(x).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase));
    }

    private static long SafeFolderSize(string path, CancellationToken token)
    {
        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Take(5000))
            {
                token.ThrowIfCancellationRequested();
                total += new FileInfo(file).Length;
            }
        }
        catch { /* report partial size */ }
        return total;
    }
}
