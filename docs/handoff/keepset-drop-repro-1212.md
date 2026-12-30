# Handoff: keepset-drop repro (branch `bugfix/keepset-drop-repro-1212`, from merge/integration-1212c d9d69cb6d)

- FAIL `keepset-recloud-drop-1212` / `sv-keepset-drop-fixed` (2026-12-12 18:58) = hollow repro. Log: `recloud refused lot=0x6C11001A7D98EA10: near a household Sim (before the freeze acts)`, raised by `RcPreDecide` (`CldNear`, 250 m) [verified].
- The seed op runs the same `RcPreDecide` and accepted that lot 2.5 min earlier [verified in code + log]; so a household Sim came nearer [inferred: no position was logged]. The lot is not retried: `Cb2FeedStep` drops it and its keep want [verified in code].
- The control build seeded the same lot (0x6C11001A7D98EA10, ahead=28). It ended the same way (hollow, 19:17): the pair proves nothing.
- Fix, repro only: after Play the household's autonomy is off and its queues are cancelled (both repros), plus `household_where` at the seed and after the feed. Product checks unchanged. No new regex, so no regexCases change.
- Not proven in game. If the lot is refused as near again, read the two `household_where` answers. Next step then: `SgSeedKeep` takes a lot more than 250 m plus a margin away (test op, needs a rebuild of the set and `-ctl`).
- Second risk: `native begin -7` refused 7 of 41 feed lots after the gate cleared them, one of them a vehicle-keep lot (0x6C11001ADE9027C0). Such a seed lot passes the verify-keep step without a page-out; its meaning was not looked up.
