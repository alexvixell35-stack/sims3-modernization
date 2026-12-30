# Save queue after the resave fix: handoff (2026-12-14)

Branch `test/saveload-resave-queue-1214` from ccd9fe5d0, harness files only. No game run.

## Done
- Queues `saveload-resave-1214-ea.json` and `-steam.json`: guid, workday-resave-on, smoke, twogames, npchome (new), workday-resave-off. `defer-match NO` is required once and allowed once in `sv-mbx-guid`, forbidden elsewhere. All jobs forbid `saves are refused` (stricter than "no save written after it"), `scripts are missing`, `saveload ids-differ`, `saved-ids lost=[1-9]`.
- `save-lot-records.ts` reads a script part without a name when both numbers are -1. `save_lot` "pairs" fails on any object with a script name and index -1. On 14 kept saves only save 2 of the guid job fails. 6 mutants killed. The workday repros now read each save from disk too.
- New repro `save-mbx-npchome-sv`, a copy of `clouded-saveload-npc-sv-equal`: NPC homes held over save, load, save, load; household data, native count, class census and worth against session 1, scripts from the saves. It turns the far arm on for the session, because only that lists NPC homes.

## Next
1. PLACEHOLDER pins `resave-1214-ea169` and `resave-1214`: register the sets in builds.json, repin `^ts3native 0.36.366-savemark1214b ` if the version changes, then dry-run. Now the dry run refuses only because of the 24 missing files. An EA copy pinned to the savedefer/savemark builds passes preflight; the Steam twin has not passed one.
2. `ids-differ` and `saved-ids lost` match no format in the old builds; check that they match in the new one.
3. `bound` with 3+ digits in npchome can also come from a community lot; the proof for homes is `npc-homes=[1-9]` and the digest lines.
4. The dry run made a `game-copy` junction in this worktree: remove the link before the worktree.

## What `CbWorldLoaded` resets (read in the source at ccd9fe5d0, not run)
| State | Protection lost | Why |
|---|---|---|
| `sCbHhBorn` | no lasting loss | `CloudedBorn.cs:1307` sets it again at the next page-in try. Until then the guard (`CloudedSaveGuard.cs:376`, `:460`) does not know the reason; whether a save can come first was not checked |
| `sCbMust` | no | rebuilt from live facts (`CloudedBorn.cs:2478`, `:2528`) |
| `sCbFails`, `sCbSettle` | no | retry counters |
| `sCbBackoff` | yes, small | `SgBackoff` (`CloudedSaveGuard.cs:270`) marks a lot given up on with `long.MaxValue`; the clear lets the background fill try it again. `SgHold` (`CloudedBorn.cs:1670`) still stops lots without scripts, and partial lots when native reserve call 15 does not answer 1 |
| `sCbHold`, `sCbFreezeChecks` | no | harness switches |
| `sCbChecks`, `sCbKept`, `sCbArch` | no | kept on purpose (`CloudedBorn.cs:488`), cleared at world quit |
| `SgShortReset` lists | was yes, fixed | d3a8ca1f9 moved the reset to `CbWorldQuit` |
| `SaveGate`, `ThReset`, `UdReset`, `SpiReset`, `RcWorldLoaded`, `sCbHeldBorn` | not checked | |

Proposed fix for `sCbBackoff`, `mods/ts3fixes/src/CloudedBorn.cs` line 484: after `sCbBackoff.Clear();` insert `foreach (ulong id in sSgPartial.Keys) SgBackoff(id);`. It relies on d3a8ca1f9 keeping `sSgPartial` over the load.

Assisted with AI
