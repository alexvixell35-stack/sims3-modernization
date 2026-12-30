# 1212d: the three data-loss fixes folded (2026-12-13, stopped at the context cap)

Branch `merge/integration-1212d`. Merged: 766ea25d9 (page-in gate), 078ed9a45 (short page-in found and retried), 3fbee966c (travel hold, `kCloudedTravelHold` off). ts3fixes compiles; selftests recloud, saveguard, cloudedsliced, travelhold pass. savebarrier passed on 3fbee966c. NOT run in the game.
Decision (Rodney, 2026-12-13): no forced repro. `bugfix/short-pagein-repro-1213` is cancelled, do not merge it. Proof = offline tests, a static gap review, then the normal queues with the two forbidden log lines.

## Where the three meet [read in code]
1. Waiting is not short: `CbPageIn` returns at the gate, before the native load, `SgLoaded` and `SgPageInEnd`. The wait inside `CbClearEnsure` returns rc -7, which `SgLoaded` passes on and `CloudedSaveGuardCore.Partial` refuses.
2. A short lot holds a trip: its row stays (`ClRowEnds`, rc -23), so `SgOut()` lists it; `SgPageInEnd` adds an `sSgShort` entry. `ThWork` and `ThLeft` read both. `SgWait` lets a save load it at once, also after it was given up on. Only when the switch is on.
3. Row ends: gap found and fixed. When the page check threw, `SgLoaded` let the row end. Now the page's ids decide, a lost one is short.
   Limit, not changed: a born or save-load deferred row has no re-cloud census, so `SgLoaded` does not judge it. `CbFinish` judges it after script init; its row is gone by then, the first save is refused and a later one writes it (the existing rule). `saveguard-off` (harness) also lets a short row end.
4. The save ends: `kMaxPasses` 4, `SaveRetry` 10 s / 30 s over all passes, one last try per lot; the hold ends after 3 attempts without a new low. A stuck drop only makes page-ins answer false.

Second gap, fixed: a stuck drop stayed at the head of the sliced queue and held back every other lot and the background fill. After the 5 s report it leaves the queue (`RcDropStuck`); the scan asks again when the handle is gone. Before the report it can still hold the queue for up to 5 s.

## queue.ts changed: its mutant record is NOT valid any more
`NEVER_LOG` has two new lines (short page-in, stuck handle) with cases. Neither was run: a game queue was running. First thing when no game queue runs: `node tools/harness/queue.ts --self-check`, then its mutants.

## Left
1. Fixes from the independent reviewer (it reads 3fbee966c; the two fixes above are newer).
2. Registry: rows 9336-9339 are in docs/registry.md. `registry-reservations.json` of this branch has no 9336-9339; the main checkout has at least 9339, uncommitted. Use the repo's tool, do not touch the main checkout.
3. docs/51 entries (items in the two page-in handoffs), index, PLAN, fix ledger. travel-save-hold brought its own docs/51 and index lines.
4. Mutants again: CloudedSaveGuard.cs (two new markers, not run), CloudedSliced.cs, CloudedRecloud.cs, queue.ts.
5. Version above 0.36.353, native Steam and EA, ts3fixes (standard, -on, -homeskeep, -homes, -noauto), ts3agent; register, read back.
6. Full selftest at low priority, then the gate.

No run of this agent is alive.

## FIRST: findings of the independent review of 3fbee966c (NOT fixed)
Checked by reading the code, all hold. Line numbers are of 3fbee966c. Rule: every exception, timeout or early return ends as "not loaded, page kept, marked short, logged", never as loaded. Each fix needs a selftest or mutant that fails without it.
1. `CloudedBorn.cs` 1648-1672 (`CbPageIn`): native gave 0 / -21, then a throw in `CbKeptNote` / `CbKeepLiveRead` / `CbLedger` skips `SgLoaded`; the outer finally calls `Done` with that rc and the row ends as loaded. Proposed: `bool judged` set right after `SgLoaded`; in the outer finally, not judged and rc 0 or -21 becomes -99 before `Done`, and the short mark is set there too (the throw also skips `SgPageInEnd`). The same throws inside `CbClearEnsure` after its page-in lose the rc: there rc is still -7, so `Done` keeps the row, but no short mark is set.
2. `CloudedSaveGuard.cs` `SgLoaded`: after the verdict a throw in the counter, `ShortLine` or the log skips `return kRcShort`. Decide the return value first, put counter and line in their own try. The catch of the page check is fixed already in b05c60097; `SgValid` inside that catch can still throw: count that as short.
3. `CloudedRecloud.cs` 1781 (flush catch) and any throw in `RcSliceEnd` before `sRcLots[id] = rl2` (1855) leave no `RcLot`: no handle gate (1653), no count check. Make the entry before anything that can fail, or write it in the catch. Look at the other callers of `RcSliceEnd` too.
4. Travel hold (off): `CloudedTravelHold.cs` 63 takes every result but 11 as ok (`SbRunOnce` also answers kOtherError when a Sim-less NPC refuses the save); 100 lets the trip go when the caller cannot yield; 112 and 151 have no try around `ThHold`, so a throw drops the trip home or the town switch. Fix if small, else an open item that blocks turning it on.
More may follow in `docs/handoff/review-dataloss-1213.md` on `review/dataloss-1213`. The long selftest waits for its final report; version, registry and docs do not.

## Fail-open gaps closed (2026-12-13, static and offline only, no game run)
The four findings above are fixed; review M1 and M2 (`review-dataloss-1213.md`) are findings 1 and 2.
1. `CbPageIn` catches: until `SgLoaded` gave its verdict (`judged`) a throw turns 0 / -21 into -99 (`CloudedSaveGuardCore.Thrown`), the row stays, `SgPageInEnd` marks it. `CbClearEnsure` does the same for its own load. Callers now get false instead of the exception. After the row has ended the check is queued whatever throws.
2. `SgLoaded`: verdict first, counter and line in `SgShortLog` with their own try; unreadable ids count as short.
3. `RcDropThrew` at the three drop ends: entry, dropped ids, flush time, and the half-loaded mark when objects are left standing.
4. Travel hold: only the dry write counts as ok; a throw is a try without progress, then stuck. A caller that cannot yield gets one attempt. Trip home and edit town always go on. Any failed town-move save cancels the move (switch on). Switch still off.
Extra: a `CbFinish` that throws is judged by `SgFinishThrew`; before, its check was gone and no save ever asked.

### Born and save-load deferred rows (point 5) [read in code]: YES, exposed, not changed
A short load there is found in `CbFinish`, or at the write while the check waits. The row and its page are gone by then, so nothing can be loaded again. Written without a refusal:
- any such lot in a travel save, and in a town-move save while `kCloudedTravelHold` is off;
- a household or unknown-scope lot in every save (`CarryExempt`: logged only);
- a refill row (`SgJudge` skips it, its count is stale);
- a lot with no id list (deferred, or a born row whose mark is not its source) when an extra object hides the lost one: only counts are compared.
All others: the first normal save is refused, the next one writes the lot (`kCloudedSaveRefuseShort` off).
Not small: before script init most born page-ins are -21, so the count cannot judge, and the world mark was taken after init, so objects made by scripts would read as lost and healthy lots would stay out. It needs the page's or the save's own id list (native has `g_clDefIdV` for deferred rows, no icall; nothing read for born rows), a pre-init rule, native and managed selftests and a world run. Estimate 1 to 2 hours plus one run [inferred].

### Open
- A throw between the page write and the start of the drop (`RcHullsOut`, `RcDetach`, `CiResAdd`, the captures) still leaves a row without an `RcLot`; nothing is dropped yet then.
- The review's R1 to R5 (before release) are not touched. The new marks make R1 and R2 matter more: a half loaded lot refuses normal saves until it is in.
- Mutants: see the commit after this one, or run `gate-check.ts --run-mutants` for the three files with changed markers.
- docs/51, index, PLAN, ledger, version, build set and the full selftest are for the next agent, as planned.

### Short first loads are visible (2026-12-13, built, offline only)
No refusal, retry or other behaviour change. The household, travel and town-move cases already had a line with counts (`SgRefuse`); it was forbidden in no general rule.
- **Forbidden in every job** (`NEVER_LOG`, harness queue tool): `save-guard: lot=0x... lost=|objects=|unreadable` (play and write), `save-guard: ERROR lot=0x...` (half loaded, or a check threw), `recloud: ERROR short page-in not repaired`, `cloudedsaveload: ERROR ... written as their page` (lots out in a travel save), `save-barrier: native net fired`. `clouded: save kept paged` was already in it. These lines mean fewer objects than stored, so extra script-made objects cannot cause them [read in code].
- **REPORT with a count, never a FAIL**: new line `save-guard: not judged by id lot=0x... found=N stored=M row=refill|born|deferred`. Printed for every refill row (its stored count is stale) and for a born or deferred row with only counts that has an extra object or other classes. Healthy lots print it: scripts make objects the source does not count. Same count and same class census = nothing lost, no line. The prefix is not `save-guard: lot=` on purpose: healthy jobs forbid that one.
- `sv-save-refused` and `sv-save-refused-repeat` (the latter on bugfix/backlog-1212d and bugfix/save-refused-pattern-1213): their required lines hit no new rule, so they need no `neverLogControl`. The self-check has their lines as a case. This branch still has the old `cloudedsaveload: ERROR` rule in `sv-save-refused` of save-empty-lot-1212.json, which forbids the line the job requires; the narrow rule comes with 6339ca5bb.
- Not seen in a game log yet: the new line, and how many healthy lots print it.
- Limit: the report counts page-ins, so a refill row whose check still waits at a save is counted there and again at its check.

Waits for a moment without a game queue: `node tools/harness/queue.ts --self-check`, then `node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts`, then the dry runs. Never import queue.ts from a script: it runs its main part.

### The five "surviving" mutants (2026-12-13): stale markers, no survivor
The records say `not-found`: the code had changed, the marker's text no longer matched, so the mutant never ran. No test was missing, none is equivalent. Markers now match the code. The four in CloudedTravelHold and CloudedSaveGuardCore are killed; the one in CloudedSaveGuard has NOT run yet (next line).
- `CloudedTravelHold.cs`: "a hold that threw lets the trip go" (a marker over several lines, the file has CRLF; the line has its own comment now).
- `CloudedSaveGuardCore.cs`: "I/O error is no partial load", "fault is no partial load", "empty lot is a partial load" (`kRcShort` had joined the condition).
- `CloudedSaveGuard.cs`: "a short page-in counts as in" (the result is now decided in `int verdict`).

Runs: CloudedTravelHold 14/14, CloudedSaveGuardCore 40/40, CloudedSaveBarrier 14/14 killed. `CloudedSliced.cs` has no `// mutant:` markers; its mutants are in `tools/selftest/cloudedsliced/run.ts` (7/7 killed), so `--run-mutants` writes no record for it and the gate's mutation row may ask for one.
Next agent: version, build set, registry, docs/51, index, PLAN, ledger, full selftest, gate.
CloudedSaveGuard.cs: the run (about 113 mutants, 8 of them new) was stopped by a 550 s limit, no result and no record. The file was checked afterwards: no mutant left in it. Run it in the background without that limit; it also clears a journal the stopped run may have left:
`node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveGuard.cs --check "node tools/selftest/saveguard/run.ts"`
