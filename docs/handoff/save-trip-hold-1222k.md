# Handoff 11: save-trip-hold-1222 (context cap, WIP)

## Answer to "is destroy-after-write enough?" No
`GameStates.SwitchWorlds` calls `SaveTravel()` for the home world (vacation world on the way home), then loads the other
world; the home world is read back from that file [verified, decompiled]. A destroy after the write changes only the world
about to be thrown away: the urn comes back on return (a revisit, for the vacation world).

## Done (this leg)
- Order now: trip hold passes -> native op 18 copies `Saves\<save>` -> destroy -> travel save writes the world.
  `BuDestroyDoomed` (CloudedBornUrn.cs), called from `ThHold`; `BuDeleteDoomed` removed. Copy not answered 1
  (no old save, disk full, old native) = nothing destroyed, trip goes, urn left broken.
- Native `SwKeepNow` + ClIcCarry op 18, ts3native 0.36.373-saveaudit1222b; native build + selftest exit 0.

## Left
- ts3fixes NOT compiled against game DLLs (`Inventory` using, `TryToRemove`, `KeepNotice` call). No build registered.
- `tools/selftest/saveaudit/run.ts` not updated for BuDestroyDoomed (expect red); selftest-all not run.
- Missing cases: fare refund, visa days, save copy read-back. Ledger and docs rows.
- Game queue (trip out/home with broken urn, reload, urn, family tree, playable ghost), dry-run only. It must confirm
  [inferred] the destroyed native object is absent from the travel save. `kCloudedUrnTestOps` needed.
- Lot-stuck refusals from other guards come before the destroy (hold must pass); a trip cancelled after a passed hold
  leaves the urn destroyed, with the copy.
- Where the caller cannot wait (`ThWait` single attempt) nothing is destroyed.
- Rodney's table: which keep cases are real for players (playable ghost, household member, record with household or
  live Sim, ghost out, claimed, no record, urn holds another record, urn not loaded).
- Repins and slots 6066-6073 wait for the second fold.
