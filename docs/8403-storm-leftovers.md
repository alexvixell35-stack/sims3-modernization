# 8403. Leftovers of old meteor storms (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StormJigSweep.cs`, checks in `StormJigSweepChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `stormjigsweep` | on | 71090 / 71091 / 71092 | invisible objects that the lightning of older meteor storms left in a save are removed once per load |

71093-71099 are spare.

## stormjigsweep

- Cause: MeteorShowerLightningCallback makes a SocialJigOnePerson at the origin of the world for its search and forgets it; the object is saved.
- When: About six per storm, for good. A town with a dystopia future or an active astronomer collects them over the years.
- Fix: one sim-minute after a load the leftovers are removed, once. An object counts as a leftover only when all of this is true: it is this very object (the class serves other jigs too), it is in the world, it stands exactly at the origin of the world, nobody uses it, it hangs on nothing, and no Sim is entered in it. While a storm or a meteor is on its way nothing is touched.

## Overlap

- fix/timetravel1222 holds `stormjigleak`. No shared method.
- No method is replaced; the switch only adds a step after a load.

## Looked at and left alone

- In EA's code only three places make this object at the origin: the bolt, and the impacts of the storm and of the plain meteor, which destroy theirs in the same call. All other jigs are made outside the world or at a real place.
- Not provable from the code: another mod could keep such an object at the origin on purpose. None is known.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
