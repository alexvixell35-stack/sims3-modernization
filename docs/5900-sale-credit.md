# 5900: salecredit and relicsaleprice, a sale is credited to the Sim that sold the item, at the price paid (2026-12-22)

Built from decompiled code, not yet run in game. Switches `salecredit` (tuning `kSaleCredit`) and `relicsaleprice` (`kRelicSalePrice`), both default ON: they restore EA's evident intent. Counters 49000-49005.

## 1. Cause [verified, decompiled]

- `GameObject.NotifySellBase(Sim seller, int value)` gets the seller, then calls `SoldFor(value)`, which has no seller. Six `SoldFor` overrides use `Sim.ActiveActor` instead:

| type | what goes to the selected Sim |
|---|---|
| `RockGemMetalBase` (gems, metals, rocks), `Insect` (with nanites), `Ingredient`, `AlchemyPotion`, `AlchemyCandle` | the `GotPaidEvent` behind the "earn N simoleons" wishes and challenges |
| `Relic` | the adventure journal's money earned from relics |

- Who sells while another Sim is selected:
  - `ConsignmentRegister`, `BotShopRegister` and `PotionShopConsignmentRegister` sell on a daily alarm and pass the consigning household member; so does the store produce stand (`FVShoppingRegister`). Only active-household consigners are processed, so the credit moves between household members, not to another household.
  - `SellableUIItem.SellItem(Sim)` (every sell dialog) and `Grocery.GetValueAndSell` (the rabbit hole's sell all) know the seller but call `SellBase(value)`, and `NotifySellBase(int)` then names `Sim.ActiveActor`. Here the Gardening sale count, the diving collectibles' money and the sold event go to the selected Sim too.
- `RelicStatTracking.RelicSold(relic)` adds `relic.Value`, not the price `SoldFor` was given, so the journal is wrong whenever a shop pays another price.
- Types that already credit the right Sim: `Fish` (angler), `TraitChip` and nanite `Terrarium` (creator), photographs and paintings (artist), sculptures.

## 2. Fix

- `SellItem`'s Sim, or the Sim whose inventory holds the item, is the seller of a `SellBase` sale. `NotifySellBase` uses it only when EA's argument is the selected Sim put in for want of a seller; a seller that EA names stands.
- While `NotifySellBase` runs, the six `SoldFor` hooks send EA's event, or EA's `RelicSold`, for that seller. The brewer's Spellcraft credit for a potion is as in EA's body.
- `relicsaleprice` adds the rest of the price (`value - relic.Value`) to the same journal total.
- EA's bodies run when the seller is the selected Sim or unknown (Build/Buy, the hand tool). The household funds and all tuning values are unchanged.

## 3. Counters and check

- 49000 would (switch off, a sale credited to another Sim), 49001 fixed, 49002 errors.
- 49003 would (journal counted the value, not the price), 49004 fixed, 49005 errors.

`Fixes.SaleCreditCheck run|result`: the seller rule's rows, the 9 swaps, the counters.

## 4. Forced repro

`salecredit-force` (tools/harness/repros.json), queue `tools/harness/queues/force-salecredit-1222.json`, agent step `salecredit_force`: five sales by a Sim who is not selected through the registers', the grocery's and the dialog's calls, a relic sold by that Sim, and a relic sold 25 above its value. A `kGotPaid` listener notes who is credited. Off: the selected Sim (BROKEN). On: the seller, and the journal at the price paid (FIXED).

## 5. Overlap

`nectarcredit` (open PR #1589) also swaps `NotifySellBase(Sim, int)`. The two stack in any order since 2026-12-22: `nectarcredit` no longer has its own copy of the method, so the real seller reaches EA's body for bottles too. `photosold` (#1451) swaps `SendObjectSoldEvent`, no conflict.
