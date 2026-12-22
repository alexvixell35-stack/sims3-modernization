# 695. Game-start wish setup (the "lifetime-wish pick" frame): cost split and dnpsubjzero

Written 2026-12-03 (UTC). Runs s1070-s1073 (Sims University new game from the world file, upstream main CI native
0.36.308-m395 with its shipped ini, ts3fixes of this branch at upstream defaults), decompiled C#, the docs/692 s612d
stall stacks and `dnpcostlog` lines. Tags: [measured], [verified] (decompiled or our source), [inferred].

## 1. What the frame is

docs/692 §5 left "the Sun 8 AM lifetime-wish pick (0.8-1.1 s, once)" as a lead. It is not the lifetime-wish pick alone
[verified decompiled, measured]: `PlumbBob.ForceSelectActor` > `OnBecameSelectable` > `Sim.SetupSelectableSimManagers`
creates a wish manager for every Sim of the played household, back to back in the same frame.
`DreamsAndPromisesManager.CreateAndIntitForSim` > `SetupForNewSim` activates every dream tree for the Sim
(`DreamTree.ActivateTreeForSim`, start-node tests), picks the lifetime wish and sends `kPromisedLifetimeDream`
(`TryAddLifetimeWish`), whose `EventTracker.SendEvent` drains the queued full `Update` (`ScoreChildren` creates the
active nodes, `ActiveDreamNode.Test` runs their check functions), then `OnLifetimeWishChanged` relinks every node.
The SU dorm household has 7 Sims, about 1070 active nodes each.

## 2. Cost split (new diagnostics switch `lwishlog`)

`lwishlog` (LifetimeWishCost.cs) writes one line per new wish manager: its time, active nodes, the uncached
`NodeSubject.SimDescription` lookups inside it (calls, misses, ms, the missed subjects' type:id) and the running batch
totals.

| run | managers | batch ms (whole wish setup of the frame) | per Sim ms | uncached subject lookups | of which null | lookup ms (null ms) |
|---|---|---|---|---|---|---|
| s1070 lw (off) | 7 | 540 | 68-99 | (not timed yet) | | |
| s1070 lwsdi (off: simdescindex not patched on this game build) | 7 | 498 | 62-91 | | | |
| s1071 (off) | 7 | 540 | 70-105 | 1271 | 109 | 112 |
| s1072 (off) | 7 | 472 | 58-88 | 1271 | 109 | 82 (71) |
| s1073 lw (off) | 7 | 540 | 69-103 | 1271 | 109 | 113 (98) |
| **s1073 sz (dnpsubjzero on)** | 7 | **487** | 62-91 | 1271 | 109 | **13 (~2)** |

[measured] Off: 472-540 ms (mean 518 ms over 5 starts) of wish setup in one frame. Every null lookup is a subject that is
not a Sim (`None:0`, `OccultType:0`): 15-18 per Sim, 0.6-1.2 ms each (a full `SimDescription.Find` miss: every household's
members, a world-wide `Urnstone` query, the early-departure list, then `MiniSimDescription.Find`). The rest of the frame
(~430 ms) is EA's tree activation, node creation and check functions spread over ~1400 tests per Sim (docs/692 s612d
`dnpcostlog`: no check function above 5 ms per Sim) [measured]. No O(n^2) loop, duplicate pass or repeated query other
than the id-0 lookups was found: `RemoveActiveNode`'s `List.Remove` finds the start nodes near the list head, the
`AddToReferenceList` loop is a dead scan of one small bucket, `OnLifetimeWishChanged` is one linear pass [verified
decompiled]. The existing `simdescindex` (docs/359) would cover the hit lookups too, but it does not patch on this game
build ("Members.Add is not the body that was read") [measured].

## 3. Fix: dnpsubjzero (default off)

`ActiveNodeBase.NodeSubject.SimDescription` caches a found description but repeats a miss on every read. Non-Sim
subjects keep `mSimDescriptionId` 0 (`NodeSubject.Create` sets it only for Sim / Pet / SimOrPet / OutOfWorldSim), and
check functions (`SocialCore`, `FightCheckFunction`, ...) read it anyway. Id 0 is never a Sim's id:
`SimDescription.IsSimDescriptionIdUnique` rejects 0 and `MakeUniqueId` loops until it is unique, mini descriptions use the
same ids [verified decompiled]. With `dnpsubjzero` on, a read of an id-0 subject answers null at once; the subject's
cache stays empty exactly as after EA's miss. Every 64th answer also runs the game's lookup and returns its answer if it
ever finds one ([5312], must stay 0). Every Sim, household included: the answer is the game's own, so no `...hh` switch.

- Counters [5310] answered, [5311] shadow lookups, [5312] shadow hits; 5313-5319 spare (`kCounterSlots` 5320).
- Off: one id compare per `SimDescription` read, plus a switch-slot read for id-0 subjects.

Result [measured, s1073 one off/on pair]: subject lookups 113 -> 13 ms in the game-start frame, null lookups 98 -> ~2 ms,
batch 540 -> 487 ms (the off arms vary 472-540 ms, so the frame gain is ~50-100 ms, about 10-18 %); [5312] 0; active
nodes per Sim identical in both arms (1077/1067/1076/1078/1070/1078/1069). The same lookups recur in later wish
updates (every check on a non-Sim subject); not measured there.

Proof status: one off/on pair plus four off starts on one machine, Sims University only; not run on another machine or
world, no long soak with the switch on.

## 4. Left

The remaining ~430 ms is inherent to EA's wish engine at ~1070 nodes x 7 Sims. Spreading the managers over frames would
change when wishes appear (and their order of random draws), so it is not done here.
