# 923. Wish content fixes: five EA bugs in single wishes

Five wishes, or groups of wishes, that EA's own code next to them shows were meant to work otherwise. Each fix is its own
`ts3fixes` switch, default off, in `mods/ts3fixes/src/WishContent.cs` (rules in `WishContentCore.cs`, offline self-check
`tools/selftest/wishcontent`). Counters 5520-5534 (docs/registry.md). The engine-level wish fixes are docs/619 and docs/623;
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
  liking score = FIXED). Control: every list the switch replaced was empty.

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

## Not built here

- `kPerformSweetMove` (band "Do a sweet move at a gig") is also never sent. Where a sweet move really plays, and whether the
  wish is only meant at a gig, is not read yet.
- `kInvitedSimToStay` has no interaction at all; the wish can never complete. A fix would be new content.
- Two other candidates were left out as judgment calls: "Learn a recipe using fish" tests only the recipe's first ingredient
  (it may mean the main ingredient), and the cheating wish counts a rejected flirt (trying may be meant to count).

## Status

- 2026-12-07: built, default off; offline self-check 25/25; swap-stack audit rows added. In game: NOT RUN yet (queue
  `wishcontent-1207`).
