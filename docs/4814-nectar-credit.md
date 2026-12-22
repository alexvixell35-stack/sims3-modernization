# 4814: A sold nectar bottle credits its maker (`nectarcredit`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `nectarcredit` (tuning `kNectarCredit`), default ON: a logic improvement over an EA shortcut. Counters 42540-42542 (42543-42549 spare). Code: `mods/ts3fixes/src/NectarCredit.cs`, check `NectarCreditChecks.cs`.

## Cause

- [verified, decompiled `GameObject.NotifySellBase(Sim, int)`] For an `INectarBottle`, EA calls the seller's `NectarSkill.SellNectarBottle` (sale stats). Then it loops `seller.Household.Sims` and calls `NectarSkill.UpdateXpForEarningMoney(value)` for each Sim with the skill.
- [verified, `Skill.UpdateXpForEarningMoney`] That call feeds the Sim's skill-based career (`UpdateXpForEarningMoneyFromSkill`: money earned and career XP).
- So each household nectar maker gets the full sale. A bottle the household bought counts too, and the maker of a bottle sold by someone else gets nothing.
- The branch is a copy of the gardening branch above it, where harvestables have no grower. The sibling branches use the maker: inventions credit the `Inventor`, sculptures the sculptor (`SoldFor`), paintings and photos the `Artist`. `NectarBottle` keeps its maker (`INectarBottle.Creator`). This looks like saved effort, not design.

## Fix

- For a bottle with a valid `Creator`, only the Creator's `NectarSkill` gets `UpdateXpForEarningMoney`, as for inventions.
- A bottle with no valid Creator keeps EA's household loop.
- EA's method runs for every sale. While it runs for such a bottle, a hook on `Skill.UpdateXpForEarningMoney` holds back the credits EA gives to a `NectarSkill`; after it the maker gets the one credit.
- Until 2026-12-22 the hook had its own copy of EA's method for bottles. With `salecredit` (#1632, which corrects the seller inside the same method) that only worked if `salecredit` was installed later. Now the order does not matter.
- Gameplay change: a Nectar Maker career no longer earns from bottles other household Sims made or bought, and a maker now earns from their own bottles sold by others. No EA tuning value changes, and no Sim is moved. The hook goes in only when the switch is on at load.

## Proof status

Pure-check repro `nectarcredit-force`, queue `tools/harness/queues/force-nectarcredit-1222.json` (Baseline-BP-Spring). A real sale needs a made bottle and Nectar Maker careers, and it moves money and career progress, which a repro should not change. `Fixes.NectarCreditCheck("probe")` takes the active household as the seller and an instantiated NPC as the maker, treats every Sim as having the Nectar skill, and runs the hook's credit rule (`NbcCredited`):
- EA credits the household Sims and not the maker: would counter (42540) +1, verdict `BROKEN`.
- The fixed rule credits only the maker: fixed counter (42541) +1, verdict `FIXED`.

`NectarCreditCheck run` covers the rule offline. Built 2026-12-22 from code; not yet run in game.

## Overlap

`salecredit` (#1632) hooks the same method and corrects the seller; both chain in any order. `fix/snalchemy` also hooks `Skill.UpdateXpForEarningMoney`, for another skill; both chain. NRaas and simler90 code were not consulted.
