# 6802. What a lost trait leaves behind (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TraitLeftovers.cs`, checks in `TraitLeftoversChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes.
All code claims are [verified, decompiled, shipped XML] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `traitmoodletend` | `kTraitMoodletEnd` | on | 57040 / 57041 / 57042 |
| `skepticskill` | `kSkepticSkill` | on | 57043 / 57044 / 57045 |

57046-57059 are spare.

Traits get lost through this pack's Personality Adjuster and Opposite Personality elixirs, midlife crisis, trait-change rewards and
temporary traits.

## traitmoodletend

Three moodlets that belong to a trait have no timeout in the buff data. All three stay for good when the trait goes:

| Moodlet | Trait | What ends it in EA's code |
|---|---|---|
| Past Bed Time (+10) | Night Owl | `SimUpdate.UpdateTraitRelatedBuff`, which returns first for a Sim without the trait |
| It's Too Early (-10) | Night Owl | the same |
| Anxious to Advance (-15) | Ambitious | a promotion or a skill level, but only while the trait's alarm exists, and `RemoveTraitEffects` deletes that alarm |

Fix: they end when the trait is removed. The hook is on `TraitManager.RemoveElement`, which every way of losing a trait goes through,
also those that skip `RemoveTraitEffects`. Only moodlets with the trait's own origin are touched.

At load, the same moodlets are removed from Sims without the trait.

Siblings, from a sweep of all buffs without a timeout that are added only for a trait: Loner and Workaholic have a removal case; the
Coward, Loves / Hates the Outdoors and Solar chip moodlets have an else branch. These three are the complete list.

## skepticskill

Supernatural Skeptic slows Spellcraft and Spellcasting by 10%. EA counts it in `OnSkillAddition` only, on the day the skill is
learned. The two methods that keep every other skill trait in step (`AddTraitSkillGainModifiers`, `RemoveTraitSkillGainModifiers`)
have no case for it. A Sim who loses the trait keeps the penalty for good, because the table is saved; one who gains it later never
gets it.

Fix: the share follows the trait, for the learned skills only. A skill learned later gets it from EA's `OnSkillAddition`, so it is
never counted twice (the rule of `traitskilldouble`, docs/2911). It is taken back when the trait goes, unless the modifier is 0,
which means it was never counted.

**Visible change:** a Sim who gains the trait while knowing the skill now learns 10% slower. That is EA's tuned effect of the trait.

At load, only two clear cases are repaired: a modifier of exactly the share without the trait (removed), and a modifier of 0 with the
trait and the skill (share added). A modifier mixed with other bonuses, for example from Logic levels, is left alone. One rare case stays
open: a Sim who gained the trait after the skill before this fix, has other bonuses, and loses the trait later gets 10% back that it
never lost.

## Works with

- `traitlistenerremove` and `traitremovenull` (docs/582) swap `RemoveElement` too; `lovestoswimscuba` (docs/2027) swaps
  `RemoveTraitSkillGainModifiers`. The swaps chain. Sibling of `skepticskill` for Loves to Swim.
- `traitskilldouble` (#1471) hooks the skill side and does not list Spellcraft or Spellcasting. No merge order.
- Lead C3 (order of the tests in `UpdateTraitRelatedBuff`) is in another branch; that method is not hooked here.
- The current simler90 core mod (242) leaves every hooked method as EA has it (bodies compared).
- Larger or streamed worlds: one pass over the Sims at load.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`
(`ForceTraitLeftoversHandlers.cs`):

| Repro | What it does |
|---|---|
| `traitmoodletend-force` | An NPC gets Night Owl and Past Bed Time and loses the trait through EA's `RemoveTrait`. |
| `skepticskill-force` | An NPC with Spellcraft gains Supernatural Skeptic and loses it; the gain modifier is read both times. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes the changes back. The
Ambitious moodlet (same helper) and the repairs at load are not forced.

Repro built, not yet run in game.
