# 2950. skillgainmult: five buffs give the skill gain EA tuned, not that plus 1

Date: 2026-12-22. Status: decompiled (1.67), built, NOT RUN in game. Switch `skillgainmult` (tuning `kSkillGainMult`),
default ON. Source `mods/ts3fixes/src/SkillGainMult.cs`, check `SkillGainMultChecks.cs`, counters 31000-31009
(block `fixes-31000`). Doc and slot numbers were picked by hand: the contributor ranges are full.

## 1. Cause [verified, decompiled]

- `SkillManager.AddToSkillGainModifier(skill, amount)` calls `ChangeSkillGainModifier`, which adds `amount` to a
  per-skill sum (`mSkillModifiers`, saved with the Sim).
- `Skill.ComputeSkillGainMod` returns `1 + max(-1, OverallModifier + GetSkillGainModifier(guid) + trait and buff
  bonuses)`. `Skill.AddPoints` multiplies every positive gain by it. The stored value is a bonus, never a factor.
- About 40 callers (all trait modifiers, `BuffProCerebralBoost`) pass `multiplier - 1`. These pass the multiplier
  itself, on both the add and the subtract side:

| Buff | EA tunable | Tuned | Skills | Gain today | Gain EA tuned |
|---|---|---|---|---|---|
| Fairy creative aura (effect buff, and the projecting fairy herself) | `kCreativeAuraSkillGainMultiplier`, "Skill gain multiplier for creative aura skills" | 1.5 | Painting, Writing, Guitar, Piano, Drums, Bass, Cooking and the child versions | 2.5x | 1.5x |
| Fairy mind aura (effect buff, and the projecting fairy herself) | `kMindAuraSkillGainMultiplier` | 1.5 | Athletic (and child), Logic, Handiness, Martial Arts, Charisma | 2.5x | 1.5x |
| Hive Mind | `kHiveMindSkillMultiplier`, "the multiplier that will be applied to all skill gains" | 2 | every skill but `kSkillsToNotBoost` | 3x | 2x |
| Midnight Mud Buzz | `kMidnightMudSkillGainMultiplier` | 1.15 | eight game skills | 2.15x | 1.15x |
| Genius IQ | `kInfluenceSkillGainMultiplier` | 1.35 (XML) | the three influence skills | 2.35x | 1.35x |

(Gains with no other bonus on the Sim; other bonuses add to both columns.)

## 2. Fix

A hook on `Skill.ComputeSkillGainMod` runs EA's method, then takes 1 off the result for each of those buffs the Sim
holds right now that covers the skill (`max(0, r - n)`, a result already at EA's floor stays there). That is the same
number EA's sum gives when the buff adds `multiplier - 1`.

- Stateless. The saved sums are never written. Switch off, or the mod removed: EA's state and EA's result exactly. No
  one-time save fixup is needed, and none is left behind.
- No EA tuning value changes. The multipliers, `kSkillsToNotBoost` and the buff list are read at use; the skill lists
  are EA's own (`ApplyBuffEffects`, the two `OnAddition` bodies).
- Buff held <=> its addition is in the sum [verified]: each buff adds in `OnAddition` and subtracts the same value
  in `OnRemoval` / `Dispose`; buffs and the sum are both saved, and loading runs neither. A projecting fairy cannot
  hold the effect buff of the same kind (`OnEnterBroadcastCallback` tests the projecting buff, the projecting
  `OnAddition` removes the effect buff), and if she ever did, each buff has its own addition.
- Guard, for the cases where that does not hold: 1 is taken off only while the stored sum is at least the sum of
  the held buffs' multipliers. `SkillManager.OnLoadFixup` rebuilds a missing sum table from traits only, Hive Mind
  loops over the `SkillNames` enum (a skill outside it gets nothing), and a negative modifier on the same skill
  could hide part of the addition. Such a Sim keeps EA's result and counts [31003]: the fix never lowers a gain the
  buff did not raise.
- Cost: the hook returns after one dictionary read when nothing is stored for the skill (the common case); buff
  lookups (`HasElement`) run only for a skill with a positive stored sum.
- All Sims, household included: this is EA's tuned gameplay value, not a deadline, skip or teleport.
- Works with `awkwardscience` (Batch591Logic.cs), which hooks the same method: both subtract from the same floored
  sum, so the order of the two hooks does not matter. The hook goes in only when the switch is on at load.

Gameplay change, stated plainly: skill gain under these buffs drops to what EA tuned. Fairy creative / mind aura
2.5x -> 1.5x, Hive Mind 3x -> 2x, Midnight Mud Buzz 2.15x -> 1.15x, Genius IQ influence skills 2.35x -> 1.35x.

## 3. Lead B1 (social influence reader): disproved, not built

`SocialCallback.AddNerdInfluence` / `AddSocialiteInfluence` / the rebel sibling use `GetSkillGainModifier(skill)` as
a factor when it is above 1. The lead said additive bonuses (Chamomile, Social Networking) therefore never help
social influence. They do: `ModulateInfluence` -> `InfluenceSkill.RewardInfluenceSkillExp` ->
`SkillManager.AddSkillPoints` -> `Skill.AddPoints`, which multiplies by `ComputeSkillGainMod`. Counting them in the
callback too would count them twice.

The callback is EA's explicit code and is left alone; it still reads the raw stored value (this fix does not write
it). With Genius IQ a social influence gain is therefore 1.35 x 1.35 with the fix (1.35 x 2.35 before).

## 4. Sibling sweep

Script `raw-multiplier-into-additive` (regex over all decompiled assemblies: an argument named `*Multiplier*`
passed, not as `x - 1f` / `1f - x` / a product, to an `AddTo|SubtractFrom|Change|Add|Remove|Increase|Decrease|
Adjust|Modify...Modifier|Mod|Bonus|Delta|Offset|Adder` call, or `+=` / `-=` onto such a field). 68 hits in 6 files:

- the five buffs above (60 call sites), all covered by this switch;
- `BuffProCerebralBoost` (2): correct, passes `multiplier - 1f` to the category modifier;
- `BuffBrainDead` (6): not a bug in the shipped game. The debuff adds `kInfluenceSkillDropMultiplier` ("Skill drop multiplier for
  influence to social groups") to the three influence skills. The 1.15 in the code is only the default; the shipped XML has 0, as
  it has for the buff's other two multipliers, so EA switched the effect off. A fix for it (`braindeadinfluence`) was built on
  2026-12-22 from the code default and taken out again the same day.

No hit in motive, mood, relationship or career adders.

## 5. Counters

[31000] gains corrected, [31001] would (runtime switch off: EA's result kept), [31002] errors, [31003] guard (buff
held, its multiplier not in the stored sum: left alone); 31004-31009 spare.

## 6. Proof status

Not run in game yet. Forced repro `skillgainmult-force` (queue `tools/harness/queues/force-skillgainmult-1222.json`,
agent step `skillgainmult_force`): a Sim that holds none of the buffs gets the fairy creative aura effect and Hive
Mind through EA's `BuffManager.AddElement`; EA's `ComputeSkillGainMod` is read for Painting and Logic before, with
and after each buff, switch off then on. Off: Painting rises by the whole multiplier (`verdict: BROKEN`, would 31001
up). On: by multiplier - 1 (`verdict: FIXED`, fixed 31000 up). Logic must not move under the creative aura, both
must be back after removal, errors 0. Midnight Mud Buzz, Genius IQ, the mind aura and the projecting fairy run the
same hook path and are judged by the counters in normal play.

On a 4x or streamed world: no world scan, no cache; the work is per skill gain of one Sim.
