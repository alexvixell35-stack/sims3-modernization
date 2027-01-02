# 12806. A thing one needs is tried again when the way is free (2027-01-02)

Status: built from code. The first game run (multi-30a, 2 January 2027) ended at the set-up without a verdict; the check is repaired and not yet run again. Mutation run: skipped. Sources `mods/ts3fixes/src/CoolFree.cs`, `CoolFreeCore.cs`, checks in `CoolFreeChecks.cs`. A repair of our own `autonomyfailcooldown` and `objfailmemo`, not of a fault of the game. No tuning file changes, nothing new in a save, no household switch.

| Switch | Default | Counters |
|---|---|---|
| `coolfree` | on | 126290-126295: offers refused although the reason was gone (off) / let through (on) / errors / blocks noted with a known obstacle (both) / let through for a door (on) / for another room (on) |

## What happens

`autonomyfailcooldown`: when two walks of a Sim for the same order on the same thing fail within an hour, free will does not offer that order on it for two hours. This stops endless walks to a place nobody can reach. Only time, a success of that order or a new world ended it, and free will could no longer succeed.

Seen in the logs: Cheyenne could not get to the fridge because a dog lay there and lost `Fridge_Have` for two hours. Bramble failed twice at the hay from inside her stall and was outside while the block still ran. That either would have gone there earlier is not shown.

`objfailmemo`: two failed walks close the whole thing for an hour, so a toilet that could not be cleaned could not be used either.

How often (full logs since 20 December): 51 blocks on fridges, toilets, beds, hay, stalls and showers in 17 runs. 30 had a microwave in the way, which does not move by itself, so they were right. About 3 clearly name an animal's lying place or a stall. The two long town runs had none on such a thing.

## The fix

For things a Sim or animal needs (toilet, shower, bath, sink, fridge, bed, crib, high chair, potty, pet food, hay, trough, litter box, stall, pet bed, pet house) the block of `autonomyfailcooldown` keeps the obstacle and its place, the doors of the lot and the room of the Sim. When the offer is about to be refused, the block ends if

- the obstacle no longer exists or is more than half a metre from its place,
- a door of the lot was placed, removed, moved, locked or unlocked (or its lock was given to somebody else),
- the Sim is in another room or on another lot. This counts once; the block that follows a failed try is not ended by a room again.

The doors themselves are compared: id, place, lock, owner, one-way side. The game's own version number of the lot's door list only says when to look. It also counts up when a shower, bath or other private use starts or ends (`PrivacySituation` registers a room rule) and when a venue opens or closes; that alone ends no block.

The obstacle is the one of the last failed plan of the order. If a later plan of the same order fails at a wall, the earlier passer-by is not taken as the reason.

Then one try is free. If it fails within an hour, the full two hours start again. The block on every target (three different targets failed) is handled the same way. Entering build/buy drops all blocks of `autonomyfailcooldown`, for every kind of thing.

`objfailmemo`, for every object: the block ends for one try when the obstacle is gone or has moved. On a thing one needs, two failures of the same kind of order refuse only that kind.

Unchanged: the numbers of both fixes, talks, lots and ground, locked doors, and every order of the player.

## Not covered

- A stall gate that opens while the animal stays inside: the game counts no version for it. Leaving the stall counts as another room only where the stall is a room of its own or stands in one.
- A wall or a missing place as the reason: only doors, build/buy and the room end such a block.
- An obstacle that keeps moving and keeps blocking gives one failed walk per move.
- A venue that opens, or a bathroom that becomes free, ends no block by itself.
- Names added to or taken off a door's list without a new lock are seen only at the next change on the lot.
- `objfailmemo` does not follow doors here; docs/12249 (another branch) does that.

## Test

`coolfree-force`, any world. A Sim with a full bladder, a real toilet and a chair as obstacle; EA's own scoring call is asked. Off: refused after every change, BROKEN. On: free after every change and refused again after one more failure, FIXED. The door step locks a real door of the lot for the played family and puts it back; without a lot that has an unlocked door and room for toilet and chair the answer is SETUP. Refused in both arms: a block on a Sim, EA's call for a starting shower (before and after the door step), an order whose last plan failed at a wall, a block made after build/buy. Simulated: the failed walks are entered by hand, the other room is a changed number, the build/buy enter is the counter alone. The way from a real failed walk into the note is checked only in the source (`tools/selftest/autonomyfailcooldown`); counter 126293 shows it in natural play.

Run multi-30a: "no toilet placed". The check took the played family, which was Bunch, not the test family Vale that the test makes: the log names Bunch as active right before the answer. Its one search for a spot started from a grown Bunch Sim and found none. Why the game's search found none is not known. The home of the Vale family had nothing to do with it.

The check now takes Ada Vale and her home (the played family only if there is no test family with a home, and the answer says which). She leaves her group, is set down at home if she is out, and must stand still. Free will of the whole family is held until the end. `bathroomwait` serves only the played family, so it sends nobody to her test toilet. The check looks beside her, in the yard and in the house, then on the largest public lots with an unlocked door, each time first by the usual rules and then by looser ones (nobody walks to the toilet here). Her old blocks are dropped first. A place counts only when free will wants the toilet there, also with the door locked for the Sim's own family.

A round in which she changed rooms, somebody used the toilet or stood in its line, or the toilet was not wanted without a block is done again, at most three times; after that the answer is SETUP. The answers name family, lot, places, what was tried and who used the toilet.
