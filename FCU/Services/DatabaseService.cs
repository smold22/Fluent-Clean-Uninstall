using System.Text;

namespace BCU.WinUI.Services;

/// <summary>
/// Управление базами правил Winapp2/Winapp3: локальные пути, скачивание,
/// обновление и пользовательский файл. Базы лежат в AppData, встроенная
/// копия Winapp2.ini остаётся неизменной и сохраняет атрибуцию CC BY-SA.
/// </summary>
public sealed class DatabaseService
{
    public const string Winapp2Url = "https://raw.githubusercontent.com/smold22/Fluent-Clean-Uninstall/main/FCU/Resources/Winapp2.ini";
    public const string Winapp3Url = "https://raw.githubusercontent.com/MoscaDotTo/Winapp2/master/Winapp3/Winapp3.ini";

    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FCU");

    public static string BundledWinapp2Path
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "Resources", "Winapp2.ini");
            return File.Exists(local) ? local : Path.Combine(AppContext.BaseDirectory, "Winapp2.ini");
        }
    }

    public static string UserWinapp2Path => Path.Combine(ConfigDir, "Winapp2.ini");
    public static string Winapp3Path => Path.Combine(ConfigDir, "Winapp3.ini");

    /// <summary>Активные базы в порядке приоритета: поздние правила перекрывают ранние.</summary>
    public static IReadOnlyList<string> ResolvePaths(AppSettings settings)
    {
        var paths = new List<string>();
        if (settings.EnableWinapp2)
        {
            if (File.Exists(UserWinapp2Path)) paths.Add(UserWinapp2Path);
            else if (File.Exists(BundledWinapp2Path)) paths.Add(BundledWinapp2Path);
        }
        if (settings.EnableWinapp3 && File.Exists(Winapp3Path)) paths.Add(Winapp3Path);

        if (!string.IsNullOrWhiteSpace(settings.CustomWinapp2Path))
        {
            var custom = Expand(settings.CustomWinapp2Path);
            if (File.Exists(custom) && !paths.Contains(custom, StringComparer.OrdinalIgnoreCase))
                paths.Add(custom);
        }

        return paths;
    }

    public static string Expand(string path)
    {
        var value = path.Trim().Trim('"');
        return Environment.ExpandEnvironmentVariables(value);
    }

    /// <summary>
    /// Подпись активных баз. Изменение настроек или файла автоматически
    /// делает кэш правил устаревшим — перезапуск приложения не нужен.
    /// </summary>
    public static string CurrentRevision(AppSettings settings)
    {
        var text = new StringBuilder();
        text.Append(settings.DatabaseRevision).Append('|')
            .Append(settings.EnableWinapp2).Append('|')
            .Append(settings.EnableWinapp3).Append('|')
            .Append(settings.CustomWinapp2Path ?? "").Append('|')
            .Append(settings.Winapp2CustomRulesEnabled);

        foreach (var path in ResolvePaths(settings))
        {
            text.Append('|').Append(path);
            try
            {
                var info = new FileInfo(path);
                text.Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks);
            }
            catch
            {
                text.Append(":missing");
            }
        }

        // Пользовательские правила тоже часть набора — учитываем их файлы.
        try
        {
            var customDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FCU", "Custom");
            if (Directory.Exists(customDir))
            {
                foreach (var file in Directory.EnumerateFiles(customDir, "*.ini*")
                             .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var info = new FileInfo(file);
                    text.Append('|').Append(Path.GetFileName(file))
                        .Append(':').Append(info.Length)
                        .Append(':').Append(info.LastWriteTimeUtc.Ticks);
                }
            }
        }
        catch
        {
            // Если папка недоступна, ошибочно перезагружать правила не нужно.
        }

        return text.ToString();
    }

    /// <summary>Сбрасывает кэш правил во всех открытых страницах.</summary>
    public static void Invalidate(AppState state)
    {
        state.Settings.Current.DatabaseRevision++;
        state.SaveSettings();
    }

    public static string Describe(string path)
    {
        try
        {
            if (!File.Exists(path)) return "Не загружено";
            var count = File.ReadLines(path).Count(IsRuleHeader);
            var info = new FileInfo(path);
            return $"{count} правил • {info.Length / 1024} КБ • {info.LastWriteTime:yyyy-MM-dd}";
        }
        catch
        {
            return "Не удалось прочитать файл";
        }
    }

    private static bool IsRuleHeader(string line)
    {
        var value = line.Trim();
        return value.StartsWith('[') && value.EndsWith(']')
            && !value.StartsWith("[Winapp", StringComparison.OrdinalIgnoreCase)
            && !value.StartsWith("[version", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<string> DownloadAsync(string url, string destination, IProgress<string>? progress = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        progress?.Report("Загрузка…");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var bytes = await http.GetByteArrayAsync(url);
        var temp = destination + ".download";
        await File.WriteAllBytesAsync(temp, bytes);
        File.Move(temp, destination, true);
        var message = $"Загружено: {bytes.Length / 1024} КБ • {destination}";
        progress?.Report(message);
        return message;
    }
}
