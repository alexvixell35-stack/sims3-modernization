# 12705. A trip that ends for a stranger, and two more things that are not your family's (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2423a). Source `mods/ts3fixes/src/TripGoesOn.cs` (checks: `TripGoesOnChecks.cs`). No tuning file changes, nothing new in a save.
Three bugs of the game, all of one kind: nobody asks whether the Sim is one of the player's. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `tripgoeson` | on | 123150-123152: trips ended by a stranger's death (off) / that go on (on) / errors |
| `djnotice` | on | 123160-123162: notices shown between townspeople (off) / left out (on) / errors |
| `alienbabyquiet` | on | 123170-123172: questions asked for a father who is not played (off) / births without a window (on) / errors |

## What happens

- **The trip.** When the reaper has taken a Sim, `GrimReaperSituation.DeathCheckForAbandonedChildren` looks whether children are left without a grown Sim. On a trip it then says that the adult has died and sends the family home. It asks this for every household, also for a local family. The same test in `Urnstone.CheckForAbandonedChildren` asks `IsActive`. Needs a local single parent who dies by fire or accident on the lot where your Sim is, so it is very rare.
- **The DJ booth** (Late Night). A Sim at the booth gets a request for another song every 30 to 60 minutes. `RequestMusic.AnimateSimsForRequest` shows "Hey DJ, ..." and `WaitForRequest.WaitForLoop` shows the thanks, whoever asks whom.
- **The alien birth** (Seasons). `MaleHaveBabyHome.GetNewBorns` asks whether the father keeps the baby, and after a yes for its name. Only a man who lives with the played family can get this pregnancy (`AlienAbductionSituation` takes one of them, an NPC roommate too), but it lasts two days: when you switch to another family or he moves out before the birth, the game stops and asks for a man you no longer play. The same step for women asks `IsSelectable`.

## The fix

- `tripgoeson`: on a trip the step is left out when the dead Sim is not of the family that travels. Local children still get the social worker. `Urnstone.CheckForAbandonedChildren` orders him, except while a pet tries to save the dead Sim; when the pet fails, this method has to order him, and on a trip the game's own does not. So with the step left out the hook calls `GrimReaperSituation.CheckForAbandonedChildren`, which is what the method does when there is no trip. A worker who is ordered already is not ordered twice. When the last grown Sim of your own family dies, the trip ends as before. The switch `ensorcelroommate` (docs/12371) swaps the same method and acts for the played family only. The swaps stack in either order.
- `djnotice`: the two notices are shown only when the guest or the DJ is a Sim you play, or the booth stands at your family's home. The wave, the request, the change of music, the thanks and the tip stay.
- `alienbabyquiet`: for a father whose household is not the one you play no window opens. An NPC roommate lives in your household, so for him the game still asks you: the baby would join your family. With room at his home the baby stays with him, as the babies of unplayed mothers do. It keeps the name that `Genetics.MakeAlien` gives every new alien and gets his last name. With a full house it goes to the aliens, the game's own way for that. The count is asked once, as the game does, so `hhcapadd` (docs/3802) still decides by the full limit. `malebirthrepush` (docs/5002) changes other steps of the same birth.

Not covered: a played Sim who only listens at the club does not see the notices of others any more. A trip that has already been ended stays ended.

## Test

`tripgoeson-force`, `djnotice-force` and `alienbabyquiet-force`. No window opens and no trip ends in them, and each runs the game's own method:

- The trip: the state "on a trip" is set for the length of the call and the test parent is marked as dead. The reaper in the test has no Sim, so the game's last question before it ends the trip, whether another dead Sim waits here, stops with an error. Reaching that question means that the trip would end. The same call with the parent alive and the call without a trip must not get there, and for the last grown Sim of the played family it must. That another dead Sim may wait on the lot is not tried. The test family gets an empty house for the length of the call, so that the order of the social worker can be read; the order is taken back. The pet itself is not played: the call is the one that comes after a pet has failed.
- The DJ: the booth is on but has no animation, so the game's step stops right after the place of the notice. The notices are counted where the game asks for them.
- The birth: the game's windows are shut for the call, so a question is answered with "no" at once. A baby who goes to the aliens although there is room at home shows that the question was asked. The same is asked for a man of the family who is marked as never selectable, as a roommate is. The animation of the birth is not run.

## Result (2027-01-01, run solo-2423a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `tripgoeson` | On a trip a local parent with a child dies, and the game is about to end your trip. The social worker is not asked for | The trip goes on and the social worker is asked for. The last grown Sim of your own family still ends the trip |
| `djnotice` | A townswoman asks for a song and says thanks elsewhere: two notices | None. When your Sim asks, or at your home, there is still one |
| `alienbabyquiet` | A father you don't play gets an alien baby: the game asks you, and the baby goes to the aliens | No question, the baby stays with him. With eight at home it still goes to the aliens. Your own Sim and your roommate are still asked |

Forced: the game's own steps were called. No real trip, club evening or whole birth was played. Not seen in a natural run.
