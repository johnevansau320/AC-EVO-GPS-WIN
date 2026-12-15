namespace AcEvoGps.App;

public enum GateState { Guide, Hold, OnRaceway }

/// <summary>
/// Decides whether route guidance runs. It holds (the route stays, no prompts, no off-route counting) while the game is not giving a
/// driving position, and while the car is on the Nordschleife and for 3 s after it leaves, so a lap is never treated as being off route.
/// </summary>
public sealed class GuidanceGate
{
    public const long RacewayGraceMs = 3000;
    long racewayUntil = long.MinValue;

    public GateState Update(CarStatus status, bool onRaceway, long nowMs)
    {
        if (status != CarStatus.Driving) return GateState.Hold;
        if (onRaceway) racewayUntil = nowMs + RacewayGraceMs;
        return nowMs < racewayUntil ? GateState.OnRaceway : GateState.Guide;
    }
}
