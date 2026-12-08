using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using TarkovLiveMap.Mapping;
using TarkovLiveMap.Models;

namespace TarkovLiveMap.Services;

public sealed class LiveMapState
{
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<Guid, StreamWriter> _sseClients = new();

    public event EventHandler? Changed;

    public int Port { get; set; } = 8787;

    public IReadOnlyList<MapDefinition> Maps { get; private set; } = [];

    public MapDefinition? SelectedMap { get; private set; }

    public PlayerPose? LatestPose { get; private set; }

    public MapOverlayPose? OverlayPose { get; private set; }

    public IReadOnlyList<MapMarker> Markers { get; private set; } = [];

    public string Status { get; private set; } = "Starting…";

    public string? LanUrl { get; private set; }

    public void SetMaps(IReadOnlyList<MapDefinition> maps)
    {
        lock (_gate)
        {
            Maps = maps;
            if (SelectedMap is null && maps.Count > 0)
            {
                SelectedMap = maps.FirstOrDefault(m => m.Key.Equals("customs", StringComparison.OrdinalIgnoreCase))
                              ?? maps[0];
            }
            else if (SelectedMap is not null)
            {
                SelectedMap = maps.FirstOrDefault(m => m.Key.Equals(SelectedMap.Key, StringComparison.OrdinalIgnoreCase))
                              ?? SelectedMap;
            }
        }

        RecomputeOverlay();
        RaiseChanged();
        Broadcast();
    }

    public void SelectMap(string key)
    {
        lock (_gate)
        {
            SelectedMap = Maps.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        }

        RecomputeOverlay();
        RaiseChanged();
        Broadcast();
    }

    public void SetMarkers(IReadOnlyList<MapMarker> markers)
    {
        lock (_gate)
        {
            Markers = markers;
        }

        RaiseChanged();
        Broadcast();
    }

    public void SetPose(PlayerPose pose)
    {
        lock (_gate)
        {
            LatestPose = pose;
        }

        RecomputeOverlay();
        RaiseChanged();
        Broadcast();
    }

    public void SetStatus(string status)
    {
        lock (_gate)
        {
            Status = status;
        }

        RaiseChanged();
    }

    public void SetLanUrl(string? url)
    {
        lock (_gate)
        {
            LanUrl = url;
        }

        RaiseChanged();
    }

    public Guid AddSseClient(StreamWriter writer)
    {
        var id = Guid.NewGuid();
        _sseClients[id] = writer;
        return id;
    }

    public void RemoveSseClient(Guid id) => _sseClients.TryRemove(id, out _);

    public string ToJsonSnapshot()
    {
        lock (_gate)
        {
            var markerDtos = new List<object>();
            if (SelectedMap is not null)
            {
                foreach (var marker in Markers)
                {
                    var overlay = CoordinateTransform.ToOverlay(SelectedMap, marker.X, marker.Z, 0);
                    markerDtos.Add(new
                    {
                        id = marker.Id,
                        name = marker.Name,
                        kind = marker.Kind,
                        faction = marker.Faction,
                        x = overlay.NormalizedX,
                        y = overlay.NormalizedY,
                        worldX = marker.X,
                        worldY = marker.Y,
                        worldZ = marker.Z,
                    });
                }
            }

            var payload = new
            {
                status = Status,
                map = SelectedMap is null ? null : new
                {
                    key = SelectedMap.Key,
                    name = SelectedMap.DisplayName,
                    normalizedName = SelectedMap.NormalizedName,
                    // Serve via local proxy so the browser loads same-origin map art.
                    svgPath = string.IsNullOrWhiteSpace(SelectedMap.SvgPath)
                        ? null
                        : $"/api/map-image?key={Uri.EscapeDataString(SelectedMap.Key)}",
                    sourceSvgPath = SelectedMap.SvgPath,
                    author = SelectedMap.Author,
                    authorLink = SelectedMap.AuthorLink,
                    coordinateRotation = SelectedMap.CoordinateRotation,
                },
                maps = Maps.Select(m => new { key = m.Key, name = m.DisplayName }),
                player = OverlayPose is null || LatestPose is null ? null : new
                {
                    x = OverlayPose.NormalizedX,
                    y = OverlayPose.NormalizedY,
                    facing = OverlayPose.FacingDegrees,
                    worldX = LatestPose.X,
                    worldY = LatestPose.Y,
                    worldZ = LatestPose.Z,
                    yaw = LatestPose.YawDegrees,
                    file = LatestPose.SourceFileName,
                    at = LatestPose.CapturedAt,
                },
                markers = markerDtos,
            };

            return JsonSerializer.Serialize(payload, JsonOptions);
        }
    }

    private void RecomputeOverlay()
    {
        lock (_gate)
        {
            if (SelectedMap is null || LatestPose is null)
            {
                OverlayPose = null;
                return;
            }

            OverlayPose = CoordinateTransform.ToOverlay(
                SelectedMap,
                LatestPose.X,
                LatestPose.Z,
                LatestPose.YawDegrees);
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private void Broadcast()
    {
        var json = ToJsonSnapshot();
        var dead = new List<Guid>();
        foreach (var (id, writer) in _sseClients)
        {
            try
            {
                writer.Write($"event: state\ndata: {json}\n\n");
                writer.Flush();
            }
            catch
            {
                dead.Add(id);
            }
        }

        foreach (var id in dead)
        {
            _sseClients.TryRemove(id, out _);
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
