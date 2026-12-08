using TarkovLiveMap.Models;
using TarkovLiveMap.Parsing;

namespace TarkovLiveMap.Watching;

/// <summary>
/// Watches the EFT Screenshots folder and raises events when a filename
/// containing coordinates appears. Never opens PNG pixel data.
/// </summary>
public sealed class ScreenshotWatcher : IDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private FileSystemWatcher? _watcher;
    private string _watchRoot = string.Empty;
    private bool _watchingScreenshotsFolder;
    private string? _lastEmittedFile;

    public event EventHandler<PlayerPose>? PoseUpdated;
    public event EventHandler<string>? StatusChanged;

    public string ScreenshotsPath { get; }

    public ScreenshotWatcher(string screenshotsPath)
    {
        ScreenshotsPath = screenshotsPath;
    }

    public void Start()
    {
        SetupWatcher();
        TrySeedLatest();
    }

    public void Dispose()
    {
        _cts.Cancel();
        TeardownWatcher();
        _cts.Dispose();
    }

    private void SetupWatcher()
    {
        TeardownWatcher();

        var screensExist = Directory.Exists(ScreenshotsPath);
        _watchingScreenshotsFolder = screensExist;
        _watchRoot = screensExist
            ? ScreenshotsPath
            : Path.GetDirectoryName(ScreenshotsPath)
              ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        Directory.CreateDirectory(_watchRoot);

        _watcher = new FileSystemWatcher(_watchRoot)
        {
            IncludeSubdirectories = !screensExist,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite,
            Filter = screensExist ? "*.png" : "*",
            EnableRaisingEvents = true,
        };

        if (screensExist)
        {
            _watcher.Created += OnScreenshotEvent;
            _watcher.Changed += OnScreenshotEvent;
            _watcher.Renamed += OnScreenshotRenamed;
            StatusChanged?.Invoke(this, $"Watching screenshots: {ScreenshotsPath}");
            _ = PollForNewestAsync();
        }
        else
        {
            _watcher.Created += OnFolderMaybeCreated;
            _watcher.Renamed += OnFolderMaybeCreated;
            StatusChanged?.Invoke(this, $"Waiting for folder: {ScreenshotsPath}");
        }
    }

    private void TeardownWatcher()
    {
        if (_watcher is null)
        {
            return;
        }

        _watcher.EnableRaisingEvents = false;
        _watcher.Created -= OnScreenshotEvent;
        _watcher.Changed -= OnScreenshotEvent;
        _watcher.Renamed -= OnScreenshotRenamed;
        _watcher.Created -= OnFolderMaybeCreated;
        _watcher.Renamed -= OnFolderMaybeCreated;
        _watcher.Dispose();
        _watcher = null;
    }

    private void OnFolderMaybeCreated(object sender, FileSystemEventArgs e)
    {
        if (string.Equals(e.FullPath, ScreenshotsPath, StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(ScreenshotsPath))
        {
            SetupWatcher();
            TrySeedLatest();
        }
    }

    private void OnScreenshotRenamed(object sender, RenamedEventArgs e) => HandlePath(e.FullPath);

    private void OnScreenshotEvent(object sender, FileSystemEventArgs e) => HandlePath(e.FullPath);

    private void HandlePath(string fullPath)
    {
        if (!fullPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        EmitIfNewer(Path.GetFileName(fullPath));
    }

    private void EmitIfNewer(string fileName)
    {
        if (!ScreenshotFilenameParser.TryParse(fileName, out var pose))
        {
            return;
        }

        lock (_gate)
        {
            if (string.Equals(_lastEmittedFile, pose.SourceFileName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastEmittedFile = pose.SourceFileName;
        }

        PoseUpdated?.Invoke(this, pose);
    }

    private void TrySeedLatest()
    {
        var latest = FindNewestScreenshotName();
        if (latest is not null)
        {
            EmitIfNewer(latest);
        }
    }

    private async Task PollForNewestAsync()
    {
        // FileSystemWatcher can miss bursts of screenshots; polling keeps the map live.
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(500, _cts.Token);
                var latest = FindNewestScreenshotName();
                if (latest is not null)
                {
                    EmitIfNewer(latest);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke(this, $"Screenshot poll error: {ex.Message}");
                try
                {
                    await Task.Delay(2000, _cts.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private string? FindNewestScreenshotName()
    {
        if (!Directory.Exists(ScreenshotsPath))
        {
            return null;
        }

        try
        {
            return new DirectoryInfo(ScreenshotsPath)
                .EnumerateFiles("*.png", SearchOption.TopDirectoryOnly)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => f.Name)
                .FirstOrDefault(name => ScreenshotFilenameParser.TryParse(name, out _));
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(this, $"Could not read existing screenshots: {ex.Message}");
            return null;
        }
    }
}
