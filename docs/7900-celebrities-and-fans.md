# 7900. Celebrities, fans, paparazzi and the film jobs (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CelebFixes.cs`, checks in `CelebFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `autographload` | on | 67000 / 67001 / 67002 | loading a save with an autograph session under way no longer throws |
| `postloadeach` | on | 67003 / 67004 / 67005 | one failing load handler no longer cuts off the load step of the objects behind it |
| `paparazziretry` | on | 67006 / 67007 / 67008 | a paparazzo that could not reach a celebrity tries again later |
| `paparazzicalled` | on | 67009 / 67010 / 67011 | a paparazzo that was called over stays for EA's IfCalled time |
| `disgracesides` | on | 67012 / 67013 / 67014 | a public disgrace reaches the other Sim of a relationship, whichever side the celebrity is on |
| `autographrelease` | on | 67015 / 67016 / 67017 | an autograph session that ends before the star arrives lets its fans go |
| `autographfansonly` | on | 67018 / 67019 / 67020 | a star at an autograph session sends away only fans, not everybody it talks to |
| `audiencehuman` | on | 67021 / 67022 / 67023 | only humans from child age on are fetched as fans, audience, patients and film extras; for "Promote Movie" only teens and older |
| `filmextracount` | on | 67024 / 67025 / 67026 | the film jobs count the extras on the way correctly |
| `starmapsell` | on | 67027 / 67028 / 67029 | a Map to the Stars in the family inventory can be sold without an error |
| `brollyield` | on | 67030 / 67031 / 67032 | Shoot B-roll lets time pass when it finds no place, and gives up |
| `celebfriendreact` | on | 67033 / 67034 / 67035 | friends and partners of a celebrity no longer cheer like strangers |
| `freegifthome` | on | 67036 / 67037 / 67038 | a gift for a celebrity without a home lot is not made |
| `gossipnotrait` | on | 67039 / 67040 / 67041 | gossip about a celebrity with no trait left to learn does not throw |

67042-67049 are spare.

## autographload

- Cause: AutographSessionSituation.PostLoad loops over mAutographSeekers and mInterruptedAutographSeekers, which are null until first used.
- When: AddAutographSeeker and SaveAskForAutographState create the lists. A session in which no fan was interrupted has the second one null.
- Fix: missing lists are created empty before EA's code runs.

## postloadeach

- Cause: ScriptCore.LoadSaveManager.OnObjectGroupsPostLoad calls the whole handler list in one Invoke.
- When: Every situation and every lot is on this list. EA has no try block here. The real handlers are set aside for the test.
- Fix: each handler gets its own guard. A handler that throws is logged with its class; the rest go on.

## paparazziretry

- Cause: RolePaparazzi.mFollowingSimId is cleared only when a follow ends by time or by a lot change.
- When: Both route failure exits and every cancel leave the id. SimulateRole then skips that Sim until the paparazzo has followed another celebrity; the role object is saved.
- Fix: the id is cleared, with EA's own `ResetSimToFollow`, when the paparazzo has no follow in its queue. That is the state EA itself has after a follow that ended well. `kPaparazziFailedIdleTicks` ("waiting outside the house for the sim") shows that EA wants another try. While `paparazzicooldown` holds a celebrity, the id stays.

## paparazzicalled

- Cause: FollowCelebrity.Run reads kFollowCelebrityTimeRange in both branches.
- When: kFollowCelebrityTimeRangeIfCalled has a comment and shipped values and no reader.
- Fix: the time is drawn from `kFollowCelebrityTimeRangeIfCalled` at the first pass of a called follow.

## disgracesides

- Cause: CelebrityManager.TriggerDisgrace takes SimDescriptionB as the other Sim.
- When: With the celebrity on side B the test for the partner fails, so the partner loses liking too. Cheating also makes the celebrity jealous of itself.
- Fix: a wrapper around the installed method, EA's or simler90's. For that one call the star's relationships are handed out with the star on side A: a mirrored one is a short-lived copy that shares the liking and the romance of the real one. The method itself runs unchanged.

## autographrelease

- Cause: AutographSessionSituation.CleanUp releases the fans only when mAutographerArrived is set.
- When: Fans join as soon as they enter the range of the building, before the star. A route failure of the star ends the session with them in it.
- Fix: the arrival mark is set before `CleanUp`, so EA's own release code runs.

## autographfansonly

- Cause: AutographSessionSituation.OnConversationLeft takes every Sim the star talks to for a fan.
- When: The listener has no list test. Every served or refused fan is on the ignore list by then.
- Fix: a Sim who is on none of the three lists of the session is left alone.

## audiencehuman

- Cause: The Sim tests handed to RouteRandomNPCSimsHere have no species test, and three of them no age test.
- When: EA counts the Sim as one of those it wants without looking whether its queue took the order, so a place is lost even when it does not come.
- Fix: EA's test stays; pets, toddlers and babies are refused after it. Hooked where EA fetches Sims (lot and rabbit hole) and in the two tests for Sims who come by themselves.
- (1 Jan 2027, proven in game, run multi-02a) In the job "promote the new movie" children do not count either: the social "Promote Movie" is for teens and older, so a child held a place nobody could use. Auditions are not changed; EA takes only adults there by itself.

## filmextracount

- Cause: FilmCareerSituation adds the number it asked for, not the number sent, and subtracts for Sims it never sent.
- When: Too high: the job never asks again. Too low: it brings more Sims than the job needs.
- Fix: the job asks for the extras still needed, counts those really sent, and never goes below none.

## starmapsell

- Cause: MapToTheStars.Dispose reads the inventory owner as a Sim without a null test.
- When: The map view listener is removed after the line that throws, so the dead map stays on it.
- Fix: the map leaves such an inventory first, then EA's `Dispose` runs in full. The item component does the same step a moment later.

## brollyield

- Cause: Film.ShootBRoll.Run loops without a sleep when no place is found.
- When: The place search and a failed plan do not yield. The test task stands for the interaction: the hooks know it by its task.
- Fix: a pass that took no time sleeps one tick. After `kMaxTimePerShot` minutes without a shot the Sim gives up with a route failure.

## celebfriendreact

- Cause: Celebrity.GetChanceOfSimReacting sends friends, who fail the celebrity test, into the branch for base-game stars.
- When: EA takes friends out of the celebrity test, and the other branch gives them 80 percent, more than a stranger gets.
- Fix: no crowd reaction from friends and partners of a celebrity. Base-game stars without celebrity levels keep EA's reaction.

## freegifthome

- Cause: CelebrityManager.GiveFreeStuff uses LotHome without a null test, after the gift was made.
- When: The alarm goes on during a move and for a household without a lot. The object is left out of the world.
- Fix: no gift is rolled while the Sim has no home lot. EA's code fails there after the object was made, so no gift is lost.

## gossipnotrait

- Cause: CelebrityManager.TryLearnTrait counts the list before its null test, and FindRandomTraitToLearn answers null when there is none.
- When: The first test looks only at whether a trait can be learned at all, not at the intimacy the teller has.
- Fix: the search answers with an empty list while `TryLearnTrait` asks. Other callers still get null.

## Overlap

- `paparazzicooldown` (docs/648, on master) refuses a repeat follow for two hours and leaves the id set, which made `paparazziretry`'s bug more common. Its code needs no change: `paparazziretry` asks its cooldown first and clears the id afterwards. The order of merging does not matter.
- simler90's core mod (version 242) replaces `TriggerDisgrace`: it leaves out pets and toddlers and still takes side B. `disgracesides` works with it: that mod's method runs, and its own exceptions then look at the right Sim. It changes none of the other methods hooked here.
- `deflectcooldown`, `celebimpress`, `celebpickfilter`, `tripmergefields` and docs/701 change other methods of the same classes.

## Looked at and left alone

- `VaccinationSessionSituation`, `Gig` and `ShowStage` use the same fetch methods, so `audiencehuman` covers them.
- `DaycareWorkdaySituation`, `DaycareSituation`, `BirthdayParty` and `WeddingParty` loop over a list in `PostLoad` too. Their lists are made in the constructor or are covered by `postloadeach`.
- `DeflectScandal` leaves early without `EndCommodityUpdates`: `InteractionInstance.Cleanup` ends them.
- `SeedSpawnerRarity` reads an inventory owner as a Sim for mushrooms. A spawned mushroom goes to a Sim first, so the null case was not found.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `paparazziretry` and `audiencehuman` are SIMULATED: one direct call of EA's method.
`disgracesides` is SIMULATED too: one direct call of the installed `TriggerDisgrace`.
`audiencehuman` has ops childsetup and child (1 Jan 2027, proven in game, run multi-02a): EA's own movie job on a lot with a made townie child and, as control, an adult.

Save (2026-12-26): the pause of `brollyield` holds only the Sim and the time in its frame, so a save made in it can write the Sim's order.
