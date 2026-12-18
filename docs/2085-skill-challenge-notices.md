# 2085. Skill challenge notices for six skills (`lifeoppnotice`)

2026-12-18. Built from code, not yet run in game. Switch `lifeoppnotice` (tuning `kLifeOppNotice`), default off.
Counters 9960-9963 (registry `fixes-9960`). Code: `mods/ts3fixes/src/LifeOppNotice.cs`, rule `LifeOppNoticeCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Who shows a challenge** [verified]: `Skill.TestForNewLifetimeOpp` is the only code that reads a skill challenge's
  `AchievedDescription`. For a selectable Sim, it shows each newly completed challenge once (`mLifetimeOppsShown`), plays
  the challenge sting and sends `kCompletedSkillAchievement`. Wishes and achievements such as "complete a skill
  challenge" listen for that event.
- **Who calls it** [verified, grep over every decompiled assembly]: Painting, Writing (from `Computer`), Fishing,
  Gardening, Cooking, Logic, Inventing, Nectar, Photography, Sculpting and the other skills call it right after they
  update their challenge counters.
- **Who does not** [verified]: `StreetArtSkill` (Always Wanted, Master Muralist, Precision Sprayer), `ScienceSkill`
  (Free Range Scientist, Experienced Experimentalist), `ScubaDivingSkill` (Pearl Diver, Underwater Spelunker, Savvy
  Snorkeler), `SocialNetworkingSkill` (Blog Baron, Professional Greeter, Matchmaker), `DogHuntingSkill` (Gem, Metal and
  Rock Finder) and `RockBand` (Gig Master). Their `ILifetimeOpportunity` entries have achieved texts, but nothing ever
  calls the test for them. The challenges still apply, because `Completed` is read live. The player gets no notice, and
  the event never fires.

## 2. The fix

After EA's own counter update for those skills, the hook calls EA's `TestForNewLifetimeOpp` on that skill, as the
working skills do:

| Skill | Hooked (postfix) | Counter EA updates there |
|---|---|---|
| Street Art | `GraffitiSurface+Start.Run`, `GraffitiSurface+Continue.Run` | `mMuralsCompleted`, `mMuralMasterPieces` (the painter's, read from `mPainter`) |
| Science | `ScienceSkill.AddAnalysis` | the four analysed-sample counts |
| Scuba Diving | `Seashell.CollectSeaShellCommon`, `UnderwaterCave+Explore.Run`, `Snorkeling.Run` | shells, caves, snorkel hours |
| Social Networking | `AddBlogSold`, `AddSimsMetViaSimFinderApp`, `AddMatchmaker` | blogs, greetings, matches |
| dog Hunting | `DogHuntingSkill.SendFoundHuntableEventsAndTNS` | `mNumRGMFound` |
| Rock Band | `RockBand.UpdateGigStats` | gigs played |

- The scuba and experiment counters are set through one-`stfld` property setters. The game's IL transform inlines those
  at call sites (docs/293), so the setters' callers are hooked instead.
- Experienced Experimentalist is left out. Its counter is bumped in the generic `GameObject+ScienceExperiment<T>`, and
  EA already shows its plaque and cash TNS there.
- Every Sim (an EA bug fix; EA's method itself shows the notice only for a selectable Sim).
- A save whose challenges were already met shows each of those notices once, at the next counter update.
- Counters: [9960] tested (on), [9961] notices shown (EA's method returned true), [9962] would test (switch off),
  [9963] errors.

## 3. Checks

- Self-test `node tools/selftest/lifeoppnotice/run.ts`: the decision, with mutants.
- Repro `lifeoppnotice-check`: hooks 11/11 and the switch read back (`Fixes.LifeOppNoticeCheck`).
- The live case: a selectable Sim one step short of a challenge (for example one mural short of Master Muralist)
  finishes that step. Off: no notice. On: EA's achieved notice and sting, and [9961] +1.
