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
        Coach? coach;
        Plot[] Plots => new[] { Map, Speed, Throttle, Brake, Gap, Gear, Steer}; // An array of all the Plot controls in the UI for easy iteration.

        public MainWindow() // Constructor for the MainWindow class. Initializes the UI components and sets up event handlers.
        {
            InitializeComponent();
            foreach (var p in Plots) p.Hovered += Hover; // Subscribes to the Hovered event of each Plot control to handle hover interactions.
            Table.AutoGeneratingColumn += (_, e) => { if (e.PropertyName is "From" or "To") e.Cancel = true; };
        }

        void LoadMine(object s, RoutedEventArgs e) { me = Pick() ?? me; ShowHeader(); Apply(s, e); }
        void LoadRef(object s, RoutedEventArgs e) { reference = Pick() ?? reference; ShowHeader(); Apply(s, e); }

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
            if (me == null || reference == null) return;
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
        Sector Analyse(int n, double a, double b) // Analyzes a sector of the lap defined by the range [a, b] and returns a Sector object containing the analysis results.
        {
            // Convert percentage to index in the data arrays (assuming 2001 data points for 100% of the lap).
            int i = (int)(a * 20), j = (int)(b * 20);
            // Create a list of indices representing the data points in the sector.
            var range = Enumerable.Range(i, j - i + 1).ToList();
            // Calculate the time lost in this sector compared to the reference lap.
            double lost = (me!.Time[j] - me.Time[i]) - (reference!.Time[j] - reference.Time[i]);
            // Find the minimum speed in the sector for both laps.
            double myMin = range.Min(k => me.Speed[k]), refMin = range.Min(k => reference.Speed[k]);
            // Calculate the percentage of time spent at full throttle in the sector for a given lap.
            double Full(Lap l) => range.Count(k => l.Throttle[k] > 0.97) * 100.0 / range.Count;
            // Calculate the total coasting time in the sector for a given lap (time spent with throttle and brake both below thresholds).
            double Coast(Lap l) => range.Where(k => k > i && l.Throttle[k] < 0.05 && l.Brake[k] < 0.05).Sum(k => l.Time[k] - l.Time[k - 1]);
            // Calculate the difference in coasting time between the two laps in the sector.
            double extra = Coast(me) - Coast(reference);
            // Identify the indices where braking occurs in the sector for both laps (brake value above a threshold).
            var myBrake = range.Where(k => me.Brake[k] > 0.05).ToList();
            // Identify the indices where braking occurs in the sector for both laps (brake value above a threshold).
            var refBrake = range.Where(k => reference.Brake[k] > 0.05).ToList();
            // Find the minimum gear used in the sector for both laps.
            double myGear = range.Min(k => me.Gear[k]), refGear = range.Min(k => reference.Gear[k]);
            // Calculate the total time spent with ABS active in the sector for a given lap (ABS value above a threshold).
            double AbsTime(Lap l) => range.Where(k => k > i && l.ABS[k] > 0.5).Sum(k => l.Time[k] - l.Time[k - 1]);
            // Calculate the difference in ABS time between the two laps in the sector.
            double MaxSteer(Lap l) => range.Max(k => Math.Abs(l.Steering[k]));
            // Calculate the difference in maximum steering angle between the two laps in the sector.
            double extraSteer = MaxSteer(me) - MaxSteer(reference);
            // Calculate the total steering travel in the sector for a given lap (sum of absolute differences in steering angle between consecutive points).
            double Travel(Lap l) => range.Where(k => k > i).Sum(k => Math.Abs(l.Steering[k] - l.Steering[k - 1]));
            // Calculate the difference in steering travel between the two laps in the sector.
            int TurnIn(Lap l) => range.FirstOrDefault(k => Math.Abs(l.Steering[k]) > 20, -1);
            // Calculate the turn-in point for a given lap (first index where steering angle exceeds a threshold).
            int mine = TurnIn(me), theirs = TurnIn(reference);
            // Calculate the difference in turn-in points between the two laps in the sector.
            double PowerLock(Lap l) => range.Where(k => k > i && l.Throttle[k] > 0.8 && Math.Abs(l.Steering[k]) > 45).Sum(k => l.Time[k] - l.Time[k - 1]);

            var tips = new List<string>();
            // Generate tips based on the analysis of the sector.
            if (refMin - myMin > 4) tips.Add($"Carry {refMin - myMin:F0} km/h more minimum speed");
            if (Full(reference) - Full(me) > 15) tips.Add("Get to full throttle earlier / lift less");
            if (reference.Speed[j] - me.Speed[j] > 5) tips.Add("Improve exit speed");
            if (reference.Speed[i] - me.Speed[i] > 5) tips.Add("You arrive slower: check the sector before");
            if (range.Max(k => me.Brake[k]) - range.Max(k => reference.Brake[k]) > 0.1) tips.Add("Brake more gently at peak");
            if (extra > 0.3) tips.Add($"Coasting {extra:F1}s longer");
            if (myBrake.Count > 0 && refBrake.Count > 0)
            {
                double diff = (myBrake[0] - refBrake[0]) / 20.0;   // % of lap
                if (diff < -0.3) tips.Add("Brake later");
                if (diff > 0.3) tips.Add("Brake earlier");
            }else if (myBrake.Count > 0) tips.Add("Reference doesn't brake here");
            if (myGear != refGear) tips.Add($"Try gear {refGear:F0} (you used {myGear:F0})");
            if (AbsTime(me) - AbsTime(reference) > 0.3) tips.Add("Too much ABS: ease peak brake");
            if (extraSteer > 15) tips.Add($"{extraSteer:F0}° more steering: check entry speed and line");
            if (Travel(me) - Travel(reference) > 40) tips.Add("Smoother hands: fewer steering corrections");
            if (mine >= 0 && theirs >= 0)
            {
                if (mine - theirs < -6) tips.Add("Turn in later");
                if (mine - theirs > 6) tips.Add("Turn in earlier");
            }
            if (PowerLock(me) - PowerLock(reference) > 0.3) tips.Add("Unwind the wheel before adding more throttle");
            string tip = lost < 0.05 ? "Fine for now" : tips.Count > 0 ? tips[0] : "Compare line and pedal timing";
            var all = tips.Count > 0 ? string.Join("; ", tips) : tip;
            return new Sector(n, $"{a}-{b}%", Math.Round(lost, 2), Math.Round(myMin), Math.Round(refMin), tip, i, j, all);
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
                coach.LapDone += path => Dispatcher.BeginInvoke(() =>
                {
                    me = Lap.Load(path);
                    var time = TimeSpan.FromSeconds(me.LapTime).ToString(@"mm\:ss\.fff");
                    me.Info = $"Live: {time}";
                    ShowHeader();
                    Apply(this, new RoutedEventArgs());
                    coach?.SetSectors((List<Sector>)Table.ItemsSource);
                });
                Readout.Text = "Coach on";
            }
            else Readout.Text = "Load a reference lap first";
        }
        void ChangeLevel(object s, SelectionChangedEventArgs e)
        {
            if (coach != null) coach.Level = (CoachLevel)LevelBox.SelectedIndex;
        }
    }
}