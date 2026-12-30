# Handoff: frozen page-out open checks (2026-12-10, branch docs/frozen-pageout-checks-1210)

Done: docs/399 sec. 10.1 (O1 / O3 / O4 / O6 results, fixes, pre-mortem), ledger §783, I-753-1 refuted, I-753-2 verified, index line.

Left:
- selftest-all: 1 FAIL `tools/selftest/farsimshells/run.ts` (267 s). This branch changes docs only; the FAIL is not caused here and was not investigated (stopped at the context cap). Recheck it on the dev head.
- Build the fixes for ON (none built): O1-a decide before the freeze, O1-b household-linked NPC predicate in `FpoGate`, O3-a `CbFirst` cancels F, O4 day-period timers not shifted.
- Optional: O1-c spawn replay on cancel, O3-b kill-after-page-in list, O4 handle snapshot, dt logging. O2 native side still open.
