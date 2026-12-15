using System.Windows;

namespace AcEvoGps.App;

/// <summary>Cuts an area ring at the near edge of the tilted view, so a big area that reaches behind the camera is still filled up to it.</summary>
public static class RingClip
{
    /// <summary>Sutherland–Hodgman against the half-plane Y ≥ <paramref name="yCut"/> (flat screen coordinates). Clears and fills <paramref name="output"/>.</summary>
    public static void ClipBelow(IReadOnlyList<Point> ring, double yCut, List<Point> output)
    {
        output.Clear();
        if (ring.Count == 0) return;
        var prev = ring[^1]; bool pin = prev.Y >= yCut;
        foreach (var cur in ring)
        {
            bool cin = cur.Y >= yCut;
            if (cin != pin)
            {
                double t = (yCut - prev.Y) / (cur.Y - prev.Y);
                output.Add(new Point(prev.X + (cur.X - prev.X) * t, yCut));
            }
            if (cin) output.Add(cur);
            prev = cur; pin = cin;
        }
    }
}
