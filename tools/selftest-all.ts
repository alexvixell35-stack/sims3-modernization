// Compile check + self-check of every tool script, so scripts do not regress (CONTRIBUTING.md "Tool scripts").
//   node tools/selftest-all.ts                 DEFAULT = incremental (2026-12-18): same as `--changed --base <base>`; base = --base, else env TS3_SELFTEST_BASE, else the nearest of master / main / fold/* (pickBase: fewest commits from the merge base to HEAD, ties go to master). The check
//                                              list comes only from `git diff <merge-base(base, HEAD)> <tree>` (tracked + staged content), so one tree + one base = one list. It is
//                                              printed with the reason; the stamp <tree>.incremental.json records scope + baseSha. gate-check accepts it on lane gates only.
//   node tools/selftest-all.ts --full          everything (local-only checks run when their data is there). REFUSED unless TS3_SELFTEST_FULL=1 is in the command's environment or CI is set
//                                              (GitHub Actions, the CI sandbox). The env is only a signal: the hook .claude/hooks/selftest-scope-guard.ts lets just the ts3-merger agent on fold/*, merge/*, master or release/* send it.
//   node tools/selftest-all.ts --ci            skip LOCAL_ONLY self-checks (printed as local-only), as CI does
//   node tools/selftest-all.ts --only '<glob>'  only matching paths (repo-relative, e.g. 'tools/harness/*.ts'); repeatable
//   node tools/selftest-all.ts --no-compile   skip the compile gate (default on: ts3fixes via build-fixes.ts and ts3native.cpp are compiled into a temp dir first;
//                                              a compiler error fails the run before any self-check; never registers a build; skipped with --ci)
//   node tools/selftest-all.ts --list          print each script's self-check (args, local-only, none) and exit
//   node tools/selftest-all.ts --self-check    check this runner's own helpers and lists
//   node tools/selftest-all.ts --changed --base <ref>  only the core set + self-checks whose script or sources/targets changed vs <ref> (default master); the explicit form of the default
//   node tools/selftest-all.ts --failed       rerun only what failed in this worktree's last stamp, plus --changed; a partial stamp (the one full run before handoff stays)
//   node tools/selftest-all.ts --carry        docs/1015 F1: start from the nearest ancestor commit whose tree has a full green stamp (TIMING run when this
//                                              run runs TIMING), rerun only what the diff since then reaches (--changed selection + import graph,
//                                              selftest-lock.ts carrySelect) and write a full stamp with carriedFrom. Refused when the diff touches the
//                                              selftest machinery (CARRY_MACHINERY) or no ancestor has a stamp. gate-check refuses a carried stamp
//                                              for a merge to master / a release (fresh --timing run there).
// Every stamp: the stamp tree is hashed at the start and at the end; a different tree = no tree stamp ("tree changed mid-run", docs/1015 N0).
//   --max-hours <h>                             wall-clock limit (default 3, 0 = off): TIMEOUT line, exit 3, process tree killed
//   --timing / --defer-timing                  run / skip the TIMING checks; default: skipped on a lane branch (stamp timing: 'deferred' + list), run on
//                                              master/main/release/*/fold*/merge* (selftest-lock.ts needsFullTiming); folds, releases and timing queues need a full stamp
//   --full-timing                               run every TIMING check; default on a TIMING run: only the ones the diff since the nearest stamp
//                                              with TIMING run reaches, the rest carry (stamp timingCarriedFrom, docs/1015 §11; no such stamp or a
//                                              selftest-machinery diff = every TIMING check)
//   --no-lock                                   do not take the machine-wide lock (CI); --lock-timeout <min>  wait for it at most N min (default 60)
// Classes in tools/selftest-pure.txt (tools/selftest-lock.ts): PURE (no clock; verified by a static clock-API scan + runtime trap
// tools/selftest-clock-trap.mjs, a violation is RED) run first, no lock, cores/2 in parallel at BelowNormal priority. SLOW (the clock only
// feeds timeouts, or just slow; static scan verifies, a violation runs as TIMING) run without the lock, cores/4 per machine via a slot
// semaphore. TIMING (PASS depends on measured time) take the machine-wide exclusive lock for ONE check at a time (FIFO tickets), so
// parallel runs interleave instead of one holding it for an hour. A self-check in NO class FAILs the run at once. Each run
// writes a result stamp <main checkout>/probe-out/selftest/<sha>.json.
// Compile check, no script code runs: .js/.mjs/.cjs = `node --check <file>`. .ts/.mts/.cts = node:module
// stripTypeScriptTypes (full TS parse; rejects syntax Node cannot strip, such as enum) then `node --check` on the stripped
// text in a temp .mjs (.cjs for .cts, or when the module parse fails). Plain `node --check x.ts` is not used: on Node 24 it
// passes ESM-looking .ts files without parsing them (a broken file exits 0) and rejects CJS-looking ones on any type.
// Self-checks: ARGS below, else tools/selftest/*/run.ts with no args, else the script's own `--self-check` / `--self-test`
// (found by its parseArgs or argv literal); 4 in parallel (the TIMEOUT_S ones in a lane of their own), 120 s each unless TIMEOUT_S says more. A check FAILs on a non-zero
// exit or a console.assert failure. Exit 1 on a compile error, FAIL, TIMEOUT, or a script with neither a self-check nor a
// NO_SELF_CHECK entry.
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { availableParallelism, constants as osc, setPriority, tmpdir } from 'node:os';
import { pathToFileURL } from 'node:url';
import { dirname, join, matchesGlob, relative, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { guardExit, killTree, track } from './proctree.ts';
import { armMaxHours, deferTiming, isPartial, loadTrapOnly, scanGlobs, CORE, trapOnlyViolations, parseMaxHours, changedFiles, classOf, TIMING_CMD, workTree, loadClasses, loadPure, pool, pureViolations, releaseAll, runPhases, selectChanged, sharedDir, slowViolations, writeStamp, markRunning, findCarryBase, carryRefusal, carrySelect, timingCarry, treeMoved, foreignCheckout, unclassified, suggestClass, lastFailed } from './selftest-lock.ts';
import { planInputs, treeIndex } from './selftest-cache.ts';

process.removeAllListeners('warning'); // stripTypeScriptTypes is experimental: its warning is noise here
const ROOT = resolve(import.meta.dirname, '..');
const SCAN = ['tools', 'mods', '.claude/hooks'];
const EXT = /\.(ts|mts|cts|js|mjs|cjs)$/;
const SKIP_DIRS = new Set(['node_modules', 'bin', 'obj', 'build', 'out']);

// Self-checks not started with --self-check / --self-test: the args that run them.
const ARGS: Record<string, string[]> = {
  'tools/ghidra/fndump.ts': ['--selftest'], 'tools/ghidra/names-to-csv.ts': ['--selftest'],
  'tools/ghidra/names/coverage.ts': ['--selftest'], 'tools/ghidra/names/harvest.ts': ['--check'],
  '.claude/hooks/orchestrator-guard.ts': ['--self-check'],
  '.claude/hooks/night-ask-guard.ts': ['--self-check'],
  '.claude/hooks/night-window.ts': ['--self-check'],
  '.claude/hooks/memory-guard.ts': ['--self-check'],
  '.claude/hooks/rule-review-stamp.ts': ['--self-check'],
  'tools/hh-lint.ts': ['--self-test'],
  '.claude/hooks/handoff-size-guard.ts': ['--self-check'],
  '.claude/hooks/selftest-scope-guard.ts': ['--self-check'],
  '.claude/hooks/log-read-guard.ts': ['--self-check'],
  '.claude/hooks/auto-handoff.ts': ['--self-check'],
  '.claude/hooks/ledger-row-stop.ts': ['--self-check'],
  '.claude/hooks/chain-attention.ts': ['--self-check'],
  '.claude/hooks/questions.ts': ['--self-check'],
  'tools/harness/log-request.ts': ['--self-check'],
  'tools/harness/log-lines.ts': ['--self-check'],
  'tools/harness/send-to-lenovo.ts': ['--self-check'],
  'tools/usage-latest.ts': ['--self-check'],
  'tools/local-re/run.ts': ['--selftest'],
  'tools/local-re/coverage.ts': ['--selftest'],
  'tools/local-re/score.ts': ['--selftest'],
  'tools/check-docs-code.ts': [],              // own self-check first, then scans docs/
  'tools/check-log-paths.ts': [],              // own self-check first, then scans native/ts3native Log() lines for raw paths
  'tools/dbpf.ts': [],
  'tools/github/create-issues.ts': ['--dry-run'], // validates labels/milestones/issues.json, no gh call
  'tools/harness/fixes-require.ts': [],
  'tools/harness/fire-round-report.ts': [],    // no args = offline self-check of the result rule
  'tools/harness/fire-watch.ts': [],           // no args = offline self-check
  'tools/harness/hitch-tasks.ts': [],
  'tools/imposter-count.ts': ['--self-check'],
  'tools/harness/machine-load.ts': [],         // samples the machine for 15 s (5 s gives no sample)
  'tools/harness/setup-retry.ts': [],          // repro.ts: forced steps made ready and asked again, clock in one-hour steps
  'tools/harness/repro-loop.ts': [],           // also validates every loop in repros.json
  'tools/harness/tiers.ts': ['--self-check'],   // repro step key tiers: run-time pick, hard-coded fallback, else HOLLOW
  'tools/harness/repro-order-check.ts': ['--self-check'], // scratch names and ledger order of every repro in repros.json
  'tools/harness/alarmcarry-check.ts': ['--self-check'],
  'tools/harness/session-reuse.ts': [],
  'tools/spawnclear-order-selftest.ts': [],    // no args = offline source-order check
  'tools/harness/story-census.ts': [],
  'tools/harness/story-day.ts': [],
  'tools/harness/story-fuzzer.ts': [],
  'tools/harness/stuck-rule.ts': [],
  'tools/harness/gen-fire-rounds.ts': ['--check'], // generator selftest, no writes
  'tools/hook-sites.ts': ['--check'],          // own self-check, then every native address must be in docs/68
  'tools/probe/g11-check.mjs': [],
  'tools/probe/vcache-check.mjs': [],
};

// Self-check needs a dev machine (Windows tools, game copy): skipped with --ci, and locally when `needs` is missing.
const CSC = { why: 'Windows .NET Framework csc' };
const LOCAL_ONLY: Record<string, { why: string; needs?: string }> = {
  'tools/harness/machine-load.ts': { why: 'Windows PowerShell counters' },
  'tools/harness/night-run.ts': { why: 'Windows session lock query' },
  'tools/harness/rewind-census.ts': { why: 'Windows: censuses a 32-bit SysWOW64 ping toy process' },
  'tools/harness/rewind-smoke.ts': { why: 'Windows + MSVC: builds tools/harness/rewind and runs its toy selftest (skips itself without MSVC)' },
  'tools/harness/layout-map.ts': CSC,
  'tools/harness/stove-repeat-core.ts': CSC,
  'tools/harness/clock-hour-core.ts': CSC,
  'tools/harness/meteor-target-core.ts': CSC,
  'tools/binder-bodies.ts': { why: 'game script assemblies', needs: 'game-copy/assemblies/mscorlib.dll' },
  'tools/offload-override-scan.ts': { why: 'game script assemblies and the managed call graph index (its self-check reads both; the index is the one a machine can lack)', needs: 'game-copy/analysis/callgraph/index.json' },
  'tools/mod-method-diff.ts': { why: 'game script assemblies', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/selftest/eabugs500/run.ts': CSC,
  'tools/selftest/bornreview/run.ts': CSC,
  'tools/selftest/discskillthrow/run.ts': CSC,
  'tools/selftest/firewalkskill/run.ts': CSC,
  'tools/selftest/panicdrowntimer/run.ts': CSC,
  'tools/selftest/waitinglocals/run.ts': { why: 'Windows csc + game script assemblies', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/selftest/oldframes/run.ts': { why: 'Windows csc + game script assemblies (no released frame is compared without them)', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/selftest/spellchance/run.ts': CSC,
  'tools/selftest/traitweights/run.ts': CSC,
  'tools/selftest/bartendercount/run.ts': CSC,
  'tools/selftest/resortworkermotive/run.ts': CSC,
  'tools/offload3-closure.ts': { why: 'managed call graph index', needs: 'game-copy/analysis/callgraph/index.json' },
  'tools/uselist-writers.ts': { why: 'managed call graph index', needs: 'game-copy/analysis/callgraph/index.json' },
  'tools/selftest/autlive/run.ts': CSC,
  'tools/selftest/costlines/run.ts': CSC,
  'tools/selftest/career2/run.ts': CSC,
  'tools/selftest/ghostreturn/run.ts': CSC,
  'tools/selftest/itemid/run.ts': CSC,
  'tools/selftest/gotoworkstale/run.ts': CSC,
  'tools/selftest/cevent/run.ts': CSC,
  'tools/selftest/ghostlife/run.ts': CSC,
  'tools/selftest/kitbench/run.ts': { why: 'Windows .NET Framework csc + Windows PowerShell (kit benchmark runner)' },
  'tools/selftest/boatroamcap/run.ts': CSC,
  'tools/selftest/doorshare/run.ts': CSC,
  'tools/selftest/houseboatgangwayrescue/run.ts': CSC,
  'tools/selftest/houseboatlegmemo/run.ts': CSC,
  'tools/selftest/houseboathelmend/run.ts': CSC,
  'tools/selftest/householdtoo/run.ts': CSC,
  'tools/selftest/hhaudit/run.ts': CSC,
  'tools/selftest/ssremap/run.ts': CSC,
  'tools/selftest/instprobe/run.ts': CSC,
  'tools/selftest/farsim/run.ts': CSC,
  'tools/selftest/farsimsearch/run.ts': CSC,
  'tools/selftest/farsimbuffs/run.ts': CSC,
  'tools/selftest/farsurface/run.ts': CSC,
  'tools/selftest/farreplay/run.ts': CSC,
  'tools/selftest/autoffload/run.ts': CSC,
  'tools/selftest/costlines/run.ts': CSC,
'tools/selftest/autshadow/run.ts': CSC,
'tools/selftest/clearnpc/run.ts': CSC,
'tools/selftest/tokenprune/run.ts': CSC,
  'tools/selftest/doormirror/run.ts': CSC,
  'tools/selftest/fireleftover/run.ts': CSC,
  'tools/selftest/aptjobtargets/run.ts': CSC,
  'tools/selftest/firedoorkeep/run.ts': CSC,
  'tools/selftest/savestackb/run.ts': CSC,
  'tools/selftest/horseshoesolo/run.ts': CSC,
  'tools/selftest/dishpilecap/run.ts': CSC,
  'tools/selftest/npcstallend/run.ts': CSC,
  'tools/selftest/reachmemo/run.ts': CSC,
  'tools/selftest/npcloopexit/run.ts': CSC,
  'tools/selftest/eacaches/run.ts': CSC,
  'tools/selftest/objfailmemo/run.ts': CSC,
  'tools/selftest/tendskip/run.ts': CSC,
  'tools/selftest/buffstate/run.ts': CSC,
  'tools/selftest/kids/run.ts': CSC,
  'tools/selftest/invbuffsweep/run.ts': CSC,
  'tools/selftest/owelevidle/run.ts': CSC,
  'tools/selftest/owidlehome/run.ts': CSC,
  'tools/selftest/situwatch/run.ts': CSC,
  'tools/selftest/contribfix1210/run.ts': CSC,
  'tools/selftest/ownbugs/run.ts': CSC,
  'tools/selftest/occultfix/run.ts': CSC,
  'tools/selftest/perfjobmissedlistener/run.ts': CSC,
  'tools/selftest/paparazzicooldown/run.ts': CSC,
  'tools/selftest/familyfix/run.ts': CSC,
  'tools/selftest/movefix/run.ts': CSC,
  'tools/selftest/movehang/run.ts': CSC,
  'tools/selftest/houseboatnodest/run.ts': CSC,
  'tools/selftest/identityserial/run.ts': CSC,
  'tools/selftest/celebrityfans/run.ts': CSC,
  'tools/selftest/picnicexit/run.ts': CSC,
  'tools/selftest/poolfailmemo/run.ts': CSC,
  'tools/selftest/reactions/run.ts': CSC,
  'tools/selftest/shuffleboardnpccap/run.ts': CSC,
  'tools/selftest/bufffix/run.ts': CSC,
  'tools/selftest/socialrel/run.ts': CSC,
  'tools/selftest/ltwfix/run.ts': CSC,
  'tools/selftest/leftovers/run.ts': CSC,
  'tools/selftest/lifestagefix/run.ts': CSC,
  'tools/selftest/careerfix/run.ts': CSC,
  'tools/selftest/petfix/run.ts': CSC,
  'tools/selftest/seasonfix1214/run.ts': CSC,
  'tools/selftest/travelfix1214/run.ts': CSC,
  'tools/selftest/buffgridtick/run.ts': CSC,
  'tools/selftest/traitscan/run.ts': CSC,
  'tools/selftest/foodfix/run.ts': CSC,
  'tools/selftest/fooddata/run.ts': CSC,
  'tools/selftest/sibhits/run.ts': CSC,
  'tools/selftest/socialavail/run.ts': CSC,
  'tools/selftest/socialunlinkend/run.ts': CSC,
  'tools/selftest/socialrules/run.ts': CSC,
  'tools/selftest/spawnpop/run.ts': CSC,
  'tools/selftest/straycap/run.ts': CSC,
  'tools/selftest/trashoutsidefallback/run.ts': CSC,
  'tools/selftest/autonomyfix/run.ts': CSC,
  'tools/selftest/burglarapt/run.ts': CSC,
  'tools/selftest/firenre/run.ts': CSC,
  'tools/selftest/servicefix/run.ts': CSC,
  'tools/selftest/firecount/run.ts': CSC,
  'tools/selftest/fireclip/run.ts': CSC,
  'tools/selftest/livecensus/run.ts': CSC,
  'tools/selftest/liveness/run.ts': CSC,
  'tools/selftest/eventcrowd/run.ts': CSC,
  'tools/selftest/blanktns/run.ts': CSC,
  'tools/selftest/playwait/run.ts': CSC,
  'tools/selftest/easpread/run.ts': CSC,
  'tools/selftest/errortrapspread/run.ts': CSC,
  'tools/selftest/switchcache/run.ts': CSC,
  'tools/selftest/eventcost/run.ts': CSC,
  'tools/selftest/routerelax/run.ts': CSC,
  'tools/selftest/fglfamily/run.ts': CSC,
  'tools/selftest/casdefaultskin/run.ts': CSC,
  'tools/selftest/casoccultlog/run.ts': CSC,
  'tools/selftest/stalelevel/run.ts': CSC,
  'tools/selftest/outfitidxsync/run.ts': CSC,
  'tools/selftest/caspropagateextra/run.ts': CSC,
  'tools/selftest/caspropagateoutfits/run.ts': CSC,
  'tools/selftest/castintreset/run.ts': CSC,
  'tools/selftest/elevatorlightrig/run.ts': CSC,
  'tools/selftest/elevhold/run.ts': CSC,
  'tools/selftest/lotgameplay/run.ts': CSC,
  'tools/selftest/frontdoornull/run.ts': CSC,
  'tools/selftest/optionsnoopapply/run.ts': CSC,
  'tools/selftest/algosweep/run.ts': CSC,
  'tools/selftest/nearestlot/run.ts': CSC,
  'tools/selftest/stuttersweep/run.ts': CSC,
  'tools/selftest/farthestpick/run.ts': CSC,
  'tools/selftest/focusrules/run.ts': CSC,
  'tools/selftest/petbreak/run.ts': CSC,
  'tools/selftest/simbotworld/run.ts': CSC,
  'tools/selftest/hotspots/run.ts': CSC,
  'tools/selftest/nostart/run.ts': CSC,
  'tools/selftest/replanlog/run.ts': CSC,
  'tools/selftest/h4core/run.ts': CSC,
  'tools/selftest/overwatchnotice/run.ts': CSC,
  'tools/selftest/owprobe/run.ts': CSC,
  'tools/selftest/overwatchspread/run.ts': CSC,
  'tools/selftest/preplancb/run.ts': CSC,
  'tools/selftest/asyncjigsync/run.ts': CSC,
  'tools/selftest/lothub/run.ts': CSC,
  'tools/selftest/farhold/run.ts': CSC,
  'tools/selftest/farhub/run.ts': CSC,
  'tools/selftest/farobj/run.ts': CSC,
  'tools/selftest/farsidecar/run.ts': CSC,
  'tools/selftest/lanea/run.ts': CSC,
  'tools/selftest/commodmapfast/run.ts': CSC,
  'tools/selftest/kitarm/run.ts': CSC,
  'tools/selftest/stepaside/run.ts': CSC,
  'tools/selftest/photosession/run.ts': CSC,
  'tools/selftest/rabbitholedoor/run.ts': CSC,
  'tools/selftest/jazzparam/run.ts': CSC,
  'tools/selftest/buffupdate/run.ts': CSC,
  'tools/selftest/carnoroute/run.ts': CSC,
  'tools/selftest/autonomyfailcooldown/run.ts': CSC,
  'tools/selftest/routefailflagfix/run.ts': CSC,
  'tools/selftest/dancefloorlistdiag/run.ts': CSC,
  'tools/selftest/autlocalprobe/run.ts': CSC,
  'tools/selftest/autshadowlocal/run.ts': CSC,
  'tools/selftest/npcdriverpool/run.ts': CSC,
  'tools/selftest/npcpop/run.ts': CSC,
  'tools/selftest/bookcarry/run.ts': CSC,
  'tools/selftest/bookhand/run.ts': CSC,
  'tools/selftest/boxstallwait/run.ts': CSC,
  'tools/selftest/weddingcleanup/run.ts': CSC,
  'tools/selftest/datingfix/run.ts': CSC,
  'tools/selftest/actdelay/run.ts': CSC,
  'tools/selftest/modsubclass/run.ts': CSC,
  'tools/selftest/csldeferredcatchup/run.ts': CSC,
  'tools/selftest/alarmcarryshell/run.ts': CSC,
  'tools/selftest/childplaceholder/run.ts': CSC,
  'tools/selftest/ageupabort/run.ts': CSC,
  'tools/selftest/cloudedcensus/run.ts': CSC,
  'tools/selftest/bornensure/run.ts': CSC,
  'tools/selftest/bornreview/run.ts': CSC,
  'tools/selftest/belongings/run.ts': CSC,
  'tools/selftest/cloudedalarmcarry/run.ts': CSC,
  'tools/selftest/cloudedcarry/run.ts': CSC,
  'tools/selftest/cloudedretryrefs/run.ts': CSC,
  'tools/selftest/cloudedleftovers/run.ts': CSC,
  'tools/selftest/lostsim/run.ts': CSC,
  'tools/selftest/simrows/run.ts': CSC,
  'tools/selftest/nativegate/run.ts': CSC,
  'tools/selftest/petstock/run.ts': CSC,
  'tools/selftest/recskipensure/run.ts': CSC,
  'tools/selftest/cloudeddeeds/run.ts': CSC,
  'tools/selftest/resortstaff/run.ts': CSC,
  'tools/selftest/cloudedmasterpush/run.ts': CSC,
  'tools/selftest/cloudedsaveloadgroups/run.ts': CSC,
  'tools/selftest/cloudedsliced/run.ts': CSC,
  'tools/selftest/cloudedspawngate/run.ts': CSC,
  'tools/selftest/cloudedtwinslot/run.ts': CSC,
  'tools/selftest/desimrefs/run.ts': CSC,
  'tools/selftest/directsave/run.ts': CSC,
  'tools/selftest/errortrapcloud/run.ts': CSC,
  'tools/selftest/farfire/run.ts': CSC,
  'tools/selftest/farholdsim/run.ts': CSC,
  'tools/selftest/farinst/run.ts': CSC,
  'tools/selftest/farlease/run.ts': CSC,
  'tools/selftest/farrepro/run.ts': CSC,
  'tools/selftest/farsceneact/run.ts': CSC,
  'tools/selftest/farsceneyard/run.ts': CSC,
  'tools/selftest/farschoolbus/run.ts': CSC,
  'tools/selftest/farsimlive/run.ts': CSC,
  'tools/selftest/farsimnraas/run.ts': CSC,
  'tools/selftest/farsimown/run.ts': CSC,
  'tools/selftest/farsimpark/run.ts': CSC,
  'tools/selftest/farsimring/run.ts': CSC,
  'tools/selftest/farsimt4/run.ts': CSC,
  'tools/selftest/farsimvisit/run.ts': CSC,
  'tools/selftest/farview/run.ts': CSC,
  'tools/selftest/farwalk/run.ts': CSC,
  'tools/selftest/festivalcloud/run.ts': CSC,
  'tools/selftest/fo6oracle/run.ts': CSC,
  'tools/selftest/genericcatchup/run.ts': CSC,
  'tools/selftest/gravelookup/run.ts': CSC,
  'tools/selftest/modguard/run.ts': CSC,
  'tools/selftest/nraascompat/run.ts': CSC,
  'tools/selftest/savebarrier/run.ts': CSC,
  'tools/selftest/saveaudit/run.ts': CSC,
  'tools/selftest/saveguard/run.ts': CSC,
  'tools/selftest/savekept/run.ts': CSC,
  'tools/selftest/travelhold/run.ts': CSC,
  'tools/selftest/worldview/run.ts': CSC,
  'tools/selftest/cslreader/run.ts': CSC,
  'tools/selftest/epcensus/run.ts': CSC,
  'tools/selftest/cloudedworldtypes/run.ts': CSC,
  'tools/selftest/playpick/run.ts': CSC,
  'tools/selftest/cloudedmovein/run.ts': CSC,
  'tools/selftest/cloudedtimestatue/run.ts': CSC,
  'tools/selftest/rhlive/run.ts': CSC,
  'tools/selftest/careerssettle/run.ts': CSC,
  'tools/selftest/keepidentity/run.ts': CSC,
  'tools/selftest/rhquery/run.ts': CSC,
  'tools/selftest/keepkinds/run.ts': CSC,
  'tools/selftest/namedwarphold/run.ts': CSC,
  'tools/selftest/maptag/run.ts': CSC,
  'tools/selftest/mathscan/run.ts': CSC,
  'tools/selftest/rhhousehold/run.ts': CSC,
  'tools/selftest/unloaddesim/run.ts': CSC,
  'tools/selftest/farcareer/run.ts': CSC,
  'tools/selftest/farcbcensus/run.ts': CSC,
  'tools/selftest/farchildbeeper/run.ts': CSC,
  'tools/selftest/farrhl1/run.ts': CSC,
  'tools/selftest/rhcloud/run.ts': CSC,
  'tools/selftest/tpgate/run.ts': CSC,
  'tools/selftest/cloudinggates/run.ts': CSC,
  'tools/selftest/cloudedcensusflags/run.ts': CSC,
  'tools/selftest/farsimshells/run.ts': CSC,
  'tools/selftest/cloudedhousehold/run.ts': CSC,
  'tools/selftest/cloudedpreload/run.ts': CSC,
  'tools/selftest/recloudtrigger/run.ts': CSC,
  'tools/selftest/visitorcount/run.ts': CSC,
  'tools/selftest/cloudscope/run.ts': CSC,
  'tools/selftest/othersims/run.ts': CSC,
  'tools/selftest/othersims-genie/run.ts': CSC,
  'tools/selftest/othersimsdeath/run.ts': CSC,
  'tools/selftest/othersims-butler/run.ts': CSC,
  'tools/selftest/othersims-pregnant/run.ts': CSC,
  'tools/selftest/othersims-mummy/run.ts': CSC,
  'tools/selftest/othersims-opportunity/run.ts': CSC,
  'tools/selftest/othersims-visitor/run.ts': CSC,
  'tools/selftest/othersims-vehicle/run.ts': CSC,
  'tools/selftest/othersims-service/run.ts': CSC,
  'tools/selftest/othersims-rolehours/run.ts': CSC,
  'tools/selftest/othersims-role/run.ts': CSC,
  'tools/selftest/othersims-pairs/run.ts': CSC,
  'tools/selftest/othersims-mover/run.ts': CSC,
  'tools/selftest/frozenpageout/run.ts': CSC,
  'tools/selftest/cloudedlotjournal/run.ts': CSC,
  'tools/selftest/cloudedindex/run.ts': CSC,
  'tools/selftest/cloudeds2/run.ts': CSC,
  'tools/selftest/cloudedcache/run.ts': CSC,
  'tools/selftest/cloudedheldkinds/run.ts': CSC,
  'tools/selftest/cloudedhouseboats/run.ts': CSC,
  'tools/selftest/hbsail/run.ts': CSC,
  'tools/selftest/cloudedidentity/run.ts': CSC,
  'tools/selftest/cloudedlistowed/run.ts': CSC,
  'tools/selftest/cloudedarrive/run.ts': CSC,
  'tools/selftest/venuegate/run.ts': CSC,
  'tools/selftest/cloudedmodplaced/run.ts': CSC,
  'tools/selftest/recloud/run.ts': CSC,
  'tools/selftest/householdexempt/run.ts': CSC,
  'tools/selftest/savecomplete/run.ts': CSC,
  'tools/selftest/boatgetoutdiag/run.ts': CSC,
  'tools/selftest/reftable/run.ts': { why: 'Windows csc + game ScriptCore.dll', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/selftest/replandefer/run.ts': CSC,
  'tools/selftest/spawncap/run.ts': CSC,
  'tools/selftest/routesrc/run.ts': CSC,
  'tools/selftest/savercount/run.ts': CSC,
  'tools/selftest/situationclear/run.ts': CSC,
  'tools/selftest/savenames/run.ts': CSC,
  'tools/selftest/savestackmap/run.ts': CSC,
  'tools/selftest/savestackglue/run.ts': CSC,
  'tools/selftest/savestacka/run.ts': CSC,
  'tools/selftest/walkhand/run.ts': CSC,
  'tools/selftest/eggstate/run.ts': CSC,
  'tools/selftest/slottake/run.ts': CSC,
  'tools/selftest/screenfit/run.ts': CSC,
  'tools/selftest/seasonimposter/run.ts': CSC,
  'tools/selftest/compaction/run.ts': CSC,
  'tools/selftest/deadrefs/run.ts': CSC,
  'tools/selftest/deadtuning/run.ts': CSC,
  'tools/selftest/loopcost/run.ts': CSC,
  'tools/selftest/simdescindex/run.ts': CSC,
  'tools/selftest/outfitwait/run.ts': CSC,
  'tools/selftest/rabbitholedirect/run.ts': CSC,
  'tools/selftest/ladderfoot/run.ts': CSC,
  'tools/selftest/lanesnap/run.ts': CSC,
  'tools/selftest/tripstage/run.ts': CSC,
  'tools/selftest/ageupswap/run.ts': CSC,
  'tools/selftest/bakesale/run.ts': CSC,
  'tools/selftest/bathtwin/run.ts': CSC,
  'tools/selftest/nullservice/run.ts': CSC,
  'tools/selftest/vacation/run.ts': CSC,
  'tools/selftest/socialworker/run.ts': CSC,
  'tools/selftest/plantalarms/run.ts': CSC,
  'tools/selftest/regrolenull/run.ts': CSC,
  'tools/selftest/linestale/run.ts': CSC,
  'tools/selftest/uniformbackup/run.ts': CSC,
  'tools/selftest/convturn/run.ts': CSC,
  'tools/selftest/savecleanup/run.ts': CSC,
  'tools/selftest/hhcleanup/run.ts': CSC,
  'tools/selftest/slicequeue/run.ts': CSC,
  'tools/selftest/menumaven/run.ts': CSC,
  'tools/selftest/shwfix1215/run.ts': CSC,
  'tools/selftest/minihomelot/run.ts': CSC,
  'tools/selftest/moneyfix1214/run.ts': CSC,
  'tools/selftest/celfix1214/run.ts': CSC,
  'tools/selftest/oppfix1215/run.ts': CSC,
  'tools/selftest/ssnfix1215/run.ts': CSC,
  'tools/selftest/dcrfix1215/run.ts': CSC,
  'tools/selftest/ghhfix1215/run.ts': CSC,
  'tools/selftest/pnsfix1216/run.ts': CSC,
  'tools/selftest/ssffix1216/run.ts': CSC,
  'tools/selftest/envlistexact/run.ts': CSC,
  'tools/selftest/fryfix1215/run.ts': CSC,
  'tools/selftest/epcareer/run.ts': CSC,
  'tools/selftest/compatresolve/run.ts': CSC,
  'tools/selftest/typecache/run.ts': CSC,
  'tools/selftest/unseen/run.ts': CSC,
  'tools/selftest/unseenfb/run.ts': CSC,
  'tools/selftest/unseentraffic/run.ts': CSC,
  'tools/selftest/venuememo/run.ts': CSC,
  'tools/selftest/wakepark/run.ts': CSC,
  'tools/selftest/standwait/run.ts': CSC,
  'tools/selftest/standwaitlocked/run.ts': CSC,
  'tools/selftest/strandlog/run.ts': CSC,
  'tools/selftest/camsafe/run.ts': CSC,
  'tools/selftest/saveown/run.ts': CSC,
  'tools/selftest/alibiwalk/run.ts': CSC,
  'tools/selftest/termlenguard/run.ts': CSC,
  'tools/selftest/stab1205/run.ts': CSC,
  'tools/selftest/savehold/run.ts': CSC,
  'tools/selftest/savestacke/run.ts': CSC,
  'tools/selftest/cartrip/run.ts': CSC,
  'tools/selftest/elevskip/run.ts': CSC,
  'tools/selftest/elevparked/run.ts': CSC,
  'tools/selftest/poolshare/run.ts': CSC,
  'tools/selftest/portalask/run.ts': CSC,
  'tools/selftest/standwaitsocial/run.ts': CSC,
  'tools/selftest/standwaitnodest/run.ts': CSC,
  'tools/selftest/reactoverlay/run.ts': CSC,
  'tools/selftest/sharelanes/run.ts': CSC,
  'tools/selftest/stairflow/run.ts': CSC,
  'tools/selftest/sprinklerbasement/run.ts': CSC,
  'tools/selftest/stairstop/run.ts': CSC,
  'tools/selftest/frontroomonce/run.ts': CSC,
  'tools/selftest/socialjigclip/run.ts': CSC,
  'tools/selftest/ladderkeep/run.ts': CSC,
  'tools/selftest/stairchain/run.ts': CSC,
  'tools/selftest/blockeduse/run.ts': CSC,
  'tools/selftest/makebedboth/run.ts': CSC,
  'tools/selftest/bunkmakebed/run.ts': CSC,
  'tools/selftest/containergiveback/run.ts': CSC,
  'tools/selftest/clipwait/run.ts': CSC,
  'tools/selftest/petrelax/run.ts': CSC,
  'tools/selftest/reachuse/run.ts': CSC,
  'tools/selftest/reachassist/run.ts': CSC,
  'tools/selftest/objshare/run.ts': CSC,
  'tools/selftest/fridgeshare/run.ts': CSC,
  'tools/selftest/wishcontent/run.ts': CSC,
  'tools/selftest/woohoosnap/run.ts': CSC,
  'tools/selftest/slotretry/run.ts': CSC,
  'tools/selftest/queuewake/run.ts': CSC,
  'tools/selftest/autqueue/run.ts': CSC,
  'tools/selftest/partnerpull/run.ts': CSC,
  'tools/selftest/hourly/run.ts': CSC,
  'tools/selftest/alarmquit/run.ts': CSC,
  'tools/selftest/simbotwater/run.ts': CSC,
  'tools/selftest/jazzparamremap/run.ts': CSC,
  'tools/selftest/privacyshoo/run.ts': CSC,
  'tools/selftest/readwalk/run.ts': CSC,
  'tools/selftest/sinkfree/run.ts': CSC,
  'tools/selftest/showershare/run.ts': CSC,
  'tools/selftest/viewlenient/run.ts': CSC,
  'tools/selftest/socialreach/run.ts': CSC,
  'tools/selftest/unstuck/run.ts': CSC,
  'tools/selftest/lanewaitspot/run.ts': CSC,
  'tools/selftest/smooth2/run.ts': CSC,
  'tools/selftest/burnttilefloor/run.ts': CSC,
  'tools/selftest/crowdport/run.ts': CSC,
  'tools/selftest/rhexitshare/run.ts': CSC,
  'tools/selftest/failreplanboat/run.ts': CSC,
  'tools/selftest/vhomefadewalk/run.ts': CSC,
  'tools/selftest/unseenboatwide/run.ts': CSC,
  'tools/selftest/cleandefer/run.ts': CSC,
  'tools/selftest/seatclash/run.ts': CSC,
  'tools/selftest/inusesweep/run.ts': CSC,
  'tools/selftest/mopclaim/run.ts': CSC,
  'tools/selftest/familybath/run.ts': CSC,
  'tools/selftest/petarrivepoint/run.ts': CSC,
  'tools/selftest/petlonghome/run.ts': CSC,
  'tools/selftest/petstartleskip/run.ts': CSC,
  'tools/selftest/strayleave/run.ts': CSC,
  'tools/selftest/wildlotskip/run.ts': CSC,
  'tools/selftest/lineswitch/run.ts': CSC,
  'tools/selftest/reachcache/run.ts': CSC,
  'tools/selftest/unseenskip/run.ts': CSC,
  'tools/selftest/facilityplan/run.ts': CSC,
  'tools/selftest/doorseat/run.ts': CSC,
  'tools/selftest/stairnear/run.ts': CSC,
  'tools/selftest/stairwaitend/run.ts': CSC,
  'tools/selftest/nextplan/run.ts': CSC,
  'tools/selftest/imffix1215/run.ts': CSC,
  'tools/selftest/boobytrapsnitch/run.ts': CSC,
  'tools/selftest/hhshared/run.ts': CSC,
  'tools/selftest/levelpin/run.ts': CSC,
  'tools/selftest/basementsweep/run.ts': CSC,
  'tools/selftest/sib1205/run.ts': CSC,
  'tools/selftest/oldsib1205/run.ts': CSC,
  'tools/selftest/emptypick2/run.ts': CSC,
  'tools/selftest/sib3fix1205/run.ts': CSC,
  'tools/selftest/alarmsib1205/run.ts': CSC,
  'tools/selftest/designercookmetric/run.ts': CSC,
  'tools/selftest/nullsimguard/run.ts': CSC,
  'tools/selftest/petsavechess/run.ts': CSC,
};

// No self-check, on purpose (the gap stays visible here). A new script needs a self-check or an entry with its reason.
const LIVE = 'drives the live game through the probe; nothing to check offline';
const ONE_OFF = 'one-off generator of a docs/data table from local game files (game-copy)';
const FRIDA = 'Frida script inside the live game';
const MTS_EXT = 'Chrome extension script (chrome.* APIs); its parsers run in tools/mts-helper/cli/mts.ts --self-check, its rules in tools/mts-helper/build.ts --self-check';
// Paths kept out of the public repo by .gitattributes export-ignore (maintainer-only tools).
const INTERNAL = ['tools/mts-helper/', '.claude/hooks/']; // hooks: the maintainer's agent rules are not published, only orchestrator-guard.ts is
const NO_SELF_CHECK: Record<string, string> = {
  'tools/selftest/saveaudit/lib.ts': 'helper of tools/selftest/saveaudit/run.ts, which exercises it',
  '.claude/hooks/rgb-off.ts': 'spawns the local AlienFX CLI and always exits 0; no logic to check',
  'tools/plugin-claude-autoclear/tools/cache-cold-backtest.ts': 'shipped to users as is; reads their own transcripts, nothing to assert offline',
  'tools/claude-handoff-lab/del.ts': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/facts.ts': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/lab.ts': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/pid.ts': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/probe-hook.cjs': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/probe-hook2.cjs': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/smoke.ts': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/sum.cjs': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-handoff-lab/tr.cjs': 'live handoff lab helper: needs a real claude session, not run offline',
  'tools/claude-clear-probe/driver/drive.ts': 'live driver of the auto-clear mod: needs a real claude session in a pseudo-console',
  'tools/claude-clear-probe/driver/hard.ts': 'live driver of the auto-clear hard limit: needs a real claude session',
  'tools/claude-clear-probe/mod/hooks/probe.ts': 'probe mod hook, loaded only inside claude; the mod tests exercise the real mod',
  'tools/claude-handoff-lab/live.ts': 'live handoff lab: needs a real claude session',
  'tools/claude-handoff-lab/lab.ts': 'library of the live handoff lab (live.ts): needs a real claude session',
  'tools/claude-handoff-lab/pid.ts': 'one-off live experiment of the handoff lab: needs a real claude session',
  'tools/claude-handoff-lab/smoke.ts': 'smoke of the live handoff lab: needs a real claude session',
 'tools/claude-handoff-lab/del.ts': 'one-off live experiment of the handoff lab: needs a real claude session', 'tools/claude-handoff-lab/facts.ts': 'one-off live experiment of the handoff lab: needs a real claude session', 'tools/claude-handoff-lab/probe-hook.cjs': 'probe hook of the handoff lab: needs a real claude session', 'tools/claude-handoff-lab/probe-hook2.cjs': 'probe hook of the handoff lab: needs a real claude session', 'tools/claude-handoff-lab/sum.cjs': 'one-off live experiment of the handoff lab: needs a real claude session', 'tools/claude-handoff-lab/tr.cjs': 'one-off live experiment of the handoff lab: needs a real claude session',
  'tools/selftest/cloudedcache/native-mutate.ts': 'manual mutation runner: builds selftest.exe per native mutant with MSVC (~25 s each); its cases run in selftest.exe --clouded',
  'tools/selftest/rhcloud/native-mutate.ts': 'manual mutation runner for the native rabbit-hole keep arm (docs/1003): builds selftest.exe per native mutant with MSVC (~25 s each); its cases run in selftest.exe --clouded',
  'tools/selftest/bornensure/native-check.ts': 'check command of the clouded.cpp native mutants: builds selftest.exe with MSVC and runs selftest.exe --clouded (~25 s per mutant); not a self-check',
  'tools/harness/gen/recloud-trigger-1211.mjs': 'queue and repro generator (writes the recloud-trigger queues; refuses to re-append existing repro ids); its output is checked by the queue dry-run',
  'tools/selftest/unloaddesim/covmut.ts': 'manual coverage + mutation runner for the de-sim reinstate rules (csc build per mutant); unloaddesim/run.ts runs its cases',
  'tools/selftest/festivalcloud/covmut.ts': 'manual coverage + mutation runner for the festival-lot clouding rules (csc build per mutant); festivalcloud/run.ts runs its cases',
  'tools/selftest/cloudwarm/covmut.ts': 'manual mutation runner for [MonoJit] CloudWarm (a native selftest build per mutant, docs/396 §5); the native selftest runs its cases',
  'tools/carry-records.ts': 'needs save copies and a native build (docs/1001); harness/carry-diff.ts --self-test and the native selftest cover the parsers',
  'tools/selftest-scan-trap.mjs': 'preload module of the self-checks; tools/selftest-all.ts --self-check exercises it',
  'tools/selftest-clock-trap.mjs': 'preload module of the pure self-checks; tools/selftest-lock.ts --self-check exercises it',
  'tools/selftest-trace-hook.mjs': 'preload module of tools/selftest-trace.ts; its --self-check exercises it',
  'tools/local-re/validate.ts': 'library; run.ts --selftest exercises it',
  'tools/harness/audit/types.ts': 'type-only plugin contract of tools/harness/test-audit.ts; no code',
  'tools/harness/audit/env.ts': 'audit plugin library; tools/harness/test-audit.ts --self-check exercises it',
  'tools/harness/audit/pins.ts': 'audit plugin; tools/harness/test-audit.ts --self-check exercises it',
  'tools/harness/audit/queue-lint.ts': 'audit plugin; tools/harness/test-audit.ts --self-check exercises it',
  'tools/harness/audit/proposals.ts': 'audit plugin; tools/harness/test-audit.ts --self-check exercises it',
  'tools/local-re/prep.ts': 'one-off pilot data prep (docs/871); needs game copy + packets',
  'tools/local-re/buildB.ts': 'one-off pilot arm B builder (docs/871); needs graph.json from Ghidra',
  'tools/selftest/householdexempt/sweep.ts': 'library imported by householdexempt/run.ts (its inventory part runs it)',
  'tools/selftest/csc-shim.ts': 'library imported by the C# self-check runners (they exercise it); no entry point',
  'tools/selftest/src-extract.ts': 'library imported by the C# self-check runners that compile live source (they exercise it); no entry point',
  'tools/selftest/mutant.ts': 'helper imported by selftests with in-script source mutants (lostsim, savebarrier, savecomplete exercise it); no entry point',
  'tools/il-checksum.ts': 'library (the game IL checksum); tools/selftest/savedlanding and tools/selftest/ssremap exercise it',
  'tools/selftest/alarmcarryshell/modeltest.ts': 'library imported by the model-world runners alarmcarryshell and childplaceholder (they exercise it); no entry point',
  'tools/probe/ep-gate-probe.js': 'Frida script injected into the game; no self-check possible',
  'tools/harness/v036-make-queues.cjs': 'one-off v0.3.6 release script; writes the release queues from their models and queue.ts --dry-run (regexCases) checks its output; needs the built sets',
  'tools/harness/v036-verify.cjs': 'one-off v0.3.6 release script; read-back of a built set in game-copy (needs the staged files)',
  'tools/ai-usage.ts': 'appends the local Claude usage file to docs/ai-usage.md; no logic to test',
  'tools/waiting-hook-callees.ts': 'report-only CLI over a built Ts3Fixes.dll; tools/selftest/waitinglocals/run.ts runs it on the real dll',
  'tools/waiting-hook-sleep.ts': 'analysis library plus CLI over a built Ts3Fixes.dll; tools/selftest/waitinglocals/run.ts covers it',
  'tools/autonomy-virtual-closure.ts': ONE_OFF,
  'tools/autshadow-cha-lists.ts': ONE_OFF,
  'tools/autshadow-guard-lists.ts': ONE_OFF,
  'tools/emu/ts-ref.ts': 'stdin helper of the tools/emu specs, checked by them',
  'tools/extract-assemblies.ts': 'readIndex, decryptS3SA and peImage covered by the tools/dbpf.ts self-test',
  'tools/static/desc-writer-scan.ts': 'offline report tool over local game files (game-copy); the scanner it runs (DescWriterScan.cs) is checked by tools/selftest/deadrefs',
  'tools/frida/cold-paths.js': FRIDA,
  'tools/frida/f4b-reads.js': `${FRIDA}; its logic block runs in tools/harness/f4b-report.ts --self-check`,
  'tools/frida/inroom-reads.js': `${FRIDA}; its walker runs in tools/harness/inroom-report.ts --self-check`,
  'tools/frida/live-reads2.js': `${FRIDA}; its logic block runs in tools/harness/live-reads2-report.ts --self-check`,
  'tools/frida/stutter-profile.js': FRIDA,
  'tools/frida/watch-stalk.js': FRIDA,
  'tools/ghidra/icsafety/classify.ts': ONE_OFF,
  'tools/ghidra/icsafety/stats.ts': ONE_OFF,
  'tools/harness/ag.mjs': LIVE,
  'tools/harness/age-save.ts': LIVE,
  'tools/harness/cycle.ts': LIVE,
  'tools/harness/frame-times.js': FRIDA,
  'tools/harness/new-save.ts': LIVE,
  'tools/harness/offload-phase0.ts': LIVE,
  'tools/harness/profile-world.ts': `${LIVE}; its pure parts are in repro-loop.ts, session-reuse.ts, story-*.ts`,
  'tools/harness/reload-agent.ts': LIVE,
  'tools/harness/repro-save.ts': LIVE,
  'tools/harness/repro.ts': `${LIVE}; repros.json is validated by the repro-loop.ts self-check`,
  'tools/harness/run-check.mjs': 'compares two local profile runs; no logic beyond a threshold',
  'tools/harness/save-diff.ts': 'reads local saves; DBPF parts covered by the tools/dbpf.ts self-test',
  'tools/harness/save-sources.ts': 'reads local saves; DBPF parts covered by the tools/dbpf.ts self-test',
  'tools/harness/save-stats.ts': 'reads local saves; DBPF parts covered by the tools/dbpf.ts self-test',
  'tools/harness/stuck-scan.ts': LIVE,
  'tools/harness/travel-trip.ts': LIVE,
  'tools/harness/verify-shortcut.ts': LIVE,
  'tools/harness/warm-cache.ts': 'reads local game files into the OS cache; no logic to test',
  'tools/harness/watchdog.ts': LIVE,
  'tools/ic-safety-classify.ts': ONE_OFF,
  'tools/mono-host-ics.ts': ONE_OFF,
  'tools/old-frames.ts':'compares a built release DLL with ours (needs game script assemblies); tools/selftest/oldframes/run.ts exercises it',
  'tools/mts-helper/ext/src/bg.ts': MTS_EXT,
  'tools/mts-helper/ext/src/job.ts': MTS_EXT,
  'tools/mts-helper/ext/src/options.ts': MTS_EXT,
  'tools/mts-helper/ext/src/poll.ts': MTS_EXT,
  'tools/mts-helper/ext/src/sel.ts': MTS_EXT,
  'tools/mts-helper/ext/src/wizard-main.ts': MTS_EXT,
  'tools/probe/agent.js': `${FRIDA}; its g11 and vcache blocks run in tools/probe/g11-check.mjs and vcache-check.mjs`,
  'tools/probe/ep-gate-probe.js': `${FRIDA} (EA app 1.69 gate probe, docs/234)`,
  'tools/probe/gc-read.mjs': LIVE,
  'tools/probe/managed-sample.mjs': LIVE,
  'tools/probe/profile-compare.mjs': 'prints local profile runs side by side; no logic to test',
  'tools/rng-unit-paths.ts': ONE_OFF,
  'tools/route-plan-callers.ts': ONE_OFF,
  'tools/selftest/nraas-upstream/run.ts': 'is a self-test, but needs an NRaas clone path argument',
  'tools/setup/build-fixes.ts': 'builder: Windows csc against the game DLLs (the C# compile is checked by the native/fixes builds)',
  'tools/setup/build-nraas-upstream.ts': 'builder: needs an NRaas clone',
  'tools/setup/build-overwatch-tuning.ts': 'builder of one tuning package; no logic to test',
  'tools/setup/check-conflicts.ts': 'reads the installed Mods folder; DBPF index covered by the tools/dbpf.ts self-test',
  'tools/setup/install-fixes.ts': 'installer: downloads into the game folder; its content health part is content-health.ts --self-test',
};

const TIMEOUT_S: Record<string, number> = {
  'tools/selftest/savebarrier/run.ts': 600, // csc per mutant: 8 + 36 + 86 mutants, 179 s alone (2026-12-29), over 60 s was not a hang
  'tools/selftest/saveaudit/run.ts': 240, // csc per case set: 80-100 s alone (2026-12-25)
  'tools/selftest/namedwarphold/run.ts': 300, // csc per mutant: 30 mutants (~1 min alone)
  'tools/selftest/cloudedcensusflags/run.ts': 420, // csc per core mutant: 117 mutants over 6 areas (~3-4 min alone, docs/393 gap 4)
  'tools/selftest/rhhousehold/run.ts': 240, // csc per mutant: rhgate 58 core + 81 game mutants (fold 1208z), 47 s alone, over 60 s beside other csc checks
  'tools/selftest/cloudinggates/run.ts': 240, // ~25 s alone: one csc compile + run per mutant (53 with S4), slower under load
  'tools/selftest/farsimshells/run.ts': 600, // csc per core mutant: 204 mutants over 8 areas, ~4 min alone (docs/393 gap 9), slower under load
  'tools/selftest/alarmcarryshell/run.ts': 180, // csc per batch of mutants: 241 mutants, each in its own process, 42 s under the core cap
  'tools/selftest-all.ts': 900, // its self-check runs 8 child runs of itself end to end: 270 s (master) and 419 s measured beside other agents (2026-12-28)
  'tools/harness/test-audit.ts': 300, // self-check: 123-126 s measured beside other agents (2026-12-28), past the 60 s default
  'tools/harness/queue-wiring-selftest.ts': 420, // two queue.ts --dry-run passes: ~140 s alone on master 12-12 (TIMEOUT at 180 s under load), 3x headroom
  'tools/harness/machine-load.ts': 180, // 33 s of samples, then up to 90 s more for the first row on a loaded machine
  'tools/harness/rewind-smoke.ts': 300, // two cl builds + ~25 toy processes (its own build.cmd spawn stops at 280 s)
  // each of these 3 parses the 37 MB call-graph index (~25-30 s alone, over 60 s with a game and agents on the machine), so they run in the heavy lane, one at a time
  // csc-compile checks (measured alone 2026-12-11, x3): the default 60 s starved at BelowNormal with ~8 lane runs at once
  'tools/selftest/cloudedidentity/run.ts': 75, // 25 s alone
  'tools/selftest/cloudedlotjournal/run.ts': 120, // 59 s under the core cap
  'tools/selftest/rhhousehold/run.ts': 240, // csc per mutant: rhgate 58 core + 81 game mutants (fold 1208z), 47 s alone, over 60 s beside other csc checks
  'tools/selftest/cloudedcensusflags/run.ts': 420, // csc per core mutant: 117 mutants over 6 areas (~3-4 min alone, docs/393 gap 4)
  'tools/selftest/cloudinggates/run.ts': 240, // ~25 s alone: one csc compile + run per mutant (53 with S4), slower under load
  'tools/selftest/farsimshells/run.ts': 600, // csc per core mutant: 204 mutants over 8 areas, ~4 min alone (docs/393 gap 9), slower under load
  'tools/selftest/rhlive/run.ts': 30, // 6 s alone (floor 30)
  'tools/selftest/rhquery/run.ts': 30, // 8 s alone (floor 30)
  'tools/selftest/typecache/run.ts': 36, // 12 s alone
  'tools/offload3-closure.ts': 180,
  'tools/autonomy-tier2.ts': 180,
  'tools/tier2-blockers.ts': 180,
  'tools/harness/cleanup.ts': 300, // ~16 s alone: temp git repos and worktrees, 61 s under load, past 180 s (TIMEOUT) beside a game job and 2 more selftest-all runs (2026-12-07)
  // ~12-22 s alone (propagate 22, repro-gif 14, p5-lock-model 12, pr-preflight 12), past 60 s (TIMEOUT)
  // in the 3 light workers beside a game job and 2 more selftest-all runs (2026-12-07): heavy lane, one at a time
  'tools/harness/repro-gif.ts': 180,
  'tools/model/p5-lock-model.ts': 180,
  'tools/pr-preflight.ts': 180, // temp git repo, one git process per step: 24-47 s, 60.5 s (TIMEOUT, retry alone included) with the CPU at 85-100% (2026-12-27)
  'tools/selftest/cloudedhouseboats/run.ts': 180, // csc per mutant, 61 mutants: 25-55 s, 62.6 s (TIMEOUT, retry alone included) with the CPU at 85-100% (2026-12-27)
  'tools/worktree-clean.ts': 120, // ~5 s alone: temp repo + junctions
  'tools/harness/propagate.ts': 240, // temp git repos: 73 s alone with chains running
  'tools/selftest/recloud/run.ts': 900, // csc per mutant: 102 mutants + 28 wiring, ~9 min beside a game job (2026-12-08, test audit C2)
  'tools/selftest/epcensus/run.ts': 360,   // csc per core mutant: 29 core mutants + coverage build (docs/370 §165)
  'tools/selftest/householdexempt/run.ts': 300, // csc per core mutant: 42 mutants + behaviour + inventory (2026-12-08)
  'tools/selftest/cloudedcensus/run.ts': 450, // csc build + 69 mutations: 76 s alone with chains running, 220 s in a full run (2026-12-28)
  'tools/selftest/oldframes/run.ts': 600, // builds Ts3Fixes v0.3.5, v0.3.6 and the tree
  'tools/selftest/waitinglocals/run.ts': 300, // call graph of the real Ts3Fixes.dll + csc fixture: 81 s alone 2026-12-20 (TIMEOUT twice at the 60 s default, retry alone included), x3
  'tools/selftest/deadrefs/run.ts': 360, // csc of DeadRefs + the LC-5..7 cores: ~50 s alone, over 60 s with 4 in parallel
};

// args that run the self-check, or undefined when the script has none
// a PURE check runs under the clock trap; so does a SLOW check listed as -TRAP (the runtime trap is its proof)
export const isTrapped = (pure: boolean, trapOnly: boolean, cls: string) => pure || (trapOnly && cls === 'SLOW');
// priority: explicit, logged queue jump (selftest-lock.ts)
export const mkLockOpts = (root: string, timeoutMin: string | undefined, env: NodeJS.ProcessEnv) => ({ file: join(sharedDir(root), 'lock'), worktree: root.replaceAll('\\', '/').split('/').pop()!, timeoutMs: Number(timeoutMin ?? 60) * 60_000, priority: env.TS3_SELFTEST_PRIORITY === '1' });
export function selfCheckArgs(rel: string, src: string): string[] | undefined {
  if (NO_SELF_CHECK[rel]) return undefined;
  if (ARGS[rel]) return ARGS[rel];
  if (/^tools\/selftest\/[^/]+\/run\.ts$/.test(rel)) return [];
  // the option literal of parseArgs ('self-check') or an argv test ('--self-check'); comments do not count
  const code = src.replace(/^\s*\/\/.*$/gm, '');
  for (const f of ['self-check', 'self-test']) if (new RegExp(`['"\`](--)?${f}['"\`]`).test(code)) return [`--${f}`];
  return undefined;
}

function walk(dir: string, out: string[]) {
  if (!existsSync(dir)) return;
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    const p = join(dir, e.name);
    if (e.isDirectory()) { if (!SKIP_DIRS.has(e.name) && !e.name.startsWith('.')) walk(p, out); }
    else if (EXT.test(e.name) && !e.name.endsWith('.d.ts')) out.push(relative(ROOT, p).replaceAll('\\', '/'));
  }
}

type Res = { code: number | null; out: string; timedOut: boolean; ms: number };
// Self-checks get a machine-neutral env: the EA laptop's harness vars (TS3_EXE=Sims3Launcher.exe, TS3_LAUNCH=ea, ...) failed
// game-alive / cleanup / queue / track checks there, and a PSModulePath inherited from pwsh 7 hides Get-FileHash from the
// Windows PowerShell 5.1 that kitbench starts (2026-12-03).
let TRAP_SEQ = 0;
const TRAP = pathToFileURL(join(import.meta.dirname, 'selftest-clock-trap.mjs')).href;
const SCAN_TRAP = pathToFileURL(join(import.meta.dirname, 'selftest-scan-trap.mjs')).href;
// mutant: ["fail-fast off", "if (noClass.length) {", "if (noClass.length > 99999) {"]
// mutant: ["failed names not added", "if (sel.includes(n)) pick.add(n);", "if (false) pick.add(n);"]
// mutant: ["failed stamp not partial", "mode: values.changed || values.failed ? 'changed'", "mode: values.changed ? 'changed'"]
// mutant: ["failed mode ignored", "if (values.changed || values.failed) {", "if (values.changed) {"]
const PURE_FILE = process.env.SELFTEST_CLASS_FILE ?? join(import.meta.dirname, 'selftest-pure.txt');   // env: tests only
const CHILD_ENV: NodeJS.ProcessEnv = { ...process.env, NODE_NO_WARNINGS: '1' };
for (const k of Object.keys(CHILD_ENV)) if (/^(TS3_(EXE|LAUNCH|MACHINE|BIN)|PSModulePath)$/i.test(k)) delete CHILD_ENV[k];
// a scheduled task (experimental.ts) starts node with the Windows PATH only: checks that spawn tail/sh/kill/ps failed there (reap-watchers,
// track, every daily run since 12-11). Git's usr/bin goes last, so a Git Bash PATH keeps its order.
const GIT_USR = 'C:\\Program Files\\Git\\usr\\bin';
// mutant: ["no usr/bin for checks", "if (on && !(", "if (false && !("]
// mutant: ["usr/bin added twice", "!(env[key] ?? '').toLowerCase()", "!('').toLowerCase()"]
const addGitUsr = (env: NodeJS.ProcessEnv, on: boolean) => { const key = Object.keys(env).find(k => /^path$/i.test(k)) ?? 'PATH'; if (on && !(env[key] ?? '').toLowerCase().split(';').some(p => /git[\\/]usr[\\/]bin[\\/]?$/.test(p))) env[key] = `${env[key] ?? ''};${GIT_USR}`; };
addGitUsr(CHILD_ENV, process.platform === 'win32' && existsSync(GIT_USR));
const RUNNING = new Set<number>();   // running check pids, killed when the run stops early (lock timeout)
// A lock or slot wait past --lock-timeout (selftest-lock.ts take): one FAIL line naming the holder; undefined for any other error.
function lockFail(e: unknown): string | undefined {
  const m = e instanceof Error ? e.message : String(e);
  return /^selftest lock timeout after /.test(m) ? `FAIL ${m.split('\n')[0]}: another run holds the lock; wait for it, or rerun with --lock-timeout <min>` : undefined;
}
function run(args: string[], timeoutS: number, opt: { low?: boolean; trap?: boolean; scan?: { script: string; globs: string[] } } = {}): Promise<Res> {
  return new Promise(res => {
    const t0 = Date.now();
    // trap via NODE_OPTIONS: node children the check spawns are trapped too; their hits land in one file (a parent test may swallow their stderr)
    const clockFile = opt.trap ? join(tmpdir(), `selftest-clock-${process.pid}-${++TRAP_SEQ}.txt`) : '';
    const env = opt.trap ? { ...CHILD_ENV, NODE_OPTIONS: `${CHILD_ENV.NODE_OPTIONS ?? ''} --import=${TRAP}`.trim(), SELFTEST_CLOCK_FILE: clockFile } : CHILD_ENV;
    // folder-scan trap (selftest-scan-trap.mjs): same channel, one hit file
    const scanFile = opt.scan ? join(tmpdir(), `selftest-scan-${process.pid}-${++TRAP_SEQ}.txt`) : '';
    const c = spawn(process.execPath, args, { windowsHide: true, cwd: ROOT, stdio: ['ignore', 'pipe', 'pipe'], env: !opt.scan ? env : { ...env, NODE_OPTIONS: `${env.NODE_OPTIONS ?? ''} --import=${SCAN_TRAP}`.trim(), SELFTEST_SCAN: JSON.stringify({ ...opt.scan, root: ROOT }), SELFTEST_SCAN_FILE: scanFile } });
    if (c.pid) RUNNING.add(c.pid);
    if (opt.low && c.pid) try { setPriority(c.pid, osc.priority.PRIORITY_BELOW_NORMAL); } catch { /* best effort */ }
    let out = '', timedOut = false;
    c.stdout.on('data', d => out += d); c.stderr.on('data', d => out += d);
    const t = setTimeout(() => {
      timedOut = true;
      // kill the tree (a self-check may start csc or a test exe)
      killTree(c.pid!);
    }, timeoutS * 1000);
    c.on('close', code => { clearTimeout(t); if (c.pid) RUNNING.delete(c.pid); if (clockFile) { try { out = readFileSync(clockFile, 'utf8') + out; } catch { /* no hit */ } rmSync(clockFile, { force: true }); } if (scanFile) { try { out += `\n${readFileSync(scanFile, 'utf8')}`; code ||= 1; } catch { /* no hit */ } rmSync(scanFile, { force: true }); } res({ code, out, timedOut, ms: Date.now() - t0 }); });
  });
}


let TMP = '';
const strip = (src: string) => stripTypeScriptTypes(src, { mode: 'strip' });
// '' = compiles, COMPILE_UNKNOWN = node --check was cut off (timeout, or it died without a message), else the real error. A cut-off .mjs
// check must not go on to the .cjs fallback: that one fails on every ES module ("Cannot use import statement outside a module", the
// false FAILs under load of 2026-12-11), and a cut-off .js check has no output, which used to read as "compiles".
// mutant: ["compile timeout falls through", "if (r.timedOut || (r.code !== 0 && !r.out.trim())) return COMPILE_UNKNOWN;", ""]
export const COMPILE_UNKNOWN = 'node --check did not finish';
// limits of the first compile check (4 in parallel, low priority) and of the recheck alone at the end
const COMPILE_S = (process.env.SELFTEST_COMPILE_S ?? '30,180').split(',').map(Number);   // env: tests only
async function compile(rel: string, limitS = COMPILE_S[0], low = true, exec: typeof run = run): Promise<string> {
  const abs = join(ROOT, rel);
  const check = async (f: string) => {
    const r = await exec(['--check', f], limitS, { low }); // hide-ok: exec is this function's runner parameter (run), which sets windowsHide
    if (r.timedOut || (r.code !== 0 && !r.out.trim())) return COMPILE_UNKNOWN;
    return r.code === 0 ? '' : r.out.trim();
  };
  if (!/\.(ts|mts|cts)$/.test(rel)) return check(abs);
  let js: string;
  try { js = strip(readFileSync(abs, 'utf8')); } catch (e: any) { return `${rel}: ${e.code ?? ''} ${e.message}`; }
  const base = join(TMP, rel.replaceAll('/', '__'));
  const exts = rel.endsWith('.cts') ? ['.cjs'] : rel.endsWith('.mts') ? ['.mjs'] : ['.mjs', '.cjs'];
  let first = '';
  for (const x of exts) {
    writeFileSync(base + x, js);
    const e = await check(base + x);
    if (!e || e === COMPILE_UNKNOWN) return e;
    first ||= e.replaceAll(base + x, rel);
  }
  return first;
}
async function compileAll(files: string[], n: number, limitS: number, low: boolean): Promise<string[]> {
  TMP = mkdtempSync(join(tmpdir(), 'selftest-all-'));
  try { return await pool(files, n, f => compile(f, limitS, low)); } finally { rmSync(TMP, { recursive: true, force: true }); }
}

// docs/1015 F2: a check that hits its timeout under load is rerun once at the end of the run, alone (exclusive lock); only that
// second result counts. A PASS above 60% of its limit is listed, so a check that is truly too slow is not hidden by the retry.
// mutant: ["timeout counts at once", "timedOut ? (retry ? 'TIMEOUT' : 'RETRY')", "timedOut ? 'TIMEOUT'"]
// mutant: ["retry timeout passes", "timedOut ? (retry ? 'TIMEOUT' : 'RETRY')", "timedOut ? (retry ? 'PASS' : 'RETRY')"]
export const verdict = (timedOut: boolean, retry: boolean, code: number | null, out: string) => timedOut ? (retry ? 'TIMEOUT' : 'RETRY') : code === 0 && !/^Assertion failed/m.test(out) ? 'PASS' : 'FAIL';
// mutant: ["margin off", "ms > MARGIN * limitS * 1000", "ms > 99 * limitS * 1000"]
// mutant: ["margin at any time", "ms > MARGIN * limitS * 1000", "ms >= 0"]
export const MARGIN = 0.6;
export const overMargin = (ms: number, limitS: number) => ms > MARGIN * limitS * 1000;

const tail = (s: string, n = 15) => s.trimEnd().split(/\r?\n/).slice(-n).map(l => '      ' + l).join('\n');

async function selfCheck() {
  const ok = (c: boolean, what: string) => { if (!c) { console.error(`self-check FAILED: ${what}`); process.exit(1); } };
  ok(verdict(true, false, null, '') === 'RETRY' && verdict(true, true, null, '') === 'TIMEOUT' && verdict(false, true, 0, 'ok') === 'PASS' && verdict(false, false, 0, 'Assertion failed: x') === 'FAIL' && verdict(false, false, 1, '') === 'FAIL', 'first timeout retries, a retry timeout counts, assert text fails');
  ok(stampFile('t', true) === 't.partial.json' && stampFile('t', false) === 't.json', 'a partial run never writes the gate stamp of its tree');
  ok(stampName('t', { carriedFrom: 'a' }, { pass: 9, fail: 0 }) === 't.carried.json' && stampName('t', { carriedFrom: 'a' }, { fail: 1 }) === 't.json' && stampName('t', { carriedFrom: 'a' }) === 't.json' && stampName('t', { pass: 9 }, { pass: 9 }) === 't.json' && stampName('t', { carriedFrom: 'a' }, { carriedFrom: 'b' }) === 't.json', 'a carried run never replaces a fresh green stamp of its tree');
  { const d = (o: Parameters<typeof scopeDecision>[0], e: NodeJS.ProcessEnv) => scopeDecision(o, e);
    ok(pickBase([{ ref: 'master', ahead: 9 }, { ref: 'fold/a', ahead: 3 }, { ref: 'fold/b', ahead: 3 }]) === 'fold/a' && pickBase([{ ref: 'master', ahead: 3 }, { ref: 'fold/a', ahead: 3 }]) === 'master' && pickBase([]) === undefined, 'pickBase: nearest wins, tie goes to master (first)');
    ok(d({}, {}).mode === 'incremental' && !d({}, {}).refuse, 'no flags = incremental');
    ok(!!d({ full: true }, {}).refuse && /TS3_SELFTEST_FULL=1/.test(d({ full: true }, {}).refuse!) && !!d({ full: true }, { TS3_SELFTEST_FULL: '0' }).refuse, '--full without the env gate is refused');
    ok(d({ full: true }, { TS3_SELFTEST_FULL: '1' }).mode === 'full' && !d({ full: true }, { TS3_SELFTEST_FULL: '1' }).refuse && !d({ full: true }, { CI: 'true' }).refuse, '--full with TS3_SELFTEST_FULL=1 or CI runs');
    ok(!!d({ full: true, only: ['x'] }, { TS3_SELFTEST_FULL: '1' }).refuse && !!d({ full: true, failed: true }, { TS3_SELFTEST_FULL: '1' }).refuse, '--full does not combine with a scope flag');
    ok(d({ failed: true }, {}).mode === 'explicit' && d({ only: ['a'] }, {}).mode === 'explicit' && d({ list: true }, {}).mode === 'explicit', 'explicit flags keep their meaning');
    ok(d({}, { CI: 'true' }).mode === 'full' && d({}, { TS3_SELFTEST_FULL: '1' }).mode === 'incremental', 'CI keeps its full run; the env gate alone does not widen the default');
    ok(stampName('t', { scope: 'incremental', partial: true }) === 't.incremental.json' && stampName('t', { partial: true }) === 't.partial.json', 'incremental stamp has its own file, never the tree gate stamp'); }
  { const old = { pass: 200, fail: 0, timeout: 2, head: 'h', failed: ['TIMEOUT tools/a.ts', 'TIMEOUT tools/b.ts'] }, clean = { fail: 0, timeout: 0, unlisted: 0, pureViolations: 0 };
    const s = supersede(old, clean, ['tools/a.ts', 'tools/b.ts', 'tools/c.ts'], 'h');
    ok(s?.timeout === 0 && s.fail === 0 && s.pass === 202 && !!s.supersededBy, 'a clean --failed rerun covering every failed id supersedes the stale stamp');
    ok(!supersede(old, clean, ['tools/a.ts'], 'h') && !supersede(old, { ...clean, timeout: 1 }, ['tools/a.ts', 'tools/b.ts'], 'h') && !supersede(old, clean, ['tools/a.ts', 'tools/b.ts'], 'x')
      && !supersede({ ...old, failed: undefined }, clean, ['tools/a.ts', 'tools/b.ts'], 'h') && !supersede({ ...old, timeout: 0 }, clean, ['tools/a.ts', 'tools/b.ts'], 'h')
      && supersede({ ...old, failed: undefined }, clean, ['tools/a.ts', 'tools/b.ts'], 'h', { names: ['tools/a.ts', 'tools/b.ts'], stamp: 'h.json' })?.timeout === 0
      && !supersede({ ...old, failed: undefined }, clean, ['tools/a.ts', 'tools/b.ts'], 'h', { names: ['tools/a.ts', 'tools/b.ts'], stamp: 'o.json' }), 'no supersede: id not rerun, rerun not clean, other commit, unknown ids, stamp already green; commit stamp of the same head names the ids'); }
  ok(overMargin(37_000, 60) && !overMargin(36_000, 60) && !overMargin(5_000, 60), 'margin: above 60% of the limit only');
  ok(isTrapped(true, false, 'PURE') && isTrapped(false, true, 'SLOW') && !isTrapped(false, false, 'SLOW') && !isTrapped(false, true, 'TIMING'), 'trap applies to PURE and -TRAP SLOW checks only');
  ok(mkLockOpts(ROOT, undefined, { TS3_SELFTEST_PRIORITY: '1' }).priority && !mkLockOpts(ROOT, '5', {}).priority && !mkLockOpts(ROOT, '5', { TS3_SELFTEST_PRIORITY: '0' }).priority && mkLockOpts(ROOT, '5', {}).timeoutMs === 300000, 'TS3_SELFTEST_PRIORITY=1 passes through to the lock options, unset/0 does not');
  ok(selfCheckArgs('tools/a.ts', "parseArgs({ options: { 'self-check': { type: 'boolean' } } })")?.[0] === '--self-check', 'parseArgs key');
  ok(selfCheckArgs('tools/a.ts', "if (process.argv.includes('--self-test')) t();")?.[0] === '--self-test', 'argv literal');
  ok(!selfCheckArgs('tools/a.ts', "// node tools/b.ts --self-check\n// 'self-check'\nx();"), 'comment only');
  ok(selfCheckArgs('tools/selftest/x/run.ts', '')?.length === 0, 'selftest runner');
  ok(!selfCheckArgs('tools/selftest/nraas-upstream/run.ts', ''), 'NO_SELF_CHECK wins');
  ok(selfCheckArgs('tools/hook-sites.ts', '')?.[0] === '--check', 'ARGS wins');
  ok(strip('const x: number = 1;').startsWith('const x'), 'strip');
  let threw = false; try { strip('const x: number = ;'); } catch { threw = true; }
  ok(threw, 'strip rejects a syntax error');
  threw = false; try { strip('enum E { A }'); } catch { threw = true; }
  ok(threw, 'strip rejects enum');
  const lf = lockFail(new Error('selftest lock timeout after 3600 s (held by wt-a pid 42 since 2026-12-11T00:00:00Z)\n    at take'));
  ok(!!lf && lf.startsWith('FAIL selftest lock timeout after 3600 s (held by wt-a pid 42') && !lf.includes(' at take'), `lock timeout FAIL line: ${lf}`);
  ok(lockFail(new Error('EEXIST: other')) === undefined && lockFail('x') === undefined, 'other errors are not lock failures');
  const all = [...Object.keys(ARGS), ...Object.keys(LOCAL_ONLY), ...Object.keys(NO_SELF_CHECK), ...Object.keys(TIMEOUT_S)];
  // internal tools stay out of the public repo (.gitattributes export-ignore), so their entries may be missing there
  for (const k of all) ok(existsSync(join(ROOT, k)) || INTERNAL.some(p => k.startsWith(p)), `listed file exists: ${k}`);
  for (const k of loadClasses(PURE_FILE).keys()) ok(existsSync(join(ROOT, k)) || INTERNAL.some(p => k.startsWith(p)), `class-listed file exists: ${k}`);
  const gone = [...all, ...loadClasses(PURE_FILE).keys()].filter(k => !existsSync(join(ROOT, k)) && INTERNAL.some(p => k.startsWith(p)));
  if (gone.length) console.log(`selftest-all: SKIP ${[...new Set(gone)].join(', ')}: listed, but not in this tree (maintainer-only file, not published)`);
  for (const k of loadPure(PURE_FILE)) { ok(!TIMEOUT_S[k], `pure-listed script has a TIMEOUT_S entry (heavy = TIMING): ${k}`); }
  for (const k of Object.keys(ARGS)) ok(!NO_SELF_CHECK[k], `in ARGS and NO_SELF_CHECK: ${k}`);
  // ESM fixture (import + export) must compile as .ts and .mts
  TMP = mkdtempSync(join(tmpdir(), 'selftest-all-sc-'));
  try {
    mkdirSync(join(ROOT, 'probe-out'), { recursive: true });
    const fx = mkdtempSync(join(ROOT, 'probe-out', 'esmfix-'));
    try {
      for (const n of ['a.ts', 'a.mts']) {
        writeFileSync(join(fx, n), "import { join } from 'node:path';\nexport const x: string = join('a', 'b');\n");
        const r = await compile(relative(ROOT, join(fx, n)).replaceAll('\\', '/'));
        ok(r === '', `ESM fixture ${n} must compile: ${r}`);
      }
    } finally { rmSync(fx, { recursive: true, force: true }); }
    // a cut-off node --check is unknown (never the .cjs fallback's error, never "compiles"); a real syntax error keeps its message.
    // No such words in the ok() texts: run-mutants reads them as an invalid mutant.
    const fake = (...rs: Partial<Res>[]) => { const left = [...rs]; return async () => ({ code: 0, out: '', timedOut: false, ms: 0, ...(left.shift() ?? { code: 1, out: 'ran once too often' }) }) as Res; };
    const cut = { code: null, timedOut: true }, syn = { code: 1, out: 'SyntaxError: Unexpected end of input' }, cjs = { code: 1, out: 'SyntaxError: Cannot use import statement outside a module' };
    const ts = 'tools/registry.ts', js = 'tools/agent-merge.cjs';
    ok(await compile(ts, 1, true, fake(cut, cjs)) === COMPILE_UNKNOWN, 'cut-off .mjs check is unknown, the .cjs fallback does not run');
    ok(await compile(js, 1, true, fake(cut)) === COMPILE_UNKNOWN && await compile(js, 1, true, fake({ code: 1 })) === COMPILE_UNKNOWN, 'cut-off or silent .cjs check is unknown, not ok');
    ok(await compile(ts, 1, true, fake(syn, cjs)) === syn.out && await compile(js, 1, true, fake(syn)) === syn.out, 'a real error fails at once with its own message');
    ok(await compile(ts, 1, true, fake(cjs, {})) === '', 'CommonJS text passes through the .cjs fallback');
  } finally { rmSync(TMP, { recursive: true, force: true }); }
  guardExit();
  // end-to-end: a held lock is waited out and the run still ends with a summary; a lock timeout, a silent exit(0) and a 0-script selection all end non-zero
  const lk = mkdtempSync(join(tmpdir(), 'selftest-all-lk-'));
  try {
    const me = (extra: string[], env: Record<string, string>, only = 'tools/registry.ts') => new Promise<{ code: number | null; out: string }>(res => {
      const c = track(spawn(process.execPath, [join(ROOT, 'tools', 'selftest-all.ts'), '--only', only, '--no-pure', '--no-compile', '--timing', ...extra], { windowsHide: true, cwd: ROOT, env: { ...CHILD_ENV, SELFTEST_SHARED_DIR: lk, ...env } }));   // tracked: a failing ok() exits, the exit handler kills the tree
      let out = ''; c.stdout.on('data', d => out += d); c.stderr.on('data', d => out += d); c.on('close', code => res({ code, out }));
    });
    const holder = JSON.stringify({ pid: process.pid, worktree: 'selfcheck-holder', check: 'x', start: new Date().toISOString() });
    writeFileSync(join(lk, 'lock'), holder);
    const waiting = me(['--lock-timeout', '5'], {});
    await new Promise(r => setTimeout(r, 4000)); rmSync(join(lk, 'lock'), { force: true });
    const w = await waiting;
    ok(w.code === 0 && /PASS +tools\/registry\.ts/.test(w.out) && /^self-checks: 1 PASS/m.test(w.out), `held lock: waits, runs, summary, exit 0 (exit ${w.code}): ${w.out.slice(-300)}`);
    writeFileSync(join(lk, 'lock'), holder);
    const t = await me(['--lock-timeout', '0.02'], {});
    ok(t.code === 1 && /FAIL selftest lock timeout/.test(t.out) && /did not run/.test(t.out), `lock timeout: FAIL line, non-zero (exit ${t.code}): ${t.out.slice(-300)}`);
    const d = await me(['--lock-timeout', '5'], { SELFTEST_ALL_DIE_MS: '2500' });
    ok(d.code === 1 && /NO SUMMARY: run ended early/.test(d.out), `silent exit(0) while waiting: NO SUMMARY, exit 1 (exit ${d.code}): ${d.out.slice(-300)}`);
    // F2 end to end: a timeout is not counted at once; the check reruns alone at the end and only that result counts
    rmSync(join(lk, 'lock'), { force: true });   // the holder of the tests above
    const rt = await me(['--lock-timeout', '5'], { SELFTEST_TIMEOUT_S: '0.001' });
    ok(rt.code === 1 && /RETRY +tools\/registry\.ts timed out/.test(rt.out) && /^retry alone: 1 check/m.test(rt.out) && /TIMEOUT +tools\/registry\.ts .*\[retry alone\]/.test(rt.out) && /^self-checks: 0 PASS, 0 FAIL, 1 TIMEOUT/m.test(rt.out) && /^retried alone: 1 \(tools\/registry\.ts NOT PASS\)/m.test(rt.out), `retry alone (exit ${rt.code}): ${rt.out.slice(-400)}`);
    // compile check end to end: cut off in the first pass = rechecked alone and green; cut off again = not a pass
    const quiet = (s: string) => s.slice(-500).replace(/COMPILE FAIL|SyntaxError/g, 'compile-fail');
    const c1 = await me(['--no-lock'], { SELFTEST_COMPILE_S: '0.001,180' }), c2 = await me(['--no-lock'], { SELFTEST_COMPILE_S: '0.001,0.001' });
    ok(c1.code === 0 && /^compile: 0 ok, 0 failed, 1 not finished/m.test(c1.out) && /compile ok tools\/registry\.ts \[recheck alone\]/.test(c1.out) && /^self-checks: 1 PASS, 0 FAIL/m.test(c1.out), `compile recheck passes (exit ${c1.code}): ${quiet(c1.out)}`);
    ok(c2.code === 1 && /NOT PASS COMPILE FAIL tools\/registry\.ts: node --check did not finish/.test(c2.out), `compile recheck cut off too = not a pass (exit ${c2.code}): ${quiet(c2.out)}`);
    // lane deferral end to end: --defer-timing after --timing wins for --timing (no skip); a deferred run skips the TIMING check, says so, exits 0
    const df = spawnSync(process.execPath, [join(ROOT, 'tools', 'selftest-all.ts'), '--only', 'tools/registry.ts', '--no-pure', '--no-compile', '--defer-timing'], { cwd: ROOT, env: { ...CHILD_ENV, SELFTEST_SHARED_DIR: lk }, encoding: 'utf8', windowsHide: true });
    ok(df.status === 0 && /^timing: deferred 1 TIMING checks/m.test(df.stdout) && /^self-checks: 0 PASS/m.test(df.stdout) && !/PASS +tools\/registry\.ts/.test(df.stdout), `deferred run (exit ${df.status}): ${df.stdout.slice(-300)}`);
    ok(/partial: carry \? values\.ci === true : isPartial\(values, sel\.length, files\.length\)/.test(readFileSync(join(ROOT, 'tools', 'selftest-all.ts'), 'utf8')), 'stamp partial comes from isPartial (--changed counts); a carry is full unless --ci');
    // fail-fast class rule: a check in no class ends the run at once, naming it; nothing ran, no stamp
    writeFileSync(join(lk, 'empty-classes.txt'), '# none\n');
    const nc = await me(['--lock-timeout', '5'], { SELFTEST_CLASS_FILE: join(lk, 'empty-classes.txt') });
    ok(nc.code === 1 && /UNCLASSIFIED tools\/registry\.ts +suggest \w+/.test(nc.out) && !/PASS +tools\/registry/.test(nc.out) && !/NO SUMMARY/.test(nc.out), `unclassified: FAIL at once (exit ${nc.code}): ${nc.out.slice(-300)}`);
    // --base HEAD: a CI checkout has no master ref (PR 1060)
    // --failed: reruns the failed names of this worktree's newest stamp (proctree is not in the core set), says so, stays partial; without a stamp it does not
    // --base HEAD: the changed set is only the uncommitted files, so a branch far from master (an integration fold) does not pick proctree
    const wtName = ROOT.replaceAll('\\', '/').split('/').pop()!;
    // the failed name must not be picked by --changed on its own, or the mutant that drops failed names survives (12-12)
    const read = (p: string) => { try { return readFileSync(join(ROOT, p), 'utf8'); } catch { return ''; } }, chg = (f: string) => { try { return selectChanged([f], changedFiles(ROOT, 'HEAD'), read, [], g => scanGlobs([g], read)).length > 0; } catch { return false; } };
    const fx = ['tools/proctree.ts', 'tools/addr-codemod.ts', 'tools/alloc-owner-tags.ts'].find(f => !chg(f)) ?? 'tools/proctree.ts';
    const fxRe = new RegExp('PASS +' + fx.replace(/[./]/g, '\\$&'));
    const fr = (tag: string) => spawnSync(process.execPath, [join(ROOT, 'tools', 'selftest-all.ts'), '--only', fx, '--only', 'tools/registry.ts', '--failed', '--base', 'HEAD', '--timing', '--no-lock'], { cwd: ROOT, env: { ...CHILD_ENV, SELFTEST_SHARED_DIR: join(lk, tag) }, encoding: 'utf8', windowsHide: true });
    mkdirSync(join(lk, 'fa'), { recursive: true });
    writeFileSync(join(lk, 'fa', 'a'.repeat(40) + '.json'), JSON.stringify({ worktree: wtName, failed: [`FAIL ${fx}`], at: '2026-12-12T00:00:00Z', mode: 'full' }));
    const f1 = fr('fa'), f0 = fr('fb');
    ok(f1.status === 0 && /^--failed: 1 failed in the last stamp/m.test(f1.stdout) && f1.stdout.includes(fx) && fxRe.test(f1.stdout), `--failed reruns the failed check (exit ${f1.status}): ${f1.stdout.slice(-400)}`);
    const pe: NodeJS.ProcessEnv = { Path: 'C:\\Windows' }; addGitUsr(pe, true); addGitUsr(pe, true);
    ok(pe.Path === `C:\\Windows;${GIT_USR}`, `checks get Git usr/bin on a Windows-only PATH, once: ${pe.Path}`);
    // proctree runs without a stamp only when --changed picks it on its own: proctree.ts names reap-watchers.ts, so a branch that
    // changes reap-watchers.ts selects it (2026-12-12 FAIL on pipeline-guards; not a stale master ref)
    const byChange = chg(fx);
    ok(f0.status === 0 && /no earlier stamp/.test(f0.stdout) && fxRe.test(f0.stdout) === byChange, `--failed without a stamp runs --changed only (picked by --changed: ${byChange}; exit ${f0.status}): ${f0.stdout.slice(-300)}`);
    const st1 = JSON.parse(readFileSync(join(lk, 'fa', readdirSync(join(lk, 'fa')).filter(n => n !== 'a'.repeat(40) + '.json' && /^[0-9a-f]{40}\.json$/.test(n))[0] ?? 'x'), 'utf8'));
    ok(st1.mode === 'changed', `--failed stamp is partial (mode changed): ${st1.mode}`);
    const cx = spawnSync(process.execPath, [join(ROOT, 'tools', 'selftest-all.ts'), '--carry', '--only', 'tools/registry.ts'], { cwd: ROOT, env: { ...CHILD_ENV, SELFTEST_SHARED_DIR: lk }, encoding: 'utf8', windowsHide: true });
    ok(cx.status === 2 && /--carry does not combine/.test(cx.stdout) && !/PASS +tools/.test(cx.stdout), `--carry + --only refused, nothing ran (exit ${cx.status}): ${cx.stdout.slice(-200)}`);
    const z = await me([], {}, 'tools/no-such-script.ts');
    ok(z.code === 1 && /0 scripts selected/.test(z.out), `0 scripts: FAIL, exit 1 (exit ${z.code})`);
    // clock trap reaches node children (NODE_OPTIONS) and their hit is read from the clock file even when the parent swallows their stderr
    const kid = (code: string) => `require('node:child_process').spawnSync(process.execPath, ['-e', ${JSON.stringify(code)}], { stdio: 'ignore' })`;
    const tc = await run(['-e', kid('Date.now()')], 30, { trap: true }), tn = await run(['-e', kid('1 + 1')], 30, { trap: true }), tp = await run(['-e', 'Date.now()'], 30);
    ok(/^SELFTEST-CLOCK: pure test used the clock: Date\.now/m.test(tc.out), `trap in a child process: ${tc.out.slice(0, 200)}`);
    // a child spawned with a from-scratch env (no NODE_OPTIONS) is trapped too: spawnSync, execFileSync and async spawn
    const fresh = (how: string) => `const cp = require('node:child_process'); const o = { env: { PATH: process.env.PATH, SystemRoot: process.env.SystemRoot }, stdio: 'ignore' }; ${how}`;
    const fs1 = await run(['-e', fresh(`cp.spawnSync(process.execPath, ['-e', 'Date.now()'], { ...(o), windowsHide: true })`)], 30, { trap: true });
    const fs2 = await run(['-e', fresh(`cp.execFileSync(process.execPath, ['-e', 'Date.now()'], { ...(o), windowsHide: true })`)], 30, { trap: true });
    const fs3 = await run(['-e', fresh(`cp.spawn(process.execPath, ['-e', 'Date.now()'], { ...(o), windowsHide: true })`)], 30, { trap: true });
    ok([fs1, fs2, fs3].every(r => /^SELFTEST-CLOCK: .*Date\.now/m.test(r.out)), `trap survives a fresh child env: ${[fs1, fs2, fs3].map(r => r.out.slice(0, 60)).join(' | ')}`);
    ok(!/SELFTEST-CLOCK/.test(tn.out) && !/SELFTEST-CLOCK/.test(tp.out), `no clock / no trap: no hit (${tn.out.slice(0, 100)} | ${tp.out.slice(0, 100)})`);
    // scan trap: an undeclared tracked folder is named (fs and git, also through a child), a declared one and an untracked one pass
    const scan = { script: 'tools/x.ts', globs: ['tools/harness/fixtures/verdict/*.json'] };
    const sc = async (code: string) => { const r = await run(['-e', code], 30, { scan }); return r.code ? r.out : ''; }; // a hit fails the check
    const ls = (d: string) => `require('node:fs').readdirSync('${d}')`, gl = (d: string) => `require('node:child_process').execFileSync('git', ['ls-files', '--', '${d}'])`;
    for (const code of [ls('docs'), ls('tools/harness'), gl('docs'), kid(ls('docs'))]) { const o = await sc(code); ok(/^SELFTEST-SCAN: tools\/x\.ts listed folder '(docs|tools\/harness)'/m.test(o), `undeclared scan caught (${code.slice(0, 80)}): ${o.slice(0, 200)}`); }
    const free = await sc([ls('tools/harness/fixtures/verdict'), gl('tools/harness/fixtures/verdict'), gl('PLAN.md'), ls('probe-out/..//probe-out'), `require('node:fs').readdirSync(require('node:os').tmpdir())`].map(c => `try { ${c} } catch {}`).join(';'));
    ok(!/SELFTEST-SCAN/.test(free), `declared, untracked and single-file listings pass: ${free.slice(0, 200)}`);
  } finally { rmSync(lk, { recursive: true, force: true }); }
  // a selftest runner that compiles with csc (csc-shim) is local-only: CI has no .NET Framework csc
  const st = join(ROOT, 'tools', 'selftest');
  for (const d of readdirSync(st)) {
    const rel = `tools/selftest/${d}/run.ts`;
    if (existsSync(join(ROOT, rel)) && /\bCSC\b[^\n]*from '\.\.\/csc-shim/.test(readFileSync(join(ROOT, rel), 'utf8'))) ok(!!LOCAL_ONLY[rel], `csc selftest not in LOCAL_ONLY: ${rel}`);
  }
  console.log('selftest-all self-check ok');
}

// Compile gate (docs/393): a selftest over a source copy (TripStageCore.cs) can pass while the full DLL does not compile
// (lane S1b: CS1503 in TripStage.cs). Compile-only into a temp dir; nothing is registered in builds.json.
function compileGate(): boolean {
  const tmp = mkdtempSync(join(tmpdir(), 'compile-gate-'));
  let ok = true;
  const step = (name: string, f: () => void) => {
    const t = Date.now();
    try { f(); console.log(`compile gate: ${name} ok (${((Date.now() - t) / 1000).toFixed(1)} s)`); }
    catch (e: any) { ok = false; console.log(`compile gate: ${name} FAILED
${tail(String(e.stdout ?? '') + String(e.stderr ?? '') + String(e.message ?? ''), 40)}`); }
  };
  if (!existsSync(join(ROOT, 'game-copy', 'assemblies', 'mscorlib.dll'))) console.log('compile gate: ts3fixes SKIP (no game-copy/assemblies)');
  else step('ts3fixes (build-fixes.ts)', () => execFileSync(process.execPath, [join(ROOT, 'tools', 'setup', 'build-fixes.ts')],
    { env: { ...process.env, TS3_BUILD_DIR: join(tmp, 'fixes') }, windowsHide: true, stdio: 'pipe', encoding: 'utf8', maxBuffer: 1 << 26 }));
  const vsw = join(process.env['ProgramFiles(x86)'] ?? '', 'Microsoft Visual Studio', 'Installer', 'vswhere.exe');
  if (!existsSync(vsw)) console.log('compile gate: ts3native SKIP (no Visual Studio C++ tools)');
  else step('ts3native (cl /c ts3native.cpp)', () => {
    const vsdir = execFileSync(vsw, ['-latest', '-products', '*', '-requires', 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], { windowsHide: true, encoding: 'utf8' }).trim();
    if (!vsdir) throw new Error('Visual Studio with the C++ tools not found');
    const cmd = join(tmp, 'n.cmd');
    // same compiler flags as native/ts3native/build.cmd, compile only (/c), /O1 for speed
    writeFileSync(cmd, [
      '@echo off',
      // vswhere in node: a literal `(x86)` inside cmd's for /f (...) closes the parenthesis early
      'call "' + join(vsdir, 'VC', 'Auxiliary', 'Build', 'vcvars32.bat') + '" >nul || exit /b 1',
      `cd /d "${join(ROOT, 'native', 'ts3native')}"`,
      `cl /nologo /c /O1 /MT /W4 /WX /Fo${join(tmp, 'n')}\ ts3native.cpp || exit /b 1`, // tmp path has no spaces
      // selftest.cpp holds the native tests (clouded-test.h ...): the S2 merge dropped a `}` there and nothing compiled it
      `cl /nologo /c /O1 /MT /W4 /WX /wd4505 /Fo${join(tmp, 'n')}\\s.obj selftest.cpp || exit /b 1`,
    ].join('\r\n') + '\r\n');
    mkdirSync(join(tmp, 'n'), { recursive: true });
    execFileSync('cmd.exe', ['/c', cmd], { windowsHide: true, stdio: 'pipe', encoding: 'utf8', maxBuffer: 1 << 26 });
  });
  rmSync(tmp, { recursive: true, force: true });
  return ok;
}

// the default base: the nearest of master / main / fold/* to HEAD (fewest commits from its merge base to HEAD; a tie goes to the first candidate, master first)
// mutant: ["nearest base not picked", "c.ahead < best.ahead", "c.ahead <= best.ahead"]
export function pickBase(cands: { ref: string; ahead: number }[]): string | undefined {
  let best: { ref: string; ahead: number } | undefined;
  for (const c of cands) if (!best || c.ahead < best.ahead) best = c;
  return best?.ref;
}
function defaultBase(root: string, branch: string): string {
  const g = (...a: string[]) => { try { return execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }).trim(); } catch { return ''; } };
  const refs = ['master', 'main', ...g('for-each-ref', '--format=%(refname:short)', 'refs/heads/fold').split(/\r?\n/).filter(r => r && r !== branch).sort()];
  const cands = refs.flatMap(ref => { const mb = g('merge-base', ref, 'HEAD'); const n = mb ? Number(g('rev-list', '--count', `${mb}..HEAD`)) : NaN; return Number.isFinite(n) ? [{ ref, ahead: n }] : []; });
  return pickBase(cands) ?? 'master';
}

// 2026-12-18 scope guard: what a run selects comes from flags, the env gate and CI only; the default is the incremental run.
// mutant: ["full needs the env gate", "env.TS3_SELFTEST_FULL === '1' || !!env.CI", "true"]
// mutant: ["default is not incremental", "return { mode: 'incremental', reason: 'default", "return { mode: 'full', reason: 'default"]
export function scopeDecision(o: { full?: boolean; changed?: boolean; failed?: boolean; carry?: boolean; only?: string[]; list?: boolean }, env: NodeJS.ProcessEnv): { mode: 'full' | 'incremental' | 'explicit'; reason: string; refuse?: string } {
  const gate = env.TS3_SELFTEST_FULL === '1' || !!env.CI, scoped = !!(o.changed || o.failed || o.carry || o.only?.length);
  if (o.full) {
    if (!gate) return { mode: 'full', reason: '--full', refuse: 'REFUSED: --full (full selftest) needs TS3_SELFTEST_FULL=1, which only the ts3-merger agent sends, on fold/*, merge/*, master or release/* (hook-enforced). Run `node tools/selftest-all.ts` (incremental: only what your diff reaches) or add --failed.' };
    if (scoped) return { mode: 'full', reason: '--full', refuse: 'REFUSED: --full does not combine with --changed / --failed / --carry / --only' };
    return { mode: 'full', reason: env.TS3_SELFTEST_FULL === '1' ? '--full with TS3_SELFTEST_FULL=1' : '--full in CI' };
  }
  if (scoped || o.list) return { mode: 'explicit', reason: 'explicit flags' };
  if (env.CI) return { mode: 'full', reason: 'CI: full run' };
  return { mode: 'incremental', reason: 'default (no --full): only what the diff against the merge base reaches' };
}

const branchNow0 = () => { try { return execFileSync('git', ['-C', ROOT, 'rev-parse', '--abbrev-ref', 'HEAD'], { encoding: 'utf8', windowsHide: true }).trim(); } catch { return 'HEAD'; } };
async function main() {
  const { values } = parseArgs({ options: { ci: { type: 'boolean' }, 'no-compile': { type: 'boolean' }, only: { type: 'string', multiple: true }, list: { type: 'boolean' }, 'self-check': { type: 'boolean' }, timing: { type: 'boolean' }, 'defer-timing': { type: 'boolean' }, changed: { type: 'boolean' }, base: { type: 'string' }, 'no-lock': { type: 'boolean' }, 'max-hours': { type: 'string' }, 'lock-timeout': { type: 'string' }, 'no-pure': { type: 'boolean' }, failed: { type: 'boolean' }, carry: { type: 'boolean' }, 'full-timing': { type: 'boolean' }, full: { type: 'boolean' } } });
  if (values['self-check']) return selfCheck();
  const scope = scopeDecision(values, process.env);
  if (scope.refuse) { console.log(`${scope.refuse} Nothing ran, no stamp.`); process.exit(2); }
  if (scope.mode === 'incremental') values.changed = true;
  const incremental = scope.mode === 'incremental' || (!!values.changed && !values.failed && !values.only?.length && !values.carry && !values.ci);
  armMaxHours('selftest-all', parseMaxHours(values['max-hours']));   // default 3 h wall clock, 0 = off
  const foreign = foreignCheckout(ROOT);
  if (foreign) { console.log(`FAIL ${ROOT} is not its own git checkout (git resolves to ${foreign}): worktree removed or not registered; nothing run, no stamp`); process.exit(1); }
  markRunning(sharedDir(ROOT), ROOT);   // cleanup.ts keeps this worktree while we run (released by the exit handler's releaseAll)
  const t0 = Date.now();
  if (!values.list && !values.ci && !values['no-compile'] && !compileGate()) { console.log('compile gate FAILED: no self-check ran (--no-compile skips the gate)'); process.exit(1); }
  const files: string[] = [];
  for (const d of SCAN) walk(join(ROOT, d), files);
  files.sort();
  let sel = values.only?.length ? files.filter(f => values.only!.some(g => matchesGlob(f, g))) : files;
  const base = values.base ?? process.env.TS3_SELFTEST_BASE ?? ((values.changed || values.failed) ? defaultBase(ROOT, branchNow0()) : 'master');
  const cache = new Map<string, string>();
  // a selftest dir's text is all its files (run.ts + C# / data it checks)
  const src = (f: string) => {
    let c = cache.get(f); if (c !== undefined) return c;
    const m = /^(tools\/selftest\/[^/]+)\/run\.ts$/.exec(f);
    try { c = m ? readdirSync(join(ROOT, m[1])).map(n => { try { return readFileSync(join(ROOT, m[1], n), 'utf8'); } catch { return ''; } }).join('\n') : readFileSync(join(ROOT, f), 'utf8'); } catch { c = ''; }
    cache.set(f, c); return c;
  };
  // folder scans of f (of all .ts files of a selftest dir) and of its imports (selftest-lock.ts SCANS)
  const scans = (f: string) => {
    const m = /^(tools\/selftest\/[^/]+)\/run\.ts$/.exec(f);
    const own = m ? readdirSync(join(ROOT, m[1])).filter(n => n.endsWith('.ts')).map(n => `${m[1]}/${n}`) : [f];
    return scanGlobs(own, p => { try { return readFileSync(join(ROOT, p), 'utf8'); } catch { return ''; } });
  };
  const branchNow = (() => { try { return execFileSync('git', ['-C', ROOT, 'rev-parse', '--abbrev-ref', 'HEAD'], { encoding: 'utf8', windowsHide: true }).trim(); } catch { return 'HEAD'; } })();
  const deferT = deferTiming(branchNow, { timing: !!values.timing, defer: !!values['defer-timing'] });
  // docs/1015 N0: the tree at the start; stampResult compares it with the tree at the end
  const startTree = (() => { try { return workTree(ROOT).tree; } catch { return ''; } })();
  let carry: { from: string; tree: string; carried: string[]; changed: number; depth: number } | undefined;
  if (values.carry) {
    if (values.changed || values.failed || values.only?.length) { console.log('FAIL --carry does not combine with --changed / --failed / --only; nothing ran'); process.exit(2); }
    const { main } = workTree(ROOT), anc = findCarryBase(ROOT, join(main, 'probe-out', 'selftest'), !deferT);
    if (!anc || !startTree) { console.log(`FAIL --carry: no ancestor of HEAD (400 commits) has a full green stamp${deferT ? '' : ' with TIMING run'}; run without --carry; nothing ran`); process.exit(2); }
    const ch = execFileSync('git', ['-C', ROOT, 'diff', '--no-renames', '--name-only', anc.tree, startTree], { encoding: 'utf8', windowsHide: true, maxBuffer: 64 << 20 }).split(/\r?\n/).filter(Boolean);
    const refused = carryRefusal(ch);
    if (refused.length) { console.log(`FAIL --carry refused: the diff since ${anc.sha.slice(0, 10)} touches the selftest machinery (${refused.join(', ')}); run without --carry; nothing ran`); process.exit(2); }
    const ix = treeIndex(ROOT), pick = new Set(carrySelect(sel, ch, src, f => { const p = planInputs(ROOT, f, ix); return { never: p.never, inputs: p.inputs.map(([q]) => q), traced: p.traced }; }, scans));
    carry = { from: anc.sha, tree: anc.tree, carried: sel.filter(f => !pick.has(f)), changed: ch.length, depth: (anc.stamp.carryDepth ?? 0) + 1 };
    console.log(`--carry from ${anc.sha.slice(0, 10)} (tree ${anc.tree.slice(0, 10)}, ${anc.stamp.timing === 'run' ? 'TIMING run' : 'TIMING deferred'}): ${ch.length} changed files -> rerun ${pick.size} of ${sel.length} scripts, carry ${carry.carried.length}`);
    sel = sel.filter(f => pick.has(f));
  }
  let scopeInfo: { baseSha: string; baseRef: string; reason: string; changedFiles: number; selected: number; total: number; checks: string[] } | undefined;
  let prevFailed: ReturnType<typeof lastFailed>;   // read before this run writes its own commit stamp (supersede)
  if (values.changed || values.failed) {
    let baseSha = '';
    try { baseSha = execFileSync('git', ['-C', ROOT, 'merge-base', base, 'HEAD'], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }).trim(); } catch { /* reported below */ }
    if (!baseSha) { console.log(`FAIL no merge base of ${base} and HEAD (give --base <ref> or TS3_SELFTEST_BASE); nothing ran`); process.exit(2); }
    // incremental: the diff of the tree under test against the merge base, nothing else (untracked files are not in the tree: git add them)
    const ch = incremental && startTree ? execFileSync('git', ['-C', ROOT, 'diff', '--no-renames', '--name-only', baseSha, startTree], { encoding: 'utf8', windowsHide: true, maxBuffer: 64 << 20 }).split(/\r?\n/).filter(Boolean) : changedFiles(ROOT, base);
    if (incremental) { const un = workTree(ROOT).untracked; if (un.length) console.log(`note: ${un.length} untracked file(s) are not in the scope (git add them to test them): ${un.slice(0, 5).join(', ')}${un.length > 5 ? ', ...' : ''}`); }
    const pick = new Set(selectChanged(sel, ch, src, CORE, scans));
    if (values.failed) {   // docs/1011 rule 52: the checks that failed in this worktree's last stamp, plus what changed; the stamp is partial
      const lf = prevFailed = lastFailed(sharedDir(ROOT), ROOT.replaceAll('\\', '/').split('/').pop()!);
      console.log(lf ? `--failed: ${lf.names.length} failed in the last stamp of this worktree (${lf.stamp})${lf.names.length ? ': ' + lf.names.join(', ') : ''}` : '--failed: no earlier stamp for this worktree, running --changed only');
      for (const n of lf?.names ?? []) if (sel.includes(n)) pick.add(n);
    }
    console.log(`--${values.failed ? 'failed' : 'changed'} vs ${base}: ${ch.length} changed files -> ${pick.size} of ${sel.length} scripts`);
    sel = sel.filter(f => pick.has(f));
    scopeInfo = { baseSha, baseRef: base, reason: scope.reason, changedFiles: ch.length, selected: sel.length, total: files.length, checks: [...sel] };
    console.log(`base: ${base}${values.base ? ' (--base)' : process.env.TS3_SELFTEST_BASE ? ' (TS3_SELFTEST_BASE)' : ' (nearest of master / main / fold/*)'}`);
    console.log(`scope: ${incremental ? 'incremental' : 'changed+failed'}, ${scope.reason}; base ${base} merge-base ${baseSha.slice(0, 10)}; ${sel.length} checks: ${sel.join(' ')}`);
  }
  const args = new Map(sel.map(f => [f, selfCheckArgs(f, readFileSync(join(ROOT, f), 'utf8'))]));
  const unlisted = sel.filter(f => !args.get(f) && !NO_SELF_CHECK[f]);
  if (values.list) {
    for (const f of sel) {
      const a = args.get(f), lo = LOCAL_ONLY[f];
      const what = a ? `self-check: node ${f} ${a.join(' ')}`.trimEnd() : NO_SELF_CHECK[f] ? `none (${NO_SELF_CHECK[f]})` : 'none (UNLISTED)';
      console.log(`${f.padEnd(48)} ${what}${lo ? `  [local-only: ${lo.why}]` : ''}`);
    }
    return;
  }

  // The run must end with a summary whatever stopped it (silent deaths 2026-12-11: no summary, exit 0 or 1). SIGHUP/SIGBREAK (console or
  // parent closed, Windows) were unhandled: node died with no line. The exit net prints and forces a non-zero code if the summary did not.
  const st = { done: false, ran: () => 0, want: 0 };
  for (const s of ['SIGINT', 'SIGTERM', 'SIGHUP', 'SIGBREAK'] as const) try { process.on(s, () => { console.log(`NO SUMMARY: run stopped by ${s} (${st.ran()} of ${st.want} checks ran)`); releaseAll(); for (const pid of RUNNING) killTree(pid); process.exit(130); }); } catch { /* signal not on this platform */ }
  process.on('exit', code => { releaseAll(); for (const pid of RUNNING) killTree(pid); if (!st.done) { console.log(`NO SUMMARY: run ended early (${st.ran()} of ${st.want} checks ran, exit ${code}); treating as FAIL`); if (!code) process.exitCode = 1; } });
  if (process.env.SELFTEST_ALL_DIE_MS) setTimeout(() => process.exit(0), Number(process.env.SELFTEST_ALL_DIE_MS)).unref();   // tests only: simulates a silent death
  if (!sel.length) { console.log('FAIL: 0 scripts selected (check --only / --changed); nothing ran'); st.done = true; process.exit(1); }
  // PURE = listed + not heavy + verified by the static clock scan (a violation is RED and the script runs as TIMING);
  // SLOW = listed + verified by the static scan with the timeout-only rule (a violation only costs speed: it runs as TIMING)
  const absent = [...Object.keys(ARGS), ...loadClasses(PURE_FILE).keys()].filter(k => INTERNAL.some(p => k.startsWith(p)) && !existsSync(join(ROOT, k)));
  if (absent.length) console.log(`selftest-all: SKIP ${[...new Set(absent)].join(', ')}: listed, but not in this tree (maintainer-only file, not published)`);
  const classes = loadClasses(PURE_FILE), trapOnly = loadTrapOnly(PURE_FILE), violated = new Map<string, string[]>(), slowBad = new Map<string, string[]>();
  for (const f of sel) {
    const c = classes.get(f);
    const only = (v: string[]) => trapOnly.has(f) ? trapOnlyViolations(v) : v;   // -TRAP lines: the runtime trap is the proof, static covers .cs
    if (c === 'PURE') { const v = only(pureViolations(ROOT, f)); if (v.length) violated.set(f, v); }
    if (c === 'SLOW') { const v = only(slowViolations(ROOT, f)); if (v.length) slowBad.set(f, v); }
  }
  // fail-fast (docs/1011 rule 47): a check in no class fails the run before anything else runs, with the class the static scan suggests
  const noClass = unclassified(sel.filter(f => args.get(f)), classes);
  if (noClass.length) {
    console.log(`FAIL ${noClass.length} self-check(s) in no class: add '<path> PURE|SLOW|TIMING' to tools/selftest-pure.txt (an unlisted check no longer defaults to TIMING); nothing ran`);
    for (const f of noClass) console.log(`  UNCLASSIFIED ${f}  suggest ${TIMEOUT_S[f] ? 'TIMING (TIMEOUT_S script)' : suggestClass(pureViolations(ROOT, f).length, slowViolations(ROOT, f).length)}`);
    st.done = true; process.exit(1);
  }
  const cls = (f: string) => values['no-pure'] ? 'TIMING' : classOf(f, classes, { heavy: !!TIMEOUT_S[f], pureBad: violated.has(f), slowBad: slowBad.has(f) });
  const isPure = (f: string) => cls(f) === 'PURE';
  for (const [f, v] of slowBad) console.log(`  SLOW claim not verified, runs as TIMING: ${f} (mark a timeout-only line '// selftest-slow-ok: <why>', or list it TIMING)\n${v.slice(0, 3).map(x => '      ' + x).join('\n')}`);
  let clockUse = violated.size;
  for (const [f, v] of violated) console.log(`  PURE VIOLATION ${f}: marked pure but uses the clock (add '// selftest-pure-ok: <reason>' on the line, or remove it from tools/selftest-pure.txt)\n${v.slice(0, 5).map(x => '      ' + x).join('\n')}`);
  const t1 = Date.now();
  const compileErr = await compileAll(sel, 4, COMPILE_S[0], true);
  // a compile check that did not finish is unknown, not a FAIL: its self-check still runs, the compile check runs again alone at the end
  const unknown = sel.filter((_, i) => compileErr[i] === COMPILE_UNKNOWN);
  const bad = sel.filter((_, i) => compileErr[i] && compileErr[i] !== COMPILE_UNKNOWN);
  console.log(`compile: ${sel.length - bad.length - unknown.length} ok, ${bad.length} failed${unknown.length ? `, ${unknown.length} not finished in ${COMPILE_S[0]} s (rechecked alone at the end): ${unknown.join(', ')}` : ''}`);
  for (const f of bad) console.log(`  COMPILE FAIL ${f}\n${tail(compileErr[sel.indexOf(f)], 8)}`);

  // lane runs defer TIMING checks (they wait for the measurement step); the stamp says so and lists them (selftest-lock.ts deferTiming)
  const deferred = deferT ? sel.filter(f => args.get(f) && cls(f) === 'TIMING') : [];
  if (deferred.length) console.log(`timing: deferred ${deferred.length} TIMING checks (lane run on ${branchNow}; folds, releases and timing queues need them: ${TIMING_CMD})`);
  // docs/1015 §11 scoped TIMING: a full set (no --carry/--changed/--failed/--only) that runs TIMING reruns only the TIMING checks the diff since
  // the nearest stamp with TIMING run reaches; the rest carry their PASS. --full-timing, no such stamp or a machinery diff: every TIMING check
  let tcarry: { from: string; carried: string[]; depth: number } | undefined;
  if (!deferT && !carry && !values['full-timing'] && !values.changed && !values.failed && !values.only?.length && startTree) {
    const timingAll = sel.filter(f => args.get(f) && cls(f) === 'TIMING');
    try {
      const anc = findCarryBase(ROOT, join(workTree(ROOT).main, 'probe-out', 'selftest'), true);
      const ch = anc ? execFileSync('git', ['-C', ROOT, 'diff', '--no-renames', '--name-only', anc.tree, startTree], { encoding: 'utf8', windowsHide: true, maxBuffer: 64 << 20 }).split(/\r?\n/).filter(Boolean) : [];
      const ix = treeIndex(ROOT);
      const t = timingCarry(timingAll, anc, ch, fs => carrySelect(fs, ch, src, f => { const p = planInputs(ROOT, f, ix); return { never: p.never, inputs: p.inputs.map(([q]) => q), traced: p.traced }; }, scans));
      if (t) tcarry = { ...t, depth: (anc!.stamp.carryDepth ?? 0) + 1 };
      console.log(t ? `timing: scoped, ${timingAll.length - t.carried.length} of ${timingAll.length} TIMING checks rerun, ${t.carried.length} carried from ${t.from.slice(0, 10)} (${ch.length} changed files; --full-timing runs all)`
        : `timing: full, all ${timingAll.length} TIMING checks (${anc ? 'the diff touches the selftest machinery' : 'no ancestor stamp with TIMING run'})`);
    } catch (e) { tcarry = undefined; console.log(`timing: full, all ${timingAll.length} TIMING checks (scope failed: ${(e as Error).message.split('\n')[0]})`); }
  }
  const checks = sel.filter(f => args.get(f) && !deferred.includes(f) && !tcarry?.carried.includes(f));
  const notPass: string[] = []; // named again in the summary, so a FAIL is never only in the middle of the log
  const counts: Record<string, number> = { PASS: 0, FAIL: 0, TIMEOUT: 0, SKIP: 0 };
  st.want = checks.length; st.ran = () => counts.PASS + counts.FAIL + counts.TIMEOUT + counts.SKIP;
  // the heavy checks (TIMEOUT_S: cl / csc builds, timing toys) run one at a time in their own lane beside 3 light workers:
  // all 4 in one pool let both overlap each other and 2 more checks, and under load deadrefs passed 180 s (TIMEOUT) and the
  // rewind toy build passed its 200 s (2026-11-27 / 11-28, on a machine with a game job running)
  const retries: string[] = [], margins: string[] = [];
  let retrying = false;
  const check = async (f: string) => {
    const a = args.get(f)!, lo = LOCAL_ONLY[f];
    const skip = lo && (values.ci ? `local-only: ${lo.why}` : lo.needs && !existsSync(join(ROOT, lo.needs)) ? `local-only, no ${lo.needs}` : '');
    if (skip) { counts.SKIP++; console.log(`  SKIP    ${f} (${skip})`); return; }
    if (bad.includes(f)) { counts.FAIL++; notPass.push(`FAIL ${f}`); console.log(`  FAIL    ${f} (does not compile)`); return; }
    const pure = isPure(f), trapped = isTrapped(pure, trapOnly.has(f), cls(f));
    const limitS = Number(process.env.SELFTEST_TIMEOUT_S) || (TIMEOUT_S[f] ?? 120);   // env: tests only
    const r = await run([join(ROOT, f), ...a], limitS, { low: pure, trap: trapped, scan: CORE.includes(f) ? undefined : { script: f, globs: scans(f) } });
    const clock = trapped ? /^SELFTEST-CLOCK: .*$/m.exec(r.out)?.[0] : undefined;
    if (clock) { clockUse++; counts.FAIL++; notPass.push(`FAIL ${f}`); console.log(`  FAIL    ${f} (${clock})`); return; }
    // console.assert only prints: count its message as a failure
    const st = verdict(r.timedOut, retrying, r.code, r.out);
    if (st === 'RETRY') { retries.push(f); console.log(`  RETRY   ${f} timed out at ${limitS} s; reruns once alone at the end`); return; }
    counts[st]++; if (st !== 'PASS') notPass.push(`${st} ${f}`);
    if (st === 'PASS' && overMargin(r.ms, limitS)) margins.push(`${f} ${(r.ms / 1000).toFixed(1)} s of ${limitS} s${retrying ? ' (alone)' : ''}`);
    console.log(`  ${st.padEnd(7)} ${f} ${a.join(' ')} (${(r.ms / 1000).toFixed(1)} s)${retrying ? ' [retry alone]' : ''}`);
    if (st !== 'PASS') console.log(tail(r.out));
  };
  const heavy = (f: string) => !!TIMEOUT_S[f];
  const lockOpts = mkLockOpts(ROOT, values['lock-timeout'] as string | undefined, process.env);
  const tPure = Date.now(); let pureS = 0;
  const slowN = Math.max(1, Math.floor(availableParallelism() / 4));
  try {
    await runPhases({ files: checks, classOf: cls, check, heavy, lock: lockOpts, slowN, noLock: !!values['no-lock'],
      runPure: async fs => { await pool(fs, Math.max(1, Math.floor(availableParallelism() / 2)), check); pureS = Math.round((Date.now() - tPure) / 1000); } });
    if (retries.length) {   // alone = one at a time under the exclusive TIMING lock (other runs' TIMING checks wait)
      console.log(`retry alone: ${retries.length} check(s) that timed out under load: ${retries.join(', ')}`);
      retrying = true;
      await runPhases({ files: [...retries], classOf: () => 'TIMING' as const, check, heavy: () => true, lock: lockOpts, slowN, noLock: !!values['no-lock'], runPure: async () => {} });
    }
    if (unknown.length) await runPhases({ files: unknown, classOf: () => 'TIMING' as const, heavy: () => true, lock: lockOpts, slowN, noLock: !!values['no-lock'], runPure: async () => {},
      check: async f => {
        const [e] = await compileAll([f], 1, COMPILE_S[1], false);
        console.log(e ? `  COMPILE FAIL ${f} [recheck alone, limit ${COMPILE_S[1]} s]\n${tail(e, 8)}` : `  compile ok ${f} [recheck alone]`);
        // mutant: ["unfinished recheck passes", "if (e) { bad.push(f);", "if (e && e !== COMPILE_UNKNOWN) { bad.push(f);"]
        if (e) { bad.push(f); notPass.push(`COMPILE FAIL ${f}: ${e.split('\n').find(l => /Error/.test(l)) ?? e.split('\n')[0]}`); }
      } });
  } catch (e) {
    console.log(lockFail(e) ?? `FAIL run aborted: ${(e as Error)?.stack?.split('\n').slice(0, 4).join(' | ') ?? e}`);
    console.log(`self-checks so far: ${counts.PASS} PASS, ${counts.FAIL} FAIL, ${counts.TIMEOUT} TIMEOUT, ${checks.length - st.ran()} did not run (run stopped, no stamp)`);
    st.done = true;
    for (const pid of RUNNING) killTree(pid);
    process.exit(1);   // the 'exit' handler releases our lock, slots and tickets
  }
  const nPure = checks.filter(isPure).length, nSlow = checks.filter(f => cls(f) === 'SLOW').length;
  console.log(`phases: ${nPure} PURE (no lock, ${pureS} s), ${nSlow} SLOW (${slowN} slots per machine), ${checks.length - nPure - nSlow} TIMING (exclusive lock per check)${deferred.length ? `, ${deferred.length} TIMING deferred` : ''}`);
  const none = sel.filter(f => NO_SELF_CHECK[f]);
  console.log(`self-checks: ${counts.PASS} PASS, ${counts.FAIL} FAIL, ${counts.TIMEOUT} TIMEOUT, ${counts.SKIP} SKIP`);
  // a check that did not run is a FAIL, never a silent pass (SKIP only for listed local-only checks)
  const notRun = checks.length - st.ran();
  if (notRun > 0) { console.log(`  NOT RUN ${notRun} of ${checks.length} checks did not run`); counts.FAIL += notRun; }
  st.done = true;
  for (const l of notPass.sort()) console.log(`  NOT PASS ${l}`);
  if (retries.length) console.log(`retried alone: ${retries.length} (${retries.map(f => `${f} ${notPass.some(l => l.endsWith(' ' + f)) ? 'NOT PASS' : 'PASS'}`).join(', ')})`);
  for (const m of margins) console.log(`  MARGIN  ${m} (over ${MARGIN * 100}% of its limit: raise TIMEOUT_S or make it faster)`);
  console.log(`without self-check: ${none.length} listed in NO_SELF_CHECK${unlisted.length ? `, ${unlisted.length} UNLISTED (add a self-check or a NO_SELF_CHECK entry):` : ''}`);
  for (const f of unlisted) console.log(`  UNLISTED ${f}`);
  console.log(`total ${((Date.now() - t0) / 1000).toFixed(1)} s (own run ${((Date.now() - t1) / 1000).toFixed(1)} s)`);
  try {
    const git = (...a: string[]) => execFileSync('git', ['-C', ROOT, ...a], { windowsHide: true, encoding: 'utf8' }).trim();
    writeStamp(sharedDir(ROOT), { sha: git('rev-parse', 'HEAD'), branch: git('rev-parse', '--abbrev-ref', 'HEAD'), worktree: ROOT.replaceAll('\\', '/').split('/').pop()!, mode: values.changed || values.failed ? 'changed' : values.only?.length ? 'only' : carry ? 'carried' : 'full', ...(incremental ? { scope: 'incremental' as const, baseSha: scopeInfo?.baseSha } : {}), carriedFrom: carry?.from, base: values.changed || values.failed ? base : undefined, dirty: git('status', '--porcelain', '--untracked-files=no') !== '', ci: !!values.ci, pass: counts.PASS, fail: counts.FAIL + bad.length, timeout: counts.TIMEOUT, skip: counts.SKIP, failed: notPass, durationS: Math.round((Date.now() - t1) / 1000), pureViolations: clockUse, pureN: nPure, slowN: nSlow, timingN: checks.length - nPure - nSlow, timing: deferred.length ? 'deferred' : 'run', deferred, at: new Date().toISOString(), selected: sel.length });
  } catch { /* no git: no stamp */ }
  // a carried stamp counts the carried checks as PASS (each passed on the ancestor tree, none can see the diff) and lists the reruns
  const carriedArgs = carry ? carry.carried.filter(f => selfCheckArgs(f, readFileSync(join(ROOT, f), 'utf8'))) : [];
  const carried = carriedArgs.filter(f => !(deferT && cls(f) === 'TIMING')).length;
  // a carry on a lane defers TIMING for the carried checks too (a deferred ancestor never ran them)
  const deferredAll = carry && deferT ? [...deferred, ...carriedArgs.filter(f => cls(f) === 'TIMING')].sort() : deferred;
  stampResult(startTree, values.failed ? { checks, prev: prevFailed } : undefined, { failed: notPass, pass: counts.PASS + carried + (tcarry?.carried.length ?? 0), fail: counts.FAIL + bad.length, timeout: counts.TIMEOUT, unlisted: unlisted.length, partial: carry ? values.ci === true : isPartial(values, sel.length, files.length),
    ...(incremental && scopeInfo ? { scope: 'incremental', baseSha: scopeInfo.baseSha, baseRef: scopeInfo.baseRef, scopeReason: scopeInfo.reason, changedN: scopeInfo.changedFiles, selectedN: scopeInfo.selected, totalN: scopeInfo.total, checks: scopeInfo.checks } : {}),
    ...(carry ? { carriedFrom: carry.from, carriedTree: carry.tree, carryDepth: carry.depth, carried, rerun: sel, changedFiles: carry.changed } : {}), ...(tcarry ? { timingCarriedFrom: tcarry.from, timingCarried: tcarry.carried, carryDepth: tcarry.depth } : {}), pureViolations: clockUse, pure: nPure, slow: nSlow, timingN: checks.length - nPure - nSlow, timing: deferredAll.length ? 'deferred' : 'run', deferred: deferredAll });
  if (bad.length || counts.FAIL || counts.TIMEOUT || unlisted.length || clockUse) process.exit(1);
}

// tools/harness/gate-check.ts reads probe-out/selftest/<tree sha>.json in the main checkout: the tree of the working copy (tracked + staged,
// selftest-lock.ts workTree; untracked files are listed, not hashed), so the stamp still matches after the agent commits exactly this content. Best effort: never fails the run.
// a partial run (--only, --changed, --failed, --ci: run-mutants runs --only) writes its own record, never the tree's gate stamp: it
// overwrote a full --timing stamp of the same tree and forced a third full run (2026-12-12)
// mutant: ["partial overwrites the full stamp", "partial ? `${tree}.partial.json`", "partial ? `${tree}.json`"]
export const stampFile = (tree: string, partial: boolean) => partial ? `${tree}.partial.json` : `${tree}.json`;
// a --carry run never replaces a fresh green full stamp of the same tree (the master gate needs the fresh one): it writes <tree>.carried.json
// mutant: ["carry overwrites a fresh stamp", "r.carriedFrom && old && !old.carriedFrom", "false && old"]
// an incremental run (selftest-all default, 2026-12-18) writes <tree>.incremental.json: lane gates accept it, fold / master / release gates never read it
// mutant: ["incremental overwrites the full stamp", "r.scope === 'incremental' ? `${tree}.incremental.json` : ", ""]
export const stampName = (tree: string, r: Record<string, unknown>, old?: Record<string, unknown>) =>
  r.scope === 'incremental' ? `${tree}.incremental.json` : !r.partial && r.carriedFrom && old && !old.carriedFrom && !old.partial && !old.fail && !old.timeout ? `${tree}.carried.json` : stampFile(tree, !!r.partial);
// a clean --failed rerun on the same commit supersedes the tree stamp (full or incremental) whose failed / timed-out ids it all reran (2026-12-21:
// lights11 --failed 208/0/0 left the incremental TIMEOUT stamp, the gate kept failing). Ids: the stamp's own failed list, else the commit stamp of the same head.
// mutant: ["partial rerun supersedes", "ids.every(n => ran.includes(n))", "ids.some(n => ran.includes(n))"]
// mutant: ["unclean rerun supersedes", "r.fail || r.timeout || r.unlisted || r.pureViolations) return undefined", "r.fail) return undefined"]
export function supersede(old: Record<string, any> | undefined, r: Record<string, any>, ran: string[], head: string, prev?: { names: string[]; stamp: string }) {
  if (!old || !(old.fail || old.timeout) || old.head !== head || r.fail || r.timeout || r.unlisted || r.pureViolations) return undefined;
  const ids: string[] | undefined = Array.isArray(old.failed) ? old.failed.map((x: string) => x.replace(/^\w+ /, '')) : prev?.stamp === `${head}.json` ? prev.names : undefined;
  if (!ids?.length || !ids.every(n => ran.includes(n))) return undefined;
  return { ...old, pass: (old.pass ?? 0) + ids.length, fail: 0, timeout: 0, failed: [], supersededBy: { at: new Date().toISOString(), rerun: ids } };
}
function stampResult(startTree: string, rerun: { checks: string[]; prev?: { names: string[]; stamp: string } } | undefined, r: Record<string, unknown>) {
  try {
    const { tree, main, untracked } = workTree(ROOT);
    if (treeMoved(startTree, tree)) {
      const ch = execFileSync('git', ['-C', ROOT, 'diff', '--no-renames', '--name-only', startTree, tree], { encoding: 'utf8', windowsHide: true }).split(/\r?\n/).filter(Boolean);
      console.log(`selftest stamp VOID: tree changed mid-run (${startTree.slice(0, 10)} -> ${tree.slice(0, 10)}, ${ch.length} files: ${ch.slice(0, 10).join(', ')}${ch.length > 10 ? ', ...' : ''}); rerun on the final content`);
      return;
    }
    r = { ...r, untracked: untracked.length ? untracked.slice(0, 50) : undefined };
    mkdirSync(join(main, 'probe-out', 'selftest'), { recursive: true });
    const sd = join(main, 'probe-out', 'selftest'); let old: Record<string, unknown> | undefined; try { old = JSON.parse(readFileSync(join(sd, `${tree}.json`), 'utf8')); } catch { /* none */ }
    const head = execFileSync('git', ['-C', ROOT, 'rev-parse', 'HEAD'], { encoding: 'utf8', windowsHide: true }).trim();
    writeFileSync(join(sd, stampName(tree, r, old)), JSON.stringify({ ...r, tree, head, at: new Date().toISOString() }));
    if (rerun) for (const n of [`${tree}.json`, `${tree}.incremental.json`]) {
      let o: Record<string, unknown> | undefined; try { o = JSON.parse(readFileSync(join(sd, n), 'utf8')); } catch { continue; }
      const s = supersede(o, r, rerun.checks, head, rerun.prev);
      if (s) { writeFileSync(join(sd, n), JSON.stringify(s)); console.log(`selftest stamp ${n.slice(0, 10)}...${n.slice(40)}: superseded by this clean --failed rerun (${(s.supersededBy as { rerun: string[] }).rerun.length} ids)`); }
    }
  } catch (e) { console.log(`selftest stamp not written: ${(e as Error).message.split('\n')[0]}`); }
}

await main();
