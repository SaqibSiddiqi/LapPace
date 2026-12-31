using System.Speech.Synthesis;
namespace LapPace;

// Speaks one message at a time, most important first. Nothing is interrupted.
// Priority: 0 lap messages, 1 braking calls, 2 tips, 3 praise.
public class Voice : IDisposable
{
    readonly SpeechSynthesizer synth = new();
    readonly List<(int Priority, long Expires, string Text)> queue = new();
    readonly object gate = new();
    bool speaking, closed;

    public Voice() => synth.SpeakCompleted += (_, _) => { lock (gate) speaking = false; };

    public string? Name { get; set; }   // applied before the next message

    public static List<string> Installed()
    {
        using var s = new SpeechSynthesizer();
        return s.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo.Name).ToList();
    }

    public void Say(string text, int priority, double keepSeconds)
    {
        lock (gate) queue.Add((priority, Environment.TickCount64 + (long)(keepSeconds * 1000), text));
    }

    // Called every tick. Long messages wait if a braking call is due soon.
    public void Pump(double secondsToNextCall)
    {
        lock (gate)
        {
            if (speaking || closed) return;
            queue.RemoveAll(m => m.Expires < Environment.TickCount64);
            foreach (var m in queue.OrderBy(m => m.Priority).ToList())
            {
                double length = 0.5 + m.Text.Split(' ').Length * 0.4;
                if (m.Priority > 1 && length > secondsToNextCall) continue;
                queue.Remove(m);
                speaking = true;
                if (Name != null && synth.Voice.Name != Name) synth.SelectVoice(Name);
                synth.SpeakAsync(m.Text);
                return;
            }
        }
    }

    public void Dispose() { lock (gate) closed = true; synth.Dispose(); }
}
