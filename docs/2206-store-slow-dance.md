# 2206. Store dance floor picks a slow-dance partner past its own gender filter (storeslowdance, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `storeslowdance` (tuning `kStoreSlowDance`), default ON because it
restores EA's intended behavior; improvement switch `storeslowdanceromance` (tuning `kStoreSlowDanceRomance`), default
ON because it is a clear improvement (it goes beyond what EA's code shows). Source `mods/ts3fixes/src/StoreSlowDance.cs`, check
`Fixes.StoreSlowDanceCheck run|result` (`StoreSlowDanceChecks.cs`). Counters 29656-29663.

## 1. What EA's code does

- [verified, decompiled `Sims3.Store.Objects.DanceFloorStore`] the slow dance interaction asks
  `GetBestSlowDancePartner(actor)` for a partner when the player picked none. With a partner (`actor.Partner`) EA returns
  that Sim if it is on the lot, else nobody.
- [verified, same method] Without a partner EA takes `GetSimsAvailableForSlowDance(actor)` (every actor on the lot who is
  human, teen or older and not a zombie), keeps the ones on the floor (`Parent` set), then builds a second list of the
  Sims whose sex is the actor's gender preference and whose gender preference is the actor's sex. It then returns a random
  Sim of the first list. The second list is never read: the filter EA wrote has no effect.
- [verified, same file] when the method returns nobody, the caller dances alone (EA's path for an empty list).

In play (inferred): a Sim with no partner who slow-dances on a store dance floor pulls a random dancer whatever both Sims'
gender preferences are.

## 2. Fix (`storeslowdance`, ON)

A swap of `DanceFloorStore.GetBestSlowDancePartner` (method-body swap with an original stub), installed only when the
switch is on at load. After EA's method:

- the partner branch, and an empty answer, are EA's answer untouched;
- a pick that passes EA's own gender filter is kept. Since EA picked uniformly from the floor list, a pick kept this way
  is uniform over the filtered list;
- a pick that fails it is replaced by a random Sim of the filtered list, built from EA's own `GetSimsAvailableForSlowDance`
  (by reflection) with EA's `Parent` test and EA's gender test; nobody when that list is empty (EA's own empty path).

No EA tuning changes. No player order is touched: a partner the player picked never reaches this method. It applies to
every Sim (who is picked to dance is not a route, teleport, fake or save change). With the runtime switch off after load
the hook only counts the case (29656) and returns EA's pick.

## 3. Improvement (`storeslowdanceromance`, ON)

EA's candidate list has no age-band, kin or on-duty test, so a teen can be paired with an adult, a Sim with a relative, or
a dancer with a working NPC. With this switch on (and `storeslowdance` on at load) the filter also needs EA's
`SimDescription.CanHaveRomanceWith` (teen with teen, young adult or older with young adult or older, not ruled out by
genealogy, no time traveller or descendant pairs) and a candidate with no `Service` and no `AssignedRole`. On by default
as a clear improvement, though EA's code does not show this rule for the dance floor. With it off, 29661 counts the picks it would have replaced.

## Counters

| slot | meaning |
|---|---|
| 29656 | would: EA's pick fails EA's gender filter, runtime switch off (EA's pick kept) |
| 29657 | picks replaced |
| 29658 | of those, nobody left (no partner) |
| 29659 | errors |
| 29660 | picks replaced for the romance rule only (`storeslowdanceromance` on) |
| 29661 | romance would: EA's pick passes the gender filter but not the romance rule, rule off |
| 29662-29663 | spare |

The slots sit in a hand-entered block (`fixes-29600`, sib2-1222) past the contributor ranges and may be renumbered at
import.

## Forced repro

Exempt (tools/harness/fix-repro-check.ts): the method needs a placed store dance floor with dancers parented to it; store
content is not in the repro saves and no base game type stands in for `DanceFloorStore`. The pure rule (both gender
directions, the romance rule on and off) has rows in `Fixes.StoreSlowDanceCheck run`. In normal play the counters show
the case: 29656 (off) or 29657 (on) rise when an autonomous slow dance picks across preference; 29659 stays 0.

## Overlap

- leads-store L8 is a null check in another `DanceFloorStore` method; nothing known patches `GetBestSlowDancePartner`.
- No other ts3fixes switch swaps it.

## Larger worlds

One extra list per replaced pick, the size of one lot's actors; nothing scales with the world.
