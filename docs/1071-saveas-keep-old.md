# 1071. Save As over an existing name keeps the old save

Status: built (native, Steam 1.67, EA 1.69), offline selftests only, not run in game. Branch `bugfix/saveas-keep-old-1228`, on top of `bugfix/copy-first-save-1227`.

## Problem
After "replace?" EA calls `DeleteSaveFile` before the write and makes no new `.backup` (Save As, new town, Passport). The old save is gone for the whole save. These callers ignore the delete's result (EA 1.69 IL).

## Why not `.backup` (EA 1.69 disassembly of `ts3-ea169-file.exe`, verified)
- Native save `0xAAFE6B`: the backup step `0xAAFAC0` runs only if `<Saves>\<name>.sims3\<world>.nhd` exists. Target gone: skipped, an older `.backup` stays.
- `0xAAFAC0` copies `<name>.sims3` to `<name>.sims3.backup`; the copy `0xAAE790` removes an existing `.backup` first.
- So after a failed commit leaves a partial `<name>.sims3` (with its `.nhd`), the next save would replace a `.backup` holding our old save with the partial one. The rename therefore uses the `.keep-<UTC>` name, which nothing overwrites.
- 1.67 is the same [verified, dumpbin of the 1.67 exe]: `0xAB1338` tests `Saves\<name>.sims3\<world>.nhd` (info+0x430) and `0xAB1342` skips `0xAB0F80` when it is missing; `0xAB0F80` calls `0xAAFC50` with flag 0, which deletes an existing `sims3.backup` before the copy, as EA 1.69 `0xAAE790` does.

## Load menu
`0xAB0BC0` fills the list through `0xAAF770`, pattern `*.` + `sims3` (1.67 [verified]; EA 1.69 [inferred]). `<name>.sims3.keep-<UTC>` does not end in `.sims3`, and an 8.3 short name has at most 3 extension letters, so a `.keep-` folder is not listed (the same holds for every existing `.keep-` copy). Not seen in game.

## Design
- `SgBeforeDelete` (the question before "replace?") records name and task. `DeleteHook` acts only on that pair; the menu's delete is another task and stays a delete.
- Native carry op 25 renames `Saves\<name>.sims3` to `<name>.sims3.keep-<UTC>` (`SwKeepCopy` with `move`). No new address: plain `MoveFileExW`.
- Rename fails: full copy (op 19), then EA's delete. That fails too: warning, the save goes on. No dialog, no wait.
- New save fails: notice names the `.keep-` folder.

## Disk
One replace keeps one old save folder (the size of that save); nothing removes `.keep` copies (standing decision), so replacing a name N times keeps N folders. If lots were missing, `SgBeforeDelete` has already made a copy, so that replace keeps two.

## Limits
- Only while clouding's save hooks are live, like the rest of docs/1061.
- A successful other save between the delete and a failing replace clears the pending notice.
- Native behaviour test for op 25 is in `clouded-test.h` (temporary folders only).
- EA ignores the commit result at `0xAB12C1` (later lane).

## Static review
Diff checked against the design above by the author only. The only source-shape changes the older checks saw: `SaveGameHook` wraps `SbRun` in `SgReplaced` (savebarrier check follows it), `SwKeepCopy` got a `move` argument (saveaudit check follows it and now covers the move branch).

## Pre-mortem
- Rename refused (file open in Explorer or a sync tool): falls back to the copy.
- Player says "No" to "replace?": the record stays; it is used only by the same task deleting the same name.
- Old native without op 25: answers not 1, falls back to the copy.

## Note file `ts3native\save-lost.txt`

- Line forms: `name.sims3` or empty (a waiting save that never ran), `*name` (replaced save, new one not yet written), `/name` (written; cancels every earlier `*name`, case ignored).
- Removed by: a written save of that name, any route (no travel save), which deletes the file if nothing else is left, else adds `/name`; from 512 characters it rewrites the live lines only.
- Removed by: the next start or load, once every line was shown and the file was read whole (under 1024 characters).
- Limit: the native only appends, reads 1024 characters and deletes, so a crash between the rewrite's delete and appends loses the other notes.
