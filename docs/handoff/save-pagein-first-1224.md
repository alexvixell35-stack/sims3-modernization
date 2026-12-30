# Handoff: review findings on save-pagein-first (from 3c48cfb9a1)

Done: items 1-4 (copy marks per save name, res == 1 only; let-go needs a retry). Tests for them updated;
saveguard 326/326, travelhold, savebarrier, saveaudit, householdexempt pass.
- "always throws" was not a code bug: the harness gave writes no save name.
- Code: sSgTold is cleared only after an armed write (else a machine with no possible copy was refused at every other save).
- KeepNotice says a name with no file yet has nothing to copy.

Done since (7dcd5684dc, 732ad71a8a):
- Cases (a)-(f) added for out lots, short lots, urns (and marks per save name); no code bug found.
- 14 stale mutant lines repaired, new ones added; 317 of 317 in files changed since 8ec7a39c53 match exactly once.
- saveguard 359/359; travelhold, savebarrier, saveaudit, householdexempt pass.

Left: mutant run (at fold, by the merger), selftest-all, lane gate, package build, push.

## Review fixes (on 8adcb03040)

Done: "Saved with lots" only after a write that returned 0; a native without the strict arm (op 14 < 0) refuses an out lot before the write; a displaced save hook is remembered after its first write (`sSgNoRun`) and refuses from then on; a retry counts as a try only when the page-in failed, a lot that only waits counts after `kShortLoads` saves; a copy of a file that was written without one is named as such (`sSgNoCopy`).

Selftests green: saveguard 368/368 (31 shape), savebarrier, saveaudit, travelhold 17/17, householdexempt. Mutant lines of the two changed source files match exactly once; mutants not run.

Left: the first write under a displaced hook has no copy (no native op re-reads the hook bytes; seen only from the result). `sSgNoRun` / `sSgNoCopy` are per process: a game restart forgets them. Not run: selftest-all, gate, build, game run, push.

## Five more review findings (on 93a5b7e6f5), all fixed

- Native `SwKeep` arms only while the call at 0xAB10F6 still goes to `SaveInfoHook`, so a displaced hook is seen before the first write (also covers the clear-NPC copy run, strict 2). A mod that chains over the call is refused too; Apex 3.x/4.x, S3SS and S3PP sources show no patch there.
- A failed write no longer marks the name; a late copy is logged as a copy; `sSgNoRun` clears after a copy (res 1); the mark clears after a whole save of the name in the same world (not after a reload: the file may miss content no check sees).

Selftests green: saveguard 377/377, savebarrier, saveaudit, travelhold, householdexempt; `build.cmd` (with native selftest) exit 0 into a temp folder `native/ts3native/out-pagein` (left there, delete by hand). Not run: ts3fixes package compile, mutant run, selftest-all, gate, game run, push.

## Review: short and scriptless lots written without a copy (on 653e6f9327)

- Out, short and scriptless lots are now refused at every try when no full copy can protect the old file (no arm, displaced hook noted, native without the strict arm). Before, short and scriptless lots were refused once, then written uncopied. New name (old file gone), trips and moves EA cannot stop: written with a warning. Urns and checks that threw: unchanged (refused once, then written); Rodney is being asked. To change that, add `us.Count > 0 || t > 0` to the same condition.
- That refusal now runs before the unarmed-once one, and `SgAskTell` uses `NoCopyNotice` for those lots, so neither promises "Save again to write it without a copy".
- Consequence: after a write that never reached an armed copy (`sSgNoRun`), short and scriptless lots are refused under an existing name until a copy runs or the game restarts.
- Tests: saveguard 384/384 (31 shape), savebarrier, saveaudit, travelhold, householdexempt exit 0; `build-fixes.ts` compiled into `build/pagein-review` exit 0. 12 mutants of the touched lines run on a temp copy, all killed. Not run: full mutant run, selftest-all, gate, game run, push.

## Four MINOR review findings (on b89e4474bb), all fixed

- A short check that throws keeps the known short lots in sSgKeepShort (copy first, or refused). SgAskTell judges no-copy from what SgKeepWrite would refuse, not only newly asked lots. A Save As (res 2, no old file) clears sSgNoRun; res -1 still keeps it. An unreadable save list counts as "file there" (CnThere).
- Tests: saveguard 392/392 (31 shape), savebarrier, saveaudit, travelhold, householdexempt, clearnpc, build-fixes exit 0; the new mutants killed on a temp copy (build/mcopy). Not run: full mutant run, selftest-all, gate, game run, push.
- Open: urns and checks that threw unchanged (Rodney deciding).
