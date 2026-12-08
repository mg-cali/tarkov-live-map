namespace TarkovLiveMap.Models;

/// <summary>
/// Player world pose parsed from an Escape from Tarkov screenshot filename.
/// </summary>
public sealed record PlayerPose(
    double X,
    double Y,
    double Z,
    double YawDegrees,
    string SourceFileName,
    DateTimeOffset CapturedAt);
