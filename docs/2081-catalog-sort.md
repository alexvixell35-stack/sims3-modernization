# 2081. A list of the catalog stops the Sims for up to 0.4 seconds

Status: `[CatalogSort]` (`catalogsort.cpp`), on by default. Steam 1.67 only. Tested in game on 2026-12-26 (§3).

## 1. What is slow

`UserToolUtils.GetObjectProductListFiltered` (`0xCEAD70`, then `0xCEA970`) picks the products of a category and sorts them (`0xCEA7C0`). Products of
the same price are ordered by name, and the comparison `0xCE8360` looks both names up each time (`0xC93410` at `0xCE86AE` and `0xCE86BE`). One look-up
goes through every text table (`0x59CB00`, the walk that docs/301 §7 leaves open): 32 us with thousands of packages. [disassembly, measured]

Buy mode asks for such a list per category. In play a Kleptomaniac asks for two when work or school ends (`TraitFunctions`): the Sims stood still
for 490 ms, four times in 24 minutes in Bridgeport. [measured]

## 2. The fix

A text that was looked up for a list is kept for the session and copied from then on. The text tables are read at the start, so it cannot change
in play. The order is the same. Names that sit in the product itself are read as before.

`selftest` (`catalogsort-test.h`): 600 products give the same order with each name looked up once, and with none for the second list.

## 3. In game

Bridgeport, the two lists of the steal at work, asked with the fix on and off in turn. The order of the products was the same each time.

| | 2,152 products | 216 products |
|---|---|---|
| fix off | 424 ms, 405 ms | 15 ms, 17 ms |
| fix on, first list of the session | 73 ms | 9 ms |
| fix on, later | 3.5 ms, 3.3 ms | 0.6 ms, 0.6 ms |
