# Handoff: save merge core, real lot record layout (docs/1005 §8)

Branch `feature/save-merge-core-1212` from `feature/save-merge-core-1211` 67b27d589. Earlier state: docs/handoff/save-merge-core-1211.md.
Nothing in the game calls this code; no switch, no builds.json row (nothing ships).

## Done
- Inputs on the EA laptop: `game-copy/harness-saves/` Baseline-SV-Spring, Baseline-BP, Baseline-Rivervue, Baseline-SV (copied to the
  session scratchpad before any test; never in git).
- Task list (`ScriptCore.TaskStateCollection`) layout and the empty script part: docs/51 V-827-11, V-827-12.
- **Writer and verifier read the real lot record layout, separately** (`lotLayout`/`lotObjects`/`scriptPart` in savemerge.cpp,
  `lotRead`/`scriptOf` in verify.cpp; no shared code). Byte scans for the object section are gone; objects still found by their head
  (no part sizes exist), the script part by a scan that must hit exactly once and name its record's class.
  Task entries: page entry must be -1 (else REFUSED "sleeping task"); it becomes the save's first -1 entry (writer captures the save's
  task list while streaming OBJS; verifier finds it on its own). The save's empty lot record is parsed, not scanned.
  The verifier now needs every lot record of the merged save to read (object ids across all lots).
- Fixtures (`test.cpp`) use the real layout, key tables, shared sections, objects without / with empty script parts, real task lists.
  New refusals: sleeping task, entry out of range, save task list full. `build.cmd`: **268 checks, 0 FAIL, x86 and x64**; verifier
  misses 0 of 5,686 one-byte changes.
- `save-lot-records.ts` accepts empty script parts and returns `groupAt`. `save-merge-real.ts` uses it, writes a real page task list,
  copies shared method records into the page (docs/51 I-827-6).

## Put-back test [measured, copies, x86 exe, 12 lots per save]
| Save | Records | Lots put back equal | Not tried |
|---|---|---|---|
| Baseline-BP | 302,642 | **11 of 12**, findings 0 | 1 (1,802 objects): an object is a live record |
| Baseline-SV-Spring | 271,006 | **12 of 12**, findings 0 (up to 486 objects / 6,211 records) | 4 lots have a sleeping task: refused by design |
| Baseline-Rivervue | 1,007,051 | **0**: zero lots: writer passes (7.78 MB) but the verifier refuses "a lot resource over 4 MB"; every lot job: writer "over the 8 MB cap" (7.78 MB held, 1.3-2.4 MB more) | 36 lots FailureObject |

## Memory with lots [measured, x86]
- BP: writer arena max 5.22 MB, verifier heap max 3.63 MB. SV-Spring: writer 5.75 MB, verifier 4.24 MB (lot of 486 objects).
  They never run together; summed they pass 8 MB (9.99 MB on SV-Spring).
- **Rivervue (1M records, 28.8 MB OBJS) does not fit**: the writer holds the whole tail (offset table 4 MB + class and key tables)
  = 7.78 MB before any lot; a lot needs 1.3-2.4 MB more. The verifier's 4 MB per-lot-resource cap is hit by one Rivervue lot record.
  Decision for Rodney: stream the offset table (writer) and lot records (verifier), or raise the caps for big saves.

## Left / next
1. Decide the Rivervue memory fix above; then rerun the put-back on Rivervue (lots without FailureObject).
2. Mutants for the new writer/verifier checks: not run (game chain running; one `run-mutants.ts` at a time).
3. Live steps of docs/handoff/save-merge-core-1211.md (capture a real page: settles I-827-6 and the page format).
4. PLAN.md line added; selftest-all / gate-check not run (told not to while the chain runs).

## Next commands
`native\savemerge\build.cmd` (x86 + x64 tests); `node tools/save-lot-records.ts <copy.nhd>`;
`node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy.nhd> [lots]` (copy the .nhd out of game-copy first:
the tool writes next to it).
