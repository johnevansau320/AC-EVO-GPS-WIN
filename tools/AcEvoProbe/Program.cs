// AcEvoProbe: throwaway spike. Shows AC EVO's live position, heading and speed, to prove free roam publishes them.
// Keys: S = scan the graphics block for the player's position, Q = quit. Everything printed is also written to recordings\probe-<time>.log.
using System.Globalization;
using AcEvoGps;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;

Directory.CreateDirectory("recordings");
string logPath = Path.GetFullPath(Path.Combine("recordings", $"probe-{DateTime.Now:yyyy-MM-dd_HHmmss}.log"));
using var log = new StreamWriter(logPath, append: false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
void Out(string line) { Console.WriteLine(line); log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {line}"); }

Out($"AcEvoProbe - log: {logPath}");
Out("Keys: S = scan for the position in the graphics block, Q = quit");

using var mem = new EvoSharedMemory();
string lastHeader = "";
long lastWait = 0;

while (true)
{
    if (!Console.IsInputRedirected && Console.KeyAvailable)
    {
        var key = Console.ReadKey(intercept: true).Key;
        if (key == ConsoleKey.Q) break;
        if (key == ConsoleKey.S && mem.IsOpen && mem.TryRead(out var snap) && snap.HasPosition)
        {
            var hits = CoordScan.FindTriples(mem.RawGraphics, snap.Position, 2f);
            Out($"SCAN position {Fmt(snap.Position)} found in graphics at offsets: {(hits.Count == 0 ? "none" : string.Join(", ", hits))}");
        }
        else if (key == ConsoleKey.S) Out("SCAN needs a live position");
    }

    if (!mem.IsOpen && !mem.TryOpen())
    {
        if (Environment.TickCount64 - lastWait >= 2000) { Out("AC EVO not running - waiting..."); lastWait = Environment.TickCount64; }
        lastHeader = "";
        Thread.Sleep(200);
        continue;
    }

    if (!mem.TryRead(out var s)) { Out("AC EVO closed - waiting..."); continue; }

    string header = $"sm_version={s.SmVersion} ac_evo_version={s.GameVersion} session={s.Session}({(int)s.Session}) " +
                    $"track='{s.Track}' config='{s.TrackConfiguration}' lat={s.Latitude:F5} lon={s.Longitude:F5}";
    if (header != lastHeader) { Out("SESSION " + header); lastHeader = header; }

    double headingDeg = s.HeadingRad * 180 / Math.PI;
    double velHeadingDeg = Math.Atan2(s.Velocity.X, s.Velocity.Z) * 180 / Math.PI;
    Out($"{s.Status}({(int)s.Status}) | pos {(s.HasPosition ? Fmt(s.Position) : "none")} | heading {headingDeg,7:F1}° | " +
        $"vel-heading {velHeadingDeg,7:F1}° | vel {Fmt(s.Velocity)} | {s.SpeedKmh,6:F1} km/h | packet {s.PhysicsPacketId}");
    Thread.Sleep(200);
}

static string Fmt(Vec3 v) => $"{v.X,10:F2} {v.Y,8:F2} {v.Z,10:F2}";
