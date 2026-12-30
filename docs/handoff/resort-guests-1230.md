# Resort guests over cloud-out and page-in (2026-12-30)

Status: A, B, C, D and F built and selftested, NOT RUN in game (section 7). E (load path) is not built.

S: / O: = line in game-copy/il-ea169 Sims3GameplaySystems.il / Sims3GameplayObjects.il (EA 1.69). Ours = clouding-final-1231 @0252ff0f2e.
1.67 Steam: ResortManager has the same list of methods; bodies were compared by a script whose result was not read.
Work stopped at the context cap. "Not read" means not read, not "harmless".

## 1. Storage
- [verified] ResortManager.mCheckedInSims (S:2487036): dictionary, SimDescription id -> CheckinInformation.
- [verified] CheckinInformation (S:2484044-2484049): days, check-in date, assigned tower (ObjectGuid), group (SimDescription ids), VIP group id, one-day-warning flag. No managed object reference.
- [verified] ResortManager.VIPRooms (S:2487024) -> VIPRoomData (from S:2485614): group id, holder Sim id, door ObjectGuids, guest Sim ids. No managed object reference. Neither type stores a bed or front desk.
- [verified] The manager is reached through the lot (Lot.get_ResortManager S:1695984) and refers to the Lot (mOwnerLot).
- [verified] Both record types are marked persistable. [inferred] So both containers are in the save; the manager's own persist attribute was not read.
- [verified, call scan of both DLLs] CheckInSim callers: AskToCheckIn.Run (O:1718966, 1719010, 1719124) and SocialCallback.InviteToVIP (S:1893744). Not read: whether NPCs start AskToCheckIn on their own.

## 2. Objects removed or added
- [verified] CommonDoor.Dispose calls RemoveDoorFromVIPRoom (S:1592223). Condition around the call: not read. OnHandToolDeleted calls it too (S:1592197).
- [verified] RemoveDoorFromVIPRoom (S:2488085-2488167) removes the door id and, with the last door, the whole room record. No check-out, refund or review there.
- [inferred] So our drop loses VIP rooms; the guest stays checked in with a VIP group id that no longer exists.
- [verified] RefreshVIPRooms (S:2488406) drops door ids that do not resolve and rooms without doors. Callers: CheckOutSim, set_Closed, front desk ImportContent (O:1727155). Sim.Kill calls CheckOutSim (S:302710), so a guest's death while the lot is out prunes the VIP rooms of that resort.
- [verified] RefreshVIPRooms also clears the guest list and door owner when the holder has no created Sim. Do not use it as the page-in repair.
- [verified, call scan] No tower or front desk Dispose calls a check-in or VIP method. Not read: what else those Dispose methods do.
- [verified] Door ids are added only by CommonDoor.LoadWorldBuilderData (S:1593504), SwitchVIPDoor (S:1589218) and new-group creation there. Not read: whether our page-in runs LoadWorldBuilderData.
- OPEN, settle first: ResortFrontDesk.LoadWorldBuilderData (O:1727385) and ImportContent (O:1727038) can set a new ResortManager on the lot, which would lose all guests. Condition, and whether page-in reaches them: not read.

## 3. Guest side
- [verified] CheckInSim (S:2488532, 2488657) writes the record and sends an event; the VIP form adds the "VIP Topic" active topic. It adds no situation, role, motive or alarm. The record's constructor gives the group vacation days at work and school (S:2484201).
- [verified] Expiry: one global hourly alarm (S:2487435) -> UpdateCheckins (S:2490038), for every resort, before any object read. Expired: record removed, EvictVIP, message if selectable, else sent home only if on that lot, topic removed. No refund or review in that method.
- [verified] EvictVIP (S:2488885) skips doors that do not resolve. [inferred] A door paged out with a guest's lock comes back with that lock.
- [verified] TurnInForTheNight sets the assigned tower (O:1634116); lot scoring reads IsCheckedInResort (S:1692438, 1726149).
- Not read: what CanAutonomouslyUseTower (O:1637015) does with a missing tower; which of our hooks pages the lot in for a returning guest.

## 4. Daily update
- [verified] DailyUpdate (S:2490969): UpdateReviews (ages and removes reviews, S:2485516) for every resort, then DoUpdate if not closed. We hook DoUpdate only, so ageing goes on while out.
- [verified] DoUpdate (S:2491053), per owning household: day counter +1; maximum occupancy 0 closes the resort; at kDaysBetweenUpkeep an ACTIVE owner gets profit in collectible funds, or bankruptcy, then closure; an inactive owner's counter is held at the limit. Then rating, boast count reset, moonlighting reset, NPC wedding roll.
- [verified] The call scan shows no read of the check-in container in GetCurrentOccupancy or GetProfit. [inferred] So guests do not drive income.
- [verified] N missed days with one catch-up: N-1 counter steps lost for an inactive owner; N-1 rating updates and wedding rolls lost for all.
- [inferred, from tunable names] The rating moves by a limited step per run. Not read: UpdateRating and MakeReviews bodies and callers.
- [verified] The missed-day count is in memory only (CloudedResort.cs sRzMissed).

## 5. Other references
- [verified] Staff records by object id (already handled).
- Seen, not read: the wedding helper class holds an arch reference (S:2485922). RabbitHole's own Sim lists on the tower: not read.

## Design (not built)
1. Hook RemoveDoorFromVIPRoom: return when sRsf.KeepOnDispose(door id). CloudedRecloud.cs:2061 already records all dropped ids.
2. RefreshVIPRooms: skip while the resort's lot is out. docs/index.md lists viproomrefresh for this method: check for that hook and put the guard there.
3. CloudedIdentity.cs:258, beside RsfMove: replace the old id in VIP door lists and assigned towers.
4. Beside RsfPageIn (CloudedIdentity.cs:148-159), whole page-in only: remove door ids that did not come back; set each VIP door's lock from the current holder (none = no owner). Not RefreshVIPRooms.
5. Then remove the check-in test at CloudedResort.cs:40-60. The ownership test stays.
- Expiry stays EA's. Steps 1-4 keep EA data, so no household exemption [inferred].
- Missed days: do not replay DoUpdate N times (it repeats wedding rolls and, for an active owner, payment and notifications). Run it once; before it add missed-1 to an inactive owner's counter, since EA limits it itself. Extra rating steps only after reading UpdateRating and MakeReviews.
- Live job: VIP and tower guest; control without the hooks must lose the VIP room; expiry while out; guest death while out; id collision; save and load while out.

docs/51 not updated. No runs alive.

## 6. Follow-up answers (static, 2026-12-30, second pass; replaces the OPEN item in section 2 and the design above)
1. Manager replacement: NOT a loss today.
   - [verified] LoadWorldBuilderData (O:1727365-1727385) and ImportContent (O:1727018-1727038) create a manager only for a main desk whose lot has none. An existing manager stays.
   - [verified] LoadWorldBuilderData then overwrites rating, maintenance, uniform, closed, bankrupt and price on it (O:1727386-1727522). Setting closed to true clears all check-ins and evicts VIPs (S:2487133-2487153).
   - [verified, our code] A re-clouded lot never runs it: CloudedReplay.cs:213, CloudedCore.cs:267 (paged rows are not due). A first page-in runs it only with row flag 8 (CloudedReplay.cs:628-662).
   - [verified, grep] No Clouded*.cs file nor clouded.cpp names ImportContent.
   - [verified] The other creators seen also test for null first. DailyUpdate sets the manager to null on a community lot that is not of resort type (S:2491029).
2. Door Dispose: condition = lock type is VIP room, plus one more test whose operand was not in the excerpt ([inferred] a null test). [inferred] It holds in our drop, which uses EA's Destroy per object (CloudedRecloud.cs:2061 ff.), so VIP rooms are lost.
3. Returning guest: [verified] CanAutonomouslyUseTower (O:1637033-1637160) accepts the assigned tower, refuses the others while the assigned id resolves, and otherwise (non-special household) can assign the asked tower to the Sim and the family. A lost tower id heals itself. [inferred] With the tower out there is no object to offer the interaction, so nothing happens until the lot pages in. NOT READ: which hook of ours pages it in.
4. NPC check-in: [verified, reference scan of both DLLs] AskToCheckIn is only added to the attendant's posture (O:1725290-1725296); no code outside its own class references its singletons to push it. The other caller is the InviteToVIP social. [inferred] So no new check-in while the lot is out. NOT READ: AskToCheckIn's Test (O:1717747) and its tuning, so whether NPC autonomy picks it is OPEN, and so is how common the gap is.
5. Rating:
   - [verified] UpdateRating reads all lot objects (S:2489979), roaches, trash and buffets (S:2494037, 2494045, 2494231). The step is limited by per-star up and down speeds (S:2494195-2494215), or skipped by a "no limit" argument.
   - [verified] The form without arguments passes "no limit" (S:2493278). Callers: MakeReviews (S:2490031), and buying a venue in RealEstateManager (S:1472742).
   - [verified] MakeReviews also clears the reviews; its one caller found works on the active lot (S:2487881).
   - [inferred] Buying a resort while it is out sets its rating from zero objects at once. NOT READ: whether our purchase path pages the lot in first.
   - [inferred] GetRatingInfo (S:2485464) passes output lists and appears to skip the store (branch S:2494177).
6. Tower lists: [verified] the tower reads its GameObject reference list (O:1637097), an instance member. NOT READ: whether it or the wedding arch reference (S:2485922) survives; [inferred] the arch goes through our general released-reference reattach (CiReattach).
7. 1.67 vs 1.69: [verified from the script output] 184 of 184 Systems and 81 of 81 Objects methods compared are present; only the static constructors of ResortManager and ResortFrontDesk differ (what differs was not shown).

## Design, corrected (not built)
A. CloudedResort.cs ApplyCloudedResort: patch RemoveDoorFromVIPRoom(ObjectGuid); return without the original when sRsf.KeepOnDispose(id). DoorGen.cs:92 patches it too, keep both.
B. Same place: patch RefreshVIPRooms; return when CbOut(mOwnerLot). Own patch, not VipRoomRefresh.cs, whose switch is off by default. DoorGen.cs:94 and VipRoomRefresh.cs:28 patch it too.
C. CloudedIdentity.cs:258 beside RsfMove(o, nu): replace the id in every VIPRooms[].DoorIds and assigned tower. The tower field's name is still to be looked up (S:2484044-2484049).
D. CloudedIdentity.cs:148 and 152 beside RsfPageIn(id, true), whole page-in only: per room, holder checked in (key in mCheckedInSims, not CreatedSim) = SetLockTypeAndOwner(VIPRoom, holder); not checked in = clear guests, owner null. Drop door ids that did not return, then empty rooms, over a copy of the list.
   Exemption: if holder or any guest is household, selected or unknown, do not drop ids or rooms; log it. EA's next refresh prunes them.
E. CloudedResort.cs RzResortFact: born = checkins == 0 || sCbWbData == 0. With world-builder data present or unknown, guests keep the lot (answer 1). Ownership and unknown-household tests stay.
F. Before E ships: check that buying a resort pages it in before S:1472742 runs. Catch-up stays one DoUpdate; no extra rating steps.
Selftests: A keeps an out id and removes a live one; B skips out and runs in; C moves door and tower ids; D holder without a body keeps guests, expired holder clears, missing door, household room untouched; E truth table with sCbWbData -1/0/1.
Limits: this pass ran past its token cap; the NOT READ items are open. docs/51 not updated.

## 7. Build (branch bugfix/resort-guests-1230, from 0252ff0f2e)
Switch `cloudedresortguests` (`kCloudedResortGuests`), default on. Off = EA's behaviour, the control arm.

Built:
- A. `CloudedResortGuests.cs` `RgDoorHook`: RemoveDoorFromVIPRoom does nothing for an id in `sRsf` (our drop). `sRsf` is filled whatever the staff switch says. DoorGen's hook on the same method stays.
- B. `RgSkipRefresh`, asked first in the existing `VipRefreshHook` (`VipRoomRefresh.cs`). That hook is always installed; only its own fix is behind `viproomrefresh`, so this is an extension and not a second patch (corrects design B in section 6).
- C. `RgMove` / `RgMoveTowers` (`CloudedResortGuests.cs`), called first in `RsfMove`, before the staff switch: on every lot with a manager, VIP door ids and `mAssignedTower` follow an object that came back under a new id. New id already listed: the old one only goes. Not on a resort where the old id is now a live door or rabbit hole.
- D. `RgPageIn`, called first in `RsfPageIn`, whole page-in only. A re-clouded lot returns before `CiPageIn`, so `RcFinish` calls it itself after `CiLotIn` (page-in rc 0, reattach clean). Per VIP room: the lock gets the holder when the check-in record has him (body or not), nobody when he left, and stays when he has no description. A holder who left: guest list cleared. Doors that did not come back leave the room, then an empty room goes. A room whose holder or a guest is household, selected or of unknown scope keeps door ids, guest list and room; its lock is still set. Check-ins not readable: nothing changes.
- F. `RgMissedDays`, called in `RzCatchUp` before its one DoUpdate: missed days minus one go onto the counter of each owner that is neither the active household nor destroyed; nothing with no active household. No replay per day.
- Rules in `ResortGuestCore.cs`; selftest `tools/selftest/resortguests/run.ts [--mutate]`, 52 of 52 mutants killed.
- Log: `resortguests: kept door=0x..`, `resortguests: refresh skipped lot=0x.. rooms=N` (first 20 of each per session), `resortguests: moved ..`, `resortguests: page-in lot=..`. Harness op `resort` also prints `resortguests: on=.. doors-kept N refresh-skipped N moved N locks N pruned N days N`. Session counts, so no registry slot.

Facts looked up for the test op (built afterwards, section 7a) [verified, IL 1.69]:
- Test op for a VIP room (test-only, agent op `resort_guest`): `CreateNewVIPDoorGroup(ulong simDescriptionId, ObjectGuid door)` returns the group id; then `SetLockTypeAndOwner(VIPRoom, null)` on the door (Dispose asks only for that lock type). A guest: `CheckInSim(Sim, int days, ulong vipGroupId, List<Sim> group)`, with a non-household Sim.

In-play path [verified, our code]: `RecloudDecide` (CloudedCore.cs:610-634) has no Resort rule, so a checked-in guest does not keep a loaded resort in. `f.Resort` is set at CloudedCensus.cs:414 and read only at CloudedCore.cs:516 (load) and :647 (its list of reasons). A guest counts in play only as a Sim: on the lot, near it (household or selected), or with an interaction, posture or route there. So C, D and F matter today for resorts that leave during play; `RzResortFact` holds only the load path.

Follow-up, not this lane: E, `RzResortFact` still keeps any resort with a check-in loaded. E needs C and D, the world-builder data test (section 6, answer 1) and the purchase check (section 6, F). Until E, the load path can only show a VIP room without a checked-in holder; the in-play path can show one with a holder.

## Static review (A and B)
- Door Dispose reaches the hook only for a VIP-locked door on a lot with a manager; the id test is the one the staff records use, so a late Dispose is covered as well.
- A sale after the page-in deletes as in EA: the id has left `sRsf` (selftest).
- An exception in the refresh check falls through to EA's body and is logged.
- No household exemption: both hooks only hold back a deletion.

## Static review (C and D)
- C runs before D and before the staff records: `CiResPageIn` comes before `RsfPageIn` on every path.
- C needs no exemption: the reference follows the same object, nothing is dropped.
- D runs while the ids are still in `sRsf`, so a lock change cannot remove a door from its room.
- C and D catch and log their own exceptions; the staff step after them still runs.

## Pre-mortem
- EA's next refresh prunes an exempt room as well; D only does not do it itself. [verified, EA body in VipRoomRefresh.cs]
- A door whose SetLockTypeAndOwner throws keeps its old lock; the other doors, rooms and the pruning go on. The log names door and lot.
- Missed days are counted per session (`sRzMissed`): a quit while the lot is out loses them, as before.
- After a short page-in EA's refresh stays skipped while a door of the resort is noted as our drop and not there. D repairs at the next whole page-in; EA's refresh runs again once the doors are there. A door that never returns holds that resort's refresh until a whole page-in or world quit.
- A world saved while the lot is out keeps the door ids [inferred]; not tested in game.

## 7a. Game test (WIP, not run)
Done: agent op `resort_guest` op=setup|read|snap|same (ResortGuestHandlers.cs; first resort lot; result `checkedin=yes days= vip= room= holder= doors=id:lock:owner`), registered, csv row. Compile: OK (build-agent.ts, TS3_REF_DIR=game-copy/assemblies-ea169, 2026-12-31). Audit fixes: `lot=` arg (Hobart 0x08F30054A57E8950), rabbit holes destroyed in both arms, set resort-guests-1230-ea169 (lineage resort-guests), queue pinned. Still not run in game; no gate.
TODO, repros `resortguest-ip` and `resortguest-ctl-ip` (above `sweep-*` in repros.json), after template `resortstaff-keep-ip` (same IP load steps, without resort-own):
1. reflect_call CloudedBornCheck resort-in; resort_guest setup; snap; same (`^same=yes checkedin`/room + `:VIPRoom:`).
2. resort-out, until recloud-poll `^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9]`, hollow "the resort did not cloud"; then resort_guest read must show `:gone,`.
3. clock_hour {hour:0},{hour:10} twice; resort-daily twice.
4. resort-in; wait; resort_guest same (mustMatch `^same=yes `); CloudedBornCheck resort: catch-up line `missed=[1-9]`, `caught-up 1`-style count unchanged by a second resort-in.
5. save_game ResortGuest-1230 / load_save reload; resort_guest same. Control: same steps without resort-out/in, own save name ResortGuestCtl-1230.
Queue `resort-guests-1230-ea.json`: copy resort-staff-1228-ea.json; gateBranch feature branch; asi/fixesPackage/agentPackage = `game-copy/...SET-PLACEHOLDER-resort-guests`.
Watch: expected diff at step 4 is door owner (part D sets owner = holder; EA's UpdateVIPCheckIn already does so for the first door, [inferred] so no diff). Days/holder compare is exact.
Not testable with an unowned resort: double payment (no owner, no payment).
