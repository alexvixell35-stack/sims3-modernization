# 10701. From the travel call to the car (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TripStart.cs`, checks in `TripStartChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

A correction to the lead for `tripwarnreal`: the enrolment does warn, but always, inside its "are you sure" text. So the fix is the same for both.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tripwarnreal` | on | 94030 / 94031 / 94032 | the question "opportunities will be cancelled" comes only when a traveller has one that a trip really cancels |
| `tripnannytell` | on | 94033 / 94034 / 94035 | the notice that a nanny looks after babies, toddlers and pets appears when they stay at home without a teen or adult |
| `tripflagfree` | on | 94036 / 94037 / 94038 | a travel call that ends before the car leaves gives travel, saving and birthdays free again after two minutes |
| `tripplanlast` | on | 94039 / 94040 / 94041 | the trip planner opens with the place, the length and the travellers of the family's last trip; the player still confirms |
| `tripfundstell` | on | 94042 / 94043 / 94044 | a trip the family cannot pay any more when the car comes says so |

94045-94059 are spare.

## tripwarnreal

- Cause: with Into the Future installed the question is asked on every World Adventures trip and stands in the text of every enrolment at university, whether someone has such an opportunity or not. The time portal itself asks only when there is one.
- When: Every phone call for a trip, right after the planner.
- Fix: while EA asks, the travellers are checked against EA's own list of ten opportunities (`TimePortal.kBannedOpportunities`). If nobody has one, the World Adventures question is skipped, because it asks nothing else, and the enrolment asks only "are you sure". If someone has one, both appear as today.

## tripnannytell

- Cause: the car and the university van hand over only the companions. The Sim who called still counts as "at home", so EA finds a grown-up there and says nothing; with no companion it stops at the first line.
- When: A parent or both parents travel and leave a baby, a toddler or a pet at home. EA has three texts for it, none was ever seen.
- Fix: the caller is added to the list before EA counts who stays. Text, picture and rules are EA's: no notice when a teen or older stays at home.

## tripflagfree

- Cause: the planner marks the trip as "requested". Only the car order takes the mark away, and it is queued when the phone is put away. If the caller is reset or dies before that, nobody does. The enrolment at university has the same gap.
- When: A Sim is reset (by the game or by the player) in the few minutes between the planner and the car. Every phone then says that another trip is requested, the game refuses to save and birthdays wait, until the next load.
- Fix: from the planner on, a look each game minute: the call itself, the car order, the university van and the time portal count as "under way", and so do a running trip and a move to another world. Only when none of them exists two looks in a row, the mark is taken away. Nothing is written into the save, and the game cannot save while the mark is set anyway. No money has been taken at that point.

## tripplanlast

- Cause: the planner always opens empty: every companion needs a double click again, on every trip.
- When: Every trip of a family.
- Fix: the window is filled in through its own methods before it is shown: place, length (cut to what the visas allow) and the companions of the last accepted planner. A Sim who may not travel now stays on the left, greyed out with EA's own reason. Accept and Cancel stay with the player, and everything can be changed. The memory lasts until the game is closed; it is not in the save.

## tripfundstell

- Cause: the price is taken when the car comes. If the money is gone by then, the order just ends.
- When: The family spends money between the call and the car (a bill, a purchase in build mode). The trip silently does not happen.
- Fix: the order ends as today, and the planner's own text for "cannot afford" appears as a message.

## Overlap

- `unitravelflag` (in the mod already) clears the mark when the university trip cannot be set up at all. `tripflagfree` covers the time before that, and the World Adventures trip.
- `bugfix/438-doorgen-service-venue` and later branches hook `SitInCarToTriggerTravel.TriggerTravelToVacationWorld`; `tripfundstell` hooks `Run`, the caller.
- Tiny UI Fix changes the constructor and two methods of the planner; `tripplanlast` calls them and replaces none.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- The time portal shows no nanny notice at all. EA has none planned there, so none is added.
- The price of a trip stays EA's: shipped 300, 100 and 200 a day.
- The certificate of partnership counts only in a Sim's own inventory. The planner shows the extra days per Sim, so this can be meant.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
