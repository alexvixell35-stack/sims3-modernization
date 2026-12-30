# 1057 Lost-Sim list: rebuild a Sim that a save was written without (`lostsimkeep`)

Status 2026-12-24 (`bugfix/bodiless-sim-keep-1224`): built, selftested, queue dry-run only. **NOT RUN in game.** Work history:
`docs/handoff/bodiless-sim-keep-1224.md`.

## Problem and design
A travel, move or hold save is written even when a Sim has no body after the save rounds, because EA ignores a refusal there.
The ids of those Sims are kept in native memory (survives travel and town move) and written beside each game save as
`ts3native\lost\<key>-<mark>.txt` (mark = hash of the written world file, newest 8 per key). Nothing goes into the save. On every
world load, after `UdReinstate`, exactly the listed Sims that have no body are instantiated at their home lot. Switch
`lostsimkeep`, ON. Code: `LostSim.cs`, `LostSimCore.cs`, `native/ts3native/lostsim.cpp`, `played: lost*` lines on op 6.

## Untested
- Nothing ran in game. `LostSim.cs` (the game glue) has no selftest; `LostSimCore.cs` and the native list and file do.
- Town move, the damaged-list notice, clouding native off and retail 1.67 are in no queue.

## Static review (diff against the session 2 design, code read, not run)
1. Closed (session 8). A listed Sim whose home lot is clouded (`CbIndex`) or that de-sim holds (`sDs`, `sFt4`, `sFt4Desc`,
   `sDvHold`) stays on the list and is not made.
2. Closed (session 8). A game save is refused when the list cannot be written (probe or add fails, or no clouding native, so no
   save mark) and a household or unknown-scope Sim would be lost, listed earlier ones included. It beats repairlostsim's "warned
   once, then go on". Without such a Sim the save goes on. Travel, move and hold saves cannot be refused: notice only. A
   `lostsave` that fails after the game save worked can only be told (the file is named by the written save's hash).
3. Household, selected and unknown scope: noting changes no save data and moves no Sim. The rebuild does include household Sims,
   on purpose: it gives a listed Sim with no body one at home. A Sim that cannot be read is kept on the list, not built.
4. No duplicate from the pass itself: by description id, `CreatedSim` checked right before the make, one pass per load.
5. No save-format change, no sim-state work outside live mode (`LostSimCore.Ready`), list capped at 1024 ids.

## Pre-mortem
- Rebuild doubles a Sim held by something `LsHeld` does not ask. The census job's `dupes` check is the only net.
- A household Sim that stays bodiless while the list is unwritable (read-only folder, clouding native off) blocks game saves.
- The queue's test NPC is rebuilt by `UdReinstate` first: the pass logs "no longer needed" and `UdRsInstantiate` from the pass is
  never exercised. The queue passes all the same.
- The travel save does not pick the test NPC: nothing is noted. `logRequire` "noted [1-9]" fails the job.
- Quit after a travel save and before a game save: the list was only in memory. That travel is not a save either [inferred].
- Save copied or renamed to another slot, or more than 8 newer saves of one key: the list is not found.
- `DsBeforeSave` throws: only claims are noted, a bodiless household member without a claim is not.
- A traveller lost on the way out is rebuilt only back home.

## Test queue (not armed)
`tools/harness/queues/lostsim-census-smoke-1224.json`: `lostsim-census` (two saves, reload, census), `lostsim-travel` (the same
fault at a travel save, out and back), `lostsim-savematrix` (release mode on the lane builds).

## Decision 2026-12-24 (Rodney, option B): clouding native not loaded
Without the native the list can never be written, so a household or unknown-scope Sim without a body blocked every game save.
For this case only: the save is refused once with a warning naming the Sims, the next save is written. "Once" starts again on a
load from file, for a Sim not named before, and for a Sim that had a body again. **No safety copy is possible**: every copy helper
is a native call, so the warning says so and tells the player to copy the Saves folder. With the native loaded and the list write
failing, the refusal is unchanged. Warning: `LostSimCore.WarnText`. Test ops: `RepairLostSimTest` `arm-nonative`, `arm-nolist`
(repros `lostsim-nonative-bp`, `lostsim-nolist-bp`). Gap 1 (clouded lot or de-sim hold keeps the entry) has no in-game step:
the harness cannot force which Sim's home is clouded; selftest only.
NPC-only loss (Rodney 2026-12-22): `LostSimCore.NpcGoesOn` writes a game save whose only losses are NPCs when the clouding
native is not live, with a log line (`clearnpc: no native, cannot clear, saved ...`). Household, past-household and
unknown-scope Sims keep the refusal. **With the ASI absent it cannot fire**: the played-household store is never ready, so
every Sim counts as household and each newly lost Sim, NPC included, refuses one save (main session 2026-12-24: kept, no
behaviour change; the next save is written). "A new lost NPC does not warn again" is true only with a ready store.
Selftest only, no in-game step.
