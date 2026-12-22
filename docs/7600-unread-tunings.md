# 7600. Tunings that EA loads and throws away: fights, fire spread, toy score (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/UnreadTunings.cs`, checks in `UnreadTuningsChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `martialfightskill` | `kMartialFightSkill` | on (EA bug fix) | 65000 / 65001 / 65002 |
| `firegasleak` | `kFireGasLeak` | on (EA bug fix) | 65003 / 65004 / 65005 |
| `childtoyscore` | `kChildToyScore` | on (EA bug fix) | 65006 / 65007 / 65008 |

65009-65019 are spare. All code claims below are [verified, decompiled, IL and shipped tuning].

## Causes, fixes and what feels different

- **`martialfightskill`**: when both Sims in a fight know martial arts, EA's code loads `Conversation.kMartialArtsSkillFightModifier` and drops it
  (`ldsfld; pop`). Its comment: each level of difference changes the chance to win by this value (shipped: 0.125). Fix: the winner is drawn again
  with EA's own terms plus that one. EA's fixed rules stay: a Loser loses, a bodybuilder wins, one trained Sim beats an untrained one.
  *In play:* eight levels of difference decide a fight. A martial arts master beats a tomb mummy (level 5 to 10) far more often, and a beginner loses to it.
- **`firegasleak`**: `EmergencyFireObject.SpreadChance` looks for a gas stove with a leak, drops the result and always multiplies by 1.2. It is
  used only for the fires of a firefighter emergency, not for ordinary house fires. Fix: the multiplier counts only with a leak.
  *In play:* the fires of firefighter jobs spread about a sixth slower (70% instead of 84% per check on a tile with an object), unless a gas stove leaks.
- **`childtoyscore`**: `ToyBoxToy` and `ToyBox` test whether the Sim is a child, younger, or Childish, and add the bonus (15 per object) for
  everybody. `StuffedAnimal` and `Xylophone` have the same rule and do it right. Fix: only those Sims get it.
  *In play:* toys on the floor and toy boxes no longer decorate a room for adults and teens. Their Environment need can be lower in a children's room.

## The other dropped values

Every static value in the tree that is loaded and dropped was read (`_ = k...` in the decompiled code).

| Place | Result |
|---|---|
| `Shark` state change (`kAttackDistMax`) | Left from a removed distance test. Nothing shows what it did. |
| `Terrain` puddle drink (`kDogDrinkTime`, `kCatDrinkTime`) | Read again in the loop. Clean. |
| `Theatre` field trip (3 text keys) | The texts come from another table. Clean. |
| `PlayInSandJig` (4) | A touch of the tuning before parsing. Clean. |
| `Pregnancy` start (`kHourToStartPregnantMotives`) | Read in the hourly callback. Clean. |
| `InfluenceSkill` (`kDisableSkillDecay`) | A test-only switch, off. Clean. |

All 39 overrides of `GetEnvironmentScore` were read: no other one has a test without effect.

## Works with

- docs/data/mod-method-diff.csv lists none of these methods for the core mods of the test install. No other fix branch swaps them.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force`.

Repro built, not yet run in game.
