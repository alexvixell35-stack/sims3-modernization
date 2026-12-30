# recloud-cancel-npc-1224: the re-cloud trigger cancels NPC routes and actions

Branch `feature/recloud-cancel-npc-1224` (base `merge/follow-up-fold-1224` @4213112333). Refusal row B2.

Switch `cloudedrecloudnpccancel` (`kCloudedRecloudNpcCancel`), ON. Code: `CloudedRecloudNpcCancel.cs`, hook in `RtNpcHold`, rules in `RecloudCore.Npc*`.

## Behaviour
The trigger's Sim check collects NPCs whose route, planned crossing, exit slot, posture container or queued interaction holds the lot. Only when nothing else holds it, each gets `CancelAllInteractions` once. The lot is refused "(retry)" until the Sim no longer holds it. After 10 s it counts as timed out (no new cancel for 10 minutes). No fade, no teleport.

## Still blocked (keeps the old refusal)
- household, selected, unknown scope; seen Sims; a Sim standing on the lot (waits for the lost-Sim list)
- role, service, genie, imaginary friend, carried / riding Sims
- pregnant (births), household guest / party / phone tie (romance alone is cancellable)
- acting with a household Sim (interaction either way, or a shared situation or chat)
- action type names holding Death, Die, Birth, Baby, Marry, Wedding, Funeral, Party, Arrest, Fire, Burgl, Repair, Deliver, Clean, Work, Job, Perform and the like
- every running non-chat situation except `VisitSituation` and `GoHereWithSituation` (parties, weddings, funerals, services, mods)

## Counts
Log line `recloud npc-cancel ...`: blocked / cancelled / timed out per reason (route, use, tied, situation). Max 200 lines per process. Managed array, no counter slots (maintainer blocks full).

## Static review
Cancel only after the full scan; every existing job check still runs after it. `sRtNc` is bounded at 256 and cleared on world reset.

## Pre-mortem
- EA re-pushes the same action: the lot times out and waits.
- The action-name list misses a protected action: the situation and tie guards are the second line. Not proven in game.
- Repro lot has no cancellable NPC: the queue FAILs (intended), pick another repro.

## Left
Queue `tools/harness/queues/recloud-cancel-npc-1224.json` not armed, not run. Not done: full selftest-all, gate-check, re-review, push.

## WIP 2026-12-24: rule review fixes (FAIL at cbd4ef7074)
Coded; game code NOT compiled, not built, not tested in game. "Behaviour" above is updated by these points:
- [verified in code] Cancel only from the trigger's pre-check, after every lot gate, after a second whole-step scan and guard run (`RtNcCancelNow`). Job checks only ask (`RtMovers.Cancel` false).
- [verified in code] Cancel candidates' queued targets are left out of `SimRefers`, else a community lot held by "use" is refused before the cancel. Not proven in game.
- [verified in code] Per-Sim 10 min cooldown outlives leaving the lot (`RtNcFree`); table bounded 256, evicts expired only, full = refuse; `tracked=` in the log lines.
- Also blocked: household Sim on the same object / without a queue; situations from the Sim's own list; School, Child, Toddler, AgeUp, Adopt; non-EA interactions (EA = the two gameplay assemblies, so store-object interactions block too) [inferred].
- "not standing" logged apart from "seen"; 200-line cap per outcome.
- [inferred] Carriers and riders are covered only through the Standing posture test and `Parent`.
- All findings looked correct in the code; none refuted.

Next: `node tools/selftest/recloud/run.ts` result (3 new mutants in run.ts); build new ts3fixes `ts3fixes.package.recloud-cancel-npc2-1224`, register, repin queue; add to the queue `logRequire` `^ts3fixes: recloud npc-cancel lot-out lot=0x[0-9A-F]{16} sims=[1-9]` (Sim freed + lot paged out), `logForbid` `recloud npc-cancel household-touched` and a `tracked=` over 256 check, with regexCases (existing cancelled regexCase needs `tracked=` checked); hh-out=0 is already in the repro; dry run, full selftest-all, gate-check, fix ledger.
Strays from lot-retry-refs-1224 (tools/harness/repros.json, queues/lot-retry-refs-1224.json) still uncommitted here: recheck against c10fa12cb0 then remove; never commit. repros.json diff is +620 lines, more than the "one entry" reported: check before removing.

## 2026-12-24 compile, build, queue
- Compiled after two fixes (Lot type, `RecloudCore.CancelKept`). Build `ts3fixes.package.recloud-cancel-npc2-1224` (b3f8db368941), queue repinned with lot-out / tracked / household checks, dry-run exit 0 (prints one wait-progress note on the repro).
- [verified in code] SimRefers: the exclusion is only in the trigger pre-check. The pre-check answers non-null while any Sim still holds the lot (cancel sent, waiting or timed out); it passes only after a fresh whole rescan finds no holder. Job checks use full refs.
- Lot-retry strays: all content is in c10fa12cb0; repros.json restored, the queue file moved to %TEMP%\lot-retry-refs-1224.json.stray.
- Not done: recloud / recloudtrigger selftest result (%TEMP%\rcn-st.log, rcn-stt.log; background run), index/PLAN lines, fix ledger, full selftest-all, gate-check.
- Selftests: recloud PASS (351 checks, random 63, exit 0, mutants in). recloudtrigger FAIL (exit 1), 2 source-shape checks: "route cross: the hold (pre-check, facts, commit) asks every routing Sim" and "pre-check: RecloudDecide + HeldGate, then the named-warp hold (docs/370 §234)". Likely the changed pre-check in CloudedRecloudTrigger.cs (`RtNcCancelNow` return) no longer matches the expected shape [inferred]; check both, keep the rule each one guards, then rerun `node tools/selftest/recloudtrigger/run.ts`.

## 2026-12-24 recloudtrigger shape checks
- Both FAILs were old-text patterns, the rules still hold: the crossing test is now held in `crosses` (collect for cancel, else refuse) and a cloudable lot is now a block (warp hold, then cancel). Patterns updated; 5 wiring mutants added or re-anchored.
- Stale mutant anchor from before this branch (`route wait: a crossing Sim passes at 2 s`, `RtCrossesOp`) re-anchored.
- `node tools/selftest/recloudtrigger/run.ts --mutate`: exit 0, 204 killed, 0 survived. recloud PASS as above (no source change since).
- docs/index.md and PLAN.md lines were already in; fix ledger row added.
Left: full selftest-all, gate-check, re-review of the rule fixes, push.

## 2026-12-24 review FAIL fixes (at ecc076d7fe)
- namedwarphold wiring and mutant re-anchored on the new warp block (the mutant that drops the hold is killed, 30/30).
- `RtNcCancel` checks every entry before the first send: a timed-out or household entry = nobody cancelled. A send that throws ends the sending; that Sim counts as timed out for 10 min.
- One lot per round gets a cancel (`RtRound.Cancelled`).
- A linked interaction of a household Sim blocks (`HhLinkedNpc` per queued interaction).
- recloudtrigger reads `CloudedRecloudNpcCancel.cs`: 7 shape checks, `--mutate` 216 killed, 0 survived.
- Known limit [verified in code]: after the cancel the queued job can still refuse the lot (per-object census refusals in `RcObjectsRefusal`, objects in use, a new NPC). Not moved into the pre-check: they need the census ids, and the cancelled Sims are themselves users. The NPC has then lost its action for nothing; at most one lot per round, one cancel per Sim per 10 min.
- rhcloud source-shape window widened for the collect block (builder's change had outgrown it).
- Build `ts3fixes.package.recloud-cancel-npc3-1224` (01f2d3554f36, def9e08f39), queue repinned by hand, dry run exit 0. Selftests: namedwarphold, recloudtrigger (--mutate), recloud, rhcloud, bornensure, cloudedalarmcarry, tokenprune PASS. The reviewer's background selftest sweep (pid 10848) was stopped.
Left: full selftest-all, gate-check, re-review, push.
