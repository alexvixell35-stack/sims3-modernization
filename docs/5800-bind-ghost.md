# 5800. Philosopher's Stone Bind Ghost: the return alarm, `CanBecomePlayable` and the pet cap (`bindghostalarm`, `bindghostplayable`, `bindghostcap`)

2026-12-22. Built from code, not yet run in game. Three switches (tunings `kBindGhostAlarm`, `kBindGhostPlayable`,
`kBindGhostCap`), each **default ON**: EA bug fixes that restore EA's own rules. They apply to every Sim (no teleport, fake or
save-path change). Counters 48400-48409 (`fixes-48400`). Code: `mods/ts3fixes/src/BindGhost.cs`, rules `BindGhostCore.cs`
(offline self-check `tools/selftest/bindghost`), harness check `BindGhostChecks.cs`, agent step `bindghost_force`
(`ForceBindGhostHandlers.cs`), repro `bindghost-force`, queue `force-bindghost-1222`.

Hooks: `Urnstone.GhostToPlayableGhost` (when `bindghostalarm` or `bindghostcap` is on at load) and
`PhilosopherStone.BindGhost.PopPicker` (when `bindghostplayable` or `bindghostcap` is on at load). Both have stubs. Neither one
blocks or redirects a player order: the picker only loses rows that EA's own rules refuse elsewhere.

## 1. bindghostalarm [verified, decompiled]

- `BindGhost.Run` lists every urn with a dead Sim that is not in an inventory. It does not skip an urn whose NPC ghost is out
  (`MyGhost != null`). EA refuses that state everywhere else: pickup, stealing and `PlaceGrave`.
- `GhostToPlayableGhost` reuses that ghost (`DeadSimsDescription.CreatedSim`) and never touches `mGhostAlarm`.
- `mGhostAlarm` still holds the "Return To Grave" alarm. `GhostSpawn` set it through `CreateAlarmReturnToGrave`, as
  `MyGhost.AddAlarm(...)` on the global manager.
- Up to `kGhostSpawnDuration` hours later the alarm pushes a MaxDeath, non-cancellable `ReturnToGrave`. Its Test passes for a
  playable ghost. Run and Cleanup then remove the ghost from the world and `Destroy` it, and the urn (in the ghost's inventory)
  is dropped on the lot. The player loses the ghost they just bound.
- Fix: after EA's body returns true, a held handle that the global manager knows (EA's `GetTimeLeft` idiom from
  `Urnstone.OnLoad`) is removed through the ghost's own `RemoveAlarm`, and the field is cleared. The removal comes after the
  body, so a bind that EA refuses keeps the NPC ghost's alarm. An urn's own lot alarm (spawner) is never touched.
- Compatibility: `ghostreturnalarm` (docs/2095, PR #1187) uses the same idiom on `GhostToSim`. The two switches hook
  different methods and work in either merge order.

## 2. bindghostplayable [verified]

- `AgingManager.AgeTransitionWithoutCake` sets `Urnstone.CanBecomePlayable = false` when a playable elder ghost ages out and
  goes back to its grave.
- `ScienceLab` and `Opportunity` honour the flag. The Philosopher's Stone does not, so the same ghost can be bound again and
  aged out again by the next aging pass, every day.
- Fix: such urns are left out of the Bind Ghost picker list before EA's `PopPicker` shows it.

## 3. bindghostcap [verified]

- `GhostToPlayableGhost` tests `newHousehold.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)` for every species. The Bind
  Ghost picker lists pet urns too.
- A household with 6 pets (EA's pet cap) and fewer than 8 humans binds a 7th pet ghost.
- `ScienceLab` tests `CanAddSpeciesToHousehold(DeadSimsDescription.Species)` before it calls `GhostToPlayableGhost`.
- Fix: EA's own species test. A pet urn the household cannot take is left out of the picker (so `BindGhost.Run` never reaches
  its `mGhostToBind = MyGhost` / `SetOpacity` with a refused bind), and `GhostToPlayableGhost` returns false before EA's body
  for it.
- No cap value is ours: EA's 6 pets, 8 humans, 10 total.
- One-sided on purpose: a pet that the species test admits still goes through EA's human test. Admitting a pet that EA's human
  test refuses would need EA's body rewritten. That case can only come from the Science Lab with 8 humans, where EA already
  handles the false.
- Overlap: `hhcapadd` (#1530) swaps the Bind Ghost Test getter (the household count), not this species test.

## 4. Counters

- [48400] alarms removed, [48401] would (off), [48402] errors.
- [48403] unplayable urns left out, [48404] would, [48405] errors.
- [48406] urns over the species cap left out of the picker, [48407] binds refused, [48408] would, [48409] errors.

The patches dump names them `bindghost*_fixed / _would / _errors`. `BindGhostCheck result` writes one line to ts3native.log.

## 5. Siblings (sweep: "an out ghost changes role and keeps the return alarm", "urn picker without `CanBecomePlayable`")

- `GhostToSim`, and `TimeMachine`, which calls it: `ghostreturnalarm` (docs/2095).
- `SimDescription.MergeTravelInformation` calls `SimToPlayableGhost(CreatedSim)` on return from travel, which also makes a
  second urn. Travel only; follow-up, not fixed here.
- `ScienceLab` restore takes urns from the inventory only, and those cannot have an out ghost. Not a sibling.
- No other `GhostToPlayableGhost` caller (the third is DEBUG). `OccultGenie` RaiseDead is a resurrection, not a bind.

## 6. Forced repro (`bindghost-force`, not run yet)

- Setup: three `kill_sim` deaths leave urns.
- Off arm, then on arm:
  - `bindghost_force alarm`: EA's `GhostSpawn(false)`, then EA's `GhostToPlayableGhost` into an NPC household. The held
    handle is read before and after.
  - `BindGhostCheck playable`: one urn is marked unplayable, and the list is built the way `BindGhost.Run` builds it and
    passed through the picker filter. The modal picker itself is not opened.
  - `bindghost_force cap`: a new household gets six dogs from EA's `MakeRandomPet`, a seventh dog gets an urn from EA's
    `CreateGrave`, and EA's `GhostToPlayableGhost` runs.
- Off arm: alarm left, urn listed, dog bound (would counters). On arm: removed, left out, refused (fixed counters). Errors 0.
- Behaviour on a 4x or streamed world: no world-size assumptions. The picker filter runs over the list EA already built.
