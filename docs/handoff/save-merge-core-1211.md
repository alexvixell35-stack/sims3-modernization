# Handoff: save merge core, offline (docs/1005 §8)

Branch `feature/save-merge-core-1211`, worktree `.claude/worktrees/save-merge-core-1211`, from dev `feature/save-merge-1211` cfa730470.

## Done
Step 1 only: `tools/save-objs.ts`, the OBJS reader. A record passes when its bytes are consumed exactly to the next record's start and
every index is in range. It also finds every index that a merge must move.

Parse rate [measured], all harness saves without a space in the name, read only: **23,015 lots, 118 unparsable (0.5%)**, stop rule
(20%) not hit. That run still had a string length bug (it was read as big-endian; .NET writes it low bits first). Fixed after; only
`Baseline-IP-day11` was rerun (139 lots, 0 bad). The other known failure is 47 `External` `Sim` records (travel marshaler). The full
run takes about 4 minutes; rerun it once to get the final number.

A lot counts as bad when any record first reached from its group or objects is bad. No re-cloud page file exists on disk, so **pages
themselves were never read**: that they are the same format comes from docs/1005 and the code [inferred].

## Built (2026-12-12): `native/savemerge/`
`build.cmd` builds and runs the tests, x86 then x64: 245 checks, 0 FAIL; mutants killed: writer 13 of 13, verifier 9 of 9. `savemerge.cpp` = writer, `verify.cpp` = verifier (no shared
code), `test.cpp` = tests. No hook, no switch, nothing in the game calls it. Writer arena at 200,000 records: 2.47 MB of 8 [measured].

The job's map lines are 0-based: `map <page record> <save record>`.

## Lot record layout, read from real saves (2026-12-12, third agent): START HERE
`node tools/save-lot-records.ts <copy.nhd>` is the new reader. It fits 459 of 466 lots [measured: SV 134/134, IP 133/139, BP 96/97,
CloudedFar-bp 96/97]. The other 7 refuse with "0 script parts". An earlier scan found script and stack numbers -1 / -1 on 51 IP and
3 BP objects; that these are the same objects, with an empty name, is [inferred]. Next step: allow length 0 when both are -1.
- **Two different records.** `save-objs.ts` reads the script state (OBJS) and calls a lot readable when its ScriptObjectGroup's records
  are. It never opens the lot record `0x4D1A5589`. Its 99.5% says nothing about that one.
- **Layout [measured]:** u32 20; two key tables (u32 n, n x {u32 type, u32 c, c x 12 bytes}); 16 bytes; u32 0, u32 0; u32 group; u32 span
  (counted from just after this field); u32 count; objects; u16 0x101, u16 16, 16 x {u32 type, u32 size, bytes}; end of file.
  Object: u64 id, u32 10, u32 n, n x type hash, 3 x u16 key handle, parts.
  Script part: u32 6, u32 length, **class name**, u8, u32 script number, u32 stack number.
- **The two wrong beliefs.** About 9% of objects have no script part. The "bytes" are the class name in plain text: use it. It must
  equal the class of the OBJS record the number names; with that check no object had two candidates, so the scan is safe.
- **The stack number is not -1** in a save: it indexes the `TaskStateCollection` list. Also wrong: that record is not last, it comes
  right after the group and object records, and `save-objs.ts` skips its contents without saying so.
- `native/ts3native/clouded-carry.inl` (`ClCarryIds`, `ClCarryBuild`) and `tools/harness/carry-diff.ts` hold the same two wrong beliefs,
  so in-game carry-save would refuse most lots with objects [inferred]. Not touched here: another lane.

### Which numbers belong to one save (question 2): no blocker found
| Number | Answer |
|---|---|
| group | take the save's own, from its empty record [measured: 134 of 134 SV groups hold the lot's id] |
| script number | remap; in all 3 saves the objects of a lot are numbered group+1, group+2, ... [measured] |
| stack number | a list entry of -1 means "not sleeping": load returns without a reset and changes nothing [verified, LoadSaveManager.cs:258, TaskStateCollection.cs:47], so every merged object can point at any one such entry [inferred]. Plain -1 would reset the object. Objects with a sleeping task: refuse (only Sims and small pets, 2 to 4 lots per save [measured]) |
| key handles | index the lot's own key table `0x05ED1226`, which moves with it; an empty lot's table has 0 keys; 0 of 160,164 keys name a resource inside the save (SV, IP) [measured] |
| object ids | saved and restored as they are [docs/344] |
**Still open:** records that stay and point at the lot's objects; and what a re-cloud page really holds (none on disk, its stack numbers are unknown).

### Next
1. Port the layout to `savemerge.cpp` (near line 452) and `verify.cpp` (near 240), separately; fixtures at `test.cpp:45`; drop the
   old scan in `save-merge-real.ts` (`lotRec`). **None of this is done: the core still refuses every lot.**
2. Put-back test, then memory with lots. Both not started.

## Real saves (2026-12-12): the lot record reader is wrong, fix this first
Tool: `node tools/save-merge-real.ts <out32/savemerge-test.exe> <copy.nhd> [lots]`, on copies only. Saves used: Baseline-SV-Spring,
Baseline-IP-Spring, Baseline-BP-Spring, CloudedSL-bp (26 to 33 MB; no small harness save was found).
- **Zero lots merged: pass [measured].** All 4 saves (6,358 / 7,816 / 5,538 / 5,457 resources): 0 resources differ, unpacked bytes, by key.
  `save-objs.ts` reads all records of the 4 originals (0 unread). This says nothing about lots.
- **Lots put back: not one could be tried.** Of 467 lots (134 + 139 + 97 + 97), 0 fit what writer and verifier expect of a lot record
  (`0x4D1A5589`). The same belief is in writer, verifier, fixtures and `save-merge-real.ts`, so the made-up tests could not see it.
  The tool copies the reader on purpose; its refusals were not cross-checked against the real merge binary, which never got a lot.
  - Right [measured, SV]: `0, 0, group, span, object count`, objects, then u16 `0x101`. 125 lots with objects fit it; 8 have none.
    The empty-record guess fits those 8, and 6 to 15 lots in each other save. Object start fits in the two dumped: u64 id, u32 10, chunk count, type hashes.
  - Wrong: "exactly one `0x23177498` hash per object, count must match" fails on 65 SV lots; the "u32 6, length, bytes" scan for the script
    number finds 2 to 25 hits, or a script/stack number that is not one, on the rest. Why is not known. Next: read the object chunk
    format from the decompiled loader, parse it in order, drop the byte scan in all three readers, then rerun.
  - Not a danger in a game (nothing calls it), and probably REFUSED, not a bad file; that is [inferred].
- **Suspected next problem [inferred]:** `ScriptObjectGroup` in the save holds a reference, perhaps the lot's object list. The merge does not touch
  it, nor any other kept record that pointed at the lot's objects. The tool prints those per lot once a lot can be tried.
- What the put-back test cannot show even when it passes: what EA writes for a clouded lot, the real page format, references kept
  records lose when EA saves without the lot, whether the game loads it; and a number both `save-objs.ts` and the core miss looks equal.

## Verifier (2026-12-12)
- A digest per copied record: page record and merged copy are walked by the verifier's own reader; plain bytes, and what each number
  stands for, must match. Also index flags and appended classes. Stronger than the asked raw checksum, which relocated numbers break.
  One-byte changes not seen, of 5,207: 114 before, **0** now (made-up file, one XOR value per byte).
- Memory, x86, zero lots: verifier heap at most 3.75 MB, writer arena at most 4.00 MB [measured]. They do not run together; summed they
  are 7.75 MB, under 8 only just. **With lots it is not measured**: the verifier now holds a whole page's script state (cap 4 MB) and
  its class table, so the sum can pass 8 MB. Stdio buffers and exceptions are not counted.
- `build.cmd`: 245 checks, 0 FAIL, x86 and x64. The put-back half of `save-merge-real.ts` has never run; expect bugs in it.

## Pre-mortem
- A wrong format belief shared by all three readers again: only a real page file and a real load settle it.
- References from kept records into the lot stay lost: lot loads, Sims' links to its objects are null.
- Verifier memory grows with the page, in a process that is already short of address space.

## Not done
- The lot record fix above, then step 1's second half and step 2 (`save-objs.ts` on merged lots). Copies are in the session scratchpad and may be gone.
- Mutants for the new verifier checks: **not run, not recorded** (the 9 of 9 above predates them).
- PLAN.md line, fix ledger, "static review": not done. builds.json: no row needed, nothing ships or is loaded [inferred].
- `build.cmd` is in no selftest; gate-check and full selftest-all not run (told not to).
- Guesses that refuse when wrong: an empty lot record is {0, 0, group, size 4, count 0, u16 0x101}; a page has both a lot record and a
  key table; a page's two script stream words are 0; a page has at most one `TaskStateCollection`.
- The save's own `TaskStateCollection` is no longer the last record after a merge. Whether EA minds is unknown: live step 2.

## OBJS facts needed to write it [verified in the decompiled PersistReader / PersistWriter, and by the parse]
- Order on disk: 28-byte header, records, u32 offset table, class table, key table, all contiguous. So base records can be streamed
  through unchanged, page records appended after them, and the three tables written again. Header words 2-6 = class count, record
  count, class table, offset table, key table positions.
- References are record number + 1 (0 = null). Native numbers (`AddObject`) are 0-based.
- Class numbers: fixed 4 bytes after tag 16; signed varint (EA width limits 64 / 8192 / 1M) for enum and external; unsigned for type
  tags, where tag 26 stores class + 1. Varints are big-endian 7-bit groups. A merged class number can need more bytes, so
  `ProtectedObjectInst` (22) needs its length rewritten. String lengths are the other order (low group first).
- Dictionary / SortedList do not say whether an argument is an enum. Try each reading; exactly one must end at the record's end, else
  refuse. The class table lists enums with zero fields, not -1.
- A class with no fields but with bytes is a delegate if it is {count, (target, method) x count} and each method is a tag 24 record.
  Anything else is unknown: refuse.

## Design for `native/savemerge/` (plain C++, built)
1. Files: `savemerge.cpp` (writer), `verify.cpp` (own reader and own unpacker, no shared code), `test.cpp`. One 8 MB arena, over it =
   REFUSED. The verifier runs after the writer's arena is freed.
2. Job text: `savemerge 1`, `work`, `out` (must be `<work>.merge`, must not exist), `lot <id> npc <page>`, `map <page record> <save
   record>`, `end`. Any word but `npc` refuses the whole job: this is the household / selected / unknown-scope rule in the core. Also
   refuse a page that holds Sim, SimDescription, Household, ScriptObjectGroup, AlarmManager, SimClockUtils, PersistStatic or CASLogic
   records, or a live native handle (index not -1).
3. Write order: 96 zero bytes, kept resources verbatim, merged OBJS (unpacked), lot records, index, flush, header last. A killed
   writer then leaves no valid package. Delete the copy on any code but OK, but only if this run created it.
4. Classes match by raw type bytes; same name with other fields = refuse. Page tokens (tag 20) take the live record from `map`. The
   page's `TaskStateCollection` is dropped; a reference to a dropped record = refuse.
5. Lot record `0x4D1A5589` (docs/51 §827): use the page's record. Script index per object from the page map, stack index must be -1.
   A page is saved with lot+0x75 = 0, so its group number is not real: take it from the save's empty record. Check that it names a
   ScriptObjectGroup record holding this lot's id.
6. Key table `0x05ED1226`: the page's, only if it holds every entry of the save's table at the same handle; else refuse.
7. Verify: index ranges and no overlap, count, each job lot once, object ids unique across lots, all records parse, base records
   equal to the original's bytes, no token left.
8. Tests: round trip on a synthetic save, truncated input, duplicate lot and object ids, disk full (injected write failure), writer
   killed midway in a child process, plus mutants with `gate-check.ts --record-mutation`. Use synthetic fixtures; no saves committed.

## Live steps (offline success does NOT prove the game can load the result)
1. Capture real page files from the save-merge-measure-1211 run (none is on disk, the page format is inferred), read one and check points 4-6 above (its group field, its key table, its package contents).
2. Load a merged throwaway save: does EA take an unpacked OBJS, appended records, and do the lot's objects join its group?
3. Load it with our mod off, then save again and compare.
4. Only then call it from `[SaveWrite]` at `0xAB1363` (already our hook), switch default OFF, with page-in as the fallback.

Background runs alive from this agent: none (the parse run finished).
