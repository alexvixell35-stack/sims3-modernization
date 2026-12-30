# A save when a program holds a file of the old one (design, 2026-12-28)

Static design, nothing built, nothing run in game. Joins two unpushed lanes: A = `bugfix/lot-list-norefuse-1228` @f6e2941ac,
B = save-keep-old @bffbb7326. Line numbers are of those commits. [V] = read in code, IL or an earlier verified ledger row, [I] = inferred.
The IL of `SaveGameForWorldMove` and of the write part of `SaveGameSynchronous` was compared: same on Steam 1.67 and EA 1.69.

## Decisions
1. **Write under a new free name.** Order: full copy, else rename, else new name. "Not written" is left only when no free name
   exists or the write under the new name fails too (for example a full disk).
2. **Repoint `g_clDefSrc` / `g_clDefFrom`** to the `.keep-*` folder right after the rename, in the function that renames.
3. **The rename moves to `SaveBackupHook`**, with one exception (target without `.nhd`). B's `SwKeepAside` is the one shared function.

## 1. New name
Facts:
- A non-zero answer of the info step (0xAB10F6) leaves EA's save body before the package write; the busy byte is not set and the code
  goes back to the script unchanged [V, docs/51, 1.67; 1.69 I]. So a second save call can follow at once.
- `SeparateSaveHook.SaveHook` (CloudedSeparateSave.cs:183) already does this for a normal save and Save As: `sSgKeepOld` set and not
  saved gives a second `SaveOrig(true, false)` under `SepName` [V].
- The town move does not call the save forwarder itself. It calls `OptionsModel.SaveGame`: with a `SaveName`, all three flags true (the
  Save As dialog); without one, the one-argument form [V, IL]. Both end in `SaveGameSynchronous`, so in SaveHook [I for the
  one-argument form]. The caller passes the bool on to the travel start and does not stop on false [V, IL].
- `MovingWorldName` is not set yet at that save [V, comment at `Ignored`], so SaveHook's `WorldChange` test does not block the retry.
- In the script DLLs with IL here, `SaveGameSynchronous` is the only caller of `LoadSaveManager.SaveGame` on both editions [V].
  A direct call therefore comes from another mod.

| Save | Possible | How |
|---|---|---|
| Normal, Save As | yes, exists in A | SaveHook retry, unchanged |
| Town move | yes | same retry; only `sSgKeepOld` is missing at the refusal |
| Direct `SaveGame` | yes [I] | second `SaveGameOrig` in the forwarder hook with `CreateLoadSaveFileInfo(<new name>.sims3)` |
| Normal save path during a world change | yes [I] | as direct |
| `SaveTravel` | not needed | writes the working folder, not the player's save; no name to change |
Rejected: changing the paths in the native info buffer. EA takes the running game's name from the script object's ID after the write
[V, IL], so the file and the name would differ.

What uses the name afterwards:
- `GameStates.LoadFileName`: EA sets it from the ID of the info object it created, after a result of 0 [V, IL]. The SaveHook retry makes a new
  object, so it is right. In the direct case the old name stays: the next save meets the guard again and nothing is lost.
- `OptionsModel.SaveName`: `SbSet` before the retry; stays on success, restored on failure [V]. After the move the new town's first
  save then goes to the new name [I].
- `.nhd` path (info+0x430): built by the info step from the name, so the second call has the new one [V]. The folder does not
  exist yet, so EA skips its backup step.
- `Meta.data` and the other files: EA's copy step copies the working folder whole [V for the step; that Meta.data is in it is I].
- Save list: a normal `<name>.sims3` folder, so it is listed [I]. `.keep-*` is not.
- The clouded lot list is written in the info step for the current `.nhd`, so again for the new name [V, `ClSaveInfo(g_swNhd)`].
Name: keep `SepName` ("X - separate", "X - separate 2"). It strips its own suffix and cuts long names; a date and time would need a
second scheme. A later save of X goes back to "X - separate" through `sSgOursFrom` / `sSgOurs`, not to a new folder each time.

Change sites (A):
- CloudedSaveGuard.cs:1223 (`else if (over)`): set `SaveRun.Cur.sSgKeepOld = true`; say `kSgNotSaved` only if no retry can follow.
- Same file, `res == -2` branch (:1269): the same two lines.
- The early return in `SgKeepWrite` for nothing damaged (`uint r = ea()`): read op 13 when r is not 0. This is the native-only
  backstop (`rk`), which today only logs. Native must reset `g_swKeepRes` at the start of each save, or an old -2 is read.
- New predicate beside `SgNewNameFollows` (CloudedSaveManifest.cs:49): `SepHas(task) && !SbLate() && !WorldChange(...)`, without the
  kind test, so it covers `kMove`. Do not change `RefuseAllowed`: copy and rename must still come first for a move.
- CloudedSaveBarrier.cs:640 (`blocked`): no `kSgNotSaved` when the retry follows.
- CloudedBorn.cs `SaveGameHook`: when no SaveHook retry follows and the refusal is ours, one retry with the new info object, the same
  notice, never a second retry.
- CloudedSaveBarrier.cs:383, :391 (`MoveBegin`): the travel hold stops a move after a refusal. A retry that worked must clear that mark.
- `clouding-merge-notes-1228` "a move goes ahead unsaved with the notice" is replaced by this rule.
Notice: "A program is using a file of your save X, so it was not changed. The game was saved as X - separate."

## 2. `g_clDefSrc` / `g_clDefFrom`
Repoint, because "no rename" would turn a save that can be kept into the new-name case for no reason.

- Normally the snapshot is taken after the load and `g_clDefFrom` is outside the save; then only `g_clDefSrc` changes [V].
- Whether the original path lies in `Saves` or in the working folder is open: the merge note says `Saves`, the comment at the
  page-in (I-712-2) says working copy. The rule holds for both, since a path outside the renamed folder is not touched.
- A rename keeps size and time, so the pin (`g_clDefSize` / `g_clDefTime`) still matches. The pin is not changed.
- New `ClSrcMoved(old, now)` in clouded.cpp: for each of the two paths under `old` + `\` (case-insensitive, with the backslash, so
  `X.sims3` never matches `X.sims3.keep-..`), build the new path, `ClStat` it, and switch only if it equals the pin. Else log.
- Call it inside `SwKeepCopy` after a successful `move`, so ops 19 and 25 are covered. Call it after a successful copy too: EA replaces
  the target after the copy, and today a source without a snapshot is then refused with -4. `CopyFileW` keeps size and time.
- Several renames: after the first one the paths lie in `.keep-A`; a later rename of `X.sims3` does not match, so they stay in `.keep-A`.
- Open handles: the page-in's package open can hold the `.nhd`; the rename then fails as with any other program and the new-name path
  runs. Nothing is repointed on failure.
- Threads: page-ins and the save run on the sim thread, and a page-in answers -3 while a save is written [V]. The one worker that reads
  this file is the snapshot copy (`CO_SNAP`). Finish it first (`CoDrain`); if it does not finish, go on: its open handle fails the
  rename, or `ClSnapApply` drops its result because the path differs, and page-ins read the repointed original [V for the compare].
- The player deleting a `.keep-*` folder during play: the page-in refuses with -4 as for any missing source. The notice should say to keep it.

## 3. Rename in `SaveBackupHook`
Fits both lanes, with these conditions:
- The info step only makes the copy. If it fails, strict is off and it is no trip, it sets `g_swAsidePending` instead of renaming
  (savewrite.cpp:752 in A).
- With the mark set, `SaveJobStart` is not started: its worker reads the old save and would hold the files.
- `SaveBackupHook`: after B's half-target test, if the mark is set, call `SwKeepAside`. All kept (1): return 1, EA's backup is skipped and
  the older `.backup` stays. Nothing or only part kept (3, 4): `g_swKeepRes = -2`, return 0. EA then ends with 0x10 before it touches the target [V, handoff
  save-keep-old: `test al,al`, both editions]. The managed side retries under a new name.
- `g_swBakOk` must be false on that return, or B's `SwAfterFailedCopy` renames a good `.backup`.
- The same rule for B's `!bakFree` branch: 3 or 4 means new name, not "tell the game it worked".
- Exception: EA calls the backup step only when the target's `.nhd` exists (0xAB1338 / 0xAAFE78) [V]. Without it the call stays in
  `SaveInfoHook`, as B has it; there 3 or 4 returns `SW_KEEP_REFUSED`. B lets the save go on there: that would lose the old files.
- Cost: a held file is seen only after the package write, so that one save writes the package twice.

Shared implementation: **B's `SwKeepAside`** (half-target test, copy, rename, file by file, all or none), on top of B's `SwKeepCopy`.
Remove A's inline rename at savewrite.cpp:752 and A's `aside` argument of op 19; A's `SbSafeOld` calls B's op 25.
B's `SwKept` notice (op 26 / 27) is the only one for a kept save; A's "renamed instead" text goes.

## Tests
Native selftest (hold = a handle opened without `FILE_SHARE_DELETE`; no copy = also without `FILE_SHARE_READ`):
1. Copy fails, rename works: old save intact in `.keep-*`, new save in place, result 3.
2. Both fail: the target is byte-equal, no `.keep-*` left, result -2, `g_swBakOk` false.
3. Copy fails, then the package write fails: the old save still has its own name.
4. Target without `.nhd`, both fail: refused in the info step, target intact.
5. Pending mark: no backup worker started; the mark is gone at the next save.
6. `ClSrcMoved`: under the folder, outside it, `X.sims3` against `X.sims3.keep-..`, two renames, changed file (no switch), snapshot present.
7. A save after a -2 does not read the old -2.
Managed selftest (saveguard, savebarrier): -2 with a normal save, Save As, town move, direct call and world change; one retry only; retry fails
(notice, old names back); no free name; move mark cleared after a good retry; one notice per save.
In game, both editions, a helper process holds one file of the save: normal save; Save As over it; town move, then a save in the new
town and a load of both files; the same with the snapshot forced to fail and a deferred lot loaded after the save.

## Failure modes
- Full disk: copy and new save both fail, the rename needs no space. If the file is held as well, nothing can be written: the old save stays,
  the player is told. In a town move the progress is then still lost unless the travel hold stops the move. Not solved here.
- `SepName` asks EA's save list. A folder on disk that is not listed could be taken as free; add a check that the target
  folder does not exist to the native retry (info step: refuse if it exists).
- New asi with an old package: a native refusal without a retry. Ship both together.
- A retry after 0x10 (instead of an info refusal) is a full second save by EA; that EA's state allows it at once is [I], as when the player saves again.

## Built: decision 1 (2026-12-28, bugfix/save-separate-1228)
- Every "not written" path now calls `SgNotWritten` (CloudedSaveGuard.cs): it marks the save for SaveHook's retry under a free
  name, and says "not saved" only when no SaveHook follows (direct `SaveGame`, world change).
- A town move takes the same retry and its travel-hold mark is then cleared: with no name, or a name still taken, it goes ahead
  unsaved with the notice.
- A retry name is never the refused one. "Exists" is checked by `SepName` and again in native's info step (op 13 id 3 / 4,
  `SwTargetThere`); a taken name is tried up to 3 times.
- Not built: the retry for a direct `SaveGame`: only another mod can make that call (evidence: handoff save-separate-1228, point 4); decisions 2 and 3.
- Tests: tools/selftest/saveguard (`LockedOld`, `BackstopCases`), each new branch has a mutant that fails them. The native half
  (op 13 id 3 / 4) is only modelled there, no native selftest yet (handoff save-separate-1228). Nothing run in game.
