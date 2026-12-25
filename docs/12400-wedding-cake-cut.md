# 12400: the wedding cake cut

Status: built, NOT RUN in game. EA's code read in the decompiled scripts [verified]; what happened in the player's game is [inferred] from the log.

## What a player reported

The cutter ordered the cut. The partner arrived first and stood 0.36 m from where the cutter stopped. The cutter then walked 3.4 m away and the order was over, without a cut. Ordered by hand a second time it worked.

## Why (EA)

- `WeddingCake.CutWeddingCake.Run` calls partner and guests before the cutter walks. The partner goes to any point 0.8-1 m around the cake, which can be the cutter's place.
- `SimRoutingComponent.DoRoute`: a Sim who ends next to another one, and cannot push that one away, plans again. After that good plan EA tests the place where the Sim still stands, not the new goal. That place is still taken, so the new plan is dropped, the Sim walks away and the route fails. The log shows this: a new plan of 1.0 m, then another route of 3.4 m. (Its 12.7 m plan is a service's test with the selected Sim, not a walk.) `DoRoute` itself is not changed: it is EA's code for every walk.
- `WeddingCeremony.HaveWeddingCake` ends the ceremony after a cut and after a failure alike.
- The partner waits `kTimeToWaitForOthers` from his own arrival, the cutter at least as long from hers when guests are there, at most twice. A partner who came first leaves before the cut and calls the guests to the cake.
- `SetToServed` runs before the couple waits, so others can take slices before the cut.
- The partner's `DisableLookAts` has no `EnableLookAts`; the guests' order has one.
- `Actor.Partner.CreatedSim` is read after the walk and after the cut without a null test.

Not a fault: cancelling the wait does not leave an uncut cake that nobody can cut. EA's code goes on to the cut at once.

## Switches (all ON, counters would / fixed / errors, no tuning change, no number of ours)

| Switch | Slots | Now |
|---|---|---|
| `cakecutterfirst` | 119591-119593 | The cutter walks first; at the cake EA's own call for partner and guests follows. If the walk fails, nobody is called. |
| `cakeretry` | 119594-119596 | In a ceremony the cut is ordered once more when the walk failed by itself. Not after a cancel (any exit reason but `RouteFailed`), not for a served cake, never a third time. |
| `cakepartnerstays` | 119597-119599 | The partner stays while the cutter is at it, at most twice EA's time, which is the cutter's own longest wait. |
| `cakeslicesafter` | 119600-119602 | While a cutter is at the cake nobody else may take a slice. EA's saved mark stays as it is. Needs `cakepartnerstays`; without it EA's call to the cake comes before the cut and would be lost. |
| `cakelookats` | 119603-119605 | The partner looks around again. |
| `cakepartnergone` | 119606-119608 | Partner gone: his order ends; the cutter takes the slice and ends the order normally. |

Service Sims in the call to the cake: `weddingcakecall` (docs/2112). Which cake is cut: `weddingcakepick` (docs/9500).

`cakeretry` remembers the cake step of the ceremony, not the Sim: a failed cut outside a ceremony never makes a later ceremony repeat a cancelled one.

## Proof

Queue `tools/harness/queues/weddingcake-1225.json`, not run yet. The first four are SIMULATED: one command per arm makes three test Sims and a cake on an empty lot, sets the state by hand, calls EA's own method, reads the answer and removes everything. Nobody walks. The fifth is a watched cut with real walks.

| Repro | Reads |
|---|---|
| `cakecutterfirst-force` | is the partner called before the cutter has walked (the call after the walk is not covered; "fixed" stays 0 here) |
| `cakeretry-force` | is the cut ordered again after a failed walk, does a second failure end the ceremony |
| `cakepartnerstays-force` | does the partner leave after EA's wait, and after twice that |
| `cakeslicesafter-force` | may a guest take a slice before and after the cut |
| `weddingcakecut-force` | a whole cut: did the cutter arrive and cut, was the partner there at the cut, slices gone before it, are his look-ats on again |

The watched cut (`ForceWeddingCakeCutHandlers.cs`): a married pair and two guests, made by the repro, on a vacant empty lot. The cake is Generations' `foodServeCakeWeddingTraditional` (0x98A496, group 0x38000000; the only `WeddingCake` object in the game's packages [verified on disk]; the Store has its own class), so the repro needs that pack. It stands on a base game 1x1 dining table in the open. The partner starts 1.6 m from the cake, the cutter 6 m on the same side, the guests 3 m away. These distances and the test's time limit are numbers of ours. EA's own order does the rest. Set by hand: places, moodlets, needs, autonomy off. The moment of the cut is EA's event `kCutWeddingCake`.

- Off: whether the partner takes the cutter's place depends on where he stops. The line reports what happened, and `BROKEN` and `NOBUG` both pass.
- On: must be `FIXED`: cake cut, partner there at the cut, no slice taken before it, his look-ats on afterwards, no errors.
- At the end the cake, the table, the slices, the four Sims and their household are removed.

Not forced: `cakepartnergone` (the partner has to disappear during a walk or a cut). It is read in EA's code.
