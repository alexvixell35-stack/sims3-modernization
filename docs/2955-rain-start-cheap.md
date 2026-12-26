# 2955. rainstartcheap: the precipitation-start pass tests the interaction before the shelter

Status 2026-12-22: decompiled (1.67), built, forced repro committed, NOT RUN in game. Switch `rainstartcheap`
(tuning `kRainStartCheap`), default ON: an exact reorder with the same result. Counters 31050-31059.
Doc and counter numbers were picked by hand: the contributor range is full.

## 1. What EA does [verified, decompiled]

`SeasonsManager.WeatherManager.ConsiderCancellingSimInteractions` runs when a rain event starts and at the other
precipitation start (two call sites). It walks every lot's Sim list and, per Sim, tests in this order:

1. in world, no assigned role, not on a service job, not a ghost, not dying;
2. `SeasonsManager.IsShelteredFromPrecipitation(sim)`: the lot at the Sim's position, the diving-lot / sea-level test
   and the native "any roof or floor above" test;
3. the current interaction: none, or priority above Autonomous: next Sim;
4. its tradeoff: present, and the interaction is social or the tradeoff has FunExit or StressExit.

A Sim that passes all four gets `ExitReason.CanceledByScript` (it stops its outdoor fun when the rain begins).

Most Sims fail step 3 or 4 (idle, a player order, an interaction with no fun / stress exit), so step 2, the only
part that leaves managed code, runs for nothing for them.

## 2. The change

Steps 3 and 4 run before step 2; step 2 runs only for a Sim that steps 3 and 4 would cancel.

Why it is exact:
- steps 3 and 4 read the queue head, its priority, its interaction-object pair and two tradeoff flag properties;
  step 2 reads the position, the lot and the roof. Neither writes anything, so `A && B` and `B && A` agree;
- the only write in the loop is `AddExitReason` on the Sim itself, after all its tests, and no test of another Sim
  reads it;
- exceptions stay where EA has them: a Sim with no interaction queue, or whose step 3 / 4 throws, is handled in
  EA's order (shelter first), so a throw that EA's order hides behind "sheltered" stays hidden and one it shows
  still leaves the method at the same Sim;
- EA's `GetSims() as List<Sim>` is kept (`Lot.mSims` is a `List<Sim>`).

All Sims, household included: the result is identical, so no household gate is needed. With the runtime switch off
EA's original body runs.

## 3. How much it saves (honest)

Little. The pass runs once per precipitation start, not per tick; docs/596 section 5 read this method earlier and
left it as "too rare to matter", and no census shows it hot. It removes one lot lookup and one native roof test per
Sim that has nothing to cancel, in one frame at the start of rain. It ships default ON because it is exact and
free, under the rule that clearly better logic goes in on by default; it is not a measured hitch fix.
`rainsheltercheap` (docs/594 section 4) is a different method: the 10-sim-minute `RainEvent.PutOutFires` pass.

On a larger or streamed world the pass still walks `LotManager.AllLots` as EA does; the saving grows with the
number of Sims on lots.

## 4. Switch, hook, counters

- `rainstartcheap` / `kRainStartCheap`, default ON. The swap of `ConsiderCancellingSimInteractions` goes in only
  when the switch is on at load (`ApplyTuned`); the runtime switch then picks EA's body or ours.
- 31050 shelter tests skipped, 31051 shelter tests run, 31052 would (runtime switch off: shelter tests EA's pass
  ran for Sims that steps 3 / 4 reject; counted by a read-only pre-pass), 31053 errors, 31054 passes, 31055 Sims
  cancelled by our pass; 31056-31059 spare.
- Source `mods/ts3fixes/src/RainStartCheap.cs`, check `RainStartCheapChecks.cs` (`RainStartCheapCheck check|run|result`).

## 5. Forced repro

`rainstartcheap-force` (`tools/harness/repros.json`), queue `tools/harness/queues/force-rainstartcheap-1222.json`.
Per arm (off, then on) `RainStartCheapCheck run`:
- reads every Sim on a lot in EA's order and in the cheap-first order and compares the Sims each would cancel
  (`same=True` required);
- calls the body the swapped EA method runs, once: the same call a precipitation start makes.

Off must print `verdict: WASTED` with would 31052 up; on `verdict: FIXED` with 31050 up and the Sims cancelled
equal to the read; errors 0. Side effect as at any rain start: outdoor Sims in an autonomous fun interaction stop.
Not run in game yet.

## 6. Works with

`rainsheltercheap`, `weathermanagerthrow` (other methods of the same manager); no shared state.
No overlap with simler90's or NRaas code is known for this method [inferred, not checked against their sources].

Save safety: the check's walk over the lots is its own method (`RstCount`), which has returned before the swapped body runs, so no enumerator is held then (`waitinglocals`). The fix itself is unchanged.
