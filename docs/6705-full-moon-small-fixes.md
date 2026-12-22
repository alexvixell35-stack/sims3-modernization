# 6705. Lunacy witnesses, moon dial light, harvest wish (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MoonSmall.cs`, checks in `MoonSmallChecks.cs`.
A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. Code claims are
[verified, decompiled]; claims about wishes also [verified, EA's wish data and string table].

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `lunacywitness` | `kLunacyWitness` | on | 56100 / 56101 / 56102 |
| `moondiallight` | `kMoonDialLight` | on | 56103 / 56104 / 56105 |
| `harvestmoonwish` | `kHarvestMoonWish` | on | 56106 / 56107 / 56108 |

56109-56119 are spare.

## lunacywitness

`Sim.LunacyFreakOut.Run` starts the freak-out reaction, makes a `ReactionBroadcaster` and disposes it a few lines later. A broadcaster
pulses only when its lot next simulates it, and `Run` never waits, so its callback (Shocked for Sims, a neutral look for pets) never
runs. The neurotic freak-out it was copied from keeps its broadcaster through the exit animation.

Fix: after a finished freak-out, EA's own `ReactionBroadcaster.CreateOneShotPulse` runs once with the same tuning (3 m, same room) and
the same callback. A sweep over every broadcaster made and disposed in one method with no wait between found only this one.

## moondiallight

`MoonDial.OnMoonRiseEvent` sets the effect and `World.LightSetDimmer` for the phase. `OnStartup` and `DoReset` set only the effect. The
event comes at world load and once each morning, so a dial that was just placed or reset shines with the wrong strength until then. Both
now also set the strength from EA's `kLunarLightIntensity`, when it is not already right.

## harvestmoonwish

The wish shown as "Harvest a Plant During a Full Moon" ("...the thrill of harvesting during a Full Moon", offered to Sims with the
Gardening skill) has the trigger event `kCollectedRock` in EA's data. Its feedback function asks only for night and full moon. So a
harvest never fulfils it, and picking up any rock, gem or metal does. The other harvest wish, "Harvest a wild plant", listens for
`kHarvestedHarvestable`.

Fix: at world load the wish's trigger becomes `kHarvestedHarvestable`, and wishes that Sims already hold are registered again. EA reads
the trigger from its data at every start, so without the switch new wishes have EA's event again. A wish held in a save made with the
switch on may keep listening for a harvest [inferred].

### The other full-moon wishes

All 19 full-moon primitives were read with their events and senders:

| Wish | Result |
|---|---|
| go out, swim, graveyard, dance, cast a spell, hunt, WooHoo, party, kiss | event, actor and test fit |
| catch a fish, butterflies, beetles, gems; grow harvestables | event, actor and test fit |
| pick up seeds | fits, but is in no wish tree |
| full-moon transformation | a memory, sent by the werewolf code |
| "Is Full Moon" | already fixed: `wishfullmoonhh` (#1013) |
| "Harvest a Plant" | this fix |
| "Analyze $n Space Rocks" | counts only on full-moon nights, though its name does not say so. It is in no wish tree, so nobody gets it. Left alone |

Kisses in a cuddle send the event for one Sim only, but both partners run the interaction, so both get it.

## Repros

`<switch>-force`, agent steps `<switch>_force` in `ForceMoonSmallHandlers.cs`. The wish repro calls `Fixes.HarvestMoonWishSync`, the same
code a world load runs.
