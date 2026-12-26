# 2229. Wand spell success: the full-moon bonus is a quarter of a point, Upgrade rolls with Ice Blast's level (`spellchance`, `spellchancehh`)

2026-12-19, decompiled (ilspycmd) + shipped tuning XML, built from code, not run in game. Default off. Counters 12250-12254
(block 12250-12299, reservation `fixes-12250`). Code: `mods/ts3fixes/src/SpellChance.cs`, rule `SpellChanceCore.cs`,
self-check `tools/selftest/spellchance`. Found by a hand read of the hottest Supernatural methods, then a new
`mixed-scale-sum` check (a 0-1 term added to a sum of percent terms) on `tools/ea-shapes-1219`, which finds only this site
in the decompiled code.

## 1. Bugs [verified, decompiled + tuning XML]

`MagicWand.SuccessChance(Sim, SpellType, int)` and `SuccessChance(Sim, int, int)` give the chance that a witch's spell
works. Every caller rolls it with `RandomUtil.RandomChance`, which takes 0-100:

    BaseSuccessChance + skill * kSkillLevelSuccessRateMultiplier - spellLevel * kSpellLevelSuccessRateMultiplier
      - (low on magic ? kDangerouslyLowExtraSpellFailChance : 0) - (skeptic ? bump : 0)
      + kMoonPhaseSuccessRateModifier[World.GetLunarPhase()]

Shipped values: base 80 (Magic Hands 100), 3 per skill level, 4 per spell level, 10 when low on magic ("Range: 0-100"),
all in percent. The moon row ships as `0.25, 0, 0, 0, 0, 0, 0, 0` (code default `0.2, 0, 0, 0, -0.2, 0, 0, 0`), with
the comment "Added to spell success rate based on phase of the moon". On the 0-100 roll that is a quarter of one percent:
the full moon does nothing to spells. The sibling row `kMoonPhaseMotiveDrainMultiplier` (0.5 at full moon) works as a
multiplier, so the full moon is meant to help witches. EA's code default also has the new moon at -0.2, a malus that
equally does nothing.

`MagicWand.MagicallyUpgrade.Run` rolls `SuccessChance(Actor, SpellType.IceBlast, level)` (IL `ldc.i4.5`). Every other
spell asks for its own type. `kSpellLevels` ships Ice Blast at 2 and Upgrade at 3, so the Upgrade spell is 4 points easier
than EA's own table says (and it unlocks at level 3, its own entry).

Player view: a witch casting under a full moon fails as often as on any other night.

## 2. Fix

With the switch for the caster's scope on, a hook on both overloads runs EA's `SuccessChance`, then adds:

- the moon entry times `(MoonScale - 1)`: `MoonScale` is 100 when every entry of the row is within -1..1 and one is not 0
  (EA's shipped scale), else 1 (EA unchanged, for a mod that already retuned the row to percents). With the shipped row
  the full moon adds 25 points in all;
- for the Upgrade roll only (spell asked = Ice Blast and the caster's current interaction is `MagicallyUpgrade`):
  `(kSpellLevels[IceBlast] - kSpellLevels[Upgrade]) * kSpellLevelSuccessRateMultiplier` (-4 shipped).

A Depleted Magic caster keeps EA's 0 (spells always fail). No tuning value changes. A missing field (another game
version) or any error leaves EA's result.

Scope: spell outcomes change household Sims (charms, curses, toads), so a caster of the active household, or of unknown
scope, needs `spellchancehh`; `spellchance` covers NPC casters. Both hooks install only when either switch is True at
load (`ApplySpellChance` from `ApplyTuned`); the runtime switches decide per call. No save-path code.

## 3. Counters

| Slot | Meaning |
|---|---|
| 12250 | rolls whose moon term was scaled |
| 12251 | Upgrade rolls moved to Upgrade's own level |
| 12252 | of the changed rolls, a household caster |
| 12253 | would change (switch off for the caster's scope) |
| 12254 | errors (EA's result kept) |

12255-12299 spare.

## 4. Proof status

Built, not run in game. `tools/selftest/spellchance/run.ts`: 18 rule rows (shipped row, code-default row, percent row,
mixed, empty, NaN, Upgrade levels, scope), wiring checks by source text, 7/7 hand mutants killed. In game: switch on, a
witch casts at full moon and on another night; counter 12250 counts the full-moon casts, 12251 the Upgrade casts.

## 5. Leads not built (same pass)

- `MagicWand.PracticeSpellCasting` rolls with `SpellType.GoodLuckCharm` (level 1): may be intended for practice.
