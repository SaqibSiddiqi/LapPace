using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
namespace LapPace;

public partial class NotesWindow : Window
{
    readonly string track;
    readonly ObservableCollection<PaceNote> notes;

    // newAt adds an empty note at that position
    public NotesWindow(string trackName, double? newAt)
    {
        InitializeComponent();
        track = trackName;
        Title = $"Pace notes: {track}";
        notes = new(PaceNoteFile.Load(track));
        if (newAt is double at) notes.Add(new PaceNote { At = Math.Round(at, 1) });
        Grid1.ItemsSource = notes;
    }

    void Save(object s, RoutedEventArgs e)
    {
        // Finish any cell still being edited
        if (!Grid1.CommitEdit(DataGridEditingUnit.Row, true)) return;
        try { PaceNoteFile.Save(track, notes); DialogResult = true; }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not save"); }
    }
}
