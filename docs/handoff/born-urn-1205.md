# Handoff: born cemeteries, option B (2026-12-05)

Branch `gaps/born-urn-1205` (worktree `.claude/worktrees/born-urn-1205`, base `gaps/clouded-identity-1205` ba5db2812).
Read docs/370 §60.3 (V-660-60c) and §60.6 (what is built).

## Done
- Static pass (§60.1-§60.3), offline urn count (only Moonlight Falls: 5).
- I-660-60a closed [V] (V-660-60c): the stranded urn logic is script-only under its guid; the page-in proxy would be refused. Design = park.
- Built §60.6 behind `kCloudedBornUrns` (default off, needs `kCloudedStableIds`): `CloudedBornUrn.cs`, core rules + selftest/mutations
  in `cloudedidentity`, hooks in CloudedCore / CloudedCensus / CloudedBorn / CloudedIdentityUrn / DisposeSpread.
- Build `ts3fixes.clouded-bornurn-1205` (--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub,kCloudedStableIds,kCloudedBornUrns), staged as
  `game-copy/ts3fixes.package.clouded-bornurn-1205`, registered in docs/data/builds.json.
- Queue `tools/harness/queues/clouded-bornurn-1205.json` (repros `clouded-bornurn-mf`, `clouded-bornurn-sv`), dry-run clean, NOT ARMED.

## Next
1. Run the queue (correctness only). Per-lot MF urn map comes from the game-1 `urnsref` line (`lots 0x..:n`).
2. Read the `other` count of the world-load line (I-660-60c): other world-file script halves stranded on born lots need the same park.
3. Rodney: decide whether `BornDescPlayer` (dead, no household, no Sim = non-player before a household is active) is acceptable.

## Rules kept
No game runs; no counters reserved; native unchanged.
