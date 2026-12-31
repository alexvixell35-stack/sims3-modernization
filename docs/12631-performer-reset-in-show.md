# 12631. A performer reset during the show stays on the lot (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2336a). Source `mods/ts3fixes/src/PerformerStuck.cs`, check in `PerformerStuckChecks.cs`. No tuning file changes, nothing new in a save.
Bug of the game. Mutation run: skipped.

| Switch | Default | Counters (left standing / sent on his way / errors) |
|---|---|---|
| `performerstuck` | on | 121120-121122 |

## What happens

The show of a hired magician, singer, DJ or performance artist (`DoTrickSituation`, `DoSongSituation`, `DoDjSituation`, `DoPerformanceArtistSituation`) goes on only through the callbacks of its orders. When he is reset with such an order in the queue, `InteractionQueue.OnReset` stops it, the callback queues the next one, and after three rounds the last is thrown away without a callback. He has no order and no alarm left.

`PerformerSituation.TimeToGo`, the timer for the end of the show, only sets `NextState`. `DoSomething` is the only reader, and nothing calls it any more. He stays, cannot be talked to, is never paid, and no other performer of his kind comes. Dismissing him works.

How narrow it is: the order with the callback (`DoTrick`, `DoSong`, `DoPerformance`) only queues the act itself and is over at once; the walk to a new place (`StartShow`) takes longer. During the act the game has a 5-minute alarm running, and on a normal lot a reset leaves that alarm alone (docs/352), so the show goes on by itself. On the road the reset drops the alarm, and he is stuck from there too.

## The fix

Hook on `PerformerSituation.TimeToGo`, after the game's own body. If the show is still the state, no order of the show's priority or higher is queued (the game's own test in `DoSomething`) and the pause alarm (`mDelayHandle`) is not running, the situation gets `NextState`: `HangAroundBeforeLeaving`, then `LeaveLot`, which bills as always. If he is busy, the same look is taken again every 5 sim-minutes, at most 6 sim-hours, for a reset that comes after the timer.

Nothing is restarted or cancelled, and `mDelayHandle` is only read, as `serviceleave` (docs/564) expects. Performers of the Showtime careers do not use this situation; played Sims are left out.

Not covered: a performer whose timer had already run when the save was loaded.

## Result (2026-12-31, run solo-2336a)

Sunset Valley, simler90's core in the game, a performer hired and reset during the show, switch off then on in one load, errors 0.

| After the reset, at the end of the show | Off | On |
|---|---|---|
| The performer leaves | no | yes |
| Still in the show | yes | no |

The game picked another kind of performer in each half (a magician, then a singer). The reset was forced.
