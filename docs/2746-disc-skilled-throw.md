# 2746: the flying disc's skilled throw is rolled with integer division (discskillthrow)

Status: built from code, default **ON** (EA-intent fix), **not yet run in game**. Switch `discskillthrow`, tuning `kDiscSkillThrow`. Counters 28504-28506 (28507 spare, reservation `fixes-28504`, `kCounterSlots` 28508). Found by the 2026-12-22 value-semantics sweep (int / int used as a float).

## 1. EA code [verified, decompiled]

`FlyingDisc+PlayCatchWithFlyingDiscInteraction.PlayCatchLoop` (University Life), once per throw:

- `int num = Math.Max(1, curThrower.SkillManager.GetSkillLevel(SkillNames.Athletic));`
- `bool paramValue = RandomUtil.RandomChance01(num / staticSkill.MaxSkillLevel);`
- later `SetParameter("IsSkilledThrow", paramValue);` and the catch animation.

`num` and `MaxSkillLevel` are both `int`, so the chance is 0 for Athletic 1-9 and 1 at level 10. A Sim below the top level never plays the skilled throw; a level 10 Sim always does. `PlayCatchLoop` is the only writer of `IsSkilledThrow`.

## 2. Fix

`DiscSkillThrow.cs` swaps `InteractionInstance.SetParameter(string, bool)`. For the parameter `IsSkilledThrow` on an interaction whose target is a `FlyingDisc`, the hook rolls again with EA's `RandomChance01` and the chance `(float)level / MaxSkillLevel` (`DiscSkillThrowCore.Chance`, EA's floor of 1 kept), and passes that value to EA's body. The disc's `CurThrower` is still this throw's thrower at that point: EA swaps thrower and catcher after the catch animation.

Every other parameter goes straight to EA's body. The cost is one string compare per `SetParameter(string, bool)` call. The method does not yield, so no saved frame can sit in the hook.

Why this method and not `PlayCatchLoop`: the roll is a local in the middle of a method that plays animations (it yields). Replacing that method would mean a copy of EA's body that yields inside our code. The parameter write is the one place where the roll leaves the method.

Gameplay change: the skilled throw animation now plays in proportion to the thrower's Athletic level (50% at level 5). All Sims. Cosmetic: the catch result is picked separately and does not change.

The hook installs only when `kDiscSkillThrow` is True at load. The runtime switch decides per call.

## 3. Counters

- 28504: throws by a Sim below the top level, switch off (EA's roll kept).
- 28505: throws rolled with the float chance.
- 28506: errors (EA's roll kept).

## 4. Checks

- Offline: `node tools/selftest/discskillthrow/run.ts` (every level, floor, top level, wiring by source text, 5 mutants).
- Forced repro `discskillthrow-force` (queue `tools/harness/queues/repro-discskillthrow-1222.json`): the agent step `discskillthrow_force` makes EA's flying disc out of world with the active Sim (Athletic 5) as thrower and calls EA's `SetParameter("IsSkilledThrow", false)` 40 times per arm. Off: would 28504 up by 40. On: fixed 28505 up by 40. Errors 0. Built, not yet run in game.

## 5. Unbounded worlds

Nothing here depends on the world size.

## 6. Overlap

No NRaas, zoezoe or other third-party code was used. `seasonssp-1219` and `autonomy-1221` touch other `FlyingDisc` members, not this roll. simler90's core mod does not replace `FlyingDisc`.
