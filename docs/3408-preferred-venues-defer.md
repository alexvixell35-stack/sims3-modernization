# 3408. Preferred venues rebuilt once per trait and skill during one Sim set-up (prefvenuedefer)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `prefvenuedefer` (tuning `kPrefVenueDefer`), default ON. Counters 34080-34083 (block 34080-34089). Code: `mods/ts3fixes/src/PrefVenueMemo.cs`, sharing `prefvenuememo`'s swap (docs/3021). This is part (b) of docs/3021 §3, which was left unbuilt there because readers can run between the calls; the user allowed brief staleness on 2026-12-22.

## 1. Cause [verified, decompiled]

`MetaAutonomyManager.UpdatePreferredVenuesForSim` runs on every trait added or removed, every skill added or removed, a career start and `Sim.OnStartup`. One Sim set-up (startup, CAS exit, an aging, a move-in) adds several traits and skills one by one. So one Sim gets N full walks of every public venue in one frame, each overwriting the last.

## 2. Fix

`prefvenuememo`'s swap of `UpdatePreferredVenuesForSim`. It is installed when either switch is on at load; `ApplyPrefVenueMemo` installs it for both.

- The first call for a Sim runs at once, as EA's does.
- A further call for the same Sim before the next simulator step is coalesced. One rebuild for that Sim runs in a one-shot task on the next step, with the Sim's state as it is then.
- Readers in between (meta autonomy) see the list of the first call. That is brief staleness; the final list is EA's.
- If the queued task never ran (a world unload), the next call notices after 2 s and does the work inline.
- Each rebuild uses the memo when `prefvenuememo` is on, otherwise EA's body.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34080 | would: calls that would be coalesced, runtime switch off |
| 34081 | calls coalesced |
| 34082 | errors |
| 34083 | deferred rebuilds run |

## 4. Repro

`prefvenuedefer-force` (queue `force-prefvenuedefer-1222`), agent step `prefvenuedefer_force`. The step calls the method five times in a row for the active Sim.

- Off arm: would +4, `verdict: BROKEN`.
- On arm: fixed +4, `verdict: FIXED`; the one deferred rebuild runs on the next step (34083).

## 5. Risk

A reader that runs in the same step after a later trait or skill change sees the list from the first call. Meta autonomy picks venues on its own schedule, so a one-step delay is not visible in play. Player orders do not read this list.
