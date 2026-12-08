# Tarkov Live Map

Windows companion app for Escape from Tarkov that shows your position on a live map — on a second monitor, an iPad on the same Wi‑Fi, or both.

**It only reads screenshot filenames.** Escape from Tarkov encodes the player’s world coordinates and camera rotation into the name of each in-game screenshot. This app watches that folder, parses the newest filename, and plots a dot + facing arrow. It does **not** read game memory, inject code, hook the process, draw in-game, or sniff packets.

## Features

- Watches `Documents\Escape from Tarkov\Screenshots` (Documents resolved via the Windows known-folder API)
- Parses position + yaw from screenshot filenames
- Manual map picker (Customs, Woods, Streets, …)
- Desktop control window with status, LAN URL, and QR code
- Built-in LAN web server (Kestrel) with a touch-friendly map page
- Live updates over Server-Sent Events
- Pinch-zoom / pan, landscape-friendly layout
- Compact Layers panel (mobile-friendly) for extracts, quest objectives, bosses, hazards, and loot boxes
- Full screen button on the map page (works on phones/tablets; falls back to immersive mode when the browser blocks native fullscreen)
- Map images and coordinate transforms from [tarkov.dev](https://tarkov.dev) open data (linked at runtime, not bundled)
- Extracts / quests / bosses / hazards from [json.tarkov.dev](https://json.tarkov.dev) (GraphQL fallback)

## How to launch

Requirements:

- Windows 10/11
- [.NET 8+ SDK](https://dotnet.microsoft.com/download) (SDK 10 is fine). The app targets `net8.0-windows` and can roll forward to newer shared frameworks.

**Easiest:** double-click `Start Tarkov Live Map.bat` in the project folder. It builds (Release) and launches the desktop window.

Or from a terminal:

```powershell
cd tarkov-live-map
dotnet run --project src\TarkovLiveMap -c Release
```

Keep that desktop window running while you play — it is the server. The big map is **not** drawn inside that window.

In the app, click **Open live map in browser** (or open `http://127.0.0.1:8787/` yourself). That browser tab is the map.

The map server listens on port **8787** on your local network and has **no login**. Use it only on a trusted home network.

On first launch, Windows Firewall may ask whether to allow Tarkov Live Map on private networks. **Allow** it if you want another device (or sometimes even a browser on the same PC) to load the map page.

If Windows says you must install/update .NET when opening the `.exe` directly, use the start script / `dotnet run` instead, or install the [.NET Desktop Runtime](https://dotnet.microsoft.com/download) and [ASP.NET Core Runtime](https://dotnet.microsoft.com/download) (8 or 10).

## How to use

### 1. Open the live map page

After the desktop app is running, open the map canvas in a browser:

| Where | What to open |
|-------|----------------|
| **Second monitor (same PC)** | `http://127.0.0.1:8787/` — drag the browser to the other screen (`Win+Shift+→`), or use **Full screen** on the page |
| **iPhone / iPad / other device on same Wi‑Fi** | The LAN URL shown in the app (example `http://192.168.x.x:8787/`), or scan the QR code. Use **Layers** for filters and **Full screen** to hide chrome |

Default port is `8787` (changeable in the desktop UI).

The desktop window is for status, map selection, URL/QR, and port. The browser/iPad page is the live map.

### 2. Pick the map

In the browser (or desktop combo box), select the map you are loading into (Customs, Woods, Streets, …).

You will see the **map image** after you pick a map. You will **not** see your player position until you take an in-raid screenshot.

### 3. Update your position in raid

Tarkov Live Map needs **Escape from Tarkov’s own screenshot**, which writes a file into
`Documents\Escape from Tarkov\Screenshots` with coordinates in the filename.
It does **not** use Windows Snipping Tool / region select.

1. Load into a raid in Escape from Tarkov.
2. Press Tarkov’s screenshot key (default **`PrtSc`** — check **Settings → Controls** in-game).
3. The app reads the new filename and moves the dot + facing arrow on the map page.
4. Screenshot again whenever you want an updated position.

**If `PrtSc` opens a “select area” box:** Windows is stealing the key. Turn that off:

1. **Settings → Bluetooth & devices → Keyboard**  
   (on some builds: **Settings → Accessibility → Keyboard**)
2. Turn **off** “Use the Print screen key to open screen capture”
3. Go back in-game and press `PrtSc` again

You should see a new `.png` appear under `Documents\Escape from Tarkov\Screenshots` with a long name like
`2026-…_123.45, 1.23, -67.89_0.01, 0.98, … (0).png`. Hideout / menu shots usually have no coordinates and are ignored.

### Quick raid checklist

1. Start Tarkov Live Map (`Start Tarkov Live Map.bat`).
2. Open the map page on a second monitor or iPad.
3. Select the correct map.
4. Enter the raid and take a screenshot — confirm the desktop status shows X/Y/Z/yaw and the map page moves your dot.
5. Toggle extracts / quest markers; pinch-zoom or pan as needed.
6. Walk to a known landmark/extract and verify placement.

## Data sources and licenses

| Data | Source | License / notes |
|------|--------|-----------------|
| App source | this repo | MIT |
| Map SVG imagery | [tarkov-dev-svg-maps](https://github.com/the-hideout/tarkov-dev-svg-maps) via `assets.tarkov.dev` | **CC BY-NC-SA 4.0** — linked at runtime, not redistributed in this repo |
| Map bounds / transforms | [tarkov-dev `maps.json`](https://github.com/the-hideout/tarkov-dev/blob/main/src/data/maps.json) | Fetched at runtime |
| Extracts / quests / bosses / hazards | [json.tarkov.dev](https://json.tarkov.dev/regular/maps) (+ tasks) | Community JSON API; fetched at runtime (GraphQL fallback) |

Please respect upstream licenses. This project is non-commercial fan tooling.

## Safety / method statement

- **Only screenshot filenames are read** — PNG pixel data is never opened for gameplay features.
- No memory reading, injection, hooking, overlays inside the game client, or packet sniffing.
- The LAN server listens on port 8787 with no authentication and serves a read-only map page — keep it on a trusted home network only.

## Disclaimer

Unofficial fan tool. **Not affiliated with, endorsed by, or associated with Battlestate Games.** Escape from Tarkov is a trademark of Battlestate Games.
