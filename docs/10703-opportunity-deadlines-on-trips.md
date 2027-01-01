# 10703. Deadlines of opportunities and trips (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OppDeadline.cs`, checks in `OppDeadlineChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Correction to the lead: an opportunity that waits at home does not start again after the return. EA keeps the one the home Sim has, with its deadline. Only an opportunity that was begun abroad and comes home starts with its full time.

This takes a little free time away: an opportunity begun on a trip has at home only the rest of its time. That is the rule EA started to write (`ExpirationTime` is noted and compared, but never handed over).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `oppdeadlinetrip` | on | 94090 / 94091 / 94092 | an opportunity taken at home does not run out on the trip's clock; one begun on the trip keeps the rest of its time at home, not its full time |

94093-94119 are spare.

## oppdeadlinetrip

- Cause: a deadline is an hour of one world's clock. The game notes it at the departure and forgets to hand it over; in the new world every opportunity gets its full time again and it runs there, while the clock at home stands still.
- When: A Sim takes an opportunity with a deadline, without a fixed place, and goes on a trip that is longer than the deadline. It runs out abroad and counts as failed, and at home it is gone as well, although there no hour has passed. The other way round an opportunity from the trip starts with its full time again at home.
- Fix: the deadlines are noted in memory at the departure. After EA's own import: an opportunity from another world is held while the family is away. Its deadline moves about a year ahead, on the same weekday and hour as at home, so the text in the panel still tells the player what waits at home. Back home, the Sim still has the opportunity with its old deadline, as before the trip. An opportunity begun on the trip, or in the world the family returns to, goes on with what was left. If the game was closed during the trip the notes are gone: a held one stays held, one brought home gets EA's full time as today.
- Repair (1 Jan 2027, proven in game, run solo-1830p): a note from an earlier trip stayed for good. The same opportunity, begun abroad on a later trip, then got its old deadline from home, often one that had passed. Now a departure first drops what was noted for this Sim in that world, and all notes go when another save is loaded, never on a trip or while another town is edited.

## Overlap

- Built on the behaviour of `fix/vacimportdefer-1218` (#1168) and `fix/opportunities-1215` (#1138), which own `AddOpportunityFromTravel` and the item counts. This hooks the two methods around them, `StoreOpportunitiesForTravel` and `AcceptOpportunityFromTravel`, so all three work in any order and a deferred import of #1168 gets its deadline too.
- `fix/oppupdatefast-1222` (#1509) and `fix/oppreject5d-1222` (#1503) touch other parts of the same manager.
- simler90's core mod does not change these methods.

## Looked at and left alone

- Gigs, recitals and auditions have a fixed day and stay as they are.
- Deadlines that are events (next work shift, end of a party) are not dates.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
After the trips the on arm also runs `OppdeadlinetripCheck again` (two departures and EA's import in one moment) and `OppdeadlinetripCheck quit`.
