# 2053: three EA genetics bugs (body hair, Magic in the Air occult, plant clone traits)

2026-12-14. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switches (all default on, each with a `...hh` twin on, EA bugs so household Sims too): `bodyhairmom`,
`magicairoccult`, `plantcloneoutcome`. Code: `mods/ts3fixes/src/GenFix1214.cs`, rules in `GenFix1214Core.cs`, self-check
`tools/selftest/genfix1214` (9 rows), status op `GenFix1214Check`. Counters 23640-23649, nothing saved.

1. **bodyhairmom** [verified]. `Genetics.MakeDescendant`: `if (num < kMom) flag3 |= InheritBodyHairstyle(baby, mom); if (!flag3 || num < kDad + kMom) InheritBodyHairstyle(baby, dad);` Once mom's branch ran the second test is true too, so dad always overwrote mom. Hook on `InheritBodyHairstyle` (only caller): a call on a baby whose previous call copied something is skipped; EA's fallback (dad when mom copied nothing) stays.
2. **magicairoccult** [verified]. `Pregnancy.mChanceOfRandomOccultMutation` (raised by Magic in the Air) is read only in `OccultToInherit`, called only by `PetPregnancy`. Hooks on `Genetics.MakeBaby` / `MakeCustomizedBaby` (the two calls in `Pregnancy.CreateNewborns`): after EA, a baby with no occult rolls the chance (read from `mom.Pregnancy`) and takes EA's `ChooseARandomOccultMutation()` (its disallowed list applies), applied as `MakeDescendant` does (Fairy: supernatural data and wings first). The fixed counter (23644) moves only when `AddOccultType` returns true and the baby has the occult; a roll whose occult EA's `CanAdd` refuses for a newborn counts as refused (23649) and the baby stays as EA made it. Limit: a birth with no `mom.Pregnancy` (adoption) never rolls.
3. **plantcloneoutcome** [verified]. `CloneFromSample.CreateConedPlantSimBaby`: Perfect -> kGoodTraits, Good -> kEvilTraits, Bad -> kNormalTraits; the caller only rolls Bad or Good. EA's own harvest uses Good, Normal, Evil. The hook swaps the two static lists for the call (try/finally restore), so Good reads Normal and Bad reads Evil.

Checked, not fixed: `hairstyleparents`. EA's `MakeDescendant` calls `InheritHairStyle(gender, mom, dad, ...)` against the signature `(gender, dad, mom, ...)`, but the method picks the parent whose gender matches the baby whichever order it gets, so the swap only changes which parent's age picks the hair list in the rare mutation branch (`kMutateHairStyleChance`) and which same-sex parent is tried first: no practical effect, not worth a hook.

Proof: forced repros `bodyhairmom-force` and `magicairoccult-force`, queue `tools/harness/queues/force-pr1131-1221.json`.
Each arm makes one call into EA's code: the pair of `InheritBodyHairstyle` calls `MakeDescendant` makes (mom, then dad)
on a fresh baby with marked parent keys; `Genetics.MakeBaby` with the mother's mutation chance set to 1. Off must give
`verdict: BROKEN`, on `verdict: FIXED`. Counters 23640-23649 (would, fixed, errors per switch); `GenFix1214Check result`
writes one line per switch to ts3native.log. `plantcloneoutcome` has no forced repro (EA's clone call puts a real PlantSim
baby in the household and turns saving off); its would (23646) and fixed (23647) counters show it in normal play. Built
from code, not yet run in game.
