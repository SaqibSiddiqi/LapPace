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
        public int From = 0, To = Lap.N - 1, Cursor = 0;
        public event Action<int>? Hovered;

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
        Lap? boundsFor; // The lap for which we have calculated the map bounds. If Me changes, we need to recalculate.
        double k;
        double minX;
        double maxX;
        double minY;
        double maxY;

        Point MapPoint(Lap l, int i) // Converts the latitude and longitude of lap l at index i to a point on the drawing area.
        {
            if (boundsFor != Me)
            {
                boundsFor = Me;
                k = Math.Cos(Me!.Lat[0] * Math.PI / 180); // Calculate the scaling factor for longitude based on the latitude of the first point.
                minX = Me.Lon.Min() * k; maxX = Me.Lon.Max() * k; 
                minY = Me.Lat.Min(); maxY = Me.Lat.Max();
            }
            double s = Math.Min((ActualWidth - 40) / (maxX - minX), 
                (ActualHeight - 40) / (maxY - minY)); // Scale factor to fit the map within the drawing area with some padding.
            return new Point(ActualWidth / 2 + (l.Lon[i] * k - (minX + maxX) / 2) * s,
                             ActualHeight / 2 - (l.Lat[i] - (minY + maxY) / 2) * s);
        }

        void DrawMap(DrawingContext dc) // Draws the map of the lap, showing the path of both laps and the cursor position.
        {
            const int step = 10;
            for (int i = step; i < Lap.N; i += step)
            {
                double d = (Me!.Time[i] - Ref!.Time[i]) - (Me.Time[i - step] - Ref.Time[i - step]); // Calculate the change in time difference over the last 'step' indices.
                var colour = d > 0.01 ? Brushes.Red : d < -0.01 ? Brushes.LimeGreen : Brushes.Gray; // Determine the colour based on whether we are losing time (red), gaining time (green), or neutral (gray). 
                bool inView = i >= From && i <= To; // Check if the current segment is within the visible range of the plot.
                dc.DrawLine(new Pen(colour, inView ? 6 : 2), MapPoint(Me, i - step), MapPoint(Me, i)); // Draw the segment of the lap path with the determined colour and thickness based on whether it's in view or not.
            }
            dc.DrawEllipse(Brushes.Orange, null, MapPoint(Ref!, Cursor), 6, 6); //  Draw a circle at the cursor position for the reference lap in orange.
            dc.DrawEllipse(Brushes.DeepSkyBlue, null, MapPoint(Me!, Cursor), 6, 6); // Draw a circle at the cursor position for the current lap in deep sky blue.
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
