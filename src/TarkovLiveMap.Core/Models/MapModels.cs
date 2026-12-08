namespace TarkovLiveMap.Models;

public sealed record MapDefinition(
    string Key,
    string DisplayName,
    string NormalizedName,
    string? SvgPath,
    double CoordinateRotation,
    double[] Transform,
    double[][] Bounds,
    string? Author,
    string? AuthorLink);

public sealed record MapMarker(
    string Id,
    string Name,
    string Kind,
    string? Faction,
    double X,
    double Y,
    double Z);

public sealed record MapPoint(double X, double Y);

/// <summary>
/// Normalized map coordinates in [0,1] image space (origin top-left),
/// plus facing angle in degrees clockwise from map-up.
/// </summary>
public sealed record MapOverlayPose(
    double NormalizedX,
    double NormalizedY,
    double FacingDegrees);
