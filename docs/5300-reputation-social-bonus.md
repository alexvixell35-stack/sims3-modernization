# 5300. repsocialeff, faithfulawaytns: reputation and Comedian social bonuses kept, faithful notification

Date: 2026-12-22. Status: decompiled (1.67), built, NOT RUN in game. Switches `repsocialeff` (tuning `kRepSocialEff`)
and `faithfulawaytns` (tuning `kFaithfulAwayTns`), both default ON (they restore EA's intended behavior). Source
`mods/ts3fixes/src/RepSocialEff.cs`, `FaithfulAway.cs`, check `RepSocialEffChecks.cs`, counters 45400-45409 (block
`fixes-45400`). Doc and slot numbers were picked by hand and checked unused on every origin and upstream branch.

## 1. Cause [verified, decompiled]

`SocialComponent.IncreasedEffectiveness` / `ReducedEffectiveness` are lists used as sets (no owner count), held on the
Sim object. EA's owners add their entry once:

- `ReputationStatistics.SetReputation` adds the new reputation's list (Manipulator / Casanova:
  `kRomancerReputationTrackIncreasedSocialEffectiveness` = Romance; Player / Don Juan:
  `kExperiencedReputationTrackIncreasedSocialEffectiveness` = RomanceWithTraitSpecificSims), then removes the old
  reputation's list. Manipulator -> Casanova and Player -> Don Juan use the same list, so the top tier is reached
  **without** the bonus. With no Sim object (`CreatedSim == null`) it adds nothing.
- `SimDescription.Charisma.JokeTold` adds Humor only when the joke count **equals** `kNumberOfJokesForComedian`.
- A new `SocialComponent` (Sim.OnCreation, OnLoad with none saved, SetSimDescription: travel, University, household
  moves, any re-instantiation) is filled from traits only (`TraitManager.UpdateEffectiveness`). The daily
  `DoReputationTracking` cannot add the entry back (`SetReputationHelper` returns while the reputation is unchanged),
  and the joke count is already past the equality.
- `BuffManager.OnRemoved`, `TraitManager.RemoveEffectiveness` and `ReputationStatistics` remove an entry another
  owner still needs. Sibling of the same shape: two held buffs with the same increased or reduced entry, the first to
  end takes the other's.

In game: Casanova / Don Juan Sims never get, or lose, their romance social bonus; Comedians lose the Humor bonus at
the first re-instantiation.

## 2. Fix: repsocialeff

- After EA's `SocialComponent.RemoveIncreasedEffectiveness` / `RemoveReducedEffectiveness`: the entry comes back
  (EA's Add method) when the Sim's current reputation, its Comedian count or a buff it still holds lists it.
  `GenericManager.RemoveElement` takes the leaving buff out of the held set before `OnRemoved`, so a buff never keeps
  its own entry. During `SetReputation` the new reputation is already stored, so a Clean Slate or a switch to
  Faithful still removes the old entry.
- After EA's `TraitManager.UpdateEffectiveness(SocialComponent)` (the SocialComponent constructor) and in a
  world-load pass over live Sims: the owned increased entries the component lacks are added.
- EA's own lists, read at use; no tuning value changes; no save data of ours. All Sims (EA's gameplay bonus).
- Works with `traitsocialeff` (docs/2021, PR 1086), which hooks the same two Remove methods for trait-owned entries:
  each hook adds back only what its own owners list, so the order does not matter (stacked swap, both chain).

Gameplay change, stated plainly: Casanova / Don Juan Sims keep the romance social bonus EA gives the reputation, and
Comedians keep the Humor bonus, for as long as they hold them.

## 3. Fix: faithfulawaytns

`RomanceVisibilityState.UpdateSimReputation`: when the pure-track partner is known only to `MiniSimDescription.Find`
(the partner lives in another world), EA passes its null `SimDescription` variable to `SetReputationHelper`, which
then skips the Faithful / Eternally Faithful notification. After EA's method, when it changed the reputation to one
of the two with notifications asked for, the hook asks EA's `GetPureReputation` for the partner; when only the mini
description exists, it shows EA's notification (EA's TNS id and `LocalizeReputationKey` text) with the mini
description as the name (EA passes mini descriptions to localized text elsewhere, e.g. the break-up socials). The
reputation itself is EA's. Not fixed (rare): a partner id neither lookup knows leaves the reputation as it was.

## 4. Siblings

All `Add/RemoveIncreased|ReducedEffectiveness` callers in the decompiled code: ReputationStatistics, BuffManager
(add, travel re-add, remove), BuffTeenMoodSwing (its own random entry, paired), BachelorParty (situation-scoped),
SimDescription.Charisma.JokeTold, TraitManager. Covered here: reputation, Comedian, buff-owned entries. Trait-owned:
traitsocialeff. BuffTeenMoodSwing's random entry and BachelorParty's are not re-added (their owners hold no list to
read); a removal of a shared entry there is still reverted when a reputation / Comedian / buff owner lists it.

## 5. Counters

[45400] re-added after a removal, [45401] added at a SocialComponent build, [45402] would (runtime switch off),
[45403] errors, [45404] added by the world-load pass; [45405] faithful notification shown, [45406] would, [45407]
errors; 45408-45409 spare.

## 6. Proof status

Not run in game yet. Forced repro `repsocialeff-force` (queue `tools/harness/queues/force-repsocialeff-1222.json`,
agent step `repsocialeff_force`): on a Sim whose traits list none of the tested entries, EA's own calls: Manipulator
then Casanova, a Remove of Romance, a new SocialComponent filled by EA's UpdateEffectiveness, and the same with the
joke count at EA's Comedian number. Off: the bonus is lost in every case (`verdict: BROKEN`, would 45402 up). On: kept
(`verdict: FIXED`, 45400 and 45401 up). Errors 0. `faithfulawaytns` is exempt in fix-repro-check: it needs a partner
in another world; judged by 45405-45407 in play.

On a 4x or streamed world: the work is per removal / per new SocialComponent of one Sim, plus one pass over live Sims
at world load.
