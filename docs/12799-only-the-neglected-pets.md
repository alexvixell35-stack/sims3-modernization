# 12799. The social worker takes only the neglected pets (2027-01-02)

Status: built 2027-01-02. `socialwarnall` PROVEN in game 2027-01-02 (multi-29i). `socialneedy` PROVEN in game the same day (multi-29m), switch off and on. Mutation run: skipped. Source `mods/ts3fixes/src/SocialNeedy.cs`, checks
`SocialNeedyChecks.cs`. It builds on `FeedingCare.cs` (docs/12256, pull request 1945), which goes first. No tuning value changes.

| Switch | Default | Counters (would / done / errors) | What it does |
|---|---|---|---|
| `socialneedy` | on | 126230 / 126231 / 126232 | she takes only the pets that are below the game's own limit when she is there |
| `socialwarnall` | on | 126235 / 126236 / 126237 | while a warning runs, another animal or child below the limit is named once too |

126233-126234 and 126238-126239 are spare.

## What happens (PROVEN: read in the code, and in the log of phase-20270102-1401)

- `SocialWorkerChildAbuseSituation.Init` sets one mark as soon as one pet is below the limit and then puts every pet of the home on the
  list. In the log six pets were taken; Twink (Social -65), Taylor (-76) and Willow (-75) were not below the limit of -90.
- `Init` runs when the visit is made. She sets out an hour later, and at the door only the age of the children is looked at. In the log:
  check 6:04 PM, sets out 7:17 PM, first pet taken 7:52 PM. A pet looked after in between is still taken.
- `Household.SetSocialWorkerTrigger` does nothing while a warning runs, its message included. In the log only Echo was named; Bramble
  stood at -90 at the check without a word about her.

The first two are the game's design, not a slip. The third is a gap in the game.

## socialneedy

- Asked at the door (`ScoldAdultAndStartGrabbingKids`) and, when she cannot reach the lot after three more tries, just before the
  game's message (`DisplayScoldTNS`, played family) or the taking (`TriggerCollection`, other families): each pet on the list by `Sim.IsPetBelowSocialWorkerThresholds`. Who is not below it comes off the list.
- The game stopped the aging of everybody on the list when the visit was made (`WaitToRoute.Init` calls `AgingState.DeathTransitionStarted`:
  alarms cancelled, off the list of the `AgingManager`). Those who stay go back to the `AgingManager`.
- With simler90's core `DeathTransitionStarted` only cancels the alarms and the Sim stays on the list. Putting it back then changes nothing,
  because `AddSimDescription` adds nobody twice. The game's next day pass sets the alarms again.
- The game shows its message about the pets before it takes them. Without the look first, the player would read it although nobody goes.
- A foal and its mother stay together: when one of them is below the limit, both go, and so do all other foals of that mare.
- Nobody left: the mark for pets goes off too, because the game reads the first entry of the list while it is on. The game's own way for
  "nobody to take" runs: she scolds an adult and leaves. With no teen or adult on the lot she leaves at once.
- Children stay as the game and `socialsecondlook` have it.
- Left to the game: pick-ups that are no punishment, a home without teens or adults (there everybody is taken), a daycare workday.
- The adults keep the moodlet of the call, also for pets that stay.

## Together with socialsecondlook (off)

`socialsecondlook` is off for one reason (docs/12256): the game may mean it as a penalty that a child fed after the four hours is still
taken. That is a choice of taste, so it stays off here. Both can be on: `socialneedy` runs first and has done the pets already, and
`socialsecondlook` then decides about the children only. For pets `socialneedy` makes the same choice by itself: fed in time, it stays.

## socialwarnall

- The game's own warning text (`ShowSocialWorkerWarningTns`) is shown for the other one, once per Sim and warning.
- No second alarm, the time stays. `socialwarnwho` still remembers only the first one.
- Nothing is shown when the service is called or the worker is on the lot, as in the game.
- Who was named is not saved. After a load during a warning a neglected Sim can be named once more.

## Limits

- In the run above three pets would still have gone, for they were below the limit.
- Several animals give several messages, not one.
- A daycare workday on the lot: all pets are taken, as before.

## Test

`socialneedy-force`, `socialwarnall-force`; a woman and three cats of the check live on an empty lot and are taken away again. SIMULATED:
the visit is a list made for the check. The game's own `TriggerCollection` takes the cats; for the door only the decision is asked.
The message from a distance is the game's own `DisplayScoldTNS`, with the selected Sim in the place of the worker. A step fails too when a
test Sim could not be taken away.

Run multi-29i, 2 January 2027 (Sunset Valley, simler90's core loaded):

| Check | Off | On |
|---|---|---|
| `socialwarnall-force` | 1 message for two cats, BROKEN | 2 messages, same alarm, FIXED: PASSED |
| `socialneedy-force` | all three cats taken, but SETUP: "stopped for the visit False" | not reached |

The moment and the value were right; the check expected EA's `DeathTransitionStarted`. It now takes the cats off the aging list with the
game's own `RemoveSimDescription` when the loaded game has left them there, and says how many the game took off alone. So "those who stay age
again" is a real question with either game. What counts as passed is the same, and the first cat must be off the list now too. The repaired
check has not been run.

Not covered: the worker's drive, the talk at the door, the foal with its mother, children.

## Run of 2 January 2027, multi-29m

| `socialneedy`: three cats, one below the limit | Off | On |
|---|---|---|
| The neglected cat | taken | taken |
| The other two | taken | stay, and go on ageing |
| At the door, nobody below the limit any more | not asked | nobody is taken |
| Errors | 0 | 0 |
