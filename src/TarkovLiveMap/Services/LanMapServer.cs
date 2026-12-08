using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TarkovLiveMap.Services;

/// <summary>
/// LAN-only read-only Kestrel host for the touch-friendly map page.
/// </summary>
public sealed class LanMapServer : IAsyncDisposable
{
    private readonly LiveMapState _state;
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(60),
    };
    private readonly Dictionary<string, (byte[] Bytes, string ContentType)> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private WebApplication? _app;

    public LanMapServer(LiveMapState state)
    {
        _state = state;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TarkovLiveMap/1.0 (+https://github.com/mg-cali/tarkov-live-map)");
    }

    public int BoundPort { get; private set; }

    public string? LanUrl { get; private set; }

    public async Task StartAsync(int port, CancellationToken cancellationToken = default)
    {
        var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        Directory.CreateDirectory(wwwroot);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = wwwroot,
            Args = [],
        });

        builder.WebHost.UseKestrel(options =>
        {
            options.Listen(IPAddress.Any, port);
        });

        // Suppress noisy hosting console for the WPF host.
        builder.Logging.ClearProviders();

        _app = builder.Build();

        _app.UseDefaultFiles();
        _app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(wwwroot),
            OnPrepareResponse = ctx =>
            {
                // Phones (esp. Safari) cache CSS/JS aggressively over LAN.
                ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
                ctx.Context.Response.Headers.Pragma = "no-cache";
                ctx.Context.Response.Headers.Expires = "0";
            },
        });

        _app.MapGet("/api/state", () => Results.Content(_state.ToJsonSnapshot(), "application/json"));

        _app.MapGet("/api/map-image", async (string key, CancellationToken ct) =>
        {
            var map = _state.Maps.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (map?.SvgPath is null)
            {
                return Results.NotFound();
            }

            if (!_imageCache.TryGetValue(map.Key, out var cached))
            {
                using var response = await _http.GetAsync(map.SvgPath, ct);
                if (!response.IsSuccessStatusCode)
                {
                    return Results.StatusCode((int)response.StatusCode);
                }

                var bytes = await response.Content.ReadAsByteArrayAsync(ct);
                var contentType = response.Content.Headers.ContentType?.ToString() ?? "image/svg+xml";
                cached = (bytes, contentType);
                _imageCache[map.Key] = cached;
            }

            return Results.File(cached.Bytes, cached.ContentType);
        });

        _app.MapGet("/api/maps", () =>
        {
            var maps = _state.Maps.Select(m => new { key = m.Key, name = m.DisplayName });
            return Results.Json(maps);
        });

        _app.MapPost("/api/map", async (HttpRequest request) =>
        {
            using var doc = await JsonDocument.ParseAsync(request.Body);
            if (doc.RootElement.TryGetProperty("key", out var keyEl))
            {
                var key = keyEl.GetString();
                if (!string.IsNullOrWhiteSpace(key))
                {
                    _state.SelectMap(key);
                }
            }

            return Results.Content(_state.ToJsonSnapshot(), "application/json");
        });

        _app.MapGet("/api/events", async (HttpContext context) =>
        {
            context.Response.Headers.Append("Cache-Control", "no-cache");
            context.Response.Headers.Append("Content-Type", "text/event-stream");
            context.Response.Headers.Append("Connection", "keep-alive");

            await context.Response.Body.FlushAsync(context.RequestAborted);

            await using var writer = new StreamWriter(context.Response.Body, Encoding.UTF8, leaveOpen: true)
            {
                AutoFlush = true,
            };

            var id = _state.AddSseClient(writer);
            try
            {
                await writer.WriteAsync($"event: state\ndata: {_state.ToJsonSnapshot()}\n\n");
                await writer.FlushAsync();

                while (!context.RequestAborted.IsCancellationRequested)
                {
                    await Task.Delay(15000, context.RequestAborted);
                    await writer.WriteAsync(": ping\n\n");
                    await writer.FlushAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // Client disconnected.
            }
            finally
            {
                _state.RemoveSseClient(id);
            }
        });

        await _app.StartAsync(cancellationToken);
        BoundPort = port;
        LanUrl = BuildLanUrl(port);
        _state.SetLanUrl(LanUrl);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }

        _http.Dispose();
    }

    public static string? BuildLanUrl(int port)
    {
        var ip = GetLanIPv4();
        return ip is null ? null : $"http://{ip}:{port}/";
    }

    public static string? GetLanIPv4()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }

            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            var props = nic.GetIPProperties();
            foreach (var addr in props.UnicastAddresses)
            {
                if (addr.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(addr.Address))
                {
                    return addr.Address.ToString();
                }
            }
        }

        return null;
    }
}
