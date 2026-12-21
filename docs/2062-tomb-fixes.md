# 2062: three EA tomb bugs (trap disarm ignores Handiness, 6th canopic jar strands 5, mummy description leak)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switches (all default on): `disarmskill` + `disarmskillhh`, `canopicjars` + `canopicjarshh` (EA bugs, so household Sims too), `mummyleak`
(no twin: the Sim it touches is the tomb's NPC mummy). Code: `mods/ts3fixes/src/TombFix1215.cs`, rules in `TombFix1215Core.cs`,
self-check `tools/selftest/tmbfix1215`, status op `TombFix1215Check`. Counters 23960-23969 (would / fixed / errors per fix), nothing saved.

1. **disarmskill** [verified]. `TombTrap.Disarm.Run` calls `Skill.GetSkillLevel(Actor, SkillNames.Handiness)` and drops the result, then
   `MathHelpers.LinearInterpolate(0, max, kChanceToFailDisarmingForHandinessLevel0, ...Level10, 2f)`: the last argument is the constant 2,
   so every Sim fails with the level-2 chance (0.402) instead of 0.5 (Handiness 0) .. 0.01 (Handiness 10). The sibling `AttemptToCross` passes the level.
   Hook point: the two chances are private static tunables, `Run` yields (route, `AnimateSim`) before the read, so a swap around `Run`
   would be wrong for two Sims disarming at once. Instead a pre-hook on `Disarm.Run` only registers the Sim; a post-hook on
   `Skill.GetSkillLevel(Sim, SkillNames)` sees that Sim's Handiness read (the dropped call, lines 617-619, no yield up to the interpolation)
   and sets both tunables to the Sim's chance, so EA's interpolation gives that value for any x. Scripts run cooperatively, so no other
   Run executes between the read and the interpolation. The registration ends in a `finally`; the last Sim out puts EA's two numbers back.
   Other `GetSkillLevel(Handiness)` calls for a registered Sim just set the same value again. EA's Sands of Understanding multiplier still runs after.
   Concurrency rule: any number of Sims may disarm at once, each interpolation sees its own Sim's value. Cost: one list-count check per `GetSkillLevel` call while nobody disarms.
   If `Skill.GetSkillLevel` is already compiled when the mod applies, the swap is refused (status op: `missed=`) and EA's behaviour stays.
2. **canopicjars** [verified]. `Sarcophagus.GetMummyIngredients(sim, setInUse)` adds every `ConopicJars` relic, and sets the in-use flag
   only when the list reaches exactly 5 (the first five). `Test` accepts `>= 5`, `Run` aborts on `Count != 5`, `Cleanup` releases only when `Count == 5`:
   with 6 or more jars five stay in use and the option disappears. Post-hook: the list is cut to the first 5 (the ones in use). Not done: releasing
   jars an earlier session left in use. At load there is no way to tell them from the jars of a summon that is running right now (the interaction and its jar list are
   saved), so releasing could break a resumed summon.
3. **mummyleak** [static, fixed]. `Sarcophagus.CommonCleanup` (from `Dispose` and `DoReset`) destroys `mTombMummy` but, unlike `TombMummyDestroy`,
   does not remove `mTombMummy.SimDescription` from `Household.NpcHousehold`; `Sim.Destroy` and `Sim.Dispose` do not touch the household either, so the description stays
   as an orphan NPC. After a reset the sarcophagus stays `AlreadyCreated` and makes no new mummy, so only the leaked description results, one per cleanup.
   Pre-hook: the description is removed (when it is still in the NPC household) before EA's body, the same call `TombMummyDestroy` makes.

## Forced repros (2026-12-21)
- `disarmskill-force` and `canopicjars-force`, queue `tools/harness/queues/force-pr1139-1221.json`. Each turns the switch
  off, forces the case with EA's own method (agent steps `disarmskill_force` / `canopicjars_force`), then on. Off must show
  `verdict: BROKEN` and a would counter, on `verdict: FIXED` and a fixed counter. `TombFix1215Check result <switch>` writes
  one line per fix to ts3native.log.
- mummyleak has no forced job: it needs a tomb sarcophagus reset in a World Adventures world. It shows in normal play as
  `mummyleak_would` / `mummyleak_fixed`. Note: upstream `sarcmummynpc` (TreasureSpawn74.cs, docs/607 §3) hooks the same
  `Sarcophagus.CommonCleanup` for the same leak; with both on, the first one removes the description.
- Built from code, not yet run in game.
