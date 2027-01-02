# 12756. A Loyal dog that gets no rest (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-23a). Source `mods/ts3fixes/src/CalmLoyal.cs`, check `CalmLoyalChecks.cs`. No tuning file changes, nothing new in a save. A fault of our own switch `loyaldoglay` (docs/591 R5), on top of a leak of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `loyaldogcalm` | on | 125080-125084: rings that should not give an order, let through (off) / held back (on) / errors / lie-down orders that found no way / alarms ended at their source |

## What happens

While a dog with the Loyal trait lies somewhere, an alarm rings every 5 game minutes (`PetSurfacePosture.LoyalDogLayDownCallback`). When its favourite Sim is in another room of the lot, the dog is told to lie down near that Sim. In the game alone this order always fails its own test. `loyaldoglay` makes it work, with the priority the game gives it, that of a player's order.

- **The alarm outlives the posture.** A posture that ends removes its alarm. Two postures never end: `PetHousePosture.GetTransition` makes one only to ask it a question, and `JumpOnObject` forgets one when the jump fails. Their alarms ring for ever, also in the saved game. In the game alone nobody sees it. With `loyaldoglay` the dog got the order every 5 minutes wherever it was, which broke off its meals and its play.
- **No way.** The favourite Sim is in a bathroom with the door shut, or there is no free ground beside it. The order failed, and the next one went to the same place.

Seen in a recorded week: 18 orders to the same place in 92 game minutes, all without a way. In the same windows meals of the dog were broken off. Which of the two leaks began it is not known.

## The fix

A second hook sits in front of the one of `loyaldoglay`, whose code stays as it is.

- A ring whose posture is no longer among those the dog is in, nor the one it is just jumping into, gives no order, and the alarm is not set again. An alarm left over in an existing save ends the same way.
- The two sources end their alarm at once.
- After an order found no way, the same Sim in the same room is not tried for one game hour. When the Sim changes room, or the hour is over, it is. The alarm goes on. This is kept in memory only.

A dog that lies down still goes to its favourite Sim. A player's own orders are not touched, no door is opened. With `loyaldoglay` off nothing here acts.

An order that was broken off for another reason is not taken for a missing way.

## Test

`loyaldogcalm-force`: a test dog and its favourite Sim on the home lot. It lies and the alarm rings, it has stood up and the old alarm rings, its walk to her is broken off with the game's own sign for a failed route and the alarm rings again, she goes to another room and it rings once more. Then the alarms are counted before and after the question in the pet house, and after a good and a failed jump, and the alarm rings once in the middle of a jump. The jumps are orders that never ran.

## Result (2027-01-02, run multi-23a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `loyaldogcalm` | A Loyal dog that has got up is still sent to its favourite Sim, and the alarm goes on. A way that has just failed is tried again. A pet house or a failed jump leaves an alarm behind | No order after it has got up, and the alarm ends. The failed way waits until that Sim is in another room. No alarm is left behind. While it lies down it still goes to that Sim |

Forced: the alarm's own call was made by the check, the walk was broken off by it, and the jumps and the question about the pet house were stand-ins. The one-hour limit itself was not tested.
