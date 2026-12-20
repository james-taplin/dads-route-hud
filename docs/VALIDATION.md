# Validation and acceptance

Automated build/core checks pass as recorded in HANDOVER.md. On 29 October 2026 James reported
that everything in the current 0.5.7 build was looking good and authorized finishing the public
ZIP and pushing main. This is user-reported gameplay acceptance; it is not an independently
measured frame-time comparison or an exhaustive check of every configuration. Earlier pending
candidate procedures below remain useful regression checks.

## Loaded candidate check - 22 October 2026

A stale UMM shadow copy held assembly 0.3.2.0 while later DLLs were installed. The backed-up
cache matches the 0.3.2 package; at handover the installed DLL and regenerated shadow copy both
matched the 0.4.1 package. At James's request, that matching cache was backed up and cleared again
before his next game test; no HUD cache remains until UMM regenerates it. These file checks do
not replace in-game acceptance of 0.3.3 through 0.4.1.
See HANDOVER.md for hashes, backups and the distinction between checked files and reported
runtime evidence.

Before a later install, close DV, back up the mod/settings and UMM Params.xml, and clear stale
DadsRouteHUD.dll.*.cache files only in this mod's installed directory. After restarting, compare
the regenerated cache version/hash with the installed DLL and confirm the candidate's labels
and setting keys. Verify the loaded candidate before diagnosing its behavior.

Logging is currently enabled in the installed Settings.xml, with the original backed up under
artifacts/backups/settings-before-logging-20261022/. During James's next drive, watch for
"Route list N -> M events" lines, their optional "previous capture held" qualifier and optional
signal status. Record the UMM capture count and last rebuild reason if flicker persists.
A quiet count-change log does not prove unchanged rows or explain visible movement. Evaluate
the existing fixes with the corrected cache before changing more flicker code. James launches
and tests the game.

## Repeatable automated checks

On a contributor machine with the installed game, `./Validate.ps1 -GamePath '<game path>'` runs the
complete build, production-boundary suites, metadata audit, package/artifact audit and isolated
installer fixtures. It records build/validation-receipt.json and does not install into the game.
It selects the installed SDK explicitly and scopes/restores its CLI environment. Individual commands:

```powershell
./Build.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\Derail Valley'
dotnet run --project tests/DrivingMath.Tests.csproj --configuration Release
dotnet run --project tests/RouteCore.Tests.csproj --configuration Release
dotnet run --project tests/RouteService.Tests.csproj --configuration Release
dotnet run --project tests/NativeGeometry.Tests.csproj --configuration Release
dotnet run --project tests/NativeNames.Tests.csproj --configuration Release
dotnet run --project tests/NativeSigns.Tests.csproj --configuration Release
dotnet run --project tests/OptionalSignals.Tests.csproj --configuration Release
dotnet run --project tests/CarList.Tests.csproj --configuration Release
dotnet run --project tests/NativeTelemetry.Tests.csproj --configuration Release

dotnet run --project tests/NativeTraffic.Tests.csproj --configuration Release
dotnet run --project tools/OptionalContracts/OptionalContracts.csproj --configuration Release -p:NuGetAudit=false -- 'C:\Program Files (x86)\Steam\steamapps\common\Derail Valley\Mods' '.\build\optional-contract-audit.json'
git diff --check
./Package.ps1
./tests/Install.Tests.ps1
```

Expect zero build warnings/errors and 977 checks across ten suites (0.6.1): 14 driving, 328 route/layout/naming, 156 capture-service lifecycle plus 22 HUD timing, 102 native-geometry, 57 native station/destination, 120 production sign-index, 73 actual optional-adapter, 39 car-list, 51 telemetry/registry and 15 native traffic. The installer fixtures add 12 assertions and the PE contract audit matches 71/71 members. Boundary suites compile actual production code against native/optional/UI test doubles; they do not run Unity. CarList and telemetry use the pinned MIT QuantitiesNet source; they need the submodule, not proprietary references. Run installer fixtures after packaging; they write only below build/, never the actual game. Inspect reference/PE audit, package allowlist/identity/hash and preservation manifest. No static or mandatory optional dependencies; no game/Unity/UMM/Harmony/optional DLLs in the ZIP. Building must leave installed HUD/settings and Params.xml unchanged.

## 0.5.7 staged collector and board-strip candidate - runtime acceptance pending

This candidate must not be installed automatically: James requested staging only. Preserve the
installed 0.5.6 DLL, Settings.xml, UMM flags and cache. After a later explicitly requested install,
verify the new DLL/cache identity before comparing timings. Use the same 20,000 m range/save,
close UMM and observe a stationary 90-second run, then a drive/reversal/optional refresh. Compare
inclusive SignDiscovery/SignSceneRoots, RouteCollectStep and HudUpdate reports; do not add parents
and children or claim the separate rendering stalls are solved. No four global sign-type queries
should occur. Record initial discovery separately from recurring warm work. Root enumeration and
individual native calls still cannot be pre-empted. The synthetic hierarchy tests are not Unity
frame-time evidence. The before-fix cold-search regression failed against 0.5.6, then passes with
zero such calls; captured signs, refresh/reversal and known-root maintenance also progress during
pending discovery.

Check overview, close-up and atlas at narrow/wide widths and fonts 10-28: all boards below the
profile, one shared first row and collision-only second row, compact digit-sized speed backboards,
one explicit +N overflow badge, no adjacent-tile spill or duplicate shared boundary board. Every
observation remains in the scroll list/inspector. Compare visible single/dual list numbers with
actual speed: green at/below limit, yellow positive excess through five, red above five; unknown
speed is neutral and opposite-facing limits are not compared. Repeat with graph sections hidden,
stationary and reverse travel. Colour changes must preserve list glyphs/wrapping/heights; fixed
black footer, job/loco/consist position, green own/orange other cars and saved windows remain.
No game launch, installation or new visual/performance acceptance is claimed by automated checks.

## 0.5.6 speed-colour publication regression - runtime acceptance pending

On James's next normal drive, verify the loaded DLL/cache version and hash, then compare an
upcoming native numeric board with the map. It must use the coloured-number lane rather than
the old V? fallback after the first merged publication. At/below that board's limit is green,
positive excess through 5 km/h yellow, and more than 5 red. Repeat through scheduled refreshes
and while moving. On a dual board each value compares independently. Unknown native text remains
unknown and no live speed remains grey; the complete list and stable footer must remain intact.
Automated tests reproduce the 0.5.5 loss at initial service publication and verify these fields,
numeric-label eligibility and comparisons across held/moving/optional-disabled/stationary paths.
They do not execute Unity's actual label renderer. No game launch is part of these checks.

## 0.5.5 map speeds and native traffic - runtime acceptance pending

Verify loaded DLL/cache 0.5.5. Compare actual native speed-board numbers and positions with the
map, including a dual board, and drive at limit-1, limit, limit+1, limit+5 and limit+6 km/h.
The two values of a dual board should colour independently. No current-speed data must produce
grey, never a guessed green. The annotation compares upcoming boards; it is not the current
applicable speed limit. Crowded boards must have explicit +N counts and full readings in the list.
Check signals retain a separate S row and grouped S counts, with arrows/%/T in the other row.

Check the complete own consist schematic at 0 m in green, one rectangle per car/loco, including
cars behind the captured origin. It is unscaled; the datum is the HUD bogie anchor, not the front
of the train. With another coupled train on the selected native rails, compare orange cars and
nearest-body distance against actual bogie positions. Repeat across junctions, reversed travel,
curved/graded track, close-up and atlas. Car length/body extent and sampling age are approximate.
Park a train on parallel rails: it must stay absent from orange route traffic. Check uncoupling,
coupling, switching player cab, entering/leaving a locomotive, native registry changes, destruction
and no usable source. Missing traffic is not an all-clear claim; virtual/unspawned/remote trains
cannot be located from this source. Repeat with optional route/signal/AI mods absent or inactive.

At narrow/wide windows and fonts 10-28, check speed labels do not overlap or spill into adjacent
atlas tiles, the origin schematic leaves axis/profile/other markers aligned, and the fixed list
footer remains stable. On a fresh stationary 20 km run, compare the existing inclusive stage
reports including RouteTraffic; no repeated scene census should be introduced. Keep unrelated
graphics/probe settings unchanged. No game was launched for the automated checks.

## 0.5.4 stable event list and nearest junction stations - runtime acceptance pending

Confirm the loaded DLL/cache is 0.5.4. With the train stationary, watch several normal signal and
route refreshes: coverage/status changes must stay inside the black bottom overlay without
moving the event heading or rows. A known partial signal sample must keep its warning throughout
refresh; a newly complete sample may clear it. Check no-locomotive and initial pending capture
states, narrow/wide windows and fonts 10-28. The scrollbar and resize grip must remain visible;
minimum window height should leave readable rows above the overlay. Scroll to the last event;
it must clear the footer fully. Job/loco/consist details must be above track events. While moving,
cross metre/kilometre thresholds and pass the widest-distance row: countdown width must not
rewrap the remaining descriptions. Real event/aspect/consist changes can still change content.

At mainline forks and in stations, compare each arrow with the physical throw relative to travel
and check [set] follows native selection. Each branch should name just its nearest next distinct
station by rail distance, never all downstream alternatives. Repeat in reverse travel and after
a native geometry update; unknown/partial evidence must stay explicit. Very gentle turns within
three degrees and short native connectors may read as ahead. These UI and physical comparisons
are not established by compilation or native-boundary regression tests. Preserve the 20 km range
for the performance comparison below; 0.5.4 retains the 0.5.3 performance changes and stage logging.

## 0.5.3 collector performance - stationary runtime comparison required

Preserve the 20,000 m look-ahead and current event filters. After verifying the loaded current DLL/cache,
use a fresh game session to avoid earlier broad-profiling history. Let the loaded scene settle,
close UMM and hold the train at the same stationary position for at least 90 seconds. Keep existing
HUD logging enabled. Read the `HUD timings (inclusive; do not add)` aggregates: HudUpdate,
RouteCollectStep, each SignDiscovery stage, SignMaintenance/RootRefresh/Bootstrap/Projection,
RouteFinish/Publish/Merge/Shift and ListLayout. Compare maxima and over-2-ms counts with the preserved
0.5.1 callback/collector evidence; do not sum overlapping stages or equate FPS changes with isolated
HUD cost. Recurring scene discovery should be absent once initial/availability work has settled.

If using DVPerfProbe for callback corroboration, its supported mode 3 with TimeScripts=false and
TimeModCallbacks=true avoids broad method timers. Preserve and restore its exact settings. Do not
change FSR, graphics or unrelated mods as part of this comparison. Mode 2 remains suitable for
ordinary frame-window evidence, with HUD stage timings providing the leaf split.

Check event/sign coverage alongside timing, including a native and DoubleTrack late placement,
world shift, raw/accessory edit and root removal. Cold discovery/optional activation can still
produce a one-time native call; record it separately from recurring stationary work. Native scene
queries and cooperative budgets are not timed by boundary doubles. James launches the game.

## 0.5.2 readable list, junction destinations and DoubleTrack signs - runtime acceptance pending

On a normal fresh start with DoubleTrack and Toolbox clearance adjustments enabled, compare every
physical speed/grade board along the reported 63 m-1.9 km gap against the list. Confirm loaded DLL
and regenerated cache match 0.5.2, and inspect exact source/track/direction in UMM if a board is
missing. Re-test native-only startup, absent/inactive DoubleTrack and late enablement; unmatched
relocated roots must report partial coverage rather than attach to nearby parallel rails.

Check the two-column list at narrow/wide windows and fonts 10-28: bold coloured station tracks,
speed/grade values, signals and junction destinations; complete wrapping; reservation notes on a
separate line. Scroll to the final event with more than 100 rows, resize, reverse and change filters.
Every matching observation must remain reachable, with hidden counts and mapped/coverage limits
explicit. The list has no page-size cap; the separate complete inspector remains paginated.

At mainline forks, compare the selected station destination and other branch destinations with
native track connections in both travel directions. Allow initial mapping to finish; unknown or
partial alternatives must remain labelled. Change native geometry and confirm stale destinations
are retired. Branch numbers alone must never imply left/right. Compare actual frame timing and
scrolling during moving refreshes; automated offsets/cache tests are not in-game visual proof.

## 0.5.1 passenger task fix and refactor - runtime acceptance pending

James requested the refactor test installation and reported a frozen route in 0.5.0. After installing
0.5.1, verify the loaded DLL/cache version and hash. Repeat the passenger-job drive: car destinations
must render, route distances and mapped coverage must advance, and the old OnUpdate ArgumentNullException
must not recur. A deliberately unavailable car-detail source must not stop route updates; any sampling
warning should be deduplicated and the car rows should recover after the source becomes available.
Compare all three windows,
compact list, opacity/padding/font sizes, metric assignments, inspector/paging and saved choices.
Drive through several optional refreshes, reverse, switch locomotive, change a route ahead and
reload a scene. Only valid same-route facts may remain during refresh; an actual changed path or
source must invalidate obsolete data. Test a loaded and late-enabled sign catalogue with parallel
rails and world shifts. Compare real frame timing; synthetic benchmark results are not game proof.

With a car list shown, check grouped pipe/reservoir minima, rear-coupled stock with a free front
coupler, train changes/coupling/uncoupling, individual/grouped modes and saved refresh cadence.
Rows/columns must remain stable within an IMGUI cycle. Confirm settings persist after restart.
The static settings field contract matches 0.4.2; serializer/input/runtime behavior still needs
these observations. Terminal/loop-edge revalidation retains its existing scheduled-refresh bound.

## 0.4.2 compact list and moving refresh - game acceptance pending

The old four-column "Readable route list" acceptance below is superseded by James's requested
compact distance + description layout. Confirm compact track codes, signal-name colours and aspects,
amber reservation/occupancy facts, retained approach markers, and legibility in the current narrow
window. Source/prefab evidence belongs only in the inspector. Every observation must remain retained;
filters/paging and all other window/metric/graph settings must behave as before.

Drive forward for a minute through several scheduled refreshes, then stand for a minute. Signals
must stay present while replacements are collected; distances must continue tracking position.
Check that capture/rebuild logs do not show false "vehicle is no longer on the captured route"
rebuilds after scheduled captures. A genuine switch/vehicle/direction/source change must still
invalidate obsolete facts immediately. Review any "Signal hold declined" predicate report and
"Optional signal diagnostic" text if alternation remains. The exact runtime partial diagnostic
and final visual/stability acceptance remain unverified. James runs the game.

## Native route acceptance — pending

1. On later test installation, select the candidate in UMM and restart. Preserve original HUD/settings. Normal driving keys and cursor behavior must remain native.
2. At 50,000 m, compare the complete catalogue against native tracks/junctions and physical speed/grade/other signs plus optional heads along a route exceeding old 100-track/64-signal limits. Parts/accessories retain separate source identities. Opposing observations remain marked. Include an item exactly at 50,000 m; exclude one just beyond.
3. Expand the five atlas tiles. Their partition counts must sum to the catalogue; tile boundaries appear once. Every ID remains accessible with First/Previous/Next/Last pages, without importance filtering.
4. Move during cold multi-frame capture. Distances must follow the live anchor. Native span-direction changes at valid joins must preserve captures. Actual reverse travel rebuilds. Shifted horizon tails remain shaded/pending until refreshed.
5. Start a looping route midway through a track. Collect its unseen prefix, then report Loop Closed at first covered directed span. No repeated traversal/freeze/fabricated 50 km completion. Passing the old closing point must recapture. Opposite-direction encounters remain distinct.
6. Exercise dead ends/missing geometry, switch changes during/after capture, locomotive/save changes, toggle/unload/reload. Clear old branch/facts; no duplicate panels/subscriptions/probes. Report reached distance and actual termination.
7. Compare profile to signed grades/elevation. Check relative elevation/exaggeration, origin shifts, parallel/inserted DoubleTrack rails, normal startup and late enablement. Unmatched/ambiguous signs must remain diagnostic rather than guessed.
8. Measure cold/warm game collector, recipe, optional pass and publication timing on dense long routes. Iteration budgets are cooperative; check expensive individual calls/GC and continued progress without refresh starvation.

## Layout and metrics — pending

Check strip/expanded atlas/inspector at normal/small resolutions and fonts 10–28: measured cells, wrap, counts, bounds, opacity, unlock/drag/relock and persisted position. Extreme caption clipping must not remove inspector access. Large metric selections remain reachable by scrolling. No normal driving mouse capture or new hotkeys.

Compare handles, gauge pipe/cylinder pressures and engine-specific ports to native gauges on DE2, DE6/DH4/DM3, steam and CCL vehicles. Missing means --. Check SI power demand and saved units/selection/order. Conversion tests do not prove all live port semantics.

## Optional mods — pending

Hitch comparison: keep DVLocoBogieVisuals off and DadsDrivingHUD disabled in UMM. Compare the same saved scene with DadsRouteHUD enabled versus its native UMM toggle disabled; hiding its panel is insufficient for callback attribution. No additional profiling mode is needed. The reported approximately 155 ms Update spikes versus 29 ms ordinary frames are user-supplied baseline evidence, not a measurement of this candidate. The recurring global manager search is removed in 0.2.0; remaining native calls still require runtime observation.

Run base game + HUD; DVSignals + HUD; DoubleTrack + HUD; DVSignals + AI Traffic + HUD; then all three. AI Traffic's dependencies remain its responsibility. Compare heads/aspects/colours/distances and free/occupied/reserved tracks with positive AI ownership. Include red signals with other causes; never infer reservation from colour.

Use >64 signals and a pass spanning multiple frames. Periodic route refresh must wait for active optional reading; hard changes still cancel. Absent/broken contracts clear old facts. Unassociated placements/watchdog failures report partial coverage. Distant aspects have unknown update age and may be stale; no forced updates/reservations.

Confirm signals/switches/NPC trains remain unaffected and absent manager singletons are not created. Multiplayer host/client replication and locomotive-ID attribution remain a separate unimplemented stretch goal.


## Combined window checks — 19 October 2026

The route suite now includes window recovery across changed resolutions, corrupt saved coordinates, minimum/maximum resizing, anchored edge resizing and actual-screen top-right defaults (128 checks in total). Both projects compile against installed references without warnings. Actual GUI input/appearance still requires a game test: switch both metric modes and all three route presentations, dock/pop out, toggle graph sections and event types, drag/resize both windows, change each opacity, save/restart, reset to top right, and test smaller/larger resolutions. Confirm no Mod Toolbar buttons/windows/dependency, no driving input/cursor change, all selected metrics reachable via scrolling, and full catalogue retention when display filters hide markers. Confirm switching modes/windows does not start duplicate collectors. Keep the fixed standalone fallback disabled while using the combined mod.


## Periodic signal publication - pending game confirmation

The supplied recording shows 79 retained items, then 52 with signals missing for approximately 1.65-1.75 seconds, then 79 again by 1.8 seconds. The 128-check suite includes holding the previous valid same-route capture while its signal replacement is collected, atomic replacement and invalidation. In game, observe several periodic refreshes while stopped and moving: markers/counts must not drop to the native-only view during replacement; refreshing status must be explicit. Change route/locomotive or disable the signal source and confirm old signal facts clear. Automated core tests do not execute the Unity service or prove its runtime behavior.


## 0.2.1 continuous route and header actions - game acceptance pending

Confirm the first upgrade displays one continuous profile/marker row/axis across the selected range (20 km remains 20 km; 50 km remains 50 km). The optional close-up and sectioned atlas start off once; enabling either persists across restarts. Changing presentation must not alter retained IDs/counts, horizon, loop termination or collection source.

With the native free cursor, click Detach route, drag and resize the detached graph, scroll its content and click Attach. Repeat with geometry locked, with graph previously hidden, and with event-list-only selected. Header clicks must not start dragging. Buttons remain outside the scrolled body and actions take effect on the next Layout. Check small/large resolutions and fonts, overlap of both windows, bright signal marker tokens, normal driving keys, locked cursor, and persistence after save/restart. The second window uses the same collector. Confirm all previous metric/range/window choices survive migration.


## Three sections and metric columns (0.3.0) - game acceptance pending

The pure suite has 242 checks, including explicit/Auto columns, ordering, empty columns, fold/restore without mutating saved assignments, exact-once retention and shallow tape geometry. In UMM choose Separate all three sections. Verify independent drag/resize, Attach from both detached windows, both main-header actions, overlap/input priority and lock behavior. Set column count 1, 2 and 8, assign and reorder metrics in each, reduce/restore the count, search/filter, and confirm no selection/unit/precision loss. Switch detached metrics between columns and tape: the details window size must stay fixed. Use Top tape / Bottom tape and manually stretch a tape, check scrolling when too short, save/restart, and inspect all three opacities/visibility controls. Route, optional source handling and loop/flicker behavior must remain unchanged with one shared collector.


## Graph fit (0.3.1) - game acceptance pending

Test selected ranges 100 m, 5, 10, 20 and 50 km. Completed ranges must span the full axis. With a shorter available capture (e.g. 4.9/20 km), fit mode fills the width but labels 4.9 km while retaining the 20 km request in status. Toggle Selected-distance scale: unavailable tail becomes striped without changing collection. Confirm profile/markers/axis/atlas agreement, zero-data waiting, loop/dead-end termination, moving/refreshing captures, units, saved settings and no event loss. Pure tests cover these scale boundaries; they do not execute IMGUI or validate live route coverage.

## Named route termination — pending

Select a look-ahead longer than the track actually ahead and open the UMM inspector. One diagnostic
must name the directed native track the capture ended on, the reached and selected distances, and
the reason; at a junction it must also name the junction and the selected branch. Throw that switch
to a through route and confirm the next capture reaches further and the diagnostic disappears once
the horizon is reached. Confirm the status line's termination label is unchanged, that nothing is
logged unless logging is enabled, and that no extra native call is made while walking.

## Readable route list - pending

Drive through a station and confirm each row reads as distance, one plain word, the description, then
the dim code. Check a loading, storage, inbound, outbound, parking and passenger track, and confirm
each station's resolved name matches the game's own station name. Confirm a plain main-line track
reads as a main line, that a track outside any yard falls back to its object name, and that no
station name appears where the game supplies none. Check a switch reports the correct selected branch
of the correct count, that speed rows show the limit alone, and that grade rows state falling or
climbing with the right sign. Narrow the window until the code column is dropped and confirm the
description stays readable. Confirm the retained catalogue in the UMM inspector still lists every
observation with its raw native type and sign text.

## Switch side on approach - pending

Approach a facing switch set to the diverging road and confirm the marker points to the side the
train actually takes, then throw it and confirm the marker follows. Confirm a switch whose selected
branch continues straight shows "|||". Approach the same switch from a branch and confirm no marker
appears and the row reports trailing, with "set for your route" when the switch is set to the track
you are on and "set against you" when it is not. Check both directions of travel over the same
switch, and a switch immediately at the end of the look-ahead, which must show no marker. Verify the
marker column disappears entirely when no row has one, and that distances stay aligned.

## Capture hold while refreshing - pending

Stand on a dead-end yard track and watch the route list for a minute: the displayed and retained
counts must not drop to zero and back. Shunt back and forth across a standstill and confirm the list
only rebuilds on a real reversal, not while creeping. Drive the main line through several origin
shifts and confirm the list stays populated throughout. Confirm the status says the previous capture
is retained while refreshing only while a replacement is collected, and that the new capture replaces
it in one step. Change locomotive, change the look-ahead, and walk away from the captured route, and
confirm each of those does clear the list rather than showing a stale one. Read the capture count and
last rebuild reason in the UMM inspector and report them.

## Direction from the reverser - pending

Stand still and move the reverser from full forward through mid-gear to full back, confirming the
route list switches ends with the lever and does not change while the lever is in mid-gear. Notch a
steam reverser up to a short running cutoff and confirm the direction holds. Stop from a forward
move, set back, and confirm the road behind appears while the train is still rolling forwards. In a
vehicle with no reverser, confirm clear motion still decides. Confirm the list rebuilds once on a
real direction change and not repeatedly while shunting.

## One cab supplies direction and position - pending

Double-head two locomotives, drive from one and confirm the trailing locomotive's reverser has no
effect on the route, in both orientations. Couple a wagon facing the other way, ride in it, and
confirm the route still runs from the locomotive's end rather than reversing. Walk from the cab
through the train and back and confirm the list does not empty or rebuild on the way. Leave the cab
entirely and confirm the route continues from the locomotive last driven.

## Optional signals held across a refresh - pending

With DVSignals active, run steadily on a signalled stretch and watch the displayed event count for a
minute: it must not drop and recover on a cycle. Confirm signal rows stay put across the refresh that
happens about every two seconds. Throw a signal and confirm its aspect still updates. Disable
DVSignals and confirm the list is stable without it and reports signals unavailable. Enable logging,
drive for a minute, and confirm Player.log shows no repeated event-count swings.

## Control layout and button scale - pending

Detach the route and metrics windows and confirm neither header offers an Attach action, that both
still drag and resize by header and grip, and that the main window's own actions attach them. Set
the font to 10, 15 and 28 and confirm the header buttons scale with it, that their labels are not
clipped, and that the two-action row stays centred without crowding the title. Narrow the main window
and confirm the buttons stay legible and inside the frame. Confirm the page buttons under the route
list match.

## Grouped Auto columns - pending

With every metric on Auto and six columns, confirm the columns read as: train, controls, brakes,
output, engine, supplies. Confirm brake handles and brake pressures appear together. Drop to three
columns and confirm neighbouring groups merge in order with nothing lost, then to one and confirm
the full reading order. Raise to eight and confirm the spare columns stay empty rather than padded.
Set a metric explicitly to a column and confirm it moves there and stays when the count changes.
Check a diesel and a steam locomotive, and a vehicle with native ports enabled.

## Window padding - pending

Set window padding to 0, 4, 8 and 16 and confirm each window's frame closes in on its content by the
same amount at the top, sides and bottom, with no text clipped and the title still readable. At 0
confirm the resize grip and the scroll bar are still usable and do not sit on top of the content.
Confirm the graph fills the extra width rather than leaving a gap, that the metrics tape and the
route list columns tighten with it, and that the detached windows can still be dragged by their
headers. Check at font 10 and 28.

## 0.5.9 gameplay acceptance

None of these is covered by the offline suites; they need a drive.

1. Approach a facing switch with its speed board in range. The list and map show one limit, for
   the branch the switch is set to. Throw the switch: within a few seconds the other limit replaces
   it. Tick the new display option and both appear; the inspector always has both.
2. Read the list at your normal font and window size: switch rows show `Switch → X · or ← Y`,
   speed rows `Limit N km/h`, grades `Grade ±N %`, and no row needs a second line unless it is a
   track or signal with an occupancy or reservation state.
3. Reserve a signal with the comms radio. Its row and the reserved tracks say `Reserved by you`.
   With AI Traffic running, an AI train's block still says `AI reserved`.
4. Turn on the car list in the narrow details window. No column is cut off at the right edge;
   extra columns continue in a band below with the car numbers repeated.
5. Check the new **Train mass** metric against the train line (`… t total`) and against a known
   consist. Vehicle mass is unchanged.
6. In UMM, use the Route range buttons. The footer's `Mapped X / Y` shows the new look-ahead and the
   list refills. A route that ends early still reports why.

## 0.6.5 gameplay acceptance

Needs a drive.

1. Switch rows read `<- Switch to MF` with a dim italic `other way ^ HB` line; throw the points and the
   set road changes. A trailing switch set against you shows `· set against you` in coral.
2. Speed limits are sky blue with green/yellow/red numbers against your speed; grades read `Up +N %`/`Down -N %`
   (check that Up really is a climb); unnamed track is slate; station tracks white.
3. Signals read `name · Clear`/`Expect stop` with no codes or clone suffixes. Report any name that
   still looks odd. Off signals and bare poles are gone from list and map.
4. Opposite-direction rows (option on) are dim with `· other direction`.

## 0.6.1 gameplay acceptance

Needs a drive.

1. No `[Y]_…` or `Diverging track` rows appear in the list or on the map.
2. A yard switch reads like `Switch ← GF-D-1L (set) / ↑ GF-D-2S`, matching the track signs.
   Throw later points: the road names follow with the next capture.
3. Main-line switches between stations still show station codes.

## 0.6.0 gameplay acceptance

None of these is covered by the offline suites; they need a drive.

1. Approach a facing switch: the row reads `Switch → XX (set) / ↑ YY` with station codes. Throw
   it and the `(set)` mark moves to the other direction with the next capture.
2. Trailing switches set for you are gone from the list and map. Tick **Trailing switches already
   set for you** and they return. Set one against you: it shows even with the option off.
3. Speed rows show only `N km/h`, grades `+N %`/`-N %`/`level`, and signal rows begin with the
   signal's name.
4. Drive through a yard: its tracks read `GF · C3LP` in white, and the map line is white along
   those tracks and its usual green elsewhere, including the track you are on as you move.
