# 12200. Money trees left empty by a harvest with a bonus seed (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MoneyTree.cs`, checks in `MoneyTreeChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Correction to `harvestextras` (docs/593, in main, default on).** It brings the bonus into the harvester's pockets, but it calls the money tree's own journal method like EA does, with the seeds in the list. So with this mod too a bonus on a money tree ended in the script error. `moneytreeseed` swaps that journal method, and both ways to it (EA's harvest and ours) come through the swap. NRaas Overwatch has its own copy of the method that tests for money bags; it was right already.

**How a stuck tree is told apart.** A dead money tree cannot stand there: EA has no dead look for it and removes it with a puff when it dies. A tree with bags or with a running timer is ripe in the normal way. What is left is alive, ripe, empty and without a timer. In that state neither growth (it stops at ripe) nor a click (no harvest without bags) moves it on. The repair is for money trees only: other plants reach an empty ripe state in ways that are right, for example leafless in winter.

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
- When: Every save in which it happened. The tree gives nothing for the rest of its life.
- Fix: after a load each such tree gets the end of the harvest that it missed, with EA's own method: it goes back to grown and makes new bags, and its quality rises by EA's step. If its yield for life is used up, it dies as EA has it and leaves its bills. The bonus seeds that EA's harvest lost earlier cannot be brought back.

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
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
