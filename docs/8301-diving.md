# 8301. Diving, caves, sharks and the Kraken (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DiveFixes.cs`, checks in `DiveFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `surfacefallback` | on | 70030 / 70031 / 70032 | a diver always finds a way up; a dive that cannot begin says so |
| `cavetunnelblocked` | on | 70033 / 70034 / 70035 | "the tunnel is blocked" is not followed by a trip that never happened |
| `krakencooldownlate` | on | 70036 / 70037 / 70038 | "Release the Kraken" has its cooldown also when the boat had to be moved first |
| `sharkcallbackleak` | on | 70039 / 70040 / 70041 | a shark whose attack route failed no longer listens to every route plan of the game |

70042-70059 are spare.

## surfacefallback

- Cause: EndScubaDive and ScubaDive end at once, with no sign, when the search finds no free spot.
- When: For a Sim out of air "Return to Surface" is the only way up. It ends silently, the next try comes later, and the air timer goes on. The Grim Reaper uses the same search to come up, and his fallback reads the home of a Sim who has none.
- Fix: a Sim who is under water and looks for a spot at the surface gets his own place there when the search fails; EA's way up then runs as always. When a dive ordered for a Sim the player controls cannot begin, the Sim shows the "cannot get there" thought. Searches for other places keep EA's answer.

## cavetunnelblocked

- Cause: two of the three failure exits of AttemptToWarpDestinations keep the far end, and Explore.Run reads a far end as a finished trip.
- When: Two Sims explore linked caves at the same time: one gets "the tunnel is blocked" and then "you travelled to ...", and has not moved. When the far end is a marker at the surface, the Sim is thrown out of the dive at the old cave.
- Fix: when EA answers that the tunnel is blocked, the far end is forgotten and the Sim is taken off the far cave's waiting list. EA's normal "stayed here" path then runs with one notice.

## krakencooldownlate

- Cause: the release reads the result right after the call; when the boat has to be moved, the attack comes later.
- When: Near other boats or in tight water the interaction ends as failed, the attack still comes, and no 12-hour wait begins: boat after boat can be sunk. When the move fails, the hidden Kraken object is never removed.
- Fix: the release is remembered until the boat has been moved; when the attack then succeeds, EA's own cooldown is set for the Sim who called it. When the move fails, nothing is set and the unused Kraken object is destroyed. A release that still waits is forgotten when the world is left, so it cannot reach another save (read in the code, not tried in the game).

Forced repro `krakencooldownlate-force`, simulated: a boat without a driver, the fix's note of the release, and EA's own `DoKrakenAttack`. The
first form needed an NPC at the wheel and stopped there in the game (r43-ip21); the new form has not run. It does not cover the note taken on
EA's `Run` or a move that fails.

## sharkcallbackleak

- Cause: the attack hooks itself into Route.PostPlanCallback before its route and leaves before the line that takes it out when the route fails.
- When: Each failed attack leaves a callback that keeps the shark in memory and is called after every route plan of every Sim until the game is closed.
- Fix: after the attack state has run, its own callback is taken out if it is still there.

## Overlap

- `krakenfriendsailor` wraps `KrakenAttackOneShot`; this branch does not touch that method. simler90's core mod changes `KrakenManager.KrakenAttackEndAlarmCallback`, `UnderwaterCave.TentacleWaveCallback` and `TentacleWaveUpdate` (docs/data/mod-method-diff.csv), none of which is swapped here.
- `cavetentacle` (#1221) also swaps `AttemptToWarpDestinations`; the two swaps stack. It deals with a declined trip (true, no far end), this one with a blocked tunnel (false, far end kept).
- `cavesurfaceshow` (#1220) deals with a Sim who stays hidden, `gaspsurface` (#1369) shortens the wait before the way up. They work together with these.

## Looked at and left alone

- The Kraken check every 30 sim-minutes (a lead: it builds the island list before it needs it, and its boat list keeps destroyed boats): the cost is a few microseconds twice per sim-hour and the list is emptied by every attack. Not worth a copy of EA's method.
- The hidden jig that EA leaves when the first search for an attack spot fails: nothing outside EA's method holds it, so only a copy of that method could remove it.
- `MarineLifeStateWander`, `Investigate` and `FinalInvestigate` take their callback out on every exit; `HorseJump` and `TrainingPosts` do so in Cleanup.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
