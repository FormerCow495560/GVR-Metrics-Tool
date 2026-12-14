# GVR METRICS TOOL

GVR Metrics Tool is a BepInEx 5 plugin for Gorilla Tag that draws an always-on-top performance and session HUD in PC and VR. It uses the supplied Gorilla Tag font, `UtopiumOldRemake`, and a custom `ZTest Always` UI shader so the overlay stays visible through geometry.

The plugin also includes an in-game settings menu, metric toggles, presets, and live performance graphs. The HUD header can be hidden, and the graph panel (including its green accent bar) disappears completely when graphs are disabled.

## STATUS

- Version `v1.2` for Gorilla Tag (Unity `6000.2.9f1`) with BepInEx `5.4.23.5` (Mono, 64-bit).
- The font and shader bundle is embedded in `GVRMetrics.dll`, so the DLL alone contains the font and shader; the separate `gvr_assets` files are optional fallbacks.
- `v1.2` adds frame-timing, thermal, GC and render metrics, tag/distance/session metrics, extra graphs, total-overlay `SCALE`, a `FIXED` roll lock, a world-locked `SPACE` bearing that follows your position, and sharp point-sampled text. New installs start with the `MINIMAL` metric set.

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
   GVR Metrics Tool 1.2 loading...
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

- **OVERLAY** — anchor, X/Y offset or pitch/yaw, wrist hand, roll lock (FIXED only), distance, scale, background opacity, poll rate, graph scale, sort order, max metrics per column, text effect, dynamic colors, overlay/graph/header visibility, and layout reset.
- **METRICS** — toggle individual metrics. Metrics are shown 20 per page in two columns of ten. Includes `ALL`, `NONE`, and `COMP SET` shortcuts.
- **GRAPHS** — enable/disable the graph panel and each graph, change graph scale, sample count and max graphs per column, and clear graph history.
- **PRESETS** — apply `MINIMAL`, `COMP`, `FULL`, or a saved custom slot; save the current metrics + layout into `CUSTOM 1`–`CUSTOM 3`; reset all settings.
- **INFO** — controls, metric list, file paths, and a quick reset button.

Settings save automatically whenever a change is made. The footer has a `CLOSE` button.

## HUD

- **1–20 stats per column** (default 10). Extra stats flow into additional columns. The 80 built-in metrics fit in 8 columns at the default setting. Very low values create more columns and a wider panel.
- Default sort is **alphabetical**. Sort modes are `ALPHA`, `CATEGORY`, and `SPEC` (catalog order).
- Anchors: `FIXED`, `SPACE`, `WRIST`.
- `FIXED` is camera-relative and uses the X/Y offsets, matching the old `CENTER` behavior.
- `SPACE` is a world-locked bearing that follows your position, not your view: when you switch to it, the bearing is captured once from your head rotation (the `ROT` metric's yaw/pitch plus the **pitch**/**yaw** offsets, `0, 0` = straight ahead) and then frozen — turning your head afterwards does not move or rotate the panel. Changing the pitch/yaw settings adjusts the frozen bearing. Position follows locomotion (rig XZ + camera height) with no smoothing of our own.
- `WRIST` follows the selected left or right hand when a valid hand transform is available, uses the X/Y offsets, and falls back to the matching wrist-side position otherwise. The wrist hand defaults to left and is saved.
- X/Y offsets are in meters. Distance and scale range from `0.10` to `4.00`. Distance only changes how far the overlay sits from your vision — the panel's physical size and column spacing never change with it (it naturally looks smaller farther away). Scale multiplies the whole overlay (panel, rows, fonts and the graph panel); `GRAPH SCALE` then zooms the graphs further on top. Max metrics per column ranges from `1` to `20`.
- All overlay and menu text uses the point-filtered font atlas sampled at its base mip level (anti-aliasing off), so glyphs stay sharp at every scale.
- Scale, text effect (`TEXT: SOLID` / `TEXT: SHADOW` / `TEXT: OUTLINE`, cycling — solid is plain text, shadow is a drop shadow one pixel down, outline draws an outline around every letter), background opacity, dynamic/static colors, and poll interval are adjustable. The menu itself always renders its text with a shadow, regardless of this setting. `FIXED` mode also has a `ROLL LOCK` toggle (off by default) that keeps the panel upright — your view still carries it, but without the Z-axis twist when you tilt your head sideways.
- The header (`GVR METRICS`, stats summary, separator line) and the `M OR DOUBLE Y MENU` footer hint can be hidden with `OVERLAY → HEADER`. Hiding them reclaims both spaces so the metric rows move up and the graph panel follows.
- Values show `N/A` when the game does not expose them. `N/A` always uses the muted grey palette color. Metrics that are disabled are not evaluated.
- Long values wrap onto extra lines at word boundaries. Words that are wider than the value column are hyphenated and continue on the next line. A wrapped row grows in height so it never overlaps the metric below it.
- `FIXED` is positioned on layout changes, and the camera-local position is not rewritten every frame — unless `ROLL LOCK` is on, in which case its upright orientation is recomputed every frame from the camera forward's yaw/pitch. `SPACE` is rewritten every frame in `LateUpdate` from the frozen bearing plus the rig follow position. `WRIST` uses a short smoothing filter. HUD and graph updates run in `LateUpdate`.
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
Text effect: SHADOW
FixedRollLock: OFF
DynamicColors: ON
ShowHeader: ON
Graphs: ON
GraphSamples: 120
MaxGraphsPerColumn: 3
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
| `MSTAT` | Whether the local player is the master client (`TRUE` / `FALSE`). |
| `MASTER` | Current master client's player name. |
| `MODDED` | Modded-lobby heuristic (`TRUE` / `FALSE`). |
| `FPS` | Smoothed frames per second. |
| `HZ` | Headset display refresh rate. |
| `FT` | Smoothed frame time in ms. |
| `GFT` | GPU frame time in ms (Unity frame timing, with Meta/OpenVR runtime fallbacks). Shows `N/A` when the platform does not expose GPU timing. |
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
| `VER` | Current game version (`Application.version`). |
| `TAGS` | Tags you gave in the current lobby (all tag-based modes; resets on leaving/changing lobby). |
| `TAGGED` | Times you were tagged in the current lobby (same reset behavior). |
| `S TAGS` | Tags you gave this session (since game start). |
| `S TGD` | Times you were tagged this session (since game start). |
| `DIST` | Distance travelled this session in meters (teleport jumps excluded). |
| `V DIST` | Vertical distance travelled this session in meters. |
| `H DIST` | Horizontal distance travelled this session in meters. |
| `AVG VEL` | Average velocity this session: total distance / session playtime, in m/s. |
| `JOINS` | Lobbies successfully joined this session. |
| `SRV T` | Cumulative time untagged in the current lobby (`N/A` outside a lobby, in a non-tag mode, or while tagged). |
| `CCS` | Current CPU clock in GHz, from the Windows `Actual Frequency` performance counter with a nominal-clock fallback. |
| `GCS` | Current GPU clock in GHz, read through Intel Level Zero Sysman or NVIDIA NVML when available. |
| `COS` | Number of cosmetics owned by the local player. |
| `EC` | Number of cosmetic slots currently equipped. |
| `RGB` | Local player's color code, where each channel is `0-9` and maps to `0-255`. The value is drawn in the player's color, so `9, 0, 0` is red. |

Dynamic colors use thresholds for frame time, ping, jitter, battery, CPU/GPU load, memory pressure, status, grounded, freeze, master client, and modded state; `FPS` and `HZ` use fixed bands (59 and below red, 60–71 amber, 72 and above green). Static mode uses a fixed value color. `RGB` always uses the local player's color, even when dynamic colors are off.

Hardware metrics use Windows APIs directly: `GetSystemTimes` for CPU load, Performance Data Helper (PDH) for CPU clock, CPU temperature, GPU engine, and adapter-memory counters, `GlobalMemoryStatusEx` for RAM, DXGI for GPU identity, Intel Level Zero Sysman and NVIDIA NVML for GPU clock/temperature, AMD ADL for GPU temperature, and the registry for the CPU name. GPU/CPU frame timing comes from Unity frame timing with Meta/OpenVR runtime fallbacks; render statistics are sampled from the renderers inside the VR camera frustum; `GC` supplies allocation/collection counters. Values show `N/A` (always grey) if a counter is unavailable on the host system.

## GRAPHS

The graph panel is instanced to the main overlay: its canvas is a child of the HUD root, anchored directly below the HUD panel in every anchor mode (`FIXED`, `SPACE`, `WRIST`), so it inherits the HUD transform and can never overlap it at low distances. It can be enabled from the `GRAPHS` tab or the `OVERLAY` tab. Graphs are **on by default** in `v1.2` (FPS, frame time and ping; the rest are opt-in). Turning the HUD off hides the graph panel as well. Disabling `HEADER` also hides the graph panel's `PERFORMANCE` title, samples subtitle and green accent bar, and collapses its header space.

- `FPS` — smoothed frames per second.
- `FRAME TIME` — smoothed frame time in ms.
- `PING` — Photon ping in ms.
- `GFT` — GPU frame time in ms (runtime frame-timing fallbacks).
- `CFT` — CPU frame time in ms.
- `VEL` — player speed in m/s.
- `GC ALC` — GC allocation in KB per frame.
- `CPU %` / `GPU %` — processor and graphics utilisation.
- Sample count is adjustable from 50 to 200 (default 120) at 10 Hz — 5 to 20 seconds of history.
- `MAX GRAPHS / COLUMN` (1–5, default 3) wraps enabled graphs into extra columns beside the first.
- Each graph keeps a 300 x 40 sparkline texture.
- Graph scale is adjustable from 0.5x to 2x, on top of the overall overlay `SCALE` (0.10 to 4.00, same range as distance).
- `CLEAR GRAPH HISTORY` resets all samples.
- The green accent bar is part of the graph panel. Turning `GRAPHS` off hides the whole panel, including the green bar.
- If graphs are on but every subgraph is off, the panel shows `NO GRAPHS ENABLED` instead of disappearing silently.

## PRESETS

| Preset | Contents |
| --- | --- |
| `MINIMAL` | Name, velocity, status, room, game mode, FPS, ping, system time. |
| `COMP` | Competitive set: name, position, velocities, grounded, status, freeze, room/lobby/region/queue/mode/map, players, alive, lobby time, ping, loss, master client, mods, FPS, HZ, frame time, battery, time. |
| `FULL` | All metrics. |
| `CUSTOM 1-3` | User-saved metric selection and full layout. |

New installs start with the `MINIMAL` metric set. `SAVE CUSTOM 1/2/3` stores the current metrics and layout into the matching slot. Applying a custom slot restores both; an empty slot changes nothing and reports `CUSTOM SLOT EMPTY - SAVE FIRST`. The `NONE` shortcut in the METRICS tab clears the whole selection (the panel then shows only its header/footer), while `RESET EVERYTHING` restores the `MINIMAL` set and default layout, including graph scale, graph samples, text effect and roll lock.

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
  "GraphGpuFrameTime": false,
  "GraphCpuFrameTime": false,
  "GraphVelocity": false,
  "GraphGcAllocation": false,
  "GraphCpuUsage": false,
  "GraphGpuUsage": false,
  "GraphScale": 1.0,
  "GraphSamples": 120,
  "MaxGraphsPerColumn": 3,
  "FixedRollLock": false,
  "TextOutline": false
}
```

`SortMode` is `0` = alphabetical, `1` = category, `2` = spec/catalog order.

`SettingsVersion` is used for one-time migrations. Settings created by `BETA 1.0.0` do not contain it, so on first launch `BETA 1.1.0` enabled the graph panel once and wrote `SettingsVersion: 1`. `BETA 1.2.0` migrated to `SettingsVersion: 2` by enabling `ROT`. `BETA 1.3.0` migrated to `SettingsVersion: 3`: `CENTER` becomes `FIXED`, removed anchors fall back to `FIXED`, new resolution and hardware metrics are enabled once, and unknown/removed metric names are ignored. `BETA 1.3.1` migrates to `SettingsVersion: 4`, removes the `DEV` preset, renames `NORMAL`/`DEFAULT` to `FULL`, adds wrist-hand and max-column defaults, and leaves existing metric selections and layout values untouched. It then migrates to `SettingsVersion: 5` by enabling `CCS`, `GCS`, `COS`, `EC`, and `RGB` once. `v1.1` migrates to `SettingsVersion: 6` without enabling any new metrics: the v1.1 additions (`GFT`, `CFT`, `FTV`, `DROP`, `CPU TEMP`, `GPU TEMP`, `GC ALC`, `GC COL`, `DRAWS`, `BATCH`, `SPC`, `TRIS`) stay off until selected in the menu. Saved selections are preserved and unknown or legacy names are mapped or ignored. `v1.2` keeps `SettingsVersion: 6` and likewise does not auto-enable its new metrics for existing installs. New installs start with `MINIMAL` and are written directly at version 6.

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
- `MODDED` is a heuristic based on the game-mode string, `GameModeType.Custom`, and room custom-property markers (`utilla`, `gorillalibrary`, `gllib`, `modded`). `MASTER` shows the current master client's Photon nickname (your own name when you are master).
- `PATCHES` counts every Harmony-patched method in the process, including other mods.
- Tag counters (`TAGS`, `TAGGED`, `S TAGS`, `S TGD`) are counted from the game managers' tag reports/broadcasts, so they work in infection, freeze tag, hunt, ambush/ghost, guardian, prop hunt, competitive and custom tag modes. Lobby counters reset when you leave or change lobby; session counters reset only when the game restarts. Distance counters additionally reset with the stats-reset gesture, together with the session timer they feed into `AVG VEL`.
- `ALIVE` depends on the active game mode's infected/frozen/hunted lists.
- `VRAM` shows dedicated video memory on discrete GPUs and shared GPU memory on integrated graphics, so both report usable values.
- `GCS` depends on the GPU driver exposing Intel Level Zero Sysman or NVIDIA NVML; unsupported adapters show `N/A`.
- `COS` counts unique owned cosmetic item IDs. `EC` counts equipped slots, including holdables.
- `RGB` reads `VRRig.LocalRig.playerColor` and converts each channel to `0-9` with the game's own mapping (`RoundToInt(channel * 9)`). It shows `N/A` until the local rig color is initialized.
- Headset battery is read from `Prop_DeviceBatteryPercentage_Float` in SteamVR/OpenVR first, then from `OVRPlugin.batteryLevel` for Meta standalone and Horizon Link sessions. It is requested again every 3 seconds; no cached value is reused indefinitely.
- The HUD and menu use the custom always-on-top material.
