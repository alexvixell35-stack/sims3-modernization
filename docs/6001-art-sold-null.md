# 6001. A painting with an unknown painter breaks the sale (artsoldnull) (artsoldnull, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ArtSoldNull.cs`, checks in `ArtSoldNullChecks.cs`. Default ON. No EA tuning value
changes, no Sim is moved and no player order is touched. Applies to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `artsoldnull` | `kArtSoldNull` | 49620 / 49621 / 49622 |

Slots 49620-49639 are this block; the rest are spare.

## artsoldnull

[verified, decompiled] `EaselCanvas.SoldFor` reads `Artist.CreatedSim` and `Artist.SkillManager` with no null test. `Artist`
is `SimDescription.Find(PainterSimId)`, which is null for a painting imported from the library or the Exchange, or whose
painter this world does not know. `EaselCanvas.SellImageObject`, `Photograph.SoldFor` and `GameObject.SoldFor` all test it.

`SoldFor` runs from `GameObject.NotifySellBase`: buy-mode sales and the daily sale of `ConsignmentRegister`,
`PotionShopConsignmentRegister`, `BotShopRegister` and the store's `FVShoppingRegister`. In a register the daily alarm throws
in the middle of its loop:
- items sold earlier in that pass are already off the list, but EA pays the day's total after the loop, so they are never paid;
- the painting stays on the list and can throw again on a later day.

Fix: with no artist the call returns, as in EA's siblings. The caller goes on and pays EA's price once. No price changes.

## Already covered

- The `Sell` interaction's half (`ImageObject.SellImageObject` pays, then throws, and the item stays) is `artsellnoartist`
  (docs/574, on).
- An ice sculpture whose sculptor is gone is `meltalarm` (docs/591, on).

## Checked and not built

- "Sculptures miss the artist-died bonus" is not a bug: `SimDescription.Find` also walks the urnstones and returns the dead
  Sim's description, so `AppreciateSculpture` sees `IsDead`.
- Caching `SculptureComponent.Artist` and unknown painters in `ImageObject.Artist`: the readers are tooltips, sales and one
  daily tick, so nothing is hot.

## Proof status

Not run in game yet. Forced repros, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | Setup | Trigger |
|---|---|---|
| `artsoldnull-force` | a canvas whose painter id is unknown to this world for the test | EA's GameObject.NotifySellBase, as the consignment register calls it |

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0, switch read back. `undo` restores what the test changed.

Repro built, not yet run in game.
