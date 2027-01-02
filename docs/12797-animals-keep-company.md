# 12797. Animals keep each other company, and a family that hurries (2027-01-02)

Status: `petfriend` proven in game 2027-01-02 (run multi-29i, one run). `petwarned` proven in game 2027-01-02 (run multi-29m), switch off and on. Source `mods/ts3fixes/src/PetFriend.cs`, checks in `PetFriendChecks.cs`. It builds on `petlonely` (docs/12790, `PetCare.cs`), which goes first. No tuning file changes, no hook of its own, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petfriend` | on | 126210-126214: lonely animals that could have had company (off) / sent to a friend (on) / errors / no friend free / visits after which Social had risen |
| `petwarned` | on | 126215-126219: looks with a pet in need (off) / people sent in the urgent way (on) / errors / pets woken / a second person at the same time |

## What happens

In a long run (2 January 2027) the social worker warned a family with six animals at 2:04 PM and came back at 6:04 PM. Two animals were at the limit of -90 then, one of them lonelier than at the warning.

- **Proven in the code and the shipped tuning.** One finished social between two animals gives each of them 25. But a dog's own wish for it is only 13 % used at Social -61 and full at -89. `Household.SetSocialWorkerTrigger` shows a message and sets one alarm; nobody of the family is sent. Sleep slows the loss of Bladder, Hunger and Fun, not of Social, and a sleeping pet cannot be talked to. `petlonely` sends one person at a time, with 1 to 3 hours of rest for the pet and 2 hours for the person, and nobody with a need below -60.
- **Proven in the log.** Five of the six animals had no rise of Social for 12 hours.
- **A guess.** Why `petlonely` did not help enough that day. The log had no line about it, which is why there is one now.

## The fix

- `petfriend`: every 10 minutes of the game, played family only, after the look for people. The loneliest animal at home with Social at -45 or lower goes to another animal of the family with the game's own `Sim.SocializeWith` and the priority of free will; the game chooses the social.
  - Which friend: on the same lot, awake, not eating, talking, ridden or on an order of the player, Energy and Hunger not below -60, liking not below -20, and the game's own test must agree. Near before far, a friendly one before one it does not like, a lonely one before a contented one. A horse in a closed stall only with somebody in the same stall.
  - One visit at a time. An hour of rest after a try, three hours after one that helped. Helped means Social is 10 higher. With whom it came to nothing last time is taken only when there is no other.
- `petwarned`: while a pet at home is at -75 or lower in Social or Hunger, `petlonely` is urgent: two people at a time, each to another pet; 20 minutes of rest for the person, 30 minutes for the pet after a try and an hour after a talk that helped; an order that has not begun after 30 minutes is taken back. The person's Hunger, Energy and Bladder may be as low as -80, the other three needs do not count. It ends when all are above -75.
  - The warning comes at -90, so a pet it is about is in need already. Nothing has to be hooked for it.
  - A pet that sleeps by its own choice, with Social at -80 or lower and Energy at 0 or more, is woken once in six hours, and only when a person or an animal with nothing at all to do is there for it at that moment. The sleep ends with the reason of a click (`UserCanceled`), so it gets up calmly; `CanceledByScript` would frighten a sleeper on the floor or on furniture (`SleepAndNapOnObject.Run`). The company is sent when it is on its feet. Not in a stall, not when the player sent it to bed, and not when it snuggles with another pet, as both share one sleep.
  - This changes the sentence "nobody is woken" of docs/12790 for this one case. With `petlonely` off it does nothing.
- **The log** (no switch of its own, with `petlonely`): when a lonely pet was found and nobody was sent, one line per pet and hour with the reason for the pet and for each person. One line when somebody was sent and Social did not rise.

Orders of the player, locked doors and a Sim the player steers alone go first, as in docs/12790. No money is spent and no service is called.

Not covered: a hungry pet. Filling a bowl costs money, so nobody is sent to do it; `petbowlneeded` only makes it more likely. Nothing happens while a fire burns at home. Neighbours' animals. A horse alone in its stall. Waking two pets that snuggle. Waking people. The children of a family after such a warning.

## Test

`petfriend-force` and `petwarned-force`, Sunset Valley. Each makes its own people and animals in the played family on the home lot and takes them away. `petfriend` is off in both arms of `petwarned-force` and of `petlonely-force` (docs/12790), else the two animals there could keep each other company and the rise would not be by a person; with it on, both checks answer SETUP. `petlonely-force` was proven in game before this change and passed again with it (multi-29i). The sleep of the cat is simulated (the game's own mark and an endless wait in its queue, which the check ends itself), and so is the link of a snuggling pet, so the getting up from a real bed is not tested.

Run multi-29i, 2 January 2027, Sunset Valley:

| Check | Off | On |
|---|---|---|
| `petfriend-force` | BROKEN: nobody sent, Social did not rise in 15 s | FIXED: sent, Social rose by 15 or more, no errors |
| `petlonely-force` | BROKEN | FIXED |
| `petwarned-force` | SETUP: "the women are not busy with one thing each" | not reached |

- **Why SETUP, proven in the log and the code.** The `WaitToBeTalkedTo` in both queues was the check's own order (`PfrWait`), not a talk between the women. They were still at Energy and Fun -70 from the step before. With the switch off the limit of a person is -60, so `LptPersonRank` said -1, "too tired", and the 1 the check waits for could never come. The fix itself is not touched by this.
- **Repaired.** The women have full needs for that one question, in both arms, and the order, the count and the look follow each other without a wait, so no talk can come in between. The waking of the cat is asked right after the sending; the cases in which nobody may be woken come last, and a SETUP there still prints the answers before it. The repeating look is held during the sleeps (`sPwnHold`, only set by the check), else it could wake the cat between two steps. The sleep counts only when it is really the running order, as the fix reads that one. A SETUP line now also says why a woman is refused.
- **A pass that was too easy, found by reading the code, not seen in a run.** When both women get something of their own just before a look, nobody is woken for that reason, and the check would have read it as a guard that held, or blamed the fix for the waking. Now a look in the urgent way that wakes nobody while nobody is free, or after the cat's sleep has ended, answers SETUP with what both women and the cat are doing. This covers the waking, the second sleep within six hours, the sleep on an order and the snuggling. With the switch off no look is urgent, so nothing changes there.
- In the log of a check, a member of the family who is no test Sim now reads "not in this check". It said "free will is off", which was never looked up for them. So it is not known whether one of them could have talked to a test animal in the meantime.
- **Open.** `petwarned` with the switch on has never run: two people at once, the waking, the talk after it.

## Run of 2 January 2027, multi-29m

| `petwarned`: cat and dog at Social -85 | Off | On |
|---|---|---|
| People sent at once | 0 | 2 |
| Social of cat and dog rises | no | yes |
| A very lonely sleeping cat is woken once | no | yes |
| Woken on an order of the player, with nobody free, with busy people only, beside another pet, twice in six hours | no | no |
| Errors | 0 | 0 |
