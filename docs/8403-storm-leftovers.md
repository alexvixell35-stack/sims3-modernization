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

`stormjigsweep-saveload` (queue `force-stormjigsweep-saveload-1222`, agent step `stormjigsweep_saveload`) is the save test this switch waits for. NOT RUN.
It makes three leftovers with the lightning's own call, and as controls the same object at a real place, one with a Sim entered in it, one outside the
world, and EA's sleeping jig (the same class) under an NPC who is passed out while the game is saved. Objects are counted by class before the save, after a
load with the switch off and after a load of the same save with it on. Off: `BROKEN`, three leftovers. On: `FIXED`, none, and no control that the other load
had is missing (`LOST`). `NOBUG` after the off load would mean that EA does not save these objects, and that the switch is not needed.
r22-c1 (2026-12-22) stopped before the save: the NPC was told to pass out and was not on his jig after 120 s. He is brought to a free spot outside at home first now, with
the spot search of `repro_ready`; the answer of op `ready` says whether he sleeps and how high above the ground he stands.


`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
