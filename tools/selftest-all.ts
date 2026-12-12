// Compile check + self-check of every tool script, so scripts do not regress (CONTRIBUTING.md "Tool scripts").
//   node tools/selftest-all.ts                 everything (local-only checks run when their data is there)
//   node tools/selftest-all.ts --ci            skip LOCAL_ONLY self-checks (printed as local-only), as CI does
//   node tools/selftest-all.ts --only '<glob>'  only matching paths (repo-relative, e.g. 'tools/harness/*.ts'); repeatable
//   node tools/selftest-all.ts --list          print each script's self-check (args, local-only, none) and exit
//   node tools/selftest-all.ts --self-check    check this runner's own helpers and lists
//   node tools/selftest-all.ts --changed --base <ref>  only the core set + self-checks whose script or sources/targets changed vs <ref> (default master); full run stays the default for merges/folds
//   --no-lock                                   do not take the machine-wide lock (CI); --lock-timeout <min>  wait for it at most N min (default 60)
// Real runs take the machine-wide lock (tools/selftest-lock.ts) so parallel lanes queue instead of flaking each other; each run
// writes a result stamp <main checkout>/probe-out/selftest/<sha>.json.
// Compile check, no script code runs: .js/.mjs/.cjs = `node --check <file>`. .ts/.mts/.cts = node:module
// stripTypeScriptTypes (full TS parse; rejects syntax Node cannot strip, such as enum) then `node --check` on the stripped
// text in a temp .mjs (.cjs for .cts, or when the module parse fails). Plain `node --check x.ts` is not used: on Node 24 it
// passes ESM-looking .ts files without parsing them (a broken file exits 0) and rejects CJS-looking ones on any type.
// Self-checks: ARGS below, else tools/selftest/*/run.ts with no args, else the script's own `--self-check` / `--self-test`
// (found by its parseArgs or argv literal); 4 in parallel (the TIMEOUT_S ones in a lane of their own), 60 s each unless TIMEOUT_S says more. A check FAILs on a non-zero
// exit or a console.assert failure. Exit 1 on a compile error, FAIL, TIMEOUT, or a script with neither a self-check nor a
// NO_SELF_CHECK entry.
import { spawn } from 'node:child_process';
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { tmpdir } from 'node:os';
import { join, matchesGlob, relative, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { execFileSync } from 'node:child_process';
import { acquireLock, changedFiles, selectChanged, sharedDir, writeStamp } from './selftest-lock.ts';

process.removeAllListeners('warning'); // stripTypeScriptTypes is experimental: its warning is noise here
const ROOT = resolve(import.meta.dirname, '..');
const SCAN = ['tools', 'mods', '.claude/hooks'];
const EXT = /\.(ts|mts|cts|js|mjs|cjs)$/;
const SKIP_DIRS = new Set(['node_modules', 'bin', 'obj', 'build', 'out']);

// Self-checks not started with --self-check / --self-test: the args that run them.
const ARGS: Record<string, string[]> = {
  '.claude/hooks/orchestrator-guard.ts': ['--self-check'],
  'tools/local-re/run.ts': ['--selftest'],
  'tools/local-re/coverage.ts': ['--selftest'],
  'tools/local-re/score.ts': ['--selftest'],
  'tools/check-docs-code.ts': [],              // own self-check first, then scans docs/
  'tools/check-log-paths.ts': [],              // own self-check first, then scans native/ts3native Log() lines for raw paths
  'tools/dbpf.ts': [],
  'tools/github/create-issues.ts': ['--dry-run'], // validates labels/milestones/issues.json, no gh call
  'tools/harness/fixes-require.ts': [],
  'tools/harness/hitch-tasks.ts': [],
  'tools/harness/machine-load.ts': [],         // samples the machine for 15 s (5 s gives no sample)
  'tools/harness/repro-loop.ts': [],           // also validates every loop in repros.json
  'tools/harness/session-reuse.ts': [],
  'tools/harness/story-census.ts': [],
  'tools/harness/story-day.ts': [],
  'tools/harness/story-fuzzer.ts': [],
  'tools/harness/stuck-rule.ts': [],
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
  'tools/binder-bodies.ts': { why: 'game script assemblies', needs: 'game-copy/assemblies/mscorlib.dll' },
  'tools/offload-override-scan.ts': { why: 'game script assemblies', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/mod-method-diff.ts': { why: 'game script assemblies', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/selftest/eabugs500/run.ts': CSC,
  'tools/offload3-closure.ts': { why: 'managed call graph index', needs: 'game-copy/analysis/callgraph/index.json' },
  'tools/uselist-writers.ts': { why: 'managed call graph index', needs: 'game-copy/analysis/callgraph/index.json' },
  'tools/selftest/autlive/run.ts': CSC,
  'tools/selftest/career2/run.ts': CSC,
  'tools/selftest/kitbench/run.ts': { why: 'Windows .NET Framework csc + Windows PowerShell (kit benchmark runner)' },
  'tools/selftest/boatroamcap/run.ts': CSC,
  'tools/selftest/doorshare/run.ts': CSC,
  'tools/selftest/houseboatgangwayrescue/run.ts': CSC,
  'tools/selftest/houseboatlegmemo/run.ts': CSC,
  'tools/selftest/householdtoo/run.ts': CSC,
  'tools/selftest/hhaudit/run.ts': CSC,
  'tools/selftest/instprobe/run.ts': CSC,
  'tools/selftest/farsim/run.ts': CSC,
  'tools/selftest/autoffload/run.ts': CSC,
'tools/selftest/autshadow/run.ts': CSC,
  'tools/selftest/doormirror/run.ts': CSC,
  'tools/selftest/fireleftover/run.ts': CSC,
  'tools/selftest/aptjobtargets/run.ts': CSC,
  'tools/selftest/firedoorkeep/run.ts': CSC,
  'tools/selftest/horseshoesolo/run.ts': CSC,
  'tools/selftest/dishpilecap/run.ts': CSC,
  'tools/selftest/npcstallend/run.ts': CSC,
  'tools/selftest/npcloopexit/run.ts': CSC,
  'tools/selftest/objfailmemo/run.ts': CSC,
  'tools/selftest/strandrefail/run.ts': CSC,
  'tools/selftest/tendskip/run.ts': CSC,
  'tools/selftest/kids/run.ts': CSC,
  'tools/selftest/waitbound/run.ts': CSC,
  'tools/selftest/groupwait/run.ts': CSC,
  'tools/selftest/watchwaitdead/run.ts': CSC,
  'tools/selftest/invbuffsweep/run.ts': CSC,
  'tools/selftest/exitclip/run.ts': CSC,
  'tools/selftest/owelevidle/run.ts': CSC,
  'tools/selftest/owidlehome/run.ts': CSC,
  'tools/selftest/situwatch/run.ts': CSC,
  'tools/selftest/contribfix1210/run.ts': CSC,
  'tools/selftest/ownbugs/run.ts': CSC,
  'tools/selftest/perfjobmissedlistener/run.ts': CSC,
  'tools/selftest/paparazzicooldown/run.ts': CSC,
  'tools/selftest/identityserial/run.ts': CSC,
  'tools/selftest/workoutexit/run.ts': CSC,
  'tools/selftest/boatroutenull/run.ts': CSC,
  'tools/selftest/houseboatnodest/run.ts': CSC,
  'tools/selftest/dancejigfail/run.ts': CSC,
  'tools/selftest/papaoutside/run.ts': CSC,
  'tools/selftest/celebrityfans/run.ts': CSC,
  'tools/selftest/picnicexit/run.ts': CSC,
  'tools/selftest/poolfailmemo/run.ts': CSC,
  'tools/selftest/shuffleboardnpccap/run.ts': CSC,
  'tools/selftest/sibhits/run.ts': CSC,
  'tools/selftest/socialunlinkend/run.ts': CSC,
  'tools/selftest/trashoutsidefallback/run.ts': CSC,
  'tools/selftest/burglarapt/run.ts': CSC,
  'tools/selftest/firenre/run.ts': CSC,
  'tools/selftest/firecount/run.ts': CSC,
  'tools/selftest/fireclip/run.ts': CSC,
  'tools/selftest/blanktns/run.ts': CSC,
  'tools/selftest/easpread/run.ts': CSC,
  'tools/selftest/errortrapspread/run.ts': CSC,
  'tools/selftest/switchcache/run.ts': CSC,
  'tools/selftest/eventcost/run.ts': CSC,
  'tools/selftest/routerelax/run.ts': CSC,
  'tools/selftest/fglfamily/run.ts': CSC,
  'tools/selftest/casdefaultskin/run.ts': CSC,
  'tools/selftest/casoccultlog/run.ts': CSC,
  'tools/selftest/caspropagateextra/run.ts': CSC,
  'tools/selftest/caspropagateoutfits/run.ts': CSC,
  'tools/selftest/castintreset/run.ts': CSC,
  'tools/selftest/elevatorlightrig/run.ts': CSC,
  'tools/selftest/elevhold/run.ts': CSC,
  'tools/selftest/lotgameplay/run.ts': CSC,
  'tools/selftest/frontdoornull/run.ts': CSC,
  'tools/selftest/intolotcache/run.ts': CSC,
  'tools/selftest/optionsnoopapply/run.ts': CSC,
  'tools/selftest/algosweep/run.ts': CSC,
  'tools/selftest/nearestlot/run.ts': CSC,
  'tools/selftest/stuttersweep/run.ts': CSC,
  'tools/selftest/farthestpick/run.ts': CSC,
  'tools/selftest/focusrules/run.ts': CSC,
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
  'tools/selftest/dcafterset/run.ts': CSC,  // combo-1211: the branch added the csc self-check without its LOCAL_ONLY row
  'tools/selftest/routeufoskip/run.ts': CSC,  // combo-1211: as dcafterset
  'tools/selftest/dancefloorlistdiag/run.ts': CSC,
  'tools/selftest/autlocalprobe/run.ts': CSC,
  'tools/selftest/autshadowlocal/run.ts': CSC,
  'tools/selftest/npcdriverpool/run.ts': CSC,
  'tools/selftest/npcpop/run.ts': CSC,
  'tools/selftest/bookcarry/run.ts': CSC,
  'tools/selftest/bookhand/run.ts': CSC,
  'tools/selftest/boxstallwait/run.ts': CSC,
  'tools/selftest/weddingcleanup/run.ts': CSC,
  'tools/selftest/actdelay/run.ts': CSC,
  'tools/selftest/modsubclass/run.ts': CSC,
  'tools/selftest/ageupabort/run.ts': CSC,
  'tools/selftest/cloudedcensus/run.ts': CSC,
  'tools/selftest/cloudedworldtypes/run.ts': CSC,
  'tools/selftest/cloudedtimestatue/run.ts': CSC,
  'tools/selftest/rhlive/run.ts': CSC,
  'tools/selftest/rhquery/run.ts': CSC,
  'tools/selftest/maptag/run.ts': CSC,
  'tools/selftest/rhhousehold/run.ts': CSC,
  'tools/selftest/unloaddesim/run.ts': CSC,
  'tools/selftest/cloudedhouseboats/run.ts': CSC,
  'tools/selftest/cloudedidentity/run.ts': CSC,
  'tools/selftest/recloud/run.ts': CSC,
  'tools/selftest/savecomplete/run.ts': CSC,
  'tools/selftest/boatgetoutdiag/run.ts': CSC,
  'tools/selftest/reftable/run.ts': { why: 'Windows csc + game ScriptCore.dll', needs: 'game-copy/assemblies/ScriptCore.dll' },
  'tools/selftest/replandefer/run.ts': CSC,
  'tools/selftest/spawncap/run.ts': CSC,
  'tools/selftest/routesrc/run.ts': CSC,
  'tools/selftest/savercount/run.ts': CSC,
  'tools/selftest/screenfit/run.ts': CSC,
  'tools/selftest/seasonimposter/run.ts': CSC,
  'tools/selftest/compaction/run.ts': CSC,
  'tools/selftest/deadrefs/run.ts': CSC,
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
  'tools/selftest/linestale/run.ts': CSC,
  'tools/selftest/uniformbackup/run.ts': CSC,
  'tools/selftest/convturn/run.ts': CSC,
  'tools/selftest/savecleanup/run.ts': CSC,
  'tools/selftest/slicequeue/run.ts': CSC,
  'tools/selftest/menumaven/run.ts': CSC,
  'tools/selftest/minihomelot/run.ts': CSC,
  'tools/selftest/envlistexact/run.ts': CSC,
  'tools/selftest/epcareer/run.ts': CSC,
  'tools/selftest/compatresolve/run.ts': CSC,
  'tools/selftest/typecache/run.ts': CSC,
  'tools/selftest/unseen/run.ts': CSC,
  'tools/selftest/unseenparkidle/run.ts': CSC,
  'tools/selftest/seenlotdirector/run.ts': CSC,
  'tools/selftest/doorgenholdswap/run.ts': CSC,
  'tools/selftest/unseenfb/run.ts': CSC,
  'tools/selftest/unseentraffic/run.ts': CSC,
  'tools/selftest/venuememo/run.ts': CSC,
  'tools/selftest/wakepark/run.ts': CSC,
  'tools/selftest/standwait/run.ts': CSC,
  'tools/selftest/standwaitlocked/run.ts': CSC,
  'tools/selftest/standwaitdead/run.ts': CSC,
  'tools/selftest/standwaitlane/run.ts': CSC,
  'tools/selftest/laneidle/run.ts': CSC,
  'tools/selftest/laneplanclip/run.ts': CSC,
  'tools/selftest/doorstopstep/run.ts': CSC,
  'tools/selftest/laneholderpush/run.ts': CSC,
  'tools/selftest/rhentryseen/run.ts': CSC,
  'tools/selftest/strandlog/run.ts': CSC,
  'tools/selftest/camsafe/run.ts': CSC,
  'tools/selftest/alibiwalk/run.ts': CSC,
  'tools/selftest/termlenguard/run.ts': CSC,
  'tools/selftest/stab1205/run.ts': CSC,
  'tools/selftest/cartrip/run.ts': CSC,
  'tools/selftest/elevskip/run.ts': CSC,
  'tools/selftest/elevparked/run.ts': CSC,
  'tools/selftest/poolshare/run.ts': CSC,
  'tools/selftest/portalask/run.ts': CSC,
  'tools/selftest/standwaitsocial/run.ts': CSC,
  'tools/selftest/standwaitnodest/run.ts': CSC,
  'tools/selftest/cribwait/run.ts': CSC,
  'tools/selftest/slotwait/run.ts': CSC,
  'tools/selftest/reactoverlay/run.ts': CSC,
  'tools/selftest/sharelanes/run.ts': CSC,
  'tools/selftest/stairflow/run.ts': CSC,
  'tools/selftest/sprinklerbasement/run.ts': CSC,
  'tools/selftest/stairstop/run.ts': CSC,
  'tools/selftest/ladderkeep/run.ts': CSC,
  'tools/selftest/stairchain/run.ts': CSC,
  'tools/selftest/blockeduse/run.ts': CSC,
  'tools/selftest/makebedboth/run.ts': CSC,
  'tools/selftest/bunkmakebed/run.ts': CSC,
  'tools/selftest/clipwait/run.ts': CSC,
  'tools/selftest/petrelax/run.ts': CSC,
  'tools/selftest/reachuse/run.ts': CSC,
  'tools/selftest/reachassist/run.ts': CSC,
  'tools/selftest/clipanim/run.ts': CSC,
  'tools/selftest/objshare/run.ts': CSC,
  'tools/selftest/fridgeshare/run.ts': CSC,
  'tools/selftest/woohoosnap/run.ts': CSC,
  'tools/selftest/slotretry/run.ts': CSC,
  'tools/selftest/queuewake/run.ts': CSC,
  'tools/selftest/autqueue/run.ts': CSC,
  'tools/selftest/partnerpull/run.ts': CSC,
  'tools/selftest/hourly/run.ts': CSC,
  'tools/selftest/alarmquit/run.ts': CSC,
  'tools/selftest/privacyshoo/run.ts': CSC,
  'tools/selftest/readwalk/run.ts': CSC,
  'tools/selftest/sinkfree/run.ts': CSC,
  'tools/selftest/showershare/run.ts': CSC,
  'tools/selftest/viewlenient/run.ts': CSC,
  'tools/selftest/socialreach/run.ts': CSC,
  'tools/selftest/unstuck/run.ts': CSC,
  'tools/selftest/lanewaitspot/run.ts': CSC,
  'tools/selftest/smooth2/run.ts': CSC,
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
  'tools/selftest/nextplan/run.ts': CSC,
  'tools/selftest/hhshared/run.ts': CSC,
  'tools/selftest/unseenskipmeet/run.ts': CSC,
  'tools/selftest/unseenskipwalk/run.ts': CSC,
  'tools/selftest/slotsealmemo/run.ts': CSC,
  'tools/selftest/nearportalclip/run.ts': CSC,
  'tools/selftest/unseenlotobj/run.ts': CSC,
  'tools/selftest/basementsweep/run.ts': CSC,
  'tools/selftest/sib1205/run.ts': CSC,
  'tools/selftest/oldsib1205/run.ts': CSC,
  'tools/selftest/emptypick2/run.ts': CSC,
  'tools/selftest/sib3fix1205/run.ts': CSC,
  'tools/selftest/alarmsib1205/run.ts': CSC,
  'tools/selftest/rworld/run.ts': CSC,
};

// No self-check, on purpose (the gap stays visible here). A new script needs a self-check or an entry with its reason.
const LIVE = 'drives the live game through the probe; nothing to check offline';
const ONE_OFF = 'one-off generator of a docs/data table from local game files (game-copy)';
const FRIDA = 'Frida script inside the live game';
const MTS_EXT = 'Chrome extension script (chrome.* APIs); its parsers run in tools/mts-helper/cli/mts.ts --self-check, its rules in tools/mts-helper/build.ts --self-check';
// Paths kept out of the public repo by .gitattributes export-ignore (maintainer-only tools).
const INTERNAL = ['tools/mts-helper/'];
const NO_SELF_CHECK: Record<string, string> = {
  'tools/local-re/validate.ts': 'library; run.ts --selftest exercises it',
  'tools/local-re/prep.ts': 'one-off pilot data prep (docs/871); needs game copy + packets',
  'tools/local-re/buildB.ts': 'one-off pilot arm B builder (docs/871); needs graph.json from Ghidra',
  'tools/selftest/csc-shim.ts': 'library imported by the C# self-check runners (they exercise it); no entry point',
  'tools/probe/ep-gate-probe.js': 'Frida script injected into the game; no self-check possible',
  'tools/imposter-count.ts': 'read-only report over the installed game .world files (docs/382); needs the game install',
  'tools/ai-usage.ts': 'appends the local Claude usage file to docs/ai-usage.md; no logic to test',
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
  'tools/harness/build-agent.ts': 'builder: Windows csc against the game DLLs',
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
  'tools/internal-calls-map.ts': 'needs TS3W.exe; asserts the Route_Plan address on every run',
  'tools/mono-host-ics.ts': ONE_OFF,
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
  'tools/harness/rewind-smoke.ts': 300, // two cl builds + ~25 toy processes (its own build.cmd spawn stops at 280 s)
  // each of these 3 parses the 37 MB call-graph index (~25-30 s alone, over 60 s with a game and agents on the machine), so they run in the heavy lane, one at a time
  'tools/offload3-closure.ts': 180,
  'tools/autonomy-tier2.ts': 180,
  'tools/tier2-blockers.ts': 180,
  'tools/harness/cleanup.ts': 180, // ~16 s alone: temp git repos and worktrees, 61 s under load
  'tools/worktree-clean.ts': 120, // ~5 s alone: temp repo + junctions
  'tools/harness/propagate.ts': 240, // temp git repos: 73 s alone with chains running
  'tools/selftest/cloudedcensus/run.ts': 240, // csc build + 69 mutations: 76 s alone with chains running
  'tools/selftest/deadrefs/run.ts': 360, // csc of DeadRefs + the LC-5..7 cores: ~50 s alone, over 60 s with 4 in parallel
};

// args that run the self-check, or undefined when the script has none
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
const CHILD_ENV: NodeJS.ProcessEnv = { ...process.env, NODE_NO_WARNINGS: '1' };
for (const k of Object.keys(CHILD_ENV)) if (/^(TS3_(EXE|LAUNCH|MACHINE|BIN)|PSModulePath)$/i.test(k)) delete CHILD_ENV[k];
function run(args: string[], timeoutS: number): Promise<Res> {
  return new Promise(res => {
    const t0 = Date.now();
    const c = spawn(process.execPath, args, { windowsHide: true, cwd: ROOT, stdio: ['ignore', 'pipe', 'pipe'], env: CHILD_ENV });
    let out = '', timedOut = false;
    c.stdout.on('data', d => out += d); c.stderr.on('data', d => out += d);
    const t = setTimeout(() => {
      timedOut = true;
      // kill the tree (a self-check may start csc or a test exe)
      if (process.platform === 'win32') spawn('taskkill', ['/T', '/F', '/PID', String(c.pid)], { windowsHide: true, stdio: 'ignore' }); else c.kill('SIGKILL');
    }, timeoutS * 1000);
    c.on('close', code => { clearTimeout(t); res({ code, out, timedOut, ms: Date.now() - t0 }); });
  });
}

async function pool<T, R>(items: T[], n: number, fn: (t: T) => Promise<R>): Promise<R[]> {
  const out: R[] = new Array(items.length); let i = 0;
  await Promise.all(Array.from({ length: n }, async () => { while (i < items.length) { const k = i++; out[k] = await fn(items[k]); } }));
  return out;
}

let TMP = '';
const strip = (src: string) => stripTypeScriptTypes(src, { mode: 'strip' });
async function compile(rel: string): Promise<string> {
  const abs = join(ROOT, rel);
  if (!/\.(ts|mts|cts)$/.test(rel)) { const r = await run(['--check', abs], 30); return r.code === 0 ? '' : r.out.trim(); }
  let js: string;
  try { js = strip(readFileSync(abs, 'utf8')); } catch (e: any) { return `${rel}: ${e.code ?? ''} ${e.message}`; }
  const base = join(TMP, rel.replaceAll('/', '__'));
  const exts = rel.endsWith('.cts') ? ['.cjs'] : rel.endsWith('.mts') ? ['.mjs'] : ['.mjs', '.cjs'];
  let first = '';
  for (const x of exts) {
    writeFileSync(base + x, js);
    const r = await run(['--check', base + x], 30);
    if (r.code === 0) return '';
    first ||= r.out.trim().replaceAll(base + x, rel);
  }
  return first;
}

const tail = (s: string, n = 15) => s.trimEnd().split(/\r?\n/).slice(-n).map(l => '      ' + l).join('\n');

function selfCheck() {
  const ok = (c: boolean, what: string) => { if (!c) { console.error(`self-check FAILED: ${what}`); process.exit(1); } };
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
  const all = [...Object.keys(ARGS), ...Object.keys(LOCAL_ONLY), ...Object.keys(NO_SELF_CHECK), ...Object.keys(TIMEOUT_S)];
  // internal tools stay out of the public repo (.gitattributes export-ignore), so their entries may be missing there
  for (const k of all) ok(existsSync(join(ROOT, k)) || INTERNAL.some(p => k.startsWith(p)), `listed file exists: ${k}`);
  for (const k of Object.keys(ARGS)) ok(!NO_SELF_CHECK[k], `in ARGS and NO_SELF_CHECK: ${k}`);
  // a selftest runner that compiles with csc (csc-shim) is local-only: CI has no .NET Framework csc
  const st = join(ROOT, 'tools', 'selftest');
  for (const d of readdirSync(st)) {
    const rel = `tools/selftest/${d}/run.ts`;
    if (existsSync(join(ROOT, rel)) && /\bCSC\b[^\n]*from '\.\.\/csc-shim/.test(readFileSync(join(ROOT, rel), 'utf8'))) ok(!!LOCAL_ONLY[rel], `csc selftest not in LOCAL_ONLY: ${rel}`);
  }
  console.log('selftest-all self-check ok');
}

async function main() {
  const { values } = parseArgs({ options: { ci: { type: 'boolean' }, only: { type: 'string', multiple: true }, list: { type: 'boolean' }, 'self-check': { type: 'boolean' }, changed: { type: 'boolean' }, base: { type: 'string' }, 'no-lock': { type: 'boolean' }, 'lock-timeout': { type: 'string' } } });
  if (values['self-check']) return selfCheck();
  const t0 = Date.now();
  const files: string[] = [];
  for (const d of SCAN) walk(join(ROOT, d), files);
  files.sort();
  let sel = values.only?.length ? files.filter(f => values.only!.some(g => matchesGlob(f, g))) : files;
  const base = values.base ?? 'master';
  if (values.changed) {
    const ch = changedFiles(ROOT, base);
    const cache = new Map<string, string>();
    // a selftest dir's text is all its files (run.ts + C# / data it checks)
    const src = (f: string) => {
      let c = cache.get(f); if (c !== undefined) return c;
      const m = /^(tools\/selftest\/[^/]+)\/run\.ts$/.exec(f);
      try { c = m ? readdirSync(join(ROOT, m[1])).map(n => { try { return readFileSync(join(ROOT, m[1], n), 'utf8'); } catch { return ''; } }).join('\n') : readFileSync(join(ROOT, f), 'utf8'); } catch { c = ''; }
      cache.set(f, c); return c;
    };
    const pick = new Set(selectChanged(sel, ch, src));
    console.log(`--changed vs ${base}: ${ch.length} changed files -> ${pick.size} of ${sel.length} scripts`);
    sel = sel.filter(f => pick.has(f));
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

  let release = () => {};
  if (!values['no-lock']) {
    release = await acquireLock({ file: join(sharedDir(ROOT), 'lock'), worktree: ROOT.replaceAll('\\', '/').split('/').pop()!, timeoutMs: Number(values['lock-timeout'] ?? 60) * 60_000 });
    for (const s of ['SIGINT', 'SIGTERM'] as const) process.on(s, () => { release(); process.exit(130); });
    process.on('exit', () => release());
  }
  const t1 = Date.now();
  TMP = mkdtempSync(join(tmpdir(), 'selftest-all-'));
  const compileErr = await pool(sel, 4, compile);
  rmSync(TMP, { recursive: true, force: true });
  const bad = sel.filter((_, i) => compileErr[i]);
  console.log(`compile: ${sel.length - bad.length} ok, ${bad.length} failed`);
  for (const f of bad) console.log(`  COMPILE FAIL ${f}\n${tail(compileErr[sel.indexOf(f)], 8)}`);

  const checks = sel.filter(f => args.get(f));
  const notPass: string[] = []; // named again in the summary, so a FAIL is never only in the middle of the log
  const counts: Record<string, number> = { PASS: 0, FAIL: 0, TIMEOUT: 0, SKIP: 0 };
  // the heavy checks (TIMEOUT_S: cl / csc builds, timing toys) run one at a time in their own lane beside 3 light workers:
  // all 4 in one pool let both overlap each other and 2 more checks, and under load deadrefs passed 180 s (TIMEOUT) and the
  // rewind toy build passed its 200 s (2026-11-27 / 11-28, on a machine with a game job running)
  const check = async (f: string) => {
    const a = args.get(f)!, lo = LOCAL_ONLY[f];
    const skip = lo && (values.ci ? `local-only: ${lo.why}` : lo.needs && !existsSync(join(ROOT, lo.needs)) ? `local-only, no ${lo.needs}` : '');
    if (skip) { counts.SKIP++; console.log(`  SKIP    ${f} (${skip})`); return; }
    if (bad.includes(f)) { counts.FAIL++; notPass.push(`FAIL ${f}`); console.log(`  FAIL    ${f} (does not compile)`); return; }
    const r = await run([join(ROOT, f), ...a], TIMEOUT_S[f] ?? 60);
    // console.assert only prints: count its message as a failure
    const st = r.timedOut ? 'TIMEOUT' : r.code === 0 && !/^Assertion failed/m.test(r.out) ? 'PASS' : 'FAIL';
    counts[st]++; if (st !== 'PASS') notPass.push(`${st} ${f}`);
    console.log(`  ${st.padEnd(7)} ${f} ${a.join(' ')} (${(r.ms / 1000).toFixed(1)} s)`);
    if (st !== 'PASS') console.log(tail(r.out));
  };
  const heavy = checks.filter(f => TIMEOUT_S[f]);
  await Promise.all([pool(heavy, 1, check), pool(checks.filter(f => !TIMEOUT_S[f]), 3, check)]);
  const none = sel.filter(f => NO_SELF_CHECK[f]);
  console.log(`self-checks: ${counts.PASS} PASS, ${counts.FAIL} FAIL, ${counts.TIMEOUT} TIMEOUT, ${counts.SKIP} SKIP`);
  for (const l of notPass.sort()) console.log(`  NOT PASS ${l}`);
  console.log(`without self-check: ${none.length} listed in NO_SELF_CHECK${unlisted.length ? `, ${unlisted.length} UNLISTED (add a self-check or a NO_SELF_CHECK entry):` : ''}`);
  for (const f of unlisted) console.log(`  UNLISTED ${f}`);
  console.log(`total ${((Date.now() - t0) / 1000).toFixed(1)} s (own run ${((Date.now() - t1) / 1000).toFixed(1)} s)`);
  try {
    const git = (...a: string[]) => execFileSync('git', ['-C', ROOT, ...a], { encoding: 'utf8' }).trim();
    writeStamp(sharedDir(ROOT), { sha: git('rev-parse', 'HEAD'), branch: git('rev-parse', '--abbrev-ref', 'HEAD'), worktree: ROOT.replaceAll('\\', '/').split('/').pop()!, mode: values.changed ? 'changed' : values.only?.length ? 'only' : 'full', base: values.changed ? base : undefined, dirty: git('status', '--porcelain', '--untracked-files=no') !== '', ci: !!values.ci, pass: counts.PASS, fail: counts.FAIL + bad.length, timeout: counts.TIMEOUT, skip: counts.SKIP, failed: notPass, durationS: Math.round((Date.now() - t1) / 1000), at: new Date().toISOString(), selected: sel.length });
  } catch { /* no git: no stamp */ }
  if (bad.length || counts.FAIL || counts.TIMEOUT || unlisted.length) process.exit(1);
}

await main();
