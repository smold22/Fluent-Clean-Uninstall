namespace BCU.WinUI.Services;

/// <summary>Единый русский формат размера для всех страниц очистки.</summary>
public static class SizeFormatter
{
    public static string Format(long bytes)
    {
        if (bytes <= 0) return "0 Б";
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024L * 1024) return $"{bytes / 1024.0:F1} КБ";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} МБ";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} ГБ";
    }
}
