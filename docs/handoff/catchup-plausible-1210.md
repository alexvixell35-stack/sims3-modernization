# Handoff: plausible uncloud catch-up (design/catchup-plausible-1210, 2026-12-10)

Branch `design/catchup-plausible-1210` from `feature/clouded-uncloud-catchup-1210` @687af2238. Design: docs/370 §54.7, ledger
docs/51 §776 (reserved through tools/registry.ts). Built, NOT RUN, queue NOT chained.

## Classification (full table in docs/370 §54.7)

| item | class | dir | before (fires) | after |
|---|---|---|---|---|
| plant growth + fruit | c, window 240 h | + | 1 / plant / day + fruit | <= 10 / plant |
| spawners | c, window 24 h | 0 | ~16 / spawner / day | <= ~16 / spawner |
| honey | d, window 30 h | + | 4.8 / box / day | <= 6 |
| nectar | b, window 24 h | 0 | 1 / day | 1 |
| fishing spots | a, net state (`FishNet`) | 0 | 3 / spot / day + VFX churn | <= 2 calls, no churn |
| food spoil | d, damped cap 2 | - | ~4 (bounded) | <= 2 / food |
| trash, shreds | d, damped cap 1 | - | <= 2 | <= 1 |
| pumpkin, melted heap, wildflower | f | 0 | 1-2 | unchanged |
| GC-9 once alarms, carry, seasons M1-M18, world-start replays | f / e / b | mixed | once | unchanged |
| fire at page-in | hazard damp | - | resumes, once-fired spread + burn | out at page-in |

## Negative damping: built

`CloudedCore.CatchUpNegCap` (group + cap per owner) in `CatchUpRun`; over-cap alarms stay as EA set them. Switch
`kCloudedCatchUpPlausible` (ON), which also carries the windows.

## Fire verdict

[verified Fire.cs] spread 5 min, lifetime 180 min, `StateChangeObjects` burns objects to ash. Page-out does not freeze them: the
carry restores the time left and GC-9 once-fires spread + burn in the page-in frame [inferred I-776-5]. Built `CxFireDamp`
(`kCloudedCatchUpFireDamp`, ON): EA `ExtinguishFire` per fire + `Lot.RemoveAllFires`, after the household / unknown exits and before
the replay. Logged `fires-out=N`; state line `fires=`.

## State

- Code + unit cases (`CatchUpPlausible`, 7 new mutants, 137/137 killed in cloudedcensus) + wiring checks.
- Build `build/ts3fixes.package` (tag catchup-plausible-1210) staged as `game-copy/ts3fixes.package.catchup-plausible-1210`.
- Queue `tools/harness/queues/clouded-catchup-plausible-1210.json`: dry-run preflight ok (43 ok). NOT chained.
- selftest-all at the WIP commit: 506 PASS, 0 FAIL, 0 TIMEOUT (ran while a chain job was live; no game started by this lane).

## Items left

1. Done: `ts3fixes.catchup-plausible-1210` registered (sha 970211b0ac23...), `builds.ts check` OK.
2. Run the queue after the exact-page-in chains; check `lost=`, `fruit-off-harvest=0`, `fires=0`, spots net state.
3. A forced-fire re-cloud repro (fire before `recloud-out`, expect `fires-out=1`, `fires=0`) to verify I-776-5.
4. Resumable `CatchUpRun` across frames + timer-list cache only if a live line shows a frame over budget.
5. Native selftest not run (no native change).
