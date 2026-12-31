# Per-save rows for managed code (clouded-sim-rows)

Branch `feature/clouded-sim-rows-1228`, base 9f2184928. **State: native half compiled and tested (5 of 21 mutants killed, 0 survived, run paused); managed half written, NOT compiled or run.** Read "Managed half" and "Native half" first.
Users: butler (`clouded-butler-1228`), mummy (`clouded-mummy-1228`), later the household party.

## Managed half (written, NOT compiled or run)

Files: `SimRowsCore.cs` (pure), `SimRows.cs`, hooks in `PlayedHouseholds.cs` (`RowsOpened` at load, `RowsSave` inside `PlayedSeal`, quit reset) and
`LostSim.cs` (`sRows.Noted`; whichever of the two load handlers runs second sends `rowload`, once per world). Test `tools/selftest/simrows/run.ts`.

### Calls for butler and mummy (sim thread; `partial class Fixes`)

```csharp
RowsReady()                                    // false = not ready, NOT "no row"
bool RowPut("butler", id, v0, v1, ...)         // add or replace, 0..8 ulong; false = not stored
RowState RowGet("butler", id, out ulong[] v)   // Ok | Missing | Damaged | NotReady; v is null unless Ok
bool RowRemove("butler", id)                   // true = no such row now
List<ulong> RowKeys("butler")                  // null = not known; empty = none
```

- Rule for callers: keep the lot loaded on anything but `Ok` from `RowGet`, on `false` from `RowPut`, and on `null` from `RowKeys`.
  `RowGet` replaces the `ulong[] RowGet(owner, key)` of the signatures below.
- `Missing` also covers a damaged file line and a row of other save bytes (older backup, saved without the mod): the native half skips both.
- `Damaged` = the read itself went wrong (other key, over 8 values, channel stopped mid-read).
- **Native change wanted only if callers must tell these apart** (not done, `simrows.cpp` mutants in progress): `rowget` would need to answer why
  a row is absent. `RowKeys` cannot see skipped rows either, so a caller must not take "not in the list" as "EA state needs no row".

### To run (after the freeze measurement)

1. `node tools/selftest/simrows/run.ts` (test + 18 mutants).
2. `node tools/selftest/lostsim/run.ts` and `node tools/selftest/householdexempt/run.ts` (they read the edited sources).
3. Mod compile for 1.67 and 1.69 (assumed: the build takes `src/*.cs`).
4. Native: resume the mutant run (`probe-out/mut-resume/handoff.md`, 5 of 21 killed, 0 survived), `selftest.exe --played`.
5. `node tools/selftest-all.ts --failed` if the above ran under it; then push.

## Native half (replaces the design below where they differ)

Files: `simrows.cpp` (new), `played.cpp`, `clouded.cpp` (`ClSavedPath`), `userdiag.cpp` (op 6), `played-test.h` `TestSimRows`, `selftest.cpp` (`--played`).

Earlier step (done): compile `selftest.cpp` alone (the `cl` line of `selftest-only.cmd`), run `selftest.exe --played`, then the `// mutant:` lines of
`simrows.cpp` one by one. Not covered by a written test: a mark left from an earlier load of the same key.

Lines for the managed side (`DiagLine("played: ...")`, then `DiagSend(6, 0)` = the answer), all numbers decimal:

- `rowload <0|1|2> <world file name>` after `open`: 0 = loaded game or town move, 1 = travel, 2 = not sure. Answer 1 = ready.
- `rowsave`, **no key**: answer 1 = written. Send it between `PlayedSyncKey` and `PlayedSeal`, so the stamp also goes to the right file.
- `rowput <owner> <key> <v..>` (no count), `rowdel <owner> <key>`, `rowget <owner> <key>`, `rowat <owner> <i>`.
- After `rowget` or `rowat`: `DiagSend(6, 1 + field * 64 + bit)`; field 0 = key, 1 = number of values, 2.. = values.
- File line: `# row <owner> <mark> <world> <key> <v..> <check>`, decimal, at most 275 bytes; the size limit is a `static_assert`.

## Managed signatures (code against these)

New file `mods/ts3fixes/src/SimRows.cs`, `public static partial class Fixes`:

```csharp
static bool RowsReady();                                          // false: no native, an older native, or the world's rows are not read yet
static bool RowPut(string owner, ulong key, params ulong[] values); // add or replace; false = not stored (not ready, bad owner, over 8 values, store full)
static ulong[] RowGet(string owner, ulong key);                   // the values as put; null = no such row, or not ready
static bool RowRemove(string owner, ulong key);                   // true = no such row any more; false = not ready
static List<ulong> RowKeys(string owner);                         // the owner's keys in this world; empty = none; null = not ready
```

- `owner`: 1 to 15 characters of `a-z 0-9 -` (`butler`, `mummy`). `key`: any ulong, one row per world, owner and key. 0 to 8 values.
  A negative number goes in and out with `unchecked((ulong)x)` / `unchecked((long)v)`.
- Limit: 200 rows for all owners and worlds of a save together. A put on an existing row works at the limit.
- **Not ready is not "no row".** Test `RowsReady()` first; not ready means the lot stays loaded.
- Sim thread only. Nothing throws, nothing waits.
- Put and remove are seen at once by get and keys. They reach the disk only with a save that worked: after a quit without a save the
  rows of the old save are back. So a row put before `Exit()` needs no special case for "quit without a save".
- Rows of another world of the same save (travel) are kept but not shown. After a town move the store is empty.
- Loading the save's older backup, or a save last written without our mod, gives no rows: they belong to other save bytes. The user's
  own rule for "EA state without a row" must cover this.

## What was read [verified in the source at 9f2184928]

- An older native skips the new line: `PlParse` takes only lines whose first character is not `#`; `PlStoneOf` and `PlOwnOf` compare
  their whole tag (`# stone `, `# seal `, `# sealnhd `, `# own `, `# ownnhd `), and `# row ` is none of them. Its next `PlSave` writes
  the file without the rows. The lost-Sim file is different: `LsParse` calls an unknown line damage, so rows must not go there.
- An older native refuses a file over 256 KB as a whole, and so does this one. Worst case today: 4096 x 22 + 4096 x 28 = 204800 bytes
  plus about 600 for the head and the mark lines. The rows must fit in the rest; keep a `static_assert`.
- `add`, `stone` and `saveas` rewrite the file in the middle of a session. Rows not saved yet must not go out with them.
- `CloudedBorn.cs` SaveGameHook: after a save with r == 0 that is not a travel save: `PlayedSyncKey`, `PlayedSeal`, `HmSave`, `LsWrite`.
  `HmSave` ends with `ownend`, which uses the saved mark up (`ClSavedMark`). The rows must be written before it.
- `HmLoad` sends a second `open` for the same key; its order against `PlayedWorldLoad` was not read. `open` must not touch the live rows.
- `PlLine` sets the answer to 0 for an unknown line, so an older native answers `rowload` with "not ready".
- Op 6 ignores its low word today, and every caller sends 0. No new op or registry number is needed.

## Design

Native, new file `native/ts3native/simrows.cpp`, included in `played.cpp` after `lostsim.cpp` (move that include above `PlLoad`, for `LsCheck`):

- `struct PlRow { u64 mark, world; char tag[16]; u64 key, n, v[8]; }`, 14 words, unused parts zero.
- Two sets of 200: **live** (put, remove, get, keys) and **saved** (what `PlSave` writes and `PlLoad` reads). Only `rowsave` copies live to
  saved, only `rowload` copies saved to live.
- File line, all hex: `# row <mark> <world> <tag> <key> <n> <v1>..<vn> <check>`, check = `LsCheck` over the 14 words. At most 230 bytes. A line that
  does not parse, has a wrong check or is a second one for the same row is skipped and counted in one log line. It does not count as `bad` (that would drop id 1).
- `rowload <keep> <world file name>`: world = FNV-1a of the lower-case name. keep 1 (travel): live stays. keep 0: live = the saved rows whose mark is the
  loaded save's (`PlLoadedMark` with a fourth asker `kPlForRows`; also clear it in `open`), else empty; mark 0 matches nothing. Answer 1.
- `rowsave <key>`: refused when no store is open, the key is not `g_plKey`, or `ClSavedMarkPeek()` is 0; then the file and the saved set stay as they
  are. Else saved = live with the new mark, then `PlSave`.
- `rowput <tag> <key> <n> <v..>`, `rowdel <tag> <key>`, `rowget <tag> <key>`, `rowat <tag> <i>`. The last two choose a row for reading. At the limit
  `rowput` answers 0, with one log line until the next `rowload`.
- Reading: `case 6: return lo ? PlRowBit(lo - 1) : PlAnswer();` in `userdiag.cpp`. Bit number = field x 64 + bit; field 0 = key, 1 = n, 2.. = values.
- `PlLoad` and the unsaved branch of `open` reset the saved set, never the live one.

Managed: `SimRowsCore.cs` (line text, bit reading, owner check; two delegates for the channel, so the test runs without the game) and `SimRows.cs`.

- `RowsLoad()` at the end of `PlayedWorldLoad`: keep = `GameStates.IsTravelling && GameStates.MovingWorldName == null`, name = `World.GetWorldFileName()`.
  Ready = store ready and `rowload` answered 1. The world-quit handler sets not ready.
- `RowsSave()` in SaveGameHook between `PlayedSeal` and `HmSave`, in its own try: `rowsave` + `PlayedSaveKey()`.

Mutations to prove: rows go out with `add` before a save; the mark is not compared; mark 0 matches; keep ignored; a failed save writes; wrong key
accepted; world not compared; check not compared; limit off; log line at the limit repeated; `open` clears live; old native counts as ready.

## Open

1. Chosen, not proven: use the flags `LsWorldLoaded` reads at world-load-finished (`sLsTravel`, `sLsMoving`), not a fresh read in
   `StartSaveCleanup`. Whether `LsWorldLoaded` runs before `PlayedWorldLoad` was not read; if it does not, send `rowload` from there.
   Any doubt = `rowload 2` = not ready.
2. Not answerable from our source: `PlayedSaveKey()` asks the game (`GetCurrentSaveGameInfo`, 0x00742D00), and when the game changes that
   record was not read. No longer needed: `rowsave` takes the name from the file the save wrote (`g_swDone`, set only after a save that
   worked and is no travel save) and moves the store to it. [inferred] the folder name and EA's save name give the same key.
   If the key does lag, today's `PlayedSeal` stamps the old save's file; sending `rowsave` before it avoids that.
3. The loaded mark is noted only in builds with the clouded save load; without it every load gives no rows (`clouded.cpp` stubs return 0).
4. **Possible fault in the lost-Sim list, not part of this work [inferred from reading, not run]:** `LsWrite` runs after `HmSave`, whose `ownend` has
   used the saved mark up, so `lostsave` sees mark 0 and does not write a list that has Sims in it. Check for `NOT written` in a log.

## Tests

- `selftest.exe` has no switch for the played checks alone: add `--played` beside `--clouded` (selftest.cpp, near line 15092). `build.cmd` runs the full
  selftest, so compile `selftest.cpp` alone with its flags and run `selftest.exe --played`.
- `tools/selftest/simrows/run.ts` after the pattern of `tools/selftest/lostsim/run.ts`; list it in `tools/selftest-all.ts` and `tools/selftest-pure.txt`.
