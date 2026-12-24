# 12278: computer reports, overclocking and the store playpen

2026-12-23. [verified, decompiled] for the causes, [built, NOT RUN] for the fixes. Code: `mods/ts3fixes/src/ReportsPlaypen.cs`,
checks in `ReportsPlaypenChecks.cs`, forced repros in `mods/ts3agent/src/plugin/Handlers/ForceReportsPlaypenHandlers.cs`.

Six switches, all ON by default (EA bug fixes). Counters are would / fixed / errors. No tuning value changes.

| Switch | Counters | What it does |
|---|---|---|
| `overclockcancel` | 115973-115975 | a cancelled "Overclock" neither upgrades nor breaks the computer |
| `reportonce` | 115976-115978 | a report, story or review that is written already is not written and paid again by a second order |
| `reportcount` | 115979-115981 | a negative number of waiting stakeout reports in a save is set to 0 at load |
| `talkcastghost` | 115982-115984 | talk circles of a playpen nobody babbles in are ended, also the ones in a save |
| `penplayown` | 115985-115987 | a grown-up who stops playing at the playpen ends only the play of his own toddler |
| `laptopmouse` | 115988-115990 | the mouse goes back into the laptop after "Upgrade Graphics" |

`reportcount` and `talkcastghost` change what a save holds: the save test has to pass before a merge.

## Causes and fixes

### overclockcancel
`Computer.Overclock.Run` throws the dice after its loop without asking how the loop ended. A cancelled hour gives the same 25 %
break, 25 % nothing, 50 % upgrade as a full one. The sister `Sabotage` asks. EA's throw is in the middle of the method, so with the
switch on the hook runs its own copy of EA's steps, in EA's order and with EA's chances and texts; only the throw asks whether the
hour was finished. With the switch off EA's body runs.

### reportonce
What can be written is asked when the menu is made and not again when the order begins. Two orders for one waiting report are both
carried out: 250 Simoleons and 25 experience twice for a stakeout report, 20 performance twice for a bad review, the same for a
story about one Sim while another subject is left. The order now asks at its start and ends when nothing is left:
- stakeout report: no report waits any more (EA's own number);
- "Continue" or "Scrap" of a story or police report: none is begun;
- a new story or police report: the picked Sim is no longer on EA's list for that kind;
- review: this one is at 100 %.

This needs a computer that stands in the world when the second order is given: a desk computer, or a laptop already on a desk. With the
laptop still in the pocket EA drops the second order by itself: the first one puts the laptop on the desk, and an order whose target has
changed its inventory is no longer valid (`InteractionInstance.IsTargetValid`).

Two different reports ordered one after the other are both written and paid: the stakeout number is still 1 when the second begins,
the second Sim is still on the list, the second review is an entry of its own.

A refused order from the pocket has put the laptop on the desk already. EA marks a laptop for the way back only when the work
starts, so the fix sets the same mark; EA's clean-up then puts it back.

### reportcount
Only a stakeout adds to the number and only a written report takes from it, so below 0 is always a report too many. The next real
stakeout then brings it to 0 and its report is lost. At load every number below 0 becomes 0, in the current job and in jobs that were
quit. Numbers of 0 and more, the progress and everything else stay.

### talkcastghost
The circle that lets others react to a babbling toddler is saved with its lot. The playpen knows only one, and it has no clean-up when
the toddler is reset. `playpentalkcast` (docs/587) stops new ones from two toddlers; those in older saves stay for good. At load a
circle is ended only when all of this is true: its object is a store playpen, its reaction is EA's `LearnToTalkReaction`, and the
playpen does not know it or no toddler babbles there. A toddler who is reset while he babbles now ends his circle too.

### penplayown
The playpen has one "somebody plays" mark for both sides. The first grown-up who stops clears it, and both toddlers stop; the second
grown-up plays on with nobody. With the switch on a toddler plays as long as his own grown-up does: that one's current order names him
and he is in the toddler's use list, which EA fills at the start of the play and empties at its end. A third grown-up who only waits
for the toddler does not count; without that test the two would wait for each other. The hook lies on top of `penwait` / `penwaithh`
and passes the call on when no such grown-up is found.

### laptopmouse
Work at a laptop puts the mouse out. Five orders of this kind (Overclock, Sabotage, the unbreakable upgrade, Repair, Tinker) put it
back at the end, "Upgrade Graphics" does not. The hook does the same as those five after EA's body, when the work had begun. The game's
code can set the shape of an object but not read it, so the counter counts upgrades that began on a laptop, and whether the mouse is
gone has to be judged by eye.

## Overlap
- simler90's core mod replaces none of the methods swapped here.
- `carryreport` (#1779) asks for a waiting report itself and swaps other methods. Merge in any order.
- `playpenflags` swaps the grown-up's side of the play, `penwait` the toddler's (below this hook).

## Looked at and left alone
- A new story about Y while the one about X is half done takes over X's progress.
- When the first of two babbling toddlers ends, the circle of the second ends too: at most 10 minutes without reactions.
- The order of the toddler can still show the name of the other grown-up: the playpen has one field for the name.
- Learning at the computer that adds its whole gain in the middle of the order: not a few lines, and EA's intent is open.
- Other orders of the kind "asked in the menu only": forensic analysis, private eye cases, "continue" of a novel, follow-ups, donations
  and forum answers ask again. Not read: screenplay, comic, the other phone orders.

## Proof status
Not run in game. Each switch has a repro `<switch>-force` (off, then on), a queue `force-<switch>-1223` and an agent step
`<switch>_force` (`setup`, `trigger`, `stop`, `read`, `undo`; `census` for the save test).

| Repro | Off (BROKEN) | On (FIXED) |
|---|---|---|
| `overclockcancel-force` | broken True | broken False |
| `reportonce-force` | waiting now -1 (paid twice) | waiting now 0 (paid once) |
| `reportcount-force` | after the load pass -1 | 0 |
| `talkcastghost-force` | talk circles still on 1 | 0 |
| `penplayown-force` | his toddler plays on False | True |
| `laptopmouse-force` | the hook's count only | the hook's count only |

The computer tests bring their own desk, chair and laptop (run r22-new8p: `reportonce` gave no bug, because its laptop came from the
pocket). `talkcastghost-force` puts EA's playpen class on a toy xylophone. `penplayown-force` does
the same and is simulated, because without the Store's animations EA's play order ends at once: the state after the other grown-up has
stopped is made by hand with one more pair, and the Run of the toddler's order (EA's body with the hook) is called. Ended in the tick it began = broken, waiting = right. Nobody walks or plays.

Numbers of our own, only in the tests: the waits (2 to 120 s) are estimates; overclocking takes 300 minutes and the chance
to break is 100 % during a test (undo puts EA's values back). In the fixes: Sims are looked for within 3 m (babbling) and 8 m (playing,
the same as `penwait`) of the playpen.

Not forced: two waiting reports with two orders (both have to be written), stories, police reports and reviews, a toddler who is reset
while he babbles, a second play order for the same toddler.

Save test `reportsplaypen-save`, queue `reportsplaypen-save-1223`: a save with both faults, made with the switches off, is loaded with
them on. Census before: both 1 or more; after the load: 0 and 0, with both counters up; after a second save and load: 0 and 0.
Saves `Repro-h1223-reports1` and `-reports2`.
