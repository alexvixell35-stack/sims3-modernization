# 12589. The list of objects in a room is kept until something changes (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2231a). Source `mods/ts3fixes/src/EnvListExact.cs` (the path of docs/274 section 11), check in `EnvListReuseChecks.cs`. No tuning file changes, nothing new in a save.
Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `envlistreuse` | on | 120747 would / 120748 lists reused / 120749 listed by the game and kept / 120750 verified / 120751 objects differed / 120752 errors |

## Cause

Every two game minutes `SimUpdate.CalculateSimEnvironmentScore` asks how nice the room of a Sim is. It lists the objects of the whole lot, twice, and keeps those of the room. With the counter of docs/12585 this was the largest single source of thrown-away memory in a 20 minute run in Bridgeport (about 420 of 3,190 MB).

## What was there

`envlistmemoexact` (docs/274 section 11) keeps the list, but only while the native order of the lot's objects is exactly the same. It ran on 2026-11-18 in three towns and passed (docs/data/results, `envlistexact-correct-1118-rc-1119a`; the registry row still said "not run"). It could use the kept list for a third of the checks: picking up a plate changes the order of the whole lot. Its speed was never validly measured and it stayed off.

## Fix

`envlistreuse` uses the same path without the order print. A list is thrown away when an object comes to, leaves or moves inside the room or lot, starts up or is destroyed. Only the order may differ from EA's; the score is a sum, and the order matters only for which of two Sims in the room is noticed first. Every 64th use is compared with a fresh list. If the objects differ, that lot goes back to EA's way for the session, and the played household everywhere.

## Test

`envlistreuse-force`: the check of up to 12 Sims indoors, 100 times each, time and memory a check, the objects of both lists; then 40 seconds of normal play and the counters.

## Result (solo-2231a, Bridgeport)

| | off | on |
|---|---|---|
| Sims indoors / objects a room | 12 / 14 | 12 / 24 |
| kept lists used, of 1,200 checks | 0 | 1,200 |
| lists with other objects than the game's | 0 | 0 |
| bytes a check | 1,843 | 0 |
| microseconds a check | 302 | 243 |
| 40 s of normal play: from the kept list / listed again | - | 50 / 30 (62 %) |

The two arms had different rooms, so the times are not a clean comparison. 24 kept lists were compared with a fresh one, none had other objects. Errors 0. The effect on a long run is not measured yet.
