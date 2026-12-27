# 12568. Honey one step too low, and three empty speech bubbles (2026-12-27)

Status: proven in game 2026-12-27 (forced tests, Sunset Valley, one run each, simler90's core in the game). Source `mods/ts3fixes/src/TableSlips.cs`, checks in `TableSlipsChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] (`BeekeepingBox.ProduceHoney`, `ThoughtBalloonManager`, `Sim.CreateBalloon`); the tables were read from the installed `GameplayData.package`. simler90's core does not touch them. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `honeyquality` | on | 120582 / 120583 / 120584 | honey gets the quality the bees earned |
| `balloonnames` | on | 120585 / 120586 / 120587 | three conversations get the picture EA drew for them |

## Cause

- `ProduceHoney` looks for the first level in `kHappinessLevelsForHoneyQualities` that the bees do not reach and makes a jar of quality `i + 1`. Quality 1 is Horrifying. EA's list has nine levels (12.5 to 97) and its comment says "Anything below the first index is Putrid", which is quality 2. The list in the code has ten levels, the shipped one lost the first. So every jar below Perfect is one step too low, and Outstanding (10) can not come at all.
- The pictures of a conversation are found by its name. Three rows are misspelled, so the bubble is empty:

| Conversation | Name in the table |
|---|---|
| Complain About Roommate | Complain about Roommate |
| Dare To Rant About Death | Dare Sim To Rant About Death |
| Servo Cheer Up | Servo Cheep Up |

## Fix

- `honeyquality`: a level 0 goes in front of EA's nine. The bees are never below 0, so the first quality is Putrid, as the comment says, and the last before Perfect is Outstanding. A list of any other length (a tuning mod) is left alone.
- `balloonnames`: the right name gets the same list of pictures. A name that is there already is left alone.
- Both tables change in memory only, at start and again after a world load. No EA method is replaced. The counters count these changes, not jars or bubbles.

## Not covered

- Jars made before keep their quality.

## Test

- `honeyquality-force`: EA's `ProduceHoney` fills a bee box that is never placed. Off: 92 happy gives Excellent and 30 happy gives Foul, `verdict: BROKEN`. On: Outstanding and Bad, `verdict: FIXED`. Control: 99 happy gives Perfect in both arms.
- `balloonnames-force`: EA's `Sim.CreateBalloon` for the three conversations. Off: no picture, `verdict: BROKEN`. On: three pictures, `verdict: FIXED`. Control: a conversation whose name is right.
