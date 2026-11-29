using System.Text;
using BCU.WinUI.Localization;
using System.Text.Json;
using BCU.WinUI.Models;

namespace BCU.WinUI.Services;

public static class ToolsService
{
    public static string ToJson(IEnumerable<InstalledApp> apps) =>
        JsonSerializer.Serialize(apps.Select(a => new
        {
            a.Name, a.Publisher, a.Version, a.InstallDate, a.SizeText,
            a.InstallLocation, a.UninstallString, a.Comment
        }), new JsonSerializerOptions { WriteIndented = true });

    public static string ToCsv(IEnumerable<InstalledApp> apps)
    {
        var sb = new StringBuilder(Loc.Get("L7A57E8BF"));
        foreach (var a in apps)
            sb.AppendLine(string.Join(';',
                Escape(a.Name), Escape(a.Publisher), Escape(a.Version), Escape(a.InstallDate),
                Escape(a.SizeText), Escape(a.Comment)));
        return sb.ToString();
    }

    public static string ToJunkCsv(IEnumerable<JunkItem> items)
    {
        var sb = new StringBuilder(Loc.Get("L3BFB8EFC"));
        foreach (var item in items)
            sb.AppendLine(string.Join(';',
                Escape(item.Name), Escape(item.Path), Escape(item.Reason),
                Escape(item.SizeText), Escape(item.TypeText)));
        return sb.ToString();
    }

    private static string Escape(string value) =>
        "\"" + value.Replace("\"", "\"\"") + "\"";

    public static string LogsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FCU");
}
