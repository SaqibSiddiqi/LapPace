using System.IO;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using IRSDKSharper;
namespace LapPace;

public enum CoachLevel { TrackWalk, Acclimatization, Memory, Assist }

public class Coach : IDisposable
{
    const string Columns = "Speed,LapDistPct,Lat,Lon,Brake,Throttle,Gear,ABSActive,SteeringWheelAngle";
    readonly IRacingSdk sdk = new();
    readonly SpeechSynthesizer voice = new();
    readonly Lap lap;
    readonly List<int> points = new();
    readonly List<string> rows = new();
    List<Sector> sectors;
    double last = -1, lastPct = -1, myMin;
    int corner = -1, incidents = -1;
    bool recording, dirty;

    public CoachLevel Level { get; set; }
    public event Action<string>? LapDone;
    public void SetSectors(List<Sector> s) => sectors = s;

    public Coach(Lap reference, List<Sector> sectorList, CoachLevel level)
    {
        lap = reference;
        sectors = sectorList;
        Level = level;
        int lastBrake = -100;
        for (int i = 0; i < Lap.N; i++)
            if (lap.Brake[i] > 0.1)
            {
                if (i - lastBrake > 60) points.Add(i);
                lastBrake = i;
            }
        sdk.OnException += ex => System.Diagnostics.Debug.WriteLine(ex);
        sdk.OnTelemetryData += Tick;
        sdk.UpdateInterval = 1;
        sdk.Start();
    }

    void Tick()
    {
        if (!sdk.Data.GetBool("IsOnTrack")) { last = -1; corner = -1; lastPct = -1; recording = false; return; }
        double pct = sdk.Data.GetFloat("LapDistPct");
        int now = (int)(Math.Clamp(pct, 0, 1) * (Lap.N - 1));
        Record(pct, now);

        double t = lap.Time[now], prev = last, L = lap.LapTime;
        last = t;
        if (prev < 0) return;
        if (t < prev - L / 2) prev -= L;
        if (t <= prev || t - prev > 1) return;

        bool Passed(double at)
        {
            at = (at + L) % L;
            return (at > prev && at <= t) || (at - L > prev && at - L <= t);
        }

        SectorTips(Passed);

        foreach (int p in points)
        {
            int end = Math.Min(p + 120, Lap.N - 1);
            var zone = Enumerable.Range(p, end - p + 1);
            if (Passed(lap.Time[p] - 4))
            {
                var call = $"Gear {zone.Min(i => lap.Gear[i]):F0}";
                if (Level <= CoachLevel.Acclimatization)
                    call = $"Braking soon, {call}, target {zone.Min(i => lap.Speed[i]):F0}";
                if (Level != CoachLevel.TrackWalk) voice.SpeakAsyncCancelAll();
                voice.SpeakAsync(call);
            }
            if (Passed(lap.Time[p] - 0.2)) Task.Run(() => Console.Beep(1000, 200));
            if (Passed(lap.Time[p])) { corner = p; myMin = 999; }
        }

        if (corner < 0) return;
        myMin = Math.Min(myMin, sdk.Data.GetFloat("Speed") * 3.6);
        if (now > corner + 120 || now < corner - 20)
        {
            int end = Math.Min(corner + 120, Lap.N - 1);
            double refMin = Enumerable.Range(corner, end - corner + 1).Min(i => lap.Speed[i]);
            if (Level == CoachLevel.Acclimatization && refMin - myMin > 5)
                voice.SpeakAsync($"{refMin - myMin:F0} slow at the apex");
            corner = -1;
        }
    }

    void SectorTips(Func<double, bool> passed)
    {
        if (Level == CoachLevel.Assist) return;
        var losing = sectors.Where(s => s.Lost >= 0.05);
        if (Level == CoachLevel.Memory) losing = losing.OrderByDescending(s => s.Lost).Take(2);

        foreach (var s in losing)
            if (passed(lap.Time[s.From] - 2))
                voice.SpeakAsync(Speakable(Level == CoachLevel.TrackWalk ? s.All : s.Tip));
    }

    static string Speakable(string text) =>
        Regex.Replace(text.Replace("km/h", "kilometres per hour").Replace("°", " degrees"),
                      @"(\d)s\b", "$1 seconds");

    void Record(double pct, int now)
    {
        if (lastPct >= 0 && pct < lastPct - 0.5)
        {
            if (recording && !dirty && rows.Count > 600) Save();
            rows.Clear();
            recording = true;
            dirty = false;
        }
        lastPct = pct;
        if (Level == CoachLevel.TrackWalk) dirty = true;   // don't keep slow laps

        int count = sdk.Data.GetInt("PlayerCarMyIncidentCount");
        if (incidents >= 0 && count > incidents && recording && !dirty)
        {
            dirty = true;
            voice.SpeakAsync("Lap deleted");
        }
        incidents = count;

        if (!recording) return;
        var d = sdk.Data;
        rows.Add(FormattableString.Invariant(
            $"{d.GetFloat("Speed")},{pct},{lap.Lat[now]},{lap.Lon[now]},{d.GetFloat("Brake")},{d.GetFloat("Throttle")},{d.GetInt("Gear")},{(d.GetBool("BrakeABSactive") ? 1 : 0)},{d.GetFloat("SteeringWheelAngle")}"));
    }

    void Save()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                  "LapPace", $"{DateTime.Now:yyyy-MM-dd}");
        Directory.CreateDirectory(folder);
        var time = TimeSpan.FromSeconds(rows.Count / 60.0);
        var path = Path.Combine(folder, $"{DateTime.Now:HH-mm-ss} - {time:m\\.ss\\.fff}.csv");
        File.WriteAllLines(path, rows.Prepend(Columns));
        LapDone?.Invoke(path);
    }

    public void Dispose() { sdk.Stop(); voice.Dispose(); }
}