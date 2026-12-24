# 7200. The genie lamp and its wishes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GenieLampFix.cs`, checks in `GenieLampFixChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `lampkeep` | `kLampKeep` | on | 61000 / 61001 / 61002 |
| `itemstatekeep` | `kItemStateKeep` | on | 61003 / 61004 / 61005 |
| `showlampgift` | `kShowLampGift` | on | 61006 / 61007 / 61008 |
| `lampquestagain` | `kLampQuestAgain` | on | 61009 / 61010 / 61011 |
| `raisedeadlist` | `kRaiseDeadList` | on | 61012 / 61013 / 61014 |
| `ltrorder` | `kLtrOrder` | on | 61015 / 61016 / 61017 |
| `geniefreehome` | `kGenieFreeHome` | on | 61018 / 61019 / 61020 |

61021-61029 are spare.

## lampkeep

The path of a carried object on a trip:

1. Leaving: `HouseholdContents` stores each inventory as a stream. Every item writes itself with `ExportContent`.
2. Arriving, and again on the way back (`GameStates`, StartVacation and EndVacation): `Bin.ImportSim` calls `ImportInventoryInternal`. It
   destroys the inventory of the Sim in this world and makes every item again from the stream.
3. A move to another town does the same through `Bin.PlaceHousehold`.

A normal save and load keeps the lamp, it is a persisted object there. `GenieLamp` has no `ExportContent`, so after a trip it is dusty
again: three new wishes, no genie. The old genie stays in the service household for good, friendship included. When the freeing quest
is on its last step, the next rub makes a stranger and frees that one.

Fix: a carried lamp writes its wishes, the "has wished" flag and the genie's SimDescriptionId. After the import:

- the lamp takes its genie back at the first look at its menu, when she is in this world and still belongs to a lamp;
- in a trip world, where she does not exist, Rub is hidden until the household is home. EA hides it in Egypt, China and France too;
- in a new town she does not exist either. The lamp makes a new genie, with the wishes that were left. A lamp with no wishes left (the
  quest was running) is a fresh one there, as without the fix;
- a copy of the lamp (a household placed twice from the library) does not take the genie of the first.

The number waits in `mTimeSinceLastSocialWithGenie`. The game sets that field before it reads it, so a save stays good without the mod.

A lamp first rubbed at the university or in Oasis Landing still loses that genie on the way home. She lives in that world.

## itemstatekeep

The same path makes these new again: a juice keg is full, a cat toy and a repellent are unused, spoiled mermadic kelp is good. They write
their value now. Only things in an inventory do. Buy mode copies placed objects through the same methods, and a copy should be new.

Left alone: `PoisonedApple.mNumFoodUnitsLeft` never changes. `AnatomySkeleton` loses its owner and `BrainEnhancingMachine` its cooldown;
both are set again at the next use.

## showlampgift

`PerformTheShow.Run` gives the lamp for a result *greater than* `kPerformanceValueToGetGenieLamp`. That is Legendary, the best there is, in
code and in XML ("Performance level in order to receive a genie lamp as a gift"). So the gift, its notice and its 20-day wait were
never seen. The fix runs the same block with "at least", right after `CompletedShowCallback`.

## lampquestagain

At 0 wishes the lamp goes away, except while the freeing quest runs. When the quest is then cancelled, the lamp can summon the genie, but
Make a Wish is refused and the lamp cannot be sold. Fix: Make a Wish opens with only "Free the Genie", at no cost. EA's other rules
stay: the summoner only, once a day, a good enough relationship.

## raisedeadlist

The entry is enabled by any befriended ghost with a grave. The window that follows lists playable ghosts only. A befriended townie ghost
gave an empty window. Both use the window's rule now.

A playable ghost with an urn on the lot is listed twice. That is cosmetic and was left alone.

## ltrorder

`LongTermRelationshipTypes` is not ordered by warmth: ExSpouse, Ex, Enemy and OldEnemies come after BestFriend. Three places compare with
`<` or `>`. An ex or an enemy passes there only with the liking EA's table gives the asked level.

| Place | Before |
|---|---|
| `MakeWish.BuildListOfWishes` | an enemy genie can be freed |
| `GrimReaperSituation.CheckAndSetPetSavior` | a pet that hates its owner pleads with the Grim Reaper |
| `FutureDescendantHouseholdInfo.SortSimDescByAgeAndLTRComparison` | a hated descendant outlasts a friend |

Not changed: `ShowStage` lines 3014 and 3444 (an enemy counts as a juice buddy, one 5-point bonus) and `ForceIncreaseState` (an ex as prom date
stays an ex).

## geniefreehome

`OnFreedFromLamp` moves the genie in when there is room. With a full household she stayed in the service household: no home, no family, no
story progression, while EA's text promises a new friend. She gets what a SimBot gets that nobody adopts: a household of her own and a
virtual home. The household cap is not touched, and the quest is not blocked.

## Not built

- World Peace and World Misery moodlets reach every sleeping Sim in 5% of the nights, with or without a wish. Nothing in EA's texts says that a wish
  must come first, so this may be design.
- `ensorcelhome` from an older lead list is wrong: Ensorcelled is never added again after a trip.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the lamp is in the inventory, the
genie is in her own household and has a home (when the world has a shell lot), Make a Wish is now allowed. **Written, not read back at that
point:** `lampkeep` and `itemstatekeep` count when the stream has taken the values; the force steps read them back by importing.
`raisedeadlist` and `ltrorder` change an answer only.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `lampkeep-force` | a lamp with one wish and a genie goes through EA's stream; one step later, when the old lamp is gone, EA's Rub test runs | fresh lamp | same wishes and genie |
| `itemstatekeep-force` | the same with spoiled kelp | good | spoiled |
| `showlampgift-force` | the step after a legendary show; the agent step makes a show stage by its key if the town has none (the buy catalogue does not list it), undo removes it | no lamp | lamp |
| `lampquestagain-force` | Make a Wish at 0 wishes without the quest | refused | allowed |
| `raisedeadlist-force` | EA's enabled entry, nobody to raise | enabled | greyed out |
| `ltrorder-force` | the list of wishes of an enemy genie | freeing enabled | greyed out |
| `geniefreehome-force` | a household of eight frees its genie | service household | own household |

A test step cannot travel or play a show. A real trip with a used lamp is worth one look by hand.
