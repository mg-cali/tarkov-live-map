using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using QRCoder;
using TarkovLiveMap.Data;
using TarkovLiveMap.IO;
using TarkovLiveMap.Mapping;
using TarkovLiveMap.Models;
using TarkovLiveMap.Services;
using TarkovLiveMap.Watching;

namespace TarkovLiveMap;

public partial class MainWindow : Window
{
    private readonly LiveMapState _state = new();
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromMinutes(2),
    };
    private readonly CancellationTokenSource _cts = new();
    private ScreenshotWatcher? _watcher;
    private LanMapServer? _server;
    private DispatcherTimer? _raidTimer;
    private string? _raidMapKey;
    private bool _suppressMapEvent;

    public MainWindow()
    {
        InitializeComponent();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TarkovLiveMap/1.0 (+https://github.com/mg-cali/tarkov-live-map)");
        Loaded += OnLoaded;
        Closed += OnClosed;
        MiniMapCanvas.SizeChanged += (_, _) => DrawMiniMap();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var screenshots = KnownFolders.GetEftScreenshotsPath();
        ScreenshotsPathText.Text = $"Watching: {screenshots}";
        _state.Changed += (_, _) => Dispatcher.Invoke(RefreshUi);

        _watcher = new ScreenshotWatcher(screenshots);
        _watcher.StatusChanged += (_, message) => _state.SetStatus(message);
        _watcher.PoseUpdated += (_, pose) => Dispatcher.Invoke(() => ApplyPose(pose));
        _watcher.Start();

        _raidTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _raidTimer.Tick += (_, _) => PollRaidMap();
        _raidTimer.Start();

        await StartServerAsync();
        await LoadMapsAsync();
        RefreshUi();
        OpenMapInBrowser();
    }

    private async void OnClosed(object? sender, EventArgs e)
    {
        _cts.Cancel();
        _raidTimer?.Stop();
        _watcher?.Dispose();
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _http.Dispose();
        _cts.Dispose();
    }

    private async Task StartServerAsync()
    {
        if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            port = 8787;
            PortBox.Text = port.ToString();
        }

        if (_server is not null)
        {
            await _server.DisposeAsync();
            _server = null;
        }

        _state.Port = port;
        _server = new LanMapServer(_state);
        try
        {
            await _server.StartAsync(port, _cts.Token);
            _state.SetStatus($"LAN server listening on port {port}");
        }
        catch (Exception ex)
        {
            _state.SetStatus($"Could not start LAN server: {ex.Message}");
            _state.SetLanUrl(null);
        }
    }

    private async Task LoadMapsAsync()
    {
        try
        {
            _state.SetStatus("Loading map catalog from tarkov.dev…");
            var catalog = new TarkovDevMapCatalog(_http);
            var maps = await catalog.LoadMapsAsync(_cts.Token);
            if (maps.Count == 0)
            {
                _state.SetStatus("No interactive maps found in maps.json.");
                return;
            }

            _state.SetMaps(maps);
            await LoadMarkersForSelectedMapAsync(catalog);
            _state.SetStatus($"Loaded {maps.Count} maps. Take an in-raid screenshot (PrtSc) to update position.");
            PollRaidMap();
        }
        catch (Exception ex)
        {
            _state.SetStatus($"Map catalog failed: {ex.Message}");
        }
    }

    private async Task LoadMarkersForSelectedMapAsync(TarkovDevMapCatalog catalog)
    {
        var map = _state.SelectedMap;
        if (map is null)
        {
            return;
        }

        try
        {
            var markers = await catalog.LoadMarkersAsync(map.NormalizedName, _cts.Token);
            if (!string.Equals(_state.SelectedMap?.Key, map.Key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _state.SetMarkers(markers);
            var extracts = markers.Count(m => m.Kind == "extract");
            var quests = markers.Count(m => m.Kind == "quest");
            var bosses = markers.Count(m => m.Kind == "boss");
            var hazards = markers.Count(m => m.Kind == "hazard");
            var loot = markers.Count(m => m.Kind == "loot");
            if (markers.Count == 0)
            {
                _state.SetStatus($"Map ready ({map.DisplayName}). Marker data unavailable right now.");
            }
            else
            {
                _state.SetStatus(
                    $"{map.DisplayName}: {extracts} extracts, {quests} quest objectives, {bosses} boss spawns, {hazards} hazards, {loot} loot boxes.");
            }
        }
        catch (Exception ex)
        {
            _state.SetMarkers([]);
            _state.SetStatus($"Markers failed for {map.DisplayName}: {ex.Message}");
        }
    }

    private void RefreshUi()
    {
        _suppressMapEvent = true;
        try
        {
            MapCombo.ItemsSource = _state.Maps;
            MapCombo.DisplayMemberPath = nameof(MapDefinition.DisplayName);
            MapCombo.SelectedValuePath = nameof(MapDefinition.Key);
            if (_state.SelectedMap is not null)
            {
                MapCombo.SelectedValue = _state.SelectedMap.Key;
            }
        }
        finally
        {
            _suppressMapEvent = false;
        }

        StatusText.Text = _state.Status;
        LanUrlBox.Text = _state.LanUrl ?? "LAN URL unavailable — check Wi‑Fi / port.";
        LocalUrlText.Text = $"Same PC: http://127.0.0.1:{_state.Port}/";
        UpdateQr(_state.LanUrl);

        if (_state.LatestPose is { } pose)
        {
            PoseText.Text =
                $"Last pose: X={pose.X:0.##}, Y={pose.Y:0.##}, Z={pose.Z:0.##}, yaw={pose.YawDegrees:0.#}° · {pose.SourceFileName}";
        }

        DrawMiniMap();
    }

    private void DrawMiniMap()
    {
        MiniMapCanvas.Children.Clear();
        var width = MiniMapCanvas.ActualWidth;
        var height = MiniMapCanvas.ActualHeight;
        if (width <= 1 || height <= 1)
        {
            width = 400;
            height = 220;
        }

        if (_state.OverlayPose is null)
        {
            DesktopHint.Visibility = Visibility.Visible;
            return;
        }

        DesktopHint.Visibility = Visibility.Collapsed;
        var x = _state.OverlayPose.NormalizedX * width;
        var y = _state.OverlayPose.NormalizedY * height;

        var dot = new Ellipse
        {
            Width = 14,
            Height = 14,
            Fill = new SolidColorBrush(Color.FromRgb(255, 90, 90)),
            Stroke = Brushes.White,
            StrokeThickness = 2,
        };
        Canvas.SetLeft(dot, x - 7);
        Canvas.SetTop(dot, y - 7);
        MiniMapCanvas.Children.Add(dot);

        var tip = new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromRgb(255, 90, 90)),
            Data = Geometry.Parse("M0,-16 L7,0 L-7,0 Z"),
            RenderTransform = new TransformGroup
            {
                Children =
                {
                    new RotateTransform(_state.OverlayPose.FacingDegrees),
                    new TranslateTransform(x, y),
                },
            },
        };
        MiniMapCanvas.Children.Add(tip);
    }

    private void UpdateQr(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            QrImage.Source = null;
            return;
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data);
        var bytes = png.GetGraphic(8);
        var image = new BitmapImage();
        using var stream = new MemoryStream(bytes);
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        QrImage.Source = image;
    }

    private void ApplyPose(PlayerPose pose)
    {
        var picked = MapSelection.Pick(_state.Maps, pose.X, pose.Z, _state.SelectedMap, _raidMapKey);
        if (picked is not null &&
            !string.Equals(picked.Key, _state.SelectedMap?.Key, StringComparison.OrdinalIgnoreCase))
        {
            SwitchToMap(picked, $"Showing {picked.DisplayName} for this screenshot.");
        }

        var map = _state.SelectedMap;
        if (map is not null && !CoordinateTransform.Contains(map, pose.X, pose.Z, 0.03))
        {
            _state.SetStatus(
                $"That screenshot is not on {map.DisplayName} (X={pose.X:0}, Z={pose.Z:0}). It only moves the dot when the numbers fall on this map.");
        }

        _state.SetPose(pose);
    }

    private void PollRaidMap()
    {
        string? key;
        try
        {
            key = RaidLocation.DetectMapKey();
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(key) || _state.Maps.Count == 0 ||
            string.Equals(key, _raidMapKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _raidMapKey = key;
        var map = _state.Maps.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (map is null || string.Equals(map.Key, _state.SelectedMap?.Key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        SwitchToMap(map, $"Raid map: {map.DisplayName}.");
    }

    private void SwitchToMap(MapDefinition map, string status)
    {
        _state.SetStatus(status);
        _state.SetMarkers([]);
        _state.SelectMap(map.Key);
        _ = LoadMarkersForSelectedMapAsync(new TarkovDevMapCatalog(_http));
    }

    private async void MapCombo_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMapEvent || MapCombo.SelectedValue is not string key)
        {
            return;
        }

        _state.SelectMap(key);
        var catalog = new TarkovDevMapCatalog(_http);
        await LoadMarkersForSelectedMapAsync(catalog);
    }

    private async void RestartServerButton_OnClick(object sender, RoutedEventArgs e)
    {
        await StartServerAsync();
        RefreshUi();
    }

    private void OpenMapButton_OnClick(object sender, RoutedEventArgs e) => OpenMapInBrowser();

    private void OpenMapInBrowser()
    {
        var url = $"http://127.0.0.1:{_state.Port}/";
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not open the browser.\n\nOpen this URL manually:\n{url}\n\n{ex.Message}",
                "Tarkov Live Map",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
