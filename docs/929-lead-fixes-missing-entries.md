# 929: the leads of docs/926 and docs/957 fixed (missing entries, empty lists, empty picks)

2026-12-05. Branch `post/leadfix-1205`, on `post/sib3-1205` (#947) merged with `post/emptypick-1205` (#946). Four new
switches, default on since 2026-12-21 (EA intent), built from code. Run in game 2026-12-21: `emptylistguard` (telescope) and
`missingkeyremove` proven; `emptypickend` not shown (the test call itself threw), **`fvstandpick` not yet run**. Offline self-check: `node tools/selftest/missingentry/run.ts`
(76 checks). Harness check: `MissingEntryCheck <switch> run|result` (repros.json `missingentry-check`). Counters 7600-7659
(docs/registry.md).

No EA method is copied. Each fix uses one of the project's existing techniques: a guard before EA's call that takes
EA's own end or fail path, a catch at the exact site that resumes on EA's own null path, or fixing the input for the
duration of EA's call (gypsyfishpick's technique). Line numbers are of the decompiled source; nothing decompiled is in git.

## 1. fvstandpick (lead of docs/926 RANDINCL)

`FVShoppingRegister.AutonomousBuyItem` draws `r = GetInt(Count)` (0..Count inclusive) and buys `list[r - 1]` only if
`r - 1 > 0`: item 0 is never bought by NPCs and a one-item stand never sells. Fix (input): an inert pad entry at index 0
for the call, so the real items sit at 1..Count, each bought on exactly one draw (self-check for 1..30 items). EA's
remove-by-reference never touches the pad; it is removed in a finally. If EA has not built the list yet, the stand's own
`ItemDictionary` builds it first (EA calls it at that point anyway). Skip chance per attempt is 2/(n+2) instead of EA's
1/(n+1) (EA's -1 draw and the pad). No hh variant: only NPC buyers run this method.

## 2. missingkeyremove (leads of docs/926 DICTINDEX)

| Site | Bug | Fix |
|---|---|---|
| `Relationship.RemoveRelationship` (1593) | `sAllRelationships[A]` / `[B]` throw when a side has no table; a throw on A's side keeps B's entry | guard (relremovesafe's mechanism, new switch so the measured relremovesafe is unchanged): with a side missing, the pair is removed from the side(s) that have a table |
| `DaycareWorkdaySituation.RemovePerson` (435) | `mChildMonitors[id]` throws on a child removed twice, skipping the "no child left: Exit" step | catch-and-resume: id absent before the call + KeyNotFoundException: the hook runs that last step |
| `Service.OnAssignmentFinished` (685) | `mCreatedSims[desc]` throws for a Sim already dropped; later Sims keep stale assignments | input: those assignment entries are removed before EA's loop (EA's own first step for them) |
| `SimDescriptionCore.RemoveSpecialOutfit` (1399) | not a bug | EA tests `HasSpecialOutfit` (ContainsKey) first; the walker missed it |

## 3. emptylistguard (leads of docs/926 ZERODIV, TABLEINDEX, LAZYNULL)

| Site | Fix |
|---|---|
| `Posture.FindAveragePosition` (350), only caller `Sim.StandingPosture.Shoo` | an empty or null list returns before the turn and the shoo animation (NaN turn target otherwise). All 8 callers traced pass non-empty lists: defensive. |
| `BowlingLane.EndBowlerTurn` (1063) | bowler list empty: EA's "nobody bowling" state (`mCurrentSimID = 0`, as `RemoveBowler`; restart flag cleared, EA's first step), the Sim's bowling ends with ExitReason.Finished instead of a DivideByZeroException reset |
| `Telescope.GetReacionIndex` (1432) | the [Tunable] chances padded for the call to 4 entries summing to 100 (the last takes the remainder, the fallback's evident intent); EA's shipped 25/25/25/25 is left alone, so this only matters with changed tuning |
| `AcademicCareer.SetNewProfessor` (1480) | `sAcademicSims` null: an empty list for the call (EA's lazy-create value), back to null after if still empty |
| `GroupingSituation.OnParticpantAdded` (937) | catch-and-resume: NullReferenceException with `mParticipants` null now ends the method (its last statement is the loop over participants) |

## 4. emptypickend / emptypickendhh (leads of docs/957 §4.3)

| Site | Outcome taken | Why |
|---|---|---|
| 0 `NectarMaker.PredictComboEffectiveness.Run` (`list[0]`) | Run returns false (Cleanup ends commodity updates and standard entry) | EA's null branch would show "just one fruit" for an empty barrel; ending is the sensible "nothing to predict" |
| 1 `PlayInSand.GetBuriedObjectOrRandomReward` | EA's own fallback right after: `GetRandomReward()` | exact EA null path |
| 2 `ResortBuffetTable.DineHere.Run` | Run returns false; nobody is pushed (the throw comes before the first push) | no food, nobody sent to the table |
| — `ResortBuffetTable.ConsumeMoreFood` and our copy in `EpBatch1aLogic.cs` | no change | our `buffetemptypick` already draws only among tables holding servings, in the same frame; no bug in our copy |
| 3 `SocialWorkerAdoptionSituation.InstantiateNewKid.OnAdoptionDialogCompletion` | guard before the call: EA's notice `RouteToLot:NoAdultOnLot`, the worker drives off, no charge | EA's own ending when she arrives and no teen or older is there; EA would first create the child's SimDescription and leak it; hh only |
| 4 `MailboxWall.MoveIn` | return with no door (nothing changed before the pick) | the method's own "nothing to assign" return |
| 5 `GhostHunter.GhostHunterJob.GetRandomRoomWithHiddenGhost` | the method's own "no room" value 36863 | exact EA alternative return |
| 6 `MovingSituation.CreateGoToLotWithFollowersInstance` (four child Init / WaveFinished callers) | the moving situation exits | what EA's `OnParticipantDeleted` does when the last mover goes |
| 7 `FutureDescendantService.UpdateHouseholdHomeLot` | resume after the visit loop: the lot EA chose (the one gone from its available lists) gets the descendant household, Sims sent home, mini descriptions get the lot | EA's null branch only skips the visit; the move-in after the loop is the method's purpose. The resume calls the same five public members as EA's last statements; it is the one fix that re-expresses EA statements (as calls), noted here plainly |
| — `ParentsLeavingTownSituation` (lead 2) | no fix | traced: `OnParticipantDeleted` -> `ParentsNeedToReturn` first calls `RemoveAlarms` (reminder, early-return and police alarms, the only `GetAnOwnerTeen` / `mTeens[0]` users) and `ParentsAreBack` never picks a teen; no reachable empty pick found |

Site 7 beside a gameplay core mod: a widely used one (simler90's Gameplay Core Mod) replaces `FutureDescendantService.UpdateHouseholdHomeLot`. It moves the family out of the old home before the new one, and its pick from the empty list throws like EA's. The hook runs the installed body and finishes it only after that throw; its ending frees the old home too, so nothing of the mod's is lost.

Site 3, corrected 2026-12-23: the ending was EA's `OnAdoptionDialogFailure`. That goes to `Leave`, whose first step is
`ChargeForService`: with a fee the played family would pay it (EA's shipped tuning has 0, so only a changed tuning costs money), got no child and
saw no message. Now nothing is charged and EA's notice says why. The guard runs before the child is made, so no child is lost or
left without a family; the visit ends as after EA's "no child picked", so the adoption has to be ordered again. It is the only one of the eight sites with a
service (shipped fee 0). Pet adoption is another class (`SocialWorkerPetAdoptionSituation`) and is not touched here. `petadoptcaller` (#1982)
hooks the same adult test but changes its answer only for pet adoptions. Built from code; this ending has not run in game yet
(forced repro: par. 6).

Gate: emptypickend acts for NPCs and Sim-less callbacks; household / selected Sims (and the active household's mailbox,
moves, ghost hunter, adoption) only with emptypickendhh.

Rethrow (2026-12-22): six of these guards and `emptylistguard`'s group site looked at the list in a `try` inside their `catch`. The game's
Mono then drops the pending exception, and `throw;` raised `ExecutionEngineException` instead of EA's (docs/8100, `fix/hookoffpath`): with
the switch off, for a household Sim without the `hh` switch, and for any other exception. Each look is a method of its own now.

Sites 4 and 5, repaired 2026-12-23: the look at the ghost hunter's jigs and at the mailbox's assigned doors read EA's
`PairedListDictionary` as a plain `ICollection`, which it is not. The answer was always "not empty", so neither site was ever taken.
In the game run of 2026-12-21 the ghost hunter case left both counters at 0. Both now read the list by its own type. The other sites use
plain lists and were not affected.

## 5. Siblings

All shapes came from the existing walkers (tools/static/sib-shapes, docs/926 and docs/957 rules), which already ran over
the whole decompiled tree and mods/. One extra grep for the FV stand draw (`GetInt(x.Count) - 1`) finds only that site
(`OccultGenie` 404 is geniebanish, already fixed).

## 6. Proof status

Built (clang-free managed build, Roslyn), refs-resolve-check 0 unresolved / 0 missing members against the game
assemblies, self-check 76/76, swap-stack-audit / fix-repro-check / proven-fixes / interaction-sweep self-check pass.
Forced repros (2026-12-21, built from code, not yet run in game), queue `tools/harness/queues/force-pr950-1221.json`:
- `missingkeyremove-force`: EA's RemoveRelationship with one Sim's table taken out for the call (off: throws, stale entry).
- `emptylistguard-force`: Telescope.GetReacionIndex with a 20/20/20/20 table and a roll of 80 or more (off: index 20).
- `emptypickend-force`: a ghost hunter job with an empty jig list, NPC and household owner (off: "The list is empty.").
Each arm reads `MissingEntryCheck <switch> result`, which now logs `<switch> result (switch on|off): would .., fixed .., errors ..`.
- `emptypickadopt-force` (2026-12-23, rebuilt 2026-12-25; the new form has not run in game yet): site 3. A family of one adult made for the test, who is on another lot; EA's service makes the
  worker and the visit; the answer to the adoption window is written in and EA's next step is called. All results are
  taken in that command (SIMULATED). Off: "The list is empty.", no notice, no child, the worker not sent away. On: EA's notice, no
  child, her drive away ordered. Our own number: 10,000 funds. Not shown: the window itself, the drive away to its end, and what the
  game does with the worker after the error (the test step catches it). r24-sv01 (2026-12-24), arm off: EA's error came, no notice,
  the visit still open after 30 s, the next adoption blocked; the old test said NOBUG only because it asked for a fee over 0.

`emptypickend-force` gave no valid result on 2026-12-21: the test call ended in `ExecutionEngineException` with both counters at 0.
Two faults of ours, both repaired: the look at the list inside the `catch` spoiled EA's exception (par. 4, rethrow), and the look
itself never found the list empty (par. 4, sites 4 and 5). It has to run again.

The counter dump names `<switch>_would`, `_fixed*`, `_errors`. fvstandpick has no forced repro: it needs a placed store
fruit stand with consigned stock and an NPC buy whose sale is a random draw; `fvstandpick_would` (7601) counts every
unpadded call in normal play and `fvstandpick_fixed` (7600) every padded one.
