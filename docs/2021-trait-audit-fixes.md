# 2021: Trait audit fixes

2026-12-13. Static audit of EA's trait code, then seven small fixes. Built, self-checked offline, **not run in game**.

Marks: **[verified]** = the code path was read end to end in the decompiled game and the effect follows from it.
**[inferred]** = needs a game check or XML data.

EA paths are in the decompiled `Sims3GameplaySystems` (`sys/`). simler90's core was checked per method with ILSpy.

Source: `mods/ts3fixes/src/TraitAudit.cs`, rules in `TraitAuditCore.cs`, self-check `tools/selftest/traitaudit`.

## Switches

Every fix changes what a Sim does, so each has two switches (household rule):

| Switch | Default | Acts on |
|---|---|---|
| `traitcommodityload` | on | Sims that are not household, selected or of unknown scope |
| `traitcommodityloadhh` | on | household and selected Sims too (with `traitcommodityload`) |
| `traitneuroticstale` | on | as above |
| `traitneuroticstalehh` | on | as above |
| `traitmarkerinherit` | on | newborns with no household-scope parent |
| `traitmarkerinherithh` | on | newborns of the household too |
| `traitoppositeself` | on | as `traitcommodityload` |
| `traitoppositeselfhh` | on | as `traitcommodityloadhh` |
| `traittempswap` | on | as `traitcommodityload`, decided when the buff swaps the traits |
| `traittempswaphh` | on | as `traitcommodityloadhh` |
| `traitcasrebind` | on | as `traitcommodityload`; the Sim is the one CAS wrote to |
| `traitcasrebindhh` | on | as `traitcommodityloadhh` |
| `traitcaskeep` | on | as `traitcommodityload`; the Sim is the existing Sim CAS edits |
| `traitcaskeephh` | on | as `traitcommodityloadhh` |

The `...hh` switches are on by default: each bug is EA's, and each fix restores EA's own intended path (the trait
lists AddElement fills, the anxiety alarm, EA's do-not-inherit list, a trait other than the old one, EA's own
SimDescription add and remove, the manager's own Sim, the traits the Sim had), so household Sims
get it too. Turn an `...hh` switch off to keep the household on EA's behavior. An `...hh` switch alone does nothing. No counters (the contributor ranges are full); the numbers are statics read by
the check.

## 1. Trait social commodities are lost on every load

- `sys/Sims3.Gameplay.ActorSystems/TraitManager.cs:90-94`: `mAutonomousCommodities` and `mAvoidedCommodities` are
  `[Persistable(false)]`. **[verified]**
- Writers: `AddElement` (`:935-956`) adds, `RemoveElement` (`:792`, `:800`) takes one entry out, the copy constructor
  (`:297-298`) copies. `Fixup` (`:318-364`) does not rebuild them. No other writer in `sys` or `obj`. **[verified]**
- Readers: `SocialComponent.CalculateDesiredSocialCommodity` (`SocialComponent.cs:1767`) and `SocialScore` (`:2704`,
  score 0 for an avoided commodity). **[verified]**
- Effect: after a load both lists are empty for every Sim, so the traits' `AutonomousDesiredCommodity` and
  `AutonomousAvoidedCommodity` columns stop steering autonomous socials until the trait is added again.
  **[inferred]**: which traits have these columns is XML data, and the size of the effect was not measured. The check
  below counts the Sims.
- s90: `TraitManager.Fixup` is the same. **[verified]** (s90's `AddElement` was not decompiled.)
- Fix: at world load, 5 sim-minutes later (the active household may not be known at load) and within 5 sim-minutes
  of a change of one of the two switches (a one-shot alarm that re-adds itself), each SimDescription of every household is visited. A list that lost entries (it holds nothing the
  traits do not name, and less than they name) is cleared and refilled the way `AddElement` fills it: the dictionary
  trait's array, `Undefined` skipped, duplicates kept. A complete list is left alone, so the pass is idempotent. A list
  with more entries than the traits name (the copy constructor followed by `AddElement`) is EA's state in a running
  session and is not touched. No hook, no save data.

## 2. Neurotic anxiety is dead after a reset

- `sys/Sims3.Gameplay.ActorSystems/TraitFunctions.cs:2182-2199`: `CheckForNeuroticAnxiety` runs only while
  `Sim.NeuroticCheckHandle` is the invalid handle, then stores the handle of a `DeleteOnReset` alarm. **[verified]**
- The handle is cleared by the three alarm callbacks (`sys/Sims3.Gameplay.Actors/Sim.cs:48801-48829`) and by Dispose
  (`:54428`). `AlarmManager.OnReset` (`AlarmManager.cs:636-686`) removes the timer and nothing clears the field.
  **[verified]**
- Effect: a Neurotic Sim that is reset within the delay after using a sink, stove or fireplace never gets Feeling
  Anxious again. The handle is a saved field. **[verified]**
- s90: same method. **[verified]**
- Fix: hook on `CheckForNeuroticAnxiety`. Before EA's method, a handle that has no entry in `AlarmManager.Global`'s
  `mTimers` is set to the invalid handle (a Sim's alarms always go to the global manager, `GameObject.cs:7632`).
  **[inferred]**: if the alarm is a yielding one, its timer leaves `mTimers` a moment before the callback runs; a check
  in that moment starts a second alarm and the Sim gets the buff twice.

## 3. Hidden marker traits are inherited

- `sys/Sims3.Gameplay.CAS/Genetics.cs:1565-1640`: `AssignTraits` copies every hidden trait of both parents to the
  newborn unless it is in `kHiddenTraitsToNotInherit` (`:469-488`, 17 entries, the last is the Mermaid trait).
  **[verified]**
- Missing later-pack markers, all in `TraitNames` and all added hidden by their only writers **[verified]**; that a
  parent can hold each of them at a birth is **[inferred]** for the bot and daycare ones:

| Trait | Writer | Effect on the child |
|---|---|---|
| `KrakenCooldownHiddenTrait` | `Boat.cs:831`, removed by an alarm `:837` | Kraken interaction blocked for life |
| `DreamPodHiddenTrait` | `Sims4DreamPodProgram.cs:74` | blocked from the dream pod program |
| `TimeTravelerHiddenTrait` | `OccultTimeTraveler.cs:217` | `OccultManager.cs:142` reports the occult |
| `DescendantHiddenTrait` | `FutureDescendantService.cs:328, 348` | marked as a generated descendant |
| `JuniorMascotHiddenTrait` | `UniversityMascot.cs:437`, `SocialCallback.cs:8640` | mascot uniform right |
| `DaycareProblemChildHiddenTrait` | `DaycareChildManagerProblemChild.cs:123` | daycare state |
| `RobotModeOnHiddenTrait` | `BuffRobotForm.cs:57`, removed with the buff | buff state without the buff |
| `BotHappyModeHiddenTrait`, `BotSadModeHiddenTrait`, `BotAngryModeHiddenTrait` | `Sim.cs:35984-36082`, `TraitChip.cs:293` | bot mood mode |

- Not included: `RobotHiddenTrait` (bots have no children) and `RecentlyGotUniversityOpportunity` (added with the
  visible `AddElement`, so whether it is hidden is XML data).
- s90: `AssignTraits` and the array are the same. **[verified]**
- Fix: the array is global and the fix is per baby (household rule), so the array is not extended. Hook on
  `AssignTraits`: after EA's method, each marker above that the newborn gained in the call is removed. The newborn has
  no household yet, so its parents decide: a parent of household, selected or unknown scope makes it a household baby.
  Sims born before the fix are not changed.

## 4. "Opposite traits" can pick the trait itself

- `TraitManager.GetDictionaryConflictingTraits(Trait)` (`TraitManager.cs:1643-1657`) excludes the input with
  `value != trait`. `Trait` has no `!=` operator and the input is a clone (`GetTraitFromDictionary`, `:1577-1585`), so
  the test is always true and every trait with set numbers is in its own list (`DoTraitsConflict(X, X)`,
  `:1619-1635`). **[verified]**
- `MakeOpposite` (`:1870-1884`, clone drone) and `MakeOppositeDuringGameplay` (`:1959-1995`, reward `OppositeTraits`)
  pick at random from that list. `BuffTemporaryTrait.cs:54-60` tests the guid; these two do not. **[verified]**
- Effect: for a trait with one opposite the pick is the trait itself half of the time: it is removed, added again and
  counted as changed. **[verified]**
- s90: all three methods are the same. **[verified]**
- Fix: hooks on the two methods run EA's code in EA's order with the trait's own guid taken out of the pick list. A
  trait whose list is then empty stays. `GetDictionaryConflictingTraits` is not changed (CAS reads it).

## 5. The temporary trait swap skips the trait effects and can lose the old trait

- `sys/Sims3.Gameplay.ActorSystems/BuffTemporaryTrait.cs:47-81`: `BuffInstanceTemporaryTrait.AddTemporaryTrait`
  (caller: reward type `TemporaryTrait`, `RewardsManager.cs:3548-3564`) removes the conflicting traits, or one random
  visible trait when there is none, with `TraitManager.RemoveElement`, and adds the new one with
  `TraitManager.AddElement`. `OnRemoval` (`:94-111`) removes it with `RemoveElement` and re-adds the old ones with
  `AddElement`. **[verified]**
- `SimDescription.AddTrait(Trait, bool, bool)` (`SimDescription.cs:4088-4102`) also runs `AddTraitEffects`,
  `AddEffectiveness`, `IdleManager.NotifyTraitAdded` and `SimTraitsChanged`; `RemoveTrait(Trait)` (`:4136-4153`) runs
  `RemoveTraitEffects`, `RemoveEffectiveness` and `NotifyTraitRemoved`. Nothing rebuilds the effects later:
  `AddTraitEffects` has no caller but these and `HudModel.cs:4381`. **[verified]**
- Effect: the swapped-in trait has no skill gain modifiers, motive, alarms or social effectiveness; the removed traits
  keep theirs for the whole buff. **[verified]** How visible that is in play was not measured. **[inferred]**
- `GetRandomVisibleElement` (`TraitManager.cs:761-781`) answers null for a Sim with no visible trait and `:70` reads
  `.Guid` from it: an exception inside the reward. **[verified]** That such a Sim can get the reward is **[inferred]**.
- `OnRemoval`'s `AddElement` (`TraitManager.cs:892-927`) answers false for a conflicting trait and at the trait cap,
  and the result is not read: a Sim that gained a trait during the buff loses the old one for good. **[verified]**
- s90: both methods are the same. **[verified]**
- Fix: hooks on the two methods run EA's code in EA's order with `SimDescription.RemoveTrait(Trait)` and
  `SimDescription.AddTrait(Trait, false, false)` (no failure UI), a null test on the random trait (nothing is removed
  then) and EA's `OnSimAgeChanged` HUD call. `RemoveTrait` does nothing for the two academic traits, so only a trait
  that left is listed for the re-add.
- The mark: a swap the fix made puts `TraitNames.Unknown` first in the instance's saved `TraitsRemoved` list. Only a
  marked instance is ended the fix's way, and always, whatever the switches say at that time: the end has to undo what
  the swap did (a swap with effects ended by EA's code leaves the temporary trait's effects on the Sim). An unmarked
  instance, EA's swap from before the fix or with the switch off, gets EA's `OnRemoval`. Without the mod EA's
  `AddElement(Unknown)` finds no dictionary trait and answers false. **[inferred]**: that no trait row has guid 0.
- When the re-add fails and the Sim does not have the trait, the old trait stays off: `temp-readd-failed` counts it and
  one line (`traittempswap: <Sim> did not get trait <T> back ...`) goes to the applied log and the native log. Its
  effects were removed at the swap, so the Sim is consistent, and it is never pushed over its trait cap.
- Not fixed: a save made with the mod and loaded without it ends a marked swap with EA's code.

## 6. A CAS accept leaves the trait manager bound to the CAS copy

- `sys/Sims3.Gameplay.CAS/SimDescriptionCore.cs:685-689`: `Set` does `TraitManager = new TraitManager(sdCore.TraitManager)`.
  The copy constructor (`TraitManager.cs:296-315`) copies `mSimDescription` from the source. **[verified]**
- Every in-game CAS mode edits a temporary copy (`CASLogic.SetSimDescription`, `CASLogic.cs:10144-10149`) and the
  accept runs `mSimDescEditExisting.Set(mCurrentSimData)` (`:9899-9901`). `SimDescription.Set`
  (`SimDescription.cs:7978-8002`) does not rebind. **[verified]**
- `TraitManager.SetSimDescription` is called only by the `SimDescription` copy constructor (`:3018`), `Fixup` (load),
  the travel merge, `AgingManager.cs:1358, 1494` and `CASLogic.cs:4999`. **[verified]**
- Effect: from the accept (dresser, mirror, stylist, tattoo, surgery, Edit in CAS) until the next load, travel or
  age-up the Sim's manager points at the discarded copy, which has no `CreatedSim`, so `TraitManager.Actor` is null.
  The trait-change rewards (`AddReplaceTraitDuringGameplay`, `RandomizeTraitsDuringGameplay`,
  `MakeOppositeDuringGameplay`) edit the dead copy, a gained trait sends no `TraitGainedEvent` and starts no listener,
  motive or desire alarm, and the trait cap reads the copy's age. **[verified]** Not seen in game. **[inferred]**
- s90: `SimDescriptionCore.Set` is the same. **[verified]**
- Fix: hook on `SimDescriptionCore.Set` (the declaring type's body; `SimDescription.Set` calls it as its base). After
  EA's method, a `SimDescription` whose manager is bound to another object gets
  `TraitManager.SetSimDescription(this)`. The alarm of fix 1 (world load, 5 sim-minutes later, after a change of one
  of the two switches) also rebinds every household SimDescription found bound elsewhere: Sims whose accept ran with
  the switch off. No save data: the binding is rebuilt at every load.
- Not fixed here: the copy constructor also drops the trained-trait marks, the listener objects and the club cooldown.

## 7. A trait edit in CAS drops the hidden and reward traits of an existing Sim

- UI: `CASCharacter.ShowTraitsDialogTask` (UI.dll) builds its list from `GetCurrentTraits`, which answers visible
  traits only (`CASLogic.cs:12375-12386`), and always calls `RequestSetTraits`, on Cancel too. **[verified]**
- `SetTraitsStep.Apply` (`CASLogic.cs:1408-1411`) calls `ExecuteSetTraits(..., keepSpecialOccultTraits: true)`
  (`:8971-8985`): `TraitManager.RemoveAllNonOccultTraitsForCAS` (`TraitManager.cs:1852-1868`) keeps the traits of
  `kOccultTraitsToKeepWhenClearIdentity` (Vampire, Unicorn) and removes all others, then the UI's visible list is
  added. Randomize traits and Randomize Sim take the same path (`:1402-1405`, `:6139-6140`, `:6211-6212`). **[verified]**
- On accept the stripped manager is copied to the real Sim (fix 6's `Set`). **[verified]**
- Effect: an existing Witch, Fairy, Werewolf, Genie, Mummy, Mermaid or PlantSim loses its hidden occult trait, a Sim
  loses its hidden career and marker traits and every bought lifetime reward trait, with no refund. **[verified]**
  Which CAS modes show the trait panel besides full Edit in CAS is **[inferred]**.
- s90: `RemoveAllNonOccultTraitsForCAS` is the same. **[verified]**
- Fix: hook on `RemoveAllNonOccultTraitsForCAS`. It acts only when `CASLogic.sSingleton` exists, its
  `mSimDescEditExisting` is set (written only by `LoadSim(SimDescription, ...)`, the edit of a Sim of the world,
  cleared when the preview Sim is destroyed), the manager is the one of `mCurrentSimData`, and the switch applies to
  the existing Sim. Before EA's method the traits that are not visible (hidden or reward) are listed; after it each
  one missing is added with `AddElement(guid, hidden)`, `hidden` true for a hidden trait and false for a reward trait
  (`AddElement` puts a reward trait in `RewardTraits` and never counts it against the cap). That is the call EA uses
  for its two kept traits, at the same place, before the visible list is added. `AddElement` refuses a trait that
  conflicts or whose pack is not installed: `cas-keep-skipped` counts it. EA's keep array is not read by the fix and
  not changed: what EA keeps is simply not missing afterwards.
- A new Sim in CAS (`ClearIdentity`, Create a Household) keeps EA's behaviour. An occult change made in CAS still
  works: `CASSim.AddRemoveOccultTraits` removes the hidden trait with its own call. Undo re-adds from a full list
  (`SetupOldTraits`) and finds the kept traits already there.
- **[inferred]**: a kept hidden or reward trait that conflicts with a visible trait picked in the same dialog wins,
  because it is added first (as EA's Vampire and Unicorn traits are). In the trait XML read here no hidden trait has
  an age flag (so the trait cap never refuses one) and only two pet reward traits have a conflict set.
- Traits already lost before the fix do not come back.

## Check

`Ts3Fixes.Fixes.TraitAuditCheck("status")` answers one line:

```
traitaudit: status sims=N commodity-empty=X commodity-expected=Y rebuilt=R neurotic-stale=S opposite-self=O hidden-markers-added=H hidden-markers-dropped=D temp-swaps=T temp-readd-failed=L cas-rebound=B cas-kept=K cas-keep-skipped=J commodity-empty-now=Z errors=E hooks=n/8 switches=...
```

- `sims`, `commodity-empty`, `commodity-expected`: snapshot at world load, before the first pass. `commodity-empty` =
  SimDescriptions whose traits name social commodities and whose two lists are empty.
- `rebuilt`: Sims refilled since the load. `commodity-empty-now`: counted at the call.
- `neurotic-stale`: stale handles cleared. `opposite-self`: own-trait entries taken out of a pick list.
- `temp-swaps`: temporary trait swaps the fix made. `temp-readd-failed`: old traits that could not come back.
- `cas-rebound`: trait managers bound to their own Sim again (hook and pass). `cas-kept`: hidden and reward traits
  added again after EA's CAS clear. `cas-keep-skipped`: ones `AddElement` refused.
- `hooks`: how many of the eight method swaps went in (fixes 2 to 7; fix 1 has none).
- `hidden-markers-added`: marker traits the fix guards (10). `hidden-markers-dropped`: markers removed from newborns.

Bug 1 is real in a save when `commodity-empty` > 0 after its load. Repro `traitaudit-check` (Baseline-BP) loads, turns
all fourteen switches on, waits 30 s and reads the line. It opens no CAS session, so fixes 6 and 7 are only armed.

## Not checked

- Nothing ran in game: that the eight hooks swap (the applied log names a refused swap), the load snapshot, the
  effect on autonomous socials, and a CAS session with fixes 6 and 7.
- The trait XML (`AutonomousDesiredCommodity`, `AutonomousAvoidedCommodity`, which traits are hidden).
- SimDescriptions outside a household (urnstones, the mini pool) are not visited by fix 1.
