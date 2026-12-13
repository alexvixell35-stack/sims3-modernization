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

The later pass takes the gnome too. The first mark runs while the household is unknown, so every home is deferred (`hhExempt`),
and a home only clouds at the docs/370 §187 second pass / §217 live keep re-cloud, once the household is known. Both read
`RecloudKeepKinds` (was vehicle, urnstone, gangway) and an NPC home needs the §42 de-sim lift (`KeepDesim`, was vehicle and
urnstone). Both now accept "stray gnome": the stray a gnome draws walks to the lot as a Sim and pages the home in, as the ghost
of a kept urn does. A role kind or a stone beside the gnome still keeps the lot loaded.

Found in game (2026-12-13, new game on Appaloosa Plains): the one gnome lot was an NPC home also pinned by its resident car
(`pins: resident vehicle,stray gnome`), refused at the first mark (household unknown) and again at the second pass
(`RecloudKeepKinds` refused the gnome kind) [measured].

## Checks

- `tools/selftest/keepkinds`: model lot with a gnome, a bench and a tree. Kept: lot born, only the gnome loaded, EA's pick sees it.
  Household lot and switch off: lot whole. Mutants (kind never applies, ignores the switch, ignores the household rule) all caught.
- `tools/selftest/cloudedcensus`: `KeepDesim` and `RecloudKeepKinds` take "stray gnome", alone and beside a vehicle, not beside a role giver or a stone.
- In game: the Appaloosa Plains sweep (`ap-clouded-sweep-1208x3`), with a household picked before the second pass. Expected: `keepkind: lot=... kind=stray gnome`, the mark
  blockers line without "stray gnome", every gnome lot paged in with census equal (objects out = objects back).
