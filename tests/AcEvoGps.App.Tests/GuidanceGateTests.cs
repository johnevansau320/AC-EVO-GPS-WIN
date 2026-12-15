namespace AcEvoGps.App.Tests;

public class GuidanceGateTests
{
    [Theory]
    [InlineData(CarStatus.NotRunning, GateState.Hold)]
    [InlineData(CarStatus.InMenus, GateState.Hold)]
    [InlineData(CarStatus.NotFreeRoam, GateState.Hold)]
    [InlineData(CarStatus.Paused, GateState.Hold)]
    [InlineData(CarStatus.NoCalibration, GateState.Hold)]
    [InlineData(CarStatus.Driving, GateState.Guide)]
    public void Guidance_gate_holds_while_not_driving(CarStatus status, GateState expected)
    {
        Assert.Equal(expected, new GuidanceGate().Update(status, false, 0));
    }

    [Fact]
    public void Guidance_gate_holds_on_raceway_and_resumes()
    {
        var g = new GuidanceGate();

        Assert.Equal(GateState.OnRaceway, g.Update(CarStatus.Driving, true, 0));
        Assert.Equal(GateState.OnRaceway, g.Update(CarStatus.Driving, false, 1000));
        Assert.Equal(GateState.OnRaceway, g.Update(CarStatus.Driving, false, 2999));
        Assert.Equal(GateState.Guide, g.Update(CarStatus.Driving, false, 4100));
    }

    [Fact]
    public void Leaving_the_raceway_while_paused_still_waits_after_driving_resumes()
    {
        var g = new GuidanceGate();

        Assert.Equal(GateState.OnRaceway, g.Update(CarStatus.Driving, true, 0));
        Assert.Equal(GateState.Hold, g.Update(CarStatus.Paused, true, 500));
        Assert.Equal(GateState.OnRaceway, g.Update(CarStatus.Driving, true, 600));
    }
}
