# 2042: EA household-move defects

2026-12-14. Static: decompiled game code (simler90's core; the code is the same as EA's in every place below). Built,
not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game. Line numbers
are those of the decompile of the game's Sims3GameplaySystems / Sims3GameplayObjects / Sims3.UI. GMM =
`Sims3.Gameplay.Moving.GameplayMovingModel` (the in-game move dialog's model: Move Out on the phone and computer, Ask to
Move In, the marriage move), GEMM = `GameEntryMovingModel` (its base class, Edit Town's model).

Switches: `marrymovehomevalue`, `marrymoveinventory`, `boardingmovein`, `automovelotpick`, `privatelotcarpool`,
`automoveinventory`, `kickoutofflot`, `movebiokeep`, each with an `...hh` switch (`automovelotpickhh` added by
docs/2048). All default on except `kickoutofflot` and `kickoutofflothh` (off, section 7). The base switch never
acts when a household, selected or unknown-scope Sim, or the active household's own move, is involved; the `hh` switch
widens it. Most of these moves are the player's own, so in play the `hh` switches do the work. Code:
`mods/ts3fixes/src/MoveFix.cs`, rules in `MoveFixCore.cs`; `marrymovehomevalue` sits in FamilyFix's
`GetHouseholdFunds` hook (`FamilyFix.cs`, docs/2030), which is not swapped a second time. Self-check
`tools/selftest/movefix` (43 rows), repro `movefix-check`, status op `MoveFixCheck` (`status`, `result`). Counters 23080-23097
(would / fixed per fix, errors, section 10), nothing saved, no save format change.

Hooks (7 new swaps, none of them hooked before in ts3fixes): `GameplayMovingModel.Apply` (a context for one move:
households, lists, auto-move flag; also `movebiokeep` before EA's body and `kickoutofflot` after it),
`GameplayMovingModel.TryInstantiateSim`, `Household.HandleLastSimsDeath`, `Sim.MoveInventoryItemsToSim`,
`BoardingSchool.Remove`, `MovingSituation.MoveActiveSimsToNPCLot`, `RealEstateManager.MoveHomeLot`. Each one calls EA's
method; the hooks of Apply's callees act only while an Apply runs and only on that move's households and Sims.

## 1. `marrymovehomevalue`: moving into the spouse's home loses the player's home [verified]

- `SocialCallback.OnMoveInWith` (:1728) builds `new GameplayMovingModel(actor, target)` (marriage, :214): the NPC
  spouse's household is the source, the player's household the target, `mTargetLot` = the player's home (:234). The
  dialog has no Cancel (`AllowCancel`, :321-324).
- The player may move every Sim to the source side (`MoveDialogBase` :680-697). `GetHouseholdFunds(true)` (:1372), branch
  `num2 == 0` (:1408-1423): `num5 = mTargetHouseholdFunds`, `+ GetTargetLotCost()` only `if (mTargetLot.IsApartmentLot)`,
  `- mTargetLot.CalculateFurnitureWorth()` when the furniture is packed.
- `DoMarriageMove` (:672-753): the emptied player household gets `HandleLastSimsDeath` (:703-706, `Household.cs`
  :4134-4142: `MoveOut`, `Destroy`), the home is left (`DoMarriageMoveSituation` :797-803 cleans it up for the move).
  Its value is never credited; packing even charges the household the worth of its own furniture (with 23000 in funds
  and 30000 of furniture the dialog then shows a negative balance and refuses the move).
- EA's own rule for a household leaving its home: GEMM :208-217 (`num2 == 0`: `+ GetTargetLotCost()`, packed:
  `+ GetUnfurnishedCost()`), GMM's own target side :1457-1468 (`+ LotHome.Cost`, packed `- CalculateFurnitureWorth`),
  `CalculatePlayerFunds` :1356-1359 (`+ LotHome.Cost` or `GetUnfurnishedCost`).
- Fix: in that branch, for a move `DoMarriageMove` applies (marriage, not a tourist family, not the NPC service
  household, not a travel world) and a target lot that is not an apartment, the hook adds the home lot's `Cost`.
  Not EA's `GetTargetLotCost()`: it returns the price of `mHouseboatSize` when that is not `None`, and only
  `MoveDialog.RunWithPickedLot` sets it; the marriage model's constructors leave it at 0 (`Small`; `None` is -1), so it
  gave the Small houseboat's price (0 without houseboat data; the 12-21b forced repro read "vacated home worth 0").
  EA's own apartment credit in the same branch has the same flaw (lead, not changed here).
  EA's furniture deduction stays, so a packed move gets the home without its furniture.
- No clamp: EA's `MathUtils.Clamp(..., kMinMoneyTransferred, GetMaxMoneyTransferred(...))` (:1468) limits what an NPC
  family hands the player's household in a marriage (the 5000 / 20000 cap of docs/2030). Here the money is the player's
  own: the same branch adds the household's own funds unclamped, and `CalculatePlayerFunds` credits the home unclamped.
- Shown and applied agree: the dialog shows `GetHouseholdFunds(true)` after every change (`MoveDialogBase` :209, :380-384,
  :605, :697) and `DoMarriageMove` applies `mNewSourceFunds` (:717). The hook sets that field to the value it returns.
- Scope: always the player's household: the `hh` switch acts.

## 2. `marrymoveinventory`: an emptied household's inventory is destroyed [verified]

- `DoMarriageMove` moves no shared inventory and calls `HandleLastSimsDeath` on an emptied side (:699-706). The merge of
  Apply (`AddSims(..., bDeleteHouseholdIfEmpty: true)`, :1131) and the sell-home merge (:993) end in the same call
  (`Household.Remove` :3378, empty -> `HandleLastSimsDeath`). `Household.Dispose` (:1474-1501) destroys the fridge and
  family inventory proxies.
- Edit Town moves them first: GEMM :684-691 `BinCommon.MoveInventoryInto(emptied, other)` (`BinCommon` :1257-1261: the
  family inventory, then the fridge).
- Fix: in `HandleLastSimsDeath` of the move's source (to the receiving household) or preselected household (to the
  source), EA's `BinCommon.MoveInventoryInto` runs first. Special households (service NPCs, tourists) and households
  without both inventories are left alone. In the moves the player sees most: moving into the spouse's home keeps the
  household's family inventory (packed furniture included: `PackFurniture` puts it in the other household's inventory
  already), the spouse's family keeps its fridge food when it moves in.
- Real estate: `Dispose` also drops the emptied household's `RealEstateManager` without selling anything
  (`RealEstateManager.cs` :113-118). EA has no helper that moves properties; not built.

## 3. `boardingmovein`: a move pulls the household's own pupils out of boarding school [verified]

- Both move-in constructors put every member of the receiving household in `mTargetSimList` (:203-206, :279-289).
- Apply's loop (:1053-1075) runs the boarding-school removal before `if (!household.Contains(sd))`: a pupil away at
  school (no `CreatedSim`) gets `BoardingSchool.Remove(null, sd, Removed, false)` -> `RemoveCommon` (:899-917): pulled
  out, report card, tuition lost. Ask to Move In does it to the player's pupils whenever someone moves in.
- `DoMarriageMove`'s `BuildSimLists` (:613-621) calls `TryInstantiateSim` for every listed Sim without a `CreatedSim`:
  a pupil away at school is instantiated at home while still enrolled.
- Fix: a pupil listed on a side whose household it already belongs to stays: the hook on `BoardingSchool.Remove`
  returns false for it (only EA's call shape of :1061; Apply ignores the result) and `TryInstantiateSim` is skipped.
  A pupil that changes household keeps EA's path.
- Left: an enrolled pupil that is in the world at that moment (EA's branch :1063-1074, a pickup in progress) is still
  taken out of school; that branch cannot be skipped without a copy of Apply. Edit Town (GEMM :693-699) has the same
  removal; not hooked.

## 4. `automovelotpick`: the automatic move picks lots EA keeps NPCs out of [verified]

- `MovingSituation.MoveActiveSimsToNPCLot` (:389-413), with no lot and not to the bin, takes a random residential lot
  without a household that can hold the Sims. EA's `LotManager.SelectRandomLotForNPCMoveIn` (:2765-2780) also
  excludes `IsReservedForPlayer` (`Lot.cs` :1574-1586: EP10 private lots, EP1 player-ownable lots), `IsApartmentLot` and
  `IsDormitoryLot`. The move code itself sends a household into an apartment with `MoveSelectableIntoRoommateLot`
  (GMM :995-1002), not with the situation's `Lot.MoveIn` (:95).
- Fix: the same loop (EA's `MakeLotMetricsDirty` and test) with the three exclusions; with no lot left the hook passes
  `bToBin`, EA's own outcome when its list is empty (the Sims leave off-screen). Callers: Apply's Move Out (:1252) and
  `DoMarriageMoveSituation` (:781).
- Scope: the movers have left the active household by then; a player Sim in the list needs `automovelotpickhh` (docs/2048, on).

## 5. `privatelotcarpool`: Move To This Lot keeps the carpools at the old house [verified code; the car at the old house inferred]

- `MoveToThisLot.Run` (:66) -> `PropertyData.PrivateLot.MoveHomeLot` (:597-631) -> `RealEstateManager.MoveHomeLot`
  (:434-524); vacation homes and base camps use the same method (:363, `PropertyData` :226, :266).
- A carpool stores its pick-up and drop-off lots when scheduled (`Occupation.ScheduleCarpool` :2749-2775,
  `createdSim.LotHome`). Only `AllActiveSimsMovingToActiveLot.ReachedLot` reschedules, for the situation's leader
  (`MovingSituation` :224-231); nobody else, and nobody at all when no Sim is on the old lot (no situation, :521).
- Fix: after EA's method every Sim of the household gets EA's per-Sim reschedule of GMM's `UpdateAttributesForNewSims`
  (:505-509): `School.RescheduleCarpool`, `Occupation.RescheduleCarpool`. EA calls it the same way for every Sim of an
  in-game move, wherever the Sim is.
- Design call, not built: `ReachedLot` and its `CleanUp` (:195-204, :219-222) destroy every bill of the household and
  clean the old lot (`CleanUpLotForMoveOut` :334-339: services, bills, `CleanUpForMoving`) although the household still
  owns it as a private lot.
- Scope: always the player's household: the `hh` switch acts.

## 6. `automoveinventory`: moving out automatically strips the movers' inventory [verified]

- Apply (:1107): `if (mTargetLot != null || CreatedSim == null || no items) continue;`, else the inventory goes to the
  oldest staying Sim (`MoveInventoryItemsToSim`, `Sim.cs` :58877-58887), which first destroys every
  `INotTransferableOnDeath` item (phone, beepers, broom, MagicHands, PrivateEyeObject).
- Move Out without a lot sets `SetTargetLot(ulong.MaxValue)` (`MoveDialogBase` :775; GMM :1329 `mTargetLot = null`), for
  the bin and for the automatic move alike; only `mAutoMove` tells them apart (:771-813, GEMM :538-541). The bin move
  fades the Sims out (`ReachedOffscreen` :101-109), so EA's hand-over keeps the items; the automatic move keeps them in
  the world.
- Fix: with `mAutoMove` the hand-over is skipped (only the call of that loop: the mover in the target list, the receiver
  in the source list).
- Left **[inferred]**: if the automatic move finds no lot, EA sends the Sims off-screen as for the bin and their
  inventory goes with them.
- Scope: the movers are still the player's Sims at that point: the `hh` switch acts.

- No lot found (EA's own pick finds none, or `automovelotpick` excludes every candidate): EA leaves the movers off-screen and fades them out, so the skipped hand-overs are run with EA's `MoveInventoryItemsToSim` before the situation starts (status `keepinv-givenback`). Found in review.

## 7. `kickoutofflot`: a move out with nobody on the home lot does nothing (default OFF) [verified code; behaviour off the lot inferred]

- Apply (:1172-1258): the movers of the split branch (`list4`) are the Sims that pass `ShouldMove` (on the home lot, or
  the moving / marrying Sims, :882-889); the situation starts only when `list4.Count > 0` (:1250). Kick out a household
  member who is at work or school: they have left the family (`AddSims` :1131) into a new household without a lot
  (:1030), and no situation moves them in (`ReachedLot` :91-99) or fades them out (`ReachedOffscreen` :101-109).
- Fix (built, off): after Apply, when that branch ran with no lot and no situation started, EA's
  `MoveActiveSimsToNPCLot(null, all Sims of the new household, ..., !mAutoMove)`.
- Why off: the situation forces a wave on every mover with `InteractionQueue.AddNext` (`Situation.cs` :436-441, no
  cancel of the current interaction), routes only when every wave has finished (:74-89) and disables autonomy until it
  ends (:354). Whether a Sim inside a rabbit hole (work, school) or a carpool reaches the wave, and how its ride home to
  no lot ends, is not in the code I can read; a stuck wave would leave the Sims without autonomy. It needs a game test
  with a Sim at work and one at school before it goes on.

## 8. `movebiokeep`: a whole-household move erases the household description [verified]

- `GameplayMovingModel(Sim)` (Move Out, :104) sets `mTargetHouseholdDescription = null` (:118). The dialog fills only the
  name when Sims move across (`MoveDialogBase` :688-693); the description box starts empty (:231-236).
- Sell-home branch (the whole active household moves, :968-1005): `mSourceHousehold.BioText = mTargetHouseholdDescription`
  (:978): the description is gone unless the player typed one.
- Fix: before Apply, in that branch, an empty target description is replaced with the household's own
  (`mSourceHouseholdDescription`, what the dialog holds). A typed one wins. The name stays as EA sets it: the player sees
  and edits it in the dialog.
- Scope: always the active household: the `hh` switch acts.

## 9. Edit Town's share (`movesharegiver`): not built

- GEMM `GetHouseholdFunds` has the receiving-household share that `movesharegiver` (docs/2030) fixes in GMM (:206 vs
  :249). GMM overrides the method, so Edit Town needs a new swap on GEMM's own body and EA's Edit Town counts (Sims and
  pets, a private `kMaxMoneyTransferred`). Edit Town is not covered by the harness; left for later.

## 10. Checks

- `node tools/selftest/movefix/run.ts`: 43 rows (household gate, each rule, EA's rules as mutants).
- Repro `movefix-check`: switches off, `MoveFixCheck status`, switches on, `status`. Expected: `hooks=8/8 errors=0
  not-found=none`, `switches=010101001010001` off, `111111111111111` on. The cleanup puts the defaults back
  (`kickoutofflot` off).
- `MoveFixCheck status`: per fix, how often it acted this session (`marrymovehomevalue` counts dialog refreshes, the
  dialog asks the funds more than once per move).
- Not yet seen in game: every section. A marriage into the spouse's home with and without packing, an Ask to Move In
  with a pupil away at school, a Move Out with the automatic move, and Move To This Lot with a Sim at work are the
  in-game checks.
- Counters (block 23080-23119): would / fixed per fix, would counted when the runtime switch is off and EA's code ran:
  23080/23081 `marrymovehomevalue`, 23082/23083 `marrymoveinventory`, 23084/23085 `boardingmovein`, 23086/23087
  `automovelotpick`, 23088/23089 `privatelotcarpool`, 23090/23091 `automoveinventory` (23096 hand-overs given back),
  23092/23093 `kickoutofflot`, 23094/23095 `movebiokeep`; 23097 errors. `MoveFixCheck "result <switch>"` writes one
  line per fix to ts3native.log.
- Forced repro `marrymovehomevalue-force` (queue `tools/harness/queues/force-pr1117-1221.json`): the agent step builds
  EA's marriage model, moves every Sim to the spouse's side and asks `GetHouseholdFunds(true)`. Off: the home's worth is
  missing; on: it is added. The other seven fixes have no forced repro: each needs EA's `Apply`, `MovingSituation` or
  `MoveHomeLot` to really move or dispose a household. Read their `<switch>_would` / `_fixed` counters in normal play.
  Built from code, not yet run in game.
