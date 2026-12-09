using TarkovLiveMap.Models;

namespace TarkovLiveMap.Mapping;

/// <summary>
/// Converts EFT world coordinates to overlay positions using tarkov.dev maps.json
/// bounds + coordinateRotation (same model as the interactive Leaflet maps).
/// </summary>
public static class CoordinateTransform
{
    /// <summary>
    /// Projects world X/Z into normalized image coordinates (0–1, top-left origin)
    /// and adjusts facing for the map's coordinateRotation.
    /// </summary>
    public static MapOverlayPose ToOverlay(MapDefinition map, double worldX, double worldZ, double yawDegrees)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (map.Bounds is not { Length: >= 2 } ||
            map.Bounds[0] is not { Length: >= 2 } ||
            map.Bounds[1] is not { Length: >= 2 })
        {
            throw new ArgumentException("Map bounds must be [[x1,z1],[x2,z2]].", nameof(map));
        }

        // maps.json bounds are game X/Z corners before Leaflet rotation.
        // After applying the same rotation used by tarkov.dev, fit to axis-aligned image space.
        var b0 = Rotate(map.Bounds[0][0], map.Bounds[0][1], map.CoordinateRotation);
        var b1 = Rotate(map.Bounds[1][0], map.Bounds[1][1], map.CoordinateRotation);
        var p = Rotate(worldX, worldZ, map.CoordinateRotation);

        var minX = Math.Min(b0.X, b1.X);
        var maxX = Math.Max(b0.X, b1.X);
        var minZ = Math.Min(b0.Y, b1.Y);
        var maxZ = Math.Max(b0.Y, b1.Y);

        var width = maxX - minX;
        var height = maxZ - minZ;
        if (Math.Abs(width) < 1e-9 || Math.Abs(height) < 1e-9)
        {
            throw new InvalidOperationException($"Map '{map.Key}' has degenerate bounds.");
        }

        // Image Y grows downward; after 180° rotation, larger rotated-Z is toward the top of many maps.
        var normalizedX = (p.X - minX) / width;
        var normalizedY = (maxZ - p.Y) / height;

        var facing = AdjustFacing(yawDegrees, map.CoordinateRotation);
        return new MapOverlayPose(normalizedX, normalizedY, facing);
    }

    public static MapPoint Rotate(double x, double z, double rotationDegrees)
    {
        if (Math.Abs(rotationDegrees) < 1e-9)
        {
            return new MapPoint(x, z);
        }

        var radians = rotationDegrees * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var rotatedX = x * cos - z * sin;
        var rotatedZ = x * sin + z * cos;
        return new MapPoint(rotatedX, rotatedZ);
    }

    /// <summary>
    /// Facing on the map image. Mirrors tarkov.dev marker rotation:
    /// player yaw + coordinateRotation, with +180 for 90/270 maps.
    /// </summary>
    public static double AdjustFacing(double yawDegrees, double coordinateRotation)
    {
        var add = coordinateRotation;
        if (Math.Abs(coordinateRotation - 90) < 1e-6 || Math.Abs(coordinateRotation - 270) < 1e-6)
        {
            add += 180;
        }

        return NormalizeDegrees(yawDegrees + add);
    }

    public static double NormalizeDegrees(double degrees)
    {
        var value = degrees % 360.0;
        if (value < 0)
        {
            value += 360.0;
        }

        return value;
    }

    /// <summary>
    /// True when the world point lands on the map image, with a small margin
    /// for points that sit just past the drawn edge.
    /// </summary>
    public static bool Contains(MapDefinition map, double worldX, double worldZ, double margin = 0)
    {
        var overlay = ToOverlay(map, worldX, worldZ, 0);
        return overlay.NormalizedX >= -margin && overlay.NormalizedX <= 1 + margin &&
               overlay.NormalizedY >= -margin && overlay.NormalizedY <= 1 + margin;
    }

    public static double Area(MapDefinition map)
    {
        var (width, height) = Span(map);
        return Math.Abs(width * height);
    }

    private static (double Width, double Height) Span(MapDefinition map)
    {
        var b0 = Rotate(map.Bounds[0][0], map.Bounds[0][1], map.CoordinateRotation);
        var b1 = Rotate(map.Bounds[1][0], map.Bounds[1][1], map.CoordinateRotation);
        return (Math.Abs(b0.X - b1.X), Math.Abs(b0.Y - b1.Y));
    }
}
