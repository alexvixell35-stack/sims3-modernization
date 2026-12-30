# FireClip cut for v0.3.6 (2026-12-20)

Branch bugfix/fireclip-cut-1220 = bugfix/fireclip-flee-fallback-1220 @5b14a6f0a7 with the flee fallback taken out (source only; no build, queue or game run).

Why: smoke v036-fireclip-smoke-1220 FAILED (repro "patches" answer never matched `"fireclip_react_(far|flee|ring)":[1-9]`, no reaction counted; fix or repro at fault was not triaged). Rule (Rodney 2026-12-20 ~21:00 PHT): smoke or rounds fail -> cut the household part and the new flee code, keep kFireClip and the SaveHold part. Unreleased code, so "fix, don't switch off" does not apply.

- Reverted (git revert, tree == 9a1bd38e4d): d4aaf99a17 (far-place flee fallback, memo, SnapAllowed, counters 7983/7984), 26c2ce8418 (smoke queue, repros, gen-fire-rounds pins), 40c7929373 (builds.json fireclip-flee-1220 sets), 5b14a6f0a7 (fix-ledger row).
- Switch: kFireClipHh default true -> false (Instantiator.cs, tools/setup/build-fixes.ts ini). kFireClip stays ON.
- Kept: FireClip.cs/FireReach.cs SaveHold part (fire half of the save fix), flee/ring/stay react code of fireclip-stuck-1220 (counters 7980-7982).
- Constraint: the fire half of the save fix must never be reverted while kFireClipHh is ON; with Hh OFF it is only a guard. Rounds queue v036-fireclip-rounds-1220 still has a household (Hh) arm: merger decides whether to keep it as an opt-in test.
- docs/handoff/fireclip-stuck-1220.md round 3 "kFireClipHh stays ON" is superseded by this note.
