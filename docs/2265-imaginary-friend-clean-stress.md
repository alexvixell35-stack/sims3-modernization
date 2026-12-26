# 2265: imaginary friend clean-house chain ignores its own stress exit (`ifcleanstress`)

2026-12-20. Static scan + decompiled code (ilspycmd), built from code, not yet run in game. Default off.

## Bug

Generations. When a child asks the imaginary friend to clean up, `SocialCallback.ImaginaryFriendOnAskedToCleanUp`
pushes `OccultImaginaryFriend+ImaginaryFriendCleanHouse` (not cancellable by the player). Its `Run`:

1. asks autonomy for the best `BeMaid` action on the lot, or else mop puddles / mop burnt tiles;
2. pushes that action as a continuation;
3. when the push worked, adds a new `ImaginaryFriendCleanHouse` (cancellable by the player) to its own queue.

So the chain ends only when nothing is left to clean. The class has a private `ExitDueToStress()` (tradeoff
`StressExit` and `Motives.StressExitCheck()`, then `ExitReason.MoodFailure`) that nothing calls: dead code. The sibling
`TraitFunctions+NeatTraitCleanHouse` runs the same check (plus the fun exit) on each chained run (`mCheckStressFunExits`),
and `RoommateManager+CleanUpLot` caps its chain by time and per-object block counts. An imaginary friend that is not
real has Energy, Hygiene and Bladder frozen (`FreezeMotives`), but Hunger, Fun and Social still decay, so the friend
cleans on through motive distress. A `BeMaid` pick that keeps failing (the mop paths have failure flags, the autonomy
pick has none) re-queues the chain again and again until the lot is clean.

## Fix

`ifcleanstress` (`kIfCleanStress`, `IfCleanStress.cs`): on a chained run (EA adds those cancellable by the player; the
first run from the social is not), EA's own `ExitDueToStress` runs first through reflection; when it fires, `Run`
returns false, as `NeatTraitCleanHouse` does. The first run and every run with the switch off are EA's. The swap is
installed from `ApplyTuned` only when the switch is True at load. No household variant: the only visible change is an
earlier end of a cleaning chain the friend started on its own, EA's intended stop.

Counters: [12480] chains stopped by the stress exit, [12481] chained runs that would have stopped with the switch off,
[12482] errors (EA's run kept). Offline check: `tools/selftest/ifcleanstress` (rule, wiring, 5 mutants).

Forced repro (not yet run in game): `repro_ifcleanstress` (repros.json `ifcleanstress-forced`) is one command. It queues the chained cleaning link on an idle adult NPC, calls EA's `Run` with stress distress set, restores everything and prints one line; switch off must say `verdict: BROKEN` (12481 counts, the chain runs on), switch on `verdict: FIXED` (12480 counts). It stops with an error if the shipped tuning has no StressExit.

## Leads from the same sweep (not built)

Areas: Generations (daycare, imaginary friend, boarding school, pranks), Into the Future (time portal, plumbots, bot
arena), Ambitions professions (firefighter, ghost hunter, stylist, private eye, inventing), fire, burglar, meteors,
elevators, lifeguard, mermaids. Tools: the `*.semgrep.yml` rules, `ea-shapes-1219`, and two new cheap shapes: an
interaction that re-queues its own `Singleton` on its actor (18 hits over all code), and a private guard method
(`Exit*`, `Check*`, `Can*`, ...) that its file never calls (26 hits). Most areas were already covered by earlier docs.

| Lead | Status |
|---|---|
| `FireSource+ReactToFire.Run` tail: a repoman or burglar computes its service flag at the start and, after the reaction, calls `FindServiceSituationInvolving(Actor) as RepomanSituation/BurglarSituation` and uses it unguarded. Situation `CleanUp` clears `Service`, so a situation that ended during a long fire reaction throws. | lead; needs an IL patch or a run wrapper, rare window |
| `RepairableComponent+ServoBotRepair.Run`: `DoTimedLoop` result ignored, a cancelled repair still repairs and, from a social, queues the next broken object. | lead; the Run is already IL-patched for its double count, check before building |
| `RepomanSituation.CanRepossessMore` never called; `RepoWithRegularRouting.Init` with a fire on the lot after a rescheduled visit pushes nothing (no way out). | lead; check against the situation "no way out" docs |
| `Mailbox` stray-pet `OnGoToLotFailure` (go home) never wired; `WalkerClassic.CheckForMotiveFailure` never called. | leads (Pets / store content) |
| `TimePortal` summon: `FindServiceSituationInvolving(mTimeTraveler) as TimeTravelerSituation` used unguarded. | covered by docs/964-965 as left alone |
| `DrillHole.EscapeFromDrillHole` hidden wait, `TriggerConvictEscape` `[0]` index | covered (docs/572, docs/957) |

**Default ON (2026-12-21).** `ifcleanstress` now default to ON (`kIfCleanStress` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
