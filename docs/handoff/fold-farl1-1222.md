# fold-farl1-1222: managed review findings of the clouding fold

Branch `bugfix/fold-farl1-1222` from 452f90531f. Built, NOT RUN in the game. No switch value changed, no build registered.

| Item | Status |
|---|---|
| 1 farrhl1 alarms lost in a save | Fixed, 0391e0dfe9. EA's `Career.OnLoadFixup` re-arms only work-day alarms, `ProSports` has no override [verified in the decompile]. Put back around EA's write (`FcL1SaveWrite`, one call in `CloudedSaveBarrier.cs`), stripped in a `finally`. Repair at load (`CloudedBorn.cs`, before `UdTick`) and at Sim creation (`CloudedRhGate.cs`). docs/406 corrected. |
| 2 mask before the first removal | Fixed in 0391e0dfe9 (same lines as item 1) |
| 3 sTgVisits | Fixed, abf43d97a7. Reset through `FrbReset`, no line needed in `UnloadDesim.cs`; dropped in the `Sim.OnCreation` hook |
| 4 club scan | Fixed, 2b89c3347a |
| 5 floor cooldown | Fixed, the commit after 2b89c3347a: one sim hour |

Open or unverified:
- No game run: a save with a far athlete, its reload, and the repair of an older save still need a correctness job.
- The repair skips household, selected and unknown-scope Sims, so a damaged NPC who joined the household since stays unrepaired until the next level change.
- The repair also arms game days for an NPC athlete EA hired without a Sim (EA's `SetLevel` skips those). A repaired demotion warning starts at the full 48 h: the time left is not in the save.
- The put-back and the repair need `cloudedborn`; without it nothing is stripped either.
- The `Sim.OnCreation` hook is installed by `farcareer` or the rabbit-hole gate. With both off, a visit is dropped at its due time or the world quit only.
- The go-to-work one-shot (`AlwaysPersisted`, stripped by `FarCareer.cs`) is still not in such a save: at most one missed shift of a far NPC [inferred].
- Not done: full selftest, gate, mutants of the new rules (waived until 12-25), pre-mortem entry, PLAN.md and ledger rows.
