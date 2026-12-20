# Project context

Yet Another HUD is a net48 Unity Mod Manager mod for Derail Valley, drawn with runtime IMGUI. It is a fork of [mspielberg/dv-hud](https://github.com/mspielberg/dv-hud) (MIT), built on Koteq's compatibility work.

## Ground rules

- Prefer the game's own data and the smallest fix the evidence supports.
- Optional mods stay optional: no static references, no hard requirements.
- Never bundle game, Unity, UMM, Harmony or optional-mod assemblies.
- Keep every collected route observation. Display filters hide rows; they never drop data.
- Do not guess units, sign ownership, reservation owners or multiplayer state. Say "unknown" instead.

## How it fits together

| Area | Files | Role |
| --- | --- | --- |
| Entry and settings | `HeadsUpDisplay.cs`, `Settings.cs` | UMM lifecycle and the settings page |
| Metrics | `Providers/NativeTelemetry.cs`, `*Providers.cs`, `Registry.cs` | Reads loco and train state |
| Route walk | `Route/RouteWalker.cs`, `Providers/NativeRouteGeometry.cs` | Follows the selected track connections up to 50 km, across frames, with directed loop protection |
| Signs | `Providers/NativeRouteSignIndex.cs` | Ties each sign to its exact track (see [NATIVE_SIGN_ASSOCIATION.md](NATIVE_SIGN_ASSOCIATION.md)) |
| Signals | `Providers/OptionalSignalTelemetry.cs` | Reads DVSignals / AI Traffic by reflection (see [OPTIONAL_SIGNAL_ADAPTER.md](OPTIONAL_SIGNAL_ADAPTER.md)) |
| Traffic | `Providers/NativeRouteTraffic.cs` | Places other loaded cars on the route |
| Capture | `Providers/RouteMonitorService.cs` | Schedules collection and publishes immutable snapshots |
| Display | `Overlay/*.cs`, `Route/RouteListText.cs`, `Route/SignalText.cs` | Windows, graph, list and inspector |

All windows share one collector. Collection runs in `Update`, never in `OnGUI`. There is no Mod Toolbar integration.

## Provenance

The public history starts at upstream commit `9acf926` and imports the fork source in one commit. Koteq's commits are credited but not imported, because they contained game DLLs. QuantitiesNet is a pinned submodule. See [LICENSING.md](LICENSING.md).

## Known limits

- Distant DVSignals aspects can be stale; DVSignals updates mostly within 1.5 km of the camera.
- Trains that are not loaded locally cannot be shown.
- Multiplayer ownership is not tracked.
