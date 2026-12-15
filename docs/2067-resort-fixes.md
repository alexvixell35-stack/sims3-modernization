# 2067: resort closing skips the setter's cleanup; the one-day check-in warning reads a stale flag

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). Built, not run in game.

Switches (default on): `resortbankruptclose` + `resortbankruptclosehh`, `resortcheckinwarn` + `resortcheckinwarnhh` (EA bugs, so the owner's household too; a twin off
covers only a resort the active household does not own). Code: `mods/ts3fixes/src/ResortFix1215.cs`, rules in `ResortFix1215Core.cs`, self-check
`tools/selftest/rsrfix1215`, status op `ResortFix1215Check`. No counters, nothing saved. Checked against the mod first: only `DoorGen.cs` hooks `ResortManager`
(`set_Closed`, `DoUpdate`: door generation bump); nothing touches `UpdateCheckins`.

1. **resortbankruptclose** [verified]. `ResortManager.DoUpdate` (daily, private) closes a resort in two branches by writing the field: no tower (`mClosed = true; return;`)
   and bankruptcy (`mClosed = true;` + the `ResortBankruptError` notification). The `Closed` setter (used by the front desk toggle) also clears `mCheckedInSims`, evicts every VIP
   room, runs `RefreshVIPRooms`, sends non-workers home and fires `FirePropertyChangedVenueLevel`. After EA's own closing, guests stay checked in and keep VIP rooms of a closed resort.
   Hook: `DoUpdate`, chained after DoorGen's (the later hook's stub receives the earlier body). It reads `mClosed` before; if EA flipped it false -> true it calls the public setter
   `Closed = true` (EA's code: field again, then the cleanup, and DoorGen's own `set_Closed` bump). Nothing else in `DoUpdate` writes the setter.
2. **resortcheckinwarn** [verified]. `UpdateCheckins` (hourly, private) passes one `shouldDoOneDayWarning` to `CheckinInformation.HasCheckinExpired(ref ...)` for every entry. That call
   writes it only when the entry expired (false) or more than a day has elapsed; an entry checked in under a day ago leaves the previous entry's value. In the loop
   (`sim == null && shouldDoOneDayWarning`) a fresh entry's Sim can be chosen on another entry's flag (spurious warning, wrong group); after the loop the flag of the last entry decides, so
   a warning found earlier is lost when the last entry expired or is fresh. `SimDescription.Find(key)` is used unchecked in the warning scan and in the removal loop (null reference in the
   hourly alarm, which aborts the whole resort check).
   Hook: replacement of `UpdateCheckins` with EA's body, a flag per entry (a fresh `false` passed to EA's own `HasCheckinExpired` through reflection) and null checks: an entry whose
   SimDescription is gone is dropped like an expired one, minus the Sim part (the VIP room is still evicted). The warning is still `TryDoWarningTNS` for the first entry whose Sim is
   selectable, so a group that already got its warning still hides a second group's warning for that hour (EA's choice, kept). If the read phase throws, EA's body runs. Switch off: EA's body.

In-game result (2026-12-16, local build ball-1214l29, Isla Paradiso, Hobart's Hideaway): `resortcheckinwarn` PASS. Two seeded check-ins, one on its last day, one expired, then EA's `HourlyCheck`: switch off, the last-day entry is not warned (the expired entry, enumerated after it, reset the shared flag); switch on, it is warned; the expired entry is dropped in both. Note: TS3's Mono `Dictionary` enumerates by hash bucket, not insertion order, so which entry is "last" depends on the Sim ids; the first local run seeded them in the other order and could not show the bug. `resortbankruptclose`: not run in game (Isla's three resorts all have a tower, and a bankruptcy needs a loss-making day); covered by the selftest only.
