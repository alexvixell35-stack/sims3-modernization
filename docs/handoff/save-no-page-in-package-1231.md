# Handoff: whole merged save package and independent check (2026-12-31)

Branch `feature/save-no-page-in-1226`, not pushed. Follows save-no-page-in-merge-1231.md; docs/1060 §12 step 1.

## Done
- `tools/save-page-merge.ts ... --out <dir> --package <new.nhd>` writes a whole save: script stream and lot record RefPacked (`refpackPack`,
  `tools/dbpf.ts`), the page's lot key table (`05ED1226`, group `f0b54d`) as the page stores it, every other resource byte-identical, same header,
  index order, file layout and flags. It never writes over a file.
- `tools/save-merge-reader.ts` (taken from `feature/save-reader-1226` 0021303e9; own unpacker and parsers, no import from the merge tool) now also takes
  the package as its third argument. Its self-check passes, with 3 package cases.
- Real sample: **GO** [measured]. 6334 resources byte-identical, 3 replaced; 82 lot objects, no object id twice; 228600 save records unchanged except 7
  `InventoryParent` moves to a page inventory and the task list; 977 appended records equal their page records; 1974 references follow the page;
  7 object tokens confirmed by object id; no class added that the page does not bring.
- Input save already has 13 uses of `Ts3Fixes.*` classes (mod data in a player-style save, not added by the merge).

## Not shown
- The reader does not check that a static points at the right record: of 15 referenced tokens it confirms 7 by object id. It only requires equal
  tokens to give equal targets.
- The game has not loaded the file. NOBJ, the save groups' own lists and other `05ED1226` resources are not relocated.
- selftest-all, gate-check, docs/1060, docs/index.md and PLAN.md not updated or run.

## Left (in order)
1. Statics (inferred: "the one found is the correct one"). Compare each of the 7 targets with the record the same field path reaches in `full.nhd`
   (all lots in): same class and same value bytes after mapping references. Confirm `staticResolver` refuses 0 and 2+ candidates.
2. Negative tests in the merge tool's self-check, each with its reason: damaged page, duplicate id, missing static, two static candidates.
3. §12 step 2, text only: a `Repro-` copy of `merged.nhd`'s save folder; PASS = loads, the lot has 82 objects by type count, second save and reload clean.

## Scratch (never commit)
`C:\ts3wt\save-no-page-in-1226-scratch`: `nopagein.nhd`, `full.nhd`, `page.pkg`, `p2/page.6c11001cbf267060.s.pkg`, `merged.nhd`, `out2/`, `ix.ts` (index dump).
Run: `node tools/save-merge-reader.ts <scratch>/nopagein.nhd <scratch>/p2 <scratch>/merged.nhd`
