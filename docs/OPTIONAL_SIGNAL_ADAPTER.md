# Optional signal adapter

`OptionalSignalTelemetry` reads signal state from DVSignals and, when present, AI Traffic. Neither mod is required, and the HUD never changes their state.

## What it does

- Uses the HUD's own route intervals. It does not walk the route again.
- Keeps every signal head on the route, including opposite-facing and distant heads. Distance is measured to the controller's placement.
- Places a signal only from its exact track and span. Signals without a placement are counted as partial coverage, never guessed onto a nearby track.
- Works across frames with a 2 ms budget and no signal-count cap.
- Finds the existing `SignalManager` instance directly. It never searches the scene or creates one.

## Reading the results

- **Aspects** — names and stop reasons follow the DVSignals default pack. Yellow lamps show as yellow, including `Expect stop`.
- **Freshness** — DVSignals updates mostly within 1.5 km of the camera, so distant aspects may be stale.
- **Reservations** — `AI reserved` only when AI Traffic confirms it. A DVSignals reservation without an AI owner reads `Reserved by you`, or `Reserved by player` in multiplayer. Anything uncertain reads `Reserved`.

## Checking compatibility

```powershell
dotnet run --project tools/OptionalContracts/OptionalContracts.csproj --configuration Release -p:NuGetAudit=false -- "<game path>\Mods" ".\build\optional-contract-audit.json"
```

This reads assembly metadata only and never runs the inspected code.
