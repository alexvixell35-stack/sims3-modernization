# 2131. The roommate service keeps acting for the next household after a household switch (`roommateswitch`)

Built 2026-12-19 from the decompiled game code, default off, **not yet run in game**. Switches `roommateswitch` and
`roommateswitchhh` (both off; the fix acts only with both on), counters 10550-10554 (registry `fixes-10550`), files
`mods/ts3fixes/src/RoommateSwitch.cs` and `RoommateSwitchCore.cs`, offline check `tools/selftest/roommateswitch`.

Claim marks: **[verified]** = read in the decompiled code and confirmed with ilspycmd; **[inferred]** = our reading.

## 1. EA's design

- The roommate service (University Life: phone "Accept Roommates", dorms and rented apartment lots) lives in one object
  per world, `Household.sRoommateManager`: the list of NPC roommate ids `mRoommates`, `mMaxNumRoommates`,
  `mAcceptingRoommates`, and a daily 9:00 alarm that calls `RoommateValidation` [verified].
- `RoommateValidation` always works on `Household.ActiveHousehold`: it adds townies (or new Sims) as roommates until the
  list reaches the cap, and on the rent day pays the active household `GetRentAmount(active) * mRoommates.Count`
  (or, on an apartment lot, mails the rent bill) [verified].
- `StopAcceptingRoommates(kickExistingRoommates: true)` (phone, computer, the University trip home) calls
  `KickExistingRoommates`, which removes every listed Sim from its household and puts it in the townie pool [verified].
- EA ends or hands over the service only when the active household moves (`GameplayMovingModel`), is evicted from an
  apartment (`OnHouseholdEvicted`), or leaves University (`GameStates`); `CanControlRoommateServices` tests the active
  household. No other caller touches the service [verified: every `RoommateManager` call site in the decompile].

## 2. The defect

Switching the active household (Edit Town, "Change Active Household") keeps the world loaded and leaves the service as
it was [verified: no call on the switch path]. With household A's roommates still listed:

1. the next 9:00 validation moves strangers into household B whenever A's list is below A's cap (B never asked);
2. every rent day B is paid A's roommate count times B's own lot rent;
3. B's phone shows A's service ("stop accepting roommates"), and choosing it with the kick throws A's roommates out of A
   into the townie pool.

## 3. The fix

`RswCore.Decide`: when the listed roommates are all Sims of another household (none with the active household, at least
one found in a household), the service is A's, so:

- `RoommateValidation` is skipped: no strangers, no rent, nothing written. When A is played again its service runs as
  before.
- `KickExistingRoommates` keeps A's roommates where they are. EA's `StopAcceptingRoommates` has already ended the
  service by then, so B's choice still stops it.

Everything else is EA's: the active household's own roommates, an empty list (it cannot be told from B's own new
service, see section 4) and a list of ids that resolve to nobody (the core build's `KickExistingRoommates` patch covers
those). Any error falls back to EA. The hooks run once a day or on a phone choice, never per tick.

The hooks are swapped only when `kRoommateSwitch` is True in the package (installed from `ApplyTuned`). With only one
of the two switches on, the cases are counted (10552 / 10553) and EA runs. `roommateswitchhh` is needed because the fix
changes what happens to household data (which Sims join or leave a household, family funds).

## 4. Limits

- A service with no roommates yet when the player switches still acts for B (no owner is stored; adding one would mean
  new save data).
- B's phone still offers A's service options; only the kick is kept from harming A.

## 5. Proof status and repro

Built from code, not yet run in game. Offline: `node tools/selftest/roommateswitch/run.ts` (25 rule rows, wiring by
source text, 6 hand mutants). In game (needs a manual household switch, which the harness does not drive): play
household A, accept roommates by phone and wait until one moves in; save; switch to household B in Edit Town; skip to
9:00 (or use the mailbox's debug "Force Roommate Validation"). Off: a stranger moves into B (when A is below its cap)
and on Friday B gets the rent notice. Both switches on: nothing happens to B, `roommateswitch_paused` counts 1; B's
phone "stop accepting roommates" leaves A's roommates in A (`roommateswitch_kicks_kept` 1).

## 6. Related

No overlap with NRaas or simler90 roommate code (they touch the manager on moves and selections, not on a household
switch).
