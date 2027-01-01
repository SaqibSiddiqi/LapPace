using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace LapPace
{
    public record Sector(int Number, string Range, double Lost, double MyMin, double RefMin, string Tip, int From, int To, string All); // Represents a sector of the lap with its number, range, time lost, minimum times for both laps, tip, and indices for the data points.

    public partial class MainWindow : Window
    {
        Lap? me, reference;
        string track = "default";   // pace notes are stored per track
        Coach? coach;
        Plot[] Plots => new[] { Map, Speed, Throttle, Brake, Gap, Gear, Steer}; // An array of all the Plot controls in the UI for easy iteration.

        public MainWindow() // Constructor for the MainWindow class. Initializes the UI components and sets up event handlers.
        {
            InitializeComponent();
            VoiceBox.ItemsSource = Voice.Installed();
            VoiceBox.SelectedIndex = 0;
            foreach (var p in Plots) p.Hovered += Hover;
            foreach (var p in Plots) p.MouseRightButtonDown += (_, _) => { if (me != null && reference != null) {
                if (Keyboard.Modifiers == ModifierKeys.Shift) ToggleSplit(Map.Cursor / 20.0);
                else OpenNotes(Map.Cursor / 20.0);
            } }; // Subscribes to the Hovered event of each Plot control to handle hover interactions.
            Table.AutoGeneratingColumn += (_, e) => { if (e.PropertyName is "From" or "To") e.Cancel = true; if (e.PropertyName == "All") e.Column.Header = "All tips"; };
        }

        void LoadMine(object s, RoutedEventArgs e) { me = Pick() ?? me; ShowHeader(); Apply(s, e); }
        void LoadRef(object s, RoutedEventArgs e) { reference = Pick() ?? reference;
            var info = reference?.Info?.Split('|');
            track = info?.Length == 4 ? info[2].Trim() : "default";
            if (System.IO.File.Exists(SplitsPath)) Splits.Text = System.IO.File.ReadAllText(SplitsPath);
            if (coach != null && reference != null)
            {
                coach.SetReference(reference);
                coach.Notes = PaceNoteFile.Spoken(PaceNoteFile.Load(track));
            }
            ShowHeader(); Apply(s, e); }

        void ShowHeader()
        {
            Header.Inlines.Clear();
            if (me?.Info != null) Header.Inlines.Add(new System.Windows.Documents.Run(me.Info + "\n") { Foreground = System.Windows.Media.Brushes.DeepSkyBlue });
            if (reference?.Info != null) Header.Inlines.Add(new System.Windows.Documents.Run(reference.Info) { Foreground = System.Windows.Media.Brushes.Orange });
        }

        Lap? Pick() // Opens a file dialog to select a CSV file and attempts to load it as a Lap object. Returns the loaded Lap or null if loading fails.
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "CSV files|*.csv" };
            if (dialog.ShowDialog() != true) return null;
            try { return Lap.Load(dialog.FileName); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not load lap"); return null; }
        }
        void Apply(object s, RoutedEventArgs e) // Applies the loaded laps to the plots and table. It calculates the sectors based on the splits defined in the UI and updates the plots accordingly.
        {
            if (me == null || reference == null) { Readout.Text = "Now load the other lap"; return; }
            var cuts = new List<double> { 0, 100 };
            foreach (var part in Splits.Text.Split(',')) // Splits the input text into parts based on commas and attempts to parse each part as a double representing a cut point in the lap.
                if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && v < 100) cuts.Add(v);
            var c = cuts.Distinct().OrderBy(v => v).ToList();
            Table.ItemsSource = Enumerable.Range(1, c.Count - 1).Select(n => Analyse(n, c[n - 1], c[n])).ToList();
            var cutPoints = c.Skip(1).SkipLast(1).Select(v => (int)(v * 20)).ToList();
            foreach (var p in Plots) { p.Me = me; p.Ref = reference; p.From = 0; p.To = Lap.N - 1; p.InvalidateVisual(); }
            Title = $"Lap Pace: you {me.LapTime:F3}s, reference {reference.LapTime:F3}s";
        }
        Sector Analyse(int n, double a, double b) // Rules live in TipRules.cs
        {
            int i = (int)(a * 20), j = (int)(b * 20);
            var x = new SectorData(me!, reference!, i, j);
            double lost = x.Time(me!) - x.Time(reference!);
            var tips = TipRules.For(x);
            string tip = lost < 0.05 ? "Fine for now" : tips.Count > 0 ? tips[0] : "Compare line and pedal timing";
            var all = tips.Count > 0 ? string.Join("; ", tips) : tip;
            return new Sector(n, $"{a}-{b}%", Math.Round(lost, 2), Math.Round(x.Min(me!.Speed)), Math.Round(x.Min(reference!.Speed)), tip, i, j, all);
        }
        void Zoom(object s, SelectionChangedEventArgs e) // Handles the selection change event of the Table control. When a sector is selected, it updates the From and To properties of each Plot control to zoom into the selected sector.
        {
            if (Table.SelectedItem is not Sector sec) return;
            foreach (var p in Plots) { p.From = sec.From; p.To = sec.To; p.Cursor = sec.From; p.InvalidateVisual(); }
        }

        void Hover(int i) // Handles the hover event over the plots. Updates the cursor position and displays information about the current point.
        {
            if (i == Map.Cursor) return; // Avoid unnecessary updates if the cursor hasn't changed.
            foreach (var p in Plots) { p.Cursor = i; p.InvalidateVisual(); }
            Readout.Text = $"{i / 20.0:F1}%   Speed {me!.Speed[i]:F0} / {reference!.Speed[i]:F0}   " +
                $"Throttle {me.Throttle[i]:P0} / {reference.Throttle[i]:P0}   Brake {me.Brake[i]:P0} / {reference.Brake[i]:P0}   " +
                $"Gap {me.Time[i] - reference.Time[i]:+0.00;-0.00}s   (you / reference)";
            Readout.Text += $"   Steering {me.Steering[i]:F0}° / {reference.Steering[i]:F0}°";
        }
        void ToggleCoach(object s, RoutedEventArgs e)
        {
            if (coach != null) { coach.Dispose(); coach = null; Readout.Text = "Coach off"; }
            else if (reference != null && Table.ItemsSource is List<Sector> list)
            {
                coach = new Coach(reference, list, (CoachLevel)LevelBox.SelectedIndex);
                coach.VoiceName = VoiceBox.SelectedItem as string;
                coach.UseNotes = ModeBox.SelectedIndex == 1;
                coach.Notes = PaceNoteFile.Spoken(PaceNoteFile.Load(track));
                coach.LapDone += path => Dispatcher.BeginInvoke(() =>
                {
                    me = Lap.Load(path);
                    var time = TimeSpan.FromSeconds(me.LapTime).ToString(@"mm\:ss\.fff");
                    me.Info = $"Live: {time}";
                    if (AutoRef.IsChecked == true && me.LapTime < reference!.LapTime)
                    {
                        reference = me;
                        coach?.SetReference(me);
                    }
                    ShowHeader();
                    int selected = Table.SelectedIndex;
                    Apply(this, new RoutedEventArgs());
                    Table.SelectedIndex = selected;
                    coach?.SetSectors((List<Sector>)Table.ItemsSource);
                });
                Readout.Text = "Coach on";
            }
            else Readout.Text = "Load a reference lap first";
        }
        void ChangeVoice(object s, SelectionChangedEventArgs e)
        {
            if (coach != null) coach.VoiceName = VoiceBox.SelectedItem as string;
        }

        // Only removes files the coach created, and sends them to the Recycle Bin
        void DeleteLaps(object s, RoutedEventArgs e)
        {
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LapPace");
            var laps = !System.IO.Directory.Exists(folder) ? new List<string>() :
                System.IO.Directory.EnumerateFiles(folder, "*.csv", System.IO.SearchOption.AllDirectories)
                    .Where(f => System.Text.RegularExpressions.Regex.IsMatch(System.IO.Path.GetFileName(f),
                        @"^(\d\d-\d\d-\d\d - \d+\.\d\d\.\d{3}|live_\d{8}_\d{6})\.csv$"))
                    .ToList();
            if (laps.Count == 0) { Readout.Text = "No live laps to delete"; return; }
            if (MessageBox.Show($"Move {laps.Count} live laps to the Recycle Bin?", "Delete live laps",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try
            {
                foreach (var f in laps)
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                Readout.Text = $"Deleted {laps.Count} live laps";
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not delete"); }
        }

        string SplitsPath => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "LapPace", "splits",
            string.Concat(track.Split(System.IO.Path.GetInvalidFileNameChars())) + ".txt");

        List<double> ReadSplits()
        {
            var list = new List<double>();
            foreach (var part in Splits.Text.Split(','))
                if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && v < 100)
                    list.Add(v);
            return list.Distinct().OrderBy(v => v).ToList();
        }

        // Adds a split here, or removes one within 0.7% of this spot
        void ToggleSplit(double at)
        {
            var list = ReadSplits();
            if (list.RemoveAll(v => Math.Abs(v - at) < 0.7) == 0) list.Add(Math.Round(at, 1));
            list.Sort();
            Splits.Text = string.Join(",", list.Select(v => v.ToString(CultureInfo.InvariantCulture)));
            ApplySplits(this, new RoutedEventArgs());
        }

        void ApplySplits(object s, RoutedEventArgs e)
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SplitsPath)!);
                System.IO.File.WriteAllText(SplitsPath, Splits.Text);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Could not save splits"); }
            Apply(s, e);
            if (Table.ItemsSource is List<Sector> list) coach?.SetSectors(list);
        }

        void ChangeMode(object s, SelectionChangedEventArgs e)
        {
            if (coach != null) coach.UseNotes = ModeBox.SelectedIndex == 1;
        }

        void EditNotes(object s, RoutedEventArgs e) => OpenNotes(null);

        void OpenNotes(double? at)
        {
            var window = new NotesWindow(track, at) { Owner = this };
            if (window.ShowDialog() == true && coach != null)
                coach.Notes = PaceNoteFile.Spoken(PaceNoteFile.Load(track));
        }

        void ShowLevels(object s, RoutedEventArgs e) => MessageBox.Show(
            "All levels beep at the reference braking points.\n\n" +
            "Track Walk: drive slowly. Every tip for every sector, gear and target speed.\n\n" +
            "Acclimatization: braking warning with gear and speed, 1 tip per sector, apex and sector feedback.\n\n" +
            "Memory: gear calls, 2 tips per lap for your biggest losses, feedback on those.\n\n" +
            "Assist: beeps and gear. Only lap deleted and best lap messages.", "Coach levels");

        void ChangeLevel(object s, SelectionChangedEventArgs e)
        {
            if (coach != null) coach.Level = (CoachLevel)LevelBox.SelectedIndex;
        }
    }
}