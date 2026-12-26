# 7100. Needs that an occult has turned off come back on (occultmotivelock, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OccultMotiveLock.cs`, checks in `OccultMotiveLockChecks.cs`. The
swaps go in, with original stubs, only when the switch is on at load. No tuning value changes and no player order is touched. It applies
to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `occultmotivelock` | `kOccultMotiveLock` | on (EA bug fix) | 60000 / 60001 / 60002 |

60003-60019 are spare. All code claims below are [verified, decompiled and shipped tuning].

## Cause

`Motive.DisableMotive` sets a need to its ideal value and stops it. `Motive.EnableMotive` lets it drain again. The occults use the first
one for needs their Sims do not have. Four temporary effects also turn needs off, and at the end they turn them all on again. None of
them looks at what was off before.

| Effect | EA method | Needs turned on |
|---|---|---|
| Frozen Solid (Ice Blast, freezing) | `BuffInstancFrozenSolid.BreakOutSim` | all |
| Mesmerize (alien) | `BuffServitude.OnRemoval` | Hunger or thirst, Social, Hygiene, Fun, Energy, Bladder |
| Feast party, every guest | `FeastParty.EnableHungerMotive` | Hunger, set to -50 |
| Motive Mobile, every ride | `CarMotiveMobile.FreezeSelectedMotives` | the ten in `kCommoditiesToUpdate` |

| Occult | Needs EA has off | Effect when they come back |
|---|---|---|
| PlantSim | Hunger, Bladder (and Hygiene for a baby or toddler) | Hunger drains behind the leaves on the panel, a teen or older starves |
| Mummy | Bladder, Energy | accidents, passing out |
| SimBot | Hygiene | drains, no way to fill it |
| Mermaid, teen or older | Hygiene | drains, the panel shows hydration in its place |
| Vampire, young adult or older | Fatigue | after Frozen Solid only |
| Evolved alien | Energy | drains next to Brain Power |
| Imaginary Friend in doll form | Energy, Hygiene, Bladder | drain |

The fault lasts until the Sim is built anew (travel, some moves) or ages up.

## Fix

There is no shared EA place to fix. `Motive.EnableMotive` does not know its Sim, and the occults' own cures use the same calls. So after
each of the four effects one shared method checks the Sim's occult against the table above. A need that should be off and is on goes off
again with EA's own pair, `Motives.ForceSetMax` and `Motives.DisableMotive`, as `OccultMermaid.CreateMotives` does it. That also clears the
hunger moodlets. A need that no occult has off is never touched.

Old saves: one minute after each world load the same method runs once over all Sims.

## Other callers of the same calls

| Caller | Result |
|---|---|
| `BuffTransformation.RemoveEffects` | Same shape, but only for a transformation with `LockMotives`, and none in the shipped data has it. Left alone. |
| `BuffShortOut` | SimBots only, and it does not touch Hygiene. Clean. |
| `BuffHaunted` | Social of a ghost. No occult has Social off. Clean. |
| `AgeUp` (Hygiene of a PlantSim that is a child now) | EA's rule. Clean. |
| `Motives.RemoveMotive(AlienBrainPower)`, the occults' `OnRemoval` | The occult is gone. Clean. |
| `Motives.RestoreDecays` (15 callers) | A need that is off refuses every change (`Motive.SetValue`), so it stays. Clean. |
| `HolographicProjectionSituation`, `ServoBotPedestal` | They only turn needs off. Clean. |

## Works with

- `freezezombiesocial` (docs/6300) also swaps `BreakOutSim`. The hooks chain.
- `motivemobilerefill` (docs/2525) swaps two other methods of the Motive Mobile. During a ride the needs are off with both, and at the exit
  this fix decides what stays off.
- `vampmotivefill` (docs/6601) swaps `Motives.ForceSetMax` for Hunger of a Sim without a Hunger need. A PlantSim has one.
- `motivecharmoccult` (docs/6300) and `magicideal` (docs/6201) share no method and no need with it.

## Proof status

Forced repro `occultmotivelock-force`, queue `force-occultmotivelock-1222`, agent step `occultmotivelock_force`: an NPC made a PlantSim gets
EA's Mesmerized moodlet and loses it again. Off: Hunger and Bladder are on. On: both stay off. The other three places and the pass after a
load are not forced. The counter shows them in normal play.

Repro built, not yet run in game.
