# 2322. Three endings that stop half way

Code: `mods/ts3fixes/src/HalfEndings.cs`. Each part has its own switch, on by default. The faults are in the game's own code; simler90's core does
not repair them.

## `ghostjobreset`: a ghost hunter is reset during a Possessed Objects job

**What the player sees:** the possessed object keeps no menu, and the job does not count it as done.

**Cause:** the animation of a possessed object belongs to the hunter. A reset ends all animations of the Sim. When the object is freed,
`PossessedObjectInfo.Dispose` asks that animation for its exit and throws, before the interactions are given back and before the job forgets the object.

**Fix:** an animation that is no longer valid is dropped first. The rest of the game's code then runs as written.

## `weddingreactend`: guests react without end to a wedding that is over

**What the player sees:** after a cancelled wedding a guest cries or rages until the player stops it.

**Cause:** every guest gets a reaction without an end, and the wedding cancels the one that runs when it is over. A guest who was still busy has the
reaction waiting in the queue. It starts later, and nothing ends it.

**Fix:** when the cancelled wedding is over, reactions that still wait are taken out of the guests' queues.

## `studyclubtrophy`: no trophies for a teen whose first club is the Study Club

**What the player sees:** a played teen with the Study Club and, for example, the Music Club grows up and gets no trophy. With the clubs joined in the
other order the teen gets it.

**Cause:** at the birthday the game asks the first club without a recital for its reward and stops there. The reward of one teen club pays for all of
them, but the Study Club has no recital and so no reward.

**Fix:** if the birthday asks for no reward, the first club that has one is used.

## Test

`halfendings-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | switch off | switch on |
|---|---|---|
| menu entries of the freed object | 0 of 20 (stove), script error | 32 of 32 (fridge) |
| job still counts it as possessed | yes | no |
| guest 40 s after the cancelled wedding | still reacts | free |
| trophies with the Study Club first | 0 | 1 |
| trophies with the Music Club first | 1 | 1 |

The test makes the cases by hand: the object is possessed and freed by a call, the wedding is cancelled and over in the same moment, and the birthday is
the game's loop over the clubs, not a real birthday. Not tested: a whole ghost hunter job with its pay, a wedding party that the player cancels, and a
save that has a stuck object already.
