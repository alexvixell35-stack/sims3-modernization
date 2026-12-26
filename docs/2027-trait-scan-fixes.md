# 2027: six EA trait defects

2026-12-14. Static: decompiled game code (the same in simler90's core) and the trait XML (instance 905E2204EBCAC0B6 in
GameplayData.package). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (default on; `traitinheritweight`, its `hh` and `traitrandomweight` are off since v0.3.6): `traitinheritweight`, `traitrandomweight`, `lovestoswimscuba`, `traitrollconflicts`,
`couchpotatojog`, `hydrophobicpetpuddle`; each but `traitrandomweight` has an `...hh` switch. The base switch never acts
when a household, selected or unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA bug and the
fix keeps EA's own path). Code: `mods/ts3fixes/src/TraitScan.cs`, rules in `TraitScanCore.cs`, self-check
`tools/selftest/traitscan` (41 rows), repro `traitscan-check`, status op `TraitScanCheck`. Counters 22480-22519 (below), nothing saved, no
Sim's existing traits change.

Scope of a trait roll: a newborn has no household while its traits are rolled, so its parents give the scope (any parent
in scope = household). A Sim made with no parents (a generated townie, service Sim, adopted pet) has no household yet: it
is unknown scope, so only the `hh` switch covers it. With the defaults both are on.

## 1. `traitinheritweight`: an inherited trait is drawn with another trait's weight [verified]

- `Genetics.SelectGeneticTrait`, grandparent and parent branches (when no negative trait was picked yet): the weight list
  is built `AddWeights(pos)` then `AddWeights(neg)`, but the index is decoded negatives first (`index < neg.Count` is
  `neg[index]`, else `pos[index - neg.Count]`). The random branch builds negatives first and is right.
- Effect: a parent with Insane (weight 1) next to two positive traits (20 each) passes Insane at 20 in 41, not 1 in 41;
  the positive traits trade weights among themselves.
- Fix (reworked 2026-12-16; his PR's hook ran a retyped copy of the method): EA's `SelectGeneticTrait` always runs.
  While it runs with the fix on and `foundNeg` false, a second hook on EA's `Genetics.AddWeights` acts: an add of the
  grandparent or parent positive list to an empty weight list first adds that branch's negative list (EA's
  `AddWeights`), and EA's next add of that negative list to the same weight list is skipped. The list is then built in
  decode order; the draw, the decode and `AddTraitToBaby` are EA's. The random branch passes other list objects, so its
  adds stay EA's. With `foundNeg` true EA adds the positive list only and the hook does nothing. Rules:
  `TraitScanCore.IwNegFirst` / `IwSkipNeg`.
- [inferred, from his PR's reading of the method] EA builds these two lists with `AddWeights(list, pos)` then
  `AddWeights(list, neg)` on a new list, and `AddWeights` is `static void (List<float>, List<Trait>)`. If either is
  wrong the hook never sees the pattern (or the swap is refused, named in the applied log) and the game draws as EA
  does. Fact request R7-TIW below.
- Scope: `InheritTraits` (the only caller) passes the parents' scope; `hh` for household parents.

## 2. `traitrandomweight`: 11 visible traits are never rolled [verified data, inferred intent]

- The XML's first (default) row has `RandomWeight 0`. These visible, non-reward traits leave the column empty:
  EnvironmentallyConscious, Perceptive, BornSalesman, Eccentric, Dramatic (Ambitions), Shy, XFactor (Late Night),
  Rebellious (Generations), ShyPet (Pets), LovesTheCold, LovesTheHeat (Seasons). Every other visible personality trait has
  a weight (1 to 20); every other pet trait has 5.
- Readers: `Genetics.AddWeights` (newborn genetics), `Genetics.AssignTraits` remainder roll (generated Sims, the rest of
  a newborn's traits), `GeneticsPet.AddGeneticTraitToPet`. `RandomUtil.GetWeightedIndex` never returns a 0-weight entry
  that has a positive one before it, so these traits are never rolled and never inherited.
- Fix: while one of those EA methods runs (the roll scope of section 4), each listed trait whose weight is 0 weighs the
  median weight of the visible traits that share an age/species flag with it; when the outermost roll ends EA's 0 is
  written back. The weight is a field of a private struct in `Trait`, written through reflection; the status line counts
  writes that did not take (`weight-fails`).
- Medians from the shipped XML: 10 for the ten human traits (89 weighted human traits), 5 for ShyPet. The status line
  prints the medians the game computed.
- Not listed: UntrainedHorse (a horse's training state, `CanBeLearnedRandomly` False). Shy also has
  `CanBeLearnedRandomly` False, so it stays out of the random roll; its weight only lets a Shy parent pass it on, as EA's
  other non-random personality traits (Brooding, LovesToSwim, Sailor and more, weight 5) do. Custom traits are never
  touched.
- One switch: it changes only the game's own rolls and no existing Sim.

## 3. `lovestoswimscuba`: the scuba gain of Loves to Swim is never taken back [verified]

- `TraitManager.AddTraitSkillGainModifiers` adds `kLovesToSwimScubaDivingSkillMultiplier - 1` (0.5) to the ScubaDiving
  gain modifier; `RemoveTraitSkillGainModifiers` has no LovesToSwim case. The modifier dictionary is saved (it is only
  rebuilt on load when it is null), so each loss and re-add stacks another +50%.
- Fix: after EA's method, for LovesToSwim, the same amount is subtracted with EA's `SubtractFromSkillGainModifier`, only
  while the modifier still holds at least that much (never below what was added; no double removal). The one hook is on
  the method EA calls from `RemoveTraitEffects`.
- A modifier that already stacked in a save stays (no Sim data is rewritten); it shrinks only as the trait is lost again.

## 4. `traitrollconflicts`: contradicting traits rolled together [verified]

- Pairs without a shared conflict set: Good (sets 14, 37, 49) / Mean Spirited (47); GeniusPet / CluelessPet;
  LoyalPet / IndependentPet; FriendlyPet (1002) / ShyPet; LovesTheCold / LovesTheHeat. Good avoids the Insulting
  commodity Mean Spirited desires; `HealthManager` picks Heat over Cold, `Motive` applies both.
- `TraitManager.IsConflictingTrait` only asks `DoTraitsConflict` when the new trait has set numbers; eight of the ten
  traits have none, so a `DoTraitsConflict` postfix would never be asked. The fix is a postfix on `IsConflictingTrait`.
- Scope (game picks only): `Genetics.InheritTraits` (newborn genetics, also inside an interactive birth),
  `Genetics.AssignTraits` when not interactive (generated Sims, the rest of a newborn's traits), `GeneticsPet.AssignTraits`
  (pets, random and newborn), `TraitManager.AddRandomTrait` and `RandomizeTraitsDuringGameplay` (random trait gifts:
  Delusional, Frankenstein, clones, adoption pets, service Sims, the brain machine, the randomize reward). Inside the
  scope, and only for the Sim being rolled, `IsConflictingTrait` also answers true for the partner of a pair the Sim has,
  so EA's own filters skip it. CAS, the newborn trait picker and any player pick are outside the scope.

## 5. `couchpotatojog`: the Couch Potato workout gate is missing on jogging [verified]

- `AthleticGameObject.WorkOut.Definition.Test` refuses a Couch Potato whose mood is below
  `TraitTuning.CouchPotatoMoodForWorkOut` (autonomous and user-directed, with the `CouchPotatoTraitGreyedTooltip`).
  `Terrain.GoJogging` and `Terrain.JogHere` test Fatigued and vampires only.
- Fix: after EA's Test passes, the same test with the same tunable; the tooltip is EA's WorkOut string.

## 6. `hydrophobicpetpuddle`: Hydrophobic dogs play in puddles [verified]

- `Sim.PlayInPuddle` and `Terrain.PlayInPuddle` refuse an autonomous NeatPet only. After EA's Test passes, an autonomous
  HydrophobicPet is refused as well; user-directed play stays.
- No overlap with docs/2025 (`fix/simbot-water-1213`): its `hydrophobicwaterplay` hooks `Sprinkler.PlayWithSprinkler`,
  `Sim.AutonomousSplashInPuddle` and the water balloon fight for human Hydrophobic Sims, not the pet puddle tests.

## Not built

- `nomessesshower`: Makes No Messes is checked in `Bathtub`, `Shower.cs:124` and `AllInOneBathroom.cs:352`, not in the
  main shower exit (`Shower.cs:567`) and `AllInOneBathroom.cs:298`. The trait is hidden (maids, resort maintenance), the
  case needs a Slob maid, and a fix needs a copy of a long `Run` or a scoped `PuddleManager.AddPuddle` filter. Low
  priority, not small.
- Pet sprinkler (`Sprinkler.PlayWithSprinklerPet`): no trait gate at all in EA, so there is no EA gate to extend.
- Night Owl homework Fun: `DoHomework`, `GetHelpWithHomework` and `DoHomeworkWith` apply `NightOwlFunModifier` past
  bedtime, `CopyHomework` and `HelpWithHomework` do not (Workaholic is in all five). A real sibling gap, Fun only; a fix
  needs a copy of `Run`.
- Checked, no gap: Terrarium (Coward is in Watch's liking and the environment score; Radiation Experiment and Release
  are not watch actions), TV Watch Home Movie (a disc picker, so user-directed; it queues WatchTV, which has the AntiTV handling),
  Shuffleboard / Dartboard (Party Animal only flavours the loop cheers; Join / PlayWith push the loops), PetBowl (PiggyPet
  is in the eat paths, not in the human fill actions).
- Snow: `Sim.cs:60691` and `SeasonsManager.cs:4062` test LovesTheHeat only (design unclear).

## Status line

`TraitScanCheck status`: `hooks=n/13`, per fix how often it acted this session (`traitinheritweight` = weight lists
built in decode order (negative lists added first by the AddWeights hook), `traitrandomweight` = rolls with the weights in place, `weight-fails`, `lovestoswimscuba` = gains
taken back, `traitrollconflicts` = pair conflicts answered, `couchpotatojog` / `hydrophobicpetpuddle` = tests refused),
`errors`, `not-found`, `medians` and `switches` (11 digits: inherit pair, randomweight, then the four pairs).

## Fact request R7-TIW (2026-12-16, for the rework of section 1)

- Method: `Sims3.Gameplay.CAS.Genetics.SelectGeneticTrait` (the 12-argument overload) and `Genetics.AddWeights`.
- Questions: (1) is `AddWeights` a static method taking `(List<float>, List<Trait>)` and returning void? (2) in the
  grandparent and parent branches with `foundNeg` false, does each loop pass build a new weight list with exactly
  `AddWeights(list, pos)` then `AddWeights(list, neg)`, nothing between them? (3) are `AddWeights`'s other callers
  (`InheritTraits`, pets) ever reached from inside `SelectGeneticTrait`? (4) does `SelectGeneticTrait` or anything it
  calls yield (Simulator.Sleep or a wait)?
- Why: the reworked fix reorders those two adds through EA's own `AddWeights` instead of a copy of the method. A
  different call shape makes the hook do nothing (EA's draw, the bug stays); a yield would let another task see the
  armed lists.


## Counters and forced repros

Counters (block 22480-22519): 22480 errors for all six; per fix `fixed` / `would` (the case seen with the switch off, EA's
result kept): traitinheritweight 22481 / 22482, traitrandomweight 22483 / 22484 (22485 failed weight writes),
lovestoswimscuba 22486 / 22487, traitrollconflicts 22488 / 22489, couchpotatojog 22490 / 22491, hydrophobicpetpuddle
22492 / 22493. `TraitScanCheck "result <switch>"` writes `<switch> result (switch on|off): would .., fixed .., errors ..`
to ts3native.log. Forced repros `<switch>-force` (agent steps `<switch>_force`, ForceTraitScanHandlers.cs), one job each in
`tools/harness/queues/force-pr1102-1221.json`: off must say BROKEN with `would` up, on FIXED with `fixed` up and errors 0.
Game runs of 2026-12-21 and 12-26, switch off: Mean Spirited was added next to Good and the scuba gain stayed at 0.15 after
Loves to Swim was removed, but the repros read the counter one slot too low and said NOBUG. The jog step (no Athletic skill,
no point 20 m away) and the puddle step (no puddle) never reached EA's typed Test. Repaired 2026-12-26 (GoJogging instead of
JogHere, a real puddle, set-up to undo in one command); the repaired steps have not run in game yet.
