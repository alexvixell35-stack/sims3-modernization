# Handoff 10: save-trip-hold-1222 (context cap, WIP)

## Decision (Rodney 2026-12-23)
A trip goes with an urn that cannot be repaired: repair, else destroy the urn object after the full copy.

## Done
- `CloudedBornUrn.cs`: `BuMayDestroy` replaces `BuOwnerless`/`BuInUse`; outbound and the trip home's last round repair,
  then mark; `BuDeleteDoomed` destroys after the travel save only with copy made and write taken. Record not disposed.
- Kept (old rule: out blocked, home left broken): playable ghost, household member id, record with a household or live
  Sim, ghost out, claimed, no record, urn holds another record, urn not loaded.
- Test ops urnbreak/urnmend/hhurn* need `kCloudedUrnTestOps` (default off).
- saveaudit run.ts: 123 PASS lines; `bu-lasttry` exe exit 0.

## Left
- NOT compiled against the game assemblies (check `Inventory` using and `ItemComp.InventoryParent.TryToRemove`), NOT
  built or registered, selftest-all not run.
- Queue: any step using hhurn*/urnbreak needs `kCloudedUrnTestOps`; repin and slots 6066-6073 renumber wait for the
  second fold. Fare refund, visa days, save copy read-back cases not staged. Docs/ledger text for the new rule.
- Open: the urn is destroyed AFTER the travel save is written (the copy is made inside that write). Whether the urn's
  native object stays in that written file is unverified.
- Copy failed: nothing destroyed, travel save written with a warning, urn left broken. Suggest: check the copy can be
  made (free space) in the outbound hold and block the trip if not.
