using System.IO.Enumeration;
using System.Runtime.InteropServices;
using BCU.WinUI.Integration.Winapp2.Models;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace BCU.WinUI.Integration.Winapp2.Services;

/// <summary>
/// Двухфазная очистка по правилам Winapp2: сначала только сбор списка удаления,
/// затем собственно удаление файлов и ключей реестра.
/// Адаптация FluentCleaner.CleaningService без зависимостей от его настроек и ресурсов.
/// </summary>
public sealed class CleaningService
{
    private readonly PathExpander _expander = new();

    public Task<ScanResult> AnalyzeAsync(
        CleanerEntry entry,
        IReadOnlyList<string>? globalExclusions = null,
        IProgress<string>? progress = null,
        CancellationToken token = default)
        => Task.Run(() => Analyze(entry, globalExclusions, progress, token), token);

    public Task<(int Count, long Bytes)> CleanAsync(
        ScanResult result,
        IReadOnlyList<string>? globalExclusions = null,
        IReadOnlyList<string>? cookieDomainsToKeep = null,
        IProgress<string>? progress = null,
        CancellationToken token = default)
        => Task.Run(() => Clean(result, globalExclusions, cookieDomainsToKeep, progress, token), token);

    private ScanResult Analyze(
        CleanerEntry entry,
        IReadOnlyList<string>? globalExclusions,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var result = new ScanResult { Entry = entry };
        var fileExclusions = BuildFileExclusions(entry, globalExclusions);
        var registryExclusions = BuildRegistryExclusions(entry, globalExclusions);

        IProgress<string>? entryProgress = progress is null
            ? null
            : new PrefixedProgress(entry.Name, progress);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var fileKey in entry.FileKeys)
        {
            try
            {
                foreach (var file in FindFiles(fileKey, fileExclusions, entryProgress, token))
                {
                    if (!seen.Add(file)) continue;
                    var size = TryGetDeletableSize(file);
                    if (size < 0) continue;
                    result.FilesToDelete.Add(file);
                    result.FileSizes[file] = size;
                    result.TotalBytes += size;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { /* недоступный путь просто пропускается */ }
        }

        foreach (var regKey in entry.RegKeys)
        {
            try { result.RegistryToDelete.AddRange(FindRegistryItems(regKey, registryExclusions)); }
            catch { /* недоступный раздел просто пропускается */ }
        }

        return result;
    }

    private IEnumerable<string> FindFiles(
        FileKeyEntry fileKey,
        List<ExclusionRule> excluded,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var recurse = fileKey.Flag is FileKeyFlag.Recurse or FileKeyFlag.RemoveSelf;
        var patterns = fileKey.Pattern.Split(
            ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dir in _expander.ResolvePaths(fileKey.Path))
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in EnumerateFilesSafe(dir, patterns, excluded, recurse, progress, token))
                if (!IsExcluded(file, excluded) && !IsProtected(file))
                    yield return file;
        }
    }

    private static IEnumerable<string> EnumerateFilesSafe(
        string root,
        string[] patterns,
        List<ExclusionRule> excluded,
        bool recurse,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var scanRoot = root.TrimEnd('\\') + "\\";
        if (excluded.Any(rule => rule.Pattern is null &&
            scanRoot.StartsWith(rule.DirPrefix, StringComparison.OrdinalIgnoreCase)))
            yield break;

        progress?.Report(root);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in patterns)
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, pattern); }
            catch { files = []; }
            foreach (var file in files)
                if (seen.Add(file))
                    yield return file;
        }

        if (!recurse) yield break;

        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(root)
                .Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0);
        }
        catch { yield break; }

        foreach (var sub in directories)
        {
            token.ThrowIfCancellationRequested();
            foreach (var file in EnumerateFilesSafe(sub, patterns, excluded, true, progress, token))
                yield return file;
        }
    }

    private static IEnumerable<RegistryItemToDelete> FindRegistryItems(
        RegKeyEntry regKey,
        List<string> exclusions)
    {
        if (IsRegistryPathExcluded(regKey.KeyPath, exclusions))
            yield break;

        var (hive, subKey) = SplitHiveSubKey(regKey.KeyPath);
        using var root = RegistryHelpers.OpenHive(hive);
        if (root is null) yield break;
        using var key = root.OpenSubKey(subKey, writable: false);
        if (key is null) yield break;

        if (regKey.ValueName is not null)
        {
            if (key.GetValue(regKey.ValueName) is not null)
                yield return new RegistryItemToDelete
                {
                    KeyPath = regKey.KeyPath,
                    ValueName = regKey.ValueName
                };
        }
        else
        {
            yield return new RegistryItemToDelete { KeyPath = regKey.KeyPath };
        }
    }

    private (int Count, long Bytes) Clean(
        ScanResult result,
        IReadOnlyList<string>? globalExclusions,
        IReadOnlyList<string>? cookieDomainsToKeep,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var count = 0;
        long bytes = 0;
        var registryExclusions = BuildRegistryExclusions(result.Entry, globalExclusions);

        foreach (var file in result.FilesToDelete)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Список сохраняемых доменов заменяет удаление всего файла базы cookie:
                // CookieService либо чистит строки в известном хранилище, либо запрещает удаление.
                var cookies = CookieService.TryCleanProtectedStore(
                    file, cookieDomainsToKeep ?? []);
                if (cookies.Handled)
                {
                    if (cookies.Succeeded)
                    {
                        count += cookies.CookiesRemoved;
                        bytes += cookies.BytesFreed;
                        if (cookies.CookiesRemoved > 0)
                            progress?.Report(Loc.Format("L1214CE1C", cookies.CookiesRemoved, file));
                    }
                    continue;
                }

                var size = new FileInfo(file).Length;
                File.Delete(file);
                count++;
                bytes += size;
                progress?.Report(Loc.Format("LF9172B38", file));
            }
            catch { /* файл занят или уже удалён */ }
        }

        foreach (var regItem in result.RegistryToDelete)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (DeleteRegistryItem(regItem, registryExclusions))
                {
                    count++;
                    progress?.Report(Loc.Format("LE2B15193", regItem));
                }
            }
            catch { /* нет прав или раздел уже удалён */ }
        }

        foreach (var fileKey in result.Entry.FileKeys.Where(x => x.Flag == FileKeyFlag.RemoveSelf))
            foreach (var resolved in _expander.ResolvePaths(fileKey.Path))
                TryPruneEmptyDirs(resolved);

        if (result.FilesToDelete.Any(x => x.Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase)))
            SHUpdateRecycleBinIcon();

        return (count, bytes);
    }

    private static bool DeleteRegistryItem(
        RegistryItemToDelete item,
        List<string> exclusions)
    {
        var itemPath = NormalizeRegistryPath(item.KeyPath);
        if (IsRegistryPathExcluded(itemPath, exclusions))
            return false;

        var (hive, subKey) = SplitHiveSubKey(item.KeyPath);
        using var root = RegistryHelpers.OpenHive(hive);
        if (root is null) return false;

        if (item.ValueName is not null)
        {
            using var key = root.OpenSubKey(subKey, writable: true);
            if (key is null) return false;
            key.DeleteValue(item.ValueName, throwOnMissingValue: false);
            return true;
        }

        using (var key = root.OpenSubKey(subKey, writable: false))
            if (key is null) return false;

        var protectedKeys = exclusions
            .Where(path => IsSameOrChild(path, itemPath) && RegistryKeyExists(path))
            .ToList();

        if (protectedKeys.Count == 0)
        {
            var parentSubKey = Path.GetDirectoryName(subKey)?.Replace('/', '\\') ?? "";
            var keyName = Path.GetFileName(subKey);
            using var parent = root.OpenSubKey(parentSubKey, writable: true);
            if (parent is null) return false;
            parent.DeleteSubKeyTree(keyName, throwOnMissingSubKey: false);
            return true;
        }

        using var target = root.OpenSubKey(subKey, writable: true);
        if (target is null) return false;
        DeleteRegistryTreeExcept(target, itemPath, protectedKeys);
        return true;
    }

    private static void DeleteRegistryTreeExcept(
        RegistryKey key,
        string keyPath,
        List<string> exclusions)
    {
        foreach (var valueName in key.GetValueNames())
            key.DeleteValue(valueName, throwOnMissingValue: false);

        foreach (var subKeyName in key.GetSubKeyNames())
        {
            var childPath = keyPath + "\\" + subKeyName;
            if (IsRegistryPathExcluded(childPath, exclusions))
                continue;

            if (exclusions.Any(path => IsSameOrChild(path, childPath)))
            {
                using var child = key.OpenSubKey(subKeyName, writable: true);
                if (child is not null)
                    DeleteRegistryTreeExcept(child, childPath, exclusions);
            }
            else
            {
                key.DeleteSubKeyTree(subKeyName, throwOnMissingSubKey: false);
            }
        }
    }

    private static void TryPruneEmptyDirs(string path)
    {
        if (!Directory.Exists(path)) return;
        try
        {
            foreach (var sub in Directory.GetDirectories(path, "*", SearchOption.AllDirectories)
                                         .OrderByDescending(x => x.Length))
                if (Directory.GetFileSystemEntries(sub).Length == 0)
                    Directory.Delete(sub);

            if (Directory.GetFileSystemEntries(path).Length == 0)
                Directory.Delete(path);
        }
        catch { /* папка занята или недоступна */ }
    }

    private List<ExclusionRule> BuildFileExclusions(
        CleanerEntry entry,
        IReadOnlyList<string>? globalExclusions)
    {
        var rules = new List<ExclusionRule>();
        foreach (var exclusion in entry.ExcludeKeys)
            AddFileRule(exclusion, rules);

        if (globalExclusions is not null)
            foreach (var line in globalExclusions)
                AddFileRule(ExcludeKeyEntry.Parse(line), rules);

        return rules;
    }

    private void AddFileRule(ExcludeKeyEntry exclusion, List<ExclusionRule> rules)
    {
        if (exclusion.Type is ExcludeType.Reg) return;
        foreach (var path in _expander.ResolvePaths(exclusion.Path))
            rules.Add(new ExclusionRule(path.TrimEnd('\\') + "\\", exclusion.Pattern));
    }

    private static List<string> BuildRegistryExclusions(
        CleanerEntry entry,
        IReadOnlyList<string>? globalExclusions)
    {
        var paths = entry.ExcludeKeys
            .Where(x => x.Type == ExcludeType.Reg)
            .Select(x => NormalizeRegistryPath(x.Path))
            .Where(x => x.Length > 0)
            .ToList();

        if (globalExclusions is not null)
        {
            paths.AddRange(globalExclusions
                .Select(ExcludeKeyEntry.Parse)
                .Where(x => x.Type == ExcludeType.Reg)
                .Select(x => NormalizeRegistryPath(x.Path))
                .Where(x => x.Length > 0));
        }

        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsRegistryPathExcluded(string path, List<string> exclusions)
    {
        var normalized = NormalizeRegistryPath(path);
        return exclusions.Any(excluded => IsSameOrChild(normalized, excluded));
    }

    private static bool IsSameOrChild(string path, string parent) =>
        path.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);

    private static bool RegistryKeyExists(string path)
    {
        var (hive, subKey) = SplitHiveSubKey(path);
        using var root = RegistryHelpers.OpenHive(hive);
        using var key = root?.OpenSubKey(subKey, writable: false);
        return key is not null;
    }

    private static string NormalizeRegistryPath(string path)
    {
        var (hive, subKey) = SplitHiveSubKey(path.Trim().TrimEnd('\\'));
        hive = hive switch
        {
            "HKEY_CURRENT_USER" => "HKCU",
            "HKEY_LOCAL_MACHINE" => "HKLM",
            "HKEY_USERS" => "HKU",
            "HKEY_CURRENT_CONFIG" => "HKCC",
            "HKEY_CLASSES_ROOT" => "HKCR",
            _ => hive
        };
        return subKey.Length == 0 ? hive : hive + "\\" + subKey.Trim('\\');
    }

    private static long TryGetDeletableSize(string path)
    {
        const uint Delete = 0x00010000;
        const uint ShareAll = 0x7;
        const uint OpenExisting = 3;

        using var handle = CreateFileW(path, Delete, ShareAll,
            IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid) return -1;
        try { return new FileInfo(path).Length; }
        catch { return -1; }
    }

    private static bool IsExcluded(string path, List<ExclusionRule> rules)
    {
        foreach (var rule in rules)
            if (rule.Matches(path))
                return true;
        return false;
    }

    private static readonly string[] ProtectedSegments =
    {
        @"\IndexedDB\chrome-extension_",
    };

    public static IReadOnlyList<string> ProtectedPaths => ProtectedSegments;

    private static bool IsProtected(string path) =>
        ProtectedSegments.Any(x => path.Contains(x, StringComparison.OrdinalIgnoreCase));

    private static (string Hive, string SubKey) SplitHiveSubKey(string path)
    {
        var index = path.IndexOf('\\');
        return index < 0
            ? (path.ToUpperInvariant(), "")
            : (path[..index].ToUpperInvariant(), path[(index + 1)..]);
    }

    private readonly record struct ExclusionRule(string DirPrefix, string? Pattern)
    {
        public bool Matches(string filePath)
        {
            if (!filePath.StartsWith(DirPrefix, StringComparison.OrdinalIgnoreCase))
                return false;
            if (Pattern is null)
                return true;

            if (Pattern.Contains('*') || Pattern.Contains('?'))
            {
                var fileName = Path.GetFileName(filePath);
                return FileSystemName.MatchesSimpleExpression(Pattern, fileName, ignoreCase: true);
            }

            var relativePath = filePath[DirPrefix.Length..];
            return relativePath.Equals(Pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class PrefixedProgress(string prefix, IProgress<string> inner) : IProgress<string>
    {
        public void Report(string path) => inner.Report($"{prefix}  ›  {path}");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("shell32.dll")]
    private static extern void SHUpdateRecycleBinIcon();
}
