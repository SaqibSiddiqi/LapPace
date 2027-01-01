using System.IO;
using System.Text.Json;
namespace LapPace;

public class PaceNote
{
    public double At { get; set; }              // % of lap the note refers to
    public string Corner { get; set; } = "";    // name or number, optional
    public string Note { get; set; } = "";
}

// One JSON file per track in Documents\LapPace\notes
public static class PaceNoteFile
{
    static string PathFor(string track) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LapPace", "notes",
        string.Concat(track.Split(Path.GetInvalidFileNameChars())) + ".json");

    public static List<PaceNote> Load(string track)
    {
        try
        {
            var path = PathFor(track);
            if (File.Exists(path))
                return JsonSerializer.Deserialize<List<PaceNote>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Could not load pace notes"); }
        return [];
    }

    public static void Save(string track, IEnumerable<PaceNote> notes)
    {
        var path = PathFor(track);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(notes, new JsonSerializerOptions { WriteIndented = true }));
    }

    // What the coach says: your name, else "Turn 4"; blank uses the note's order on the lap
    public static (int Index, string Text)[] Spoken(IEnumerable<PaceNote> notes) =>
        notes.Where(n => !string.IsNullOrWhiteSpace(n.Note) && n.At >= 0 && n.At <= 100)
             .OrderBy(n => n.At)
             .Select((n, i) =>
             {
                 var c = (n.Corner ?? "").Trim();
                 var label = c == "" ? $"Turn {i + 1}" : int.TryParse(c, out _) ? $"Turn {c}" : c;
                 return ((int)(n.At * 20), $"{label}. {n.Note}");
             })
             .ToArray();
}
