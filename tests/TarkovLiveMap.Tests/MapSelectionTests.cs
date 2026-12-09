using TarkovLiveMap.Mapping;
using TarkovLiveMap.Models;

namespace TarkovLiveMap.Tests;

public class MapSelectionTests
{
    private static MapDefinition Customs() => new(
        "customs", "Customs", "customs", null, 180, [0, 0, 0, 0],
        [[698, -307], [-372, 237]], null, null);

    [Fact]
    public void Pick_ScreenshotOutsideGroundZero_UsesCustoms()
    {
        var maps = new MapDefinition[] { CoordinateTransformTests.GroundZero(), Customs() };

        // The position from 2026-12-08[10-30]_399.97, 2.42, 44.58 is not on Ground Zero.
        var picked = MapSelection.Pick(maps, 399.97, 44.58, maps[0], raidMapKey: null);

        Assert.NotNull(picked);
        Assert.Equal("customs", picked.Key);
        Assert.False(CoordinateTransform.Contains(maps[0], 399.97, 44.58));
        Assert.True(CoordinateTransform.Contains(picked, 399.97, 44.58));
    }

    [Fact]
    public void Pick_RaidLogWinsWhenThePointFitsThatMap()
    {
        var groundZero = CoordinateTransformTests.GroundZero();
        var customs = Customs();
        var maps = new MapDefinition[] { groundZero, customs };

        // A Ground Zero point also falls inside Customs' larger rectangle.
        var picked = MapSelection.Pick(maps, 50, 100, customs, raidMapKey: "ground-zero");

        Assert.Equal("ground-zero", picked!.Key);
    }

    [Fact]
    public void Pick_KeepsTheCurrentMapWhenThePointIsOnItAndNoRaidIsKnown()
    {
        var groundZero = CoordinateTransformTests.GroundZero();
        var maps = new MapDefinition[] { groundZero, Customs() };

        var picked = MapSelection.Pick(maps, 50, 100, groundZero, raidMapKey: null);

        Assert.Equal("ground-zero", picked!.Key);
    }
}
