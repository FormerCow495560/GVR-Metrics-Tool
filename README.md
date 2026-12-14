# GVR METRICS TOOL

GVR Metrics Tool is a BepInEx 5 plugin for Gorilla Tag that draws an always-on-top performance and session HUD in PC and VR. It uses the supplied Gorilla Tag font, `UtopiumOldRemake`, and a custom `ZTest Always` UI shader so the overlay stays visible through geometry.

The plugin also includes an in-game settings menu, metric toggles, presets, and live FPS / frame-time / ping graphs. The HUD header can be hidden, and the graph panel (including its green accent bar) disappears completely when graphs are disabled.

## STATUS

- Version `v1.1`.
- Source builds cleanly for `netstandard2.1` against the installed Gorilla Tag assemblies.
- Target game build: Unity `6000.2.9f1`, BepInEx `5.4.23.5` (Mono, 64-bit).
- Built bundle: `tools/FontBundle/Build/gvr_assets` (font + shader with stereo-instancing variants). The bundle is embedded in `GVRMetrics.dll` as `GVRMetrics.gvr_assets`, so the DLL alone contains the font and shader.
- Packaged at: `dist/GVRMetrics-v1.1.zip`.
- Previous releases: `v1.0`, `dist/GVRMetrics-BETA-1.3.1.zip`, `dist/GVRMetrics-BETA-1.3.0.zip`, and `dist/GVRMetrics-BETA-1.2.1.zip`.
- Installed on this machine at:
  - `BepInEx/plugins/GVRMetrics/GVRMetrics.dll`
  - `BepInEx/plugins/GVRMetrics/gvr_assets`
  - `BepInEx/plugins/GVRMetrics/gvr_assets.manifest`
- `v1.1` adds GPU frame time (`GFT`), CPU frame time (`CFT`), frame-time variance (`FTV`), dropped frames (`DROP`), CPU/GPU temperature (`CPU TEMP`/`GPU TEMP`), GC allocation and collection counters (`GC ALC`/`GC COL`), and render statistics (`DRAWS`, `BATCH`, `SPC`, `TRIS`). Text now uses point filtering for a sharp HUD, `SPACE` is anchored once in world space so it cannot jitter, and the font/shader bundle ships inside the DLL. New installs start with the `MINIMAL` metric set. The PC path is validated locally; headset validation is still required.
- Fixed the VR camera-change rebuild: the HUD now recreates its columns cleanly instead of throwing null-reference errors, covering the view with an unscaled panel, or hiding the text. Menu buttons also update their selected state immediately on press.

## INSTALL

1. Install BepInEx 5.4.23.x (x64) into the Gorilla Tag folder if it is not already present.
2. Copy the `GVRMetrics` folder into:

   ```text
   Gorilla Tag\BepInEx\plugins\GVRMetrics\
   ```

   The DLL is required. The bundle files are optional fallbacks because the DLL embeds the same font and shader:

   ```text
   GVRMetrics.dll
   gvr_assets              (optional)
   gvr_assets.manifest     (optional)
   ```

3. Start Gorilla Tag through Steam.
4. Check `Gorilla Tag\BepInEx\LogOutput.log` for:

   ```text
   GVR Metrics Tool 1.1 loading...
   Loaded embedded asset bundle (font + shader).
   GVR Metrics Tool ready. Press M (PC) or double-tap Y (VR) for the menu.
   Overlay ready. Font: UtopiumOldRemake. Shader: GVRMetrics/Overlay
   ```

If the embedded bundle cannot be loaded, the plugin tries `gvr_assets` next to the DLL, then falls back to a built-in font and `UI/Default`; the overlay still works, but the custom always-on-top shader may be replaced by the fallback shader.

## CONTROLS

| Action | PC | VR |
| --- | --- | --- |
| Open / close menu | `M` | Double-tap `Y` |
| Show / hide HUD | Menu → OVERLAY | Hold a trigger and press `Y` (menu closed) |
| Click a menu control | Left mouse | Either trigger |
| Switch pointer hand | — | Press the left or right trigger |
| Close menu | `M` or `Esc` | Double-tap `Y` |
| Reset stats | `Ctrl` + `R` | Hold both grips + `A` / `X` for 1.5 s |
| Reset layout | Menu → OVERLAY → RESET LAYOUT | Same |
| Reset everything | Menu → PRESETS → RESET EVERYTHING | Same |

`M` opens a screen-space PC menu on the monitor, drawn above the game HUD. Double-tapping `Y` opens a world-space VR menu 1.7 m in front of the player, facing the player and level with the horizon. The VR menu is positioned when it opens and stays fixed while the player moves. The VR pointer follows whichever controller trigger was pressed last, starting on the right hand; if no controller ray is available, the menu falls back to the desktop mouse.

## MENU

The menu has five tabs:

- **OVERLAY** — anchor, X/Y offset or pitch/yaw, wrist hand, distance, text scale, background opacity, poll rate, graph scale, sort order, max metrics per column, shadow, dynamic colors, overlay/graph/header visibility, and layout reset.
- **METRICS** — toggle individual metrics. Metrics are shown 20 per page in two columns of ten. Includes `ALL`, `NONE`, and `COMP SET` shortcuts.
- **GRAPHS** — enable/disable the graph panel and each graph, change graph scale, and clear graph history.
- **PRESETS** — apply `MINIMAL`, `COMP`, `FULL`, or a saved custom slot; save the current metrics + layout into `CUSTOM 1`–`CUSTOM 3`; reset all settings.
- **INFO** — controls, metric list, file paths, and a quick reset button.

Settings save automatically whenever a change is made. The footer has a `CLOSE` button.

## HUD

- **1–20 stats per column** (default 10). Extra stats flow into additional columns. The 68 built-in metrics fit in 7 columns at the default setting. Very low values create more columns and a wider panel.
- Default sort is **alphabetical**. Sort modes are `ALPHA`, `CATEGORY`, and `SPEC` (catalog order).
- Anchors: `FIXED`, `SPACE`, `WRIST`.
- `FIXED` is camera-relative and uses the X/Y offsets, matching the old `CENTER` behavior.
- `SPACE` is locked to a world-space compass bearing and uses **pitch** and **yaw** in degrees instead of X/Y offsets. `0, 0` points north, and yaw wraps so `360` is the same as `0`. The panel is anchored once at the chosen bearing and then stays fixed in world space while the player turns or moves.
- `WRIST` follows the selected left or right hand when a valid hand transform is available, uses the X/Y offsets, and falls back to the matching wrist-side position otherwise. The wrist hand defaults to left and is saved.
- X/Y offsets are in meters. Distance and text scale range from `0.10` to `4.00`. Max metrics per column ranges from `1` to `20`.
- All overlay and menu text uses the font atlas with `FilterMode.Point`, so glyphs stay sharp at every scale. The filter is reapplied whenever the dynamic font atlas is rebuilt.
- Text scale, drop shadow, background opacity, dynamic/static colors, and poll interval are adjustable.
- The header (`GVR METRICS`, stats summary, separator line) and the `M OR DOUBLE Y MENU` footer hint can be hidden with `OVERLAY → HEADER`. Hiding them reclaims both spaces so the metric rows move up and the graph panel follows.
- Values show `N/A` when the game does not expose them. `N/A` always uses the muted grey palette color. Metrics that are disabled are not evaluated.
- Long values wrap onto extra lines at word boundaries. Words that are wider than the value column are hyphenated and continue on the next line. A wrapped row grows in height so it never overlaps the metric below it.
- `FIXED` is positioned on layout changes, and the camera-local position is not rewritten every frame. `SPACE` is anchored once in world space and then only its scale is refreshed, so it has zero position jitter. `WRIST` uses a short smoothing filter. HUD and graph updates run in `LateUpdate`.
- Turning the HUD off hides the HUD, graph panel, and their green accent bar while preserving the individual graph toggles.

Default layout values:

```text
Anchor: FIXED
WristHand: LEFT
MaxMetricsPerColumn: 10
OffsetX: 0.00 m
OffsetY: 0.00 m
Pitch: 0 deg
Yaw: 0 deg
Distance: 1.00 m
TextScale: 1.00x
BgOpacity: 35%
PollInterval: 0.25 s
SortMode: ALPHA
Shadow: ON
DynamicColors: ON
ShowHeader: ON
Graphs: ON
```

## METRICS

| Label | Meaning |
| --- | --- |
| `NAME` | Local player nickname. |
| `XYZ` | World position, rounded to whole units. |
| `ROT` | Head rotation as signed `X, Y, Z` Euler angles in degrees. |
| `VEL` | Instantaneous movement speed in m/s. |
| `MAX VEL` | Peak speed since the last reset or room change. |
| `H-VEL` | Horizontal speed in m/s. |
| `V-VEL` | Signed vertical velocity in m/s. |
| `L-VEL` | Left controller/hand speed in m/s. |
| `R-VEL` | Right controller/hand speed in m/s. |
| `GND` | Grounded state (`TRUE` / `FALSE`). |
| `MAT` | Current surface material name. |
| `STAT` | Game-mode status: `RUNNER`, `IT`, `INFECTED`, `FROZEN`, `HUNTED`, `TARGET`, `HUNTER`, `SAFE`, or `TAGGED`. |
| `FREEZE` | Tag/freeze timer remaining time in all tag-based modes, or `READY`. |
| `SR` | Shiny Rocks balance. |
| `ROOM` | Current room code. |
| `LOBBY` | `PUBLIC` or `PRIVATE`. |
| `REG` | Server region. |
| `QUEUE` | Current matchmaking queue. |
| `GM` | Game mode name. |
| `MAP` | Active map/zone. |
| `PIR` | Players in room. |
| `ALIVE` | Untagged / total players, based on the active game mode. |
| `TIL` | Time in the current lobby. |
| `PING` | Photon round-trip ping in ms. |
| `LOSS` | Round-trip time variance / jitter in ms. |
| `MCL` | Master client (`TRUE` / `FALSE`). |
| `MODS` | Modded-lobby heuristic (`TRUE` / `FALSE`). |
| `FPS` | Smoothed frames per second. |
| `HZ` | Headset display refresh rate. |
| `FT` | Smoothed frame time in ms. |
| `GFT` | GPU frame time in ms from Unity's `FrameTimingManager`. Shows `N/A` when the platform does not expose GPU timing. |
| `CFT` | CPU frame time in ms from `FrameTimingManager`, falling back to the wall-clock frame time. |
| `FTV` | Standard deviation of the last 120 frame times in ms (frame-time jitter). |
| `DROP` | Frames that missed the display deadline since the last stats reset. A frame counts as dropped when it exceeds 1.5x the headset refresh interval. |
| `CPU TEMP` | CPU package/thermal-zone temperature in degrees Celsius from Windows PDH thermal-zone counters. |
| `GPU TEMP` | GPU temperature in degrees Celsius from NVIDIA NVML, Intel Level Zero Sysman, or AMD ADL. Integrated GPUs that expose no separate sensor use the shared CPU die thermal zone. |
| `GC ALC` | Managed allocations per frame on the main thread in KB, smoothed. |
| `GC COL` | Total generation-0 garbage collections since the process started. |
| `DRAWS` | Render draw calls from the Unity render profiler counter. |
| `BATCH` | Render batches from the Unity render profiler counter. |
| `SPC` | SetPass calls from the Unity render profiler counter. |
| `TRIS` | Rendered triangles from the Unity render profiler counter. |
| `ASW` | ASW / motion smoothing (`ON` / `OFF`). |
| `BAT` | Headset battery percentage, polled from SteamVR/OpenVR or the Meta/Oculus runtime every 3 seconds. |
| `RES` | Current per-eye render resolution (`WIDTHxHEIGHT`) and updates when dynamic resolution changes. |
| `H-RES` | Current per-eye render height in pixels. |
| `W-RES` | Current per-eye render width in pixels. |
| `CPU` | System-wide CPU utilization percentage. |
| `GPU` | GPU 3D-engine utilization percentage. |
| `MEM` | Available physical RAM. |
| `RAM` | Total physical RAM. |
| `RAM U` | Used physical RAM (`total - available`). |
| `RAM %` | Used physical RAM percentage. |
| `VRAM` | Total GPU memory (dedicated VRAM, or shared GPU memory on integrated graphics). |
| `VRAM U` | GPU memory currently in use. |
| `VRAM %` | GPU memory utilization percentage. |
| `CPU NAME` | Processor name from the Windows registry. |
| `GPU NAME` | Active graphics adapter name from DXGI. |
| `CORES` | Logical CPU core count. |
| `TIME` | Local system time (`HH:mm:ss`). |
| `SESS` | Session playtime. |
| `PID` | Photon actor number, falling back to the PlayFab or Photon user ID. |
| `PATCHES` | Number of Harmony-patched methods (all loaded mods). |
| `CCS` | Current CPU clock in GHz, from the Windows `Actual Frequency` performance counter with a nominal-clock fallback. |
| `GCS` | Current GPU clock in GHz, read through Intel Level Zero Sysman when available. |
| `COS` | Number of cosmetics owned by the local player. |
| `EC` | Number of cosmetic slots currently equipped. |
| `RGB` | Local player's color code, where each channel is `0-9` and maps to `0-255`. The value is drawn in the player's color, so `9, 0, 0` is red. |

Dynamic colors use thresholds for FPS, frame time, ping, jitter, battery, CPU/GPU load, memory pressure, status, grounded, freeze, master client, and modded state. Static mode uses a fixed value color. `RGB` always uses the local player's color, even when dynamic colors are off.

Hardware metrics use Windows APIs directly: `GetSystemTimes` for CPU load, Performance Data Helper (PDH) for CPU clock, CPU temperature, GPU engine, and adapter-memory counters, `GlobalMemoryStatusEx` for RAM, DXGI for GPU identity, Intel Level Zero Sysman for GPU clock/temperature, NVIDIA NVML and AMD ADL for GPU temperature, and the registry for the CPU name. Unity's `FrameTimingManager` supplies GPU/CPU frame timing, `ProfilerRecorder` supplies render statistics, and `GC` supplies allocation/collection counters. Values show `N/A` (always grey) if a counter is unavailable on the host system.

## GRAPHS

The graph panel is placed directly under the HUD, with a small gap and no overlap, and can be enabled from the `GRAPHS` tab or the `OVERLAY` tab. Graphs are **on by default** in `v1.1`. For `FIXED` and `WRIST`, if there is not enough room below the HUD, the graph panel moves above it and both panels are clamped to stay inside the view. With `SPACE`, the graph canvas is reparented to world space and follows the HUD on its bearing, so neither panel jitters. Turning the HUD off hides the graph panel as well.

- `FPS` — smoothed frames per second.
- `FRAME TIME` — smoothed frame time in ms.
- `PING` — Photon ping in ms.
- 120 samples at 10 Hz = 12 seconds of history.
- Each graph keeps a 300 x 40 sparkline texture.
- Graph scale is adjustable from 0.5x to 2x. Distance and text scale are adjustable from 0.10 to 4.00.
- `CLEAR GRAPH HISTORY` resets all samples.
- The green accent bar is part of the graph panel. Turning `GRAPHS` off hides the whole panel, including the green bar.
- If graphs are on but every subgraph is off, the panel shows `NO GRAPHS ENABLED` instead of disappearing silently.
- The graph canvas sorts above the HUD canvas, so it remains visible if the two overlap.
- The panel tracks the HUD position and only writes a new transform when the target moves, so it does not drift or jitter while the head moves.

## PRESETS

| Preset | Contents |
| --- | --- |
| `MINIMAL` | Name, velocity, status, room, game mode, FPS, ping, system time. |
| `COMP` | Competitive set: name, position, velocities, grounded, status, freeze, room/lobby/region/queue/mode/map, players, alive, lobby time, ping, loss, master client, mods, FPS, HZ, frame time, battery, time. |
| `FULL` | All metrics. |
| `CUSTOM 1-3` | User-saved metric selection and full layout. |

New installs start with the `MINIMAL` metric set. `SAVE CUSTOM 1/2/3` stores the current metrics and layout into the matching slot. Applying a custom slot restores both.

## CONFIGURATION

Settings are stored at:

```text
Gorilla Tag\BepInEx\config\GVRMetrics\settings.json
```

The file is written automatically and contains the layout, enabled metrics, graph options, and preset definitions. Delete the file to return to defaults on the next launch.

Important fields:

```json
{
  "SettingsVersion": 6,
  "OverlayEnabled": true,
  "ShowHeader": true,
  "Anchor": "FIXED",
  "WristHand": "LEFT",
  "MaxMetricsPerColumn": 10,
  "OffsetX": 0.0,
  "OffsetY": 0.0,
  "Pitch": 0.0,
  "Yaw": 0.0,
  "Distance": 1.0,
  "TextScale": 1.0,
  "BgOpacity": 0.35,
  "Shadow": true,
  "DynamicColors": true,
  "PollInterval": 0.25,
  "SortMode": 0,
  "Graphs": true,
  "GraphFps": true,
  "GraphFrameTime": true,
  "GraphPing": true,
  "GraphScale": 1.0
}
```

`SortMode` is `0` = alphabetical, `1` = category, `2` = spec/catalog order.

`SettingsVersion` is used for one-time migrations. Settings created by `BETA 1.0.0` do not contain it, so on first launch `BETA 1.1.0` enabled the graph panel once and wrote `SettingsVersion: 1`. `BETA 1.2.0` migrated to `SettingsVersion: 2` by enabling `ROT`. `BETA 1.3.0` migrated to `SettingsVersion: 3`: `CENTER` becomes `FIXED`, removed anchors fall back to `FIXED`, new resolution and hardware metrics are enabled once, and unknown/removed metric names are ignored. `BETA 1.3.1` migrates to `SettingsVersion: 4`, removes the `DEV` preset, renames `NORMAL`/`DEFAULT` to `FULL`, adds wrist-hand and max-column defaults, and leaves existing metric selections and layout values untouched. It then migrates to `SettingsVersion: 5` by enabling `CCS`, `GCS`, `COS`, `EC`, and `RGB` once. `v1.1` migrates to `SettingsVersion: 6` by enabling `GFT`, `CFT`, `FTV`, `DROP`, `CPU TEMP`, `GPU TEMP`, `GC ALC`, `GC COL`, `DRAWS`, `BATCH`, `SPC`, and `TRIS` once. New installs start with `MINIMAL` and are written directly at version 6.

## BUILD FROM SOURCE

Requirements:

- .NET SDK 8.x
- Gorilla Tag installed at the path in `src/GVRMetrics/GVRMetrics.csproj` (`C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag` by default)
- Unity `6000.2.9f1` only if you need to rebuild the asset bundle

Build the plugin:

```powershell
dotnet build "C:\GVR Metrics Tool\src\GVRMetrics\GVRMetrics.csproj" -c Release
```

Output:

```text
src\GVRMetrics\bin\Release\netstandard2.1\GVRMetrics.dll
```

Release builds disable debug symbols, so the distributed DLL does not embed the local source or PDB path.

Rebuild the font/shader bundle (only needed if the font or shader changes):

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.2.9f1\Editor\Unity.exe"
$project = "C:\GVR Metrics Tool\tools\FontBundle"
$log = "C:\GVR Metrics Tool\tools\FontBundle\build.log"
$args = '-batchmode -nographics -quit -projectPath "' + $project + '" -executeMethod GVRMetricsBundleBuilder.Build -logFile "' + $log + '"'
Start-Process -FilePath $unity -ArgumentList $args -Wait
```

Bundle output:

```text
tools\FontBundle\Build\gvr_assets
```

Deploy:

```powershell
$game = "C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag"
$dest = Join-Path $game "BepInEx\plugins\GVRMetrics"
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item "C:\GVR Metrics Tool\src\GVRMetrics\bin\Release\netstandard2.1\GVRMetrics.dll" $dest -Force
Copy-Item "C:\GVR Metrics Tool\tools\FontBundle\Build\gvr_assets" $dest -Force
```

Close Gorilla Tag before copying; Windows locks loaded DLLs.

## ASSET BUNDLE

The bundle is built for `StandaloneWindows64` with Unity `6000.2.9f1` and contains:

- `Assets/GVRMetrics/Font/UtopiumOldRemake.ttf` as `UtopiumOldRemake`
- `Assets/GVRMetrics/Shaders/GVRMetricsOverlay.shader` as `GVRMetrics/Overlay`

The shader uses:

```text
ZTest Always
ZWrite Off
Blend SrcAlpha OneMinusSrcAlpha
Queue = Overlay (materials override to 4500)
```

It includes stereo-instancing macros so the UI renders correctly in single-pass/multiview VR.

## TROUBLESHOOTING

**Menu does not open**

- Check `BepInEx/LogOutput.log` for the plugin startup lines.
- On PC, make sure the Gorilla Tag window has keyboard focus and press `M`.
- In VR, double-tap `Y` within 0.35 seconds.
- If another mod binds `M` or `Y`, disable it or use the other input.

**Overlay is missing**

- Open the menu and confirm `OVERLAY` is on and at least one metric is enabled.
- Use `OVERLAY → RESET LAYOUT` if the panel was moved off-screen or scaled badly.
- Check the log for `Using fallback overlay shader`; the fallback may not stay above geometry.

**Font looks like the default font**

- Confirm `gvr_assets` is next to `GVRMetrics.dll`.
- Check the log for `Loaded asset bundle` and `Font: UtopiumOldRemake`.
- If the bundle is missing, the plugin falls back to `LegacyRuntime.ttf`/`Arial`/OS Arial.

**Settings are wrong or the panel is unusable**

- Close the game and delete `BepInEx/config/GVRMetrics/settings.json`.
- Restart; defaults are recreated.

## NOTES

- `LOSS` is round-trip variance, not a true packet-loss percentage.
- `MODS` is a heuristic based on the game-mode string, `GameModeType.Custom`, and room custom-property markers (`utilla`, `gorillalibrary`, `gllib`, `modded`).
- `PATCHES` counts every Harmony-patched method in the process, including other mods.
- `ALIVE` depends on the active game mode's infected/frozen/hunted lists.
- `VRAM` shows dedicated video memory on discrete GPUs and shared GPU memory on integrated graphics, so both report usable values.
- `GCS` depends on the GPU driver exposing Level Zero Sysman. On this Intel Iris Xe host it reports the resolved GPU clock in MHz; unsupported adapters show `N/A`.
- `COS` counts unique owned cosmetic item IDs. `EC` counts equipped slots, including holdables.
- `RGB` reads `VRRig.LocalRig.playerColor` and converts each channel to `0-9` with the game's own mapping (`RoundToInt(channel * 9)`). It shows `N/A` until the local rig color is initialized.
- Headset battery is read from `Prop_DeviceBatteryPercentage_Float` in SteamVR/OpenVR first, then from `OVRPlugin.batteryLevel` for Meta standalone and Horizon Link sessions. It is requested again every 3 seconds; no cached value is reused indefinitely.
- The HUD and menu are parented to the main VR/desktop camera and use the custom always-on-top material.
- The bundle is built for Direct3D 11, matching the installed game's renderer.
