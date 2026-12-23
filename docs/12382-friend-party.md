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
| An error in EA's pulse of the party | EA ends the party and leaves the guests. **Ours:** `NpcParty.Pulse` hooked, whoever has no way home yet is sent home |
| An error while our party is being made | the half party is ended, EA's place is free again |
| Host called to work | not asked if he works then; EA also keeps the host of the linked party from work (after a load only with #1389) |
| Save and load | EA saves the party and its alarms. Before the yes only the ringing call is saved; a waiting occasion is forgotten, the pause holds |
| Trip | EA saves the party with the town; if its time is over at the return, it ends as "never comes". See also #1944 |
| Another household is played | EA: nobody is invited any more, the party ends when its time is up |

## What the friend says
| Occasion | EA text | True? |
|---|---|---|
| Wedding | the general "I'm having a party on ..." (`HouseParty:InvitedToHouseParty`, in every language) | EA's wedding text says "I'm getting married soon", but the event comes after the wedding, and EA has no text for a party afterwards. The engagement was no way out: the text speaks of a reception, and no wedding would follow. The friend doesn't name the reason. Formal clothes as EA wanted. Dropped if they are no longer married |
| Baby | "We just had a baby, ..." | yes, at most three days old; the parent must live with the baby |
| Promotion | "I just received a promotion" | yes; dropped after a demotion or when the job is gone |
| New house | "We've moved to a new house!" | yes, at most three days ago |

## The pause and the save
Occasions among friends can come several times a week (a guess, not measured), and a session is often shorter than a week. A pause kept only in memory would let every session ring once. So the end of the pause is written into the save: one date in EA's own list of the last socials of that pair (`Relationship.mSocialActionMemory`), under a name EA never asks for. The list and its types are EA's, so the save loads without the mod; EA itself removes such dates once they are over. At most one call per household and seven days. EA empties that list when one of the two Sims is reset or taken out of the world: within the session our copy in memory still holds, after a load the pause is gone then.

## With simler90's core mod
Read from code, not run. The switch doesn't stand down and copies nothing. The four handlers of `Notifications` and the empty `ThrowParty` are the same in both. All four occasions reach the handlers with the mod [verified in its decompiled code]:
- Wedding: `ForceChangeState` sends the event as EA's does.
- Baby: a birth sends `kNewBaby` for the first baby only. A child made directly by story progression (`AddSim.Execute`, in the mod its own `AddSimExecute`) sends it too, after the child has joined the household. An adoption sends another event and brings no invitation. One waiting occasion per household and kind, and the pause, keep twins from calling twice.
- Promotion: ordinary careers send it from `OnPromoteDemote`, professions from `OnLevelUp`. In the mod townspeople earn no experience in professions (`UpdateXp` returns), so there a promotion comes only from story progression, through the same `OnLevelUp`.
- New house: its own move actions send the event.

Its `StartNpcParty` and `StartNpcHouseParty` add a pool test for the daily party; ours is made by the constructor of `NpcParty`, never in swimwear, so that test has nothing to decide. The call and its answer (`InvitationPhoneCall`) are EA's in both.

## Limits
- An hour before the party EA's own call or text comes as well (`PartyStartingSoon`), as for its daily party.
- Counters: 118991 would, 118992 parties, 118993 errors, 118994 calls, 118995 refused, 118996 guests sent home, 118997 guests who would have been.
- Repro `friendparty-force`: answers are given by the test; it shows neither the ringing phone nor the window. Its step `triggers` sends wedding, baby and promotion through EA's handlers. `friendparty-save` writes Repro-frp1223, loads it, asks for the pause and deletes the save.
