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

**The game must supply:** for each token of each page, the live object's number in *this* save, by calling `PersistWriter.AddObject` on it
before `End` (it returns the number at once [verified]). About 4 bytes per token: tens of KB per save [inferred].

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
| E. Save lots empty + sidecar (`kCloudedSaveComplete=False`) | 0 born / unchanged; changed and F still page in | 0 | **exists today, no code.** Without our mod those lots are empty. Rodney relaxed exactly this for Atlas (11-26) |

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
| 1 | **Smallest step, biggest gain:** option E for born and unchanged lots. Switch exists (`kCloudedSaveComplete`) | 10 | 2 (round trip, no-mod load) | Rodney says no to empty lots without the mod |
| 2 | Offline tool: parse a page and a save's OBJS fully, print coverage by class | 60 | 0 | over 1 in 5 lots unparsable, or over half have links (0b): **drop the merge** |
| 3 | Offline merge + verifier, as a command-line tool on kept saves | 120 | 2 loads without the mod | any wrong object after 2 fix rounds |
| 4 | Plugin DLL, hook at `0xAB1363`, fallback | 90 | 6 | save takes longer than the page-ins it replaces |
| 5 | Travel, EA, Atlas | 90 | 4 | - |

New switch `[Clouded] SaveMerge`, default 0.

**Thursday 12-17, safe:** 0a, 0b, and stage 1 as an opt-in if Rodney agrees. docs/1004 only if its own gates pass.
**Not Thursday:** the merge (stages 2-5), travel saves, EA. Writing the main save file with our own code needs weeks of
saved-game checks, not days.

Question for Rodney: may a normal save leave never-changed clouded lots empty for someone who removes our mod? He said yes for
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
| Record offset table (about 300,000 x 4 bytes) | 1.2 |
| Class, key and file index tables | 1 |
| **Total** | **about 5; hard cap 8, over it = page in instead** |

It does not grow with the number of lots, except 4 bytes a record. The merged OBJS is written unpacked, so no packing buffer and no
second pass (the save file grows by about 6 MB in Bridgeport). Stage 2 must check that EA loads an unpacked OBJS record.

**One interface, the only thing ts3wrap takes over later:** `SaveMergeRun(jobPath, &cancel) -> code`. The job is a file beside the
working copy: work path, output path, lots with their page files, and the token-to-index table. The code returns `OK`, `REFUSED` or
`FAILED`, and only ever creates `<work>.merge`. No game calls, no shared pointers, plain C++ that builds for x86 and x64. In process it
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
