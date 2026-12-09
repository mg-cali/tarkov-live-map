using TarkovLiveMap.Watching;

namespace TarkovLiveMap.Tests;

public class RaidLocationTests
{
    [Fact]
    public void LatestMapKey_UsesTheLastLocationInTheLog()
    {
        const string log = """
            2026-12-09 10:00:00|Debug|application|TRACE-NetworkGameCreate profileStatus: 'Location: Customs, shortId: AAAA'
            2026-12-09 10:40:00|Debug|application|TRACE-NetworkGameCreate profileStatus: 'Location: Sandbox, shortId: BBBB'
            """;

        Assert.Equal("Sandbox", RaidLocation.LatestLocation(log));
        Assert.Equal("ground-zero", RaidLocation.LatestMapKey(log));
    }

    [Theory]
    [InlineData("Sandbox", "ground-zero")]
    [InlineData("Sandbox_high", "ground-zero")]
    [InlineData("bigmap", "customs")]
    [InlineData("TarkovStreets", "streets-of-tarkov")]
    [InlineData("RezervBase", "reserve")]
    [InlineData("factory4_night", "factory")]
    public void MapKeyFromLocation_MapsGameIds(string location, string mapKey)
    {
        Assert.Equal(mapKey, RaidLocation.MapKeyFromLocation(location));
    }

    [Fact]
    public void ReadLatestMapKey_ReadsTheNewestApplicationLog()
    {
        var root = Path.Combine(Path.GetTempPath(), "tarkov-logs-" + Guid.NewGuid().ToString("N"));
        var older = Path.Combine(root, "log_2026.12.08_10-00-00");
        var newer = Path.Combine(root, "log_2026.12.09_09-00-00");
        Directory.CreateDirectory(older);
        Directory.CreateDirectory(newer);
        File.WriteAllText(Path.Combine(older, "application.log"), "Location: Woods");
        File.WriteAllText(Path.Combine(newer, "application.log"), "Location: Interchange");
        // Directory enumeration orders by LastWriteTimeUtc, so make the newer file actually newer.
        File.SetLastWriteTimeUtc(Path.Combine(older, "application.log"), DateTime.UtcNow.AddHours(-5));
        File.SetLastWriteTimeUtc(Path.Combine(newer, "application.log"), DateTime.UtcNow);

        try
        {
            Assert.Equal("interchange", RaidLocation.ReadLatestMapKey(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
