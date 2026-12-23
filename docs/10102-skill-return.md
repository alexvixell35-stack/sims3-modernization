# 10102. Ordered skill work goes on after a need (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SkillReturn.cs`, checks in `SkillReturnChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Ended order | Taken up as |
|---|---|
| paint, still life, portrait | EA's "Continue" on that easel |
| novel, comic, screenplay | EA's "Continue Writing", same computer |
| tend, water, weed, harvest, fertilize all, clear dead plants | the same order on the plant the Sim was at, else on the nearest free one that needs it |
| fish | fish at the same spot, with the bait used last |
| read | the same book, from the pocket or its shelf |
| practise writing, chess, a speech, martial arts, archery; play or learn an instrument; study from a textbook, computer or phone; homework; workout | the same order on the same thing |
| tricks, songs and acrobatics for tips, trick shots at the pool table for tips, snake charming for tips | the same order at the same place, as long as the Sim has not left the lot |

EA's own way back (`ConsiderReenqueing`) puts the same action back at once. That suits a short interruption, but not a need: the order would come back while the Sim is still hungry and be refused, and a book in the pocket fails its own test. So the order is given again later, through EA's own menu entries, tests and priorities. EA's way stays for the case it is used for.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `skillreturn` | on | 88040 / 88041 / 88042 | skill work the player ordered goes on after the Sim has looked after a need or was interrupted, as long as nothing else is queued |
| `baitremember` | on | 88043 / 88044 / 88045 | a Sim who runs out of bait remembers it, so "Fish" uses it again once there is new bait |

88046-88059 are spare.

## skillreturn

- Cause: at a low need EA ends almost every skill order (tuning flag stressExit) and forgets it. EA wrote a way back (`InteractionQueue.PrioritizeInteraction`, `ConsiderReenqueing`, the tuning flag `interruptible` on 245 orders), but only one jealous reaction uses it.
- When: A Sim paints, writes, gardens, fishes, studies or works out for the player. At hunger -62, bladder -80, energy -81 or fun -51 the work ends; the Sim eats and then does something else. For singers, acrobats and magicians of level 1 to 3 "perform for tips" is the main work, and it ends in the same way. The player gives the same order again, several times a day for each Sim.
- Fix: when such an order ends for a low need, the mood or an interruption, it is noted. After each later action of the Sim, when the queue is empty and no need is in EA's red range, the order is given again. It is an order of the player as before. The note is dropped when the player cancels the work or gives another order, when the Sim leaves the lot, and when the work is finished (canvas done, book read or outgrown, no plant left). The camera of a still life closed without a picture is the player's cancel too. A click on a need moodlet is not another order: it runs in its turn as today and the work goes on afterwards. An order that already waits behind the work counts as another order. While somebody else is at the easel or computer the Sim asks again after the next action. Nothing starts during a fire or a birth.

### Whose cancel (corrected 2026-12-23)

The first version took the exit reason `UserCanceled` for the player's cancel, but EA's own cancels leave the same reason. Now `PlayerClick.cs` (a file shared with other fixes, the same in every branch) notes which orders were clicked away in the queue on screen. A cancel that EA's queue marked on the order and that no click explains is an interruption, and the work goes on.

- An answered call: EA puts the answer next in the queue and cancels the first order in it with `CancelNthInteraction(0)`, not with `CancelAllInteractions`; the reason is the same `UserCanceled`. The answer carries no player flag, so after the call the work goes on, unless another order of the player waits.
- `CancelAllInteractions` is used by a meteor and, on the phone, only when somebody invited by text for WooHoo arrives. The work goes on after those too, on the same lot and when the Sim is fine.
- Lightning ends the work, as before: EA adds `CanceledByScript` there.
- `UserCanceled` on the Sim alone, without a mark on the order, is work that gave up by itself (the camera of a still life closed without a picture). It counts as the player's and nothing comes back.

## baitremember

- Cause: the order to fish looks for the bait of the last time and, when none is in the pocket, forgets which one it was.
- When: The Sim uses up the bait and fishes once without. New bait is bought, but "Fish" goes on without it until the bait is picked from the list again. A coin fished out of the wishing well has the same effect.
- Fix: the bait of the last time stays remembered when the Sim fishes without because none is left. Choosing to fish without bait still clears it.

## Overlap

- `DeQueue` is also swapped by `AutonomyInUseBlock.cs` (in main); the swaps stack.
- #1754 (`ordersfirst` and others) keeps the orders in the queue when an event would wipe them; it swaps other methods. Orders it keeps run first, and then nothing is taken up again, because they are the player's newer wish.
- `novelkeepcurrent` (docs/10101, own branch) is the other half for writers: a new "Start" never drops the open work. Each branch works alone.
- `jobcarryon` (docs/9203) does the same for the errands of a job and only acts for doctors, film stars and stylists with a job set up.
- `tendorder` and `forbiddenkeep` (docs/10100): the order taken up again is marked as part of a round when it starts on another plant, so it leaves the Forbidden Fruit alone.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace any of these methods.

## Looked at and left alone

- Free Will settings decide what the Sim does for the need, as before. With Free Will off he waits for the player, and an order such as "Have a quick meal" on the fridge is another order that ends the work; the click on the hunger moodlet is not.
- The note is not saved: after a load or a change of household the work is not taken up. The tone of a workout (for example "Don't break a sweat") starts at normal again.
- Repairs, cooking, cleaning and concerts: not skill practice, or with a run of their own.
- A click on a need moodlet waits for the current order to end, as today. EA's unused code would put it first; that changes a click players know.
- A finished painting that blocks the easel (lead B8): not built, by decision; see docs/10101.

## Needs of occults and robots (corrected 2026-12-22)

EA's stress test does not know thirst or hydration, so work could be taken up again by a vampire or a mermaid in the red. All fixes that let a Sim carry on now ask one shared helper, `UrgentNeeds.cs`: hunger, sleep and bladder, and what stands in their place, a vampire's thirst, a mermaid's hydration, an alien's
brain power, a Plumbot's battery and upkeep, a PlantSim's water, and a SimBot's short circuit. It uses EA's own moodlets and thresholds (shipped motive tuning: Hungry and Thirsty both begin at -36, the
stress limit for hunger is -62). The file is the same on every branch that has it (#1768, #1779, #1782, #1795), so they merge in any order. No switch and no counter of its own.

Two more kinds of work are taken up again: research at the alchemy station and spell practice. EA tunes research like the skills above (it may be interrupted, and ends for a need). A find, a failure or the end of
the practice time end it as before.

## Repros

`skillreturn-force` ends the order three times: for hunger, by EA's own `CancelNthInteraction(0)`, and by `UserCanceled` on the Sim alone, which must not bring it back. The player's click is checked only in the rule table, as the test Sim is an NPC.

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
