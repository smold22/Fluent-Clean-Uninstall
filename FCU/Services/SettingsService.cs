using System.Text.Json;
using BCU.WinUI.Localization;
using System.Text.Json.Serialization;

namespace BCU.WinUI.Services;

public sealed class AppSettings
{
    public string Theme { get; set; } = "system";          // system, light, dark
    public string Backdrop { get; set; } = "mica";         // mica, micaalt, acrylic
    public string Language { get; set; } = "ru";           // system | ru | en
    public bool IncludeStoreApps { get; set; } = true;
    public bool IncludeSystemComponents { get; set; }
    public bool MeasureInstallFolders { get; set; } = true;
    public bool ConfirmUninstall { get; set; } = true;
    public bool SilentUninstall { get; set; } = true;
    public bool SearchLeftoversAfterUninstall { get; set; } = true;
    public int MaxConcurrentUninstalls { get; set; } = 1;
    public bool ShowProtected { get; set; }
    public bool WelcomeShown { get; set; }
    public string LastSortColumn { get; set; } = "Name";
    public bool SortDescending { get; set; }

    // Database management (ported from FluentCleaner settings).
    public bool EnableWinapp2 { get; set; } = true;
    public bool EnableWinapp3 { get; set; }
    public string? CustomWinapp2Path { get; set; }
    public int DatabaseRevision { get; set; }

    // Winapp2 rule engine (ported from FluentCleaner).
    public string JunkMode { get; set; } = "Leftovers";
    public List<string> Winapp2EnabledEntries { get; set; } = [];
    public bool Winapp2CustomRulesEnabled { get; set; } = true;
    public bool Winapp2GlobalExclusionsEnabled { get; set; }
    public List<string> Winapp2GlobalExclusions { get; set; } = [];
    public List<Winapp2HistoryRecord> Winapp2History { get; set; } = [];

    // Cookies: домены, чьи cookie нужно сохранять при очистке.
    public List<string> CookieDomainsToKeep { get; set; } = [];

    // Задача после очистки, которую выполняет пользователь (в т.ч. AI).
    public bool PostCleanEnabled { get; set; }
    public List<string> PostCleanCommands { get; set; } = [];
    public bool CleanHistoryEnabled { get; set; } = true;
    public string ModernSchedulerFrequency { get; set; } = "Off"; // Off, Daily, Weekly, Logon
    public TimeSpan ModernSchedulerTime { get; set; } = new(3, 0, 0);
    public bool ModernSchedulerShutdownAfter { get; set; }

    // Закрытые пользователем подсказки (InfoBar), чтобы не показывать их снова.
    public List<string> DismissedHints { get; set; } = [];

    // Неизвестные поля для совместимости при чтении старых/будущих настроек.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed class Winapp2HistoryRecord
{
    public DateTime Date { get; set; } = DateTime.Now;
    public int Deleted { get; set; }
    public long Bytes { get; set; }
    public List<string> Entries { get; set; } = [];

    public string Summary => Loc.Format("L5CDB4AB8", Date, Deleted, Format(Bytes));
    public string EntriesText => Entries.Count == 0 ? "—" : string.Join(", ", Entries);

    private static string Format(long bytes)
    {
        if (bytes <= 0) return Loc.Get("L63B1FA39");
        if (bytes < 1024) return Loc.Format("L2330A84C", bytes);
        if (bytes < 1024L * 1024) return Loc.Format("LA3722AD4", bytes / 1024.0);
        if (bytes < 1024L * 1024 * 1024) return Loc.Format("L63976663", bytes / (1024.0 * 1024));
        return Loc.Format("LACA07FFB", bytes / (1024.0 * 1024 * 1024));
    }
}

/// <summary>Small JSON settings file in AppData; no registry/config dependency.</summary>
public sealed class SettingsService
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FCU");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public AppSettings Current { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to read settings: {ex.Message}");
            Current = new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, JsonOptions));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
        }
    }

    public string Export() => JsonSerializer.Serialize(Current, JsonOptions);

    /// <summary>Импорт настроек из JSON; битые поля заменяются значениями по умолчанию.</summary>
    public void Import(string json)
    {
        var imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
            ?? throw new InvalidOperationException(Loc.Get("LCE4B2435"));
        Current = imported;
        Save();
    }
}

