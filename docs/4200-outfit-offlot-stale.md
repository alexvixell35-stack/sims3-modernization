# 4200: stale off-lot outfit value (outfitofflotstale)

2026-12-22. Built from decompiled code, not yet run in game. Switch `outfitofflotstale` (tuning `kOutfitOffLotStale`, ON by
default, logic fix), file `mods/ts3fixes/src/OutfitOffLotStale.cs`, counters 38800-38804, repro `outfitofflotstale-force`,
queue `tools/harness/queues/force-outfitofflotstale-1222.json`.

## Cause [verified, decompiled]

- A Sim that is not `Standing` when it sets off (seated, carrying, on a horse) cannot spin. EA then stores the outfit it should
  wear in `Sim.OutfitCategoryToUseForRoutingOffLot`. Setters: `WorkInRabbitHole.RouteNearEntranceAndIntoBuilding`,
  `GoToSchoolInRabbitHole`, `GoToPassportEventInRabbitHole`, `VisitCommunityLot.Run` (own workplace, cocktail followers),
  `CarpoolManager` (work and school), `Terrain` (go to work), `SchoolRabbitHole` (graduation) and
  `Sim.SwitchToFormalOutfitIfCocktail`. The work and school setters store the answer of
  `GetOutfitForClothingChange(GoingToWork | GoingToSchool)` made right before.
- The only reader is the `GoingOffLot` branch of `Sim.GetOutfitForClothingChange`, reached from
  `SimScriptAdaptor.CheckForClothingChangesBeforeRouting` on a walking route that leaves a non-world lot. It returns the stored
  value and clears it.
- Nothing else clears it: no reset, cleanup or time limit. A Sim that teleports to the carpool (no land route), drives, starts on
  a street or world lot, is reset or cancelled, or had a player-chosen outfit (GoingOffLot is blocked for a few hours) keeps the
  value. The next walk off any lot, maybe days later, spins it into a Career, school or Formal outfit for an unrelated outing.
- Our own `visitarrive` shortcut (`Fixes.cs` `VisitCommunityLotHook.Arrive`, counter 1292) stored the value for a Sim already
  standing on its workplace venue, which never walks off a lot for that trip.

## Fix

- The value lives 2 sim-hours (`kOlsWindowMinutes`, ours: EA has no tunable for it). Its time is the setter's own query
  (`GoingToWork` / `GoingToSchool`), or for values no such query preceded (formal setters, a value in a save) the first time any
  clothing query sees it.
- At the `GoingOffLot` read an older value is cleared first, so EA's branch takes its normal no-value path (keep the current
  outfit, or party clothing when in sleepwear, swimwear or naked). A fresh value is used exactly as EA does.
- With the switch on, `visitarrive` stores nothing (counter 38804). The released `Arrive` body is kept as `Arrive_v036` for saved
  stacks (docs/1021).
- All Sims, household included: a logic fix of a value that outlives its trip, not a teleport, skip or save change. Player orders
  are untouched; a player-chosen outfit already blocks this branch in EA's code.
- How results differ from EA: a Sim whose trip never walked off a lot no longer changes into that trip's outfit on a later walk.
  A trip whose walk off the lot starts more than 2 sim-hours after the setter (not seen in EA's flows) would also keep its
  current outfit.

## Hook

`Sim.GetOutfitForClothingChange(ClothesChangeReason, out OutfitCategories)`, swapped only when the switch is on at load
(`OlsHook.GofHook`). It can sit on a saved stack (the GettingOutOfBath branch calls `Autonomy.FindBestAction`); it has a stub
(swap-stack-audit row). The hook adds one field read per call; the dictionary is touched only when a value is set or a work or
school query runs. Cleared at world quit.

## Counters

| slot | meaning |
|---|---|
| 38800 | stale value cleared (NPC) |
| 38801 | stale value cleared (household or selected Sim) |
| 38802 | errors |
| 38803 | would: a stale value reached EA's branch with the runtime switch off |
| 38804 | visitarrive stored no value |

## Repro (forced)

`outfitofflotstale-force`: one NPC gets a Career value dated 6 sim-hours back; the step calls EA's own
`GetOutfitForClothingChange(GoingOffLot)` (a query, nothing spins) with the runtime switch off, then on. Off: verdict BROKEN,
would 38803 up. On: verdict FIXED, fixed 38800 up. Errors 0. `OutfitOffLotStaleCheck("run")` checks the rule rows.

## Siblings

`OutfitCategoryToUseWhenSpinOutOfOuterwear` has the same "set by a query" shape but is overwritten on every outerwear pick; left
as a lead. On a 4x or streamed world nothing changes: the table is per Sim and keyed by object id.
