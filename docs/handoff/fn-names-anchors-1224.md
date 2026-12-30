# Function name anchors and work order: handoff after leg 3 (2026-12-24)

## Leg 3 result: native calls as evidence, work order per lane
Files in `tools/ghidra/names/`: `anchors.csv`, `ring1.csv`, `targets-A.csv` to `targets-F.csv`, `context-A.csv` to `context-F.csv`. Same command as in "anchors.ts result", which describes the older state where the two differ.

**Grades.** `native-call-names.csv` has two new columns: `args` (match, fewer, more, empty = not countable) and `body` (match = row check). A row whose address has one name is `confirmed` when the argument count or the row check matches, and `registered` when the body was not checked. No anchor: shared addresses, runs 11, 19 and 21, and every row with another count (36: 34 read fewer slots than declared, which an unused argument also explains; 2 read more, 0x77D570 and 0x78D360).
- All functions: confirmed 947 (935 from the native-call table, 12 from other evidence), registered 721.
- Our 1,026 functions: confirmed 46, registered 26, single 309, address-only 635, conflict 10.
- Table and symbol file never disagree on a name: 1,694 of 1,694 unshared rows are equal. That is no second evidence, both come from the same table.

**Work order.** Set (a) = confirmed + registered (1,668), set (b) = hooked, patched or called (790).

| Priority | Meaning | Functions |
|---|---|---|
| P1 | our code uses it (any use, also `unknown`), no confirmed name | 980 |
| P2 | neighbour of (a) and of (b) | 384 |
| P3 | neighbour of (b) only | 3,614 |
| P4 | neighbour of (a) only | 1,224 |

- One anchor that is in both sets makes its neighbours P2. Hubs and library functions are no targets unless they are P1. Registered functions are targets only in P1. Within a priority, the number of distinct anchors that touch the function decides, then the address.
- Lane of a function: (1) lane B-F with a row for it; (2) else the subsystem of its range in lane B's exe map: routing and locomotion B; Mono, memory and CRT C; renderer, effects and camera D; world/lot and objects E; resources, content install and script text F; all others A; (3) unknown ranges and gaps take the nearest known range. Lane A's own rows do not count, since its automatic rows cover the whole exe.
- Targets: A 1,749, B 996, C 980, D 664, E 1,591, F 222; 6,202 in total, each once. The first 60 per lane have `first_batch` = yes. This is a work order, not a quota.

**Hidden sample: not made.** The rule asks for names that are not in committed docs or our symbol file. All 935 confirmed native calls are in `ts3w-1.67.symbols.csv` (type `icall`) and in `docs/data/ic-safety.csv`, so no candidate is left. The other 12 confirmed names come from our symbol file or the lane files. The first batches therefore hold no hidden functions. Decision needed: accept a weaker sample, where lanes are also barred from the symbol file for their targets, or find another source of answers.

**Scoring** exists: `anchors.ts --score <lane csv> [address file]` (default `score-sample.csv`, addresses in the first column, which does not exist yet). The lane csv has the columns of our symbol files (address, name, type, comment with the `[verified: ...]` tag). It prints right and wrong per evidence type, and unnamed as one number, since an unnamed function has no evidence type. Right = more than half of the words of the game's method name are in the lane's name and no opposite verb (get/set, add/remove). This is a word test: a person reads the printed wrong pairs. It accepts confirmed native calls only, and the addresses must stand in the lane's target list. Confirmed functions are left out of the lists today, so the step that mixes a sample into the first batches still has to be written once a sample exists. Until then only the self-check has tested the scoring.

**Other points**
- Column `our_label` of `anchors.csv`: until 48eec3674a a macro row (`VFT("name", TS3A(...), ...)`) took the string of the next source line. Fixed; 67 of 1,026 labels changed, no other column.
- 0x004EC0A0 keeps its name: our symbol row has had it since commit 86d0843a8a (2026-10-13), before the GPL source was found on 2026-11-14.
- Uses: a local pointer filled from an address table through `s ? a[i] : b[i]` is now followed inside its own function. 17 sites changed, `pools.cpp:24` and `:25` among them; functions with an `unknown` use went from 399 to 384.

### Lane rules
1. **What gives a name.** One of these, nothing else:
   - a string or a hashed class name (FNV32 of a class name in the exe) in the function's OWN body that states the object or the action, and code that agrees with it. An allocation tag states the subsystem only: it counts when the code shows the action without a guess;
   - our own game test that shows the behaviour, with the doc cited;
   - the exe's native-call table (`docs/data/native-call-names.csv`).
2. **What gives no name.** A string only in a called function, structure only, RTTI alone, a caller's name: leave the name empty, write at most a comment tagged `[unverified: inferred]`. Never write a low-confidence name.
3. **Blind first.** Until the names of a function are committed, do not look up that function in any list of names: `anchors.csv`, `ring1.csv`, `native-call-names.csv` and other native-call lists, our symbol files, the lane's own earlier CSV, docs, or `native/` source. The one allowed list is `context-<lane>.csv`: named neighbours (address, name, grade), without any target of the lane. After that commit, search docs and the native-call table for the functions that are still unnamed (rule 1, second and third point). A name of a target met by accident is noted in its row.
4. **Second namer.** Every name that is to be `confirmed` goes to a sub-agent that gets the addresses and the folder with the decompiled bodies, not your names, reasons or this handoff's results. Another meaning, or no name from the second namer: no name. The native-call table needs no second namer; such a name is `registered` until the body agrees.
5. **Size.** 30 functions per agent, commit at 15 and at 30, stop at 100k context.
6. **Earlier names.** Names that are already on the lane branches from earlier legs are graded again by rules 1, 2 and 4 before any merge. What fails loses its name and keeps its comment.
7. Decompiled code never goes into a commit. No name from a GPL source.

### First 30 per lane
`first30` in the column `first_batch` of `targets-<lane>.csv`: first the functions of the first batch (60) with a string in their own body, then list order. The others of the 60 (`yes`) are for the next agent.

| Lane | Branch | First 30: with an own string | Context rows |
|---|---|---|---|
| B routing | feature/fn-names-map-1224 | 24 | 90 |
| C Mono | feature/fn-names-mono-1224 | 22 | 335 |
| D renderer | feature/fn-names-render-1224 | 13 | 108 |
| E lots, objects | feature/fn-names-lots-1224 | 18 | 513 |
| F resources | feature/fn-names-resource-1224 | 19 | 75 |

Expect no more names than the second column, plus what a hashed class name or a game test gives. Two of C's and seven of D's 30 already have a name on their lane from earlier legs.

### Lane brief (ready to paste; replace X, BRANCH and WORKTREE)
> Naming lane X, 15 functions: rows 1-15 (or 16-30) of the `first30` rows. This replaces the 30 in rule 5, because 30 bodies are about 300 KB and do not fit in one agent's context. Worktree WORKTREE, branch BRANCH, you are the only writer. First merge `feature/fn-names-anchors-1224` into it (C and E conflict in `docs/index.md` only: keep both lines), then read only "Lane rules" in `docs/handoff/fn-names-anchors-1224.md` and follow them exactly.
> 1. Take your 15 of the rows marked `first30` in `tools/ghidra/names/targets-X.csv`, in file order; put their addresses in `<main checkout>/game-copy/ghidra-names-a/work/lane-X.txt`, one per line.
> 2. Run once: `node tools/ghidra/names/run.ts laneX -noanalysis -readOnly -postScript BlindDecompile.java <work>/lane-X <work>/lane-X.txt 4` (`<work>` = absolute path of that `work` folder). It refuses while a game runs or under 8 GB free RAM; one lane at a time, since Ghidra locks the project. The last line must say `names left 0`; otherwise stop and report.
> 3. Read the bodies with short extracts. Names of neighbours: `tools/ghidra/names/context-X.csv` only.
> 4. After the 15 functions: give the addresses you named and the body folder to a sub-agent as blind second namer, drop every name it does not confirm, commit.
> 5. Then search docs and `docs/data/native-call-names.csv` for the functions still unnamed, and commit. Search once, with one pattern file that holds all addresses with and without leading zeros (`grep -rnoiFf <pattern file> docs`; `-i` covers upper and lower case), not once per address.
> Result: `docs/data/fn-names-lane-X.csv` with the columns address, name, type, grade, comment, evidence_2, disproved_by, conflict; one row per function, also when unnamed. The comment starts with the evidence tag and cites the string or the doc.
> No builds, selftest-all, game runs, posts or push. No decompiled code in commits. Stop at 100k context.
> Report under 12 lines: sha, named / unnamed per evidence type, second namer agree / disagree, conflicts, anything open.

### Blind decompile
`tools/ghidra/BlindDecompile.java` (from the auto branch) kept the names of thunks. It now removes these too, along with class namespaces and named variables, and searches every removed name in its own output. Test on 10 functions with callees and 2 callers each: 135 files, 20,744 different names removed (329 on thunks), 0 left. A second search with the name lists from outside Ghidra also found 0; the same search on the pilot's 526 files found 33 hits (`RoutingWorld_Get` in 20 files). Names of Windows imports stay on purpose. Text inside string literals is not searched, since strings are evidence.

## Blind accuracy test
Question: how often is a name right when an agent sees only the code? 40 confirmed native calls, picked by `blind.py pick` (seed 1224, 10 per size group, runs spread). `blind.py show` prints the code without names. The names were committed (38a6d81582) before the answers were opened. No row was spoiled.

Files in `tools/ghidra/names/`: `blind.py`, `blind-sample.csv` (addresses), `blind-names.csv` (names, evidence, confidence, reason; not changed after scoring). Score: `anchors.ts --score tools/ghidra/names/blind-names.csv tools/ghidra/names/blind-sample.csv`.

26 named, 14 left unnamed. Every pair was read by hand by the same agent that named them, the ones the scorer called right too. Partly = right subsystem or object, wrong or incomplete action.

| Evidence | Confidence | Named | Same meaning | Partly | Wrong | Scorer right |
|---|---|---|---|---|---|---|
| string | high | 7 | 7 | 0 | 0 | 6 |
| string | low | 8 | 2 | 5 | 1 | 2 |
| structure only | low | 11 | 7 | 1 | 3 | 7 |
| RTTI/vtable, known import | - | 0 | - | - | - | - |
| all | | 26 | 16 (62%) | 6 (23%) | 4 (15%) | 15 (58%) |

The string rows split by where the string is (split made after scoring, so it needs a second sample to confirm it):

| String is in | Named | Same meaning | Partly | Wrong |
|---|---|---|---|---|
| the function itself | 11 | 9 | 2 | 0 |
| only a function it calls | 4 | 0 | 3 | 1 |

- Wrong: 0x0073CEE0 (named after a message sender, is a cache write), 0x00743E30 (object position, is a look-at offset), 0x00767010 (event queue, is a state machine entry), 0x00CE65C0 (category flags, is moodlet icon info).
- Partly: 0x0073ABC0 (the animation part is missing), 0x0073C170 (connect, is listen), 0x00740350 (sphere, is circle), 0x007437E0 (has, is get), 0x00775230 (integer, is UTF-8 character), 0x00794730 (placement test, is intersection test).
- The scorer misjudged 3 of 26: 0x007472C0 and 0x00C95D80 have the same meaning but few shared words; 0x007437E0 passed although the verb is wrong. Has/get is not in its list of opposite verbs.
- 0x00C95D80 counts as string: its class hash is the FNV32 hash of a class name in the exe.

**Limits.** The sample is small: 7 of 7 only shows that the true rate is probably above 65%. The structure rate is too high for lane work: native calls mirror the public script API, which the agent knows, and their code lies in alphabetical order of the script class, which helped to guess the class. Ordinary functions have neither. RTTI and imports are untested.

The rules that follow from this test are in "Lane rules" above.

## Leg 2 result
Leg 2 settled how the native-call table is read and built one helper. It then stopped on the context limit.

### Pairing of the registered native calls
- [verified: disassembly] The exe itself reads each table entry as {function, name}. The loop at 0xD7E6C0 loads `[eax]` and `[eax+4]`, pushes the first and then the second, and calls 0xE82550 (`mono_add_internal_call`, first parameter = name). It steps 8 bytes and stops when the function field is null. So the function comes before its name, as `tools/internal-calls-map.ts` has it.
- [verified: exe bytes] 41 real runs. Each starts with a code pointer, holds only code pointers in the function field, and ends with a null function field. A 42nd hit at 0x11A6F34 has no code pointer; the map tool drops it.
- [verified: exe bytes] The start of 6 runs is referenced from code: 0x11551F8, 0x115DB10, 0x1160890, 0x1160F58, 0x1161D90, 0x1162228. Two of these references were read (0x73B710, 0x766D20): both are getters that return the start of the run, not one entry later. The other 35 run starts were not looked up.
- [inferred] The table is therefore not shifted by one, unlike lane A's corlib table.
- The row check and the shift test are done: see "Pairing check result".
- 1,758 names on 1,714 addresses: some names share one stub. A shared stub gets no name from the table. One of the addresses is no function entry in `facts2.tsv`.

### Pairing check result
**The pairing is right: in Steam 1.67 each function is registered under the name stored after it in the same table entry.** List: `docs/data/native-call-names.csv` (address, name, run, shared). `shared` = 1 means the address serves several names (64 rows), so the table alone gives that address no single name. Tool: `tools/ghidra/names/pairing.ts`, which writes the CSV and runs the shift test; it uses the entry reader in `tools/internal-calls-map.ts`.

**Shift test** [verified: measured]. Stack slots the body reads (`stackargs.py`) against slots the managed extern declares. Counted: `this`, hidden pointers for results over 8 bytes, and two slots for 64-bit values. Rows were only compared inside their own run; shared addresses were left out.

| Sample | Shift -1 | Shift 0 | Shift +1 |
|---|---|---|---|
| All usable rows: same count | 350 of 945 (37.0%) | 927 of 963 (96.3%) | 350 of 939 (37.3%) |
| All usable rows: body reads more than declared (should not happen) | 290 (30.7%) | 2 (0.2%) | 299 (31.8%) |
| Same 505 rows at every shift: same count | 203 (40.2%) | 490 (97.0%) | 211 (41.8%) |

- Shift 0 has the most equal rows in 34 of 41 runs. The other seven are small or hold shared addresses: 10, 11, 12, 19, 21, 24, 28.
- Of the two rows that read more than declared, 0x78D360 (`World_ObjectSetHiddenFlags`) really reads a fourth slot that the managed side does not declare; its body handles hidden flags, so the name fits. 0x77D570 (`UIManager_SetUInt32PropertyImpl`, 7 read against 3 declared) was not explained; a counting error in the helper is possible.

**Row check** [verified: disassembly]. 24 rows in 18 runs, chosen from the names before any body was read: 18 match, 0 mismatch, 6 cannot tell.

| Address | Name (F first, L last row of its run) | Run | Seen in the body | Verdict |
|---|---|---|---|---|
| 0x73CF00 | CacheManager_ClearCache (F) | 4 | walks the list tagged "Scripting/CacheKeyList" and removes each entry | match |
| 0x73CEE0 | CacheManager_WriteCachedDataFromStream (L) | 4 | converts a string, resolves a stream handle (class 0x60) | match |
| 0x73D730 | Camera_GetZoom | 5 | no arguments; returns the distance between two points of the camera controller; the other float getters without arguments are angles | match |
| 0x740FD0 | DeviceConfig_EnableRegistryTelemetry (L) | 9 | writes a bool to registry value "Telemetry" | match |
| 0x741820 | EAText_Compare (F) | 10 | converts two strings, passes both to one call | match |
| 0x744940 | NameGuidMapService_GetGuidByName (L) | 16 | converts one string, then a lookup; the other name in the run takes a hash | match |
| 0x7449C0 | Objects_IsValid (F) | 17 | looks up a 64-bit object id, returns found or not | match |
| 0x7749D0 | StopWatch_CreateStopwatch (F) | 28 | string "Scripting/StopwatchHost/CreateStopwatch" | match |
| 0x774C70 | StopWatch_IsRunningStopwatch (L) | 28 | stopwatch handle; true when the 64-bit start value is not zero | match |
| 0x774E90 | StreamHost_WriteInt (F) | 29 | stream handle, refuses sizes over 4, writes the value | match |
| 0x775BA0 | StreamHost_ToArray (L) | 29 | stream handle, reads the size, seeks to 0, then calls the script host | match |
| 0x784430 | WeatherControl_GetSettings (F) | 34 | no arguments; reads the weather object, uses count 23 | match |
| 0x7846E0 | WeatherControl_SetSettings (L) | 34 | same object; the array argument must have 23 items | match |
| 0x796190 | World_RegisterCallbackMethodImpl (F) | 35 | event number up to 0x4B, two strings stored in a table per event | match |
| 0xC95D40 | CTProductModularObject_GetModularObjectTypeImpl (L) | 38 | handle class 0x54, 16-bit result as declared | match |
| 0xD82B10 | Reflection_IsTypeAssignableFrom (L) | 40 | two types to classes, then the Mono assignable test | match |
| 0xEC4B20 | GameUtils_CreateWorldFileSearchImpl (F) | 41 | string "Services/GameHost/sCreateWorldFileSearch" | match |
| 0x75DA40 | Route_CreateRoute (F) | 22 | allocates "Routing/Route" from a 64-bit id and one more value | match |
| 0x5BFB90 | EATrace_FailImpl (L) | 11 | shared stub that returns 0 | cannot tell |
| 0x74A780 | Random_NextDoubleImpl (F, L) | 21 | only virtual calls | cannot tell |
| 0x76CCC0 | Simulator_GetTickCountImpl | 25 | only virtual calls | cannot tell |
| 0x7452A0 | Objects_SetVisibleForLOS (L) | 17 | 64-bit id and a bool set on a component; nothing shows line of sight | cannot tell |
| 0x776820 | Swarm_SetPickOverriderId (L) | 30 | two 64-bit ids; nothing shows picking | cannot tell |
| 0xEC1450 | GameUtils_SetWeatherOverride (L) | 41 | two floats sent as a message; nothing shows weather | cannot tell |

Read later, not part of the 24: both rows of run 12 match (0x7426A0 holds "Scripting/EventQueueHost/CreateQueue"; 0x742540 releases that handle class), and both rows of run 24 fit their declared arguments.

Not proven one by one:
- Runs 11 and 19 hold only shared stubs and run 21 has one row, so they rest on the registration loop alone.
- About 700 bodies could not be counted; for those the evidence is the loop and their neighbours.
- EA 1.69 was not checked.

### Helper: `tools/ghidra/names/stackargs.py`
Counts the stack arguments a body reads, for the shift test. Python with capstone, because the older dump holds only 724 of the 1,758 entries. Its self-check passes. Result on the 1,714 addresses: 1,000 readable, 714 refused (`?`). Compared with the declarations it gives the same count in 96.3% of 963 rows. Output: `game-copy/names-anchors/slots.tsv`.

### Next steps, in this order
1. Done: declared arguments and shift test ("Pairing check result").
2. Then `anchors.ts`: source scan, grades, rings (plan below).

### Facts for the source scan
- In `native/`, `TS3A(0x...)` marks a Steam 1.67 address. `TS3A_PICK` holds values, not addresses. Leave out `ts3addr-*.h` and `ts3bytes-*.h` (other builds) and the test files. Some data addresses are written without the macro.
- C# files under `mods/` hold addresses too (12 files matched a loose pattern).
- Proposal, not agreed: a label in our code is not a second kind of evidence, because it usually comes from our own symbol file. Count such rows apart from "confirmed".
- Proposal, not agreed: an argument count is a second kind only where few functions share that count.

Branch `feature/fn-names-anchors-1224`, from master `20b72d2f94`. Static only. Leg 1 read the lanes and the sources, and stopped on the context limit. Done: Rodney's naming rules in `.claude/agents/ts3-static-re.md`, and the design below. Nothing below was run; the design is a proposal.

## Rules (Rodney, 2026-12-24; copy into the doc's grading section)
1. Accuracy over volume. Order of targets: functions other mods named, then our own hook, patch and call sites, then outward by call distance.
2. Names the game carries come first (registered native calls, RTTI, asserts, debug strings). Check the name/address pairing.
3. Confirmed = two independent kinds of evidence. An inferred name never supports another name and never becomes a hook site.
4. Hidden test set: a sample of confirmed anchors over varied subsystems and evidence types. Commit only addresses and the scoring method; keep the answers in `game-copy/`, out of the target lists and briefs. Lanes may have seen names in committed docs, so prefer anchors where that is not the case. Each leg names its share blind and reports its error rate per evidence type.
5. A second agent names blind from the code only. Disagreement = no name, structural at most.
6. GPL or unclear licence: names and name rows stay local, only counts are committed.

## Inputs (all under `game-copy/`, no Ghidra run needed)
| Input | Use |
|---|---|
| `ghidra-names-a/work/facts2.tsv` | 47,417 function entries, ends, direct calls (`c`) and jumps out (`j`): the call graph. Format: header of `NameFacts.java` on the auto branch |
| `ghidra-names-d/work/dump.tsv` | every instruction with references; older database with 38,952 functions. Use it for instruction boundaries and bodies |
| `analysis/internal-calls-map.csv` | native calls registered by name, 1,758 rows, from `tools/internal-calls-map.ts` |
| `decompiled/*/` | managed `extern` declarations, to check the pairing by argument count |
| `names/*.csv` | names of other mods by address, one file per source |

`node tools/hook-sites.ts` lists the code addresses in our native sources (2,473 lines, several per address, test files left out). It also prints range limits such as 0x401000: drop those. It reads `.cpp` only, so headers and `tools/` need their own scan.

## Sources and licences
| Source | Licence | Names may be committed |
|---|---|---|
| Apex Radiance (`names/apex-*.csv`, `docs/data/apex-sites.csv`) | MIT (`apex-src/LICENSE`) | yes, with credit |
| OpenBarrio (5,688 rows) | GPL-3.0 | no |
| Performance Patch 1.1 source (`s3pp/src-1.1`) | GPL-3.0 or later | no |
| Sims3SettingsSetter (`s3ss-src`) | no licence file | no |
| MonoPatcher (`monopatcher-src`) | no licence file at its root | no |
| Sims3MonoModder (13 rows) | not checked | no, until checked |

- `names/s3ss-*.csv` has only 8 rows and misses most of that source. The patches carry a name beside a byte pattern, or beside an address per game version with expected bytes. Scan the patterns in our exe and accept unique hits only. This is also the build check.
- One of those files says in a comment that its own names are made up (`online_nuke_patch.cpp`): never count those as evidence.
- The Apex list has false rows from its test files (0x401000, 0x401234).

## Traps
- `[verified: function entry in our Ghidra database]` in `ts3w-1.67.symbols.csv` (722 rows) proves the entry only, not the name. `[verified: script binding table]` (1,706 rows) is one kind of evidence: game-carried.
- Lane A at `8bfd232ef0` has 484 shifted corlib names. Use `2bfadae60f`.
- "Verified" on unread Mono rows means an automatic source match. Lane C gives no settled error rate.
- Lane D's leg 3 found about 1 in 5 wrong while re-reading 138 inferred names. That was not a blind check.
- Our code, our docs and our symbol file have the same authors. Code plus body reading counts as two kinds by the brief, but the doc must say they are not blind.

## Conflicts reported by the lanes (not rechecked here)
- Lane A: 12 open rows in `ts3w-1.67.auto-conflicts.csv`; first 0x6946A0, 0x6AFDC0, 0x6EF780, 0xC7D8F0.
- Lane C: 13 proposed corrections in `ts3w-1.67.mono-corrections.csv` and 16 open conflicts.
- Lane D: the corrections table in its handoff (0x617440, 0x6174A0, 0x799C70, 0x694240, 0x6942C0, 0x694140, 0x694150 and 0x60F6A0). It reports none of them in our code.
- Lane F: docs/39 calls 0xFB24F8, 0xFB2CD0 and 0xFFDD34 locks; its disassembly reading says they are deadline arguments of 0x4E16F0. Its branch adds a note to docs/39.

## Lane C, first 15 (2026-12-24)
Result: `docs/data/fn-names-lane-C.csv`, 11 named, 4 unnamed.
- **Leak check:** the 12 hits are no leaked names. `s` (5 files) is the member `.s` of a Windows `LARGE_INTEGER`; `to` (7 files) is a word in decompiler warnings. No body was left out.
- **Evidence:** 8 names rest on an own string that states the object or the action, 3 on a source file string plus the body (0xEA2AD0, 0xE70D50, 0xE59FD0).
- **Second namer:** 12 candidates; 11 agree in meaning, 0 disagree, 1 unsure (0xD7FE80, name dropped). For 0xD81840, 0xD7E560 and 0xD7F000 the CSV has its wording. For 0xE59FD0 it proposed `ves_exec_method`; the CSV has a descriptive name for the same meaning.
- **Older names:** no conflict in meaning for the 11. Six differ in wording, see the column `conflict`. No symbol file was changed.
- **Unnamed:** 0xD75FA0 and 0xD80BC0 (only an allocation tag, bodies not read in full), 0xE49DA0 (its string states no action), 0xD7FE80. One docs search by address: 277 lines, read as filtered extracts only. They repeat the older names; no game test that proves an action was found in the extracts.
- **Next:** the other `first30` rows start with 0xE52350 and 0xD70F90. The regrade of 0xE643B0 and 0xE9C3A0 is open; 0xE5CA90 has no body.

## Lane C, first 30 finished (2026-12-24)
14 more rows in `docs/data/fn-names-lane-C.csv`: 4 named, 10 unnamed. 0xE5CA90 is left out (no body).
- **Named:** 0xE52350, 0xD70F90, 0xE9C3A0, 0xE643B0. Second namer: 4 agree, 0 disagree. For 0xD70F90 it had other words for the same meaning.
- **Regrade:** 0xE643B0 and 0xE9C3A0 keep their earlier names; both namers reached the same names without them.
- **0xE59FD0:** `Interp_RunInvocation` stays. Its caller 0xE5A600 is the real four-argument runtime invoke, so none of the other three names fits or may be used; the reason is in the column `conflict`.
- **Open, 0xE53EB0:** 126 KB, not read in full, no name. It needs an agent of its own.
- **Trap:** the decompiled text can miss own strings. 0xE53EB0 shows none but pushes at least 10. Scan the code bytes for string addresses before a function is called "no own string". Done for the unnamed functions of this part; not done for the unnamed ones of the first 15.
- **Open, 0xD84360:** docs/1016 has a name from the exe's native-call table, but `native-call-names.csv` has no row. Check the pairing, then it can be `registered`.
- **Open, 0xF7E8B8 and 0xF7E8A6:** import thunks of `memset` and `memcpy`. Rule 1 does not list the import table, so they have no name. The placeholder `CAS_SetupDrawable__h4` on 0xF7E8A6 in `ts3w-1.67.mainthread.csv` is wrong.
- The older names of the other six fit the bodies, but no own string or game test in the filtered docs extracts proves them. No symbol file was changed.

## Plan (written in leg 1, still open)
1. One script, `tools/ghidra/names/anchors.ts`, with a `--selftest`:
   - scan our sources, sort each address into entry, mid-function (with its container) or data; keep file and line;
   - evidence kinds per address: game-carried, body read, our code's label agreeing, other mod agreeing, public source match;
   - grade confirmed, single-source or conflict. Compare names by words, and read every conflict by hand.
2. Pairing check of the 1,758 registered calls: highest stack argument read in the body against the declared arguments (`ulong` and `long` take two slots). Run it also with the table shifted by one either way. The shift must be clearly worse, or the check proves nothing.
3. Read the anchors nearest our hooks in the disassembly. Draw the hidden set before any list is committed.
4. Rings: breadth-first over direct calls from the confirmed anchors. Leave out library, CRT and allocator ranges and high fan-in helpers as links, and state the cut-off. Virtual calls are not in the graph.
5. Lane split by range: B 0x61A000-0x680000; C 0xE44800-0xEBF800 and 0xD70000-0xD8A000; E 0xAAB320-0xB08938; F the five ranges of its handoff; D the renderer ranges of its handoff; A the rest, with the subsystem from `docs/data/subsystem-map-1224.csv` on lane B's branch.
6. Runtime check candidates near our hooks: address, action, expected arguments, call rate if known. List only.
7. Doc and CSVs. docs/1047 is taken on lane B's branch; check all branches for the next free number (a full branch scan took over 3 minutes).

## Not checked
Selftest-all did not run on this branch. No process of this lane is alive.

## anchors.ts result
`node tools/ghidra/names/anchors.ts --facts <main checkout>/game-copy/ghidra-names-a/work/facts2.tsv` writes `anchors.csv` and `ring1.csv` beside it and prints the counts; `--self-check` runs the inline tests. Lane files are read with `git show` from the local branches `feature/fn-names-{auto,map,mono,render,lots,resource}-1224`.

- Our native code uses 1,026 functions: hook 367, patch 182, call 350, and 399 with at least one use the text rules could not name (compares, body limits, tables read in a loop). One function can count more than once. 776 have a named use and form set (b). 330 data addresses are left out.
- Grades of the 1,026: single 374, address-only 642, conflict 10, confirmed 0. Over all functions only 12 are confirmed, so distance (a) says little yet. The main reason: most rows record one kind of evidence, or only the function entry.
- Ring 1 without the hubs: 53 from (a), 4,253 from (b), 4,277 together. With every link open: 62 and 14,089. 2,327 functions are no link: 95 with 100 or more callers, 2,252 in library ranges (most are exception unwind bodies), 20 in both.
- `lane` in `ring1.csv` means a lane CSV has a row for the address (A also has rows without a real name). It is blank for 2,891 of the (b) rows.
- Hand check of 10 random rows against the source lines: addresses, lines and containing functions agree in all 10, and no named use was wrong. In 4 of the 10 some or all uses stayed `unknown`; one of those (`pools.cpp:25`) looks like a patch site by its table.

Limits
- "hook" and "patch" say that the source writes there behind some switch, not that a shipped build does.
- Evidence kinds come from the bracket tag of a row. A kind outside game data, body read and public source ("structure") never completes a confirmation. Class tag plus our constructor name was not counted as two kinds, since our reading probably used the same tag.
- The ten conflicts are open rows of lanes A and C; nobody decided them here. Only the native sources were scanned, not `mods/`.
- 13 functions have no name in the output because their symbol row cites a source we may not copy names from. One other name in our symbol file, 0x004EC0A0, equals the name in a GPL list; our row cites only docs/08. It was kept (leg 3 result).
