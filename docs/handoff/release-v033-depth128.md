# Handoff: release/v033-depth128 (2026-12-03)

Branch `release/v033-depth128` (from `bugfix/v033-gate-fails-1203` 7632782b5), worktree `.claude/worktrees/release-v033-depth128` (keep it: game-copy/*.m1203d builds came from it). Rodney 2026-12-03: Dalexlol's PR #816 `[Interp] Depth128` ships ON in v0.3.3 as a hotfix; no full gate: its checks ride in `v033-final-suite-1203.json` on bugfix/v033-gate-fails-1203 (chain `v033-final-1203`, from that worktree). `release/v0.3.3` is NOT moved here.

## What is on the branch

1. #816 imported as is (head d9708e754), contributor author.
2. CI fixes: 22 zero rows in `ts3addr-ea169.h` / `ts3addr-retail167.h` (C2975 + follow-on C2737 `kIdSites`; ts3addr-check), detour code under `#ifndef TS3A_TABLE` (C4505 on table builds), `tools/ini-sections.json` Interp. ea-ini zeroes `[Interp]` on EA.
3. Lenovo's repro v10 (ccacac5e1 only; 7aaf5af6b is EA-only, not taken): bp-wdasync-stuck strand hold needs held_min >= 25.
4. Depth128=1, ts3native 0.36.310-m1203d, docs/873 §7, ledger §657, PLAN line.

## Set m1203d

See docs/data/builds.json (`*.m1203d`). ts3fixes = `ts3fixes.package.v033gf1203` bytes (hook trim 19dcf406b).

## EA 1.69 parity: addresses to map (Lenovo)

The feature is Steam 1.67 only today: `ApplyInterpDepth` returns at `#ifdef TS3A_TABLE` (SKIP line) and the 22 rows below are 0 in `ts3addr-ea169.h` (and retail). To port: map each row, check the bytes, then drop the `#ifdef TS3A_TABLE` SKIP (and the `#ifndef TS3A_TABLE` around the detour) and the `// unresolved` lines. Hint [inferred]: ves_exec is 0xE53EB0 -> EA 0xE53F00 (+0x50, existing row), so if the function body is identical every site is +0x50; verify bytes per site, do not assume.

Already mapped (existing rows): ves_exec 0x00E53EB0 -> EA 0x00E53F00; pause check 0x00E53550 -> EA 0x00E535A0 (detour; prologue `8B 44 24 04 80 B8 48 01 00 00 00` must match); `GC_IS_INITIALIZED` 0x011F30D0 (existing row). Struct offsets used: task state +0x140 (depth), +0x148, +0x3C (64-slot table), record size 0x130.

New rows (22, all in ves_exec; Steam bytes; instruction length / patched field -> new value):

| Steam | Instruction | Steam bytes | Patch |
|---|---|---|---|
| 0x00E53EB3 | mov eax, 0x4C74 (_chkstk size) | B8 74 4C 00 00 | 5 / field +1 (4 B) -> 0x99A4 |
| 0x00E53ECF | lea eax, [ebp-0x4C74] (array global) | 8D 85 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E53F34 | resume: record | 8D BC 05 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E5405E |  | 8B 8C 05 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E54068 | record +8 | 8B B4 05 94 B3 FF FF | 7 / field +3 (4 B) -> -0x999C |
| 0x00E5406F |  | 8D 84 05 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E543EA | frame return | 8B 8C 05 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E543F1 | record +4 | 8B BC 05 90 B3 FF FF | 7 / field +3 (4 B) -> -0x99A0 |
| 0x00E543F8 | record +8 | 8B B4 05 94 B3 FF FF | 7 / field +3 (4 B) -> -0x999C |
| 0x00E543FF |  | 8D 9C 05 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E544BA | frame save arg | 8D 95 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E544FA | sim_chkyld: pause check arg | 8D 8D 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E54535 | sim_chkyld2: pause check arg | 8D 85 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E56290 | cmp edx, 0x3F: the limit | 83 FA 3F | 3 / field +2 (1 B) -> 0x7F |
| 0x00E562A4 | common push: caller record | 8D 84 05 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E562F2 | common push: callee record | 8D BC 15 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E5939F | sim_sleep: pause check arg | 8D 8D 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E59796 | exit: frame save arg | 8D 95 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E597C5 | lea esp, [ebp-0x4C80] (exit A) | 8D A5 80 B3 FF FF | 6 / field +2 (4 B) -> -0x99B0 |
| 0x00E597F0 |  | 8D BC 15 8C B3 FF FF | 7 / field +3 (4 B) -> -0x99A4 |
| 0x00E59841 |  | 8B 85 8C B3 FF FF | 6 / field +2 (4 B) -> -0x99A4 |
| 0x00E59872 | lea esp, [ebp-0x4C80] (exit B) | 8D A5 80 B3 FF FF | 6 / field +2 (4 B) -> -0x99B0 |
