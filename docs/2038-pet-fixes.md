# 2038: nine EA pet and horse defects

2026-12-14. Static: decompiled game code. Every method below is the same in vanilla and in simler90's core (compared
body by body). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (default ON: `lazyracing`, `lazyracinghh`, proven in game 2026-12-21; the others are OFF since v0.3.6 and wait for a proof), one pair per fix: `horsethrowrider`, `horsemountltr`,
`horsesleepspot`, `shoostrayroute`, `littledoggreet`, `littledoggrowl`, `litterboxnausea`, `feedtreatskittish`,
`lazyracing`, each with an `...hh` switch. The base switch never acts when a household, selected or unknown-scope Sim
or pet is involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path). Code: `mods/ts3fixes/src/PetFix.cs`, rules in
`PetFixCore.cs`, self-check `tools/selftest/petfix` (53 rows), repro `petfix-check`, status op `PetFixCheck`. Counters
22920-22959 (§10), nothing of ours saved. §1 and §9 change EA's own saved state the way EA's code does (see there).

Numbers below are the shipped tuning XML (the C# defaults differ for several of them).

## 0. `horsetraitscore` (docs/572 §13) with simler90's core: no double count [verified]

- simler90's `EnterEquestrianCompetition.AddScoreForTraits` tests `Horse.HasTrait`; vanilla tests `Actor.HasTrait`
  (the rider). That one line is the only difference in the method and its caller `CurrentLegScore`.
- `HorseTraitHook.TraitsHook` (PetsLogic.cs) replaces the body (`Fixes.Patch` swaps it). With the switch on it returns
  the horse's sum itself; EA's method (`TraitsOrig`) runs only when the switch is off, the horse is null or on an
  error. With simler90's core the score is therefore the horse's sum once, the same number simler's own body gives.
- Nothing changed. The only side effect: counter 2630 counts every competition, also where the core was right already.

## 1. `horsethrowrider`: the Untrained and Ornery throw rules never work as tuned [verified]

- `BeingRiddenPosture.OnHorseMoodChanged` (on every `MoodChanged` of the horse) picks a threshold and a chance:
  Untrained `UntrainedHorseThrowRiderLtrThreshold` (80, "LTR below which an untrained horse has a chance to throw a
  rider") and `UntrainedHorseChanceToThrowRider` (30, a percent); Ornery (`MeanPet`) `kOrneryMoodThresholdToThrowRider`
  (25) and `kOrneryChanceToThrowRiderWhileInBadMood` (0.4); else -30 and 0.2. It tests `MoodValue <= threshold &&
  RandomChance01(chance)` and pushes an autonomous `ThrowRider`.
- Untrained: the LTR threshold is compared with the MOOD, and `RandomChance01(30)` is always true: a throw is pushed on
  every mood change.
- `InteractionQueue.AddInteraction` runs the entry's `Test`. `ThrowRider.Definition.Test` (not forced) passes only at
  mood <= `BeingRiddenPosture.kMoodThresholdToThrowRider` (-30) without Gentle, or Exhausted / Starving.
- Effect: an untrained horse throws its rider on its first mood change at mood -30 or less (100%), and never because
  of a low liking. Ornery's 25 is gated back to -30, so an Ornery horse differs from others only by 40% against 20%.
- Fix: for an Untrained or Ornery horse the hook runs EA's rule as tuned: Untrained = liking (horse, rider) <= 80 and
  30%; Ornery = mood <= 25 and 40%. A throw is queued as `PushThrowRider` does, with EA's forced definition
  (`ThrowRider.Definition(forceThrow: true)`, as `BuffOnFire` and `PetStartleBehavior` use it). Every other horse runs
  EA's method.
- **Defaults: `horsethrowrider` on (NPC horses and riders), `horsethrowriderhh` OFF.** On the player's horses this is
  a big balance change (below); the player decides whether to turn `horsethrowriderhh` on.
- **Balance change, both ways.** An untrained horse no longer throws for a bad mood, and does throw at a
  liking of 80 or less in any mood. The roll is per mood change (each change of the whole-number mood or its flavour;
  for the selected Sim every update), so such a horse throws its rider within minutes of riding, -30 liking each
  (`kLTRDelta`). A new untrained horse is ridden for long only at a liking over 80. An Ornery horse throws from mood 25
  down. Gentle no longer blocks an Untrained / Ornery throw (the forced definition skips EA's Test).
- Scope: the horse and the rider.

## 2. `horsemountltr`: an untrained horse is mounted from the saddle threshold [verified]

- `Sim.Mount.Run`: `num = Target.HasTrait(UntrainedHorse) ? TraitTuning.UntrainedHorseSaddleLtrThreshold :
  RidingSkill.kMinLtrForMountAccept`, then `RunGenericPetReject` below it. `kUntrainedHorseMountLtrThreshold` (50,
  "LTR below which an untrained horse will refuse to be mounted") is read nowhere; `Saddle` reads the saddle one (25).
- Effect: an untrained horse at liking 25 to 50 lets itself be mounted.
- `Sim.Mount.Run` is already swapped by `RideRunHook` (UnseenViewers.cs, docs/335). That hook calls the fix around
  EA's Run: when the horse is untrained and the liking is in [saddle, mount), the private static
  `kUntrainedHorseSaddleLtrThreshold` holds the mount value while EA's Run runs, and gets EA's value back when Run
  returns or throws. EA's own reject (animation, return false) does the rest.
- The value is global while that Run runs (route to the jig included). Another untrained horse's saddle or mount check
  in those seconds reads 50 too **[inferred: rare]**. A swap is put back at world quit, and at the next Mount when it
  is two sim hours old (a task that never came back).
- Scope: the rider and the horse.

**Review 12-20 (bugfix/review-five-fixes-1220): the saddle swap is gone.** `Sim.Mount.Run` reads the threshold after
`BeginSocialInteraction` (the script yields there), so the shared static held the mount value while other riders' Mount.Run
and `Saddle.Run` read it [verified, decompiled]. `RideRunHook.MountHook` now returns false before EA's Run when the liking is
in [saddle, mount) (same scope and switches); nothing is swapped. Cost: the refusal has no reject animation (EA's
`RunGenericPetReject` needs the social begun). Sections above that describe the swap are superseded.

## 3. `horsesleepspot`: a horse's failed roll takes the dog weights [verified; route outcome inferred]

- `PetManager.CheckForChangeOfFavoriteSleepingSpot`: `if (Owner.IsHorse && RandomChance(kHorseFavoriteSleepingSpotChance
  = 25)) { change; return; }`. A failed roll falls through to `kDogFavoriteSleepingSpotWeights` (1, 5, 3): weight 5
  sets the favourite POSITION to the bed of a household Sim the horse likes over 50.
- `Sim.HorseNap.Run` calls it after every home nap and uses a favourite position 40% of the time
  (`kChanceToUseFavoriteSurfaceOrFloorSpot`) through `CreateJigAndRoute`.
- Effect **[inferred]**: a horse tries to nap at a bed in the house; the jig route fails or ends indoors.
- Fix: for a horse the hook runs EA's method up to its horse return: the same "already the favourite" test, the 25%
  roll, then return. A favourite position that is exactly a household Sim's bed position (no favourite object) is
  cleared first (small: an exact match, a stall nap uses the stall object). A bed moved since keeps its old spot.
- Scope: the horse.

## 4. `shoostrayroute`: Shoo stops when its route fails [verified]

- `Sim.ShooStray.Run` returns false when `RouteToDynamicObjectRadius(Target, 2, 6)` fails. The tunable comment on
  `kRouteRadius`: "If the route fails, the shoo will still occur."
- Fix: after EA's Run returned false (its only false), EA's tail runs: turn, scream balloon, shoo animation,
  `kLTRChange`, `MakeSimGoHome` for a stray or `NPCAnimal.OnShooed`. Not when the actor has a cancel exit reason
  (`ExitReason.CancelExternal`), and not when the stray is gone or off the actor's home lot.
- **hh is needed.** `ShooStray`'s Test needs the target on the actor's home lot, so the actor is nearly always a
  household Sim (player order or the household's autonomy). The base switch alone covers only NPC homes; `shoostrayroutehh`
  (on) is where the fix acts in a normal game. It only completes the order the player gave, as EA's comment says.

## 5. `littledoggreet`: a little dog greets at any liking [verified]

- `Sim.RunPetGreetBehavior(findDoor: false, considerLtr: true)` (from `VisitSituation`): the species switch has Dog
  (`kRequiredLtrToGreetDog` 20), Cat (60) and Horse (40); a little dog keeps 0.
- Fix: when a little dog the fix covers lives on that lot, EA's body (the findDoor-false path) runs with the dog
  threshold for little dogs; otherwise EA's method runs. The door search path (`findDoor: true`) never reads the
  liking and is left alone.
- Scope: the visitor and the little dog.

## 6. `littledoggrowl`: an aggressive little dog never answers Let Sniff Hand [verified]

- `SocialCallback.LetSniffHandProcAfter`, aggressive branch: at liking <= 0 and 50%, Cat "Cat Hiss", Dog "Growl At",
  Horse "Stamp At"; a little dog pushes nothing (and, the first test passed, no Sniff either).
- "Growl At" lists little dogs (`AGE x="CD,AD,ED,CL,AL,EL"`, SocialData EP5) and has a dog growl jig.
- Fix: for an aggressive little dog EA's aggressive branch runs with "Growl At"; every other pet runs EA's method.
- Scope: the human and the little dog.

## 7. `litterboxnausea`: the Skittish multiplier is added [verified; low]

- `LitterBox.EatFromLitterBox.Run`: `RandomChance(kChanceNauseousFromEat + GetSkittishPetNausousMultiplier(Actor))`:
  30 + 1.1 = 31.1% for a Skittish pet, 31% for the rest. `CatToy`, `LitterPile`, `VomitPile`, `Hygienator` multiply.
- Fix: `PetManager.GetSkittishPetNausousMultiplier` is hooked. While the pet's current interaction is
  `EatFromLitterBox` it returns `30 x (m - 1)`, so EA's sum is `30 x m`: 33% Skittish, 30% the rest.
- Scope: the pet.

## 8. `feedtreatskittish`: Feed Treat asks the human's multiplier [verified; low]

- `SocialCallback.FeedTreatAfterCallback`: `target.HasTrait(PiggyPet) && ... && RandomChance(kFeedTreatChanceHack *
  GetSkittishPetNausousMultiplier(actor))`. The actor is the human: always 1.
- Fix: while EA's callback runs (no yield) for a Skittish target, the multiplier hook of §7 answers for the target:
  33% instead of 30% for a Skittish Piggy pet.
- Scope: the human and the pet.

## 9. `lazyracing`: a Lazy horse never gains Racing [verified]

- Not covered on main nor on `fix/trait-audit-1213` (docs/2021 lists the general double count as "not built" and fixes
  Hates Jumping's sign only).
- The trait path (`TraitManager.AddTraitSkillGainModifiers`, from `SimDescription.AddTrait` and once from
  `SkillManager.OnLoadFixup` for a Sim with no modifier table) subtracts `1 - LazyPetRacingSkillMultiplier` (0.5) from
  the Racing gain modifier, learned or not. `Racing.OnSkillAddition` subtracts it again when Racing is learned.
  `Skill.ComputeSkillGainMod` holds the sum at -1: gain factor 1 + (-1) = 0.
- Effect: a horse that is Lazy before it learns Racing (born with it; Racing comes with the first ride) never gains
  Racing. The table is saved, so it stays.
- Fix: before EA's `OnSkillAddition` the hook reads the Racing modifier. When it holds exactly the trait share (-0.5),
  after EA's method (now -1.0) the share is put back: -0.5, x0.5 as tuned. Any other value (the skill path alone, a
  training-post bonus in the table) keeps EA's result.
- Repair: at world load a Lazy horse that has Racing and a Racing modifier of exactly -1.0 gets 0.5 back. This writes
  EA's own saved table, as EA's code does; turning the switch off later does not take it back.
- **[inferred]** Exactly -1.0 from another mix (one Lazy share plus -0.5 left by a buff's generic skill multiplier)
  would also be repaired. None was found for Racing: the training posts and set bonuses add and undo their own add.
- Seen, not built: Fast has the same two paths (`FastPetRacingSkillMultiplier` 1.25): x1.5 instead of x1.25.
- Scope: the horse.

## 10. Checks

- `node tools/selftest/petfix/run.ts`: 53 rows (household gate, each rule, EA's formulas as mutants).
- Repro `petfix-check`: switches off, `PetFixCheck status`, switches on, `status`. Expected: `hooks=8/8 mounthook=in
  errors=0 not-found=none`.
- `PetFixCheck status`: per fix, how often it acted this session; (no `saddle-swapped` any more: the swap is gone, review 12-20).
- Counters 22920-22950, per fix `would` (switch off, EA's buggy path ran), `fixed`, `errors` (names `<switch>_would` etc. in
  the counter dump): throw 22920-22923, mount 22924-22926, sleep spot 22927-22930, shoo 22931-22933, greet 22934-22936,
  growl 22937-22939 and 22950, litter 22940-22942, treat 22943-22945, lazy 22946-22949. `PetFixCheck result` (or
  `result <switch>`) returns and logs one `<switch> result (switch on|off): would ..., fixed ..., errors ...` line each.
- Forced repro `lazyracing-force` (queue `tools/harness/queues/force-pr1113-1221.json`): agent step `lazyracing_force`
  makes an NPC Lazy horse at one share and runs EA's `AddElement(Racing)`, off then on. Off must count `would` 22946, on
  `fixed` 22947, errors 0. Run in game 2026-12-21: off BROKEN, on FIXED,
  errors 0. The other eight switches have no forced repro yet.

## 11. Still inferred

- The in-game effect of all nine fixes: nothing was run in game.
- That each hook goes in (`hooks=8/8`, `mounthook=in`): the targets resolve at build time, the swaps run in game.
- §1: how often a ridden horse's mood changes, so how fast an untrained horse throws.
- §2: the global saddle value during a Mount; §3: where the dog-weight bed spot took a horse; §9: the repair's match.
