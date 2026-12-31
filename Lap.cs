using System;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace LapPace
{
    public class Lap
    {
        public string? Info;
        public const int N = 2001; // Defines mini data points. 2001 points gives one every 0.05% of the lap.

        // Lap data arrays
        public double[] Time = new double[N]; // Time at each mini sector
        public double[] Distance = new double[N]; // Distance at each mini sector
        public double[] Speed = new double[N]; // Speed at each mini sector
        public double[] Throttle = new double[N]; // Throttle at each mini sector
        public double[] Brake = new double[N]; // Brake at each mini sector
        public double[] Clutch = new double[N]; // Clutch at each mini sector
        public double[] Gear = new double[N]; // Gear at each mini sector
        public double[] RPM = new double[N]; // RPM at each mini sector
        public double[] Steering = new double[N]; // Steering at each mini sector
        public double[] ABS = new double[N]; // ABS at each mini sector
        public bool[] DRS = new bool[N]; // DRS at each mini sector
        public bool[] P2P = new bool[N]; // Push to Pass at each mini sector

        public double[] Lat = new double[N]; // Latitude at each mini sector
        public double[] Lon = new double[N]; // Longitude at each mini sector

        public double LapTime; // Total lap time in seconds

        // load lap data from a file
        public static Lap Load(string path)
        {
            var lines = File.ReadAllLines(path).Where(l => l.Length > 0).ToArray();
            var head = lines[0].Split(',').Select(h => h.Trim('"', ' ', '\uFEFF')).ToList();
            
            double[] Col(string name) // It finds a column by name and returns it as numbers.
            {
                int i = head.IndexOf(name);
                if (i < 0) throw new Exception($"Column '{name}' not found in lap file '{path}'");
                return lines.Skip(1).Select(l =>
                {
                    var t = l.Split(',')[i].Trim('"');
                    if (t == "true") return 1.0;
                    if (t == "false") return 0.0;
                    return double.Parse(t, CultureInfo.InvariantCulture);
                }).ToArray();
            }
            
            var x = Col("LapDistPct"); // Lap distance percentage (0 to 1)
            int n = x.Length;
            // Live laps carry real timestamps; Garage 61 files are 60 samples per second
            var times = head.Contains("Time") ? Col("Time") : Enumerable.Range(0, n).Select(i => i / 60.0).ToArray();
            var lap = new Lap { LapTime = head.Contains("LapTime") ? Col("LapTime")[0] : n / 60.0 }; // Assuming 60 Hz sampling rate
            for (int i = 0; i < n; i++)
            {
                if (i < 300 && x[i] > 0.9) x[i] -= 1; // The first rows may still read 0.999 from the previous lap, so we make them slightly negative.
                if (i > n - 300 && x[i] < 0.1) x[i] += 1; // The last rows may still read 0.001 from the next lap, so we make them slightly above 1.
                if (i > 0) x[i] = Math.Max(x[i], x[i - 1]); // This stops distance ever going backwards
            }

            void Resample(double[] src, double[] dst) // Resample the values in src to the N mini sectors in dst using linear interpolation.
            {
                int j = 0;
                for (int k = 0; k < N; k++)
                {
                    double p = k / (N - 1.0); // Normalized position along the lap (0 to 1)
                    while (j < n - 2 && x[j + 1] < p) j++; // Find the segment that contains p
                    double span = x[j + 1] - x[j];
                    double f = span > 0 ? Math.Clamp((p - x[j]) / span, 0, 1) : 0;
                    dst[k] = src[j] + f * (src[j + 1] - src[j]);
                }
            }
            
            var gear = Col("Gear"); // Gear values may be 0 when the car is in neutral, so we fill those with the previous gear value.
            for (int i = 1; i < gear.Length; i++)
                if (gear[i] == 0) gear[i] = gear[i - 1];
            Resample(gear, lap.Gear);
            for (int k = 0; k < N; k++) lap.Gear[k] = Math.Round(lap.Gear[k]);

            Resample(times, lap.Time);
            Resample(Col("Speed").Select(v => v * 3.6).ToArray(), lap.Speed);
            Resample(Col("Throttle"), lap.Throttle);
            Resample(Col("Brake"), lap.Brake);
            Resample(Col("ABSActive"), lap.ABS);
            Resample(Col("SteeringWheelAngle").Select(v => v * 180 / Math.PI).ToArray(), lap.Steering);
            Resample(Col("Lat"), lap.Lat);
            Resample(Col("Lon"), lap.Lon);
            lap.Time[0] = 0; lap.Time[N - 1] = lap.LapTime;

            // Extract lap info from the filename if it matches the expected format
            var parts = Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Split(" - ");
            if (parts.Length >= 5 && parts[0] == "Garage 61")
            {
                var time = Regex.Replace(parts[4], @"^(\d+)\D(\d+)\D(\d+)$", "$1:$2.$3");
                lap.Info = $"{parts[1]}  |  {parts[2]}  |  {parts[3]}  |  {time}";
            }

            return lap;
        }

    }
}
