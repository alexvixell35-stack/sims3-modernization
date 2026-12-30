# Handoff 7: save-trip-hold-1222 (review findings + urn delete holes; context cap)

Read with save-trip-hold-1222f.md. Offline only, no game run.

## Done (this commit)
- Urn delete only after copy (`res == 1`) and an accepted write (`w == 0`).
- HomeHook restores the previous `sThOut` (a second ask while a hold sleeps cleared it).
- pageincollections: the flush-copy anchor matched two loops; now a regex on the replay loop.
- Toward keeping: no record held (`p.Desc == null`), urn not paged in, urn in an inventory are never deleted.
- saveaudit, saveguard (stub added), travelhold, pageincollections run by hand.

## Left
1. Correctness queue, dry-run only: trip out and home with (a) household urn, (b) clouded Sim's urn, (c) ownerless urn
   (disposed record, urn paged in); urn ids before/after, save copy, visa days, fare; nothing staged = HOLLOW.
   The ts3agent op "urns" (mods/ts3agent PatchHandlers.cs) reads urns; nothing stages (c) yet.
2. The 13 household-scan lines gate-check left unchecked: not read.
3. householdexempt selftest FAILs "unlisted or changed scope site": CloudedBornUrn.cs BuOwnerless `IsPlayerDesc` line,
   CloudedTravelHold.cs `Household h = ...ActiveHousehold` and the `ThPay(household, ...)` line. Review, then sites.json.
4. Rebuild and register ts3fixes (builds.json entry for this lane is now stale), full incremental selftest-all, gate-check.
5. Open for Rodney, unchanged: CloudedBornUrn.cs urn that cannot be repaired. Note: "left broken" urns are not attached,
   so the travel save is written without them; only the full copy holds the earlier state.
