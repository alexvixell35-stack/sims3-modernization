# othersims matrix keep line (2026-12-30)

- Branch bugfix/othersims-matrix-keepline-1230, gate base b687877be. Cause and fix: docs/12392-clouded-other-sims.md, last save matrix section.
- Fixes: page-in line instead of keep line, sim_gone_load armed, re-cloud before the reload ON save, running re-cloud waited for (600 s).
- Done: save-matrix self-check, commit, push, dry run, audit. Not done: selftest-all on the head (gate slot runs it), live run.
- Open: the clouded lot's objects are not compared after reload.

## Chain141 asi fix (102431b4ff)
- Repinned to clouded-sims-join-1228r2-ea169 (300c6566e4e0), guard in queue.ts preflight, NOT RUN. No runs of mine alive.
- Merger: bugfix/asi-edition-guard-1228 (156c07d79a, 2c46926e00) already has a wrong-edition refusal in builds add + queue dry run, not in this branch: keep one.
- Wrong-edition pin still to run: family-switch-1227-ea169 (family-switch3-1227-ea169). Scan limited to 40 newest branches.
