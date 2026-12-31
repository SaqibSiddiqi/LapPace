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
    public record Sector(int Number, string Range, double Lost, double MyMin, double RefMin, string Tip, int From, int To); // Represents a sector of the lap with its number, range, time lost, minimum times for both laps, tip, and indices for the data points.

    public partial class MainWindow : Window
    {
        Lap? me, reference;
        Plot[] Plots => new[] { Map, Speed, Throttle, Brake, Gap }; // An array of all the Plot controls in the UI for easy iteration.

        public MainWindow() // Constructor for the MainWindow class. Initializes the UI components and sets up event handlers.
        {
            InitializeComponent();
            foreach (var p in Plots) p.Hovered += Hover; // Subscribes to the Hovered event of each Plot control to handle hover interactions.
            Table.AutoGeneratingColumn += (_, e) => { if (e.PropertyName is "From" or "To") e.Cancel = true; };
        }

        void LoadMine(object s, RoutedEventArgs e) { me = Pick() ?? me; Apply(s, e); }
        void LoadRef(object s, RoutedEventArgs e) { reference = Pick() ?? reference; Apply(s, e); }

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
            foreach (var p in Plots) { p.Me = me; p.Ref = reference; p.From = 0; p.To = Lap.N - 1; p.InvalidateVisual(); }
            Title = $"Lap Pace: you {me.LapTime:F3}s, reference {reference.LapTime:F3}s";
        }
        Sector Analyse(int n, double a, double b) // Analyzes a sector of the lap defined by the range [a, b] and returns a Sector object containing the analysis results.
        {
            int i = (int)(a * 20), j = (int)(b * 20);
            var range = Enumerable.Range(i, j - i + 1).ToList();
            double lost = (me!.Time[j] - me.Time[i]) - (reference!.Time[j] - reference.Time[i]);
            double myMin = range.Min(k => me.Speed[k]), refMin = range.Min(k => reference.Speed[k]);
            double Full(Lap l) => range.Count(k => l.Throttle[k] > 0.97) * 100.0 / range.Count;
            var tips = new List<string>();
            // Generate tips based on the analysis of the sector.
            if (refMin - myMin > 4) tips.Add($"Carry {refMin - myMin:F0} km/h more minimum speed");
            if (Full(reference) - Full(me) > 15) tips.Add("Get to full throttle earlier / lift less");
            if (reference.Speed[j] - me.Speed[j] > 5) tips.Add("Improve exit speed");
            if (reference.Speed[i] - me.Speed[i] > 5) tips.Add("You arrive slower: check the sector before");
            if (range.Max(k => me.Brake[k]) - range.Max(k => reference.Brake[k]) > 0.1) tips.Add("Brake more gently at peak");
            string tip = lost < 0.05 ? "Fine for now" : tips.Count > 0 ? string.Join("; ", tips) : "Compare line and pedal timing";


            return new Sector(n, $"{a}-{b}%", Math.Round(lost, 2), Math.Round(myMin), Math.Round(refMin), tip, i, j);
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
        }
    }
}