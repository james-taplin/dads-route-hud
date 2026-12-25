# Yet Another HUD

A heads-up display for [Derail Valley](https://store.steampowered.com/app/588030/Derail_Valley/) that shows how your train is running and what lies ahead on the line.

- **Driving metrics**: speed, controls, brakes, power, gradient and many more, in columns or a single strip.
- **Track ahead**: a grade profile and event list for up to 50 km. It shows signals, speed boards, switches, grades and station tracks along the way the points are set.
- **Train details**: length, mass, and an optional car list with jobs, destinations and brake status.
- **Your layout**: attach everything to one window or split metrics, route and details into separate windows you can move and resize.

It is a fork of Zeibach's MIT-licensed Heads-up Display, carried forward with Koteq's compatibility work.

## Install

1. Install [Unity Mod Manager](https://www.nexusmods.com/site/mods/21) for Derail Valley.
2. Download the latest `DadsRouteHUD-x.y.z.zip` from [Releases](https://github.com/james-taplin/dads-route-hud/releases).
3. Drag the ZIP into Unity Mod Manager's **Mods** tab, or extract it into `Derail Valley\Mods\`.
4. Start the game. Open the UMM window (Ctrl+F10) to change settings.

The mod ID and folder are still `DadsRouteHUD`, so earlier installs and saved settings carry over.

## Optional mods

Nothing else is required. If these are installed, the HUD uses them:

- **DVSignals**: signal names and aspects in the route list and map.
- **AI Traffic**: shows when a block is reserved by AI.
- **DoubleTrack**: its signs appear like the game's own.
- **Dad's Route Manager**: adds a guidance row to the main HUD with your planned destination.

The HUD only reads what these mods already know. It never sets signals, switches or reservations.

## Using it

See the **[wiki](https://github.com/james-taplin/dads-route-hud/wiki)** for every setting and how to read the display. A few quick tips:

- Use the **Detach route** and **Detach metrics** buttons in the HUD header to give each part its own window.
- With the game cursor free, drag a window by its header, or resize it from the lower-right corner.
- Set the look-ahead distance in the **Route range** box at the top of the settings.
- A short route on the map means the line ends, loops, or has not been mapped yet. The line below the route list says which.

## What's new

- **0.6.9**: A simpler route map: just the title bar, the map with its icons, and the distance scale.
- **0.6.8**: The HUD takes much less time to draw, most of all with a long route on the graph.
- **0.6.7**: Renamed to Yet Another HUD. Nothing else changed.
- **0.6.6**: Signal names and stop reasons use the DVSignals default wording.
- **0.6.5**: A cleaner, colour-coded route list. Inactive signals and bare sign poles are hidden.
- **0.6.4 / 0.6.3**: Lower memory use while driving.

Older changes are in the [commit history](https://github.com/james-taplin/dads-route-hud/commits).

## Building from source

You need the .NET 8 SDK and a Derail Valley install with Unity Mod Manager. Clone with submodules, then:

```powershell
./Build.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\Derail Valley'
./Package.ps1
```

To run every check, use `./Validate.ps1 -GamePath '<game path>'`. See [docs/VALIDATION.md](docs/VALIDATION.md). None of these scripts touch your game install. Contributors should also read [docs/PROJECT_CONTEXT.md](docs/PROJECT_CONTEXT.md).

## Licence and credits

MIT. See [LICENSE](LICENSE), [CREDITS.txt](CREDITS.txt) and [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt). Game, Unity, mod-loader and optional-mod files are not included.
