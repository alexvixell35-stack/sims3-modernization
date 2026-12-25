# 5503. Four electronics logic fixes (tvromancecry, stereorankties, tvbrokenrecheck, cpuwizshockcount, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ElecMisc.cs`, checks in `ElecMiscChecks.cs`. Each
fix has its own switch, all default ON because they are EA bug fixes or restore EA intent. Each swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes, and no player order is touched. They apply to
all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `tvromancecry` | `kTvRomanceCry` | 46640 / 46641 / 46642 |
| `stereorankties` | `kStereoRankTies` | 46643 / 46644 / 46645 |
| `tvbrokenrecheck` | `kTvBrokenRecheck` | 46646 / 46647 / 46648 |
| `cpuwizshockcount` | `kCpuWizShockCount` | 46649 / 46650 / 46651 |

46652-46659 are spare.

## tvromancecry

[verified, decompiled] `TV.WatchTV.PostLoopTraitAndBuffSpecificStuff` gives a Dramatic or Over-Emotional watcher the
JoyousCrying reaction when `sTVChannelDictionary[Target.mLastPlayedChannel].IsRomanticChannel`.

`TV.ChangePlayingChannel` sets `mLastPlayedChannel` to the playing channel only when the channel changes or the TV turns
off. So while the TV stays on (others watching, or a Couch Potato, Slob or Absent-Minded Sim who leaves it on), the
reaction follows the channel before the one watched:
- a romance watcher gets no cry;
- a watcher of another channel cries because romance played earlier;
- the indexer throws `KeyNotFoundException` for a saved key from a pack that is not installed.

Fix: the swap uses EA's own choice from `StopSkillGainForSim`, which is the playing channel, or the last one when none
plays, and looks it up with `TryGetValue`. The rest is EA's calls in EA's order.

## stereorankties

[verified] `Stereo.CompareQuality` returns -1 for both (a, b) and (b, a) when cost, wired state and
`mCurrentLotStereoRanking` are equal. New stereos all start at `int.MaxValue`. `List.Sort` in `RankStereosInLot` can
then hand the `StereoMaster` role to a different stereo on each re-rank. That role carries the speaker boost and the
ranking-0 sleep-disturb test.

Fix: on a full tie only, the swap orders the two by `ObjectId`, which gives a consistent total order. EA's ranking
direction is kept.

## tvbrokenrecheck

[verified] The Tests of `TV+SabotageTV`, `TV+UpgradeMakeUnbreakable` and `TV+UpgradeBoostChannels` reject a broken TV, but
their Runs do not check `Repairable.Broken` again after `RouteToSlotAndCheckInUse`. `RepairTV` does. So a TV that breaks
during the walk gets one of these:
- it is sabotaged again, which sends `kTVBroke` again and re-adds FightThePower;
- it is upgraded while broken.

Fix: `SimRoutingComponent.RouteToSlotAndCheckInUse(IGameObject, Slot, bool)` returns false after a successful walk when
the walker's current interaction is one of the three, on that TV, and the TV is broken. That is what each Run already
does for a TV in use.
- `ApplyElecMisc` runs after `ApplyShowerShare`, so this swap wraps showertogether's swap of the same method. That swap
  does not call its stub when it is on.
- The cost on other walks is one type test of `destObj`.

## cpuwizshockcount

[verified] `RepairableComponent.StartRepair` first rolls `Handiness.ShouldElectrocute`, which increments
`mTimesElectrocuted`. That is the skill journal's "Times Electrocuted". Afterwards it clears the shock for `isCpuWiz`.
Only `Computer.RepairComputer` passes `isCpuWiz`, for a Computer Whiz. The journal therefore counts shocks that never
happen.

Fix: for `isCpuWiz`, EA's `Handiness.FakeElectrocutions` takes back what that call added.

## Proof status

Forced repros, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does |
|---|---|
| `tvromancecry-force` | Sets the TV fields so the last channel is romantic and the playing channel is not. Adds Dramatic for the test if needed. Calls `PostLoopTraitAndBuffSpecificStuff` on EA's `WatchTV`. |
| `stereorankties-force` | Buys two stereos of the same product. Gives both the same ranking for the test. Calls `CompareQuality` both ways. |
| `tvbrokenrecheck-force` | Adds Technophobe for the test. Queues EA's `SabotageTV` about 10 m away. Breaks the TV with EA's `BreakObject` during the walk. |
| `cpuwizshockcount-force` | Simulated, one command per arm. Calls EA's `StartRepair` as for a Computer Whiz, with the electrocution chance at 100. Nobody walks; everything is put back in the same command. |

Expected results:
- Off: `verdict: BROKEN`, with `would` counting up.
- On: `verdict: FIXED`, with `fixed` counting up.
- Errors stay at 0.

`undo` restores every field, trait, tuning value and object state changed for the test.

Repro built, not yet run in game.
