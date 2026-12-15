using System.Threading;

namespace AcEvoGps.App.Tests;

public class MapControlTests
{
    static void OnSta(Action a)
    {
        Exception? err = null;
        var t = new Thread(() => { try { a(); } catch (Exception e) { err = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start(); t.Join();
        if (err != null) throw new Exception(err.Message, err);
    }

    [Fact]
    public void A_position_received_while_paused_is_the_first_fix()
    {
        var paused = new CarState { Status = CarStatus.Paused, HasPosition = true, X = 10, Z = 20 };
        Assert.True(MotionFilter.TakesPosition(paused, haveFix: false));    // started paused: show the car where it is
        Assert.False(MotionFilter.TakesPosition(paused, haveFix: true));    // paused later: keep the steady position
        Assert.False(MotionFilter.TakesPosition(new CarState { Status = CarStatus.Paused }, haveFix: false));
        Assert.True(MotionFilter.TakesPosition(new CarState { Status = CarStatus.Driving, HasPosition = true }, haveFix: true));
        Assert.False(MotionFilter.TakesPosition(new CarState { Status = CarStatus.InMenus, HasPosition = true }, haveFix: false));
    }

    [Fact]
    public void Leaving_a_plan_preview_without_a_position_keeps_the_map()
    {
        OnSta(() =>
        {
            var m = new MapControl { HasFix = false };
            m.ShowOverview(100, 200);
            m.ShowPlan(5000, 6000, 3f);
            m.HidePlan();
            Assert.True(m.Free);
            Assert.Equal((100f, 200f), m.FreeCentre);
        });
    }
}
