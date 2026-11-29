using System.Text.Json;

namespace BCU.WinUI.Services;

/// <summary>Persistent custom notes keyed by the stable application id.</summary>
public static class NotesService
{
    private static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FCU", "notes.json");

    private static Dictionary<string, string> _notes = Load();

    public static string Get(string id) =>
        !string.IsNullOrEmpty(id) && _notes.TryGetValue(id, out var note) ? note : "";

    public static void Set(string id, string note)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (string.IsNullOrWhiteSpace(note)) _notes.Remove(id);
        else _notes[id] = note;
        Save();
    }

    public static void SetAll(IEnumerable<(string Id, string Note)> notes)
    {
        foreach (var (id, note) in notes)
        {
            if (string.IsNullOrEmpty(id)) continue;
            if (string.IsNullOrWhiteSpace(note)) _notes.Remove(id);
            else _notes[id] = note;
        }
        Save();
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            return File.Exists(Path)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path)) ?? []
                : [];
        }
        catch { return []; }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, JsonSerializer.Serialize(_notes,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* notes are not critical */ }
    }
}
