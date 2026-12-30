# Review: belongings of Sims that go away (2026-12-13, static read of 2807baf09 and the EA 1.69 assemblies, no game run)

Paths are under mods/ts3fixes/src, line numbers at 2807baf09.

- F1 BLOCKER, verified, only with `farfirst` on (off today, planned on for 2026-12-19). FarSimT4.cs:328: `Ft4Demote` calls `s.Destroy()` without `UdKeepState`; the whole inventory is destroyed (InventoryComponent.Dispose, Inventory.DestroyItems) and the bed keeps the dead Sim as owner. Fix: `UdKeepState(s)` before line 328; the return already works (Rematerialize, Instantiate(Vector3), PosHook, UdRestore at UnloadDesim.cs:598). Selftest pin.
- F2 MAJOR, verified, ships on today (`kCloudedDesimStub` True). UnloadDesim.cs:291: `UdRestore` drops the stash entry first, then at 298 skips every item EA would purge from an NPC; those items stay in the family inventory for good. Every save rebuilds every removed NPC (DesimSave.cs:241) and takes it again (DesimSave.cs:285), so one save is enough. Symptom: after playing household B and going back to A, A's Sims have lost their harvest, fish, gems, potions and opportunity items to A's family inventory. Fix: no `continue` at 298; return such items with `TryToAddTemporary` (already used at 274 and by `directsimitems`).
- F3 MAJOR, code verified, trigger inferred. UnloadDesim.cs:292: the restore looks in the Sim's CURRENT household's family inventory, the items are in the one it had when taken. If the Sim changed household while away, line 297 skips every item; if the old household empties, EA's Household.Dispose destroys them. Fix: store the source `Inventory` with the stash list at 276 and take the items from it.
- F4 MAJOR, inferred. FarSimSearch.cs:323: the opportunity tie counts only with `farsimsearch` on (default off), and the stub's tie rule needs `clouddesimtied` (FarSimRebuild.cs:146, default off). On today's defaults the stub can remove an NPC that an accepted household opportunity names. EA suspends and resumes the opportunity (Opportunity.TrySuspendOpportunity, verified); a timed one can run out. Fix: drop the switch test for the tie and call it from `UdOdd` (UnloadDesim.cs:43); after a suspension TargetObject is null, so compare the suspended description too.
- F5 MINOR, inferred. UnloadDesim.cs:273: an item in use is stashed while its interaction still runs (cancel at FarTake.cs:144 is a request, the reset at 145 lands a tick later). Fix: skip in-use items in the first pass (`FindAll<IGameObject>(true)`), stash the rest one frame after the reset, before the fade destroys the Sim.
- F6 MINOR, inferred. UnloadDesim.cs:269: an imaginary friend doll bound to its owner is treated like any item; EA's Sim.MoveInventoryItemsToSim treats it separately. Check after F2.
- F7 MINOR, verified. UnloadDesim.cs:276: the 512-entry cap counts Sims that never return. Fix: drop entries with an invalid description once per load.
- F8 MINOR, verified. DesimRefs.cs:399: `sDhKeepAt` is keyed by the Sim object and keeps up to 256 destroyed Sims reachable; `sDsEver` (DesimSave.cs:28) is never cleared. Fix: key by description id.

Checked and correct: EA purges what it adds to an NPC unless the type is marked; carried Sims and riders keep the lot loaded; household scope (IsPlayerDesc, roommates, unknown); vehicles on all three paths except through F1; save while away; the season listener; our own tables are bounded.
Not checked: FarCareer, FarBuff, the FarHoldSims hooks, the park path in FarSimPark.cs, native code, objects on a paged-out lot other than the bed, NRaas interplay, exited situations and ownerless timers beyond the DesimRefs.cs header, moodlets and relationship memory in the stub.

## Build status (branch bugfix/far-belongings-1213, NOT RUN in the game)

- F2, F3, F7: real, fixed. `StashBook.cs` notes each item with the inventory it went to and its inventory entry. It goes back out of that inventory past EA's NPC purge. An item somebody took out meanwhile has a new entry and stays with the family (logged `item-stays`). When a household is disposed (hook in Batch588bLogic.cs), the items of a Sim that moved out go to its household of now; with none on the next frame, to the NPC household's inventory, still noted as the Sim's. No more cap: from 512 NPCs on, entries with an invalid description are dropped first. Selftest `tools/selftest/belongings`.
- Every item comes back now, also with `directsimitems` off; EA's fresh same-type copy is dropped one for one, as before.
- F1: real, fixed: `Ft4Demote` (FarSimT4.cs) keeps items and bed with `UdKeepState` before `s.Destroy()`.
- F4: real in the code, fixed: `FqOppTie` no longer asks the `farsimsearch` switch, also names a suspended target (`TargetSimDescription`), and `UdOdd` (the stub) asks it. Such an NPC stays and keeps its lot loaded.
- Compiled for EA 1.69 and Steam 1.67 (`build/belongings-ea169`, `build/belongings-steam167` in the worktree; sha256 a850b728..., c25c1e45...), not registered in builds.json, not run.

## Open, for the next agent

- F8 (DesimRefs.cs `sDhKeepAt`, DesimSave.cs `sDsEver`): not checked, not fixed.
- F5: not fixed. `UdKeepState` still moves an item in use by force. Place: skip `FindAll<IGameObject>(true)` misses in the first pass, stash the rest one frame after the reset. DsBeforeSave and DesimSave.cs:103 destroy a fading Sim early, so they need the second pass before the destroy too.
- F6: not checked (imaginary friend doll).
- Queue draft (two households, save, switch, switch back, item counts per Sim and family inventory, regexCases, dry run): not written.
- Not in the review: if a family inventory is missing or refuses an item, the item goes back into the Sim and is destroyed with it (`UdKeepState`). EA only refuses beds, soil, snow angels and Sims, so no case is known.
- Selftests run: belongings, unloaddesim (shape and cases; `--mutate` not run), directsave, farsimsearch. selftest-all not run.
