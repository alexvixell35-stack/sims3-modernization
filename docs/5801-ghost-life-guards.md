# 5801. Ghost life-cycle guards: the GhostSpawn result in resurrect callers, a ghost toddler's age-up without its urn, and the Resurrect event (`ghostspawnresurrect`, `ghostageupgrave`, `resurrectevent`)

2026-12-22. Built from code, not yet run in game. Three switches, each **default ON**: EA bug fixes that keep EA's own
outcome. They apply to every Sim (no teleport, fake or save-path change). The tunings are `kGhostSpawnResurrect`,
`kGhostAgeUpGrave` and `kResurrectEvent`. There is also a test aid, `ghostspawncaptest` (`kGhostSpawnCapTest`, default
off, repro only).

- Counters: 48420-48429 (`fixes-48420`).
- Code: `mods/ts3fixes/src/GhostLife.cs`. The rules are in `GhostLifeCore.cs`, checked offline by `tools/selftest/ghostlife`.
- Harness: `GhostLifeChecks.cs`, and the agent step `ghostlife_force` (`ForceGhostLifeHandlers.cs`).
- Repro `ghostlife-force`, queue `force-ghostlife-1222`.

No hook blocks or redirects a player order, and no EA tuning value changes. `kGhostMaxGhostsInWorld` is read and never written.

## 1. ghostspawnresurrect [verified, decompiled]

`Urnstone.GhostSpawn` returns false without making a ghost in two cases:

- `GhostsInWorld(true) >= kGhostMaxGhostsInWorld` (15 NPC ghosts over `Sim.VisibleActors`), unless the spawn is for a burial
  ground or an angry ghost.
- `PlaceAtGoodLocation` fails.

Three resurrect callers never test that result and use the ghost at once:

- `OccultGenie.MakeWish.RessurectSim` (the genie wish "bring back the dead"): `urnstone.MyGhost.InteractionQueue`.
- `GrimReaperSituation.DeathResurrectSim.Run` (the reaper's pet-save success): `createdSim.InteractionQueue`.
- `GrimReaperSituation.PostChessMatch.Init` (the chess match is lost and the dead Sim returns): `createdSim.InteractionQueue`.

Each throws a NullReferenceException. That is a script error, the resurrection the player won is lost, and in the two reaper
paths EA's follow-up is skipped: the reaper's `ResurrectFail` / exit, or the chess notification and `ClearChessData`.

Fix (hooks on `Urnstone.GhostsInWorld`, the 5-argument `Urnstone.GhostSpawn` and the three callers):

- While one of the three callers runs (tracked per script task), EA's NPC-ghost count reads as one below EA's cap. The ghost
  is resurrected at once and never joins the NPC ghost population that the cap limits, so EA's resurrect outcome stays.
- If the spawn still fails (no spot), the caller ends cleanly through EA's own failure path:
  - The genie wish returns false before `PreMakeWishProcessing`, so the wish is not used up.
  - `DeathResurrectSim` returns false, which is EA's `ResurrectFail` path.
  - `PostChessMatch` shows EA's notification and runs `ClearChessData`, the rest of EA's body.
- A NullReferenceException that does not follow a failed spawn in the same task is thrown on to EA unchanged.

Rejected alternative: spawning with `creatingForBurialGround` or `isAngry` to skip the cap. That has side effects (Shoo, no
meta autonomy, an angry ghost).

## 2. ghostageupgrave [verified]

For a ghost that just became a child, `AgeUp.Run` calls `Urnstone.FindGhostsGrave(Actor).GhostSetup(...)` with no null test,
right after `AnimateSim("Exit")`. A playable ghost toddler whose urn was sold or destroyed throws there, so EA's
`StandardExit` is skipped.

Fix: for a ghost toddler without an urn only, a NullReferenceException that comes after the Sim is a child is caught, and EA's
`StandardExit(false, false)` runs. The age-up itself is already done. Any other throw goes on to EA.

## 3. resurrectevent [verified]

`Urnstone.ResurrectSim.Run` sends `EventTypeId.kResurrectedSim` whenever `ShouldSendRessurectEvent` is set, whether or not
`GhostToSim` ran. Its callback does `FindGhostsGrave(Target)?.GhostToSim`, so it does nothing when the urn is gone, for
example when a playable ghost without its urn eats Ambrosia: the Eat test allows a null urn. Resurrect wishes and
opportunities then complete while the Sim is still a ghost.

Fix: EA's send is held back during the body. Afterwards the event is sent only if the Sim is no longer a ghost. The flag is
restored.

## 4. Counters

- [48420] cap lifted for a resurrection, [48421] would (off), [48422] spawn failed and the caller ended cleanly, [48423]
  errors.
- [48424] age-up guarded, [48425] would, [48426] errors.
- [48427] Resurrect event held back, [48428] would, [48429] errors.

The patches dump names them `<switch>_fixed / _would / _errors`. `GhostLifeCheck result` writes one line to ts3native.log.

## 5. Siblings (sweep: "GhostSpawn result unchecked", "FindGhostsGrave(...).X without a null test")

- Other `GhostSpawn(` callers are not siblings, because they test the result or never dereference the ghost:
  - `BabyDragon`, `GhostHunter` and `FireworksBigBooms` test the result.
  - `BuffHaunted` keeps the result.
  - `HauntedGnome`, `Mausoleum` and the `SpellBook` summon ignore it but never use the ghost. At the cap the summon does
    nothing, which is EA's cap working as meant.
  - `BurialGround` skips the cap.
- `FindGhostsGrave(...)` used on the next line with no null test: AgeUp is the only site (grep of the decompiled tree).
- Overlap: `ghostreturnalarm` (docs/2095, #1187) and `bindghost*` (docs/5800) touch other Urnstone methods. All of them work
  in either merge order.

## 6. Forced repro (`ghostlife-force`)

First load (2026-12-22): the reaper off arm showed `spawned=false`; the run then stopped at `ageup` with `queued=false`. The step was
wrong, not the fix: `AgeUp.Test()` answers `Age < NewAge`, and only `AgeUp.Execute` sets `NewAge`. No arm has a verdict yet.


- Setup: `kill_sim` x2 leaves fresh urns.
- Each arm (off, then on):
  - `ghostlife_force reaper`: EA's `DeathResurrectSim` is pushed on an NPC at a fresh urn. The test aid makes EA's count read
    full inside that task only.
  - `ghostlife_force ageup`: a toddler from EA's `MakeRandomSim` becomes a playable ghost (EA's `SimToPlayableGhost`), its
    urn is destroyed, and EA's `AgeUp.Execute` queues the age-up. The step waits until the Sim is a child (at most 240 s).
  - `ghostlife_force resurrect`: an NPC playable ghost without an urn gets EA's `ResurrectSim`.
- Off arm: `spawned=false` plus a reported throw, the AgeUp throw, and the event sent for a ghost (would 48421 / 48425 /
  48428).
- On arm: `spawned=true ghost=false`, the AgeUp guarded, and the event held (48420 / 48424 / 48427). Errors 0.

Load of 2026-12-22: no verdict. The step looked for the new ghost's urn with `FindGhostsGrave` in the tick that made it. The game does not list a
new object until the next tick, so the urn stayed, and EA resurrected the Sim (and aged the toddler up without a throw). The step now takes the urn from
the ghost's inventory, and the repro polls for the end of the interactions in place of fixed waits.
