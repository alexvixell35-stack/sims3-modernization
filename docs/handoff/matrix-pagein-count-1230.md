# matrix-pagein-count-1230 handoff (2026-12-30)

- Branch `bugfix/matrix-pagein-count-1230`, base 02979e52a5, pushed to dev. Game PASS on EA 2026-12-30 12:40 PHT (chain177b, 82/82 lots, 99/99 objects, lot loaded back at both saves). Design: docs/405 section 40.
- Code commit to cherry-pick: 206a22fd9cc900027f840a781a42578948a70ec7. `git merge-tree` (merge base = its parent): clean onto abcefb27a8, 7ca89c3372, 0aca937fbc, bb0a086c28, 853a2dfeaa, ee8a8feb08.
- Queue: `matrix-pagein-count-1230-ea`, one job, about 10 min.

Queue files elsewhere with the same `recloud save page-in lot=` count (matrix jobs 2, trip jobs 1), to change to `recloud in lot=0x[0-9A-F]{16} census=equal objects=[1-9][0-9]*/` with the two regex cases:

| Ref | Queue file in tools/harness/queues |
|---|---|
| abcefb27a8 | stereo-keep-savematrix-rerun3-1230-ea.json (2 and 1) |
| 7ca89c3372 | recloud-commit-savematrix-rerun1-1230-ea.json (2 and 1) |
| 0aca937fbc | othersims-savematrix-rerun1-ea169-1230.json (2 and 1) |
| bb0a086c28 | matrix-household-pick-1230-savematrix-rerun1-1230.json (2), quit-reload-join-1229-savematrix-ea.json (2) |
| 853a2dfeaa | release-1-matrix-ea.json (2 and 1) |
| ee8a8feb08 | quit-reload-join-1229-savematrix-ea.json (2) |

`recloud-boats-1224.json` (count 1) has the line on several refs and is not covered here.
