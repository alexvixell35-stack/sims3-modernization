# 6804. The Store's Tree of Prosperity: who it feeds and how fast (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ProsperityTree.cs`, checks in `ProsperityTreeChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes.
All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `treeaoeleave` | `kTreeAoeLeave` | on | 57080 / 57081 / 57082 |
| `treeaoerate` | `kTreeAoeRate` | on | 57083 / 57084 / 57085 |

57086-57099 are spare.

The tree's fruit fills Hunger, Energy, Hygiene or Fun of the Sims within 4 m. Its loop (`SimulateTree`) makes a pass every quarter
sim minute and looks around for Sims (`EvaluateAOE`) when more than two minutes have gone by.

## treeaoeleave

`EvaluateAOE` makes a new list only when somebody is in range. When the last Sims walk away the old list stays, and they keep getting
the motive wherever they are in town, until somebody else comes near.

Fix: the list is emptied when nobody is near.

An empty list also stands in for EA's "no list yet". Until its first visitor EA looks around at every pass, four times a sim minute;
now it is once in two minutes from the start, as later on, and a pass with nobody near does nothing. That covers the useful part of lead
C2. Letting the loop itself sleep longer would mean replacing all of `SimulateTree` to save four trivial wake-ups a sim minute, so it is
left alone.

## treeaoerate

Each pass multiplies the tuned hourly bonus (`kFruitMotiveBonuses`, 20) by the whole time since the last look around, not since the
last pass. Within one two-minute window that pays 0.25 + 0.5 + ... + 2.25 minutes, about **five times** the tuned amount. The first pass
after a load is worse: EA's start value is midnight, so at 14:00 it pays 14 hours at once.

In a firefly or pixie show with the Fun fruit, EA's loop also adds each Sim's show bonus to the running total, so every next Sim on the
list gets more than the one before.

Fix: a pass gives the time since the pass before. A longer gap (load, tree in an inventory, reset) counts as one pass. In a show, EA's
method runs once per Sim. Sims that left the world since the last look are dropped first; EA's loop would throw on them during a show
and reset the tree.

**Visible change:** the tree fills needs about five times more slowly than today. It gives the 20 points per hour that EA tuned.

## Works with

- `treewishingwell` (docs/587) hooks `get_HasWishingWellOnLot`; no shared method. With it the shows really happen.
- The simler90 core mod (242) leaves both hooked methods as EA has them (bodies compared).
- Larger or streamed worlds: work per tree, no world-size assumption.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`
(`ForceProsperityTreeHandlers.cs`). The tree is Store content that a test install may lack, so EA's two methods run on a tree object
made for the test.

| Repro | What it does |
|---|---|
| `treeaoeleave-force` | An NPC is on the list of a tree that nobody is near; EA looks around. |
| `treeaoerate-force` | One EA pass, two minutes after the last look around, for an NPC with Hunger at 0. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` puts the motive back. The light
show is not forced.

Load of 2026-12-22: `treeaoeleave` BROKEN off, FIXED on. `treeaoerate` has no verdict: the pass gave 0.00 minutes, because the chosen NPC's Hunger was
switched off or frozen (`Motive.SetValue` then does nothing). The step now takes an NPC whose Hunger takes a change.

The claim was checked again in the code [verified, decompiled]: `SimulateTree` computes the hours since the last look around once a pass, looks around
when they exceed 1/30 (two minutes), sets the mark only then, and calls `UpdateAOEBenefits` with those hours in every pass. With a pass every 0.25
minutes a window has nine passes of 0.25 to 2.25 minutes: 11.25 minutes of bonus in 2.25 minutes, five times the tuned 20 points an hour.
