using TarkovLiveMap.Mapping;
using TarkovLiveMap.Models;

namespace TarkovLiveMap.Tests;

public class CoordinateTransformTests
{
    private static MapDefinition Customs() => new(
        Key: "customs",
        DisplayName: "Customs",
        NormalizedName: "customs",
        SvgPath: "https://assets.tarkov.dev/maps/svg/Customs.svg",
        CoordinateRotation: 180,
        Transform: [0.239, 168.65, 0.239, 136.35],
        Bounds:
        [
            [698, -307],
            [-372, 237],
        ],
        Author: "Shebuka",
        AuthorLink: "https://github.com/the-hideout/tarkov-dev-svg-maps/");

    [Fact]
    public void ToOverlay_MapsBoundsCornersIntoUnitSquare()
    {
        var map = Customs();

        var topLeftish = CoordinateTransform.ToOverlay(map, 698, -307, 0);
        var bottomRightish = CoordinateTransform.ToOverlay(map, -372, 237, 0);

        Assert.InRange(topLeftish.NormalizedX, -0.01, 1.01);
        Assert.InRange(topLeftish.NormalizedY, -0.01, 1.01);
        Assert.InRange(bottomRightish.NormalizedX, -0.01, 1.01);
        Assert.InRange(bottomRightish.NormalizedY, -0.01, 1.01);

        // Opposite corners should land near opposite overlay edges after 180° rotation.
        Assert.True(Math.Abs(topLeftish.NormalizedX - bottomRightish.NormalizedX) > 0.8);
        Assert.True(Math.Abs(topLeftish.NormalizedY - bottomRightish.NormalizedY) > 0.8);
    }

    [Fact]
    public void ToOverlay_CenterIsNearHalf()
    {
        var map = Customs();
        var midX = (698 + -372) / 2.0;
        var midZ = (-307 + 237) / 2.0;

        var overlay = CoordinateTransform.ToOverlay(map, midX, midZ, 45);

        Assert.InRange(overlay.NormalizedX, 0.45, 0.55);
        Assert.InRange(overlay.NormalizedY, 0.45, 0.55);
    }

    [Fact]
    public void AdjustFacing_AddsCoordinateRotation()
    {
        Assert.Equal(225, CoordinateTransform.AdjustFacing(45, 180), 3);
        Assert.Equal(315, CoordinateTransform.AdjustFacing(45, 90), 3); // 90 maps also get +180
    }

    [Fact]
    public void Rotate_180FlipsAxes()
    {
        var rotated = CoordinateTransform.Rotate(10, 20, 180);
        Assert.Equal(-10, rotated.X, 6);
        Assert.Equal(-20, rotated.Y, 6);
    }

    [Fact]
    public void ToOverlay_InterchangeScreenshotLandsOnTheImage()
    {
        // Worked example: filename position 7.86, _, -27.57 on Interchange
        // is about 57% across and 48% down the map image.
        var map = new MapDefinition(
            "interchange", "Interchange", "interchange", null, 180, [0, 0, 0, 0],
            [[598, -442], [-433, 426]], null, null);

        var overlay = CoordinateTransform.ToOverlay(map, 7.86, -27.57, 0);

        Assert.InRange(overlay.NormalizedX, 0.56, 0.59);
        Assert.InRange(overlay.NormalizedY, 0.46, 0.49);
        Assert.True(CoordinateTransform.Contains(map, 7.86, -27.57));
    }

    [Fact]
    public void ToOverlay_GroundZeroNakataniLabelIsOnTheSouthEdge()
    {
        var map = GroundZero();
        var overlay = CoordinateTransform.ToOverlay(map, 2, 324, 0);

        Assert.InRange(overlay.NormalizedX, 0.68, 0.74);
        Assert.InRange(overlay.NormalizedY, 0.89, 0.95);
    }

    internal static MapDefinition GroundZero() => new(
        "ground-zero", "Ground Zero", "ground-zero", null, 180, [0, 0, 0, 0],
        [[249, -124], [-99, 364]], null, null);
}
