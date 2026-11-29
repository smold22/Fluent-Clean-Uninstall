using BCU.WinUI.Integration.Winapp2.Models;

namespace BCU.WinUI.Services;

/// <summary>Результат анализа одной записи Winapp2: правила и найденные объекты.</summary>
public sealed class Winapp2Analysis
{
    public CleanerEntry Entry { get; set; } = null!;
    public ScanResult Scan { get; set; } = null!;
}
