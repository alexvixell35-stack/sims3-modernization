# docs/12382: friends invite you to their party (`friendparty`, ON)

Status: built 2026-12-23 from decompiled code and IL. NOT RUN in game.

## What EA ships
- `Notifications` listens for four events of the town: a wedding, a baby, a promotion, a new house. Each calls `ThrowParty` with a text of its own. The texts are shipped. `ThrowParty(SimDescription, ...)` is an **empty method**, so nothing happens. `StoryProgression.ThrowHouseParty.Execute` is empty too. [verified]
- The first design was a `HouseParty` with an NPC as host and EA's `InvitationPhoneCall`. Later code has `NpcParty`: once a day, at the hour EA sets for it, a roll, a random host, a general text, one party at a time (`sNpcParty`). It knows none of the four reasons. That it replaced the older idea is our reading; EA left no note. [inferred]
- This switch therefore restores a feature EA cut. It doesn't repair a slip.

## What it does
- The four handlers run as before, then an occasion is noted if an adult of that household is a friend or a love of an adult of the played household. EA's own test there also passes enemies and exes, and new houses had no test at all.
- Every 30 minutes while an occasion waits: if host and guest are free and the hour is right, the friend calls. The call and its window (yes / no) are EA's. A no, a missed call or no answer: there is no party.
- A yes makes EA's `NpcParty` with this host, EA's choice of guests and clothes, past EA's own second invitation. From there on all is EA's: the reminder an hour before, the guests when the played Sim arrives, the end.
- Host: EA's host test, at home, no work in the hours of the party. Guest: young adult or older, awake, with a phone, no work or school then. Never on a trip, at university or in the future.
- One place: while EA's daily party is planned or running nobody calls, and while ours is, EA plans none.

## Our own numbers
Seven days between two calls per household; an occasion is kept three days; at least one and a half hours from the call to the party; a look every 30 minutes; the shortest party must end before EA's hour from which nobody calls any more. The rest (hours per weekday, four hours ahead, length, number of guests) is read from EA's tuning at run time.

## Endings
| Case | What frees the guests |
|---|---|
| Time is up | EA: `CheckIfGuestsNeedToGoHome` |
| Played Sim leaves | EA: he is taken off the list, the others stay until the time is up |
| Played Sim never comes | EA: no guest was ever brought; the host calls once, the party ends |
| All hosts have left | EA: `AllHostsHaveLeft` sends everybody home |
| Host dies, moves or is taken out of the world | EA ends the party and leaves the guests. **Ours:** `OnParticipantRemoved` sends them home (for every NPC party) |
| Host called to work | not asked if he works then; EA also keeps the host of the linked party from work (after a load only with #1389) |
| Save and load | EA saves the party and its alarms. Before the yes only the ringing call is saved; a waiting occasion and the pause are forgotten |
| Trip | EA saves the party with the town; if its time is over at the return, it ends as "never comes". See also #1944 |
| Another household is played | EA: nobody is invited any more, the party ends when its time is up |

Not covered: an error inside EA's party pulse ends the party without sending anybody home.

## With simler90's core mod
Read from code, not run. The switch doesn't stand down and copies nothing. The four handlers of `Notifications` and the empty `ThrowParty` are the same in both. With the mod a wedding still comes from `ForceChangeState`, which it leaves alone, and its own move actions still send the event of a new house. Its `StartNpcParty` and `StartNpcHouseParty` add a pool test for the daily party; ours is made by the constructor of `NpcParty`, never in swimwear, so that test has nothing to decide. The call and its answer (`InvitationPhoneCall`) are EA's in both.

## Limits
- EA's wedding text says "I'm getting married soon", but the event comes after the wedding. No text was changed.
- After a load the pause is forgotten, so a call can come sooner than after seven days.
- Counters: 118991 would, 118992 parties, 118993 errors, 118994 calls, 118995 refused, 118996 guests sent home, 118997 guests who would have been.
- Repro `friendparty-force`: answers are given by the test; it shows neither the ringing phone nor the window.
