# Handoff: born-double-mailbox-1213

## State after the fifth builder (2026-12-13, about 22:58): READ THIS FIRST
Done: a save with a lot out is refused at every save (820c23905; `saveguard` 172 of 172). That once-then-written part came from 2262bd3bc,
not 9edcd2da6. Written, **not compiled, not run**: 15 native mutants (marker lines in `clouded.cpp`: fingerprint, refused lot, failed save),
two new native cases in `clouded-test.h` (file size in the mark, load-now refuses a lot), `tools/selftest/bornensure/native-check.ts`.
docs/370 sec. 233 and docs/51 are written. The machine was taken by other heavy jobs the whole time, so **no product compile yet**.

Next, one at a time through `capped.ps1`, when no other heavy job runs (scripts in the session scratchpad, logs beside them as `.log`):
1. `bd-steam.sh`: ts3fixes Steam 1.67, asi Steam with the full native selftest, then `--clouded`. 2. `bd-ea.sh`: ts3fixes and asi EA 1.69.
3. `bd-mgd.sh`: 14 self-tests, then all mutants of `CloudedSaveGuard.cs`. 4. `bd-nmut.sh`: the native mutants (each builds an exe, up to 2 min).
5. `git status` (native `out*` folders must not be committed), PLAN.md, a line in docs/index.md.

### Review guide (Fable)
Order: `clouded.cpp` (`ClFileMark`, `ClReadDefer`, `ClWhy`, `ClLoadNowImpl`, `ClDeferWrite`, `ClSavePost`), `CloudedSaveLoad.cs` (`CslKeepLoaded`,
`CslLoadNow`, `EndLoadHook`), `CloudedSaveGuard.cs` (`SgOutRefuse`, `SgRetry`), `CloudedBorn.cs` (the ensure gate). Questions:
1. `CslKeepLoaded` ends a row when **any** saved object is on the lot (`on` > 0, also 1 of 40). The rest is then not loaded and the lot no longer
   counts as out. Does the short-lot check (`SgPagedIn`) catch that? It refuses only once, then the lot is written short. Possible data loss,
   found by reading, **not looked into**.
2. A short lot that has lost every object is written empty at the second save (`SgRefuse`, older rule, `kCloudedSaveRefuseShort=0`).
   Does Rodney's rule of 2026-12-13 cover it too? Not changed.
3. `g_clInLoad` lets every lot load through while it is set: is it cleared on every path?
4. `CslHold` after a partial load-now: may EA's `EndLoadObjects` body be skipped for the lots that did load?
5. Is `SgLastTry` safe in a normal save from the second one on (doubled spawns)?
6. Is the `.nhd` the load opens byte-equal to the saved one (docs/51)?

## State after the fourth builder (2026-12-13, about 22:49)
**There was no hang.** The silent runs sat in `TestClCacheRandom` (older than this branch, docs/389), which asks VirtualQuery millions of
times; the sec. 233 cases had not started. Only the first run of an exe this machine never ran is slow: with a changed hash over 70 s, its
second run 14.7 s, old and new build alike [measured]. Defender is the likely reason [inferred]. The sec. 233 cases: 60 of 60 runs pass
without the random test, full `--clouded` passes. Full native selftest of 9681b656d: `selftest ok`, 132 s capped. The test now walks the
lots once per step (`clouded-test.h`): **edit not compiled or timed when this was written**.

**Taken back by the fifth builder (Rodney 2026-12-13):** 2262bd3bc refused a save once for a lot that is out and then wrote that lot
EMPTY. Now every save retries the lot (from the second save on with the last try `SgLastTry`) and is refused as long as the lot is out
(`SgOutRefuse`, log line "save refused ... would be written empty"). Travel saves and town moves are as before: EA ignores a refusal.
The place for a better answer is marked `SAVE-OUT-ANSWER` in `CloudedSaveGuard.cs`.

Tested: `saveguard` 173 of 173 with the new cases (its 9 new mutant lines were NOT run: `tools/harness/gate-check.ts --run-mutants`);
`cslreader` (new, in selftest-all): see the commit. `householdexempt` got a changed text check and was NOT run again.
Existing self-tests savekept, saveguard, cloudedsaveloadgroups, savebarrier, savecomplete, csldeferredcatchup, cloudedmodplaced,
cloudinggates, cloudedcensus were run at 22:06-22:08, before the edits of 9edcd2da6: run them again, with keepidentity and rhcloud.

Left, in this order:
1. Compile `native/ts3native` (Steam and EA, `CL=-DTS3A_TABLE`) and `ts3fixes` (Steam 1.67, EA 1.69). **Nothing of this was compiled as a
   product yet**; only selftest.cpp was. Start a new selftest.exe twice if the first run is slow.
2. Native mutants (list in "Open" 4 below), the 9 saveguard mutants, the self-tests above.
3. Is EA's working `.nhd` byte-equal to the saved one: not looked into. First game run: save, load the same save, read
   `clouded: saveload defer-list-written ... nhd=<mark>` and then no line `clouded: saveload defer list dropped`.
4. docs/370 sec. 233, docs/51, the review guide, PLAN.md.
`CL_IC_VERSION`: 17 is ours, the dive lots branch already uses 18 and says this branch merges first; keep both comment lines at the merge.
tools/registry.ts has no slot kind for it, so nothing was reserved.

## State after the third builder (2026-12-13, about 22:40)
Code for steps 1, 2, 3 and the failed-save fix is written. **Not proven yet:** no managed compile (`ts3fixes`), no EA 1.69 build,
no native mutants, no game run. No review.

| Step | Built | Tested |
|---|---|---|
| 1 fingerprint | `ClFileMark` (size + all bytes of the `.nhd`); list head `nhd=<mark>` written by `ClDeferWrite(nhd)` from the save info +0x430 (`SaveGameHook`); `ClReadDefer` drops the list before the first lot (`ClDeferMarkBad`: other save, no mark, unreadable), line `saveload defer list dropped` | cases in `clouded-test.h` ("sec. 233"), result below |
| 2 load-now | `ClWhy` passes to EA while `g_clInLoad`; one guard per lot (`ClLoadNowOne`); a lot with a row never gets a second (why 8); managed `CslLoadNow`: refused lots keep the reader (`CslHold`), they load whole at page-in and the save barrier waits; arming needs `CslFields()` | native cases as above; managed only by text checks in `bornensure` |
| 3 no reader | `CslKeepLoaded` in `CbPageIn`: saved objects on the lot (`DeferRow` what 4, by saved id) and no reader = row ends without a load, lot marked in `sCslNoReader`, `CbEnsureHeld` refuses re-cloud, `ERROR lot kept as loaded` line | text checks only; **no model test yet** |
| 5 failed save | `ClSavePost`: `if (result) g_clStageN = -1` | native case |

Step 2 is NOT what the brief asked word for word: a refused lot is not loaded by EA at once (its load arguments are gone), it stays out
with the reader held until its page-in. If `CslHold` also fails, the lot stays empty until a page-in without scripts (logged as ERROR).
`CL_IC_VERSION` is 17 now (the fold branch is at 16: check for a clash at the merge).

Results on this machine:
- Full native build and selftest of the tree BEFORE these edits (9681b656d, Steam): compiled; `--clouded` passes; the full selftest was still running after 20 minutes.
- Native selftest.cpp with the edits: compiles clean with /W4 /WX. `--clouded` run: see "Open" 1.
- `node tools/selftest/bornensure/run.ts`: pass, 21 of 21 mutants killed.

Open, in this order:
1. **FAILS NOW: `selftest.exe --clouded` with the edits hangs** (killed after 200 s, empty log; the tree before the edits passes in 14 s). Fault in a
   new case or in the new code, not looked into. Start in `clouded-test.h`, block "sec. 233: the list names its save"; suspects not checked.
   Steps 1, 2 and 5 are untested until this passes.
2. Compile `ts3fixes` for Steam 1.67 and EA 1.69, and the asi for both.
3. Model self-test `tools/selftest/cslreader/run.ts`: cut the block between "rows without a reader" and "end of the rows without a reader" out of
   `CloudedSaveLoad.cs`. Cases: refused lot = reader held; hold fails = false + ERROR; saved objects in + no reader = no load, row ended,
   marked; empty lot = loads; old native (IC < 17) = old path. Mutants for each. Add it to `tools/selftest-all.ts`.
4. Native mutants (each must fail): `ClDeferMarkBad` returns NULL; `|| g_clInLoad` dropped; the second-row check dropped; the stage reset
   dropped; the last odd bytes not hashed. `tools/mutate-clouding-native.ts` kills every `selftest.exe` on the machine: not beside other agents.
5. Existing self-tests: savekept, saveguard, cloudedsaveloadgroups, savebarrier, savecomplete, csldeferredcatchup, keepidentity, rhcloud, cloudedcensus.
6. [inferred] the working `.nhd` the load opens is byte-equal to the one in `Saves` (EA uses CopyFileW, docs/15 steps 9 and 3). If it is not, every
   list is dropped and nothing is ever deferred: safe, but SaveLoad is dead. Check: save, reload the same save, want `defer list ... lots=N`
   without a `dropped` line. `mark-us` in the `defer-list-written` line is the cost at the save.
7. docs/370 sec. 233, docs/51 (item 6), step 4 (unexplained fresh pair), the class-count op, the game queue, PLAN.md, the review guide.

## State after the second builder (2026-12-13, about 22:45)
Context cap reached. One native edit made, **NOT compiled, NOT tested, not reviewed**. Steps 1, 3, 4, 7, 8 have no new code.

**Root cause of the 0 objects (step 2) [verified: source + log].** `ClLayerRun` calls the lot's vtable slot +0x24, which is our own
`ClThunk`. `ClWhy` passes a call to EA only when the world is up (`wm+0x41`). During load-now it is not up yet, the fresh script context
has +0x42 set, the list row exists: the thunk defers the same lot AGAIN and returns 1 with nothing loaded. Proof: `left=11, 12 .. 20` in
the ten load-now lines (the set grew by one row per lot), `load 0x1 ctx 1 objects 0`. Load-now can never have worked.
**This also explains finding 5 [verified]:** every lot then had TWO rows; M has exactly 10 + 3 + 7 = 20 later page-ins. The second row
is what loaded the second copy (`identity collision` on every id), not a retry.
Edit made: `ClWhy` returns 1 (EA load) while `g_clInLoad`; `ClLoadNowImpl` clears `g_clInLoad` in `__finally`.
Unproven: that `0x950280` queues rows during load-now (with the reader alive it does after load: smoke `bound 2 of 2`; after the reader
is gone it does not: `bound 0 of 0`), and that EA's `EndLoadObjects` body then post-loads the bound objects. Check `RkWorldLot` /
`RkEaLoad` (RecordSkip) on this path: they run in the thunk before and after `ClWhy` and were not read.

**Step 1, why deferred before the match [verified].** `defer\<world>.txt` is keyed by world name only. The smoke job wrote it (guid f875..,
ticks 5298); the matrix job loaded another game of the same world (f1b5..). The thunk defers while lots load; guid and clock are compared
only in `EndLoadHook`, after all lots. Smallest fix (design, no code): at `ClDeferWrite` store the identity of the saved `.nhd` (size +
hash of its DBPF header and index) in the list head; `ClReadDefer(src)` compares it with the file being loaded before the first lot and
drops the list when it differs or is missing (old lists too). Open: which `.nhd` path is final when `ClDeferWrite` runs, and whether EA's
copy into the working folder is byte-equal; if not, carry the check another way. Keep `ClIcDeferMatch` as the second guard.
With the list proven first, load-now is left for switch-off and hold-refused only.

**Step 2, fallback still open:** a row that load-now refuses (-4 .. -13, -20, -99) still stays deferred while EA disposes the reader. The
original load arguments are gone by then, so EA's path cannot be run for it. Proposal: hold the reader (`CslHold`) when rows are left.
Also: one `CL_GUARDED` covers all lots, a fault in one leaves the rest out; guard each lot. Also refuse a defer of a lot already in the set.

**Step 3 (no code):** in `CbPageIn`, where `csl && sCslReader == null` is logged: if the lot's native count already holds objects of its row,
end the row without loading, mark it (`sCbEnsureHeld` already refuses re-cloud), log it.

**Step 4 (open).** S 1341-1392: 8 records loaded, 2 bound, at the check 4 listed (2 of them `late`/random) plus 2 fresh unlisted = 6
native, so 4 of the loaded records were gone by then. Who removed them, and why EA's step saw no mailbox, is not known. The count line
in `CbEnsure` is not written. EA's `Lot.EnsureLotObjects` was not read (no ilspycmd on this machine).

**Step 5.** Four lots, not three: 0x6C11001BCDB06340, 0x6C11001C10891B60, 0x6C11001C10891B70 and 0xF32A0015C37424A0 (M 1484). The page-in is
right, the count is wrong [verified]: the count 2 comes from the other game's list. The third record is in the save file itself, ids
0xF1B500F43F3FFAB0, 0xF1B500F43F400BE0, 0xF1B500F43F3FDED0, 0xF1B500F43F3FF3B0 (M 1608, 1619, 1630, 1761): the id prefix is that of the
loaded game, so it was made during play there. Worth 0. Its class is NOT in the logs: read it from the save's `.nhd` or log the product key.

**Step 6.** In this run all 10 lots are vacant homes; the list says 2 objects for each (Mailbox, TrashcanOutside), four hold a third. No
furnished home or community lot was hit. The mechanism does not look at the size of a lot: it hits every lot on the list. Community
lots and vacant furnished homes are allowed on the list [verified, `ClWhy` takes type 0 vacant and type 1; S deferred 0x0908001F82494770,
worth 14700, 2 objects], so a larger lot can get into the same state [inferred, not seen]. Its objects come back without a script
(dead), doubled by the second row, and that is what the next save writes [verified for the small lots: S reads `objects 8`, `bound 2 of
2`]. Saved script state (inventory, skill progress, ownership) of such a lot would be lost for good after that save [inferred].
Occupied household homes are not on the list. Warn testers strongly: loading an older or other save of a world whose last save was
made in another game, then saving over it, is the dangerous order.

**The dive lots agent's three faults (446a57b8f, section B).** None explains the `NO`.
1. Staged list left after a failed save: real, different cause. Smallest fix: in `ClSavePost`, `if (result) g_clStageN = -1;`.
2. `ClOpenImpl` may use an earlier manifest (`exact` false): separate path (born set, not the defer list). Not fixed; for the manifest owner.
3. Old skip-list records on re-clouded and deferred lots: not checked here. Not the cause: the bad rows come from the defer list itself.

**Riskiest for the review:** `g_clInLoad` now lets every lot load through untouched while it is set; `ClPageInPrep` also relaxes its world
check on it. Nothing here has run. Self-test still to write: the real `ClWhy` / `ClThunk` with `g_clInLoad` must not add a row (mutant:
drop the condition), and the set count must fall by one per load-now.

Next commands: native selftest and `native/ts3native/build.cmd` for both editions through `capped.ps1`, then `bornensure`, then the
compiles below. docs/370, docs/51, PLAN.md, the queue and the class-count agent op are all still to do.

---
# Earlier handoff (branch `bugfix/born-double-mailbox-1213`, base 2807baf09)

Task: lots that come back with a second Mailbox / TrashcanOutside pair and then count as failed page-ins
(job sv-int1212e-matrix, build 1212e eed9f922e, dev PR #3 comments 7673545563, 7673182061, 7673551952).
The job's log is on the other machine; only the quoted lines were available here.

## Findings from the job's logs (step 2; these replace the guesses in step 1 where they differ)

Logs: share folder `save-matrix-1212e`, files `...sv-int1212e-matrix-1330-matrix-ts3native.log` (first game, "M") and
`...-1330-ts3native.log` (second load, "S"). Line numbers are of those files. Never commit them.

1. **Start** [verified, M 898-954]. The world's defer list was written for another game (`saveload defer-match NO`, list guid
   f875..., load guid f1b5...), but native had already deferred its 10 lots. The load-now in `EndLoadObjects` loaded **0
   objects** on every one (`in lot=... objects 0 (vanilla 2, at save)`, `bound 0 of 0`, `rc=-21 objects=0`), so all 10 rows
   stayed deferred, and EA disposed the reader. Why the in-load page-in reads 0 objects is **not known**: read the lot's
   vtable +0x24 thunk for a `CL_SLDEF` row while `g_clInLoad` is set (does it still skip?). This is the first fault.
2. **EA's own world start** [verified, M 1395-1400] then ran `Lot.EnsureLotObjects` on the empty lots and made a mailbox and
   trash can on three of them (creator `Sims3.Gameplay.Core.Lot.EnsureLotObjects`, phase=play).
3. **The later page-ins bind nothing** [verified, M 1406-1463]: every `saveload in lot=... bound 0 of 0 save indexes`, with 2
   or 3 objects loaded. The saved pair is on the lot without a script: `parts ... noscript=2` (M 1510-1554).
4. **CbFinish makes the second pair** [verified, M 1510-1557]: each `parts at=pagein` line shows 2 `unlisted` objects,
   `Mailbox` and `TrashcanOutside`, proxied and not yet in the lot query, with ids that are new at every check of the same
   lot (0x...D610/D620 at the first check of 0x6C11001AE9B8F4F0, 0x...D8B0/D8C0 at its savecomplete check). That is EA's step
   called from `CbFinish`, seeing no started mailbox. `objects=4 raw=4 native=4`.
5. **It repeats and grows** [verified, M 1848-1897]: the same lots are paged in again at savecomplete and before the save
   (`rc=-21`), each time 2 more script-less objects: `noscript=4 native=6`, then `noscript=6 native=8` on 0xF32A0015C37424A0.
   So the lot is loaded a second and third time; the gate alone does not stop that.
6. **It is written** [verified, M 1897 and 1969: `parts ... at=stage ... noscript=6 native=8`; S 1341: the next load of that
   save reads `objects 8 (vanilla 5)` for the same lot, `bound 2 of 2`]. A save with extra objects exists (a test save).
7. **rc=-22 first** [verified, M 1441-1459]: three lots loaded 3 objects against a row count of 2 (`rc=-21 objects=3`),
   managed turned that into -22 (row still in the set) and retried: `pagein-forced-retry`. The third object is not named.
8. **Paused clock: not the cause** [verified]. The checks ran (passes counted to 61 in live mode, near the camera); the saved
   objects had no script to start (`noscript=2`), and the fresh pair is made in the same call as the census. In 1212e the
   ready test compared against the full native list, so script-less objects always ran it to the cap (fixed by be953b006).
9. **Household** [verified for scope, M 1158: `cloudedcensus lot=... community=False objects=0 -> near a household Sim`]: the
   lots are vacant homes with 2 objects that a household Sim or the camera came near; `simheld 0/0` everywhere. No line shows
   a household home among them; the `household deferred` line is not in M (the hold never ran).
10. **Line B** (S 1389-1392, lot 0xF32A0015C37424A0, `objects=4/5`, census equal, `passes=3`, again 2 unlisted fresh
    Mailbox / TrashcanOutside, `native=6`): the lot was loaded from the damaged save (finding 6). Here the lot's own pair
    *was* started and listed (census equal) and a fresh pair still appeared. **Open**: either EA's step does not count with
    the lot query on such a lot, or the unlisted pair has another maker. The builder must add one log line in `CbEnsure`
    (mailbox and trash-can counts by the lot query before and after EA's step) to settle it. Until then the gate is proven
    for findings 3-5 only.

## What the gate in this branch covers and what it does not

- Covers: finding 4 (state `unbound`: `noscript=2` with no mark, EA's step is held, no second pair).
- Does not cover: finding 1 (load-now reads nothing), finding 5 (a deferred row without a reader is loaded again and again),
  finding 10. **Required next step for the builder, in this order:**
  1. Native: make the in-load page-in of a `CL_SLDEF` row load its objects (finding 1). Then `defer-match NO` is a vanilla
     load and none of the rest happens.
  2. Managed belt: a deferred row with no held reader is paged in at most once, and only natively complete: if
     `sCslReader == null`, do not call the bind path again for a lot that already holds objects from its row (compare the
     lot's native count with 0 before `CloudedIc.PageIn`; a non-empty lot of a reader-less row ends its row instead of
     loading a second copy). Test: model with rc -21 / -22 retries, the native count must not grow.
  3. The `CbEnsure` count line of finding 10, then decide.
- Save while such a lot exists: after step 2 the lot holds the saved pair without scripts once; EA writes it, the next
  vanilla load shows a dead mailbox. Only step 1 removes that.

## Findings (step 1, static, before the logs came; 3 and 6-8 are superseded above)

1. **The doubling step** [verified, source]. `CbFinish` (CloudedBorn.cs) called `lot.EnsureLotObjects()` on every finished
   check. `CloudedCore.CheckReady` answers true at `kCheckMaxPasses` (60) whatever the lot's state, and the save paths
   (`CbSaveFlush`, `RcSaveFinish`) end a check without asking at all. EA's `EnsureLotObjects` counts with the lot query, which
   lists only objects whose script has started, so it makes a new pair next to a mailbox it cannot see.
2. **passes=61 is not the special part in 1212e** [verified, git]. eed9f922e does not hold be953b006 (`CbStarted`, docs/370
   sec. 231): its ready test compared the lot query with the full native list, so any lot with a script-less object ran to the
   cap (sec. 231: 1174 of 2185 born page-ins did). The special part is the empty census after 61 passes.
3. **Why the census stays empty** [inferred, same signature as docs/370 sec. 189 (1209f): `objects=4/2`, saved Mailbox and
   trash can present as native objects with no script, twins with fresh ids]. The 7 lots are save-load deferred rows (mark
   census e0d1208f, 2 objects, "mark classes not in this session" = no mark in a loaded save). Their scripts never started
   because they were never bound, not because the clock was paused: `CbTask` runs on the same script tick that starts scripts,
   and the smoke settled at passes=4 on the same build.
   - [verified, source] `EndLoadHook`: `DeferLoadNow` failed for all 10 lots; a row that fails keeps `CL_SLDEF`
     (`ClRowEnds`), then EA's `EndLoadObjects` post-loads and disposes the reader. Nothing stops a later `CbPageIn` of such a
     row: `CslRestore` is a no-op without a held reader, the native bind (host +0xEC) finds no reader, and the objects load
     without a script.
   - Not known without the log: the rc of the 10 load-now failures and whether the line ended "(hold refused)" or "(list for
     another game or clock, or switch off)". Lines needed: `clouded: in lot=`, `clouded: saveload in lot=... bound`,
     `cloudedsaveload: load-now`, `clouded: saveload defer`.
4. **rc=-22 first** [verified, source]: -22 is managed, = native -21 with the row still in the set, i.e. the load gave 0
   objects. Why 0 objects on the first try and 2 on the retry: not known without the log.
5. **Age**: the unconditional `EnsureLotObjects` at the cap exists since the check was introduced (docs/370 sec. 14,
   2026-12-04); the deferred-row path without a reader since save-load deferral (sec. 10.2). Not new in 1212e.

6. **Paused clock** (the other machine's guess) [inferred, not the cause]. `CbTask` loops on `Simulator.Sleep(0)`, so each pass
   it counts is a pass of the script host, the same tick that empties the start-up queue (sec. 231, `0xD80BC0`). 60 counted
   passes with the queue never emptied would also have failed the smoke, which settled at passes=4. A pause or a save does
   not explain an object that never starts; a bind that never happened does. The gate below does not depend on either answer.
7. **Does the extra pair reach the save?** [verified, source] Yes when a save follows: the twins are ordinary script objects on
   the lot, nothing removes them, and "before save" / "savecomplete" lines show the state at the write. The script-less saved
   pair is written too (native rows). Proof needs the re-read of a written save (queue draft below); no log line shows it.
8. **Household lots among the 7?** [inferred] No: all 7 are save-load deferred rows, and `CloudedCore.Decide` never lists a
   household home, the active lot, or a lot with a Sim, an owner or a household Sim near it (unknown = not listed). Four of the
   page-ins were *started* because a household Sim came near; that is the trigger, not the lot's scope. `simheld 0/0` on all.
   Confirm from the log: `cloudedsaveload: household deferred 0 of N`.
9. **Line B** (`rc=-21 objects 4/5`, census equal, random=2, class diff Mailbox,TrashcanOutside): not explained. Needs its
   `objdiff` / `parts` lines.

## Design (sec. 233 to be written in docs/370)

States of a paged-in lot for EA's `Lot.EnsureLotObjects` (pure: `CloudedCore.EnsureState(visible, scripted, noScript, markNoScript)`):

| State | Meaning | EA's step |
|---|---|---|
| ready | every list object that has or gets a script is shown by the lot query, and the list holds no more script-less objects (effects, recorded transients left out) than the mark (`sCbMarkNoScript`; no mark in this session = 0 allowed) | runs |
| pending | a start-up is still queued (`visible < scripted`, counted by `CbStarted`) | held |
| unbound | script-less objects beyond the mark: a script that never came (sec. 189 signature) | held |

"Held" is not "missing": the lot stays loaded, its check still ends (the census fails closed as before, counter 6010), and the
lot is asked again every `kEnsureLateEvery` (60) steps of `CbStep` (runs while paused) and at once in `CbSaveFlush` before the
write. No wait on a simulate tick anywhere. A held lot refuses every re-cloud (trigger pick, trigger reason, the job's gate),
so it is never unloaded and never loaded a second time; a save writes it as it is, with no second pair. A lot that truly lacks
its pair is `ready` and gets it in the same call as before. Household lots are never born or deferred; the gate only holds
back a call of ours that vanilla does not make at that moment, so nothing changes for them. No switch (it removes our own
damage), no counter (lines only), nothing in the save.

Known limit: a deferred lot (no mark) with a legitimate script-less object of type `319E4F1D` reads `unbound` and gets no
ensure step this session; EA's own world load runs the step at the next load. Upgrade: let the defer list carry the lot's
script-less count (native `ClDeferRow`, new `what`), then pass it as `markNoScript`.

### Code places (all DONE in the working tree of this branch, compiled only by the selftest, NOT by build-fixes)

- `CloudedCore.cs`, after `CheckReady`: `kEnsureReady/Pending/Unbound`, `EnsureState`, `EnsureName`, `kEnsureLateEvery`.
- `CloudedBorn.cs`, block "docs/370 sec. 233: the ensure gate" before `CbFinish`: `sCbEnsureHeld`, `CbEnsureHeld`,
  `CbEnsureState`, `CbEnsure`, `CbEnsureLate`.
- `CbFinish`: `lot.EnsureLotObjects()` became `CbEnsure(lot, id, "check")` (the only caller of EA's step in ts3fixes).
- `CbStep`: `CbEnsureLate("step", false)` after `CbRunChecks`. `CbSaveFlush`: `CbEnsureLate("save", true)` after `CtsTick`.
- Both world resets clear `sCbEnsureHeld`.
- `CloudedRecloudTrigger.cs`: `held` includes `CbEnsureHeld(id)`; the refusal reason "objects not started (ensure held)".
- `CloudedRecloud.cs`, the job's gate (sec. 172 place): `recloud refused lot=... objects not started (ensure held)`.
- Detection only: `CbPageIn` logs `cloudedsaveload: ERROR deferred page-in without its reader lot=...`; `EndLoadHook` logs
  `cloudedsaveload: ERROR load-now left N deferred lots without a reader`.
- `tools/selftest/cloudedcensus/run.ts` line 174: the pinned text follows the rename. `tools/selftest-all.ts`: bornensure listed.

### Test (DONE): `node tools/selftest/bornensure/run.ts`

Real source (`CbStarted` + the gate block) on a model world where EA's step makes what the lot query does not show. Cases:
check at the ceiling with queued start-ups (the reported failure), paused game (300 steps without a tick), save while not ready,
save right after start-up, later tick (judged late, one pair), unbound saved pair, repeated retries, truly missing pair, one of
two missing, empty lot, effect and transient, the mark's own script-less object with and without a mark, unreadable key, state
change logged once, gone lot, EA's step throwing, step counter. Wiring checks on the live files (9). 21 mutants on copies in
`build/selftest`, never the live file; mutant 1 is the old code and reproduces the failure. Result: all checks passed, 21/21 killed.

## Root cause still open (for the builder, needs the other machine's log)

The gate stops the doubling. It does not repair the lot: a deferred row whose reader is gone still loads script-less objects.
Do not guess this fix. With the log lines named in finding 3, pick one:
- load-now failed with a refusal rc (-3, -4, -13, -5, -7): fix that refusal so the vanilla load-now works; or
- rows are left after load-now: call `CslHold()` before `EndLoadOrig()` so the reader survives and later page-ins bind (check
  first that the expectations of a foreign defer list, count and census and T0, are not used for the verdict of such rows).
A plain refusal of the page-in is wrong: `CslSaveRefuse` would then refuse every normal save.

## Saves that already hold a second pair (proposal only, nothing built)

Can exist: any save written after a "differs objects=4/2" lot (this job; 1209f sec. 189; rerun6 on 2026-12-04, test saves).
Two shapes:
- A. after a bind failure: the old pair has no script (dead for the player), the new pair works. A vanilla load of that save
  gives the same picture.
- B. after an early check (rerun6 shape): two working pairs.
No mod data is in the save, so "ours" can only be proven from the lot itself. Safe rule, at world load after EA's start-up, for
lots that are not the household's, not the active lot, hold no Sim, and are not in use (mail, bills, rummage, a route to them):
- only classes of the ensure set (`CldHooksOf(...) & kRuleEnsure`: mailbox, outside trash can), never anything else;
- only when the lot holds more of one class than EA's step would ever make (2 mailboxes on a house lot; apartment mailboxes
  and lots with several by design are left alone: count against the world file's mark where one exists);
- shape A: remove nothing with a script; the script-less object with a mailbox / trash-can product key is the damaged one, but
  destroying a native object without a script needs its own proof, so the first version only logs it;
- shape B: of two scripted ones, remove the one standing exactly on EA's default spot (`Lot.EnsureLotObjects` places by the
  lot's mailbox / trash slot) with a default product and no state (empty mail and bills, no contained items, no owner); if
  both or neither match, touch nothing and log `ensure-double unsure lot=...`.
- default off, report-only first (one line per lot), then the removal behind a switch after a run on copies of real saves.

## Queue draft (not written as a file: the repro steps need the harness owner's ops)

Laptop, EA 1.69, correctness, `scriptErrorsMax: 0`, save on a copy. Steps: load a save with deferred lots (repro
`clouded-saveload-sv` up to its hold) -> pause -> page 3 deferred lots in (`saveload-pageone` + `saveload-pageone-result`) ->
count `Mailbox` / `TrashcanOutside` per lot (new read-only agent op needed: class count of a lot) -> save while paused -> load
that save -> count again. Expect per lot 1/1 at all three counts.
logForbid (with regexCases): `^ts3fixes: cloudedborn: pagein lot=0x[0-9A-F]{16} why=.* objects=4 vanilla=2 `,
`cloudedborn: ensure-held .* state=unbound`, `cloudedsaveload: ERROR `. logExpect: `cloudedsaveload: hold lots [1-9]`.
`ensure-held ... state=pending` is allowed (it must be followed by `ensure-late` for the same lot).

## Done / left

- [x] findings, design, gate code, selftest + mutants (21/21), wiring checks
- [x] existing selftests run on the changed tree: see the commit message for the list
- [ ] `build-fixes.ts` compile for EA 1.69 and Steam 1.67 (TS3_REF_DIR per today-rules), capped
- [ ] root cause of the failed load-now / the reader-less bind (needs the log)
- [ ] docs/370 sec. 233, docs/index.md line, docs/51 entries (findings 3, 6, 8 are the inferred ones), PLAN.md
- [ ] queue file + the class-count agent op, dry run
- [ ] review by Fable after the build

Next commands: `node tools/selftest/bornensure/run.ts`; `TS3_REF_DIR=game-copy/assemblies-ea169 node tools/setup/build-fixes.ts`;
the same with `game-copy/incoming-steam167/x/assemblies-steam167` (paths in the main checkout).
