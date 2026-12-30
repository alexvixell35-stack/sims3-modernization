# Save writes a lot empty while it is only our page (2026-12-12)

Status: cause read in the source and in the log of one run; fix built (compiles, not run in the game, gate not done; see "Fourth session"). This branch (`bugfix/save-paged-empty-1212`, from `merge/integration-1212d` a51a05941) holds this handoff and the harness rule only.

## Sequence (job sv-core-saveload, ts3native 0.36.348-int1212c, 2026-12-12 22:45-23:00 PHT; ts3native.log line numbers)

1. Vacant home 0x6C11001CBF267060 (82 objects) is in the drop step of a sliced re-cloud when the player saves.
2. Pass 1 of the barrier: `SbPass` calls `RcSliceFlushAny`, which finishes the drop (4424 `flushed-by=save`). The lot now exists only as our page.
3. `RecloudSavePageIn` calls `CbPageIn`, which refuses: `RecloudCore.kFlushSettleUs` = 1 s after a flush (wait added in 69b170f33, 2026-12-07). Lines 4432 `pagein-after-flush ... why=save deferred`, 4434 `recloud save page-in ... objects=0 ... rc-fail`.
4. Pass 2, still inside that second: refused again (4450). `RecloudSavePageIn` returns `n - sRcLots.Count` = 0, so `SbPass` reports no work and the barrier counts as settled (4522 `save-barrier: passes=2 ms=328.9 ... r=0`).
5. `CslSaveRefuse` asks only `CslDeferCount()` (save-load deferred lots, `CL_SLDEF`). A `CL_PAGED` lot is not in that count, so EA writes the file.
6. Native `ClManifestWrite` only logs it (4511 `clouded: save kept paged lot=0x6C11001CBF267060 gen=1 (page-in before save did not run)`). The triage found the lot empty in the `.nhd`.

The reload in the same job filled the lot from our page (5611, `census=equal`, 82 of 82). So the objects are lost when the page is missing or our mod is off, which a save must never depend on.

## Proof

Local only, git-ignored, never commit: `game-copy/evidence-save-empty-lot-1212/` (save, logs, and in `page-f87501f63f20c7d0/` the page, its `.hdr` and the born manifest, sha256 equal to the originals). The page header names the lot, gen 1, 82 objects, census fe044d97, the same census as the log. `cleanup.ts` does not delete in that folder.

## Fix idea (not built, not proven)

- `CslPageInDeferred`: the retry loop (50 ms steps, `kSaveRetryMs` 10 s) also covers lots with a `CL_PAGED` row, except carried lots. It returns early when `CslDeferCount()` is 0, so that check has to change too.
- `CslSaveRefuse`: count those lots too; a normal save is refused (11, EA keeps the old file) while one is out.
- `SbPass`: not settled while such a lot is out.
- `EndLoadHook`: no `DeferLoadNow` when a hold already exists.
- Last guard in the wrapped write delegate of `SbRunOnce`: for each paged lot compare `CloudedIc.LotCount` with the page census; lower = refuse.
- A travel save cannot be refused and has no retry today: it must write the lot from its page.
- Check `CL_SAME` lots: `ClSaveRow` turns them into plain born rows at the manifest write, so they log no line; decide whether they belong to this rule.
- docs/370 (the "keeps its page" and §86 "objects beside" parts) still describes saving a lot as its page as accepted. That conflicts with this rule; update it with the fix.

Class: any refused page-in of a paged lot, not only the 1 s wait: a throw (`RcSavePageInLot` only logs it), native -7, and the native-event deferral (`NevDeferPageIn`).

## Harness rule (on this branch)

There was no global list of forbidden lines, only `logForbid` per job. New: `NEVER_LOG` in `tools/harness/queue.ts`, checked at the end of every job next to `logForbid`; `clouded: save kept paged` fails the job. The self-check covers a hit, neighbour lines, an empty log, that `clouded.cpp` still logs the text, and that the job end calls the rule. Jobs that save with "objects beside" (§86) will now fail too; that is intended until the fix decides otherwise.

## Published builds (real assets downloaded and read, 2026-12-12)

| Build | Read from the files | Result |
|---|---|---|
| v0.3.4 Steam and EA 1.69 | package `kCloudedBorn=False`, `kCloudedRecloud=False`, every other `kClouded*` False; ini `[Clouded] Born=0`; code present, `pagein-after-flush` text not in the DLL | not affected as shipped |
| v0.3.0 to v0.3.3, Steam and EA | no clouding tunable, DLL code or ini section | not affected |
| 13 experimental builds, v0.3.2-exp.20261121 to v0.3.3-exp.20261203 | same | not affected |
| draft handover kits of 2026-11-20 | same | not affected |
| EA 1.69 1208z test asi + ini (private dev repo, 2026-12-11) | ini `Born=1`; no package in the release | not a player build; package switches not checkable from it. The local Steam 1208z package has Born and Recloud True and the wait |
| v0.3.5 candidate | no tag, release, branch or registered build found | not checkable |

Public `main` (565f378b1) has the clouding switches off in source. Not checked: v0.2.12 and older and the two test pre-releases of 2026-11-18 (all older than the clouding code of 2026-12-04), CI artifacts, and kits sent outside GitHub.

## Fix state (WIP, 2026-12-12, stopped at the context cap)

The 1 s wait protects EA's deferred script destroy: native ids free at once, the script handle is queued and emptied only by the script tick (`0xD80BC0`), so frames end it, not wall time. A bind before that makes the loader destroy the new objects and still return success [verified in the disassembly by the RE agent; that it caused the 0 of 726: inferred]. Not in docs/51 yet.

Built (`CloudedSaveBarrier.cs`, `CloudedSaveGuardCore.cs`, `CloudedSaveLoad.cs`, `CloudedBorn.cs`, `CloudedCore.cs`):
- `SgOut`: every row not carried that is deferred, a page, or born (complete mode). Used by the settle, the retry and `CslSaveRefuse`. Carried lots are no longer counted (they were: a carry save would have been refused).
- `SgRetry`: last step of each pass, with frames; 10 s normal, 30 s travel. A settle pass that throws runs again.
- `SgRefuse`: live count under the source count right before the write, counter 9333. Household / unknown scope and travel only log.
- `CbPageIn`: rc -21 with the row kept (0 objects) is a failure now. `EndLoadHook`: no load-now while a hold exists.
- Harness ops `saveguard-off` (control), `saveguard-fail` (forced refusal), `saveguard-on`; each save logs `save-guard: TEST MODE`. The repro can hold the drop with the existing `recloud-quithold`.

Open, in this order:
1. Check that the PatchCounters array covers slots 9333-9334.
2. A partial load (rc -21, some objects) removes the row: only `SgRefuse` catches it. Gate the page-in on every dropped id having no proxy (`Simulator.GetProxy` null).
3. Outside a script task `Sleep(0)` throws and the retry only burns its 10 s; refuse at once there.
4. Travel: EA never reads the result, so it cannot be refused. There is no carry path for a page (carry needs the held save reader). If the 30 s retry fails, the lot is written empty and only our page holds it (counter 9334, log line).
5. No selftest or mutants for `CloudedSaveGuardCore` and the new wiring yet; no repros, queue, dry run or audit; no build registered; selftest-all and gate-check not run.
6. docs/370 (section 10.2, line 3847, section 86), the code comment at the §86 branch of `RcSavePageInOne`, the fix ledger and docs/index still describe the old rule. `PagedSaveCensus` is now reached only by a travel save.
7. Class list not done; seen so far: page-in throw, native -7, native-event deferral, flush wait, 0-object load: all covered by `SgOut`. A lot that stays -7 for good now blocks every normal save.
8. Over 60 logs the finished check read fewer objects than the source in 2 of 2911 page-ins (14/15, 50/52): those saves would be refused once.
9. `kCloudedSaveComplete` off (default on) still writes born lots empty; decide.

## Second session (2026-12-12, stopped by the context hook; notes only, no code changed)

Decided: `kCloudedSaveComplete` is on in every release; off is a test mode with a loud log line at load, no other rule. A Fable review and the design for the travel save (open 4) and the lot stuck at -7 (open 7) come from the Lenovo: do not build those here.

**Open 1, done, nothing to fix [verified].** `PatchCounters()` allocates `kCounterSlots` = 10000 (`Fixes.cs:2010`), so 9333-9334 are inside. `docs/registry.md` has the row, the shared reservation file has `fixes-9333`, `registry.ts check` reports 0 problems. `counter-slots.ts` prints 13 flags; the four I saw are old master overlaps (HEAD against origin/main), the other nine were not read.

**Open 8, the low page-ins.** Counted again over the logs under `probe-out` and the worktrees, identical lines once: 1660 finished born page-ins, 244 below the source count; 465 re-cloud page-ins, 0 below. This is not the "2 of 2911" above, which I could not reproduce. Of 195 `why=savecomplete` page-ins 19 are low. Groups:
- The two named cases lost nothing [verified in the logs]: 0xF5900032D8AD2250 14/15 (BP, `bp-treedrop-b-clouded-0829`, line 6166) and 0x08F3003CEC427C40 50/52 (AP, `ap-clouded-holdersr2-2052`, line 5626). Both say census equal, worth equal, `diff none`, `identity-equal`, and the fingerprint line counts 15/15 and 52/52. The shortfall equals `hidden=` in the `kept` line (1 and 2). Cause [inferred]: the hidden native objects are the WeatherStone's effects, taken off once as effects and once as hidden. df912151a (2026-12-11, ledger N rows by id) tests the effect first, so the double subtraction should be gone; not run.
- `missing TreeFirSmall` / `TreePalmDate` (68/69, 98/99): a save-time tree merge while the check waited (`treedrop: merge` line names the removed id). `CbPageInTreeMerged` (306d72858) handles it in newer builds.
- `missing RabbitHoleDoorJig...`, builds 1208v to 1208y: the doors were really gone. The guard should refuse these.
- `missing MovieSetPiece` 97/98, still seen in 1208z, 1208zf and int1212b: EA seems to replace the piece, and the replacement is a kept object and not counted (docs/370 §220.4, `movieset-unpaired`). This one would be a false refusal. I was about to read those lines when the hook stopped me.
- `diff none`, short by 1, hidden 0 (6 times, builds 1208j, 1208k, 1208p; for example 0xF590002AA5C9BB80 55/56): not explained.
- int1212c: 0 low of 37, one of them in a save. Small sample.

**The check compares two different things [verified in the source].** `SgRefuse` compares `CloudedIc.LotCount`, the raw native vector (effects, Sims, kept spawns, world-builder objects), with `k.N`, which for a born lot is the mark count without those. The raw count was 18 against 15 and 55 against 52 right after the load of the two cases, so the guard as built would probably not refuse them, but three lost objects would be hidden too. Proposal, not built:
- `CbFinish` hands the guard its own adjusted `count` (the formula of the mark), `RcFinish` its `nowRaw.Count` against `r.Census.Count`. Refuse when that is lower.
- Between the finish and the write, refuse when the raw count falls under the smaller of the source count and the raw count at the finish.
- A lot whose check is still pending at the write has no finished count: compute it there, never skip it.
- A kept object of the same class as a missing one counts as present (the MovieSetPiece case), after its log lines are read.

**Release check (decision above), not built.** `tools/release-defaults-check.ts` only checks that what was on in the previous release stays on, and v0.3.4 shipped with clouding off, so it would miss `kCloudedSaveComplete` off. `savecomplete/run.ts` pins the source default and the tuning template, not the built package. Suggested: a pinned tuning key next to `PINNED`, checked against master and the package to publish, with self-check cases; and the load line when `cloudedborn` is on and the switch is off.

**Mutant to repair:** in `householdexempt/run.ts`, "save barrier: unknown count saved" now replaces with `return leftDeferred > 0;`, which also drops the travel rule, so it can die for the wrong reason. Use `return !travel && leftDeferred > 0;`.

**Not started:** open 2, 3, 5, 6; the household reason for the log-only rule; the four repros and `save-empty-lot-1212.json`; docs/370 §86, index, PLAN and fix ledger. No selftest was run in this session and the files of the last commit have none of their own yet.

Next: guard comparison, then its selftest with mutants, then the queue.

## Third session (2026-12-12, stopped by the context hook)

Built: the mutant repair above; the release check (`PINNED_TUNING` in `tools/release-defaults-check.ts`, called on the built package by `publish-public.ts release`; a missing key fails too). **Not built:** the guard comparison, its selftest, the load line, any C# change.

**Guard design, checked against the source, ready to build.** Rule: an object of the source is lost when its id is not in the lot's native vector, `Objects.IsValid` is false for it, and no object of the same class with an id new to the source is on the lot. Judge it once, when the save's page-in check finishes; what leaves later never refuses.

- Hook points: `CbFinish` after `CbPageInMovieSetPaired`, and `RcFinish` right after the `HsSkip` removal (before `FpoKillAfterPageIn`), both only while `sSaveBarrier`. A check still in `sCbChecks` at the write is judged there. Replace `sSgWants` by lot -> lost ids; skip `kFlagRefill`.
- Source ids: re-cloud = `r.Census` lines ("ID16:class"), without the "FX" lines (remade under new ids). Reloaded re-cloud row = `sRcSaved[id]`. Born = `sCbMarkIds` + `sCbMarkClasses`, but only when `CloudedCore.ClassCensus(markClasses) == k.C`: otherwise the mark is not this row's source (a save-load deferred lot, `CslStage` stages `st.Count` / `st.Census`).
- Live side = `RcCensus(id, ids)`: ids for the vector, lines for the classes. It includes kept objects, so a replaced MovieSetPiece or a dropped twin finds its replacement.
- Only when something is lost: take out `CbTreeMergedIds` hits and the `markDrop` ids of `CbStationsNow` (when it returns non-null).
- No source ids (deferred lot): `CbStateMk(...).Count < k.N`, the same formula as the stage, plus kept MovieSetPieces not already paired. A count can still hide a loss behind an extra object there; the ids exist only in native (`g_clDefIdV`, no icall).
- Native-only objects have no ids in the mark, only keys (`sCbMarkNoScript` against `st.NoScript`).
- Household / unknown scope (`CarryExempt`) only logs: the player can change that lot himself, so a missing object may be his own doing and a refusal would stop his saving. Travel only logs: EA ignores the result.

Open: a refusal holds for one save only. The next save has no page-in to judge, so it writes the short lot. Decide whether a lost lot stays refused.

Selftest plan: put the Sg block between `// >>> save guard` and `// <<<` and compile it with stubs, so SgOut / SgRetry / SgRefuse are run and not only matched by text. Markers are `// mutant: ["name","from","to"]` lines in the file, run with `gate-check.ts --run-mutants <file> --check "<cmd>"`.

## Fourth session (2026-12-12): the guard is built

Built and compiled, **not run in the game**: `CloudedSaveGuard.cs` (moved out of `CloudedSaveBarrier.cs`), `CloudedSaveGuardCore.cs`, hook points in `CbFinish` and `RcFinish`, the load line in `CbWorldLoaded`. Log: `save-guard: lot=0x.. lost=N source=M first ID16:class,..` (by ids) or `objects=N source=M` (deferred lot, by count). Selftest `saveguard` runs both files on a model world (56 checks; mutants 19/19 and 31/31 killed); `householdexempt` green with 87/87 mutants.

Refusal (since fix2, 2026-12-13): `[Tunable] kCloudedSaveRefuseShort`. `False` (release): a short lot refuses the first normal save only; later saves write it, log it and count it (9333). `True` (test builds, `build-fixes.ts --on kCloudedSaveRefuseShort`): it refuses **every** normal save until it is whole or the world quits. The value is logged at world load (`save-guard: kCloudedSaveRefuseShort=`). The setting covers short lots only; a lot that is still out is always refused.

Differences from the design:
- No separate file part with markers: the guard is its own file, so the selftest compiles it whole.
- One new object replaces one lost object, not every lost object of its class.
- "One new page-in attempt before each refusal" exists only for lots that are out (`SgRetry`, up to 10 s). A short lot is already in and its page is used up, so the guard looks at the lot again instead. The player can save again only if the lost objects are replaced or the world is reloaded.
- The re-cloud census of the last save is read from the copy taken before `RcSaveBegin` clears it (`sSgSaved`).
- A lot that cannot be read at the write is refused (unknown counts as out).

Open:
- False refusals now last. Not excluded: a Sim uses something up (food) between page-in and check; a native-only object without an owner that a page-in does not make again (`<no script>` line); a player bulldozes a short lot he does not own. The first game run must show no `save-guard: lot=` line on healthy saves.
- Gate not done: no game run, full `selftest-all`, build registration, queue and PLAN.md are still to do. Not folded into an integration branch.
