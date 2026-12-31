# 12644. A stage crowd reacts one event late; the notice about a missing audience repeats (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2348a). Source `mods/ts3fixes/src/CrowdOnTime.cs`, checks in `CrowdOnTimeChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game (Showtime). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `crowdontime` | on | 121190-121193: stage events with a late crowd (off) / on time (on) / errors / update tasks started again |
| `gignoticeonce` | on | 121194-121196: notices shown again (off) / held back (on) / errors; 121197 spare |

## crowdontime

The drawn crowd in front of a stage gets a new reaction with each stage event. Every member waits up to a quarter of a Sim minute, so they do not all move at once. `CrowdMonsterBase.Update` runs every frame, but compares that moment with the time of the last stage event (`mTimeThatStateWasCued`), not with the time now. The moment is therefore never reached, and the reaction shows only when the next event pushes it out: the crowd cheers for the trick before.

The task that calls `Update` is made with the crowd and is not saved. After loading in the middle of a show it is missing, and nothing starts it again.

The fix: `Update` uses the time now. A stage event starts the task again when an active crowd has none, and stores its id in the game's own field, so the game stops it at the end of the show.

Not covered: after a load the crowd stands still until the next stage event.

## gignoticeonce

When more than half of the wanted audience cannot reach the gig, `Gig.OnAudienceRouteFail` shows a notice. It checks "more than half" for each guest, so every further guest brings the same notice again.

The fix: the notice comes when the half is passed. Later guests are counted and lose their greeting on the lot as before, without a notice.

## Test

`crowdontime-force` and `gignoticeonce-force`, both need Showtime.

- The crowd is a real one, placed on the home lot, and gets its events from the test. It had 34 members; `members: 0` is no result.
- The case after a load is only simulated: the test removes the task and empties its id. No real save and load is done.
- The gig is made without its constructor, so it is never scheduled. The guests' failures go through the game's own method.

## Result (2026-12-31, run solo-2348a)

Sunset Valley, simler90's core in the game, each switch off then on in one load, errors 0.

| Case | Off | On |
|---|---|---|
| Crowd of 34: members still waiting after their moment has passed | 34 | 0 |
| The crowd's task at the next stage event, when a load has lost it | missing | started again, once |
| The task at the end of the show | stopped | stopped |
| Notices after 4 / 5 / 8 of 8 guests who cannot come | 0 / 1 / 4 | 0 / 1 / 1 |

All 8 guests are counted and lose their greeting in both halves, as in the game. The stage events and the failed guests came from the test: no whole show was played and no save was loaded.
