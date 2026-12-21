# 2033: leftover EA fixes from two audits

2026-12-14. Static: decompiled game code (the same in simler90's core), the shipped social XML and the shipped tuning
XML. Built, not run in game.

Marks: **[verified]** = code or data read end to end; **[inferred]** = follows from the code, not checked in game.

Five items left over from two static audits (pattern hunt 2 §5, §7, §8, §9; moving and traits audit §2). Each was read
again before building. One is built, three are dropped, one is only documented.

Switches: `traitlearnempty` and `traitlearnemptyhh`, both default on. The base switch never acts when a household,
selected or unknown-scope Sim is involved; the `hh` switch widens it to them (EA bug, EA's own path). Code:
`mods/ts3fixes/src/Leftovers.cs`, rule in `LeftoversCore.cs`, self-check `tools/selftest/leftovers` (21 rows), repro
`leftovers-check`, status op `LeftoversCheck`. No counters, nothing saved.

## 1. `traitlearnempty`: an empty target-trait list blocks trait learning [verified; measured in game]

Measured 2026-12-14: in a 20-minute ultra soak on Isla Paradiso (all switches at default) the fix sent 43 trait-learning
rolls to EA's random-trait arm that EA's empty-list branch would have dropped. Errors 0.


- `Relationship.ConsiderLearningAboutTargetSim(Sim, Sim, SocialRule)` runs after every social of the active Sim
  (`SocialInteractionA`, after the feedback). After Observant and the mood notice it picks one arm of an else-if chain:
  1. `LHS.Partner == True`: learn the partner;
  2. `LHS.TargetTraits != null`: learn the first positive entry the target has;
  3. `LHS.TargetIncreasedEffectiveness`: learn a target trait with that effectiveness;
  4. `LHS.TargetReducedEffectiveness`: the same for reduced effectiveness;
  5. `RHS.LearnRandomTrait`: the wealth check, then `ConsiderLearningRandomTrait`.
- `SocialRuleLHSBase`'s XML loader (used for every action's rules, `ActionData`) parses a `Trait` element with
  `TryParseCommaSeparatedListContainingNegations`, which returns an empty, non-null list for a missing attribute. The
  row loader for the general rules keeps `null` for an empty list (`list.Count > 0`).
- Shipped social XML (BaseGame, EP1 to EP11): 3499 LHS rules, every one with a `Trait` element. 85 are partner rules,
  1433 have a positive target trait, the other 1981 have an empty `y` (1942) or only negated entries such as
  `~Friendly` (39). For those 1981 rules arm 2 is taken, can teach nothing, and arms 3 to 5 never run.
- What is lost: 25 RHS in 23 socials set `TUN is="True"` (Chat, Deep Conversation, Share Interests, Tell Story,
  Reminisce, Talk About the Family and others). Their rules all have a `Trait` element, so the random-trait chance
  (`SocialComponent.kPercentChanceOfLearningRandomTrait`, 25 in the shipped tuning, 20 in C#) never applies. 250 of the
  blocked rules also name a target effectiveness (`SE y=` / `remY=`), so arms 3 and 4 are dead too.
- Seen in play [inferred]: the active Sim learns another Sim's traits only through the other paths (Get to Know,
  relationship state changes, Observant, the rule's own learned-trait lists), never from a friendly Chat.
- Fix: a hook around EA's method. When the rule is not a partner rule and its target-trait list has no positive entry,
  the list is set to `null` for the length of EA's call and put back in a `finally`. EA's method then takes arm 3, 4 or 5
  as written. Rules with a positive entry, partner rules and general rules (`null` already) run EA's method unchanged.
- The rule object is shared. EA's method does not yield (trait learning queues Trait Bonding / Trait Incompatibility with
  `AddNext`, notices are shown at once), and the two other readers of `TargetTraits` (`Conversation`, lines 498 and 774)
  treat `null` and an empty list alike, so nothing else can see the change.
- Household rule: EA returns at once unless the first Sim is the active Sim, who is always a player Sim. The base switch
  alone therefore never acts; `traitlearnemptyhh` (on) is what reaches it.
- Not changed: the loader. Making every empty list `null` at load would be wider than this one reader needs.

## 2. Dropped: buff events sent again on travel arrival (pattern hunt 2 §7) [verified]

- The path is right: `LoadBuffsFromTravel` calls `AddBuff(BuffInstance)`, which calls `OnAddition(..., true)`, and the
  four named `OnAddition` methods (Successful Prank, Bee Attack, Fatigued, Past Bed Time) ignore the flag.
- `StoreBuffsForTravel` keeps only buffs with the `Travel` flag. The shipped buff table (one table, 989 buffs; the
  default row has `Travel` False) gives none of the four that flag. 41 buffs travel; each one that overrides
  `OnAddition` either tests `travelReaddition` (Charitable, First Kiss, First Romance, Fulfilled, Heart Broken, Just
  Married, Mummy's Curse, Newly Engaged, Vampire Bite) or sends no event. `AddBuff(BuffInstance)` sends no event itself.
- Nothing fires twice in the shipped game.

## 3. Dropped: Going Wild's shuffle is unused (pattern hunt 2 §8) [verified]

- `BuffGoingWild.OnAddition` shuffles a copy of `kReceivedTraits` and then walks the original. Order matters only when
  `TraitsMaxed()` stops the loop before the third trait.
- The loop above it removes the `kRemovedTraits` the Sim has (shipped: Loner, Coward, Shy, Frugal, Unflirty), then
  random visible traits until three slots are free (`3 - removed`). A Sim at or under its cap (`NumTraitsForAge`, the
  graduate and social-group slots included) has at most `cap - 3` visible traits left, so the third add sees `cap - 1`
  and is never stopped. `CanAddTrait`'s conflict test does not depend on the order.
- Only a Sim already over its trait cap (a mod) can reach the case. Not worth replacing EA's method.

## 4. Dropped: customised baby loses hidden traits when `CurrentTraits` is null (pattern hunt 2 §9) [verified]

- The code is as reported: the re-add of the hidden traits sits inside `if (customizeData.CurrentTraits != null)`.
- No EA path passes `null` with `IsBabyCustomized` set. `CustomizeBabyDNAUI.UpdateTraitGrid` (called when the dialog is
  set up) creates the list, and both Accept handlers pass it to the model. `Hospital.MakeBaby` reads the model's list.
  `Pregnancy.GetCustomizedBabyTraits` / `SetCustomizedBabyTraits` replace `null` with a new list, and
  `SetCustomizedBabydata` keeps the old list when the new one is `null`. No export or import path touches the data.
- Only a mod calling `Genetics.MakeCustomizedBaby` with a null list reaches it.

## 5. Documented only: three furniture predicates in one move (moving and traits audit §2)

- Money (A): `CalculatePlayerFunds` uses `Lot.GetUnfurnishedCost` = `Cost - CostOfNonStayAfterEvictObjects` (native
  `World.StaysAfterEvict`, public and hidden rooms skipped). This is the amount the move sets (`SetFamilyFunds`) and the
  amount the CantAfford test reads.
- Objects (B): `PackFurniture` clones what `Lot.CanObjBePackedOrSold` passes (build/buy flags, `PackForMovingOverride`,
  no sub-objects) into the family inventory. The originals stay on the old lot: `CleanUpForMoving` only cleans, repairs
  and throws away, and `CheckForDuplicateObjects` only handles clones that ended up in a Sim's inventory.
- Picker (B): `GetHouseholdBuyingPowerFunds` colours the map tags. The dialog's funds come back from
  `GetHouseholdFunds` (A) when it updates (`MoveDialogBase.UpdateFunds`) [inferred: after a pick].
- What a player can see: a lot tagged affordable that then says CantAfford, or the reverse, by `A-sum - B-sum`. That is
  the tag only; the move checks and pays with A. Value moves only for objects that one predicate counts and the other
  does not (B but not A: taken and paid; A but not B: neither). Which objects those are depends on the native
  `StaysAfterEvict` flag, which cannot be read offline [inferred]. No case of money or objects lost or duplicated could
  be shown statically, so nothing is built.
- To build later: count `B \ A` and `A \ B` (with their `Value`) on a few furnished lots in game. If either is not
  empty, replace `GetHouseholdBuyingPowerFunds` to use A (the audit's smaller change: the tags then match the move).

## 6. Checks

- `node tools/selftest/leftovers/run.ts`: 21 rows (household gate, the rule, EA's else-if chain as mutants).
- Repro `leftovers-check`: switch off, `LeftoversCheck status`, switches on, `status`. Expected: `hooks=1/1 errors=0
  not-found=none`, switches `01` then `11`.
- `LeftoversCheck status`: how often the target-trait arm was skipped this session.
- Forced repro `traitlearnempty-force`, queue `tools/harness/queues/force-pr1108-1221.json`. The agent step
  `traitlearnempty_force` calls EA's ConsiderLearningAboutTargetSim once for the active Sim, an NPC and a shipped rule with
  an empty target-trait list, switch off then on (hh too). Counters 22720 would, 22721 fixed, 22722 errors;
  `LeftoversCheck result` logs that line. Built from code, not yet run in game.

## 7. Still inferred

- The in-game effect of §1: nothing was run in game. How often a Sim now learns a trait depends on how often the
  blocked rules win, which the XML alone does not say.
- That the hook goes in (`hooks=1/1`): the target resolves at build time, the swap itself runs in game.
- §1 relies on the method running on the sim thread only.
- §5: which objects fall between the two predicates.
