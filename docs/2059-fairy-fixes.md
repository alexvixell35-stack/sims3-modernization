# 2059: two EA fairy bugs (gift weights zeroed for the session, party mood record)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switches (all default on, each with a `...hh` twin on, EA bugs so household Sims too): `fairygiftweights`, `fairypartymood`. Code:
`mods/ts3fixes/src/FairyFix1215.cs`, rules in `FairyFix1215Core.cs`, self-check `tools/selftest/fryfix1215`, status op `FairyFix1215Check`.
No counters, nothing saved.

1. **fairygiftweights** [verified]. `SocialCallback.OnAskForFairyGiftSuccess` and `OnAskForFairyGiftDemandFailure` read the static tunable arrays `OccultFairy.kRequestGiftWeights` / `kDemandGiftWeights` into a local (the same array object) and write 0 into elements for the level gates (Flight of Felicity, Golden Toad, Inner Beauty), so one ask of a low-level fairy zeroes those gifts for every later ask in the session. Each callback now runs with the static field swapped for a clone and put back in a `finally`. The first Apply in the process keeps a pristine copy; later Applies (world loads) write it back when the live array differs (repairs a session where the switch was off earlier, or where the first Apply came late).
2. **fairypartymood** [verified]. `FairyHouse.LeaveParty` stores the leaving Sim's mood in `mSimsMood` in the else branch, which also runs when `mSimsAtParty.Remove(sim)` returned false (any fairy leaving the house through `FairyHousePosture.OnExitPosture` is recorded as a guest), and the last guest's mood is never stored before `PartyWasGreat` averages. Hook: a guest's mood is stored before EA's call; for a Sim that was no guest the entry EA just added is removed (or its old value put back).

**Forced repros** `fairygiftweights-force` and `fairypartymood-force`, queue `tools/harness/queues/force-pr1137-1221.json`
(one job each, switch and hh twin off then on). Agent steps `fairygiftweights_force` (EA's OnAskForFairyGiftSuccess with a
low-level NPC fairy) and `fairypartymood_force` (EA's LeaveParty for an NPC that is no guest). Counters 23880-23887:
would / fixed / errors per fix, logged by `FairyFix1215Check result`. Built from code, not yet run in game.
