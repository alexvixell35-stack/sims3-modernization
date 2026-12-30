# Handoff: far take children / beeper, risk check (2026-12-21)

Branch `feature/far-take-child-beeper-design-1221`, doc docs/1041 §15, ledger docs/51 I-874-14..17. Stopped at the
context cap. Nothing runs (no background process started).

Open, in order:
1. **R1 census (RUN FIRST):** build a census-only ts3fixes build (counters 9637-9654 + `farcost` stopwatch, switch
   OFF in every shipped ini, no behaviour change); repros.json entry `far-census-sv` (trigger: recloud the NPC homes
   via ts3agent, then idle 10 min) and Bridgeport twin; queue `far-child-beeper-census-1221` with `gateBranch`,
   `gateWaived` (test-only, Rodney 12-21) after selftest-all 0 FAIL; dry-run; do not start.
2. **R3:** read `DaycareWorkdaySituation` and `DaycareChild*TransportSituation` child pick in `game-copy/il-ea169`;
   drop C8 if it reads descriptions only or builds through `Instantiate`.
3. Check I-874-15 in the 1.69 IL (`ldvirtftn` at the `School` alarm adds).
NRaas source: `game-copy/nraas-src` (sparse clone of commit 2f57186 without `Sims3/`, git-ignored, read and cite only).
