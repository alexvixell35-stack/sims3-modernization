# 12281. Serenades that do not come about, and orders that wait at an instrument (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SerenadeEnd.cs`, checks in `SerenadeEndChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `serenadeinuse` | on | 116063 / 116064 / 116065 | a serenade that is cancelled or fails on the walk frees the instrument, also one stuck in a save |
| `serenadeputback` | on | 116066 / 116067 / 116068 | the instrument of a serenade goes back to its place, or into the pocket it came from |
| `tipjarqueued` | on | 116069 / 116070 / 116071 | cancelling a waiting order leaves the tip jar of the Sim who plays |

116072-116092 are spare.

## serenadeinuse

- Cause: at piano, keyboard, drums and a bass on a platform the Sim is put on the instrument's list of users before he walks to his place. When that walk fails or is cancelled, the serenade returns at once and nobody takes him off. EA's later exits do take him off. The list is saved with the object (docs/575 section 4), so the piano stays "in use" after a load too, and nobody can play it.
- Fix: when a serenade ends without success and the Sim is still on the list, he is taken off, as EA's later exits do it. Guitars are left out: they leave the list when they are put down or packed.
- In a save: after a load a Sim is taken off the list only when all of this holds: he exists, none of his orders (waiting, running, about to start, linked) is about this instrument, he does not sit on it, there is no jam session at it, and it is not being played. So a piano that somebody uses or walks to is never freed. Sims who are gone are handled by `uselistprune` already.

## serenadeputback

- Cause 1: EA puts the instrument away only at the regular end of a serenade. When the listener does not come, the order is cancelled while waiting, or the walk with the instrument fails, that step is left out: a guitar stays in the Sim's hand, a bass taken from its stand stays in his pocket.
- Cause 2: an ordinary song from the pocket marks the instrument "from the pocket", so it is packed again afterwards. The serenade never sets the mark: after a serenade that went well, an instrument from the pocket is left on the floor, also on other people's lots.
- Fix: the mark is set for a serenade from the pocket and cleared after it. When a serenade ends early, EA's own end runs once: the place holder goes, then EA's `DonePlaying` puts the instrument back in its old place, or in the pocket if it came from there. When there is no room at the old place, EA's own fallback decides.
- It never runs twice: EA's end clears the mark and the noted old place, and only an instrument whose mark or place is still there is put away. A guitar must also be in the Sim's hand. An instrument that stood on the floor never gets the mark, so it is not packed by us.
- The mark is saved with the instrument. A save in the middle of a serenade could bring it back without the serenade, and the next ordinary song on the floor would end in the pocket. So after a load the mark goes from every instrument that no Sim has in an order. This is upkeep and not counted. Without the package one such instrument can be packed once; EA then clears the mark itself.

## tipjarqueued

- Cause: tip jar, "plays for tips" and "is being played" belong to the instrument, not to the order. EA's clean-up of any order at the instrument destroys the jar and clears both, also for an order that never ran. When a waiting order at an instrument is cancelled, the tip jar of the Sim who plays disappears and nobody tips him any more.
- Fix: while EA cleans up such an order and another order of a Sim is playing the instrument, the jar is taken out of the way, and jar and marks are put back afterwards. The player's count of tips is not started again. When the performance itself ends in that clean-up, the jar goes as in the game.

## Overlap

- PR #1888 (`serenadenoise`, docs/12211) hooks the clean-up of the same serenade, this branch its run and the queue's clean-up. Different methods, so the order of loading does not matter: our early end runs first, in the serenade itself, then the clean-up. An early end has started no noise, so `serenadenoise` finds nothing to do there. #1888 before its commit of 2026-12-23 stopped the noise for a waiting order too; both branches now leave the Sim who plays alone.
- PR #1708 (docs in its branch) hooks the sound event of the serenade and joining a jam session. No method is shared.
- simler90's core mod replaces the sound event of the serenade only.
- None of these combinations has been run together.

## Looked at and left alone

- Drums, keyboard and laser harp are played where they stand, so there is nothing to put back.
- Laser harp: a serenade that fails after the harp was started leaves its lasers on. Not built: there is no sure sign that EA's end has run already.
- `PlayInstrument.DoPlayInstrument` clears the whole list of users when its walk fails, also of others. Lead, not built.
- Pool table: the clean-up of an order that never ran may end the game of others. Lead, not checked to the end.
- Store violin: its clean-up clears player and tip case of the violin in the same way. Lead, not built (PR #1719 hooks the same clean-up for the sound).
- "Fresh Clothing" starting again at full time stays as it is: a fix would shorten a good moodlet.
- Same pattern, already done elsewhere: DJ booth `djcleanup` (docs/561), bouquet `flowersinuse` (docs/575), graffiti `graffitiqueue` (docs/6903), broom arena `arenatipowner` (docs/6200).

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, act, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

| Repro | What it does |
|---|---|
| `serenadeinuse-force` | an NPC gets EA's serenade order at a real piano that hangs 40 m up, so the walk fails every time |
| `serenadeputback-force` | an NPC takes a guitar from its place outside his home and waits for a listener on another lot; the order is cancelled |
| `tipjarqueued-force` | SIMULATED, in one command: a first NPC counts as the player at a guitar (his order at the head of his queue, EA's guitar case and marks set by hand), the order of a second NPC at the same guitar is put on his list and EA's own queue cancels it. Nobody plays, and that people tip again is not shown |
| `serenadeinuse-saveload` | a failed serenade with the fix off, a real save, a load with the switch off (still in use), a load with it on (free) |

The waits between the steps (at most 60 and 120 seconds until he holds the guitar, then 25), the 40 metres and the half metre that counts as "back in its place" are our own numbers, guessed and not measured. That the
piano up there survives the save is a guess too. Not covered by a repro: the pocket part of `serenadeputback`, the bass, and the clearing of the mark after a load.

Room for big objects and test Sims: agent file `FreeSpot.cs` (up to 40 places per lot, our number); moved Sims go back with op undo.
