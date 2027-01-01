namespace LapPace;

// Numbers for one sector, for "me" and the reference. 20 samples = 1% of the lap.
public class SectorData(Lap me, Lap reference, int from, int to)
{
    public Lap Me = me, Ref = reference;
    public int From = from, To = to;
    IEnumerable<int> All => Enumerable.Range(From, To - From + 1);
    public double Time(Lap l) => l.Time[To] - l.Time[From];
    public double Min(double[] v) => All.Min(k => v[k]);
    public double Max(double[] v) => All.Max(k => Math.Abs(v[k]));
    public double Seconds(Lap l, Func<int, bool> when) =>
        All.Where(k => k > From && when(k)).Sum(k => l.Time[k] - l.Time[k - 1]);
    public int First(Func<int, bool> when) => All.FirstOrDefault(when, -1);
    public double Full(Lap l) => All.Count(k => l.Throttle[k] > 0.97) * 100.0 / All.Count();
    public double Travel(Lap l) => All.Skip(1).Sum(k => Math.Abs(l.Steering[k] - l.Steering[k - 1]));
    public int BrakeStart(Lap l) => First(k => l.Brake[k] > 0.05);
    public int TurnIn(Lap l) => First(k => Math.Abs(l.Steering[k]) > 20);
    int Apex(Lap l) => All.MinBy(k => l.Speed[k]);
    public int Pickup(Lap l) { int a = Apex(l); return First(k => k >= a && l.Throttle[k] > 0.2); }
    public double Metres(Lap l, int a, int b) =>
    Enumerable.Range(a + 1, Math.Max(0, b - a)).Sum(k => l.Speed[k] / 3.6 * (l.Time[k] - l.Time[k - 1]));

    public bool BothBrake => BrakeStart(Me) >= 0 && BrakeStart(Ref) >= 0;
    public bool Lifts(Lap l)
    {
        int start = Pickup(l);
        if (start < 0) return false;
        double peak = 0;
        for (int k = start; k <= To; k++)
        {
            peak = Math.Max(peak, l.Throttle[k]);
            if (peak - l.Throttle[k] > 0.25) return true;
        }
        return false;
    }
    // Seconds from peak brake pressure to fully released
    public double Release(Lap l)
    {
        if (BrakeStart(l) < 0) return 0;
        int peak = All.MaxBy(k => l.Brake[k]), end = peak;
        while (end < To && l.Brake[end] > 0.05) end++;
        return l.Time[end] - l.Time[peak];
    }


    // Metres between braking points. Positive = you brake later than the reference
    public double BrakeOffset()
    {
        if (!BothBrake) return 0;
        int mine = BrakeStart(Me), theirs = BrakeStart(Ref);
        double m = Metres(Ref, Math.Min(mine, theirs), Math.Max(mine, theirs));
        return mine > theirs ? m : -m;
    }

    public double Peak(Lap l) => Max(l.Brake) * 100;

    // Distance from first touching the brake to releasing it
    public double BrakeLength(Lap l)
    {
        int start = BrakeStart(l), end = start;
        if (start < 0) return 0;
        while (end < To && l.Brake[end] > 0.05) end++;
        return Metres(l, start, end);
    }

    // Distance taken to reach 90% of peak pressure
    public double ToPeak(Lap l)
    {
        int start = BrakeStart(l);
        if (start < 0) return 0;
        double target = Max(l.Brake) * 0.9;
        return Metres(l, start, First(k => k >= start && l.Brake[k] >= target));
    }

    public static string Round5(double m) => $"{Math.Round(Math.Abs(m) / 5) * 5:F0} metres";
}

public static class TipRules
{
    // Order is priority: the first rule that fires is the one spoken.
    // To add a tip, add one line: (x => condition, x => "text"),
    static readonly (Func<SectorData, bool> When, Func<SectorData, string> Text)[] Rules =
    [
        (x => x.BrakeOffset() < -5, x => $"Brake {SectorData.Round5(x.BrakeOffset())} later, {x.Peak(x.Ref):F0}% pressure"),
        (x => x.BrakeOffset() > 5, x => $"Brake {SectorData.Round5(x.BrakeOffset())} earlier, {x.Peak(x.Ref):F0}% pressure"),
        (x => x.BrakeStart(x.Me) >= 0 && x.BrakeStart(x.Ref) < 0, x => "No need to brake here"),        
        (x => x.Release(x.Ref) - x.Release(x.Me) > 0.3, x => "Release the brake more slowly"),
        (x => x.Pickup(x.Me) >= 0 && x.Pickup(x.Ref) >= 0 && x.Pickup(x.Me) - x.Pickup(x.Ref) > 6, x => "Get back on throttle earlier"),
        (x => x.Full(x.Ref) - x.Full(x.Me) > 15, x => "More full throttle, lift less"),
        (x => x.Lifts(x.Me) && !x.Lifts(x.Ref), x => "Squeeze the throttle once, no second lift"),
        (x => x.Ref.Speed[x.To] - x.Me.Speed[x.To] > 5, x => "Improve exit speed"),
        (x => x.Seconds(x.Me, k => x.Me.Throttle[k] < 0.05 && x.Me.Brake[k] < 0.05) - x.Seconds(x.Ref, k => x.Ref.Throttle[k] < 0.05 && x.Ref.Brake[k] < 0.05) > 0.3, x => "Less coasting"),
        (x => x.BothBrake && Math.Abs(x.Peak(x.Me) - x.Peak(x.Ref)) > 10, x => $"Peak brake {x.Peak(x.Ref):F0}%, you used {x.Peak(x.Me):F0}%"),
        (x => x.BothBrake && x.ToPeak(x.Me) - x.ToPeak(x.Ref) > 10, x => "Build brake pressure faster"),
        (x => x.BothBrake && x.BrakeLength(x.Me) - x.BrakeLength(x.Ref) > 15, x => $"Braking zone {SectorData.Round5(x.BrakeLength(x.Me) - x.BrakeLength(x.Ref))} too long"),
        (x => x.Seconds(x.Me, k => x.Me.ABS[k] > 0.5) - x.Seconds(x.Ref, k => x.Ref.ABS[k] > 0.5) > 0.3, x => "Too much ABS, ease the peak brake"),
        (x => x.Min(x.Me.Gear) != x.Min(x.Ref.Gear), x => $"Try gear {x.Min(x.Ref.Gear):F0}"),
        (x => x.TurnIn(x.Me) >= 0 && x.TurnIn(x.Ref) >= 0 && x.TurnIn(x.Me) - x.TurnIn(x.Ref) < -6, x => "Turn in later"),
        (x => x.TurnIn(x.Me) >= 0 && x.TurnIn(x.Ref) >= 0 && x.TurnIn(x.Me) - x.TurnIn(x.Ref) > 6, x => "Turn in earlier"),
        (x => x.Max(x.Me.Steering) - x.Max(x.Ref.Steering) > 15, x => "Less steering, check entry speed and line"),
        (x => x.Travel(x.Me) - x.Travel(x.Ref) > 40, x => "Smoother hands"),
        (x => x.Seconds(x.Me, k => x.Me.Throttle[k] > 0.8 && Math.Abs(x.Me.Steering[k]) > 45) - x.Seconds(x.Ref, k => x.Ref.Throttle[k] > 0.8 && Math.Abs(x.Ref.Steering[k]) > 45) > 0.3, x => "Unwind the wheel before more throttle"),
        (x => x.Seconds(x.Me, k => x.Me.Throttle[k] > 0.2 && x.Me.Brake[k] > 0.1) - x.Seconds(x.Ref, k => x.Ref.Throttle[k] > 0.2 && x.Ref.Brake[k] > 0.1) > 0.3, x => "Don't overlap brake and throttle"),
        (x => x.Min(x.Ref.Speed) - x.Min(x.Me.Speed) > 4, x => $"Carry {x.Min(x.Ref.Speed) - x.Min(x.Me.Speed):F0} km/h more minimum speed"),
        (x => x.Ref.Speed[x.From] - x.Me.Speed[x.From] > 5, x => "You arrive slower, fix the previous exit"),
    ];

    public static List<string> For(SectorData x) => Rules.Where(r => r.When(x)).Select(r => r.Text(x)).ToList();
}
