# 12228. Click costs: stations from the bag, refusals as notices, the swipe reason (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ClickCosts.cs`, checks in `ClickCostsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**When all stations are taken.** EA's choice is kept, also when that one is broken. Nothing waits, as before.

**Boxes.** The box is caught in EA's `SimpleMessageDialog.Show`, only while one of EA's refusal methods runs, only under that order's title and only with one of its refusal texts. Any other box that opens in that time, another Sim's too, is shown as before.

**What the repros do not cover.** `nearstation-force` runs the herb experiment only. The other three experiments use the same code through a hook of their own; samples and the gem cutting machine have no repro. Each arm asks for a station twice: with the first one taken and another free, and with the first one broken and all others busy. It reads which station the order gets; the walk to a busy one and what the Sim does there are not run. The second case is newer than the last run and not tested in game. `swipetell-force` runs the step after the walk, not the walk. `phonerefusenote-force` runs a single invitation; the group calls, the late refusals and the text message have none.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `nearstation` | on | 114400 / 114401 / 114402 | experiments, samples and gems from the bag go to the nearest free station that works |
| `phonerefusenote` | on | 114403 / 114404 / 114405 | a refused call or invitation is a corner notice instead of a box that stops the game |
| `freegamenote` | on | 114406 / 114407 / 114408 | the free entry of a sports player's family is a corner notice |
| `swipetell` | on | 114409 / 114410 / 114411 | a swipe that stops because somebody is in the room says so |

114412-114449 are spare.

## nearstation

- Cause: an order from the bag takes the first station or gem cutting machine on the list of the lot. For the science orders EA makes a second list of the stations that work, asks only whether it is empty, and then takes the first of all stations. In use and distance are not looked at in any of them.
- When: Two stations on the lot, the first one taken, broken or at the other end: the Sim walks there and gives up, or uses the broken one, beside a good one.
- Fix: when an order from the bag has no station yet, the nearest one is taken that is free, works and can be walked to. The search is EA's own for "the closest object" (same room first, other floors count as further away). When none is left and EA's first one is broken, a busy one that works is taken, so that the Sim does not go to the broken one. In every other case without a free one, or when EA's first one is already the best, nothing changes. An order that was given on a station keeps it. The four experiments (herb, insect, plant, seed) get their station at EA's last test before the start, because the method that picks it is generic and cannot be swapped; samples and gems get it when they start. Repairing or waiting is not added.

## phonerefusenote

- Cause: each refusal opens a box with one OK button that stops the game. When only some of several guests refuse, the same methods show a notice in the corner.
- When: Any call or invitation to a Sim who is at work, asleep at that hour, or does not want to; one box per guest when several are asked at a bad hour.
- Fix: the same text is shown as a notice in the corner, in the style EA uses for a partial refusal, with the picture of the Sim who refused where there is one. The notice has no title. Every other box stays: accepted invitations, "nobody to call", the party dialogs. Answers and relationship changes are not touched.

## freegamenote

- Cause: a sports player and his family get in for free, and a box with one OK button that stops the game says so at every visit.
- When: Every visit to a match by a sports player or somebody of his household.
- Fix: the same text as a notice in the corner. The free entry itself is not touched.

## swipetell

- Cause: when the Sim is on the lot already, the menu greys the swipe out and gives the reason. From another lot it is offered, the Sim walks there, finds somebody in the room, and the order ends without a word.
- When: A swipe ordered from another lot into a room where somebody is.
- Fix: when a player's swipe ends without loot, without a failed walk and with somebody in the room, the menu's own reason is shown as a notice in the corner. The swipe is still refused. When somebody comes in later, EA shows a thought balloon already, and nothing is added. An empty room still ends without a word.

## Overlap

- `samplenobody` (#1737) hooks `CloneFromSample.RunFromInventory` too and ends the order when the Sim of the sample no longer exists. Both work together in any order.
- #1884 (`gemcutempty`) decides which gems the machine offers and changes the import of a gem. It does not hook the cut or the choice of the machine. No method in common.
- `invusereturn` (Gem.CutWithMachine.RunFromInventory) returns gems after a cut that broke off. The two hooks stack.
- `groupinvitedialog` leaves out repeated "too late" boxes in one group call. The two hooks stack; what is left there becomes a notice here.
- simler90's core mod replaces the menu test of the swipe, not its run, and none of the other methods swapped here.
- `541-sweep-endrun-finally` hooks the run of the swipe too (it puts back an object that was faded out). The two hooks stack.

## Looked at and left alone

- "Already in progress" and "accepted" in the same methods are not refusals and stay boxes.
- The upgrades that disappear while an object is in use are not part of this branch yet.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
