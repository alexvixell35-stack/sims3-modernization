# 12470: six small slips of EA

Status 2026-12-25: decompiled and read, built, NOT RUN. Code: `mods/ts3fixes/src/SmallSlips.cs`. Each has its own switch, all ON. No tuning is changed, nothing of ours is saved, the player's orders are untouched. simler90's core changes none of the hooked methods.

| Switch | EA | Now |
|---|---|---|
| `promfirstkissboth` | After a first kiss at the prom only the teen the prom tells about gets the First Kiss moodlet. | The date gets it too. |
| `dishcharred` | The place to wash up is picked by "not broken" only. A burnt sink can win, although the dishes cannot be washed there. | Burnt sinks, dishwashers and synthesizers are skipped. |
| `chessnoopp` | The phone's test for inviting a chess opponent reads the opponent without asking whether there is one. | Nobody fits: the call is not offered. |
| `oneshotcry` | The Crying Baby moodlet goes at the next update while a toddler still cries after a fall, a fright or a stolen candy. | It stays while the toddler cries, or until its own time is up. |
| `brawlsoloreset` | A Sim who joined a bar brawl alone and is reset stays counted, and so does his noise. | He leaves the brawl, the noise goes down by one. |
| `weddingdaymood` | Party over without a wedding: the host gets Missed Wedding, a partner from another household keeps Wedding Day. | The partner gets Missed Wedding too. |

## Notes on each

- **promfirstkissboth** (`PromSituation.ExecuteEventForActor`): EA marks both as having had their first kiss, and the moodlet refuses a marked Sim, so no later kiss can make up for it. EA's seven other kisses give the moodlet to both. We take the mark off the date for the moment the moodlet is given. It holds for a played date as well. That it is a slip is our reading.
- **dishcharred** (`ServingContainer_CleanUp.CheckInUseAndRoutable`): the order's own test already refuses burnt ones, only the pick at the end does not. If only burnt ones are there, EA's route-failure branch runs and the dishes are put down.
- **chessnoopp** (`CallInviteOverChessOpponent.Definition.Test`): the soccer and sparring calls check this. #1772 covers only the end of the chess call. Not traced: whether the error costs one choice or the whole menu. It takes a town in which nobody fits, so it is rare.
- **oneshotcry** (`SimUpdate.CalculateSimEnvironmentScore`): EA's rule asks for a reason that counts for the lot or the room. Falls, frights and stolen candies count for neither. For the one call the toddler counts as crying for the room, and the mark is taken off again. A Sim at work with music on is left to EA, because there the method can wait and the mark could get into a save. Our hook goes around the one of `AutOffload.cs`, so its copy of the rule follows without a change there. EA gives the moodlet at half of the cry, so what is gained is at most the other half.
- **brawlsoloreset** (`BarBrawlSituation.JoinBrawl.Cleanup`): at the normal end EA has already forgotten the Sim's marker, so one that is still there means the fight was cut off. A reset in the few frames between the last blow and the count still leaves the noise. `barbrawlexit` (#1323) covers the pair who started the brawl, not those who joined.
- **weddingdaymood** (`WeddingParty.CleanUp`): only the couple of the host, as EA's. If the party is called off before its day, the partner's alarm for the mood is removed too.

## Looked at and left out

- Dance floor right at the music (`DanceFloor.cs`, missing `return`): already in #1708 as `dancefloornear`.
- Nobody boos an athlete whose Sim was made anew (`ProSports.SetLevel`): no way into it in normal play was found.
- Wet Sims drip from the arms twice, never from the legs: two classes with two methods each, not a small change, and only looks.

Counters (found while off / done / errors): 120171-120173 `promfirstkissboth`, 120174-120176 `dishcharred`, 120177-120179 `chessnoopp`, 120180-120182 `oneshotcry`, 120183-120185 `brawlsoloreset`, 120186-120188 `weddingdaymood`.

## Test

Queue `smallslips-1225`: `smallslips-kiss`, `-dish`, `-chess`, `-cry`, `-brawl`, `-wedding`. SIMULATED: EA's own method is called on a case made for the call, one command per arm, with a control in each. For `cry` another townie stands in for the toddler. Not covered: the prom, the kitchen fire, the brawl and the party as they happen in play.
