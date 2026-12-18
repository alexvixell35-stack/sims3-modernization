# 2095. Three occult guards: fairy wings null, the ghost's return alarm after resurrection, the occult reward swap (`fairywingsnull`, `ghostreturnalarm`, `rewardoccultswap`)

2026-12-18. Built from code, not yet run in game. Three switches (tunings `kFairyWingsNull`, `kGhostReturnAlarm`,
`kRewardOccultSwap`), default off; every Sim (EA bug fixes; no teleport, fake or save-path hook). Counters 10010-10019
(registry `fixes-10010`, taken with `--at` past 9999 because every contributor block is full). Code:
`mods/ts3fixes/src/OccultGuards.cs`, rules `OccultGuardsCore.cs`, self-check `tools/selftest/occultguards`, repros
`fairywingsnull-check`, `ghostreturnalarm-check`, `rewardoccultswap-check`.

## 1. fairywingsnull

Verified in the decompiled code: `OccultFairy.ShowHumanAndHideTrueForm` calls `mWings.Start()` without a null test. Its
mirror, `HideHumanAndShowTrueForm`, has one. `mWings` is null when `GrantWings()` takes its `StopWingEffect()` branch (no
SupernaturalData) or when `VisualEffect.Create` returns null. The NRE comes after `SetHiddenFlags(Nothing)` and before:
- the Fairy Queen's `AddHoveringFairies`;
- `PlumbBob.ShowPlumbBob`;
- `CleanupFairyTrueFormFx`.

So the active fairy's plumbbob stays hidden, and the `accessoryFairyTrueForm` prop and its effect stay in the world.
Callers: the fairy house, train set, claw machine, Frolic and Play Trick.

Fix: when `mWings` is null, EA's steps run in EA's order, with `GrantWings()` in place of `mWings.Start()` +
`AddHoveringFairies`. GrantWings starts the wings and the queen's hovering fairies when it can. Calling both would add the
hovering alarm twice.

## 2. ghostreturnalarm

Verified in the decompiled code:
- `Urnstone.CreateAlarmReturnToGrave` stores `MyGhost.AddAlarm(...)` (global alarm manager, AlwaysPersisted) in
  `mGhostAlarm`.
- The urn removes `mGhostAlarm` with its own `RemoveAlarm`. For a non-Sim that call goes to the lot's manager, and handles
  carry the lot id, so the ghost's handle is never removed there.
- `GhostToSim`, `GhostCleanup` and `Dispose` never remove it.

After a resurrection the alarm stays on the living Sim and keeps the destroyed urn alive through its delegate in the save.
Up to 5 h later it pushes a MaxDeath `ReturnToGrave`, which the queue's Test refuses unless the Sim is a ghost again.
Resurrection paths:
- genie Resurrect wish: GhostSpawn then GhostToSim, so it always happens;
- wand reanimate on a ghost that is out;
- Ambrosia on a spawned ghost.

Fix: before EA's `GhostToSim`, a held handle that the global manager knows is removed through the resurrected Sim's
`RemoveAlarm` (the global manager), and the field is cleared. The test uses EA's own `GetTimeLeft` idiom from
`Urnstone.OnLoad`. The urn's own lot alarms are left to EA.

Not changed here: `CreateAlarmRequiredIdle` / `CreateAlarmSpawnGhost` have the same mismatch while a ghost is out. That
alarm returns the ghost anyway, so it is only a lead.

## 3. rewardoccultswap

Verified in the decompiled code: in `RewardsManager.GiveRewards`, `case RewardType.AddOccult` calls
`OccultManager.RemoveAllOccultTypes()` and only then `AddOccultType`. The add can fail. These reasons stay after the
removal:
- `OccultBaseClass.CanAdd`: a stylist's job target, the Proprietor role, an alien;
- `OccultVampire.CanBecomeVampire`: a ghost, a pregnant Sim;
- the werewolf, witch and fairy `CanAdd`: no EP7.

The Sim then loses its occult and gets none.

Fix: before EA's body, an AddOccult reward whose add must fail is dropped from a copy of the list EA reads, so the Sim keeps
its occult. The rule applies only when the Sim has an occult to lose and EA would not skip the reward itself (type
already held, Grim Reaper). It knows only the four Supernatural types; any other type runs EA unchanged.

## 4. Counters and proof needed

- `fairywingsnull`: [10010] guarded, [10011] would, [10012] errors.
- `ghostreturnalarm`: [10013] alarms removed, [10014] would, [10015] errors.
- `rewardoccultswap`: [10016] rewards dropped, [10017] would, [10018] errors.
- 10019 is spare.

Proof: the live cases in the three repros.

No mod overlap found in nraas-src or simler90 for these methods.
