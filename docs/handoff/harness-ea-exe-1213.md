# Harness: the EA game process counts as the game (branch `bugfix/harness-ea-exe-1213`, base merge/integration-1212e bfdae93f4)

Written 2026-12-13 on the EA laptop. Offline only. Not folded.

On the EA app the game process is Sims3Launcher.exe. Checks that looked for TS3W.exe only read a running EA game as "no game".

## Done
- idle-watchdog.ts: the deadlock sweep could kill a chain that runs the game without queue.ts. Port of a79e5cfbb and 87fe3f41f from release/v035.
- player-baseline.ts: `accept` took a new player snapshot while the game ran.
- night-plan.ts: the generated chain script did not wait for the game and did not end it after a failed queue.
- quiet-services.ps1: started vendor services under a running game. leak-stress-drip.py: ended at once with "game gone".
- game-exe.ts: its self-check searches tools/harness for these shapes now, with a sample line for each.
- Self-checks of the four .ts files pass with TS3_EXE=TS3W.exe and TS3_EXE=Sims3Launcher.exe; leak-stress-drip.py --self-check passes; quiet-services.ps1 parses only (it starts services, so it was not run).

## Seen, not changed
- tools/turbo-compat.ts:141: the Bin state guard sees TS3W.exe only (outside tools/harness, Apex is Steam only).
- net-block.ts:19 blocks the TS3W.exe path in the firewall; rewind-census.ts, rewind-smoke.ts, frames-attach.py, jit-piece-bench.ts and weather-ab.sh are Steam or Linux tools.
- The player kit process lists (TS3Kit.ps1, TS3Bench.ps1) do not name Sims3Launcher.exe. This one can matter to EA players.

## Left
- Mutants of idle-watchdog.ts, player-baseline.ts, night-plan.ts, game-exe.ts: `node tools/harness/run-mutants.ts <file>`, one at a time.
- Full selftest-all, then the fold into merge/integration-1212e by the agent that owns it.
