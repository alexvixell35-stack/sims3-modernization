# 2018. Lots with stray / wildlife gnomes: keep the gnome, cloud the rest (`kCloudedKeepStrayGnomes`)

2026-12-13, branch `feature/clouded-keep-straygnome-1213`, from preview `31018a672`. Clouding item 2 ("lots with magic gnomes").

## The gap

docs/370 §47 pins every lot holding a Pets stray or wildlife gnome (`IStrayCatGnome`, `IStrayDogGnome`, `IStrayWildlifeGnome`;
classes `StrayGnome` subclasses and `StrayWildlifeGnome`, Sims3GameplayObjects). The pin is the H6 rule "stray gnome" in
`CloudedCore.cs`. Reason: EA reads the gnome through `Lot.GetObjects` in four places [verified, decompiled]:
- `StrayPets.GetStrayForLot`: the gnome's `AllowStrayPets` and `ChanceOfStrayGoingToLotFromGnome` pick a cat or a dog for the lot;
- `StrayGoToLot`: a stray arriving at a lot with a "no strays" gnome reacts to it instead (`ReactToStrayGnome`);
- `WildHorses.FindGoodLot`: a wildlife gnome's `DoesGnomeDisallowWildlifeType` removes the lot from the horse pick;
- `NPCAnimal`: the same reads for NPC animals.

A clouded lot answers "no gnome" to all four. So the lot stayed whole: Appaloosa Plains new game, 3 lots ("stray gnome 3" in the
mark blockers line, 2026-12-13 sweep) [measured].

## The fix

A new keep kind, as the urnstone (docs/990 §3.5) and the weather stone (docs/414 §3.1):
- `CbKeepKind` returns "stray gnome" for such a gnome on a lot that is not the household's (`hhExempt`: the active household's
  home, or any home while the household is unknown);
- the born mark's keep row (`CbKeepCloud`, `KeepPlan`) keeps the gnome and its slotted parent / children loaded in place, the rest
  of the lot clouds, and the row lifts the pin;
- EA's four readers see the live gnome with its own saved `AllowStrays` / wildlife settings, as vanilla.

`StrayGnome` is safe to keep alone [verified, decompiled]: its state is one persisted bool (`AllowStrays`), `OnStartup` only adds
interactions, and `MakeStatusConsistent` (creation and hand-tool placement only) reads the active household's home lot.

Switch `kCloudedKeepStrayGnomes` (ON, clouding feature; off = the lot stays whole as before). Pure rule
`CloudedCore.KeepStrayGnome(switchOn, isGnome, hhExempt)`.

Not changed: a live keep re-cloud (`RecloudKeepKinds`: vehicle, urnstone, gangway only) does not take a gnome lot; after its
page-in the lot stays loaded, as before.

## Checks

- `tools/selftest/keepkinds`: model lot with a gnome, a bench and a tree. Kept: lot born, only the gnome loaded, EA's pick sees it.
  Household lot and switch off: lot whole. Mutants (kind never applies, ignores the switch, ignores the household rule) all caught.
- In game: the Appaloosa Plains sweep (`ap-clouded-sweep-1208x3`). Expected: `keepkind: lot=... kind=stray gnome`, the mark
  blockers line without "stray gnome", every gnome lot paged in with census equal (objects out = objects back).
