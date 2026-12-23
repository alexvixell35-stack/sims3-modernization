# 12200. Money trees left empty by a harvest with a bonus seed (2026-12-22)

Status: both fixes shown in a running game by their forced repros (2026-12-23, off BROKEN, on FIXED, errors 0). The repair after a real save and load is NOT shown yet, see
"Save and load". Source `mods/ts3fixes/src/MoneyTree.cs`, checks in `MoneyTreeChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Correction to `harvestextras` (docs/593, in main, default on).** It brings the bonus into the harvester's pockets, but it calls the money tree's own journal method like EA does, with the seeds in the list. So with this mod too a bonus on a money tree ended in the script error. `moneytreeseed` swaps that journal method, and both ways to it (EA's harvest and ours) come through the swap. NRaas Overwatch has its own copy of the method that tests for money bags; it was right already.

**How a stuck tree is told apart.** A dead money tree cannot stand there: EA has no dead look for it and removes it with a puff when it dies. A tree with bags or with a running timer is ripe in the normal way. What is left is alive, ripe, empty and without a timer. In that state neither growth (it stops at ripe) nor a click (no harvest without bags) moves it on. The repair is for money trees only: other plants reach an empty ripe state in ways that are right, for example leafless in winter. (NRaas Overwatch is broader, see "Save and load".)

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `moneytreeseed` | on | 109000 / 109001 / 109002 | a bonus seed at the harvest of a money tree does not stop the harvest, and the tree grows on |
| `moneytreestuck` | on | 109003 / 109004 / 109005 | a money tree that such a harvest left empty grows again after the next load |

109006-109029 are spare.

## moneytreeseed

- Cause: the money tree writes each harvested thing into the gardening journal as a money bag. The bonus of the Gatherer trait and of the Science skill is a seed of the tree, so the harvest ends in a script error. The bags are taken by then, but the tree is not told that it was harvested: it stays "ripe" with nothing on it.
- When: A Sim with the Gardening skill and the Gatherer trait, or with enough Science skill, harvests a money tree and rolls a bonus. The tree gives no bags and offers no harvest any more, and looks dead to the player. A burglar with the same trait or skill does the same.
- Fix: only the money bags are written into the journal, by EA's own method. The harvest then goes on to its end. With `harvestextras` on (the default) the bonus seed is in the pockets, so a Gatherer can get further money trees from one.

## moneytreestuck

- Cause: the ripe state ends in three ways: the harvest is completed, a timer runs out, or winter takes the crop of a tree that goes leafless. The failed harvest skipped the first and stopped the timer before it began.
- When: every save in which it happened, on the lots of the played household, in a game without NRaas Overwatch. The tree gives nothing any more, also after a load. Two things in
  EA's code can still free it: the start of winter dormancy, for a tree that goes leafless, and, on lots EA grows by itself (not the played household's), the daily pass (chance 0.5 in
  the code). With Overwatch it stays empty only until the next load.
- Fix: after a load each such tree gets the end of the harvest that it missed, with EA's own method: it goes back to grown and makes new bags, and its quality rises by EA's step. If its yield for life is used up, it dies as EA has it and leaves its bills. The bonus seeds that EA's harvest lost earlier cannot be brought back.

## Save and load

What the run of 2026-12-23 showed (r22-new1fix, `moneytreestuck` off): 2 trees stuck before the save; after one load, at the look some time after it, stuck 0 and growing 2. The
counters 109003/109004 were not read after that load, so the run itself does not show who did it.

From the code:

- EA's load does not repair such a tree. `Plant.OnLoad` only removes plants without a definition; `OnStartup` adds the interactions and looks at the season. Only a change to
  leafless or dormant at that moment would end the ripe state. The daily growth alarm does not end a ripe state on the played household's lot.
- **NRaas Overwatch does, and it was in that game.** Its `CleanupHarvestPlant` runs one second after each load and calls EA's `PostHarvest` for every ripe harvest plant with nothing
  on it (except an Omni Plant that was not fed), so money trees too. It has no setting of its own. This is the most likely cause of the reading.
- None of our other fixes ends a ripe state at a load. `plantalarmrepair` only sets a lost daily alarm again; `plantdormantflip` and `plantroofshelter` change the season look at the
  start and can only take the crop of a tree that goes dormant.
- Our own pass reads the switch from the table that the log printed as off at that load, and it leaves the trees alone then.
- The census reads the growth state itself: "growing" is a tree whose state is `Mature`, not a misread empty handle.

So `moneytreestuck` stays, for games without Overwatch. With Overwatch it does the same a moment earlier, and Overwatch then finds nothing to do: the tree gets one `PostHarvest`,
not two.

The repro `moneytree-saveload` now takes its verdict from the counters of the load's own pass, which runs before Overwatch's. In the off half it also empties the trees again and runs
Overwatch's pass by itself. This form has not been run in game yet.

## Overlap

- #1711 (`harvestquality`) swaps `HarvestPlant.ManipulateHarvestable`, which `harvestextras` in main calls through reflection. The game's Mono refuses that for a swapped method: with #1711 and without this branch, every harvest with `harvestextras` on would end in a script error. This branch changes the call to a bound delegate, which works swapped or not. **Merge this one before #1711, or together with it.**
- #1710 (inventory stacks): other methods. The bonus seed goes into the pockets by EA's `TryToAdd`, so it stacks by the rules of that PR.
- `moneytreejournal` works on the page of the journal, not on the harvest.
- simler90's core mod changes none of these methods.

## Looked at and left alone

- The Omni Plant has a journal method of its own too. It tests what it gets: right.
- A tree emptied by a Sim with a vacuum keeps its timer and comes back by itself when that ends. Left to EA.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `moneytree-saveload`: a real save and two loads, see "Save and load".
