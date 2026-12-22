# 5005: woohoopost, cave and hover-train WooHoo run EA's after-WooHoo step (2026-12-22)

Status: built from code, not yet run in game. Switch `woohoopost` (tuning `kWoohooPost`), **default ON** (restores EA
intent). Counters 43650-43659. Files: `mods/ts3fixes/src/WoohooPost.cs`, `WoohooPostChecks.cs`, agent step
`woohoopost_force`, repro `woohoopost-force`, queue `tools/harness/queues/force-woohoopost-1222.json`.

## Cause [verified, decompiled 1.67]

`SocialCallback.RunPostWoohoo(actor, target, obj)` is EA's common after-WooHoo step:
- `kWooHooed` for both Sims (wishes, opportunities, achievements);
- first-WooHoo flags and `kHadFirstWoohoo`;
- the Kissed and WooHoo LTR bits;
- cheating events, celebrity disgrace checks, Stride of Pride off home, Incredible Time.

Every WooHoo spot calls it (beds, showers, hot tubs, elevator, treehouse, rocket, ...) except two in Into the Future:
- `UnderwaterCave.WoohooInCave.Run` (and `TryForBabyInCave`, which runs it): only MileLowClub, an LTR bump and
  `kWooHooInUnderwaterCave`;
- `HoverTrainStation.TravelToWith.Run` with `mIsWooHoo` (WooHoo / Try for Baby on the train): only MissedMyStop and the
  pregnancy roll.

## Fix

After EA's `Run`, EA's `RunPostWoohoo` runs once per WooHoo with EA's own pair and object:
- cave: on the master's instance (`mMaster`) when `Run` returned true. EA's only true return comes after the WooHoo.
- train: under EA's own condition for its WooHoo block (`mIsWooHoo`, the train did not stop at the start station,
  exactly one follower), with the actor and that follower, and only when the trip succeeded.

A train trip that fails gives nothing [verified, decompiled]: `TravelToWith.Run` keeps the result of `RouteOutside` and tests
it nowhere. A trip that was cancelled or found no way still gave both Sims Missed My Stop and, for Try for Baby, rolled for a
pregnancy; the first version of this fix ran the after-WooHoo step there too. Now EA's WooHoo block is left out for such a
trip: when `RouteOutside(Sim, List<Sim>)` ends with false inside this order, the WooHoo flag of the order is off until its Run
has ended. Siblings: the subway has no WooHoo trip; `TravelTo.Run` ignores the result too, but only takes a moodlet away.

`Run` yields, so the swap rows are marked with the stub remap (SavedStacks.cs). No tuning value is changed, and no player
order is changed.

Overlap: neither Run is in simler90's UPDATE242 method diff (it changes only UnderwaterCave's tentacle wave methods).

## Counters

| slot | meaning |
|---|---|
| 43650 | after-WooHoo step run (on) |
| 43651 | would: runtime switch off |
| 43652 | errors |
| 43653 | of 43650, in a cave |
| 43654 | of 43650, on the hover train |
| 43655 | failed train trips left without a WooHoo (on) |
| 43656 | the same seen with the switch off |

## Proof status

Not run in game yet. Baseline saves have no cave or hover train (EP11), so the forced repro `woohoopost-force` runs the
Run hooks' after-step (`Fixes.WoohooPostAfterRun`) as for a finished cave WooHoo on an NPC couple whose LTR WooHoo bit was
cleared. Off: no bit, would +1, BROKEN. On: EA's `RunPostWoohoo` set the bit, fixed +1, FIXED. Cleanup restores the
Kissed / WooHoo bits; the first-WooHoo flag it may set on an NPC stays (harness save only). The swaps themselves need
an Into the Future world; there they show in 43653 / 43654. The gate for failed trips needs two hover train stations; its rule has rows in
`WoohooPostCheck run`, and it shows in 43655 / 43656.

A first run in game (12-22) showed the off arm (BROKEN) and no case in the on arm: one of the two NPCs was gone when the step
ran. The step now takes residents only, no service Sims.
