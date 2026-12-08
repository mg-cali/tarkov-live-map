using System.Globalization;
using System.Text.Json;
using TarkovLiveMap.Models;

namespace TarkovLiveMap.Data;

/// <summary>
/// Loads interactive map definitions from tarkov.dev maps.json, and marker data
/// from json.tarkov.dev (preferred) with GraphQL as a fallback.
/// </summary>
public sealed class TarkovDevMapCatalog
{
    public const string DefaultMapsJsonUrl =
        "https://raw.githubusercontent.com/the-hideout/tarkov-dev/main/src/data/maps.json";

    public const string JsonMapsUrl = "https://json.tarkov.dev/regular/maps";
    public const string JsonMapsEnUrl = "https://json.tarkov.dev/regular/maps_en";
    public const string JsonTasksUrl = "https://json.tarkov.dev/regular/tasks";
    public const string JsonTasksEnUrl = "https://json.tarkov.dev/regular/tasks_en";
    public const string GraphQlUrl = "https://api.tarkov.dev/graphql";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly HttpClient _http;
    private JsonDocument? _mapsDoc;
    private JsonDocument? _tasksDoc;
    private Dictionary<string, string>? _mapsEn;
    private Dictionary<string, string>? _tasksEn;

    public TarkovDevMapCatalog(HttpClient http)
    {
        _http = http;
    }

    public async Task<IReadOnlyList<MapDefinition>> LoadMapsAsync(CancellationToken cancellationToken = default)
    {
        await using var stream = await _http.GetStreamAsync(DefaultMapsJsonUrl, cancellationToken);
        var roots = await JsonSerializer.DeserializeAsync<List<MapsJsonRoot>>(stream, JsonOptions, cancellationToken)
                    ?? [];

        var maps = new List<MapDefinition>();
        foreach (var root in roots)
        {
            if (root.Maps is null)
            {
                continue;
            }

            foreach (var entry in root.Maps)
            {
                if (!string.Equals(entry.Projection, "interactive", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(entry.Key) || entry.Bounds is null || entry.Bounds.Count < 2)
                {
                    continue;
                }

                var bounds = entry.Bounds
                    .Select(pair => pair.Select(v => v).ToArray())
                    .ToArray();

                var transform = entry.Transform is { Count: >= 4 }
                    ? entry.Transform.ToArray()
                    : [1, 0, 1, 0];

                maps.Add(new MapDefinition(
                    entry.Key!,
                    TitleCase(root.NormalizedName ?? entry.Key!),
                    root.NormalizedName ?? entry.Key!,
                    entry.SvgPath,
                    entry.CoordinateRotation,
                    transform,
                    bounds,
                    entry.Author,
                    entry.AuthorLink));
            }
        }

        return maps
            .GroupBy(m => m.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<MapMarker>> LoadMarkersAsync(
        string mapNormalizedName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var fromJsonApi = await LoadMarkersFromJsonApiAsync(mapNormalizedName, cancellationToken);
            if (fromJsonApi.Count > 0)
            {
                return fromJsonApi;
            }
        }
        catch
        {
            // Fall through to GraphQL.
        }

        return await LoadExtractsViaGraphQlAsync(mapNormalizedName, cancellationToken);
    }

    public Task<IReadOnlyList<MapMarker>> LoadExtractsAndQuestsAsync(
        string mapNormalizedName,
        CancellationToken cancellationToken = default) =>
        LoadMarkersAsync(mapNormalizedName, cancellationToken);

    private async Task<IReadOnlyList<MapMarker>> LoadMarkersFromJsonApiAsync(
        string mapNormalizedName,
        CancellationToken cancellationToken)
    {
        await EnsureJsonCachesAsync(cancellationToken);

        if (_mapsDoc is null)
        {
            return [];
        }

        if (!_mapsDoc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("maps", out var mapsObj))
        {
            return [];
        }

        JsonElement? map = null;
        string? mapId = null;
        foreach (var property in mapsObj.EnumerateObject())
        {
            var value = property.Value;
            var normalized = value.TryGetProperty("normalizedName", out var n) ? n.GetString() : null;
            if (string.Equals(normalized, mapNormalizedName, StringComparison.OrdinalIgnoreCase))
            {
                map = value;
                mapId = value.TryGetProperty("id", out var idEl) ? idEl.GetString() : property.Name;
                break;
            }
        }

        if (map is null || mapId is null)
        {
            return [];
        }

        var mobs = data.TryGetProperty("mobs", out var mobsEl) && mobsEl.ValueKind == JsonValueKind.Object
            ? mobsEl
            : default;
        var lootCatalog = data.TryGetProperty("lootContainers", out var lootEl) && lootEl.ValueKind == JsonValueKind.Object
            ? lootEl
            : default;

        var markers = new List<MapMarker>();
        markers.AddRange(ReadExtracts(map.Value));
        markers.AddRange(ReadBosses(map.Value, mobs));
        markers.AddRange(ReadHazards(map.Value));
        markers.AddRange(ReadLootContainers(map.Value, lootCatalog));
        markers.AddRange(ReadLocksAsKeyDoors(map.Value));
        markers.AddRange(ReadQuestObjectives(mapId));
        return markers;
    }

    private IEnumerable<MapMarker> ReadExtracts(JsonElement map)
    {
        if (!map.TryGetProperty("extracts", out var extracts) || extracts.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var extract in extracts.EnumerateArray())
        {
            if (!TryReadPosition(extract, out var x, out var y, out var z))
            {
                continue;
            }

            var id = extract.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString("N") : Guid.NewGuid().ToString("N");
            var rawName = extract.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            var faction = extract.TryGetProperty("faction", out var factionEl) ? factionEl.GetString() : null;
            var nice = TranslateMaps(rawName) ?? TitleCase(CleanExtractKey(rawName));
            if (!string.IsNullOrWhiteSpace(faction))
            {
                nice = $"{nice} ({TitleCase(faction)})";
            }

            yield return new MapMarker(id, nice, "extract", faction, x, y, z);
        }
    }

    private IEnumerable<MapMarker> ReadBosses(JsonElement map, JsonElement mobs)
    {
        if (!map.TryGetProperty("bosses", out var bosses) || bosses.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var boss in bosses.EnumerateArray())
        {
            var mobId = boss.TryGetProperty("mob", out var mobEl) ? mobEl.GetString() : null;
            var bossName = ResolveBossName(mobId, mobs);
            var chance = boss.TryGetProperty("spawnChance", out var chanceEl) && chanceEl.TryGetDouble(out var c)
                ? c
                : (double?)null;

            if (!boss.TryGetProperty("spawnLocations", out var locations) ||
                locations.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var index = 0;
            foreach (var location in locations.EnumerateArray())
            {
                var zone = location.TryGetProperty("name", out var zoneEl) ? zoneEl.GetString() : null;
                var zoneLabel = string.IsNullOrWhiteSpace(zone) ? "spawn" : TitleCase(zone.Replace("Zone", " ", StringComparison.Ordinal));
                if (!location.TryGetProperty("positions", out var positions) ||
                    positions.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var position in positions.EnumerateArray())
                {
                    if (!TryReadXYZ(position, out var x, out var y, out var z))
                    {
                        continue;
                    }

                    var label = chance is null
                        ? $"{bossName} — {zoneLabel}"
                        : $"{bossName} ({chance:P0}) — {zoneLabel}";
                    yield return new MapMarker(
                        $"{mobId}:{zone}:{index++}:{x:0.##}:{z:0.##}",
                        label,
                        "boss",
                        null,
                        x,
                        y,
                        z);
                }
            }
        }
    }

    private IEnumerable<MapMarker> ReadHazards(JsonElement map)
    {
        if (!map.TryGetProperty("hazards", out var hazards) || hazards.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var hazard in hazards.EnumerateArray())
        {
            if (!TryReadPosition(hazard, out var x, out var y, out var z))
            {
                continue;
            }

            var id = hazard.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString("N") : Guid.NewGuid().ToString("N");
            var type = hazard.TryGetProperty("hazardType", out var typeEl) ? typeEl.GetString() : "hazard";
            var rawName = hazard.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            var translated = TranslateMaps(rawName);
            var label = type?.ToLowerInvariant() switch
            {
                "minefield" => translated is null or "Landmine" ? "Minefield" : $"Minefield ({translated})",
                "sniper" => translated is null ? "Sniper scav" : $"Sniper ({translated})",
                _ => translated ?? TitleCase(type ?? "Hazard"),
            };
            yield return new MapMarker(id, label, "hazard", type, x, y, z);
        }
    }

    private IEnumerable<MapMarker> ReadLootContainers(JsonElement map, JsonElement lootCatalog)
    {
        if (!map.TryGetProperty("lootContainers", out var containers) || containers.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        var index = 0;
        foreach (var container in containers.EnumerateArray())
        {
            if (!TryReadPosition(container, out var x, out var y, out var z))
            {
                continue;
            }

            var lootId = container.TryGetProperty("lootContainer", out var lootIdEl) ? lootIdEl.GetString() : null;
            var label = "Loot container";
            if (!string.IsNullOrWhiteSpace(lootId) &&
                lootCatalog.ValueKind == JsonValueKind.Object &&
                lootCatalog.TryGetProperty(lootId, out var catalogItem))
            {
                var rawName = catalogItem.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                var normalized = catalogItem.TryGetProperty("normalizedName", out var normEl) ? normEl.GetString() : null;
                label = TranslateMaps(rawName) ?? TitleCase(normalized ?? "Loot container");
            }

            yield return new MapMarker(
                $"{lootId}:{index++}:{x:0.##}:{z:0.##}",
                label,
                "loot",
                lootId,
                x,
                y,
                z);
        }
    }

    private IEnumerable<MapMarker> ReadLocksAsKeyDoors(JsonElement map)
    {
        if (!map.TryGetProperty("locks", out var locks) || locks.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var lockItem in locks.EnumerateArray())
        {
            if (!TryReadPosition(lockItem, out var x, out var y, out var z))
            {
                continue;
            }

            var keyName = "Locked door";
            if (lockItem.TryGetProperty("key", out var key) &&
                key.ValueKind == JsonValueKind.Object &&
                key.TryGetProperty("name", out var keyNameEl))
            {
                keyName = TranslateMaps(keyNameEl.GetString()) ?? keyNameEl.GetString() ?? keyName;
            }

            yield return new MapMarker($"{x:0.##}:{z:0.##}:{keyName}", $"Key door — {keyName}", "quest", "lock", x, y, z);
        }
    }

    private IEnumerable<MapMarker> ReadQuestObjectives(string mapId)
    {
        if (_tasksDoc is null)
        {
            yield break;
        }

        if (!_tasksDoc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("tasks", out var tasks) ||
            tasks.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        foreach (var taskProp in tasks.EnumerateObject())
        {
            var task = taskProp.Value;
            var taskName = TranslateTasks(task.TryGetProperty("name", out var taskNameEl) ? taskNameEl.GetString() : null)
                           ?? "Quest";

            if (!task.TryGetProperty("objectives", out var objectives) ||
                objectives.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var objective in objectives.EnumerateArray())
            {
                if (!objective.TryGetProperty("zones", out var zones) || zones.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var objType = objective.TryGetProperty("type", out var typeEl) ? typeEl.GetString() : "objective";
                var objDesc = TranslateTasks(objective.TryGetProperty("description", out var descEl) ? descEl.GetString() : null);
                var typeLabel = TitleCase(objType ?? "objective");
                var label = string.IsNullOrWhiteSpace(objDesc)
                    ? $"{taskName} ({typeLabel})"
                    : $"{taskName} — {objDesc}";

                foreach (var zone in zones.EnumerateArray())
                {
                    var zoneMap = zone.TryGetProperty("map", out var mapEl) ? mapEl.GetString() : null;
                    if (!string.Equals(zoneMap, mapId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!TryReadPosition(zone, out var x, out var y, out var z))
                    {
                        continue;
                    }

                    var id = objective.TryGetProperty("id", out var idEl)
                        ? $"{idEl.GetString()}:{x:0.##}:{z:0.##}"
                        : $"{taskProp.Name}:{x:0.##}:{z:0.##}";
                    yield return new MapMarker(id, label, "quest", objType, x, y, z);
                }
            }
        }
    }

    private async Task EnsureJsonCachesAsync(CancellationToken cancellationToken)
    {
        if (_mapsDoc is null)
        {
            await using var stream = await _http.GetStreamAsync(JsonMapsUrl, cancellationToken);
            _mapsDoc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }

        if (_tasksDoc is null)
        {
            await using var stream = await _http.GetStreamAsync(JsonTasksUrl, cancellationToken);
            _tasksDoc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }

        _mapsEn ??= await LoadTranslationDictionaryAsync(JsonMapsEnUrl, cancellationToken);
        _tasksEn ??= await LoadTranslationDictionaryAsync(JsonTasksEnUrl, cancellationToken);
    }

    private async Task<Dictionary<string, string>> LoadTranslationDictionaryAsync(
        string url,
        CancellationToken cancellationToken)
    {
        await using var stream = await _http.GetStreamAsync(url, cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);

        JsonElement root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("data", out var data) &&
            data.ValueKind == JsonValueKind.Object)
        {
            root = data;
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return dict;
        }

        foreach (var property in root.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.String)
            {
                var value = property.Value.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    dict[property.Name] = value;
                }
            }
        }

        return dict;
    }

    private string? TranslateMaps(string? key) =>
        key is not null && _mapsEn is not null && _mapsEn.TryGetValue(key, out var value) ? value : null;

    private string? TranslateTasks(string? key) =>
        key is not null && _tasksEn is not null && _tasksEn.TryGetValue(key, out var value) ? value : null;

    private static string ResolveBossName(string? mobId, JsonElement mobs)
    {
        if (!string.IsNullOrWhiteSpace(mobId) &&
            mobs.ValueKind == JsonValueKind.Object &&
            mobs.TryGetProperty(mobId, out var mob))
        {
            if (mob.TryGetProperty("normalizedName", out var normalized) &&
                !string.IsNullOrWhiteSpace(normalized.GetString()))
            {
                return TitleCase(normalized.GetString()!);
            }
        }

        return TitleCase((mobId ?? "Boss").Replace("boss", "", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<IReadOnlyList<MapMarker>> LoadExtractsViaGraphQlAsync(
        string mapNormalizedName,
        CancellationToken cancellationToken)
    {
        const string query = """
            query MapExtracts($names: [String!]!) {
              maps(name: $names) {
                extracts {
                  id
                  name
                  faction
                  position { x y z }
                }
              }
            }
            """;

        using var response = await PostGraphQlAsync(
            new { query, variables = new { names = new[] { mapNormalizedName } } },
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (doc.RootElement.TryGetProperty("errors", out _))
        {
            return [];
        }

        var markers = new List<MapMarker>();
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("maps", out var maps) ||
            maps.ValueKind != JsonValueKind.Array)
        {
            return markers;
        }

        foreach (var map in maps.EnumerateArray())
        {
            if (!map.TryGetProperty("extracts", out var extracts) || extracts.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var extract in extracts.EnumerateArray())
            {
                if (!TryReadPosition(extract, out var x, out var y, out var z))
                {
                    continue;
                }

                var id = extract.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString("N") : Guid.NewGuid().ToString("N");
                var name = extract.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "Extract" : "Extract";
                var faction = extract.TryGetProperty("faction", out var factionEl) ? factionEl.GetString() : null;
                markers.Add(new MapMarker(id, name, "extract", faction, x, y, z));
            }
        }

        return markers;
    }

    private async Task<HttpResponseMessage> PostGraphQlAsync(object payload, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        return await _http.PostAsync(GraphQlUrl, content, cancellationToken);
    }

    private static bool TryReadPosition(JsonElement parent, out double x, out double y, out double z)
    {
        x = y = z = 0;
        if (parent.ValueKind != JsonValueKind.Object ||
            !parent.TryGetProperty("position", out var position))
        {
            return false;
        }

        return TryReadXYZ(position, out x, out y, out z);
    }

    private static bool TryReadXYZ(JsonElement position, out double x, out double y, out double z)
    {
        x = y = z = 0;
        if (position.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        return position.TryGetProperty("x", out var xEl) && xEl.TryGetDouble(out x) &&
               position.TryGetProperty("y", out var yEl) && yEl.TryGetDouble(out y) &&
               position.TryGetProperty("z", out var zEl) && zEl.TryGetDouble(out z);
    }

    private static string CleanExtractKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Extract";
        }

        var value = raw;
        if (value.StartsWith("ex_", StringComparison.OrdinalIgnoreCase))
        {
            value = value[3..];
        }

        return value.Replace('_', ' ');
    }

    private static string TitleCase(string value)
    {
        var cleaned = value.Replace('-', ' ').Replace('_', ' ').Trim();
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(cleaned.ToLowerInvariant());
    }

    private sealed class MapsJsonRoot
    {
        public string? NormalizedName { get; set; }
        public List<MapsJsonEntry>? Maps { get; set; }
    }

    private sealed class MapsJsonEntry
    {
        public string? Key { get; set; }
        public string? Projection { get; set; }
        public double CoordinateRotation { get; set; }
        public List<double>? Transform { get; set; }
        public List<List<double>>? Bounds { get; set; }
        public string? SvgPath { get; set; }
        public string? Author { get; set; }
        public string? AuthorLink { get; set; }
    }
}
