# Validation

## Automated checks

Run everything in one go. It builds, tests and packages without touching your game install:

```powershell
./Validate.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\Derail Valley'
```

This runs:

- `Build.ps1` against your installed game and UMM (never the old `lib/` assemblies);
- ten offline test suites in `tests/` (driving maths, route core, route service, geometry, names, signs, optional signals, car list, telemetry, traffic);
- the metadata contract audit in `tools/OptionalContracts`, which checks that the game and optional-mod members the HUD reads still exist;
- `Package.ps1` and the artifact audit, which confirms the ZIP holds only our own files;
- the installer fixtures in `tests/Install.Tests.ps1`, which write only under `build/`;
- `git diff --check`.

Expect zero warnings and every suite to pass. The suites use test doubles; they do not run Unity.

## In-game checks

Automated checks cannot confirm what you see in the game. Before a release, drive a short route and check:

- the metrics, route list and graph appear and update;
- windows detach, attach, drag, resize and keep their place after a restart;
- signals, speed boards and switches match what is on the line;
- with and without DVSignals, AI Traffic and DoubleTrack;
- no noticeable stutter while stationary or moving.

Record the results, and anything still untested, in [HANDOVER.md](HANDOVER.md).

## Installing a test build

Close the game, then run `./Install.ps1 -GamePath '<game path>'`. It backs up the current mod, keeps your settings and UMM flags, and clears this mod's UMM cache.
