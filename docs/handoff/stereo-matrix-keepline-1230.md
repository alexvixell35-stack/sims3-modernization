# stereo matrix keep line (2026-12-30)

- Branch bugfix/stereo-matrix-keepline-1230, gate base b4ee7ee565. Cause and fix: docs/405-native-event-reentry-audit.md, last save matrix section.
- Fixes: page-in line instead of keep line, sim_gone_load armed, re-cloud before the reload ON save, running re-cloud waited for (600 s).
- Done: save-matrix self-check, commit, push, dry run, audit. Not done: selftest-all on the head (gate slot runs it), live run.
- Open: the clouded lot's objects are not compared after reload.
