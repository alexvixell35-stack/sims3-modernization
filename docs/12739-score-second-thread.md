# 12739. Two fixes that were not ready for the second thread (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-15a, multi-15b). Sources `VenueIntensity.cs`, `NearVenue.cs`, `AutShadow.cs` and `ScoreThread.cs` (shared), all in `mods/ts3fixes/src`. Checks in `ScoreThreadChecks.cs`. No tuning file changes, nothing new in a save.
Both are faults of our own code. Mutation run: skipped.

| Switch (both there before, both on) | New counters |
|---|---|
| `venueintensity` | 124380-124383: scores with the wrong column because the switch is off / answered right / errors / handed back to the game's thread; 124388: copies made |
| `nearvenue` | 124384-124387: scores on the second thread without the distance because the switch is off / multiplied there / errors / handed back |

## When this matters

`[AutShadow]` Mode=3 scores the trips of unseen townspeople on a second thread while the game goes on (docs/206). In upstream that scoring has slept since v0.3.7: the mod check takes two of our own fixes for a foreign mod (docs/12736, pull request #2468, switch `guardname`, off). So nothing of this happens in a normal build today. It is one condition for turning `guardname` on. In a build with many of our open fixes together the mod check calls itself faulty and is ignored, and the scoring runs already.

## What was wrong

- **`venueintensity`.** `MetaAutonomyTuning.GetIntensity` reads the big-city column in an ordinary town and the town column in a big city (docs/661 par. 3.2). Our hook exchanged the two fields of the shared tuning object for the length of the call. Two threads in it at once: the one that comes in reads exchanged values, and because a write of the game's thread wins over one of the second thread, the two could stay exchanged for the session. 25 of EA's 101 venue types have two values (restaurant 300 and 450, arcade 250 and 175). The hook also put a line in a list and in the log on the second thread.
- **`nearvenue`.** The factor for the distance needs the town's water map, which only the game's thread may ask. The second thread therefore handed back every community lot that wants an ordinary townsperson, and the game's thread scored it again. Nothing wrong came out, only the saving was lost. How much was not measured.

## The fix

- `venueintensity`: EA's own body runs, once, on a copy of the venue type's tuning with the right value in both columns. Hooks of other fixes on `GetIntensity` are not run a second time. EA's object is never written. The body reads only fields of its object and keeps no reference to it, so a copy gives the same answer. Copies are made on the game's thread: at the first call, and for all venue types of the world before a search goes to the second thread. A copy never changes once it is in the table and goes in with one store, so an interruption at any point leaves either the old or the new one. Each call compares all fields the body reads; when a mod has changed one, a new copy is made. On the second thread a missing or outdated copy hands the pair back.
- `nearvenue`: when the request is built, the game's thread works out the factor of each community lot in it. It asks the same function (`NvFactor`) that answers for the game's thread, so a lot that is exempt there is exempt here. The second thread multiplies. The formula and its inputs are unchanged. In a compare run the factors are worked out again at the cut, so both sides use the same moment. Only a lot that is not the one being scored is handed back.
- The factors are asked one venue type after the other, so the group of a type is built once per request. Scores asked on the game's thread still keep only the last 4 groups, as before.
- On the second thread both hooks read only what the game's thread has prepared. They read no table of switches and write only to that thread's own result. Every method they reach only there runs once on the game's thread when the scoring warms up, because a method met there for the first time makes the whole job give up (docs/206 par. 15).

Changed on the game's thread: nothing in the scores. New cost there: the factors for each request, also for lots that turn out not to want the Sim. Not measured.

## What has to change elsewhere

- **`nightlifestay` (pull request #1840, `NightTown.cs`).** `NtnWantHook.WantHook` hands back every lot with a score above 0, homes included, so with it on the saving stays lost. It should do so only where its rule can apply: a community lot and bed time for this Sim, the two tests already in `NtnStaysIn`. Better, as here: work out the answer on the game's thread when the request is built. The same lines sit at the top of its two other hooks.
- **`nearvenueplayer` (pull request #1841, `NearVenue.cs`, docs/11502).** It adds an exemption to `NvFactor`: a lot where a Sim of the active household is, or goes to, is never lowered. Nothing has to change there. The factors for the second thread come from `NvFactor` too, so the exemption holds on both threads once both are merged. Keep it in that function. Without it in the build, both threads lower such a lot, as the released code does. That pull request also keeps one list per venue type for the whole search, which spares the game's thread the lists built again.
- **`darkisnight` (pull request #2419, `NightLamps.cs`).** `SkyDark` may keep an answer it worked out on the second thread, where the time of sunset can be missing. Looked at closely: the worst case is "not dark yet" for one game minute in a winter dusk, which is what the game says without the fix. It should not store there; not urgent.
- Three open pull requests hook `GetIntensity` too (`TownScore.cs`, `VenueFit.cs`, `KnownPlaces.cs`). They ask for the second thread already and run around this hook, so nothing has to change there for this.
- The other hooks that docs/12736 names as open still need the same question. **`guardname` stays off.**

## Test

`venueintensity-check`, the older check, is kept. It now leaves the switch on, which is the default, and its texts name the copy.
`venueintensity-force`: every venue type, in an ordinary town and in a made-up big city, for one townsperson. EA's method asks the meta object in the middle whether the selected Sim is there. A stand-in makes a second call from that point, which stands for the other thread, and looks at the two fields. Both ways round. The answers are compared with EA's body on tunings of our own.
`nearvenue-force`: one townsperson and all community lots, EA's score against the score on the game's thread and on the second thread's way. The copies of `venueintensity` are made first, as before a real request, so the answer does not depend on what ran before.

What they show: the hooks' two ways give the same numbers, and nothing shared is changed in the middle of a call. What they do not show: two real threads. The game's script library has no threads, so the second thread's way runs on the game's thread. For that the run in docs/12736 is needed, with the wrong answers [107-109] at 0, 124381 and 124385 above 0, and 124383 and 124387 (also 1439) near 0. With `nightlifestay` in the build, lots are still handed back there.

## First run (1 Jan 2027, `multi-14a`): two checks that could not answer

- `venueintensity-force`: simler90's core mod is installed in the harness, and its `GetIntensity` already reads the right column (found for #1839, docs/11500). With the switch off the answers were right and the check said WRONG. It now asks the installed body first and says NOBUG for that arm. The code on main before #1839 exchanges the two columns around that body too, which makes the answer wrong; the copies used here hold the right value in both columns, so the answer is right with either body.
- `nearvenue-force`: none of the first 15 townspeople had two lots of one type that want him. It now looks at up to 80 and says how close it came.
- Second run (`multi-15a`): `venueintensity-force` passed (NOBUG with the switch off, FIXED on). `nearvenue-force` still found at most one lot that wanted the same Sim: a lot that wants less than one more Sim throws dice once a day. For the length of the command the check now makes every throw a yes and then puts the numbers back.

## Result (2027-01-01, run multi-15b (nearvenue) and multi-15a (venueintensity))

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `nearvenue` | The distance is missing in the scores the second thread would give: 4 of 4 lots wrong | All lots have the same number as on the game thread: 2 lowered, 2 raised, none handed back. A lot that is not the one being scored is handed back |
| `venueintensity` | simler90 core is installed in the test game and reads the right column by itself: nothing wrong to see (NOBUG) | 100 questions with a second call in the middle of each: all answers right, the two columns never seen exchanged and unchanged afterwards |

Forced: the second thread's way was asked on the game's thread; for the length of the command every lot's daily throw of the dice was a yes. Not shown: two real threads in it at once, and `venueintensity` in a game without simler90's core.
