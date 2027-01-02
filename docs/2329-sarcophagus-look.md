# 2329. A tomb sarcophagus that can be looked into only once

Code: `mods/ts3fixes/src/SarcophagusLook.cs`. Switch `sarcophaguslook`, on by default. The fault is in the game's own code. The fix saves nothing.

"Look Inside" on a sarcophagus in a tomb is offered while its mark "looked in" is off. The first look sets the mark, and nothing ever takes it away.
The treasure is meant to come back, though:

- The treasure part of every sarcophagus and chest counts what it gave on this trip, and sets the count to 0 on the next arrival. A chest can then be
  opened again, a sarcophagus cannot. In Egypt 24 of the 30 tomb sarcophagi the test found hold such a treasure.
- A sarcophagus with a one-time treasure gives that one first, and so never gives the other.
- The last quest of the Necteaux line in France puts the recipe into a sarcophagus. Once a Sim has looked inside, the next family that takes the quest
  cannot finish it.

The fix offers "Look Inside" again while there is something to find: an object of a quest, or the treasure of this trip. The mark itself stays, because
Hide, Sleep and WooHoo in the sarcophagus need it. The look is the game's own and gives what is there.

## Limits

- A sarcophagus without a treasure stays closed after the first look, as before.
- A second look works a hidden switch of the sarcophagus again, as opening a chest again does.
- In a tomb in the home town the treasure comes back after a trip, like the one in a chest there.

## Test

`sarcophaguslook-force`, Steam 1.67, a trip from Bridgeport to Egypt, simler90's core and NRaas mods loaded, one start of the game.

| | off | on |
|---|---|---|
| a second look in the same visit (control) | not offered | not offered |
| the next trip, a treasure waits again | not offered | offered; the look gives one treasure, then not offered |
| a quest puts an object inside | not offered | offered |
| a sarcophagus without a treasure, looked into before (control) | not offered | not offered |

The Sim is put beside the sarcophagus, and the looks are real orders. For the next trip the test makes the call that the arrival makes.

Not run: the walk through a tomb, two whole trips, the Necteaux quest itself, China and France, EA 1.69.
