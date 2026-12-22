# Handoff: born lots, stranded script state of every object (2026-12-05)

Branch `gaps/born-script-1205` (worktree `.claude/worktrees/born-script-1205`, base `gaps/born-urn-1205` e034317aa, so the urn
work is already in). Read docs/370 §64 and §64.5 first.

## Done
- Static (§64.1-64.3) and the native read (§64.5, V-660-71/72, I-660-83..85): EA queues (id, stream index) per lot object and
  binds them in one drain before `EndLoadObjects`; a page-in never drains, so a born record with saved state comes back with no logic.
- Option (b) built, NOT RUN (Rodney ruled out (a)):
  - native `[Clouded] KeepScriptState` (default 0): queue call `0x9503F3` -> `ClBsQueue` records (id, index) of a plain born row's
    page-in; icalls `CloudedNative.ScriptPairs` / `ScriptPair`.
  - managed `kCloudedBornScriptState` (default off), `CloudedBornScript.cs`: reader sentinel capture, alarm park, bind at page-in
    (`BsBind` in `CbPageIn`), save page-in (`BsSavePageIn` in `DisposeSaveHook`), urns ride it (`BuWorldLoaded` stands down).
  - census ops `scriptref` / `script` (`CloudedBornScriptCensus.cs`) via `CloudedBornCheck`.
  - selftest `cloudedidentity`: new rules + 10 mutations (35/35).
- ts3fixes builds with `--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub,kCloudedStableIds,kCloudedBornUrns,kCloudedBornScriptState`
  (`TS3_REF_DIR=<main>\game-copy\assemblies`: the worktree has no game-copy). The asi compiles (scratch build, selftest NOT run).

## Next (in order)
1. In a gap between game jobs (`track.ts status` shows no job): `native\ts3native\build.cmd out-bornscript` (runs the selftest),
   register `native.clouded-bornscript-1205` and `ts3fixes.clouded-bornscript-1205` (sha256) in docs/data/builds.json; ini with
   `[Clouded] Born=1 KeepScriptState=1` + the integ base switches.
2. Queue `tools/harness/queues/clouded-bornscript-1205.json`, from `clouded-bornurn-1205.json`: Starlight Shores + Moonlight Falls + SV.
   Game 1 (mark game): `CloudedBornCheck scriptref` + `urnsref` after the mark. Game 2 (born): world-load line
   `bornscript: world load held N alarms parked M` (MF: >= 5 alarms), page all in, `script` -> `script ref equal`, `urns` -> `equal`,
   save + reload (`bornscript: save page-in held N -> 0`), `script` again. logRequire / logForbid (`bind threw`, `add returned`,
   `already has a logic`, `capture threw`), regex cases, `scriptErrorsMax: 0`, read-back of both switches. Dry-run.
3. Risks to watch: I-660-85 (post-load add links to the native object); the save page-in pages every born lot left while anything is
   held (shortcut in §64.5 step 4); held logics not on born lots (none expected) keep their alarms parked until world quit.

## Rules kept
No game runs, no counters reserved, no pushes. Native selftest not run (game jobs all session).
