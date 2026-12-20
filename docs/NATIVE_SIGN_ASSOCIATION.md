# Native sign association

The game places signs from a recipe that names the exact track, position and direction. The finished sign keeps its text but forgets which track it belongs to. The HUD recovers that link so it can put every sign on the right rails.

## How it works

- **At load**: a read-only Harmony postfix on `SignPlacer.PlaceSign` records each sign's track, anchor point, direction and parts. Every part and accessory becomes its own route observation.
- **DoubleTrack**: DoubleTrack 2.1.1 uses its own `CustomSignPlacer`. The HUD observes that placer the same way, by reflection, only when DoubleTrack is active.
- **Late enable**: if the HUD starts after signs exist, it asks the placer for its recipes and accepts one only when exactly one real sign matches its position (0.25 m), rotation (1 degree) and parts. Anything ambiguous is reported as partial coverage, never guessed.
- **Discovery**: finding existing signs walks the loaded scenes in small steps (256 steps or 0.5 ms per frame), so it never blocks a frame.

Anchors are stored separately from the visible pole, so moved poles keep their track. Positions use the origin-relative frame, so world shifts do not move signs onto parallel rails.

## Reading sign text

- Speed boards are in tens of km/h. Unknown text stays an unknown sign.
- Grade boards already carry a signed percentage.
- On a switch board, each limit is followed by an arrow: left names branch 0, right names branch 1. The limit for the branch the switch is not set to is hidden unless you ask for it.

## Checks

The metadata contract audit confirms the native and DoubleTrack members this code reads. Sign matching, late enable and timing still need in-game confirmation.
