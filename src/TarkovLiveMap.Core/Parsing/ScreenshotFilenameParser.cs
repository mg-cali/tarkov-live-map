using System.Globalization;
using System.Text.RegularExpressions;
using TarkovLiveMap.Models;

namespace TarkovLiveMap.Parsing;

/// <summary>
/// Parses Escape from Tarkov screenshot filenames that embed world position and camera quaternion.
/// Format verified against TarkovMonitor and community reports (2025–2026):
/// YYYY-MM-DD[HH-MM]_X, Y, Z_QX, QY, QZ, QW[_inGameTime] (N).png
/// </summary>
public static partial class ScreenshotFilenameParser
{
    // Captures position + quaternion; trailing in-game time before "(N)" is optional/ignored.
    [GeneratedRegex(
        @"^\d{4}-\d{2}-\d{2}\[\d{2}-\d{2}\]_?" +
        @"(?<x>-?\d+\.\d+),\s*(?<y>-?\d+\.\d+),\s*(?<z>-?\d+\.\d+)_?" +
        @"(?<qx>-?\d+\.\d+),\s*(?<qy>-?\d+\.\d+),\s*(?<qz>-?\d+\.\d+),\s*(?<qw>-?\d+\.\d+)" +
        @".*\(\d+\)\.png$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ScreenshotNameRegex();

    public static bool TryParse(string fileName, out PlayerPose pose)
    {
        pose = null!;
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var name = Path.GetFileName(fileName);
        var match = ScreenshotNameRegex().Match(name);
        if (!match.Success)
        {
            return false;
        }

        if (!TryParseDouble(match.Groups["x"].Value, out var x) ||
            !TryParseDouble(match.Groups["y"].Value, out var y) ||
            !TryParseDouble(match.Groups["z"].Value, out var z) ||
            !TryParseDouble(match.Groups["qx"].Value, out var qx) ||
            !TryParseDouble(match.Groups["qy"].Value, out var qy) ||
            !TryParseDouble(match.Groups["qz"].Value, out var qz) ||
            !TryParseDouble(match.Groups["qw"].Value, out var qw))
        {
            return false;
        }

        var yaw = QuaternionToYawDegrees(qx, qy, qz, qw);
        pose = new PlayerPose(x, y, z, yaw, name, DateTimeOffset.UtcNow);
        return true;
    }

    /// <summary>
    /// Matches TarkovMonitor's QuarternionsToYaw parameter remapping:
    /// filename (qx,qy,qz,qw) → formula inputs (x=qx, z=qy, y=qz, w=qw).
    /// </summary>
    public static double QuaternionToYawDegrees(double qx, double qy, double qz, double qw)
    {
        var x = qx;
        var z = qy;
        var y = qz;
        var w = qw;

        var sinyCosp = 2.0 * (w * z + x * y);
        var cosyCosp = 1.0 - 2.0 * (y * y + z * z);
        var yaw = Math.Atan2(sinyCosp, cosyCosp) * (180.0 / Math.PI);
        return yaw;
    }

    private static bool TryParseDouble(string value, out double result) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
}
