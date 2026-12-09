using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TarkovLiveMap.Watching;

/// <summary>
/// Reads the current raid map from Escape from Tarkov's application log.
/// The screenshot filename has coordinates but not the map name. The log line
/// <c>Location: Sandbox</c> (and the other location ids) is what the game writes
/// when a raid is created.
/// </summary>
public static partial class RaidLocation
{
    // Game location id (the "Location:" field) → interactive map key in maps.json.
    // Variants that share one drawn map point at that map.
    private static readonly Dictionary<string, string> LocationToMapKey = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bigmap"] = "customs",
        ["Woods"] = "woods",
        ["Shoreline"] = "shoreline",
        ["Interchange"] = "interchange",
        ["factory4_day"] = "factory",
        ["factory4_night"] = "factory",
        ["factory_event"] = "factory",
        ["laboratory"] = "the-lab",
        ["laboratory_dark"] = "the-lab",
        ["laboratory_event"] = "the-lab",
        ["RezervBase"] = "reserve",
        ["Lighthouse"] = "lighthouse",
        ["TarkovStreets"] = "streets-of-tarkov",
        ["Sandbox"] = "ground-zero",
        ["Sandbox_high"] = "ground-zero",
        ["Sandbox_start"] = "ground-zero",
        ["Labyrinth"] = "the-labyrinth",
        ["Terminal"] = "terminal",
        ["Icebreaker"] = "icebreaker",
    };

    [GeneratedRegex(@"Location:\s*(?<map>[A-Za-z0-9_]+)", RegexOptions.CultureInvariant)]
    private static partial Regex LocationRegex();

    public static string? MapKeyFromLocation(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return null;
        }

        return LocationToMapKey.TryGetValue(location.Trim(), out var key) ? key : null;
    }

    /// <summary>Last Location id in a log excerpt, or null if the raid has not started.</summary>
    public static string? LatestLocation(string? logText)
    {
        if (string.IsNullOrEmpty(logText))
        {
            return null;
        }

        string? location = null;
        foreach (Match match in LocationRegex().Matches(logText))
        {
            location = match.Groups["map"].Value;
        }

        return location;
    }

    public static string? LatestMapKey(string? logText) => MapKeyFromLocation(LatestLocation(logText));

    /// <summary>
    /// Reads the newest application log under an EFT Logs directory.
    /// The game keeps the file open, so this shares the read.
    /// </summary>
    /// <summary>
/// Map key for the raid the installed game is currently in, or null when the
/// log is missing or the player is not in a raid.
/// </summary>
public static string? DetectMapKey()
{
    foreach (var root in LogRoots())
    {
        var key = ReadLatestMapKey(root);
        if (key is not null)
        {
            return key;
        }
    }

    return null;
}

public static IEnumerable<string> LogRoots()
{
    if (!OperatingSystem.IsWindows())
    {
        yield break;
    }

    foreach (var install in InstallLocations())
    {
        if (string.IsNullOrWhiteSpace(install))
        {
            continue;
        }

        yield return Path.Combine(install, "Logs");
    }
}

[SupportedOSPlatform("windows")]
private static IEnumerable<string> InstallLocations()
{
    string[] keys =
    [
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 3932890",
    ];

    foreach (var path in keys)
    {
        string? location = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            location = key?.GetValue("InstallLocation") as string;
        }
        catch (System.Security.SecurityException)
        {
            continue;
        }
        catch (IOException)
        {
            continue;
        }

        if (!string.IsNullOrWhiteSpace(location))
        {
            yield return location;
        }
    }
}

public static string? ReadLatestMapKey(string logsRoot)
    {
        if (string.IsNullOrWhiteSpace(logsRoot) || !Directory.Exists(logsRoot))
        {
            return null;
        }

        FileInfo? newest = null;
        try
        {
            foreach (var dir in new DirectoryInfo(logsRoot).EnumerateDirectories("log_*"))
            {
                foreach (var file in dir.EnumerateFiles("application*.log"))
                {
                    if (newest is null || file.LastWriteTimeUtc > newest.LastWriteTimeUtc)
                    {
                        newest = file;
                    }
                }
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (newest is null)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(
                newest.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);
            if (stream.Length > 262_144)
            {
                stream.Seek(-262_144, SeekOrigin.End);
            }

            using var reader = new StreamReader(stream);
            return LatestMapKey(reader.ReadToEnd());
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
