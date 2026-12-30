# EP census fix2g handoff (2026-12-09)

Branches: EA `bugfix/ea-ep-census3-1209` (off `bugfix/ea-ep-census2-1209` 1dadd842d), Steam `bugfix/clouded-ep-census3-1209` (off dev `bugfix/clouded-ep-census2-1209` 5c6d4eb43, 1208p merged). Docs: docs/370 §182-184, docs/51 §955 (reserved, `ledger-955`).

## Done
- Rules (census only, no switch, no Sim touched): `StationPieceOut` (SU station pieces made after a pending mark), `LooseSpiritOut` (Egypt + China save-basis roundtrip extra Spirit; the China barn +37 was this Spirit), `FootprintOut` (MF two hidden DynamicSlot Null footprints, creator inferred). Shell `CbLateObj` in `CloudedEpCensus.cs`, wired through `CbRandomObj`; `parts ... late=<n>` diag.
- Selftest `tools/selftest/epcensus/run.ts`: 88/88 branch outcomes, 47/47 core, 33/33 shape mutants (both branches). Steam conflicts resolved (Foreign field kept).
- ts3fixes package built on EA (tag clouded-1208l-ea169-sp-fix2g, 52 non-default tunings of fix2f) and copied to game-copy/ts3fixes.package.clouded-1208l-ea169-sp-fix2g; asi/ini/agent copied as fix2g from fix2f bytes. The comments were renumbered after that build: behaviour identical, but rebuild before registering so srcDigest matches.
- Queue `tools/harness/queues/world-ep-fix2g-rerun-1209-ea.json` (7 jobs: SU census/sweep/roundtrip, MF roundtrip, Egypt/China/France roundtrip). "clouded: cost fill" rule dropped from roundtrip jobs. Manifest rules: `born manifest-written/read` are emitted by native clouded.cpp into ts3native.log only when lots are still out at the save; kCloudedSaveComplete pages everything in first (`clouded-savecomplete: lots=6 ... left=0`), so 0 lines in all fix2f roundtrips [verified]. Replaced by `clouded-savecomplete: lots=[1-9]` in the roundtrip jobs.
- Reservation: ledger-955 (743/744 released, taken on Steam/master).

## Left
1. `node tools/setup/build-fixes.ts --tag clouded-1208l-ea169-sp-fix2g --on "<52 keys>"` with `TS3_REF_DIR=game-copy/assemblies-ea169` (keys = fix2f tuning entries that differ from the TUNING_XML defaults), copy `build/ts3fixes-on-52-*.package` to game-copy under the fix2g name, then register in docs/data/builds.json with `node tools/builds.ts add` for ts3fixes, asi, ini, agent (`--name ...sp-fix2g`, commit = the source commit).
2. `node tools/harness/preflight.ts` (0 FAIL) and `node tools/harness/queue.ts <queue> --dry-run`. Not run yet. Do NOT start the queue.
3. Steam: no game-copy junction in the worktree, so selftest-all skipped the ts3fixes compile gate; link game-copy (junction, never delete through it) and compile. Steam set is built by the Steam session.
4. selftest-all results: see commit message; rerun once if only a timing assert flakes.
5. Pre-mortem: a via=save lot with a late station piece may differ (late set is per mark); creator of the MF footprints not named; parts line `late=` shows what was excluded.
