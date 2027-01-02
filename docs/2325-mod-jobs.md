# 2325. Jobs with NRaas Careers, and the daycare's penalty class

Code: `mods/ts3fixes/src/ModJobs.cs`. Each part has its own switch, on by default. All but `daycareclean` do nothing without NRaas Careers. The same
faults are reported to the mod as changes to its source (Chain-Reaction/NRaas #61, #62, #63). These fixes stay until a released version has them; with
both in place each finds nothing left to repair.

## Custom careers: hidden careers inside the real one

A custom career of the mod (`OmniCareer`) keeps hidden careers of the game, such as Journalism, so that their interactions work. Before each step the mod
copies the state of the real job into each of them, runs the game's method, and copies the state back.

- `modjobdemote`: the player sees a demotion announced, and the Sim keeps the level. The first hidden career takes the demotion for itself and its
  cleared mark is copied back. The hidden ones now run their day end without the mark and with a neutral performance.
- `modjobreward`: one promotion gives the reward object once more for each hidden career that has no reward rule of its own. Only the real job gives it now.
- `modstipend`: the daily stipend of a custom career goes on after the Sim left the job, until the next load. It stops now.

## `modtrainpay`: a self-employed martial artist is never paid for training others

The mod looks for the household with the id of the trained Sim and finds none, so it drops the debt. The fix pays from the Sim's household, once.
The mod's source has the lookup right, but there a debt that was paid stays in the list and is charged again. Only Sims with the job are paid by the fix.

## `homeworkhand`: finished homework of a home-schooled pupil is lost

At the morning check the mod ends the school day, and the game sets the homework back to 0 %. With a last hand-in older than a day the pupil gets the
penalty for missed homework too. Finished homework is handed in first now. That day counts once towards the honour student moodlet.

## `daycareclean`: one missed child suspends the daycare again

A fault of the game. Enough missed children within four days suspend the daycare, and a paid class at the city hall lifts that. The counts of the last
days stay, so the next missed child suspends it again, and a few suspensions cost the licence. The class now clears the counts. The number of suspensions stays.

## Test

`modjobs-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | switch off | switch on |
|---|---|---|
| custom job at level 3, performance -60, demotion due: level after the day | 3 | 2 |
| reward objects from one promotion | 3 | 1 |
| stipend after the Sim took another job (100 in the job) | 100 | 0 |
| pay for training worth 200 | 0 | 200 |
| performance 10 after the morning with finished homework | -10 | 20 |
| daycare suspended by one missed child after the class | yes | no |

No custom career file is installed in the test game. The test builds the custom career and the home school with the mod's classes from the game's own
Medical and elementary school rows, and calls the day end, the promotion, the stipend and the morning check itself. The training debt is entered by hand.
The Sim takes the penalty class for real. Not tested: a real custom career over a week, a real training session, a pupil who copies the handed-in homework.
