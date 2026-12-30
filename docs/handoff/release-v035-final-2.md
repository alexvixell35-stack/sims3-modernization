# Handoff: release/v035-final-2 (2026-12-14, 21:15 PHT)

Nothing published. Base: release/v035-final 2ca57e98f7 + test/plant-alarm-2-1214 25663fa93e (contains test/save-removal-4-1214 bf284cc6f).
Product: `git diff 052cc15cd HEAD -- native mods/ts3fixes` is empty.

## Done
- Public strip: rule for old build folders, extra strip list, rules fitted to this tree. The .map files stay tracked, because untracking changes native/.
- publish-public.ts: names the failed check, uses the long temp path (git refused the short one).
- propagate.ts: a release/* branch takes a fix only when the scope holds its full name; self-test case and mutant marker.

## Left
1. Run the mutants of tools/publish-public.ts and tools/harness/propagate.ts (not run; another self-test run was active).
2. Repeat the dry run: `node tools/publish-public.ts sync --ref release/v035-final-2 --strip-extra tools/public-strip-preview.json --message-file <msg>`.
3. Add `^docs/archive/handoff/` to tools/public-strip-preview.json and test it: these new files are not covered by the docs/handoff/ rule.
4. Save texts: the owner chooses the version first. CHANGELOG.md, docs/FAQ.md and docs/PLAYERS.md on this branch still hold the old wording; do not sync before that.
5. selftest-all and the gate on the final sha, both editions.
