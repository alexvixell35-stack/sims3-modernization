# Handoff: lever 1, cloud venues / community / rabbit-hole lots (2026-12-05)

Branch `gaps/lever1-venues-1205` (worktree `.claude/worktrees/lever1-venues-1205`, from `gaps/e-classifier-1205` fc55899ab;
gap D's scan already in it). Static table and offline numbers: docs/370 §43. Nothing armed, nothing built.

Done:
- Switch `kCloudedVenues` (default False): `Instantiator.cs` tunable + `tools/setup/build-fixes.ts` tuning XML. Not read by code yet.
- `tools/clouded-world-scan.ts`: per lot `would_born_venues` / `reason_venues` (appended columns; column 5 unchanged for the
  calibration), WORLD line `venues lever on: born yes N (+lots, +objects)`, `venueRuleLifted`, `VENUE_LIFT` (empty by §43),
  self-check asserts. Run needs `--decomp <main>/game-copy/decompiled --atlas <IdeaProjects>/boundless-atlas` from a worktree
  (no game-copy junction there; without `--atlas` every lot reads "occupancy unknown").

Left (in order):
1. `mods/ts3fixes/src/CloudedVenues.cs`, `VnOn() = ShortcutOn("cloudedborn") && Instantiator.kCloudedVenues`:
   - `CloudedCore.Decide(f, vacantLater, venuesLater)`: skip `kPurchasable` when `venuesLater` and the sub type is tagged and
     not a resort (`LotFacts` needs the sub-type fact, e.g. `VenueTagged`); unknown = refuse. Mark (`CbMark`) and live scan
     (`CbScan`) pass `VnOn()`; store a row flag (next free mark bit after 8) so the live scan knows the row was a venue.
   - Destination page-in (`CbFirst`): H1 `InteractionInstance.RunInteractionWithoutCleanup` (target is a born `Lot`, or its
     `LotCurrent` is born), H2 `InteractionQueue.Add`/`AddNext`x2/`PushAsContinuation` (early), H5 `Service.CreateSituation`,
     H6 `ServiceSituation.DoRouteToLot`, H7 `Situation.ForceSituationSpecificInteraction` x3, H9
     `RealEstateModel.GetPropertiesForSale` (page all born venues), H10 `Gig.PrepareVenueForShow`; H8
     `Sim.InternalOnSetLotCurrent` as a counted backstop (a hit = a missed path). Cost of H1/H2: one `CbIndex` lookup, early
     out when `CbCount() <= 0`.
   - Role Sims / visitors on or heading to a born venue: `ClearArea(lot, "venue", true, out refs)` from gaps/f (docs/370 §42,
     uncommitted in `.claude/worktrees/gaps-f-1205`, signature `static bool ClearArea(Lot, string, bool, out string)`). If gaps/f
     is still not merged: a stub with that signature that refuses (returns false) when any Sim is on the lot; delete on merge.
   - Household / selected / unknown never touched: page-in only, no Sim changes outside ClearArea's own exemption.
2. Self-tests in `tools/selftest/cloudedcensus` (Decide with venues on/off, resort and untagged refused, unknown sub type
   refused) + mutations; source-shape check that each H hook calls the page-in before the `Orig`.
3. Build `node tools/setup/build-fixes.ts --on kCloudedBorn,kCloudedVacant,kCloudedVenues`, read back True x3, register
   `ts3fixes.clouded-lever1-1205` with sha256; queue `clouded-lever1-1205.json` from `clouded-all-gape-1205.json` (SV/BP/IP,
   soft steps), plus a forced visit-to-born-venue step; dry-run; selftest-all.
4. Gaps docs/370 §43.3: G1 untagged venue type (also affects today's mark on record-v32 worlds: check SV's 3 marked `venue?`
   lots' sub type in a mark log), G2/G3 native per-object must-load stub (role giver, rabbit hole), G4 unchecked paths.
5. docs/51: two proposed rows (§43.3), ids at merge.

Decisions for Rodney: role-giver lots pinned in role hours vs a native per-object stub; rabbit-hole lots pinned (careers bind at
world start) unless the native skip gets per-object must-load.

## Update (2026-12-05, second agent)

Done: §43.4 untagged-venue pin (own commit 5f5b878bc, cherry-pick for `gaps/e-classifier-1205`), merge of `gaps/f-desim-stub-1205`,
`CloudedVenues.cs` + hooks + Decide venuesLater (api 12), harness ops `venuenpc` / `venuehh`, repros `clouded-venue-sv/bp/ip`,
queue `tools/harness/queues/clouded-lever1-1205.json` (NOT ARMED), swap-stack table rows, self-tests (cloudedcensus 8/8 mutants).
A game-copy junction was added to this worktree (remove the worktree only with the cleanup tools).

Left:
1. If not done in the commit after this one: `node tools/setup/build-fixes.ts --on kCloudedBorn,kCloudedVacant,kCloudedVenues,kCloudedDesimStub --tag clouded-lever1-1205`,
   read back True x4 in the tuning XML, copy `build/ts3fixes.package` to `game-copy/ts3fixes.package.clouded-lever1-1205`,
   `node tools/builds.ts add game-copy/ts3fixes.package.clouded-lever1-1205 --name ts3fixes.clouded-lever1-1205 --commit <code commit>`,
   `node tools/harness/queue.ts tools/harness/queues/clouded-lever1-1205.json --dry-run`.
2. Gaps G5-G8 (docs/370 §43.5): replay `Lot.PostWorldLoad` caches and the daily cleanup on page-in, bar open state, horse jumps.
3. docs/51 rows (ids at merge): untagged venue type from object count (§43.4, verified cause); careers bind rabbit holes at world start.
