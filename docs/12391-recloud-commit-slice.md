# 12391 Re-cloud commit freeze: sliced catalogue walk

Measured (EA, lot 0x7D6F001A00D62480, 734 objects): one commit step 2023.9 ms = walk 679, seed 284, native write 824, detach 83, rest about 150 [verified, job log].

## Design
| Step | Where | Why |
|---|---|---|
| Catalogue walk (`CiWalk`) | slices of 5 ms, before the commit; switch `cloudedrecloudidsslice`, ON; stepped (frozen) take-outs only | read only; keeps only holder keys; careers and urns are read again at release |
| Census, change stamps, owner test, gates, `CiRelease`, `OutBegin`, seed, native write, detach | one step | the lot and what the row records must not change between them |
| Drop | sliced already (docs/370 sec. 114) | |
| Worker | none | the walk reads managed objects: sim thread only |

Change detection at the commit, lot untouched on abort: object ids (existing census check), `RcGen` (household-scope Sims, Sims on the lot, camera band, objects in use), the set of Sim descriptions. The freeze also ends on a household insert or a save. The trigger retries later; the player waits for nothing.

## Pre-mortem
- An offline NPC description gains a reference mid-slice: not re-read (see Late references).
- A busy lot changes a stamp in every attempt and never clouds. Watch `ids walk stale` counts.
- About 136 slices for 679 ms: the take-out lasts longer; the 30 s freeze cap counts it.
- One description with a huge graph is no longer a problem (pause after any node); one `GetSimDescriptionsInWorld` plus seed list at the start is unsliced.
- `CiSimStamp` and `RcGen` add a small cost to the commit [inferred, not measured].

## Static review
- `CiRelease` uses `walkHits` only to refuse (`CloudedIdentityCore.Refuse`) [verified, code].
- Unsliced callers run the same `CiWalk` to the end, so order and hits match by construction.
- `RkKeptRef` reads the static `sRkKeep`: captured by the walk and restored around each slice.

## Seed and native write
1. Seed warm-up (done): `sRcScan.Get` (static field list, same assembly list and filter as the seed) runs in its own step before the commit; values are still read at the commit; a changed assembly count rescans [verified, code]. The `recloud-seed` line has `statics=` and `scan=` ms. Why: the session's first take spends 385-767 ms cycle-free in the seed, later ones 45-118 [inferred that the scan is the difference].
2. Do not merge `ef1c05173`.
3. The native write stays whole. Serialising in slices with EA's cycle open is unsafe: one pass with back-patched offsets, no resume point, script save begin 0x94ED90 has no re-entry guard (docs/399 sec. 18.2).

## Late references (mid-slice)
The sim runs between slices, and only careers and urns are read again at release, so another reference gained after its Sim's visit was in no check: real [verified, code; never seen in a run]. At the commit the walk now runs again, in the same step, for household / selected / unknown-scope Sims and every instantiated Sim (`RecloudCore.Recheck`); a new hit goes to `CiRelease` / the refusal, so the lot stays in.
- Not covered: a reference gained by an offline NPC description other than a career or urn [inferred: nothing runs for it that would take a lot object]. Closing it needs the whole walk again, the 679 ms frame.
- Cost: not measured. Estimate is the re-walked share of 679 ms, roughly 50-300 ms for 20 to 150 such Sims of a few hundred [inferred]. The `clouded-ids: walk` line with `steps=1` after the sliced one gives it.

## Destroy slice
The slow destroy repeats at list position 91-109 (394-1275 ms in 9 of 9 readable takes). The `recloud: slow destroy` line prints id, type, position, ms and GC count.

## Season and event markers last (`cloudedrecloudmarkerlast`, default ON; NOT RUN in game)

A marker's `Destroy` runs `Clear`: a pass over every object on the lot, then `AddToWorld` for every id in its lists (up to 1.3 s). The marker now goes last in the drop, and the dropped ids leave its lists just before (`RecloudCore.PurgeLists`). Log: `recloud: marker destroy lot= i= of= ms= purged=`.

Queue `recloud-marker-last-1228-ea` (builds `ts3fixes.package.recloud-marker-last-1228` / `-ea169` at 92ada0a0d, NOT RUN): the festival venue lot out twice; marker destroy at most 50 ms, `left=0`, `census=equal`, `vis=` on `festival-out` (read only) equal to `festival-in`.

### A player or EA action on a half-dropped lot
| Action | What happens |
|---|---|
| Edit Town | `CbPageAll("edit town")` (CloudedBorn.cs:2810, 2852); page-in runs `RcSliceFlush` first (CloudedBorn.cs:1697): the drop ends, then the lot comes back |
| Arrive, save, travel, venue use | `RcSliceFlushLot` / `RcSliceFlushAny` (CloudedArrive.cs:63, CloudedSaveBarrier.cs:656, CloudedVenues.cs:313) |
| EA season change (`SetSeason`) | goes through: EA checks every `GetObject` for null [verified, IL]; ids destroyed in earlier slices are disposed and gone [inferred]. Page-in compares the season taken at page-out and replays (`FlMarkerReplay`, CloudedFestivalLots.cs:197-231; no log: `UpdateSeason`, CloudedSeasonMutations.cs:197, 207) |
| Build/buy | works on the active or home lot, which is never being dropped [inferred] |

Marker slots: neither marker class declares slot fields or slot interfaces [verified, IL: `SeasonalLotMarker` implements `IBuildBuyListener`, `IHasWorldBuilderData`; one dictionary of id lists each]. Model slot data not read; a child in the drop list now goes before its parent, which the drop already handles.

### Pre-mortem
- The first pass of `Clear` (all lot objects) is still one step; after the drop only kept objects remain.
- A season change in mid-drop can hide or show objects still waiting to be dropped; they are dropped anyway and the page holds the earlier state.
- The purge throwing: logged, the drop goes on with the old cost.
- Ids disposed only at the next tick could still be in the lists in the same slice: the purge removes them.

### Static review
- Lists are edited after the page is written, so no save data changes; kept ids stay. Switch OFF = old order, no purge.
- Own mid-drop callers skip the slicing lot (`FlKickTask`, `SeasonKick`, `SeasonImposter`); EA callers are not hooked.

## Commit step timers and byte stamp (branch `feature/recloud-commit-1228`, NOT RUN in game)

This lane does NOT fix the stall. About 0.7 s plus the hash stays in one step on the 278-object lot (release figure 1067 ms).

- `recloud-commit:` line: one time per part of the commit step (the part before the recheck was 36-244 ms, unexplained).
- Byte stamp in place of the Sim recheck walk (165-361 ms): `cloudedrecloudstampshadow` and `cloudedrecloudstampdecide`,
  both off. Decide stays at its default until a clean shadow run: every compared commit with missed=0, stamp-ms under 40.
- Native `clouded: recloud-write` line splits the write into lotsave, tablesave, teardown, readcrc, publish, rest. The fixed
  world share (seed, statics, scan) is not split from the object loop without `kRecloudWriteProbe` (off, not in this queue).
- Queue `recloud-commit-sizes-1229-ea` (about 48 min, quiet machine): smoke, shadow, release, new, new, release. Result:
  `node tools/harness/recloud-frames.ts <the job logs>` (verdict per arm, laps, write split, longest frame release/new).

### Pre-mortem (commit step timers and byte stamp)

- The hash misses a change the walk would see: shadow arm fails on one miss; decide still walks the 1st, 9th, 17th commit,
  and between those it trusts the stamp. A miss turns the stamp off for the session.
- The hash is as slow as the walk on some lot: stamp-ms limit 40 in the shadow job and in the script.
- Too few commits compared (all doubt): the script fails the shadow arm with no compared commit.
- The timers cost time themselves: up to 20 short string concats per commit, in both release and new arms.

### Static review (commit step timers and byte stamp)

- Switches off: the old walk decides and no stamp line is written; the queue's release arms require no `recloud-stamp:` line.
- No new slice boundary and no new way to leave a half lot; no save format change; no teleport or faked result.
- Not reviewed by a second reader: the stamp glue (`CiWalk`, `CiLate`, `RecHash`) is covered by the pure-rule selftests only.

## Stamp arm live (2026-12-30)
recloud-commit-sizes-rerun1: with `cloudedrecloudstampdecide` the `ids-walk` step took 4.3-5.2 s (`recloud stage=done max-step-us`) and 5 take-outs ended `frozen-timeout` (30 s cap) [verified, log]. Stamp-off runs: 63-124 slices of 5-15 ms [verified, log]. Cause [inferred]: the native hash called `VirtualQuery` for every aligned word that is not a heap pointer; fixed in source by asking the GC block header first. Not built, not measured. Both switches stay off by default.

## Region cache (rcm1230, 2026-12-30, NOT RUN in game)

Source: `native/ts3native/clouded-writehash.inl`. The array test first asks the GC block header (under 16 bytes of room = not an array), and readable regions are cached, 64 per hashing thread and per call. Offline, 256 MB fake heap: 11.3 s before, 5-7 ms after, same hashes [measured offline]. That this explains the in-game 4.3-5.2 s is [inferred].

Queues: `recloud-commit-sizes-rerun2-1230-ea` (release pins, stamp off) first, then `recloud-commit-stamp-1230-ea` (smoke, shadow, new, new). Both about 30-40 min, quiet machine, not run.

### Pre-mortem (region cache)
- A cached region is freed or protected while the call runs: the read faults, `__try` in `ClRwhHashOne` answers unreadable for that record; no crash.
- The GC room answer is wrong for a real array: it would be hashed as a plain word and an element change missed. Not expected: an array block is at least 16 bytes [inferred from the array header layout].
- More than 64 regions in use: the ring evicts and `VirtualQuery` comes back; slower, same hashes.
- The walk is still slow in game for another cause: the stamp queue forbids `frozen-timeout` and logs `stamp-ms`; switches stay off.

### Static review (region cache)
- Every read of a candidate word still follows `ClRwhReadable`; the header lookup reads only the GC tables, inside `__try` [verified, code].
- The cache lives on the caller's or worker's stack: no sharing between threads, nothing kept between calls [verified, code].
- Shipped settings never reach it: `RecHash` runs only with a stamp switch on, both default off [verified, code].
- No save format change, no teleport or faked result, no new switch.

## Save matrix asked for a line that cannot appear (2026-12-30, `bugfix/stamp-matrix-keepline-1230`, harness only, NOT RUN)

- Cause [verified]: `RecloudCore.Unchanged` returns false (docs/370 §75.10), so every re-clouded lot is a page row and `RcSaveLoad` pages it in before a save. `recloud save keep` is never written.
- Second fault [verified]: no job armed the Sims-gone-at-load census, so the reload case failed with "save_census gave no armed counter".
- Fix: queue `recloud-commit-savematrix-rerun1-1230-ea` requires `recloud save page-in`; `save-matrix.ts` arms `sim_gone_load` and re-clouds before the reload case's ON save, failing by name when no lot is out. No shipped code, switch or default changes.

### Static review

- Diff: `tools/harness/save-matrix.ts`, the new queue, docs. Test-only; no game-side code. The re-cloud runs only with `recloud-first` set and reuses the put-out step the run already starts with.

### Pre-mortem

- No lot can be put out again after the save (visitor, reservation): the job fails by name, not hollow.
- Only the reload case re-clouds; the other cases still save with the lot already paged in.
- The clouded lot's objects are not compared after reload (open).
- Also (triage of chain142): `recloudFirst` counted a re-cloud still running at 180 s as refused and asked another lot, so a late success was lost. Now waits 600 s, and a job still running then fails the case with no further lot asked (self-check added). Job timeout 40 min still covers it.
