using System;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;


namespace LapPace
{
    public class Plot : FrameworkElement 
    {
        public string Kind { get; set; } = "Speed";
        public Lap? Me, Ref;
        public int From = 0, To = Lap.N - 1;
        public new int Cursor = 0;
        public event Action<int>? Hovered;
        public List<int> Cuts = new();
        public Plot() => ClipToBounds = true;   // stop drawing outside the box

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(24, 26, 30)), null, new Rect(RenderSize)); // Background color #181A1E (Blackish)
            
            var label = new FormattedText(Kind == "Gap" ? "Time lost (s)" : Kind, CultureInfo.InvariantCulture, 
                FlowDirection.LeftToRight, 
                new Typeface("Segoe UI"), 
                12, 
                Brushes.Gray, 
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            
            dc.DrawText(label, new Point(6, 4)); // Draw the label at the top left corner with a small margin.

            if (Me == null || Ref == null) return; // If either lap is not set, we don't draw anything else.
            if (Kind == "Map") { DrawMap(dc); return; } // If the kind is "Map", we draw the map instead of a line plot.

            double[] a = Values(Me); // Get the values for the current lap (Me) based on the selected kind.
            double[] b = Values(Ref); // Get the values for the reference lap (Ref) based on the selected kind.

            var range = Enumerable.Range(From, To - From + 1); // Create a range of indices from From to To (inclusive).
            double min = range.Min(i => Math.Min(a[i], b[i])); 
            double max = range.Max(i => Math.Max(a[i], b[i]));

            if (max - min < 0.01) max = min + 0.01;
            double X(int i) => (i - From) * ActualWidth / (To - From); // Maps the index i to an X coordinate in the drawing area.
            double Y(double v) => ActualHeight - 6 - (v - min) / (max - min) * (ActualHeight - 28);

            void Line(double[] v, Brush colour) // Draws a line for the values in v with the specified colour. 
            {
                var geo = new StreamGeometry(); // Create a new StreamGeometry to hold the line path. StreamGeometry builds the whole line as one shape, then draws it once.
                using (var g = geo.Open())
                {
                    g.BeginFigure(new Point(X(From), Y(v[From])), false, false);
                    for (int i = From + 1; i <= To; i++)
                        g.LineTo(new Point(X(i), Y(v[i])), true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(null, new Pen(colour, 1.6), geo);
            }

            if (Kind != "Gap") Line(b, Brushes.Orange);
            Line(a, Brushes.DeepSkyBlue);
            if (Cursor >= From && Cursor <= To)
                dc.DrawLine(new Pen(Brushes.White, 0.8), new Point(X(Cursor), 0), new Point(X(Cursor), ActualHeight));
        }
        double[] Values(Lap l) => Kind switch
        {
            "Speed" => l.Speed,
            "Throttle" => l.Throttle,
            "Brake" => l.Brake,
            "Gear" => l.Gear,
            "ABS" => l.ABS,
            "Steering" => l.Steering,
            _ => Enumerable.Range(0, Lap.N).Select(i => Me!.Time[i] - Ref!.Time[i]).ToArray()
        };
        (Lap?, int, int) boundsFor; // The lap and range for which the map bounds were last calculated.
        double k;
        double minX;
        double maxX;
        double minY;
        double maxY;

        Point MapPoint(Lap l, int i) // Convert a lat/lon point to a point on the screen, taking into account the current zoom and pan.
        {
            if (boundsFor != (Me, From, To))   // recalculate when the zoom changes
            {
                boundsFor = (Me, From, To);
                k = Math.Cos(Me!.Lat[0] * Math.PI / 180);
                var r = Enumerable.Range(From, To - From + 1);
                minX = r.Min(n => Me.Lon[n]) * k; maxX = r.Max(n => Me.Lon[n]) * k;
                minY = r.Min(n => Me.Lat[n]); maxY = r.Max(n => Me.Lat[n]);
            }
            double s = Math.Min((ActualWidth - 60) / (maxX - minX), (ActualHeight - 60) / (maxY - minY));
            return new Point(ActualWidth / 2 + (l.Lon[i] * k - (minX + maxX) / 2) * s,
                             ActualHeight / 2 - (l.Lat[i] - (minY + maxY) / 2) * s);
        }

        void DrawMap(DrawingContext dc) // Draw the map view of the lap, showing the track layout and the positions of the two laps.
        {
            if (To - From < Lap.N - 1)   // sector mode
            {
                PedalLine(dc, Me!, 6, false);
                PedalLine(dc, Ref!, 2, true);
            }
            else                          // full lap: time lost or gained
            {
                for (int i = 10; i < Lap.N; i += 10)
                {
                    double d = (Me!.Time[i] - Ref!.Time[i]) - (Me.Time[i - 10] - Ref.Time[i - 10]);
                    var colour = d > 0.01 ? Brushes.Red : d < -0.01 ? Brushes.LimeGreen : Brushes.Gray;
                    dc.DrawLine(new Pen(colour, 4), MapPoint(Me, i - 10), MapPoint(Me, i));
                }
            }
            foreach (int c in Cuts) Tick(dc, c, 2);
            Tick(dc, 0, 5);   // start/finish
            dc.DrawEllipse(Brushes.Orange, null, MapPoint(Ref!, Cursor), 5, 5);
            dc.DrawEllipse(Brushes.DeepSkyBlue, null, MapPoint(Me!, Cursor), 5, 5);
        }

        void PedalLine(DrawingContext dc, Lap l, double width, bool edge) // Draw a line representing the pedal inputs (throttle and brake) for the lap l, with the specified width. If edge is true, draw a black outline around the line.
        {
            for (int i = From + 1; i <= To; i++)
            {
                var colour = l.Brake[i] > 0.05 ? Brushes.Red : l.Throttle[i] > 0.2 ? Brushes.LimeGreen : Brushes.Gray;
                Point a = MapPoint(l, i - 1), b = MapPoint(l, i);
                if (edge) dc.DrawLine(new Pen(Brushes.Black, width + 2), a, b);
                dc.DrawLine(new Pen(colour, width), a, b);
            }
        }

        void Tick(DrawingContext dc, int i, double width)   // white line across the track
        {
            Vector dir = MapPoint(Me!, Math.Min(i + 5, Lap.N - 1)) - MapPoint(Me!, Math.Max(i - 5, 0));
            if (dir.Length < 0.01) return;
            dir.Normalize();
            var side = new Vector(-dir.Y, dir.X) * 12;
            var p = MapPoint(Me!, i);
            dc.DrawLine(new Pen(Brushes.White, width), p - side, p + side);
        }

        protected override void OnMouseMove(MouseEventArgs e) // Handle mouse movement over the plot to determine which index is being hovered over.
        {
            if (Me == null || Ref == null) return;
            var p = e.GetPosition(this);
            int i = Kind == "Map"
                ? Enumerable.Range(0, Lap.N).MinBy(n => (MapPoint(Me, n) - p).LengthSquared)
                : From + (int)(Math.Clamp(p.X / ActualWidth, 0, 1) * (To - From));
            Hovered?.Invoke(i);
        }
    }
}
