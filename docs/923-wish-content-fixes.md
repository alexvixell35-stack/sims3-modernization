# 923. Wish content fixes: nine EA bugs in single wishes

Nine wishes, or groups of wishes, that EA's own code next to them shows were meant to work otherwise. Each fix is its own
`ts3fixes` switch, default off, in `mods/ts3fixes/src/WishContent.cs` (rules in `WishContentCore.cs`, offline self-check
`tools/selftest/wishcontent`). Counters 5520-5540, 5544-5546 and 5560-5562 (docs/registry.md). The engine-level wish fixes are docs/619 and docs/623;
this doc is about the content of single wishes.

Found while porting fixes from a private wish mod (its EA-bug part only); each finding below was read again in the decompiled
game code (patch 1.67) before it was built. Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** =
our reading, not yet checked in game. Line numbers are those of an ILSpy export of `Sims3GameplaySystems` /
`Sims3GameplayObjects`.

## §1 `wishlikingempty`: wishes with a liking condition and no relationship types (5520-5523)

- **The bug [verified]:** `DreamNodeInstance`'s constructor (486-498) turns an empty careers list and an empty mood-flavor list
  into `null` (`Count == 0 ? null : list`), but stores the relationship list as it is. The tree loader always builds that list
  (`DreamsAndPromisesManager` 2393-2398: `new List<LongTermRelationshipTypes>()`, then one entry per `<Relationships>` child),
  so a node that names no relationship type gets an empty list, never `null`.
- `RelationshipScore` (676-692) reads `null` as "any relationship: score the liking" and a list as "only these types": an
  empty list contains no type, so it returns 0 for every Sim. EA's `null` branch is unreachable.
- **Effect [verified, `ActiveDreamNode` 1471-1480]:** the weight function adds `RelationshipWeight * RelationshipScore`, and a
  node with the zero-relationship exclusion returns -1 (not offered) when the score is 0. So a wish with a liking condition and
  no relationship types is never offered when it has that exclusion, and its liking weight counts nothing when it has not.
  How many trees have such nodes: the in-game check counts them (below).
- **Fix:** before EA's `RelationshipScore`, an empty relationship list is set to `null` (EA's own value for "any"). The list
  object is kept and put back when the switch goes off. Lists that name types are never touched.
- **Check:** `Ts3Fixes.Fixes.WishLikingEmptyCheck run` walks every wish tree, counts the liking wishes with an empty list and
  those of them with the exclusion, and scores one for the selected Sim and the Sim it likes most (off: 0 = BROKEN, on: the
  liking score = FIXED). Control: every list the switch replaced was empty. When no real list is left to score (another installed mod can turn these lists to null at load: in `wishcontent-1207` the switch nulled 552 lists in its first 2 s on, and the two reruns found none on or off), the check scores a test node of its own instead (no relationship types, liking range -100..100, built with EA's constructor; taken back out of the replaced and seen lists and of counter 5521).

## §2 `wishfortunebranch`: the Fortune Teller lifetime wishes (5524-5525)

- **[verified]** `Level10OfFortuneTellerScamArtistBranchMajorDreamCheckFunction` (5387-5390) checks the branch `"Mystic"`, and
  `Level10OfFortuneTellerMysticBranchMajorDreamCheckFunction` (5393-5396) checks `"ScamArtist"`. The two feedback functions
  (6002-6011) pass their own branch. A check function runs when the wish is born and at retests, so reaching level 10 in one
  branch can complete the other branch's lifetime wish.
- **Fix:** each hooked check calls the other one's original body, which tests the branch the wish names.

## §3 `wishfightwinner`: the occult fight wishes (5526-5528)

- **[verified]** A social sends one `SocialEvent` per Sim (`SocialEvent` 32-40): `WasRecipient` marks the copy of the Sim
  the social targeted, and `ActorWonFight` is about the social's actor (`social.ActorWinsFight`). On the recipient's copy the
  actor is the other Sim. EA's own `FightHelper` (3310-3318) reads the copy owner's win as
  `ActorWonFight ? !WasRecipient : WasRecipient`.
- `VampireWinsMummyFightFeedbackFunction` (4575-4581) and `WinAFightWithAnOccultFeedbackFunction` (4792-4798) test
  `ActorWonFight` alone. A Sim attacked by a mummy (or an occult Sim) that lost the fight fulfils "win a fight", and one that
  was attacked and won does not.
- **Fix:** on a "Fight!" social event where the two readings differ, the hook answers with FightHelper's reading and EA's
  other tests (the mummy target; the occult subject through EA's `IsTargetSubjectOccultFeedbackFunction`). Every other event
  runs EA's function.

## §4 `wishcaninelittle`: Canine Companion (5529-5531)

- **[verified]** `CanineCompanionCheckFunction` (5629-5635) counts dog friends with `AllDogsMask`; the completion function
  `CanineCompanionFeedbackFunction` (6299-6302) counts `AllDogsMask | AllLittleDogsMask`. A Sim whose dog friends include
  little dogs is not complete at the check but would be at the next completion event.
- **Fix:** when EA's check would not complete and counting little dogs reaches the number, the check completes.

## §5 `wishfashionadvice`: "Give fashion advice" (5532-5534)

- **[verified]** `EventTypeId.kGaveFashionAdvice` is named only in the enum: nothing in `Sims3GameplaySystems`,
  `Sims3GameplayObjects`, `Sims3StoreObjects` or `UI` sends it, so the stylist's "Give fashion advice" wish never completes.
- `Stylist.FinishGiveFashionAdvice.OnFashionInteractionFinishing` (Stylist.cs 932-936) is where the advice ends: EA sends
  `kGaveMakeover` (stylist, client) and `kGotMakeover` (client, stylist) there. `FinishGiveBadMakeover` overrides the step
  (1027-1034) and does not call it.
- **Fix:** after EA's step, for `FinishGiveFashionAdvice` itself, `kGaveFashionAdvice` is sent with the same Sims as
  `kGaveMakeover`. The hooked method is virtual; `KeepVirtual` (docs/536) keeps the bad makeover's override dispatching.

## §6 `wishgolfrange`: "Break a Driving Range Record at $object" (5535-5537)

- **[verified]** The wish (primitive 203586784, EP6) has subject type `Object`: the tee in its text. Its check function
  `GolfNotRecordHolderCheckFunction` tests that tee (`node.Subject.mObject`): the wish shows while the Sim does not hold its
  record. Its completion function `GolfRecordHolderFeedbackFunction` tests only that the event's tee
  (`e.TargetObject as DrivingRangeGolfTee`) has the Sim as record holder, any tee. The sibling "Play Some Golf at $object"
  uses `ObjectMatchesSubjectFeedbackFunction`, which does test the tee.
- So a record broken at another driving range completes the wish for this one.
- **Fix:** when EA's function completes and the wish has a tee subject, the completion counts only if the event's tee is that
  tee. A wish with no tee subject keeps EA's answer.

## §7 `wishlifetimeload`: the lifetime wish after a tree change (5538-5540)

- **[verified]** `DreamsAndPromisesManager.OnLoadFixup(refreshTrees)` drops every active node whose tree is in
  `refreshTrees` (its hash differs from the save's: a patch, an expansion, a tree mod). For a dream node it also calls
  `RemoveDisplayedPromiseNode`, which empties promise slot 0 when the node is the lifetime wish. It then activates the
  refreshed trees' roots again, but nothing promises the lifetime wish again: `TryAddLifetimeWish` is called only at a new
  Sim (`SetupForNewSim`, when no node is left at all), at export (`CreateFromExportData`), at age-up, in CAS and from the
  lifetime wish dialog. `LifetimeWishNode` keeps pointing at the dropped node, so `ValidateLifetimeWishes` sees a supported
  node and shows no dialog. The Sim keeps its lifetime wish id, and the slot stays empty.
- **Fix:** the hook notes a manager whose slot 0 held a lifetime wish before `OnLoadFixup` and is empty after. Once the world
  has loaded, EA's `TryAddLifetimeWish` runs for it if the slot is still empty, the Sim has not completed its lifetime wish,
  the manager is still the Sim's, and `sMajorWishes` knows the id. For an id it does not know, `TryAddLifetimeWish` picks a
  random new lifetime wish, so it is never called for one. It does not run inside `OnLoadFixup`: it tests the wish and sends
  `kPromisedLifetimeDream`, and other objects are still loading there.
- **[inferred]** Not seen in game: the trigger needs a save whose lifetime wish tree changed since it was made.

## §8 `wishmealsubject`: meal-quality wishes about one meal (5544-5546)

- **[verified]** `DreamsAndPromisesDelegateFunctions.IsMealAtQualityOrBetter` tests only the meal's quality. It is the
  completion of "Make / Eat a perfect $meal", "Serve a great / perfect $meal" and "Make a great / outstanding or better
  $meal"; `CookAMealWithPerfectIngredientsFeedbackFunction` ("Cook $meal with perfect ingredients") tests only the
  ingredients. Their siblings test the wish's meal: `CookAMealFeedbackFunction` and `GetAMealFeedbackFunction` call
  `MealMatchesSubject` / `RecipeMatchesSubject`, and the shared check function `BaseMealCheckFunction` validates that meal.
- **[measured, offline]** Several of these nodes do carry a meal: "Make a perfect $meal", "Serve a perfect $meal" and
  "Cook $meal with perfect ingredients" inherit it from "Cook $meal"; "Eat a perfect $meal" has the fixed subject
  PeanutButterAndJelly. Any perfect meal completes them. Found by the tree audit (docs/924 §5.1, pattern C6).
- **Fix:** when EA's function completes and the wish has a meal subject, the completion counts only if the meal's recipe
  is that meal (EA's `RecipeMatchesSubject` rule). A wish with no meal subject keeps EA's answer.

## §9 `wishgatedweighthh`: weightless wishes with a trait test or zero check (5560-5562)

- **[verified]** `ActiveDreamNode.CalculateWeight` starts with `num = 1` when all six weights (age, traits, liking, mood,
  career, skill) are 0, and returns that 1 at once when the wish has no zero check and no required or excluded trait.
  With a required or excluded trait or a zero check it runs those tests (each can return -1, never offered), adds nothing
  (every weight is 0) and returns `num / 100f`: 0.01. The `/ 100` turns a weighted sum (weights up to 100 times scores
  0-1) into 0-1; the 1 it divides here is already on that scale.
- **[verified]** What the weight does: `CalculateAdvertisement` returns `weight * (MaxAdvertisement - MinAdvertisement) *
  lifetime + MinAdvertisement`, and `SelectDreamsToDisplay` draws one of a completed wish's scored children with
  `RandomUtil.GetWeightedRandomObjectFromList`. With the defaults (0-100) a plain weightless wish advertises 100 and the
  same wish with a trait test 1, so it comes up 1/100 as often as a plain sibling.
- **[measured, offline]** EA's trees (local copies of all packs, 492 trees): 8,386 visible nodes, 6,381 of them with all
  weights 0. 3,319 of those have a trait test or zero check: 1,823 a required or excluded trait (the most common required
  ones: the fairy, witch and robot hidden traits, Snob, BookWorm, Evil, ComputerWhiz, Artistic, Neat), 1,496 a zero check
  only, on 938 primitives. These are the wishes EA wrote for one kind of Sim, offered at 1/100 the rate of the generic ones.
- **Fix:** a wish with all six weights 0 that passes its tests gets weight 1, as EA's other weightless wishes. A failed test
  (-1) and every weighted wish keep EA's value. Household-visible (which wishes a player's Sims get), so the switch ends in
  `hh`.
- **Check:** `WishGatedWeightCheck` makes one such wish for the selected Sim (`CreateNodeForPotentialStartTesting`: the
  node only, no listener) and asks EA for its advertisement: weight 0.01 with the switch off, 1 with it on. Control: a
  weightless wish with no test gets 1 either way. The check's own call is taken off the counters.

## Checked and left out

- **Watch the Holo TV:** `WatchHoloTvFeedbackFunction` reads `node.Owner.CurrentInteraction.Target` with no null check. The
  `kWatchedTv` senders are TV and movie screen interactions (the Sim's current interaction is the watching) and the career's
  "take it easy" tone at work (the Sim is in its rabbit hole interaction). A null current interaction was not found on any of
  these paths, and `wishfeedbackkeep` (docs/623 §2) already keeps the listener if the function throws.
- **Befriend a pet:** `BeFriendsWithAPetStartFunction` makes its subjects with type `Sim` for a wish whose subject type is
  `Pet` [verified]. What that changes for the start node and its children was not traced [inferred], so it is not built.
- **docs/619 finding 11** (`PromiseDream` returns true when no slot took the node): every caller ignores the result
  (`DreamsAndPromisesModel.DreamPromised`, `TryAddLifetimeWish`), so it changes nothing.

## Not built here

- `kPerformSweetMove` (band "Do a sweet move at a gig") is also never sent. Where a sweet move really plays, and whether the
  wish is only meant at a gig, is not read yet.
- `kInvitedSimToStay` has no interaction at all; the wish can never complete. A fix would be new content.
- Two other candidates were left out as judgment calls: "Learn a recipe using fish" tests only the recipe's first ingredient
  (it may mean the main ingredient), and the cheating wish counts a rejected flirt (trying may be meant to count).

## Status

- 2026-12-07 (night): §9 added, default off; offline self-check 41/41; swap-stack audit row added (the method can reach a
  yield through `RelationshipScore`: stub remap). In game: NOT RUN (queue `wishcontent-1207`).

- 2026-12-07: built, default off; offline self-check 25/25; swap-stack audit rows added. In game: NOT RUN yet (queue
  `wishcontent-1207`).
- 2026-12-07: §8 added, default off; offline self-check 36/36; swap-stack audit rows added. In game: NOT RUN.
- 2026-12-07: §6 and §7 added, default off; offline self-check 32/32; swap-stack audit rows added (`OnLoadFixup` can
  yield, so its hook has a stub). In game: NOT RUN yet (queue `wishcontent-1207`, live-path check for all seven).
