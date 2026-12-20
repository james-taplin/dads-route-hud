# Handover

The current state of development. Earlier, detailed notes are kept in Git history: `git show ed687fb:docs/HANDOVER.md`.

## Current release: 0.6.7

- Published as Yet Another HUD 0.6.7 on GitHub.
- The mod ID, DLL, folder and settings keep the `DadsRouteHUD` name so existing installs carry over.
- Automated checks pass: ten suites, 71/71 metadata contracts, package audit and installer fixtures.

## Waiting for in-game confirmation

- **0.6.6** — signal names and stop wording from the DVSignals default pack. `Reserved by you` wording is the least certain. Other signal packs get only generic clean-up.
- **0.6.5** — colour-coded route list. Inactive signals, sign poles and unsigned yard pieces are hidden from the list and map (the inspector still has them).
- **0.6.4 / 0.6.3** — lower memory use. Offline fixtures show large reductions; a matched in-game capture at 10 km is still to do.

## Open questions

- Whether grade signs are always relative to travel direction.
- Real-world DVSignals names and aspects beyond those seen so far.
- Multiplayer reservation ownership is not tracked.
