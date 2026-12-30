# Handoff: [DirWatchGuard] on EA 1.69.47 (2026-12-24)

- Branch `bugfix/v037-dirwatch-ea-1224`, from `merge/v037-final-1224` @ cf59dbab18.
- Done: four address rows, the guard's `ts3a_noaddr` return removed, static proof in docs/890 §7, ledger docs/51 §874.
- Steam asi byte-identical before and after (`/Brepro`). EA and retail builds compile clean with `/W4 /WX`.
- Do not regenerate `ts3addr-ea169.h` with `port-run.ts --table` for this: it also changes rows of other features.
- Open: no EA game run yet. Look for `OK   dir watch guard: 0x004DAEB6` and a first-batch line. The version string is not bumped.
