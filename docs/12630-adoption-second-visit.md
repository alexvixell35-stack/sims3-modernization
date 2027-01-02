# 12630. The adoption worker never comes back (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2334d). Source `mods/ts3fixes/src/AdoptComeback.cs`, check in `AdoptComebackChecks.cs`. No tuning file changes, nothing new in a save (the game's own steps, callbacks and alarm).
Bug of the game. Mutation run: skipped.

| Switch | Default | Counters (visits given up / waits for the next / errors) |
|---|---|---|
| `adoptcomeback` | on | 121110-121112 |

## What happens

The worker drives to the home (`SocialWorkerAdoptionSituation.RouteToLot`). When she arrives and every adult has left, or something burns, `OnRoute` shows a notice, sends her away with `OnRouteAway` as callback (which starts `WaitToRoute`, the next try) and calls `Exit()` in the same breath. `Exit` clears the callback. The adoption is over, nothing says so. No fee is taken.

In a fire the step does not even stop there: it goes on and can open the choice of children. The pet adoption (`SocialWorkerPetAdoptionSituation`) drops the visit in the same way after a fire.

Even without the `Exit` the next try could not work: the drive away destroys the service car, and nothing makes a new one.

## The fix

The same notice and the same drive, without `Exit`. After the drive the worker is put out of sight off the lot, as the game does with a newly made service Sim, gets a new car, and the game's `WaitToRoute` starts. It tries again every half an hour as long as nobody is at home (the game's own rule, no limit there either) and ends when the household is no longer played.

Four methods are replaced: `OnRoute` and `OnRouteAway` of both adoptions. A full household, a household no longer played and every other case run the game's code. If the drive away fails and she is still on the lot, the visit ends as before.

Not covered: the same slip in `SocialWorkerPetPutUpSituation` (a pet given away whose home changed meanwhile).

## Together with `adoptexit` (docs/2093, #1185)

Both replace the child `OnRoute`, and the hook put on last is asked first. `adoptexit` handles a fire by itself: notice, drive away, `Exit()`, and nothing below it is asked. Put on after this fix it would end the adoption as the game does (found 2 January 2027 in the code with both merged).

So `ApplyAdoptComeback()` is called at the very end of `ApplyTuned`, below the `Alloc87Sync` line that new calls go above. In a build with both, this fix takes the fire first. What it refuses (full household, household not played, its switch off) still reaches `adoptexit`. Each works without the other. `adoptexit` alone keeps the picker shut in a fire, but its worker does not come back.

Repro `adoptcomeback-fire` shows the fire case, built from code, not run in the game. It clears the sky, polls the first visit (a fire lives 180 game minutes) and judges it at once; `burned when she came` is read when she is sent away. Its answer says whether `adoptexit` is in the build and whether this fix is asked first. The combined case needs a build with #2334 and #1185.

## Result (2026-12-31, run solo-2334d)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0.

| The adoption worker finds nobody at home | Off | On |
|---|---|---|
| The adoption | ends at once | she waits and drives there again |
| The family is home by then | nothing more happens | the game opens its window to choose a child |

The visit and its steps are the game's own; the family was moved away by the test. The test then cancelled the window, so no child was adopted. Not tested in game: a fire on the lot, and the adoption of a pet after a fire.
