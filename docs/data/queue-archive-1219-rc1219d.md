# Queue archive 2026-12-19 (release candidate 4.0.0, merge/rc1219d-prep-1219)

Twenty queues (rc1219-census-vac-rerun1-1219 un-retired and repinned: its last run FAILed on a regex since fixed, no newer China census exists) that the candidate's gate picked (dry run failed: superseded pin, fix-missing, missing agent package). Each is answered or replaced; none is needed for 4.0.0. Moved with `git mv` to `tools/harness/queues/archive/`; a queue moves back only after `queue.ts --dry-run` and `test-audit.ts` pass. Verdicts below are `verdict.ts` results on this machine.

| queue | why the gate picked it | why it is archived |
|---|---|---|
| rc1219-A-france-rerun1-1218 | superseded pin (rc1219b) | A1 France page-in stall repro: verdict PASS (census equal, lot 0xB128002ADF784A80); question answered |
| rc1219-A-france-rcfold, rc1219-A-france-rcfold-fold2 | superseded pin (rc1219, fold2) | repro waited for world=Egypt (copy-paste bug; fold2 verdict FAIL on that matcher, rcfold never ran); replaced by rc1219-A-france-rerun1-1218 (PASS) |
| rc1219-A2-france-rerun1-1218 | superseded pin (rc1219b) | A2 seed/soil Dispose cascade: verdict PASS (census equal); answered |
| rc1219-A2-france-rcfold, rc1219-A2-france-rcfold-fold2 | superseded pin | same Egypt matcher bug (fold2 FAIL on it, rcfold never ran); replaced by rc1219-A2-france-rerun1-1218 (PASS) |
| rc1219-C-china-rcfold | superseded pin | C1 travel/saves China: verdict PASS; answered |
| rc1219-C-china-rcfold-fold2 | superseded pin | FAIL was a hollow repro guard (hold left 0); replaced by rc1219-C-china-rerun1-1218 (PASS) and rc1219-C-china-rcfold (PASS) |
| rc1219-C-china-rerun1-1218 | superseded pin | verdict HOLLOW (0 lots compared), not PASS; answered by rc1219-C-china-rcfold (PASS, 4 lots census=equal) |
| rc1219-census-china, rc1219-census-france | fix-missing (ledger fix 86c588d270 not in the clouding-1216 placeholder pin) | placeholder-pin originals, never run; replaced by the -rb queues, then by rc1219-census-vac-rerun1/2-1219 |
| rc1219-census-china-fold2, rc1219-census-france-fold2 | superseded pin | never run; same replacement |
| rc1219-census-china-rb, rc1219-census-france-rb | superseded pin | ran with 0 lots swept (hollow, arrival fill paged every lot in); replaced by rc1219-census-vac-rerun1-1219 (its note; kept active, repinned to rc1219d) and rc1219-census-vac-rerun2-1219 (France) |
| rc1219-census-vac-rerun2-1219 | superseded pin (rc1219c) | France MISMATCH on lot 0xB128002AAB926D20 (304/296 objects); the 8 extras were explained by census-d20-cycles (PASS: 6 cycles, total 304, orphan-fx 8, no growth after cycle 1) |
| rc1219-census-vac-rerun3-d20-1219 | superseded pin (rc1219c) | decider FAIL was a harness bug (`previous request still pending`, fix bugfix/sweep-recloud-busy-1219); replaced by census-d20-cycles (PASS) |
| world-census-ep-fix2f-rerun1-1209-ea | agentPackage missing (clouded-1208l-ea169-sp-fix2f) | never run (VOID), package gone; fix2f content (docs/370 sec. 169) is folded into the candidate; Egypt EA is covered by the rc1219d EA smoke and the egypt-pins-keep-warp job of ea-pins-keep-1211-1208zf |
| world-egypt-spawnref-fix2i-1209-ea | agentPackage missing (clouded-1208l-ea169-sp-fix2i-on) | never run (VOID), package gone; fix2i (docs/370 sec. 182, mCointCount) is in the candidate source (RecloudCore.cs, CloudedSpecial.cs) |
| ea-pins-keep-egypt-rerun1-1211 | agentPackage missing (clouded-1208w-ea169-fold) | package gone; never run (VOID, no results rows); Rodney approved archiving 2026-12-19; Egypt named-warp keep is covered by egypt-pins-keep-warp in ea-pins-keep-1211-1208zf (kept until a run proves it) |
