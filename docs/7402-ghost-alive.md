# 7402. Playable ghosts are not dead (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GhostAlive.cs`, checks in `GhostAliveChecks.cs`. Each swap goes in, with
an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `oppghosttarget` | `kOppGhostTarget` | on (EA bug fix) | 63060 / 63061 / 63062 |
| `ghostplayableaway` | `kGhostPlayableAway` | on (EA bug fix) | 63063 / 63064 / 63065 |
| `ghostanniversary` | `kGhostAnniversary` | on (EA bug fix) | 63066 / 63067 / 63068 |
| `ghostlookats` | `kGhostLookAts` | on (EA bug fix) | 63069 / 63070 / 63071 |
| `ghostinvest` | `kGhostInvest` | on (EA bug fix) | 63072 / 63073 / 63074 |
| `ghostromance` | `kGhostRomance` | on (EA bug fix) | 63075 / 63076 / 63077 |
| `ghostplaydate` | `kGhostPlayDate` | on (EA bug fix) | 63078 / 63079 / 63080 |
| `ghostnpcparty` | `kGhostNpcParty` | on (EA bug fix) | 63081 / 63082 / 63083 |
| `ghostwork` | `kGhostWork` | on (EA bug fix) | 63084 / 63085 / 63086 |
| `ghosturnkeep` | `kGhostUrnKeep` | on (EA bug fix) | 63087 / 63088 / 63089 |

63090-63099 are spare. All code claims below are [verified, decompiled and shipped tuning].

## Cause

A playable ghost has a death type, so `SimDescription.IsDead` is true for it. In about 75 places EA asks "dead **and not** a playable ghost". The
places below ask only the first half.

| Switch | Where | Effect |
|---|---|---|
| `oppghosttarget` | `Opportunity.IsTargetDeleted` | EA picks playable ghosts as targets on purpose, then removes the opportunity at the next update: "cannot be completed". |
| `ghostplayableaway` | `SimDescription.IsPlayableGhost` | Reads the household through the Sim object. A ghost at boarding school, on a trip or during a world load counts as dead: no phone, removed as a co-worker, wishes about it thrown away, and its life events are deleted after 14 days. |
| `ghostanniversary` | `WeddingAnniversary.CheckForWeddingAnniversary` | No notice, moodlet or wish event for a couple with a ghost. |
| `ghostlookats` | `LookAtManager.ProcessEnvironmentLookAts`, `ReactToSim` | The ghost never looks around. Nobody waves at it, glares or pines. |
| `ghostinvest` | `RabbitHole.InvestInRabbithole` | No investing and no buying out. A household of one ghost has no real estate. |
| `ghostromance` | `PromSituation.GetPromDate`, `AttractionNPCBehaviorController.IsValidRelationship`, `CanWriteLetterTo` (mailbox), `GetPotentialLovers` in `BoxOfMystery` and `UnderwaterCave` | The prom date is ignored, admirers never call or send gifts, no love letters, and the ghost is missing in two WooHoo lists. The other spots only ask `CanGetRomantic`, which allows ghosts. |
| `ghostplaydate` | `PlayDateManager.OnDailyPlayDateCheckAlarm` (five tests) | No play dates for ghost children or for children of a ghost parent. |
| `ghostnpcparty` | `NpcParty.RemoveInvalidHosts`, `NpcGuestTest` | Ghost townies never host or attend. `HouseParty` has the exception. |
| `ghostwork` | `LawEnforcement.HasValidPartner`, `GenericPerformanceObject.CheckIfLost` | A ghost police partner is replaced every day. A ghost magician's lost box is not given back. |
| `ghosturnkeep` | `Urnstone.GhostToPlayableGhost`, `ReturnToGrave.RunFromInventory` | A failed add to the inventory is ignored. When the urn finds no spot on the way back to the grave it is destroyed, but the ghost stays. Without the urn there is no age-up, no grave and no resurrection. |

## Fix

For the first nine, EA's own method does the work, so all its other conditions stay. Where it says no, it is asked again while the ghost's death type
reads "none", and the second answer counts. The death type is back before the hook returns, also after an error. The questions do not sleep. The
play date alarm ends in a phone call, so there the death type is back before the call is placed. A wave may start an overlay animation; if that
takes a moment, the only effect is that the ghost reads as living for that moment.

Who counts as a playable ghost is EA's rule: a ghost, in a household that is not the service household, and selectable. Ghosts from graves never pass.

- `oppghosttarget`: a target that really dies or goes is still marked by EA's own listeners (`mbTargetDeleted`), and that is respected.
- `ghostplayableaway`: with no Sim object, the same rule is read from the description, which holds the same household.
- `ghosturnkeep`: an urn that landed nowhere goes to the ghost's inventory or the family inventory. A destroyed one is made anew with EA's
  `SimToPlayableGhost`, with the old epitaph.

EA's content works for ghosts in all these places: same animation rig, and the texts name the Sim only.

## Read and not built

| Item | Reason |
|---|---|
| Rivals in chess, football, martial arts and other tournaments (`TournamentManagement`, `Athletic`, `MartialArts`, `LogicSkill`) | Another Sim is picked. Nothing is lost. |
| `MidlifeCrisisManager` counts a ghost parent as a death in the family | The parent did die. |
| Groups and dates with an NPC ghost (`SocialTest.TestLetsStartGroup`, `GroupingSituation.CanStartGroupingSituation`) | EA names NPC ghosts there. A choice, not a gap. |
| Moving to another world leaves ghosts behind (`MovingWorldsModel`) | EA excludes ghosts by name, next to the test for the dead. World moves are travel code and were left alone. |
| Roles, services, passport, professors, fire victims, sickness, tanning, school and career photos, cane, backpack | EA excludes ghosts by name or for their looks. |
| `GenieLamp.ReturnToLamp` for a genie whose summoner is a ghost | Anybody may send her back. Harmless. |
| Ghosts in `BrainEnhancingMachinePro` and `StasisChamber` | Store objects, out of scope. |
| All one-line "is this Sim dead or a ghost" tests (475 lines, 377 without the exception and outside the UI and Create a Sim) | A script listed them with the line that follows, and all were read that way. About 25 looked odd and were opened. New: `CheckIfLost`. |

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the urn is in an inventory (or
stands in the world), and for the anniversary, look-ats, play dates and the lost box that the ghost reads as living while EA's method runs.
The other switches change an answer only.

## Works with

- `ghostreturnalarm` (docs/5800) also swaps `GhostToPlayableGhost`, `attractionalarm` (`RelAlarmGuard.cs`) swaps `IsValidRelationship`, and `playdatepair`
  (docs/2046) swaps the play date alarm. The swaps chain, in any order.
- simler90's core mod (version 242) has its own bodies for `PlayDateManager.OnDailyPlayDateCheckAlarm`, `CanWriteLetterTo` and
  `AttractionNPCBehaviorController.IsValidRelationship`. All three still ask `IsDead`, so the fix works on them too.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force`. An NPC is marked as a playable ghost for the test. Each step
asks EA's method first with the Sim alive, and stops when that already says no. Not forced: four of the five places of `ghostromance`, NPC party
hosts, waves, the lost box, and the failed placement of an urn. Their counters show them in normal play.

Repro built, not yet run in game.

Load of 2026-12-22: nine switches BROKEN off and FIXED on. `ghostlookats` has no verdict: its mark (`mCurrentObjectIsInvalid`) is set again by EA
whenever nothing is looked at yet, so living Sims failed too. The step now uses the current look-at, which the end of EA's pass always replaces, and
takes the first NPC for whom that works alive. `ghosturnkeep`: when the urn is gone, the new one is now read from the ghost's inventory.
`FindGhostsGrave` does not list an object before the next script tick, so this path counted an error and lost the epitaph [inferred from `ghostlife`].
