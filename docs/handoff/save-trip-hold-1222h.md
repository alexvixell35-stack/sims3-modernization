# Handoff 8: save-trip-hold-1222 (context cap; queue not written)

Read with 1222g. Offline only.

## Done
- householdexempt: 3 sites reviewed (all only keep data), listed in sites.json; `run.ts` ok, mutations 139/139.
- Household lint teleport lines seen: protective, harness, constants or native byte tables; no missing exemption found
  (bodies of several not read). FarObjChecks zombie pick (harness, not this lane) lets an NPC pass with no active household.
- ts3fixes rebuilt at 3654225ce8, registered `ts3fixes.package.save-trip-hold-1222b`
  (0811bd3473351a0d9e4a614589db19aab31af4ea2d079c5984d6590b17cf90fb), lineage save-audit-1222, --no-repin.
  ASI unchanged: `ts3native.asi.save-trip-hold-1222` (6aed32c3ff9a2732b387b75bb3f7ec962d947189eb89d7fb1f501bdd23a8efed).

## Finding for Rodney (verified in decompile, not changed)
The ownerless-urn delete looks unreachable. `SimDescription.Dispose` sets `mHousehold = null`, and
`PlayerScopeCore.PlayerDesc` answers true for a null household, so `BuOwnerless` returns 0 for a disposed record.
The saveaudit behaviour test stubs `IsPlayerDesc` with its own flag and misses this. Changing it changes the
deletion default (and unknown scope counts as household).

## Left: queue (dry-run only)
- Base: repro `clouded-travelhome-sv` (travel_vacation / travel_home, CloudedBornCheck markworld, markforce, status)
  and `clouded-bornurn-sv`; urn ids: reflect_call `CloudedBornCheck("urns")` before and after.
- Other steps that exist: household_funds, keep_save, save_check.
- Missing steps to name: stage an ownerless urn (disposed record, urn paged in); stage a household member's urn
  (not checked whether kill_sim refuses household); read visa days (not looked for). Unstaged case = HOLLOW.
