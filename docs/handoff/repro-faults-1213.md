# Handoff: missing NPC body + repro faults (2026-12-13, first agent, context cap)

Branch `bugfix/repro-faults-1213` from `merge/integration-1212e-fold2` @4b61793a2. Only this file is committed: no code, repro or queue changed, no selftest run.

## A. Sam Sekemoto (job sv-desim-return, build 0.36.354-int1212d): EA's child placeholder [inferred, strong]
- Sam is a toddler: `kind=Human/Toddler` in another Sunset Valley log of the same day (integration-1212d-smoke 02:39 or 02:53) [verified].
- EA rule [verified, decompiled; docs/349 sec. 1.2 R2/R3]: `CaregiverRoutingMonitor.DematerializeChildren`: NPC household, no teen or older at home:
  each toddler or baby on the home lot loses its Sim object and a `ChildPlaceholder` stands there. A 5-minute alarm makes the Sim again
  when a teen or older member of the household is on the lot.
- The run fits: 67 of 67 live at the mark (Monday 06:14); 65 of 67 at 06:49, the two missing are Jamie Jolina and Boyd Wainwright, so Sam had a body;
  66 of 67 at 16:02. Sam's home 6C11001B58EF05C0 has no re-cloud line (second pass: `kind=vehicle (stays loaded)`). `removed=26` did not change
  between 06:49 and 16:02, and no `clouded-desim: fade` line names Sam. Leighton Sekemoto planned a route at about noon.
- Not proven: no log line names the placeholder, and nothing shows that both adults were out at 16:02 and 16:50. The watchdog line for Sam is from before the mark.
- The ledger has not checked this in a passed job: of the logs on this machine only job 1 reached `check`. The far job stopped after its mark
  (live 53 of 67), homeskeep had no ledger, both far-smoke jobs failed before any ledger step.

### To do (test tools, no change in ts3fixes)
1. `mods/ts3agent/src/plugin/Handlers/NpcRecordsHandlers.cs`: per row `child_placeholder: true` when a `CaregiverRoutingMonitor.ChildPlaceholder`
   holds this description. Only that subclass: the far-Sim placeholder is the base class and must not be excused.
2. `tools/harness/npc-ledger.ts`: `check` (and `returns` with `all`) counts such a resident as parked by EA and names it in a note; never silent.
   No placeholder and no Sim stays a FAIL. Cases and mutants beside the existing ones. Needs a new agent package.
3. If it fails again without a placeholder, the cause is open: then add the passive line that names who removed the body.

### Open risk, not traced: a home that clouds while a ChildPlaceholder stands on it
`desimreturn` claims only Sims that our unload removed, so this toddler has no claim. The toddler then comes back only if the placeholder survives
page-out and page-in with its description and its alarm (`kCloudedAlarmCarry` carries alarms of paged objects). Read `CloudedRecloud.cs`
(object walk, RcOut, RcFinish), `CloudedAlarmCarry.cs` (a target that holds a SimDescription) and docs/370 sec. 82.1 (census saw one
`ChildPlaceholder`). If it does not survive, that is our bug: fix on `bugfix/missing-npc-body-1213` (not created), default ON, household exempt.

## B. Repro faults: nothing done yet
- `bp-far-smoke-cloud`, `bp-far-smoke-only` (far-smoke-1212): scratch saves `FarSmokeCloud-bp`, `FarSmokeOnly-bp` must start with `Repro-`
  (every use of the name: save, load, delete_scratch, queue).
- `sv-desim-return-homeskeep` (repro clouded-desim-return-homeskeep-sv): `npc_ledger returns` runs before `mark`
  (`hollow: no ledger desim-return-1212`).
- `ev-smoke`: the Sim is sent at 04:19, the festival opens at 08:00: send it when open, wait for the arrival with a bound.
- Static check in the repro self-check: scratch names start with `Repro-`; `npc_ledger` mark or save before check / returns / homes-in; other
  "needs an earlier step" rules read from the agent handlers. Run it over all repros and list the hits.
- Then dry-run the queues. The Lenovo far branches may use the same repros: name the changed files in the report.
