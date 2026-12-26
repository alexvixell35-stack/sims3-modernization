# 12377. Round the fire: dead bonfires, fire pit invitations, lost ghost stories, canopic jars (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BonfireSmall.cs`. The swaps always go in; the switches are read at each call. No tuning value changes and no number of our own. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `bonfirecold` | on | 118831 / 118832 / 118833 | a bonfire that was put out, reset or deleted stops warming |
| `firepitjoin` | on | 118834 / 118835 / 118836 | "Ask to join" at a lit fire pit gives marshmallows instead of a roast without food |
| `ghoststoryend` | on | 118837 / 118838 / 118839 | listeners of a ghost story whose teller is gone get free |
| `calljarsfree` | on | 118840 / 118841 / 118842 | calling a mummy works with six or more canopic jars |

118843-118860 are spare.

## bonfirecold

- Cause: lighting makes a broadcast that warms everybody near. Only the fire burning out by itself (`ReduceFireLevel`) ends it. "Put Out", the test tube that puts it out, a reset and deleting call `SetFireState(Out)`, which ends herb, alarms and effects but not the warmth.
- Player sees: Cozy Bonfire, drying mermaids and scared mummies beside dead wood, until the fire is lit again and burns out by itself. The broadcast is saved.
- Fix: before `SetFireState(Out)` the broadcast is ended as EA does it: `Dispose()`, field to null. `Dispose` also takes Cozy Bonfire from the Sims it had reached. Lit again, EA makes a new one because the field is null.
- At world load one look at every bonfire that is out, in the world and in the pockets of Sims in the world. A bonfire in a family inventory is not looked at.
- Not undone: a Drying Up or Scared moodlet a Sim already has runs its own time.

## firepitjoin

- Cause: EA tosses a coin between `Roast` and `PokeFire`, for guest and asker. `Roast` is made without chosen food and its Run returns false at once.
- Fix: the coin stays; in place of `Roast` comes EA's `RoastMarshmallow`, which makes its own marshmallows and destroys what is left, as when the player picks it. EA's test of that order is asked; where it says no the Sim pokes the fire.
- What changes for a Sim with raw food in his pocket: nothing, that roast failed too.
- **Not built: the unlit pit.** Both orders are refused there and that stays so. A group chat, the first idea, can't run: `Sim.GroupChat` refuses a Sim as his own target, an order that isn't autonomous, and an actor who doesn't stand. EA's own push of it after lighting the pit (`LightFirePit`) has the Sim himself as target, so by that test it never runs either.

## ghoststoryend

- Cause: a listener subscribes to the teller's "disperse" event only after the waiting time. If the teller is reset, dies or is deleted before that, the event is over and the listener loops without an end.
- Fix: when a listener subscribes and the teller isn't running that story any more, he gets `CanceledByScript`, the reason EA gives when a story is broken off. A listener on his way out asks for the audience of the teller; without a lot the teller has none, where EA's body would throw.
- The waiting time itself stays: he gets free when it is over, not in the moment the teller goes. EA's cancel is the same. A story that runs, and a normal cancel, are not touched.
- Not followed: whether EA's queue takes orders at a deleted Sim away earlier.

## calljarsfree

- The first idea was wrong: a missing jar takes nothing. `GetMummyIngredients` marks jars as in use only when it finds the fifth.
- The real fault: it returns all jars in the pocket. The order wants exactly five, so with six or more it ends without a word, and five jars stay marked as in use because its Cleanup frees them only at a count of five. After that the order is gone from the menu.
- Fix: with more than five, the five that were marked are returned. The order then runs, uses up those five, and an order broken off frees them.
- Jars already marked in an older save are not freed by this.

## Repros

Queue `bonfire-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Everything happens in one call with townies.

- `bonfirecold-force`: EA's steps of lighting and putting out on a made bonfire; reads whether the broadcast lives. The on arm first runs the look at world load on the bonfire the off arm left. Controls: burnt out by itself it is cold, lit again it is warm. Not shown: a moodlet, a mermaid, a save and load, reset and delete.
- `firepitjoin-force`: EA's step after sitting down, 20 times at a lit pit and 5 times at an unlit one. Control: poking the fire still comes up, no marshmallows at an unlit pit. Not shown: anybody sitting or roasting.
- `ghoststoryend-force`: a listener subscribes to a story that isn't running. Controls: at a running story he stays, EA's own end frees him. Not shown: a real story, a deleted teller.
- `calljarsfree-force`: six jars in a pocket, EA's step of the order. Controls: five give five, four take none. Not shown: the whole call and the mummy.
