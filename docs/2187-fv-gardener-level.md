# 2187. A level-10 Gardener's Fruit & Veggie sales throw and pay nothing (`fvgardenerlevel`)

2026-12-19, decompiled, built from code, not run in game. Default off. Counters 11550-11552. Code:
`mods/ts3fixes/src/FvGardenerLevel.cs`, rule `FvGardenerLevelCore.cs`, self-check `tools/selftest/fvgardenerlevel`.

## 1. Bug [verified, decompiled]

`FVShoppingRegister.SellConsignedItems` (store Fruit & Veggie stand register): when a shopper buys consigned items and
the seller is a self-employed Gardener, EA adds `FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus[...]` to the sale.
EA copies the career level into a local, clamps it to 9 (the array has 10 entries), and then indexes the array with the
unclamped `Level` instead of the clamped local. The Gardener career goes to level 10 (`Highest_Level` 10 in
`SkillBasedCareers`, GameplayData), so at level 10 the index is 10 and the sale throws `IndexOutOfRangeException`.

By then the sold items have been taken off the consignment list and the "items sold" notice has shown the money. The
throw skips the payment, the `kEarnedMoneyFromSelfEployment` event and the `Destroy` of the sold items: the player sees
a sale notice, gets no money, and the items are gone. The shopper's buy interaction ends in a script error. It repeats
for every later sale while the Gardener stays at level 10.

A scan of all decompiled gameplay code for the same shape (a clamped local next to an array indexed with the unclamped
expression; `deadclamp` scan, regex over the decompiled sources) finds only this site.

## 2. Fix

With `fvgardenerlevel` on (installed only when on at load), a hook on `SellConsignedItems` runs EA's own body. Only for
a sale (not the daily ageing call) by a Gardener above level 9, and only while EA's array has its 10 entries, the bonus
array is swapped for the length of that call with a copy that has an 11th entry equal to entry 9. Every level then reads
the entry EA's clamp picks (levels 9 and 10 read entry 9). EA's array is put back afterwards, so no tuning value
changes. Any other array length, the switch off at run time, or a reflection miss: EA's body runs unchanged. Applies to
every Sim (an EA bug fix). No save data changes, so no household switch. No mod overlap known.

What the bonus does to the payout (`num += num * (1 + bonus)`) is EA's code and is not changed here.

## 3. Counters and check

[11550] level-10 Gardener sales run with the padded array (EA would throw), [11551] would (switch off, same case),
[11552] errors (EA's body ran unchanged).
`Ts3Fixes.Fixes.FvGardenerLevelCheck run|result` (repro `fvgardenerlevel-check`): what a level-10 sale reads from the
live array (off: past the end, BROKEN; on: entry 9, FIXED).

Game repro (not run): a self-employed Gardener at career level 10 consigns produce at a Fruit & Veggie stand register
with an NPC shopper buying. Off: "sold" notice, no money, items gone, script error on the shopper; on: the sale pays.
