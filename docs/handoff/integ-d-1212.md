# integ-d-1212 fold handoff (2026-12-12)
Worktree .claude/worktrees/merge-integ-d-1212, branch merge/integ-d-1212 (dev pushed), base merge/integration-1212 @71e2cc31d.
Folded: bugfix/clouded-saveload-reserve-ids-1211 (459bb05f5; native build + selftest ok, registry check 0 problems).
Local heads were already on dev (reserve-ids 1920c92f2, deferred-catchup bcfcab550, liveness-g a2d23f4bd = tip); nothing to push.
Not folded yet: feature/clouded-deferred-catchup-1211 (merge attempted and aborted, nothing committed), feature/world-liveness-g-1211.

## Recipe that worked (reserve-ids; same shape expected for the other two)
- Two merge bases (15175b83e, 29b2eb344). Files with 0 lane-unique commits (`git log --no-merges HEAD..<lane> -- <f>`): `git checkout --ours -- <f>`
  (Fixes.cs, Far*.cs, PatchHandlers.cs, ts3native.cpp, reap-watchers.ts, registry.md, reservations, gameplay-preconditions.csv).
- Far counter blocks stay at integration slots (FO-11 5520, T4 5540, FO-12 5560, FO-15 5580); lanes carry 6550-6629 moves: drop them.
- queue.ts / log-sinks.ts / selftest-all.ts: lane == base, so take HEAD (auto-merge regressed queue.ts otherwise). Check `git diff HEAD -- tools` for regressions.
- After auto-merge look for duplicated blocks (PatchHandlers hp 5490 block, DoorGen FsnTouch line).
- builds.json: `JMB=15175b83e node jmerge.cjs docs/data/builds.json name`, then rewrite as one object per line (`{ "builds": [` header, `] }` footer).
- repros.json: `JMB=15175b83e node jmerge.cjs tools/harness/repros.json`.
- fix-ledger.jsonl: hunk 1 keep both lines, hunk 2 ours.
- tools/selftest/householdexempt/sites.json: rows are separated by lone "," lines (do not normalise); keep ours and add the lane's CloudedSaveLoad.cs row after its separator (deferred-catchup).
- deferred-catchup specifics: CloudedBorn.cs op block: keep npc-digest line, then `saveload-pageone[:alarms]` and `saveload-parked` lines (drop old saveload-pageone line); PLAN gets the lane's 2 lines; docs/370 gets the 1 Note line; PLAN/index conflicts otherwise ours.
- Native build: `cd native/ts3native; MSYS_NO_PATHCONV=1 cmd.exe /c ".\\build.cmd ..\\..\\build\\chk-n"`.
Assisted with AI
