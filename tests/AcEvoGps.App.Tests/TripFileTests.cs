namespace AcEvoGps.App.Tests;

public class TripFileTests
{
    static string File(string mode) =>
        "{\"format\":\"acevogps-trip\",\"version\":1,\"trips\":[{\"name\":\"t\",\"mode\":\"" + mode + "\",\"dest\":{\"x\":1,\"z\":2,\"name\":\"d\"}}]}";

    [Theory]
    [InlineData("SCENIC", "SCENIC")]
    [InlineData("scenic", "SCENIC")]
    [InlineData("FASTEST", "FASTEST")]
    [InlineData("HEAVY", "FASTEST")]     // the truck modes of the ETS2/ATS app are not route modes here
    [InlineData("TOURIST", "FASTEST")]
    [InlineData("", "FASTEST")]
    public void Trip_modes_are_fastest_and_scenic(string written, string read)
    {
        var r = TripFile.Parse(File(written));
        Assert.Null(r.Error);
        Assert.Equal(read, Assert.Single(r.Trips).Mode);
    }

    [Fact]
    public void A_trip_without_a_mode_is_fastest()
    {
        var r = TripFile.Parse("{\"format\":\"acevogps-trip\",\"trips\":[{\"dest\":{\"x\":1,\"z\":2}}]}");
        Assert.Equal("FASTEST", Assert.Single(r.Trips).Mode);
    }
}
