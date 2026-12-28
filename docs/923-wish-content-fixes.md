# 923. Wish content fixes: nineteen EA bugs in single wishes

Seventeen wishes, or groups of wishes, that EA's own code next to them shows were meant to work otherwise. Each fix is its own
`ts3fixes` switch, default off at the time (v0.3.5 RC: the twelve with in-game off BROKEN / on FIXED are ON except `wishdateroothh` and `wishpetgatehh`, which rewrite persisted household wish state at load and stay OFF without a save matrix; of the seven code-verified ones six are ON since 2026-12-15 on offline tests only, `wishlifetimeload` stays OFF), in `mods/ts3fixes/src/WishContent.cs` (rules in `WishContentCore.cs`, offline self-check
`tools/selftest/wishcontent`). Counters 5520-5540, 5544-5546, 5560-5577, 5589-5598 and 5606-5608 (docs/registry.md). The engine-level wish fixes are docs/619 and docs/623;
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

## §9 `wishtraitroothh`: four trait trees never open for a Sim who gains the trait later (5560-5563)

- **[verified]** A trait's wishes hang under a hidden root "Have <X> Trait" (75 traits, 96 roots, most in the Traits and
  pet trees). `DreamTree.ActivateTreeForSim` runs the root's check at the Sim's wish setup: `HaveTraitHelperFunction`
  returns `kAutoSatisfy` when the Sim has the trait (the root completes, its hubs start) and `kBecomeActiveButNonVisible`
  when not, and the root then waits for its primitive's `TriggerEvent` with its `FeedbackFunction`. 89 of the 93 "Have
  <X> Trait" primitives name `kTraitGained` and a trait feedback function. Four rows have only the check function: "Have
  Daredevil Trait" (id 3801827184) and World Adventures' "Have Adventurous Trait (EP1)", "Have Disciplined Trait (EP1)"
  and "Have Photographer's Eye Trait (EP1)". `ParseNodePrimitivesFromXmlDbData` then gives them `kEventNone` and
  `DefaultFeedbackFunction`, and `ResetListener` files the root under `kEventNone`, which no code sends. The code has
  `HaveDaredevilTraitFeedbackFunction`, the same one-liner as the other traits'; the three World Adventures traits have
  check functions but no feedback function.
- **Effect:** a Sim who has one of these traits at its wish setup gets the tree; one who gains it later (the trait a
  child or teen picks at age-up, a trait reward) never does. Daredevil: 14 wishes, among them a daily wake-up hub of 7
  Daredevil wishes; Adventurous 4, Disciplined 5, Photographer's Eye 10.
- **Fix:** each "Have <X> Trait" primitive the game loaded with `kEventNone` gets `kTraitGained` and a feedback function
  that passes when the Sim has the trait: EA's `Have<X>TraitFeedbackFunction` where it exists, else one that runs the
  root's own check, which is what EA's `HaveTraitFeedbackHelperFunction` does (found from the loaded data, so a pack that
  already fixes a row is left alone). At world load the waiting roots are re-armed on it; a root whose Sim already has the trait
  (gained before the fix was on) completes the way setup completes it (`SetDebugComplete(kGeneral)`, `SetToUpdate`).
  Switch off: nothing is written; after an on, the trigger goes back to `kEventNone`. Household-visible, so the switch ends
  in `hh`. A Sim not in the world at load is caught up at the next load.
- **Check:** `WishTraitRootCheck` lists the roots found with their trigger and feedback function after a sync: off
  `kEventNone` / `DefaultFeedbackFunction` (BROKEN), on `kTraitGained` / `HaveDaredevilTraitFeedbackFunction` or
  `WcTraitRootFeedback` (FIXED), with
  the counts re-armed and completed. Control: "Have Evil Trait" keeps EA's trigger and function. End to end
  (`WishTraitRootCheck gain`): a Sim whose Daredevil root waits gains Daredevil through EA's `TraitManager.AddElement`
  (which sends `kTraitGained`); off the root's listener is never called (BROKEN), on EA's dispatch calls it and it
  answers Remove, EA's completion (FIXED). The listener is wrapped for the test to see the call: the root's state cannot
  be read after, since the manager processes the completion inside the same `SendEvent` and resets a repeatable root
  with a new listener at once. The trait is taken off again. Control: the same with Evil completes either way.

## §10 `wishnurturinghh`: the Nurturing trait tree asks every wish for Perceptive (5564-5566)

- **[verified, EA data]** The Generations tree "Trait - Nurturing" (instance 0xE6061062CA07D31E) hangs under "Have
  Nurturing Trait". Its three wishes are Learn Cooking (node 3599321090), Learn Charisma (1756314376) and Join the Daycare
  career (1347892204, after "Have no job"). Each one's trait list is a single required Perceptive, an Ambitions trait
  with no tie to them; Perceptive appears nowhere else in the Generations trees. Of the trait trees, this is the
  only tree that asks every wish for a second trait.
- **Effect:** `TraitsScore` returns -1 when a required trait is missing, so a Nurturing Sim who is not also Perceptive
  gets none of its tree's wishes; the tree only works for the rare Nurturing + Perceptive Sim.
- **Fix:** the entry names Nurturing, the trait the tree is about (its root already requires it), on the instances EA
  scores (`DreamsAndPromisesManager.GetNodeInstance`, the lookup `ActiveDreamNode.SetupNodeInstance` uses), at world load
  and at each check run. An entry that does not read "Perceptive, required" is left alone. Switch off: nothing is
  written unless an earlier on changed the entries; then they go back. Household-visible, so the switch ends in `hh`.
- **Check:** `WishNurturingCheck` reads the three lists back: off `Perceptive+` (BROKEN), on `Nurturing+` (FIXED).
  Control: the Diva tree's TV purchase wish (3608424274) keeps `Snob+`.

## §11 `wishphotosalehh`: "Make $n simoleans from photos" can never complete (5567-5569)

- **[verified]** The wish (primitive 3455235203, trigger `kSoldObject`; 11 visible and 7 hidden nodes, in "Photography
  Use" and "Active Career - Skill - Photographer") completes in `MakeNSimoleonsFromPhotosFeedbackFunction`, which only
  counts an `IncrementalEvent` whose target is a `Photograph`, adding its `Increment` to the node's count.
- **[verified]** The game's only `kSoldObject` sender is `GameObject.SendObjectSoldEvent(Sim, float)`. It sends a plain
  `Event` (`EventTracker.SendEvent(EventTypeId.kSoldObject, seller, this)`) and drops the price it is given; the price
  goes only into the fruit-and-vegetable `SoldHarvestablesEvent`. Photo sales (`ImageObject`) come through the one-argument
  overload, which passes the object's value. So the cast never matches and the wish never completes. The challenge
  copy of the same function (`ChallengeDelegateFunctions`) has the same requirement. simler90's core has the same code.
- **Fix:** for a `Photograph`, `SendObjectSoldEvent` sends EA's one `kSoldObject` event as an `IncrementalEvent` with the
  price (EA's own type for money events: tips, bake sales, royalties). `IncrementalEvent` is an `Event`, so every other
  `kSoldObject` listener reads the same actor and target; nothing else listens to it in code. Other objects keep EA's
  path. Household-visible, so the switch ends in `hh`.
- **Check:** `WishPhotoSaleCheck` makes a photo out of world (as the cell phone does) and sells it twice for 250 through
  EA's method. Each `kSoldObject` event goes through EA's own feedback for the wish (made for 400 with EA's
  `DebugCreateOneOffDream`, not listening; `DreamsAndPromisesManager.RunFeedbackFunction`): off the wish never completes
  (BROKEN), on it completes on the second sale (FIXED). Control: exactly one event per sale.
- Found by an offline scan that pairs each feedback function's event casts with the event classes sent for its trigger.
  Its other hits were checked and are not faults: a fallback for the plain event (career levels, `SimDescription`
  subjects, celebrity), an event id held in a variable (band compositions, instrument hours), or a qualified type name
  (travel, martial arts).

## §12 `wishfullmoonhh`: "Is Full Moon" never hears the moonrise (5570-5572)

- **[verified]** "Is Full Moon" (primitive 203587021, trigger `kMoonRise`, hidden, not repeatable, satisfy time 0) sits
  under the repeatable "Become Nighttime" in two trees: the Lunar Cycle tree (after a timer node; 14 visible full-moon
  wishes under it: "Dance under a full moon", "Visit graveyard under a full moon", ...) and the Werewolf tree (3: "Howl
  At Moon", "Scratch Furniture in Werewolf Form", "Hunt As Pack"). Its check and feedback both ask `SimClock.IsNightTime()
  && SimClock.IsFullMoon()`: made on a full-moon night it completes at once, otherwise it waits for `kMoonRise`.
- **[verified]** `LunarCycleManager.TriggerLunarEvents` (an alarm at sunset, every day) sends `kMoonRise` as a
  `LunarCycleEvent`, whose constructor gives no actor, so `Event.Key` is 0. `EventTracker.ProcessEvent` looks up the
  listeners under the event's key and then under key 0; a wish listener registered with an owner
  (`ActiveDreamNode.ResetListener`: owner unless `IsSatisfiableByThirdParty`) sits under the owner's key, so a key-0
  event never reaches it. The node is hidden, so `RetestVisibleNodes` never re-runs its check either. Made on a night
  without a full moon, it waits for good; `IsNodeAlreadyActive` then throws away every later copy "Become Nighttime"
  makes, so after one such night the 17 full-moon wishes are no longer offered. simler90's core has the same code.
- **[verified]** EA's pattern: an offline scan of every event sent only without an actor (`SendEvent(EventTypeId)` and
  event classes whose constructor passes no actor) finds six wish primitives on them. Four are marked
  `SatisfiableByThirdParty` in EA's data (Become Daytime, Become Nighttime, Apply Holiday House Lights, Clean entire
  house); "Is Full Moon" is not, and "Put on Exhibition" is in no tree.
- **[measured]** The wish census (a local diagnostic build that counts every wish listener's calls; 60 min of ultra on
  Baseline-BP-Spring, run twice, every switch off): each Sim's "Is Full Moon" nodes listened through all 21 samples in
  both runs and were called 0 times, while the moon rose every game night.
- **Fix:** with the switch on, `DreamNodePrimitive.IsSatisfiableByThirdParty` answers true for "Is Full Moon", EA's flag
  for its other wishes on events with no actor. New nodes listen with no owner; the next full moon's moonrise completes a
  waiting node, and the full-moon wishes are offered that night. A node already waiting is re-registered by EA's own
  `OnLoadFixup` at the next load (it calls `ResetListener` for third-party nodes). Household-visible: `hh`.
- **Check:** `WishFullMoonCheck` makes an "Is Full Moon" node with EA's `DebugCreateOneOffDream` (no listener yet),
  registers it with EA's `ResetListener`, and reads the key `EventTracker` filed it under: the owner's key off (the
  moonrise cannot reach it: BROKEN), key 0 on (FIXED). Controls: EA's moonrise event has key 0, and a node of EA's
  third-party "Become Nighttime" sits under key 0 both ways. It does not send a moonrise (werewolves, fairies and
  zombies listen to it).

## §13 `wishpetgatehh`: the pet gates wait for good when the household has no such pet (5573-5577)

- **[verified]** "Have Pet / Dog / Cat / Horse" (primitives 202586680-202586683) are hidden gates with no trigger event
  (the loader gives them `kEventNone`) and no feedback function. Their checks (`HaveA<Pet>CheckFunction`) answer
  `kAutoSatisfy` when the Sim's household has that pet, and `kBecomeActive` when not. EA's matching "Have No <pet>" gates
  answer `kThrowAway` for their miss. A waiting node with no trigger can never complete; it is hidden, so
  `RetestVisibleNodes` never tests it again; it has no satisfy time, so it never times out. simler90's core has the same
  four checks.
- **[verified]** The gates hang under repeatable parents: "Come home from work" in the Dog Person, Cat Person, Animal
  Lover and Equestrian trait trees (their pet wishes: "Play Fetch", "Play With Cat Toy Wall Dancer", "Sim Rode $pet"),
  and "Wakeup after at least 5 hours" in "Sim - Cat Objects" and "Sim - Horse Objects" (six "Have no $category" branches
  each, leading to "Buy first $category"). They are not repeatable. The first time the parent completes while the
  household has no such pet, `ScoreChildren` gets `kBecomeActive`; the gate has children, so it is added and waits for
  good. Each later completion of the parent makes a new copy, and `IsNodeAlreadyActive` throws it away. A household that
  gets the pet later never gets those wishes. Other gates sit under one-time parents ("Learn $skill" in "Sim - Riding
  Skill Use", the New Horse / New Foal chains); there a miss ends the branch either way.
- **[measured]** The wish census (60 min of ultra on Baseline-BP-Spring, run twice, every switch off): two "Have Cat"
  and two "Have Horse" nodes waited through all 21 samples in both runs.
- **Fix:** with the switch on, a gate's `kBecomeActive` becomes `kThrowAway`, EA's "Have No <pet>" answer for its own
  miss. `ScoreChildren` removes the listener and does not add the node, so the parent's next completion tests the gate
  again. `kAutoSatisfy` (the pet is there) is left as EA's. At world load (and at each check run) the gates already
  waiting are tested again: completed (`SetDebugComplete(kGeneral)`, `SetToUpdate`, as §9) when the pet is there now,
  else removed with EA's `RemoveActiveNode`, so the parent can make a new one. Household-visible: `hh`.
- **Check:** `WishPetGateCheck` picks a pet the selected Sim's household has none of (Cat, else Dog, else Horse: the
  first whose EA "Have No <pet>" gate answers `kAutoSatisfy`). It makes that pet's gate with EA's
  `DebugCreateOneOffDream` (not added to the manager) and runs its check: off `kBecomeActive` (BROKEN), on `kThrowAway`
  (FIXED). Controls: "Have No <pet>" answers `kAutoSatisfy`, and the gate's trigger is `kEventNone`. Then it runs the
  world-load sweep and reports how many waiting gates it removed and completed.

## §14 `wishdateroothh`: a Sim set up as a child never gets Dating Progression (5589-5592)

- **[verified]** EA sets up a Sim's wish trees only in `SetupForNewSim`. That runs for a new Sim, for a child at the
  toddler-to-child age-up (`Sim.SetupManagersOnBecomingChild`), for a selectable Sim that has no wish manager yet
  (`SetupSelectableSimManagers`), and for the "reset wishes" cheat (`Sim.ResetDnP`). At a load, `PostWorldStartup`
  sets up again only trees that are new or whose hash changed (`OnLoadFixup`). `DreamTree.ActivateTreeForSim` tests the
  tree's root, and `kThrowAway` drops the tree; only the tree's potential start nodes are still tried. A tree's
  availability flags name species only (all 492 trees), so the root decides.
- **[verified]** "Go on 1st date" (1466009180) is the root of Dating Progression, which has 30 visible wish nodes, 15 different
  wishes (Kiss $sim, Go steady with $sim, the 2nd to 4th dates, ...), and no potential start node. Its check, `CanGoOnDateCheckFunction`,
  is the one the date wishes use, and it answers `kThrowAway` for a child. EA's other age-gated roots wait instead:
  "Learn $skill" answers `kBecomeActiveButNonVisible` for a skill the Sim's age cannot use yet. simler90's core has the
  same check and the same setup.
- **Effect:** a Sim set up as a child never gets Dating Progression. That covers every child raised in the household
  (set up at the toddler-to-child age-up) and every child made in CAS. A patch that changes the tree sets it up again for
  every Sim, and throws it away again for the children.
- **[measured]** A local diagnostic (not in this branch) ran EA's setup rules with no listener, for a child and a young
  adult over every tree. It applied EA's root rule, the first `Update`'s rule for which children stay active, and the
  removal of "Is Born" roots once complete (`IsNotSpecialCaseNode`). On Baseline-BP-Spring and on Baseline-IP, of about
  395 trees, Dating Progression was the only tree the young adult keeps and the child loses.
- **Fix:** with the switch on, a child's "Go on 1st date" root answers `kBecomeActiveButNonVisible` and waits. The
  Sim's first date completes it (`GoOnNthDateWithSimHelper`: the first date with any Sim). Only EA's `kThrowAway` at
  this root changes; the date wishes keep EA's answer. At world load (and at each check run), a Sim whose manager has
  no node of Dating Progression gets it set up with EA's `ActivateTreeForSim`, as `OnLoadFixup` sets up a changed
  tree. A root that still answers `kThrowAway` is not set up, because EA's call would leave its listener behind.
  Household-visible: `hh`.
- **Check:** `WishDateRootCheck` runs EA's own wish setup (`ResetDnP`) for a human child in the world that has no wish
  manager. It then looks for Dating Progression's root in the new manager: off it is missing (BROKEN), on it is there,
  waiting (FIXED). With the switch on, the check takes the tree's nodes off again and runs the world-load sync, which must
  set the tree up again. At the end it drops the child's manager (`NullDnPManager`, which clears its listeners).
  Controls: the root answers `kBecomeActive` for the selected Sim (a young adult or older) both ways, and EA's setup gave
  the child its other trees.
  It has its own repro, `wishdateroot-check`, with the off and on runs back to back: a townie child can leave the world
  within minutes, and the check needs one there (in `wishcontent-check` the on run found none and gave UNEXPECTED).

## §15 `wishschoolgatehh`: a child raised in the household loses the school gates (5593-5595)

- **[verified]** At the toddler-to-child age-up of a selectable Sim, `AgingState.AgeTransitionCompleted` calls
  `Sim.SetupManagersOnBecomingChild` first. That is the wish setup: the "Is Born" roots complete, and their children
  wait for the next update. Next comes `GrantSpecialObjects`. Its `GrantCellPhone` gives the new child a phone, and
  `Inventory` sends `kInventoryObjectAdded`. `EventTracker.SendEvent` runs every pending wish update at its end, so the
  roots' children are tested there. Only after that comes `SimDescription.AssignSchool`.
- **[verified]** Three hidden gates sit right under "Is Born" roots and need the school. Their checks answer
  `kThrowAway` with no school, so they are thrown away for good. "Is Born" roots are removed once complete, so nothing
  tests them again.
  - "Stay on the honor role for $n days" (`HasSchoolCheckFunction`, Child and Teen Lifetime Dreams) leads to 3 wishes
    (Level 9 science career, Logic and Handiness level 10, Level 10 medical career).
  - "Do homework" (`DoHomeworkCheckFunction`, Child and Teen Lifetime Dreams (EP9)) leads to 3 wishes (a university
    degree with a perfect GPA, ...).
  - "Get an A in school" (`GetAnAInSchoolCheckFunction`, AfterSchoolActivities) leads to "Sign up for an Afterschool
    Activity".
  The other nodes with these checks sit under event nodes ("Come home from school", "Wakeup after at least 5 hours"),
  which are tested after the school exists [verified, offline scan of every tree]. simler90's core has the same order
  and the same checks.
- **Fix:** with the switch on, a human child with no school gets it (`SimDescription.AssignSchool`) just before EA's wish
  setup in `SetupManagersOnBecomingChild`. For a child that already has a school with a location, `AssignSchool` does
  nothing, so EA's own call a moment later changes nothing. Household-visible: `hh`. Children who aged up before keep
  missing the gates: a dropped gate cannot be told from one already done.
- **Check:** `WishSchoolGateCheck` replays the age-up order on a human child in the world that has a school and no
  wish manager. It takes the school off (`CareerManager.mSchool`) and runs the hook's step (switch on: `AssignSchool`).
  Then it runs EA's wish setup (`CreateAndIntitForSim`) and the pending wish update (the one the phone gift runs).
  Then it puts the school back. Off: fewer school gates than the same setup with the school in place (BROKEN). On:
  as many (FIXED). A school the check assigned leaves again (`LeaveJob`, EA's call when it replaces a school), and the
  child's wish manager is dropped.

## §16 `wishpromisedecayhh`: a pinned wish completed late drops its follow-up wishes (5596-5598)

- **[verified]** `ActiveDreamNode.CalculateAdvertisement` scales a new wish by how much of its parent's time is left:
  `lifeTimeWeight = (parent SatisfyTime - parent mTimeActive) / SatisfyTime` (the repeat time and repeat timer for a
  repeatable child). It means to skip that under a promise: `if (num == 0f || IsPromised) lifeTimeWeight = 1f`. But
  `IsPromised` there is the new child's. The method's only caller, `DreamsAndPromisesManager.ScoreChildren`, calls it on
  a child it has just made, which is never promised, so that test is never true.
- **[verified]** The test was meant for the parent. `ActiveDreamNode.Update` exempts a promised node from its
  `SatisfyTime` timeout, so a pinned wish can complete long after that time. Then `lifeTimeWeight` is below 0, the
  advertisement `weight * (Max - Min) * lifeTimeWeight + Min` is at most 0, and `ScoreChildren` keeps only values above 0:
  the follow-up is dropped. The parent is scored before its `OnCompletion` and `Reset`, so its promise still holds there.
- **[measured, offline scan of every tree]** 50 visible wishes have a `SatisfactionTime` and children that are not
  repeatable. Among them: "Grow a great/outstanding $plantable" (30 h, 24 nodes) before "Grow an outstanding/perfect
  $plantable"; "Catch a great/excellent $fish" (96 h) before the next grade; "Make an outstanding or better $meal" (48 h)
  before "Make a perfect $meal"; "See $sim get an A" (96 h) before "See $sim get on Honor roll"; "Invite $sim over"
  (72 h, Dating Progression) before "Cook favorite meal of $sim". Pinned and done later than that, these chains stop.
  simler90's core has the same code.
- **Fix:** with the switch on, a promised parent gives the scale 1, as EA's test meant. A child EA excludes
  (weight below 0) stays excluded, and a parent that is not promised keeps EA's decay. Household-visible: `hh`.
- **Check:** `WishPromiseDecayCheck` finds, on the selected Sim, a visible wish with a `SatisfactionTime` whose visible child
  scores for that Sim. It makes both nodes as `ScoreChildren` does, with no listener, and asks the child's
  advertisement. Control: the parent fresh (EA's full scale). Case: the parent promised and active for twice its time.
  Off: EA's negative value (BROKEN). On: the fresh value (FIXED). Second control: the parent not promised and half its
  time gone keeps EA's half scale both ways.

## §17 `wishgeyserrifthh`: "Explore a Geyser Rift" never completes (5606-5608)

- **[verified]** The primitive "Explore a Geyser Rift" (Into the Future, tree "Cause and Effect Outcomes", 3 visible nodes)
  has the trigger `kInteractionSuccess`. Its feedback function `ExploreAGeyserRiftFeedbackFunction` passes only when
  `e.Id == EventTypeId.kExploredGeyserRift`. `ActiveDreamNode.ResetListener` listens on the primitive's trigger, and
  `EventTracker.ProcessEvent` hands a listener only the events of its own id, so the function only ever sees
  `kInteractionSuccess` and the wish never completes. `GeyserRift`'s explore interaction sends `kExploredGeyserRift` when it
  succeeds (GeyserRift.cs 151), and nothing listens for it.
- **[measured, offline scan of the decompiled feedback functions]** Of the primitives in use whose feedback function tests
  `e.Id`, this is the only one whose trigger is not among the ids it tests (the career-level functions test
  `kActiveCareerAdvanceLevel` beside an interface branch that takes the promotion events, so they are fine).
- **Fix:** with the switch on, the primitive's trigger becomes `kExploredGeyserRift` (the node instances read it from the
  primitive), and the Sims' active geyser wishes are re-armed on it, at world load and at each check run. Switch off:
  nothing is written unless an earlier sync with the switch on did; then the trigger goes back to `kInteractionSuccess`.
  Household-visible: `hh`.
- **Check:** `WishGeyserRiftCheck` syncs the primitive to the switch, makes a geyser wish node for the selected Sim (no
  listener, no manager), puts a test listener on the node's trigger that runs EA's feedback function, and sends the
  event the rift sends (`EventTracker.SendEvent(kExploredGeyserRift, Sim)`). Off: the listener is on `kInteractionSuccess`
  and gets nothing (BROKEN). On: it gets the event and EA's feedback passes (FIXED). Control: a test listener on
  `kExploredGeyserRift` gets the event once either way.

## §18 `wishlearnskillhh`: ten trait "Learn $skill" wishes are gated on the wrong skill (5610-5612)

- **[verified]** `DreamNodeInstance.SkillScoreHelper` scores a listed skill only when `GetSkillLevel` is above 0, and a
  0..0 range then scores 1: EA's reading of 0..0 is "has the skill at level 1 or more" (the zero check drops a Sim who
  has none). "Learn $skill" (primitive 2707355146) has its own check, `LearnSkillCheckFunction`: it throws the wish away
  once `SkillManager.IsPlayerVisible` says the Sim has the skill it teaches, that is at level 1 or more.
- **[measured, offline scan]** Ten trait-tree "Learn $skill" wishes carry a skill zero check with the range 0..0:
  - eight list Handiness whatever skill they teach: Athletic (Athletic), Charismatic (Charisma), Artistic (Painting twice,
    Writing, Guitar twice), Angler (Fishing). Such a wish reaches only a Sim who already knows Handiness;
  - Handy's lists Handiness and teaches Handiness, and Savvy Sculptor's lists Sculpting and teaches Sculpting. No Sim
    passes both that gate and the check function, so these two are never offered.
  Every other 0..0 skill check in the data fits EA's reading ("Write a novel" for Book Worms needs Writing, "Take a photo"
  in Egypt needs Photography); only these ten contradict their own check function.
- **Fix:** with the switch on, the ten lose the skill zero check. Their check function still offers each one only before
  the skill is learned, and their required trait is unchanged. Switch off: nothing is written unless an earlier sync with
  the switch on did; then the zero check goes back. Synced at world load and at each check run. Household-visible: `hh`.
- **Check:** `WishLearnSkillCheck` syncs the ten to the switch and reads their zero check back from the instances EA
  scores (`DreamsAndPromisesManager.GetNodeInstance`). Off: all ten have it (BROKEN). On: none has (FIXED). Control: Book
  Worm's "Write a novel" keeps its Writing zero check.

## §19 `wishnolisthh`: seven wishes score a skill or career they never name (5613-5615)

- **[verified]** `SkillScore` scores only the listed skills and an inherited one; `CareerScore` only a Sim whose job is
  in the list or inherited. With neither, the score is always 0. With the zero check, `CalculateWeight` then returns -1;
  with only a weight, the advertisement stays at `MinAdvertisement`, and `ScoreChildren` keeps only a positive one.
- **[measured, offline scan]** Seven visible wishes score a skill or career with no list and no inherit, and each one's
  minimum is 0, so none is ever offered:
  - Mixology Advancement "Master $skill" (skill 9..8, zero check). The tree's other skill wishes inherit the skill.
  - France Visit "Catch a $fish" (Crawfish, skill 4..4, zero check), with no skill named.
  - Couch Potato's and Sickness and Allergies' "Call In Sick" (career 1..1, zero check: a job at level 1 or more). The
    wish has no check function, so this is its only job gate.
  - Cooking Use's and Cooking Advancement's "Join $career" (Culinary, career weight 100, range 10..1: "no job or a low
    level"). A Sim with no job scores 0 in `CareerScore`, so no list could express that range.
  - In Band "Do Sweet Move at Gig" (career 5..10, zero check). The same 5..10 range sits on its skill zero check over the
    four band instruments, and EA's sweet move needs an instrument at `kMinLevelForAvailability` 5: the career copy is a
    stray.
- **Fix:** with the switch on, each gets what its own data shows was meant. "Master $skill" inherits its skill; "Catch a
  $fish" lists Fishing; "Call In Sick" lists every job (`OccupationNames` but `Undefined`;
  docs/2976 then keeps it from the jobs that cannot call in sick); "Join $career" loses its career
  weight, since EA's `JoinACareerCheckFunction` already offers it only to a Sim not in that career; "Do Sweet Move at
  Gig" loses the career zero check. Switch off: nothing is written unless an earlier sync with the switch on did; then
  EA's data goes back. Left as EA: Cooking Advancement's "Null Dream" (a null node, never offered). Household-visible: `hh`.
- **Check:** `WishNoListCheck` syncs the seven to the switch and reads each back. Off: EA's data (BROKEN). On: all seven
  fixed (FIXED). Control: Mixology Advancement's "Improve at $skill" still inherits its skill.

## Checked and left out

- The relationship weight reads the parent's subject (`parentNode.Subject.SimDescription`), not the new wish's. A node
  whose own subject type is None, or that inherits, takes its parent's subject (the `ActiveDreamNode` constructor, timers
  too), so the Sim reaches the wish through gates and timers. Traced up the chain, 480 relationship-weighted wishes score
  the Sim they inherit, 20 score the parent's Sim on purpose ("Woohoo in UnderwaterCave" with the partner), and 12 pick
  their own Sim while scoring the parent's (for example "Meet $sim" after a friendship ends, liking with the lost friend).
  That reads as meant, so it is left as is.
- The "CAS Major Dream Feeder" trees are never set up for a Sim (`SetupForNewSim` skips them); they hold the lifetime
  wishes (`SetupMajorDreams`), and promising the lifetime wish scores its promise-link helpers. Setting them up would offer
  every lifetime wish as a plain wish, so the skip is meant. Their hidden "Lifetime dream aquired" branch (after a
  completed lifetime wish) never runs as a result; it is unbuilt content, not a bug.
- A non-repeatable wish under a repeatable parent with a `SatisfactionTime` (277 nodes, for example the toddler wishes of
  "My Baby and Toddler", 168 h) fades as the parent ages, since `mTimeActive` only resets with the node. The parent times
  out at that time, so the scale never goes below 0; the fade reads as designed.

- **Diva tree purchases that require Snob** (eight "Buy a ... worth at least" wishes under "Have Diva Trait"): only a
  Diva who is also a Snob gets them. Left as EA: their amounts differ from the Snob tree's, so they are not a straight
  copy, and EA does write two-trait wishes on purpose (Hates the Outdoors + Workaholic "Work at home").
- **Dead copies in pet trees:** two "Sniff" wishes under "Have Brave Pet Trait" exclude BravePet (a horse-only trait), and
  "Horse Nap" under "Have Lazy Pet Trait" (cats and dogs) requires the horse-only LazyHorse. They can never show; each is
  one variant of a reaction block copied whole into the tree, and the trait it was written for gets it elsewhere or not at
  all. No player-visible loss, so left as EA.
- **Aggressive horses' "Horse Kick" and "Stamp At"** (four wishes under "Have Aggressive Pet Trait") require MeanPet, a
  horse-only trait: only an aggressive and mean horse gets them. A two-trait variant inside a reaction block, like the
  Brave tree's; left as EA.

- **Watch the Holo TV:** `WatchHoloTvFeedbackFunction` reads `node.Owner.CurrentInteraction.Target` with no null check. The
  `kWatchedTv` senders are TV and movie screen interactions (the Sim's current interaction is the watching) and the career's
  "take it easy" tone at work (the Sim is in its rabbit hole interaction). A null current interaction was not found on any of
  these paths, and `wishfeedbackkeep` (docs/623 §2) already keeps the listener if the function throws.
- **Befriend a pet:** `BeFriendsWithAPetStartFunction` makes its subjects with type `Sim` for a wish whose subject type is
  `Pet` [verified]. What that changes for the start node and its children was not traced [inferred], so it is not built.
- **docs/619 finding 11** (`PromiseDream` returns true when no slot took the node): every caller ignores the result
  (`DreamsAndPromisesModel.DreamPromised`, `TryAddLifetimeWish`), so it changes nothing.

- **"Learn $skill" roots for a skill the Sim already knows:** `LearnSkillCheckFunction` throws the root of a skill
  tree away for a Sim who knows the skill at its wish setup. EA covers that case with a potential start node (a second
  "Learn $skill" under the root, run through `LearnSkillStartFunction`, or "Reach level $n" nodes). In 27 of the 29 skill
  trees, the start nodes reach every wish the root path reaches [verified, offline scan]. Cooking Use has no start
  node, so a Sim who knows Cooking at its setup gets none of its 13 wishes. Its second "Learn $skill" is authored
  hidden, with fulfillment and advertisement 0, where the other Use trees have a visible start node. Mixology Use's
  three beginner wishes (Mix A Drink, Create $n New Drinks, Make $n Simoleons Bartending) are reached only from the
  root. Both may be meant that way, so neither is built.

- **Traveling: "$n days since last trip":** four hidden gates (`NDaysSinceLastTripCheckFunction`, repeatable, no
  trigger event) sit right under the tree's "Is Born" root, so EA tests them once, at the Sim's wish setup [verified,
  offline dump of the tree]. A Sim with no trip yet answers `kThrowAway`, and a gate that passes is not kept, so the
  gates never repeat. They look meant as the tree's recurring "go on a trip again" wish. "Go on a trip" still comes from
  the other paths (the first wake-up, getting paid, the young adult and elder age-ups). A fix needs a re-test the engine
  has no hook for (a timed or event trigger on the gates), so it is not built.

## Not built here

- `kPerformSweetMove` (band "Do a sweet move at a gig") is also never sent. Where a sweet move really plays, and whether the
  wish is only meant at a gig, is not read yet.
- `kInvitedSimToStay` has no interaction at all; the wish can never complete. A fix would be new content.
- Two other candidates were left out as judgment calls: "Learn a recipe using fish" tests only the recipe's first ingredient
  (it may mean the main ingredient), and the cheating wish counts a rejected flirt (trying may be meant to count).

## Status

- 2026-12-09: §12 added, default off; offline self-check 60/60; swap-stack audit row added. In game: `wishcontent-1209m`
  (Baseline-BP-Spring, `wishcontent-check` with the full-moon check) PASS in 5.5 min [measured]. `WishFullMoonCheck` off:
  EA's `ResetListener` files "Is Full Moon" under the owner's key, BROKEN; on: under key 0, FIXED. Controls both ways:
  EA's moonrise event has Key 0, "Become Nighttime" is under key 0. The selected Sim's own two "Is Full Moon" nodes were
  under the owner's key (waiting since an earlier night, as §12 says; EA's `OnLoadFixup` re-registers them at a load
  with the switch on). The other checks kept their verdicts.
- 2026-12-09: §13 added, default off; offline self-check 66/66; swap-stack audit rows added (4). In game:
  `wishcontent-1209p` (Baseline-BP-Spring, `wishcontent-check` with the pet gate check) PASS in 5.5 min [measured].
  `WishPetGateCheck` off: "Have Cat" with no cat answers `kBecomeActive` with trigger `kEventNone`, and the selected Sim
  has 2 pet gates waiting (BROKEN); on: `kThrowAway` (FIXED), and the sweep removed 4 waiting gates (all Sims) and
  completed 0. Controls both ways: "Have No Cat" answers `kAutoSatisfy`. Errors 0; the other checks kept their verdicts.
- 2026-12-09: `wishcontent-soak4-1209` (all fourteen switches on, 30 min ultra on Baseline-BP-Spring, build
  `wish-content-1209d`): PASS in 31.7 min. Live paths ok, no script errors, error counters 0.
- 2026-12-09: `wishcontent-soak5-1209` (all fifteen switches on, 30 min ultra on Baseline-BP-Spring, build
  `wish-content-1209g`): PASS in 31.6 min. Live paths ok, no script errors, error counters 0.
- 2026-12-09: the same soak on Baseline-IP (`wishcontent-soak5ip-1209`): PASS in 31.6 min. Live paths ok, no script
  errors, error counters 0.
- 2026-12-09: §18 and §19 added, default off; offline self-check 93/93; no hook, so no swap-stack row.
- 2026-12-11: `wishnolist-1209` (build `wish-content-1209k`): 4/4 PASS, each 2.6 min, on Baseline-BP-Spring and Baseline-IP,
  verdicts tested by the harness. §18: off BROKEN (10 of 10 Learn wishes keep the skill zero check), on FIXED (0 of 10),
  off again BROKEN (the ten put back); the Book Worm control keeps its zero check both ways. §19: off BROKEN (7 of 7 left
  as EA), on FIXED (7 of 7), off again BROKEN; the Mixology control inherits its skill both ways.
- 2026-12-09: `wishcontent-soak8-1209` (all sixteen switches of §1-§16 on, 90 min ultra with aging on,
  Baseline-BP-Spring, build `wish-content-1209i`, script-error cap 10): PASS in 92 min [measured]. Live paths ok at
  every check, no script errors, error counters 0.
- 2026-12-09: §17 added, default off; offline self-check 87/87; no hook, so no swap-stack row (audit clean). In game
  [measured], queue `engine-verify-1209` (build `wish-content-1209j`): `wishgeyserrift-check` PASS on Baseline-BP-Spring
  (11:45, 2.7 min) and on Baseline-IP (11:48, 2.6 min). Off, "Explore a Geyser Rift" (Tiara Angelista on BP, Cara Dregg
  on IP) listens on `kInteractionSuccess`: the explore event reached it 0 times and EA's feedback function passed 0
  (BROKEN). On, it listens on `kExploredGeyserRift`: the event reached it once and the feedback function passed (FIXED).
  The control listener on `kExploredGeyserRift` got the event once both ways. Errors 0 (5608).
- 2026-12-09: `wishcontent-soak7-1209` (all sixteen switches on, 30 min ultra on Baseline-BP-Spring, build
  `wish-content-1209i`): PASS in 31.7 min. Live paths ok, no script errors, error counters 0. 5596 stayed 0: nothing
  pins a wish in unattended play.
- 2026-12-09: §16 added, default off; offline self-check 81/81; swap-stack audit row added. In game [measured], queue
  `wishpromisedecay-1209b` (build `wish-content-1209i`): `wishpromisedecay-check` PASS on Baseline-BP-Spring (09:24) and on
  Baseline-IP (09:27), 2.5 min each. "Grow a great $plantable" (30 h) -> "Grow an outstanding $plantable" (Tiara
  Angelista on BP, Cara Dregg on IP): the parent pinned and completed after 60 h gives the follow-up -100 off (dropped,
  BROKEN) and 100 on, the fresh value (FIXED). Control both ways: the parent not pinned with half its time gone gives 50,
  EA's half scale. Errors 0. `wishcontent-check` with the switch in its live check (queue `wishpromisedecay-1209`, build
  `wish-content-1209h`, the same hook): PASS in 5.5 min, the other checks kept their verdicts.
- 2026-12-09: `wishcontent-soak6-1209` (all fifteen switches on, 90 min ultra with aging on, Baseline-BP-Spring, build
  `wish-content-1209g`): the wish checks pass [measured]: live paths ok, error counters 0. The queue's script-error cap
  (5) failed on 7 files: 6 periodic status reports written by another installed mod, and 1 EA error outside wishes
  (`PoliceSituation.BringTeensHome.OnTeenOutOfCar`, `NullReferenceException`). None comes from a wish switch.
- 2026-12-09: §15 added, default off; offline self-check 75/75; swap-stack audit row added. In game [measured], queue
  `wishschoolgate-1209` (build `wish-content-1209g`): `wishschoolgate-check` PASS on Baseline-BP-Spring (06:14) and on
  Baseline-IP (06:17), 2.5 min each. Off: the child (Belisama Hemlock on BP, Kerri Hamada on IP) set up with no school
  kept 0 of 3 school gates (BROKEN). On: the school was assigned first and 3 of 3 were kept (FIXED). Control both
  ways: the same setup with the school in place keeps 3, and the child's school is back. Errors 0. `wishcontent-check`
  with the switch in its live check: PASS in 5.5 min, the other checks kept their verdicts.
- 2026-12-09: §14 added, default off; offline self-check 71/71; swap-stack audit row added. In game [measured]:
  `wishdateroot-check` PASS on Baseline-IP (queue `wishdateroot-1209`, 05:20) and on Baseline-BP-Spring (queue
  `wishdateroot-1209b`, 05:23), 2.5 min each. Off: after EA's wish setup the child (Kerri Hamada on IP, Belisama
  Hemlock on BP) has 409 trees and no Dating Progression, and its root answers `kThrowAway` (BROKEN). On: 410 trees,
  the root waits (`kBecomeActiveButNonVisible`), and after its nodes were taken off the sync set the tree up again
  (FIXED). Control both ways: the root answers `kBecomeActive` for the selected young adult. Errors 0. `wishcontent-check`
  with the switch in its live check: PASS in 5.5 min, the other checks kept their verdicts.
- 2026-12-09 04:46: `wishcontent-soak3-1209` (build `wish-content-1209p`): all thirteen switches on, 30 min of ultra on
  Baseline-BP-Spring, PASS in 31.6 min [measured]: `wishcontent live: ok` in all 12 checks, the error counters 0, no
  script errors; 5570 = 2 (two "Is Full Moon" listeners made in play went third-party), no pet gate tested in the run.
- 2026-12-09 03:58: `wishcontent-soak2-1209` (build `wish-content-1209m`): the twelve switches of §1-§12 on, 30 min of
  ultra on Baseline-BP-Spring, PASS in 31.6 min [measured]: `wishcontent live: ok` in all 12 checks, the error counters
  0, no script errors.
- 2026-12-09 03:09: the switches of this doc and of docs/924 together (a local build of this branch at 2370a853 with the
  docs/924 branch, no shared method, swap-stack audit clean): every content and engine wish switch on, 30 min of ultra on
  Baseline-BP-Spring, PASS in 31.9 min [measured]: `wishcontent live: ok` at start and end, the content error counters 0,
  the engine error counters 0, no script errors.
- 2026-12-08 23:11: `wishcontent-soak-1208` (build `wish-content-1208q`): all eleven switches of §1-§11 on, 30 min of ultra
  on Baseline-BP-Spring, PASS in 31.7 min [measured]: `wishcontent live: ok` in all 12 checks, the error counters 0, no
  script errors.
- 2026-12-08: §11 added, default off; build checks and swap-stack audit row added. In game: `wishcontent-1208p`
  (Baseline-BP-Spring, `wishcontent-check` with the photo check) PASS in 5.7 min. `WishPhotoSaleCheck` off: one plain
  `Event` per sale, BROKEN; on: one `IncrementalEvent` of 250 on the photo, FIXED. The other ten checks kept their
  verdicts (10 BROKEN off, 9 FIXED on).
- 2026-12-08: the check runs EA's own wish feedback end to end. `wishcontent-1208q` PASS in 5.6 min: off two plain
  `Event`s, EA's wish completes after sale 1, 2: False, False (count 0), BROKEN; on two `IncrementalEvent`s of 250:
  False, True (count 500 of 400), FIXED.
- 2026-12-08 (night): §9 and §10 added, default off; offline self-check 56/56. In game: NOT RUN (queue `wishcontent-1207`).
- 2026-12-08 00:52: first in-game run FAIL at the §9 gain step, a test bug: the test read `IsComplete` after EA had
  completed the root inside `SendEvent` and taken it off the active list, so even the Evil control read "not complete".
  The test now also counts a root that left the active list or holds its completion event. Rerun queued.
- 2026-12-08 01:43, in game (Baseline-BP-Spring, `wishcontent-check` on package `wishcontent-1208e`): live paths ok for
  all ten switches, off and on. §1 `wishlikingempty` off BROKEN, on FIXED, off again BROKEN. §9 `wishtraitroothh`
  data check off BROKEN (the four primitives on `kEventNone` / `DefaultFeedbackFunction`), on FIXED (`kTraitGained`,
  8 waiting roots re-armed), control Evil unchanged. §10 `wishnurturinghh` off BROKEN (`Perceptive+` x3), on FIXED
  (`Nurturing+` x3), control Diva `Snob+`. The §9 gain test is still inconclusive: its control (Evil, EA's own trigger)
  did not complete either. The root's `kTraitGained` listener is registered under the Sim's key, a probe listener on
  that key saw the event, and the root's check passes, yet the root stays active with no completion event.
  Diagnostics added (the feedback, `sFeedbackWrapper` and `RunFeedbackFunction` called on the root); rerun queued.

- 2026-12-08 04:31: the gain test's puzzle is a test bug, not an EA one. With the root's listener delegate wrapped,
  EA's dispatch calls the Evil root's listener on `AddElement`'s `kTraitGained` and it answers Remove (completion);
  the root is then back in the active list with a new listener, so every state read said "waiting". The test now
  reads the listener's answer. Rerun queued.
- 2026-12-08 05:08, in game (`wishcontent-1208j`): `wishcontent-check` PASS, all 20 steps. §9 gain test: off, EA's
  dispatch never calls the Daredevil root's listener (it waits on `kEventNone`): BROKEN; on, it calls it once on
  `AddElement`'s `kTraitGained` and the listener answers Remove: FIXED. Control Evil completes either way. The trait
  roots are repeatable (the 00:52 entry's "taken off the active list" was wrong): EA resets a completed root with a new
  listener inside the same `SendEvent`. All ten switches are now verified in game [measured, Baseline-BP-Spring].

- 2026-12-07: built, default off; offline self-check 25/25; swap-stack audit rows added. In game: NOT RUN yet (queue
  `wishcontent-1207`).
- 2026-12-07: §8 added, default off; offline self-check 36/36; swap-stack audit rows added. In game: NOT RUN.
- 2026-12-07: §6 and §7 added, default off; offline self-check 32/32; swap-stack audit rows added (`OnLoadFixup` can
  yield, so its hook has a stub). In game: NOT RUN yet (queue `wishcontent-1207`, live-path check for all seven).
