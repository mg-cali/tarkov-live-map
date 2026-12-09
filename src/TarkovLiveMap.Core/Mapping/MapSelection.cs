using TarkovLiveMap.Models;

namespace TarkovLiveMap.Mapping;

/// <summary>
/// Picks which map image a screenshot position belongs on.
/// Raid maps overlap in world coordinates, so the game log wins when it
/// names a map that actually contains the point. Otherwise the smallest
/// containing map wins, which is what keeps Ground Zero from losing to Customs.
/// </summary>
public static class MapSelection
{
    public static MapDefinition? Pick(
        IReadOnlyList<MapDefinition> maps,
        double worldX,
        double worldZ,
        MapDefinition? current,
        string? raidMapKey)
    {
        var raid = Find(maps, raidMapKey);
        if (raid is not null && CoordinateTransform.Contains(raid, worldX, worldZ))
        {
            return raid;
        }

        if (current is not null && CoordinateTransform.Contains(current, worldX, worldZ))
        {
            return current;
        }

        if (raid is not null)
        {
            return raid;
        }

        return maps
            .Where(map => CoordinateTransform.Contains(map, worldX, worldZ))
            .OrderBy(CoordinateTransform.Area)
            .ThenBy(map => map.Key, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static MapDefinition? Find(IReadOnlyList<MapDefinition> maps, string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return maps.FirstOrDefault(map => map.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }
}
