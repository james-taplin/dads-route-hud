# Licensing

Yet Another HUD, including its fork additions, is released under the MIT licence in [LICENSE](../LICENSE).

## Sources

| Source | Revision | Licence |
| --- | --- | --- |
| Original HUD, mspielberg/dv-hud | `9acf926a2d7c8512ddb85cbf637b3e4a9bfa6f6f` | MIT, (c) 2020 Miles Spielberg |
| Compatibility base, koteq/dv-hud | `b09fe942ab5118e6aa348a153f686a537a483d0d` | Same MIT text |
| QuantitiesNet (submodule) | `2b6522cb70df8108af0d96dec6ebdc6c35a673aa` | MIT, (c) 2021 mspielberg. See [QuantitiesNet.LICENSE](../QuantitiesNet.LICENSE) |

The licence files were compared against the local Git blobs at these revisions (line endings aside). Koteq's commit that contained game DLLs is not part of this repository's history; its source contributions are credited.

## What the package contains

The ZIP holds the mod DLL, QuantitiesNet, `info.json`, the licences, `THIRD_PARTY_NOTICES.txt`, `CREDITS.txt` and a plain-text user guide (`package/README.txt`). Developer docs stay in the source repository. It contains no game, Unity, UMM, Harmony or optional-mod files.

When you redistribute, keep `LICENSE`, `QuantitiesNet.LICENSE` and `THIRD_PARTY_NOTICES.txt`. Credits alone do not meet MIT's notice condition.

## Notes

No Rinzler code is used. An earlier limited comparison of declarations and settings is disclosed, so this is not described as a clean-room implementation. Credits do not imply endorsement by anyone named.
