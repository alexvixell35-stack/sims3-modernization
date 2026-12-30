# 1005. Off-process save: clouded lots merged into the save by the ts3wrap host (2026-12-11)

Status: static design, nothing built or run. Steam 1.67; EA 1.69 not checked. Ledger: docs/51 §837. Sims: docs/1004.
Carry-save: docs/1001 (branch `feature/clouded-carry-save-1211`). Decision (Rodney, via the coordinator): the helper is Apex's
existing 64-bit `ts3wrap.exe`, no new process.

## 0. Answer

- **Reachable:** 0 lots paged in and 0 Sims built for a normal save, with under about 10 MB extra in the game, but only for lots that
  have a *page file* (a lot that was clouded after being loaded once). **Not today:** the default pages in every clouded lot.
- **Key fact:** a page file is EA's own script format for one lot, with every outside reference already written as a token
  (`RcToken`). So a helper can move it into a save by renumbering. A lot never loaded (born) or straight from an old save has no such
  file.
- **Impossible:** feeding lots one at a time through EA's writer and dropping each. `PersistWriter` only lists objects and serializes
  them all in `End`, so every object must stay alive until the end [verified, PersistWriter.cs]. Also impossible: a save that has
  a lot's contents for a game without our mod, without that lot's script records in the one OBJS blob.
- **The save itself is not the memory problem.** EA's writer hardly moves memory (§4); the page-ins before it do.

## 1. Today

| Lot kind | At a normal save now | Forced by | How common |
|---|---|---|---|
| Born (never loaded) | **paged in** | `kCloudedSaveComplete`, **default ON** in code and tuning: `SbPass` calls `ScPageInAll`, which pages in every row of the native set [verified, CloudedSaveAll.cs:42-70, CloudedSaveBarrier.cs:149] | every lot, every save |
| Re-clouded, unchanged | **paged in** (same) | same | every save |
| Re-clouded, changed | **paged in** | `RecloudSavePageIn` | every save |
| Deferred from a save load (F) | paged in; carry-save would keep it out | carry is OFF (`CarrySaveArmed=0`); travel saves, a touched lot, a missing cache or a held script stack always page in (docs/1001 §3.5) | every save |
| Household, selected, unknown scope | never clouded | - | - |

Save As and the first save after a load follow the same barrier; no special case found.

**Conflict found [verified, static]: carry-save cannot pass with the default.** `CslPageInDeferred` picks a lot to carry, then
`ScPageInAll` in the same pass lists *every* set row, deferred ones included (they are in `g_clSet`, `ClIcCount` returns all), and
pages the carried lot in. No check on `sCarry` is in that path. The carry mark stays set, so the write may also use the old
record for a lot that is now live [not checked: the thunk's own live test]. The carry queues do not switch save-complete off.
Fix before the armed chain runs: `ScPageInAll` skips carried lots, and `ClCarryWrite` refuses a lot that has live objects.

Where the bytes live: born = world file; re-clouded = page files on disk, written by EA's per-lot writer; deferred = copy of the loaded
`.nhd` on disk, **but its script objects stay in the Mono heap** (the OBJS blob is read whole at load). Writer of the save: EA.
Carry peak in the game: the lot's record, twice if packed, freed after the write; sizes are logged, not yet measured.

Far Sims: today `DsBeforeSave` makes every held NPC. With docs/1004 built, a Sim is made only for: pregnant, plumbot, pending career
level change, stashed items, reserved car, alarm failure, or a failed file check. Stashed items may be most NPCs (docs/1004 #23).

## 2. The merge

```
game: EA writes the world, clouded lots empty  -> working copy, closed at 0xAB12FD
game: hands ts3wrap a small table (lots, page files, new indexes of the outside objects)
host: copy to <work>.merge, add the lots, rebuild the index, re-read and verify
game: at 0xAB1363, on OK swap the working copy, EA replaces the old save
      on any doubt: page the lots in, write again; second failure = EA's save error, old save kept
```

The old save is untouched until after 0xAB1363 (docs/1004 §4 V-835-4) [verified]. Post-save merging is rejected: a quit or power cut
would leave a finished save with empty lots, and it needs the old save's bytes while they are being replaced.

What each part needs:

| Part | Merge |
|---|---|
| Lot record `0x4D1A5589` | replace the empty one; patch group, script and stack index per object (built and tested: `ClCarryPatch`) |
| Per-lot `0x05ED1226`, `0xB125533A` | whole records, if cached at page-out; key handles must match (I-827-1) |
| Walls, floors, terrain, routing | EA writes them from the live lot shell; nothing to merge |
| OBJS `0x06B981ED` | decode, append the page's records, rebuild offset, class and key tables, re-encode. No checksum [verified, docs/26 §4] |
| Task stacks | not merged; such a lot pages in |

**OBJS relocation, per record:** object references (+base, or the token's live index), class numbers (merge the two class tables by
name; same field list required), key numbers. Records carry class numbers and references without markers, so the host must parse
every field: the class table gives field codes, and about 15 custom formatters need a hand-written rule (delegates,
lists, hashtables, queues, stacks, strings, script group, Lot, Terrain, SocialRule, shared objects) [verified list]. A class with any
other formatter = that lot pages in.

**The game must supply:** for each token of each page, the live object's number in *this* save. **Superseded 12-22 (§10.1 step 4):** not
by `PersistWriter.AddObject`, which returns a wrong number for an object already listed (handoff save-merge-re-1222 B1), but by one
walk of EA's own writer's object list after `EndSaveObjects` returns (revised again 12-22, lane U1). About 12 bytes per used token in
native memory and a temporary managed map of the used tokens' objects: tens of KB per save, a few MB at the 65,536-line cap [inferred].

**The hard rest, not solved:** (a) the lot's alarm manager and (b) live objects whose fields were cleared at page-out belong to *live*
records. Their lists must gain entries for the merged objects, i.e. the host must edit records EA just wrote. Safe first rule: a lot with
any such link pages in. How many lots that leaves is unknown; stage 0 counts it. If it is most of them, this design is dead.

Options compared:

| Option | Lots paged in | Extra game memory | Verdict |
|---|---|---|---|
| A. Host merges files (above) | 0 for page-file lots | <10 MB [inferred] | **chosen** |
| B. Host streams bytes into EA's writer through shared memory | 0 for native parts | 2 MB mapped, plus **the OBJS part still has to be written inside `End`** | no: hooks EA's writer, same relocation work |
| C. Merge after the save | 0 | same as A | no: crash window loses lots |
| D. Page in, write, drop, lot by lot | all | one lot for the native part, **all lots' managed objects until `End`** | no: impossible as asked |
| E. **Rejected by Rodney 2026-12-22.** Save lots empty + sidecar (`kCloudedSaveComplete=False`) | 0 born / unchanged; changed and F still page in | 0 | **exists today, no code.** Without our mod those lots are empty. Rodney relaxed exactly this for Atlas (11-26) |

## 3. ts3wrap as the helper

Read in Apex main (copy of 2026-12-06), `native/ts3wrap/oop_plugin.h`, `oop_host.cpp` [verified].

- **Has:** x64 process started by Apex; shared section `Local\ApexOopHelper-<pid>`, 8 slots of 256 KB (2 MB in the game); two workers; host
  death seen by the game; a **plugin point**: `[oop] plugins = ["name.dll"]`, loaded from its own folder, service ids 16-31, ABI version
  check. **Does not have:** any page bytes. Atlas's page store (Atlas docs/025) is a design.
- **Default:** the restart host is **off** (`restart_host`); Atlas's installer turns it on. A player with only our mod has no helper.
- **Trap:** a call has a 2 s timeout and one timeout disables *every* Apex service for the session. So the merge must be "start job" plus
  polling on the plugin's own thread; a handler must return in milliseconds.
- **Lifetime:** tied to the game pid. During a merge it must finish or stop before writing over anything: it only writes `<work>.merge`.

| Work | Whose |
|---|---|
| Merge + verify plugin DLL (x64) | ours, shared with Atlas; Atlas can load the same file |
| Index table, hook at `0xAB1363`, fallback | ours (ts3native, ts3fixes) |
| ts3wrap, channel, plugin loading | Apex: no change needed, only the two settings. `0xAB1363` owner check with Apex first |
| Page files | today ours; Atlas's store later reads the same format |

- **No host, host dead, wrong version:** at the save we know before EA writes, so the old path runs: page in and save in full. Host dies
  *during* the merge: same, plus a second write. Never refused just because the helper is missing. With Atlas (which requires it):
  page in if it fits, else refuse and keep the old save.
- **Antivirus:** `ts3wrap.exe` ships already, but **our plugin DLL is a new unsigned file**, so the risk is lower, not gone. A blocked DLL
  shows as "missing" in the channel and takes the fallback.
- **Steam and EA:** not verified for ts3wrap on 1.69; the same Apex package serves the EA app [inferred]. One check before any EA switch.

## 4. Memory during a save

From 1,612 save-start / save-end pairs in our logs (all builds, copies possible; **samples before and after EA's write, not the peak
inside it, and taken after the page-ins**) [measured]:

| | median | worst 10% | worst |
|---|---|---|---|
| Private memory | 0 MB | +32 | +53 |
| Largest free block | 0 MB | -32 | not read |
| Mono heap size (never shrinks) | 0 MB | +32 | +64; grew in 411 of 1,612 (25%) |
| Free space inside the Mono heap | -24 MB | -43 | not read |
| EA heap | 0 MB | +2 | +8 |

So EA's save uses about 24 MB of script memory, usually already inside the heap. **Nothing here is worth moving to a helper**, except
the OBJS buffer (9 MB raw in Bridgeport; grows by doubling, so up to about 3x for a moment [inferred]), which cannot move without
replacing EA's writer. Compression and file copies work on small pieces. The lot thumbnail and buffer peaks: not measured.

The page-ins: 2-8 MB a lot [docs/381 estimate] and about 250 ms a lot (11 lots 2.7 s, 8 lots 2.2 s) [measured]. 11 lots = 22-88 MB,
50 = 100-400 MB, most of it never given back by the Mono heap. This is the whole problem. Atlas cannot save this way.

## 5. Risks

| Risk | Solution | Detection | Fallback | Test |
|---|---|---|---|---|
| Wrong renumbering: loads silently as another object | parse every byte; all-or-nothing per lot | host re-reads the result with separate code: each appended record parses to exactly its length, references in range, classes equal the page's, each lot object's index points at a record of the class in the page | page in, rewrite | merge a page back into the save it came from: equal object graph; 20 kept saves; byte-flip mutants |
| Helper dead, blocked, old version | asked before EA writes | channel state, ABI, tag | full page-in save | kill ts3wrap before and during the merge |
| Merge hangs | job + polling, 10 s ceiling | poll | page in, rewrite | stall switch |
| Disk full | size check first; only `.merge` is written | write or read-back error | delete `.merge`; page in, rewrite; then refuse | small test volume |
| Power cut | old save stays until 0xAB1363; swap is one rename | - | EA's `.backup` | kill at each step |
| Page file missing or damaged | checksum in the sidecar, checked **before** EA writes | check | no source: refuse, old save kept | delete a page |
| Page file of another session or save | pages keyed by save and generation | key | page in | Save As, load older save |
| Page older than a game or mod update | class field lists must match | class check | page in | changed class |
| Travel save | not merged (EA ignores the result there) | - | **page-in as today**, so Atlas travel stays unsolved | travel job |
| EA 1.69 | addresses unmapped | install line | off | one run |
| Mod removed | contents are EA classes only; tokens never get in | verifier: no class of ours | - | no-mod load |
| Two copies of an object id | ids reserved while clouded (docs/418 §9.1) | verifier: ids unique in the file | page in | id collision repro |
| NRaas or other tools touching the save | all come through the same save call; nothing is written after EA's copy | hash at swap | page in | Saver job |
| Household, selected, unknown scope | never clouded; checked again in the table | counter 0 | never merged; page in | selftest mutants |
| Stale lot state | catch-up at the next page-in (docs/418 §4.1) | - | - | 3-day job |

## 6. Plan

Today's reach of the goal: **0% with defaults** for lots, 0% for Sims. Carry-save (with the fix) + docs/1004 + option E: roughly 60%
[estimate]; the merge: roughly 85%. Left: travel, linked lots, NPCs with stashed items, the Mono objects of F lots.

| Stage | Work | Agent min | Runs | Stop if |
|---|---|---|---|---|
| 0a | Fix the carry / save-complete conflict (§1) | 20 | the 5 armed carry queues | - |
| 0b | **Measure:** log at a save per lot: kind, page file, links (alarms, cleared fields, stacks), MB before and after the page-ins | 25 | 1 | under 20 MB for all lots: do nothing more |
| 1 | **Rejected (Rodney, 2026-12-22): never-changed clouded lots are always saved with their data, never empty.** Was: option E for born and unchanged lots. Switch exists (`kCloudedSaveComplete`) | 10 | 2 (round trip, no-mod load) | Rodney says no to empty lots without the mod |
| 2 | Offline tool: parse a page and a save's OBJS fully, print coverage by class | 60 | 0 | over 1 in 5 lots unparsable, or over half have links (0b): **drop the merge** |
| 3 | Offline merge + verifier, as a command-line tool on kept saves | 120 | 2 loads without the mod | any wrong object after 2 fix rounds |
| 4 | Plugin DLL, hook at `0xAB1363`, fallback | 90 | 6 | save takes longer than the page-ins it replaces |
| 5 | Travel, EA, Atlas | 90 | 4 | - |

New switch `[Clouded] SaveMerge`, default 0.

**Thursday 12-17, safe:** 0a, 0b, and stage 1 as an opt-in if Rodney agrees. docs/1004 only if its own gates pass.
**Not Thursday:** the merge (stages 2-5), travel saves, EA. Writing the main save file with our own code needs weeks of
saved-game checks, not days.

**Answered 2026-12-22 (Rodney, relayed by the Alienware, PR #3 7944841158): no.** Clouded lots that never changed are never saved empty; they are always saved with their data. The old question: may a normal save leave never-changed clouded lots empty for someone who removes our mod? He said yes for
Atlas saves (11-26); the 12-05 save-complete default says no for ours.

## 7. Not checked

The peak inside EA's write; `ClCarryWrite` on a live lot; how many lots have links; ts3wrap on EA 1.69; whether EA holds the working
copy open at `0xAB1363` (close seen at `0xAB12FD`, docs/1004).

## 8. Near term: the same merge, in process (Rodney, 2026-12-11). Replaces §3 and stages 3-4 as the first build

ts3wrap comes later with Atlas. The merge of §2 runs in ts3native at `0xAB1363`: EA has written and closed its working copy, the old
save is untouched. No page-in, no Sim (docs/1004), nothing in the Mono heap except the index table of §2.

**Streaming "into EA's writer" is possible only for the native lot record, not for the script blob** (§0, §2 option B). So we stream
into EA's finished file instead: read `<work>`, write `<work>.merge`, swap.

Game memory at the peak, all native, freed before the save returns [estimate from sizes in docs/26]:

| Buffer | MB |
|---|---|
| Copy buffer, fixed (1 read + 1 write) | 1 |
| One lot's page, one at a time, reused (largest seen 1 MB) | 1 |
| Unpack window and parser for EA's OBJS, streamed, never whole | 0.5 |
| Record offset table: since 12-22 spilled to `<work>.merge.offs` and read back through a 64 KB buffer (docs/handoff/save-merge-core-1222.md); was about 300,000 x 4 bytes in memory | 0.06 |
| Class, key and file index tables | 1 |
| **Total** | **about 5; hard cap 8, over it = page in instead** |

It does not grow with the number of lots, except 4 bytes a record. The merged OBJS is written unpacked, so no packing buffer and no
second pass (the save file grows by about 6 MB in Bridgeport). Stage 2 must check that EA loads an unpacked OBJS record.

**One interface, the only thing ts3wrap takes over later:** `SaveMergeRun(jobPath, &cancel) -> code`. The job is a file beside the
working copy: work path, output path, lots with their page files, and the token-to-index table. The code returns `OK`, `REFUSED` or
`FAILED`, and only ever creates `<work>.merge` (and, since 12-22, its spill file `<work>.merge.offs`, deleted when the writer closes it, also on a kill). No game calls, no shared pointers, plain C++ that builds for x86 and x64. In process it
runs on a worker while the save waits; under ts3wrap the plugin calls the same function with the same job file. The
saved file is the same either way.

Plan change: stages 0-2 stay; stage 3 builds `SaveMergeRun` as a command-line tool (120 min); stage 4 = call it from ts3native plus the
fallback (60 min, 6 runs); the ts3wrap plugin is stage 6, about 40 min, with Atlas. Thursday's list does not change.

### 8.1 Who owns `0xAB1363` (2026-12-11)

Ours. `[SaveWrite]` (`savewrite.cpp`, `SAVE_COPY_SITE`) already rewrites that `E8` call to time EA's copy step [verified, source].
Apex takes only `0xAB12AF` of the six save call sites (docs/148 §7a) [verified in our docs, Apex's own source not re-read]. So the merge
is called from that existing hook, before it calls EA's copy; no second patch at the address.

## 9. Occupied NPC homes: stubs (inferred, not built)

Everything here is [inferred]; nothing is built. An occupied NPC home's script objects are gone while it is clouded, and such a home has
the most live links (residents, household, alarms).

- **Stubs.** For each cleared link or lost alarm, put an empty object of the same class there just before EA's write and remove it in
  `finally`. EA numbers the stub; the merge swaps the stub's record for the stored one. So no record of a live object is edited.
- **Risks:** classes that cannot be empty; EA code running on a stub; a missed removal (check: the stub count after the write is 0). A
  lot that fails any of these pages in.
- **Stop if** over a fifth of the linked classes refuse to be empty: drop stubs.
- **Residents** use docs/1004's alarms.
- **An NPC standing on a carried lot:** unseen and passing docs/1004's checks = far-hold it before the save; otherwise page the lot in.

Stage 0b therefore also counts NPC homes, links per class and NPCs on lots (`kCloudedSaveMergeMeasure`, default off).

## 10. Build plan, 2026-12-22 (Rodney chose the merge)

Rodney (12-22, on the clouding audit): "We implement this then. And can we do it off thread or off process?" Answer: **off thread
now, off process later.** The merge of §8 runs in ts3native on a worker thread, started from our existing `[SaveWrite]` copy-site hook
(`SaveCopyHook`, §8.1); the sim thread waits with a ceiling. The same `SaveMergeRun(job, &cancel)` becomes a ts3wrap plugin later
(§10.8) for saves over the in-process 8 MB cap. Static plan only: nothing here is built or run. Base `duet/save-merge-1222` @e85e45cee;
every file:line below is at that sha. [v] = verified in code or in a doc's verified row, [i] = inferred, [new] = to build.
**Revised 12-22 (lane T2)** for the Alienware's static read (`docs/save-merge-re-1222` @65b2c3b22, docs/handoff/save-merge-re-1222.md,
"[v RE]" below = verified there in IL, decompile or disassembly, not re-read here): the token table moved out of EA's per-lot write to
after `End` (B1, step 4), the job format is 2 (map lines carry the class, checked by the core), and a redo runs only after our own
refusal (B2, §10.3). Core changes of this revision: branch `duet/save-merge-tokens-1222`, savemerge.cpp / verify.cpp / test.cpp.
**Revised 12-22 (lane U1)** for the Alienware's answer on PR #3 (comment 7951609804, Steam 1.67, read in disassembly and IL; "[v U]"
below = verified there, not re-read here): `End` does not clear `mVisited`, but `EndSaveObjects` then calls `PersistWriter.Dispose`,
which does, so a visited-table lookup after the call misses every object. Step 4 now reads the writer's ordered object list
(`mObjectsInOrder`, which `Dispose` leaves) instead; no core change was needed (below the map-check table).
**Revised 12-22 (lane V4, docs only)** for the Alienware's review on PR #3 (comment 7954082504) and its locate of the End invoke
(7951609804): the `EndSaveObjects` invoke site is known [v, Alienware 7951609804] (invoked by name inside the script-context save
function through a virtual call; slot and address in that comment, not here); its native caller is still not found. Option (ii), the
list read after the call, is confirmed (7954082504: `Dispose` clears `mVisited` and keeps `mObjectsInOrder`). Still to prove
(7954082504): list index = save record number, and step 4's 0.1-0.3 s cost (§10.5 save-level items).

Names used below: **S** = `Saves\<name>.sims3` (the old save, a folder), **B** = `S.backup`, **W** = EA's working copy
`<TS3 user folder>\CurrentGame.sims3` (docs/15 step 3; its location is [i] there), **W/nhd** = the world file in it, **M** =
`W/nhd.merge` (the only file the core creates, savemerge.h), **J** = the job file `<TS3 user folder>\ts3native-merge.job` (outside W, so
EA's folder copy can never carry it into S; same volume as the backup temp folder, savewrite.cpp:224-225).

### 10.1 Sequence at a save

| # | Step | Thread | Code |
|---|---|---|---|
| 1 | **Pick**, settle pass 1, before any page-in: one verdict per row of the clouded set, first hit wins (table below). Picked lots: native mark (lot, gen), managed `sSmPlan[id] = gen` | sim (managed, inside `SbRun`) | [new] `SmPickAll(travel, kind)` called at CloudedSaveBarrier.cs:289, ahead of `CslPageInDeferred` / `RecloudSavePageIn` / `ScPageInAll` (:289-291 [v]); sticks for the save |
| 2 | Settle as today; every page-in path skips planned lots (§10.7, six places); a planned lot that pages in anyway leaves the plan | sim | `SbPagedNote` (CloudedSaveBarrier.cs:132-140 [v]) also drops the merge mark [new] |
| 3 | Snapshot, guard, EA's write starts | sim | unchanged |
| 4 | **Token -> index table, after EA listed and wrote every object.** Around EA's `EndSaveObjects` (LoadSaveManager.cs:446 [v RE]), which runs `End` and then `PersistWriter.Dispose` ([v U]). **Before the call**, managed `SaveMergeGrab()` keeps its own reference to the current writer (`mObjectGroupWriter`, read by reflection as `RcSeed` does, CloudedRecloud.cs:1383-1384 [v]), binds by reflection the writer's `mObjectsInOrder` list and, on its entry type, `mReference` and the entry's object field (names from 7951609804 / the IL; any one missing = refused), and builds the **needed set**: one entry per distinct live object among the *referenced* tokens of every planned lot's page (list from the page scan, §10.5; object from the live maps, as the pick), a `Dictionary` keyed by reference identity (`RuntimeHelpers.GetHashCode` + `ReferenceEquals`, as `FastRefTable`, never the object's own `Equals`), value -1. **After the call returns** (`End` has listed and serialized every record, numbers never change once given, handoff Q6 [v RE]; `Dispose` has cleared `mVisited` but leaves `mObjectsInOrder`, [v U]; our reference keeps the writer and its list alive although `EndSaveObjects` nulls the static), managed `SaveMergeTable()` walks `mObjectsInOrder` **once**, in order: list index = save record number (0-based, the core's `map` value) [stated in 7951609804; still to prove, 7954082504, §10.5]; an entry with `mReference >= 0` is EA's reference record for an object listed again (B1), not the object's record, and is skipped [v U]; for any other entry whose object is in the needed set, value = index (a second non-reference entry for one object = refused [new, defensive]); the walk stops early once every needed object has its number. Then, per planned lot, per referenced token: native gets (page record, value, `GetType().FullName`) by an op; value -1 (the object was not in the list, or only as references) = miss. Both calls drop the writer reference and the needed set in `finally`. **Never `AddObject` or `GetObjectIndex` for a token, and no lookup in `mVisited`** (empty after `Dispose`). Not found, a generic or static kind, the list null or a bound field missing, or an op error: native marks the job refused and names the lot (`smTokMiss`); the copy hook then returns 0 (§10.3). **Cost:** one pass over at most every record of the save (188k-303k OBJS records, docs/09, docs/15; reference entries included), per entry one reflected field read and one hash probe, `mReference` read only on a hit; about 0.1-0.3 s per save on the sim thread at 0.3-1 µs a reflected read [i, not measured, still to prove (7954082504); the log line `save merge: table ms= entries= tokens=` (§10.6) measures it in the round-trip queues], less with the early stop. **Memory:** no copy of EA's list (EA frees it a few ms later than vanilla, after our walk); the needed set holds at most one entry per used token's object (cap 65,536 lines, `MAX_MAP`, savemerge.cpp:21 [v]): a few KB typical, about 2.5 MB at the cap [i], freed before EA closes W | sim, inside EA's native world save, around `EndSaveObjects`, before W is closed | [new] a native wrap of EA's `EndSaveObjects` invoke in the script save context (the sibling of the Begin invoke, docs/399 §18.2 item 2; site known [v, Alienware 7951609804]: EA invokes `EndSaveObjects` by name inside the script-context save function, through a virtual call whose slot that comment gives; the native caller of that function is not found yet, §10.5), the before-call running `SaveMergeGrab`, the after-call `SaveMergeTable`; no hook inside `EndSaveObjects` (option (ii) of 7951609804, confirmed by the Alienware in 7954082504; option (i), a read between `End` and `Dispose`, would need one and is not used); `SaveMergeGrab` / `SaveMergeTable` bound by name with the `CarryEmit15` handshake (clouded-carry.inl:210-213 [v]); the table stays in native memory (12 bytes a line + a class-name pool, at most 65,536 lines) until step 7. The per-lot write site is no longer used by the merge: a planned lot gets EA's own write of the empty live lot, as any lot |
| 5 | EA commits and closes W (docs/15 steps 5-6; `End` already ran inside step 4's call) | sim | unchanged |
| 6 | Backup step: B = copy of S, flushed (docs/15 step 8; our worker copy, savewrite.cpp:249-281 [v]) | sim + backup worker | unchanged |
| 7 | **Copy hook entry.** Stray guard (any `*.merge` in W: delete; cannot = return 0). No plan: EA's copy as today. Plan: job refused at step 4, or no complete table for this save (a save serial set by `SaveMergeTable` on success): return 0 (§10.3). Else wait (max 2 s) for page flushes in flight of planned lots; write J from the native table (`savemerge 2`, `work W/nhd`, `out W/nhd.merge`, per lot `lot <id> npc <page path>` then its lines `map <page record> <save record> <class>`, `end`; job format 2, savemerge.cpp head comment on this branch); note W/nhd size and write time; free disk >= 2 x W/nhd + 16 MB, else return 0; start the worker (256 KB stack reservation, as the backup worker, savewrite.cpp:243) | sim | `SaveCopyHook` (savewrite.cpp:611-621 [v]) [new body] |
| 8 | `SaveMergeRun(J, &cancel)`: writer, then verifier; writes only M, deletes it on any code but OK (savemerge.cpp:702-714 [v]) | **merge worker** (plain C++, no game call) | core [v built, offline] |
| 9 | Sim thread waits: `WaitForSingleObject(worker, 10000)` under `UdWait("the save merge worker")`. Timeout: `cancel = 1`, wait max 2 s more (the core polls on every 64 KB, savemerge.cpp:171, 186, 195 [v]); still alive = session broken | sim | [new] |
| 10 | OK and W/nhd unchanged: `MoveFileExW(M, W/nhd, REPLACE_EXISTING + WRITE_THROUGH)`, then EA's copy (step 9 of docs/15) and EA's final step. Anything else: **EA's copy is not called**, the hook returns 0 (§10.3) | sim | [new] |
| 11 | After EA's save returns: marks and maps cleared, J deleted, one log line, counters; `ClSavePost` writes manifest and defer list with the merged lots as lots in the file (§10.7) | sim | `SaveGameHook` (savewrite.cpp:494-545 [v]), `ClSavePost` (clouded.cpp:2724 [v]) |
| 12 | Managed: `r != 0` with merged lots = written again with no merge and every lot paged in (§10.3) | sim | `SbRunTwice` (CloudedSaveBarrier.cs:184-201 [v]) |

Why after `EndSaveObjects` and read only (12-22, B1; read point revised by lane U1): `PersistWriter.AddObject` on an object that is already listed appends a reference record
at N and returns N-1, the record before it [v RE, IL and PersistWriter.cs]. A table built by `AddObject` (the 12-22 morning plan)
therefore pointed at an unrelated record when the token's object was already listed, and when we listed it first, EA's own later
`SaveObject` / `SaveObjectGroup` for that live object got N-1 and the load binds the wrong script object (`BindLoadedObject`, a plain
index): the save succeeds, every index is valid, the verifier cannot see it. Reading the list adds nothing to the writer, so EA's
numbering stays exactly vanilla. Why after `End` and not at the start of `EndSaveObjects` (the handoff's fix): at the start only the roots that native
listed through `SaveObject` / `SaveObjectGroup` are numbered; `End` appends every object first reached through a field (docs/26 §1.2
[v]), so a token for an object that is not a root (a `SimDescription` or `Household` is likely one [i]) would always miss there. A
number given before `End` is the same after it (Q6 [v RE]). Why the list and not `mVisited` (lane U1): `End` leaves `mVisited` but
`EndSaveObjects` disposes the writer right after it and `Dispose` clears `mVisited`, so after the call every lookup misses [v U]; a
read between the two needs a hook inside EA's `EndSaveObjects` (option (i)), the list read needs none (option (ii), confirmed by the
Alienware, 7954082504). Why not `GetObjectIndex`: on a miss it **adds** the object and returns its new 1-based number, and returns 0
only for null, an object that cannot be saved or another group's object [v U]; docs/26 §1.2 [v] is right, the handoff
save-merge-re-1222's "0 = not saved" line is wrong (7951609804). Calling it for a token would list our token's object, which is B1
again. The writer exists from `BeginSaveObjects` (a new one each call, docs/51 V-827-11 [v]) until `EndSaveObjects` nulls the static:
we hold our own reference across the call, and that reference is what keeps `mObjectsInOrder` readable after `Dispose`. Why only referenced tokens: a page-out gives *every* outside object a
token record (CloudedRecloud.cs:1375-1376 [v], "whether the lot refers to it or not"), thousands per page, and the core takes at most
65,536 `map` lines per job (`MAX_MAP`, savemerge.cpp:21 [v]); an unreferenced token record is simply dropped by the core (no map =
`newRec -1`, savemerge.cpp:425-433 [v]), and a reference to a dropped record refuses (handoff save-merge-core-1211 design 4).

**The core checks the table [v built and run offline, `duet/save-merge-tokens-1222`; no game].** Job format 2: each `map` line names
the class of the live object (`Type.FullName`; token kinds are never generic, `RcTokenFor`, CloudedRecloud.cs:1301-1316 [v]). The
writer (savemerge.cpp: `readBase`, `Merge::mapCheck` as the save's OBJS streams by) and the verifier (verify.cpp, its own parser, no
shared code) each refuse, with the lot id in the reason:

| Map line | Writer | Verifier |
|---|---|---|
| names EA's reference record for an object listed twice, an empty record, or a record of another class | `not an object of class` | `not an object of its class` |
| a page token named twice in one lot (a duplicate line) | `token N mapped twice` | `a page token mapped twice` |
| one save record named by two tokens of one lot (one live object has one token per page, `RcSeed` [v]; two lots may share one) | `named by two tokens` | `mapped twice in one lot` |
| a save record past the save's records | `map names save record N of M` | `outside the save` |
| a page record that is not a token | `not a token` | `not a token` |
| a token the page uses with no line (its object was not in the save: step 4 refuses first) | `a record of the page points at a dropped or unmapped record` | `unmapped` |
| a line without its class, or job format 1 | `without its class`, `job version` | `job map line`, `job version` |

Every case ends REFUSED with no `.merge` left. The verifier's column is tested on files the writer wrote with its own checks off
(`g_smMapChecksOff`, test builds only), or on a good file against a changed job. That EA's entry for a repeat listing is a top-level
`Ref` record (tag 1 + a 4-byte index) and a thrown record an empty `Null` one is how the fixtures model them [i]; the check refuses any
record that is not an object of the named class, so the exact form does not matter. **Not caught offline:** two live objects of one
class swapped (two Sims): the B1 game test and the mod-off load census (§10.9).
**Lane U1 (list read): no core change.** A number taken from list order that lands on EA's reference entry for a repeat listing, on
an empty record or on a neighbouring record of another class is already refused by the first row of the table (writer and verifier,
fixtures test.cpp:184-187); one past the save's records by the out-of-range row. The job format stays 2.

Pick verdicts (step 1), in this order; each non-merge verdict has its own counter (§10.6):

| Verdict | Lot |
|---|---|
| off | either switch off, native not ready, session broken (§10.6) |
| kind | travel save, move save, travel hold, or the redo pass; only `CloudedSaveGuardCore.kGame` / `kBackground` merge (CloudedSaveGuardCore.cs:106 [v]) |
| carry / today | an F lot (save-load deferred): the carry path, unchanged. A row without a page file (born): pages in (save-complete) (option E is rejected), unchanged |
| exempt | `CarryExempt(lot)` true: active household's home or lot, a player Sim on the lot, a deed the household holds, household-held objects, unknown (CloudedCarry.cs:27-35 [v]); never merged, also checked again by the core's `npc` word (savemerge.cpp:5 [v]) |
| warp | `CbWarpPageIn(id)` (CloudedSpecial.cs:139 [v], docs/370 §234) |
| touched | any live object or any Sim on the lot now (as `CarryTouched`, CloudedCarry.cs:41-44 [v]); kept objects (row `CL_KEEPS`) |
| pagecheck | the page header check (CRC, length, lot, gen, game, world, build: `ClPageFile`, clouded.cpp:2087-2105 [v]) is not good |
| scan | no finished page scan for this (lot, gen), or its verdict is not clean (§10.5) |
| links | this session's page-out link scan for this (lot, gen) is not "none" (unknown counts as linked) |
| tokens | a referenced token is a static kind, or does not resolve now through the live maps to a live object EA writes anyway |
| refused | the core named this lot in this session (§10.3) |
| cap | the session's last merge was over the core's cap: no merge this session |
| **merge** | all of the above passed |

### 10.2 Crash safety

**What EA already gives [v]:** EA writes only W during the write; S is replaced only by the copy step, after a full success (docs/51
I-827-5, V-827-11); a false result from the copy call goes to EA's failure path with S untouched (docs/51 V-835-4, docs/1004 §4:
"working copy kept as `<name>.sims3.bad`, the old save not touched"). B is copied from S and flushed one step before the copy (docs/15
step 8, savewrite.cpp:7-8). The copy step deletes S and copies W into it (docs/15 step 9, savewrite.cpp:9): EA's own window in which S
is incomplete, covered only by B. **What EA does not give:** anything about W's content. EA would copy an unmerged W over S without a
blink. So the merge adds one rule, and every step below rests on it:

> **Invariant.** With one or more lots planned, EA's copy is called only after the swap succeeded on an M the verifier passed, the
> token table of this save was complete and not refused (step 4), and W/nhd did not change since the job started. Every other outcome
> returns 0 without calling it and sets `g_smOurZero` (§10.3). No `.merge` file is in W when EA's copy runs. **A redo runs only after
> our own 0**, never after EA's copy was called (B2).

| Kill, crash or full disk at | On disk afterwards | The game loads |
|---|---|---|
| Pick, page-ins, EA's write (before W is closed), including the token table after `EndSaveObjects` (step 4: managed walk + native memory only, nothing on disk) | S whole; W partial; B the previous backup | S (vanilla) [v] |
| Token miss at step 4, the save goes on | W whole **without the planned lots**; the job is marked refused; no J yet | the copy hook returns 0 without EA's copy (S kept, `S.bad` = W), then the redo; a kill on the way = the rows below |
| Backup step | S whole; B partial or gone | S (vanilla) [v] |
| J written, worker starting | S whole; B = S; W whole **without the planned lots** (EA wrote them empty); J | S. W is never offered: the next load copies S over W (`LoadCopyHook`, savewrite.cpp:388-392, same copy function in the other direction [v]; that it deletes W first is [i] from docs/15 step 9). J: deleted at the next copy hook |
| During the merge | as above + M partial, its header still zero (written last, savemerge.cpp:653 [v]): not a valid package | S; M is wiped with W at the next load [i] and by the stray guard at the next copy hook [new] |
| Full disk in the merge | the core's write fails, FAILED, M deleted (savemerge.cpp:712 [v]); hook returns 0; S.bad = W without the lots; the redo then also needs disk | S (the redo's own failure = EA's error, S kept, V-827-11 [v]) |
| At the swap rename | W/nhd is the unmerged or the merged file, never half (one directory entry in one folder [i]: NTFS behaviour, Windows does not document it as atomic) | S |
| After the swap, during EA's copy | S deleted or partial; B = old S, flushed; W/nhd merged and complete | B, as after any vanilla crash in the copy [v docs/15]. Unchanged by us |
| EA's copy **fails** (disk full, a locked file) after the swap | S gone or partial (EA deletes the folder first, then copies file by file [v RE, B2]); B = old S; W merged | B. **No redo** (§10.3): a second save would run the backup step again over B with the partial S |
| During EA's final step | S merged and complete | S |
| Power cut after a success | M was flushed twice by the core (savemerge.cpp:688-689 [v]) before the rename (write-through); EA flushes every copied file; `[SaveFlush]` deferral as today (savewrite.cpp:284-291 [v]) | as today |

So no **save** (S) ever lacks lots: S is either the old save or EA's copy of a merged, verified W. An unmerged W exists only in W and,
after a refused merge, in `S.bad` (EA's failure path copies W there). `S.bad` is not offered by the load menu [i, not checked: the menu
lists `.sims3` folders]; queue `save-merge-redo` checks it and the log names it. Answer to "does EA's own copy/backup already give
this": **yes for S [v], no for W**, hence the invariant.

### 10.3 Fallback

**A second EA write cannot start from the copy hook [i, safe choice].** The hook runs inside EA's native save function, below EA's
static save forwarder, which our barrier wraps (`SbRun`); W is closed and EA's script writer has ended. A new write must start from
the forwarder again, on the same sim thread that is still inside the first one; our own save gate refuses an inner normal save
(CloudedSaveBarrier.cs:159-163 [v]), and nothing in our code or docs has ever re-entered EA's save. The barrier also cannot know the
merge result before EA writes. Chosen, in two layers:

1. **Decide before EA writes** whatever can be decided (the pick, §10.1), so a failure after the pick is rare.
2. **After the pick, fail the save and let the barrier write it again, but only when our hook refused.** A token miss or no complete
   table (step 4), REFUSED, FAILED, timeout, a changed W/nhd, a failed swap or an undeletable stray M at the copy hook: the hook returns
   0 **without calling EA's copy** (V-835-4 [v]; EA's failure path then copies W to `S.bad` and leaves S, handoff Q1 [v RE]) and sets the
   native flag `g_smOurZero` [new], cleared at every hook entry. The 12-22 morning route for a token miss (`ctx+0x14 = 0` at the per-lot
   write, I-827-5) is gone: the table is now built after `EndSaveObjects`, where that per-lot context no longer exists, so the miss can only fail at
   the copy hook (after the backup step, which is harmless: B = S). EA returns an error to the forwarder. `SbRunTwice`
   (CloudedSaveBarrier.cs:184-201 [v]) redoes only when the op `SaveMergeOurZero()` [new], read after EA's save returned, answers 1:
   `CloudedCarryCore.Redo(travel, carried, r)` (CloudedCarryCore.cs:37 [v]) is called with `carried + merged`; a flag `sSmRedo` (as
   `sCarryRedo`) makes every pick answer "kind", so every lot pages in as today; `RedoWrite` keeps the rule that no lot may be out.
2a. **No redo after EA's own copy failed (B2, handoff save-merge-re-1222 [v RE]).** EA's copy deletes S first and then copies file by
   file; a failure (disk full, a locked file) leaves S gone or partial, B the only good copy, and returns the same code as our refusal,
   so `SbRunTwice` cannot tell the two apart from `r`. A second save runs EA's backup step again when the world file exists in S: it
   deletes B and copies the partial S over it, so the last good save is lost. Hence the flag: with `g_smOurZero` clear and `r != 0` (EA's
   copy was called and failed): no redo, B kept, log `save merge: EA's copy failed, no redo; <name>.backup kept` (file names only),
   counter `smEaCopyFail`, the player sees EA's own error. **The same hole is in today's carry redo** (`Redo` runs on any `r != 0` with
   carried lots, CloudedSaveBarrier.cs:187-188 [v]); carry is off by default (`CarrySaveArmed` 0, clouded.cpp:4108 [v]), so it is an open item for
   the carry path, not this build.
3. The lot the core or step 4 names (the core's lot-level refusals carry the lot id, e.g. savemerge.cpp:436, 604, 608 [v], and on
   this branch every map refusal starts `lot <id>:`; `SaveMergeWhy`) goes to
   `sSmRefused` for the session; a save-level refusal (cap, OBJS size, job) turns merging off for the session. So one double write per
   cause per session at most.
4. **Second failure:** EA's own "save failed" message, S untouched (V-827-11 [v]); counter `smRedoFailed`.

Cost of the fallback: today's page-ins plus one wasted EA write and merge. Atlas cannot afford page-ins at all; with Atlas the second
layer becomes "refuse, keep S" (later, not v1).

### 10.4 Page file lifetime

- **Name and key [v]:** `<guid dir>\page.<lot 16 hex>.<gen 8 hex>.pkg` + `.hdr` (clouded.cpp:356-357); the header holds CRC, length,
  lot, generation, game guid, world and build (clouded.cpp:2087); pages are immutable and a re-cloud takes the highest generation + 1,
  never a gap (clouded.cpp:374); a page stays while a kept manifest or the live set names it (clouded.cpp:365, 698-700). The job names
  the page of the live row's (lot, gen); the pick checks the header; the core reads the bytes again on the worker.
- **No change during the merge [i, by thread ownership]:** page-in is synchronous inside one script call on the sim thread
  (clouded.cpp:29-30 [v]); re-cloud slices run in `RcStep` on the sim thread; the barrier is frozen (`sSaveBarrier`,
  CloudedSaveBarrier.cs:117 [v]); and the sim thread sits in the copy hook for the whole run, the save being synchronous
  (savewrite.cpp:132 [v]). The other threads that touch page files: the prune worker deletes only pages no manifest or live row names
  (planned lots are live rows) and the flush worker only flushes. The core opens a page with read sharing only (savemerge.cpp:56 [v]),
  so a flush handle still open fails the open: FAILED, fallback. Hence the wait for planned lots' flushes in flight
  (`g_coFlushIds`, clouded-offload.inl:78 [v]) at step 7.
- **Save As:** same game guid, same page folder; manifests are keyed by guid + clock (clouded.cpp:25-28 [v]), so the live row's page is
  right for the new name too. With no old save of that name EA has no backup to make (savewrite.cpp:217 [v]); the copy hook is the same.
- **Loading an older save:** its manifest names the generations it was saved with, and those pages are kept (paged manifests are never
  pruned, clouded.cpp:698 [v]); later re-clouds take max + 1, so a merge after that load reads exactly the page the live row names.
  A page of another game guid, world or build fails the header check: page in.
- **A page older than a mod or game update:** classes match by raw type bytes, same name with other fields refuses
  (handoff save-merge-core-1211 design 4 [v built]).

### 10.5 Open blockers and stage 0b

Rule: **any of these, or not knowing, = that lot pages in.**

| Blocker (handoffs) | Verdict comes from |
|---|---|
| Live records holding a page object: fields cleared at page-out | this session's page-out link scan (`SmmPageOut`, CloudedSaveMergeMeasure.cs:73-99 [v]), kept per (lot, gen); a page from an earlier session has none: unknown |
| Alarms in the global or the lot's alarm manager owned by or calling into a page object | same scan, alarm part (CloudedSaveMergeMeasure.cs:47-64 [v]) |
| Sleeping task in the page (task entry not -1) | page scan; the core refuses it too (handoff save-merge-core-1212) |
| `FailureObject` records (36 Rivervue lots in the put-back) | page scan |
| A forbidden class (Sim, SimDescription, Household, group, AlarmManager, statics, task list: savemerge.cpp:380 [v]) or a custom formatter without a rule | page scan |
| A referenced token of a static kind (`kTokStatic`, `kTokStaticPath`, `kTokStaticKey`, CloudedRecloud.cs:1271-1294 [v]): a merged save would load a copy of the static's value, not the static | page scan (kind of each referenced token) |
| A referenced token that resolves only by the page-out reference (`TokenSource` 2/3, CloudedRecloud.cs:1361-1365 [v]): the object is gone | pick-time resolve |
| Objects kept beside the page (`CL_KEEPS`, docs/370 §86) | row flags; the core refuses a non-empty saved record (savemerge.cpp:608 [v]) |
| Pages never captured from a real run. The handoff cites "docs/51 I-827-6"; no such row exists in docs/51 at the base [v, grep]: the page format stays [i] | stage 0b capture; merge stays default off until real pages put back |

**Save-level open items (12-22, from the Alienware's read; they block native stage 3, not a lot):**

| Item | Why it matters | Settles it |
|---|---|---|
| The native LoadSaveManager's field `+0x18`: a counted object that EA releases only after a failed write (handoff, not traced) | if it, or anything else, keeps an open handle or a cached index of W/nhd, the swap fails (our 0, then the redo) or later reads use the old offsets | an RE read before the swap code is written; until then `SaveMerge` stays absent from every ini |
| ~~Where the script save context invokes `EndSaveObjects`~~ **Located 12-22 (7951609804 [v, Alienware]):** invoked by name inside the script-context save function, through a virtual call (slot in that comment). Still open: the native caller of that function | step 4 wraps EA's call there; the caller ties the site to EA's native world save, before W is closed (step 4's thread column) [i until found] | RE read of the caller (REA, Ghidra) |
| ~~Whether `End` clears `mVisited`~~ **Answered 12-22 (7951609804 [v U]):** `End` does not; `Dispose`, called by `EndSaveObjects` right after `End`, does; `Dispose` leaves `mObjectsInOrder` | step 4 reads `mObjectsInOrder` after the call (option (ii)) | done; option (ii) confirmed by the Alienware (7954082504) |
| ~~`GetObjectIndex` on a miss~~ **Answered 12-22 (7951609804 [v U]):** it adds the object and returns its new 1-based number; 0 only for null, unsaveable or another group's object. docs/26 §1.2 is right; the handoff save-merge-re-1222 line "0 = not saved" is wrong | the design never calls it | fix the handoff line on the Alienware's branch (theirs) |
| That `mObjectsInOrder` index = save record number (stated in 7951609804; **still to prove**, Alienware 7954082504; that a reference entry is a record at its own index is from B1, handoff save-merge-re-1222 [v RE]); the entry's object field name | step 4's map values; an off-by-one is caught by the core's class check unless the neighbour has the same class | the binder reads the field name from the IL; `save-merge-token-twice` in game |
| Step 4's cost, about 0.1-0.3 s a save on the sim thread [i] (**still to prove**, Alienware 7954082504) | the walk runs inside EA's save on the sim thread: a save stall if it is much higher | the log line `save merge: table ms= entries= tokens=` (§10.6) in the round-trip queues |
| EA ignores the result of its own package commit (handoff Q1 [v RE]) | a disk-full commit can reach the copy step in the unmodded game, so W can be short | the core reads every resource of W within its file size (`readIndex`, truncated entries refuse) and the verifier compares every kept resource of M with W; a short W refuses, our 0, the redo |

**Page scan [new]:** `SaveMergeScan(page)` in `native/savemerge`: the writer's own page reader and relocation walk in a dry mode
(no output), returning a verdict and the referenced token records (page record, kind, id). It runs on the clouded offload worker after
each page-out and, after a load, once per paged row; the result is cached per (guid, lot, gen) in native memory (a few hundred bytes a
lot). A lot without a finished scan at the pick pages in; the pick never waits for a scan. Memory: one page at a time, inside the core's
4 MB per-lot-resource cap.

**Stage 0b** (`save-merge-measure-1211`: built, never run, queue archived with 1208z pins) is rebuilt on the fold build as
`save-merge-measure-1222` with one added step: after save 2, copy the run's `page.*.pkg` / `.hdr` and the save out (harness out folder,
never git). It must answer:

| # | Question | Lines / data |
|---|---|---|
| Q1 | Share of page lots with links (yes / no / unknown), per holder class and field, and alarms | `savemerge lot=` / `save=` |
| Q2 | Cost of the link scan per page-out (median, max): can it stay on as the production link check? | `savemerge scan ... ms=` |
| Q3 | What the save's page-ins cost per lot (ms, heap KB): the gain | `savemerge cost` |
| Q4 | Real pages: page scan and core put-back on copies (format, sleeping tasks, FailureObject, static tokens referenced, referenced tokens per lot) | captured pages, offline |
| Q5 | NPC homes, Sims on lots, lots with kept objects | `savemerge lot=` |

Stop rules: linked or unknown over **half** the page lots (§6's kill criterion) = drop the merge (§9's stubs are the only way on); over
**1 in 5** real pages refused by the scan or the put-back = drop; all page-ins at the save under **20 MB** = do nothing more (§6); link
scan median over **20 ms** or max over **100 ms** per page-out [proposed numbers] = no default-on until a cheaper link source exists
(the merge can still be tested with the scan on).

### 10.6 Switches and counters

- **Native `[Clouded] SaveMerge=0`** (ts3native.ini, default 0; needs `[SaveWrite] Enabled=1` and clouding on): installs the wrap of
  EA's End invoke (step 4; since the 12-22 revision the merge no longer needs the per-lot write site, which stays the carry path's,
  `ClCarryInstall`, clouded-carry.inl:383-398 [v]; "End" here and below = EA's `EndSaveObjects` invoke), the page scan on the offload worker, the copy-hook merge and the ops. Its "ready"
  answer is 1 only when: our copy-site call is still in place (re-read the site's rel32 at each pick: another mod may have displaced
  it), the End wrap is installed, `SaveMergeGrab` and `SaveMergeTable` are bound by name (the `CarryEmit15` handshake,
  clouded-carry.inl:210-213 [v]), no merge worker is alive, the session is not broken, and the build is Steam 1.67.
- **ts3fixes tunable `kCloudedSaveMerge`** (default False in code and package; shortcut `cloudedsavemerge`; needs `cloudedborn` and the
  re-cloud). A lot is picked only when the tunable and shortcut are on **and** native answers ready. Either off = today's path: no
  mark, no emit, the copy hook does what it does today.
- With `SaveMerge` on, the page-out link scan runs (the scan part of `SmmPageOut`, not the save lines); `kCloudedSaveMergeMeasure` stays
  report only.
- **Test only**, absent from every ini: `[Clouded] SaveMergeFailTest=1` (the run answers FAILED: the redo must succeed), `=2` (the redo
  fails too: S byte-identical), `=3` (the worker stalls 15 s: timeout path), `=4` (the swap counts as failed).
- **Counters** (names only; slots are taken in docs/registry.md when built, none reserved here). Native: `smSaves` (saves with a plan),
  `smLots` (lots in a written save), `smRefused`, `smFailed`, `smTimeouts`, `smSwapFails`, `smTokMiss` (a token not found in the writer's object list after `EndSaveObjects`,
  a bound field missing, or no complete table at the copy hook), `smEaCopyFail` (EA's own copy failed after a swap: no redo, B2), `smStray` (a `.merge` found in W at a copy hook), `smScanDone`, `smScanBad`, `smLastMs`, `smMaxMs`, `smPeakKb`. Managed:
  `smPicked`, one `smPageIn*` per pick verdict (off, kind, exempt, warp, touched, pagecheck, scan, links, tokens, refused, cap), `smRedo`,
  `smRedoFailed`. Log lines: `save merge: plan lots=N`, `save merge: table ms= entries= tokens=` (step 4's walk: time, list entries read, needed objects), `save merge: OK lots=N ms= peak-kb=`, `save merge: REFUSED|FAILED|TIMEOUT
  why=` (file names only, never paths, as `Tail`, savewrite.cpp:44), `savemerge pick lot=0x.. verdict=`.
- **Nothing of ours in the save.** The core refuses an external record that is not an `RcToken` and maps or drops every token record
  (savemerge.cpp:428-436 [v]); the verifier checks that no token is left (handoff 1211 design 7). Add to the verifier [new, with a
  mutant]: no merged or appended class whose name starts with our namespaces (`Ts3Fixes.`, Atlas's). J and the maps never enter W.

### 10.7 Fit

- **Carry-save (docs/1001):** F lots have no page file and keep the carry path; merge lots are paged rows. A row that is both refuses the
  pick [new check; that none exists is [i]]. Since the 12-22 revision only carry uses the per-lot write site; a merge lot gets EA's own
  write of its empty live lot and its tokens are read from EA's object list after `EndSaveObjects` (step 4). **Carry and B1:** the carry path also calls managed code
  inside the writer session (CloudedCarry.cs:123 [v]); whether it lists an already-listed object (the wrong-index case of B1) is not
  checked: check it before `CarrySaveArmed=1` (handoff open item). A save with carried and merged lots: carry writes its lots in the
  per-lot site, so they are listed before `End`; a merged lot's token for a carried lot's object then finds that object's own record
  entry in the list (carry's own repeat listing, if any, is a reference entry and is skipped).
- **Save-complete** (`kCloudedSaveComplete`, ON in code, docs/1005 §1): it pages every out row in, carried lots excepted, so without
  these edits the merge has nothing to do. Exactly these places change [new], all reading one `SmPlanned(id)`:
  1. CloudedSaveAll.cs:62 `ScPageInAll`: skip `sCarry` **or** planned lots; :69 `sScLeft` subtracts planned lots too.
  2. CloudedRecloud.cs:2647 `RcSaveLoad`: a planned lot takes the keep path (census and pose kept, no page-in), as a row that is not
     paged does today. This is also needed with save-complete **off**: a paged row always pages in (`RecloudCore.SavePageIn`,
     RecloudCore.cs:513 [v]).
  3. CloudedSaveGuard.cs:507 `SgOut`: `Out(sCarry.ContainsKey(id) || SmPlanned(id), ...)` (the rule in CloudedSaveGuardCore.cs:62-64
     stays; its `carried` reads "written by us"); else `SgRetry` pages it in or `CslSaveRefuse` (CloudedSaveLoad.cs:852) refuses.
  4. CloudedSaveBarrier.cs:302 `SbNotSettled`: `left` subtracts planned lots; :132-140 `SbPagedNote` drops a planned lot that paged in.
  5. CloudedSaveBarrier.cs:289-291 `SbPass`: `SmPickAll` first, pass 1 only.
  6. CloudedSaveBarrier.cs:187-201: `Redo` with merged lots, `sSmRedo`.
- **Manifest and defer list [new, i]:** after a merged save the lot's content is in the file, but the live row is still a paged row.
  `ClSavePost` (clouded.cpp:2724-2752 [v]) must write the merged lot as a lot in the save, not as a paged row (else the next load could
  cloud it from its page *and* load the file's copy), and the defer list's object ids (`ClLotObjectsInto` on the live lot,
  clouded.cpp:2704-2714 [v]) must come from the page scan, the live lot being empty. Its T0 = its page-out clock (as `ClCarryRowT0`),
  so the next page-in catches up from there (docs/418 §4.1). How the load treats such a row is not read: the round trip queue decides.
- **Travel saves:** never picked; EA stops before backup and copy (docs/15 step 7 [v]), so the copy hook would not run anyway. Page-in
  as today. Move saves and travel holds: never picked (EA ignores their result, CloudedSaveGuardCore.cs:119 [v]).
- **EA 1.69:** our address table maps the copy site and the per-lot site (ts3addr-ea169.h:974, :977 [v]), but nothing of the merge has
  run there: "ready" answers 0 on any non-Steam build until one EA run. Retail 1.67: per-lot site unmapped (ts3addr-retail167.h:958 [v])
  and clouding not built (savewrite.cpp:480 [v]): off.
- **docs/1004** (direct Sim save): independent. A merged lot that refers to an NPC with no Sim object has an unresolved Sim token: page in.

### 10.8 Off process later (ts3wrap plugin)

- Same core, same job file, same M. The plugin offers two calls in its service range (§3): "start job (path)" and "status"; both return
  in microseconds; the plugin runs `SaveMergeRun` on its own thread. The game polls every 50 ms up to the same 10 s, then "cancel" and
  2 s more.
- **The 2 s trap (§3):** one call over 2 s disables every Apex service for the session. So no handler ever runs the merge or waits on a
  file; "start" only queues.
- The plugin (x64) may raise the arena cap for big saves (Rivervue's 1M records do not fit 8 MB, handoff save-merge-core-1212); in
  process the cap stays 8 MB and an over-cap save pages in.
- Host missing, dead or with another ABI: known at the pick, so the in-process merge runs if it fits, else page in. Host dead during
  the merge: M may be partial; the game deletes it (a dead process holds no handle) before the fallback; if it cannot, return 0 and the
  session is broken.
- The swap and EA's copy stay in our copy hook; the host only ever writes M. Build: after v1 runs clean, with Atlas (§8: stage 6).

### 10.9 Tests

**Offline (no game).**
1. Core: `native/savemerge/build.cmd` (268 checks, x86 + x64 today [v handoff]) plus: the verifier's "no class of ours" check; the
   page scan mode on fixtures (sleeping task, FailureObject, static token referenced, unreferenced tokens only, token mapped twice);
   cancel in mid-write leaves no M. Mutants for each (`gate-check.ts --run-mutants`), all killed. **Done 12-22 (T2):** the token
   table fixtures of §10.1 (object listed twice, empty record, another class, duplicate line, one save record for two tokens, index out
   of range, a used token without a line, a line without its class, format 1), each REFUSED with no M, on writer and verifier
   (`bash native/savemerge/build.sh`: 310 checks, 0 FAIL on x64 and x86; numbers in docs/handoff/save-merge-tokens-1222.md).
2. Real pages, after stage 0b: `tools/save-merge-real.ts` put-back on copies of the run's save and pages; pass = lots equal, 0
   findings, verifier passes, `tools/save-objs.ts` reads the merged file with 0 unread.
3. Native game side, pure, in the ts3native selftest: `SmCopyPlan(planned, code, timedOut, workSame, swapOk, stray)` -> EA copy or
   fail, with mutants "copy without a swap", "copy after a timeout", "copy with a stray .merge", "plan cleared before the copy", "wait
   without a ceiling", "copy with a refused table", "J without a complete table"; `SmRedoOk(ourZero, r, merged)` with the mutant "redo
   after EA's own copy failed" (B2); the job writer (UTF-8, line order, J outside W, format 2 with the class); the broken flag stays.
4. Managed pure `SaveMergeCore` (new selftest `tools/selftest/savemerge`): verdict order (exempt can never reach merge; mutant "exempt
   lot picked"), step 4's walk as a pure function over (object, `mReference`) pairs and the needed set (mutants "reference entry
   taken", "second record for one object accepted", "miss not refused", "index off by one", "early stop before every object found"), `Redo` with merged lots, kinds, switch combination. The savebarrier, savecomplete and saveguard selftests gain the
   planned-lot skips of §10.7.
5. Swap-kill simulator [new]: the copy-hook file sequence on a temp tree S / B / W, killed at each step (as the core's `g_smKillAt`); after
   each: S equals the old S or equals the merged W, never an unmerged W.
6. C# through `cscdiff.sh` (0 head-only errors, marked not compiled); gate-check docs row, fix-repro-check, check-docs-code.

**Game queues for the Alienware** (names and expectations only; files are written when built; all on throwaway saves, `scriptErrorsMax 0`):

| Queue | Arm | Pass |
|---|---|---|
| `save-merge-measure-1222` | fold build, measure on | Q1-Q5 answered, pages captured, no household line |
| `save-merge-roundtrip-bp`, `-sv` | SaveMerge on vs off | `save merge: OK lots>=1`, fewer lots paged in than off; reload with mod: each merged lot once (census = page census, no duplicate ids); load without the mod: the lots have their objects; no class of ours, 0 unread records |
| `save-merge-redo` | FailTest=1 | first write fails, redo `r=0`, S complete, `smRedo=1`, `S.bad` not in the load menu |
| `save-merge-token-twice` (B1) | a planned lot whose page holds a token for an object EA also writes as a root (a Sim or an object of a live lot) and one reached only through a field | `smTokMiss=0`; reload: each token's field binds the same live object as before the save (census by object id), no record past the save's count |
| `save-merge-ea-copy-fail` (B2) | the harness holds a file of S open without sharing during the save, so EA's own copy fails after the swap | EA's save error; `smEaCopyFail=1`, `smRedo=0`; B byte-identical before and after (harness hash); the next load offers B |
| `save-merge-both-fail` | FailTest=2 | EA's save error; S byte-identical (harness save hash); B present |
| `save-merge-timeout` | FailTest=3 | TIMEOUT within 12 s, no M left, redo good |
| `save-merge-kill` | FailTest=3, game killed in the stall | S byte-identical; next load good; no M after it |
| `save-merge-household` | household home, a lot with a player Sim, the selected Sim's lot | 0 picks for them; forbid `savemerge pick lot=.* verdict=merge` on those ids |
| `save-merge-travel` | a trip | 0 picks; page-ins as today |
| `save-merge-saveas-older` | Save As, load the older save, save | both round trips pass; page generations unchanged |
| `save-merge-memory` | A/B with `[UserDiag] SaveMemPeakMs` | lower address space and Mono heap at the save than off; `smPeakKb` <= 8192 |
| `save-merge-3day` | 3 sim days with lots out, save, reload | catch-up from the page-out T0 |

**Pre-mortem.**
- **Token index wrong** (B1, a 0/1-based slip, a changed EA writer, or an object EA replaced with an empty record): our records point
  at another live record, the save loads and binds the wrong objects, every index valid. Mitigation: no `AddObject` / `GetObjectIndex`
  for a token (one read-only walk of EA's object list after `EndSaveObjects`, reference entries skipped, list index = record number
  [stated in 7951609804, still to prove per 7954082504]), the class on each map line checked by writer and verifier against the save record (not a
  reference record, not an empty one, not another class), one save record per lot at most once, every used token must have a line;
  residual: two live objects of one class swapped (two Sims) passes offline, so `save-merge-token-twice` and the mod-off load census
  gate default-on.
- **The table reads an emptied or changed structure** (lane U1: `Dispose` clears `mVisited` [v U]; a later EA build could also clear
  or null `mObjectsInOrder`, or reorder it): every token misses (safe: refused, our 0, the redo pages every lot in) or, if reordered,
  the class check catches most slips. Mitigation: a null list or a missing bound field = refused; `smTokMiss` on every save of the B1
  queue must stay 0; an EA build other than Steam 1.67 answers "ready" 0 (§10.6).
- **A redo destroys the last good save** (B2): only our own 0 redoes (`g_smOurZero`), a mutant on that pure rule, and
  `save-merge-ea-copy-fail` with B hashed before and after.
- A wrong page-format belief shared by scan, writer and verifier: offline passes, the game loads wrong objects. Mitigation: real pages
  (Q4), the mod-off load in the round trip, merge default off until both pass.
- The manifest still lists a merged lot as paged: the next load doubles or drops it. Mitigation: §10.7 change, round trip "each merged
  lot once".
- A swap that runs on an unverified M, or EA's copy that runs without a swap: an S without lots. Mitigation: the invariant as one pure
  function with mutants, the swap-kill simulator, the both-fail queue.
- The worker hangs holding W/nhd: the next save cannot write W. Mitigation: broken flag, next save waits 10 s at most, then refuses
  (EA's error, S kept).
- An exception or access fault in the core kills the game in mid-save. Mitigation: the core is built as its own unit with C++
  exceptions on (`/EHsc`; ts3native.cpp is built without, native/ts3native/build.cmd:13 [v]), called through a wrapper with
  `catch (...)` and an SEH guard in the non-EH unit; a crash there still leaves S whole (§10.2).
- The link scan misses a link (one level deep, statics and event listeners not walked, handoff save-merge-1211): a reference lost after
  the load. Mitigation: unknown = page in; the mod-off load census; Q2 decides whether a cheaper, deeper check is needed first.
- The fallback doubles save time on every save (a lot that always fails): `sSmRefused` and the session-off rule bound it to one.
- Address space: the 8 MB arena plus the verifier in a process near 4 GB. Mitigation: they never run together (handoff 1212), the
  memory queue, cap = page in.

**Static review** (this plan against the code at e85e45cee; step 4, §10.2 and §10.3 re-reviewed 12-22 against the Alienware's handoff):
the token table adds nothing to EA's writer (one read-only walk of its object list after `EndSaveObjects`; lane U1: `mVisited` is
empty by then [v U]), so EA's numbering is vanilla; a token miss can no longer abort at
the per-lot write and fails at the copy hook with our own 0 instead; a redo needs that 0 (B2); the job and the core agree on format 2
and the core refuses every map line that does not name an object record of its class. The copy site is ours and runs after W is closed and B is made
(savewrite.cpp:7-9, 611-621); a 0 return there leaves S [v V-835-4]; the per-lot site already calls managed inside the writer session
(CloudedCarry.cs:123-148); the redo exists and only needs the merged count (CloudedSaveBarrier.cs:187-188); every page-in path that
would empty a merge plan is listed in §10.7 (ScPageInAll, RcSaveLoad, SgOut / SgRetry / CslSaveRefuse, SbNotSettled, SbPagedNote);
household, selected and unknown scope never reach the merge (`CarryExempt` plus the core's `npc` word); travel never reaches the copy
site; nothing of ours reaches the file (token records mapped or dropped, the new class check). Not checked: EA's load of an unpacked
OBJS with appended records (§8, stage 2's question, still open), the load path of a merged lot's manifest row, `S.bad` in the load menu.

### 10.10 Build order

Wall-clock for Claude with agents (agent build ~10-60 min, live job ~8-15 min); game runs listed apart.

| # | Work | Agent min | Game runs | Stop if |
|---|---|---|---|---|
| 1 | Stage 0b on the fold build + page capture step; queue file | 20 | 1 (`save-merge-measure-1222`) | any §10.5 stop rule |
| 2 | Core: page scan mode, "no class of ours", fixtures, mutants; real-page put-back on the captured pages | 60 | 0 | over 1 in 5 real pages refused |
| 3 | Native: core linked as its own `/EHsc` unit, worker and copy-hook sequence, stray guard, swap, J writer (format 2) from the native table, the `EndSaveObjects`-invoke wrap and its ops (table lines, refuse, `SaveMergeOurZero`), `SaveMerge` and FailTest switches, counters, scan on the offload worker, `ClSavePost` change; selftest + mutants. Needs the §10.5 save-level RE items first | 90 | 0 | an RE item says the swap or the End wrap cannot be made safe |
| 4 | Managed: `SaveMergeCore` + selftest, `SmPickAll`, `SaveMergeGrab` / `SaveMergeTable` (one read-only walk of `mObjectsInOrder`, reference entries skipped), the six §10.7 edits, `Redo` only on our own 0, tunable, counters; cscdiff | 90 | 0 | - |
| 5 | Paperwork (PLAN line, fix ledger, registry slots), gate-check, selftest-all; builds registered | 30 | 0 | - |
| 6 | Game: round trip BP + SV, redo, both-fail, timeout, kill, household, travel, Save As / older, memory, 3-day, token-twice (B1), EA copy failure (B2) | - | 14 (about 3-3.5 h of queue) | a merged lot loads wrong after 2 fix rounds; the save takes longer than the page-ins it replaces |
| 7 | Default-on proposal to Rodney (only after 6 and Q2) | 10 | 0 | - |
| 8 | Later, with Atlas: ts3wrap plugin (§10.8) | 40 | 4 | - |

Total before game runs: about 5 h of agent time. Answered 12-22 (Rodney, PR #3 7944841158): an unchanged clouded lot is never saved empty;
option E and stage 1 are rejected. This plan does not need them; a lot without a page file pages in.
