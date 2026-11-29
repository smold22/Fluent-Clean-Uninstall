using BCU.WinUI.Localization;
namespace BCU.WinUI.Services;

/// <summary>Единый русский формат размера для всех страниц очистки.</summary>
public static class SizeFormatter
{
    public static string Format(long bytes)
    {
        if (bytes <= 0) return Loc.Get("L63B1FA39");
        if (bytes < 1024) return Loc.Format("L2330A84C", bytes);
        if (bytes < 1024L * 1024) return Loc.Format("LA3722AD4", bytes / 1024.0);
        if (bytes < 1024L * 1024 * 1024) return Loc.Format("L63976663", bytes / (1024.0 * 1024));
        return Loc.Format("LACA07FFB", bytes / (1024.0 * 1024 * 1024));
    }
}
