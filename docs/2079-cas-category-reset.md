# 2079. CAS: the clothing panel opens on the last sub-tab browsed (`cascategoryreset`)

2026-12-18. Built from code, not yet run in game. Switch `cascategoryreset` (tuning `kCasCategoryReset`), default off.
Counters 9910-9912 (registry `fixes-9900`). Code: `mods/ts3fixes/src/CasCategoryReset.cs`, rule `CasCategoryResetCore.cs`.

Claim marks: **[verified]** = read in the decompiled UI code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Player report** (2026-12-17): "trying to browse formal outfits but it's showing me shoes".
- **Where the sub-tab lives** [verified]: the clothing sub-tab (Tops, Bottoms, Outfits, Shoes, Accessories) is the static
  `CASClothingCategory.sCurrentTypeCategory` (initial value Tops). `CASClothingCategory.Activate` fills the grid from it
  (with EA's fallback: Tops, or Outfits when no top is worn).
- **Where EA resets it** [verified]: only in the category bar's click, `CASClothing.OnClothingCategoryButtonClick`
  (`CurrentTypeCategory = Tops` at its end). Nothing resets it when the panel is created: `CASClothingCategory.Load` runs
  from `CASClothing.SetState` (CAS clothing from the summary), `CASDresserClothing.SetState` (a dresser's Plan Outfit)
  and `CAPAccessories` (pets). The static lives for the game session, so a clothing panel opened later, in any CAS
  visit, opens on the last sub-tab browsed: Plan Outfit, Formal, after browsing shoes earlier shows formal shoes.
- **The click's order** [inferred]: the click sets `CASModel.OutfitCategory` before its reset. In EA's code that set only
  pushes a `SetCategoryOperation` on the CAS operation stack (`CASLogic.RequestSetCategory`), and the grid is refilled
  when the operation runs and raises `OnSimOutfitCategoryChanged`, so the reset is normally in time. Setting it first
  costs nothing and holds whatever the order.
- Not a mod or CC issue for this symptom (CC tagged with the wrong category is a different one).

## 2. The fix

Two hooks under one switch, UI only (no Sim or save data):
- `CASClothingCategory.Load`: a remembered human sub-tab other than Tops (Bottoms, Outfits, Shoes, Accessories) is set
  to Tops, EA's initial value, before the panel is built. Pet tabs (CollarBridle, Saddles) keep EA's code.
- `CASClothing.OnClothingCategoryButtonClick`: a click on a category other than the current one sets Tops before EA's
  handler instead of after it. A click on the current category (EA returns at once) and every other control keep EA's code.

`Activate` then opens EA's own choice: Tops, or Outfits by EA's fallback when the Sim wears no top in that category
(a full-body formal outfit). Tops, not always Outfits: it is the tab EA's click picks and the static's initial value,
and EA's fallback already turns it into Outfits for full-body outfits; forcing Outfits would override EA for outfits made
of a top and bottoms. Changed behaviour within one CAS visit: leaving clothing and coming back opens on Tops instead of
the last sub-tab (the same as a new visit in EA's first use).

Counters: [9910] resets (load or click), [9911] would (switch off), [9912] errors (EA's code still runs).

## 3. Checks

- Self-test `node tools/selftest/cascategoryreset/run.ts`: the button ids, the click and load decisions; mutants
  (`node tools/harness/run-mutants.ts mods/ts3fixes/src/CasCategoryResetCore.cs --check "node tools/selftest/cascategoryreset/run.ts"`): 4 killed, 0 survived.
- Repro `cascategoryreset-check`: hooks and switch read back (`Fixes.CasCategoryResetCheck`). The live case: in CAS
  clothing browse the Shoes sub-tab, leave CAS, then a dresser's Plan Outfit, Formal. Off: formal shoes; on: Tops or
  Outfits, [9910] +1.
