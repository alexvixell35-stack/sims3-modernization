# privacyshoo: the shoo wait ends once the room is clear (2026-11-29)

- Hardware: Windows 11, 32 logical CPUs, game pinned to CPUs 4-31 by the harness; the machine was in use beside the runs (timing invalid by the harness' noise check, so only in-game counts are compared, no ms/s).
- Game: The Sims 3 1.67 (Steam), the player's mod folder (simler90 UPDATE242 core + patches, NRaas, Apex Radiance).
- Build: `post/privacyshoo-1129` 7505b95f (tested; rebased on main 6ca0b4ec as bb2016af, only the agent's switch-name list changed in the rebase). ts3native: 0.36.307-exithooks1 (no native change). Two ts3fixes packages from that commit: off arm = tuning `kPrivacyShooLog` only; on arm = tuning `kPrivacyShoo`, `kPrivacyShooHousehold`, `kPrivacyShooLog`. The off arm is off by tuning, not by a runtime toggle.
- Save: Baseline-BP. Scene: repro `party-small-house-normal` (the 8-Sim Cramped household at home, one of them hosting 30 townies), 24 min.
- Method: queue `prtest1129psh-local`, ABBA (off, on, on, off), one load each. Read: the `privacyshoo:` line logged at the end of every room clearing (both arms).

| job | room clearings | shooer | mean (median, max) sim-min to a clear room | sim-min the room was already clear while EA waited | waits ended by the fix | rounds > 1 | FailedToShoo |
|---|---|---|---|---|---|---|---|
| `pshoff-34040` | 12 | household 12 | 7.42 (7.79, 13.76) | 27.4 | 0 | 2 | 0 |
| `pshon-34041` | 4 | household 4 | 3.76 (3.52, 6.77) | 0.0 | 4 | 0 | 0 |
| `pshon-34042` | 4 | household 4 | 2.92 (2.85, 3.47) | 0.2 | 4 | 0 | 0 |
| `pshoff-34043` | 9 | household 9 | 7.61 (7.20, 8.61) | 28.5 | 0 | 0 | 0 |

- All 4 jobs PASS (26.0-26.4 min). Hitches: max 132-227 ms, none >= 300 ms in any job.
- Crashes: none. Script errors: 11 in the window, all WishVariety and ErrorTrap status reports; none names `PrivacyShoo`, `ClearRoom` or Ts3Fixes.
- Every shooer in this scene was a household Sim, so the on arm tested the `privacyshoohh` path. The NPC-only switch (`privacyshoo` without `hh`) had nothing to act on here: it is not measured.
- The on arms logged fewer clearings (4 and 4 against 12 and 9). I have not shown why. One possibility: shorter waits leave fewer Sims queued behind a bathroom, so fewer later uses need a shoo.
- Who was in the room (the `list:` field): mostly Sims already running `Be Shooed To Next Room` (14 of 33 names), then `Be Embarrassed`, `Mop Up Puddle`, `Nap`. EA's wasted time is the fixed 7 sim-min wait after they have left, not a Sim that stays.
