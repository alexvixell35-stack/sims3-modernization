# 12561. The Supernatural Fan does not notice aliens and zombies (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OwnChildFan.cs`, check in `OwnChildFanChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`TraitListener`, `BuffWowAnOccult`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `fanwow` | on | 120544 / 120545 / 120546 | the Supernatural Fan's Wow moodlet for aliens and zombies too |

## Cause

- `TraitListener.OnSocialInteraction` gives the moodlet when the other Sim has an occult type or is a ghost. Aliens and zombies have neither: EA keeps them in `IsAlien` and `IsZombie`.
- EA has a general moodlet for kinds without one of their own (`WowOther`), and it is not given for these two.

## Fix

- One hook after EA's listener. For an alien or a zombie it gives `WowOther` through EA's own `AddNewWowBuff`, so EA's history (once per kind while the moodlet lasts) stays in charge.
- As with EA's kinds, a Sim does not wonder about his own kind: an alien fan about aliens, a zombie about zombies.
- An alien or zombie who also has an occult type or is a ghost is left to EA.
- simler90's core has the same two tests as EA here, so the fix is needed with it too.

## Not covered

- Aliens and zombies share one moodlet with one history: the second of the two kinds gives nothing new while it lasts.

## Test

Repro `fanwow-force`, queue `tools/harness/queues/force-fanwow-1227.json` (Baseline-BP-Spring; aliens need Seasons). The selected ordinary Sim is the fan through a listener of EA's class. Another grown Sim is ordinary, then an alien, then a zombie for one command; EA's listener gets a chat event each time. Everything is put back in the same command. The zombie mark is set by hand, without the zombie moodlet.

- off: no moodlet for any of the three: `verdict: BROKEN`
- on: none for the ordinary Sim, one for the alien (not given again), one for the zombie: `verdict: FIXED`
