# 8602. Karaoke machine, photo booth and DJ booth (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VenueMachines.cs`, checks in `VenueMachinesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `karaokepending` | on | 73060 / 73061 / 73062 | a karaoke machine is free again when no partner for a duet was found |
| `karaokeother` | on | 73063 / 73064 / 73065 | a karaoke order that never began does not silence the Sim who sings |
| `photoboothlock` | on | 73066 / 73067 / 73068 | a photo booth nobody uses does not stay locked |
| `photoboothother` | on | 73069 / 73070 / 73071 | a cancelled order for two does not unlock the booth others are in |
| `djgrooveodds` | on | 73072 / 73073 / 73074 | "Make it Groove" follows its tuned odds, and locked results do not come up |
| `djlastgenre` | on | 73075 / 73076 / 73077 | the last genre of the DJ booth plays its full loop |
| `djboothdance` | on | 73078 / 73079 / 73080 | "You should dance!" works at a DJ booth |

73081-73089 are spare.

## karaokepending

- Cause: "Sing with" marks the machine as pending before it looks for the partner, and gives up without taking the mark back when there is none.
- When: A Sim wants to sing a duet and everybody else at home sleeps, or the chosen Sim is gone: from then on nobody can sing at this machine, because every song needs the mark to be gone. The mark is saved.
- Fix: when no duet was arranged, the mark that this order had set is taken back. Marks in old saves are cleared ten sim-minutes after the load, if no Sim uses the machine or has an order for it.

## karaokeother

- Cause: Cleanup of both ways to sing stops the sound and empties the list of singers, whoever runs it, and it runs for orders that never began too.
- When: One Sim sings, a second one has "Sing" in the queue and it is cancelled or fails: the first goes on singing without music and voice. Players report karaoke machines that go silent while the Sims still move.
- Fix: an order that never began, of a Sim who is not among the singers, runs only the general part of Cleanup. The singers' own orders clean up as before.

## photoboothlock

- Cause: Take Photo locks the door before the walk to the booth, up to half an hour early, and only the normal end unlocks it.
- When: The Sim is reset on the way, or the game is saved and the action does not survive the load: nobody can use the booth until it is reset.
- Fix: an order that is cut off unlocks the door it had locked. Old saves: ten sim-minutes after the load an empty booth for which nobody has an order is unlocked.

## photoboothother

- Cause: Cleanup of the photo for two and of WooHoo unlocks the door without asking who locked it.
- When: Somebody is in the booth, a couple waits outside and gives up: the door opens and the next Sims walk in.
- Fix: the lock stays when somebody who has nothing to do with the cancelled order is at work in the booth.

## djgrooveodds

- Cause: the roll goes from 0 to the sum of the chances, but it is compared with each chance alone, and all that is left counts as the best result.
- When: With the shipped numbers a DJ of level 1 fails one time in three and gets the best result two times in three, although that one has the chance 0 below level 4. The two results in the middle hardly ever come up.
- Fix: the tuned weights are taken one after the other, so each result comes up as often as its weight says and one with the weight 0 never does. The numbers stay EA's.

## djlastgenre

- Cause: the test for a valid genre leaves out the last one, which then gets the 22 seconds meant for no genre.
- When: With the fourth genre the loops are replaced ten seconds before they are over.
- Fix: the last genre gets its own time from the same list.

## djboothdance

- Cause: the booth looks for a dance floor in itself, which gives nothing, and asks for a dance without a target. The other 14 objects one can dance at look for their own class.
- When: A Sim tells another one to dance while the booth plays: nothing happens.
- Fix: the dance is asked for with the booth itself.

## Overlap

- docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod.
- `djcleanup` does for the DJ booth what `karaokeother` does for karaoke; `karaokewatch` limits the watchers; the photo booth funds and session fixes swap `TakePhoto.Run` too, and the hooks stack.

## Looked at and left alone

- "Try for Baby" in the photo booth counts as WooHoo in a photo booth only for the Sim who asked. Low: it matters for one wish of the other Sim.
- `Whiteboard` and the box stall keep a flag after a reset in a similar way. Not traced here, follow-up. The Store pinball machines are covered by `pinballreset`.
- The independent experiment at the science station (`Science.cs`) compares its second chance without adding the first. The intent is not clear, so it stays.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
