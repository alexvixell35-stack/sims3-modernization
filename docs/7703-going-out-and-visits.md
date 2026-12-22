# 7703. Going out together, visits, and what was read for Late Night (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LateNightFixes.cs`, checks in `LateNightFixesChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled]
unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `withpicker` | `kWithPicker` | on | 66100 / 66101 / 66102 |
| `visithostadult` | `kVisitHostAdult` | on | 66103 / 66104 / 66105 |
| `proprietoroutfit` | `kProprietorOutfit` | on | 66106 / 66107 / 66108 |

66109-66139 are spare.

## withpicker

`Terrain.GoHereWith.GetValidFollowers(actor, disallowedSpecies, bAllowToddlersAndBabies)` passes `None` on instead of `disallowedSpecies`.
Its callers ask for a list without animals: subway and hover train "Travel To With", restaurants (`EatOutside`, `Restaurant`,
`RestaurantInteraction`), "Visit With" of rabbit holes, store skydiving. So horses, dogs and cats are offered and then dropped, fail to
route, or hold up the leader. EA's own species test is now applied. `Boat` calls the full version and was right already.

The menu tests of the two stations ask for any follower. With only a pet nearby they would now open an empty list, so they ask the same
question as the list. Pets in "Go Here With", "Visit Lot With" and cars stay, as EA allows them there.

## visithostadult

A visit keeps a list of hosts who are at home. `TimeForGuestToLeave` takes the first one to ask the guest to leave, and
`VisitorWantsToComeIn` the first one to let him in when the closest friend is not at home. EA leaves toddlers out when it looks for the
closest friend (`FindMostFriendlyHost`), but not here. Hosts who come home are added at the end. So after a working day the toddler is the
first host, and is told to play an adult's animation [verified]; what that looks like in game is not checked [inferred: a wrong pose, or a
wait for EA's 15 minute reminder]. Each older host is now put before the first toddler. A toddler who was taken as the closest friend because nobody else was home gives way too.

## proprietoroutfit

`Proprietor.StartRole` throws the work outfit away when the venue type differs from `mOutfitVenueType`. Nothing sets that field, so the test
is true at every shift: the outfit is made again each time, and can look different every day. The type is now stored after the test.

## Checked and not built

- `Route.PlanToPointRadius(destObj, ..)` drops its orientation argument. The only caller that asks for something else (`Sprinkler`) uses only
  the place, not the direction. No effect.
- `Sim.PlayReaction(observee, fullBody, overlay)` drops the overlay. EA has no call that plays a second reaction as an overlay, so there is
  nothing to restore; the full reaction plays.
- `CarrySystem.PickUp(.., eventNumber)` always uses event 101. The caller that passes 0 (`ClothingPileDry`) works only because of that.
- Store ice cream maker: the clean-up at event 135 is never registered. The plate and bacon it means are removed at events 100 and 101.

## Read for Late Night, no new bug

- **Police and fire trucks at high-rises** (`PoliceSituation`, `DriveToLotInServiceCar`, `CarNpcManager`, `FireEngine`,
  `FirefighterSituation`): workers who live in a high-rise start at their building, the others off screen; parking spots are given back
  when the car is removed. A curfew ride gives back the spot at the wrong lot, but the removal of the car does it anyway.
- **Roofs:** no script code for roof terraces. Only jetpack landing and the smoke over a fire ask for a roof.
- **`GameplayMovingModel`:** no high-rise bug besides the butler (docs/7702). Funds and a failing move are handled by the family fixes and
  `moveapplyguard`.
- **`VisitSituation`:** read in full; `visithostadult` is the only new find. The alarm leaks on retry are known.
- **Group outings by phone or click:** "Meet at" with several guests is fixed by `invitemeetall`, the dialogs by `groupinvitedialog`. The
  start code in `VisitLot`, `VisitCommunityLot`, `Terrain` and `Subway` is consistent.

## Works with

simler90's core mod changes none of the hooked methods (docs/data/mod-method-diff.csv).

## Repros

`<switch>-force` for all three (steps `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `visithostadult` needs a town home with a toddler and an adult at home,
`proprietoroutfit` a venue with a proprietor; without one the setup step says so.
