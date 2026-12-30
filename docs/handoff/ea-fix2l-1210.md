# EA fix2l port handoff (2026-12-10)

Branch `bugfix/ea-fix2l-1210` (worktree `../s3m-ea-fix2l`, game-copy junction to the main checkout, unlink before removing), cut from `bugfix/ea-station-late-1210` @147b14b66 (fix2k-on). WIP commit on top. No chain was running; no game run. Steam source: dev `bugfix/clouded-meteor-tag-1210` @2ea8e9537.

## Port state
A full merge of 2ea8e9537 gives 55 conflicts (EA and Steam diverged, 1208r mirrors EA fixes in other shapes), so the commits were cherry-picked (no-commit) one by one: 06c7d003d (sec 192), 0d6af1eb1 (193), c6e8c3589 (194), 4a599cc1d (195), dd6252c78 (196), 2ea8e9537 (repin). 03d199624 / 9849c4679 (WIP, handoff, build, queue) not taken. Result is one squashed commit.

Conflict resolution (EA-only code kept: Late, sec 183 hidden carry in CbState(..., carriedHidden), sec 184 station late, staleref):
- docs/370, docs/51: both sides kept (EA sec 184 + Steam 192-196; ledger: only the new Steam sections, not Steam-only context bullets). 370 numbers 185-191 are absent (Steam-only), no clash.
- CloudedBorn.cs: EA lines + only `sCbReplayKept` (decl + Clear). Dropped Steam-only `sCbHiddenIds`, `CiEpReset`.
- CloudedWorldTypes.cs: took Steam `CbStateMk(..., carriedHidden)` overload (EA CbState already has the 4-arg form); sCbSaveHidden/CarriedHidden come in via CloudedBorn/CloudedCore (sec 193). cloudedmasterpush selftest deleted (EA has none).
- CloudedRecloud.cs: EA world-reset line + `sWsTags.Clear(); sWsScope = 0; sMtTags.Clear(); sMtScope = 0;` (no FpoReset, MrpWorldReset, FlWorldReset, sCiScan: Steam-only).
- CloudedSpecial.cs: EA line + the `CbPairRemade` call (sec 195). EpCensusTest.cs: sec 195 checks added.
- selftests run.ts (cloudedcensus, recloud): EA mutant list + only the sec 192/193/194 mutants (Steam pre-start-hold and sec 188 mutants dropped, anchors absent on EA).
- PLAN.md: only the meteor sec 196 bullet. builds.json: EA side only (Steam build rows dropped). swap-stack-audit.csv: EA table + the CbMeteorHook.CollisionHook row appended (CRLF); `--recompute` was NOT used (it rewrites 214 unrelated rows with this game-copy); `node tools/swap-stack-audit.ts` says ok.

## Switch defaults (done in source)
Instantiator.cs and tools/setup/build-fixes.ts TUNING_XML: 60 kCloud* / kUnloadDesimFar defaults flipped to 1208r values (ON). native/ts3native/ts3native.ini [Clouded]: Born, KeepScriptState, SaveLoad, SlicedPageIn, ImposterVeto, DestroyRecord, LotJournal = 1.
ON: all release-candidate clouding switches incl. KeepObjects, ImposterVeto, PageInEta, SlicedPageIn, Preload, SaveLoad, Houseboats, Census, SpawnGate, Recloud*, MapTags, Tombs, Festivals ...
OFF (debug, already false in source): kCloudedPinUnderRe, kCloudedRecordSkip, ini RecordSkip, PageInCost, TreeDropDiag, SlicedGcStress, Verbose. HouseholdToo stays OFF.
Steam-only switches EA lacks (not ported): AlarmCarryAll, MasterPush, SeasonReplay, FestivalLots, SecondMark, FrozenPageOut, SpeakerReloadFix.
Note: the fix2k-on package tuning had PinUnderRe=true and RecordSkip=true (and ini RecordSkip=1): fix2l must have both off.

## Selftests
Run on the merged tree (before the pin fixes below): cloudedcensus ok, epcensus ok (59/59 core, 48/48 shape, 94/94 cov), recloud ok (111/111 mutants, 31 wiring), cloudedspawngate FAILED on default-off pins, then fixed (pins now `= true` / `True`) and ok.
selftest-all (run while the pins were still old, may still have been running at commit): FAIL = default-off pins that must now pin ON (copy Steam's updated versions, `git show 2ea8e9537:tools/selftest/<x>/run.ts`, by hand: only the pin lines): cloudedalarmcarry, cloudedhousehold, cloudedidentity, cloudedmodplaced, cloudedpreload, cloudedsliced, cloudedtimestatue, cloudedworldtypes, cloudedlotjournal (native ini default read), maptag, rhlive, savecomplete, rhhousehold (see log), and harness/proven-fixes.ts --self-check (repo set: "not a default-off ts3fixes switch"; needs the switch list/exemptions Steam 8c5624491 made). Known unrelated FAIL: reap-watchers --self-check (process-list JSON parse), not touched. Re-run selftest-all after the pin fixes; also rerun cloudedcensus, epcensus, recloud, cloudedspawngate.

## Left to do
1. Fix the pins above (EA-only; Steam 8c5624491 "Selftests pin the all-clouding-ON defaults" is the model), rerun selftest-all in the background (no sleep loops).
2. Build set `clouded-1208l-ea169-sp-fix2l-on`: `TS3_REF_DIR=game-copy/assemblies-ea169 node tools/setup/build-fixes.ts --tag clouded-1208l-ea169-sp-fix2l-on` (defaults are now the on-set; no `--on` list), copy `build/ts3fixes.package` to `game-copy/ts3fixes.package.clouded-1208l-ea169-sp-fix2l-on`. Compare its tuning with fix2k-on (diff should be PinUnderRe, RecordSkip off + the defaults flipped). asi and agent: same bytes as fix2k-on (native source untouched; ts3native 0.36.322-cc1208k). ini: fix2k-on ini with `[Clouded] RecordSkip=0`. Register all four in docs/data/builds.json (sha256, tuningDigest, srcDigest, commit).
3. Queue `tools/harness/queues/world-ep-fix2l-1210-ea.json` is written (egypt sweep+roundtrip, china, france, st-clouded-recloudpend-1209-ea, all pinned fix2l-on; Houseboats forbid removed, RecordSkip forbid kept, no other settings forbids). Check: the `st` job pinReason text (rewrite or drop), note text still mentions fix2j once, `[Clouded] RecordSkip` not 1 in any job ini. Run `node tools/harness/preflight.ts <queue>` (0 FAIL) and `--dry-run`. Do not arm a chain.
4. selftest-all + native selftest as far as native is touched (it is not), commit (user@example.com, gitmoji, last line `Assisted with AI`), push: `git -c credential.helper= -c credential.helper='!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev bugfix/ea-fix2l-1210`.
