# 3608: phonelistfast / partyinviteeset, the phone contact lists without the town-wide walk

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repros written, not yet run in game.

Two switches, both **default ON** (performance; same rows, same order), counters 35280-35293:
- `phonelistfast` (`kPhoneListFast`): the phone callee, textee and random-caller lists.
- `partyinviteeset` (`kPartyInviteeSet`): the "invite more guests" list.

## The cost [verified, decompiled]
- **`Phone.Call.GetAllValidCallees`** (the 8-argument overload all others call), **`GetAllValidTextees`** and **`GetAppropriateCallers`** walk every `SimDescription` of every household in `Household.sHouseholdList`.
  - Per Sim they run `Call.CanCallSim` first: the free-vacation lookup, `CelebrityManager.CanSocialize`, distance and tourist tests. The textee list also runs `SendTextBase.SimCanTextWithActor` first.
  - Only then do they look up `Relationship.Get(other, actor, false)`, a dictionary lookup. Every Sim without a relationship is dropped there.
  - In a town of hundreds of Sims, most have no relationship with the caller.
  - The callee and textee lists also de-duplicate by scanning the result list for each new row (O(K^2)), even though a `SimDescription` belongs to one household only.
- **Callers:** every phone picker (Call, Text, Invite, Ask on date), every autonomous call or text, and `GetAppropriateCallers` on each random-call attempt.
- **`GetAllValidInviteesForPartyAlreadyCreated`** calls `party.InvitedGuests()` once for every candidate row. Each call makes a new copy of the guest list, which is then scanned, followed by a `List.Remove` per match.

## The fix
- **phonelistfast:** the same walk with the same tests in EA's order, except that `Relationship.Get` runs first. A Sim with no relationship is skipped, exactly where EA's later test would skip it. `CanCallSim` and `SimCanTextWithActor` only read state, so skipping them changes no result. De-duplication uses a dictionary. The rows and their order are the same. Any exception falls back to EA's method (errors counter).
- **partyinviteeset:** one copy of the guest list goes into a dictionary. The rows that are not guests are kept in EA's order.

No tuning, no Sim and no player order changes.

## Counters
| Slot | Meaning |
|---|---|
| 35280 | lists built EA's way (runtime switch off) |
| 35281 | lists built relationship first |
| 35282 | CanCallSim / SimCanTextWithActor runs skipped |
| 35283 | errors (EA's list used) |
| 35290 | invitee lists built EA's way (switch off) |
| 35291 | invitee lists built with one guest set |
| 35292 | guest-list copies saved |
| 35293 | errors |

## Proof status
Not run in game yet. Queue `tools/harness/queues/force-phonelistfast-1222.json`.
- **`phonelistfast-force`:** EA's callee list (threshold -101, not autonomous) and `GetAppropriateCallers` run for the active Sim in each arm.
  - Off: EA's walk, would 35280 (BROKEN).
  - On: fixed 35281 and skipped 35282 go up, and the rows equal the off arm's (FIXED).
- **`partyinviteeset-force`:** an unstarted `HouseParty` object (made without its constructor and never registered) has the first party callee as its only guest.
  - Off: would 35290.
  - On: fixed 35291, the same rows, and the guest left out.
- Errors 0. The step also records the ticks of each arm.

## Overlap
- `gradvisitors` (PhoneLogic.cs) hooks the 2-argument `GetAllValidCallees(Sim, float)`. That overload calls the 8-argument one, so the two stack.
- `insulttextfoe` (InsultText.cs, docs/12547) hooks `GetAllValidTextees` after this fix, so it stacks on the hook here: only insult texts change.
- No other hook on these methods. No NRaas, zoezoe or simler90 code read.
