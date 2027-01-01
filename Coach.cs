using System.IO;
using IRSDKSharper;
namespace LapPace;

public enum CoachLevel { TrackWalk, Acclimatization, Memory, Assist }

public class Coach : IDisposable
{
    const double BeepLead = 0.25, CallLead = 4, TipLead = 8;   // seconds: tune to taste
    const string Columns = "Speed,LapDistPct,Lat,Lon,Brake,Throttle,Gear,ABSActive,SteeringWheelAngle,Time,LapTime";
    readonly IRacingSdk sdk = new();
    readonly Voice voice = new();
    Lap lap;
    int[] points = [];               // braking points
    readonly List<string> rows = new();
    readonly HashSet<string> fired = new();
    readonly Dictionary<int, double> entered = new(), previous = new();
    double length;                 // track length in metres
    List<Sector> sectors;
    double pct, lastPct = -1, session, lastSession, lapStart, speed, myMin, best = double.MaxValue;
    int corner = -1, incidents = -1;
    bool recording, dirty;

    public CoachLevel Level { get; set; }
    public event Action<string>? LapDone;
    public void SetSectors(List<Sector> s) => sectors = s;

    public bool UseNotes { get; set; }                      // pace notes instead of tips
    public (int Index, string Text)[] Notes { get; set; } = [];

    public string? VoiceName { set => voice.Name = value; }

    // Recalculates track length and braking points for a new reference lap
    public void SetReference(Lap reference)
    {
        lap = reference;
        double metres = 0;
        var found = new List<int>();
        int lastBrake = -100;
        for (int i = 0; i < Lap.N; i++)
        {
            if (i > 0) metres += lap.Speed[i] / 3.6 * (lap.Time[i] - lap.Time[i - 1]);
            if (lap.Brake[i] > 0.1)
            {
                if (i - lastBrake > 60) found.Add(i);
                lastBrake = i;
            }
        }
        length = metres;
        points = found.ToArray();   // swapped in one step: telemetry runs on another thread
    }

    public Coach(Lap reference, List<Sector> sectorList, CoachLevel level)
    {
        lap = reference;
        sectors = sectorList;
        Level = level;
        SetReference(reference);
        sdk.OnException += ex => System.Diagnostics.Debug.WriteLine(ex);
        sdk.OnTelemetryData += Tick;
        sdk.UpdateInterval = 1;
        sdk.Start();
    }

    // Seconds until a point, at your current speed (negative once passed)
    double Ahead(int index)
    {
        double d = index / (Lap.N - 1.0) - pct;
        if (d > 0.5) d -= 1;
        if (d < -0.5) d += 1;
        return d * length / Math.Max(speed, 5);
    }

    // True once, when the point becomes "lead" seconds away
    bool Due(string key, int index, double lead)
    {
        double s = Ahead(index);
        if (s > lead + 3 || s < -3) { fired.Remove(key); return false; }
        return s <= lead && s > lead - 1 && fired.Add(key);
    }

    bool Crossed(int index)
    {
        double x = index / (Lap.N - 1.0) % 1;
        return pct < lastPct - 0.5 ? x > lastPct || x <= pct : x > lastPct && x <= pct;
    }

    void Tick()
    {
        var d = sdk.Data;
        if (!d.GetBool("IsOnTrack")) { lastPct = -1; corner = -1; recording = false; entered.Clear(); return; }
        pct = d.GetFloat("LapDistPct");
        session = d.GetDouble("SessionTime");
        speed = d.GetFloat("Speed");

        if (lastPct >= 0)
        {
            SectorFeedback();
            Record();
            BrakeCalls();
            if (UseNotes) PaceCalls(); else SectorTips();
        }
        lastPct = pct;
        lastSession = session;

        // Braking calls are silent in pace note mode, so nothing waits for them
        double next = UseNotes ? 99 : points.Select(p => Ahead(p) - CallLead).Where(s => s > 0).DefaultIfEmpty(99).Min();
        voice.Pump(next);
    }

    void BrakeCalls()
    {
        foreach (int p in points)
        {
            var zone = Enumerable.Range(p, Math.Min(120, Lap.N - 1 - p) + 1);
            if (Due("call" + p, p, CallLead) && !UseNotes)
            {
                var call = $"Gear {zone.Min(i => lap.Gear[i]):F0}";
                if (Level <= CoachLevel.Acclimatization)
                    call = $"Braking soon, {call}, target {zone.Min(i => lap.Speed[i]):F0} kilometres per hour";
                voice.Say(call, 1, 2);
            }
            if (Due("beep" + p, p, BeepLead))
            {
                Task.Run(() => Console.Beep(1000, 200));
                corner = p;
                myMin = 999;
            }
        }

        if (corner < 0) return;
        myMin = Math.Min(myMin, speed * 3.6);
        int end = Math.Min(corner + 120, Lap.N - 1);
        if (!Crossed(end)) return;
        double refMin = Enumerable.Range(corner, end - corner + 1).Min(i => lap.Speed[i]);
        if (!UseNotes && Level == CoachLevel.Acclimatization && refMin - myMin > 5)
            voice.Say($"{refMin - myMin:F0} kilometres per hour slow at the apex", 2, 6);
        corner = -1;
    }

    void PaceCalls()
    {
        var notes = Notes;   // the UI may swap the array while we read it
        for (int i = 0; i < notes.Length; i++)
            if (Due("note" + i, notes[i].Index, CallLead))
                voice.Say(notes[i].Text, 1, 4);
    }

    IEnumerable<Sector> Focus()
    {
        var losing = sectors.Where(s => s.Lost >= 0.05);
        return Level == CoachLevel.Memory ? losing.OrderByDescending(s => s.Lost).Take(2) : losing;
    }

    void SectorTips()
    {
        if (Level == CoachLevel.Assist) return;
        foreach (var s in Focus())
            if (Due("tip" + s.Number, s.From, TipLead))
                voice.Say((Level == CoachLevel.TrackWalk ? s.All : s.Tip)
                    .Replace("km/h", "kilometres per hour"), 2, 7);
    }

    // Praise when a sector with a tip matches the reference or improves
    void SectorFeedback()
    {
        var focus = Focus().Select(s => s.Number).ToHashSet();
        foreach (var s in sectors)
            if (Crossed(s.To) && entered.Remove(s.Number, out double start))
            {
                double time = session - start, target = lap.Time[s.To] - lap.Time[s.From];
                bool wanted = !UseNotes && focus.Contains(s.Number) &&
                              (Level == CoachLevel.Acclimatization || Level == CoachLevel.Memory);
                if (wanted && time - target < 0.05)
                    voice.Say($"Great, sector {s.Number} is on pace", 3, 5);
                else if (wanted && previous.TryGetValue(s.Number, out double before) && before - time > 0.15)
                    voice.Say($"Better, sector {s.Number} is improving", 3, 5);
                previous[s.Number] = time;
            }
        foreach (var s in sectors)
            if (Crossed(s.From)) entered[s.Number] = session;
    }

    void Record()
    {
        if (pct < lastPct - 0.5)
        {
            // Interpolate the exact moment the line was crossed
            double f = (1 - lastPct) / (1 - lastPct + pct);
            double line = lastSession + f * (session - lastSession);
            if (recording && !dirty && rows.Count > 600) Save(line - lapStart);
            rows.Clear();
            recording = true;
            dirty = false;
            lapStart = line;
        }
        if (Level == CoachLevel.TrackWalk) dirty = true;   // don't keep slow laps

        var d = sdk.Data;
        int count = d.GetInt("PlayerCarMyIncidentCount");
        if (incidents >= 0 && count > incidents && recording && !dirty)
        {
            dirty = true;
            voice.Say("Lap deleted", 0, 10);
        }
        incidents = count;

        if (!recording) return;
        int now = (int)(Math.Clamp(pct, 0, 1) * (Lap.N - 1));
        rows.Add(FormattableString.Invariant(
            $"{d.GetFloat("Speed")},{pct},{lap.Lat[now]},{lap.Lon[now]},{d.GetFloat("Brake")},{d.GetFloat("Throttle")},{d.GetInt("Gear")},{(d.GetBool("BrakeABSactive") ? 1 : 0)},{d.GetFloat("SteeringWheelAngle")},{session - lapStart}"));
    }

    void Save(double lapTime)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                  "LapPace", $"{DateTime.Now:yyyy-MM-dd}");
        Directory.CreateDirectory(folder);
        var time = TimeSpan.FromSeconds(lapTime);
        var path = Path.Combine(folder, $"{DateTime.Now:HH-mm-ss} - {time:m\\.ss\\.fff}.csv");
        File.WriteAllLines(path, rows.Select(r => FormattableString.Invariant($"{r},{lapTime}")).Prepend(Columns));
        if (lapTime < best)
        {
            if (best < double.MaxValue) voice.Say("Nice work, best lap of this session", 0, 10);
            best = lapTime;
        }
        LapDone?.Invoke(path);
    }

    public void Dispose() { sdk.Stop(); voice.Dispose(); }
}
