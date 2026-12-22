# 2907: Pets and culture trait rows without their commodity (`petloverdraw`, `culturedraw`)

Status: decompiled, trait / motive / ITUN XML read, built, NOT RUN in game. Branch `fix/traitcommodityrows`. Counters 30610-30617
(block 30610-30629).

## Bug (verified in code and data)
- A trait's autonomy draw is its motive. `Trait.Commodity` is filled only from the row's `CommodityName`
  (`TraitManager.ParseTraitData` -> `Trait` ctor, which also fills `Trait.sTraitToCommodity` / `sCommodityToTrait`).
- `TraitManager.AddElement` (outside CharacterImport) calls `OnTraitAddition` (`Sim.UpdateMotiveTunings`) and then
  `Motives.CreateMotive(trait.Commodity)` when it is not None; `Motives.CreateMotives` -> `TraitManager.AddDesires` does the same when
  a Sim is instantiated. An ITUN output of a trait commodity scores only for a Sim with that motive.
- Rows with no `CommodityName` although EA built the rest of the chain (CommodityKind in `CommodityLists.AllMotives`, `<Motive>` tuning
  in the Motives XML, ITUN advertisers):

| switch | row (TraitNames) | commodity | ITUN advertisers |
|---|---|---|---|
| petloverdraw | AnimalLover | TraitAnimalLover | 7 (MinorPet.PlayWith, Sim.Awwww, WatchWildHorse, RockingRider.PetRockingRider, HoloDisc Feed / CareFor, PlayWithCatToyWallDancer) |
| petloverdraw | CatPerson | TraitCatPerson | 8 (BrushCat, CatToy.Nudge, WatchCatJungleGym, WatchPetPlayWithCatToy, PraiseFor / ScoldFor, Awwww, WallDancer) |
| petloverdraw | DogPerson | TraitDogPerson | 5 (BrushDog, PlayFetch, PraiseFor / ScoldFor, Awwww) |
| culturedraw | CultureEgypt | TraitEgyptianCulture | 3 (Sandbox PlayOn / HangOutOn, PlayInSand) |
| culturedraw | CultureFrance | TraitFrenchCulture | 1 (BarAdvanced.OrderDrink) |

- Effect: Animal Lover, Cat Person and Dog Person Sims show no extra autonomous interest in pets; World Adventures locals no culture pull.

## Fix
Both switches default ON (EA intent: the consumer side exists and is tuned; no EA value changes).
- At app startup (ApplyTuned) and at every world load, for each row whose switch is on and whose motive tuning exists: the
  TraitManager dictionary's own entry (the master; `GetTraitFromDictionary` returns a clone, so writing to it would change nothing)
  gets the commodity in its non-persisted data, and Trait's two commodity maps get the pair, as EA's ctor does for a filled row.
- Copies Sims already hold (every household SimDescription's TraitManager entry) get the commodity; instantiated Sims with the trait
  get EA's motive (`Motives.CreateMotive`, per-Sim tunings refreshed first as OnTraitAddition does). Later AddElement and
  instantiation use EA's own path. `Trait.Fixup` copies the master at load, so loaded Sims are covered once the master is set.
- A switch turned off at runtime puts the rows this fix set back to EA's empty commodity (the forced repro uses this).
- All Sims (EA bug fix; the commodity is non-persisted trait data and the motive is EA's own).

Counters: petloverdraw 30610 rows set, 30611 Sims given the motive, 30612 would (rows left or put back empty with the switch off),
30613 errors; culturedraw 30614-30617 the same.

## Left out (leads)
- CultureChina (TraitAsianCulture): tuning exists but no ITUN advertises it; a motive there would draw nothing, so it is not touched.
- Same-shape rows with tuning but no advertiser (NeverNude, IndependentPet, ShyPet, ... per the 12-22 trait audit): nothing to fix.

## Efficiency
No efficiency change: the work runs once per startup and world load (five rows, one pass over household Sims).

## Proof
- Self-check `Ts3Fixes.Fixes.TraitCommodityRowsCheck("run")`: decision rows, per row the master commodity, tuning and Sims with the
  trait but no motive.
- Forced repros `petloverdraw-force` / `culturedraw-force` (queues `force-petloverdraw-1222.json`, `force-culturedraw-1222.json`):
  rows synced to the runtime switch, then EA's own AddElement(CatPerson) / AddElement(CultureEgypt, hidden) for an NPC; off = no motive
  (would), on = EA's motive (fixed), errors 0, switch read back.

## Pre-mortem
- Another mod that fills these rows: the fix sees a non-empty commodity and leaves it (action 0).
- Mods enumerating TraitManager.GetDictionaryTraits see the commodity; that is EA's data shape for every other trait.
- Overlap: traitcommodityload (docs/2021) rebuilds social commodity lists after load, a different field; no NRaas or other
  third-party code used.
