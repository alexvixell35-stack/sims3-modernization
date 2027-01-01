# Handoff: dead script references after a page-in retry (2026-12-24)

Branch `bugfix/lot-retry-refs-1224` from `bugfix/short-lot-repair-1224` @6058cd6243. No code yet. Nothing built, run, queued or pushed.
Design: `game-copy/short-lot-recovery-design-1224.md` ("Post-load check", "Sibling references").

## Step 1 answers
- **RcDangling** (`CloudedRecloud.cs` RcDangling, called from RcFinish): reports GameObjects reachable from the lot's objects within 6 hops with `HasBeenDestroyed` or `Proxy == null`. So it should count a live object's or a new object's reference to a dead copy as `Dangling=` in the `recloud in` line [verified code; not seen in a run]. It is a report only: it repairs nothing, misses references held outside lot objects, and does not stop the lot counting as in.
- **Is the first load's copy of A usable?** Yes for the known short cause (bind refused for a held handle) [inferred from the chain below]:
  - The only caller of `DisposeLoadedObject` found (host vtable slot +0xF4 = `0xD74490`) is `0x950418`, in the script component's stream reader: at deserialise time, when `0x94EDF0` answers false [verified, capstone on `game-copy/bin/TS3W.exe`; searched `mov reg,[reg+0xF4]` and `call [reg+0xF4]` in 0x93-0x96, 0xC6-0xC8, 0xD7-0xD9 only]. Not from the drain, not from the loader tail's destroy.
  - In the drain `0x94EF80` a refused bind only sets the destroy bit (`0x94F0CB`); BindLoadedObject is not reached [verified]. So A1 is never bound and never disposed: a plain unbound object, post-loaded once.
  - `SgHalve` (test op) destroys BOUND objects, so its A1 is destroyed. That test cannot prove the A1 half.
- **Released v0.3.6:** no. `BesideSkip`, `SgHold`, `kRcShort`, save-guard are absent from its mods/ and native/, and `kCloudedRecloud` = false in its `Instantiator.cs` [verified by git grep on the tag; release build `--on` flags not checked].

## Fix to build (simpler than the design; managed only, no native change)
Key fact: at the first load B was bound, so B1 in that reader IS the live script, and A1 and B1 already point at each other [verified by the single reader]. Keep the whole first-load table and give it back to the retry:
1. Capture: in `RsLsmHook.EndHook` (`CloudedReadSlice.cs`), before `EndOrig`, clone `mObjectGroupReader.mObjectTables` (Dispose clears the arrays) into a one-slot "last" for the lot being loaded.
2. After `SgLoaded`: verdict short (`kRcShort`) = move to `sRrKept[lot]`; else drop. Drop also on row end, give-up and world quit. Log the count (leak rule).
3. Retry: in `RsReaderHook.ReadObjectsHook`, if the lot has a kept table and `mObjectCount` matches: copy entries in, set their offsets to -1, skip `ReadObjectsOrig`.
   - Never seed `TaskStateCollection` or what only it reaches: `BeginLoadObjects` takes it by `GetObjectByType` and `EndLoadObjects` disposed the first one. Simplest: leave every `TaskStateCollection` entry unseeded and read it with `LoadObject(i, Create)`. CHECK: its SavedTaskContext refs resolve to seeded objects, which is right.
4. Retry's `EndHook`: do NOT run `ExecutePostLoads` (every seeded entry ran it already). Dispose sTaskStates and the reader as EA does, without calling `EndOrig`'s post-load pass.
Consequences: no second copies exist, so no second effect, sound or Inventory entry and no cleanup step; B's post-load cannot run twice. A1's own effects ran while A was missing and may be lost (cosmetic) [inferred].
Lot id for the hooks: set a static in the wrappers `CloudedIc.PageIn` / `PageInSlice` (`CloudedBorn.cs:110`, `:158`), clear when rc <= 0.

## Not usable = fail the repair
Any of: no kept table (session lost it), count mismatch, seeding throws, A entry null (disposed), A entry `Proxy == null && HasBeenDestroyed` after a bound destroy (CHECK what HasBeenDestroyed says on a never-bound object; docs/51 ~9814 says true, so do not use it alone). Then add the lot to the never-retry set (`sSgNoScript` path via `SgHold`): refused once, then safety copy. Do not edit `CloudedSaveGuard.cs` / `CloudedSaveBarrier.cs` (another agent): `SgHold` lives in the guard, so coordinate the one-line hook.

## Left to do
- Check first: `ApplyReadSlice` runs under `ShortcutOn("cloudedborn")` (`Fixes.cs:669`), and `CslHooks.EndLoadHook` patches the same `EndLoadObjects` (order of the two patches).
- Code 1-4, switch (ON for Steam; name proposal `kCloudedRetryRefs`), selftests from the brief, compile, `saveguard-half:<lot>` queue (not armed; it exercises the B half and doubles only, see SgHalve above), PLAN / ledger / docs/51, build registration, selftest-all, gate-check.
- Interim safety (brief step 4) not built: today's retry is unchanged.
- Likely merge conflicts: `CloudedReadSlice.cs`, `CloudedBorn.cs`, `CloudedSaveGuard.cs`.

## Session 2 (2026-12-24): stopped at the context limit, no code written
Read in decompiled ScriptCore; nothing compiled or run. These simplify "Fix to build" items 3 and 4 and replace them.

- **Seed, then let EA read.** `LoadObject` returns the table entry when the slot's offset is < 0, for Precreate and Create (PersistReader.cs:283-295) [verified]. So in `RsReaderHook.ReadObjectsHook`, before `RsTake`: set `mObjectTables[i>>8][i&255]` = kept entry and `mObjectOffsetTables[i>>8][i&255]` = -1, then run the normal path. No skip of `ReadObjectsOrig`, and the sliced read works unchanged.
- **Unseed only `TaskStateCollection`.** Its `Read` builds each `SavedTaskContext` with `new` (TaskStateCollection.cs:~130), so they are not table entries; its table references resolve to seeded objects [verified]. `BeginLoadObjects` then finds the fresh one by `GetObjectByType` (LoadSaveManager.cs:236-249).
- **No post-load twice, without copying EA's end body.** In `RsLsmHook.EndHook`, after `RsFinish` and before `EndOrig`, null the seeded slots. `ExecutePostLoads` (PersistReader.cs:109-140) passes over null; EA still post-loads the fresh objects and disposes everything [verified]. All binds are done by then (drain calls EndLoadObjects).
- **Capture:** same place in the first load: clone each `mObjectTables` sub-array (`Dispose` clears the originals, PersistReader.cs:823-839).
- **OPEN RISK, check before coding:** `DisposeLoadedObject` (LoadSaveManager.cs:320-327) calls `Dispose()` on the table entry. If the retry's native stream reader reaches `0x950418` for a skipped live sibling, a seeded LIVE script is disposed. Either prove beside-skipped objects never reach it, or hook `DisposeLoadedObject` to ignore a seeded entry that has a `Proxy` [inferred].
- **Guards still undecided:** "A disposed" cannot use `HasBeenDestroyed` alone (true on never-bound, docs/51). "A already bound": at retry, live B has a `Proxy` too, so record at capture time (after the drain) which indexes had none, and require those still have none.
- **"Another load of the lot":** store `mObjectCount` plus per-index type with the kept table; compare types while seeding (needs the class table, or compare after the read: count only before).
- **Arm lot id** in `CloudedIc.PageIn` / `PageInSlice` (CloudedBorn.cs). Hooks exist only with `ShortcutOn("cloudedborn")` (`ApplyReadSlice`), and `sRsHooked` must be true, else treat as "no table".
- **Free:** `SgShortReset` (world quit), `sSgPartial.Remove` in `SgPageInEnd` (whole), `SgLoadedAgain` at `kShortLoads` (given up), switch off. Keep only when `SgLoaded` returns `kRcShort`.
- **SgHold line (proposed, not applied; name the set when coding):** `static bool SgHold(ulong id) { return sSgNoScript.ContainsKey(id) || sRrFailed.ContainsKey(id) || sSgPartial.ContainsKey(id) && CloudedIc.Reserve(15, 0, 0) != 1; }`. A failed repair should also call `SgNoScript(id, ...)`, which already gives "refused once, then safety copy"; that may make `sRrFailed` and the guard edit unnecessary (`SgNoScript` is in the partial class, callable from a new file) [verified signature, behaviour from its comment]. Travel and town-move saves are never refused there.

## Session 3 (2026-12-24): built
- 924f7942e9: `kCloudedRetryRefs` (default on) in `CloudedRetryRefs.cs` + `CloudedRetryRefsCore.cs`. `DisposeLoadedObject` is hooked and ignores a seeded entry (the slot is nulled, no `Dispose()`, the repair counts as failed); no table is seeded unless that hook patched. Package build passes.
- `node tools/selftest/cloudedretryrefs/run.ts --mutants`: PASS, mutants 15 of 15.
- `SgNoScript` checked in code (`NoScriptRefuses`, `SgNoScriptRefuse`): the player save is refused once, later saves are written after a full copy; travel and town move never refused.
- Limit: an entry never bound and then disposed by script code is not detected. The `SgHalve` test op destroys bound objects, so half-load repros now end as a failed repair.
- Only a game run can prove: the retry's stream has the same count and length as the first (else every repair is refused), native binds the seeded A, no live script reaches bind or dispose, `Dangling=0`.
- Left: `selftest-all`, queue (counter with appliance, table with chairs, door; `Dangling=` 0 in `recloud in`; NOT armed, dry-run), docs/index.md, PLAN.md, fix ledger, builds.json, gate-check, push.

## Session 4 (2026-12-24): queue built and dry-run; rule review of 5adee5a19d = FAIL
- **Blocker for the next agent (fix code):** `LrFail` skips `SgNoScript` during a travel or town-move save (`CloudedRetryRefs.cs:41`), so the lot counts as repaired. Needed: a refused player save afterwards, then a save with full copy. Take the other review findings from the main agent.
- Queue `tools/harness/queues/lot-retry-refs-1224.json` (repro `clouded-retry-refs-sv`), NOT armed. Forced failure: new test op `recloud-race:<lot>` (`CloudedRecloud.cs`; loads at the drop end while handles are held), plus `recloud-race?` (kept count). HOLLOW when no short load or no retry. Dry run: only `unregistered-pin` (3, expected until registration) and `fix-missing` (6 master ledger fixes: branch base is behind; rebase or fold, then rebuild).
- Queue limits: EA refuses every bind, so no bound live sibling is covered. The lot (House Plan B) is only checked for a door; counter with appliance and table with chairs are NOT verified. The travel-save failure case is not in the queue: no op forces a failure inside a travel save.
- Never run: whether the race makes a short load on this lot, and whether the retry comes through.
- Existing queues: none under `tools/harness/queues` uses `saveguard-half`. Only the repro `clouded-half-load-beside-sv` does, and its expectation is now stale (noted in its `note`).
- Builds compiled and staged in `game-copy/*.lot-retry-refs-1224-steam167` (asi, ini, fixes package), NOT registered; rebuild after the fix. ts3agent pin: `rc1219d2-fpidle-1219-steam167`. `build.cmd <out>` takes a folder.
- Left: fix, rebuild, register in builds.json, PLAN.md, fix ledger, gate-check, selftest-all (not run), push.

## Session 5 (2026-12-24): rule-review findings fixed
- 1: `sLrNoRefuse` gone; `LrFail` always calls `SgNoScript`. Read in code: `NoScriptRefuses` refuses only `save` / `background save`, not travel or move; an unrefused write queues the full copy (`SgNoScriptRefuse`). World quit clears the mark (`SgShortReset`), so after a travel there is no later refusal for that world; the copy made at the travel save is the protection [read in code, not run].
- 2: every `Partial(rc, count)` stores the table or null. 3: a whole retry that was neither seeded nor failed is a failed repair. 5: kept table dropped when `SgHold`.
- 4: the seeded `ScriptObjectGroup` still gets no second `PostLoad` (live stacks must not be restored twice); `LrStacks` restores the saved stack only for scripts the retry bound for the first time. No table is seeded unless the reflection for it resolved.
- `cloudedretryrefs` PASS, mutants 19 of 19; package build OK. Not run in game.
- After commit 74440dba6e: `cloudedsliced` PASS (stale-queue mutants 14 of 14), `cloudinggates` PASS (mutants 176/176 core, 26/26 shape). `recloud` PASS (mutations 205 of 205, wiring 45 of 45), `recloudtrigger` PASS (rules, 85 source-shape checks).
- Left: stale expectation of repro `clouded-half-load-beside-sv`; test-only forced failure inside a travel save + queue step, counter/appliance and table/chair checks; then the fold (rebase, rebuild, register; the staged `game-copy/*.lot-retry-refs-1224-steam167` builds are stale), PLAN, ledger, gate-check, push.

## Session 6 (2026-12-24): review minors fixed, stopped at the context limit
- 1a confirmed in code (`DisposeLoadedObject` nulls the slot, capture skips null): an unseeded disposal in an armed load now marks its table (`Kept.Lost`) and the retry fails. 1b, 1c: table dropped only on `SgHold`, whatever rc; a given-up lot keeps it (one lot's script objects, mostly live anyway). 1d: length from `mBaseReader.Length`. 1e: selftest lifts the real `SgNoScriptRefuse` (travel/move written, copy queued, player save refused once).
- `cloudedretryrefs` PASS, mutants 21 of 21. Package build not rerun after these edits.
- Left: (2) repro `clouded-half-load-beside-sv`: its step 20 save is now refused once; add `"expectRefused": true` there, a second `save_game` before `save_lot`, and update `expect`/`note`. (3) Forced failure inside a travel save: NOT built, not small: a test op to fail the next seeded retry, a second one to hold the 5 s retry until the travel save, and a new job with `travel_vacation` (about 30 min build, about 20 min game run). Counter/appliance and table/chairs: `lot_objects` counts only doors/windows/walls; check by `lot_census` names (census label `ref` already compares names; a presence `mustMatch` on its output is enough). (4) rebuild, register under a new name, repin queue, dry-run. (5) docs/index.md, PLAN.md, fix ledger, selftest-all, gate-check.
- Doc lines still to write: a failed safety copy on a travel save writes the save with a warning, only EA's `.backup` then protects the old world; the queue cannot prove a live sibling stays bound, only the selftest does.

## Session 7 (2026-12-24): build, repro, queue, docs

- Set `lot-retry-refs-1224b-steam167` (asi, ini, fixes package) built from 5dfb2b5fbb and registered, lineage `lot-retry-refs`. Not run in game.
- `clouded-half-load-beside-sv`: first save after the half load `expectRefused`, then a second save. `clouded-retry-refs-sv`: the reference `save_lot` must show counter, stove, fridge, dining table and chairs (class names, read from a baseline Sunset Valley save); `lot_census same=ref` then compares every name. Queue repinned, dry run OK.
- Decided: NO game job that forces a repair failure inside a travel save. Rare save-loss paths are safety nets (Rodney 12-22: review and static checks, no game test); the selftest case covers it.
- Safety copy fails on a travel save: the save is written with a warning, only EA's `.backup` protects the old world. The queue cannot prove a live sibling stays bound; only the selftest does.
- Left: fold (rebase, rebuild, register), push.
- First incremental `selftest-all` on df17092896 + class line: 530 PASS, 4 FAIL. Fixed in this commit: `cloudednativeguard` (the check now reads the fallback of the `LrArm` wrappers), `swap-stack-audit` (row `RsLsmHook.DisposeHook` added by `--recompute`: yields, "keep, stub remap"; self-check says every yielding swap has a stub; not hand-reviewed per docs/242), `interaction-sweep-report` (retry repro moved before the `sweep-*` block). Each of the three passes alone; queue dry run OK.
- Not fixed: `travelhold` (2 shape checks, "town move save"); neither the test nor the save guard is changed on this branch, so it looks inherited from the base (not run on the base).
- Not done: `selftest-all` rerun after these fixes, gate-check PASS (last run: `selftest` row FAIL for lack of a stamp, `review` WARN; docs, build+queues, test-audit, mutant-left PASS). No rule review of the new head. Next agent: `node tools/selftest-all.ts --failed`, sort `travelhold`, `gate-check`, `ts3-rule-reviewer`. No background runs alive.

## Session 8 (2026-12-24): travelhold sorted, DisposeHook reviewed

- `travelhold` is inherited, not caused by this lane. Same test run on `git archive` copies: pass at 56d6214f23 and fc738f4284, pass up to d1cba62538, fail from 92eab4e176 (save guard change, part of the lane's base) through 6058cd6243 and this head. The two regexes are stale against that code.
- fc738f4284 does not fix it (it has neither the break nor the fix; it only fixes `unloaddesim`), so it was not merged.
- Fixed later on the base branch by dcfb530d12 (follows the SaveRun code, so it cannot be cherry-picked alone); `bugfix/short-lot-repair-1224` @8a0c015522 passes. The fold gets it by merging that head; a trial merge conflicts in `mods/ts3fixes/src/CloudedBorn.cs` only. Not merged here.
- `RsLsmHook.DisposeHook` hand review (docs/242): "keep, stub remap" is right. `DisposeLoadedObject(uint)` is private static with no managed caller in decompiled ScriptCore [verified]; its only caller found is the native stream reader 0x950418 [session 1, limited search]. So it should not appear as a frame in a saved task: a task cannot be saved across the native caller [inferred]. The audit's "yields" (through `SkillMeter::Dispose`) is the tool's wide reach. If it were saved, `DisposeOrig` holds EA's body and checksum, so `savedstacks` covers it (section 2). Static stub, so section 6 does not apply.
- Rerun alone: `cloudednativeguard`, `swap-stack-audit` (and `--self-check`), `interaction-sweep-report --self-check`, `cloudedretryrefs` PASS; `travelhold` 17/17 cases, 2 shape FAIL (above). `selftest-all`, gate-check and mutants are the merger's.
- Rule review of 0dd494d3e6: PASS. Its two clear minors are fixed: `LrEnd` throwing on a seeded retry now counts as a failed repair; the "loaded only in part" line says "one save is refused" for a NoScript lot. The third (second save writes what is still missing, after a safety copy) is the decided behaviour, left as is.
- Those fixes change `mods/ts3fixes`, so the registered `-1224b` set is stale: rebuild and register at the fold. Package compile OK (not registered). `cloudedretryrefs` mutants 22 of 22, `saveguard` 297/297, `savebarrier`, `savekept`, `cslreader`, `cloudedsliced`, `cloudinggates`, `swap-stack-audit --self-check` PASS; `travelhold` unchanged (2 inherited shape FAIL).

## Session 8 (2027-01-01): first game run (Steam 1.67, Sunset Valley, lot 0x6C11001CBF267060)
- `recloud-race:<lot>` did not force anything: a sliced drop is drained before its end check, and no one asked for the lot. Now an armed lot drops in one go and its page-in runs in the same call, as designed in `short-pagein-rootcause-1213.md`.
- The short load is real: found=7 stored=82, then the retry brings 82 of 82 in 5 s. `lot_census` and `save_lot` same before, after and after a reload: nothing lost, nothing twice. [verified in game]
- **The repair never applies here:** `not repaired: an entry was disposed` (`CloudedRetryRefsCore.Check`). That rule compares the proxy at capture with the one at the retry, so at least one script HAD a proxy when the table was taken and lost it afterwards. Step 1 above says a refused script is never bound; that does not hold for every script of the lot. Which one is not known. [verified: the line; inferred: the cause]
- The fallback holds: the lot counts as a failed repair and the next save makes the full copy (`no-scripts=1`).
- Open for Rodney: give the destroyed entry up and keep the others, or take the table after the loader has destroyed its refused objects.
