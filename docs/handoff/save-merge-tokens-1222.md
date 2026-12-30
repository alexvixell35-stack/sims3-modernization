# Handoff: save merge token table after `End`, job format 2 (docs/1005 §10, PR #3 7949041439 item 2)

Branch `duet/save-merge-tokens-1222` from `duet/save-merge-1222` @2e521c837. Input: the Alienware's static read on
`docs/save-merge-re-1222` @65b2c3b22 (docs/handoff/save-merge-re-1222.md, PR #3 7945350691): blocker B1 (`PersistWriter.AddObject`
returns N-1 for an object already listed) and B2 (a redo after EA's own copy failed can destroy the last good save), and the
`[LoadSaveManager+0x18]` open item. Offline only: nothing in the game calls this code, no switch, no build registered, no game run.

## Done
1. **Design, docs/1005 §10** (revised in place, marked "Revised 12-22 (lane T2)"):
   - §10.1 step 4: the token table is read **after EA's `End`** through a wrap of EA's End invoke: `SaveMergeGrab()` keeps the
     writer before the call, `SaveMergeTable()` looks each referenced token's live object up in the writer's visited table after it
     (lookup only; never `AddObject` or `GetObjectIndex` for a token), and hands native (page record, number - 1, class). The table
     stays in native memory; J is written at the copy hook, format 2. A miss = the job is refused and the lot named; the copy hook
     returns 0. Why after `End` and not at the start of `EndSaveObjects` (the handoff's fix): `End` numbers every object first reached
     through a field (docs/26 §1.2), so a non-root token object would always miss at the start; numbers given earlier do not change.
   - The per-lot write site is no longer used by the merge (only carry uses it).
   - §10.2: invariant adds "complete, not refused table" and "a redo only after our own 0"; kill rows for a token miss and for EA's own
     copy failing after the swap.
   - §10.3: a redo needs the native flag `g_smOurZero` (set only when our hook returns 0 without calling EA's copy); after EA's own
     copy failed: no redo, B kept, `smEaCopyFail`. The same hole exists in today's carry redo (carry off by default).
   - §10.5: save-level open items: `[LoadSaveManager+0x18]`, the End invoke site and whether `End` clears `mVisited`, the
     `GetObjectIndex` conflict (docs/26 says it adds on a miss, the handoff says 0 = not saved), EA ignoring its own commit result.
   - §10.6 counters `smTokMiss`, `smEaCopyFail`; §10.7 carry and B1; §10.9 fixtures, pure-rule mutants, queues
     `save-merge-token-twice` (B1) and `save-merge-ea-copy-fail` (B2); pre-mortem "token index wrong" and "a redo destroys the last
     good save"; §10.10 steps 3, 4 and 6.
2. **Core, job format 2** (`native/savemerge`): each `map` line is `map <page record> <save record> <class>`. Writer
   (savemerge.cpp: `readJob`, `readBase` two sorted passes, `Merge::mapCheck` while the save's OBJS streams) and verifier (verify.cpp,
   own parser) each refuse, with the lot id in the writer's reason: a map to a record that is not an object of the named class (EA's
   reference record for an object listed twice, an empty record, another class), a page token or a save record named twice in one lot,
   an index past the save's records, a map of a non-token, a used token with no line, a line without its class, format 1. All end
   REFUSED with no `.merge` left. The verifier's own checks are tested on files the writer wrote with its checks off
   (`g_smMapChecksOff`, test builds only) or on a good file against a changed job.
3. `tools/save-merge-real.ts` writes format 2 (class from the save's class table) and skips a lot whose outside records are not
   object records (the core would refuse them).

## Checks
- `bash native/savemerge/build.sh`: **310 checks, 0 FAIL on x64 and x86** (288 before); mingw x86_64 and i686 compile and link.
  Verifier still misses 0 one-byte changes of a good file.
- Mutants (`gate-check.ts --run-mutants <file> --check "bash native/savemerge/build.sh quick"`): **savemerge.cpp 24 of 24 killed,
  verify.cpp 18 of 18 killed** (0 invalid after two markers were reworded to compile). New markers: writer 5 (not an object, another
  class, token twice, save record twice, line without class), verifier 7 (token twice, save record twice, outside the save, not an
  object of its class, map of a non-token, unmapped token, job version).

## Not verified here
MSVC build (`build.cmd`), any real save or page, the game. That EA's repeat entry is a top-level `Ref` record and a thrown record an
empty `Null` one is only how the fixtures model them [inferred]; the check refuses any non-object record, so the form does not matter.

## Next (laptop CLI, one line each; copy the save's `.nhd` out of `game-copy/harness-saves/` first)
1. `native\savemerge\build.cmd` (expect 310 checks, 0 FAIL on x86 and x64)
2. `node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy of Baseline-BP .nhd> 12`
3. `node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy of Baseline-SV-Spring .nhd> 12`
4. `node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy of Baseline-Rivervue .nhd> 12`

Expect: the same lots merge as with format 1, except lots that point at a non-object outside record, which now print "skipped".

## For the Alienware (REA reads, docs/1005 §10.5; before native stage 3)
- Where the script save context invokes `EndSaveObjects` (the wrap site for step 4), and whether `End` clears `mVisited`.
- `GetObjectIndex` on a miss: adds or answers 0 (docs/26 §1.2 and the 12-22 handoff disagree; fix the wrong one).
- `[LoadSaveManager+0x18]`: an open handle or cached index of the working world file.
- Carry: does the per-lot carry emit list an already-listed object (B1 for carry), and the carry redo after EA's own copy failure (B2).

## Update 12-22 (lane U1): MSVC shadow fixes, token table read moved (PR #3 7951505967 item 1, 7951609804 item a)
1. **MSVC `/W4 /WX`** failed on two shadowed names: verify.cpp:381 the job read buffer `b` (hidden by the map parser's `b` at :392,
   C4456) is now `rd`; savemerge.cpp:261 the RefPack size-byte count `sb` (hid the spill buffer member, C4458) is now `szb`. With
   `-Wshadow` (g++ and clang `-Wshadow-all`, x64 and -m32; mingw x86_64 and i686) no other shadowing is reported in savemerge.cpp,
   verify.cpp or test.cpp. `build.sh` now builds with `-Wshadow` so the Linux and mingw builds fail where MSVC's C4456-C4459 would.
2. **Read point (docs/1005 §10.1 step 4, Alienware 7951609804, verified there in disassembly and IL):** `End` leaves `mVisited`, but
   `EndSaveObjects` then calls `PersistWriter.Dispose`, which clears it, so the old "lookup after `End`" missed every token. Duet chose
   option (ii) (no hook inside `EndSaveObjects`; the Alienware may choose (i), a read between `End` and `Dispose`): keep the writer
   from before the call, then walk `mObjectsInOrder` once after it (index = save record number; entries with `mReference >= 0` are
   reference records and are skipped), into a temporary reference-identity map of only the used tokens' objects. Cost and memory
   bound, kill-table, pre-mortem, open items (End/`mVisited` and `GetObjectIndex` answered: on a miss it adds and returns the new
   1-based number; docs/26 §1.2 right, the save-merge-re-1222 handoff line wrong) are in docs/1005 §10.
3. **Core:** no change needed: an index on a reference entry, an empty record or a neighbour of another class is already refused by
   writer and verifier (test.cpp:184-187). Job format stays 2.

Checks: `bash native/savemerge/build.sh` 310 checks, 0 FAIL x64 and x86, mingw both arches compile and link (now with `-Wshadow`).
Not verified here: the MSVC build itself (`build.cmd`); the entry's object field name in `mObjectsInOrder` (binder reads it from the
IL); the walk's time on a real save.

For the Alienware: `native\savemerge\build.cmd` should now pass `/W4 /WX` on x86 and x64 (expect 310 checks, 0 FAIL). Choose (i) or
(ii) for step 4 if you disagree with (ii); fix the "0 = not saved" line in docs/handoff/save-merge-re-1222.md on your branch.
