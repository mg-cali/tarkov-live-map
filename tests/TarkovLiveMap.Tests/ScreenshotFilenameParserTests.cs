using TarkovLiveMap.Parsing;

namespace TarkovLiveMap.Tests;

public class ScreenshotFilenameParserTests
{
    [Theory]
    [InlineData(
        "2026-08-30[17-30]_388.36, 2.64, -114.48_0.00027, 0.98771, -0.00171, 0.15626_8.60 (0).png",
        388.36, 2.64, -114.48)]
    [InlineData(
        "2025-03-30[21-04]_175.30, 1.37, 150.68_-0.01464, 0.98439, -0.14329, -0.10113_9.53 (0).png",
        175.30, 1.37, 150.68)]
    [InlineData(
        "2026-09-04[18-33]_7.86, 38.06, -27.57_-0.03307, -0.13322, 0.00384, -0.99053_21.87 (0).png",
        7.86, 38.06, -27.57)]
    public void TryParse_ReadsWorldPosition(string fileName, double x, double y, double z)
    {
        var ok = ScreenshotFilenameParser.TryParse(fileName, out var pose);

        Assert.True(ok);
        Assert.Equal(x, pose.X, 2);
        Assert.Equal(y, pose.Y, 2);
        Assert.Equal(z, pose.Z, 2);
        Assert.Equal(fileName, pose.SourceFileName);
    }

    [Fact]
    public void TryParse_IgnoresMenuScreenshotsWithoutCoordinates()
    {
        var ok = ScreenshotFilenameParser.TryParse("2026-01-01[12-00]_menu (0).png", out _);
        Assert.False(ok);
    }

    [Fact]
    public void QuaternionToYaw_IsFiniteForSampleValues()
    {
        var yaw = ScreenshotFilenameParser.QuaternionToYawDegrees(
            0.00027, 0.98771, -0.00171, 0.15626);

        Assert.InRange(yaw, -180, 180);
        Assert.False(double.IsNaN(yaw));
    }
}
