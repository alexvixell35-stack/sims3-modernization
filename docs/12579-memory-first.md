# 12579. Memories: ask the memory's own question first (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2218b). Source `mods/ts3fixes/src/MemoryFirst.cs`, check in `MemoryFirstChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. simler90's core (UPDATE242) has the same three bodies. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `memoryfirst` | on | 120655 would / 120656 fixed / 120657 errors / 120658 compared / 120659 differed / 120660 rows / 120661 rows left out / 120662 no row left / 120663 lists made / 120664 rows without a rule |

## Cause

`EventTracker` hands every event to `LifeEventManager.ProcessLifeEvent(Event)`, which asks every memory of that event type for the Sim of the event, whether that Sim is played or not. `kSocialInteraction` has 45 memories, `kEventSimMovedToLot` 17. For each one the game

1. adds an empty list under the memory's id (`mLifeEvents`, `mActiveNodes`; both are saved, docs/14 section 7a),
2. makes a wish node with a copy of its instance; an unplayed Sim's node is thrown away right after,
3. runs the check function: for most socials the full `ActionData.Test` between the two Sims, for lots a walk over all lots ("is there a library in town"),
4. and only then the feedback function: was it this social, is this that kind of lot.

So a chat runs the tests of "Divorce", "Cancel Wedding" and about 30 others.

## Fix

Question 4 is asked first, from the event alone. While EA's method runs for one of these two events, `sData` holds only the rows that can match (one list per combination, kept), and the full list again right after, also when the Sim is reset. No row can match: the method is not called.

A row is left out only when its feedback and check functions are among those read here; every other row, also one changed by a mod, stays. The check functions of the social rows never answer "done" by themselves, so the feedback function decides; the lot rows ask the same question twice. The rule may keep a row too many, never one too few: the pyramid and Sphinx rows stay while one of them stands anywhere in town (looked up once per Sim hour), the rows of named lots stay on any lot whose name key starts with `EP01/`.

`ProcessPendingLifeEvents` (memories shown late) runs from the next event of any kind when no row is left.

Every 64th shortened event also runs the rows left out. One memory from them ends the shortcut for the session (120659 must stay 0). The hook is `LeIdHook` (docs/622); its released body is `ProcHook_v037`.

Kisses: EA's `KissSimFeedbackFunction` knows five names, simler90's core twelve more ("Kiss the Toad", "Dip Kiss", "Jetpack Kiss" and others). The first game run found it: "Kiss a celebrity" was left out for "Kiss the Toad". Every social with "Kiss" or "Make Out" in its name now keeps these rows. The other functions the rules know name the same socials in both cores.

## Test

`memoryfirst-force`: EA's own check and feedback functions for all rows, 3 pairs of Sims with every social the rows name and five ordinary ones, given and received, accepted and refused, and one Sim on every lot in town, against the short list. No memory is added by these questions. Then the time of a chat and a lot change, and in 90 s of play the time per event kind.

Run solo-2218b (Bridgeport). solo-2218a had missed one memory, see Kisses above.

| | EA | with `memoryfirst` |
|---|---|---|
| 31,860 questions over 59 socials, EA says yes 82 times | | 0 missed |
| 1,411 questions over 83 lots, EA says yes 8 times | | 0 missed |
| one chat | 6,490 us | 16 us |
| one change of lot | 609 us | 13 us |

90 s of play per arm: all memory checks 4.56 s (30,012 events) off, 2.93 s (29,595 events) on; 737 events shortened, 11 compared, 0 differed, errors 0. An average lot change in play goes from 1,976 us to 292 us; that includes the comparisons. One run per arm.
