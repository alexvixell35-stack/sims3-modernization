# 11901: three fixes beside a gameplay core mod (`caspropagateextra`, `kissmakeupkeep`)

2026-12-22. Built from code, not yet run in game. Counters 106000-106002 (106003-106009 spare). An audit compared every hook of ours with the methods a widely used gameplay core mod (simler90's Gameplay Core Mod) changes. This branch repairs what was in the released code. Marks: **[verified]** = read end to end in EA's and the mod's assemblies; **[inferred]** = not checked in the game.

## 1. `caspropagateextra` (docs/658 section 6.2) [verified]

**Beside the core mod.** Its `CASLogic.PropagatePhysicalProperties` takes the martial arts outfit and the second career outfit along by itself. Our extra pass then rebuilt both once more. Now those two are left to it. The performer's first career outfit, Makeover, SkinnyDippingTowel, Massage and ChildImagination are still ours, no body visits them. On a body that is neither EA's nor the mod's the extra pass stands down (docs/11900).

**Without it too: the outfits keep their clothes.** The pass ran EA's `OutfitUtils.MakeCategoryAppropriate` on each outfit. That method exchanges every part whose category flags lack the outfit's category for one that has it, with a random preset, and fills gaps with random parts. EA runs it on the categories of the CAS wardrobe. The extra categories hold uniforms and costumes that EA puts together with `ApplyUniformToOutfit` (`MartialArts.UnlockLevelSpecificKarateGi`, `OutfitUtils.CreateOutfitForSim` for the fire and rescue gear) and never runs that method on. So a CAS edit could change a gi or a uniform. Now only Career[0] gets that step, as in EA's own loop.

**Hats.** A hat is the outfit's hair part. New hair from the CAS edit no longer replaces a hat in the extra categories, and never goes into the second career outfit (helmet, rescue gear).

## 2. `kissmakeupkeep` (new, ON, every Sim): a make-up kiss divorced the couple [verified]

- `SocialCallback.OnKissMakeup` and `OnReboundKiss` call `ForceChangeState(RomanticInterest)` on **every** pair in EA's code. The note of `kissmakeupliking` said that EA forces nothing for engaged and married pairs. That was the core mod's body, read by mistake.
- Romantic Interest does not set a partner (LTR data: `SetsPartner` is on Partner, Fiancee and Spouse only). So `ChangeState` sees a pair that was married and now is not: `MidlifeCrisisManager.OnHaveDivorce`, `BreakUpDescriptionsShared`, partner cleared on both sides.
- The social **is** offered to these pairs. `TestKissAndMakeUp` asks for a visible romance and a bad mood between the two (`TestApologize`). When Sims choose it by themselves, `TestKissBase` allows it to partners (and to Inappropriate or Insane Sims). The rule data has it on for autonomy (`Available auto="True"`). So in EA's game a couple that quarrels and then makes up on its own is divorced by the kiss.
- `Rebound Kiss` needs the Heart Broken or Betrayed moodlet on the actor. A married Sim who was cheated on has it, so it reaches couples too. Players only (`auto="False"`).
- EA's intent: `Relationship.GenieWishForLove` makes the same call and leaves out Partner, Fiancee and Spouse.
- **Fix:** when the pair's state sets a partner, the state is not forced. The social's buffs, liking change and kiss stay EA's. Every other pair runs the installed callback.
- **Beside the core mod** its callback leaves committed pairs alone, so ours calls it and does nothing. Another body: the same, it is called as it is.
- Switch `kissmakeupkeep` (tuning `kKissMakeupKeep`), ON: it restores EA's intent and prevents a loss no player asked for. One switch for everybody, because a household couple is hit the same way.
- Counters: 106000 pairs kept, 106001 would (switch off), 106002 errors.
- Follow-up, not changed: the Store's wishing well (`WishingWell.KissRomanticInterest`) makes the same call on the Sim it picks. Store content was left out.

## 3. `venueintensity`

Its own branch. `BodyOwner.cs` has the row for `MetaAutonomyTuning.GetIntensity` ready.

## Test

Queue `tools/harness/queues/force-coremodfit-1222.json`:

| Repro | Without the core mod | Beside it |
|---|---|---|
| `kissmakeupkeep-force` | off BROKEN (divorced), on FIXED | no result: the setup stops and names the mod's body |
| `casextra-force` | off BROKEN (neither outfit made anew), on FIXED (both, no part exchanged, rebuilt +2) | both arms FIXED, rebuilt by the fix +0 |

First game run (2026-12-24, beside the core mod): the kiss left the pair married with the switch off, as section 2 says for the mod's body.
`casextra-force` read BROKEN with the switch on: a fault of the test. It compared outfit keys, and a rebuilt outfit gets the same key every time (fixed
cache name), so the second arm never saw the rebuild. It compares the outfit objects now. Neither result says anything about EA's own body.

It needs one load without the core mod. `casextra-force` is worth a second one with it.
