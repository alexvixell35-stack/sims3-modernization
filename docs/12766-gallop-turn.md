# 12766. A gallop that turns, and a moodlet click that is heard (2027-01-02)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/GallopTurn.cs` and `MoodletClick.cs`, checks in `GallopTurnChecks.cs`. No tuning file changes, nothing new in a save. The first is a fault of the game, the second of our own `autonomyfailcooldown`. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `gallopturn` | on | 125300-125304: calls that came back without a way or with a short one (off) / gallops with a shut leg that found another way (on) / errors / gallops where no further leg was found after a shut one; legs found before are kept (on) / longest stretch without a pause in such a call, in microseconds |
| `moodletclick` | on | 125310-125312: offers refused although the player asked (off) / let through (on) / errors |

## What happens

**A pause when a horse wants to gallop** (Pets). `GameObject.CreateRoamingPathInternal` puts a gallop together from legs, each planned into a cone ahead. When a leg fails, only two counters change: the same leg is planned again from the same place in the same direction, ten times in one go. In the logs these were always ten failures of 9 to 17 ms in one tick, a pause of about 0.17 s. The horse then gives up although other directions are free. The game's version for boats turns by 90 degrees after a failure. Running dogs and cats, wandering animals of the town and panicking Sims use the same method.

**A moodlet click that does nothing** (Pets). A click on a need moodlet searches twice for an animal. The second search alone looks at what the animal does by itself (graze, gallop, drink at the pond), and it carries the mark "autonomous". `autonomyfailcooldown` takes that for free will and refuses what failed twice within an hour, so the click can do nothing for up to two hours.

## The fix

- `gallopturn`: after a shut leg the cone is turned by 90 degrees, at most four tries in one gallop, one per tick where the caller may wait. Legs already found are kept. Near the edge of a lot the game mirrors a direction, so two turns can mean the same one: a direction that was shut is not planned again from the same place. With a first failure after k legs the game makes up to k + 10 plans; this never makes more, and with everything shut it makes at most 4. Until the first shut leg every step is the game's. Boats (they turn already), sharks and birds are left alone.
- `moodletclick`: nothing is refused in that second search. It is known by the search type `BuffAutoSolve` together with `mForceScoreSoloInteractions`, which only the click sets. The type alone is not enough: the game also uses it when any Sim in the town solves a need by itself, and there the cooldown is right.

Looked at for the same fault: `objfailmemo` and `reachcache` refuse only in the search type `Autonomy`. `poolfailmemo` and `puddlereach` concern human Sims, whose clicks carry the mark of the player.

Not covered: a gallop that runs off the lot before any leg was shut ends as before, also when it already had legs.

## Test

`gallopturn-force` and `moodletclick-force`, Sunset Valley, each with its own horse on a community lot. `gallopturn` makes the call of the gallop order with shorter legs, so that one ring of furniture shuts exactly one leg; it counts the plans and the longest stop. In the closed ring it also asks with legs long enough to cross the lot's edge, and compares the plans with the number of different directions; if no such length is found the line says "not judged". `moodletclick` makes the call of a clicked moodlet; the two failed walks are marks written by hand.
