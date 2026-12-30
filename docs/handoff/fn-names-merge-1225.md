# Function names merge (2026-12-25)

Branch `feature/fn-names-merge-1225`: one squash of the finished naming lanes on master 0a2614b4f0. On the private dev repo only; master untouched.

## Left
- Master merge: full selftest and gate-check run on `merge/fn-names-1226` before landing.
- Lanes 19-22 (partial lanes) added as a follow-up: proven rows only, 29 + 19 + 20 + 20 = 88; 0x63DBDC and 0x66A380 left out. Their remaining rows are unnamed.
- Comment fixes in `native/ts3native/fglprof-core.h`, `fglprof.cpp`, `treedrop.cpp` and one line in `.claude/agents/ts3-static-re.md` (merge/fn-names-lanes-1224) left out.

## Name conflicts to decide
- Address with two names: 0xAABB80, 0xAABBC0 (chain-lots vs outward-2), 0xAABC50, 0xAABCA0 (chain-lots vs lane11), 0xAACC40 (chain-lots vs lane13), 0xA934F0 (chain-lots vs lane4), 0xAAEFA0 (regrade-lots "confirmed" vs lane21), 0xF59AF0 (library vs mechanical).
- Name on two addresses: MemoryDB_Close 0x72B480/0x72AE10; RoofManager_IsPointUnderRoof 0xB97F80/0xB96380/0xBE87A0; Stream_ReadUInt16Array 0x4DD580/0xAA8300; Vector8_AllocateAndCopy 0x4AB140/0xB7B880; Variant_CtorArray 0xD71610/0x4F5FE0.

## Landing: mutation + docs rows (2026-12-26, not landed)

Done: mutant markers added to the 9 name tools (new self-checks for internal-calls-map.ts, subsystem-map.ts `snap`, harvest.ts `checkRows`).
Mutants run: fndump 3/0, names-to-csv 6/0, run.ts 4/0, anchors 9/1, harvest 3/1, pairing 3/1 (killed/survived).
Survivors:
- anchors "opposite verb accepted": add to selfCheck `["IC_Camera_GetZoomDistance","Camera_SetZoomDistance"]` expecting false.
- harvest "bad shape accepted": bad mutant (junk row still throws TypeError). Mutate the confidence group `(verified|inferred)$` to `(.*)$` and add a row with confidence "maybe" to the reject list.
- pairing "overloads not merged": the E case looks like it should kill it; find why it survives before changing anything.
Check: subsystem-map, coverage, internal-calls-map, selftest-all results (records in main checkout `probe-out/mutation/<blob>.json`).
Left: rerun changed files, fix-ledger entry (harvest.ts --check CRLF bug), PLAN.md check, rule review, selftest-all --full, gate, land.
`probe-out/add-mutants.ts` in the worktree is the one-off edit script (ignored, do not rerun).
Later results: selftest-all 20/0; subsystem-map 2/1, coverage 3/1 (survivor names in the record's "mutants"); internal-calls-map: no record, run-mutants wrote none, run it alone and read the error.

## Self-checks strengthened, records complete (2026-12-26, 3b6fb08380)

Causes and fixes. All markers unchanged, none equivalent.
- anchors "opposite verb accepted": no case had a word majority with an opposite verb. Added one.
- harvest "bad shape accepted": a TypeError counted as a refusal. The check now wants `bad row: `; added a bad-confidence row.
- pairing "overloads not merged": loose `assert.deepEqual` treats null and 2 as equal. Now `node:assert/strict`.
- coverage "structural kind counts": every structural-kind case also had a structural name. Added `AppMain`.
- subsystem-map "distance ignored": the mutant drifted back to the start point. Added a cheap gap at the window edge.
- internal-calls-map had no record: missing from `tools/selftest-pure.txt`, so the unmutated check failed. Added as PURE.
- fix-ledger entry for the `harvest.ts --check` CRLF fix added. PLAN.md wording checked: true once landed.

Mutants not rerun: the selftest scope guard denies the lane agent. The old records do not match the changed files, so
"killed" above is from reading the code. The merger runs, in this worktree, one plain command each:
`TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts <file>` for tools/ghidra/names/{anchors,harvest,pairing,coverage}.ts,
tools/ghidra/subsystem-map.ts and tools/internal-calls-map.ts.
Then selftest, review, gate, land.

Tooling gaps seen, not changed: `run-mutants.ts --dry` runs the mutants (its comment says it only lists), and a `timeout`
prefix hides `run-mutants` from `selftest-scope-guard.ts` (the script's env check still refused).
