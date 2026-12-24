# 12283: a bath for a pet away from home, a yes that counted as a no, a leftover coupon, lasers left on

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallLeads.cs`, checks `SmallLeadsChecks.cs`,
repros `ForceSmallLeadsHandlers.cs`. No tuning value changes, no numbers of our own in the fixes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `petbathaway` | on | 116123 / 116124 / 116125 | "Bathe" on a pet is offered when there is a bathtub where the pet is, and the order looks for it there |
| `npcmoveinbusy` | on | 116126 / 116127 / 116128 | a "yes" to "Can I move in?" during another move does not count as a no |
| `couponorphan` | on | 116129 / 116130 / 116131 | the coupon of a clipping that did not start is deleted |
| `harplasers` | on | 116132 / 116133 / 116134 | the laser harp's lasers go off after a serenade that did not come about |

116135-116152 are spare.

## petbathaway

- Cause: both tests of the order ask `PushBathOnSmallPet.HasTubInLot`, which looks on the lot of the Sim's home. The order itself looks on the
  lot of the Sim (`PushBathOnSmallPet.Run`) or of the dog (`SocialCallback.OnBatheLargeAccept`).
- Today: away from home with the bathtub at home, the order is offered and nothing happens; a large dog is asked first and agrees. With
  no tub at home and one at a friend's house, the order is missing there.
- Fix: the tests ask for a tub on the pet's lot, for a small pet also on the Sim's lot: a Sim at home fetches the cat from the street or
  the park and carries it to the tub, as in EA's game (corrected 12-23; before, the order was missing then). For a small pet on another lot than the Sim, the order looks at the pet, as EA does for large
  dogs. So a Sim in the park who is told to bathe the cat at home goes home; with both in the park and no tub there the order is not offered.
  EA offers the order only where the pet's family has been let in, so in the original game the fault shows on a visit to a home without a bathtub, not in the park.
- Why not "go home with the pet" when both are away: EA's order only knows tubs on the lot where one of them is.
- A broken or burnt tub does not count: EA's search skips it, and the order would come to nothing (also at home).
- Left as it is: all tubs in use when the order runs. EA's rule that a large dog has to be welcome at the Sim's home.
- With `petbathhere` (docs/12262, #1952): other methods, any order. That list calls `HasTubInLot` outside the two tests and gets EA's
  answer. A large dog on the tub's lot passes the test here, because the tub is where the dog is.

## npcmoveinbusy

- Cause: after a "yes", `NPCAskToMoveIn.Run` opens the window only when no move is under way. Then it books a refusal whenever the
  households still differ.
- Correction of the lead: EA's test already refuses while a move is under way (`InWorldSubState.IsEditTownValid`). So the move has to begin
  while the neighbour walks over or while his question is open. That is rare.
- Fix: a "yes" given during a move is remembered, and the refusal that follows for this Sim is not booked. The player gets EA's text
  `Gameplay/Moving:CannotMoveNow`, which phone and computer show for the same reason. No window opens later; the neighbour may ask again.
- A real "no", and "yes" followed by Cancel in the move window, stay EA's.
- With `moveinrejectonce` (docs/2166, #1227): the same method `OnMoveInRequestRejected`, any order. That hook skips the second booking
  after a "no"; this one acts only after a "yes", where EA books once.

## couponorphan

- Cause: `ClipCoupon.Run` makes the coupon first and takes up the newspaper second. If that fails, it returns and the coupon is nowhere.
- What is lost: nothing for the player. The newspaper still has its coupon and can be tried again. The made one stays outside the map, and in
  the save, until its own expiry alarm deletes it (code default 3 days; the shipped value was not looked up).
- Fix: if the newspaper still has its coupon at the end of `Run` and the made one is in no inventory, it is deleted.

## harplasers

- Cause: `LaserHarp.SetupStateMachine` puts the lasers on, only `DonePlaying` puts them out. `BandInstrument.Serenade.Run` has three ends in
  between: the listener does not take the order, the two do not come together, or the listener is not there within 60 minutes.
- Fix: after EA's clean-up of a serenade that had got as far as its place, lasers that are still on are put out with EA's `StopLasers`,
  unless another Sim is at the harp. A serenade that only waited in the queue changes nothing.
- With #1888 (`serenadenoise`): the same `Serenade.Cleanup`, any order. With docs/12281 (`Serenade.Run`): another method.

## Looked at, not built

- **Pool table.** `PlayPool.Cleanup` of an order that never ran calls `UnregisterSim(actor, userExited: true)`. In a running game that sets
  `UserExited`, so a Sim whose waiting order is cancelled can end the game of the others. Certain in code; needs its own rule.
- **Store violin.** `Play.Cleanup` clears `mPlayingSim` and destroys the tips case of the violin, also for an order that only waited while
  another Sim plays. Certain in code; needs its own rule. #1719 hooks the same method.
- **The harp's colour alarm.** `StopLasers` tests `==` instead of `!=`, so the alarm for random colours is never removed. It does nothing
  while nobody is at the harp.
- **`teenbffpet`.** A teen keeps a neighbour as best friend after the neighbour has grown up, because `AgingState.PreInstantiateSim` lacks
  the step that `AgeUp` has. EA's intent is open; not built.
- `SocialCallback.OnAskToMoveInAccepted` also ends without a word during a move.

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `petbathaway-force` (SIMULATED, all in one command) asks EA's test for the active Sim and a cat made for the test. For that one call both count as on a
  visit to a home without a bathtub; if the active home has no bathtub, the Sim also counts as living in one that has. EA's general conditions before
  the test (tuning, mood) are left out. Nothing is placed, nobody walks and nobody is bathed.
- `npcmoveinbusy-force` lets an NPC ask the active Sim. While the question is open, EA's flag "a move is under way" is set, then yes is clicked.
  There is no real move. The agent's autopilot, which answers questions by itself, leaves this one alone for 90 s at most; undo closes it.
- `couponorphan-force` runs the order for a newspaper that is not in the inventory. A step later the repro looks for the coupon itself: the game takes deleted objects away only at the end of the tick.
- `harplasers-force` cleans up a serenade made for the test. Control: one that never started leaves the lasers on. Nobody plays.
- Room for big objects and test Sims: agent file `FreeSpot.cs` (up to 40 places per lot, our number); moved Sims go back with op undo.
