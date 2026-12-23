# Handover

The current state of development. Earlier, detailed notes are kept in Git history: `git show ed687fb:docs/HANDOVER.md`.

## Local candidate: 0.6.8 (cheaper drawing)

0.6.3 and 0.6.4 cut collection cost and some garbage. They did not touch the main cost, which was redrawing every graph line on every frame.

What changed:

- The grade line and board leaders are drawn into small textures (`Route/LineRaster.cs`, `Overlay/LineMask.cs`). They are remade when the route sample, layout or window position changes, about four times a second, not every frame.
- Graph text is escaped and measured once per sample. Board lists are reused.
- Windows use fixed rects (`Overlay/HudFlow.cs`) in place of GUILayout.
- Quantity metrics keep their text while the shown digits stay the same.
- With "Enable logging" on, the timing report has DrawLayout, DrawMain, DrawGraph, DrawMetrics and GraphLines.

Measured outside the game: the real overlay code in a Unity 6 player with fake route data and James's saved layout. Compare the columns with each other, not with the game (Unity 2019.4).

| Per frame | 0.6.7 | 0.6.8 |
| --- | --- | --- |
| Drawing, 5 km route, median of 4 | 2.6 ms | 1.4 ms |
| Drawing, 25 km route, single run | 5.5 ms | 1.9 ms |
| Garbage from our own code, 5 km | 15.6 KiB | 3.8 KiB |

Screenshots match 0.6.7 except for the lines. Unity 6 snapped the old line pieces to whole pixels, which left small gaps; the new line has none. Header drag, resize and an attach button behave the same.

Still to do in the game: the same save, route and windows under DV Memory Optimiser (target: under 0.8 ms and 5 KiB per frame), the look of the graph, and wheel and scroll-bar input.

## Current release: 0.6.7

- Published as Yet Another HUD 0.6.7 on GitHub.
- The mod ID, DLL, folder and settings keep the `DadsRouteHUD` name so existing installs carry over.
- Automated checks pass: ten suites, 71/71 metadata contracts, package audit and installer fixtures.

## Waiting for in-game confirmation

- **0.6.6**: signal names and stop wording from the DVSignals default pack. `Reserved by you` wording is the least certain. Other signal packs get only generic clean-up.
- **0.6.5**: colour-coded route list. Inactive signals, sign poles and unsigned yard pieces are hidden from the list and map (the inspector still has them).
- **0.6.4 / 0.6.3**: lower memory use. Offline fixtures show large reductions; a matched in-game capture at 10 km is still to do.

## Open questions

- Whether grade signs are always relative to travel direction.
- Real-world DVSignals names and aspects beyond those seen so far.
- Multiplayer reservation ownership is not tracked.
