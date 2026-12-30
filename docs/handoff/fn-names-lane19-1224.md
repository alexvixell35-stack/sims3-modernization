# Function names, lane 19: handoff (2026-12-24)

Branch `feature/fn-names-lane19-1224`, base 83f84fa114. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 19 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane19.csv`. Local work files are in `game-copy/names2/b19-1`, `b19-2` and so on (ignored).

## Status
30 of 60 rows are in the CSV: 29 proven, 1 unproven (0x63DBDC, not a function start: it is the second part of 0x63DBC0, reached by the jump at 0x63DBD6 [verified: disassembly]; a hook belongs at 0x63DBC0, which is not a row of this lane).

Next: batch 7 (`b19-7`), nothing read yet.

## Steps for a batch
Tools are in `game-copy/names2/b19-tools/` (ignored); source `lane.sh` there first. Read the bodies with `L ADDR..`, write and freeze `b19-G/prop0.txt`, make the blind input with `$RUN b44/bl.py`, copy it to `C:/ts3wt/_blind19/bG/in.txt`, start a fresh namer on `C:/ts3wt/_blind19/namer.txt`, copy `out.txt` to `b19-G/blind/out0.txt`, start a fresh judge on `b19-tools/judge.md`, then `$PY b19-tools/uf.py G` (name check, 45 seconds; replaces `uniq.py`, which needs about 10 minutes when several lanes run), `$PY b19-tools/fin.py G`, `bash b19-tools/push.sh "message"`.

Notes on batch 1: no code in `native/` or `mods/` names the five addresses; `vcallsites2.h` and `vcallsites5.h` list the call at 0x80D9B3 inside 0x80D990 [verified: grep]. docs/370 and docs/51 describe 0x80DAC0 as the setter of the slot occupant, which fits the body. Inferred words, for docs/51 at the merge: "bone" (0x80D990), "placement" (0x80D840), "position" and "offset" (0x80D9D0), "restart" (0x984200), "body" (0x85A760).

Setup fix: `ix.py` in this lane's `game-copy/names2` still had the old worktree folder in `W`, so every listing failed; the path is corrected.

The name check reports a hit for 0xC90710 in the lane 12 CSV; that is only a mention in the comment of 0xC91380, no double name.

## Possible EA bugs
None that could crash clouding or far Sims in batches 1 to 6. To check later [inferred, from the disassembly only]:
- 0x9455F0 (behind the icall Swarm_SetTargetObjectAndSlotOrBone): its fourth argument, the offset vector, is never read, so an offset given by a script has no effect.
- 0x990B30 (uninstall of a super bundle): when opening the bundle's resource fails (call just before 0x990C60), the code goes to 0x990DC5 and reads through the resource pointer without a null test. It can crash only while downloaded content is being removed, and only when a resource that opened a moment earlier no longer opens.

- 0x814380 (build of the world routing chunks, reached only from 0x8349C0): the lower end of an item's chunk range is not limited to 0. An item that starts more than 32 units outside the lower world edge gets a very large unsigned index and is put in no chunk at all, also not in the chunks it does cover. No crash.

Notes on batch 4: inferred words, for docs/51 at the merge: "footprints" (0x62D0D0), "texture tiles" (0xA67440), "node" (0x73B8C0). The placeholder name of 0x62D0D0 in the shared names (`RoutingDebug_DisplayFootprints__h1`) can be replaced by the new one. `$RUN b19-tools/cx.py` needs `$RUN`, not `$PY`; new helper `b19-tools/ref.py` finds data references to an address.

Notes on batch 5: inferred words, for docs/51 at the merge: "WeatherEffects" (0xD67AF0; the class is held at +0x78 of the world and reads the weather settings, its real name is not known). 0xD67AF0 is true for a position with no lot, or with nothing above it on the lot and not in a greenhouse.

Notes on batch 6: the names of 0xD7CA10, 0xB95650 and 0xB953B0 come from strings in the exe (icall name, allocation tags). Inferred words, for docs/51 at the merge: "document" (0xD7D000), "script message" (0x76AF90). 0x76AF90 called from a thread other than the simulation thread waits without a time limit (0x1007A9C is -1) until the message server has run the posted messages; if the simulation thread waits for that thread at the same time, both hang [inferred, not seen in game]. One caller is the routing world code at 0x836162; on which thread that runs, and whether clouding or far Sims reach it, is not checked.

## Batches
| Batch | Rows | State |
|---|---|---|
| 1 | 0x63DBDC, 0x80D990, 0x80DAC0, 0x80D840, 0x945550 | done: 4 proven, 1 unproven |
| 2 | 0x9455F0, 0x80D9D0, 0x990140, 0x990B30, 0x98FD20 | done: 5 proven |
| 3 | 0x621620, 0x984200, 0x85A760, 0xC90710, 0x64DC70 | done: 5 proven |
| 4 | 0x62D0D0, 0x814380, 0xA67440, 0xD702A0, 0x73B8C0 | done: 5 proven |
| 5 | 0x73B9A0, 0xD67AF0, 0xC7F410, 0xC81340, 0xC815E0 | done: 5 proven |
| 6 | 0xD7CA10, 0xD7D000, 0xB95650, 0xB953B0, 0x76AF90 | done: 5 proven |
| 7 | 0x933A60, 0x728880, 0x7488B0, 0xCE9170, 0x61A240 | not started |
| 8 | 0x616E50, 0x5AD800, 0x5A1670, 0x7D9C50, 0x6F21F0 | not started |
| 9 | 0xAA0580, 0xC90010, 0x783940, 0xB2A990, 0xA85390 | not started |
| 10 | 0xC73410, 0x4E1CE0, 0x743980, 0x78E8F0, 0x792FB0 | not started |
| 11 | 0x78E960, 0x8643C0, 0x6AA0C0, 0x700F70, 0x950AE0 | not started |
| 12 | 0xB32960, 0xB96BB0, 0xB96A40, 0xBFA160, 0xD74690 | not started |
