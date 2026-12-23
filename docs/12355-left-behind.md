# 12355: what a short job leaves behind

Status: 2026-12-23, built, NOT PROVEN in game (one run of the save test stopped in its own setup, see singagramleft). Everything below is read from EA's code (decompiled and IL). simler90's core changes none of
the hooked methods (docs/data/mod-method-diff.csv).

Code: `mods/ts3fixes/src/LeftBehind.cs`, `LeftBehindChecks.cs`. Repros: `<switch>-force`, `singagramleft-saveload`; queue
`leftbehind-1223`. All four switches are ON by default and read per call; the hooks always go in. Counters: would (switch off) / fixed
(switch on) / errors.

| Switch | Counters | What EA does | What the fix does |
|---|---|---|---|
| `duelcar` | 118141-118143 | A phone challenge to a performance duel makes a service car for the rival. EA's sign-up order (`SignUpForSimFest`) takes the car away, but only when its field `mServiceCar` is filled, and nothing fills it. The car stays. | When the drive ends, the waiting sign-up order gets the car. |
| `boatfishcount` | 118144-118146, 118147 set right | `FishHere` notes the seat first and counts the angler later, but its clean-up always counts down. An order that gives up in between leaves the boat one too low, so with one angler it says "nobody fishes" and sails off. | Whoever was not counted up is not counted down. |
| `daycarechildreset` | 118148-118150 | A reset empties the child's queue, EA's failure callback sets the alarm for the next try, and then `OnReset` removes that alarm. The child stands there: until the end of this workday on the way in, until the end of the next one on the way home. | After the reset EA's own `OnAttemptFailed` runs again. |
| `singagramleft` | 118151-118153, 118154 kept, 118155 older ones seen | Each sing-a-gram ordered by phone makes a new Sim in the service household. After the song he is hidden, never removed. | After the job he is removed, when he is nothing more than that singer. |

## duelcar

- The car is always one EA made for this call (`CarService`), never a household's own car.
- Only the drive of the phone call is taken: not to the front door, no callback. A drive for a service (police, pizza) always has a
  callback. When another drive waits before the sign-up order, nothing is handed over.
- Nobody loses the car under him: when somebody still sits in it, the field stays empty and a task waits until it is empty, at most
  **60 Sim minutes (our number)**. After that the car stays, as without the fix.
- A sign-up order that is thrown away before it ran leaves its car to the same task.

## boatfishcount

- "Counted" means: the fishing line exists or the order has begun. EA counts up directly before it makes the line; nothing waits between.
- `Boat.SimStartedFishing` is hookable: `FishHere` calls it as a virtual method, and its body (load, add, store) is none of the six forms
  that the game inlines (docs/293). The sailing boat's base call is not inlined for the same reason.
- Old saves: a count below zero is always wrong. It is set to zero only when no occupant of the boat has a counted fishing order at that
  moment. A count that is too high is not touched.

## daycarechildreset

- Only the two situations of a school child, not those of toddlers (EA restarts them itself).
- No endless loop: the reset has used up one of EA's three tries without a try being made, so it is given back, but never the last one.
  When every try ends in a reset there are **two new tries instead of three (follows from our rule)**; then EA's own end comes: on the way
  in the message, the missed appointment and the trip home, on the way home the end of the trip.
- The child, bus or car and the parent's job stay EA's: each new try starts EA's own state from the beginning.
- A missed appointment can now count against the daycare where the child used to stand unseen until the evening. That is EA's rule for a
  child that cannot get there.

## singagramleft

This one takes a Sim out of the save. So he goes only when all of this is true, tested one tick after his drive-away order has ended:

- EA's own mark for a phone singer (`Sim.mSingAGramSim`; only the phone call sets it), and he is still in EA's service household;
- no home, not played or selected, no work, role, service or celebrity level, not pregnant, not dead, no partner and no relatives;
- no relationship beyond "stranger" with anybody. EA's order switches his socials off and the song makes no relationship, so already an
  acquaintance means that something else happened;
- in no situation (visit, date, group, party), on no guest list, not in a conversation, no order left in his own queue;
- no other Sim has an order with him, no running opportunity and no wish names him.

Otherwise he stays, counted in 118154 with the reason in the log, and nobody asks again later.

Removal is what EA does with the babysitter it makes for one daycare trip (`DaycareToddlerTransportSituation.DisposeBabysitterPermanently`):
`Sim.Destroy`, then `SimDescription.Dispose` with the same arguments. That takes him out of household, relationships, services, situations,
alarms, wishes and lots and leaves no travel record. There is no urn, because a dead singer is never removed. EA's drive-away order has
destroyed his car already.

- Save and load between the end of the job and the removal: the tick is lost, he stays hidden as without the fix. Nothing half done is
  saved, because nothing waits between the first and the last step of the removal.
- When one step fails, the next ones still run and the error is counted.
- Singers of earlier orders are only counted (118155), never removed.
- A singer whose order was thrown away (a reset) stands on the lot for good in EA's game; he fades out and goes too.

The first run of the save test (2026-12-23, switch off) stopped at its control "a singer who is a friend stays". That was the test, not
EA and not this fix: it ordered the song for the caller himself, which EA's picker never offers. After the song `SingAGram.Run` reads the
relationship between caller and listener, null for one and the same Sim. The error ended his order, and NRaas ErrorTrap (part of the test
setup) deletes a Sim without a home after an error. The drive away itself deletes nobody: `Car.OnRemoveSimFromVehicle` destroys only the
drivers of taxi, limousine, bus and fire engine. So "every order leaves a hidden Sim" stands. The test now sends the song to another Sim, stops with
"setup:" when the singer never drives away, and wants the friend's record, Sim and relationship before the save and after the load.
A singer whose Sim was deleted by such an error keeps his record; this fix leaves that record alone.

## Together with other branches

#1759, #1860 and #1975 also hook `InteractionQueue.CleanupInteraction`. Every hook calls the one before it with the same arguments and none
skips it. This one acts after EA's code and only on three order types. Read, not run
together.

## Not covered

- The repros put the boat together by hand; nobody sails.
- Photos and memories of a singer: EA asks for them at no removal of this kind, so neither do we.
