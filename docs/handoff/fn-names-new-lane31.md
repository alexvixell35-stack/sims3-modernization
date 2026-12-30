# Function names, lane 31: handoff (2026-12-25)

Finished parts and EA bug notes are in `fn-names-new-lane31-done.md`: grep it by address, do not read it whole.

Branch `feature/fn-names-lane31-1224`, worktree `.claude/worktrees/fn-names-lane31-1224`. The base is 9d93b82ba7, the list commit on `feature/fn-names-lanes23-38-1224`, the same base as lane 30. One writer only.

Method, steps, rules and limits: the last sections of this file; worked examples are in `docs/handoff/fn-names-new-lane30.md` on branch `feature/fn-names-lane30-1224`. Proof rules: `docs/handoff/fn-names-outward-1224.md`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

## List
The 300 rows with `lane` 31 in `docs/data/fn-lanes-new.csv`, 0x594680 to 0x6A5BF0. The list commit reserved lanes 23 to 38 together, so later lanes cannot overlap; nothing was picked again here. Areas [inferred, from callers and strings]: renderer 157, routing 124, host 9, world 8, base 1, resource loading 1. Names go only to `docs/data/fn-names-new-lane31.csv`.

- Overlap [verified, 2026-12-25, local refs]: no other lane and no name list in `docs/data` has these rows (`python t/ov.py`, `PYTHONPATH=. python t/st31.py`), but those scripts do not read `tools/ghidra/symbols`. The branches `feature/fn-names-lots-1224`, `-map-1224` and `-resource-1224` name 195 of the 300 there, 80 of them already in our csv. Details: done file, grep `Overlap`.
- Function starts: all 300 are in the function list, have a call, a jump or a pointer to them, and start after padding, except 20 that `t/st31.py` prints. 19 of those 20 are called and follow a return or a jump table [verified: bytes before them, disassembly not read]. 0x697240 is reached only by a jump from 0x6972A0, outside its body and after its return, so it is a real function [verified: disassembly]. No row like 0x4AE8BA was found.

## Overlap rule (decided 2026-12-25)
- Names from scripts and `Parent__hN` placeholders on unmerged branches count as unnamed: do not skip those rows.
- Rows whose old name comes from an agent that read the body go to the back of the lane, not out of it. Counted here: 39 (27 in the routing list of lots/map/resource, 5 of them marked inferred with only a part read; 12 in the render list of `feature/fn-names-render-1224`). The census said about 42; the difference was not traced.
- We name a row that has an old name: keep ours, put the old name in `conflict`, read the disassembly again when the meanings differ. An old list is never proof.
- `python game-copy/names2/t/old31.py w` from the worktree root writes the `conflict` field. Run it after every `addlane.py`, which empties the field of the rows it adds.

The back of the lane, in this order, after all other rows: 651710 652140 6521B0 652230 6522F0 652350 6523C0 652780 653A00 653FE0 654200 654280 6545A0 664330 6674F0 667960 667A30 667A90 667AF0 668780 668B70 668BC0 668DB0 669E50 669EC0 66BB90 66BEE0 688DB0 694340 694380 696980 696D90 6972B0 6973B0 6974F0 697740 697E70 69D390 69E310

## State
**LANE FINISHED (2026-12-25). Final count: 237 of 300**, the most this lane can reach, accepted. The csv has 283 rows; 46 of them are library template code and do not count (settled rule of 2026-12-25). Those rows stay in the csv: 61A530 61A580 61A600 61A820 61EDC0 61F120 61F1F0 622200 624D20 625CC0 626040 6260D0 626760 6267B0 626C80 628690 628840 629090 629640 629830 629950 6299C0 629A70 62A1B0 62A200 62A260 62AA00 62E550 641770 643D90 650530 650590 6505D0 650630 650690 6507C0 650830 651640 652980 653790 653E10 664DD0 68A180 68A1E0 68A270 68B010. Batches 1 to 4 are closed; of batch 5 the parts `l31b5a` to `l31b5y` `l31b5aa`, `l31b5ab` and `l31b5ac` are judged and added. Notes on the last parts and their possible EA bugs: done file, grep `l31b5ac`, `l31b5ab`, `l31b5aa` or `l31b5y`; how the library rows were picked: grep `Library rows`.

**Open rows:** none. 17 rows of the list have no csv row because they are library template code (next paragraph); 46 more library rows are in the csv and do not count: 237 + 46 + 17 = 300.

**The merge must do** (nothing else is left in this lane; final HEAD is the commit that wrote this line):
- Take `docs/data/fn-names-new-lane31.csv`, this file and the done file. Do not run `addlane.py` again: it empties `conflict`.
- Check for double names against the lanes not merged yet, add the `docs/index.md` line, and update docs/51 and the counts (237, not 283).
- Make the doc corrections and renames listed in the done file: grep it for `For the merge`, `for the merge` and `docs/99`.
- Rename the script names of 0x694240, 0x6942C0, 0x694140 and 0x694150: they belong to the gamma pass, see `l31b5ac` in the done file.
- Keep the worktree until the merge is done: the frozen proposals exist only there.

**Left out:** 697BD0, 697CB0, 69DD30, 69DF00, 69EBD0, the whole part `l31b5z` (651710, 652140, 6521B0, 652230, 6522F0, 652350, 6523C0, 652780) and 653FE0, 654280, 6545A0, 664330 are library template instances, not EA functions (the briefs: EA functions only). They get no row. `l31b5z` is not judged and `addlane.py` is never run on it.

**How:** pick the rows by group and address without the back rows (`python t/open31.py` in `game-copy/names2` lists the open ones). Only 5 of the rows left out are open before the 39 back rows. Double-name check on all branches: `python game-copy/names2/t/nm.py PART` from the worktree root (all four fields must be in `prop0.txt`). Do not use `dup.py` or `near.py`: old and slow. More than 5 rows: split the blind input by target for two readers. The brief for the blind reader must forbid `|` inside a field. Do not put hints on the open points or the answer into this file before the blind reading: a judge who is also the reader sees them.

Batches: 12 of 25, sorted by group and address; parts of at most 8 rows, at most 5 rows for each blind reader. `bash t/show.sh N` writes the listings of batch N into `l31gN`: change that folder first for N of 2 to 8, those names belong to parts.

## Mistakes to avoid and leads

- Run `python t/clash31.py` after `addlane.py` (it reads the csv only), from `game-copy/names2` and with `PYTHONIOENCODING=utf-8`, or it stops with an error.
- Check argument order, the direction of a test (1 = clear or 1 = blocked) and world against lot coordinates: drafts got these wrong before.
- 0x641410 and 0x641770: "RoutingPathNode" is the 48-byte node and "RoutingNode" the 64-byte node, as in 0x6417B0 RoutingPathNode_CopyRange and 0x6495E0 RoutingNodes_MergeShortWaterRuns; docs/99 has the fields. The two names are easy to mix up.
- Lines on addresses still open are in the done file: grep it for 69FA40.
- Doc corrections and renames left for the merge are in the done file: grep it for `For the merge`, `for the merge` and `docs/99`.

## Files
- `game-copy/names2` is a real copy of lane 30's, without its batches (no junctions or links); the paths in the scripts point to this worktree. Never delete the worktree: the frozen proposals exist only there.
- The exe and the function list are read from the main checkout, read only.
- `docs/index.md`, docs/51 and the counts are for the merge. The merge needs an index line for this file.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane31-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==31' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 31-1, folder `l31g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l31g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments (a blind reader went wrong on this at 0x618EB0). All numbers in the listing are hex, also shift counts.
3. One line per function in `l31g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l31g1/prop0.txt > l31g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l31g1/prop0.txt l31g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l31g1/blind/out0.txt`.
7. Check `sha256sum -c l31g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l31g1/approved.txt`, one per line, then run `python addlane.py 31 l31g1`. Run it twice: the second run must change nothing.
9. In this file: state, disagreements, use (save, load, stutter, routing, clouding, memory, crash) and possible EA bugs. Commit the csv and this file only.

A row without agreement stays out of the csv and is listed here as open.

## Do not run
- `mk.py`: it overwrites grades in the shared lists. The old `add*.py` (not `addlane.py`), `gen*.py` and `doc*.py` write to shared lists or docs too.
- `run25.sh`, `tools/ghidra/names/count.py`, rows in docs/51 and the line in `docs/index.md`: for the merge only. `run25.sh` resets `docs/data` to HEAD.
- `lanes_new.py --more`: the lists are fixed.

## Limits
- Do not name functions outside your own list, also not callees: note them here.
- Addresses are those of the Steam exe 1.67; the EA exe 1.69 has others.
- `game-copy/names2` is a real copy (no junctions or links); the paths in all scripts point to this worktree. Never delete the worktree: the frozen proposals exist only there. Old text inputs are missing, so old batch scripts can fail.
- The exe and `facts2.tsv` in the main checkout are shared, read only. No decompiled code in git.
