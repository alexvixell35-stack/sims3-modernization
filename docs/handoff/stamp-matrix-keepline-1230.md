# stamp matrix keep line (2026-12-30)

- Branch bugfix/stamp-matrix-keepline-1230, gate base e8cccb804. Cause and fix: docs/12391-recloud-commit-slice.md, last save matrix section.
- Fixes: page-in line instead of keep line, sim_gone_load armed, re-cloud before the reload ON save, running re-cloud waited for (600 s).
- Done: save-matrix self-check, commit, push, dry run, audit. Not done: selftest-all on the head (gate slot runs it), live run.
- Open: the clouded lot's objects are not compared after reload.
