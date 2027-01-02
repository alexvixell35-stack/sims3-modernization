# 9703. Ordinary jobs and the doors of their buildings (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/JobBits.cs`, checks in `JobBitsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `errandtowork` | on | 84080 / 84081 / 84082 | after handing in a job opportunity at another building the Sim goes back to work |
| `meetingunlockall` | on | 84083 / 84084 / 84085 | every Business Sim at the top of the career can hold meetings in all buildings |
| `fakesickfired` | on | 84086 / 84087 / 84088 | a Sim who is fired for a faked sick day counts as fired |
| `jobpayevent` | on | 84089 / 84090 / 84091 | bonuses, game pay, meetings, lectures, concerts and drug trials count as earned money |
| `casesolvedtext` | on | 84092 / 84093 / 84094 | a solved independent case no longer says it was lost |
| `investwhy` | on | 84095 / 84096 / 84097 | partnership and buyout are shown greyed out with the reason when money is short |
| `doorlinecancel` | on | 84098 / 84099 / 84100 | a Sim whose order was cancelled leaves the line at the door |
| `drugstextsim` | on | 84101 / 84102 / 84103 | the text about the drug trial is on the Sim who passed out |
| `donatetext` | on | 84104 / 84105 / 84106 | the message about a donation uses the right grammar |
| `careeruiskip` | on | 84107 / 84108 / 84109 | job metrics are not worked out when no panel shows them |

84110-84119 are spare.

## errandtowork

- Cause: some errands of a job send the Sim back to work when they are done; the most common one, handing in an opportunity, does not.
- When: The boss sends a Sim to city hall with a report at noon. The Sim hands it in and then stands outside until the end of the shift, losing performance.
- Fix: when a job opportunity was handed in, the shift is on, nothing else is in the queue and free will is on (level two, as for EA's own way to work), EA's own trip to work follows. Private visits and a Sim whose work the player cancelled for something else are left alone.

## meetingunlockall

- Cause: the option belongs to one Sim, but the search for "is it there already" takes the option of any Sim for its own.
- When: A townie reaches the top first: the Sim of the player never gets the meetings, needs ten to twenty a week for a good rating and can hold about six.
- Fix: the search looks at the Sim the option belongs to. The business building, whose option is open to all managers, gets no second one.

## fakesickfired

- Cause: the method that fires here is the one for quitting: it says "has quit the job" and tells the wishes and the town so.
- When: The Sim is caught in the stadium on a sick day: next to the message about it a second one says that the Sim has quit; the stress and the disgrace of being fired are missing. A daycare that loses its license is announced as quitting, too.
- Fix: EA's steps of being fired run: the event, the stress for ordinary jobs, the disgrace. The notice about quitting is left out, because EA shows its own text a moment later.

## jobpayevent

- Cause: seven kinds of job money are paid without the event that normal pay, promotion bonus, vacation pay and pension send.
- When: A professional athlete gets the money of a game, and the wish "earn 1,000 Simoleons" does not move.
- Fix: EA's event follows with the amount EA paid: "normal pay" for games, "bonus" for the others. No money changes.

## casesolvedtext

- Cause: both ends of the independent case show the same text, "none of it stuck"; the text of the good end is not in the game.
- When: The Sim solves the case, gets a full bar of performance and reads that he is the laughing stock of the department.
- Fix: when the case raised the performance, one line says so. It is English, because the game has no text for it. A lost case keeps EA's text. At full performance the two cannot be told apart, and EA's text stays.
- Together with `buildcase` (docs/12603, pull request #2262), which shows the game's own praise in the player's language for a solved case: only EA's text of the lost case is held back and replaced, every other text goes
  through untouched. Until 2 January 2027 every text of that moment was replaced, so the praise turned into our English line. `casesolvedtext-force` says whether `buildcase` is in the build and on; if so, it first lets EA's own
  code run with `buildcase` off for that one call, then solves a second case with it on and wants the praise left alone. NOT RUN in game.

## investwhy

- Cause: the option disappears when the family cannot pay, although its name is the only place that tells the price.
- When: The player looks for "become a partner" and finds nothing; the price stays unknown.
- Fix: the test stays "no" and gets EA's reason "Your Sim cannot afford this", only when money is the one thing missing.

## doorlinecancel

- Cause: the wait for a free door never looks at a cancelled order.
- When: Five Sims go to the bistro, the player changes his mind: the Sim waits up to 15 minutes for each Sim in front and only then gives up.
- Fix: EA's loop with one more way out. The caller takes the Sim off the waiting list, as it does today after a failed trip. The order of the line does not change; riders keep EA's method.

## drugstextsim

- Cause: the moodlet goes to the patient, the text to the moodlet of the doctor, who has none.
- When: The special text is never seen.
- Fix: the text is set on the moodlet of the patient.

## donatetext

- Cause: the choice between the four versions of the text tests the giver twice.
- When: A woman gives to the campaign of a man: in languages with gendered verbs the message speaks of two women.
- Fix: the version for "a woman gives to a man" is used, which is in the game.

## careeruiskip

- Cause: the method works out all metrics, with the relationships to all colleagues, and only then looks whether anybody listens.
- When: Only the panel of the selected Sim listens; the numbers of all other working Sims of the household are thrown away.
- Fix: nobody listens, nothing is worked out. Results are the same.

## Overlap

- `objshare` (`rhshare` / `rhsharehh`) and `crowdport` swap `WaitForEnterSlot`, too, and call the method below for a Sim who has to wait; there `doorlinecancel` works inside. The order matters: `doorlinecancel` runs EA's wait itself, so `ApplyDoorLineCancel` goes in before `ApplyObjShare`. Installed after it (as first built), it switched door sharing off for every walking human Sim. A Sim who leaves the wait of `rhshare` or `crowdport` on a cancelled order is counted there (4483), not in 84099.
- `fnresulttns` (main) guards the last step of career notices, another overload.
- docs/9203 and up send doctors back to work after a house call; `errandtowork` only looks at opportunities.
- `ptopayevent` (#1439) removes the second event for vacation pay and pension. Both together: every payment counts once.
- `clouded` household hooks sit on `ProSports.GameDayEndAlarmHandler`, too; they stack.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

- "Demand a raise" disappears for five days after each try. The game has no text for "not again so soon", so it stays hidden.
- Caught stealing campaign money (politics) also fires without the event of being fired; the next line offers the Sim a job in crime, so EA treats it as a change of career.
- `GetJobInRabbitHole.Test` reads a value before its own null test; no path leads there today.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

r22-rerun1c (2026-12-23): `casesolvedtext`, `drugstextsim`, `fakesickfired`, `investwhy`, `jobpayevent` and `meetingunlockall` stopped in the setup with a NullReferenceException: no verdict.
One fault in the test step, not in the fixes and not in the town: `casesolvedtext` looked for a field `mSkillLevel`, but EA's is the public `Skill.SkillLevel`. The undo then failed on the
same line before it had cleared its marks, and every later setup starts with that undo, so the other five never got to their own code. The step uses the public field, names a field or
method that is missing, and the undo always clears its marks. Found on the way: `investwhy` asked for the method `Test` by name only and `InteractionDefinition` has a second one; it is now
looked up with its parameters. NOT RUN since.
