# Handoff: mutrows-tools-1231 (all files have rows)

Base 0b0fabfad7. Rows + cases committed, anchors each found once outside marker lines, self-checks pass:
listed-dialogs.ts (6 rows), live-read.ts (7), recloud-frames.ts (11), save-hash.ts (15), triage-pack.ts (17),
jit-cloudwarm.ts (21), spawnclear-order-selftest.ts (9; now a judge(rc, sg) with 10 broken-source cases).

No mutant has been run: the selftest-scope-guard hook allows mutant runs only to ts3-merger on
fold/*, merge/*, master or release/*. Kills were checked by reading only; the merger runs them.

Not covered by rows: jit-cloudwarm normOf / refresh / census (need the index, DLLs, selftest.exe).

Seen, not fixed: triage-pack `--out x.md` with two failed rows of the SAME job (a rerun in one jsonl)
gives both packs one file name, so the second overwrites the first.
