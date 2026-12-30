# Handoff: M18 gate 2 (2026-12-09, stopped at the usage cap)

## Done (pushed, `bugfix/ea-seasonmut-gate2-1209` on dev)
- Gate 1 triage (both arms repro design, no M18 code fault): fix arm ran ChangeLotType inside the 1 s flush settle on a
  near-the-camera home (STILL-OUT); reference arm refused (`cloudedborn: REFUSED native born not live`, Born=0).
- 54a095cdc: test-only ops `recloud-lottype-m18:<off|on>` (static flag, default on, no tunable) and `recloud-lottype-left`;
  repros `clouded-lottype-as` / `-vanilla-as` (camera world view, 3 s settle, `recloud-status out >= 1`, left check;
  reference = Born=1 + M18 off).
- f2c651fa6: set `clouded-1208l-ea169-sp-fix1-sm2` registered (tunings = sm, 0 diffs); queues
  `clouded-seasonmut-gate2-1209-ea.json` and `clouded-seasonmut-gate2-vanilla-1209-ea.json`, dry-run clean
  (TS3_MACHINE=ea-laptop TS3_LAUNCH=ea). selftest-all 497 PASS, 0 FAIL. Ready to chain.

## Left (Steam, not committed)
- Worktree `../s3m-seasonmut-m18`, branch `bugfix/clouded-seasonmut-m18-1209` off dde9fc673: the same C# change, repros
  `-sv` and `-as` rewritten (scratch script logic as on EA), `clouded-seasonmut-gate-1209.json` reference arms Born=1 and
  timeout 60, docs/370 §157 note. Uncommitted: selftest-all was stopped at the cap. Next: run
  `env -u TS3_EXE node tools/selftest-all.ts` there, commit (`🐛 ...`, body, `Assisted with AI`, user@example.com), push to
  dev. The Steam queue's pinned `ts3fixes.package.seasonmut-1209-gate*` predate the ops: rebuild and repin in 1208p.

## Open risks for the rerun
- Reference `left` needs forbidden >= 1: inferred (vacant homes have beds etc. that community types forbid), not seen yet.
- The camera world step is soft; if Aurora Skies has no clear spot, the `recloud-status out >= 1` step FAILs (reads as hollow).
