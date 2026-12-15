// AcEvoRecorder: logs a free-roam drive to CSV, with F9 markers at known spots (for calibration and map checks).
// Usage: AcEvoRecorder [--markers markers.txt] [--out recordings\<yyyy-MM-dd_HHmm>.csv]
using System.Globalization;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using AcEvoGps;
using AcEvoGps.Recording;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;

string? markersPath = null;
string outPath = Path.Combine("recordings", $"{DateTime.Now:yyyy-MM-dd_HHmm}.csv");
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--markers" && i + 1 < args.Length) markersPath = args[++i];
    else if (args[i] == "--out" && i + 1 < args.Length) outPath = args[++i];
    else { Console.Error.WriteLine($"Unknown argument: {args[i]}\nUsage: AcEvoRecorder [--markers markers.txt] [--out file.csv]"); return 2; }
}

var planned = markersPath is null ? new List<string>()
    : File.ReadAllLines(markersPath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
var markers = new MarkerQueue(planned);

bool stop = false;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop = true; };

using var speech = new SpeechSynthesizer();
speech.SetOutputToDefaultAudioDevice();
void Say(string text) { Console.WriteLine($"  [voice] {text}"); speech.SpeakAsyncCancelAll(); speech.SpeakAsync(text); }

using var writer = new RecordingWriter(outPath);
using var mem = new EvoSharedMemory();
var gate = new SampleGate(TimeSpan.FromMilliseconds(500), 10f);

Console.WriteLine($"AcEvoRecorder - writing {Path.GetFullPath(outPath)}");
Console.WriteLine($"{planned.Count} planned markers. Press F9 in the game to mark a spot. Ctrl+C to stop.");
if (markers.Peek() is { } first) Console.WriteLine($"First marker: {first}");

const int VK_F9 = 0x78;
bool f9WasDown = false, wasOpen = false;
long samples = 0, lastWait = 0, lastStatus = 0;
string lastMarker = "-";

while (!stop)
{
    if (!mem.IsOpen && !mem.TryOpen())
    {
        if (wasOpen) { Console.WriteLine("AC EVO closed - waiting (the recording continues in the same file)"); wasOpen = false; }
        else if (Environment.TickCount64 - lastWait >= 5000) { Console.WriteLine("AC EVO not running - waiting..."); lastWait = Environment.TickCount64; }
        Thread.Sleep(200);
        continue;
    }
    wasOpen = true;
    if (!mem.TryRead(out var s)) continue;

    long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    if (gate.ShouldRecord(now, s)) { writer.WriteSample(now, s); samples++; }

    bool f9Down = (GetAsyncKeyState(VK_F9) & 0x8000) != 0;
    if (f9Down && !f9WasDown)
    {
        if (s.Status == EvoStatus.Live && s.HasPosition)
        {
            string name = markers.Next();
            writer.WriteSample(now, s, name);
            lastMarker = name;
            Say(markers.Peek() is { } next ? $"Marked {name}. Next: {next}" : $"Marked {name}.");
        }
        else Say("No position");
    }
    f9WasDown = f9Down;

    if (Environment.TickCount64 - lastStatus >= 2000)
    {
        Console.WriteLine($"{s.Status} | {(s.HasPosition ? $"{s.Position.X:F1} {s.Position.Z:F1}" : "no position")} | {s.SpeedKmh:F0} km/h | samples {samples} | last marker: {lastMarker}");
        lastStatus = Environment.TickCount64;
    }
    Thread.Sleep(50);
}

Console.WriteLine($"Stopped. {samples} samples in {Path.GetFullPath(outPath)}");
return 0;

[DllImport("user32.dll")]
static extern short GetAsyncKeyState(int vKey);
