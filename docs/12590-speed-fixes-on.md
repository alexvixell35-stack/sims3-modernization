# 12590. Speed fixes that waited to be measured are on (2026-12-28)

Status: defaults changed, shared test PASS 2026-12-28 (solo-2232a, Bridgeport). Check in `mods/ts3fixes/src/SpeedOnChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

## Why

The code of these fixes is in the build since October to December, with the default off "until measured". Most have a check of their own that asks the game too and counts differences. Several were tested then; the registry rows did not always say so.

## Now on

| Switch | What it saves | Docs | Tests before |
|---|---|---|---|
| `agingscan` | a search of the town for birthday cakes at each question whether someone is about to age | 746 | none |
| `autroommemo` | the same "may this Sim enter this room" within one choice of what to do | 97 | none |
| `buffremovenoop` | taking away a moodlet that is not there | 95 | none |
| `permamemo` | whether a moodlet is a lasting one | 245 | none |
| `catnamecache` | the name of a catalog product | 96 | none |
| `caneearly` | looking for a cane in the inventory for walks that never need one | 74 | none |
| `decaymemo` | how fast a need falls, for Sims without a reward moodlet | 275 | 2026-11-18/19: one PASS in Isla Paradiso; in Bridgeport one PASS and one run in which the game ended, cause not found |
| `zdemptyout` | two look-ups in an empty table at every need update | 275 | 2026-11-18/19 PASS in two towns, about 509,000 look-ups in 10 minutes, all of them in an empty table |
| `seasonmarkercache` | a search of the town at the removal of each object | 74 | 2026-10-24 PASS |
| `disposespread` | Sims and cars that leave the world go one a tick | 74 | 2026-10-24 PASS |
| `farthestsorted` | plans to every lot to find the farthest | 141 | 2026-10-22, forced |
| `idlememo` | reach checks of Sims who just planned a route from where they stand | 151 | 2026-10-22, forced |
| `carpetfailmemo` | a pet's search for a rug in a room without one | 960 | none |
| `reachmemofire` | plans to a fire that cannot be reached | 721 | the household part, same code, is proven |
| `deadrefexact` | five filter passes over all objects become one | 334 | selftests |
| `watchdogbusydefer` | a route plan that waits for the route worker | 662 | ran, no numbers |
| `safespotreuse` | a second search for a spot that was just found | 95 | 2026-10-18, no numbers |
| `hourlyspread` | our hourly passes run one a tick | 909 | none |
| `stcsocials` | two needless copies in the list of socials | 584 | none |
| `frontroomonce` | rooms counted twice in the walk to the front door | 737 | no case found |

## Stay off

| Switch | Why |
|---|---|
| `hoursmemo` | in the timing run of 2026-11-18 only 54,514 of 597,675 questions (9 %) were answered from memory |
| `routablecache` | keeps an answer for up to a day; it could hide a Sim who is really stuck (docs/184) |
| `reachcache` | 3 of 9 starts ended in a crash in the contributor's runs (docs/686) |
| `iafailmemo` | its answers count as failed routes for the stuck watchdog |
| `venuememo` | its hook makes the autonomy worker skip every lot (docs/122 section 14.24.7) |
| `spatialcache` | no gain (docs/20) |
| `legreplanskip` | never acted in its tests |
| `stuckcheckown`, `drivertaskasync`, `preplancb`, `replandefer`, `replanspread` | change the order of route plans |
| `envlistmemoexact` | `envlistreuse` (docs/12589) does the same and is used more often |
| `fglinbound` | needs a native part that is off |
| `cachedreflection` | saving and loading |

## Test

`speedon-live`: all of them off for a while of normal play, then on with their checks, fast play in Bridgeport. For each: how often it was used and how often its answer differed.

## Result (solo-2232a, Bridgeport, 25 s off, 150 s on at the fastest speed)

Off: none used. On: 13 of 20 used, no error, no crash.

| Switch | Used | Differed from the game's answer |
|---|---|---|
| `decaymemo` | 252,532 | 0 |
| `permamemo` | 249,127 | 0 |
| `autroommemo` | 238,061 | 0 |
| `zdemptyout` | 172,679 | 0 |
| `seasonmarkercache` | 868 | 0 |
| `stcsocials` | 105 | 0 |
| `safespotreuse` | 53 | 0 |
| `deadrefexact` | 15 | 0 |
| `catnamecache` | 11 | 0 |
| `caneearly` | 14,431 | has no comparison |
| `disposespread` | 349 | has no comparison (0 dropped) |
| `hourlyspread` | 20 | has no comparison |
| `frontroomonce` | 4 | has no comparison (0 errors) |

The checks compare a sample of the answers, not each one. Not used in this run, so not shown: `agingscan`, `buffremovenoop`, `farthestsorted`, `idlememo`, `carpetfailmemo`, `reachmemofire`, `watchdogbusydefer`. The time saved is not measured yet.

`buffremovenoop` cannot be used while `buffremovemerge` (docs/622, on) is on: that fix makes the same test earlier. It is only a fallback.
