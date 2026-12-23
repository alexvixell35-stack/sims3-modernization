# 12294: hand-in entry of a refused opportunity, "go to work" after a change of workplace, a giver made anew

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/OppOwn.cs`, checks `OppOwnChecks.cs`, repros
`ForceOppOwnHandlers.cs`. No tuning value changes, no numbers of our own in the fixes (the pass at load runs one Sim minute after the world
load: that interval is ours). Nothing is completed for free. All three are EA bug fixes and ON by default. The hooks go in at load, and
only for switches that are on then.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `oppturninown` | on | 116353-116357 | an opportunity that ends or is refused takes only its own hand-in entry off the building, not another opportunity's |
| `oppworkmoved` | on | 116358-116360 | "went to work" counts at the workplace the career has now |
| `oppgiverback` | on | 116361-116364 | a giver or target whose Sim object was made anew is found again |

Slots: oppturninown would / fixed / errors / entries put back / second copies not added; oppworkmoved would / fixed / errors; oppgiverback
would / target fixed / giver fixed / errors. 116365-116382 are spare.

## oppturninown

- Cause: a building (or a computer) holds one hand-in entry per accepted opportunity. When an opportunity ends, EA removes the first
  entry it finds for that Sim at the building, whichever opportunity it belongs to.
- What the player sees: two opportunities at one building (for example a career one and a skill one). The second is refused, and the
  first one can no longer be handed in there. Affects 499 opportunities that have such an entry (City Hall 57, Science Lab 63, Restaurant 43,
  Theatre 46, Stadium 35). One Sim holds only one per category, so the other one is of another category.
- Fix: while EA's `Cleanup` of one opportunity runs, a removal that hits an entry of ANOTHER opportunity is skipped; EA's own code runs when
  the first hit is the right one. A second entry for the same opportunity is not added.
- Entries that were lost are put back by a pass one Sim minute after a world load, and at once when EA's import after a trip accepts an
  opportunity. The pass takes only opportunities the Sim has now, and only a building that has no entry for it.
- Not done: the **computers are not in the pass at load** (only their removal is guarded). Interactions are not saved, so every load starts
  with no entries.

## oppworkmoved

- Cause: the opportunity "go to work" listens for the event at the building that was the workplace when it was accepted. When the career
  moves to another building, the event names the new one and the listener does not hear it.
- What the player sees: the Sim goes to work every day and the opportunity stays open. 243 of the 343 affected opportunities have no
  deadline, so it blocks the career category for good until it is cancelled or the job is left. Rare: only after a move to another
  building (town editing, or a transfer). 343 opportunities (13 of them school).
- Fix: before EA's start of work, an open listener of that kind is pointed at the career's current workplace (school up to teen, the
  job after that, as EA's target choice). Also covers a transfer of the player's own.
- Not checked: night shift, second job, sick day, holiday, leave.

## oppgiverback

- Cause: when the Sim object of the giver or the target of an opportunity is destroyed and made anew (the town does it), EA's
  opportunity still holds the old object, and its wait for the new one never ends.
- What the player sees: a hand-in to an NPC that never counts, or a suspended opportunity that never resumes. 70 opportunities
  have a giver whom nothing tracks (28 career, 36 World Adventures, 6 skill).
- Fix: one hook on `Opportunity.Update`: a suspended target who is there goes through EA's own resume; a dead or lost giver is looked up by
  his description (or the id in the opportunity history). The dead (death style set, no playable ghost) are left to EA.
- Leads 3 and 4 need no hook on accept or `IsValid`.

## Left alone

- Two fundraisers can fail through an ordinary party. Not touched.
- EA's resume of a suspended opportunity does not renew the map tag, and ours does not either.
- Lead 7 (the family inventory stays with the old household; whether a household split cancels the opportunity) is NOT checked.
- Lead 5 (a missing column in the opportunity data) is no bug: a missing column gives an empty string, not null. `oppdeadsuspect` is not built.
- The sibling "hold meeting" entry removes by Sim only and has one entry per Sim; left alone.
- Hooked elsewhere (chain): `Opportunity.Cleanup` (CbAdvKeyHooks), `Career.StartWorking` (RhHhStartHook). Ours runs after them.

## Saves

Interactions are not saved. The entries are made again by EA's own accept and by our pass at load. Listener targets ARE saved: after a load
the "go to work" listener has to wait for the building the career has then. **The entry count after a trip to another town and back is
open: not built, not tested.** Hence "Don't merge yet until the save test has passed".

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Lines with "setup:" are no
verdict, "control:" is a real result.

- `oppturninown-force`: REAL: EA's own accept (without the dialog) and EA's own `Cleanup` for the refusal. SIMULATED: the refusal is only the
  `Cleanup(false)` that a "No" ends in; the second opportunity's building is set to the first one's. On: the entry is taken off by hand, our pass
  at load puts it back (1) and a second pass leaves it at 1. Undo is EA's cancel; whether EA's cancel costs job performance or shows a
  message is not looked up.
- `oppworkmoved-force`: REAL: the shift. The clock goes on hour by hour (at most a week) until somebody's shift is on with 3 hours or more
  left; he is set down at his workplace and gets EA's own order to go to work. SIMULATED: the move: the opportunity is accepted while the
  career's building field points elsewhere, and it is put back at once; no transfer is played. The wait of 240 s is a guess.
- `oppgiverback-force`: REAL: EA's accept and EA's `Update`. SIMULATED: a made NPC is destroyed and made anew BEFORE the accept; the town
  does not do it by itself. `Update` is called once by hand.
- `oppfix-save` (queue `oppfix-save-1223`, scratch save `Repro-h1223-oppfix1`, deleted at the end): REAL: EA's accept, the save, the load, our pass
  at load. SIMULATED: the refusal as above, and "go to work" only through our own call that points the listener at the workplace, no shift.
  After the load and two Sim minutes both opportunities have to be there, the entry count 1, the listener waiting for the workplace.
  **A trip is not tested; the entry count after a trip is open.**
- The waiting times and the catalogue choices of the repros are guesses.
