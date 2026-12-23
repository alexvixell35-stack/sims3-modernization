# 12191. Repairs at home (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HomeRepairs.cs`, checks in `HomeRepairsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The Electrician reward.** The shipped English text of the reward says that such a Sim "will never be electrocuted by an electrical object again". EA's own test for a shock keeps this promise and spares pregnant Sims too. It is the repair that asks for the moodlet before that test.

**Bonehilda.** The shipped tuning gives her motive on all six objects, and her situation is the only user of that motive. The tests of 19 other repair actions name her.

**The Handy trait.** The trait has a motive of its own, and the shipped tuning advertises it on the repair actions. No action whose test refuses every own choice of a Handy Sim can use it.

**What a computer asks more of own choices.** EA's test hands "own choice" on to the check whether the computer can be used. That check refuses two things more, both only for a laptop in the Sim's own pocket: a home where the Sim was not let in, and a night club. `handyself` acts only when the Sim and the object are both at his own home, so neither can be the case.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `electricianshock` | on | 112900 / 112901 / 112902 | a singed Sim with the Electrician reward, or a pregnant one, repairs without a second shock |
| `bonerepair` | on | 112903 / 112904 / 112905 | Bonehilda repairs the TV, stereo, wall speaker, jukebox, teleporter and research station too |
| `troughleak` | on | 112906 / 112907 / 112908 | the leak of a failed water trough upgrade ends with EA's own maximum of puddles |
| `botrepaironce` | on | 112909 / 112910 / 112911 | a HandiBot's repair counts once |
| `handyself` | on | 112912 / 112913 / 112914 | Sims with the Handy trait repair broken objects at home by themselves, as EA's tuning says |

112915-112929 are spare.

## electricianshock

- Cause: the test for a shock spares pregnant Sims and those with the Electrician reward, but the repair asks for the Singed moodlet first and never gets to that test. The reward text promises that such a Sim is never electrocuted by an electrical object again.
- When: A Sim is singed, for example by an upgrade or before the reward was reached, and repairs an electrical object while the moodlet lasts.
- Fix: after EA's repair start said "shock", the answer is turned to "no shock" when the object is electrical, the Sim has the Singed moodlet, and he is pregnant or has the electrical repairs the reward needs. EA's start does the same work whatever the answer is, so nothing has to be made good. For all other Sims a singed repair ends in a shock as before.

## bonerepair

- Cause: the repair tests of six objects let only service Sims and charmed Sims start on their own. The other 19 name Bonehilda too, and she is not a service Sim. EA's tuning gives her the motive to repair all six.
- When: Bonehilda's coffin is in the house and one of the six objects breaks: she walks past it.
- Fix: for Bonehilda, EA's test of the six actions runs as it does for an order. All its other conditions stay.

## troughleak

- Cause: a failed Auto-Fill upgrade starts a leak that only a repair ends, and a trough is never broken, so it cannot be repaired. The leak is saved with the lot and makes a new puddle each time one is mopped or dries.
- When: Any failed Auto-Fill upgrade of a water trough (Pets).
- Fix: at each step of a trough's leak: when EA's maximum of puddles for this leak has been made, or the trough has the upgrade by now, the leak is ended with EA's own method. The puddles that lie there dry or are mopped as before. Leaks in old saves end at their next step. Leaks of all other objects end with the repair and are not touched.

## botrepaironce

- Cause: the repair action of the bots reports the finished repair twice. Each report sends the "repaired" event, plays the success sound, and with the Handy trait takes one break off the object's record.
- When: Every repair by a bot with the HandiBot chip (Into the Future).
- Fix: a report from a bot's repair action for an object that is whole already is dropped. The first report does everything EA wants. The Handiness count of the bot is made apart from the two and does not change.

## handyself

- Cause: the Handy trait gives the motive to repair and the shipped tuning advertises it on the repair actions, but the test of each action refuses every own choice that is not from a service Sim, a charmed Sim or Bonehilda. The motive can never lead to a repair.
- When: A Handy Sim at home with nothing to do and a broken object.
- Fix: when the object is broken and at the Sim's own home, the Sim is at home too, has the Handy trait and has no order from the player in his queue, EA's test runs as it does for an order. All its other conditions stay (skill for a hologram computer, free object and so on). How strongly the repair attracts him is EA's tuning, unchanged. Covers TV, stereo, wall speaker, jukebox, teleporter, research station, karaoke machine, electro dance sphere, brain enhancing machine, computer, fortune cookie maker, dishwasher, toilet, hot tub, all-in-one bathroom, sink, bathtub, shower, nectar maker, time machine, trash compactor and houseboat helm.

## Overlap

- simler90's core mod changes `ServoBotRepair.Run` (a cancelled repair), and `fix/futurebots1222` swaps the same method. `botrepaironce` therefore hooks the report itself, which neither of them touches.
- `upgradefailalarm` (docs/567) hooks the start and the result of an upgrade, not the leak. No method in common.
- None of the 25 hooked methods is in docs/data/mod-method-diff.csv (methods changed by simler90's core and other mods).

## Looked at and left alone

- `leaklot`: when an object that leaks gets another lot as its own, EA moves the leak's alarm to the new lot, but the list of leaks stays on the old one. The repair then finds no leak to end, and it goes on. Not built: it is not proven that a player can move a broken object to another lot in its broken state (through the family inventory, for example).
- Washing machine, vending machine, pinball machines, gumball machine and pet feeder: their tests never refuse a Sim's own choice. The routine machine allows it for played Sims already. The sleep pod of the future and the massage chair belong to store content.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

First run in game (2026-12-23): the test Sims of `botrepaironce-force` and `handyself-force` refused the Handy trait. The repros now make room for it (traits that exclude it go, then one more when all places are taken), name the reason if it is refused all the same, and put the traits back. In `handyself` the room is made before the control. Neither has a result with the switch on yet.
