// Unattended game-test queue: runs a list of jobs back to back, one game start per job, and records one result row each.
//   node tools/harness/queue.ts tools/harness/queues/<name>.json [--from <job id>] [--only id,id] [--rerun <id> [--times N]] [--dry-run] [--no-smoke] [--stop-on-fail]
//   node tools/harness/queue.ts --self-check          queue parsing, ini merge, verdict and usage parsing, content stash round trip, no game
//   node tools/harness/queue.ts --restore-content     put CC/Store packages (and ts3native + ts3fixes of an "ourMods": false job) back from the stash manifest of an unfinished run
// Queue file: a JSON list of jobs (or { "jobs": [...] }):
//   { id, note?, asi: "tested" | "<path from repo root>", ini?: { "Section.Key": value }, fixes?: { install?: [ids], uninstall?: [ids] },
//     save?: "<name>[.sims3]" | "menu", content?: "as-is" | "no-cc" | "no-store" | "no-randomizer" | "no-cc-nraas", run: {repro: id} | {matrix: [args]} | {saveReload: [save-reload.ts args]} | {script: ["<tools/harness script>.ts", args...]} | {soak: {minutes, speed?}} | {menuMemory: {waitS?, draws?}}
//     | {profile: {minutes, seed?, repro?, mainstack?}} | {routelock: {minutes, speed?}} | {age: {days, checkpoint, keepAlive?, save?}}, gameArgs?: ["-disablestoryprogression"], defaultIni?: { "Config.SimulatorRandomSeed": n },
//     s3ppIni?: { "Patches.MonoTypeEHashProbe": 0 }, s3ssToml?: { "patches.LotStreamingOptimizations.enabled": false }, minCounters?: 20, timeoutMin?,
//     pin?: false | { cpus?: "4-15", priority?: "High", others?: boolean | [names] } }   (also queue-level beside "jobs"; pin.ts)
//     quitsGame?: true (run.script only, e.g. quit-cycle.ts): the script quits the game and judges that exit; a gone game is not a crash or stall, only its "game died" line or a fresh EA crash report is; its "after" numbers come from $TS3_AFTERRUN_FILE
//     run.rewindGames: {n, profile: {minutes, seed?, ...}, ab?: "name,name"} (docs/270 §9.2, test-only, needs the patched RTX Remix bridge): n games from one load, each from the same snapshot; see rewindArms
// Vanilla mode (docs/236, TS3_VANILLA=1 or queue-level "vanilla": true): the game runs without ts3native and ts3fixes, only the
// ts3agent package from TS3_AGENT_PACKAGE. vanilla.ts installs the state at the start (unless a stash is already installed, which
// is then only read back) and restores it at the end; jobs must say asi "none" and use no ini, fixes, counters, log rules, profile,
// routelock or worldimage. No asi, ini or ts3fixes copy; every game start reads the vanilla state back (a miss FAILs the job before
// the game starts) and the jobGuard fails a run whose Bin or Mods leave that state. The asi/build/ts3native.log/counter/ts3fixes
// checks are skipped and named as "N/A (vanilla): ..." in the row (never PASS). The click log comes from the autopilot poll
// (<queue>-<date>-<job>.clicks.log); the same `blocked` dialog in two polls in a row fails the job (no safe button).
// ourMods: false (a profile or repro job, README Baseline = community layer without our mods): after cycle.ts --restart the job moves
// Bin/ts3native.asi, .ini, .log, autshadow.jsonl, Mods/Packages/ts3fixes*.package and scriptCache.package to "<user> ourmods-stash"
// (vanilla.ts install on ourModsSpec(): manifest first, sha read-back). DXVK, wininet, MonoPatcher, S3SS, S3PP, the other Mods, ts3agent,
// ts3-nointro and the Frida probe stay; a missing community file refuses the job. Everything is moved back and read back in restoreStart
// (5 tries) whatever the job did; a failed restore stops the queue. Any other exit: the exit handler when the game is closed; a hard
// kill: the next queue start, or --restore-content, restores before anything else (until then the game runs without our mods).
// The job says asi "none" and may ask for nothing that needs ts3native or ts3fixes (ourModsRefusals). The checks that need them are
// named "N/A (ourMods false): ..." in the row; the job FAILs if Bin/ts3native.log appears, /native answers, ts3fixes.applied is set or a
// patches counter rises (ourModsFails, row.ourMods, and the jobGuard every 30 s).
// pinReason: why a job pins a game-copy asi / fixesPackage (release or baseline arm, published-release check, a job about one old
// build); without it, an asi older than the source or a game-copy package older than the ts3fixes source gets a WARN pin line.
// pin (default on, TS3_PIN=off): while the game is up TS3W.exe runs on the game CPUs at High priority and heavy user apps on
// the rest, put back after each job and on exit (pin.ts). Every job samples machine load (machine-load.ts) into
// <queue>-<date>-<job>-machine.jsonl: row.machine (full line), row.noise (low|medium|high) and the short form in the md note.
// Timing verdict (docs/168 §10, run-verdict.ts rowTiming): row.timing valid | valid-half | valid-single | invalid + row.timingWhy (and per
// profile.repros window rr.timing), from the row's noise, verdict, the measurement tools of the ini it ran with and the A/B
// iterations per arm; shown in the md note. hitch-ab.ts --reuse collects valid runs as timing evidence.
// Profile (timing) jobs: ~2.5 min in, other CPU >= 10% or a clock drop over the samples so far stops the job ("noisy machine
// early: ..."); noiseCheck: false skips that for correctness-only jobs. After the run every enabled feature in ACTIVITY must
// show its counter rising and profile.fixesOn its 'fixes on: ... (verified)' line, else the run is void. Profile jobs whose ids
// differ only in the last -part get a WARN pair line (queue log, --dry-run) when profOpts or noSamplers differ (fixesOff left out: on/off arms differ there by design).
// Night runs (TS3_NIGHT=1) and --close-spotify stop Spotify at the start; daytime runs leave it alone (Rodney 2026-10-26).
// Measurement smoke (Rodney 2026-10-25, AGENTS.md Rules): when the selected timing jobs (profile, noiseCheck not false) sum to
// more than SMOKE_OVER_MIN minutes, a real run first runs one smoke job (queue-level "smoke": {job}, else the first timing job
// cut to SMOKE_MIN minutes and its first profile.repros item, id <id>-smoke) as a child queue <queue>-smoke, and stops before
// the long run unless: no timing job has a heavy tool on (hitch-ab.ts toolsOn + docs/data/tool-costs.json: RouteSnap audits,
// samplers, Frida agents, ...), the smoke job passed, every A/B or armed-loop window splits per arm in hitch-ab.ts (runIters)
// and wait-ab.ts, ts3native.log has [P6Waits] arm 0 and 1 lines when the job sets P6Waits.Enabled, and its log has no
// native_set read-back failure. A pass is cached in probe-out/queue/smoke-cache.json by queue file + smoke asi sha256 + last
// tools/harness commit. --no-smoke skips it (correctness-only queues; a queue without timing jobs never smokes).
// Hold (Rodney 2026-10-25): before each job and the smoke job, while probe-out/queue/hold exists (a crash-triage build, hold.ts)
// the queue waits (line every 5 min, warning at 60 min); probe-out/queue/job-running names the running job for hold.ts wait-job-end.
// Both are the MAIN checkout's files, also for a queue started from a worktree (hold.ts QUEUE_DIR, 2026-11-23).
// Noisy rerun: a timing job (profile, noiseCheck not false) stopped by the early noise check or with a high end verdict runs once
// more at the end of the same run as <id>-rerun; both rows are kept and the md note says which one counts.
// Build check (docs/TESTING.md "Build verification", tools/builds.ts, docs/data/builds.json): before every game start Bin/ts3native.asi
// must be the job's asi (sha256; DB entry and version when the DB knows it) and the installed ts3fixes.package tuning digest must be
// fixesBuild's (DB name, job or queue level) or by default build/ts3fixes.package's (and byte-equal to it); after start-up the
// first line of ts3native.log must name that version. A miss FAILs the job with the reason, nothing run; row.buildCheck holds the hashes.
// Save guard: the Baseline-*/Story-* save the job loads and ApexTest-Town are hashed before and after every job (row.saveHashes);
// a change FAILs the job and stops the queue (2026-10-24: Baseline-BP-Spring was overwritten by a manual Save).
// minCounters: the job refuses (error row, nothing measured) when /native after the load reports an older counters version
// than this, i.e. the asi lacks the module the ini switches on (verify.json: [Verify] needs v20). A missing asi refuses
// before the game is touched. The full /native before and after goes to probe-out/queue/<queue>-<date>-<job>-native.json
// (verify-verdicts.ts reads it with the profile files to fill docs/51). With ini Verify.Enabled the dump after the load also
// zeroes the [Verify] maxima (/native?vfresetmax=1, read first), so `after` - `before` and the after maxima cover play only
// (the dump says maxReset: true).
// nativeRequire: "name>=n,..." over the /native after - before of the job (arrays as name.i, e.g. sypPlans.1 = failed sync plans;
// "@name>=n" reads the after value: required for values set at startup, fixes-require.ts STARTUP_COUNTERS, refused as deltas);
// logRequire: { "<regex>": min lines } over the job's ts3native.log copies (ruleLogs: a profile.repros window that a reload
// followed counts through its slice). Either failing turns the row FAIL (repro event checks, docs/169).
// On a profile job with a repro, logRequire is also checked early (earlyLogFails): after each step with "expectLog" and at the
// repro end; a miss stops the job (FAIL early). checkAt: "end" | { "<regex>": "end" } keeps rules for the end check only.
// logReport: { "<regex>": "<switch>" } report only: verdict shows "proven <switch>" or "not proven <switch>", never a FAIL.
// expectFailSeen: "<logRequire key>" (with expectFail): the expected FAIL counts only when that proof line was seen, its logRequire miss = HOLLOW FAIL.
// mutant: ["expectFailSeen ignored", "if (j.expectFailSeen && old.some(", "if (false && old.some("]
// expectFail: true: a FAIL row is a PASS as expected, a PASS row a FAIL (expectedFail). agentPackage (queue or job): the
// ts3agent package copied into build/ts3agent.package before the game starts, put back at the end (night-plan.ts, 2026-11-24).
// --agent-package <path> sets it on every job without its own (night-plan.ts passes the chain's agent; ignored in vanilla mode).
// recloudAuto: true keeps the in-play re-cloud trigger (switch cloudedrecloudauto, docs/416) on in this job; every other job (no
//   recloud-auto: repro step either) sets it off after the counter gate and after each mid-job reload, read back
// probeTestSqueeze: true starts ts3probe with --test-squeeze, the only switch that allows its TEST-ONLY address-space squeeze
// (docs/51 §635, Atlas docs/040 §8 T1b); every other job's probe refuses it.
// logForbid: { "<regex>": max lines } over the same copy (0 = the line must not appear, e.g. a replay audit MISMATCH); more turns the row FAIL.
// NEVER_LOG: the lines no job may log, checked in every job without a logForbid entry (docs/handoff/save-empty-lot-1212.md); NEVER_UNRECOVERED:
// the lines no job may log unless the same lot recovers later in that world (a failed queued page-in that came in on a retry).
// neverLogControl: { "<NEVER_LOG key>": "<why>" } exempts one control job, which must also have that key in logRequire: without the line the control shows nothing and FAILs.
// neverLogAllow: { "<NEVER_LOG key>": { line, cause, why } } lets one job log a never-allowed line matching `line` only when an earlier
// line matching `cause` names the same group 1 (the lot): a correct refusal with its cause shown (gap2 festival, docs/handoff/gap2-rerun6-1220.md).
// apexLogRequire / apexLogForbid: the same two rules over the job's kept -ApexRadiance_LOG.txt copy (this job's lines only, keepApexLogs):
// Apex switch and version read-back (docs/301); failed rules say "apex log /re/ ...", a missing copy is FAIL UNKNOWN.
// regexCases: { "<regex>": { match: [line, ...], noMatch: [line, ...] } } (AGENTS.md: every regex tested against real lines): when
// present, every logRequire / logForbid / apexLogRequire / apexLogForbid regex needs >= 1 real line it matches and >= 1 it must not;
// checked at parse (--dry-run too).
// routingFailFast: { ms, scope: "unseen" | "all", allow?: [{ match, reason, ref }] } (Rodney 2026-10-26, routing-failfast.ts): from the profile
// start, every 30 s, routing above ms (unseen fallback lines; with scope all also sync plans, own-job waits, route-led hitches)
// stops the job at once with FAIL: routing fail-fast: ...; triaged false positives go into routing-failfast-allow.json.
// earlyGates: [{ afterSec, counter, op, value, why }] (Rodney 2026-10-31, profile jobs): live /native paths (autshadow.req) or ts3fixes
// counters (fixes:autshadow_gm6_faults, + sums) read every GUARD_MS from the profile start; past afterSec a gate that does not hold
// stops the job at once with FAIL: early gate: <why> (<counter>=<v>) (see earlyGateGuard / gateFail).
// report: ["rm2Why_", "rm2Quat", ...] (optional, needs earlyGates): the FAIL line ends with "; name=v ..." for the non-zero /native
// counters of the same poll whose names start with a listed prefix.
// stopQueueOnFail: true (job or queue level) or --stop-on-fail: after a FAIL row the queue stops with 'STOP: <job> failed (stopQueueOnFail): ...'
// (chain scripts grep it); a noisy timing job whose -rerun was queued does not stop it.
// independentJobs: true (queue level, docs/410 §3; default off): every job stands alone, so a FAIL never stops or holds the rest: no
// queue-level stopQueueOnFail (refused together), a reuseSession FAIL restarts instead of stopping. A job's own stopQueueOnFail (a smoke
// gate) and the crash / baseline-save / harness-void stops stay.
// crashHunt: true (job or queue level, crash bisects): crashes are the expected signal, so 'same job crashed twice' /
// 'two jobs in a row crashed' do not stop the queue (stopQueueOnFail still applies).
// scriptErrorsMax: N = at most N new ScriptError_*.xml in the user folder since the job start (known EA errors and mod report dumps such as
// WishVariety's status file, known-script-errors.json "errors" / "dumps", not counted; REPORT lines name the dumps and group yield refusals); more turns the row FAIL (docs/191 bp-cc-load-smoke: synthetic CC loads, places and wears without script errors).
// Any ScriptError xml whose only section is 'Correction Logs' with no exception/stack/Ts3Fixes line is never counted (correctionOnly, all queues).
// scriptErrorsAllow: [regex, ...] = a new ScriptError_*.xml that is a correction-only NRaas ErrorTrap report (no stack frames) and whose every
// content line before 'Loaded Assemblies:' (section headers '-- x --' and blanks aside) matches one of the regexes is not counted, like a known EA error.
// scriptErrorsReport: [regex, ...] = a new ScriptError_*.xml whose text matches one of the regexes is the case under study: listed and counted
// as "REPORT: N script errors matching" (never a FAIL) and not counted toward scriptErrorsMax (docs/253 dancefloor-diag: the throw itself).
// profile: profile-world.ts --tag <queue>-<date>-<job> (--seed: seed_rng at the window start, docs/27); rng-compare.ts reads the rows.
// routelock: autopilot (default ultra) + the probe's /routelock watch for `minutes` (watchdog.ts runs alongside), then stop;
// the summary (G11 movable ms/s, unlocked gate entries, lock hold/wait) goes in the row as `routelock`, the full report with
// per-second series to probe-out/queue/<queue>-<date>-<job>-routelock.json (docs/18 S1).
// age: age-save.ts on the loaded save, saved under a NEW name (save, default <job id>-<date>; never Baseline-*, never an existing
// save), checkpoints <name>-dayN; per checkpoint (and the loaded save first): folder MB, bytes per resource type (save-stats.ts),
// the ts3native.log "save: result" total ms, /memory, sim day -> row.checkpoints and probe-out/queue/<queue>-<date>-<job>-age.csv
// (age-report.ts prints the same summary as the md row).
// menuMemory.draws: n RandomGen.NextDouble() draws at the menu into the row (rngDraws), for the docs/27 Default.ini seed check.
// launch: "direct" starts the game straight into the job's save (Apex Radiance's launcher path: ts3probe.py --world, EA's
// -worldFile:"<save>.sims3" switch, SteamAppId=47890; TS3_LAUNCH=steam goes through steam://run/47890//<args>) and cycle.ts
// --direct skips the main menu and load_save: it waits for that world under the same timeouts and guards, reads load_file back,
// fails at the menu, and the job needs its "direct load:" line. "menu" (default) = the main menu + load_save path, for jobs that
// test the menu, travel or Edit Town from the menu. Refused with save "menu", menuMemory, agentArm, a .world, TS3_LAUNCH=ea.
// In-job loads of other saves (save-matrix reloads, repro steps) keep the menu path.
// gameArgs go to TS3W.exe (ts3probe.py serve --launch -- <args>); defaultIni is merged into Bin/Default.ini for the job, then put back;
// s3ppIni the same for Bin/Sims3Performance.ini (S3PP switches, e.g. its Mono caches on/off); s3ssToml the same for
// <user>/S3SS/S3SS.toml ("<table>.<key>", e.g. patches.LotStreamingOptimizations.enabled; S3SS reads it at game start);
// d3d9Dll: repo-relative path of a dll that replaces Bin/d3d9.dll for the job (one-off renderer tests, tools/d3d9on12-test); the
// DXVK d3d9.dll is saved as Bin/d3d9.dll.dxvk-bak first, put back and read back after the job (success or failure), and a leftover .dxvk-bak
// from a killed queue is restored at the next queue start; a job whose Bin/d3d9on12-proxy.log lacks 'path=9On12' or says 'FELL BACK' FAILs.
// optionsIni the same for <user>/Options.ini ("options.<key>", e.g. options.lightingquality: 1; the game reads it at start; docs/338).
// dxvkConf the same for Bin/dxvk.conf (plain "key = value" lines, e.g. "d3d9.textureMemory": 64; DXVK reads it at start).
// extraAsi: { asi: "<repo-relative path>/<name>.asi", ini?: { "Section.Key": v }, logRequire?: { "<regex>": min lines }, logForbid?: { "<regex>": max lines }, sha256?: "<64 hex>" }:
// another ASI module next to ours for the job (Boundless Atlas docs/008 P0): copied to Bin/<name>.asi with a fresh Bin/<name>.ini from `ini`,
// both removed after the job; the module's own Bin/<name>.log is always copied to probe-out/queue, checked with logRequire rules (version and
// switch read-back) and logForbid rules (0 = the line must not be there) and removed with the module. Refused before anything is written when the source's sha256 is not the pin or when
// Bin/<name>.asi or Bin/<name>.ini is there and no marker owns it; sha256 is required (parse error without it). Cleanup (tools/harness/extra-asi.ts):
// Bin/extra-asi.queue.json names the two Bin files before the copy and goes away only once they are gone (in Bin, so a queue of any checkout or
// worktree sees it; an old probe-out/queue/extra-asi.json is still swept); they are removed after the job, in the exit handler when the game
// is closed, at the next queue start (after closing the game) and by the Bin restore of tools/turbo-compat.ts. Every launch refuses while Bin
// holds an .asi that is neither a Bin-state module nor named by the Bin marker (strayAsi), and so does the queue start.
// defaultIni keeps the Default.ini it found at Bin/Default.ini.queue-bak until the original is back and read back (same four places); each
// merged key is read back from the file and logged before the launch.
// recordGif: {everySec 2..60, label?: regex, group 1} -> a screenshot every N s during a correctness profile job or a run.repro job (noiseCheck false, no profile.repros; refused on timing jobs), stitched to <queue>-<date>-<job>.gif (tools/harness/repro-gif.ts); fail-soft.
// profile.repro: profile-world.ts --repro <id> runs that repros.json entry's steps at the window start (no stack samplers).
// profile.untilCompares: N -> profile-world.ts --until-compares (end the window early once N shadow compares exist; 2N if N comes before 5 min; minutes is the cap).
// profile.repro with a `loop` (repro-loop.ts, docs/168 §6): profile.minutes is the cap; the window ends once the repro's fixed-count
// stop rule holds; row.stop and the verdict keep 'stopped at N events after M min (...)' (or 'loop cap reached: ..., rule not met').
// profile.frameLead: {service, ms?, min, lotAdds?} -> profile-world.ts --frame-lead (frame-lead.ts pass rule: frames > ms led by that main-slot service, docs/169).
// profile.fixesOff: "name,name" -> profile-world.ts --fixes-off (those switches off for the whole run).
// profile.fixesReport: "prefix,prefix": every ts3fixes `patches` key starting with one (numbers before/after, lists as read at the
// end, e.g. unseenfbpre_callers) goes into row.fixActivity and the `ts3fixes activity:` line; every fixesOn switch name is a prefix too.
// profile.fixesRequire: "name>=1,name<5000" -> profile-world.ts --fixes-require (ts3fixes counter rules checked at the end; FAIL verdict when one fails). Judged on the CHANGE during the job (end - start of patches; 2026-11-30, reused sessions carry earlier counts); "name:abs>=1" = absolute total/state, "*_ready" always absolute; no start reading = FAIL unknown.
// profile.hitchTasks: ["<regex>[@ms]>=N" | "<regex>[@ms]<N"] -> profile-world.ts --hitch-tasks (hitch lines naming the expected script task, docs/169; FAIL verdict when one fails).
// profile.fixesOn: "name,name" -> profile-world.ts --fixes-on (those switches on for the whole run; e.g. autshadow, whose tuning is off).
// profile.ab: "name,name" -> profile-world.ts --ab (runtime switches alternate on/off in one load), profile.slice: minutes per side.
// profile.fixedwork: N (true = 8) -> --fixedwork N (X4, docs/244: N fixed_work calls per slice, time per arm in <tag>-ab-fixedwork.jsonl, report line in the log;
// needs profile.ab; --ab fwnull = no switch, the same-arm noise check). Off unless the job names it.
// profile.abOnFirst: true -> --ab-on-first (counted slices on,off,off,on instead of off,on,on,off).
// profile.mainstack: main | all | <thread id> -> profile-world.ts --mainstack (main-thread stacks beside the sim sampler, docs/20 §7).
// profile.taskstall: MS -> profile-world.ts --taskstall (stage stalls over MS ms with their managed stack; S3PP SimulatorStageProfiler must be off).
// profile.inroom: true -> profile-world.ts --inroom (tools/frida/inroom-reads.js, in-room routing live reads, docs/111; inroom-report.ts reads <tag>-inroom.json).
// profile.watchstalk: true -> profile-world.ts --watchstalk (tools/frida/watch-stalk.js instead of the stutter profiler, docs/113; watch-stalk-report.ts reads <tag>-watchstalk.json);
//   "worker" -> also --watchstalk-worker (the stalk phase follows the route worker's Route_PlanLocked, docs/113 §8; needs RouteAsync on).
// profile.livereads2: true -> profile-world.ts --livereads2 (tools/frida/live-reads2.js, routing live reads pass 2, docs/114; live-reads2-report.ts reads <tag>-livereads2.json).
// profile.f4b: true -> profile-world.ts --f4b (tools/frida/f4b-reads.js, F-4b live read, docs/99 §12.6; f4b-report.ts reads <tag>-f4b.json).
// profile.vres: true -> profile-world.ts --vres (docs/133: callvirt inline-cache snapshots through the probe agent's /vcache; virtual-resolution-report.ts reads <tag>-vres.json).
// profile.vresDry: N -> profile-world.ts --vres-dry N (the same snapshots, N methods each, no call following: docs/133 §5 bisect).
// profile.noSamplers: true -> profile-world.ts --no-samplers (no stack samplers; profile.noProf: true -> --no-prof (no stutter
// profiler session) also without [ProbeSnap]). Both make a bisect job match bp-vres apart from the one probe under test.
// profile.noFrames: true -> --no-frames (no frame-times.js session); profile.cameraPan: true -> --camera-pan (docs/162 §4).
// profile.svcSplit: true -> --svcsplit (frames.csv svcTop,svcTopMs, docs/247 §9).
// profile.loopRule: {until?, maxMinutes?} -> --loop-rule: a loop repro's stop rule for this job only (A/B queues: minFirings, docs/168 §7).
// profile.profOpts: {stages?: false, tasks?: false} -> --prof-opts (stutter-profile.js -P fields; docs/168 §4 profiler cost control).
// profile.noEnv: true -> profile-world.ts --no-env (no test_env guard: the repro sets winter, weather or a full moon itself, docs/117).
// profile.quitJobs: true -> profile-world.ts --quit-jobs (the active household quits its jobs before the window, so career event
//   dialogs the autopilot has no safe answer for cannot pause a long run; in the running game only, the save file is not edited).
// profile.envGuard: false -> profile-world.ts --no-env-guard (test_env at the start only; seasons then pass as in play: story runs, docs/171 §16).
// profile.story: {seed?, stories?, censusOnly?, ...} -> profile-world.ts --story '<json>' (story fuzzer on a Story-* scratch copy, docs/171 §7).
// ini ProbeSnap.Enabled=1 -> profile-world.ts --no-prof (no second Frida agent beside the int3 sampler: docs/67 §7).
// Call-site coverage (docs/133 §7): every job that is not a timing job (timing = profile with noiseCheck not false) gets
// ini ProbeSnap.CallSites=1 (self-disarming int3 sites, ts3native >= 0.36.64; older builds ignore the key) unless it sets
// ProbeSnap.Enabled or ProbeSnap.CallSites itself or says callSites: false (job level; true forces it on a timing job);
// never on worldimage jobs, and never on a profile job that attaches a second Frida agent (stutter profiler unless noProf,
// or inroom / watchstalk / livereads2 / f4b): one attaching while int3 sites trap crashed the game (docs/67 §7). The auto key
// is then dropped with one queue log line; callSites: true or an ini ProbeSnap.CallSites != 0 on such a job is a parse error.
// After the job its ts3native.log copy is merged into probe-out/callsites/db.json (tools/callsite-db.ts; one line in the queue log).
// profile.travel: "university" | "future" | "france" | "china" | "egypt" -> profile-world.ts --travel (save-matrix.ts travel case with
//   --stay first, then the window and repro in that world, docs/117 §2.11); the job's timeoutMin must cover the trip (~30 min).
// profile.repros: [id | {id, minutes?, fixesRequire?, hitchTasks?, nativeRequire?, frameLead?}] (docs/170 §1): those repros back to
//   back in one game load, one profile-world.ts window each with its own tag <job tag>-<id> (own queue log <tag>.log, profiler
//   files, stop rule, arms, ts3native.log slice <tag>-HHMM-ts3native.log), so every report reads them as separate runs; item
//   fields override the job's profile fields; nativeRequire per item over that window's /native delta. Between two windows the
//   carry-over check of reuseSession runs (its limits, default REUSE_DEFAULTS) and reloads when it fails. row.repros[] per repro.
// reuseSession: true | {maxJobs, simDelta, membersDelta, lotObjectsDelta, vasMB, minLargestFreeMB, simHours, stuck, onFail} (job or
//   queue level, default off; session-reuse.ts, docs/170 §2): consecutive profile jobs with the same game start (asi + sha, ini,
//   fixes, save, content, gameArgs, defaultIni, s3ppIni, s3ssToml, dxvkConf, pin) share the running game; only runtime switches
//   (patches, native_set, --ab, fixesOn/Off) differ. After each window every switch goes back to its value after the load and a
//   world snapshot is compared with the one after the load; past a limit, after maxJobs windows, a stuck Sim or a failed cleanup
//   the next job gets a fresh start. A crash or failed window ends the session: onFail auto = TS3_NIGHT=1 (night-run.ts) goes
//   on with a fresh start, daytime stops the queue. row.session says 'fresh load' or 'reused session (#n since load)' and the
//   drift line; the hitch reports drop the first minute only after a load or reload (<tag>-session.json, worst-hitches.ts).
// rewind: "auto" | "off" (queue level, default REWIND_DEFAULT; TS3_REWIND overrides; job "rewind": false opts out; docs/270 §30,
//   queue-rewind.ts): consecutive profile/repro jobs with the same game start (keyOf) form a rewind group. In a real run only with
//   Bin state apex-rewind (rewindMode = True in Bin\bridge.conf; else no group, no ini change) or player-rewind (docs/270 §41: the
//   Bin's own bridge pair has rewind mode: the queue adds rewindMode = True to both bridge.conf after the player record, which puts
//   them back; the default is then "auto"). Grouped jobs get ini [Rewind] Park=1
//   Offline=1 and callSites false. After the first job's load (and a fresh fallback load) rewind-spike serve takes a snapshot (probe
//   agent detached, route worker parked, game paused, speed put back); every later job of the group starts with a rewind to it
//   (verify code 0 and switches read back equal) instead of quit + relaunch + load. Refused (2) or failed (3, game not answering,
//   switches differ): the game is closed and the same game start is loaded fresh (reloadGame), row.start says which; two failures
//   turn rewind off for the run. row.start = fresh | rewind (N ms) | rewind refused/failed -> fresh (...); the md note and a summary
//   line give the wall time saved against this run's fresh starts. Counters are back at their snapshot values: every job reads its
//   own /native and patches baselines after the rewind, as after a load. The hitch reports treat a rewound window as a fresh load.
// Per job: cycle.ts --restart; copy the job's asi to Bin; write Bin/ts3native.ini = repo native/ts3native/ts3native.ini + job.ini
// (+ [CrashForensics] Light=1 unless the job sets it, runs a release asi or says releaseDefaults: true, docs/67 §18; [CrashReport] Enabled=1 in every job)
// (fresh each job, so settings never leak); install-fixes.ts changes; start `ts3probe.py serve --launch` as a child; cycle.ts --save
// (or wait for the menu); run; read /memory and /native before and after; close the game; undo the installer changes.
// content (default "as-is"): with the game closed, move the CC sets offload-phase0.ts switches (fixes.json user-cc and
// store-repacks-test include/exclude, applied to the live Mods folder; no-cc = both, no-store = the Store repacks only) to
// CONTENT_STASH outside Mods, manifest written first; moved back after the job; caches cleared after each move (install-fixes
// cache-clear). ts3agent/ts3fixes/ts3-nointro and files other fixes installed (install-fixes state.json) are never moved. The
// queue refuses to start while a manifest exists (--restore-content). cycle.ts --restart sees the Mods change, clears scriptCache.
// ccSet (docs/191, e.g. "game-copy/cc-synth/cc-1k"): a tools/cc-gen.ts set; its .package files MOVE (same volume: renames, never
// a second copy of a multi-GB set) into Mods/Packages/cc-synth before the load and back after the job, through the same
// manifest-first stashContent/restoreContent (direction reversed: the set dir is the source, the manifest sits in Mods/Packages/
// cc-synth), cache-clear both ways. An interrupted run: --restore-content moves them back; the queue refuses to start until then.
// ccSet may also be a list of sets (docs/200 §10): each set's files move to Mods/Packages/cc-synth/<set>/ under one manifest.
// modSet (docs/302 §6.2, e.g. "game-copy/mod-sets/many-mods-s", built by tools/mod-set.ts): a named set of script/tuning mod
// packages; same move-in/move-back as ccSet into Mods/Packages/mod-set (manifest there = installed), cache-clear both ways. Refused
// before touching the game when a set file has the name of a package already under Mods/Packages (a second copy of the same mod).
// A crash or kill mid-job: the next queue start moves the set back itself (game closed), or --restore-content does. Inventory per
// job in probe-out/queue/<queue>-<date>-<job>-modset.txt: the set's files, offload-override-scan.ts --summary on the live Mods,
// and after the job the ts3fixes "script assemblies" line (docs/188 §2) from the job's ts3native.log copy.
// ccLots (docs/200 §10, e.g. "game-copy/cc-synth/lots-cc"): tools/cc-lot-gen.ts ebf_*.package lots COPIED into Documents/Library
// (manifest first, next to the content stash) and deleted after the job; never overwrites a Library file; --restore-content removes them.
// Reuses the other harness tools as child processes (cycle.ts, repro.ts, save-matrix.ts, watchdog.ts, crash-ledger.ts, ai-usage.ts).
// Crash (TS3W.exe gone or "game died"): crash-ledger triage goes in the row, the queue goes on; it stops when the same job has
// crashed twice (today's rows of this queue count, so a resume remembers) or two jobs crash in a row; crashHunt: true turns that off.
// After each job: `ai-usage.ts G <job id>`; at >= 80% in either window the queue pauses and prints the --from line to resume.
// Output: probe-out/queue/<queue>-<date>.jsonl (one row per job, times UTC), docs/data/results/<date>-queue-<queue>.md (table, UTC + PHT; TS3_MACHINE other than main: <date>-queue-<queue>.<machine>.md, row.machineTag and a machine column).
// After each job the game's Bin/ts3native.log is copied to probe-out/queue/<queue>-<date>-<job>-<HHMM>-ts3native.log (row.nativeLog),
// and Bin/ts3native-shadow.jsonl (P4 shadow records) to ...-<HHMM>-shadow.jsonl (row.shadowLog) when the job wrote one;
// Bin/autshadow.jsonl ([AutShadow] records; emptied at job start) to ...-<HHMM>-autshadow.jsonl (row.autshadowLog) when not empty.
// At the end the Bin ts3native.asi and ts3native.ini found at the start are put back as a pair (copies in probe-out/queue/bin-before/;
// until 2026-10-24 the asi came from native/ts3native/out/, which left an old build next to a job ini in Bin). The restored asi is
// named from docs/data/builds.json; a WARN line says when it is not a release build. Windows-only by nature (TS3W.exe, taskkill).
import { diskGate, sweepSaves } from './cleanup.ts';
import { sweepClaimed } from './scratch-files.ts';
import { backupGate } from './backup-docs.ts';
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { appendFileSync, copyFileSync, cpSync, createWriteStream, existsSync, lstatSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, readSync, openSync, closeSync, realpathSync, symlinkSync, renameSync, rmSync, statSync, utimesSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, dirname, join, normalize, resolve, sep } from 'node:path';
import { parseArgs } from 'node:util';
import { CSV_HEADER, csvLine, summarize, type AgeRow } from './age-report.ts';
import { ledgerReport } from './mono-ledger-report.ts';
import { saveStats } from './save-stats.ts';
import { checkRecordGif, startRecorder, type RecordGif } from './repro-gif.ts';
import { matchDump, matchKnown, triage as scriptErrorTriage, triageLines } from './known-script-errors.ts';
import { KC_SUFFIX, matchCause, voidRow } from './known-causes.ts';
import { abSummary, armSummary, type ArmSummary } from './arm-ms.ts';
// correction-only report: every content line (headers, blanks and the Loaded Assemblies tail aside) matches an allow regex; a stack frame never does
// generic rule (all queues): the only section is 'Correction Logs' and no line looks like an exception, a stack frame or our own Ts3Fixes/Wildflower code;
// the per-job allow regexes stay as an extra (a line the generic rule rejects can still be allowed by name)
export function correctionOnly(xml: string): boolean {
  const body = xml.match(/<Content>([\s\S]*?)(?:Loaded Assemblies:|<\/Content>)/)?.[1];
  if (body === undefined) return false;
  const lines = body.split(/\r?\n/).map(l => l.trim()).filter(Boolean);
  const heads = lines.filter(l => /^--.*--$/.test(l));
  return heads.length === 1 && /^-- Correction Logs --$/i.test(heads[0]) && lines.length > 1 &&
    !lines.some(l => /exception|stack ?trace|^#\d+:|^at\s|Ts3Fixes|Ts3Agent/i.test(l)); // an EA Sims3...Objects.Wildflower line is a plain correction (REPORT), our Ts3Fixes.Wildflower still counts
}
// Correction lines that mean lost data: never silently allowed, the row says REPORT (counts per kind): Sims removed, objects destroyed, objects out of world
export const CORRECTION_LOSS = /^(SimDescription Removed:|Destroyed: Sims3\.|Out of World Object Found)/;
export function correctionLoss(xml: string): { sims: number; destroyed: number; outOfWorld: number } {
  const body = xml.match(/<Content>([\s\S]*?)(?:Loaded Assemblies:|<\/Content>)/)?.[1] ?? '';
  const l = body.split(/\r?\n/).map(x => x.trim()).filter(x => CORRECTION_LOSS.test(x));
  return { sims: l.filter(x => x.startsWith('SimDescription')).length, destroyed: l.filter(x => x.startsWith('Destroyed:')).length, outOfWorld: l.filter(x => x.startsWith('Out of')).length };
}
// scriptErrorsReport: the error under study (any regex matches the xml text)
export function reportedError(xml: string, res: string[]): boolean { return res.some(r => new RegExp(r).test(xml)); }
// scriptErrorsReportBefore (docs/330 §8.3): the repro step note (text in [...]) that ends the window in which a scriptErrorsReport match
// counts as studied; a match logged at or after that step's start counts as a new error (the off arm's expected throw, not the on arm's).
// XML Log-Time is local time; the job log's repro step lines are UTC time-of-day, dated by the log's first ISO stamp.
export function xmlLogTime(xml: string): number | null {
  const m = xml.match(/Log-Time:\s*(\d{1,2})\/(\d{1,2})\/(\d{4}) (\d{1,2}):(\d{2}):(\d{2})/);
  return m ? new Date(+m[3], +m[1] - 1, +m[2], +m[4], +m[5], +m[6]).getTime() : null;
}
// The job log is appended per run (a same-day rerun of the job adds to it): the LAST such step counts, dated by the last ISO stamp before it.
export function reproStepStart(jobLog: string, note: string): number | null {
  const esc = note.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const st = [...jobLog.matchAll(new RegExp(String.raw`^(\d{2}):(\d{2}):(\d{2}) repro \S+ step \S+ \[${esc}\]`, 'gm'))].at(-1);
  if (!st) return null;
  const iso = [...jobLog.slice(0, st.index).matchAll(/(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.\d+)?Z/g)].at(-1);
  if (!iso) return null;
  const base = Date.UTC(+iso[1], +iso[2] - 1, +iso[3]), t0 = base + ((+iso[4] * 60 + +iso[5]) * 60 + +iso[6]) * 1000;
  let t = base + ((+st[1] * 60 + +st[2]) * 60 + +st[3]) * 1000;
  if (t < t0 - 60_000) t += 86_400_000; // the step ran after midnight UTC
  return t;
}
export function studiedError(xml: string, res: string[], before?: number | null): boolean {
  if (!reportedError(xml, res)) return false;
  if (before === undefined) return true;
  const t = xmlLogTime(xml);
  return before !== null && t !== null && t < before; // window or Log-Time unknown: not studied (counts)
}

export const BARE_NAME = "^[A-Z][A-Za-z'.-]*( [A-Z][A-Za-z'.-]*)+$"; // a job's scriptErrorsAllow entry equal to this is section-checked
export function allowedCorrection(xml: string, allow: string[]): boolean {
  if (correctionOnly(xml)) return true;
  if (!allow.length) return false;
  if (/^\s*#\d+:\s*0x[0-9a-f]+/im.test(xml)) return false; // a stack frame is a real error
  // a "-- Dereferencing --" section only says what still held the destroyed object: left out, its header may also be the first line
  const body = xml.match(/<Content>([\s\S]*?)(?:Loaded Assemblies:|<\/Content>)/)?.[1]?.split(/--\s*Dereferencing\s*--/)[0];
  if (body === undefined) return false;
  const res = allow.map(s => ({ s, r: new RegExp(s) }));
  let head = '', n = 0; // the bare-name allow regex only counts under a "-- Recover Missing Logs --" header (a Sim name elsewhere is not the proven harmless case)
  for (const l of body.split(/\r?\n/).map(l => l.trim()).filter(Boolean)) {
    if (/^--.*--$/.test(l)) { head = l; continue; }
    n++;
    if (!res.some(({ s, r }) => r.test(l) && (s !== BARE_NAME || /^--\s*Recover Missing Logs\s*--$/i.test(head)))) return false;
  }
  return n > 0;
}
// names listed under "-- Recover Missing Logs --" (NRaas rebuilt a Sim our re-cloud faded): printed in the verdict, the harness has no list of swept Sims to check them against
export function recoverNames(xml: string): string[] {
  const body = xml.match(/<Content>([\s\S]*?)(?:Loaded Assemblies:|<\/Content>)/)?.[1]?.split(/--\s*Dereferencing\s*--/)[0] ?? '';
  let on = false; const out: string[] = [];
  for (const l of body.split(/\r?\n/).map(l => l.trim()).filter(Boolean)) { if (/^--.*--$/.test(l)) on = /^--\s*Recover Missing Logs\s*--$/i.test(l); else if (on && new RegExp(BARE_NAME).test(l)) out.push(l); }
  return out;
}
import { EA_PACKAGE_LOCK } from '../dump-locks.ts';
import { MARKER } from '../publish-public.ts';
import { clickLines, dumpHungGame, GUARD_MS, logTail, type ModeSnap, modeExit, modeSnap, noSafeButton, PKG_ABBA, pkgAbba } from './game-alive.ts';
import { defaultBranch } from '../default-branch.ts';
import { ATLAS_KIT_INI, selfCheck as atlasKitSelfCheck } from '../release/atlas-kit.ts';
import { checkAtlasSet, install as atlasSetInstall, planLine as atlasSetPlan, selfCheck as atlasSetSelfCheck, setWorld, stage as atlasSetStage, stagedWorldPath, type AtlasSet } from './atlas-set.ts';
import { BLOCKED as EXTRA_BLOCKED, extraAsiInstall, extraIni, extraLog, extraMarker, extraOwned, extraPending, extraSweep, strayAsi, INI_BAK, iniBackupRestore, iniBackupWrite, iniLine, selfCheck as extraAsiSelfCheck } from './extra-asi.ts';
import { strictArgs } from './listed-dialogs.ts';
import { BIN, configBin, s3mmFiles, EA_LAUNCHER, EA_URI, GAME_EXE, gameRunning, isSteamGame, killLeftovers, LAUNCH, logUntrackedGame, MACHINE, machineTag, relaunched, seenPids } from './game-exe.ts';
import { guardExit, killTree as treeKill, track } from '../proctree.ts';
import { checkCfg as checkFailFast, describe as describeFailFast, routingGuard, type FailFast } from './routing-failfast.ts';
import { checkRequire, flatDelta, jobRegexKeys, parseRequire, reproRegexErrors, startupDeltaLint, sumDeltas } from './fixes-require.ts';
import { liveRead } from './live-read.ts';
import { failed, preflight, PREFLIGHT_EXIT, report as preflightReport } from './preflight.ts';
import { parseHitchTasks } from './hitch-tasks.ts';
import { timingDeferredProblem, treeStamp } from '../selftest-lock.ts';
import { parseRule } from './frame-lead.ts';
import { abFixesClash } from './native-switches.ts';
import { checkLoop, ignoredKeys, ruleText, STOP_LINE, withRule, type Loop } from './repro-loop.ts';
import { drift, driftLine, failMode, logCopy, parseReuse, readSwitches, REUSE_DEFAULTS, reproItems, restoreSwitches, reuseBlock, snapshot, stableKey, subTag, type Extra, type ReproItem, type ReuseOpts, type WorldSnap } from './session-reuse.ts';
import { agentOpsFrom, reachProblems } from './reach-check.ts';
import { hookNeeded } from './world-coverage.ts';
import { bridgeGivenUp, bySaveGain, COMBASE_KEPT, groupBySave, groupCut, prefixKey, reloadStepAfter, SNAP_NAMES, leavesWorld, snapCut, snapPlan, type SnapName, parseRewindMode, rewindRequireFail, rewindRequireUnmet, SETTLE_S, queueRewind, REWIND_INI, rewindBlock, rewindExeState, rewindGroups, rewindReady, rewindSession, rewindSummary, startLine, switchDiff } from './queue-rewind.ts';
import { recordRefusals, REFUSALS } from './rewind-refusals.ts';
import { EXE as REWIND_EXE, pidOf, REWIND_ON, REWIND_PICK } from './rewind-smoke.ts';
const rewindExe = () => rewindExeState(REWIND_EXE);
import { saveForeground } from './focus-game.ts';
import { parseStory, smokeFails, storyFile } from './story-report.ts';
import { reapLine } from './reap-watchers.ts';
import { pinsOf, queueGate } from './gate-stamp.ts';
import { otherQueues } from './proc-role.ts';
import { binDone, binHold, binNote, binRecover, binStale, selfCheck as binMarkerSelfCheck } from './bin-marker.ts';
import { realProcs } from './track.ts';
import { clearJob, MAIN_ROOT, markJob, QUEUE_DIR, registerOwner, waitConsole, waitHold } from './hold.ts';
import { repinBoundary } from './repin.ts';
// mutant: ["audit failure ignored", "audit.status === 2 && process.env.TS3_AUDIT_EXIT !== '0' ? 2 : 0", "0"]
// mutant: ["repin boundary skipped", "if (rp) { log(`REPIN:", "if (false) { log(`REPIN:"]
// mutant: ["world coverage hook dropped", "if (hookNeeded(jobs)) { const wc", "if (false) { const wc"]
// mutant: ["world coverage not quiet", "world-coverage.ts'), '--quiet']", "world-coverage.ts'), '--update']"]
// mutant: ["world coverage diff not logged", "if (wc.stdout?.trim()) log(wc.stdout.trim())", "if (false) log(wc.stdout.trim())"]
// mutant: ["missing pins waived without --no-preflight", "!!values['dry-run'] && !!values['no-preflight']", "!!values['dry-run']"]
// mutant: ["missing pins never waived", "!!values['dry-run'] && !!values['no-preflight']", "false"]
// mutant: ["--only not passed to the audit", "resolve(file) + (values.only || values.from ?", "resolve(file) + (false ?"]
// mutant: ["a short unjudged load is not named", "rows.filter(r => +r[2] < +r[3])", "rows.filter(r => +r[2] > +r[3])"]
// mutant: ["the unjudged loads are not reported", "if (unjudged) row.verdict.push(", "if (false) row.verdict.push("]
// mutant: ["a written loss is allowed", "(lost=|objects=|unreadable)': 0", "(lost=|unreadable)': 0"]
// mutant: ["a travel save without its lots is allowed", "'cloudedsaveload: ERROR .*written as their page': 0,", ""]
// mutant: ["the barrier's net is allowed", "'save-barrier: native net fired': 0,", ""]
// mutant: ["a far-Sim audit stand-down is allowed", "  'farsim: stood down reason=audit': 0,", ""]
// mutant: ["every far-Sim stand-down is never-allowed", "'farsim: stood down reason=audit': 0", "'farsim: stood down reason=': 0"]
// mutant: ["never-allowed lines not checked", "...logForbidFails(everyLog, rules(", "...logForbidFails('', rules("]
// mutant: ["a lot limit is allowed", "  'lot-limit: (?!needed-load )\\\\S+ lot=0x\\\\w+ ': 0,", ""]
// mutant: ["a needed load fails the job too", "'lot-limit: (?!needed-load )\\\\S+ lot=0x\\\\w+ ': 0", "'lot-limit: \\\\S+ lot=0x\\\\w+ ': 0"]
// mutant: ["unrecovered page-ins not checked", "...unrecoveredFails(everyLog, rules(", "...unrecoveredFails('', rules("]
// mutant: ["a recovered page-in fails the job", "if (ok.test(lines[j])) return;", "if (false) return;"]
// mutant: ["recovery read before the failure", "for (let j = i + 1; j < lines.length", "for (let j = 0; j < lines.length"]
// mutant: ["a recovery in the next world counts", "j < lines.length && !WORLD_LOAD.test(lines[j]);", "j < lines.length;"]
// mutant: ["a control does not exempt an unrecovered line", "rules(NEVER_UNRECOVERED, false)", "NEVER_UNRECOVERED"]
// mutant: ["an unrecovered rule is no control key", "!Object.hasOwn(NEVER_LOG, k) && !Object.hasOwn(NEVER_UNRECOVERED, k)", "!Object.hasOwn(NEVER_LOG, k)"]
// mutant: ["another lot's page-in recovers it", "back.split('$LOT').join(m[1])", "back.split('$LOT').join('0x\\\\w+')"]
// mutant: ["collisions not forbidden", "  'clouded: identity collisions=[1-9]': 0,", ""]
// mutant: ["no collision is forbidden too", "'clouded: identity collisions=[1-9]': 0", "'clouded: identity collisions=': 0"]
// mutant: ["doubled objects not forbidden", "  'save-guard: lot=0x\\\\w+ doubled=[1-9]': 0,", ""]
// mutant: ["lost beside objects not forbidden", "  'save-guard: lot=0x\\\\w+ .*beside-lost=[1-9]': 0,", ""]
// mutant: ["a lost slot is allowed","  'clouded: ERROR slot-lost lot=0x\\\\w+ ': 0,",""]
// mutant: ["a set piece left out of its slot is allowed","  'cloudedborn: movieset-reslot lot=0x\\\\w+ .*ok=False': 0,",""]
// mutant: ["a second weather stone is allowed","  'stonercl: ERROR \\\\d+ weather stones after the page-in': 0,",""]
// mutant: ["a set piece put back fails the job",".*ok=False': 0",".*ok=': 0"]
// mutant: ["slot checks that threw are not reported","return reslot || threw ?","return reslot ?"]
// mutant: ["the slot report is dropped","if (slots) row.verdict.push(","if (false) row.verdict.push("]
// mutant: ["a grave without its dead Sim is allowed","'recloud: FAIL refs-lost lot=0x\\\\w+ lost=[1-9]': 0,",""]
// mutant: ["a control exempts every never-allowed line", "!Object.hasOwn(control, k) && Object.hasOwn(allow, k) === keep", "!Object.keys(control).length && Object.hasOwn(allow, k) === keep"]
// mutant: ["neverLogControl without the required line", "if (!((logRequire ?? {})[k] >= 1))", "if (false)"]
// mutant: ["neverLogAllow without its cause", "lines.slice(0, i).some(", "lines.some("]
// mutant: ["neverLogAllow for another lot", "c?.[1] === m[1]", "!!c"]
// mutant: ["neverLogControl without a reason", "if (typeof why !== 'string' || why.trim().length < 10)", "if (false)"]
// mutant: ["audit exit override ignored", "process.env.TS3_AUDIT_EXIT !== '0' ? 2", "true ? 2"]
import { skipFixedGate } from './skip-fixed.ts';
import { pending as modsPending, restoreMods, snapshotMods } from './mods-restore.ts';
import { resumeDue, sweepState } from './clouded-sweep.ts';
import { lotTypePairFails } from './lottype-pair.ts';
import { checkLine as playerCheckLine, guardStart as playerGuardStart, pending as playerPending, playerRewindOn, restore as playerRestore, rewindPairWhy, SAVE_STORE, WORLD_STORE } from './player-baseline.ts';
import { directLoadProof, parseLoadSplit } from './load-split.ts';
import { dayFails } from './story-day.ts';
import { load as loadRun, type Run } from './freeze-report.ts';
import { describePin, gameCpus, pinConfig, pinStatePending, restorePins, restoreSweep, startPinner, startSweep, sweepNote, sweepStatePending, type PinOpts } from './pin.ts';
import { earlyNoise, rowsOf, startMachineLoad, summarize as loadSummary } from './machine-load.ts';
import { jsonlRows, queueFile, rowTiming, timingText } from './run-verdict.ts';
import { loadRun as hitchRun, runIters, toolCosts, toolsOn, withBaseIni, flatIni } from './hitch-ab.ts';
import { eaRcIni } from '../ea-ini.ts';
import { mergeFile as mergeCallsites } from '../callsite-db.ts';
import { recordMemAtLoad, saveLines, memLine as memAtLoadLine } from './mem-at-load.ts';
import { agentSlot, pinJobs, restartPinned } from './agent-pin.ts';
import { agentDbProblem, eaEditionProblem, noEditionString, isGateQueue, asiCheck, asiVersion, fixesCheck, loadDb, logVersionCheck, packageTuning, testedBuild, type Build } from '../builds.ts';
import { community, defaultSpec as vanillaSpec, install as vanillaInstall, mfile as vanillaMf, ourModsSpec, problems as vanillaProblems, restore as vanillaRestore, vanilla as vanillaEnv } from './vanilla.ts';
import { PreGuard, offlineFails, parseNeeds, isPre } from './precheck.ts';
import { inventory as modInventory, modClash, MOD_SET_RE, scriptAsmLine } from '../mod-set.ts';

// An entry script: importing it starts nothing and fails by name (its run code is top-level and reads the importer's arguments). Node before 24.2 has no import.meta.main: no guard there, a real queue still starts.
// mutant: ["import starts the queue", "if (import.meta.main === false) throw", "if (false) throw"]
// mutant: ["gate answer ignored", "if (!r.ok) { console.error(`refusing to start: no gate pass", "if (false) { console.error(`refusing to start: no gate pass"]
// mutant: ["other queues ignored", "if (others.length) { console.error(`another queue", "if (false) { console.error(`another queue"]
if (import.meta.main === false) throw new Error('queue.ts is an entry script, not a module: run it with node');
const { values, positionals } = parseArgs({ allowPositionals: true, options: {
  'dry-run': { type: 'boolean' }, 'no-preflight': { type: 'boolean' }, 'no-publish': { type: 'boolean' }, from: { type: 'string' }, only: { type: 'string' }, rerun: { type: 'string' }, times: { type: 'string' }, 'self-check': { type: 'boolean' }, 'restore-content': { type: 'boolean' }, 'no-smoke': { type: 'boolean' }, 'agent-package': { type: 'string' }, 'stop-on-fail': { type: 'boolean' }, 'close-spotify': { type: 'boolean' }, port: { type: 'string', default: '47891' },
} });
const ROOT = resolve(import.meta.dirname, '..', '..');
const H = (f: string) => join(ROOT, 'tools', 'harness', f);
// asi "tested" = the newest master build set (builds.ts testedBuild): A/B baselines on "tested" move with master
const TESTED = testedBuild(loadDb()), TESTED_REL = `game-copy/${TESTED?.name ?? 'ts3native.asi.m-none-in-builds.json'}`, TESTED_ASI = join(ROOT, TESTED_REL);
const REPO_INI = join(ROOT, 'native', 'ts3native', 'ts3native.ini');
const OUT = join(ROOT, 'probe-out', 'queue');
const USER = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'); // as cycle.ts / install-fixes.ts
// next to the user folder (same volume, so moves are renames), outside Mods so the game never mounts it
const CONTENT_STASH = process.env.TS3_CONTENT_STASH ?? join(dirname(USER), 'The Sims 3 content-stash');
const CC_DIR = join(USER, 'Mods', 'Packages', 'cc-synth'); // ccSet packages while a job runs (manifest.json here = installed)
const MOD_DIR = join(USER, 'Mods', 'Packages', 'mod-set'); // modSet packages while a job runs (manifest.json here = installed)
const LIBRARY = join(USER, 'Library'), LOTS_MANIFEST = join(dirname(USER), 'The Sims 3 cc-lots.json'); // ccLots copies while a job runs
const FIXES_STATE = join(process.env.LOCALAPPDATA ?? join(homedir(), '.local', 'share'), 'ts3-fixes', 'state.json');
const base = `http://127.0.0.1:${values.port}`;
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
const ourModsMf = () => vanillaMf(ourModsSpec()); // exists = an ourMods false job's files are in the stash
const stamp = () => new Date().toISOString().slice(11, 19);
const log = (m: string) => console.log(`${stamp()} queue: ${m}`);
if (REWIND_PICK.from === 'main') log(`rewind-spike.exe: using the main checkout copy ${REWIND_PICK.exe} ${REWIND_PICK.why}`);
// Apex Radiance + RTX Remix bridge logs of one job (docs/67 §38): the bridge rewrites Bin/rtx-remix/logs at every launch and Apex
// appends to its log, so keep both before the next launch: <prefix>-bridge32.log, -bridge64.log, -ApexRadiance_LOG.txt (from apexOff)
const APEX_LOG = join(USER, 'Apex Radiance', 'ApexRadiance_LOG.txt'); // as turbo-compat.ts
// apexProfiler (docs/280): Apex's frame profiler at load (Developer build only: the public build compiles it out and refuses
// developer_mode); keys of ApexRadiance.toml set for the job and put back after it. Its Hitches.txt grows across sessions: the job's
// part is kept from the size at launch; FrameTimeline.csv is taken by profile-world.ts for a camera_sweep window.
const APEX_TOML = join(USER, 'Apex Radiance', 'ApexRadiance.toml'), APEX_HITCHES = join(USER, 'Apex Radiance', 'ApexRadiance_Hitches.txt');
export const APEX_PROFILER_KEYS = { 'ui.developer_mode': true, 'qol.frame_profiler.start_at_load': true, 'qol.frame_profiler.write_file': true };
export const APEX_PROFILER_STARTED = /\[FrameProfiler\] Timeline section \d+ starts/;
const sizeOf = (f: string) => { try { return statSync(f).size; } catch { return 0; } };
// head: the log's first bytes at launch. Apex truncates the log at each start, so a new session that outgrew the old size still
// counts as rewritten (2026-11-20 stbl-index bp-stbl-on-b: the copy began mid-line and lost the [StringTableIndex] On lines)
export const headOf = (f: string) => { try { return readFileSync(f).subarray(0, 64).toString('latin1'); } catch { return ''; } };
export function keepApexLogs(prefix: string, apexOff: number, bin = BIN, apexLog = APEX_LOG, hitches = APEX_HITCHES, hitchesOff = -1, head = ''): string[] {
  const kept: string[] = [];
  for (const b of ['bridge32.log', 'bridge64.log']) {
    const src = join(bin, 'rtx-remix', 'logs', b);
    if (existsSync(src)) { copyFileSync(src, `${prefix}-${b}`); kept.push(b); }
  }
  if (existsSync(apexLog)) {
    const buf = readFileSync(apexLog);
    const same = buf.length >= apexOff && buf.subarray(0, head.length).toString('latin1') === head;
    writeFileSync(`${prefix}-ApexRadiance_LOG.txt`, buf.subarray(same ? apexOff : 0)); // shorter or a new head = rewritten: all of it
    kept.push('ApexRadiance_LOG.txt');
  }
  if (hitchesOff >= 0 && sizeOf(hitches) > hitchesOff) { writeFileSync(`${prefix}-ApexRadiance_Hitches.txt`, readFileSync(hitches).subarray(hitchesOff)); kept.push('ApexRadiance_Hitches.txt'); }
  return kept;
}
// keep-crash-logging (docs/135; Lenovo 2026-11-23: a CRASH row had no ts3native.log copy): the moment a job crashed or hung, before triage,
// endGame or a relaunch can rewrite them: ts3native.log, the bridge logs, Apex's crash files and this job's ScriptError / xcpt files go to
// <prefix>-<name>. Every source is optional; returns the kept names. since = job start (ms).
export function keepCrashFiles(prefix: string, since: number, bin = BIN, user = USER, apexDir = join(USER, 'Apex Radiance')): string[] {
  const kept: string[] = [];
  const take = (src: string, name: string) => { try { if (existsSync(src)) { copyFileSync(src, `${prefix}-${name}`); kept.push(name); } } catch { /* best effort, the rest still goes */ } };
  take(join(bin, 'ts3native.log'), 'ts3native.log');
  for (const b of ['bridge32.log', 'bridge64.log']) take(join(bin, 'rtx-remix', 'logs', b), b);
  const fresh = (d: string, re: RegExp) => { try { return readdirSync(d).filter(n => re.test(n) && statSync(join(d, n)).mtimeMs >= since); } catch { return []; } };
  for (const d of new Set([apexDir, bin, user])) for (const n of fresh(d, /^ApexRadiance_Crash\./i)) take(join(d, n), n);
  for (const n of fresh(user, /^(ScriptError_.*\.xml|xcpt .*\.txt)$/i)) take(join(user, n), n);
  return kept;
}
let apexLogOff = 0, apexHitchesOff = -1, apexLogHead = ''; // Apex log / Hitches.txt size at the last launch (-1: no apexProfiler job), log head

// ---------------------------------------------------------------- pure parts (covered by --self-check)
// the "tested" source version: the release define only. ts3native.cpp's first define is the TS3N_RFTEST one ("0.36.189-rftest1",
// never a release), which made every "tested" job STALE and refused; pr-preflight.ts reads the same digits-only form
// the release define, suffix kept (the build tag 0.36.261-lanes1 left SRC_VERSION undefined on 2026-11-15, which turned the
// "tested" version check and the pin checks off); the TS3N_RFTEST define stays out
const SRC_VERSION_RE = /#define TS3NATIVE_VERSION "(\d+\.\d+\.\d+(?!\d|-rftest)[^"]*)"/;
// machine column / jsonl field only off the main machine: main-machine results stay byte-identical (docs/TESTING.md)
function machineCols(tag: string) { return tag ? { head: ' machine |', sep: '---|', cell: (m: string) => ` ${m} |` } : { head: '', sep: '', cell: (_m: string) => '' }; }
function machineField(tag: string): { machineTag?: string } { return tag ? { machineTag: tag } : {}; }
type Job = { id: string; neverLogControl?: Record<string, string>; neverLogAllow?: Record<string, NeverLogAllow>; note?: string; asi: string; atlasSet?: AtlasSet; extraAsi?: { asi: string; ini?: Record<string, string | number>; logRequire?: Record<string, number>; logForbid?: Record<string, number>; sha256?: string }; ini?: Record<string, string | number | boolean>; fixes?: { install?: string[]; uninstall?: string[] };
  save?: string; content?: string; ccSet?: string | string[]; ccLots?: string; clearUserDirs?: string[]; modSet?: string; run: { repro?: string; saveReload?: string[]; script?: string[]; matrix?: string[]; soak?: { minutes: number; speed?: string }; menuMemory?: { waitS?: number; draws?: number };
    profile?: { minutes: number; seed?: number; repro?: string; mainstack?: string; ab?: string; fixedwork?: number | boolean; abOnFirst?: boolean; slice?: number; taskstall?: number; routelockDiag?: boolean; inroom?: boolean; watchstalk?: boolean | 'worker'; livereads2?: boolean; f4b?: boolean; vres?: boolean; noEnv?: boolean; quitJobs?: boolean; envGuard?: boolean; travel?: string; loadWorld?: string }; routelock?: { minutes: number; speed?: string }; worldimage?: { captures: number; settleS?: number; gapS?: number; speed?: string }; age?: { days: number; checkpoint: number; keepAlive?: number | 'off'; save?: string }; rewindGames?: { n: number; profile: { minutes: number; seed?: number; fixesOn?: string; fixesOff?: string }; ab?: string } }; gameArgs?: string[]; launch?: 'direct' | 'menu'; defaultIni?: Record<string, string | number | boolean>; optionsIni?: Record<string, string | number | boolean>; s3ppIni?: Record<string, string | number | boolean>; s3ssToml?: Record<string, string | number | boolean>; apexProfiler?: boolean; apexToml?: Record<string, string | number | boolean>; dxvkConf?: Record<string, string | number | boolean>; d3d9Dll?: string; minCounters?: number; noiseCheck?: boolean; callSites?: boolean; releaseDefaults?: boolean; nativeRequire?: string; logRequire?: Record<string, number>; logForbid?: Record<string, number>; lotTypePair?: { eaMissing?: string[] }; apexLogRequire?: Record<string, number>; apexLogForbid?: Record<string, number>; routingFailFast?: FailFast; earlyGates?: EarlyGate[]; report?: string[]; stopQueueOnFail?: boolean; crashHunt?: boolean; scriptErrorsMax?: number; scriptErrorsAllow?: string[]; scriptErrorsReport?: string[]; scriptErrorsReportBefore?: string; timeoutMin?: number; pin?: false | PinOpts;
  needs?: string[]; recloudAuto?: true;
  logReport?: Record<string, string>; saveMatrix?: { fixes?: 'all' | 'shipped' }; regexCases?: Record<string, { match: string[]; noMatch: string[] }>; fixesBuild?: string; fixesPackage?: string; iniBase?: string; dogfood?: boolean; pinReason?: string; pairMismatch?: string; rerunOf?: string; retryOf?: string; sweepRewind?: boolean; sweepResumeOf?: string; kcOf?: string; expectHang?: string; shadowCheck?: boolean; quitsGame?: boolean; skipIfMissing?: boolean; ourMods?: false; recordGif?: RecordGif; memAtLoad?: boolean; rewind?: false; rewindRequire?: 'snapshot' | 'rewind'; rewindAt?: SnapName; foldGroup?: string; soloRepro?: string; checkAt?: 'end' | Record<string, 'end'>; expectFail?: boolean; expectFailSeen?: string; expectCrash?: string; agentPackage?: string; probeTestSqueeze?: true };

function checkRegexCases(cases: Record<string, { match?: unknown; noMatch?: unknown }>, res: string[], at: string, requireAll = true) {
  if (requireAll) for (const re of res) if (!cases[re]) throw new Error(`${at}: regexCases has no case for /${re}/`);
  for (const [re, c] of Object.entries(cases)) {
    if (requireAll && !res.includes(re)) throw new Error(`${at}: regexCases /${re}/ is no logRequire / logForbid / apexLogRequire / apexLogForbid key`);
    const ok = (l: unknown) => Array.isArray(l) && l.length > 0 && l.every(x => typeof x === 'string');
    if (!ok(c.match) || !ok(c.noMatch)) throw new Error(`${at}: regexCases /${re}/ needs match and noMatch lists of >= 1 line`);
    const r = new RegExp(re);
    for (const l of c.match as string[]) if (!r.test(l)) throw new Error(`${at}: regexCases /${re}/ does not match: ${l}`);
    for (const l of c.noMatch as string[]) if (r.test(l)) throw new Error(`${at}: regexCases /${re}/ matches a noMatch line: ${l}`);
  }
}

// A repinned queue that still requires the old build's version line FAILs a good run (mintpairs-1115-mm, z1-m1-*-master-1117b):
// every logRequire /^ts3native .../ must match the version line of the pinned asi's builds.json entry.
function versionPinMiss(j: { asi?: string; logRequire?: Record<string, number> }, builds: { name: string; version?: string }[]): string | undefined {
  const v = builds.find(b => b.name === (j.asi ?? '').split(/[\\/]/).pop())?.version;
  if (!v) return undefined;
  const line = `ts3native ${v} 2026-01-01 00:00:00`;
  const bad = Object.keys(j.logRequire ?? {}).find(re => /^\^ts3native /.test(re) && !new RegExp(re).test(line));
  return bad && `logRequire /${bad}/ does not match the pinned asi's version line "${line}" (docs/data/builds.json)`;
}
// A rebuilt fixesPackage without the queue's --on list loads with every required switch off (spawngate-repro-1207b: 0 of 47 kClouded*,
// so no born mark and every lot "not listed"): every logRequire /settings on: ... kX(, |$)/ needs kX on in the package's builds.json tuning.
// The other way round, a repin that dropped a variant package (bp-clouded-arrive 1209: clouded-cost-1208m-arrive -> clouded-cost-1208n,
// kCloudedVenues back on, the lever-off premise gone): every logForbid /settings on: ... kX(, |$)/ needs kX off there.
function tuningPinMiss(j: { fixesPackage?: string; logRequire?: Record<string, number>; logForbid?: Record<string, number> }, builds: { name: string; tuning?: Record<string, unknown> }[]): string | undefined {
  const t = builds.find(b => b.name === (j.fixesPackage ?? '').split(/[\\/]/).pop())?.tuning;
  if (!t) return undefined;
  const sw = (m?: Record<string, number>) => Object.keys(m ?? {}).map(re => /settings on: .*?\b(k\w+)\(, \|\$\)/.exec(re)?.[1]).filter((k): k is string => !!k);
  const off = sw(j.logRequire).filter(k => t[k] === undefined || t[k] === false), on = sw(j.logForbid).filter(k => t[k] === true);
  const list = (ks: string[]) => `${ks.slice(0, 5).join(', ')}${ks.length > 5 ? ', ...' : ''}`;
  const miss = [off.length ? `${off.length} logRequire'd switch(es) off in its builds.json tuning: ${list(off)} (rebuild with build-fixes.ts --on)` : '',
    on.length ? `${on.length} logForbid'den switch(es) on in its builds.json tuning: ${list(on)} (pin the variant built with them off, e.g. <set>-arrive)` : ''].filter(Boolean);
  return miss.length ? `fixesPackage ${j.fixesPackage} has ${miss.join('; ')}` : undefined;
}

// every top-level job key queue.ts reads (Job type plus the optional extras); anything else is a typo or a profile key at the wrong level
const JOB_KEYS = new Set(['id', 'recloudAuto', 'foldGroup', 'soloRepro', 'needs', 'lotTypePair', 'memAtLoad', 'sweepRewind', 'sweepResumeOf', 'atlasRequires', 'preflightGone', 'preflightExternal', 'clearUserDirs', 'atlasSet', 'dogfood', 'quitsGame', 'note', 'expectHang', 'asi', 'ini', 'defaultIni', 'optionsIni', 's3ppIni', 's3ssToml', 'apexProfiler', 'apexToml', 'dxvkConf', 'd3d9Dll', 'gameArgs', 'launch', 'fixes', 'fixesBuild', 'fixesPackage', 'iniBase', 'scriptErrorsAllow', 'fixesRequire', 'save', 'content', 'ccSet', 'ccLots', 'modSet', 'callSites', 'run', 'saveMatrix', 'pin', 'pinReason', 'rerunOf', 'shadowCheck', 'timeoutMin', 'minCounters', 'nativeRequire', 'logRequire', 'logForbid', 'logReport', 'neverLogControl', 'apexLogRequire', 'apexLogForbid', 'regexCases', 'noiseCheck', 'earlyGates', 'report', 'routingFailFast', 'scriptErrorsMax', 'scriptErrorsReport', 'scriptErrorsReportBefore', 'stopQueueOnFail', 'crashHunt', 'reuseSession', 'rewind', 'releaseDefaults', 'skipIfMissing', 'ourMods', 'agentArm', 'recordGif', 'rewindRequire', 'rewindAt', 'checkAt', 'expectFail', 'expectFailSeen', 'expectCrash', 'agentPackage', 'extraAsi', 'probeTestSqueeze', 'neverLogAllow', 'pairMismatch']);
// ---- vanilla mode (docs/236): what a job may not ask for without ts3native/ts3fixes, and the checks the row names as N/A
// results md cell: at most `max` chars, cut at an item boundary (", " / "; " / "<br>") and marked, never inside a number
// (docs/277 §1: the cut at 400 turned aut_l0_pairn_hh 397 / 3163 into "3" / "316"; full values stay in the jsonl row)
export const mdCell = (x: string, max = 400) => {
  const t = x.replace(/\|/g, '/').replace(/\r?\n/g, '<br>');
  if (t.length <= max) return t;
  const head = t.slice(0, max), at = Math.max(head.lastIndexOf(', '), head.lastIndexOf('; '), head.lastIndexOf('<br>'));
  return `${at > 0 ? head.slice(0, at) : head} [cut: full row in the jsonl]`;
};
// docs/416: the in-play re-cloud trigger re-clouds lots on its own; a job that does not test it runs with it off (job key
// recloudAuto: true or a "recloud-auto:" harness step anywhere in the job's run turns it on). null = no ts3fixes in the job
export function recloudAutoFor(j: { recloudAuto?: true; run?: unknown }, noOurs: boolean): boolean | null {
  if (noOurs) return null;
  return j.recloudAuto === true || JSON.stringify(j.run ?? {}).includes('recloud-auto:');
}

export const VANILLA_NA = ['asi build check', 'ts3fixes build check', 'ts3native.log version gate', 'ts3native.ini features', 'hook FAIL lines and route hook state', 'counter gate and /native counters', 'ts3fixes activity'];
// "ourMods": false: a plain profile window or one repro (queue repros run --no-load, so no restart; its steps must not need ts3fixes); anything
// that needs ts3native or ts3fixes, or restarts the game inside the job (cycle.ts would reinstall ts3fixes), is refused. Also the quit-cycle
// script (exit-crash arms, docs/67 §47): ts3agent calls only (autopilot, save_game, quit_game), and the game quits, so nothing restarts in the job
const QUIT_SCRIPT = (j: Job) => Array.isArray((j.run as any).script) && (j.run as any).script[0] === 'quit-cycle.ts';
export const OURMODS_NA = VANILLA_NA.filter(c => c !== 'ts3fixes activity');
export function ourModsRefusals(j: Job): string[] {
  const out = vanillaRefusals({ ...j, run: { ...j.run, profile: undefined } });
  const kinds = Object.keys(j.run);
  if (QUIT_SCRIPT(j) && kinds.length === 1) { if (!j.quitsGame) out.push('quit-cycle.ts without quitsGame'); }
  else {
    if (!j.run.profile && !j.run.repro) out.push('no run.profile');
    if (kinds.length > 1 || kinds.some(k => k !== 'profile' && k !== 'repro')) out.push('a run kind besides profile');
  }
  for (const k of ['repro', 'repros', 'ab', 'fixesOn', 'fixesOff', 'fixesReport', 'fixesRequire', 'untilCompares', 'frameLead', 'hitchTasks']) if ((j.run.profile as any)?.[k] !== undefined) out.push(`run.profile.${k}`);
  for (const k of ['reuseSession', 'd3d9Dll', 'iniBase'] as const) if (j[k] !== undefined) out.push(k);
  return out;
}
// launch "direct" (Apex Radiance's launcher path, Boundless Atlas docs/027 B5): the probe starts the game with -worldFile:"<save>.sims3"
// and cycle.ts --direct only waits for that world. Refused where the job needs the menu or cannot pass the switch.
export const isDirect = (j: Job) => j.launch === 'direct';
export function launchRefusals(j: Job, launch = values['self-check'] ? 'direct' : LAUNCH) /* the self-check runs on any edition */: string[] {
  if (j.launch === undefined || j.launch === 'menu') return [];
  if (j.launch !== 'direct') return [`launch must be "direct" or "menu", not ${JSON.stringify(j.launch)}`];
  const out: string[] = [];
  if (!j.save || /^menu$/i.test(j.save)) out.push('a job-level save (not "menu"): the switch names the save to load');
  else if (/\.world$/i.test(j.save) || j.save.includes('"')) out.push(`save ${j.save}: a .sims3 save name without quotes (a new game from a .world needs the menu)`);
  if (j.run?.menuMemory) out.push('run.menuMemory (measures the menu)');
  if ((j as any).agentArm) out.push('agentArm (arms at the menu before load_save)');
  if (j.gameArgs?.some(a => /^-worldfile:/i.test(a))) out.push('a -worldFile in gameArgs (the queue writes it)');
  if (launch === 'ea') out.push('TS3_LAUNCH=ea (EALauncher.exe passes no game arguments)');
  return out;
}
// the proof of a clean baseline: no ts3native in the process, ts3fixes never started (Fixes.Apply sets ts3fixes.applied first), no counter
// above 0 (the agent reads them from ts3fixes' array; without it a zero array, and -1 for rates). Switches are booleans with defaults: not activity
// fixesOnDisk: Mods/Packages still holds a ts3fixes*.package. No patches reply is then UNKNOWN; with the package gone from
// disk it is the expected answer (nothing loads ts3fixes), so it counts as absent (exit-crash-1127-apexalone, 2026-11-27)
export function ourModsFails(x: { logExists: boolean; native: unknown[]; patches: any[]; fixesOnDisk?: boolean }): string[] {
  const out = new Set<string>();
  if (x.logExists) out.add('Bin/ts3native.log written: ts3native loaded');
  for (const c of x.native) if (c !== null && c !== undefined) out.add(`/native answered (${JSON.stringify(c).slice(0, 80)}): ts3native loaded`);
  for (const p of x.patches) {
    if (!p) { if (x.fixesOnDisk !== false) out.add('UNKNOWN: no patches reply, ts3fixes not proven absent'); continue; }
    if (p.applied !== null && p.applied !== undefined) out.add('ts3fixes.applied set: ts3fixes ran');
    const busy = Object.entries(p).filter(([, v]) => typeof v === 'number' ? v > 0 : Array.isArray(v) ? v.length > 0 : typeof v === 'string' && v !== '').map(([k, v]) => `${k} ${typeof v === 'number' ? v : '[...]'}`);
    if (busy.length) out.add(`ts3fixes activity: ${busy.slice(0, 12).join(', ')}`);
  }
  return [...out];
}
// same file rule as vanilla.ts ourModsSpec stashing (Mods/Packages/ts3fixes*.package); an unreadable folder counts as present
export const fixesPackagesOnDisk = (dir: string): boolean => { try { return readdirSync(dir).some(f => /^ts3fixes.*\.package$/i.test(f)); } catch { return true; } };
export function vanillaRefusals(j: Job): string[] {
  const out: string[] = [];
  if (j.asi !== 'none') out.push(`asi "${j.asi}" (vanilla jobs say "none")`);
  if (Object.keys(j.ini ?? {}).length) out.push('ini');
  for (const k of ['agentPackage', 'fixes', 'fixesBuild', 'fixesPackage', 'fixesRequire', 'minCounters', 'nativeRequire', 'logRequire', 'logForbid', 'apexLogRequire', 'apexLogForbid', 'earlyGates', 'routingFailFast', 'saveMatrix', 'callSites', 'releaseDefaults'] as const)
    if ((j as any)[k] !== undefined) out.push(k);
  for (const k of ['profile', 'routelock', 'worldimage'] as const) if ((j.run as any)[k]) out.push(`run.${k}`);
  return out;
}
// autopilot poll in place of the ts3native.log click lines: the same `blocked` dialog in two polls in a row is a live block; the
// "Saving..." text stays in `blocked` after a save (docs/236 finding 2) and is not one
// docs/236 Round 6: a safe-default click is a WARN in the job verdict (the run goes on); click log lines look like `<time> <title> -> #3 cancel (safe default; buttons: ...)`
export const safeDefaultWarns = (lines: string[]): string[] => lines.filter(l => /\((safe default|speech answer)[;)]/.test(l)).map(l => l.replace(/^\d\d:\d\d:\d\d /, '').replace(/^.*ap click: /, ''));
// the agent's never-drained click history (`autopilot` reply `history`, lines `HH:MM:SS text` in UTC) minus the lines the click file already has (ignoring the time)
export const missingHistory = (hist: string[], fileLines: string[]): string[] => {
  const have = new Set(fileLines.map(l => l.replace(/^\d\d:\d\d:\d\d /, '').replace(/^.*ap click: /, '')));
  return hist.filter(l => !have.has(l.replace(/^\d\d:\d\d:\d\d /, '')));
};
export const vanillaBlock = (prev: string | null, cur: string | null): string => cur && cur === prev && !/nothing clicked: 'Saving/.test(cur) ? cur : '';
// docs/236 Round 7: a window with no buttons at all ("Entering Create a Household...", a transition text) has nothing to click; it is a block only
// when it stays (sinceMs = how long the same empty-button text has been there), not on two polls in a row
export const emptyButtons = (cur: string | null): boolean => !!cur && /buttons: *$/.test(cur);
export const vanillaBlockFor = (prev: string | null, cur: string | null, sinceMs: number): string => emptyButtons(cur) && sinceMs <= 2 * GUARD_MS ? '' : vanillaBlock(prev, cur);

// run.rewindGames (docs/270 §9.2): n games from one world load on the patched RTX Remix bridge (Bin state apex-rewind). After the
// load: route worker parked, game paused, probe agent out, `rewind-spike serve` snapshot, agent back. Each game: one profile-world.ts
// window without a Frida session of its own, its counters and its ts3native.log slice read (the log is not rolled back), then
// park, pause, agent out, rewind to the snapshot for the next game. ab: patches switches on in the on games (--fixes-on) and off
// in the off games (--fixes-off), in ABBA order. A refused (code 2) or fatal (code 3) rewind reloads the world, takes a new
// snapshot and marks the game row reloaded.
export const REWIND_PROFILE_KEYS = ['minutes', 'seed', 'fixesOn', 'fixesOff', 'noEnv', 'envGuard', 'quitJobs'];
export const rewindArms = (n: number, ab?: string): ('on' | 'off' | '')[] => Array.from({ length: n }, (_, i) => (!ab ? '' : i % 4 === 0 || i % 4 === 3 ? 'off' : 'on'));
export const rewindGameProfile = (p: any, ab: string | undefined, arm: string) => ({ ...p, noProf: true, noSamplers: true, noFrames: true,
  ...(arm === 'on' ? { fixesOn: [p.fixesOn, ab].filter(Boolean).join(',') } : arm === 'off' ? { fixesOff: [p.fixesOff, ab].filter(Boolean).join(',') } : {}) });
function checkRewindGames(j: any, at: string) {
  const g = j.run.rewindGames, p = g?.profile, sp = (v: unknown) => (v === undefined ? [] : String(v).split(','));
  if (typeof g !== 'object' || !g || Object.keys(g).some(k => !['n', 'profile', 'ab'].includes(k))) throw new Error(`${at}: run.rewindGames takes n, profile and ab`);
  if (!(Number.isInteger(g.n) && g.n >= 1 && g.n <= 12)) throw new Error(`${at}: run.rewindGames.n must be 1..12 games`);
  if (!(p?.minutes > 0)) throw new Error(`${at}: run.rewindGames.profile.minutes must be > 0`);
  const extra = Object.keys(p).filter(k => !REWIND_PROFILE_KEYS.includes(k));
  if (extra.length) throw new Error(`${at}: run.rewindGames.profile takes only ${REWIND_PROFILE_KEYS.join(', ')} (no Frida session beside a rewind): ${extra.join(', ')}`);
  if (p.seed !== undefined && !Number.isInteger(p.seed)) throw new Error(`${at}: run.rewindGames.profile.seed must be an integer`);
  for (const k of ['noEnv', 'envGuard', 'quitJobs']) if (p[k] !== undefined && typeof p[k] !== 'boolean') throw new Error(`${at}: run.rewindGames.profile.${k} must be true or false`);
  for (const [k, v] of [['ab', g.ab], ['profile.fixesOn', p.fixesOn], ['profile.fixesOff', p.fixesOff]]) if (v !== undefined && !/^[a-z0-9]+(,[a-z0-9]+)*$/.test(String(v))) throw new Error(`${at}: run.rewindGames.${k} must be comma-separated switch names`);
  const twice = abFixesClash(sp(g.ab), sp(p.fixesOn), sp(p.fixesOff));
  if (twice.length) throw new Error(`${at}: run.rewindGames ab / fixesOn / fixesOff name the switch ${twice.join(',')} twice`);
  if (Number(j.ini?.['Rewind.Park']) !== 1 || Number(j.ini?.['Rewind.Offline']) !== 1) throw new Error(`${at}: run.rewindGames needs ini Rewind.Park 1 and Rewind.Offline 1 (route worker parks, no wininet pool work: docs/270 §19, §22)`);
  if (j.callSites) throw new Error(`${at}: run.rewindGames: callSites must stay off (int3 traps and their handler across a rewind, docs/270 §21)`);
  if (!j.save || j.save === 'menu') throw new Error(`${at}: run.rewindGames needs a save to load`);
  if (j.reuseSession) throw new Error(`${at}: run.rewindGames takes no reuseSession (the next job would get a rewound game)`);
}
// docs/410 §3: queue-level independentJobs (boolean, default false); a queue-level stopQueueOnFail true contradicts it
export function independentJobs(json: unknown): boolean {
  if (Array.isArray(json) || (json as any)?.independentJobs === undefined) return false;
  const v = (json as any).independentJobs;
  if (typeof v !== 'boolean') throw new Error('queue independentJobs must be true or false');
  if (v && (json as any).stopQueueOnFail === true) throw new Error('queue independentJobs true and stopQueueOnFail true contradict each other (independent jobs never stop the queue on a FAIL)');
  return v;
}
export function parseQueue(json: unknown): Job[] {
  const jobs = Array.isArray(json) ? json : (json as any)?.jobs;
  if (!Array.isArray(jobs) || !jobs.length) throw new Error('queue: expected a non-empty list of jobs (or { "jobs": [...] })');
  const seen = new Set<string>();
  if (!Array.isArray(json)) parseRewindMode((json as any).rewind, 'queue rewind');
  if (!Array.isArray(json) && (json as any).rewindGroupBySave !== undefined && typeof (json as any).rewindGroupBySave !== 'boolean') throw new Error('queue rewindGroupBySave must be true or false');
  const indep = independentJobs(json);
  // queue-level regexCases were never tested: an unescaped "(gcgMode 0)" key FAILed bp-gcsub-smoke (gc-subtimers-measure-1118).
  // Lines only: queue-level cases also cover regexes outside logRequire/logForbid (earlyGates, older keys).
  if (!Array.isArray(json) && (json as any).regexCases !== undefined) checkRegexCases((json as any).regexCases, [], 'queue', false);
  for (const [i, j] of jobs.entries()) {
    const at = `job ${i + 1}${j?.id ? ` (${j.id})` : ''}`;
    if (typeof j?.id !== 'string' || !/^[\w.-]+$/.test(j.id)) throw new Error(`${at}: id must be letters, digits, . _ -`);
    if (seen.has(j.id)) throw new Error(`${at}: duplicate id`);
    seen.add(j.id);
    if (typeof j.asi !== 'string' || !j.asi) throw new Error(`${at}: asi must be "tested" or a path`);
    // fail fast (2026-11-01: job-level fixesOff was ignored, the rhoff arm ran with rabbit-hole routing on): only known job keys; profile keys at job level are named
    for (const k of Object.keys(j)) if (!JOB_KEYS.has(k)) throw new Error(`${at}: unknown job key "${k}"${/^(fixesOn|fixesOff|fixesReport|ab|abOnFirst|seed|minutes|slice|noSamplers|repros|repro|hitchTasks|frameLead|story)$/.test(k) ? ' (belongs in run.profile)' : ''}`);
    if (j.rewindAt !== undefined && !(SNAP_NAMES as readonly string[]).includes(j.rewindAt)) throw new Error(`${at}: rewindAt must be one of ${SNAP_NAMES.join(', ')} (docs/270 §51)`);
    if (j.rewindAt !== undefined && !(j.save === 'menu' && j.run?.repro)) throw new Error(`${at}: rewindAt needs a save "menu" repro job (docs/270 §51)`);
    if (j.fixesBuild === undefined && !Array.isArray(json) && (json as any).fixesBuild !== undefined) j.fixesBuild = (json as any).fixesBuild; // queue-level default
    if (j.fixesBuild !== undefined && !(typeof j.fixesBuild === 'string' && /^[\w.+-]+$/.test(j.fixesBuild))) throw new Error(`${at}: fixesBuild must be a ts3fixes name from docs/data/builds.json`);
    for (const k of Object.keys(j.ini ?? {})) if (!/^\w+\.\w+$/.test(k)) throw new Error(`${at}: ini key "${k}" must be Section.Key`);
    for (const k of Object.keys(j.defaultIni ?? {})) if (!/^\w+\.\w+$/.test(k)) throw new Error(`${at}: defaultIni key "${k}" must be Section.Key`);
    for (const k of Object.keys(j.s3ppIni ?? {})) if (!/^\w+\.\w+$/.test(k)) throw new Error(`${at}: s3ppIni key "${k}" must be Section.Key`);
    for (const k of Object.keys(j.optionsIni ?? {})) if (!/^options\.\w+$/.test(k)) throw new Error(`${at}: optionsIni key "${k}" must be options.<key>`);
    for (const k of Object.keys(j.s3ssToml ?? {})) if (!/^\w+(\.\w+)+$/.test(k)) throw new Error(`${at}: s3ssToml key "${k}" must be table.key (e.g. patches.LotStreamingOptimizations.enabled)`);
    if (j.apexProfiler !== undefined && j.apexProfiler !== true) throw new Error(`${at}: apexProfiler is true or left out`);
    for (const k of Object.keys(j.apexToml ?? {})) if (!/^\w+(\.\w+)+$/.test(k)) throw new Error(`${at}: apexToml key "${k}" must be table.key (e.g. patches.StringTableIndex.enabled)`);
    if (j.ourMods !== undefined) { // refused here, so a --dry-run shows it too
      if (j.ourMods !== false) throw new Error(`${at}: ourMods is false or left out`);
      const bad = ourModsRefusals(j); if (bad.length) throw new Error(`${at}: ourMods false refuses: ${bad.join(', ')}`);
    }
    if (j.d3d9Dll !== undefined && !(typeof j.d3d9Dll === 'string' && /^[\w.\/-]+\.dll$/.test(j.d3d9Dll) && !j.d3d9Dll.includes('..'))) throw new Error(`${at}: d3d9Dll must be a repo-relative .dll path`);
    for (const k of Object.keys(j.dxvkConf ?? {})) if (!/^\w+\.\w+$/.test(k)) throw new Error(`${at}: dxvkConf key "${k}" must be component.option (e.g. d3d9.textureMemory)`);
    if (j.extraAsi !== undefined) {
      const x = j.extraAsi, name = typeof x?.asi === 'string' ? basename(x.asi) : '';
      if (!(typeof x?.asi === 'string' && /^[\w.\/-]+\.asi$/i.test(x.asi) && !x.asi.includes('..') && !x.asi.startsWith('/')) || !/^[\w-]+\.asi$/i.test(name) || EXTRA_BLOCKED.test(name)) throw new Error(`${at}: extraAsi.asi must be a repo-relative path to <name>.asi (not ts3native, ApexRadiance or Turbo)`);
      for (const k of Object.keys(x)) if (!['asi', 'ini', 'logRequire', 'logForbid', 'sha256'].includes(k)) throw new Error(`${at}: extraAsi has unknown key "${k}"`);
      if (x.ini !== undefined && (typeof x.ini !== 'object' || x.ini === null || Array.isArray(x.ini))) throw new Error(`${at}: extraAsi.ini must be an object of "Section.Key": value`);
      for (const [k, v] of Object.entries(x.ini ?? {})) if (!/^\w+\.\w+$/.test(k) || !(typeof v === 'string' ? /^[^\r\n]*$/.test(v) : typeof v === 'number' && Number.isFinite(v))) throw new Error(`${at}: extraAsi.ini key "${k}" must be Section.Key with a one-line string or a number`);
      if (!(typeof x.sha256 === 'string' && /^[0-9a-f]{64}$/i.test(x.sha256))) throw new Error(`${at}: extraAsi.sha256 is required: 64 hex digits (the pin of the module copied into Bin)`);
      // a release job stages Atlas as a player gets it: [Kit] Release=1 (StripProve bypasses refused, tools/release/atlas-kit.ts)
      if (/^atlas\.asi$/i.test(name) && releaseDefaults(j as Job)) {
        if (x.ini?.['Kit.Release'] !== undefined && x.ini['Kit.Release'] !== 1) throw new Error(`${at}: a release job stages Atlas with [Kit] Release=1 (extraAsi.ini Kit.Release is ${x.ini['Kit.Release']})`);
        x.ini = { ...x.ini, ...ATLAS_KIT_INI };
      }
      for (const [re, n] of Object.entries(x.logRequire ?? {})) { new RegExp(re); if (!(Number.isInteger(n) && (n as number) > 0)) throw new Error(`${at}: extraAsi.logRequire "${re}" must map to a line count >= 1`); }
      for (const [re, n] of Object.entries(x.logForbid ?? {})) { new RegExp(re); if (!(Number.isInteger(n) && (n as number) >= 0)) throw new Error(`${at}: extraAsi.logForbid "${re}" must map to an integer >= 0`); }
    }
    if (j.gameArgs && !(Array.isArray(j.gameArgs) && j.gameArgs.every((x: unknown) => typeof x === 'string' && x.startsWith('-')))) throw new Error(`${at}: gameArgs must be a list of -switches`);
    { const lr = launchRefusals(j); if (lr.length) throw new Error(`${at}: launch direct refuses: ${lr.join("; ")}`); }
    for (const k of ['install', 'uninstall']) if (j.fixes?.[k] && !Array.isArray(j.fixes[k])) throw new Error(`${at}: fixes.${k} must be a list of ids`);
    const kinds = Object.keys(j.run ?? {}).filter(k => ['repro', 'matrix', 'soak', 'menuMemory', 'profile', 'routelock', 'worldimage', 'age', 'saveReload', 'script', 'rewindGames'].includes(k));
    if (kinds.length !== 1 || Object.keys(j.run).length !== 1) throw new Error(`${at}: run needs exactly one of repro, matrix, soak, menuMemory, profile, routelock, worldimage, age, saveReload, script, rewindGames`);
    if (j.run.script !== undefined && !(Array.isArray(j.run.script) && j.run.script.every((x: unknown) => typeof x === 'string') && /^[\w-]+\.ts$/.test(j.run.script[0] ?? ''))) throw new Error(`${at}: run.script must be ["<tools/harness script>.ts", args...]`);
    if (j.quitsGame !== undefined && (j.quitsGame !== true || !j.run.script || j.reuseSession)) throw new Error(`${at}: quitsGame must be true, with run.script and no reuseSession (the script quits the game)`);
    if (j.run.saveReload !== undefined && !(Array.isArray(j.run.saveReload) && j.run.saveReload.every((x: unknown) => typeof x === 'string'))) throw new Error(`${at}: run.saveReload must be a list of save-reload.ts args`);
    if (j.run.worldimage) {
      const w = j.run.worldimage;
      if (!(Number.isInteger(w.captures) && w.captures > 0)) throw new Error(`${at}: run.worldimage.captures must be a positive integer`);
      for (const k of ['settleS', 'gapS']) if (w[k] !== undefined && !(Number(w[k]) >= 0)) throw new Error(`${at}: run.worldimage.${k} must be >= 0 seconds`);
      if (w.speed && !['normal', 'fast', 'ultra'].includes(w.speed)) throw new Error(`${at}: run.worldimage.speed must be normal, fast or ultra`);
      if (!j.save || j.save === 'menu') throw new Error(`${at}: worldimage needs a save to load`);
      if (Number(j.ini?.['WorldImage.Enabled']) !== 1) throw new Error(`${at}: worldimage needs ini WorldImage.Enabled=1`);
      // images hold the game's whole memory, personal data included: only under the repo's ignored game-copy/ folder
      if (j.ini['WorldImage.OutDir'] !== undefined && !underGameCopy(String(j.ini['WorldImage.OutDir']))) throw new Error(`${at}: WorldImage.OutDir must be under game-copy/ (images hold personal data)`);
      if (Number(j.ini['WorldImage.MaxCaptures'] ?? 5) < w.captures) throw new Error(`${at}: WorldImage.MaxCaptures is below run.worldimage.captures`);
    }
    // argument captures hold game state: only under the repo's ignored probe-out/ (docs/537 §17)
    if (j.ini?.['MonoJit.CaptureFile'] !== undefined && !/^probe-out[\\/][^:]*$/.test(String(j.ini['MonoJit.CaptureFile']))) throw new Error(`${at}: MonoJit.CaptureFile must be a relative path under probe-out/`);
    if (j.run.age) {
      const a = j.run.age;
      if (!(Number.isInteger(a.days) && a.days > 0)) throw new Error(`${at}: run.age.days must be a positive integer`);
      if (!(Number.isInteger(a.checkpoint) && a.checkpoint >= 0)) throw new Error(`${at}: run.age.checkpoint must be an integer >= 0 (0 = none)`);
      if (a.keepAlive !== undefined && a.keepAlive !== 'off' && typeof a.keepAlive !== 'number') throw new Error(`${at}: run.age.keepAlive must be a number or "off"`);
      if (a.save !== undefined && !(typeof a.save === 'string' && /^[\w.-]+$/.test(a.save))) throw new Error(`${at}: run.age.save must be letters, digits, . _ -`);
      // age-save.ts saves under this name: it must never be a baseline (the loaded save is only read)
      if (/^baseline-/i.test(a.save ?? j.id)) throw new Error(`${at}: run.age.save (default the job id) must not start with Baseline-`);
      if (!j.save || j.save === 'menu') throw new Error(`${at}: age needs a save to load`);
    }
    if (j.run.repro !== undefined && typeof j.run.repro !== 'string') throw new Error(`${at}: run.repro must be a repro id`);
    if (j.run.matrix !== undefined && !Array.isArray(j.run.matrix)) throw new Error(`${at}: run.matrix must be a list of save-matrix.ts args`);
    // saveMatrix.fixes -> save-matrix.ts --fixes: "shipped" = release mode (save fixes as the shipped ini set them, routing features compared)
    if (j.saveMatrix !== undefined && (!j.run.matrix || !['all', 'shipped'].includes(String(j.saveMatrix?.fixes)))) throw new Error(`${at}: saveMatrix needs run.matrix and fixes "all" or "shipped"`);
    if (j.run.soak && !(j.run.soak.minutes > 0)) throw new Error(`${at}: run.soak.minutes must be > 0`);
    if (j.run.profile && !(j.run.profile.minutes > 0)) throw new Error(`${at}: run.profile.minutes must be > 0`);
    if (j.run.profile?.seed !== undefined && !Number.isInteger(j.run.profile.seed)) throw new Error(`${at}: run.profile.seed must be an integer`);
    if (j.run.profile?.repro !== undefined && typeof j.run.profile.repro !== 'string') throw new Error(`${at}: run.profile.repro must be a repro id`);
    if (j.run.profile?.ab !== undefined && !/^[a-z0-9]+(,[a-z0-9]+)*$/.test(String(j.run.profile.ab))) throw new Error(`${at}: run.profile.ab must be comma-separated switch names`);
    if (j.run.profile?.fixesReport !== undefined && !/^[A-Za-z0-9_]+(,[A-Za-z0-9_]+)*$/.test(String(j.run.profile.fixesReport))) throw new Error(`${at}: run.profile.fixesReport must be comma-separated counter name prefixes`);
    if (j.run.profile?.fixesOff !== undefined && !/^[a-z0-9]+(,[a-z0-9]+)*$/.test(String(j.run.profile.fixesOff))) throw new Error(`${at}: run.profile.fixesOff must be comma-separated switch names`);
    if (j.run.profile?.fixesRequire !== undefined) parseRequire(String(j.run.profile.fixesRequire));
    if (j.run.profile?.hitchTasks !== undefined) parseHitchTasks(j.run.profile.hitchTasks);
    if (j.run.profile?.frameLead !== undefined) parseRule(JSON.stringify(j.run.profile.frameLead));
    if (j.run.profile?.fixesOn !== undefined && !/^[a-z0-9]+(,[a-z0-9]+)*$/.test(String(j.run.profile.fixesOn))) throw new Error(`${at}: run.profile.fixesOn must be comma-separated switch names`);
    if (j.run.profile?.untilCompares !== undefined && !(Number.isInteger(j.run.profile.untilCompares) && j.run.profile.untilCompares > 0)) throw new Error(`${at}: run.profile.untilCompares must be a positive integer`);
    // the check profile-world.ts makes after the load, here before the game starts (2026-11-04: it cost a 3-minute launch)
    { const sp = (v: unknown) => (v === undefined ? [] : String(v).split(',')), p = j.run.profile ?? {};
      const twice = abFixesClash(sp(p.ab), sp(p.fixesOn), sp(p.fixesOff));
      if (twice.length) throw new Error(`${at}: run.profile ab / fixesOn / fixesOff name the switch ${twice.join(',')} twice`); }
    if (j.run.profile?.fixedwork !== undefined && (!j.run.profile.ab || !(j.run.profile.fixedwork === true || (Number.isInteger(j.run.profile.fixedwork) && (j.run.profile.fixedwork as number) >= 1 && (j.run.profile.fixedwork as number) <= 60)))) throw new Error(`${at}: run.profile.fixedwork must be true or 1..60 calls per slice, and needs run.profile.ab`);
    if (j.run.profile?.abOnFirst !== undefined && (typeof j.run.profile.abOnFirst !== 'boolean' || !j.run.profile.ab)) throw new Error(`${at}: run.profile.abOnFirst must be true/false and needs run.profile.ab`);
    if (j.run.profile?.slice !== undefined && !(Number(j.run.profile.slice) > 0)) throw new Error(`${at}: run.profile.slice must be > 0 minutes`);
    if (j.run.profile?.inroom !== undefined && typeof j.run.profile.inroom !== 'boolean') throw new Error(`${at}: run.profile.inroom must be true or false`);
    if (j.run.profile?.watchstalk !== undefined && typeof j.run.profile.watchstalk !== 'boolean' && j.run.profile.watchstalk !== 'worker') throw new Error(`${at}: run.profile.watchstalk must be true, false or "worker"`);
    if (j.run.profile?.livereads2 !== undefined && typeof j.run.profile.livereads2 !== 'boolean') throw new Error(`${at}: run.profile.livereads2 must be true or false`);
    if (j.run.profile?.f4b !== undefined && typeof j.run.profile.f4b !== 'boolean') throw new Error(`${at}: run.profile.f4b must be true or false`);
    if (j.run.profile?.vres !== undefined && typeof j.run.profile.vres !== 'boolean') throw new Error(`${at}: run.profile.vres must be true or false`);
    if (j.run.profile?.vresDry !== undefined && !(Number.isInteger(j.run.profile.vresDry) && j.run.profile.vresDry > 0)) throw new Error(`${at}: run.profile.vresDry must be a positive integer`);
    for (const k of ['noSamplers', 'noProf', 'noFrames', 'cameraPan', 'svcSplit']) if (j.run.profile?.[k] !== undefined && typeof j.run.profile[k] !== 'boolean') throw new Error(`${at}: run.profile.${k} must be true or false`);
    if (j.run.profile?.loopRule !== undefined && (typeof j.run.profile.loopRule !== 'object' || !j.run.profile.repro)) throw new Error(`${at}: run.profile.loopRule must be {until?, maxMinutes?} with run.profile.repro`);
    if (j.run.profile?.noEnv !== undefined && typeof j.run.profile.noEnv !== 'boolean') throw new Error(`${at}: run.profile.noEnv must be true or false`);
    if (j.run.profile?.quitJobs !== undefined && typeof j.run.profile.quitJobs !== 'boolean') throw new Error(`${at}: run.profile.quitJobs must be true or false`);
    if (j.run.profile?.envGuard !== undefined && typeof j.run.profile.envGuard !== 'boolean') throw new Error(`${at}: run.profile.envGuard must be true or false`);
    if (j.run.profile?.story !== undefined && (typeof j.run.profile.story !== 'object' || j.run.profile.story === null || Array.isArray(j.run.profile.story))) throw new Error(`${at}: run.profile.story must be a story config object (docs/171 §7)`);
    if (j.run.profile?.travel !== undefined && !['university', 'future', 'france', 'china', 'egypt'].includes(j.run.profile.travel)) throw new Error(`${at}: run.profile.travel must be university, future, france, china or egypt`);
    // profile.loadWorld: a new game from the main menu before the window (profile-world.ts --load-world, live-wait.ts); needs save "menu"
    if (j.run.profile?.loadWorld !== undefined) { const w = j.run.profile.loadWorld; if (typeof w !== 'string' || !/^[^"\/]+.world$/i.test(w)) throw new Error(`${at}: run.profile.loadWorld must be a .world file name`); if (j.save !== 'menu') throw new Error(`${at}: run.profile.loadWorld needs save "menu" (the window loads the world itself)`); if (j.run.profile.travel || j.run.profile.story) throw new Error(`${at}: run.profile.loadWorld: not with travel or story`); }
    if (j.run.profile?.mainstack !== undefined &&!/^(main|all|\d+)$/.test(String(j.run.profile.mainstack))) throw new Error(`${at}: run.profile.mainstack must be main, all or a thread id`);
    if (j.run.menuMemory?.draws !== undefined && !(Number.isInteger(j.run.menuMemory.draws) && j.run.menuMemory.draws > 0)) throw new Error(`${at}: run.menuMemory.draws must be a positive integer`);
    if (j.run.soak?.speed && !['normal', 'fast', 'ultra'].includes(j.run.soak.speed)) throw new Error(`${at}: run.soak.speed must be normal, fast or ultra`);
    if (j.run.routelock && !(j.run.routelock.minutes > 0)) throw new Error(`${at}: run.routelock.minutes must be > 0`);
    if (j.run.routelock?.speed && !['normal', 'fast', 'ultra'].includes(j.run.routelock.speed)) throw new Error(`${at}: run.routelock.speed must be normal, fast or ultra`);
    if (j.run.menuMemory && j.save && j.save !== 'menu') throw new Error(`${at}: menuMemory runs at the menu, set save "menu" or leave it out`);
    if (!j.save && !j.run.repro && !j.run.menuMemory) throw new Error(`${at}: save is required (a save name or "menu")`);
    if (j.memAtLoad !== undefined && typeof j.memAtLoad !== 'boolean') throw new Error(`${at}: memAtLoad must be true or false (default false)`);
    if (j.recordGif !== undefined) checkRecordGif(j.recordGif, at, { hasProfile: (!!j.run?.profile && !j.run.profile.repros) || !!j.run?.repro, correctnessOnly: j.noiseCheck === false });
    if (j.skipIfMissing !== undefined && !(j.skipIfMissing === true && j.fixes?.install?.length)) throw new Error(`${at}: skipIfMissing must be true and needs fixes.install`);
    if (j.noiseCheck !== undefined && typeof j.noiseCheck !== 'boolean') throw new Error(`${at}: noiseCheck must be true or false`);
    if (j.callSites !== undefined && typeof j.callSites !== 'boolean') throw new Error(`${at}: callSites must be true or false`);
    if (j.releaseDefaults !== undefined && typeof j.releaseDefaults !== 'boolean') throw new Error(`${at}: releaseDefaults must be true or false`);
    // fixesPackage: a shipped ts3fixes.package (path from the repo root) installed over cycle.ts's build/ copy before each start (repro jobs: the start-path controls, release-validate *-v016)
    // matrix too: its reload restarts reinstall the package (release-followup-1111 ran reload on a pinned pair)
    if (j.fixesPackage !== undefined && (typeof j.fixesPackage !== 'string' || !j.fixesPackage || j.fixesBuild !== undefined || !(j.run?.profile || j.run?.soak || j.run?.repro || j.run?.script || j.run?.matrix || j.run?.rewindGames)))
      throw new Error(`${at}: fixesPackage must be a path, only on profile/soak/repro/script/matrix/rewindGames jobs, not with fixesBuild`);
    if (j.iniBase !== undefined && (typeof j.iniBase !== 'string' || !j.iniBase)) throw new Error(`${at}: iniBase must be a path from the repo root`);
    if (j.dogfood !== undefined && typeof j.dogfood !== 'boolean') throw new Error(`${at}: dogfood must be true or false`);
    if (j.needs !== undefined) try { parseNeeds(j.needs); } catch (e: any) { throw new Error(`${at}: ${e.message}`); }
    if (j.pairMismatch !== undefined && (typeof j.pairMismatch !== 'string' || !j.pairMismatch.trim())) throw new Error(`${at}: pairMismatch must be a non-empty text (why this job pins two pairs)`);
    if (j.pinReason !== undefined && (typeof j.pinReason !== 'string' || !j.pinReason.trim())) throw new Error(`${at}: pinReason must be a non-empty text (why this job pins its asi/package)`);
    if (fridaAttach(j) && (j.callSites || Number(j.ini?.['ProbeSnap.CallSites']))) throw new Error(`${at}: ProbeSnap.CallSites with a second Frida agent (${fridaAttach(j)}): int3 traps + agent attach crashed the game (docs/67 §7); set run.profile.noProf (and drop the side probe) or callSites false`);
    if (j.timeoutMin !== undefined && !(j.timeoutMin > 0)) throw new Error(`${at}: timeoutMin must be > 0`);
    if (j.minCounters !== undefined && !(Number.isInteger(j.minCounters) && j.minCounters > 0)) throw new Error(`${at}: minCounters must be a positive integer (a counters version)`);
    if (j.nativeRequire !== undefined) { const lint = startupDeltaLint(j.nativeRequire); if (lint.length) throw new Error(`${at}: ${lint.join('; ')}`); }
    for (const k of ['logRequire', 'apexLogRequire'] as const) if (j[k] !== undefined) for (const [re, n] of Object.entries(j[k]!)) { new RegExp(re); if (!(Number.isInteger(n) && n > 0)) throw new Error(`${at}: ${k} "${re}" must map to a positive integer`); }
    for (const k of ['logForbid', 'apexLogForbid'] as const) if (j[k] !== undefined) for (const [re, n] of Object.entries(j[k]!)) { new RegExp(re); if (!(Number.isInteger(n) && n >= 0)) throw new Error(`${at}: ${k} "${re}" must map to an integer >= 0`); }
    for (const [re, sw] of Object.entries(j.logReport ?? {})) { new RegExp(re); if (!(typeof sw === 'string' && sw)) throw new Error(`${at}: logReport /${re}/ needs a switch name`); }
    if (j.neverLogControl !== undefined) { const bad = neverLogControlBad(j.neverLogControl, j.logRequire); if (bad) throw new Error(`${at}: ${bad}`); }
    if (j.neverLogAllow !== undefined) { const bad = neverLogAllowBad(j.neverLogAllow); if (bad) throw new Error(`${at}: ${bad}`); }
    if (j.lotTypePair !== undefined) for (const i of j.lotTypePair.eaMissing ?? []) if (!/^0x[0-9A-F]+$/.test(i)) throw new Error(`${at}: lotTypePair.eaMissing "${i}" must be an 0x id (upper-case hex)`);
    checkCheckAt(j.checkAt, j.logRequire, at);
    if (j.expectFail !== undefined && typeof j.expectFail !== 'boolean') throw new Error(`${at}: expectFail must be true or false`);
    if (j.expectCrash !== undefined && !(typeof j.expectCrash === 'string' && j.expectCrash && new RegExp(j.expectCrash) && j.crashHunt === true && !j.expectFail && Object.keys(j.logRequire ?? {}).length)) throw new Error(`${at}: expectCrash needs a crash regex, crashHunt, a logRequire proof line and no expectFail`);
    if (j.expectFailSeen !== undefined && !(j.expectFail && (j.logRequire ?? {})[j.expectFailSeen] >= 1)) throw new Error(`${at}: expectFailSeen needs expectFail and the same key in logRequire`);
    if (j.probeTestSqueeze !== undefined && j.probeTestSqueeze !== true) throw new Error(`${at}: probeTestSqueeze must be true (or left out)`);
    if (j.recloudAuto !== undefined && j.recloudAuto !== true) throw new Error(`${at}: recloudAuto must be true (or left out)`);
    if (j.agentPackage === undefined && !Array.isArray(json) && (json as any).agentPackage !== undefined) j.agentPackage = (json as any).agentPackage; // queue-level default
    if (j.agentPackage !== undefined && !(typeof j.agentPackage === 'string' && /ts3agent\.package/.test(j.agentPackage) && !j.agentPackage.includes('..'))) throw new Error(`${at}: agentPackage must be a ts3agent package path (e.g. game-copy/ts3agent.package.<tag>)`);
    if (j.regexCases !== undefined) checkRegexCases(j.regexCases, jobRegexKeys(j), at);
    if (j.scriptErrorsReportBefore !== undefined && (typeof j.scriptErrorsReportBefore !== 'string' || !j.scriptErrorsReport?.length || !j.run.profile?.repro)) throw new Error(`${at}: scriptErrorsReportBefore needs a step note string, scriptErrorsReport and profile.repro`);
    if (j.routingFailFast !== undefined) {
      checkFailFast(j.routingFailFast, at);
      if (!j.run.profile) throw new Error(`${at}: routingFailFast needs run.profile (it starts at the profile start)`);
      if (j.routingFailFast.scope === 'all' && (j.run.profile.ab || (j.run.profile as any).loopRule)) throw new Error(`${at}: routingFailFast scope "all" on an --ab / loop job: the off arm's plans and hitches would trip it; use scope "unseen"`);
    }
    if (j.scriptErrorsAllow !== undefined) { if (!Array.isArray(j.scriptErrorsAllow) || !j.scriptErrorsAllow.every((s: unknown) => typeof s === 'string')) throw new Error(`${at}: scriptErrorsAllow must be a list of regex strings`); for (const s of j.scriptErrorsAllow) { try { new RegExp(s); } catch { throw new Error(`${at}: scriptErrorsAllow: bad regex ${s}`); } } }
    if (j.scriptErrorsReport !== undefined) { if (!Array.isArray(j.scriptErrorsReport) || !j.scriptErrorsReport.every((s: unknown) => typeof s === 'string')) throw new Error(`${at}: scriptErrorsReport must be a list of regex strings`); for (const s of j.scriptErrorsReport) { try { new RegExp(s); } catch { throw new Error(`${at}: scriptErrorsReport: bad regex ${s}`); } } }
    if (j.scriptErrorsMax !== undefined && !(Number.isInteger(j.scriptErrorsMax) && j.scriptErrorsMax >= 0)) throw new Error(`${at}: scriptErrorsMax must be an integer >= 0`);
    if (j.stopQueueOnFail === undefined && !indep && !Array.isArray(json) && (json as any).stopQueueOnFail !== undefined) j.stopQueueOnFail = (json as any).stopQueueOnFail; // queue-level default
    if (j.stopQueueOnFail !== undefined && typeof j.stopQueueOnFail !== 'boolean') throw new Error(`${at}: stopQueueOnFail must be true or false`);
    if (j.crashHunt === undefined && !Array.isArray(json) && (json as any).crashHunt !== undefined) j.crashHunt = (json as any).crashHunt; // queue-level default
    if (j.crashHunt !== undefined && typeof j.crashHunt !== 'boolean') throw new Error(`${at}: crashHunt must be true or false`);
    if (j.earlyGates !== undefined) {
      checkGates(j.earlyGates, `${at}: earlyGates`);
      if (!j.run.profile) throw new Error(`${at}: earlyGates needs run.profile (they start at the profile start)`);
      // a gate due at or after the profile end never runs, and the job passes without that check (2026-11-01: a 300 s
      // autunseen_posted gate on a 4-min smoke)
      const late = (j.earlyGates as EarlyGate[]).filter(g => g.afterSec >= j.run.profile!.minutes * 60);
      if (late.length) throw new Error(`${at}: earlyGates ${late.map(g => `${g.counter} from ${g.afterSec} s`).join(', ')} never run: the profile ends at ${j.run.profile.minutes * 60} s`);
    }
    if (j.report !== undefined && !(j.earlyGates && Array.isArray(j.report) && j.report.length && j.report.every((p: unknown) => typeof p === 'string' && /^\w+$/.test(p))))
      throw new Error(`${at}: report must be a non-empty list of counter-name prefixes (e.g. ["rm2Why_", "rm2Quat"]) on a job with earlyGates`);
    const ccDir = (x: unknown) => typeof x === 'string' && /^game-copy\/cc-synth\/[\w.-]+$/.test(x);
    if (j.ccSet !== undefined && !(ccDir(j.ccSet) || (Array.isArray(j.ccSet) && j.ccSet.length && j.ccSet.every(ccDir) && new Set(j.ccSet.map(x => basename(x))).size === j.ccSet.length))) throw new Error(`${at}: ccSet must be "game-copy/cc-synth/<set>" (a tools/cc-gen.ts output dir) or a list of distinct ones`);
    if (j.ccLots !== undefined && !ccDir(j.ccLots)) throw new Error(`${at}: ccLots must be "game-copy/cc-synth/<dir>" (a tools/cc-lot-gen.ts output dir)`);
    if (j.clearUserDirs !== undefined && !(Array.isArray(j.clearUserDirs) && j.clearUserDirs.length && j.clearUserDirs.every(d => USER_DIR_RE.test(d)))) throw new Error(`${at}: clearUserDirs must be a non-empty list of "ts3native/<dir>" paths under the Sims 3 user folder`);
    if (j.modSet !== undefined && !(typeof j.modSet === 'string' && MOD_SET_RE.test(j.modSet))) throw new Error(`${at}: modSet must be "game-copy/mod-sets/<set>" (a tools/mod-set.ts output dir)`);
    if (j.atlasSet !== undefined) checkAtlasSet(j.atlasSet, at);
    if (j.content !== undefined && !Object.hasOwn(CONTENT, j.content)) throw new Error(`${at}: content must be one of ${Object.keys(CONTENT).join(', ')}`);
    if (j.pin === undefined && !Array.isArray(json) && (json as any).pin !== undefined) j.pin = (json as any).pin; // queue-level default
    if (j.pin !== undefined && j.pin !== false && typeof j.pin !== 'object') throw new Error(`${at}: pin must be false or { cpus?, priority?, others? }`);
    try { pinConfig(j.pin); } catch (e) { throw new Error(`${at}: pin: ${(e as Error).message}`); }
    if (j.reuseSession === undefined && !Array.isArray(json) && (json as any).reuseSession !== undefined) j.reuseSession = (json as any).reuseSession; // queue-level default
    parseReuse(j.reuseSession, `${at}: reuseSession`);
    if (j.rewind !== undefined && j.rewind !== false) throw new Error(`${at}: rewind must be false (opt-out; the queue-level "rewind": "auto" turns it on)`);
    if (j.run.rewindGames !== undefined) checkRewindGames(j, at);
    if (j.run.profile?.repros !== undefined) {
      reproItems(j.run.profile.repros, `${at}: run.profile.repros`);
      for (const k of ['repro', 'ab', 'untilCompares', 'travel', 'loopRule']) if (j.run.profile[k] !== undefined) throw new Error(`${at}: run.profile.repros takes no profile.${k} (each repro is its own window)`);
    }
  }
  return jobs;
}

// ts3fixes.applied (agent `patches` .applied): the AutShadow / AutLedger lines and every refused patch, for the job row
// (docs/51 §188: a refused hook used to leave no trace in the row); docs/274 §8.4: the R1 dry probe's wrong-hit lines
export const fixesApplied = (applied: unknown): string[] => (Array.isArray(applied) ? applied.map(String) : [])
  .filter(l => /^(Aut(Shadow|Ledger)\b|tuned: |EnvListMemo: wrong hit )/.test(l) || (/^[\w.+]+\.\w+: /.test(l) && !/: ok$/.test(l))).slice(0, 40);

// tuning-gated patches (ts3fixes Fixes.ApplyTuned, docs/124 §17.8): a tuning is on but its patch did not go in, so the switch
// reads on while the code path is absent (golive-g7 round 1). Every profile/soak job with ts3fixes fails on such a line.
export const tunedFails = (applied: unknown): string[] => (Array.isArray(applied) ? applied.map(String) : [])
  .filter(l => /^tuned: .* MISSING$/.test(l)).map(l => `ts3fixes tuning-gated patch missing: ${l.slice(7)} (docs/124 §17.8)`);

// shadow jobs ([AutShadow] Enabled=1 and the autshadow switch on): a job without cuts or snapshot entries, or with ts3fixes
// "off for the session", measured nothing (mono-cost2 2026-10-29: four shadow jobs PASSED with cuts 0 entries 0, docs/67)
// Mode R (AutShadow.Mode 1, docs/122 §14.13): also FAIL when ts3fixes compared 0 pairs (autshadow_a0..a3 deltas from the
// row's fixActivity counters; none present = 0) or the worker spent implausibly little per run (< max(50 us, 2% of the
// reference per run) with reference runs): mono-cost4 ip-autshadow-r "passed" with a5 953, worker 14 us per run
export function shadowFails(ini: Record<string, unknown>, fixesOn: string | undefined, c0: any, c1: any, applied: string[],
  fix?: Record<string, { before?: number; after?: number }>): string[] {
  if (!Number(ini['AutShadow.Enabled']) || !/\bautshadow\b/.test(fixesOn ?? '')) return [];
  const out: string[] = [], a = c1?.autshadow ?? {};
  const cuts = Number(a.cuts ?? 0) - Number(c0?.autshadow?.cuts ?? 0), entries = Number(a.entries ?? 0);
  if (!(cuts > 0) || !(entries > 0)) out.push(`[AutShadow] no data: cuts ${cuts}, entries ${entries}`);
  const off = applied.find(l => /^AutShadow: off for the session/.test(l));
  if (off) out.push(off);
  if (Number(ini['AutShadow.Mode']) === 1) {
    const dv = (k: string) => Number(fix?.[k]?.after ?? 0) - Number(fix?.[k]?.before ?? 0);
    const cls = Object.keys(fix ?? {}).filter(k => /^autshadow_a[0-3]$/.test(k));
    const cmp = cls.reduce((sum, k) => sum + dv(k), 0);
    if (!(cmp > 0)) out.push(`[AutShadow] Mode R void: ${cmp} compared pairs (${cls.length ? cls.join('+') : 'no autshadow_a0..a3 counters'}; a4 ${dv('autshadow_a4')}, a5 ${dv('autshadow_a5')})`);
    // since mono-cost7 (A1-A3 0 on BP and IP, docs/122 §14.16) any worker answer that differs from the reference is a regression
    const mis = ['autshadow_a1', 'autshadow_a2', 'autshadow_a3'].filter(k => dv(k) > 0);
    if (mis.length) out.push(`[AutShadow] Mode R mismatch: ${mis.map(k => `${k.slice(10).toUpperCase()} ${dv(k)}`).join(', ')} (must be 0)`);
    const n = (k: string) => Number(a[k] ?? 0) - Number(c0?.autshadow?.[k] ?? 0);
    const refRuns = n('refRuns'), workRuns = n('workRuns');
    if (refRuns > 0) {
      const refPer = n('refUs') / refRuns, workPer = workRuns > 0 ? n('workUs') / workRuns : 0, floor = Math.max(50, 0.02 * refPer);
      if (workPer < floor) out.push(`[AutShadow] Mode R void: worker ${workPer.toFixed(1)} us per run (${workRuns} runs) < ${floor.toFixed(0)} us (reference ${refPer.toFixed(0)} us per run; overrun ${n('overrun')}, overrunIdle ${n('overrunIdle')})`);
    }
  }
  return out;
}

// earlyGates (Rodney 2026-10-31, fail fast: two void rain-h11 jobs burned ~12 min each with G-M6 skipping every definition):
// [{ afterSec, counter, op, value, why }] checked every GUARD_MS from the profile child's start while the game runs; once
// afterSec has passed a gate must hold at every check, else the child stops and the job FAILs with
// `early gate: <why> (<counter>=<v>)`. counter = a live /native path (`autshadow.req`, `autshadow.rainArm`, arrays `x.0`) or a
// ts3fixes `patches` counter as `fixes:<name>`; terms joined by + are summed (`fixes:autshadow_a0+fixes:autshadow_a1`).
// Values are absolute, not deltas since the load: the G-M6 sweep counts before the first read (shortcut: a reuseSession job
// would see the previous window's counts; gate deltas if such a queue needs gates).
export type EarlyGate = { afterSec: number; counter: string; op: string; value: number; why: string };
const GATE_OPS = ['>=', '<=', '==', '!=', '>', '<'];
export function checkGates(gs: unknown, at: string): void {
  if (!Array.isArray(gs) || !gs.length) throw new Error(`${at} must be a non-empty list`);
  for (const g of gs as any[]) {
    if (!(g?.afterSec > 0) || typeof g.counter !== 'string' || !/^(fixes:)?[\w.]+(\+(fixes:)?[\w.]+)*$/.test(g.counter)
      || !GATE_OPS.includes(g.op) || typeof g.value !== 'number' || typeof g.why !== 'string' || !g.why.trim())
      throw new Error(`${at}: ${JSON.stringify(g)} must be { afterSec > 0, counter: "path" | "fixes:name" (+ sums), op: ${GATE_OPS.join(' ')}, value: number, why }`);
  }
}
// one term's value; undefined = that source did not answer this round (skip), null = answered but no such counter
function gateTerm(t: string, native: any, fixes: any): number | null | undefined {
  const fx = t.startsWith('fixes:'), src = fx ? fixes : native;
  if (src == null) return undefined;
  const v = fx ? src[t.slice(6)] : t.split('.').reduce((o: any, k) => o?.[k], src);
  return typeof v === 'number' ? v : typeof v === 'boolean' ? Number(v) : null;
}
// report (per job, 2026-11-02: the Mode 2 smoke FAILed rm2Elig=0 and the cause, rm2Why_6, needed a separate read): the
// non-zero top-level /native counters whose names start with one of the prefixes, from the poll that failed the gate
export const reportCounters = (native: any, pre?: string[]) => !pre?.length || !native ? '' : Object.entries(native)
  .filter(([k, v]) => typeof v === 'number' && v !== 0 && pre.some(p => k.startsWith(p))).map(([k, v]) => `${k}=${v}`).join(' ');
// '' = all due gates hold (or a source did not answer), else the FAIL reason of the first failing gate (+ "; " report counters)
export function gateFail(gs: EarlyGate[], elapsedSec: number, native: any, fixes: any, report?: string[]): string {
  const r = gateFail1(gs, elapsedSec, native, fixes), rc = r && reportCounters(native, report);
  return rc ? `${r}; ${rc}` : r;
}
function gateFail1(gs: EarlyGate[], elapsedSec: number, native: any, fixes: any): string {
  for (const g of gs) {
    if (elapsedSec < g.afterSec) continue;
    const vs = g.counter.split('+').map(t => gateTerm(t, native, fixes));
    if (vs.some(v => v === undefined)) continue;
    if (vs.some(v => v === null)) return `early gate: ${g.why} (${g.counter} missing)`;
    const v = (vs as number[]).reduce((s, x) => s + x, 0), w = g.value;
    const ok = g.op === '>=' ? v >= w : g.op === '<=' ? v <= w : g.op === '==' ? v === w : g.op === '!=' ? v !== w : g.op === '>' ? v > w : v < w;
    if (!ok) return `early gate: ${g.why} (${g.counter}=${v}) [want ${g.op}${w} from ${g.afterSec} s]`;
  }
  return '';
}
export const describeGates = (gs: EarlyGate[]) => `early gates every ${GUARD_MS / 1000} s from the profile start: ${gs.map(g => `${g.counter}${g.op}${g.value} from ${g.afterSec} s`).join(', ')}; a miss stops the job (FAIL: early gate: ...)`;

// ---- worldimage (docs/123 §8.6): capture job pieces
const GAME_COPY = join(ROOT, 'game-copy');
export const underGameCopy = (p: string) => normalize(resolve(ROOT, p)).toLowerCase().startsWith(normalize(GAME_COPY).toLowerCase() + sep);
// a worldimage job's ini: OutDir (game-copy\worldimage) and Helper (the repo's helper build, run in place, so nothing extra
// goes into Bin) filled in when the job leaves them out; other jobs unchanged
// docs/133 §7: the coverage key queue.ts adds (see the header); {} when the job is a timing job, opts out or sets it itself;
// never on worldimage jobs (memory captures restored elsewhere: no int3 bytes or handler state in them)
// docs/67 §7: which Frida agent profile-world.ts attaches beside the probe agent ('' = none); ProbeSnap.Enabled forces --no-prof
export const fridaAttach = (j: Job): string => {
  const p = j.run.profile; if (!p) return '';
  const side = (['inroom', 'watchstalk', 'livereads2', 'f4b'] as const).filter(k => p[k]);
  return [...(!p.noProf && !p.watchstalk && !Number(j.ini?.['ProbeSnap.Enabled']) ? ['stutter profiler'] : []), ...side].join(', ');
};
const callSitesWanted = (j: Job) => !j.run.worldimage && !j.run.rewindGames && (j.callSites ?? !(j.run.profile && j.noiseCheck !== false)) && j.ini?.['ProbeSnap.CallSites'] === undefined && !Number(j.ini?.['ProbeSnap.Enabled']);
export const callSitesIni = (j: Job): Record<string, number> => callSitesWanted(j) && !fridaAttach(j) ? { 'ProbeSnap.CallSites': 1 } : {};
// the one queue log line when the auto key is dropped for a Frida agent ('' = nothing to say)
export const callSitesOffNote = (j: Job) => callSitesWanted(j) && fridaAttach(j) ? `ProbeSnap.CallSites off: ${fridaAttach(j)} attaches a Frida agent (docs/67 §7)` : '';
// docs/67 §18 (Rodney 2026-10-25): light crash forensics in every job, timing jobs too (no game-path detour; heavy guards stay
// behind Enabled=1 and count as heavy tools); a job sets CrashForensics.Light 0 to drop it; worldimage captures stay as they were.
// Release tests run the shipped ini as is: no Light on a release asi (game-copy/ts3native.asi.rel*: release-check, -validate,
// -vs-baseline, -reload, snap-release, tool-cost) or a job with "releaseDefaults": true
export const releaseDefaults = (j: Job) => !!j.releaseDefaults || /ts3native\.asi\.rel\d/i.test(j.asi);
// docs/284 (Rodney 2026-11-17): [Startup] DxDiagCache=1 in every harness job with these defaults (the sidecar comes from the Bin
// state / setup, game-exe.ts ensureVramSidecar), so no test launch pays the ~60 s DxDiag query or starts COM's ping loop; a job sets
// Startup.DxDiagCache 0 to run the game's own query (the correctness queue's off arm)
// Rodney 2026-11-18: [PkgLock] Mode=1 Detect=1 too (docs/539 §13.9: EA's package-lock world-load deadlock, 3 queue retries on
// 11-18), same in every arm; no Sim effect (resource system). A job's own PkgLock keys win (pkg-abba proof's Mode 0 arm)
// docs/135 keep-crash-logging (2026-11-20: the thread-census bp job, releaseDefaults, died 0xC0000096 with no fault record):
// [CrashReport] Enabled=1 in every job, release-defaults jobs too (crash-time report only, no game-path cost); a job's own key wins
// docs/284 §8 (12-04): DxDiagCache is a release default now, so release-defaults jobs get it too (a job's own key wins, e.g. the off arm's 0)
export const lightIni = (j: Job): Record<string, number> => j.run.worldimage ? {} : releaseDefaults(j) ? { 'CrashReport.Enabled': 1, 'Startup.DxDiagCache': 1 }
  : { 'CrashReport.Enabled': 1, 'CrashForensics.Light': 1, 'Startup.DxDiagCache': 1, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1 };
// docs/279 "Dogfood" (Rodney 2026-11-18): every correctness job (not a timing job) runs the v0.3.0 release-candidate ON set:
// tools/harness/dogfood.json (tools/release/dogfood.ts: the keys where that set differs from the repo ini) under the job's own ini.
// Merged over the job's base ini too (queues pin iniBase = their master build's ini). Not for timing jobs, a release / rc /
// old-version base ini (ini.rc*, ini.rel*, asi-v0xx/: already a shipped set; old-version arms are mostly timing anyway), release tests, worldimage, no-ts3native runs, or "dogfood": false
const DOGFOOD_FILE = join(ROOT, 'tools', 'harness', 'dogfood.json');
export const DOGFOOD: { id: string; ini: Record<string, string | number> } | null = existsSync(DOGFOOD_FILE) ? (() => {
  const d = JSON.parse(readFileSync(DOGFOOD_FILE, 'utf8'));
  return { id: `${d.source} ${createHash('sha256').update(JSON.stringify(d.ini)).digest('hex').slice(0, 8)}`, ini: d.ini ?? {} };
})() : null;
export const dogfoodOn = (j: Job) => !!DOGFOOD && j.dogfood !== false && !isTimingJob(j) && !/(ini\.(rc|rel)|asi-v\d)/i.test(j.iniBase ?? '') && !j.run.worldimage && !releaseDefaults(j) && j.ourMods !== false;
export const dogfoodIni = (j: Job) => (dogfoodOn(j) ? DOGFOOD!.ini : {});
// the row's base (natural-hits.ts counts runs per base)
export const rowBase = (j: Job) => (j.ourMods === false ? 'none' : dogfoodOn(j) ? `dogfood ${DOGFOOD!.id}${j.iniBase ? ` over ${j.iniBase}` : ''}` : j.iniBase ? `iniBase ${j.iniBase}` : releaseDefaults(j) ? 'release' : 'repo');
// the ini overrides a row records (job ini + the coverage key + Light; worldimage's filled-in paths stay out of the row)
export const rowIni = (j: Job) => (j.ourMods === false ? {} : { ...callSitesIni(j), ...dogfoodIni(j), ...lightIni(j), ...j.ini }); // no ts3native: no ini tools
const captureAbs = (ini: Job['ini']) => ini?.['MonoJit.CaptureFile'] ? { ...ini, 'MonoJit.CaptureFile': resolve(ROOT, String(ini['MonoJit.CaptureFile'])) } : ini;  // the game's cwd is Bin
export const jobIni = (j: Job): Record<string, string | number | boolean> | undefined => !j.run.worldimage ? captureAbs(Object.keys(rowIni(j)).length ? rowIni(j) : j.ini)
  : { 'WorldImage.OutDir': join(GAME_COPY, 'worldimage'), 'WorldImage.Helper': join(ROOT, 'native', 'worldimage', 'out', 'worldimage.exe'), ...j.ini,
    ...(j.ini?.['WorldImage.OutDir'] ? { 'WorldImage.OutDir': resolve(ROOT, String(j.ini['WorldImage.OutDir'])) } : {}) };
// header.txt (native/worldimage/wimage.h): done once the last record `loose` is there
export function wiHeader(text: string) {
  const h = { done: false, loose: null as number | null, regions: 0, storedMB: 0, unreadablePages: 0, dumpMs: 0, threads: 0, modules: 0, tlsAllocated: 0, lockOwners: [] as string[] };
  for (const l of text.split(/\r?\n/)) {
    const [k, ...a] = l.trim().split(/\s+/);
    if (k === 'stats') Object.assign(h, { regions: Number(a[0]), storedMB: Math.round(Number(a[1]) / 1048576), unreadablePages: Number(a[2]), dumpMs: Number(a[3]) });
    else if (k === 'loose') Object.assign(h, { done: true, loose: Number(a[0]) });
    else if (k === 'thread') h.threads++;
    else if (k === 'module') h.modules++;
    else if (k === 'tls' && a[2] === '1') h.tlsAllocated++;
    else if (k === 'lock' && a[3] && a[3] !== '0') h.lockOwners.push(`${a[0]}:${a[3]}`); // lock global : owner tid at the cut (I-123-17)
  }
  return h;
}

// content variants: fixes.json sets moved out of Mods (offload-phase0.ts: nocc-* = neither set, cc-* = no Store repacks)
// no-cc (player baseline 12-05): every Mods .package no fix installed (install-fixes state.json) and not ours = Rodney's current CC plus the
// Store repacks; fixes.json user-cc is the old 10-11 backup set (offload-phase0.ts only)
const CONTENT: Record<string, string[]> = { 'as-is': [], 'no-cc': ['player-cc'], 'no-store': ['store-repacks-test'],
  'no-randomizer': ['randomizer'], 'no-cc-nraas': ['player-cc', 'nraas-errortrap', 'nraas-overwatch'],
  'no-nraas': ['nraas-errortrap', 'nraas-overwatch'] };
const NEVER_MOVE = /(^|\/)(ts3agent|ts3fixes|ts3-nointro)\.package$/i;
// match: only files whose Mods-relative path contains it
type ContentSet = { include: string[]; exclude: string[]; match?: string };
// harness-only sets (no install-fixes entry): Lyralei's TheRandomizer pops event dialogs the autopilot can't answer (2026-11-04)
// NRaas ErrorTrap / Overwatch: their load-time cleanups ("Destroyed Object Found") are suspects for clouded round-trip count diffs (clouded-integ-1205)
const LOCAL_SETS: Record<string, ContentSet> = { randomizer: { include: ['Packages'], exclude: [], match: 'TheRandomizer' },
  'player-cc': { include: ['Packages', 'Overrides'], exclude: ['Packages/cc-synth/', 'Packages/mod-set/'] },
  'nraas-errortrap': { include: ['Packages'], exclude: [], match: 'NRaas_ErrorTrap' }, 'nraas-overwatch': { include: ['Packages'], exclude: [], match: 'NRaas_Overwatch' } };
const contentSets = (variant: string): ContentSet[] => {
  const fixes = JSON.parse(readFileSync(join(ROOT, 'tools', 'setup', 'fixes.json'), 'utf8')) as { id: string; config?: ContentSet }[];
  return CONTENT[variant].map(id => LOCAL_SETS[id] ?? fixes.find(f => f.id === id)!.config!);
};
// files other fixes installed (absolute paths in install-fixes state.json): never moved, except the fixes the variant itself moves (no-cc-nraas)
const fixFiles = (statePath: string, moving: string[] = []): Set<string> => {
  if (!existsSync(statePath)) return new Set();
  const st = JSON.parse(readFileSync(statePath, 'utf8')) as Record<string, { files: { path: string }[] }>;
  return new Set(Object.entries(st).filter(([id]) => !['user-cc', 'store-repacks-test', ...moving].includes(id))
    .flatMap(([, r]) => r.files.map(f => normalize(f.path).toLowerCase())));
};
// the sets' .package files in the live Mods folder (Mods-relative, '/'), selected like install-fixes.ts user-cc does from the backup
export function contentFiles(mods: string, sets: ContentSet[], keep: Set<string> = new Set()): string[] {
  const out = new Set<string>();
  for (const c of sets) for (const inc of c.include) {
    if (!existsSync(join(mods, inc))) continue;
    for (const n of readdirSync(join(mods, inc), { recursive: true }).map(String)) {
      const rel = `${inc}/${n.replace(/\\/g, '/')}`;
      if (!rel.toLowerCase().endsWith('.package') || c.exclude.some(x => rel.startsWith(x)) || NEVER_MOVE.test(rel)) continue;
      if (c.match && !rel.includes(c.match)) continue;
      if (!keep.has(normalize(join(mods, rel)).toLowerCase())) out.add(rel);
    }
  }
  return [...out].sort();
}
const move = (from: string, to: string) => {
  mkdirSync(dirname(to), { recursive: true });
  try { renameSync(from, to); } catch (e: any) { if (e.code !== 'EXDEV') throw e; copyFileSync(from, to); rmSync(from); }
};
const manifestOf = (stash: string) => join(stash, 'manifest.json');
// files of `set` a running job moved into `stash` (its manifest names the set), else 0: a later dry-run of the same set is not MISSING
export const setInUse = (set: string, stash = MOD_DIR): number => { try { const m = JSON.parse(readFileSync(manifestOf(stash), 'utf8')); return m.modSet === set && Array.isArray(m.files) ? m.files.length : 0; } catch { return 0; } };
// read-back after a restore (docs/236 #16): '' when the file holds exactly `want`, else why
export const readBack = (path: string, want: Buffer | string): string => {
  try { return readFileSync(path).equals(Buffer.from(want)) ? '' : `read-back mismatch: ${path} differs from what was restored`; }
  catch (e) { return `read-back failed: ${path}: ${String(e).split('\n')[0]}`; }
};
const ccSetFiles = (dir: string) => readdirSync(dir).filter(f => f.toLowerCase().endsWith('.package')).sort(); // cc-gen writes a flat dir
// one set: its own dir, flat; several: their parent dir, files as <set>/<file> (Mods/Packages/cc-synth/<set>/; Resource.cfg reads 5 levels)
export const ccPlan = (set: string | string[], root = ROOT) => typeof set === 'string' ? { dir: join(root, set), files: ccSetFiles(join(root, set)) }
  : { dir: join(root, 'game-copy', 'cc-synth'), files: set.flatMap(s => ccSetFiles(join(root, s)).map(f => `${basename(s)}/${f}`)) };
const ccSetReady = (set: string | string[]) => [set].flat().every(s => existsSync(join(ROOT, s)) && ccSetFiles(join(ROOT, s)).length > 0);
const lotFiles = (dir: string) => readdirSync(dir).filter(f => /^ebf_0x[0-9a-f]{16}\.package$/i.test(f)).sort();
// clearUserDirs: delete the files (not folders) of ts3native/<dir> under the user folder before launch (e.g. the clouded born skip lists, docs/370 14)
const USER_DIR_RE = /^ts3native\/(?!.*\.\.)[\w-]+(\/[\w-]+)*$/;
export const clearUserDirs = (dirs: string[], user = USER): number => {
  let n = 0;
  for (const d of dirs) { const p = join(user, ...d.split('/')); let names: string[] = []; try { names = readdirSync(p, { withFileTypes: true }).filter(e => e.isFile()).map(e => e.name); } catch { continue; } for (const f of names) { rmSync(join(p, f)); n++; } }
  return n;
};
// docs/270 §42: a rewind puts memory back, not files: the clearUserDirs dirs (clouded skip lists) are copied at the snapshot and put
// back after each rewind, so a group's later job sees the files of the snapshot's moment (a job's own writes do not carry over)
const userFiles = (p: string) => { try { return readdirSync(p, { withFileTypes: true }).filter(e => e.isFile()).map(e => e.name); } catch { return []; } };
export const keepUserDirs = (dirs: string[], to: string, user = USER): number => {
  rmSync(to, { recursive: true, force: true });
  let n = 0;
  for (const d of dirs) { const p = join(user, ...d.split('/')), q = join(to, ...d.split('/')); mkdirSync(q, { recursive: true }); for (const f of userFiles(p)) { copyFileSync(join(p, f), join(q, f)); n++; } }
  return n;
};
export const putBackUserDirs = (dirs: string[], from: string, user = USER): number => {
  if (!existsSync(from)) throw new Error(`no copy of ${dirs.join(', ')} from the snapshot at ${from}`);
  clearUserDirs(dirs, user);
  let n = 0;
  for (const d of dirs) { const p = join(user, ...d.split('/')), q = join(from, ...d.split('/')); mkdirSync(p, { recursive: true }); for (const f of userFiles(q)) { copyFileSync(join(q, f), join(p, f)); n++; } }
  return n;
};
// ccLots: manifest first, then copies; refuses when a manifest exists or a Library file of the same name exists
export function installLots(dir: string, lib = LIBRARY, manifest = LOTS_MANIFEST): string[] {
  if (existsSync(manifest)) throw new Error(`ccLots manifest exists: ${manifest} (run --restore-content)`);
  const files = lotFiles(dir), clash = files.filter(f => existsSync(join(lib, f)));
  if (clash.length) throw new Error(`ccLots: already in ${lib}: ${clash.join(', ')}`);
  mkdirSync(lib, { recursive: true });
  writeFileSync(manifest, JSON.stringify({ time: new Date().toISOString(), lib, from: dir, files }, null, 1));
  for (const f of files) copyFileSync(join(dir, f), join(lib, f));
  return files;
}
// deletes only listed copies that still equal their source; manifest goes when nothing is left
export function removeLots(manifest = LOTS_MANIFEST): { removed: number; problems: string[] } {
  const m = JSON.parse(readFileSync(manifest, 'utf8')) as { lib: string; from: string; files: string[] }, problems: string[] = [];
  let removed = 0;
  for (const f of m.files) {
    const at = join(m.lib, f);
    if (!existsSync(at)) continue;
    if (existsSync(join(m.from, f)) && !readFileSync(at).equals(readFileSync(join(m.from, f)))) { problems.push(`${f} differs from ${m.from}: kept`); continue; }
    try { rmSync(at); removed++; } catch (e) { problems.push(`${f}: ${String(e).split('\n')[0]}`); }
  }
  if (!problems.length) rmSync(manifest);
  return { removed, problems };
}
// manifest first, so an interrupted move can be undone from it
export function stashContent(mods: string, stash: string, files: string[], meta: object = {}): void {
  if (existsSync(manifestOf(stash))) throw new Error(`content stash manifest exists: ${manifestOf(stash)} (run --restore-content)`);
  mkdirSync(stash, { recursive: true });
  writeFileSync(manifestOf(stash), JSON.stringify({ ...meta, time: new Date().toISOString(), mods, files }, null, 1));
  for (const rel of files) move(join(mods, rel), join(stash, rel));
}
// moves back what is in the stash and never overwrites a file in Mods; manifest and stash go only when nothing is left behind
export function restoreContent(stash: string): { restored: number; problems: string[] } {
  const m = JSON.parse(readFileSync(manifestOf(stash), 'utf8')) as { mods: string; files: string[] };
  let restored = 0;
  const problems: string[] = [];
  for (const rel of m.files) {
    const from = join(stash, rel), to = join(m.mods, rel);
    if (!existsSync(from)) continue; // not moved yet when the run stopped, or already back
    if (existsSync(to)) { problems.push(`in Mods and in the stash, stash copy kept: ${rel}`); continue; }
    const size = statSync(from).size;
    try { move(from, to); restored++; } catch (e) { problems.push(`${rel}: ${String(e).split('\n')[0]}`); continue; }
    if (!existsSync(to) || statSync(to).size !== size) problems.push(`read-back: ${rel} not in Mods with ${size} bytes after the move`); // docs/236 #16
  }
  // listing read-back: every manifest file is in Mods now (a file missing from both places was lost, not "already back")
  const lost = m.files.filter(rel => !existsSync(join(m.mods, rel)) && !existsSync(join(stash, rel)));
  if (lost.length) problems.push(`read-back: ${lost.length} manifest files in neither Mods nor the stash: ${lost.slice(0, 3).join(', ')}`);
  // an outside scanner's "<moved file>.tmp" (seen in the stash of the self-check under parallel load) is not content
  const scratch = new Set(m.files.map(rel => normalize(join(stash, rel + '.tmp')).toLowerCase()));
  const left = readdirSync(stash, { recursive: true, withFileTypes: true })
    .filter(e => e.isFile() && !(e.name === 'manifest.json' && normalize(e.parentPath) === normalize(stash))
      && !scratch.has(normalize(join(e.parentPath, e.name)).toLowerCase()));
  if (!problems.length && left.length) problems.push(`${left.length} files in ${stash} not in the manifest (${left.slice(0, 3).map(e => join(e.parentPath, e.name)).join(", ")}); stash kept`);
  if (!problems.length) rmSync(stash, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 }); // a scanner can hold a file for a moment (EPERM)
  return { restored, problems };
}

// repo ini text + "Section.Key": value overrides; keeps comments and line endings, adds missing keys and sections
export function mergeIni(text: string, set: Record<string, string | number | boolean> = {}): string {
  const nl = text.includes('\r\n') ? '\r\n' : '\n';
  const lines = text.split(/\r?\n/);
  for (const [k, raw] of Object.entries(set)) {
    const dot = k.lastIndexOf('.'), sec = k.slice(0, dot), key = k.slice(dot + 1); // the section may hold dots (TOML tables)
    const v = typeof raw === 'boolean' ? (raw ? '1' : '0') : String(raw);
    const s = lines.findIndex(l => l.trim().toLowerCase() === `[${sec.toLowerCase()}]`);
    if (s < 0) { if (lines.at(-1) === '') lines.pop(); lines.push('', `[${sec}]`, `${key}=${v}`, ''); continue; }
    let e = lines.findIndex((l, i) => i > s && l.trim().startsWith('['));
    if (e < 0) e = lines.length;
    const at = lines.findIndex((l, i) => i > s && i < e && new RegExp(`^\\s*${key}\\s*=`, 'i').test(l));
    if (at >= 0) { lines[at] = `${key}=${v}`; continue; }
    let last = e - 1;
    while (last > s && !lines[last].trim()) last--;
    lines.splice(last + 1, 0, `${key}=${v}`);
  }
  return lines.join(nl);
}

// dxvk.conf has no sections ("[x.exe]" is an app filter), so keys are whole names: replace "key = v" or append it
export function mergeConf(text: string, set: Record<string, string | number | boolean> = {}): string {
  const nl = text.includes('\r\n') ? '\r\n' : '\n';
  const lines = text.split(/\r?\n/);
  if (lines.at(-1) === '') lines.pop();
  for (const [k, v] of Object.entries(set)) {
    const at = lines.findIndex(l => new RegExp(`^\\s*${k.replace('.', '\\.')}\\s*=`, 'i').test(l));
    if (at >= 0) lines[at] = `${k} = ${v}`; else lines.push(`${k} = ${v}`);
  }
  return lines.join(nl) + nl;
}

// TOML wants true/false, not mergeIni's 1/0
export const tomlSet = (set: Record<string, string | number | boolean>) => Object.fromEntries(Object.entries(set).map(([k, v]) => [k, typeof v === 'boolean' ? String(v) : v]));

// ts3native counter fields per ini section (names from tools/probe/agent.js nativeCounters)
const COUNTERS: Record<string, RegExp> = {
  RouteCache: /^(enabled|calls|hits|misses|stored|otherFails)$/, RouteWorker: /^(worker\w*|waitUs|fallbacks|watchdogs|invoke\w*|hostCalls|planO\w*)$/,
  RouteAsync: /^async\w*$/, RouteBudget: /^budget\w*$/, SaveWrite: /^save\w*$/, Decompress: /^decompress\w*$/, Alloc: /^alloc\w*$/,
  WaterJps: /^waterJps\w*$/, SaveFlush: /^flush\w*$/, SaveCompress: /^compress\w*$/, HeightCache: /^height\w*$/, GcThreadCheck: /^gc\w*$/,
  LotStream: /^(ls[A-Z]\w*|lot[A-Z]\w*|pump[A-Z]\w*|sync[A-Z]\w*|objScene\w*)$/, Verify: /^vf\w*$/, UnseenCost: /^uc[A-Z]\w*$/,
  UnseenAnim: /^(aa[A-Z]\w*|ao[A-Z]\w*)$/, UnseenRootMotion: /^rm[A-Z]\w*$/, UnseenTable: /^utb[A-Z]\w*$/,
  DoorFast: /^df[A-Z]\w*$/,  // docs/269, v921a
};
// a COUNTERS section the job turns on (<Sec>.Enabled non-zero) whose fields never reached the row: FAIL, so a no-data run
// (2026-11-02: bp/ip-uao-hist, UnseenAnim had no entry here) can't PASS again
// release-* queues test the ini players get (Steam: the repo ini; EA: eaRcIni()): every other key of a job's effective ini
// (iniBase or repo ini, plus overrides) needs a reason in the queue's "iniDiffOk": { "Section.Key": "reason" }
export function releaseIniDiffs(jobs: Job[], shipped: string, ok: Record<string, string>, base: (j: Job) => string | undefined): string[] {
  const want = flatIni(shipped);
  return jobs.flatMap(j => {
    const text = j.ourMods === false || j.run.worldimage ? undefined : base(j); // a missing iniBase is preflight's own line
    if (text === undefined) return [];
    const got = flatIni(mergeIni(text, jobIni(j)));
    const bad = Object.keys({ ...want, ...got }).filter(k => got[k] !== want[k] && !ok[k]?.trim());
    return bad.length ? [`ini ${j.id}: not the shipped ini and not in the queue's iniDiffOk: ${bad.map(k => `${k}=${got[k] ?? '(none)'} (shipped ${want[k] ?? '(none)'})`).join(', ')}`] : [];
  });
}
export function counterGaps(ini: Record<string, unknown>, after: Record<string, unknown> | null): string[] {
  if (!after) return [];
  return Object.keys(COUNTERS).filter(s => Number(ini[`${s}.Enabled`]) && !Object.keys(after).some(k => COUNTERS[s].test(k)))
    .map(s => `counters not recorded: ${s}`);
}
// minCounters gate on the /native answer after the load: '' = go, else why the job refuses
export function counterGate(c: Record<string, unknown> | null, min?: number): string {
  if (min === undefined) return '';
  if (!c) return `minCounters ${min}: /native did not answer`;
  const v = Number(c.version);
  return Number.isFinite(v) && v >= min ? '' : `minCounters ${min}: the asi reports counters v${c.version ?? '?'} (module for this ini missing; build it first)`;
}
export function pickCounters(c: Record<string, unknown> | null, sections: string[]): Record<string, unknown> | null {
  if (!c) return null;
  const res = sections.map(s => COUNTERS[s]).filter(Boolean);
  return Object.fromEntries(Object.entries(c).filter(([k]) => k === 'version' || k === 'error' || res.some(r => r.test(k))));
}
// last `save: result` line (savewrite.cpp) in a ts3native.log slice
export function lastSave(text: string): { result: number; totalMs: number } | null {
  const m = [...text.matchAll(/^save: result (\d+) travel \S+ total (\d+) ms/gm)].at(-1);
  return m ? { result: Number(m[1]), totalMs: Number(m[2]) } : null;
}
// age-save.ts "HH:MM:SS saved <name>" -> name (checkpoints <name>-dayN, then the final <name>)
export const savedName = (line: string) => line.match(/^\d\d:\d\d:\d\d saved (\S+)\s*$/)?.[1] ?? null;
// nativeRequire: flatDelta (fixes-require.ts, shared with the native_mark / native_check repro steps)
// logRequire / logForbid text: the early and end checks read the log the same way (utf8: ts3native writes "§" as C2 A7; a latin1
// read made it "Â§" and the early check missed every "§44" rule, bp-vbowner-correct-1 m1124b 2026-11-24)
// docs/12387: the counter's last sample line (its other lines are not samples)
function lastVisitorCount(text: string): string | undefined { return text.match(/visitor-count: sample=.*/g)?.pop(); }
export const ruleLogText = (f: string) => readFileSync(f, 'utf8');
// logRequire: { "<regex>": min lines } over this job's ts3native.log copy; failed rules as text
export function logFails(text: string, req: Record<string, number>): string[] {
  return Object.entries(req).flatMap(([re, min]) => { const n = text.split(/\r?\n/).filter(l => new RegExp(re).test(l)).length; return n >= min ? [] : [`log /${re}/ ${n} lines (want >= ${min})`]; });
}
export function logReport(text: string, rules: Record<string, string>): string[] {
  return Object.entries(rules).map(([re, sw]) => `${logFails(text, { [re]: 1 }).length ? 'not proven' : 'proven'} ${sw}`);
}
// A hollow run (verdict.ts HOLLOW: nothing proven) reports its own non-event before the log rules are read: a repro step's or an
// until's "hollow repro: <why>" (repro.ts, profile-world.ts, repro-loop.ts hollowTag), a child's HOLLOW verdict word, or an "N/A: "
// precondition line (verdicts(): a repro step that reports N/A). A logRequire / nativeRequire miss in such a run is that same
// non-event, not a missing or wrong result, so the "events not fired" line reads HOLLOW (rerun), never FAIL (night-plan.ts then
// triages no "regex miss"). hollowWhy returns the marker line, or '' when the run is not hollow. Narrow on purpose:
//   - profile.repros windows: every window must be hollow; one that ran may own the missing line, so the miss stays FAIL
//   - only the events line changes: every other FAIL line stays (a forbidden line is its own FAIL line, hollow or not; so is an
//     "FAIL early" stop at an expectLog step, where the event's checkpoint was reached and its line was not there)
//   - the row stays not passed (row.pass false), and an expectFail job never turns a HOLLOW-only row into "failed as expected"
// mutant: ["hollow marker ignored", "(ls ?? []).find(l => HOLLOW_MARK.test(l)) ?? ''", "''"]
// mutant: ["one hollow window is enough", "return m.every(Boolean) ? m[0] : ''", "return m.find(Boolean) ?? ''"]
// mutant: ["a hollow miss reads FAIL", ": hollow ? `HOLLOW: ${who}events not fired", ": false ? `HOLLOW: ${who}events not fired"]
// mutant: ["N/A precondition not hollow", "|^N\\/A: (?!retry:)/", "|^N\\/A:x (?!retry:)/"]
// mutant: ["a retried row reads hollow", "|^N\\/A: (?!retry:)/", "|^N\\/A: /"]
export const HOLLOW_MARK = /\bhollow repro: |\bHOLLOW\b|^N\/A: (?!retry:)/; // N/A: retry: is neutralizeRetried's, no precondition
export function hollowWhy(lines: string[], windows?: { verdict?: string[] }[]): string {
  const mark = (ls?: string[]) => (ls ?? []).find(l => HOLLOW_MARK.test(l)) ?? '';
  if (windows?.length) { const m = windows.map(w => mark(w.verdict)); return m.every(Boolean) ? m[0] : ''; }
  return mark(lines);
}
// the repro event line of a job (who '') or of one profile.repros window (who '<id>: '): PASS, HOLLOW (hollowWhy) or FAIL
export const eventsLine = (fails: string[], hollow: string, who = ''): string => !fails.length ? `PASS: ${who}repro events fired`
  : hollow ? `HOLLOW: ${who}events not fired: ${fails.join('; ')} (hollow run: ${hollow.slice(0, 160)})` : `FAIL: ${who}events not fired: ${fails.join('; ')}`;
// early logRequire (Rodney 2026-11-24: bp-lanea-travel-reload sat ~20 min in the profile window after its required line was already
// missing at the travel step). profile-world.ts prints CHECKPOINT_RE lines: "repro checkpoint [..regexes]" after a step with an
// expectLog key (its regexes, or "*" for every early rule) and "repro checkpoint *end" when the repro's last step is done.
// checkAt: "end" (whole job) or { "<regex>": "end" } keeps a rule for the end check only (lines only the profile window writes).
// A named checkpoint wants the full count; the repro end fails a rule only at 0 lines (a counted rule may still grow in the window).
export const CHECKPOINT_RE = /^\d\d:\d\d:\d\d repro checkpoint (\*end|\*|\[.*\])\s*$/;
export function earlyLogFails(text: string, req: Record<string, number>, checkAt: 'end' | Record<string, 'end'> | undefined, which: string): string[] {
  if (checkAt === 'end') return [];
  const named: string[] | null = which.startsWith('[') ? JSON.parse(which) : null, end = which === '*end';
  const rules = Object.entries(req).filter(([re]) => named ? named.includes(re) : !(checkAt as Record<string, string> | undefined)?.[re]);
  return logFails(text, Object.fromEntries(rules.map(([re, n]) => [re, end ? 1 : n]))).map(f => `${f} at ${end ? 'the repro end' : 'an expectLog step'}`);
}
export function checkCheckAt(c: unknown, req: Record<string, number> | undefined, at: string) {
  if (c === undefined || c === 'end') return;
  if (!c || typeof c !== 'object' || Array.isArray(c)) throw new Error(`${at}: checkAt must be "end" or { "<logRequire regex>": "end" }`);
  for (const [re, v] of Object.entries(c)) if (v !== 'end' || !req?.[re]) throw new Error(`${at}: checkAt /${re}/ must be a logRequire key mapped to "end"`);
}
// expectFail: true (night run 11-24: the tuneisolate OFF arm FAILs by design and cost a whole-queue rerun): a FAIL row is a PASS as
// expected (old FAIL lines kept as "(failed as expected) ..."); a PASS row is a FAIL (the repro does not separate the arms); a
// crash, kill, N/A or VOID row stays what it is
// expectCrash: "<regex on row.crash>" (with crashHunt and a logRequire proof line): the arm that must take the game down. A crash with its proof lines
// is a PASS "REPRODUCED" (crashed cleared, so verdict.ts does not read a crash); no crash, a timeout, another crash or a
// missing proof line is a FAIL.
// mutant: ["a quiet run passes", "|| !row.crashed ||", "||"]
// mutant: ["a crash without proof passes", "const bad = row.timedOut || !row.crashed || miss ||", "const bad = row.timedOut || !row.crashed ||"]
// mutant: ["any crash is the hunted one", "|| !new RegExp(sig).test(String(row.crash ?? ''))", ""]
// mutant: ["a timeout reads reproduced", "const bad = row.timedOut ||", "const bad ="]
export function expectedCrash(sig: string, row: { timedOut?: boolean; pass?: boolean; crashed?: boolean; crash?: unknown; crashExpected?: unknown; killed?: boolean; na?: boolean; knownCause?: string; verdict: string[]; error?: string | null; selfCheckFail?: string; exitCode?: number | null }) {
  if (row.killed || row.na || naRow(row) || row.knownCause) return;
  const miss = row.verdict.some(v => /^(FAIL|HOLLOW): .*(events not fired|log rules not checked)/.test(v)); // eventsLine's forms, or no log copy
  const bad = row.timedOut || !row.crashed || miss || !new RegExp(sig).test(String(row.crash ?? ''));
  if (bad) { row.verdict.push(row.timedOut ? 'FAIL: NOT REPRODUCED: the expectCrash job timed out' : !row.crashed ? 'FAIL: NOT REPRODUCED: the expectCrash job did not crash' : miss ? 'FAIL: HOLLOW crash: a proof line is missing, not the hunted crash' : `FAIL: NOT REPRODUCED: another crash (want /${sig}/)`); row.pass = false; return; }
  const old = [...row.verdict.filter(childFail), ...(row.error ? [`error: ${row.error}`] : [])];
  row.verdict = [`PASS: REPRODUCED: crashed as expected (expectCrash): ${String(row.crash).split('\n').find(l => new RegExp(sig).test(l))?.trim().slice(0, 160)}`, ...row.verdict.filter(v => !childFail(v)), ...old.map(v => `(crashed as expected) ${v}`)];
  row.crashExpected = row.crash ?? true; delete row.crash; row.crashed = false; row.error = null; row.exitCode = 0; delete row.selfCheckFail; row.pass = true;
}
export function expectedFail(j: { expectFail?: boolean; expectFailSeen?: string }, row: { pass?: boolean; crashed?: boolean; killed?: boolean; na?: boolean; knownCause?: string; verdict: string[]; error?: string | null; selfCheckFail?: string; exitCode?: number | null }) {
  if (!j.expectFail || row.crashed || row.killed || row.na || naRow(row) || row.knownCause) return;
  if (row.pass) { row.verdict.push('FAIL: expectFail job passed (the repro does not separate this arm)'); row.pass = false; return; }
  const old = [...row.verdict.filter(childFail), ...(row.error ? [`error: ${row.error}`] : []), ...(row.selfCheckFail ? [`self-check: ${row.selfCheckFail}`] : [])];
  // expectFailSeen: the control's FAIL counts only when the proof line was seen; its logRequire miss means the arms never competed = HOLLOW
  // only the logRequire miss ("(want >= "): the same regex may sit in logForbid, whose FAIL line proves the bug showed
  if (j.expectFailSeen && old.some(v => v.split(`log /${j.expectFailSeen}/ `).slice(1).some(t => /^\d+ lines \(want >= /.test(t)))) { row.verdict.push(`FAIL: HOLLOW control: expectFail needs log /${j.expectFailSeen}/ and it was not seen (the old bug never showed, the fixed arm proves nothing)`); row.pass = false; return; }
  // mutant: ["a HOLLOW-only row fails as expected", "if (!old.length && row.verdict.some(l => /^HOLLOW: /.test(l))) return;", ""]
  if (!old.length && row.verdict.some(l => /^HOLLOW: /.test(l))) return; // nothing failed, nothing proven (eventsLine): stays not passed
  row.verdict = [`PASS: failed as expected (expectFail): ${(old[0] ?? '').slice(0, 160)}`, ...row.verdict.filter(v => !childFail(v)), ...old.map(v => `(failed as expected) ${v}`)];
  row.error = null; row.exitCode = 0; delete row.selfCheckFail; row.pass = true;
}
// modSet: the set dir needs set.json with a files list naming packages that exist (night run 11-24: split sets without one crashed
// the inventory with "Cannot read properties of undefined (reading 'map')"); '' when fine
export function modSetProblem(dir: string): string {
  const sj = join(dir, 'set.json');
  if (!existsSync(sj)) return `no ${sj} (build the set with tools/mod-set.ts build)`;
  let m: any; try { m = JSON.parse(readFileSync(sj, 'utf8')); } catch (e) { return `${sj} is not JSON: ${(e as Error).message}`; }
  if (!Array.isArray(m?.files) || !m.files.length) return `${sj} has no "files" list (split sets need one too: [{ file, mod, bytes, sha256 }])`;
  const miss = m.files.map((f: any) => f?.file).filter((f: unknown) => typeof f !== 'string' || !existsSync(join(dir, f)));
  return miss.length ? `${sj} lists files missing in the set: ${miss.slice(0, 3).join(', ')}` : '';
}
// ts3native.ini value of [sec] key (number), NaN when absent
export function iniNum(ini: string, sec: string, key: string): number {
  const b = ini.split(/^\s*\[/m).find(x => x.toLowerCase().startsWith(sec.toLowerCase() + ']')) ?? '';
  return Number(b.match(new RegExp(`^\\s*${key}\\s*=\\s*(-?\\d+)\\b`, 'im'))?.[1] ?? NaN);
}
// every [Section] with Enabled >= 1 in the ini the game started with, so a row names all features it ran (docs/236: the minimal
// EA ini of the 7-series runs turned several features on in one run without saying so)
export const iniFeaturesOn = (ini: string): string[] =>
  ini.split(/^\s*\[/m).slice(1).map(b => b.match(/^([^\]]+)\]/)?.[1] ?? '').filter(s => s && iniNum(ini, s, 'Enabled') >= 1);
// pre-run self check: any "FAIL ..." hook line ts3native wrote so far means a feature the job relies on is off, run void
// (2026-10-22/23: 4 runs PASSed with "FAIL route worker:", Frida prologue on the runtime_invoke slot); '' when fine
// baseline save integrity (2026-10-24: Baseline-BP-Spring was overwritten by a manual Save and no run noticed): the Baseline-* /
// Story-* save the job loads and ApexTest-Town are hashed before and after every job; a change fails the job and stops the queue
export function guardedSaves(save: string): string[] {
  const f = (x: string) => (/\.sims3$/i.test(x) ? x : `${x}.sims3`);
  return [...new Set([save, 'ApexTest-Town'].filter(x => /^(baseline|story)-/i.test(x) || /^apextest-town(\.sims3)?$/i.test(x)).map(f))];
}
// no skip here: a hash over fewer files would be wrong, so a file that vanishes mid-walk throws (dry run: see the save guard line)
export function hashSave(dir: string): string { // a save is a folder; 'missing' when absent
  if (!existsSync(dir)) return 'missing';
  const h = createHash('sha256');
  for (const n of readdirSync(dir, { recursive: true }).map(String).sort()) {
    const p = join(dir, n);
    if (statSync(p).isFile()) h.update(n.replace(/\\/g, '/')).update('\0').update(readFileSync(p)).update('\0');
  }
  return h.digest('hex').slice(0, 16);
}
export const hashSaves = (savesDir: string, names: string[]): Record<string, string> => Object.fromEntries(names.map(n => [n, hashSave(join(savesDir, n))]));
export const saveDrift = (before: Record<string, string>, after: Record<string, string>) =>
  Object.keys(before).filter(n => after[n] !== before[n]).map(n => `${n} ${before[n]} -> ${after[n] ?? 'not hashed'}`);
// noisy timing job (early stop or a high end verdict): run it once more at the end of this queue run as <id>-rerun
export function noisyRerun(j: Job, row: { noise?: string; error?: string | null }, ids: string[]): Job | null {
  if (!j.run.profile || j.noiseCheck === false || j.rerunOf) return null;
  if (row.noise !== 'high' && !/noisy machine early/.test(row.error ?? '')) return null;
  const id = `${j.id}-rerun`;
  return ids.includes(id) ? null : { ...j, id, rerunOf: j.id, note: `rerun of ${j.id} (noisy machine)${j.note ? `: ${j.note}` : ''}` };
}
// docs/370 §81.2: a clouded_sweep job whose sweep began and did not end (the game ended in a lot, or a failed rewind had no in-session
// reload) runs again right after it as <root>-resumeN (fresh start + born-clouded load, repro.ts --sweep-resume): the done lots are
// skipped, the open one is recorded FAIL [crash]. At most SWEEP_RESUMES per job; crashStop still applies (a crash right after a crash stops)
export const SWEEP_RESUMES = 3;
export function sweepResume(j: Job, progress: string, ids: string[]): Job | null {
  if (!j.run.repro || !resumeDue(sweepState(progress))) return null;
  const root = j.sweepResumeOf ?? j.id, n = ids.filter(x => x.startsWith(`${root}-resume`)).length;
  return n >= SWEEP_RESUMES ? null : { ...j, id: `${root}-resume${n + 1}`, sweepResumeOf: root, note: `resume of the clouded sweep of ${root}${j.note ? `: ${j.note}` : ''}` };
}
// EA package-lock deadlock at the menu/load phase (docs/539 §13.8): the hang's kill dump named the cycle (game-alive.ts lockWaits).
// The job runs once more right after it as <id>-retry (the game is closed and restarted in between, as for any next job); a second hang
// of the same kind, or any other hang, is a FAIL. The first attempt's row becomes N/A with "retry: EA package-lock deadlock".
export const DEADLOCK_RETRY = `retry: ${EA_PACKAGE_LOCK}`;
export function deadlockRetry(j: Job, row: { crashed?: boolean; timedOut?: boolean }, jobLog: string, ids: string[]): Job | null {
  if (j.retryOf || j.expectHang || row.crashed || row.timedOut || !jobLog.includes(EA_PACKAGE_LOCK) && !jobLog.includes(`${PKG_ABBA}: `) || !/world load: nothing moved/.test(jobLog)) return null;
  const id = `${j.id}-retry`;
  return ids.includes(id) ? null : { ...j, id, retryOf: j.id, note: `${DEADLOCK_RETRY} in ${j.id}, load retried once${j.note ? `: ${j.note}` : ''}` };
}
// queue job key expectHang: "pkg-abba" (docs/539 §13.9.5, the forced repro's Mode 0 arm): the job must end in that hang. Caught (the
// "pkg-abba:" stall label, or the "[PkgLock] ABBA:" line in the game's ts3native.log) = PASS, the hang's own FAIL lines kept as
// "(hung as expected) ..."; not caught = FAIL (the repro's window model is wrong: docs/539 §13.9.5 says stop and re-read the dump)
export function expectedHang(j: Job, row: { verdict: string[]; error?: string | null; exitCode?: number | null; selfCheckFail?: string; crashed?: boolean }, jobLog: string, nativeTail: string) {
  if (!j.expectHang) return;
  const label = `${j.expectHang}: `, line = jobLog.split(/\r?\n/).find(l => l.includes(label));
  const hit = line?.slice(line.indexOf(label)) || (j.expectHang === PKG_ABBA ? pkgAbba(nativeTail) : '');
  if (!hit || row.crashed) { row.verdict.push(`FAIL: expected hang ${j.expectHang} not caught${row.crashed ? ' (the game crashed)' : ''}`); return; }
  const old = [...row.verdict.filter(childFail), ...(row.error ? [`error: ${row.error}`] : []), ...(row.selfCheckFail ? [`self-check: ${row.selfCheckFail}`] : [])];
  row.verdict = [`PASS: expected hang caught: ${hit.slice(0, 200)}`, ...row.verdict.filter(v => !childFail(v)), ...old.map(v => `(hung as expected) ${v}`)];
  row.error = null; row.exitCode = 0; delete row.selfCheckFail;
}
// fold groups (fold-queue.ts): a job of a shared prefix or shared final (soloRepro = its own repro) that fails in a step it shares with
// other jobs runs once more alone, in a fresh session; that run's verdict counts. In-world jobs fail on their own unless the prefix failed.
export const SOLO_RETRY = 'retry: failed in a step shared with other jobs';
export const soloJob = (j: Job): Job => ({ ...j, run: { repro: j.soloRepro! }, soloRepro: undefined, rewindAt: undefined, foldGroup: undefined });
export function soloRetry(j: Job, row: { pass?: boolean; crashed?: boolean; prefixFail?: boolean; retriedAs?: string; knownCause?: string }, ids: string[]): Job | null {
  const id = `${j.id}-solo`;
  if (!j.soloRepro || row.pass || row.retriedAs || row.knownCause || ids.includes(id)) return null;
  return row.prefixFail || j.rewindAt === 'Final' ? { ...soloJob(j), id, retryOf: j.id } : null;
}
// the first attempt's row: no FAIL line of a run that never got past the menu (idempotent; "first attempt (hung):" matches no verdict pattern)
export function neutralizeRetried(row: { verdict: string[]; error?: string | null; selfCheckFail?: string; retriedAs?: string; retryWhy?: string; retryWas?: string[] }, id: string) {
  const old = row.verdict.filter(v => !/^(N\/A: retry:|first attempt \(hung\):)/.test(v));
  if (old.length || row.error || row.selfCheckFail) row.retryWas = [...(row.retryWas ?? []), ...old, ...(row.error ? [`error: ${row.error}`] : []), ...(row.selfCheckFail ? [`self-check: ${row.selfCheckFail}`] : [])];
  row.verdict = [`N/A: ${row.retryWhy ?? DEADLOCK_RETRY}, rerun queued as ${id}`, ...(row.retryWas ?? []).map(v => `first attempt (hung): ${v}`)];
  row.error = null; delete row.selfCheckFail; row.retriedAs = id;
}
// which row of a noisy pair counts (results page note)
export const countsNote = (row: { rerun?: string; rerunOf?: string; noise?: string; error?: string | null }) =>
  row.rerun ? `noisy: does not count, rerun as ${row.rerun}` : row.rerunOf ? (row.noise === 'high' || /noisy machine early/.test(row.error ?? '') ? `rerun of ${row.rerunOf}: noisy again, neither counts` : `rerun of ${row.rerunOf}: counts instead of it`) : '';

// ---- measurement smoke (header): which jobs are timing, how long, the smoke job, heavy tools, the smoke verdict
export const SMOKE_OVER_MIN = 60, SMOKE_MIN = 10;
export const isTimingJob = (j: Job) => !!j.run.profile && j.noiseCheck !== false;
const profMinutes = (p: any): number => p.repros?.length ? p.repros.reduce((s: number, r: any) => s + Number((typeof r === 'object' && r.minutes) || p.minutes), 0) : Number(p.minutes);
// a queue with timing jobs (profile / ABBA / hitch arms) refuses a tree whose selftest stamp deferred its TIMING checks or that has no stamp at all ('' = ok)
export const timingStampProblem = (jobs: Job[], stamp: { timing?: string; deferred?: string[] } | undefined) => jobs.some(isTimingJob) ? (stamp ? timingDeferredProblem(stamp) : 'no selftest stamp for this tree: run node tools/selftest-all.ts --timing') : '';
export const timingMinutes = (jobs: Job[]) => jobs.filter(isTimingJob).reduce((s, j) => s + profMinutes(j.run.profile), 0);
export function smokeJob(q: unknown, jobs: Job[]): Job | null {
  const declared = !Array.isArray(q) && (q as any)?.smoke;
  if (declared) return parseQueue([{ id: 'smoke', ...declared }])[0];
  const t = jobs.find(isTimingJob);
  if (!t) return null;
  const p: any = { ...t.run.profile, minutes: Math.min(t.run.profile!.minutes, SMOKE_MIN) }, r = p.repros?.[0];
  if (r) p.repros = [typeof r === 'string' ? r : { ...r, minutes: Math.min(r.minutes ?? p.minutes, SMOKE_MIN) }];
  return { ...t, id: `${t.id}-smoke`, reuseSession: false, run: { profile: p } } as Job;
}
// heavy measurement tools a job has on: the timing verdict's rule (run-verdict.ts), checked before the run instead of after
// (per profile.repros window, its item merged in, as rowTiming does)
export function heavyTools(j: Job, repoIniText: string, costs = toolCosts()): string[] {
  const p: any = j.run.profile, ps = p?.repros?.length ? p.repros.map((r: any) => ({ ...p, ...(typeof r === 'object' ? r : {}), repro: typeof r === 'string' ? r : r.id })) : [p];
  return [...new Set(ps.flatMap((q: any) => toolsOn(withBaseIni({ ini: j.ini, run: { profile: q } }, repoIniText))).map((t: string) => t.replace(/ \(on arm\)$/, '')))]
    .filter(t => costs.tools[t]?.class === 'heavy');
}
// one profile window of the smoke: arms = A/B or armed loop; iters = hitch-ab runIters, wait = wait-ab seconds per side
// A rerun on the same UTC date must not overwrite the first run's per-tag files: first free of base, base-r2, base-r3 ...
export const freeTag = (base: string, taken: (tag: string) => boolean): string => { let t = base, n = 1; while (taken(t)) t = `${base}-r${++n}`; return t; };
// a file of tag t: t then '-' or '.', but not a file of a longer sibling tag that extends t (2026-11-04: combo-rtotail ran after
// combo-rtotail-shadow, whose files start with 'combo-rtotail-', so it ran as combo-rtotail-r2 and the reports missed it)
export const tagOwns = (t: string, f: string, siblings: string[]): boolean =>
  (f.startsWith(`${t}-`) || f.startsWith(`${t}.`)) && !siblings.some(o => o.startsWith(`${t}-`) && (f.startsWith(`${o}-`) || f.startsWith(`${o}.`)));
export type SmokeWin = { tag: string; arms: boolean; iters: { on: number; off: number } | null; invalid: string | null; wait: { on: number; off: number } | null };
export function smokeProblems(x: { row: any; wins: SmokeWin[]; log: string; p6: boolean; nativeLog: string }): string[] {
  if (!x.row) return ['no smoke row (child queue ended before the job did)'];
  const out: string[] = [];
  if (!x.row.pass) out.push(`smoke job failed: ${[...(x.row.verdict ?? []), x.row.error].filter(Boolean).join('; ').slice(0, 300) || 'no reason'}`);
  for (const w of x.wins) {
    if (w.invalid) out.push(`${w.tag}: run invalid: ${w.invalid}`);
    if (!w.arms) continue;
    if (!w.iters || w.iters.on < 1 || w.iters.off < 1) out.push(`${w.tag}: hitch-ab per-arm split missing (${w.iters ? `on ${w.iters.on} / off ${w.iters.off}` : 'no slices'})`);
    if (!w.wait || !(w.wait.on > 0 && w.wait.off > 0)) out.push(`${w.tag}: wait-ab per-arm split missing (${w.wait ? `on ${w.wait.on} s / off ${w.wait.off} s` : 'no output'})`);
  }
  if (x.p6) for (const a of [0, 1]) if (!x.nativeLog.includes(`p6 waits arm ${a} `)) out.push(`[P6Waits] no 'p6 waits arm ${a}' line in ts3native.log`);
  const fw = /fixed-work: [^\n]*PROBLEMS: [^\n]*/.exec(x.log); // X4 report line (fixedwork-report.ts): same-arm slices must agree, else X4 is dropped (docs/244)
  if (fw) out.push(`fixed-work bench: ${fw[0].slice(fw[0].indexOf('PROBLEMS'), fw[0].indexOf('PROBLEMS') + 200)}`);
  const rb = /native_set: [^\n]*(did not stick|not an integer|unknown ts3native switch)[^\n]*/.exec(x.log);
  if (rb) out.push(`switch read-back: ${rb[0].slice(0, 200)}`);
  return out;
}

export function hookFailLine(log: string): string {
  const m = log.match(/^FAIL [^\r\n]*/m);
  return m ? `self check: ts3native hook failed, run void (${m[0].slice(0, 160)})` : '';
}
// route worker hook state from /native invokeHook: it installs at the first worker plan, not at start-up (2026-10-23 sv-soak-v014 /
// ip-rvb-v014: asi.rel0360 hooked after the Frida profiler had rewritten 0xE5A600, invokeHook -1, all plans sync, both PASSed);
// 'wait' until a plan ran, '' when hooked or not asked for
export function routeHookState(ini: string, n: any): string {
  if (iniNum(ini, 'RouteAsync', 'Enabled') !== 1 || iniNum(ini, 'RouteAsync', 'Mode') < 1 || !n || !('invokeHook' in n)) return '';
  const v = Number(n.invokeHook);
  return v > 0 ? '' : v < 0 ? 'self check: route worker hook failed (invokeHook -1): async off, run void' : 'wait';
}
// a job stopped by its own early log rule (FAIL early, child stopped) kills the game, so /native cannot answer at the end: the real FAIL stays, no UNKNOWN void on top (2026-12-19 showerpeeplan: a wrong logRequire regex hid behind 'did not answer')
export const earlyStopKeepsFail = (verdict: string[], c1: any): boolean => !c1 && verdict.some(v => /FAIL early:/.test(v));
// post-run self check: [RouteAsync] on but no async job started = the async arm never ran ('' when fine)
export function asyncIdle(ini: string, c0: any, c1: any, saveOnly = false): string {
  if (iniNum(ini, 'RouteAsync', 'Enabled') !== 1 || iniNum(ini, 'RouteAsync', 'Mode') < 1) return '';
  if (c1?.error) c1 = null;  // an error reply ("script has been destroyed" after an early-gate stop) is no answer, not an asi without the counter
  if (!c1 || !('asyncStarted' in c1)) return `UNKNOWN: [RouteAsync] on but /native ${c1 ? 'has no asyncStarted' : 'did not answer'}: run void`; // docs/236: absent is never ok
  // a save-and-quit job (quitsGame: quit-cycle --minutes 0, ~15 s in world) may see no route plan at all: nothing to run async, so no void
  // (2026-11-19 sp-save-oldpkg: planOnCalls 30 -> 30, asyncStarted 0); one plan in the window and the check applies again
  const plans = (o: any) => Number(o?.planOnCalls ?? NaN) + Number(o?.planOffCalls ?? 0);
  if (saveOnly && plans(c1) - plans(c0) === 0) return '';
  const d = Number(c1.asyncStarted) - Number(c0?.asyncStarted ?? 0);
  return d > 0 ? '' : `self check: [RouteAsync] on but ${d} async route jobs started (invokeHook ${c1.invokeHook ?? '?'}): async off, run void`;
}
// post-run self check of a profile job, beside asyncIdle: every enabled feature must show work. ini keys (all >= 1) -> /native
// counters whose summed rise must be > 0; an asi without the counter (older version) is skipped. Counter names: tools/probe/agent.js
// nativeCounters (rgEntries v16, usfDeferred v74, rcDeferred/rcWould v104; RefcountGuardMode 0 counts rcWould only)
// ts3fixes rows (fix set): switch on in the agent's `patches` reply -> its `patches` counters (PatchHandlers.cs) must rise, but
// only when the job's sim time covered the game event that runs the fix (when: '3am' = the 3 AM Overwatch/stuck-check alarms,
// 'load' = ErrorTrap's pass a sim-minute after a world load, counted since the session's load); else "not reached", never void.
// standDown: an applied-log line that turns the fix off for this install (mod missing, other build, upstream marker): skip.
// NOTE 2026-10-24: a hitch analysis concluded these fixes never ran because their task names never showed in hitch lines
// (>= 300 ms) while the live counters showed them running. Task names in hitch lines are not evidence of a fix being off: a fix
// that works makes its ticks short, so it drops out of the hitch lines. Judge by these counters.
// record: counters only (before/after in the row and the verdict line), never a void or a note (docs/163 §10.1: stuck-check
// outcomes 297-301 for reset parity on every job with stuckcheckown or stuckcheckcap on)
// margin: sim minutes after the event before an idle counter voids (default 10, eventCovered)
export const ACTIVITY: { what: string; on: string[]; counters: string[]; fix?: string; when?: '3am' | 'load'; margin?: number; standDown?: RegExp; record?: boolean; after?: [string, string]; progress?: [string, string] }[] = [
  { what: '[RouteGate] Enforce', on: ['RouteGate.Enabled', 'RouteGate.Enforce'], counters: ['rgEntries'] },
  { what: '[Discourage] DeferFootprint', on: ['RouteAsync.Enabled', 'RouteAsync.Mode', 'Discourage.Enabled', 'Discourage.DeferFootprint'], counters: ['usfDeferred'] },
  { what: '[RouteAsync] RefcountGuard', on: ['RouteAsync.Enabled', 'RouteAsync.Mode', 'RouteAsync.RefcountGuard'], counters: ['rcDeferred', 'rcWould'] },
  // Verify runs (docs/236): 0 mismatches with 0 calls is no verification
  { what: '[WaterJps] Verify', on: ['WaterJps.Enabled', 'WaterJps.Verify'], counters: ['waterJpsCallsK', 'waterJpsCellsK'] },
  { what: '[LotSinCos] Verify', on: ['LotSinCos.Enabled', 'LotSinCos.Verify'], counters: ['lscCallsK', 'lscHitsK'] },
  // docs/258 option C: plan answers or first-call learning; with --ab equalsfast the on arms carry it
  { what: '[EqualsFast]', on: ['EqualsFast.Enabled'], counters: ['eqHits', 'eqFtNew'] },
  // margin 130 (judged from 05:10): from 11:53 every BP job ending <= 04:26 (993 sim min) read owchain_alarms 0, every one from 05:16 (1043) read 1
  // (queue jsonl 10-25..11-17); bp-ddc-park1/2 (11-17, 04:18 / 03:51) and bp-m1112b-verify (11-13, 03:29) voided at margin 10
  { what: 'ts3fixes overwatchchain', on: [], fix: 'overwatchchain', when: '3am', margin: 130, counters: ['owchain_alarms', 'owspread_types_run'], standDown: /^overwatchspread: .*\boff\b/ },
  // after: [switch, pass counter]: with easpreadlots on, EA's 3 AM venue cleanup arms the stuck checks (RunStuckCheckHelper.Init per Sim,
  // EaSpread.cs LotCleanupTask) only after its sliced lot pass, which counts easpread_lots_passes when it ends; slow-tick jobs
  // (MonoJit Mode=2 verify) passed 03:00 by 136-244 sim min with no check queued (bp-m1112b-jit 11-12, bp-jb-verify 11-13)
  { what: 'ts3fixes stuckcheckasync', on: [], fix: 'stuckcheckasync', when: '3am', counters: ['stuckcheckasync_queued', 'stuckcheckasync_run'], after: ['easpreadlots', 'easpread_lots_passes'] },
  // progress: [work counter, failure counter]: ErrorTrapSpread is slow by design (a small per-tick budget; Mode=2 verify doubles each
  // compiled get_Current), so 0 passes with the work counter still rising between the end read and one 30 s later is a pass in
  // progress (Rodney 11-29, docs/51 §645); FAIL only on a stall (no rise between those two reads) or a failure count
  { what: 'ts3fixes errortrapspread', on: [], fix: 'errortrapspread', when: 'load', counters: ['etspread_passes'], standDown: /^errortrapspread: .*\boff\b/, progress: ['etspread_inventories', 'etspread_failed'] },
  ...['stuckcheckown', 'stuckcheckcap'].map(fix => ({ what: `ts3fixes ${fix} outcomes`, on: [], fix, when: '3am' as const, record: true,
    counters: ['stuckcheckcap_marked', 'stuckcheck_noplan', 'stuckcheck_notstuck', 'stuckcheck_rearmed', 'stuckcheck_reset'] })),
];
export function featureIdle(ini: string, c0: any, c1: any): string[] {
  if (c1?.error) c1 = null;  // as asyncIdle
  return ACTIVITY.filter(a => !a.fix && a.on.every(k => iniNum(ini, k.split('.')[0], k.split('.')[1]) >= 1)).flatMap(a => {
    const miss = c1 ? a.counters.filter(k => !(k in c1)) : a.counters; // docs/236: an absent counter is UNKNOWN, never ok (was: skipped)
    if (miss.length) return [`UNKNOWN: ${a.what} on but ${miss.join('+')} missing from /native${c1 ? ' (asi without the counter)' : ' (no answer)'}: run void`];
    const d = a.counters.reduce((s, k) => s + Number(c1[k]) - Number(c0?.[k] ?? 0), 0);
    return d > 0 ? [] : [`self check: ${a.what} on but ${a.counters.join('+')} rose ${d}: feature idle, run void`];
  });
}
// did sim time t0 -> t1 (agent `time`: minutes_total, clock "HH:MM") pass the event, with `margin` sim minutes for the fix to run?
// 3am: the next 03:00 after t0 (exactly 03:00 at t0 counts as the next day's: fired or not is unknown); load: >= margin minutes ran
export function eventCovered(when: '3am' | 'load', t0: any, t1: any, margin = 10): boolean {
  const e = Number(t1?.minutes_total) - Number(t0?.minutes_total), m = /^(\d+):(\d+)$/.exec(String(t0?.clock ?? ''));
  if (!(e >= 0)) return false;
  if (when === 'load') return e >= margin;
  if (!m) return false;
  const dist = ((180 - (Number(m[1]) * 60 + Number(m[2]))) % 1440 + 1440) % 1440 || 1440;
  return e >= dist + margin;
}
// post-run check of the ts3fixes rows (p0/p1 = agent `patches` results before/after, t0/t1 = agent `time`): fails = void lines,
// notes = "not reached" / stood-down lines, counters = before/after of every row's counters (recorded in the queue row)
// counters: every row the agent reports, on or not. The agent's switch value is an explicit switch or its own guess for an unset
// one (PatchHandlers.cs reads unset overwatchchain/stuckcheckasync/errortrapspread as false although the shipped tuning has them
// on), so gating the record on it dropped owchain_alarms on every release-defaults job (docs/196 §4 step 1).
// judged (fails, notes) only when on from the job's configuration (profile fixesOn/fixesOff), else the switch read after the run:
// profile-world.ts restores the switches before p1 is read, so a --fixes-on switch reads off there (docs/163 §10.2)
// cfg.report: comma prefixes (profile.fixesReport + fixesOn names): matching `patches` keys are recorded too (counters: numbers,
// lists: arrays as read at the end), so a job shows why a fix did not act (docs/202 §3.6.3: D reject counters, refused callers)
// natural-hit census (tools/release/natural-hits.ts, docs/279 "Natural evidence"): every ts3fixes switch the agent's `patches` reply says
// is on, and every numeric `patches` key that rose over the job (missing before = from 0); compact, so every row carries it
export function patchCensus(p0: any, p1: any): { on: string[]; rose: Record<string, number> } | null {
  if (!p1 || typeof p1 !== 'object') return null;
  const rose: Record<string, number> = {};
  for (const [k, v] of Object.entries(p1)) if (typeof v === 'number') { const d = v - (typeof p0?.[k] === 'number' ? p0[k] : 0); if (d > 0) rose[k] = d; }
  return { on: Object.keys(p1).filter(k => p1[k] === true).sort(), rose };
}
// p2: a patches read ~30 s after p1, taken by the caller only when needLater is set: the progress rows' stall check
export function fixActivity(p0: any, p1: any, t0: any, t1: any, cfg: { fixesOn?: string; fixesOff?: string; report?: string } = {}, p2?: any) {
  let needLater = false;
  const fails: string[] = [], notes: string[] = [], counters: Record<string, { before: number | null; after: number }> = {}, lists: Record<string, unknown[]> = {};
  const pre = cfg.report?.split(',').filter(Boolean) ?? [];
  for (const k of p1 && pre.length ? Object.keys(p1).filter(k => pre.some(x => k.startsWith(x))) : []) {
    if (typeof p1[k] === 'number') counters[k] = { before: p0 && typeof p0[k] === 'number' ? p0[k] : null, after: p1[k] };
    else if (Array.isArray(p1[k])) lists[k] = p1[k];
  }
  const applied: string[] = Array.isArray(p1?.applied) ? p1.applied.map(String) : [];
  const on = new Set(cfg.fixesOn?.split(',') ?? []), off = new Set(cfg.fixesOff?.split(',') ?? []);
  for (const a of ACTIVITY.filter(x => x.fix)) {
    const miss = p1 ? a.counters.filter(k => !(k in p1)) : a.counters;
    if (miss.length) { // docs/236: a fix judged on with absent counters is UNKNOWN, never ok (was: skipped)
      if (!a.record && (on.has(a.fix!) || (p1?.[a.fix!] === true && !off.has(a.fix!)))) fails.push(`UNKNOWN: ${a.what} on but ${miss.join('+')} missing from the patches reply${p1 ? '' : ' (no answer)'}: run void`);
      continue;
    }
    for (const k of a.counters) counters[k] = { before: p0 && k in p0 ? Number(p0[k]) : null, after: Number(p1[k]) };
    if (a.record || !(on.has(a.fix!) || (p1[a.fix!] === true && !off.has(a.fix!)))) continue;
    const down = a.standDown && applied.find(l => a.standDown!.test(l));
    if (down) { notes.push(`${a.what}: stood down (${down.slice(0, 100)})`); continue; }
    // load: the pass may predate the before read (load, then job), so the session total counts; 3am: this job's rise
    const d = a.counters.reduce((s, k) => s + Number(p1[k]) - (a.when === 'load' ? 0 : Number(p0?.[k] ?? 0)), 0);
    if (d > 0) continue;
    if (a.progress) {
      const [work, failed] = a.progress, n = (x: any, k: string) => Number(x?.[k] ?? 0);
      if (n(p1, failed) > n(p0, failed)) { fails.push(`self check: ${a.what}: ${failed} rose ${n(p1, failed) - n(p0, failed)} (a pass failed)`); continue; }
      if (work in p1) {
        if (!p2) { needLater = true; notes.push(`${a.what}: no pass yet, ${work} ${n(p1, work)}: second read pending`); continue; }
        const rise = n(p2, work) - n(p1, work);
        if (rise > 0) { notes.push(`${a.what}: pass in progress (${work} ${n(p0, work)} -> ${n(p1, work)} -> ${n(p2, work)} 30 s later; slow by design)`); continue; }
        if (eventCovered(a.when!, t0, t1, a.margin)) { fails.push(`self check: ${a.what}: stalled, no pass and ${work} stayed ${n(p1, work)} over the last two reads`); continue; }
      }
    }
    const gate = a.after && p1[a.after[0]] === true && a.after[1] in p1 ? a.after[1] : '';
    if (gate) {
      counters[gate] = { before: p0 && gate in p0 ? Number(p0[gate]) : null, after: Number(p1[gate]) };
      const up = Number(p1[gate]) - Number(p0?.[gate] ?? 0);
      if (up <= 0) { notes.push(`${a.what}: not reached (${gate} rose ${up}: the 3 AM venue cleanup had not armed the stuck checks yet)`); continue; }
      // EA's RunStuckCheckHelper.CreateAlarm fires each armed check 20-60 sim min later: a pass that ended < 60 sim min before
      // the end read queued nothing yet (sv-jitsmall-time 11-16, Mode=2 verify: the time-sliced pass took most of the night)
      const end = [...(Array.isArray(p1.easpread_log) ? p1.easpread_log : [])].reverse().map(l => /^simmin (\d+) venue cleanup \(ours\)/.exec(String(l))).find(Boolean);
      const left = end ? Number(t1?.minutes_total) - Number(end[1]) : NaN;
      if (left < 60) { notes.push(`${a.what}: not reached (venue cleanup ended at simmin ${end![1]}, ${Math.round(left)} sim min before the end; EA fires the stuck checks 20-60 sim min after arming)`); continue; }
    }
    if (eventCovered(a.when!, t0, t1, a.margin)) fails.push(`self check: ${a.what} on but ${a.counters.join('+')} ${a.when === 'load' ? 'is' : 'rose'} ${d} although sim time ${t0?.clock}+${Math.round(Number(t1?.minutes_total) - Number(t0?.minutes_total))} min covered ${a.when === '3am' ? '03:00' : 'the after-load pass'}: fix idle, run void`);
    else notes.push(`${a.what}: not reached (sim ${t0?.clock ?? '?'} +${Math.round(Number(t1?.minutes_total) - Number(t0?.minutes_total)) || 0} min, no ${a.when === '3am' ? '03:00' : 'after-load pass'})`);
  }
  return { fails, notes, counters, lists, needLater };
}
// fixActivity's cfg: the job profile's fixesOn plus every repro item's own fixesOn (on in some window), the job's fixesOff;
// report = fixesReport + those fixesOn names + the profile.ab switches (2026-11-01: without them an --ab job's row lost the
// A/B switch's own counters, so mono-cost-report printed no lines for it)
// autoff* switch on: the agent's autoff_* counters (slots 763-776 autoff_t2_*/autoff_lot_*) and the autoff_reasons list (72-95 lot) are recorded too
// (2026-11-08: ip-offranks-verify triage could not split A4/A5 because they were not saved)
// script jobs (run.script, e.g. verify-shortcut.ts --on a,b) have no profile: their --on switches are the report prefixes, report
// only (no fixesOn, so no new self-check fails). 2026-11-12, docs/247 §12.11: release-verify script rows carried no unseenboat_ms list
export const scriptFixesCfg = (s?: string[]) => { const i = s ? s.indexOf('--on') : -1; return i >= 0 && s![i + 1] ? { fixesReport: s![i + 1] } : undefined; };
export const jobFixesCfg = (p: any) => {
  const fixesOn = [p?.fixesOn, ...(p?.repros ?? []).map((r: any) => r?.fixesOn)].filter(Boolean).join(',') || undefined;
  return { fixesOn, fixesOff: p?.fixesOff, report: [p?.fixesReport, fixesOn, p?.ab, /autoff/.test(`${fixesOn} ${p?.ab}`) ? 'autoff_' : ''].filter(Boolean).join(',') || undefined };
};
// ts3native.log copies to merge into the call-site DB: each repro slice (own game start after a reload) and the row's copy;
// mergeLog is idempotent per run, so slices of one start add only their growth
// the log copies the job's log rules read: phase copies (save matrix before its reload restarts), the slices of the repro
// windows up to the last one a reload followed and of the rewind games before the last reloaded one (that game's log is gone;
// the final copy only has the load after it), then the final copy. Later windows are in the final copy only: no line twice.
export const ruleLogs = (row: any): string[] => {
  const w: any[] = row.repros ?? [], last = w.map((r: any) => !!r.reloadedAfter).lastIndexOf(true);
  const g: any[] = row.games ?? [], gLast = g.map((x: any) => !!x.reloaded).lastIndexOf(true); // a game's reload comes before it
  return [...(row.phaseLogs ?? []), ...w.slice(0, last + 1).map((r: any) => r.nativeLog), ...g.slice(0, Math.max(gLast, 0)).map((x: any) => x.nativeLog),
    row.nativeLog].filter((f: string) => f && existsSync(f));
};
export const callsiteLogs = (row: any): string[] => [...new Set<string>([...(row.repros ?? []).map((r: any) => r.nativeLog), ...(row.games ?? []).map((x: any) => x.nativeLog), row.nativeLog].filter(Boolean))];
// profile.fixesOn: profile-world.ts prints `fixes on: <names> (verified)` after reading the switches back; '' when it did
export const fixesOnFail = (fixesOn: string | undefined, out: string) => !fixesOn || out.includes(`fixes on: ${fixesOn} (verified)`) ? ''
  : `self check: profile.fixesOn ${fixesOn} without its 'fixes on: ... (verified)' line, run void`;
// pairs (Measurement cost rule (ii), PLAN.md 2026-10-24): profile jobs whose ids differ only in the last -part (sv-soak-v014 /
// sv-soak-cand), or that hitch-ab pairs (ABBA <base>-off-N / <base>-on-N, two-load <base>-offfirst / <base>-onfirst), must carry
// the same profiler tools; a difference is a warning (a known cost may excuse it), never a refusal. fixesOff stays out: the
// on/off arms differ there by design.
const pairStems = (id: string) => [`L:${id.replace(/-[^-]*$/, '')}`, ...(/^(.*)-(on|off)(first)?(-\d+)?$/.exec(id)?.slice(1, 2).map(b => `B:${b}`) ?? [])];
export function pairWarnings(jobs: Job[]): string[] {
  const ps = jobs.filter(j => j.run.profile && j.id.includes('-')), out: string[] = [];
  const f = (v: unknown) => (v === undefined ? '-' : JSON.stringify(v)), cut = (s: string) => (s.length > 60 ? `${s.slice(0, 57)}...` : s);
  ps.forEach((a, i) => ps.slice(i + 1).filter(b => pairStems(a.id).some(s => pairStems(b.id).includes(s))).forEach(b => {
    const diff = (['profOpts', 'noSamplers'] as const).filter(k => f((a.run.profile as any)[k]) !== f((b.run.profile as any)[k]))
      .map(k => `${k} ${cut(f((a.run.profile as any)[k]))} vs ${cut(f((b.run.profile as any)[k]))}`);
    if (diff.length) out.push(`WARN pair ${a.id} / ${b.id} differ in profiler tools: ${diff.join(', ')} (cost known? else not comparable)`);
  }));
  return out;
}
// stale pins (Rodney 2026-10-31): a job that pins a parked asi older than the source build, or a game-copy ts3fixes.package
// older than the last ts3fixes source change, tests an old build; a warning (queue log, --dry-run), never a refusal.
// Deliberate pins (release/baseline arm, a published-release check, a job about one old build) say why in pinReason.
const verKey = (v: string) => { const m = /^(\d+)\.(\d+)\.(\d+)([a-z]?)$/.exec(v); return m ? [+m[1], +m[2], +m[3], m[4]] as const : null; };
export const verOlder = (a: string, b: string) => { const x = verKey(a), y = verKey(b); if (!x || !y) return false; for (let i = 0; i < 4; i++) if (x[i] !== y[i]) return x[i] < y[i]; return false; };
export function pinWarnings(jobs: Job[], src: string | undefined, asiVer: (path: string) => string | undefined, pkgStale: (path: string) => boolean): string[] {
  const out: string[] = [];
  for (const j of jobs.filter(j => !j.pinReason)) {
    const v = j.asi === 'tested' ? undefined : asiVer(j.asi);
    if (v && src && verOlder(v, src)) out.push(`WARN pin ${j.id}: asi ${j.asi} is ts3native ${v}, source is ${src}: "asi": "tested" runs the source build; else set pinReason`);
    if (j.fixesPackage?.startsWith('game-copy/') && pkgStale(j.fixesPackage))
      out.push(`WARN pin ${j.id}: fixesPackage ${j.fixesPackage} is older than the last ts3fixes source change: build-fixes.ts [--on kX] -> build/ts3fixes[-on-kX].package; else set pinReason`);
  }
  return out;
}
// old asi under the repo ini (2026-11-15 lane-l3: v0.2.4 0.36.105 ran master's AutShadow Mode=3, refused every async plan and
// crashed in AsStrKey): a pinned asi older than the source (x.y.z, suffix ignored) needs iniBase = its own ini; a refusal, pinReason or not
const verNum = (v: string) => /^(\d+)\.(\d+)\.(\d+)/.exec(v)?.slice(1, 4).map(Number);
export function iniPinRefusals(jobs: Job[], src: string | undefined, asiVer: (path: string) => string | undefined): string[] {
  const s = src ? verNum(src) : undefined;
  return jobs.flatMap(j => {
    if (!s || j.asi === 'tested' || j.iniBase || j.ourMods === false) return [];
    const v = asiVer(j.asi), x = v ? verNum(v) : undefined, d = x ? x.findIndex((n, i) => n !== s[i]) : -1;
    return x && d >= 0 && x[d] < s[d] ? [`pin ${j.id}: asi ${j.asi} is ts3native ${v} but Bin/ts3native.ini would be the repo ini (source ${src}): set "iniBase" to that build's ini (game-copy/ts3native.ini.<build>, or the release zip's ts3native.ini)`] : [];
  });
}
// logForbid: { "<regex>": max lines }; failed rules as text
// The save failure detector (SaveStackHooks.cs, docs/1041) logs "savefail: savefail_ours N savefail_game M" per save: a failed task caused
// by a value of ours (N >= 1) is never allowed in a job that saves. A job saves with run.saveReload / matrix / saveMatrix, or a repro named *save*.
export const SAVEFAIL_FORBID: Record<string, number> = { 'savefail_ours [1-9]': 0 };
export const savesGame = (j: any): boolean => !!(j.saveMatrix || j.run?.saveReload || j.run?.matrix || /save/i.test(String(j.run?.repro ?? j.run?.profile?.repro ?? '')));
export const jobLogForbid = (j: any): Record<string, number> | undefined => savesGame(j) ? { ...SAVEFAIL_FORBID, ...(j.logForbid ?? {}) } : j.logForbid;
export function logForbidFails(text: string, forb: Record<string, number>): string[] {
  return Object.entries(forb).flatMap(([re, max]) => { const n = text.split(/\r?\n/).filter(l => new RegExp(re).test(l)).length; return n <= max ? [] : [`log /${re}/ ${n} lines (want <= ${max})`]; });
}
// never allowed in any job, no queue lists them: a save written while a re-clouded lot is only our page holds that lot empty
// and a page-in that gave a saved id away, left objects twice on a lot, or lost what stood there. already-there=N (skipped, the object is in) is healthy
export const NEVER_LOG: Record<string, number> = {
  'clouded: save kept paged': 0,
  'clouded: identity collisions=[1-9]': 0,
  'save-guard: lot=0x\\w+ doubled=[1-9]': 0,
  'save-guard: lot=0x\\w+ .*beside-lost=[1-9]': 0,
  'recloud: FAIL page-in short lot=0x\\w+': 0,   // a bug also when the retry repairs it (CloudedSaveGuardCore.ShortLine)
  'recloud: ERROR lot=0x\\w+ is not loaded: the game still holds': 0,   // a drop the game never finished (RcDropPending)
  // objects missing in play or at the write, household, travel and town move included (SgJudge, SgRefuse): fewer than stored, never caused by script-made extras
  'save-guard: lot=0x\\w+ (lost=|objects=|unreadable)': 0,
  // the clouding file worker (docs/395): a job that faulted, a drain that gave up, a result unlike the sim thread's, a flush the disk refused
  'cloudoff: (worker fault|drain timeout) ': 0,
  'cloudoff verify diff ': 0,
  'cloudoff io flush-fail ': 0,
  'jit: fault 0x\\w+ while compiling .*CloudWarm drain': 0,   // docs/396: ends every compile of the session
  'cloudedborn: no-household refused lot=0x\\w+': 0,   // a lot that stays empty because no household is active (CbClearEnsure)
  'travel-hold: STUCK ': 0,   // a trip, town move or edit town refused because a lot did not come in
  'save-guard: ERROR lot=0x\\w+ ': 0,   // loaded only in part, or a check that threw
  'recloud: ERROR short page-in not repaired lot=0x\\w+': 0,
  'cloudedsaveload: ERROR .*written as their page': 0,   // still out in a travel save; a refused save writes nothing (sv-save-refused has its own rule)
  'save-barrier: native net fired': 0,   // the barrier left a slice or page-out open
  // a re-clouded lot came back with a saved reference null (a grave without its dead Sim), census=equal all the same
  'recloud: FAIL refs-lost lot=0x\\w+ lost=[1-9]': 0,
  // an object that stood there lost its parent's slot to a page-in (docs/370 §220.5d), and a set piece that could not be put back (§220.5b)
  'clouded: ERROR slot-lost lot=0x\\w+ ': 0,
  'cloudedborn: movieset-reslot lot=0x\\w+ .*ok=False': 0,
  // a household Sim missed the start of work or school because the lot was out (CloudedRabbitHoleHousehold.cs HwMiss)
  'household-miss: \\w+ lost to a lot that is out': 0,
  // the far-Sim machine's own audit switched it off for the rest of the world: a household, selected or unknown-scope Sim was found far, or an
  // NPC was misread as one (docs/handoff/far-standdown-1213.md). Deliberate stand-downs (reason=clamp, reason=nraas) are not this line
  'farsim: stood down reason=audit': 0,
  // a yielding alarm carried over a re-cloud did not come back equal; a resident child with neither body nor placeholder (CloudedAlarmCarry.cs, ChildPlaceholderAlarm.cs)
  'clouded-alarmcarry: alarms unequal lot=0x\\w+': 0,
  'childplaceholder: resident child without body and without placeholder': 0,
  'stonercl: ERROR \\d+ weather stones after the page-in': 0,   // the kept stone was created a second time (CloudedStoneRecloud.cs StRcBack)
  // a lot limit was reached (CloudedLimits, RecloudCore.cs; end=finished, rolled back or refused). needed-load is no failure: a queued
  // load waited 5 s and goes first from then on, nothing is dropped (CloudedSliced.cs SpiLateNote)
  'lot-limit: (?!needed-load )\\S+ lot=0x\\w+ ': 0,
};
// never allowed when not recovered later: { "<regex, group 1 = the lot>": "<regex of the recovery line, $LOT = that lot>" }. A failed queued
// page-in (CloudedBorn.cs CbAfterFlushStep) stays queued and is tried again, with the same line each time; it is recovered when that lot
// comes in before the next world load (save-guard: kCloudedSaveRefuseShort= starts each load, CbWorldLoaded clears the queue): the
// page-in that succeeds after counted failures (pagein-forced-retry), its check line (passes=), or a save load that keeps the lot in
export const NEVER_UNRECOVERED: Record<string, string> = {
  'cloudedborn: pagein-queued FAILED lot=(0x\\w+) ': 'cloudedborn: pagein-forced-retry lot=$LOT |cloudedborn: pagein lot=$LOT .* passes=|cloudedsaveload: ERROR lot kept as loaded, no reader left lot=$LOT ',
};
const WORLD_LOAD = /save-guard: kCloudedSaveRefuseShort=/;
export function unrecoveredFails(text: string, rules: Record<string, string>): string[] {
  const lines = text.split(/\r?\n/);
  return Object.entries(rules).flatMap(([re, back]) => {
    const fail = new RegExp(re), lots: string[] = [];
    lines.forEach((l, i) => {
      const m = fail.exec(l); if (!m) return;
      const ok = new RegExp(back.split('$LOT').join(m[1]));
      for (let j = i + 1; j < lines.length && !WORLD_LOAD.test(lines[j]); j++) if (ok.test(lines[j])) return;
      if (!lots.includes(m[1])) lots.push(m[1]);
    });
    return lots.length ? [`log /${re}/ not recovered: ${lots.join(', ')}`] : [];
  });
}
// regexCases of the rules above (AGENTS.md: every regex against a real line it must match and one it must not; the exact format strings)
export const NEVER_LOG_CASES: Record<string, { match: string[]; noMatch: string[] }> = {
  'lot-limit: (?!needed-load )\\S+ lot=0x\\w+ ': {
    match: ['ts3fixes: lot-limit: load lot=0x0000000000000010 ms=15010 limit-ms=15000 end=finished', 'lot-limit: take-out lot=0xF590003350CDCE20 ms=15002 limit-ms=15000 end=finished',
      'lot-limit: play-load lot=0xF590003350CDCE20 ms=15000 limit-ms=15000 end=refused', 'lot-limit: queued-take-out lot=0x0000000000000000 ms=60001 limit-ms=60000 end=refused'],
    noMatch: ['ts3fixes: lot-limit: needed-load lot=0xF590003350CDCE20 ms=5003 limit-ms=5000 end=goes first, not dropped', 'play: lot 0xF590003350CDCE20 is in after 900 ms'] },
  'cloudedborn: pagein-queued FAILED lot=(0x\\w+) ': {
    match: ['ts3fixes: cloudedborn: pagein-queued FAILED lot=0xF590003350CDCE20 why=must-load: near the camera failed=2, stays queued (1)'],
    noMatch: ['cloudedborn: pagein-forced-retry lot=0xF590003350CDCE20 failed=2 why=must-load: near the camera (after flush)', 'cloudedborn: pagein-after-flush lot=0xF590003350CDCE20 why=x deferred cause=settle handles=0'] },
};
// first loads the save guard cannot judge by id: refill rows, and born or deferred rows with only counts, where an extra object may hide a lost one.
// Healthy lots log them too (script-made objects), so this is a REPORT, never a FAIL. '' = none
export function notJudgedLine(text: string): string {
  const rows = [...text.matchAll(/save-guard: not judged by id lot=(0x\w+) found=(-?\d+) stored=(\d+) row=(\w+)/g)];
  if (!rows.length) return '';
  const n = (c: string) => rows.filter(r => r[4] === c).length, fewer = rows.filter(r => +r[2] < +r[3]);
  return `first loads not judged by id: ${rows.length} (refill ${n('refill')}, born ${n('born')}, deferred ${n('deferred')}), fewer than stored ${fewer.length}`
    + (fewer.length ? `: ${fewer.slice(0, 5).map(r => `${r[1]} ${r[2]}/${r[3]}`).join(', ')}` : '');
}
// set pieces put back into their slot (the twin's parent row should be gone before, docs/370 §220.5c) and slot checks that threw: a REPORT. '' = none
export function slotReportLine(text: string): string {
  const n = (re: RegExp) => [...text.matchAll(re)].length;
  const reslot = n(/cloudedborn: movieset-reslot lot=0x\w+ .*ok=True/g), threw = n(/clouded: slot-check lot=0x\w+ \w+ threw |cloudedborn: movieset lot=0x\w+ \w+=0x\w+ threw /g);
  return reslot || threw ? `set pieces put back into their slot: ${reslot}, slot checks that threw: ${threw}` : '';
}
// '' = a usable neverLogControl
export function neverLogControlBad(control: unknown, logRequire: Record<string, number> | undefined): string {
  if (!control || typeof control !== 'object' || Array.isArray(control) || !Object.keys(control).length) return 'neverLogControl must be { "<NEVER_LOG key>": "<why>" }';
  for (const [k, why] of Object.entries(control)) {
    if (!Object.hasOwn(NEVER_LOG, k) && !Object.hasOwn(NEVER_UNRECOVERED, k)) return `neverLogControl "${k}" is no NEVER_LOG key`;
    if (typeof why !== 'string' || why.trim().length < 10) return `neverLogControl "${k}" needs a reason`;
    if (!((logRequire ?? {})[k] >= 1)) return `neverLogControl "${k}" needs the same key in logRequire (a control must show the line)`;
  }
  return '';
}
export type NeverLogAllow = { line: string; cause: string; why: string };
export function neverLogAllowBad(allow: unknown): string {
  if (!allow || typeof allow !== 'object' || Array.isArray(allow) || !Object.keys(allow).length) return 'neverLogAllow must be { "<NEVER_LOG key>": { "line", "cause", "why" } }';
  for (const [k, a] of Object.entries(allow as Record<string, any>)) {
    if (!Object.hasOwn(NEVER_LOG, k) && !Object.hasOwn(NEVER_UNRECOVERED, k)) return `neverLogAllow "${k}" is no NEVER_LOG key`;
    if (typeof a?.why !== 'string' || a.why.trim().length < 10) return `neverLogAllow "${k}" needs a reason`;
    for (const f of ['line', 'cause']) { let g = 0; try { g = new RegExp(`${a[f]}|`).exec('')!.length - 1; } catch { /* g stays 0 */ } if (typeof a[f] !== 'string' || g < 1) return `neverLogAllow "${k}" ${f} must be a regex with group 1 (the lot)`; }
  }
  return '';
}
// the log without the allowed lines: a `line` match stays unless an earlier `cause` match has the same group 1
function neverLogAllowed(log: string, a: NeverLogAllow): string {
  const lines = log.split(/\r?\n/), line = new RegExp(a.line), cause = new RegExp(a.cause);
  return lines.filter((l, i) => { const m = line.exec(l); return !m || !lines.slice(0, i).some(e => { const c = cause.exec(e); return c?.[1] === m[1]; }); }).join('\n');
}
export function neverLogVerdict(everyLog: string, control: Record<string, string> = {}, allow: Record<string, NeverLogAllow> = {}): string[] {
  const rules = <T,>(o: Record<string, T>, keep: boolean) => Object.fromEntries(Object.entries(o).filter(([k]) => !Object.hasOwn(control, k) && Object.hasOwn(allow, k) === keep));
  const never = [...logForbidFails(everyLog, rules(NEVER_LOG, false)), ...unrecoveredFails(everyLog, rules(NEVER_UNRECOVERED, false)),
    ...Object.entries(rules(NEVER_LOG, true)).flatMap(([k, n]) => logForbidFails(neverLogAllowed(everyLog, allow[k]), { [k]: n })),
    ...Object.entries(rules(NEVER_UNRECOVERED, true)).flatMap(([k, b]) => unrecoveredFails(neverLogAllowed(everyLog, allow[k]), { [k]: b }))];
  return never.length ? [`FAIL: never-allowed log lines: ${never.join('; ')}`] : [];
}
// apexLogRequire / apexLogForbid over the kept Apex log: the same rules, failed ones prefixed "apex "
export const apexLogFails = (text: string, req: Record<string, number>, forb: Record<string, number> = {}) => [...logFails(text, req), ...logForbidFails(text, forb)].map(f => `apex ${f}`);
// extraAsi: its logRequire and logForbid rules, failed ones prefixed "extraAsi " (install / remove / marker: tools/harness/extra-asi.ts)
export const extraAsiLogFails = (text: string, req: Record<string, number>, forb: Record<string, number> = {}) => [...logFails(text, req), ...logForbidFails(text, forb)].map(f => `extraAsi ${f}`);
const delta = (a: any, b: any) => (a && b ?Object.fromEntries(Object.keys(b).filter(k => typeof b[k] === 'number' && typeof a[k] === 'number' && b[k] !== a[k]).map(k => [k, b[k] - a[k]])) : null);

// verdict lines of a child's output: repro.ts "<id>: PASS (...)", "FAIL: ...", save-matrix.ts "<case>: PASS", "summary: ..."
export function profileHead(code: number | null, timedOut: boolean, stop: string | null, out: string): 'PASS' | 'ran' | 'FAIL' | 'N/A' {
  if (code === 0) return 'PASS';
  const vs = verdicts(out);
  if (!timedOut && vs.some(v => /^N\/A: /.test(v)) && !vs.some(isFail)) return 'N/A';
  return !timedOut && !!stop && /^stopped at /.test(stop) && verdicts(out).some(v => /^FAIL: /.test(v)) ? 'ran' : 'FAIL';
}

// every FAIL line plus the last 8 others: an early FAIL must not drop out of the row (docs/236 #15)
export function verdicts(out: string): string[] {
  // a repro step that reports N/A (precondition not triggered) is an N/A line, not a FAIL (2026-11-16 bp-ilp-b87-off)
  const v = out.split(/\r?\n/).map(l => l.replace(/^\d\d:\d\d:\d\d /, '').trim().replace(/^FAIL: (repro step \S+) failed: (N\/A: )/, '$2$1: '))
    .filter(l => /(^|[\s:])(PASS|FAIL|PENDING|UNKNOWN)\b|^summary:|^N\/A: /.test(l) && !/^(fix under test|step )/.test(l));
  return v.filter((l, i) => childFail(l) || i >= v.length - 8);
}
// docs/236 Round 9: a child's "N/A: <why>" line (vanilla-steps.ts: the move offer never appeared) with no FAIL, crash, timeout or error:
// the row is N/A, never PASS (row.pass stays false), and not a FAIL (no queue exit 1, no stopQueueOnFail stop)
// skipIfMissing jobs: the manual downloads install-fixes.ts plan reports missing (install would exit 0 and run the job without the mod)
export const missingFixes = (plan: string): string[] => [...plan.matchAll(/^(?:installed|pending)\s+(\S+).*manual: MISSING \((.*)\)\s*$/gm)].map(m => `${m[1]} <- ${m[2]}`);
// load_world steps name a .world file the game reads from <Documents>\InstalledWorlds; a missing one is not a load result but
// OnWorldLoadFailed and 10 min on the loading screen (p0night-1126): the file names a repro needs that `has` says are not there
export const missingWorlds = (steps: unknown, has: (f: string) => boolean): string[] => {
  const out = new Set<string>(), walk = (v: any): void => {
    if (Array.isArray(v)) v.forEach(walk);
    else if (v && typeof v === 'object') { if (v.cmd === 'load_world' && /\.world$/i.test(v.args?.file ?? '')) out.add(v.args.file); Object.values(v).forEach(walk); }
  };
  walk(steps);
  return [...out].filter(f => !has(f));
};
// EA's own worlds (Sunset Valley.world, the EP worlds) ship in <game root>[/<pack>]/GameData/Shared/NonPackaged/Worlds, not in
// InstalledWorlds (atlas-born-paged-1126 was refused for Sunset Valley); game root = Bin/../..
export function worldInstalled(f: string, user: string, gameRoot: string): boolean {
  if (existsSync(join(user, 'InstalledWorlds', f))) return true;
  const shipped = (d: string) => existsSync(join(d, 'GameData', 'Shared', 'NonPackaged', 'Worlds', f));
  if (shipped(gameRoot)) return true;
  try { return readdirSync(gameRoot, { withFileTypes: true }).some(e => e.isDirectory() && shipped(join(gameRoot, e.name))); } catch { return false; }
}
export const naRow = (row: { pass?: boolean; crashed?: boolean; timedOut?: boolean; error?: string | null; selfCheckFail?: string; verdict: string[] }): boolean =>
  !row.pass && !row.crashed && !row.timedOut && !row.error && !row.selfCheckFail && row.verdict.some(l => /^N\/A: /.test(l)) && !row.verdict.some(isFail);
// a verdict line in the children's own format: "FAIL: why" (repro.ts, profile-world.ts, cycle.ts) or "<id>: FAIL" (repro.ts, save-matrix.ts);
// UNKNOWN (absent data, e1cdbc4) counts as a failed result too: repro.ts prints "<id>: UNKNOWN: ..." and exits 1
// "SOFT IGNORED" = a soft:"ok" step's logged failure (repro.ts), which by design does not count (docs/370 sec. 197)
export const isFail = (l: string) => !/^SOFT IGNORED /.test(l) && /^(FAIL|UNKNOWN): |^[\w.\- ]+: (FAIL|UNKNOWN)\b/.test(l);
// isFail plus a soft step's line: its "HH:MM:SS FAIL:" form is no isFail line, but it can be the only place the real failure is named
export const childFail = (l: string) => isFail(l) || /^SOFT FAIL /.test(l);
// fixes-require.ts reproRegexErrors over the repros these jobs name (--dry-run)
export const namedRegexErrors = (jobs: any[], repros: { id: string }[]): string[] => {
  const ids = new Set(jobs.flatMap(j => [j.run?.repro, j.run?.profile?.repro, ...(j.run?.profile?.repros ?? []).map((i: any) => i?.id ?? i)]));
  return reproRegexErrors(repros.filter(r => ids.has(r.id)));
};
// the last "hang capture: ..." summary a child printed (game-alive.ts captureHang), up to the dump/file part, or null
export const hangCaptureLine = (out: string): string | null => [...out.matchAll(/hang capture: [^\r\n]*/g)].at(-1)?.[0].replace(/; (dump|probe-out|[A-Z]:\\|\/).*$/, '') ?? null;
// release-mode reload (bp-rel-reload-1111, 2026-11-10): the first save-matrix.ts run prints "reload: PENDING" + "summary: 0 cases ... pending: reload"
// and exits non-zero; the restarts' --reload-check runs print the real result. The final reload result decides:
// PENDING then PASS = PASS (first run's PENDING/summary lines dropped, exit 0 unless a real FAIL is left), no PASS at the end = FAIL with that reason
export function reloadFinal(first: string[], firstCode: number | null, reloads: { side: string; code: number | null; timedOut: boolean; out: string }[]): { verdict: string[]; exitCode: number } {
  // save-matrix.ts --reload-check prints PENDING on the ON load (waits for OFF) and the combined result on the OFF load: any FAIL on any run fails,
  // and only the last check can give the PASS
  const verdict = first.filter(l => !/^reload: PENDING|^summary: .*pending: (reload|travel)\b/.test(l));
  let bad = false;
  for (const r of reloads) {
    const v = silentFail(r.code, r.out, r.timedOut);
    verdict.push(...v.map(l => `reload ${r.side}: ${l}`));
    const last = r === reloads[reloads.length - 1], ok = r.code === 0 && !r.timedOut && !v.some(isFail) && (last ? v.some(l => /^reload: PASS\b/.test(l)) : v.some(l => /^reload: (PASS|PENDING)\b/.test(l)));
    if (!ok) { bad = true; if (r.code === 0 && !r.timedOut && !v.some(isFail)) verdict.push(`FAIL: reload ${r.side}: no "reload: PASS" line, still PENDING`); }
  }
  if (reloads.length < 2 && !bad) { bad = true; verdict.push(`FAIL: reload: only ${reloads.length} of 2 reload checks ran, still PENDING`); }
  if (!bad) for (let i = verdict.length - 1; i >= 0; i--) if (/^reload (?!off)\w+: (reload: PENDING|summary: .*pending: (reload|travel)\b)/.test(verdict[i])) verdict.splice(i, 1);
  return { verdict, exitCode: bad || verdict.some(isFail) ? (firstCode || 1) : 0 };
}
// each load after the first rewrites ts3native.log: keep the load before's lines for the log rules (the last load's stay in the final copy)
export function keepLoadLog(log: string, prefix: string, before: string | undefined): string | undefined {
  if (!before || !existsSync(log)) return undefined;
  const f = `${prefix}-reload-${before}-ts3native.log`;
  copyFileSync(log, f);
  return f;
}
export function reloadLoad(pend: any, side: string): { name: string } | { hollow: string } {
  const name = String(pend[side]?.load ?? pend[side]?.save ?? '');
  if (name) return { name };
  if (side === 'on' || side === 'off') throw new Error(`reload: no ${side} save in reload-pending.json`);
  return { hollow: `FAIL: hollow repro: reload ${side}: no save to load (the load before made none)` };
}
// the loads after a failed one do not run: name them, so a missing held compare is not read as checked
export function skippedLoads(sides: string[], failed: string): string[] {
  const left = sides.slice(sides.indexOf(failed) + 1);
  return left.length ? [`FAIL: reload loads not run after the ${failed} load failed: ${left.join(', ')}`] : [];
}
// a child that failed with no verdict line gets one naming that (2026-10-16 bp-travel-future: stopped from outside, the md said "-")
export function silentFail(code: number | null, out: string, timedOut: boolean): string[] {
  const v = verdicts(out);
  if (code === 0 || v.length) return v;
  const last = out.trim().split(/\r?\n/).at(-1)?.trim() || '(no output)';
  return [`FAIL: exit ${code} with no verdict line (${timedOut ? 'job timeout' : 'child stopped from outside or died before its summary'}); last output: ${last}`];
}

// a job's child that died from outside (2026-10-19: Claude Code's low-memory reaper killed profile-world.ts twice; the job said
// "FAIL in 2.6 min" with no reason and the game stayed open): name it, close the game now, before Bin is restored
export async function childLost(name: string, r: { code: number | null; signal?: string | null; out: string }, close: () => Promise<void>, logFn: (s: string) => void): Promise<string> {
  if (r.code === 0 && !r.signal) return '';
  if (!r.signal && verdicts(r.out).some(l => isFail(l) || /^N\/A: /.test(l))) return ''; // the child wrote its own FAIL or N/A line (docs/236 Round 9: vanilla-steps.ts exits 1 on N/A); a PASS-like line on a non-zero exit is no result (docs/236 #15)
  const why = `child ${name} exited (${r.signal ? `signal ${r.signal}` : `code ${r.code}`}) without a result`;
  logFn(`${why}; closing the game`);
  await close();
  return why;
}
// copy into Bin; EBUSY means the game still holds the file: close it, retry once, else log and go on
export async function copyRetry(copy: () => void, what: string, close: () => Promise<void>, logFn: (s: string) => void): Promise<boolean> {
  try { copy(); return true; } catch (e) { logFn(`${what}: ${String(e).split('\n')[0]}; closing the game, retrying`); }
  await close();
  try { copy(); return true; } catch (e) { logFn(`${what} failed again: ${String(e).split('\n')[0]}; continuing`); return false; }
}

// first line of ai-usage.ts: "5h 45% (reset 12:00 PHT) | 7d 62% (...) | read 3 min ago"
export function parseUsage(line: string): { h5: number | null; d7: number | null } {
  const n = (re: RegExp) => { const m = line.match(re); return m ? Number(m[1]) : null; };
  return { h5: n(/5h (\d+)%/), d7: n(/7d (\d+)%/) };
}

// docs/18 G11 gate on the /routelock estimate: go to async only at >= 30 ms/s movable in IP, >= 15 in BP (world from the save name)
export function g11Gate(save: string, movableMsPerSec: number | null | undefined): string {
  const w = save.match(/(?:^|[-_ ])(BP|IP)(?=$|[-_ .])/i)?.[1]?.toUpperCase(), need = w === 'IP' ? 30 : w === 'BP' ? 15 : null;
  if (typeof movableMsPerSec !== 'number') return 'G11 no estimate';
  return need === null ? `G11 no threshold for this world` : `G11 ${movableMsPerSec >= need ? 'go' : 'stop'} (${w} needs >= ${need} ms/s)`;
}
// row summary of a /routelock report: the per-second series stay in the side file
export function routelockSummary(r: any): any {
  if (!r || typeof r !== 'object') return null;
  const { series, ...g11 } = r.g11 ?? {};
  return { ...r, g11: r.g11 ? g11 : null };
}

// stopQueueOnFail / --stop-on-fail: '' = go on, else the STOP reason naming the job (a noisy job with its -rerun queued goes on)
export function failStop(j: { id: string; stopQueueOnFail?: boolean }, row: { pass?: boolean; na?: boolean; rerun?: string; relaunchedAs?: string; error?: string | null; verdict?: string[] }, cli: boolean): string {
  if (row.pass || row.na || row.rerun || row.relaunchedAs || isPre(row.verdict) || !(j.stopQueueOnFail || cli)) return '';   // HOLLOW-PRE: the world cannot test it, the next job still can
  return `${j.id} failed (stopQueueOnFail): ${String(row.error || failText(row.verdict) || 'see the row').slice(0, 400)}`;
}
// all FAIL lines: a run head line ('FAIL: profile 16 min, seed N (rng-compare.ts)') carries no reason; the child's FAIL line after it does
export const failText = (verdict?: string[]) => (verdict ?? []).filter(isFail).join(' | ');
// a game that died before or during the save load showed only "cycle.ts --save exit 1" (timing-v030-1120 smoke rerun 2026-11-20):
// name the crash with its code (xcpt type or the probe's exit code) and address from crash-ledger triage's last block
export function loadCrashError(error: string | null | undefined, crash: string): string | null | undefined {
  if (!error || !/cycle\.ts --save exit/.test(error)) return error;
  const exit = crash.match(/game exit code (0x[0-9A-Fa-f]+(?: \([^)]+\))?)/)?.[1];
  const x = crash.match(/^\s+\S+Z\s+(\S+).*?\s{2}at (0x[0-9a-f]+ in \S+)/m);
  const code = x?.[1] ?? exit ?? 'unknown';
  return `crashed during load (code ${code}${x ? ` at ${x[2]}` : ''}); ${error}`;
}
// stop rule after a job: same job crashed twice (earlier rows count), or this and the previous job both crashed
// 2026-12-05: a setup error before the game started (pinned file or build/ unreachable, ENOENT on copyfile) is the harness's, not the job's:
// the row is VOID (harness) and the queue stops, instead of failing every later job in 0 min.
// a reload's pin refusal comes after a launch, but the wrong agent never ran: VOID too
export const harnessSetupError = (error: string | null | undefined, launched: boolean): boolean => !!error && /agentPackage pin .*refused before touching the game/.test(error) || !launched && !!error && /refused before touching the game|ENOENT|EPERM.*copyfile|copyfile|junction/i.test(error);
// the agentPackage refusal of cycle.ts in the job's error; ^Error: because Node prints the throwing source line first
export const pinWhy = (out: string): string => { const m = /^Error: (agentPackage pin [^\r\n]*)/m.exec(out); return m ? `: ${m[1]}` : ''; };
// docs/236 (2026-12-09): the launch refusal when another user holds the console (ts3probe.py NO_DISPLAY) is VOID (no data, rerun), never FAIL
export const consoleRefusal = (error: string | null | undefined): boolean => !!error && /no display for D3D/.test(error);
const consoleCheck = () => { const sc = spawnSync('python', [join(ROOT, 'tools', 'probe', 'ts3probe.py'), 'session-check'], { windowsHide: true, encoding: 'utf8', timeout: 30000 }), o = sc.stdout.split(/\r?\n/); return { line: o[0], why: sc.status === 3 ? o[1] : null }; };
export function crashStop(crashed: boolean, earlierCrashesOfJob: number, prevCrashed: boolean, crashHunt = false): string {
  if (!crashed || crashHunt) return '';
  if (earlierCrashesOfJob >= 1) return 'same job crashed twice';
  if (prevCrashed) return 'two jobs in a row crashed';
  return '';
}

// End-of-queue public sync (Rodney 2026-11-08): after Bin restore and results, publish-public.ts sync --if-behind pushes master
// to the public repo when it moved (it decides itself: marker probe-out/publish-public-last.json, min gap 60 min). Needs a token,
// off with --no-publish or TS3_NO_PUBLISH=1, never on a --dry-run; a failure never fails the queue (publish: FAILED + probe-out/queue/publish-failed).
function publishPlan(env: Record<string, string | undefined>, noPublishFlag: boolean, dryRun: boolean, branch?: string, main = 'master'): { run: boolean; why: string; token: string } {
  const token = env.PERSONAL_GITHUB_TOKEN || env.GH_TOKEN || '';
  if (dryRun) return { run: false, why: 'dry run', token };
  if (noPublishFlag || env.TS3_NO_PUBLISH === '1') return { run: false, why: 'opted out (--no-publish / TS3_NO_PUBLISH=1)', token };
  if (!token) return { run: false, why: 'no GH_TOKEN / PERSONAL_GITHUB_TOKEN', token };
  // the public repo follows MASTER: a queue run from a merge / lane worktree must not publish (2026-12-08)
  if (branch !== undefined && branch !== main) return { run: false, why: `(checkout is not ${main}: ${branch})`, token };
  return { run: true, why: '', token };
}
function publishMessage(sha: string, queueName: string, subjects: string[], cap = 30): string {
  const more = subjects.length - cap;
  return `\u{1F4DD} Sync: local master ${sha} after queue ${queueName}\n\n${subjects.slice(0, cap).map(x => `- ${x}`).join('\n')}${more > 0 ? `\n- ... and ${more} more` : ''}\n`;
}
// the cause is gh's/git's own stderr on the row after "Command failed: <cmd>" (2026-11-17: only that first row was kept)
function publishReason(rows: string[]): string {
  const at = Math.max(rows.findIndex(l => /^publish-public:/.test(l)), 0);
  return (rows.slice(at, at + 2).join(' | ').replace(/^publish-public: /, '') || 'unknown').slice(0, 400);
}
function publishAtEnd(queueName: string): void {
  let branch = '';
  try { branch = execFileSync('git', ['rev-parse', '--abbrev-ref', 'HEAD'], { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 30000 }).trim(); } catch { /* unknown: no branch rule */ }
  const plan = publishPlan(process.env, !!values['no-publish'], !!values['dry-run'], branch || undefined, defaultBranch(ROOT));
  const failed = join(OUT, 'publish-failed');
  if (!plan.run) { log(`publish: skipped${plan.why.startsWith('(') ? ' ' : ': '}${plan.why}`); return; }
  try {
    const git = (...a: string[]) => execFileSync('git', a, { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 30000 }).trim();
    const MAIN = defaultBranch(ROOT);
    const sha = git('rev-parse', '--short=8', MAIN);
    let subjects: string[] = [];
    try {
      const m = JSON.parse(readFileSync(MARKER, 'utf8'));
      subjects = git('log', '--format=%s', '-n', '200', `${m.sha}..${MAIN}`).split(/\r?\n/).filter(Boolean);
    } catch { subjects = git('log', '--format=%s', '-n', '20', MAIN).split(/\r?\n/).filter(Boolean); }
    const msg = join(OUT, 'publish-message.txt');
    writeFileSync(msg, publishMessage(sha, queueName, subjects));
    const out = execFileSync(process.execPath, [join(ROOT, 'tools', 'publish-public.ts'), 'sync', '--if-behind', '--yes', '--message-file', msg],
      { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 15 * 60000, killSignal: 'SIGKILL', env: { ...process.env, GH_TOKEN: plan.token, GIT_TERMINAL_PROMPT: '0', GCM_INTERACTIVE: 'never' }, stdio: ['ignore', 'pipe', 'pipe'] });
    const lines = out.split(/\r?\n/).filter(Boolean);
    log(`publish: ${lines.find(l => /^publish-public: /.test(l))?.replace(/^publish-public: /, '') ?? lines.pop() ?? 'done'}${/^done$/m.test(out) ? ' (synced)' : ''}`);
    rmSync(failed, { force: true });
  } catch (e: any) {
    const text = `${e?.stderr ?? ''}\n${e?.message ?? e}`.split(plan.token).join('<token>');
    const rows = text.split(/\r?\n/).filter(Boolean);
    const reason = publishReason(rows);
    log(`publish: FAILED: ${reason}`);
    try { writeFileSync(failed, `${new Date().toISOString()} ${reason}\n`); } catch { /* best effort */ }
  }
}

// Preflight (2026-11-30, before the game is touched, --dry-run too): game-copy junction in a worktree, every pinned build file, every repro id.
// One line per problem, the whole queue refused up front (a worktree without its junction failed job by job: "asi missing: game-copy/ts3native.asi.x").
export const PIN_FILE_KEYS = ['asi', 'iniBase', 'fixesPackage', 'agentPackage', 'd3d9Dll', 'defaultIni', 'optionsIni', 's3ppIni'] as const;
// names a repro's save_game steps write (the dry run counts them as present for later jobs of the same queue)
export function savesWrittenBy(steps: any[] | undefined): string[] { return (steps ?? []).filter(s => s.cmd === 'save_game').flatMap(s => [s.args?.name, s.args?.second]).filter(Boolean).map(String); }
// every save a job writes: its repros' save_game steps and quit-cycle.ts --save-name (a later job of the queue may load it)
export function writtenSaves(j: Job, repros: { id: string; steps?: any[] }[]): string[] {
  const ids = [j.run.repro, j.run.profile?.repro, ...(j.run.profile?.repros ? reproItems(j.run.profile.repros).map(i => i.id) : [])];
  const sc = (j.run as any).script, i = Array.isArray(sc) && sc[0] === 'quit-cycle.ts' ? sc.indexOf('--save-name') : -1;
  return [...ids.flatMap(id => savesWrittenBy(repros.find(r => r.id === id)?.steps)), ...(i > 0 && sc[i + 1] ? [String(sc[i + 1])] : [])];
}
// a job that loads what an earlier job writes: VOID unless that file was written since this queue started (never a PASS on a missing or old one)
// shortcut: a resumed queue that skips the writer voids the loader; rerun both
export function unwrittenSave(save: string, earlier: string[], mtimeMs: number | undefined, queueT0: number): string {
  const n = (s: string) => s.replace(/\.sims3$/i, '').toLowerCase();
  return earlier.some(e => n(e) === n(save)) && !(mtimeMs! >= queueT0) ? `VOID: save ${save} was not written by the earlier job of this queue` : '';
}
export function preflightProblems(jobs: Job[], o: { root: string; mainRoot: string; exists: (p: string) => boolean; link: (target: string, path: string) => void; reproIds: (j: Job) => string[]; knownRepros: Set<string>; log?: (m: string) => void; kind?: (p: string) => 'none' | 'link' | 'other'; real?: (p: string) => string; unlink?: (p: string) => void; mkdir?: (p: string) => void; vanilla?: boolean; edition?: string; read?: (p: string) => Buffer }): string[] {
  const out: string[] = [], gc = resolve(o.root, 'game-copy'), mainGc = resolve(o.mainRoot, 'game-copy'), wt = resolve(o.root) !== resolve(o.mainRoot);
  // 2026-12-05: 62 worktrees lost their game-copy junction, 26 their build/ -> every job died in 0 min on copyfile. Heal both before the first job.
  if (wt) {
    const kind = o.kind?.(gc) ?? (o.exists(gc) ? 'link' : 'none');
    if (kind === 'other') out.push(`game-copy in ${o.root} is a real file or directory, not a link to ${mainGc} (move its contents out or delete it, then rerun)`);
    else if (kind === 'link' && o.exists(gc) && o.real && o.real(gc) !== o.real(mainGc)) out.push(`game-copy in ${o.root} links to ${o.real(gc)}, not to ${mainGc}`);
    else if (kind === 'link' && !o.exists(gc)) { try { o.unlink?.(gc); o.link(mainGc, gc); o.log?.(`preflight: dangling game-copy link relinked: ${gc} -> ${mainGc}`); } catch (e: any) { out.push(`game-copy in ${o.root} is a dangling link and relinking to ${mainGc} failed: ${e.message}`); } }
    else if (kind === 'none') {
      if (o.exists(mainGc)) { try { o.link(mainGc, gc); o.log?.(`preflight: game-copy junction created: ${gc} -> ${mainGc}`); } catch (e: any) { out.push(`game-copy missing in ${o.root} and the junction to ${mainGc} failed: ${e.message}`); } }
      else out.push(`game-copy missing in ${o.root} (no main checkout game-copy to link to)`);
    }
    const bd = resolve(o.root, 'build');
    if (!o.exists(bd) && o.mkdir) { try { o.mkdir(bd); o.log?.(`preflight: build/ created: ${bd}`); } catch (e: any) { out.push(`build/ missing in ${o.root} and mkdir failed: ${e.message}`); } }
  } else if (!o.exists(gc)) out.push(`game-copy missing in ${o.root} (no main checkout game-copy to link to)`);
  for (const j of jobs) {
    const pins: [string, unknown][] = PIN_FILE_KEYS.filter(k => !(k === 'asi' && (j.asi === 'tested' || (j.asi === 'none' && (j.ourMods === false || o.vanilla))))).map(k => [k, (j as any)[k]]);   // vanilla queue: asi none is no pin (vanilla-matrix refused since the pin check)
    pins.push(['extraAsi.asi', j.extraAsi?.asi]);
    for (const [k, v] of pins) if (typeof v === 'string' && v && !o.exists(resolve(o.root, v))) out.push(`${j.id}: ${k} missing: ${v}`);
    // chain141: a Steam build pinned as -ea169 logs SKIP all on EA and nothing runs. The host refusal line names the build.
    const asi = typeof j.asi === 'string' && j.asi !== 'none' && j.asi !== 'tested' ? resolve(o.root, j.asi) : '';
    if (asi && o.read && o.edition && o.exists(asi)) {
      const bin = o.read(asi);
      if (o.edition === 'ea' && bin.includes('SKIP all: host is not TS3W.exe at 0x400000')) out.push(`${j.id}: Steam asi on EA launch: ${j.asi}`);
      if (o.edition === 'steam' && bin.includes('SKIP all: host is not EA app ')) out.push(`${j.id}: EA asi on Steam launch: ${j.asi}`);
    }
    for (const id of o.reproIds(j)) if (!o.knownRepros.has(id)) out.push(`${j.id}: repro ${id} not in tools/harness/repros.json`);
  }
  return out;
}

if (values['self-check']) {
  // the fixtures expect the default launch; LAUNCH is read at import, so an EA machine's TS3_LAUNCH needs a clean child
  if (process.env.TS3_LAUNCH) { const env = { ...process.env }; delete env.TS3_LAUNCH; process.exit(spawnSync(process.execPath, process.argv.slice(1), { env, stdio: 'inherit', windowsHide: true }).status ?? 1); }
  { const assert = (await import('node:assert/strict')).default; // the importer's own --self-check must not reach this file
    const r = spawnSync(process.execPath, ['--no-warnings', '--input-type=module', '-e', `await import(${JSON.stringify(new URL(import.meta.url).href)})`, '--', '--self-check'], { encoding: 'utf8', windowsHide: true, timeout: 60_000 });
    assert.ok(r.status === 1 && /entry script, not a module/.test(r.stderr) && !/queue/.test(r.stdout), `importing queue.ts starts nothing: exit ${r.status} ${r.stdout.slice(0, 200)}`);
    // wiring of the two start checks (their rules: gate-stamp.ts, proc-role.ts self-checks)
    const src = readFileSync(import.meta.filename, 'utf8').split(/\r?\n/).filter(l => !/^\s*\/\//.test(l)).join('\n');
    assert.match(src, /\n    const r = queueGate\(ROOT, gb, pinsOf\(jobs as any\[\], [^\n]*\n    if \(!r\.ok\) \{ [^\n]*process\.exit\(2\); \}/);
    assert.match(src, /\n  const others = otherQueues\(realProcs\(\), [^\n]*\n  if \(others\.length\) \{ [^\n]*process\.exit\(3\); \}/);
  }
  const assert = (await import('node:assert')).strict;
  { // preflight: worktree without its game-copy junction (2026-11-30 npm671 failure), missing pins, unknown repro
    const made: string[] = [], have = new Set(['/main/game-copy', '/main/game-copy/ts3native.asi.ok']);
    const norm = (p: string) => p.replace(/\\/g, '/').replace(/^[A-Za-z]:/, '');
    const mk = (extra: Record<string, unknown>) => ({ id: 'j', asi: 'game-copy/ts3native.asi.ok', save: 'S', run: { repro: 'r1' }, ...extra }) as unknown as Job;
    const o = (root: string, ex: Set<string>) => ({ root, mainRoot: '/main', exists: (p: string) => ex.has(norm(p)), link: (t: string, p: string) => { made.push(norm(p)); ex.add(norm(p)); }, reproIds: (j: Job) => [j.run.repro ?? ''].filter(Boolean), knownRepros: new Set(['r1']) });
    assert.deepEqual(preflightProblems([mk({})], o('/main', new Set(have))), []);
    assert.deepEqual(savesWrittenBy([{ cmd: 'save_game', args: { name: 'X' } }, { cmd: 'save_game' }, { cmd: 'load_save', args: { name: 'Y' } }]), ['X'], 'only save_game with a name');
    assert.deepEqual(savesWrittenBy(undefined), []);
    const qc = { id: 'w', run: { script: ['quit-cycle.ts', '--save-name', 'W'] } } as unknown as Job;
    assert.deepEqual(writtenSaves(qc, []), ['W'], 'quit-cycle save name');
    assert.deepEqual(writtenSaves({ id: 'o', run: { script: ['other.ts', '--save-name', 'W'] } } as unknown as Job, []), []);
    const rc = { agentOps: new Set<string>(), worldOk: () => true, saveOk: (s: string) => writtenSaves(qc, []).includes(s) };
    assert.deepEqual(reachProblems('W', undefined, rc), []);
    assert.deepEqual(reachProblems('Unknown', undefined, rc).map(r => r.level), ['ERROR'], 'unknown save stays an error');
    assert.equal(unwrittenSave('W', ['W'], 200, 100), '');
    assert.match(unwrittenSave('W', ['W'], undefined, 100), /^VOID/, 'writer wrote nothing');
    assert.match(unwrittenSave('W.sims3', ['w'], 50, 100), /^VOID/, 'a file older than the queue');
    assert.equal(unwrittenSave('Other', ['W'], undefined, 100), '', 'no earlier writer: the usual missing-save paths');
    assert.deepEqual(preflightProblems([mk({ asi: 'game-copy/missing.asi' })], o('/main', new Set(have))), ['j: asi missing: game-copy/missing.asi'], 'a missing asi still refuses');
    assert.deepEqual(preflightProblems([mk({ asi: 'none', ourMods: false })], o('/main', new Set(have))), [], 'asi none is no file');
    const wt = new Set(['/main/game-copy', '/main/game-copy/ts3native.asi.ok']), r1 = preflightProblems([mk({})], { ...o('/main/wt', wt), exists: (p: string) => wt.has(norm(p)) || norm(p) === '/main/wt/game-copy/ts3native.asi.ok' });
    assert.deepEqual(r1, []); assert.deepEqual(made, ['/main/wt/game-copy'], 'junction created in the worktree');
    const bare = preflightProblems([mk({ asi: 'game-copy/ts3native.asi.npm671-1129a', iniBase: 'game-copy/x.ini', run: { repro: 'nope' } })], o('/main', new Set(have)));
    assert.deepEqual(bare, ['j: asi missing: game-copy/ts3native.asi.npm671-1129a', 'j: iniBase missing: game-copy/x.ini', 'j: repro nope not in tools/harness/repros.json']);
    assert.match(preflightProblems([mk({})], o('/other', new Set()))[0], /^game-copy missing in /);
    assert.deepEqual(preflightProblems([mk({ asi: 'tested' })], o('/main', new Set(have))), [], 'tested asi is not a path');
    for (const [edition, line, want] of [['ea', 'SKIP all: host is not TS3W.exe at 0x400000', 'Steam asi on EA launch'], ['ea', 'SKIP all: host is not EA app 1.69.47 (pe', ''], ['steam', 'SKIP all: host is not EA app 1.69.47 (pe', 'EA asi on Steam launch'], ['steam', 'SKIP all: host is not TS3W.exe at 0x400000', ''], [undefined, 'SKIP all: host is not TS3W.exe at 0x400000', '']] as const) {
      const got = preflightProblems([mk({})], { ...o('/main', new Set(have)), edition, read: () => Buffer.from(`\0${line}\0`) });
      assert.deepEqual(got.map(l => l.split(': ')[1]), want ? [want] : [], `${edition} + ${line}`);
    }
    assert.ok(consoleRefusal('session disconnected from console (another user is active); no display for D3D; refused before the game started') && !consoleRefusal('world load: nothing moved') && !consoleRefusal(null), 'console refusal = VOID, no queue stop');
    assert.ok(harnessSetupError("ENOENT: no such file or directory, copyfile 'a' -> 'b'", false) && harnessSetupError('asi missing: x (refused before touching the game)', false) && !harnessSetupError('ENOENT x', true) && !harnessSetupError('world load: nothing moved', false), 'harness setup error = VOID + stop');
    { const uncaught = (code: string) => spawnSync(process.execPath, ['--no-warnings', '--input-type=module', '-e', `import { agentRebuild } from ${JSON.stringify(new URL('../builds.ts', import.meta.url).href)}; ${code}`], { windowsHide: true, encoding: 'utf8' }).stderr;
      const why = pinWhy(uncaught(`agentRebuild('${'87'.repeat(32)}', '${'fe'.repeat(32)}', undefined)`));
      assert.equal(why, ': agentPackage pin 878787878787, but the ts3agent.package to run is fefefefefefe (refused before touching the game)', 'pinWhy on real uncaught output, not the source line');
      assert.equal(pinWhy(uncaught(`throw new Error('no agentPackage pin here')`)), '', 'another uncaught error is not a pin refusal');
      for (const l of [false, true]) assert.ok(harnessSetupError(`reload: cycle.ts --restart exit 1${why}`, l), 'pin refusal = VOID + stop, also at a reload'); }
    assert.ok(closeGame.toString().includes('jobGuard = null'), 'a deliberate close drops the fail-fast guard: a restart over 60 s was killed as "probe server exited"');
    { // heal: build/ created, dangling link relinked, real dir / foreign link refused
      const ex = new Set(['/main/game-copy', '/main/game-copy/ts3native.asi.ok', '/main/wt/game-copy', '/main/wt/game-copy/ts3native.asi.ok']), dirs: string[] = [], logs: string[] = [];
      const h = (kind: 'none' | 'link' | 'other', real = '/main/game-copy') => ({ ...o('/main/wt', ex), kind: () => kind, real: (p: string) => norm(p) === '/main/game-copy' ? '/main/game-copy' : real, unlink: () => {}, mkdir: (p: string) => { dirs.push(norm(p)); }, log: (m: string) => logs.push(m) });
      assert.deepEqual(preflightProblems([mk({})], h('link')), []); assert.deepEqual(dirs, ['/main/wt/build'], 'missing build/ created'); assert.equal(logs.length, 1);
      assert.match(preflightProblems([mk({})], h('other'))[0], /real file or directory/);
      assert.match(preflightProblems([mk({})], h('link', '/elsewhere/game-copy'))[0], /not to /);
      made.length = 0; ex.delete('/main/wt/game-copy'); assert.deepEqual(preflightProblems([mk({ asi: 'tested' })], h('none')), []); assert.deepEqual(preflightProblems([mk({ asi: 'none', ourMods: false })], h('link')), [], 'ourMods false asi none: no pin'); assert.equal(preflightProblems([mk({ asi: 'none' })], h('link')).length, 1, 'asi none without ourMods false stays a pin'); assert.deepEqual(preflightProblems([mk({ asi: 'none' })], { ...h('link'), vanilla: true }), [], 'vanilla queue asi none: no pin'); assert.deepEqual(made, ['/main/wt/game-copy'], 'missing link recreated');
    }
  }
  { // keep-crash-logging: log, bridge logs, Apex crash file, new ScriptError xml kept; old ones and missing sources skipped
    const d = mkdtempSync(join(tmpdir(), 'q-crashkeep-')), bin = join(d, 'bin'), user = join(d, 'user'), ap = join(user, 'Apex Radiance');
    try {
      mkdirSync(join(bin, 'rtx-remix', 'logs'), { recursive: true }); mkdirSync(ap, { recursive: true });
      writeFileSync(join(bin, 'ts3native.log'), 'L'); writeFileSync(join(bin, 'rtx-remix', 'logs', 'bridge64.log'), 'B');
      writeFileSync(join(ap, 'ApexRadiance_Crash.txt'), 'C'); writeFileSync(join(user, 'ScriptError_new.xml'), 'S');
      writeFileSync(join(user, 'ScriptError_old.xml'), 'O'); utimesSync(join(user, 'ScriptError_old.xml'), 1, 1);
      const kept = keepCrashFiles(join(d, 'j'), Date.now() - 60000, bin, user, ap);
      assert.deepEqual(kept.sort(), ['ApexRadiance_Crash.txt', 'ScriptError_new.xml', 'bridge64.log', 'ts3native.log']);
      assert.equal(readFileSync(join(d, 'j-ts3native.log'), 'utf8'), 'L'); assert.equal(existsSync(join(d, 'j-ScriptError_old.xml')), false);
      assert.deepEqual(keepCrashFiles(join(d, 'k'), 0, join(d, 'nobin'), join(d, 'nouser'), join(d, 'noap')), []);
    } finally { rmSync(d, { recursive: true, force: true }); }
  }
  { // bridge + Apex logs kept per job; the Apex log from the launch offset, all of it when it was rewritten shorter
    const d = mkdtempSync(join(tmpdir(), 'q-apexlogs-')), bin = join(d, 'bin'), al = join(d, 'apex.txt');
    try {
      mkdirSync(join(bin, 'rtx-remix', 'logs'), { recursive: true });
      writeFileSync(join(bin, 'rtx-remix', 'logs', 'bridge32.log'), 'client');
      writeFileSync(al, 'old run;this run;');
      assert.deepEqual(keepApexLogs(join(d, 'j'), 8, bin, al), ['bridge32.log', 'ApexRadiance_LOG.txt']);
      assert.equal(readFileSync(join(d, 'j-bridge32.log'), 'utf8'), 'client');
      // apexProfiler: the job's part of Hitches.txt (grows across sessions); -1 or no growth = not kept
      const hf = join(d, 'hitches.txt'); writeFileSync(hf, 'old;new');
      assert.deepEqual(keepApexLogs(join(d, 'h'), 0, join(d, 'none'), join(d, 'none.txt'), hf, 4), ['ApexRadiance_Hitches.txt']);
      assert.equal(readFileSync(join(d, 'h-ApexRadiance_Hitches.txt'), 'utf8'), 'new');
      assert.deepEqual(keepApexLogs(join(d, 'h2'), 0, join(d, 'none'), join(d, 'none.txt'), hf, 7), []);
      assert.deepEqual(keepApexLogs(join(d, 'h3'), 0, join(d, 'none'), join(d, 'none.txt'), hf, -1), []);
      // match: the LOG_INFO format of frame_profiler.cpp:3278 with the log's time/level prefix; noMatch: real Apex log lines
      assert.ok(APEX_PROFILER_STARTED.test('05:56:45.506 [INFO] [FrameProfiler] Timeline section 1 starts (ApexRadiance_FrameTimeline.csv): time_s 0 = tick_ms 123456789'));
      for (const l of ['05:56:45.506 [INFO] [Main] Loaded as ApexRadiance.asi', 'Apex Radiance Log - started 2026-11-17 05:56:45']) assert.ok(!APEX_PROFILER_STARTED.test(l));
      assert.equal(mergeIni('[ui]\ndeveloper_mode = false\n', tomlSet(APEX_PROFILER_KEYS)), '[ui]\ndeveloper_mode=true\n\n[qol.frame_profiler]\nstart_at_load=true\nwrite_file=true\n');
      assert.equal(readFileSync(join(d, 'j-ApexRadiance_LOG.txt'), 'utf8'), 'this run;');
      assert.equal(existsSync(join(d, 'j-bridge64.log')), false);
      keepApexLogs(join(d, 'k'), 999, bin, al);
      assert.equal(readFileSync(join(d, 'k-ApexRadiance_LOG.txt'), 'utf8'), 'old run;this run;');
      assert.deepEqual(keepApexLogs(join(d, 'n'), 0, join(d, 'none'), join(d, 'none.txt')), []);
      // a new session (other head) that outgrew the launch size is kept whole; the same head keeps the slice
      writeFileSync(al, 'Log - started 11:02;new session, longer than the old one');
      keepApexLogs(join(d, 'r'), 8, bin, al, APEX_HITCHES, -1, 'Log - started 10:26;');
      assert.equal(readFileSync(join(d, 'r-ApexRadiance_LOG.txt'), 'utf8'), 'Log - started 11:02;new session, longer than the old one');
      keepApexLogs(join(d, 's'), 20, bin, al, APEX_HITCHES, -1, headOf(al));
      assert.equal(readFileSync(join(d, 's-ApexRadiance_LOG.txt'), 'utf8'), 'new session, longer than the old one');
    } finally { rmSync(d, { recursive: true, force: true }); }
  }
  { // tested-build source version: the release define, not the rftest one before it
    const src = '#ifdef TS3N_RFTEST\n#define TS3NATIVE_VERSION "0.36.189-rftest1"  // never a release\n#else\n#define TS3NATIVE_VERSION "0.36.239"  // release\n#endif\n';
    assert.equal(SRC_VERSION_RE.exec(src)?.[1], '0.36.239');
    assert.equal(SRC_VERSION_RE.exec('#define TS3NATIVE_VERSION "0.36.189-rftest1"'), null);
    assert.equal(SRC_VERSION_RE.exec(src.replace('0.36.239"', '0.36.261-lanes1"'))?.[1], '0.36.261-lanes1');
  }
  { // end-of-queue publish hook
    assert.equal(publishPlan({ PERSONAL_GITHUB_TOKEN: 't' }, false, false).run, true);
    assert.equal(publishPlan({ GH_TOKEN: 't' }, false, false).run, true, 'GH_TOKEN alone');
    assert.equal(publishPlan({ PERSONAL_GITHUB_TOKEN: 'p', GH_TOKEN: 'g' }, false, false).token, 'p', 'personal token wins');
    assert.equal(publishPlan({}, false, false).run, false, 'no token');
    assert.equal(publishPlan({ GH_TOKEN: 't' }, false, false, 'master').run, true, 'master checkout publishes');
    assert.equal(publishPlan({ GH_TOKEN: 't' }, false, false, 'merge/x-1208').why, '(checkout is not master: merge/x-1208)', 'non-master checkout skips');
    assert.equal(publishPlan({ GH_TOKEN: 't' }, false, false, 'HEAD').run, false, 'detached HEAD skips');
    assert.equal(publishReason(['(node) warning', 'publish-public: Command failed: gh api user -q .login', 'HTTP 401: Bad credentials (https://api.github.com/user)']), 'Command failed: gh api user -q .login | HTTP 401: Bad credentials (https://api.github.com/user)');
    assert.equal(publishReason(['publish-public: git add timed out after 30 s']), 'git add timed out after 30 s');
    assert.equal(publishReason([]), 'unknown');
    assert.equal(publishPlan({ PERSONAL_GITHUB_TOKEN: 't' }, true, false).run, false, '--no-publish');
    assert.equal(publishPlan({ PERSONAL_GITHUB_TOKEN: 't', TS3_NO_PUBLISH: '1' }, false, false).run, false, 'TS3_NO_PUBLISH=1');
    assert.equal(publishPlan({ PERSONAL_GITHUB_TOKEN: 't' }, false, true).run, false, 'dry run');
    const m = publishMessage('abcd1234', 'q', Array.from({ length: 35 }, (_, i) => `c${i}`), 30);
    assert.match(m.split('\n')[0], /Sync: local master abcd1234 after queue q$/); assert.match(m, /- c29\n- \.\.\. and 5 more/); assert.ok(!m.includes('c30'));
  }
  assert.equal(machineCols('').head + machineCols('').sep + machineCols('').cell('main'), ''); assert.deepEqual(machineField(''), {}); // main: no column, no field
  assert.equal(machineCols('ea-laptop').head, ' machine |'); assert.equal(machineCols('ea-laptop').sep, '---|'); assert.equal(machineCols('ea-laptop').cell('ea-laptop'), ' ea-laptop |'); assert.deepEqual(machineField('ea-laptop'), { machineTag: 'ea-laptop' });
  const ok = parseQueue([{ id: 'a', asi: 'tested', save: 'Baseline-BP', run: { soak: { minutes: 5 } } }, { id: 'b', asi: 'x', run: { repro: 'r1' } },
    { id: 'c', asi: 'tested', save: 'menu', run: { menuMemory: { waitS: 30 } } }]);
  assert.equal(ok.length, 3);
  assert.equal(parseQueue({ jobs: [{ id: 'm', asi: 'tested', save: 'S', run: { matrix: ['--cases', 'control'] } }] })[0].id, 'm');
  // queue-level regexCases: real gcsub ts3native.log line vs the unescaped-paren key that FAILed bp-gcsub-smoke
  const gcLine = 'GC idle gate: IdleGate=2 (gcgMode 0) IdleGateMB=64 IdleGateHeapPct=15 ready=0x3', gcNo = 'GC idle gate off (IdleGate=0)';
  const qrc = (re: string) => parseQueue({ regexCases: { [re]: { match: [gcLine], noMatch: [gcNo] } }, jobs: [{ id: 'g', asi: 'tested', save: 'S', logRequire: { [re]: 1 }, run: { soak: { minutes: 1 } } }] });
  assert.equal(qrc('^GC idle gate: IdleGate=2 \\(gcgMode 0\\) IdleGateMB=64 IdleGateHeapPct=15 ready=0x3$')[0].id, 'g');
  assert.throws(() => qrc('^GC idle gate: IdleGate=2 (gcgMode 0) IdleGateMB=64 IdleGateHeapPct=15 ready=0x3$'), /does not match/);
  const pq = parseQueue({ pin: false, jobs: [{ id: 'p', asi: 'tested', save: 'S', run: { soak: { minutes: 1 } } }, { id: 'q', asi: 'tested', save: 'S', pin: { cpus: '0-1' }, run: { soak: { minutes: 1 } } }] });
  // CPUs 0-1: parseQueue checks the set against this machine, and GitHub's runners for private repos have 2 CPUs
  assert.equal(pq[0].pin, false); assert.deepEqual(pq[1].pin, { cpus: '0-1' }); // queue-level default, job wins
  // timing sweep (pin.ts): on for timing jobs, pin.sweep true forces it on a noiseCheck-false profile job, non-boolean refused
  const sw = (pin: unknown, extra = {}) => parseQueue({ pin, jobs: [{ id: 't', asi: 'tested', save: 'S', ...extra, run: { profile: { minutes: 5 } } }] })[0];
  if (pinConfig(undefined)) { // machines with rest CPUs only (CI runners have <= 8)
    assert.equal(pinConfig(sw(undefined).pin, process.env, undefined, isTimingJob(sw(undefined)))!.sweep, true);
    const nc = sw(undefined, { noiseCheck: false }); assert.equal(pinConfig(nc.pin, process.env, undefined, isTimingJob(nc))!.sweep, false);
    assert.throws(() => sw({ sweep: 'yes' }), /pin: sweep must be true or false/); // validated after the small-machine exit
    const ns = sw({ sweep: true }, { noiseCheck: false }); assert.equal(pinConfig(ns.pin, process.env, undefined, isTimingJob(ns))!.sweep, true);
  }
  // docs/170: reuseSession (queue-level default, job wins) and profile.repros
  const rq = parseQueue({ reuseSession: { maxJobs: 3 }, jobs: [{ id: 'r1', asi: 'tested', save: 'S', run: { profile: { minutes: 5, repros: ['a', { id: 'b', minutes: 3, nativeRequire: 'x>=1' }] } } },
    { id: 'r2', asi: 'tested', save: 'S', reuseSession: false, run: { profile: { minutes: 5 } } }] });
  assert.deepEqual(rq[0].reuseSession, { maxJobs: 3 }); assert.equal(rq[1].reuseSession, false);
  for (const [j, re] of [[{ reuseSession: { maxJobs: 0 }, run: { profile: { minutes: 5 } } }, /maxJobs/], [{ run: { profile: { minutes: 5, repros: [] } } }, /non-empty/],
    [{ run: { profile: { minutes: 5, repros: ['a', 'a'] } } }, /twice/], [{ run: { profile: { minutes: 5, repro: 'x', repros: ['a'] } } }, /takes no profile.repro/],
    [{ run: { profile: { minutes: 5, ab: 'gohome', repros: ['a'] } } }, /takes no profile.ab/], [{ run: { profile: { minutes: 5, fixedwork: 8 } } }, /fixedwork must be/], [{ run: { profile: { minutes: 5, ab: 'fwnull', fixedwork: 0 } } }, /fixedwork must be/], [{ run: { profile: { minutes: 5, repros: [{ id: 'a', fixesRequire: 'x=>1' }] } } }, /./]] as [any, RegExp][])
    assert.throws(() => parseQueue([{ id: 'x', asi: 'tested', save: 'S', ...j }]), re);
  const bad: [unknown, RegExp][] = [
    [[], /non-empty/], [[{ id: 'a b', asi: 'tested', run: { repro: 'x' } }], /id must/], [[{ id: 'a', asi: 'tested', run: { repro: 'x' } }, { id: 'a', asi: 'tested', run: { repro: 'x' } }], /duplicate/],
    [[{ id: 'a', run: { repro: 'x' } }], /asi/], [[{ id: 'a', asi: 'tested', run: { repro: 'x', soak: { minutes: 1 } } }], /exactly one/],
    [[{ id: 'a', asi: 'tested', run: {} }], /exactly one/], [[{ id: 'a', asi: 'tested', save: 'S', run: { soak: { minutes: 0 } } }], /minutes/],
    [[{ id: 'a', asi: 'tested', ini: { Alloc: 1 }, save: 'S', run: { soak: { minutes: 1 } } }], /Section\.Key/],
    [[{ id: 'a', asi: 'tested', run: { soak: { minutes: 1 } } }], /save is required/], [[{ id: 'a', asi: 'tested', save: 'S', run: { menuMemory: {} } }], /menu/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { soak: { minutes: 1, speed: 'turbo' } } }], /speed/],
    [[{ id: 'a', asi: 'tested', save: 'S', pin: { priority: 'RealTime' }, run: { soak: { minutes: 1 } } }], /pin/],
    [[{ id: 'a', asi: 'tested', save: 'menu', content: 'cc-full', run: { menuMemory: {} } }], /content must be/],
    [[{ id: 'a', asi: 'tested', save: 'menu', content: 'toString', run: { menuMemory: {} } }], /content must be/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 0 } } }], /profile.minutes/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, seed: 1.5 } } }], /seed/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, fixesOff: 'go home' } } }], /fixesOff/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, fixesOn: 'go home' } } }], /fixesOn/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, fixesRequire: 'owspread_alarms=>1' } } }], /fixes-require/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, untilCompares: 0 } } }], /untilCompares/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, ab: 'x', abOnFirst: 'yes' } } }], /abOnFirst/],
    [[{ id: 'a', asi: 'tested', save: 'S', gameArgs: ['disablestoryprogression'], run: { profile: { minutes: 5 } } }], /gameArgs/],
    [[{ id: 'a', asi: 'tested', save: 'menu', defaultIni: { Seed: 1 }, run: { menuMemory: {} } }], /defaultIni/],
    [[{ id: 'a', asi: 'tested', save: 'menu', s3ppIni: { MonoIsinstCache: 0 }, run: { menuMemory: {} } }], /s3ppIni/],
    [[{ id: 'a', asi: 'tested', save: 'menu', s3ssToml: { enabled: false }, run: { menuMemory: {} } }], /s3ssToml/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, repro: 7 } } }], /profile.repro/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 5, mainstack: 'render' } } }], /profile.mainstack/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 3, f4b: 'yes' } } }], /profile.f4b/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 3, vres: 1 } } }], /profile.vres/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 3, vresDry: 0 } } }], /profile.vresDry/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 3, noSamplers: 1 } } }], /profile.noSamplers/],
    [[{ id: 'a', asi: 'tested', save: 'S', run: { profile: { minutes: 3, quitJobs: 'yes' } } }], /run.profile.quitJobs must be true or false/],
    [[{ id: 'a', asi: 'tested', save: 'menu', run: { menuMemory: { draws: 0 } } }], /draws/],
  ];
  assert.equal(parseQueue([{ id: 'a', asi: 'tested', save: 'menu', content: 'no-cc', run: { menuMemory: {} } }])[0].content, 'no-cc');
  assert.equal(contentSets('no-cc').length, 1);
  assert.deepEqual(contentSets('no-cc')[0].include, ['Packages', 'Overrides'], 'no-cc = the whole player Mods minus fix files (keep)');
  assert.ok(contentSets('no-store')[0].include.includes('Packages/Sims 3 Store'));
  assert.equal(parseQueue([{ id: 'p', asi: 'tested', save: 'S', gameArgs: ['-disablestoryprogression'], run: { profile: { minutes: 10, seed: 7 } } },
    { id: 'i', asi: 'tested', save: 'menu', defaultIni: { 'Config.SimulatorRandomSeed': 7 }, run: { menuMemory: { draws: 3 } } }]).length, 2);
  for (const [q, re] of bad) assert.throws(() => parseQueue(q), re);
  { // launch direct (Apex launcher path): accepted on a save job, refused where the menu is needed or no switch can pass
    const dj = (x: object) => ({ id: 'd', asi: 'tested', save: 'Baseline-SV', run: { profile: { minutes: 2 } }, launch: 'direct', ...x });
    assert.equal(parseQueue([dj({})])[0].launch, 'direct'); assert.equal(parseQueue([dj({ launch: 'menu' })]).length, 1);
    assert.ok(isDirect(dj({}) as any) && !isDirect(dj({ launch: 'menu' }) as any) && !isDirect(dj({ launch: undefined }) as any));
    for (const [x, re] of [[{ launch: 'steam' }, /launch must be "direct" or "menu"/], [{ save: 'menu', run: { menuMemory: {} } }, /job-level save.*run\.menuMemory/],
      [{ save: 'Sunset Valley.world' }, /\.sims3 save name/], [{ agentArm: 'sim_gone_load' }, /agentArm/], [{ gameArgs: ['-worldFile:"X.sims3"'] }, /-worldFile in gameArgs/]] as const)
      assert.throws(() => parseQueue([dj(x)]), re);
    assert.deepEqual(launchRefusals(dj({}) as any, 'ea'), ['TS3_LAUNCH=ea (EALauncher.exe passes no game arguments)']);
    assert.deepEqual(launchRefusals(dj({}) as any, 'steam'), []);
    assert.deepEqual(launchRefusals({ id: 'x', asi: 'tested', save: 'menu', run: { menuMemory: {} } } as any, 'ea'), [], 'the menu path is untouched');
  }
  assert.throws(() => parseQueue({ rewindGroupBySave: "yes", jobs: [{ id: "x", asi: "tested", save: "S", run: { soak: { minutes: 1 } } }] }), /rewindGroupBySave must be true or false/);
  assert.equal(parseQueue({ rewindGroupBySave: true, jobs: [{ id: "x", asi: "tested", save: "S", run: { soak: { minutes: 1 } } }] }).length, 1);
  const age = (a: object, extra: object = {}) => [{ id: 'age-bp', asi: 'tested', save: 'Baseline-BP', run: { age: { days: 14, checkpoint: 2, ...a } }, ...extra }];
  // docs/270 §9.2: run.rewindGames planning and refusals
  assert.deepEqual(rewindArms(5, 'routefaillog'), ['off', 'on', 'on', 'off', 'off']);
  assert.deepEqual(rewindArms(2), ['', '']);
  const rgp = { minutes: 2, seed: 7, fixesOn: 'a' };
  assert.deepEqual([rewindGameProfile(rgp, 'x', 'on').fixesOn, rewindGameProfile(rgp, 'x', 'off').fixesOff, rewindGameProfile(rgp, 'x', 'off').fixesOn, rewindGameProfile(rgp, undefined, '').fixesOff], ['a,x', 'x', 'a', undefined]);
  assert.ok(['noProf', 'noSamplers', 'noFrames'].every(k => (rewindGameProfile(rgp, 'x', 'on') as any)[k] === true), 'no Frida session of its own in a rewound game');
  const rgj = (g: object, extra: object = {}) => [{ id: 'rg', asi: 'tested', save: 'Baseline-BP-Spring', ini: { 'Rewind.Park': 1, 'Rewind.Offline': 1 }, run: { rewindGames: { n: 3, profile: { minutes: 2, seed: 1 }, ab: 'routefaillog', ...g } }, ...extra }];
  assert.equal(parseQueue(rgj({}))[0].run.rewindGames!.n, 3);
  assert.deepEqual(callSitesIni(parseQueue(rgj({}))[0]), {}, 'no coverage traps across a rewind');
  for (const [q, re] of [[rgj({ n: 0 }), /n must be 1..12/], [rgj({ profile: { minutes: 0 } }), /minutes must be > 0/], [rgj({ profile: { minutes: 2, ab: 'x' } }), /takes only .*: ab/],
    [rgj({ profile: { minutes: 2, repros: ['a'] } }), /takes only/], [rgj({ ab: 'Bad-Name' }), /ab must be/], [rgj({ profile: { minutes: 2, fixesOff: 'routefaillog' } }), /twice/], [rgj({ arms: 2 }), /takes n, profile and ab/],
    [rgj({}, { ini: { 'Rewind.Park': 1 } }), /Rewind.Offline 1/], [rgj({}, { callSites: true }), /callSites must stay off/], [rgj({}, { save: 'menu' }), /needs a save/], [rgj({}, { reuseSession: true }), /no reuseSession/],
    [rgj({}, { run: { rewindGames: { n: 2, profile: { minutes: 2 } }, profile: { minutes: 2 } } }), /exactly one of/]] as [any, RegExp][])
    assert.throws(() => parseQueue(q), re);
  assert.equal(parseQueue(JSON.parse(readFileSync(H('queues/rewind-games-smoke-1116.json'), 'utf8')))[0].run.rewindGames!.ab, 'routefaillog');
  assert.equal(parseQueue(age({ keepAlive: 'off', save: 'Age-BP' }))[0].run.age!.days, 14);
  assert.equal(parseQueue(age({ keepAlive: -50 })).length, 1);
  for (const [q, re] of [[age({ days: 0 }), /days/], [age({ checkpoint: -1 }), /checkpoint/], [age({ keepAlive: 'on' }), /keepAlive/],
    [age({ save: 'Baseline-BP' }), /Baseline-/], [age({ save: 'baseline-bp-old' }), /Baseline-/], [age({}, { id: 'Baseline-age' }), /Baseline-/],
    [age({ save: 'a b' }), /run.age.save/], [age({}, { save: 'menu' }), /age needs a save/]] as [unknown, RegExp][]) assert.throws(() => parseQueue(q), re);
  const slog = 'save: result 0 travel 0/0 total 4100 ms: info 10\r\nsave flush: 1 calls\r\nsave: result 5 travel 0/0 total 9000 ms: info 1\r\n';
  assert.deepEqual(lastSave(slog), { result: 5, totalMs: 9000 });
  assert.equal(lastSave('footprint: x'), null);
  assert.equal(savedName('12:00:01 saved Age-BP-day5'), 'Age-BP-day5');
  assert.equal(savedName('12:00:01 save Age-BP-day5 not started: busy'), null);
  assert.equal(savedName('12:00:01 day 5 08:00 ultra; saved 2 sim days'), null);

  const ini = '; head\r\n[GC]\r\nEnabled=1\r\n\r\n[Alloc]\r\n; why\r\nEnabled=0\r\nMode=1\r\n\r\n[HeightCache]\r\nEnabled=0\r\n';
  const m = mergeIni(ini, { 'Alloc.Enabled': 1, 'alloc.Extra': true, 'HeightCache.Enabled': false, 'New.Key': 'x' });
  assert.ok(m.includes('\r\n') && !/[^\r]\n/.test(m), 'CRLF kept');
  assert.match(m, /\[Alloc\]\r\n; why\r\nEnabled=1\r\nMode=1\r\nExtra=1\r\n\r\n\[HeightCache\]/);
  assert.match(m, /\[HeightCache\]\r\nEnabled=0\r\n/);
  assert.match(m, /\r\n\r\n\[New\]\r\nKey=x\r\n$/);
  assert.match(m, /^; head\r\n\[GC\]\r\nEnabled=1\r\n/);
  assert.equal(mergeIni(ini, {}), ini);
  { // docs/133 §7: coverage key on correctness jobs, off on timing profile jobs, job/ini overrides
    const cj = (o: object) => parseQueue([{ id: 'c', asi: 'tested', save: 'S', run: { soak: { minutes: 1 } }, ...o }])[0];
    const pj = (o: object) => parseQueue([{ id: 'p', asi: 'tested', save: 'S', run: { profile: { minutes: 5 } }, ...o }])[0];
    assert.deepEqual(callSitesIni(cj({})), { 'ProbeSnap.CallSites': 1 });
    assert.deepEqual(callSitesIni(pj({})), {});
    // docs/67 §7: a profile job that attaches a second Frida agent never gets the key
    const np = (o: object, p: object = {}) => parseQueue([{ id: 'p', asi: 'tested', save: 'S', run: { profile: { minutes: 5, noProf: true, ...p } }, ...o }])[0];
    assert.deepEqual(callSitesIni(pj({ noiseCheck: false })), {});
    assert.equal(fridaAttach(pj({})), 'stutter profiler');
    assert.deepEqual(callSitesIni(np({ noiseCheck: false })), { 'ProbeSnap.CallSites': 1 });
    assert.deepEqual(callSitesIni(np({ callSites: true })), { 'ProbeSnap.CallSites': 1 });
    assert.equal(fridaAttach(np({})), ''); assert.equal(fridaAttach(cj({})), '');
    assert.equal(fridaAttach(np({}, { inroom: true, f4b: true })), 'inroom, f4b');
    assert.equal(fridaAttach(np({}, { noProf: false, watchstalk: true })), 'watchstalk', 'watchstalk replaces the profiler');
    assert.deepEqual(callSitesIni(np({ noiseCheck: false }, { livereads2: true })), {});
    assert.match(callSitesOffNote(pj({ noiseCheck: false })), /^ProbeSnap.CallSites off: stutter profiler attaches/);
    assert.equal(callSitesOffNote(pj({})), '', 'timing job: no key wanted, nothing to log');
    assert.equal(callSitesOffNote(np({})), '');
    assert.equal(fridaAttach(pj({ ini: { 'ProbeSnap.Enabled': 1 } })), '', 'ProbeSnap.Enabled forces --no-prof');
    assert.throws(() => pj({ callSites: true }), /second Frida agent \(stutter profiler\)/);
    assert.throws(() => pj({ noiseCheck: false, ini: { 'ProbeSnap.CallSites': 1 } }), /docs\/67/);
    assert.deepEqual(rowIni(pj({ ini: { 'ProbeSnap.CallSites': 0 } })), { 'CrashReport.Enabled': 1, 'CrashForensics.Light': 1, 'Startup.DxDiagCache': 1, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1, 'ProbeSnap.CallSites': 0 });
    assert.deepEqual(callSitesIni(cj({ callSites: false })), {});
    assert.deepEqual(callSitesIni(cj({ ini: { 'ProbeSnap.Enabled': 1 } })), {});
    assert.deepEqual(rowIni(cj({ ini: { 'ProbeSnap.CallSites': 0 } })), { ...DOGFOOD?.ini, 'CrashReport.Enabled': 1, 'CrashForensics.Light': 1, 'Startup.DxDiagCache': 1, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1, 'ProbeSnap.CallSites': 0 });
    assert.deepEqual(jobIni(cj({ ini: { 'Alloc.Enabled': 1 } })), { ...DOGFOOD?.ini, 'ProbeSnap.CallSites': 1, 'CrashReport.Enabled': 1, 'CrashForensics.Light': 1, 'Startup.DxDiagCache': 1, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1, 'Alloc.Enabled': 1 });
    assert.deepEqual(jobIni(pj({})), { 'CrashReport.Enabled': 1, 'CrashForensics.Light': 1, 'Startup.DxDiagCache': 1, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1 }, 'docs/67 §18: timing jobs get Light too');
    assert.deepEqual(rowIni(pj({ ini: { 'CrashForensics.Light': 0, 'Startup.DxDiagCache': 0 } })), { 'CrashForensics.Light': 0, 'Startup.DxDiagCache': 0, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1, 'CrashReport.Enabled': 1 }, 'a job can drop them');
    assert.deepEqual(rowIni(pj({ ini: { 'PkgLock.Mode': 0, 'PkgLock.ReproWiden': 50 } }))['PkgLock.Mode'], 0, 'the pkg-abba off arm keeps Mode 0');
    assert.deepEqual(rowIni(pj({ releaseDefaults: true })), { 'CrashReport.Enabled': 1, 'Startup.DxDiagCache': 1 }, 'release tests run the shipped ini, crash report + DxDiagCache (release default since 12-04) on (no PkgLock overlay)');
    assert.deepEqual(rowIni(pj({ releaseDefaults: true, ini: { 'CrashReport.Enabled': 0 } })), { 'CrashReport.Enabled': 0, 'Startup.DxDiagCache': 1 }, 'a job can still drop the crash report');
    // docs/279 "Dogfood": correctness jobs only, job keys win, no own iniBase, opt-out
    const nc = (o: object) => pj({ noiseCheck: false, ...o });
    assert.equal(isTimingJob(pj({})), true); assert.equal(dogfoodOn(pj({})), false, 'timing jobs keep master defaults');
    // a timing queue refuses a TIMING-deferred selftest stamp and names the command; full / old / missing stamps and non-timing queues pass
    const dst = { timing: 'deferred', deferred: ['tools/a.ts', 'tools/b.ts'] };
    assert.match(timingStampProblem([pj({})], dst), /TIMING deferred \(2 checks\): run node tools\/selftest-all\.ts --timing/);
    assert.match(timingStampProblem([pj({})], undefined), /no selftest stamp for this tree: run node tools\/selftest-all\.ts --timing/, 'no stamp at all: refused too');
    assert.equal(timingStampProblem([pj({}), { ...pj({}), run: {} } as Job], { timing: 'run' }), '');
    assert.equal(timingStampProblem([{ ...pj({}), run: {} } as Job], undefined), '', 'no timing job, no stamp: fine'); assert.equal(timingStampProblem([pj({})], {}), '');
    assert.equal(timingStampProblem([{ ...pj({}), run: {} } as Job], dst), '', 'no timing job: deferred stamp is fine');
    assert.equal(timingStampProblem([{ ...pj({}), noiseCheck: false } as Job], dst), '', 'noiseCheck false is not a timing job');
    assert.equal(dogfoodOn(nc({})), !!DOGFOOD); assert.equal(dogfoodOn(cj({})), !!DOGFOOD, 'soak/script jobs are correctness');
    assert.equal(dogfoodOn(nc({ iniBase: 'game-copy/ts3native.ini.master-1117c' })), !!DOGFOOD, 'a master pin still gets it');
    assert.equal(dogfoodOn(nc({ iniBase: 'game-copy/ts3native.ini.rc-1119' })), false); assert.equal(dogfoodOn(nc({ iniBase: 'game-copy/asi-v024/ts3native.ini' })), false); assert.equal(dogfoodOn(nc({ pinReason: 'branch build' })), !!DOGFOOD); assert.equal(dogfoodOn(nc({ dogfood: false })), false);
    assert.equal(rowBase(pj({})), 'repo'); assert.equal(rowBase(nc({ iniBase: 'x.ini.rel0211b' })), 'iniBase x.ini.rel0211b');
    if (DOGFOOD) {
      assert.equal(rowBase(nc({})), `dogfood ${DOGFOOD.id}`);
      for (const [k, v] of Object.entries(DOGFOOD.ini)) assert.equal(rowIni(nc({}))[k], v);
      for (const k of Object.keys(DOGFOOD.ini)) assert.equal(rowIni(nc({ ini: { [k]: 42 } }))[k], 42, 'the job (an A/B arm) sets its own value');
    }
    assert.throws(() => parseQueue([{ id: 'd', asi: 'tested', save: 'S', dogfood: 1, run: { soak: { minutes: 1 } } }]), /dogfood must be true or false/);
    assert.deepEqual(jobIni(pj({ asi: 'game-copy/ts3native.asi.rel015' })), { 'CrashReport.Enabled': 1, 'Startup.DxDiagCache': 1 }, 'release asi: shipped ini plus the crash report + DxDiagCache');
    assert.deepEqual(jobIni(cj({ releaseDefaults: true })), { 'ProbeSnap.CallSites': 1, 'CrashReport.Enabled': 1, 'Startup.DxDiagCache': 1 }, 'releaseDefaults: no Light, crash report on');
    assert.throws(() => cj({ releaseDefaults: 1 }), /releaseDefaults/);
    assert.throws(() => cj({ callSites: 1 }), /callSites/);
  }
  assert.equal(mergeIni('[A]\nk=1', { 'A.k': 2 }), '[A]\nk=2'); // no override from an earlier job: every job starts from the repo text
  { // releaseIniDiffs: equal, unlisted difference, listed difference
    const sh = '[CrashReport]\nEnabled=1\n[Startup]\nDxDiagCache=1\n[A]\nk=1', d = (ini: Job['ini'], ok: Record<string, string>) => releaseIniDiffs(parseQueue([{ id: 'r', asi: 'x', save: 'S', releaseDefaults: true, callSites: false, ini, run: { soak: { minutes: 1 } } }]), sh, ok, () => sh);
    assert.deepEqual(d({}, {}), []);
    assert.match(d({ 'A.k': 2 }, { 'A.k': ' ' })[0], /iniDiffOk: A\.k=2 \(shipped 1\)$/);
    assert.deepEqual(d({ 'A.k': 2 }, { 'A.k': 'harness' }), []);
  }
  // dxvk.conf: no sections, replace or append
  assert.equal(mergeConf('d3d9.samplerAnisotropy = 16\r\n', { 'd3d9.textureMemory': 64 }), 'd3d9.samplerAnisotropy = 16\r\nd3d9.textureMemory = 64\r\n');
  assert.equal(mergeConf('d3d9.textureMemory=100\n# x\n', { 'd3d9.textureMemory': 64 }), 'd3d9.textureMemory = 64\n# x\n');
  assert.throws(() => parseQueue([{ id: 'a', asi: 'tested', save: 'menu', dxvkConf: { textureMemory: 64 }, run: { menuMemory: {} } }]), /dxvkConf/);
  { // extraAsi (Boundless Atlas P0): shape, refusals, regex cases, ini text, log rules
    const xj = (extraAsi: object, more: object = {}) => parseQueue([{ id: 'x', asi: 'tested', save: 'menu', extraAsi: { sha256: 'cd'.repeat(32), ...extraAsi }, run: { menuMemory: {} }, ...more }]);
    assert.throws(() => parseQueue([{ id: 'x', asi: 'tested', save: 'menu', extraAsi: { asi: 'x/atlas.asi' }, run: { menuMemory: {} } }]), /extraAsi\.sha256 is required/); // no pin, no job
    for (const n of ['ts3native', 'ApexRadiance', 'turbo']) assert.throws(() => xj({ asi: `x/${n}.asi` }), /not ts3native, ApexRadiance or Turbo/); // the block list extraOwned uses too
    const line = 'physics root: 4096 -> 8192 m at 0x00FEFBCC, read back 0x46000000', off = 'physics root: off (PhysicsRootM=0), 0x00FEFBCC holds 4096', re = '^physics root: 4096 -> 8192 m at 0x00FEFBCC, read back 0x46000000$';
    assert.equal(xj({ asi: 'x/atlas.asi', ini: { 'WorldSize.PhysicsRootM': 8192 }, logRequire: { [re]: 1 } })[0].extraAsi!.ini!['WorldSize.PhysicsRootM'], 8192);
    for (const bad of [{ asi: 'x/ts3native.asi' }, { asi: 'x/atlas.dll' }, { asi: 'x/atlas.asi', ini: { PhysicsRootM: 1 } }, { asi: 'x/atlas.asi', logRequire: { x: 0 } }, { asi: 'x/atlas.asi', logForbid: { x: -1 } }, { asi: 'x/atlas.asi', logForbid: { x: 0.5 } }, { asi: 'x/atlas.asi', log: 1 }, {},
      { asi: '../x/atlas.asi' }, { asi: 'C:\\x\\atlas.asi' }, { asi: '/x/atlas.asi' }, { asi: 'x/atlas.asi', ini: { 'A.B': true } }, { asi: 'x/atlas.asi', ini: { 'A.B': 'a\nb' } }, { asi: 'x/atlas.asi', ini: [] }, { asi: 'x/atlas.asi', sha256: 'abc' }, { asi: 7 }]) assert.throws(() => xj(bad), /extraAsi/);
    assert.equal(xj({ asi: 'game-copy/atlas/atlas.asi', sha256: 'AB'.repeat(32), ini: { 'A.B': 'x', 'A.C': 1.5 } })[0].extraAsi!.sha256, 'AB'.repeat(32));
    // [Kit] Release=1: added to release jobs that stage Atlas, refused when set otherwise there, left alone in test jobs
    assert.deepEqual(xj({ asi: 'x/atlas.asi', ini: { 'A.B': 1 } }, { releaseDefaults: true })[0].extraAsi!.ini, { 'A.B': 1, 'Kit.Release': 1 });
    assert.equal(xj({ asi: 'x/atlas.asi' }, { asi: 'game-copy/ts3native.asi.rel5' })[0].extraAsi!.ini!['Kit.Release'], 1, 'a release asi counts as a release job');
    assert.throws(() => xj({ asi: 'x/atlas.asi', ini: { 'Kit.Release': 0 } }, { releaseDefaults: true }), /Kit\] Release=1/);
    assert.equal(xj({ asi: 'x/atlas.asi' })[0].extraAsi!.ini, undefined, 'test jobs keep their own ini');
    assert.equal(xj({ asi: 'x/other.asi' }, { releaseDefaults: true })[0].extraAsi!.ini, undefined, 'only Atlas gets the kit switch');
    atlasKitSelfCheck();
    atlasSetSelfCheck();
    extraAsiSelfCheck(); // install, refusals, marker, sweep, Default.ini backup and read-back in a temp dir
    assert.throws(() => xj({ asi: 'x/atlas.asi', logRequire: { [re]: 1 } }, { regexCases: {} }), /no case for/);
    assert.equal(xj({ asi: 'x/atlas.asi', logRequire: { [re]: 1 } }, { regexCases: { [re]: { match: [line], noMatch: [off] } } }).length, 1);
    assert.deepEqual(extraAsiLogFails(`atlas 0.1.0-p0\r\n${line}\r\n`, { [re]: 1 }), []);
    assert.deepEqual(extraAsiLogFails(off, { [re]: 1 }), [`extraAsi log /${re}/ 0 lines (want >= 1)`]);
    const fre = '^w8192 routing: fallback', fb = 'w8192 routing: fallback to the stored 14 bits: portal reference 0x00004123 at (0, 0), graph 256 x 256 chunks';
    assert.throws(() => xj({ asi: 'x/atlas.asi', logForbid: { [fre]: 0 } }, { regexCases: {} }), /no case for/); // forbid rules need regex cases too
    assert.equal(xj({ asi: 'x/atlas.asi', logForbid: { [fre]: 0 } }, { regexCases: { [fre]: { match: [fb], noMatch: ['w8192 counters: routing graph 256 x 256 chunks, rebuilt 1 (above 16383: 0), fallback 0'] } } })[0].extraAsi!.logForbid![fre], 0);
    assert.deepEqual(extraAsiLogFails(['atlas 0.2.1', line, ''].join('\r\n'), { [re]: 1 }, { [fre]: 0 }), []);
    assert.deepEqual(extraAsiLogFails(['atlas 0.2.1', line, fb, ''].join('\r\n'), { [re]: 1 }, { [fre]: 0 }), [`extraAsi log /${fre}/ 1 lines (want <= 0)`]);
    assert.deepEqual(extraAsiLogFails([fb, fb, ''].join('\n'), {}, { [fre]: 1 }), [`extraAsi log /${fre}/ 2 lines (want <= 1)`]);
    assert.deepEqual(extraAsiLogFails(off, { [re]: 1 }, { [fre]: 0 }), [`extraAsi log /${re}/ 0 lines (want >= 1)`]); // both kinds in one list
    assert.match(mergeIni('', { 'WorldSize.PhysicsRootM': 8192 }), /\[WorldSize\]\nPhysicsRootM=8192/);
    assert.equal(extraIni('C:\\Bin\\atlas.asi'), 'C:\\Bin\\atlas.ini'); assert.equal(extraLog('b/Atlas.ASI'), 'b/Atlas.log');
  }
  assert.throws(() => parseQueue([{ id: 'a', asi: 'tested', save: 'menu', optionsIni: { 'Config.lightingquality': 1 }, run: { menuMemory: {} } }]), /optionsIni/);
  assert.equal(mergeIni('[options]\r\nlightingquality = 3\r\ngeneralreflections = 2\r\n', { 'options.lightingquality': 1, 'options.generalreflections': 0 }), '[options]\r\nlightingquality=1\r\ngeneralreflections=0\r\n');
  assert.throws(() => parseQueue([{ id: 'a', asi: 'tested', save: 'menu', d3d9Dll: '../evil.dll', run: { menuMemory: {} } }]), /d3d9Dll/);
  assert.doesNotThrow(() => parseQueue([{ id: 'a', asi: 'tested', save: 'menu', d3d9Dll: 'tools/d3d9on12-test/out/d3d9.dll', run: { menuMemory: {} } }]));
  // S3SS.toml: dotted tables, true/false values
  const toml = '[patches.Mimalloc]\nenabled = true\n\n[patches.LotStreamingOptimizations]\nenabled = true\n';
  assert.equal(mergeIni(toml, tomlSet({ 'patches.LotStreamingOptimizations.enabled': false })), '[patches.Mimalloc]\nenabled = true\n\n[patches.LotStreamingOptimizations]\nenabled=false\n');
  assert.equal(parseQueue([{ id: 'l', asi: 'x', save: 'S', s3ssToml: { 'patches.LotStreamingOptimizations.enabled': false }, run: { profile: { minutes: 6, repro: 'lotstream-pan' } } }])[0].run.profile!.repro, 'lotstream-pan');
  assert.equal(parseQueue([{ id: 'l', asi: 'x', save: 'S', apexToml: { 'patches.StringTableIndex.enabled': true }, run: { profile: { minutes: 6, repro: 'lotstream-pan' } } }]).length, 1);
  assert.throws(() => parseQueue([{ id: 'l', asi: 'x', save: 'S', apexToml: { enabled: true }, run: { profile: { minutes: 6, repro: 'lotstream-pan' } } }]), /apexToml key/);
  assert.equal(parseQueue([{ id: 'm', asi: 'x', save: 'S', run: { profile: { minutes: 6, mainstack: 'main' } } }])[0].run.profile!.mainstack, 'main');
  assert.throws(() => parseQueue([{ id: 's', asi: 'x', save: 'S', run: { profile: { minutes: 6, story: '{"seed":1}' } } }]), /profile.story/);
  assert.deepEqual(parseQueue([{ id: 's', asi: 'x', save: 'S', run: { profile: { minutes: 10, story: { seed: 1 } } } }])[0].run.profile!.story, { seed: 1 });
  assert.throws(() => parseQueue([{ id: 's', asi: 'x', save: 'S', run: { profile: { minutes: 6, envGuard: 'off' } } }]), /envGuard/);
  assert.equal(parseQueue([{ id: 'q', asi: 'x', save: 'S', run: { profile: { minutes: 6, quitJobs: true } } }])[0].run.profile!.quitJobs, true);
  assert.equal(parseQueue(JSON.parse(readFileSync(join(import.meta.dirname, 'queues', 'story-days.json'), 'utf8')).jobs)[0].run.profile!.envGuard, false, 'story-days: seasons pass (docs/171 §16)');
  // story jobs load a Story-* copy, never the named save; other jobs and existing Story-* saves load as named
  const sj = (story?: object) => parseQueue([{ id: 's', asi: 'x', save: 'Baseline-BP-Spring', run: { profile: { minutes: 10, seed: 9, ...(story && { story }) } } }])[0];
  assert.equal(storyCopy(sj({ seed: 1 }), 'Baseline-BP-Spring'), 'Story-Baseline-BP-Spring-s1');
  assert.equal(storyCopy(sj({}), 'Baseline-BP-Spring.sims3'), 'Story-Baseline-BP-Spring-s9');
  assert.equal(storyCopy(sj(), 'Baseline-BP-Spring'), 'Baseline-BP-Spring');
  assert.equal(storyCopy(sj({ seed: 1 }), 'Story-Baseline-BP-Spring-s1'), 'Story-Baseline-BP-Spring-s1');
  assert.equal(parseQueue([{ id: 't', asi: 'x', save: 'S', run: { profile: { minutes: 6, travel: 'university' } } }])[0].run.profile!.travel, 'university');
  assert.throws(() => parseQueue([{ id: 't', asi: 'x', save: 'S', run: { profile: { minutes: 6, travel: 'Moon' } } }]), /travel/);
  assert.equal(parseQueue([{ id: 't', asi: 'x', save: 'menu', run: { profile: { minutes: 6, loadWorld: 'AtlasStripSet.world' } } }])[0].run.profile!.loadWorld, 'AtlasStripSet.world');
  assert.throws(() => parseQueue([{ id: 't', asi: 'x', save: 'S', run: { profile: { minutes: 6, loadWorld: 'AtlasStripSet.world' } } }]), /needs save "menu"/);
  assert.throws(() => parseQueue([{ id: 't', asi: 'x', save: 'menu', run: { profile: { minutes: 6, loadWorld: 'x.sims3' } } }]), /.world file name/);

  const c = { version: 14, enabled: 0, calls: 5, allocHitsK: 10, allocMode: 1, heightHits: 3, flushJobs: 2, workerCalls: 9, lotAdds: 4, pumpMaxUs: 9, lsMode: 1, lotsX: 1 };
  assert.deepEqual(pickCounters(c, ['LotStream']), { version: 14, lotAdds: 4, pumpMaxUs: 9, lsMode: 1 });
  assert.deepEqual(pickCounters(c, ['Alloc']), { version: 14, allocHitsK: 10, allocMode: 1 });
  assert.deepEqual(pickCounters(c, ['HeightCache', 'SaveFlush', 'GC']), { version: 14, heightHits: 3, flushJobs: 2 });
  assert.equal(pickCounters(null, ['Alloc']), null);
  // unseen sections reach the row; an enabled section with no recorded field fails the job
  const u = { version: 152, aoKindN0: 3, aaPasses: 2, rmPasses: 1, utbRowCalc: 4, ucReady: 1, auMode: 1 };
  assert.deepEqual(pickCounters(u, ['UnseenAnim', 'UnseenRootMotion', 'UnseenTable']), { version: 152, aoKindN0: 3, aaPasses: 2, rmPasses: 1, utbRowCalc: 4 });
  assert.deepEqual(counterGaps({ 'UnseenAnim.Enabled': 1, 'UnseenRootMotion.Enabled': 0 }, pickCounters(u, ['UnseenAnim'])), []);
  assert.deepEqual(counterGaps({ 'UnseenAnim.Enabled': 1, 'UnseenTable.Enabled': 1 }, { version: 152, aaPasses: 2 }), ['counters not recorded: UnseenTable']);
  assert.deepEqual(counterGaps({ 'UnseenTable.Enabled': 1 }, null), []);
  // Verify group (docs/51): every vf* key, nothing else
  const v = { version: 20, vfEnabled: 1, vfThreadsOffMain: 3, vfRaceCellSwap: 0, verbose: 1, lotAdds: 2 };
  assert.deepEqual(pickCounters(v, ['Verify']), { version: 20, vfEnabled: 1, vfThreadsOffMain: 3, vfRaceCellSwap: 0 });
  assert.equal(counterGate(v, 20), '');
  assert.equal(counterGate(v, undefined), '');
  assert.match(counterGate({ version: 19, lotAdds: 1 }, 20), /counters v19/);
  assert.match(counterGate(null, 20), /did not answer/);
  assert.match(counterGate({ error: 'no native' }, 20), /counters v\?/);
  assert.equal(parseQueue([{ id: 'v', asi: 'game-copy/x.asi', save: 'S', ini: { 'Verify.Enabled': 1 }, minCounters: 20, run: { profile: { minutes: 7, repro: 'verify-sweep', mainstack: 'main' } } }])[0].minCounters, 20);
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', minCounters: 19.5, run: { soak: { minutes: 1 } } }]), /minCounters/);
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', minCounters: '20', run: { soak: { minutes: 1 } } }]), /minCounters/);
  { // logReport: report only; a regex needs a regexCases entry like the other log rules
    assert.deepEqual(logReport('a: x=2\r\n', { 'x=[1-9]': 'kX', 'y=[1-9]': 'kY' }), ['proven kX', 'not proven kY']);
    const lr = (logReport: object, regexCases: object) => () => parseQueue({ regexCases, jobs: [{ id: 'r', asi: 'x', save: 'S', logReport, run: { soak: { minutes: 1 } } }] });
    assert.doesNotThrow(lr({ 'x=1': 'kX' }, {}));
    assert.throws(lr({ 'x=1': '' }, {}), /needs a switch name/);
  }
  // nativeRequire / logRequire (docs/169 route repro checks)
  assert.deepEqual(flatDelta({ a: 1, p: [1, 2], s: 'x' }, { a: 4, p: [1, 7], s: 'y' }), { a: 3, '@a': 4, 'p.0': 0, 'p.1': 5, '@p.0': 1, '@p.1': 7 });
  assert.deepEqual(flatDelta({ fgReady: 1, gsReady: 255 }, { fgReady: 1, gsReady: 255 }), { fgReady: 1, gsReady: 255, '@fgReady': 1, '@gsReady': 255 }); // load-time flags
  // startup values need @name: a delta rule on one is refused at parse (--dry-run too)
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', nativeRequire: 'tdOn>=1', run: { soak: { minutes: 1 } } }]), /write @tdOn>=1/);
  assert.doesNotThrow(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', nativeRequire: '@tdOn>=1,jitFaults<=0', run: { soak: { minutes: 1 } } }]));
  assert.deepEqual(checkRequire('@jitRegionKB>=4096,jitFaults<=0', flatDelta({ jitRegionKB: 4096, jitFaults: 0 }, { jitRegionKB: 4096, jitFaults: 0 })), []);
  assert.deepEqual(checkRequire('sypPlans.1>=5,a==3', flatDelta({ a: 1, sypPlans: [0, 0] }, { a: 4, sypPlans: [9, 5] })), []);
  assert.deepEqual(logFails('route async: sync plan 50 ms, IC Plan, reason NoStart\nx\nroute async: sync plan 9 ms, IC Plan, reason QueueFull', { 'reason NoStart': 1, 'reason QueueFull': 2 }), ['log /reason QueueFull/ 1 lines (want >= 2)']);
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', logRequire: { x: 0 }, run: { soak: { minutes: 1 } } }]), /logRequire/);
  // self checks: start-up FAIL lines, lazy route worker hook, async jobs actually started
  assert.deepEqual(logForbidFails('snap replay audit MISMATCH lot 0x1: Q 1\nok', { 'snap replay audit MISMATCH': 0, 'P4 FAULT': 0 }), ['log /snap replay audit MISMATCH/ 1 lines (want <= 0)']);
  { // NEVER_LOG: the native line fails any job, its neighbours do not; the text is still the one clouded.cpp logs; the job end asks it
    const paged = 'clouded: save kept paged lot=0x6C11001CBF267060 gen=1 (page-in before save did not run)';
    assert.deepEqual(neverLogVerdict(`ok\r\n${paged}\r\nok`), ['FAIL: never-allowed log lines: log /clouded: save kept paged/ 1 lines (want <= 0)']);
    assert.deepEqual(neverLogVerdict('ts3fixes: recloud save keep lot=0x6C11001BA7277F80 state=-1 same=0\nclouded: born manifest-written lots=1 result=0'), []);
    assert.deepEqual(neverLogVerdict(''), []);
    for (const bad of ['ts3fixes: recloud: FAIL page-in short lot=0x08F3005353628460 found=1 stored=22 lost=21 source=22 first x rc=-21 after=re-cloud drop end 7 ms before why=must-load: near the camera path=sliced load=1',
      'ts3fixes: recloud: ERROR lot=0x08F3005353628460 is not loaded: the game still holds the script of dropped object 0x08F3005353628461 after 5000 ms; the lot stays out until it lets go',
      'clouded: identity collisions=12 fails=0 already-there=3 (page-in lot=0x6C11001CBF267060; expected 0)', 'save-guard: lot=0x6C11001CBF267060 doubled=1 beside=2 first 000000000000001E:A',
      'ts3fixes: save-guard: lot=0x6C11001CBF267060 lost=0 source=3 first  beside-lost=1 first 0000000000000014:Stone kind=save (save refused: EA keeps the old file)'])
      assert.equal(neverLogVerdict(bad).length, 1, bad);
    // the line holds lost=0 too: a job that exempts the lost rule must still fail on objects lost beside the lot's own
    assert.match(neverLogVerdict('save-guard: lot=0x6C11001CBF267060 lost=0 source=3 first  beside-lost=1 first 0000000000000014:Stone kind=play (the next save asks)',
      { 'save-guard: lot=0x\\w+ (lost=|objects=|unreadable)': 'self-check: lost rule exempt' }).join(), /beside-lost=\[1-9\]\/ 1 lines/);
    for (const bad of ['ts3fixes: save-guard: lot=0x6C11001CBF267060 lost=1 source=3 first x kind=play (the next save asks)', 'save-guard: lot=0x6C11001CBF267060 lost=1 source=3 first x kind=save (household or unknown scope: not refused)',
      'save-guard: lot=0x6C11001CBF267060 objects=2 source=3 kind=save (travel or town move: not refused)', 'save-guard: lot=0x6C11001CBF267060 unreadable (NullReferenceException) kind=save (not refused: written as it is)',
      'save-guard: ERROR lot=0x6C11001CBF267060 loaded only in part rc=-20: its page is kept, the rest is tried again, saves are refused until it is in', 'save-guard: ERROR lot=0x6C11001CBF267060 check threw NullReferenceException: x',
      'recloud: ERROR short page-in not repaired lot=0x08F3005353628460 found=1 stored=22 loads=4: its page is kept, the lot stays short until a save loads the rest',
      'ts3fixes: cloudedsaveload: ERROR 1 deferred lots did not page in before the travel save (travel or town move: EA ignores a refusal; written as their page, which we keep with the manifest) lots 0x6C11001CBF267060 (page-in not started)',
      'ts3fixes: travel-hold: STUCK travel home tries=3 ms=31250',
      'ts3fixes: cloudedborn: no-household refused lot=0x6C11001CBF267060 why=edit town',
      'cloudoff: worker fault in job kind 4 (0000.package): the sim-thread path runs for it', 'cloudoff: drain timeout at native save after 120000000 us (worker still busy)',
      'cloudoff verify diff kind=snap size=50 crc 00000001 00000002', 'cloudoff io flush-fail 0000.package (the bytes stay in the OS cache)',
      'jit: fault 0xC0000005 while compiling Sims3.Gameplay.Core.Lot.OnStartup (CloudWarm drain): no more compiles this session',
      'save-barrier: native net fired (sliced page-in flushed at native save)', 'ts3fixes: save-barrier: native net fired n=1 (a barrier bug: the settle left a slice or page-out open)'])
      assert.match(neverLogVerdict(bad).join(), /^FAIL: never-allowed log lines: log \/[^;]*\/ 1 lines \(want <= 0\)$/, bad);   // one rule each
    // far-Sim: the audit stand-down fails any job; the clamp repro (farsim-own-clamp) and the NRaas rule stand down on purpose, and the
    // per-Sim lines and the hour line are no second hit
    assert.deepEqual(neverLogVerdict('ts3fixes: farsim: stood down reason=audit tick=108388 householdInFar=0 hhCaught=1 drift=0 ownerConflict=0 sims=1 more=0\nts3fixes: farsim: stood down sim: counted=hhCaught id=7 state=FarHome scope=unknownScope via=drain tick=108388 name=Agnes Crumplebottom fact=noAutonomy'),
      ['FAIL: never-allowed log lines: log /farsim: stood down reason=audit/ 1 lines (want <= 0)']);
    assert.deepEqual(neverLogVerdict('ts3fixes: farsim: stood down reason=clamp tick=5 householdInFar=0 hhCaught=0 drift=0 ownerConflict=0 sims=0 more=0\nts3fixes: farsim: stood down reason=nraas tick=5 householdInFar=0 hhCaught=0 drift=0 ownerConflict=0 sims=0 more=0\nts3fixes: farsim: hour far=0 held=0 goFar=3 demotes=1 takes=0 stood=1'), []);
    // the refused-save jobs (sv-save-refused, sv-save-refused-repeat) need no neverLogControl: their lines hit no rule here
    assert.deepEqual(neverLogVerdict('save-guard: TEST MODE page-ins refused\nsave-guard: page-in refused by the harness lot=0x6C11001CBF267060 why=save\nsave-guard: kCloudedSaveRefuseShort=1 (short lot: every save refused)\nts3fixes: cloudedsaveload: ERROR 1 deferred lots did not page in before the save (save refused: EA keeps the old file) lots 0x6C11001CBF267060 (page-in not started)\nsave-guard: off=0 fail=1'), []);
    assert.deepEqual(neverLogVerdict('cloudoff: drain at native save waited 61000 us\ncloudoff verify ok kind=write x bytes=5\njitwarm: queue drained: compiled 9\nts3fixes: travel-hold: hooks in\ntravel-hold: hold travel left=3\ntravel-hold: travel try=1 ok=0 left=2 ms=900\ntravel-hold: go travel tries=2 ms=2100'), []);
    const unjudged = [['refill', 1], ['born', 25], ['deferred', 22]].map(([c, n]) => `ts3fixes: save-guard: not judged by id lot=0x6C11001CBF267060 found=${n} stored=22 row=${c}`).join('\r\n');
    assert.deepEqual(neverLogVerdict(unjudged), []);
    assert.equal(notJudgedLine(unjudged), 'first loads not judged by id: 3 (refill 1, born 1, deferred 1), fewer than stored 1: 0x6C11001CBF267060 1/22');
    assert.equal(notJudgedLine('save-guard: lot=0x6C11001CBF267060 found=1 stored=2 row=born'), '');
    assert.deepEqual(neverLogVerdict('clouded: identity collisions=0 fails=0 already-there=14 (page-in lot=0x6C11001CBF267060; expected 0)\nrecloud doubled=3\nrecloud: short page-in repaired lot=0x08F3005353628460 found=22 stored=22 load=2\nsave-guard: lot=0x6C11001CBF267060 the rest of its page is in rc=0\nsave-guard: lot=0x6C11001CBF267060 paged in whole, its earlier loss was asked and is dropped\nsave-guard: off=0 fail=0'), []);
    const rcore = readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/RecloudCore.cs'), 'utf8');
    assert.ok(rcore.includes('return "recloud: FAIL refs-lost lot=0x" + lot.ToString("X16") + " lost=" + keys.Count + " ["'), 'the refs-lost text NEVER_LOG matches');
    assert.equal(neverLogVerdict('ts3fixes: recloud: FAIL refs-lost lot=0x8C41002E8A3EC4D0 lost=1 [48EE0030CDBF8AE0:Urnstone.DeadSimsDescription]').length, 1);
    assert.deepEqual(neverLogVerdict('ts3fixes: recloud in lot=0xF59000345CBEAE40 census=equal objects=97/97 same=0 kept=16/16 pose=equal nulled=4 changed=0 repaired=0 [ChairSectional.mBuildBuySuite x4]'), []);
    const slotLost = 'ts3fixes: clouded: ERROR slot-lost lot=0xF590003350CDCE20 object=0xF87500F63F8E2A60 class=Register parent=0xF590003358C12D70 slot=0xA820F8A6 has=0x0000000000000000';
    const reslot = (ok: string) => `ts3fixes: cloudedborn: movieset-reslot lot=0xF590003350CDCE20 kept=0xF87500F63F8E2A60 set=0xF590003358C12D70 ok=${ok}`;
    const threw = 'ts3fixes: clouded: slot-check lot=0xF590003350CDCE20 before threw InvalidOperationException: x\nts3fixes: cloudedborn: movieset lot=0xF590003350CDCE20 kept=0xF87500F63F8E2A60 threw InvalidOperationException: x';
    assert.equal(neverLogVerdict(slotLost).length, 1);
    assert.equal(neverLogVerdict(reslot('False')).length, 1);
    assert.deepEqual(neverLogVerdict(`${reslot('True')}\n${threw}\nclouded: twin-links dropped lot=0xF590003350CDCE20 n=3`), []);
    assert.equal(slotReportLine(`${reslot('True')}\n${threw}\n${reslot('False')}`), 'set pieces put back into their slot: 1, slot checks that threw: 2');
    assert.equal(slotReportLine(threw), 'set pieces put back into their slot: 0, slot checks that threw: 2');
    assert.equal(slotReportLine(slotLost), '');
    const twinSlot = readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/CloudedTwinSlot.cs'), 'utf8'), bornSrc = readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/CloudedBorn.cs'), 'utf8');
    for (const [src, text] of [[twinSlot, '"clouded: ERROR slot-lost lot=0x" + '], [twinSlot, '"clouded: slot-check lot=0x" + '], [bornSrc, '"cloudedborn: movieset-reslot lot=0x" + '], [bornSrc, '" ok=" + ok);'], [bornSrc, '"cloudedborn: movieset lot=0x" + ']]) assert.ok(src.includes(text), `no longer logged: ${text}`);
    assert.match(readFileSync(import.meta.filename, 'utf8'), /\n  const slots = slotReportLine\(ruleLog\);\r?\n  if \(slots\) row\.verdict\.push\(/);
    assert.equal(neverLogVerdict('ts3fixes: household-miss: school lost to a lot that is out sim=Judy Bunch start').length, 1);
    assert.deepEqual(neverLogVerdict('ts3fixes: cloudedborn: rhhh late page-in sim=Judy Bunch wait=0.4 min'), []);
    assert.ok(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedRabbitHoleHousehold.cs'), 'utf8').includes('"household-miss: " + what + " lost to a lot that is out sim="'), 'the household-miss text NEVER_LOG matches');
    assert.equal(neverLogVerdict('ts3fixes: clouded-alarmcarry: alarms unequal lot=0xF590003350CDCE20 carried=3 back=2 [x]').length, 1);
    assert.equal(neverLogVerdict('ts3fixes: childplaceholder: resident child without body and without placeholder sim=Judy Bunch home=0xF590003350CDCE20').length, 1);
    assert.deepEqual(neverLogVerdict('ts3fixes: clouded-alarmcarry: lot=0xF590003350CDCE20 carried=3 back=3'), []);
    for (const [f, t] of [['CloudedAlarmCarry.cs', '"clouded-alarmcarry: alarms unequal lot=0x"'], ['ChildPlaceholderAlarm.cs', '"childplaceholder: resident child without body and without placeholder sim="']]) assert.ok(readFileSync(join(ROOT, 'mods/ts3fixes/src', f), 'utf8').includes(t), 'the ' + f + ' text NEVER_LOG matches');
    assert.equal(neverLogVerdict('ts3fixes: stonercl: ERROR 2 weather stones after the page-in of lot 0xF590003350CDCE20 (the kept stone was created a second time)').length, 1);
    assert.deepEqual(neverLogVerdict('ts3fixes: stonercl: back lot=0xF590003350CDCE20 why=live npc=1 exempt=0 stones=1'), []);
    assert.ok(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedStoneRecloud.cs'), 'utf8').includes('"stonercl: ERROR " + stones + " weather stones after the page-in of lot 0x"'), 'the second-stone text NEVER_LOG matches');
    // lot limits (docs/handoff/lot-race-1214.md point 4): every hit fails the job but needed-load (goes first, not dropped); the texts are the ones logged
    for (const [k, c] of Object.entries(NEVER_LOG_CASES)) {
      assert.ok(Object.hasOwn(NEVER_LOG, k) || Object.hasOwn(NEVER_UNRECOVERED, k), `NEVER_LOG_CASES /${k}/ is no rule`);
      checkRegexCases({ [k]: c }, [k], 'NEVER_LOG_CASES');
    }
    for (const k of ['lot-limit: (?!needed-load )\\S+ lot=0x\\w+ ', 'cloudedborn: pagein-queued FAILED lot=(0x\\w+) ']) assert.ok(NEVER_LOG_CASES[k], `no regexCases for /${k}/`);
    for (const bad of NEVER_LOG_CASES['lot-limit: (?!needed-load )\\S+ lot=0x\\w+ '].match) assert.match(neverLogVerdict(bad).join(), /^FAIL: never-allowed log lines: log \/lot-limit: [^;]*\/ 1 lines \(want <= 0\)$/, bad);
    assert.deepEqual(neverLogVerdict('ts3fixes: lot-limit: needed-load lot=0xF590003350CDCE20 ms=5003 limit-ms=5000 end=goes first, not dropped'), []);
    const limSrc = readFileSync(join(ROOT, 'mods/ts3fixes/src/RecloudCore.cs'), 'utf8'), sliced = readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedSliced.cs'), 'utf8');
    assert.ok(limSrc.includes('return "lot-limit: " + what + " lot=0x" + id.ToString("X16") + " ms="'), 'the lot-limit text NEVER_LOG matches');
    assert.ok(sliced.includes('LimitHit("needed-load", q.Id,') && sliced.includes('"goes first, not dropped"'), 'the needed-load name NEVER_LOG lets through');
    // a failed queued page-in: recovered (the same lot in later, same world) passes, unrecovered fails, once per lot
    const qf = (lot: string, f: number) => `ts3fixes: cloudedborn: pagein-queued FAILED lot=${lot} why=must-load: near the camera failed=${f}, stays queued (1)`;
    const A = '0xF590003350CDCE20', B = '0x08F3005353628460', load = 'save-guard: kCloudedSaveRefuseShort=0 (short lot: refused once, then written)';
    for (const back of [`ts3fixes: cloudedborn: pagein-forced-retry lot=${A} failed=2 why=must-load: near the camera (after flush)`,
      `ts3fixes: cloudedborn: pagein lot=${A} why=must-load rc=0 ms=12.5 passes=1 objects=97 vanilla=97 random=0 worth=1 vanilla-worth=1 census=equal`,
      `ts3fixes: cloudedsaveload: ERROR lot kept as loaded, no reader left lot=${A} why=x saved objects on it 3 of 3 (no second copy, not unloaded again)`])
      assert.deepEqual(neverLogVerdict(`${qf(A, 1)}\n${qf(A, 2)}\nok\r\n${back}`), [], back);
    const unrec = (t: string) => neverLogVerdict(t).join();
    assert.equal(unrec(`${qf(A, 1)}\n${qf(A, 2)}`), `FAIL: never-allowed log lines: log /cloudedborn: pagein-queued FAILED lot=(0x\\w+) / not recovered: ${A}`);
    assert.match(unrec(`cloudedborn: pagein-forced-retry lot=${A} failed=1 why=x\n${qf(A, 2)}`), /not recovered: 0xF590003350CDCE20$/);   // before is no recovery
    assert.match(unrec(`${qf(A, 1)}\ncloudedborn: pagein-forced-retry lot=${B} failed=1 why=x`), /not recovered: 0xF590003350CDCE20$/);   // another lot is none
    assert.match(unrec(`${qf(A, 1)}\n${load}\ncloudedborn: pagein-forced-retry lot=${A} failed=1 why=x`), /not recovered: 0xF590003350CDCE20$/);   // nor the next world
    assert.match(unrec(`${qf(A, 1)}\ncloudedborn: pagein lot=${A} why=x rc=-7 ms=1.0 objects=-1 vanilla=9 worth=0 vanilla-worth=1 census=none`), /not recovered/);   // a refused page-in
    assert.match(unrec(`${qf(A, 1)}\n${qf(B, 1)}\ncloudedborn: pagein-forced-retry lot=${A} failed=1 why=x`), /not recovered: 0x08F3005353628460$/);
    const qkey = 'cloudedborn: pagein-queued FAILED lot=(0x\\w+) ', qwhy = 'control: a page-in the harness refuses for good';
    assert.deepEqual(neverLogVerdict(qf(A, 1), { [qkey]: qwhy }), []);
    assert.equal(neverLogControlBad({ [qkey]: qwhy }, { [qkey]: 1 }), '');
    assert.ok(bornSrc.includes('DiagLine("cloudedborn: pagein-queued FAILED lot=0x" + id.ToString("X16") + " why="') && bornSrc.includes('"cloudedborn: pagein-forced-retry lot=0x" + id.ToString("X16") + " failed="')
      && bornSrc.includes('CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + k.Why + " rc=" + rc + " ms=" + k.Ms.ToString("F1") + " passes="'), 'the page-in texts NEVER_UNRECOVERED reads');
    assert.ok(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedSaveLoad.cs'), 'utf8').includes('"cloudedsaveload: ERROR lot kept as loaded, no reader left lot=0x"'), 'the kept-as-loaded text NEVER_UNRECOVERED reads');
    assert.ok(readFileSync(join(ROOT, 'mods/ts3fixes/src/CloudedSaveGuard.cs'), 'utf8').includes('"save-guard: kCloudedSaveRefuseShort="'), 'the world-load line NEVER_UNRECOVERED stops at');
    // neverLogControl: only the named line, only with a reason, only in a job that requires the line; a second key stays forbidden
    const key = 'clouded: save kept paged', why = 'control: the guard is off, the lot must be lost';
    assert.deepEqual(neverLogVerdict(paged, { [key]: why }), []);
    NEVER_LOG['clouded: other never line'] = 0;
    try { assert.deepEqual(neverLogVerdict(`${paged}\nclouded: other never line`, { [key]: why }), ['FAIL: never-allowed log lines: log /clouded: other never line/ 1 lines (want <= 0)']); }
    finally { delete NEVER_LOG['clouded: other never line']; }
    const job = (x: object) => () => parseQueue([{ id: 'v', asi: 'x', save: 'S', regexCases: { [key]: { match: [paged], noMatch: ['clouded: born manifest-written lots=1 result=0'] } }, run: { soak: { minutes: 1 } }, ...x }]);
    assert.doesNotThrow(job({ logRequire: { [key]: 1 }, neverLogControl: { [key]: why } }));
    assert.throws(job({ logRequire: { '^recloud': 1 }, regexCases: undefined, neverLogControl: { [key]: why } }), /same key in logRequire/);
    assert.throws(job({ logRequire: { [key]: 1 }, neverLogControl: { [key]: ' ' } }), /needs a reason/);
    assert.throws(job({ logRequire: { [key]: 1 }, neverLogControl: { 'save kept': why } }), /no NEVER_LOG key/);
    assert.throws(job({ logRequire: { [key]: 1 }, neverLogControl: {} }), /neverLogControl must be/);
    { // neverLogAllow: a lot-limit refusal passes only after a tied-route refusal of the same lot (gap2 festival rerun5, real lines)
      const lk = 'lot-limit: (?!needed-load )\\S+ lot=0x\\w+ ', lim = (e: string) => `ts3fixes: lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=61332 limit-ms=60000 end=${e}`;
      const tied = (lot: string) => `ts3fixes: recloud refused lot=${lot}: a tied Sim routes to the lot: sim=Claire Ursine route=near (retry)`;
      const al = { [lk]: { line: 'lot-limit: queued-take-out lot=(0x[0-9A-F]{16}) ms=\\d+ limit-ms=60000 end=refused$', cause: 'recloud refused lot=(0x[0-9A-F]{16}): a tied Sim routes to the lot: sim=.+ route=\\S+ \\(retry\\)', why: 'correct refusal: tied NPC route kept the lot 60 s' } };
      assert.deepEqual(neverLogVerdict(`${tied('0x7D6F001A00D62480')}\r\n${lim('refused')}`, {}, al), []);
      for (const bad of [`${lim('refused')}\n${tied('0x7D6F001A00D62480')}`, `${tied('0x7D6F001A00D62481')}\n${lim('refused')}`, `${tied('0x7D6F001A00D62480')}\n${lim('finished')}`])
        assert.equal(neverLogVerdict(bad, {}, al).length, 1, bad);   // cause after it, other lot, other end
      assert.equal(neverLogVerdict(`${tied('0x7D6F001A00D62480')}\n${lim('refused')}`).length, 1);   // a job without the key
      assert.equal(neverLogVerdict(`${tied('0x7D6F001A00D62480')}\n${lim('refused')}\n${paged}`, {}, al).length, 1);   // other rules stay
      assert.equal(neverLogAllowBad(al), '');
      assert.match(neverLogAllowBad({ [lk]: { ...al[lk], why: '' } }), /needs a reason/);
      assert.match(neverLogAllowBad({ [lk]: { ...al[lk], cause: 'recloud refused' } }), /cause must be a regex with group 1/);
      assert.match(neverLogAllowBad({ 'lot-limit': al[lk] }), /no NEVER_LOG key/);
      const rc = { [al[lk].line]: { match: [lim('refused')], noMatch: [lim('finished')] }, [al[lk].cause]: { match: [tied('0x7D6F001A00D62480')], noMatch: ['ts3fixes: recloud refused lot=0x7D6F001A00D62480: festival notice pending'] } };
      assert.doesNotThrow(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', neverLogAllow: al, regexCases: rc, run: { soak: { minutes: 1 } } }]));
      assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', neverLogAllow: al, regexCases: {}, run: { soak: { minutes: 1 } } }]), /no case for/);
    }
    const cpp = readFileSync(join(import.meta.dirname, '../../native/ts3native/clouded.cpp'), 'utf8');
    const guard = readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/CloudedSaveGuard.cs'), 'utf8');
    const guardCore = readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/CloudedSaveGuardCore.cs'), 'utf8');
    const recloud = readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/CloudedRecloud.cs'), 'utf8');
    for (const [src, text] of [[recloud, '" is not loaded: the game still holds the script of dropped object'], [guardCore, '"recloud: FAIL page-in short lot=0x" + '], [cpp, 'Log("clouded: save kept paged'], [cpp, 'Log("clouded: identity collisions=%'], [guard, ' doubled=" + '], [guard, ' beside-lost=" + '],
      [guard, '"save-guard: not judged by id lot=0x" + k.Id.ToString("X16") + " found=" + found + " stored=" + k.N + " row=" + row'], [guard, '"save-guard: ERROR lot=0x" + '], [guard, 'e.What = "objects=" + '], [guard, 'e.What = "lost=" + '], [guard, 'e.What = "unreadable'],
      [guardCore, '"recloud: ERROR short page-in not repaired lot=0x" + '], [readFileSync(join(import.meta.dirname, '../../mods/ts3fixes/src/CloudedSaveLoad.cs'), 'utf8'), 'written as their page'], [cpp, 'Log("save-barrier: native net fired']]) assert.ok(src.includes(text), `no longer logged: ${text}`);
    assert.match(readFileSync(import.meta.filename, 'utf8'), /\n  for \(const f of neverLogVerdict\(ruleLog, j\.neverLogControl, j\.neverLogAllow\)\) \{ row\.verdict\.push\(f\); row\.pass = false; \}\r?\n  const unjudged = notJudgedLine\(ruleLog\);\r?\n  if \(unjudged\) row\.verdict\.push\(/);
  }
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', logForbid: { x: -1 }, run: { soak: { minutes: 1 } } }]), /logForbid/);
  { // apexLogRequire / apexLogForbid: logRequire / logForbid rules over the kept Apex log (docs/301 switch read-back)
    const on = '11:02:37.509 [INFO] [StringTableIndex] On at 0x0059c5c2 (list changes at 0x0059af00, 0x0059b190, 0x0059bde0): the index is built';
    assert.deepEqual(apexLogFails(`${on}\nx`, { 'StringTableIndex\\] On at': 1, 'Index built': 1 }, { 'StringTableIndex\\] On at': 0 }), ['apex log /Index built/ 0 lines (want >= 1)', 'apex log /StringTableIndex\\] On at/ 1 lines (want <= 0)']);
    assert.deepEqual(apexLogFails(on, { 'On at': 1 }), []);
    const aj = (k: object) => parseQueue([{ id: 'v', asi: 'x', save: 'S', run: { soak: { minutes: 1 } }, ...k }]);
    assert.throws(() => aj({ apexLogRequire: { x: 0 } }), /apexLogRequire/);
    assert.throws(() => aj({ apexLogForbid: { x: -1 } }), /apexLogForbid/);
    assert.equal(aj({ apexLogRequire: { x: 1 }, apexLogForbid: { y: 0 } })[0].apexLogForbid!.y, 0);
    assert.throws(() => aj({ apexLogRequire: { 'On at': 1 }, regexCases: {} }), /no case for \/On at\//);
    assert.throws(() => aj({ apexLogForbid: { 'On at': 0 }, regexCases: { 'On at': { match: ['x'], noMatch: ['y'] } } }), /does not match/);
    assert.equal(aj({ apexLogRequire: { 'On at': 1 }, regexCases: { 'On at': { match: [on], noMatch: ['Index built'] } } }).length, 1);
    assert.deepEqual(vanillaRefusals(aj({ asi: 'none', apexLogForbid: { x: 0 } })[0]), ['apexLogForbid']);
    assert.deepEqual(vanillaRefusals(aj({ asi: 'none', agentPackage: 'game-copy/ts3agent.package.t' })[0]), ['agentPackage']);
  }
  assert.equal(lastVisitorCount('x visitor-count: sample=1 clouded=2\nx visitor-count: sample=2 clouded=3\n'), 'visitor-count: sample=2 clouded=3');
  assert.equal(lastVisitorCount('visitor-count: round threw X\nvisitor-count: a household walk hit its cap, no sample\n'), undefined);
  { // regexCases: the 11-09 miss (#d+ matched the letter d) is refused, a tested pair passes, an untested regex is refused
    const rc = (regexCases: object, logRequire: object = { '^save #\\d+ ok': 1 }) => parseQueue([{ id: 'v', asi: 'x', save: 'S', logRequire, regexCases, run: { soak: { minutes: 1 } } }]);
    assert.equal(rc({ '^save #\\d+ ok': { match: ['save #12 ok'], noMatch: ['save #d ok'] } }).length, 1);
    assert.throws(() => rc({ '^save #d+ ok': { match: ['save #12 ok'], noMatch: ['x'] } }, { '^save #d+ ok': 1 }), /does not match/);
    assert.throws(() => rc({ '^save #\\d+ ok': { match: ['save #12 ok'], noMatch: ['save #3 ok'] } }), /matches a noMatch/);
    assert.throws(() => rc({ '^save #\\d+ ok': { match: ['save #12 ok'], noMatch: [] } }), /needs match and noMatch/);
    assert.throws(() => rc({}), /no case for/);
    const pins = [{ name: 'ts3native.asi.master-1117b', version: '0.36.269-mb1117' }];
    assert.match(versionPinMiss({ asi: 'game-copy/ts3native.asi.master-1117b', logRequire: { '^ts3native 0.36.266-mb1116 ': 1 } }, pins) ?? '', /does not match/);
    assert.equal(versionPinMiss({ asi: 'game-copy/ts3native.asi.master-1117b', logRequire: { '^ts3native 0\\.36\\.269-mb1117 ': 1, '^gcsize: ': 20 } }, pins), undefined);
    assert.equal(versionPinMiss({ asi: 'game-copy/ts3native.asi.unknown', logRequire: { '^ts3native 0.1 ': 1 } }, pins), undefined);
    const tpins = [{ name: 'ts3fixes.package.a', tuning: { kCloudedBorn: true, kCloudedVacant: false, kSnapshotCap: 0 } }];
    const lr = (k: string) => ({ [`^ts3fixes: settings on: (.*, )?${k}(, |$)`]: 1, '^gcsize: ': 1 });
    assert.equal(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logRequire: lr('kCloudedBorn') }, tpins), undefined);
    assert.match(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logRequire: lr('kCloudedVacant') }, tpins) ?? '', /kCloudedVacant/);
    assert.match(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logRequire: lr('kCloudedNone') }, tpins) ?? '', /kCloudedNone/);
    assert.equal(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logRequire: lr('kSnapshotCap=0') }, tpins), undefined);  // a =value pattern is not a switch name
    assert.equal(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.unknown', logRequire: lr('kX') }, tpins), undefined);
    // logForbid side (bp-clouded-arrive 1209): a forbidden switch on in the pinned tuning is a miss; off or unknown is fine
    const lf = (k: string) => ({ [`^ts3fixes: settings on: (.*, )?${k}(, |$)`]: 0 });
    assert.match(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logForbid: lf('kCloudedBorn') }, tpins) ?? '', /1 logForbid'den switch\(es\) on in its builds.json tuning: kCloudedBorn/);
    assert.equal(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logForbid: lf('kCloudedVacant') }, tpins), undefined);
    assert.equal(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logForbid: lf('kCloudedNone') }, tpins), undefined);
    assert.match(tuningPinMiss({ fixesPackage: 'game-copy/ts3fixes.package.a', logRequire: lr('kCloudedVacant'), logForbid: lf('kCloudedBorn') }, tpins) ?? '', /kCloudedVacant .*; 1 logForbid'den .*kCloudedBorn/);
    assert.throws(() => rc({ '^save #\\d+ ok': { match: ['save #1 ok'], noMatch: ['x'] }, y: { match: ['y'], noMatch: ['x'] } }), /no logRequire/);
  }
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', routingFailFast: { ms: 300, scope: 'all' }, run: { profile: { minutes: 5, ab: 'unseenfb' } } }]), /scope "all" on an --ab/);
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', routingFailFast: { ms: 300, scope: 'unseen' }, run: { soak: { minutes: 1 } } }]), /needs run.profile/);
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', routingFailFast: { ms: 300, scope: 'unseen', allow: [{ match: 'x' }] }, run: { profile: { minutes: 5 } } }]), /reason and ref/);
  // route worker hook FAIL with [RouteAsync] on = void run; off, or no FAIL line = fine
  const rwLog = 'OK   x\r\nFAIL route worker: runtime_invoke slot 0x00F95000 holds 0x1, expected 0x2 with its prologue; plans stay on the calling thread\r\n';
  assert.match(hookFailLine(rwLog), /^self check: ts3native hook failed, run void \(FAIL route worker: runtime_invoke.*thread\)$/);
  assert.equal(hookFailLine('OK   x\nroute FAIL later\n'), '');
  const raOn = '[GC]\nEnabled=1\n[RouteAsync]\n; c\nEnabled=1\nMode=1\n';
  assert.equal(iniNum(raOn, 'RouteAsync', 'Mode'), 1); assert.equal(iniNum('[RouteAsync]\nEnabled=10\n', 'RouteAsync', 'Enabled'), 10);
  assert.ok(Number.isNaN(iniNum(raOn, 'RouteAsync', 'Sites')));
  assert.equal(routeHookState(raOn, { invokeHook: 0 }), 'wait'); assert.equal(routeHookState(raOn, { invokeHook: 1 }), '');
  assert.match(routeHookState(raOn, { invokeHook: -1 }), /invokeHook -1/);
  assert.equal(routeHookState('[RouteAsync]\nEnabled=0\nMode=1\n', { invokeHook: -1 }), ''); assert.equal(routeHookState(raOn, {}), ''); // old asi: no field
  assert.match(asyncIdle(raOn, { asyncStarted: 0 }, { asyncStarted: 0, invokeHook: -1 }), /0 async route jobs started \(invokeHook -1\)/);
  assert.equal(asyncIdle(raOn, { asyncStarted: 3 }, { asyncStarted: 90 }), ''); assert.equal(asyncIdle('[RouteAsync]\nEnabled=1\nMode=0\n', {}, { asyncStarted: 0 }), '');
  // save-only job: no plan in the window = no void; a plan with no async job, or a normal job with no plan, stays void
  const np = { asyncStarted: 0, invokeHook: 0, planOnCalls: 30, planOffCalls: 0 };
  assert.equal(asyncIdle(raOn, np, np, true), '');
  assert.match(asyncIdle(raOn, np, { ...np, planOnCalls: 31 }, true), /0 async route jobs started/);
  assert.match(asyncIdle(raOn, np, np), /0 async route jobs started/);
  assert.match(asyncIdle(raOn, {}, { asyncStarted: 0, invokeHook: 0 }, true), /0 async route jobs started/); // asi without plan counters: no skip
  // feature activity table: enabled + counter present + no rise = void; counter missing (old asi) or feature off = skip
  const fIni = '[RouteAsync]\nEnabled=1\nMode=1\nRefcountGuard=1\n[RouteGate]\nEnabled=1\nEnforce=1\n[Discourage]\nEnabled=1\nDeferFootprint=1\n';
  assert.deepEqual(featureIdle(fIni, { rgEntries: 5, usfDeferred: 1, rcDeferred: 0, rcWould: 0 }, { rgEntries: 90, usfDeferred: 7, rcDeferred: 0, rcWould: 3 }), []);
  assert.deepEqual(featureIdle(fIni, { rgEntries: 5, usfDeferred: 1, rcDeferred: 2, rcWould: 0 }, { rgEntries: 5, usfDeferred: 7, rcDeferred: 2, rcWould: 0 }),
    ['self check: [RouteGate] Enforce on but rgEntries rose 0: feature idle, run void', 'self check: [RouteAsync] RefcountGuard on but rcDeferred+rcWould rose 0: feature idle, run void']);
  assert.deepEqual(iniFeaturesOn('[General]\nLog=1\n[RouteAsync]\nEnabled=1\nMode=1\n[WaterJps]\nEnabled=0\n[LotSinCos]\r\nEnabled = 1\r\n'), ['RouteAsync', 'LotSinCos']);
  assert.match(asyncIdle(raOn, {}, { error: 'InvalidOperationError: script has been destroyed' }), /\/native did not answer: run void/);
  assert.ok(featureIdle(fIni, {}, { error: 'x' }).every(l => l.endsWith('(no answer): run void')), 'an error reply is no answer');
  assert.deepEqual(featureIdle(fIni, {}, { rgEntries: 3 }), ['UNKNOWN: [Discourage] DeferFootprint on but usfDeferred missing from /native (asi without the counter): run void',
    'UNKNOWN: [RouteAsync] RefcountGuard on but rcDeferred+rcWould missing from /native (asi without the counter): run void'], 'docs/236: absent counters are UNKNOWN');
  const vIni = '[WaterJps]\nEnabled=1\nVerify=1\n[LotSinCos]\nEnabled=1\nVerify=0\n';
  assert.deepEqual(featureIdle(vIni, { waterJpsCallsK: 4, waterJpsCellsK: 9 }, { waterJpsCallsK: 4, waterJpsCellsK: 9, waterJpsMismatches: 0 }), ['self check: [WaterJps] Verify on but waterJpsCallsK+waterJpsCellsK rose 0: feature idle, run void']);
  assert.deepEqual(featureIdle(vIni, {}, { waterJpsCallsK: 2, waterJpsCellsK: 5 }), [], 'LotSinCos Verify=0: not judged');
  assert.match(featureIdle(vIni.replace('Verify=0', 'Verify=1'), {}, { waterJpsCallsK: 2, waterJpsCellsK: 5 }).join(), /^UNKNOWN: \[LotSinCos\] Verify on but lscCallsK\+lscHitsK missing/);
  // ts3fixes rows: 3 AM covered or not, after-load pass by session total, stand-down, switch off / old agent = skip
  assert.equal(eventCovered('3am', { minutes_total: 0, clock: '02:00' }, { minutes_total: 70 }), true);
  assert.equal(eventCovered('3am', { minutes_total: 0, clock: '02:00' }, { minutes_total: 65 }), false);
  assert.equal(eventCovered('3am', { minutes_total: 0, clock: '04:00' }, { minutes_total: 600 }), false);
  assert.equal(eventCovered('3am', { minutes_total: 0, clock: '23:50' }, { minutes_total: 200 }), true);
  assert.equal(eventCovered('3am', { minutes_total: 0, clock: '03:00' }, { minutes_total: 30 }), false);
  assert.equal(eventCovered('3am', { minutes_total: 0 }, { minutes_total: 3000 }), false); // no clock: unknown, never void
  assert.equal(eventCovered('load', { minutes_total: 5 }, { minutes_total: 20 }), true);
  const fx = { overwatchchain: true, stuckcheckasync: true, errortrapspread: true, owchain_alarms: 2, owspread_types_run: 40, stuckcheckasync_queued: 10, stuckcheckasync_run: 10, etspread_passes: 1 };
  const night = [{ minutes_total: 0, clock: '01:00' }, { minutes_total: 300, clock: '06:00' }];
  assert.deepEqual(fixActivity(fx, { ...fx, owchain_alarms: 3, stuckcheckasync_run: 22 }, night[0], night[1]).fails, []);
  assert.deepEqual(patchCensus({ a_n: 2, b_n: 5, on1: true }, { a_n: 5, b_n: 5, c_n: 1, on1: true, off1: false, applied: ['x'], l: [1] }), { on: ['on1'], rose: { a_n: 3, c_n: 1 } });
  assert.equal(patchCensus({}, null), null);
  const idleR = fixActivity(fx, fx, night[0], night[1]);
  assert.equal(idleR.fails.length, 2); assert.match(idleR.fails[0], /overwatchchain on but owchain_alarms\+owspread_types_run rose 0 .*03:00/);
  assert.deepEqual(idleR.counters.owchain_alarms, { before: 2, after: 2 });
  // real rows: bp-ddc-park1 11-17 (11:53 +985, owchain 0->0) = not reached; 11:53 +1043 (bp-m1112b-verify 11-12 fired) still judged
  const owOnly = { overwatchchain: true, owchain_alarms: 0, owspread_types_run: 0 }, bp = { minutes_total: 0, clock: '11:53' };
  assert.deepEqual(fixActivity(owOnly, owOnly, bp, { minutes_total: 985 }).fails, []);
  assert.match(fixActivity(owOnly, owOnly, bp, { minutes_total: 985 }).notes[0], /overwatchchain: not reached/);
  assert.match(fixActivity(owOnly, owOnly, bp, { minutes_total: 1043 }).fails[0], /overwatchchain on but .* rose 0/);
  const dayR = fixActivity(fx, fx, { minutes_total: 0, clock: '09:00' }, { minutes_total: 120 });
  assert.deepEqual(dayR.fails, []); assert.equal(dayR.notes.length, 2); assert.match(dayR.notes[0], /not reached \(sim 09:00 \+120 min, no 03:00\)/);
  const noEt = { ...fx, etspread_passes: 0, applied: ['errortrapspread: ErrorTrap not loaded, off'] };
  const etR = fixActivity(noEt, noEt, night[0], { minutes_total: 20 });
  assert.deepEqual(etR.fails, []); assert.equal(etR.notes.at(-1), 'ts3fixes errortrapspread: stood down (errortrapspread: ErrorTrap not loaded, off)');
  assert.match(fixActivity({ ...fx, etspread_passes: 0 }, { ...fx, etspread_passes: 0 }, night[0], { minutes_total: 20 }).fails.join(), /errortrapspread on but etspread_passes is 0/); // no work counter: as before
  { // docs/51 §645: slow pass (rising) = note, stall (flat over the last two reads) or a failure = FAIL
    const e0 = { ...fx, etspread_passes: 0, etspread_inventories: 0, etspread_failed: 0 }, e1 = { ...e0, etspread_inventories: 531 };
    const first = fixActivity(e0, e1, night[0], { minutes_total: 20 });
    assert.equal(first.needLater, true); assert.deepEqual(first.fails, []);
    const slow = fixActivity(e0, e1, night[0], { minutes_total: 20 }, {}, { ...e1, etspread_inventories: 539 });
    assert.deepEqual(slow.fails, []); assert.match(slow.notes.join(), /pass in progress \(etspread_inventories 0 -> 531 -> 539/);
    assert.match(fixActivity(e0, e1, night[0], { minutes_total: 20 }, {}, e1).fails.join(), /stalled, no pass and etspread_inventories stayed 531/);
    assert.match(fixActivity(e0, { ...e1, etspread_failed: 1 }, night[0], { minutes_total: 20 }).fails.join(), /etspread_failed rose 1/);
    assert.equal(fixActivity(e0, { ...e1, etspread_passes: 1 }, night[0], { minutes_total: 20 }).needLater, false); // a finished pass: no wait
  }
  // docs/196 §4 step 1: the agent reads an unset default-on switch as false (shipped package): counters recorded, never judged
  const relR = fixActivity(fx, { ...fx, overwatchchain: false, stuckcheckasync: false, errortrapspread: false, owchain_alarms: 5 }, night[0], night[1]);
  assert.deepEqual([relR.fails, relR.notes, relR.counters.owchain_alarms, relR.counters.etspread_passes], [[], [], { before: 2, after: 5 }, { before: 1, after: 1 }]);
  assert.deepEqual(fixActivity(null, { overwatchchain: true }, night[0], night[1]).fails, ['UNKNOWN: ts3fixes overwatchchain on but owchain_alarms+owspread_types_run missing from the patches reply: run void']); // docs/236: was [] (skipped)
  assert.equal(fixActivity(null, null, night[0], night[1], { fixesOn: 'stuckcheckasync' }).fails.length, 1); assert.deepEqual(fixActivity(null, null, night[0], night[1]).fails, [], 'nothing judged on');
  // stuck-check outcomes (docs/163 §10.1): recorded with stuckcheckown or stuckcheckcap on, idle or not, never a fail or note
  const sc = { stuckcheckown: true, stuckcheckcap: false, stuckcheckcap_marked: 0, stuckcheck_noplan: 1, stuckcheck_notstuck: 2, stuckcheck_rearmed: 0, stuckcheck_reset: 0 };
  const scR = fixActivity(sc, { ...sc, stuckcheck_reset: 1 }, night[0], night[1]);
  assert.deepEqual([scR.fails, scR.notes, scR.counters.stuckcheck_reset, Object.keys(scR.counters).length], [[], [], { before: 0, after: 1 }, 5]);
  assert.deepEqual(fixActivity(sc, sc, { minutes_total: 0, clock: '09:00' }, { minutes_total: 60 }).notes, []);
  assert.deepEqual(fixActivity(sc, { ...sc, stuckcheckown: false }, night[0], night[1]).counters.stuckcheck_reset, { before: 0, after: 0 });
  // docs/163 §10.2: profile-world.ts restored the switches (both read off at the end): the job's fixesOn still records the rows
  const scOff = { ...sc, stuckcheckown: false };
  assert.equal(Object.keys(fixActivity(scOff, { ...scOff, stuckcheck_reset: 2 }, night[0], night[1], { fixesOn: 'stuckcheckown,stuckcheckcap' }).counters).length, 5);
  assert.deepEqual(fixActivity(fx, fx, night[0], night[1], { fixesOff: 'overwatchchain,stuckcheckasync' }).fails, []); // off for the run: no idle void
  // easpreadlots: stuckcheckasync idle while the venue cleanup pass had not ended = not reached; ended (or switch off) = judged
  const ea = { ...fx, easpreadlots: true, easpread_lots_passes: 3 };
  const eaR = fixActivity(ea, ea, night[0], night[1]);
  assert.deepEqual([eaR.fails.length, eaR.notes, eaR.counters.easpread_lots_passes], [1, ['ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)'], { before: 3, after: 3 }]);
  assert.match(fixActivity(ea, { ...ea, easpread_lots_passes: 4 }, night[0], night[1]).fails.join(), /stuckcheckasync on but .* rose 0/);
  assert.match(fixActivity(ea, { ...ea, easpreadlots: false }, night[0], night[1]).fails.join(), /stuckcheckasync on but .* rose 0/);
  // pass ended < 60 sim min before the end (EA's 20-60 min alarms): not reached; >= 60 min (or no log line) = judged
  const eaLog = (m: number) => ({ ...ea, easpread_lots_passes: 4, easpread_log: [`simmin ${m} venue cleanup (ours): cleaned 3, virtual-slot lots 0, season only 1, velvet ropes 0, NPCs seeded 2, stuck checks armed 300, failed steps 0; 900 ticks, longest 9.1 ms, most units in a tick 64`, "simmin 290 venue cleanup (game's): lots per kind: cleaned 3", 'simmin 295 venue cleanup stopped: world gone'] });
  assert.match(fixActivity(ea, eaLog(280), night[0], night[1]).notes.join(), /not reached \(venue cleanup ended at simmin 280, 20 sim min/);
  assert.match(fixActivity(ea, eaLog(200), night[0], night[1]).fails.join(), /stuckcheckasync on but .* rose 0/);
  // fixesReport (docs/202 §3.6.3): prefix-matched numbers before/after, lists as read, switches and other keys skipped
  const uf0 = { unseenfbpre: true, unseenfbpre_rj_samelot: 1 }, uf1 = { ...uf0, unseenfbpre_rj_samelot: 9, unseenfbleave_rj_goalseen: 2, unseenfbpre_callers: ['3 Foo.Run'], unseenenv_x: 1 };
  const ufR = fixActivity(uf0, uf1, night[0], night[1], jobFixesCfg({ fixesOn: 'unseenfbpre', fixesReport: 'unseenfb' }));
  assert.deepEqual([ufR.counters, ufR.lists, ufR.fails], [{ unseenfbpre_rj_samelot: { before: 1, after: 9 }, unseenfbleave_rj_goalseen: { before: null, after: 2 } }, { unseenfbpre_callers: ['3 Foo.Run'] }, []]);
  assert.equal(jobFixesCfg({ repros: [{ fixesOn: 'unseenfbarrive' }] }).report, 'unseenfbarrive');
  assert.deepEqual(jobFixesCfg({ fixesOn: 'a', fixesOff: 'c', repros: [{ id: 'r1', fixesOn: 'b' }, 'r2'] }), { fixesOn: 'a,b', fixesOff: 'c', report: 'a,b' });
  assert.deepEqual(jobFixesCfg({ fixesOn: 'autlive', fixesReport: 'g8_', ab: 'autunseen' }), { fixesOn: 'autlive', fixesOff: undefined, report: 'g8_,autlive,autunseen' });
  assert.equal(jobFixesCfg({ fixesOn: 'autofflot' }).report, 'autofflot,autoff_');
  { // script rows (release-verify ip-ubrel-verify: verify-shortcut.ts --on ...) keep the unseenboat_ms list, report only
    const sc = jobFixesCfg(scriptFixesCfg(['verify-shortcut.ts', '--name', 'unseenboat', '--on', 'unseenboat,unseenboatstart,boatreplanlog', '--tries', '5']));
    assert.deepEqual(sc, { fixesOn: undefined, fixesOff: undefined, report: 'unseenboat,unseenboatstart,boatreplanlog' });
    assert.deepEqual(fixActivity(null, { unseenboat_ms: ['trip: short | 3 replans, 900 ms'] }, night[0], night[1], sc).lists, { unseenboat_ms: ['trip: short | 3 replans, 900 ms'] });
    assert.equal(scriptFixesCfg(['travel-trip.ts', '--to', 'france']), undefined);
    assert.equal(scriptFixesCfg(['x.ts', '--on']), undefined);
    assert.equal(scriptFixesCfg(undefined), undefined);
  }
  const afR = fixActivity(null, { autoff_lot_a4: 7, autoff_reasons: [0, 3] }, night[0], night[1], jobFixesCfg({ fixesOn: 'autofflot' }));
  assert.deepEqual([afR.counters, afR.lists], [{ autoff_lot_a4: { before: null, after: 7 } }, { autoff_reasons: [0, 3] }]);
  { // savefail_ours: never allowed in a saving job (the detector's line, SaveStackHooks.cs)
    const re = Object.keys(SAVEFAIL_FORBID)[0];
    for (const l of ['savefail: savefail_ours 1 savefail_game 0 (session: ours 1 game 0)', 'savefail: savefail_ours 12 savefail_game 3 (session: ours 12 game 3)']) assert.ok(new RegExp(re).test(l), l);
    for (const l of ['savefail: savefail_ours 0 savefail_game 4 (session: ours 0 game 4)', 'savefail: task=1 scope=other ours=yes why=method frames=A>B', 'savefail: savefail_ours 0 savefail_game 1 (session: ours 10 game 1)']) assert.ok(!new RegExp(re).test(l), l);
    assert.deepEqual(logForbidFails('x\nsavefail: savefail_ours 2 savefail_game 0 (session: ours 2 game 0)', SAVEFAIL_FORBID).length, 1);
    assert.deepEqual(logForbidFails('savefail: savefail_ours 0 savefail_game 0 (session: ours 0 game 0)', SAVEFAIL_FORBID), []);
    for (const j of [{ run: { saveReload: ['a'] } }, { run: { matrix: ['a'] } }, { saveMatrix: {}, run: {} }, { run: { repro: 'srm3-savefail-fix' } }, { run: { profile: { repro: 'save-write-loop' } } }]) assert.deepEqual(jobLogForbid(j), SAVEFAIL_FORBID, JSON.stringify(j));
    assert.equal(jobLogForbid({ run: { repro: 'v035-final3-smoke' } }), undefined);
    assert.deepEqual(jobLogForbid({ run: { repro: 'x-save' }, logForbid: { '^FAIL': 0 } }), { ...SAVEFAIL_FORBID, '^FAIL': 0 });
    assert.deepEqual(jobLogForbid({ run: { repro: 'x' }, logForbid: { '^FAIL': 0 } }), { '^FAIL': 0 });
  }
  assert.deepEqual(callsiteLogs({ nativeLog: 'm', repros: [{ nativeLog: 'a' }, {}, { nativeLog: 'm' }] }), ['a', 'm']);
  assert.deepEqual(ruleLogs({ nativeLog: import.meta.filename, phaseLogs: ['no-such-file', import.meta.filename] }), [import.meta.filename, import.meta.filename]);
  { const f = import.meta.filename;
    assert.deepEqual(ruleLogs({ nativeLog: f, repros: [{ nativeLog: f }, { nativeLog: f }] }), [f], 'no reload: the final copy has every window');
    assert.deepEqual(ruleLogs({ nativeLog: f, repros: [{ nativeLog: f }, { nativeLog: f, reloadedAfter: true }, { nativeLog: f }] }), [f, f, f],
      'the windows up to the last reload, then the final copy (the window after the reload is in it)');
    assert.deepEqual(ruleLogs({ nativeLog: f, games: [{ nativeLog: f }, { nativeLog: f, reloaded: true }, { nativeLog: f }] }), [f, f],
      'rewind games: the ones before the reloaded game, then the final copy');
    assert.deepEqual(ruleLogs({ nativeLog: f, games: [{ nativeLog: f }, { nativeLog: f }] }), [f], 'rewind games, no reload');
    assert.deepEqual(callsiteLogs({ nativeLog: 'm', games: [{ nativeLog: 'g' }] }), ['g', 'm']);
    assert.deepEqual(sumDeltas([flatDelta({ a: 1, xReady: 1 }, { a: 4, xReady: 1 }), flatDelta({ a: 0, xReady: 3 }, { a: 2, xReady: 3 })]),
      { '@a': 2, a: 5, '@xReady': 3, xReady: 3 }, 'per-game deltas add up; @ and *Ready keep the last game\'s value'); }
  assert.deepEqual(featureIdle(fIni.replace('DeferFootprint=1', 'DeferFootprint=0').replace('Mode=1', 'Mode=0'), {}, { rgEntries: 3, usfDeferred: 0, rcDeferred: 0, rcWould: 0 }), []);
  assert.equal(featureIdle(fIni, null, null).length, 3); assert.match(featureIdle(fIni, null, null)[0], /missing from \/native \(no answer\)/);
  assert.equal(earlyStopKeepsFail(['FAIL: FAIL early: log /x/ 0 lines (want >= 1) at the repro end; child stopped'], null), true); assert.equal(earlyStopKeepsFail(['FAIL: FAIL early: x; child stopped'], { asyncStarted: 3 }), false); assert.equal(earlyStopKeepsFail(['FAIL: exit 1 with no verdict line'], null), false); // only an early log stop keeps its FAIL
  assert.match(asyncIdle(raOn, {}, null), /^UNKNOWN: \[RouteAsync\] on but \/native did not answer/); assert.match(asyncIdle(raOn, {}, { invokeHook: 1 }), /has no asyncStarted/);
  assert.equal(fixesOnFail(undefined, ''), ''); assert.equal(fixesOnFail('a,b', '12:00:00 fixes on: a,b (verified)\n'), '');
  assert.match(fixesOnFail('a,b', '12:00:00 fixes on: a (verified)\n'), /fixesOn a,b without/);
  assert.deepEqual(launchArgs(), ['-noupnp']); assert.deepEqual(launchArgs(['-x']), ['-noupnp', '-x']); assert.deepEqual(launchArgs(['-NoUPnP']), ['-NoUPnP']);
  { // docs/236 #19: unreadable folder = problem, a stat failure counts as new, only ScriptError_*.xml names match
    const d = mkdtempSync(join(tmpdir(), 'ts3-se-')); writeFileSync(join(d, 'ScriptError_1.xml'), 'x'); writeFileSync(join(d, 'other.xml'), 'x');
    try { assert.deepEqual(newScriptErrors(d, 0), { files: ['ScriptError_1.xml'], problem: '' }); assert.deepEqual(newScriptErrors(d, Date.now() + 1e6).files, []); } finally { rmSync(d, { recursive: true, force: true }); }
    assert.match(newScriptErrors(join(tmpdir(), 'ts3-no-such-dir-x'), 0).problem, /cannot read/);
  }
  { // scriptErrorsAllow: correction-only reports pass, anything else (a Wildflower line, a stack) still FAILs
    const al = ['^Destroyed Object Found: .*NewspaperShreds$', '^Out of World Object Found 2: .*SocialJigOnePerson$', '^Destroyed: .*SocialJigOnePerson.*$'];
    const rep = (c: string) => `<NRaas.ErrorTrap>\n<Content>\n  -- Correction Logs --\n${c}\n\n Loaded Assemblies: A B\n</Content>\n</NRaas.ErrorTrap>`;
    const shreds = ' Destroyed Object Found: Sims3.Gameplay.Objects.Miscellaneous.NewspaperShreds';
    assert.equal(allowedCorrection(rep(shreds), al), true);
    assert.equal(allowedCorrection(rep(' Out of World Object Found 2: Sims3.Gameplay.Core.SocialJigOnePerson\n Destroyed: Sims3.Gameplay.Core.SocialJigOnePerson (ID=0x0000000000000000)'), al), true);
    assert.equal(allowedCorrection(rep(`${shreds}\n Destroyed Object Found: Ts3Fixes.Wildflower`), al), false, 'a Wildflower line still fails');
    assert.equal(allowedCorrection(rep(`${shreds}\n #0: 0x0003b callvirt   in Sims3.Gameplay.X:Y () ()`), al), false, 'a stack frame still fails');
    assert.equal(allowedCorrection(rep(shreds), []), true, 'correction-only passes without an allow list');
    assert.equal(allowedCorrection(rep(' SimDescription Removed: Farah Horse'), []), true);
    assert.equal(allowedCorrection(rep(' Destroyed Object Found: Ts3Fixes.Wildflower'), []), false, 'Wildflower line counts');
    // real lines of atlas-4096-b-reload-travel (2026-11-27): EA Wildflower corrections are correction-only (REPORT), not a FAIL
    const real = ' Out of World Object Found 2: Sims3.Gameplay.Objects.Wildflower\n Destroyed Object Found: Sims3.Gameplay.Objects.Decorations.FishBowl\n Destroyed: Sims3.Gameplay.Objects.Wildflower (ID=0x3cf400f5c2f14490)';
    assert.equal(correctionOnly(rep(real)), true, 'EA Wildflower correction lines are correction-only');
    assert.equal(correctionOnly(rep(`${real}\n Destroyed Object Found: Ts3Agent.Foo`)), false, 'Ts3Agent line counts');
    assert.deepEqual(correctionLoss(rep(`${real}\n SimDescription Removed: Lucas Flores`)), { sims: 1, destroyed: 1, outOfWorld: 1 });
    assert.deepEqual(correctionLoss(rep(' Destroyed Object Found: Sims3.Gameplay.Objects.Door.DoorSlidingPatio')), { sims: 0, destroyed: 0, outOfWorld: 0 }, 'a non-loss line is not reported');
    assert.equal(CORRECTION_LOSS.test('Destroyed Object Found: X'), false);
    assert.equal(allowedCorrection(rep(' System.NullReferenceException: x\n at Sims3.Gameplay.X.Y()'), []), false, 'exception counts');
    assert.equal(allowedCorrection('<NRaas.ErrorTrap>\n<Content>\n-- Correction Logs --\n Destroyed Object Found: A\n-- Exception --\n boom\n Loaded Assemblies: A\n</Content>', []), false, 'second section counts');
    const jig = ' Out of World Object Found 2: Sims3.Gameplay.Core.SocialJigOnePerson\n Destroyed: Sims3.Gameplay.Core.SocialJigOnePerson (ID=0x0)\n\n -- Dereferencing --\n Potential Object Found: Sims3.Gameplay.Core.SocialJigOnePerson\n Reference Continue: Sims3.Gameplay.Roles.RolePaparazzi+FollowCelebrity mJig';
    assert.equal(allowedCorrection(rep(jig), al), true, 'Dereferencing lines after the correction lines do not count');
    assert.equal(allowedCorrection(rep(`${jig}\n #0: 0x0003b callvirt   in Sims3.Gameplay.X:Y () ()`), al), false, 'Dereferencing with a stack frame still counts');
    { // bare-name allow only under "-- Recover Missing Logs --" (synthetic names)
      const nm = [BARE_NAME], rm = (h: string, c: string) => `<NRaas.ErrorTrap>\n<Content>\n  -- ${h} --\n${c}\n\n Loaded Assemblies: A B\n</Content>\n</NRaas.ErrorTrap>`;
      assert.equal(allowedCorrection(rm('Recover Missing Logs', ' Zed Quux\n Ann-Marie O\'Test'), nm), true, 'names under Recover Missing pass');
      assert.deepEqual(recoverNames(rm('Recover Missing Logs', ' Zed Quux\n Ann-Marie O\'Test')), ['Zed Quux', "Ann-Marie O'Test"]);
      assert.equal(allowedCorrection(rm('Remove Logs', ' Zed Quux'), nm), false, 'a name under another header counts');
      assert.equal(allowedCorrection(rm('Recover Missing Logs', ' Zed Quux'), []), false, 'no allow entry: counts');
      assert.equal(allowedCorrection(rm('Recover Missing Logs', ' Zed Quux\n SimDescription Removed: Zed Quux'), nm), false, 'a removed SimDescription is not a bare name');
      assert.equal(allowedCorrection(rm('Recover Missing Logs', ' Zed Quux\n Destroyed: Sims3.Gameplay.Foo (ID=0x1)'), nm), false, 'a destroyed object is not a bare name');
      assert.equal(allowedCorrection(rm('Recover Missing Logs', ' Zed Quux\n #0: 0x0003b callvirt   in A:B () ()'), nm), false, 'a stack frame counts');
      assert.equal(allowedCorrection(`<Content>\n Zed Quux\n Loaded Assemblies: A\n</Content>`, nm), false, 'a name with no header counts');
    }
    assert.throws(() => parseQueue([{ id: 'x', asi: 'tested', save: 'S', scriptErrorsMax: 0, scriptErrorsAllow: ['('], run: { script: ['idle-watch.ts'] } }]), /bad regex/);
    assert.throws(() => parseQueue([{ id: 'x', asi: 'tested', save: 'S', scriptErrorsMax: 0, scriptErrorsReport: ['('], run: { script: ['idle-watch.ts'] } }]), /scriptErrorsReport: bad regex/);
    const df = ['Collection was modified[\\s\\S]*FindAndRouteOntoADanceFloorWithFollower'];
    assert.equal(reportedError(' System.InvalidOperationException: Collection was modified;enumeration operation may not execute.\n #0: in Sims3.Gameplay.Objects.Decorations.DanceFloor:FindAndRouteOntoADanceFloorWithFollower', df), true, 'the dance floor throw is reported');
    assert.equal(reportedError(' System.InvalidOperationException: Collection was modified\n #0: in Sims3.Gameplay.X:Y', df), false, 'another collection throw still counts');
    assert.equal(reportedError('anything', []), false);
    { // scriptErrorsReportBefore (docs/330 §8.3): the off-arm #166 throw is studied; the same throw in the on arm, another stack, an unknown window count
      const re = String.raw`System\.NullReferenceException[^\n]*\r?\n\s*#0:[^\n]*Socializing\.Conversation:RemoveSim \([^\n]*\r?\n\s*#1:[^\n]*SocialComponent:(LeaveOrig|LeaveConversation) \(`;
      const x166 = (t: string, f1 = 'SocialComponent:LeaveOrig ()') => ` Log-Time: 11/23/2026 ${t}\r\nSystem.NullReferenceException: A null value was found where an object instance was required.\r\n#0: 0x0010f callvirt   in Sims3.Gameplay.Socializing.Sims3.Gameplay.Socializing.Conversation:RemoveSim (Sims3.Gameplay.Actors.Sim) (3D166BD0 [44045000] )\r\n#1: 0x0010a callvirt   in Sims3.Gameplay.Socializing.Sims3.Gameplay.Socializing.${f1} ()\r\n#2: x`;
      const jobLog = '17:2026-11-22T22:12:58.100Z $ node profile-world.ts\n22:13:26 repro conversation-gone-check step reflect_call [off: the hard state (5 samples)]: {}\n22:13:50 repro conversation-gone-check step patches [on] (setup): {}\n';
      const on = reproStepStart(jobLog, 'on');
      assert.equal(on, Date.UTC(2026, 10, 22, 22, 13, 50));
      assert.equal(reproStepStart(jobLog, 'nope'), null);
      assert.equal(reproStepStart('x 2026-11-22T23:59:00Z\n00:00:05 repro r step patches [on] (setup)', 'on'), Date.UTC(2026, 10, 23, 0, 0, 5), 'after midnight UTC');
      // a same-day rerun appends to the job log (2026-11-23 try 2: the first run's [on] at 22:13:49 made a 23:17 off-arm throw count)
      assert.equal(reproStepStart(jobLog + '17:2026-11-22T23:17:10.000Z $ node profile-world.ts\n23:18:04 repro conversation-gone-check step patches [on] (setup): {}\n', 'on'), Date.UTC(2026, 10, 22, 23, 18, 4), 'last run of an appended log');
      const loc = (d: Date) => [d.getHours(), d.getMinutes(), d.getSeconds()].map(n => String(n).padStart(2, '0')).join(':');
      const offT = new Date(Date.UTC(2026, 10, 22, 22, 13, 32)), onT = new Date(Date.UTC(2026, 10, 22, 22, 14, 2));
      // xmlLogTime reads local time: fixtures use 11/23 only when the local date is 11/23 (PHT); else build the date from offT
      const xd = (d: Date) => x166(loc(d)).replace('11/23/2026', `${d.getMonth() + 1}/${d.getDate()}/${d.getFullYear()}`);
      assert.equal(studiedError(xd(offT), [re], on), true, 'off arm #166 throw (our pass-through hook in the stack): studied');
      assert.equal(studiedError(xd(offT).replace('SocialComponent:LeaveOrig', 'SocialComponent:LeaveConversation'), [re], on), true, 'off arm, EA frame without our hook: studied');
      assert.equal(studiedError(xd(onT), [re], on), false, 'the same throw in the on arm: counts');
      assert.equal(studiedError(xd(offT).replace('SocialComponent:LeaveOrig', 'SocialComponent:OnSimDestroyed'), [re], on), false, 'another caller of RemoveSim: counts');
      assert.equal(studiedError(xd(offT), [re], null), false, 'window unknown: counts');
      assert.equal(studiedError(xd(offT).replace(/ Log-Time[^\n]*\n/, ''), [re], on), false, 'no Log-Time: counts');
      assert.equal(studiedError(xd(offT), [re], undefined), true, 'no window key: plain scriptErrorsReport');
      assert.equal(studiedError(xd(offT).replace('NullReferenceException', 'InvalidCastException'), [re], on), false, 'another exception: counts');
    }
  }
  // pair check: same id stem, profiler tools differ -> one warning line (the 2026-10-24 sv-soak case); other jobs left alone
  const pj = (id: string, p: object = {}) => ({ id, asi: 'tested', save: 'S', run: { profile: { minutes: 45, ...p } } });
  assert.deepEqual(pairWarnings(parseQueue([pj('sv-soak-v014', { profOpts: { tasks: false } }), pj('sv-soak-cand'), pj('bp-soak-cand', { noSamplers: true }), pj('solo')])),
    ['WARN pair sv-soak-v014 / sv-soak-cand differ in profiler tools: profOpts {"tasks":false} vs - (cost known? else not comparable)']);
  assert.deepEqual(pairWarnings(parseQueue([pj('ip-a-on', { fixesOff: 'x' }), pj('ip-a-off', { fixesOff: 'y' })])), []);
  // stale pins: older asi / stale game-copy package warn, pinReason, tested, same version and build/ packages do not
  assert.ok(verOlder('0.36.105', '0.36.148') && verOlder('0.36.37', '0.36.37a') && !verOlder('0.36.148', '0.36.148') && !verOlder('0.37.0', '0.36.148'));
  const pw = pinWarnings(parseQueue([pj('old', { minutes: 5 }), { ...pj('rel'), asi: 'game-copy/ts3native.asi.rel020', pinReason: 'v0.2.0 release arm' }, pj('t'), { ...pj('same'), asi: 'game-copy/ts3native.asi.now' },
    { ...pj('pkg'), fixesPackage: 'game-copy/ts3fixes.package.x' }, { ...pj('bld'), fixesPackage: 'build/ts3fixes-on-kX.package' }].map((j, i) => (i === 0 ? { ...j, asi: 'game-copy/ts3native.asi.old' } : j))),
    '0.36.148', p => (p.endsWith('.now') ? '0.36.148' : '0.36.105'), () => true);
  assert.equal(pw.length, 2); assert.match(pw[0], /^WARN pin old: .*0\.36\.105, source is 0\.36\.148/); assert.match(pw[1], /^WARN pin pkg: fixesPackage/);
  assert.throws(() => parseQueue([{ ...pj('e'), pinReason: ' ' }]), /pinReason/);
  { // old asi + repo ini refused (the 2026-11-15 lane-l3 pair); same base version with a suffix, iniBase, tested, newer: not
    const vers: Record<string, string> = { 'game-copy/asi-v024/ts3native.asi': '0.36.105', 'game-copy/ts3native.asi.master-lanes-1115': '0.36.261-lanes1', 'game-copy/n': '0.37.0' };
    const jobs = parseQueue([{ ...pj('old'), asi: 'game-copy/asi-v024/ts3native.asi', pinReason: 'v0.2.4 arm' }, { ...pj('ib'), asi: 'game-copy/asi-v024/ts3native.asi', iniBase: 'game-copy/asi-v024/ts3native.ini' },
      { ...pj('lanes'), asi: 'game-copy/ts3native.asi.master-lanes-1115' }, pj('t'), { ...pj('new'), asi: 'game-copy/n' }]);
    const ir = iniPinRefusals(jobs, '0.36.261-lanes1', p => vers[p]);
    assert.equal(ir.length, 1); assert.match(ir[0], /^pin old: asi game-copy\/asi-v024\/ts3native\.asi is ts3native 0\.36\.105 .*iniBase/);
    assert.deepEqual(iniPinRefusals(jobs, undefined, p => vers[p]), []);
  }
  { const used = new Set(['q-d-j', 'q-d-j-r2']); assert.equal(freeTag('q-d-j', t => used.has(t)), 'q-d-j-r3'); assert.equal(freeTag('q-d-k', t => used.has(t)), 'q-d-k'); }
  // a longer sibling's files (its reruns too) do not take the shorter tag; a stranger with the same start does not either
  { const sib = ['q-d-j', 'q-d-j-x'];
    assert.ok(tagOwns('q-d-j', 'q-d-j-ab.json', sib) && tagOwns('q-d-j', 'q-d-j.log', sib) && tagOwns('q-d-j-x', 'q-d-j-x-ab.json', sib));
    assert.ok(!tagOwns('q-d-j', 'q-d-j-x-ab.json', sib) && !tagOwns('q-d-j', 'q-d-j-x-r2-ab.json', sib) && !tagOwns('q-d-j', 'q-d-jj-ab.json', sib)); }
  // ABBA set and two-load pair: paired across on/off and across repeats; a same-stem stranger (-x) and a longer id are not
  assert.deepEqual(pairWarnings(parseQueue([pj('bp-pc-off-1'), pj('bp-pc-on-1', { noSamplers: true }), pj('bp-pc-x'), pj('bp-pc-on-2', { noSamplers: true })])),
    ['WARN pair bp-pc-off-1 / bp-pc-on-1 differ in profiler tools: noSamplers - vs true (cost known? else not comparable)',
      'WARN pair bp-pc-off-1 / bp-pc-on-2 differ in profiler tools: noSamplers - vs true (cost known? else not comparable)']);
  assert.deepEqual(pairWarnings(parseQueue([pj('bp-d-offfirst', { profOpts: { stages: false } }), pj('bp-d-onfirst'), pj('bp-d-on-first-x')])),
    ['WARN pair bp-d-offfirst / bp-d-onfirst differ in profiler tools: profOpts {"stages":false} vs - (cost known? else not comparable)']);
  assert.deepEqual(pairWarnings(parseQueue([pj('bp-e-off-1', { fixesOff: 'a' }), pj('bp-e-on-1', { fixesOff: 'b' })])), []);
  assert.throws(() => parseQueue([{ ...pj('n'), noiseCheck: 'no' }]), /noiseCheck/);
assert.throws(() => parseQueue([{ ...pj('n'), recordGif: { everySec: 2 } }]), /correctness-only/); // timing job: refused
assert.equal(parseQueue([{ ...pj('n'), noiseCheck: false, recordGif: { everySec: 2 } }]).length, 1);
assert.equal(parseQueue([{ id: 'r', asi: 'x', save: 'menu', noiseCheck: false, run: { repro: 'x' }, recordGif: { everySec: 5 } }])[0].recordGif!.everySec, 5); // run.repro job: allowed
assert.throws(() => parseQueue([{ id: 'r', asi: 'x', save: 'menu', run: { repro: 'x' }, recordGif: { everySec: 5 } }]), /correctness-only/); // run.repro timing job: refused
assert.equal(parseQueue([{ ...pj('n'), memAtLoad: true }]).length, 1);
assert.throws(() => parseQueue([{ ...pj('n'), memAtLoad: 'yes' }]), /memAtLoad/);
  assert.throws(() => parseQueue([{ id: 'v', asi: 'x', save: 'S', nativeRequire: 'a=>1', run: { soak: { minutes: 1 } } }]), /not name/);
  // saveMatrix: release mode reaches save-matrix.ts; the release queue's rel-matrix jobs use it
  assert.equal(parseQueue([{ id: 'm', asi: 'x', save: 'S', run: { matrix: [] }, saveMatrix: { fixes: 'shipped' } }])[0].saveMatrix?.fixes, 'shipped'); // -> --fixes shipped (--dry-run shows it)
  assert.throws(() => parseQueue([{ id: 'm', asi: 'x', save: 'S', run: { soak: { minutes: 1 } }, saveMatrix: { fixes: 'shipped' } }]), /saveMatrix/);
  assert.throws(() => parseQueue([{ id: 'm', asi: 'x', save: 'S', run: { matrix: [] }, saveMatrix: { fixes: 'some' } }]), /saveMatrix/);
  assert.deepEqual(parseQueue(JSON.parse(readFileSync(H('queues/release-validate.json'), 'utf8'))).filter(j => j.saveMatrix?.fixes === 'shipped').map(j => j.id), ['bp-rel-matrix', 'sv-rel-matrix', 'ip-rel-matrix']);
  // the shipped verify queue parses and points at existing repros
  const vq = parseQueue(JSON.parse(readFileSync(H('queues/verify.json'), 'utf8')));
  const rids = new Set((JSON.parse(readFileSync(H('repros.json'), 'utf8')) as { id: string }[]).map(r => r.id));
  assert.ok(vq.every(j => j.minCounters === 22 && j.ini?.['Verify.Enabled'] === 1 && j.run.profile?.mainstack === 'main' && rids.has(j.run.profile!.repro!) && (j.timeoutMin ?? 60) <= 25));
  assert.deepEqual(vq.map(j => j.save), ['Baseline-BP', 'Baseline-IP']);
  // fixed waits count up to the first until/waitUntil step (it stops at the window end)
  assert.equal(fixedStepMin([{ waitS: 60 }, { waitS: 120 }]), 3);
  assert.equal(fixedStepMin([{ waitS: 60 }, { waitS: 600, until: {} }, { waitS: 600 }]), 1);
  assert.equal(fixedStepMin(), 0);
  // the rare-scenario queues (docs/117) parse and point at existing repros
  // the loop example (docs/168 §6): its repro's loop passes checkLoop; the profile-world stop line reaches the row
  const lq = parseQueue(JSON.parse(readFileSync(H('queues/overwatch-loop2.json'), 'utf8')))[0];
  checkLoop((JSON.parse(readFileSync(H('repros.json'), 'utf8')) as any[]).find(r => r.id === lq.run.profile!.repro).loop);
  assert.equal(STOP_LINE.exec('12:00:00 repro x step reflect_call [fire off #20]: {}\n12:15:20 stopped at 20 events after 15.3 min (off 10, on 10; 20 firings, 5 cycles; rule 10 events per arm)\n')?.[1],
    'stopped at 20 events after 15.3 min (off 10, on 10; 20 firings, 5 cycles; rule 10 events per arm)');
  assert.equal(profileHead(1, false, 'stopped at 120 events after 5.0 min (off 60, on 60)', '16:57:39 FAIL: fixes counters: x=0 (want >=10)\n'), 'ran');
  assert.equal(profileHead(1, false, 'loop cap reached: 4 events after 20.1 min, rule not met', '16:57:39 FAIL: fixes counters: x=0\n'), 'FAIL');
  assert.equal(profileHead(1, false, null, ''), 'FAIL');
  assert.equal(profileHead(0, false, null, ''), 'PASS');
  assert.ok(STOP_LINE.test('12:22:00 loop cap reached: 4 events after 20.1 min, rule not met (off 2, on 2; 8 firings, 2 cycles; rule 10 events per arm)'));
  assert.equal(STOP_LINE.exec('12:00:00 stopped at 40 compares after 6.0 min (target 20)'), null); // --until-compares is not a loop line
  for (const q of ['rare-scenarios', 'rare-scenarios-2']) assert.ok(parseQueue(JSON.parse(readFileSync(H(`queues/${q}.json`), 'utf8'))).every(j => !j.run.profile?.repro || rids.has(j.run.profile.repro)), q);
  assert.deepEqual(delta({ a: 1, b: 2, s: 'x' }, { a: 4, b: 2, s: 'y' }), { a: 3 });

  const repro = '12:00:01 bp-route-async: route\n  fix under test: async plan\n12:00:02 step patches {}: ok\n12:10:00 stuck: none\n12:10:01 bp-route-async: PASS (expected: no stuck)';
  assert.deepEqual(verdicts(repro), ['bp-route-async: PASS (expected: no stuck)']);
  assert.deepEqual(verdicts('12:00:00 FAIL: game died at 11:59:00 (TS3W.exe process gone)\nlast crash report'), ['FAIL: game died at 11:59:00 (TS3W.exe process gone)']);
  const matrix = '12:00:00 == control: x\n12:01:00 control: PASS\n12:02:00 identical: FAIL\n    type 0x1: differs\n12:03:00 summary: 2 cases, 1 passed, 1 failed (identical)\n12:03:00 results: a, b';
  assert.equal(hangCaptureLine('12:00:00 hang capture: 1 sim stacks, top frame x\n12:01:00 hang capture: 5 sim stacks, top frame ts3native.asi+0x1 (5/5 same); 3 other thread stacks; managed top A.B; dump fake; C:\\p\\hang-1-*\n'),
    'hang capture: 5 sim stacks, top frame ts3native.asi+0x1 (5/5 same); 3 other thread stacks; managed top A.B');
  assert.equal(hangCaptureLine('no hang'), null);
  { // EA package-lock deadlock (docs/539 §13.8): one retry right after, the first attempt's row is N/A, a second or other hang fails
    const job = { id: 'bp-x', note: 'n', run: {} } as unknown as Job, hung = `FAIL: world load: nothing moved for 60 s (fail-fast guard); kill dump procdump 1700 MB: x.dmp; lock waits: 3 of 150 threads; deadlock cycle 1>2>1; ${EA_PACKAGE_LOCK}`;
    { // docs/370 §81.2 clouded sweep resume jobs
      const sj = { id: 'sv-sweep', run: { repro: 'clouded-sweep-sv' } } as Job, open = '{"t":"begin"}\n{"t":"start","hex":"A"}\n';
      const r1 = sweepResume(sj, open, ['sv-sweep'])!;
      assert.deepEqual([r1.id, r1.sweepResumeOf], ['sv-sweep-resume1', 'sv-sweep']);
      assert.equal(sweepResume(r1, open, ['sv-sweep', 'sv-sweep-resume1'])!.id, 'sv-sweep-resume2', 'a resume of a resume counts from the root');
      assert.equal(sweepResume(sj, open, ['sv-sweep', 'sv-sweep-resume1', 'sv-sweep-resume2', 'sv-sweep-resume3']), null, 'at most SWEEP_RESUMES');
      assert.equal(sweepResume(sj, open + '{"t":"end"}\n', ['sv-sweep']), null, 'a sweep that ended');
      assert.equal(sweepResume(sj, '', ['sv-sweep']), null, 'no progress');
      assert.equal(sweepResume({ ...sj, run: { profile: { minutes: 1 } } } as Job, open, []), null, 'only repro jobs');
    }
    const r = deadlockRetry(job, {}, hung, ['bp-x']);
    assert.equal(r?.id, 'bp-x-retry'); assert.equal(r?.retryOf, 'bp-x'); assert.match(r!.note!, new RegExp(`${DEADLOCK_RETRY.replace(/[().]/g, '\\$&')} in bp-x`));
    assert.equal(deadlockRetry(r!, {}, hung, ['bp-x', 'bp-x-retry']), null, 'the retry itself is not retried');
    { // fold groups: only a failure in a shared step runs again alone, in its own repro
      const f = { id: 'f', run: { repro: 'fold-f' }, soloRepro: 'f0', foldGroup: 'g1', rewindAt: 'Final' } as any, w = { ...f, rewindAt: undefined };
      const s = soloRetry(f, { pass: false }, ['f'])!;
      assert.deepEqual([s.id, s.run.repro, s.rewindAt, s.foldGroup, s.soloRepro, s.retryOf], ['f-solo', 'f0', undefined, undefined, undefined, 'f']);
      assert.equal(soloRetry(f, { pass: true }, ['f']), null); assert.equal(soloRetry(s, { pass: false }, ['f', 'f-solo']), null, 'once only');
      assert.equal(soloRetry(w, { pass: false }, ['f']), null, 'an in-world check fails its own job'); assert.equal(soloRetry(w, { pass: false, prefixFail: true }, ['f'])?.id, 'f-solo');
      assert.equal(soloRetry({ ...f, soloRepro: undefined }, { pass: false }, ['f']), null);
      assert.equal(soloRetry(f, { pass: false }, ['f', 'f-solo']), null, 'a job with soloRepro whose solo id already ran: once only');
    }
    assert.equal(deadlockRetry(job, {}, hung, ['bp-x', 'bp-x-retry']), null);
    assert.equal(deadlockRetry(job, {}, hung.replace(EA_PACKAGE_LOCK, 'no cycle'), []), null, 'any other hang fails');
    assert.equal(deadlockRetry(job, {}, hung.replace('world load: nothing moved', 'heartbeat frozen'), []), null, 'only the menu/load stall guard');
    assert.equal(deadlockRetry(job, { crashed: true }, hung, []), null);
    assert.equal(deadlockRetry(job, { timedOut: true }, hung, []), null);
    assert.ok(deadlockRetry(job, {}, hung.replace(EA_PACKAGE_LOCK, 'pkg-abba: [PkgLock] ABBA: tid 1'), []), 'the [PkgLock] detector label also retries');
    assert.equal(deadlockRetry({ ...job, expectHang: 'pkg-abba' } as Job, {}, hung, []), null, 'an expected hang is not retried');
    const eh = (log: string, tail = '', crashed = false) => { const r: any = { verdict: ['FAIL: agentArm pkg_abba_repro: nothing moved', 'note'], error: 'agentArm x', exitCode: 1, crashed }; expectedHang({ ...job, expectHang: 'pkg-abba' } as Job, r, log, tail); return r; };
    const caught = eh('12:00 FAIL: agentArm pkg_abba_repro: nothing moved for 60 s; pkg-abba: [PkgLock] ABBA: tid 4 holds O+0xC0');
    assert.deepEqual([caught.verdict[0], caught.error, caught.exitCode, caught.verdict.some(isFail)], ['PASS: expected hang caught: pkg-abba: [PkgLock] ABBA: tid 4 holds O+0xC0', null, 0, false]);
    assert.match(eh('', '[PkgLock] ABBA: tid 9 holds O+0xC0').verdict[0], /^PASS: expected hang caught: pkg-abba: \[PkgLock\] ABBA: tid 9/, 'from the native log tail');
    assert.match(eh('no label').verdict.at(-1), /^FAIL: expected hang pkg-abba not caught$/);
    assert.match(eh('pkg-abba: x', '', true).verdict.at(-1), /not caught \(the game crashed\)/);
    const plain: any = { verdict: ['FAIL: x'], error: null }; expectedHang(job, plain, 'pkg-abba: x', ''); assert.deepEqual(plain.verdict, ['FAIL: x'], 'no key: untouched');
    const row: any = { verdict: ['FAIL: world load: nothing moved', 'bp: FAIL'], error: 'world load: nothing moved', selfCheckFail: 'x', pass: false, exitCode: 1, crashed: false };
    neutralizeRetried(row, 'bp-x-retry'); neutralizeRetried(row, 'bp-x-retry'); // idempotent
    assert.deepEqual(row.verdict.slice(0, 2), ['N/A: retry: EA package-lock deadlock (docs/539 §13.8), rerun queued as bp-x-retry', 'first attempt (hung): FAIL: world load: nothing moved']);
    assert.equal(row.verdict.length, 5); assert.equal(row.error, null); assert.equal(row.retriedAs, 'bp-x-retry');
    assert.equal(isFail('SOFT IGNORED step 10 camera: FAIL: step failed'), false, 'soft ok step does not fail the job'); assert.equal(isFail('SOFT FAIL step 10 camera: FAIL: step failed'), true);
    const sr: any = { verdict: ['FAIL: x'], error: null, retryWhy: SOLO_RETRY }; neutralizeRetried(sr, 'f-solo'); assert.match(sr.verdict[0], /^N\/A: retry: failed in a step shared with other jobs, rerun queued as f-solo$/, 'retryWhy names the solo reason, not the deadlock');
    assert.equal(naRow(row), true, 'N/A, not a FAIL'); assert.equal(row.verdict.some(isFail), false);
  }
  assert.deepEqual(verdicts(matrix), ['control: PASS', 'identical: FAIL', 'summary: 2 cases, 1 passed, 1 failed (identical)']);
  // docs/236 #15: an early FAIL survives 10 later PASS lines; summary counts are not FAIL lines
  const many = ['12:00:00 FAIL: [vres] last snapshot / dump: x', ...Array.from({ length: 10 }, (_, i) => `12:00:0${i} c${i}: PASS`)].join('\n');
  assert.deepEqual(verdicts(many), ['FAIL: [vres] last snapshot / dump: x', ...Array.from({ length: 8 }, (_, i) => `c${i + 2}: PASS`)]);
  { const soft = 'SOFT FAIL step 2 x: 04:00:00 FAIL: boom', out = [soft, ...Array.from({ length: 9 }, (_, i) => `c${i}: PASS`)].join('\n');
    assert.equal(verdicts(out)[0], soft, 'an early soft FAIL stays in the row');
    const r: any = { pass: false, verdict: [soft] }; expectedFail({ expectFail: true }, r); assert.equal(r.verdict.at(-1), `(failed as expected) ${soft}`, 'no bare SOFT FAIL line in a PASS row'); }
  { const rs = [{ id: 'bad', steps: [{ cmd: 'c', mustMatch: '(' }] }, { id: 'ok', steps: [] }];
    for (const run of [{ repro: 'bad' }, { profile: { repro: 'bad' } }, { profile: { repros: ['ok', { id: 'bad' }] } }]) assert.match(namedRegexErrors([{ run }], rs)[0] ?? '', /^bad: c mustMatch: /);
    assert.deepEqual(namedRegexErrors([{ run: { repro: 'ok' } }], rs), [], 'only the named repros'); }
  assert.ok(isFail('identical: FAIL') && isFail('reload on: FAIL: x') && isFail('FAIL: x') && isFail('bp-x: UNKNOWN: sims_activity answered 1 times (expected: no stuck)'));
  assert.deepEqual(verdicts('12:00:00 bp-x: UNKNOWN: counters missing from /native: a (expected: b)'), ['bp-x: UNKNOWN: counters missing from /native: a (expected: b)']);
  assert.ok(!isFail('summary: 3 PASS, 0 FAIL') && !isFail('control: PASS') && !isFail('PASS: no FAIL lines'));
  { // bp-rel-reload-1111 04:24-04:30: PENDING from the matrix run, then PASS from both --reload-check runs = PASS
    const pend = '04:24:32 reload: PENDING (reload commands above)\n04:24:33 summary: 0 cases, 0 passed, 0 failed, pending: reload', pass = '04:30:34 reload: PASS';
    const first = silentFail(1, pend, false), ok = (side: string) => ({ side, code: 0, timedOut: false, out: pass });
    assert.deepEqual(first, ['reload: PENDING (reload commands above)', 'summary: 0 cases, 0 passed, 0 failed, pending: reload']);
    assert.deepEqual(reloadFinal(first, 1, [ok('on'), ok('off')]), { verdict: ['reload on: reload: PASS', 'reload off: reload: PASS'], exitCode: 0 });
    const still = reloadFinal(first, 1, [ok('on'), { side: 'off', code: 0, timedOut: false, out: '04:27:33 reload: PENDING (reload commands above)' }]);
    const onPend = reloadFinal(first, 1, [{ side: 'on', code: 0, timedOut: false, out: '09:56:31 reload: PENDING (reload commands above)\n09:56:31 summary: 0 cases, 0 passed, 0 failed, pending: reload' }, ok('off')]); // reload-1110e: ON prints PENDING, OFF the result
    assert.equal(onPend.exitCode, 0); assert.deepEqual(onPend.verdict, ['reload off: reload: PASS']);
    assert.equal(still.exitCode, 1); assert.ok(still.verdict.some(l => /^FAIL: reload off: no "reload: PASS" line, still PENDING/.test(l)));
    assert.equal(reloadFinal(first, 1, [ok('on')]).exitCode, 1);
    assert.deepEqual(skippedLoads(['on', 'off', 'held'], 'on'), ['FAIL: reload loads not run after the on load failed: off, held']);
    assert.deepEqual(skippedLoads(['on', 'off'], 'off'), []);
    assert.deepEqual(reloadLoad({ held: { load: 'a' } }, 'held'), { name: 'a' });
    assert.match((reloadLoad({}, 'held-check') as { hollow: string }).hollow, /^FAIL: hollow repro: reload held-check: /);
    assert.throws(() => reloadLoad({}, 'off'), /no off save/);
    { const d = mkdtempSync(join(tmpdir(), 'test-release-matrix-1231-')), src = join(d, 'ts3native.log');
      writeFileSync(src, 'ON load');
      assert.equal(keepLoadLog(src, join(d, 'job'), undefined), undefined, 'the first load has none before it');
      const kept = keepLoadLog(src, join(d, 'job'), 'on')!;
      writeFileSync(src, 'OFF load'); // the restart
      assert.ok(kept.endsWith('job-reload-on-ts3native.log'));
      assert.equal(readFileSync(kept, 'utf8'), 'ON load'); }
    assert.equal(reloadFinal(first, 1, [ok('on'), { side: 'off', code: 1, timedOut: false, out: '04:30:00 reload: FAIL' }]).exitCode, 1);
    assert.equal(reloadFinal([...first, 'identical: FAIL'], 1, [ok('on'), ok('off')]).exitCode, 1);
    // save-matrix.ts caseLines of a pending row with a failed check (exit 1): the later PASS does not hide it
    const onFail = { side: 'on', code: 1, timedOut: false, out: '09:56:31 reload: PENDING (reload commands above)\n09:56:31 FAIL: reload: clouded lot objects: missing Rock' };
    const hid = reloadFinal(first, 0, [onFail, ok('off')]);
    assert.equal(hid.exitCode, 1); assert.ok(hid.verdict.includes('reload on: FAIL: reload: clouded lot objects: missing Rock'));
    assert.equal(reloadFinal(first, 0, [{ ...onFail, code: 0 }, ok('off')]).exitCode, 1, 'the FAIL line alone fails');
    assert.equal(reloadFinal(first, 0, [{ ...onFail, out: '09:56:31 reload: PENDING' }, ok('off')]).exitCode, 1, 'the exit code alone fails');
    assert.equal(reloadFinal(first, 0, [ok('on'), { side: 'off', code: 1, timedOut: false, out: '04:30:00 reload: FAIL' }]).exitCode, 1, 'ON passes, OFF fails');
    const trip = verdicts('04:00:00 reload: PENDING (reload commands above; case travel)\n04:00:00 FAIL: travel: travel-home: x\n04:00:01 summary: 1 cases, 0 passed, 1 failed (travel)');
    assert.equal(reloadFinal(trip, 1, [ok('on'), ok('off')]).exitCode, 1, 'a failed trip check before the loads stays');
    assert.deepEqual(reloadFinal(verdicts('04:00:00 reload: PENDING (x; case travel)\n04:00:01 summary: 0 cases, 0 passed, 0 failed, pending: travel'), 0, [ok('on'), ok('off')]),
      { verdict: ['reload on: reload: PASS', 'reload off: reload: PASS'], exitCode: 0 });
  }
  assert.deepEqual(silentFail(1, matrix, false), verdicts(matrix));
  { // docs/236 Round 9: N/A rows (offer never appeared) are neither PASS nor FAIL
    const na = 'N/A: not triggered: no dialog matching "x" in 6 min (1 windows); the offer never appeared (Steam edition: never seen there); nothing accepted';
    assert.deepEqual(silentFail(1, `12:00:00 dialog_expect armed\n12:06:00 ${na}`, false), [na]);
    const r = { pass: false, crashed: false, timedOut: false, error: null, verdict: [na, 'N/A (vanilla): asi build check'] };
    assert.ok(naRow(r)); assert.ok(!naRow({ ...r, pass: true }) && !naRow({ ...r, crashed: true }) && !naRow({ ...r, verdict: [na, 'FAIL: x'] }) && !naRow({ ...r, verdict: ['N/A (vanilla): asi build check'] }));
    assert.equal(failStop({ id: 'm', stopQueueOnFail: true }, { pass: false, na: true, verdict: [na] }, false), '');
    assert.equal(failStop({ id: 'm', stopQueueOnFail: true }, { pass: false, relaunchedAs: 'm-kc', verdict: ['VOID: known cause x (y): run void, relaunched once as m-kc'] }, false), '', 'known-cause VOID row: its relaunch decides');
  }
  assert.deepEqual(silentFail(0, 'ok', false), []);
  assert.deepEqual(silentFail(1, '12:00:00 trip status: loaded true\n', false), ['FAIL: exit 1 with no verdict line (child stopped from outside or died before its summary); last output: 12:00:00 trip status: loaded true']);
  // profile-world.ts failed repro step: the reason reaches the job verdict (2026-10-19 bp-ab-wildflowertask)
  const reproFail = '12:00:00 repro wildflower-drain step wildflower_drain: {"id":29,"error":"Wildflower drain members not found","ok":false}\n12:00:00 FAIL: repro step wildflower_drain failed: Wildflower drain members not found\n12:00:01 cleanup wildflower_drain: ok\n';
  assert.deepEqual(silentFail(1, reproFail, false), ['FAIL: repro step wildflower_drain failed: Wildflower drain members not found']);
  { // a repro step answering N/A is an N/A row, not a FAIL (2026-11-16 bp-ilp-b87-off); stopQueueOnFail does not stop on it
    const naLine = '12:00:00 FAIL: repro step ilp_scavenger_check failed: N/A: none of 4 scavenger opportunities spawned anything (the world holds enough of every item)\n';
    const v = silentFail(1, naLine, false);
    assert.deepEqual(v, ['N/A: repro step ilp_scavenger_check: none of 4 scavenger opportunities spawned anything (the world holds enough of every item)']);
    assert.equal(profileHead(1, false, null, naLine), 'N/A');
    const row = { pass: false, crashed: false, timedOut: false, error: null, verdict: [`${profileHead(1, false, null, naLine)}: profile 10 min`, ...v] };
    assert.ok(naRow(row)); assert.equal(failStop({ id: 'x', stopQueueOnFail: true }, { ...row, na: true }, false), '');
    assert.equal(profileHead(1, false, null, naLine + '12:00:01 FAIL: fixes counters: x=0\n'), 'FAIL'); // a real FAIL beside it stays FAIL
    assert.equal(profileHead(1, false, null, reproFail), 'FAIL');
  }

  // child killed from outside (signal, or non-zero with no verdict line): reason logged, game closed; own FAIL line: left alone
  {
    let closes = 0; const logged: string[] = [];
    const close = async () => { closes++; }, lg = (s: string) => logged.push(s);
    assert.equal(await childLost('profile-world', { code: null, signal: 'SIGTERM', out: '12:00:00 profiler attached\n' }, close, lg), 'child profile-world exited (signal SIGTERM) without a result');
    assert.equal(await childLost('profile-world', { code: 1, signal: null, out: '' }, close, lg), 'child profile-world exited (code 1) without a result');
    assert.equal(closes, 2);
    assert.match(logged[0], /^child profile-world exited \(signal SIGTERM\) without a result; closing the game$/);
    assert.equal(await childLost('profile-world', { code: 1, signal: null, out: reproFail }, close, lg), '');
    assert.equal(await childLost('profile-world', { code: 0, signal: null, out: '' }, close, lg), '');
    assert.equal(closes, 2);
    // docs/236 #15: a PASS-like line on a non-zero exit is not the child's result
    assert.equal(await childLost('save-matrix', { code: 1, signal: null, out: '12:00:00 control: PASS\n12:00:01 summary: 1 cases\n' }, close, lg), 'child save-matrix exited (code 1) without a result');
    assert.equal(await childLost('save-matrix', { code: 1, signal: null, out: '12:00:00 identical: FAIL\n' }, close, lg), '');
    { // docs/236 Round 9 (Steam vh-move): a child that prints only an N/A line and exits 1 is an N/A row, not "FAIL in 7.6 min" via childLost
      const out = '12:07:30 N/A: not triggered: no dialog matching "x" in 6 min (1 windows); the offer never appeared; nothing accepted\n';
      const row = { pass: false, crashed: false, timedOut: false, error: (await childLost('vanilla-steps', { code: 1, signal: null, out }, close, lg)) || null, verdict: silentFail(1, out, false) };
      assert.equal(row.error, null); assert.ok(naRow(row)); assert.equal(failStop({ id: 'vh-move', stopQueueOnFail: true }, { ...row, na: naRow(row) }, false), '');
    }
    assert.equal(closes, 3);
    // restore EBUSY: close, retry; still busy: log and go on
    let tries = 0;
    const busyOnce = () => { if (tries++ === 0) throw Object.assign(new Error("EBUSY: resource busy or locked, copyfile 'a' -> 'ts3native.asi'"), { code: 'EBUSY' }); };
    assert.equal(await copyRetry(busyOnce, 'restore ts3native.asi', close, lg), true);
    assert.equal(closes, 4);
    assert.equal(await copyRetry(() => { throw new Error('EBUSY'); }, 'restore ts3native.asi', close, lg), false);
    assert.match(logged.at(-1)!, /failed again: Error: EBUSY; continuing$/);
  }

  assert.deepEqual(parseUsage('5h 45% (reset 12:00 PHT) | 7d 81% (reset 09:00 PHT) | read 3 min ago'), { h5: 45, d7: 81 });
  assert.deepEqual(parseUsage('5h - | 7d 12% | read 1 min ago'), { h5: null, d7: 12 });

  assert.equal(parseQueue([{ id: 'r', asi: 'tested', save: 'Baseline-IP', run: { routelock: { minutes: 10, speed: 'fast' } } }])[0].run.routelock!.minutes, 10);
  assert.throws(() => parseQueue([{ id: 'r', asi: 'tested', save: 'S', run: { routelock: { minutes: 0 } } }]), /routelock.minutes/);
  assert.throws(() => parseQueue([{ id: 'r', asi: 'tested', save: 'S', run: { routelock: { minutes: 1, speed: 'x3' } } }]), /routelock.speed/);
  { // worldimage: parsing, ini defaults, header summary
    const wj = (ini: object, run: object = { captures: 2 }) => parseQueue([{ id: 'w', asi: 'tested', save: 'Baseline-BP', ini, run: { worldimage: run } }])[0];
    const wi = jobIni(wj({ 'WorldImage.Enabled': 1, 'WorldImage.MaxCaptures': 2 }))!;
    assert.equal(wi['WorldImage.OutDir'], join(ROOT, 'game-copy', 'worldimage'));
    assert.match(String(wi['WorldImage.Helper']), /worldimage[\\/]out[\\/]worldimage\.exe$/);
    assert.equal(jobIni(wj({ 'WorldImage.Enabled': 1, 'WorldImage.OutDir': 'game-copy/wi2' }))!['WorldImage.OutDir'], join(ROOT, 'game-copy', 'wi2'));
    assert.throws(() => wj({ 'WorldImage.Enabled': 1, 'WorldImage.OutDir': 'probe-out/wi' }), /under game-copy/);
    const capJob = (f: string) => [{ id: 'c', asi: 'x', save: 'S', ini: { 'MonoJit.CaptureFile': f }, run: { soak: { minutes: 1 } } }];
    assert.equal(jobIni(parseQueue(capJob('probe-out/a.jitcap'))[0])!['MonoJit.CaptureFile'], join(ROOT, 'probe-out', 'a.jitcap'));
    assert.throws(() => parseQueue(capJob('C:\\temp\\a.jitcap')), /under probe-out/);
    assert.throws(() => wj({ 'WorldImage.Enabled': 1, 'WorldImage.OutDir': 'C:\\temp\\wi' }), /under game-copy/);
    assert.throws(() => wj({}), /WorldImage.Enabled=1/);
    assert.throws(() => wj({ 'WorldImage.Enabled': 1, 'WorldImage.MaxCaptures': 1 }), /MaxCaptures/);
    assert.throws(() => wj({ 'WorldImage.Enabled': 1 }, { captures: 0 }), /captures/);
    assert.deepEqual(jobIni({ id: 'x', asi: 'tested', run: { soak: { minutes: 1 } } }), { ...DOGFOOD?.ini, 'ProbeSnap.CallSites': 1, 'CrashReport.Enabled': 1, 'CrashForensics.Light': 1, 'Startup.DxDiagCache': 1, 'PkgLock.Mode': 1, 'PkgLock.Detect': 1 }); // docs/133 §7, docs/67 §18
    assert.equal(wi['CrashForensics.Light'], undefined, 'worldimage: no Light');
    assert.deepEqual(callSitesIni(wj({ 'WorldImage.Enabled': 1 })), {});
    const hd = wiHeader('worldimage 1\nthread 10 7ffd0000 a00000 9f0000 1 2 3 4 5 6 7 8 9 a\ntls 114c908 2 1 0\ntls 11f4160 5 0 0\nlock 11f43a8 ffffffff 0 0\nlock 11f4130 fffffffe 1 4242\nmodule 400000 e5a000 52dec247 TS3W.exe\nstats 900 2147483648 3 2500\n');
    assert.deepEqual([hd.done, hd.regions, hd.storedMB, hd.dumpMs, hd.threads, hd.modules, hd.tlsAllocated, hd.lockOwners], [false, 900, 2048, 2500, 1, 1, 1, ['11f4130:4242']]);
    assert.deepEqual([wiHeader('stats 1 0 0 5\nloose 1\n').done, wiHeader('loose 1\n').loose], [true, 1]);
  }
  assert.deepEqual(fixesApplied(['GoHome.Run: ok', 'Localization.LocalizeString: already compiled', 'AutShadow: game assemblies = accepted set 1',
    'AutLedger: ts3native Ledger=0 this load (off)', 'TooltipManager.Simulate at patch time: not started', 'Autonomy.CalculateScore: ok']),
    ['Localization.LocalizeString: already compiled', 'AutShadow: game assemblies = accepted set 1', 'AutLedger: ts3native Ledger=0 this load (off)']);
  assert.deepEqual(fixesApplied(null), []);
  assert.deepEqual(fixesApplied(['EnvListMemo: wrong hit lot 12 room 3 list Sims n 4', 'EnvListMemo: on', 'EnvListMemoX: wrong hit lot 1']),
    ['EnvListMemo: wrong hit lot 12 room 3 list Sims n 4']);
  assert.deepEqual(fixesApplied(['tuned: tuning-gated patches at app startup', 'tuned: kVenueMemo on: venue score hook patched']),
    ['tuned: tuning-gated patches at app startup', 'tuned: kVenueMemo on: venue score hook patched']);
  assert.deepEqual(tunedFails(['tuned: kVenueMemo on: venue score hook patched', 'tuned: kAutLive on: go-live B14 hook MISSING', 'GoHome.Run: ok']),
    ['ts3fixes tuning-gated patch missing: kAutLive on: go-live B14 hook MISSING (docs/124 §17.8)']);
  assert.deepEqual(tunedFails(undefined), []);
  // the 2026-12-08 apply-tuning-gate moves (tools/apply-tuning-gate.ts): their line shapes, patched and MISSING
  assert.deepEqual(tunedFails([
    'tuned: kCloudedMapTags on: save hook + map tag getters patched',
    'tuned: kCloudedRhAway on: 4 query sites + Career.FindClosestCareerLocation MISSING',
    'tuned: kCloudedStableIds on: SimDescription.Find / urnstone lookups / Genealogy.PurgeDistantGenealogyRelations patched',
    'tuned: kCloudedVenueRouteHook on: Lot.PlanToLot / PlanToLotEx / LotManager.GetFarthestLot MISSING',
    'tuned: kCloudedRhqLength on: 3 Length-only query sites patched',
    'tuned: kHitchCauseHooks on: Overwatch ResetTask.OnPerform timing MISSING',
    'tuned: kSwapInvokeDiag on: MonoMethod.Invoke MISSING (refused)',
  ]), [
    'ts3fixes tuning-gated patch missing: kCloudedRhAway on: 4 query sites + Career.FindClosestCareerLocation MISSING (docs/124 §17.8)',
    'ts3fixes tuning-gated patch missing: kCloudedVenueRouteHook on: Lot.PlanToLot / PlanToLotEx / LotManager.GetFarthestLot MISSING (docs/124 §17.8)',
    'ts3fixes tuning-gated patch missing: kHitchCauseHooks on: Overwatch ResetTask.OnPerform timing MISSING (docs/124 §17.8)',
  ]);  // a line that does not end in MISSING is not a missing patch
  {  // shadowFails: only shadow jobs, zero cuts/entries and session-off lines fail
    const on = { 'AutShadow.Enabled': 1 }, good = { autshadow: { cuts: 40, entries: 900 } };
    assert.deepEqual(shadowFails(on, 'autshadow', { autshadow: { cuts: 0 } }, good, ['AutShadow: game assemblies = accepted set 1']), []);
    assert.deepEqual(shadowFails({}, 'autshadow', {}, {}, []), []);
    assert.deepEqual(shadowFails(on, 'autledger', {}, {}, []), []);
    assert.deepEqual(shadowFails(on, 'x,autshadow', { autshadow: { cuts: 0 } }, { autshadow: { cuts: 0, entries: 0 } }, ['AutShadow: off for the session: L3 klass self-check failed']),
      ['[AutShadow] no data: cuts 0, entries 0', 'AutShadow: off for the session: L3 klass self-check failed']);
    assert.deepEqual(shadowFails(on, 'autshadow', { autshadow: { cuts: 5 } }, { autshadow: { cuts: 5, entries: 10 } }, []), ['[AutShadow] no data: cuts 0, entries 10']);
    // Mode R: mono-cost4 ip-autshadow-r (a5 953, worker 13485 us over 953 runs, reference 2208084 us) fails twice
    const r1 = { ...on, 'AutShadow.Mode': 1 }, z = { before: 0, after: 0 };
    const ip4 = { autshadow: { cuts: 953, entries: 1024, refRuns: 953, refUs: 2_208_084, workRuns: 953, workUs: 13_485, overrun: 953, overrunIdle: 953 } };
    const f4 = shadowFails(r1, 'autshadow', {}, ip4, [], { autshadow_a0: z, autshadow_a1: z, autshadow_a2: z, autshadow_a3: z, autshadow_a5: { before: 0, after: 953 } });
    assert.equal(f4.length, 2); assert.match(f4[0], /Mode R void: 0 compared pairs .*a5 953/); assert.match(f4[1], /worker 14\.2 us per run \(953 runs\) < 50 us/);
    assert.match(shadowFails(r1, 'autshadow', {}, ip4, [])[0], /no autshadow_a0\.\.a3 counters/);
    const okR = { autshadow: { ...ip4.autshadow, workUs: 953 * 2000, overrun: 3 } };
    assert.deepEqual(shadowFails(r1, 'autshadow', {}, okR, [], { autshadow_a0: { before: 0, after: 4000 }, autshadow_a3: z }), []);
    assert.deepEqual(shadowFails(on, 'autshadow', {}, ip4, []), []);  // Mode 0: no compare rule
    assert.deepEqual(shadowFails(r1, 'autshadow', {}, okR, [], { autshadow_a0: { before: 0, after: 4000 }, autshadow_a1: { before: 2, after: 5 }, autshadow_a3: { before: 0, after: 1 } }),
      ['[AutShadow] Mode R mismatch: A1 3, A3 1 (must be 0)']);
  }
  assert.equal(g11Gate('Baseline-IP', 31.2), 'G11 go (IP needs >= 30 ms/s)');
  assert.equal(g11Gate('Baseline-IP.sims3', 29), 'G11 stop (IP needs >= 30 ms/s)');
  assert.equal(g11Gate('Baseline-BP', 15), 'G11 go (BP needs >= 15 ms/s)');
  assert.equal(g11Gate('Baseline-SV', 50), 'G11 no threshold for this world');
  assert.equal(g11Gate('Baseline-BP', null), 'G11 no estimate');
  assert.deepEqual(routelockSummary({ since: 600, g11: { movableMsPerSec: 3, series: { movableMs: [1] } } }), { since: 600, g11: { movableMsPerSec: 3 } });
  assert.deepEqual(routelockSummary({ since: 1, g11: null }), { since: 1, g11: null });
  assert.equal(routelockSummary(null), null);

  // KILLED: the guard's own taskkill + the xcpt EA wrote 1 s later (sv-gcgate-ab 2026-11-19: kill 23:16:32, report 23:16:33.785)
  const k0 = Date.parse('2026-11-19T23:16:32.600Z'), why = 'self check: ts3native hook failed, run void (FAIL door memo x: a memo answer differed from the live ask in mode 1: DoorMemoX off for this session) for ~60 s (fail-fast guard)';
  assert.equal(killedByHarness({ at: k0, why }, Date.parse('2026-11-19T23:16:33.785Z')), why); // 1 s after our kill
  assert.equal(killedByHarness({ at: k0, why }, 0), why); // no report: game gone by our kill
  assert.equal(killedByHarness({ at: k0, why }, k0 + 30000), ''); // 30 s later: a crash of its own
  assert.equal(killedByHarness({ at: k0, why }, k0 - 20000), ''); // report before our kill: it crashed first
  assert.equal(killedByHarness(null, k0), ''); // no kill of ours: CRASH stays
  assert.equal(crashStop(false, 3, true), '');
  assert.equal(crashStop(true, 0, false), '');
  assert.equal(crashStop(true, 1, false), 'same job crashed twice');
  assert.equal(crashStop(true, 0, true), 'two jobs in a row crashed');
  assert.equal(crashStop(true, 1, true, true), ''); // crashHunt: crashes never stop the queue
  { // loadCrashError: real crash-ledger triage lines (2026-10-22 xcpt, 2026-11-07 no-report exit code); non-matching: no crash text, other errors
    const xc = '\nxcpt LAPTOP-M15 26-10-22 09.11.05.txt\n  2026-10-22T01:11:05.000Z  ACCESS_VIOLATION reading from address 0x00000010 (Unmappable address)  at 0x0084eac3 in TS3W.exe  stack: TS3W.exe, MSVCR80.dll, ntdll.dll\n  pid 1';
    assert.equal(loadCrashError('cycle.ts --save exit 1', xc), 'crashed during load (code ACCESS_VIOLATION at 0x0084eac3 in TS3W.exe); cycle.ts --save exit 1');
    assert.equal(loadCrashError('reload: cycle.ts --save exit 1', '  2026-11-20T11:58:00.000Z  ACCESS_VIOLATION reading from address 0x00000010  at 0x00d71e7d in TS3W.exe+0x971e7d  stack: TS3W.exe'),
      'crashed during load (code ACCESS_VIOLATION at 0x00d71e7d in TS3W.exe+0x971e7d); reload: cycle.ts --save exit 1');
    assert.equal(loadCrashError('cycle.ts --save exit 1', 'no crash report of this run written since 2026-11-07T10:54:18.502Z with pid 43144; game exit code 0xC0000409 (fast fail)'),
      'crashed during load (code 0xC0000409 (fast fail)); cycle.ts --save exit 1');
    assert.equal(loadCrashError('cycle.ts --save exit 1', 'no crash report of this run written since 2026-11-09T04:18:52.078Z with pid 50132'), 'crashed during load (code unknown); cycle.ts --save exit 1');
    assert.equal(loadCrashError('agentArm x: nothing moved', xc), 'agentArm x: nothing moved');
    assert.equal(loadCrashError(null, xc), null);
  }
  assert.equal(parseQueue({ crashHunt: true, jobs: [{ id: 's', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] })[0].crashHunt, true);
  assert.throws(() => parseQueue([{ id: 's', asi: 'x', save: 'S', crashHunt: 1, run: { soak: { minutes: 1 } } }]), /crashHunt must be true or false/);
  // stopQueueOnFail / --stop-on-fail (2026-10-31): queue-level default, type check, STOP reason names the job
  assert.equal(parseQueue({ stopQueueOnFail: true, jobs: [{ id: 's', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] })[0].stopQueueOnFail, true);
  assert.equal(parseQueue({ stopQueueOnFail: true, jobs: [{ id: 's', asi: 'x', save: 'S', stopQueueOnFail: false, run: { soak: { minutes: 1 } } }] })[0].stopQueueOnFail, false);
  assert.throws(() => parseQueue([{ id: 's', asi: 'x', save: 'S', stopQueueOnFail: 'yes', run: { soak: { minutes: 1 } } }]), /stopQueueOnFail must be true or false/);
  assert.equal(failStop({ id: 'a', stopQueueOnFail: true }, { pass: true }, false), '');
  // docs/410 §3: independentJobs drops the queue-level stopQueueOnFail default, keeps a job's own gate, refuses the contradiction
  assert.equal(parseQueue({ independentJobs: true, jobs: [{ id: 's', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] })[0].stopQueueOnFail, undefined);
  assert.equal(parseQueue({ independentJobs: true, stopQueueOnFail: false, jobs: [{ id: 's', asi: 'x', save: 'S', stopQueueOnFail: true, run: { soak: { minutes: 1 } } }] })[0].stopQueueOnFail, true, 'a smoke gate of its own stays');
  assert.equal(failStop(parseQueue({ independentJobs: true, jobs: [{ id: 's', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] })[0], { pass: false, verdict: ['FAIL: x'] }, false), '', 'a FAIL goes on');
  assert.throws(() => parseQueue({ independentJobs: true, stopQueueOnFail: true, jobs: [{ id: 's', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] }), /contradict/);
  assert.throws(() => parseQueue({ independentJobs: 'yes', jobs: [{ id: 's', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] }), /independentJobs must be true or false/);
  assert.equal(independentJobs([{ id: 's' }]), false); assert.equal(independentJobs({ jobs: [] }), false);
  assert.equal(failStop({ id: 'a' }, { pass: false, verdict: ['FAIL: x'] }, false), '');
  assert.equal(failStop({ id: 'a', stopQueueOnFail: true }, { pass: false, rerun: 'a-rerun' }, false), '');
  assert.equal(failStop({ id: 'a', stopQueueOnFail: true }, { pass: false, verdict: ['note', 'FAIL: x'] }, false), 'a failed (stopQueueOnFail): FAIL: x');
  // 2026-11-16 bp-rmr-snapback: the STOP line kept only the reasonless profile head line
  assert.equal(failStop({ id: 'a', stopQueueOnFail: true }, { pass: false, verdict: ['FAIL: profile 16 min, seed 1 (rng-compare.ts)', 'FAIL: repro step s failed: why', 'PASS: 0 new script errors'] }, false), 'a failed (stopQueueOnFail): FAIL: profile 16 min, seed 1 (rng-compare.ts) | FAIL: repro step s failed: why');
  assert.equal(failStop({ id: 'a' }, { pass: false, error: 'early gate: w (c=0)', verdict: [] }, true), 'a failed (stopQueueOnFail): early gate: w (c=0)');
  // needs (precheck.ts, docs/400): parsed at load (--dry-run too); HOLLOW-PRE rows never stop the queue (failStop), an ordinary FAIL still does
  { const nj = (needs: unknown) => parseQueue([{ id: 'n', asi: 'x', save: 'S', needs, run: { repro: 'clouded-sweep-sv' } }]);
    assert.deepEqual(nj(['wbData', 'deferrableHomes>=2'])[0].needs, ['wbData', 'deferrableHomes>=2']);
    assert.throws(() => nj([]), /needs must be a non-empty list/); assert.throws(() => nj(['nope']), /need nope: unknown/); assert.throws(() => nj('wbData'), /needs/); assert.throws(() => nj(['wbData>1']), /need/);
    const pre = { pass: false, verdict: ['FAIL: HOLLOW-PRE deferrableHomes>=1: got 0 (x); child stopped'] }, plain = { pass: false, verdict: ['FAIL: lot 0x1 census differs'] };
    assert.equal(failStop({ id: 'n', stopQueueOnFail: true }, pre, false), '', 'HOLLOW-PRE: the queue goes on');
    assert.match(failStop({ id: 'n', stopQueueOnFail: true }, plain, false), /^n failed [(]stopQueueOnFail[)]/, 'mutation check: a plain FAIL still stops'); }
  // earlyGates (2026-10-31): parse rules, absolute values, fixes: + sums, missing counters, skipped rounds
  const eg = (g: object) => [{ id: 'g', asi: 'x', save: 'S', earlyGates: [g], run: { profile: { minutes: 5 } } }];
  const g1 = { afterSec: 150, counter: 'fixes:autshadow_gm6_faults', op: '==', value: 0, why: 'G-M6 guard faults' };
  assert.equal(parseQueue(eg(g1))[0].earlyGates!.length, 1);
  assert.throws(() => parseQueue(eg({ ...g1, op: '=>' })), /earlyGates/);
  assert.throws(() => parseQueue(eg({ ...g1, why: '' })), /earlyGates/);
  assert.throws(() => parseQueue(eg({ ...g1, counter: 'a b' })), /earlyGates/);
  assert.throws(() => parseQueue(eg({ ...g1, afterSec: 300 })), /never run: the profile ends at 300 s/);
  assert.throws(() => parseQueue([{ id: 'g', asi: 'x', save: 'S', earlyGates: [g1], run: { soak: { minutes: 1 } } }]), /needs run.profile/);
  const gates: EarlyGate[] = [g1, { afterSec: 150, counter: 'autshadow.req', op: '>', value: 0, why: 'worker never posted' },
    { afterSec: 300, counter: 'fixes:autshadow_a0+fixes:autshadow_a1+fixes:autshadow_a2+fixes:autshadow_a3', op: '>', value: 0, why: 'no compared pairs' }];
  const nat = (req: number) => ({ autshadow: { req, rainArm: 0 } }), gfx = (a0: number, f = 0) => ({ autshadow_gm6_faults: f, autshadow_a0: a0, autshadow_a1: 0, autshadow_a2: 0, autshadow_a3: 0 });
  assert.equal(gateFail(gates, 100, nat(0), gfx(0, 3)), ''); // nothing due yet
  assert.equal(gateFail(gates, 160, nat(5), gfx(0, 3)), 'early gate: G-M6 guard faults (fixes:autshadow_gm6_faults=3) [want ==0 from 150 s]');
  assert.equal(gateFail(gates, 160, nat(0), gfx(0)), 'early gate: worker never posted (autshadow.req=0) [want >0 from 150 s]');
  assert.equal(gateFail(gates, 160, nat(5), gfx(0)), ''); // pairs not due until 300 s
  assert.match(gateFail(gates, 310, nat(5), gfx(0)), /^early gate: no compared pairs \(fixes:autshadow_a0\+.*=0\)/); // the void rain-h11 shape
  assert.equal(gateFail(gates, 310, nat(5), gfx(7)), '');
  assert.equal(gateFail(gates, 310, null, null), ''); // probe/agent did not answer: skip the round (the game guard covers a dead probe)
  assert.equal(gateFail(gates, 160, nat(5), {}), 'early gate: G-M6 guard faults (fixes:autshadow_gm6_faults missing)'); // old package / wrong name
  assert.equal(gateFail([{ afterSec: 1, counter: 'p.1', op: '>=', value: 2, why: 'arr' }], 5, { p: [0, 2] }, null), '');
  // report (2026-11-02): a FAIL line carries the non-zero counters of the listed prefixes from the same poll; a pass stays ''
  const eligGate: EarlyGate[] = [{ afterSec: 60, counter: 'rm2Elig', op: '>', value: 0, why: 'no eligible decision' }];
  const rmNat = { rm2Elig: 0, rm2Why_3: 12, rm2Why_6: 9560, rm2Why_7: 0, rm2QuatBad: 284640, rm2RouteRecs: 284640, rm2CamIc_1: 2, rm2Coarse: 4 };
  const rep = ['rm2Why_', 'rm2CamIc_', 'rm2Quat'];
  assert.equal(gateFail(eligGate, 70, rmNat, null, rep), 'early gate: no eligible decision (rm2Elig=0) [want >0 from 60 s]; rm2Why_3=12 rm2Why_6=9560 rm2QuatBad=284640 rm2CamIc_1=2');
  assert.equal(gateFail(eligGate, 70, { ...rmNat, rm2Elig: 3 }, null, rep), '');
  assert.equal(gateFail(eligGate, 70, rmNat, null), 'early gate: no eligible decision (rm2Elig=0) [want >0 from 60 s]');
  assert.throws(() => parseQueue([{ ...eg(g1)[0], report: [] }]), /report must be/);
  assert.throws(() => parseQueue([{ id: 'g', asi: 'x', save: 'S', report: ['rm2Why_'], run: { profile: { minutes: 5 } } }]), /report must be/);
  assert.deepEqual(parseQueue([{ ...eg(g1)[0], report: ['rm2Why_'] }])[0].report, ['rm2Why_']);

  // content stash round trip on a temp Mods tree
  const tmp = mkdtempSync(join(tmpdir(), 'queue-content-')), mods = join(tmp, 'Mods'), stash = join(tmp, 'stash');
  const sets = [{ include: ['Packages/CC', 'Overrides/Body'], exclude: ['Packages/CC/Scripts'] }, { include: ['Packages/Store'], exclude: [] }];
  const mk = (rel: string) => { mkdirSync(dirname(join(mods, rel)), { recursive: true }); writeFileSync(join(mods, rel), rel); };
  const all = ['Packages/CC/a.package', 'Packages/CC/sub/b.package', 'Packages/CC/readme.txt', 'Packages/CC/Scripts/s.package', 'Packages/CC/ts3agent.package',
    'Packages/CC/fix.package', 'Overrides/Body/c.package', 'Packages/Store/d.package', 'Packages/ts3fixes.package', 'Packages/root.package'];
  all.forEach(mk);
  const moved = ['Overrides/Body/c.package', 'Packages/CC/a.package', 'Packages/CC/sub/b.package', 'Packages/Store/d.package'];
  const files = contentFiles(mods, sets, new Set([normalize(join(mods, 'Packages/CC/fix.package')).toLowerCase()]));
  assert.deepEqual(files, moved);
  assert.deepEqual(contentFiles(mods, []), []);
  assert.deepEqual(contentFiles(mods, [{ include: ['Packages'], exclude: [], match: 'root' }]), ['Packages/root.package']);
  assert.equal(contentSets('no-randomizer')[0].match, 'TheRandomizer');
  assert.deepEqual(contentSets('no-cc-nraas').slice(1).map(s => s.match), ['NRaas_ErrorTrap', 'NRaas_Overwatch']);
  for (const r of ['Packages/NRaas_ErrorTrap.package', 'Packages/NRaas_Overwatch.package', 'Packages/NRaas_StoryProgression.package']) mk(r);
  assert.deepEqual(contentFiles(mods, contentSets('no-cc-nraas').slice(1)), ['Packages/NRaas_ErrorTrap.package', 'Packages/NRaas_Overwatch.package'], 'only ErrorTrap + Overwatch, not StoryProgression');
  stashContent(mods, stash, files, { job: 't' });
  assert.ok(moved.every(r => !existsSync(join(mods, r)) && existsSync(join(stash, r))), 'moved to the stash');
  assert.ok(all.filter(r => !moved.includes(r)).every(r => existsSync(join(mods, r))), 'the rest stays');
  assert.deepEqual(JSON.parse(readFileSync(manifestOf(stash), 'utf8')).files, moved);
  assert.throws(() => stashContent(mods, stash, []), /manifest exists/);
  writeFileSync(join(stash, 'Overrides/Body/C.PACKAGE.tmp'), 'scanner'); // a scanner's leftover is not content
  assert.deepEqual(restoreContent(stash), { restored: 4, problems: [] });
  assert.ok(all.every(r => readFileSync(join(mods, r), 'utf8') === r) && !existsSync(stash), 'all back, stash gone');
  // interrupted: manifest written, only one file moved; a file present in both places is never overwritten
  mkdirSync(stash, { recursive: true });
  writeFileSync(manifestOf(stash), JSON.stringify({ mods, files: moved }));
  move(join(mods, moved[0]), join(stash, moved[0]));
  mkdirSync(dirname(join(stash, moved[1])), { recursive: true });
  writeFileSync(join(stash, moved[1]), 'other');
  const r2 = restoreContent(stash);
  assert.equal(r2.restored, 1);
  assert.match(r2.problems.join(), /stash copy kept: Packages\/CC\/a\.package/);
  assert.ok(existsSync(join(mods, moved[0])) && readFileSync(join(mods, moved[1]), 'utf8') === moved[1] && existsSync(manifestOf(stash)), 'kept for a human');
  // docs/236 #16 read-back: a manifest file in neither place is lost (stash kept, job fails); readBack compares bytes
  {
    const st2 = join(tmp, 'stash-lost'), m2 = join(tmp, 'Mods-lost');
    mkdirSync(join(st2, 'Packages'), { recursive: true }); writeFileSync(join(st2, 'Packages', 'x.package'), 'x');
    writeFileSync(manifestOf(st2), JSON.stringify({ mods: m2, files: ['Packages/x.package', 'Packages/gone.package'] }));
    const r3 = restoreContent(st2);
    assert.equal(r3.restored, 1);
    assert.deepEqual(r3.problems, ['read-back: 1 manifest files in neither Mods nor the stash: Packages/gone.package']);
    assert.ok(existsSync(manifestOf(st2)), 'stash kept for a human');
    writeFileSync(join(tmp, 'rb.ini'), 'a=1\r\n');
    assert.equal(readBack(join(tmp, 'rb.ini'), 'a=1\r\n'), '');
    assert.equal(readBack(join(tmp, 'rb.ini'), Buffer.from('a=1\r\n')), '');
    assert.match(readBack(join(tmp, 'rb.ini'), 'a=2\r\n'), /^read-back mismatch: /);
    assert.match(readBack(join(tmp, 'no.ini'), 'a'), /^read-back failed: .*no\.ini/);
  }
  // ccSet: set dir -> Mods/Packages/cc-synth and back with the same manifest pair (moves, the set's manifest.json stays put)
  const set = join(tmp, 'cc-1k'), ccd = join(tmp, 'Mods2', 'Packages', 'cc-synth');
  mkdirSync(set, { recursive: true }); for (const f of ['ccgen-1-object-00000.package', 'ccgen-1-cas-00001.package', 'manifest.json']) writeFileSync(join(set, f), f);
  assert.deepEqual(ccSetFiles(set), ['ccgen-1-cas-00001.package', 'ccgen-1-object-00000.package']);
  stashContent(set, ccd, ccSetFiles(set), { ccSet: 'game-copy/cc-synth/cc-1k' });
  assert.ok(existsSync(join(ccd, 'ccgen-1-cas-00001.package')) && !existsSync(join(set, 'ccgen-1-cas-00001.package')) && existsSync(join(set, 'manifest.json')), 'moved, not copied');
  assert.deepEqual(restoreContent(ccd), { restored: 2, problems: [] });
  assert.ok(!existsSync(ccd) && ccSetFiles(set).length === 2, 'back in the set, Mods/Packages/cc-synth gone');
  assert.throws(() => parseQueue([{ id: 'c', asi: 'x', save: 'S', ccSet: '../x', run: { soak: { minutes: 1 } } }]), /ccSet must be/);
  assert.equal(parseQueue([{ id: 'c', asi: 'x', save: 'S', ccSet: 'game-copy/cc-synth/smoke-12', run: { soak: { minutes: 1 } } }])[0].ccSet, 'game-copy/cc-synth/smoke-12');
  // several sets: one manifest, files under <set>/ in Mods/Packages/cc-synth, all back after
  const set2 = join(tmp, 'game-copy', 'cc-synth', 'b2'), set1 = join(tmp, 'game-copy', 'cc-synth', 'a1');
  for (const [d, f] of [[set1, 'ccgen-1-object-00000.package'], [set2, 'ccgen-1-wall-00000.package']]) { mkdirSync(d, { recursive: true }); writeFileSync(join(d, f), f); }
  const pl = ccPlan(['game-copy/cc-synth/a1', 'game-copy/cc-synth/b2'], tmp);
  assert.deepEqual(pl.files, ['a1/ccgen-1-object-00000.package', 'b2/ccgen-1-wall-00000.package']);
  stashContent(pl.dir, ccd, pl.files, {});
  assert.ok(existsSync(join(ccd, 'b2', 'ccgen-1-wall-00000.package')) && !existsSync(join(set2, 'ccgen-1-wall-00000.package')), 'moved under <set>/');
  assert.deepEqual(restoreContent(ccd), { restored: 2, problems: [] });
  assert.ok(!existsSync(ccd) && existsSync(join(set1, 'ccgen-1-object-00000.package')), 'both sets back');
  assert.throws(() => parseQueue([{ id: 'c', asi: 'x', save: 'S', ccSet: ['game-copy/cc-synth/a', 'game-copy/cc-synth/../a'], run: { soak: { minutes: 1 } } }]), /ccSet must be/);
  assert.throws(() => parseQueue([{ id: 'c', asi: 'x', save: 'S', ccLots: 'x/lots', run: { soak: { minutes: 1 } } }]), /ccLots must be/);
  // modSet: same move pair into Mods/Packages/mod-set; set.json stays in the set; a killed run's manifest restores it
  { const st = join(tmp, 'inuse'); mkdirSync(st, { recursive: true }); assert.equal(setInUse('game-copy/mod-sets/x', st), 0, 'no manifest');
    writeFileSync(join(st, 'manifest.json'), JSON.stringify({ queue: 'q', modSet: 'game-copy/mod-sets/x', files: ['atlas.package'] })); assert.equal(setInUse('game-copy/mod-sets/x', st), 1, 'set in use by a running job');
    assert.equal(setInUse('game-copy/mod-sets/y', st), 0, 'another set'); rmSync(st, { recursive: true }); }
  for (const bad of ['../x', 'game-copy/cc-synth/a', 'game-copy/mod-sets/a/b', ['game-copy/mod-sets/a']]) assert.throws(() => parseQueue([{ id: 'm', asi: 'x', save: 'S', modSet: bad, run: { soak: { minutes: 1 } } }]), /modSet must be/);
  { const as = { world: 'game-copy/worlds/p0/B.world', sha256: 'a'.repeat(64), set: 'PondSet', sea: 5, stage: 'game-copy/worlds/p0/sets/PondSet' };
    assert.deepEqual(parseQueue([{ id: 'a', asi: 'x', save: 'S', atlasSet: as, run: { soak: { minutes: 1 } } }])[0].atlasSet, as, 'atlasSet parses');
    assert.throws(() => parseQueue([{ id: 'a', asi: 'x', save: 'S', atlasSet: { ...as, set: 'a_b' }, run: { soak: { minutes: 1 } } }]), /atlasSet.set/); }
  assert.equal(parseQueue([{ id: 'm', asi: 'x', save: 'S', modSet: 'game-copy/mod-sets/many-mods-s', run: { soak: { minutes: 1 } } }])[0].modSet, 'game-copy/mod-sets/many-mods-s');
  const mset = join(tmp, 'game-copy', 'mod-sets', 'mm'), mdir = join(tmp, 'Mods3', 'Packages', 'mod-set');
  mkdirSync(mset, { recursive: true }); for (const f of ['NRaas_StoryProgression.package', 'Buzz_MoarInteractions.package', 'set.json']) writeFileSync(join(mset, f), f);
  const mp = ccPlan('game-copy/mod-sets/mm', tmp);
  assert.deepEqual(mp.files, ['Buzz_MoarInteractions.package', 'NRaas_StoryProgression.package']);
  mkdirSync(join(tmp, 'Mods3', 'Packages'), { recursive: true }); writeFileSync(join(tmp, 'Mods3', 'Packages', 'NRaas_StoryProgression.package'), 'own');
  assert.deepEqual(modClash(join(tmp, 'Mods3', 'Packages'), mp.files, mdir), ['NRaas_StoryProgression.package'], 'a second copy of a mod is caught');
  rmSync(join(tmp, 'Mods3', 'Packages', 'NRaas_StoryProgression.package'));
  stashContent(mp.dir, mdir, mp.files, { modSet: 'game-copy/mod-sets/mm' });
  assert.deepEqual(modClash(join(tmp, 'Mods3', 'Packages'), mp.files, mdir), [], 'the installed set itself is no clash');
  assert.ok(existsSync(join(mdir, 'Buzz_MoarInteractions.package')) && existsSync(join(mset, 'set.json')) && !existsSync(join(mset, 'Buzz_MoarInteractions.package')), 'moved, set.json kept');
  assert.deepEqual(restoreContent(mdir), { restored: 2, problems: [] });
  assert.ok(!existsSync(mdir) && ccSetFiles(mset).length === 2, 'back in the set, Mods/Packages/mod-set gone');
  // clearUserDirs: files of the named dir go, a sibling dir and a subfolder stay, bad paths are refused
  const ud = join(tmp, 'user'); mkdirSync(join(ud, 'ts3native/lw/clouded/skip/sub'), { recursive: true }); mkdirSync(join(ud, 'ts3native/lw/other'), { recursive: true });
  writeFileSync(join(ud, 'ts3native/lw/clouded/skip/a.world.txt'), 'x'); writeFileSync(join(ud, 'ts3native/lw/other/keep.txt'), 'x');
  assert.equal(clearUserDirs(['ts3native/lw/clouded/skip', 'ts3native/lw/none'], ud), 1);
  assert.ok(!existsSync(join(ud, 'ts3native/lw/clouded/skip/a.world.txt')) && existsSync(join(ud, 'ts3native/lw/other/keep.txt')) && existsSync(join(ud, 'ts3native/lw/clouded/skip/sub')));
  // --rerun (docs/270 §51): N copies, unique ids, gates off, the rest equal (so they share one rewind group and snapshot)
  const rr = rerunJobs([{ id: 'a', save: 'menu', run: { repro: 'r' } } as any, { id: 'b', save: 'menu', run: { repro: 'q' }, stopQueueOnFail: true, rewindRequire: 'snapshot', rewindAt: 'S2' } as any], 'b', 3);
  assert.deepEqual(rr.map(j => [j.id, j.stopQueueOnFail, j.rewindRequire, j.rewindAt, j.run.repro]), [1, 2, 3].map(i => [`b-rr${i}`, undefined, undefined, 'S2', 'q']), 'mutation: copies keep rewindAt and the repro');
  // keepUserDirs / putBackUserDirs (docs/270 §42): after the snapshot a job adds, changes and removes skip files; the put-back restores the snapshot's set
  const sk = join(ud, 'ts3native/lw/clouded/skip'), kept = join(tmp, 'rw-user');
  writeFileSync(join(sk, 'a.txt'), 'born'); writeFileSync(join(sk, 'b.txt'), 'b');
  assert.equal(keepUserDirs(['ts3native/lw/clouded/skip'], kept, ud), 2);
  writeFileSync(join(sk, 'a.txt'), 'recloud changed'); rmSync(join(sk, 'b.txt')); writeFileSync(join(sk, 'c.txt'), 'new');
  assert.equal(putBackUserDirs(['ts3native/lw/clouded/skip'], kept, ud), 2);
  assert.deepEqual(readdirSync(sk, { withFileTypes: true }).filter(e => e.isFile()).map(e => `${e.name}=${readFileSync(join(sk, e.name), 'utf8')}`).sort(), ['a.txt=born', 'b.txt=b'], 'mutation: changed/removed/added files all back to the snapshot');
  assert.ok(existsSync(join(sk, 'sub')), 'subfolder untouched');
  assert.throws(() => putBackUserDirs(['ts3native/lw/clouded/skip'], join(tmp, 'none'), ud), /no copy/, 'no kept copy: refused, nothing cleared');
  assert.ok(existsSync(join(sk, 'a.txt')));
  assert.ok(USER_DIR_RE.test('ts3native/lw/clouded/skip') && !USER_DIR_RE.test('ts3native/../Saves') && !USER_DIR_RE.test('Saves') && !USER_DIR_RE.test('/ts3native/x'));
  // ccLots: copies in, a player's own Library lot untouched, removed after; a changed copy is kept
  const lots = join(tmp, 'lots'), lib = join(tmp, 'Library'), lm = join(tmp, 'cc-lots.json'), lotA = 'ebf_0x00000000000000aa.package';
  mkdirSync(lots, { recursive: true }); mkdirSync(lib, { recursive: true });
  writeFileSync(join(lots, lotA), 'lot a'); writeFileSync(join(lots, 'manifest.json'), '{}'); writeFileSync(join(lib, 'ebf_0x4ded00f4a88ce110.package'), 'player lot');
  assert.deepEqual(installLots(lots, lib, lm), [lotA]);
  assert.throws(() => installLots(lots, lib, lm), /manifest exists/);
  assert.deepEqual(removeLots(lm), { removed: 1, problems: [] });
  assert.ok(!existsSync(join(lib, lotA)) && existsSync(join(lib, 'ebf_0x4ded00f4a88ce110.package')) && !existsSync(lm), 'only our copy removed');
  installLots(lots, lib, lm); writeFileSync(join(lib, lotA), 'changed in game');
  assert.match(removeLots(lm).problems.join(), /differs/);
  assert.ok(existsSync(lm), 'manifest kept for a human');
  rmSync(tmp, { recursive: true, force: true });
  // build verification (2026-10-24: the v0.1.5 release check ran an old ts3fixes.package): fixesBuild per job or queue-level
  const fq = parseQueue({ fixesBuild: 'ts3fixes.v0.1.5', jobs: [{ id: 'f1', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }, { id: 'f2', asi: 'x', save: 'S', fixesBuild: 'other', run: { soak: { minutes: 1 } } }] });
  assert.equal(fq[0].fixesBuild, 'ts3fixes.v0.1.5'); assert.equal(fq[1].fixesBuild, 'other');
  assert.throws(() => parseQueue([{ id: 'f3', asi: 'x', save: 'S', fixesBuild: 3, run: { soak: { minutes: 1 } } }]), /fixesBuild must be/);
  // fixesPackage (docs/196 §4 step 1: a shipped ts3fixes.package on profile/soak jobs)
  assert.equal(parseQueue([{ id: 'f4', asi: 'x', save: 'S', fixesPackage: 'game-copy/p', run: { profile: { minutes: 1 } } }])[0].fixesPackage, 'game-copy/p');
  assert.deepEqual(missingFixes('pending    a-mod                      v1   manual: MISSING (https://x/1)\ninstalled  b-mod                      v1   manual: found\n'), ['a-mod <- https://x/1']);
  assert.throws(() => parseQueue([{ id: 'sm', asi: 'x', save: 'S', skipIfMissing: true, run: { profile: { minutes: 1 } } }]), /skipIfMissing/);
  const lw = [{ cmd: 'dialog_expect', args: { seconds: 600 } }, { cmd: 'load_world', timeoutS: 900, args: { file: 'AtlasP0thin_2048.world', state: 'LiveMode' }, until: { cmd: 'game_state' } }, { cmd: 'load_world', args: { state: 'PlayFlow' } }, { cmd: 'load_save', args: { file: 'x.world' } }];
  assert.deepEqual(missingWorlds(lw, () => false), ['AtlasP0thin_2048.world']);
  assert.deepEqual(missingWorlds(lw, f => f === 'AtlasP0thin_2048.world'), []);
  assert.deepEqual(missingWorlds(undefined, () => false), []);
  { const d = mkdtempSync(join(tmpdir(), 'q-worlds-')), w = (...p: string[]) => { mkdirSync(join(d, ...p.slice(0, -1)), { recursive: true }); writeFileSync(join(d, ...p), ''); };
    try {
      w('user', 'InstalledWorlds', 'AtlasP0thin_2048.world'); w('game', 'GameData', 'Shared', 'NonPackaged', 'Worlds', 'Sunset Valley.world'); w('game', 'EP2', 'GameData', 'Shared', 'NonPackaged', 'Worlds', 'Twinbrook.world');
      const has = (f: string) => worldInstalled(f, join(d, 'user'), join(d, 'game'));
      assert.ok(has('AtlasP0thin_2048.world') && has('Sunset Valley.world') && has('Twinbrook.world'), 'InstalledWorlds, base game and pack worlds');
      assert.ok(!has('AtlasP0thin_4096.world') && !worldInstalled('Sunset Valley.world', join(d, 'user'), join(d, 'nogame')));
    } finally { rmSync(d, { recursive: true, force: true }); } }
  assert.throws(() => parseQueue([{ id: 'f5', asi: 'x', save: 'S', fixesPackage: 'p', fixesBuild: 'b', run: { soak: { minutes: 1 } } }]), /fixesPackage/);
  assert.equal(parseQueue([{ id: 'ib', asi: 'x', save: 'S', iniBase: 'game-copy/asi-v027/ts3native.ini', fixesPackage: 'game-copy/p', run: { script: ['idle-watch.ts'] } }])[0].iniBase, 'game-copy/asi-v027/ts3native.ini'); // idle-watch queue
  assert.equal(parseQueue([{ id: 'f6', asi: 'x', save: 'S', fixesPackage: 'game-copy/p', run: { matrix: ['--cases', 'reload'] }, saveMatrix: { fixes: 'shipped' } }])[0].fixesPackage, 'game-copy/p'); // reload on a pinned pair
  assert.throws(() => parseQueue([{ id: 'f6b', asi: 'x', save: 'S', fixesPackage: 'p', run: { saveReload: [] } }]), /fixesPackage/);
  assert.equal(parseQueue([{ id: 'f7', asi: 'x', save: 'menu', fixesPackage: 'game-copy/p', run: { repro: 'r' } }])[0].fixesPackage, 'game-copy/p'); // start-path controls
  const bdb = loadDb();
  assert.ok(bdb.some(b => b.name === 'ts3fixes.v0.1.5' && b.kind === 'ts3fixes'), 'build DB has the v0.1.5 release package');
  assert.ok(bdb.some(b => b.name === 'ts3native.asi.rel015' && b.kind === 'asi' && b.version === '0.36.37'), 'build DB has asi.rel015 = 0.36.37');
  assert.match(fixesCheck(bdb, null, { name: 'ts3fixes.v0.1.5' }).fails[0], /missing/);
  assert.match(asiCheck([], Buffer.from('ts3native 1.2.3 %04d'), 'a', Buffer.from('old')).fails[0], /is not the job's asi/);
  assert.match(logVersionCheck('ts3native 0.36.40 x\n', '0.36.37'), /expected 0.36.37/);
  // baseline save integrity
  assert.deepEqual(guardedSaves('Baseline-BP-Spring'), ['Baseline-BP-Spring.sims3', 'ApexTest-Town.sims3']);
  assert.deepEqual(guardedSaves('Story-BP-s1.sims3'), ['Story-BP-s1.sims3', 'ApexTest-Town.sims3']);
  assert.deepEqual(guardedSaves('Matrix-BP-off-1'), ['ApexTest-Town.sims3']);
  assert.deepEqual(guardedSaves('ApexTest-Town'), ['ApexTest-Town.sims3']);
  const sd = mkdtempSync(join(tmpdir(), 'queue-saves-'));
  try {
    mkdirSync(join(sd, 'Baseline-X.sims3'));
    writeFileSync(join(sd, 'Baseline-X.sims3', 'a.nhd'), 'one');
    const h0 = hashSaves(sd, guardedSaves('Baseline-X'));
    assert.equal(h0['ApexTest-Town.sims3'], 'missing'); assert.match(h0['Baseline-X.sims3'], /^[0-9a-f]{16}$/);
    assert.deepEqual(saveDrift(h0, hashSaves(sd, guardedSaves('Baseline-X'))), []);
    writeFileSync(join(sd, 'Baseline-X.sims3', 'a.nhd'), 'two'); // a manual Save over the baseline
    assert.match(saveDrift(h0, hashSaves(sd, guardedSaves('Baseline-X')))[0], /^Baseline-X\.sims3 [0-9a-f]{16} -> [0-9a-f]{16}$/);
    writeFileSync(join(sd, 'Baseline-X.sims3', 'a.nhd'), 'one'); writeFileSync(join(sd, 'Baseline-X.sims3', 'b.nhd'), '');
    assert.equal(saveDrift(h0, hashSaves(sd, guardedSaves('Baseline-X'))).length, 1, 'a new file in the save counts');
  } finally { rmSync(sd, { recursive: true, force: true }); }
  // noisy rerun: once, timing jobs only, end-of-run
  const nj = parseQueue([{ id: 'n1', asi: 'x', save: 'S', run: { profile: { minutes: 10 } } }])[0];
  const nr = noisyRerun(nj, { noise: 'high' }, ['n1'])!;
  assert.equal(nr.id, 'n1-rerun'); assert.equal(nr.rerunOf, 'n1'); assert.equal(nr.run, nj.run);
  assert.equal(noisyRerun(nj, { noise: 'medium' }, ['n1']), null);
  assert.equal(noisyRerun(nj, { noise: 'low', error: 'noisy machine early: other CPU 14%' }, ['n1'])?.id, 'n1-rerun');
  assert.equal(noisyRerun(nr, { noise: 'high' }, ['n1', 'n1-rerun']), null, 'a rerun is not rerun again');
  assert.equal(noisyRerun(nj, { noise: 'high' }, ['n1', 'n1-rerun']), null, 'only once per run');
  assert.equal(noisyRerun({ ...nj, noiseCheck: false }, { noise: 'high' }, ['n1']), null, 'correctness jobs are not rerun');
  assert.equal(noisyRerun(parseQueue([{ id: 's1', asi: 'x', save: 'S', run: { soak: { minutes: 5 } } }])[0], { noise: 'high' }, []), null);
  assert.equal(countsNote({ rerun: 'n1-rerun' }), 'noisy: does not count, rerun as n1-rerun');
  assert.equal(countsNote({ rerunOf: 'n1', noise: 'low' }), 'rerun of n1: counts instead of it');
  assert.equal(countsNote({ rerunOf: 'n1', noise: 'high' }), 'rerun of n1: noisy again, neither counts');
  assert.equal(countsNote({}), '');
  { // measurement smoke: trigger minutes, derived / declared job, heavy tools, verdict
  const sq = parseQueue([{ id: 'c1', asi: 'x', save: 'S', noiseCheck: false, run: { profile: { minutes: 90 } } },
    { id: 't1', asi: 'x', save: 'S', run: { profile: { minutes: 30, repros: ['r1', { id: 'r2', minutes: 40 }] } } }, { id: 's1', asi: 'x', save: 'S', run: { soak: { minutes: 300 } } }]);
  assert.equal(timingMinutes(sq), 70, 'only timing jobs count; repros items with their own minutes');
  const smk = smokeJob(sq, sq)!;
  assert.equal(smk.id, 't1-smoke'); assert.equal(smk.run.profile!.minutes, SMOKE_MIN); assert.deepEqual((smk.run.profile as any).repros, ['r1']); assert.equal((smk as any).reuseSession, false);
  assert.equal(smokeJob({ smoke: { asi: 'y', save: 'S', run: { profile: { minutes: 5 } } }, jobs: sq }, sq)!.id, 'smoke');
  assert.equal(smokeJob(sq, [sq[0], sq[2]]), null, 'no timing job, no smoke');
  const tc = { tools: { samplers: { class: 'heavy', msPerS: null }, 'RouteSnap.audits': { class: 'heavy', msPerS: null }, 'prof-stages': { class: 'light', msPerS: 1 } }, bundles: [] };
  assert.deepEqual(heavyTools(sq[1], '[RouteSnap]\nEnabled=1\nAuditEvery=0\n', tc), []);
  assert.deepEqual(heavyTools({ ...sq[1], ini: { 'RouteSnap.AuditEvery': 50 } }, '[RouteSnap]\nEnabled=1\nAuditEvery=0\n', tc), ['RouteSnap.audits']);
  assert.deepEqual(heavyTools(parseQueue([{ id: 'w', asi: 'x', save: 'S', run: { profile: { minutes: 10 } } }])[0], '', tc), ['samplers'], 'plain window = stack samplers');
  const okRow = { pass: true, verdict: [] }, win = { tag: 't', arms: true, iters: { on: 2, off: 2 }, invalid: null, wait: { on: 240, off: 240 } };
  assert.deepEqual(smokeProblems({ row: okRow, wins: [win], log: 'native_set ok', p6: true, nativeLog: 'p6 waits arm 0 taken: x\np6 waits arm 1 taken: y' }), []);
  assert.equal(smokeProblems({ row: null, wins: [], log: '', p6: false, nativeLog: '' }).length, 1);
  const bad = smokeProblems({ row: { pass: false, verdict: ['FAIL: x'] }, wins: [{ ...win, iters: { on: 2, off: 0 }, wait: null }], log: 'repro step native_set failed: native_set: p6warm=2 did not stick (reads 1)', p6: true, nativeLog: 'p6 waits arm 1 taken' });
  assert.deepEqual(bad.map(b => b.split(':')[0]), ['smoke job failed', 't', 't', '[P6Waits] no \'p6 waits arm 0\' line in ts3native.log', 'switch read-back']);
  assert.deepEqual(smokeProblems({ row: okRow, wins: [{ ...win, arms: false, iters: null, wait: null }], log: '', p6: false, nativeLog: '' }), [], 'no arms: no split needed');
  assert.deepEqual(smokeProblems({ row: okRow, wins: [win], log: 'fixed-work: off 1 us/100 rounds; PROBLEMS: same-arm spread 3.20% > 1%', p6: false, nativeLog: '' }).map(b => b.split(':')[0]), ['fixed-work bench']);
  assert.deepEqual(smokeProblems({ row: okRow, wins: [win], log: 'fixed-work: off 1 us/100 rounds; noise floor 0.30%', p6: false, nativeLog: '' }), [], 'a clean report line is no problem'); }
  assert.throws(() => parseQueue([{ id: 'k', asi: 'x', save: 'S', fixesOff: 'a', run: { profile: { minutes: 5 } } }]), /job 1 .k.: unknown job key "fixesOff".*run[.]profile/); // job-level profile key
  assert.throws(() => parseQueue([{ id: 'k', asi: 'x', save: 'S', bogus: 1, run: { profile: { minutes: 5 } } }]), /unknown job key "bogus"/);
  { // ourMods false: refusals at parse time, the clean-baseline proof, the queue file itself (stash round trip: vanilla.ts --self-check)
    const oj = (j: any) => ({ id: 'o', asi: 'none', ourMods: false, save: 'S', run: { profile: { minutes: 10, seed: 1 } }, ...j });
    assert.equal(parseQueue([oj({})])[0].ourMods, false);
    assert.throws(() => parseQueue([oj({ ourMods: true })]), /ourMods is false or left out/);
    assert.throws(() => parseQueue([oj({ asi: 'tested' })]), /refuses: asi "tested"/);
    assert.throws(() => parseQueue([oj({ ini: { 'GC.Enabled': 0 }, minCounters: 72 })]), /refuses: ini, minCounters/);
    assert.throws(() => parseQueue([oj({ fixesPackage: 'game-copy/p' })]), /refuses: fixesPackage/);
    assert.throws(() => parseQueue([oj({ run: { soak: { minutes: 1 } } })]), /no run.profile, a run kind besides profile/);
    assert.equal(parseQueue([oj({ run: { repro: 'r' } })])[0].run.repro, 'r');
    assert.throws(() => parseQueue([oj({ run: { repro: 'r', profile: { minutes: 1 } } })]), /a run kind besides profile/);
    assert.throws(() => parseQueue([oj({ run: { profile: { minutes: 10, fixesOff: 'gohome' } } })]), /run.profile.fixesOff/);
    assert.throws(() => parseQueue([oj({ run: { profile: { minutes: 10, repros: ['r'] } } })]), /run.profile.repros/);
    assert.throws(() => parseQueue([oj({ reuseSession: true })]), /refuses: reuseSession/);
    assert.deepEqual(rowIni(parseQueue([oj({})])[0]), {}, 'no Light or call-site keys in the row of a run without ts3native');
    assert.equal(mdCell('a 0->1, b 0->397', 14), 'a 0->1 [cut: full row in the jsonl]', 'md cell cut at an item boundary, not inside 397');
    assert.equal(mdCell('x|y\nz'), 'x/y<br>z', 'md cell: pipes and newlines escaped, short text untouched');
    assert.ok(OURMODS_NA.length === VANILLA_NA.length - 1 && !OURMODS_NA.includes('ts3fixes activity'), 'ts3fixes activity is checked, not N/A');
    { // ourMods false: the quit-cycle script alone (with quitsGame) passes; any other script, or quit-cycle beside a profile, is refused
      const qj = (run: any, quitsGame = true) => ({ id: 'q', asi: 'none', ourMods: false, quitsGame, run }) as any as Job;
      assert.deepEqual(ourModsRefusals(qj({ script: ['quit-cycle.ts', '--minutes', '2'] })), []);
      assert.deepEqual(ourModsRefusals(qj({ script: ['quit-cycle.ts'] }, false)), ['quit-cycle.ts without quitsGame']);
      assert.ok(ourModsRefusals(qj({ script: ['other.ts'] })).includes('no run.profile'));
      assert.ok(ourModsRefusals(qj({ script: ['quit-cycle.ts'], profile: { minutes: 2 } })).includes('a run kind besides profile'));
    }
    // a reply without ts3fixes (PatchHandlers.cs Patches): applied null, counters 0, rates -1, switches at their defaults
    const clean = { applied: null, gohome: true, gohome_runs: 0, unseenroute_c_hit_pm: -1, recent: null };
    assert.deepEqual(ourModsFails({ logExists: false, native: [null, null], patches: [clean, clean] }), []);
    assert.match(ourModsFails({ logExists: true, native: [null], patches: [clean] })[0], /ts3native\.log written/);
    assert.match(ourModsFails({ logExists: false, native: [{ version: 72 }, null], patches: [clean] })[0], /\/native answered/);
    assert.match(ourModsFails({ logExists: false, native: [null], patches: [{ ...clean, applied: [] }] })[0], /ts3fixes\.applied set/); // the empty list counts: Apply ran
    assert.match(ourModsFails({ logExists: false, native: [null], patches: [clean, { ...clean, owchain_alarms: 4 }] })[0], /ts3fixes activity: owchain_alarms 4/); // the bp-baseline-rel row
    assert.match(ourModsFails({ logExists: false, native: [null], patches: [{ ...clean, recent: ['x'] }] })[0], /ts3fixes activity: recent/);
    assert.match(ourModsFails({ logExists: false, native: [null], patches: [clean, undefined] })[0], /^UNKNOWN: no patches reply/);
    assert.match(ourModsFails({ logExists: false, native: [null], patches: [undefined, undefined], fixesOnDisk: true })[0], /^UNKNOWN: no patches reply/, 'package still on disk: no reply stays UNKNOWN');
    assert.deepEqual(ourModsFails({ logExists: false, native: [null, null], patches: [undefined, undefined], fixesOnDisk: false }), [], 'package gone from disk: no reply = absent (the apexalone rows)');
    assert.match(ourModsFails({ logExists: false, native: [null], patches: [undefined, { ...clean, applied: [] }], fixesOnDisk: false })[0], /ts3fixes\.applied set/, 'a reply still counts when the disk says gone');
    { const d = mkdtempSync(join(tmpdir(), 'fxdisk-')); assert.equal(fixesPackagesOnDisk(d), false); writeFileSync(join(d, 'ts3agent.package'), ''); assert.equal(fixesPackagesOnDisk(d), false, 'other packages do not count');
      writeFileSync(join(d, 'ts3fixes.package'), ''); assert.equal(fixesPackagesOnDisk(d), true); assert.equal(fixesPackagesOnDisk(join(d, 'none')), true, 'unreadable = present'); rmSync(d, { recursive: true, force: true }); }
    assert.equal(ourModsFails({ logExists: true, native: [{ a: 1 }, { a: 1 }], patches: [{ ...clean, applied: [] }, { ...clean, applied: [] }] }).length, 3, 'one line per cause');
    assert.ok(isFail(`FAIL: our mods present: ${ourModsFails({ logExists: true, native: [], patches: [] })[0]}`));
    assert.ok(!isFail(`N/A (ourMods false): ${OURMODS_NA.join(', ')}`), 'the N/A line is no FAIL'); assert.ok(!naRow({ pass: true, verdict: [`N/A (ourMods false): x`] }), 'not an N/A row');
    const bq = parseQueue(JSON.parse(readFileSync(H('queues/v027-baseline-true.json'), 'utf8')));
    assert.deepEqual(bq.map(j => [j.id, j.save, j.ourMods, j.asi, j.run.profile!.minutes, j.run.profile!.seed]), ['bp', 'ip', 'sv'].map(t => [`${t}-baseline-true`, t === 'bp' ? 'Baseline-BP' : `Baseline-${t.toUpperCase()}-Spring`, false, 'none', 10, 12345]));
  }
  { // vanilla mode (docs/236): refusals, the autopilot-poll block rule, the script run kind, and the vanilla queue file itself
    const v = (j: any) => vanillaRefusals(parseQueue([{ id: 'v', save: 'S', run: { soak: { minutes: 1 } }, ...j }])[0]);
    assert.deepEqual(v({ asi: 'none' }), []);
    assert.deepEqual(v({ asi: 'tested', ini: { 'GC.Enabled': 0 }, minCounters: 20, logRequire: { x: 1 } }), ['asi "tested" (vanilla jobs say "none")', 'ini', 'minCounters', 'logRequire']);
    assert.deepEqual(v({ asi: 'none', run: { profile: { minutes: 5 } } }), ['run.profile']);
    assert.equal(vanillaBlock(null, 'no safe button: x'), '');
    assert.equal(vanillaBlock('no safe button: x', 'no safe button: x'), 'no safe button: x');
    assert.equal(vanillaBlock("no safe button, nothing clicked: 'Saving... ' buttons: ", "no safe button, nothing clicked: 'Saving... ' buttons: "), '');
    assert.equal(vanillaBlock('a', null), '');
    const eb = "no safe button, nothing clicked: 'Entering Create a Household... ' buttons: ";
    assert.equal(vanillaBlockFor(eb, eb, 5000), '', 'no-button window seen briefly'); assert.equal(vanillaBlockFor(eb, eb, 2 * GUARD_MS + 1), eb, 'no-button window that stays');
    assert.equal(vanillaBlockFor('x buttons: #1 ok', 'x buttons: #1 ok', 0), 'x buttons: #1 ok', 'buttons but no safe one: block at once');
    assert.deepEqual(missingHistory(['12:00:01 A -> #1 ok', '12:00:02 B -> #3 cancel (safe default)'], ['12:00:09 A -> #1 ok']), ['12:00:02 B -> #3 cancel (safe default)']);
    assert.deepEqual(safeDefaultWarns(['12:00:01 x -> #2 yes (accept requested)', '12:00:02 Hot Dogs -> #3 cancel (safe default; buttons: #1 a, #3 cancel)', '12:00:03 Y -> #3 cancel (safe default)']),
      ['Hot Dogs -> #3 cancel (safe default; buttons: #1 a, #3 cancel)', 'Y -> #3 cancel (safe default)']);
    assert.deepEqual(parseQueue([{ id: 's', asi: 'none', save: 'S', run: { script: ['travel-trip.ts', '--to', 'france'] } }])[0].run.script, ['travel-trip.ts', '--to', 'france']);
    assert.throws(() => parseQueue([{ id: 's', asi: 'none', save: 'S', run: { script: ['../x.ts'] } }]), /run.script/);
    assert.equal(parseQueue([{ id: 'q', asi: 'x', save: 'S', quitsGame: true, run: { script: ['quit-cycle.ts'] } }])[0].quitsGame, true);
    assert.throws(() => parseQueue([{ id: 'q', asi: 'x', save: 'S', quitsGame: true, run: { soak: { minutes: 1 } } }]), /quitsGame/);
    const vq = JSON.parse(readFileSync(H('queues/vanilla-matrix.json'), 'utf8'));
    assert.equal(vq.vanilla, true);
    for (const j of parseQueue(vq)) {
      assert.deepEqual(vanillaRefusals(j), [], `vanilla-matrix ${j.id}`);
      if (j.run.script) assert.ok(existsSync(H(j.run.script[0])), `vanilla-matrix ${j.id}: ${j.run.script[0]} missing`);
    }
  }
  { // night-run rules (2026-11-24): early logRequire checkpoints, checkAt, expectFail, agentPackage, modSet set.json
    assert.equal('12:00:01 repro checkpoint *end'.match(CHECKPOINT_RE)?.[1], '*end');
    assert.equal('12:00:01 repro checkpoint ["^a"]'.match(CHECKPOINT_RE)?.[1], '["^a"]');
    assert.equal('12:00:01 repro lanea step travel: {"ok":true}'.match(CHECKPOINT_RE), null);
    const req = { '^travel done': 1, '^gcsize: ': 20, '^save ok': 1 }, log = 'travel done x\ngcsize: 1\n';
    assert.deepEqual(earlyLogFails(log, req, undefined, '*end'), ['log /^save ok/ 0 lines (want >= 1) at the repro end'], 'repro end: 0-line rules only');
    assert.deepEqual(earlyLogFails(log, req, { '^save ok': 'end' }, '*end'), [], 'checkAt end rule skipped');
    assert.deepEqual(earlyLogFails(log, req, 'end', '*end'), [], 'job checkAt end: no early check');
    assert.deepEqual(earlyLogFails(log, req, undefined, '["^gcsize: "]'), ['log /^gcsize: / 1 lines (want >= 20) at an expectLog step'], 'named step: full count');
    assert.equal(earlyLogFails(log, req, undefined, '*').length, 2, 'expectLog true: every early rule, full count');
    { // m1124b vbowner-correct-1: a UTF-8 "§" line read back by the shared reader matches the § rule, a line without "on:" does not
      const d = mkdtempSync(join(tmpdir(), 'q-rulelog-')), f = join(d, 'ts3native.log'), re = '^crash forensics: VB guard .docs/67 §44. on: release ring 2048';
      writeFileSync(f, 'crash forensics: VB guard (docs/67 §44) on: release ring 2048, owner delete ring 2048\ncrash forensics: VB guard (docs/67 §44) off\n', 'utf8');
      assert.deepEqual(earlyLogFails(ruleLogText(f), { [re]: 1 }, undefined, '*end'), [], '§ line matches after the shared read');
      assert.equal(logFails(ruleLogText(f), { [re]: 2 }).length, 1, 'the "off" line does not match');
      rmSync(d, { recursive: true, force: true });
    }
    const pj = (x: object) => parseQueue([{ id: 'n', asi: 'x', save: 'S', logRequire: { a: 1 }, run: { soak: { minutes: 1 } }, ...x }])[0];
    assert.equal(pj({ checkAt: { a: 'end' } }).checkAt!['a' as never], 'end');
    assert.throws(() => pj({ checkAt: { b: 'end' } }), /checkAt \/b\//);
    assert.throws(() => pj({ checkAt: 'later' }), /checkAt must be/);
    assert.throws(() => pj({ expectFail: 'yes' }), /expectFail/);
    assert.throws(() => pj({ probeTestSqueeze: 1 }), /probeTestSqueeze/); assert.equal(pj({ probeTestSqueeze: true }).probeTestSqueeze, true);
    assert.throws(() => pj({ recloudAuto: false }), /recloudAuto must be true/); assert.equal(pj({ recloudAuto: true }).recloudAuto, true);
    // docs/416: trigger off by default, on for recloudAuto or a recloud-auto: step, nothing without our mods
    assert.equal(recloudAutoFor({ run: { repro: { steps: [{ op: 'recloud:0x1' }] } } }, false), false, 'a plain re-cloud job: trigger off');
    assert.equal(recloudAutoFor({}, false), false, 'no run: off');
    assert.equal(recloudAutoFor({ recloudAuto: true }, false), true, 'queue key: on');
    assert.equal(recloudAutoFor({ run: { repro: { steps: [{ op: 'recloud-auto:now' }] } } }, false), true, 'a recloud-auto: step: on');
    assert.equal(recloudAutoFor({ recloudAuto: true, run: { x: 'recloud-auto:status' } }, true), null, 'vanilla / ourMods false: untouched');
    assert.throws(() => pj({ agentPackage: 'game-copy/x.asi' }), /agentPackage/);
    const adb = [{ name: 'ts3agent.package.t1', kind: 'ts3agent', sha256: 'ab'.repeat(32), created: '' }] as Build[];
    assert.deepEqual(agentDbProblem(adb, 'game-copy/ts3agent.package.t1', 'ab'.repeat(32)), { text: '', refuse: false });
    assert.equal(agentDbProblem(adb, 'game-copy\\ts3agent.package.t1', 'cd'.repeat(32)).refuse, true, 'registered name, other bytes');
    assert.match(agentDbProblem(adb, 'game-copy/ts3agent.package.t1', 'cd'.repeat(32)).text, /^is not ts3agent\.package\.t1 of builds\.json \(sha256 cdcdcdcdcdcd, registered abababababab\)$/);
    assert.deepEqual(agentDbProblem(adb, 'game-copy/ts3agent.package.flfh1', 'ab'.repeat(32)), { text: 'not registered in builds.json as ts3agent.package.flfh1', refuse: false });
    assert.equal(parseQueue({ agentPackage: 'game-copy/ts3agent.package.t1', jobs: [{ id: 'n', asi: 'x', save: 'S', run: { soak: { minutes: 1 } } }] })[0].agentPackage, 'game-copy/ts3agent.package.t1', 'queue-level default');
    const f = (): any => ({ pass: false, verdict: ['FAIL: x'], error: 'e', exitCode: 1 });
    const r1 = f(); expectedFail({ expectFail: true }, r1); assert.ok(r1.pass && /^PASS: failed as expected/.test(r1.verdict[0]) && r1.verdict.includes('(failed as expected) FAIL: x'));
    const r2: any = { pass: true, verdict: ['PASS: y'] }; expectedFail({ expectFail: true }, r2); assert.ok(!r2.pass && r2.verdict.some(isFail), 'an expectFail PASS is a FAIL');
    const r3 = { ...f(), crashed: true }; expectedFail({ expectFail: true }, r3); assert.ok(!r3.pass, 'a crash stays a crash');
    const sig = 'at 0x00e54525 ', ecHit = 'xcpt f.txt\n  ACCESS_VIOLATION reading address 0x00000000  at 0x00e54525 in Sims3Launcher.exe+0xa54525';
    const c = (x: object): any => ({ pass: false, crashed: true, crash: ecHit, verdict: ['FAIL: game died'], error: 'e', ...x });
    const c1 = c({}); expectedCrash(sig, c1); assert.ok(c1.pass && !c1.crashed && !c1.verdict.some(isFail) && /REPRODUCED.*e54525/.test(c1.verdict[0]));
    for (const x of [{ crashed: false, crash: undefined }, { crash: ecHit.replaceAll('e54525', 'e544d5') }, { timedOut: true }, ...[eventsLine(['log /v/ 0 lines (want >= 1)'], ''), eventsLine(['x'], 'hollow repro: y'), 'FAIL: UNKNOWN: no ts3native.log copy, log rules not checked'].map(v => ({ verdict: [v] }))]) {
      const r = c(x); expectedCrash(sig, r); assert.ok(!r.pass && r.verdict.some((v: string) => /NOT REPRODUCED|HOLLOW crash/.test(v)), JSON.stringify(x));
    }
    for (const bad of [true, '(']) assert.throws(() => parseQueue([{ id: 's', asi: 'x', save: 'S', crashHunt: true, logRequire: { a: 1 }, expectCrash: bad, run: { soak: { minutes: 1 } } }]));
    const rs = (v: string[]): any => ({ pass: false, verdict: v, error: 'e', exitCode: 1 }), seen = { expectFail: true, expectFailSeen: 'a b' };
    const h1 = rs(['FAIL: x', 'FAIL: log rules: log /a b/ 0 lines (want >= 1)']); expectedFail(seen, h1); assert.ok(!h1.pass && h1.verdict.some(v => /HOLLOW control/.test(v)), 'proof line unseen = HOLLOW, not expected-fail');
    const h2 = rs(['FAIL: x', 'FAIL: log rules: log /other/ 0 lines (want >= 1)']); expectedFail(seen, h2); assert.ok(h2.pass, 'another rule missing: still expected-fail');
    const h3 = rs(['FAIL: x']); expectedFail(seen, h3); assert.ok(h3.pass, 'proof line seen: expected-fail');
    const h4 = rs(['FAIL: forbidden log lines: log /a b/ 2 lines (want <= 0)']); expectedFail(seen, h4); assert.ok(h4.pass, 'same regex in logForbid: the proof line was seen');
    const r4 = f(); expectedFail({}, r4); assert.ok(!r4.pass, 'no key: untouched');
    // hollow run (hollowWhy / eventsLine): a logRequire miss of a run that reported its own non-event reads HOLLOW, a real miss FAIL
    const miss = ['log /^ts3fixes: x done/ 0 lines (want >= 1)'], hr = 'FAIL: hollow repro: no Sim left the lot; go_here until [] not met in 60 s';
    assert.equal(hollowWhy(['PASS: profile 10 min', hr]), hr);
    assert.equal(eventsLine(miss, hollowWhy(['PASS: profile 10 min', hr])), `HOLLOW: events not fired: ${miss[0]} (hollow run: ${hr})`, 'hollow condition + missing line => HOLLOW');
    assert.ok(!isFail(eventsLine(miss, hr)), 'a HOLLOW line is no FAIL line (no regex-miss triage, no queue exit 1 from it)');
    const sm = '12:00:00 FAIL: hollow repro: h; reflect_call until [] : answer 3 unchanged for 90 s (sameMaxS 60)'; // repro.ts sameMaxS stop (hollowTag)
    assert.equal(hollowWhy(verdicts(sm)), verdicts(sm)[0], 'the sameMaxS hollow stop survives verdicts() and marks the run');
    const na = 'N/A: repro step ilp_scavenger_check: none of 4 scavenger opportunities spawned anything';
    assert.equal(hollowWhy([na]), na, 'an N/A precondition line is hollow');
    assert.ok(naRow({ pass: false, verdict: [na, eventsLine(miss, na)] }), 'N/A precheck + miss stays an N/A row, not a FAIL row');
    assert.ok(!naRow({ pass: false, verdict: [na, `FAIL: events not fired: ${miss[0]}`] }), 'the old FAIL line turned the N/A row into a FAIL');
    assert.equal(hollowWhy(['N/A: retry: EA package-lock deadlock, rerun queued as x-retry']), '', 'a retry line is no precondition');
    assert.equal(hollowWhy(['fartrace: HOLLOW no hour compared (PASS 0)']), 'fartrace: HOLLOW no hour compared (PASS 0)', "a child's HOLLOW verdict word");
    const real = ['PASS: profile 10 min', 'FAIL: repro step x answer does not match /ok/: bad'];
    assert.equal(hollowWhy(real), '', 'a run that did not report hollow');
    assert.equal(eventsLine(miss, hollowWhy(real)), `FAIL: events not fired: ${miss[0]}`, 'real failure (event happened, line missing or wrong) => FAIL');
    assert.equal(eventsLine([], hr), 'PASS: repro events fired', 'no miss: PASS whatever the marker');
    assert.equal(eventsLine(miss, hr, 'w1: ').slice(0, 33), 'HOLLOW: w1: events not fired: log', 'window line keeps its id');
    assert.equal(eventsLine(miss, '', 'w1: '), `FAIL: w1: events not fired: ${miss[0]}`);
    const wh = { verdict: [hr] }, wr = { verdict: ['PASS: w2: profile 10 min'] };
    assert.equal(hollowWhy([hr], [wh, wr]), '', 'one window ran: the miss may be its own, stays FAIL');
    assert.equal(hollowWhy([hr], [wh, { verdict: [na] }]), hr, 'every window hollow: HOLLOW');
    // a forbidden line in a hollow run: its own FAIL line, so the row stays FAIL (the events line alone turns HOLLOW)
    const fl = `FAIL: forbidden log lines: ${logForbidFails('ts3fixes: HOUSEHOLD CHECK MISSED', { '^ts3fixes: HOUSEHOLD CHECK MISSED': 0 }).join('; ')}`;
    const hrow = [hr, eventsLine(miss, hollowWhy([hr])), fl];
    assert.deepEqual(hrow.map(isFail), [true, false, true], 'forbidden line => FAIL even if hollow');
    // expectFail: a HOLLOW-only row is never "failed as expected"; a row with a real FAIL line keeps the old rewrite
    const hol1: any = { pass: false, exitCode: 0, verdict: ['PASS: profile 10 min', 'fartrace: HOLLOW no hour compared (PASS 0)', eventsLine(miss, 'x')] };
    expectedFail({ expectFail: true }, hol1); assert.ok(!hol1.pass && hol1.verdict.every((v: string) => !/failed as expected/.test(v)), 'HOLLOW-only expectFail row stays not passed');
    const hol2: any = { pass: false, exitCode: 1, verdict: [hr, eventsLine(miss, hr)] };
    expectedFail({ expectFail: true }, hol2); assert.ok(hol2.pass && hol2.verdict[0] === `PASS: failed as expected (expectFail): ${hr}`, 'a hollow repro FAIL line keeps the old expectFail rewrite');
    const d = mkdtempSync(join(tmpdir(), 'q-modset-'));
    assert.match(modSetProblem(d), /no .*set\.json/);
    writeFileSync(join(d, 'set.json'), JSON.stringify({ set: 's', note: 'split' })); assert.match(modSetProblem(d), /no "files" list/);
    writeFileSync(join(d, 'set.json'), JSON.stringify({ files: [{ file: 'A.package' }] })); assert.match(modSetProblem(d), /missing in the set: A\.package/);
    writeFileSync(join(d, 'A.package'), 'x'); assert.equal(modSetProblem(d), '');
  }
  assert.equal(apexAsiLabel('ab'.repeat(32), { sha: 'da4b80eb0bf2', asi: 'ab'.repeat(32) }), 'abababababab (fork da4b80eb)');
  assert.equal(apexAsiLabel('cd'.repeat(32), { sha: 'da4b80eb0bf2', asi: 'ab'.repeat(32) }), 'cdcdcdcdcdcd (NOT the fork build)');
  assert.equal(apexAsiLabel('cd'.repeat(32), null), 'cdcdcdcdcdcd (NOT the fork build)');
  assert.equal(apexAsiLabel(null, null), 'missing');
  { // module-level hooks the pure self-check cannot run: the job loop checks the repin boundary after a job, and the sweep world-coverage hook runs the tool quietly (never blocks)
    const code = readFileSync(import.meta.filename, 'utf8').split('\n').filter(l => !/^\s*\/\//.test(l)).join('\n');
    assert.match(code, /\n\s*if \(rp\) \{ log\(`REPIN: [^\n]*break; \}/, 'job loop stops at the repin boundary');
    assert.match(code, /\nif \(hookNeeded\(jobs\)\) \{ const wc = spawnSync\(process\.execPath, \[join\(ROOT, 'tools', 'harness', 'world-coverage\.ts'\), '--quiet'\][^\n]*if \(wc\.stdout\?\.trim\(\)\) log\(wc\.stdout\.trim\(\)\); \}/, 'sweep queues run world-coverage --quiet and log its diff');
    assert.ok(code.indexOf('hookNeeded(jobs)') < code.indexOf('for (const j of jobs) {', code.indexOf('hookNeeded(jobs)')), 'coverage hook runs before the first job');
    // missing game-copy pins are waived only by --dry-run together with --no-preflight (not by --dry-run alone, never always off)
    assert.match(code, /\nconst pinsOptional = !!values\['dry-run'\] && !!values\['no-preflight'\];/, 'pins optional only for --dry-run --no-preflight');
    assert.match(code, /if \(!pinsOptional\) process\.exit\(2\); \}/, 'missing pins refuse the queue unless waived');
    // the dry-run's test-audit pass gets the --only/--from slice and its exit 2 stays exit 2 unless TS3_AUDIT_EXIT=0
    assert.match(code, /\[H\('test-audit\.ts'\), '--at', 'write', \.\.\.\(process\.env\.TS3_AUDIT_BASE \? \['--base', process\.env\.TS3_AUDIT_BASE\] : \[\]\), resolve\(file\) \+ \(values\.only \|\| values\.from \? `\?\$\{\[values\.only && `--only=\$\{values\.only\}`, values\.from && `--from=\$\{values\.from\}`\]\.filter\(Boolean\)\.join\('&'\)\}` : ''\)\]/, 'dry-run audit sees the --only/--from slice');
    assert.match(code, /\n\s*process\.exit\(audit\.status === 2 && process\.env\.TS3_AUDIT_EXIT !== '0' \? 2 : 0\);/, 'audit failure exits 2 unless TS3_AUDIT_EXIT=0');
    // the job's and each window's events line go through eventsLine with hollowWhy; logForbid keeps its own FAIL line
    assert.match(code, /\n\s*row\.verdict\.push\(eventsLine\(fails, fails\.length \? hollowWhy\(row\.verdict, row\.repros\) : ''\)\);[^\n]*\n\s*if \(fails\.length\) row\.pass = false;/, 'job events line: eventsLine + hollowWhy, row not passed');
    assert.match(code, /rr\.verdict\.push\(eventsLine\(f, f\.length \? hollowWhy\(rr\.verdict\) : '', `\$\{it\.id\}: `\)\);\s*if \(f\.length\) rr\.exitCode \|\|= 1;/, 'window events line: eventsLine + hollowWhy');
    assert.match(code, /if \(!logGone\) row\.verdict\.push\(bad\.length \? `FAIL: forbidden log lines: /, 'a forbidden line stays FAIL');
    const outside = code.slice(0, code.indexOf("if (values['self-check']) {")) + code.slice(code.indexOf("console.log('self-check ok');"));
    assert.ok(!/`FAIL: (\$\{it\.id\}: )?events not fired/.test(outside), 'no events line outside eventsLine');
  }
  binMarkerSelfCheck();
  console.log('self-check ok');
  process.exit(0);
}

const fixesTool = join(ROOT, 'tools', 'setup', 'install-fixes.ts');
// the Steam TS3W.exe exits on its own ("application-requested") when Steam is not running: start it silently, wait up to 180 s
// for its web helper (2026-10-17: Steam had closed, so one job's game quit mid-run and the next two quit at launch)
const steamUp = () => { try { return execFileSync('tasklist', ['/NH', '/FI', 'IMAGENAME eq steamwebhelper.exe'], { windowsHide: true }).toString().includes('steamwebhelper'); } catch { return false; } };
async function ensureSteam() {
  if (!isSteamGame()) return; // EA app edition: no Steam
  if (steamUp()) return;
  const exe = join(process.env['ProgramFiles(x86)'] ?? 'C:\\Program Files (x86)', 'Steam', 'steam.exe');
  log(`Steam not running: starting ${exe} -silent`);
  spawn(exe, ['-silent'], { detached: true, stdio: 'ignore', windowsHide: false }).unref(); // visible: Steam is a GUI app, SW_HIDE would hide its window
  for (let i = 0; i < 180 && !steamUp(); i++) await sleep(1000);
  if (!steamUp()) throw new Error('Steam is not running and did not start in 180 s (the Steam game quits without it)');
  await sleep(15000); // login
}

if (values['restore-content']) {
  const stashes = [MOD_DIR, CC_DIR, CONTENT_STASH].filter(d => existsSync(manifestOf(d))), ours = existsSync(ourModsMf());
  if (!stashes.length && !existsSync(LOTS_MANIFEST) && !ours) { console.log(`no content stash manifest in ${CONTENT_STASH}, ${CC_DIR} or ${MOD_DIR}, no ${LOTS_MANIFEST}: nothing to restore`); process.exit(0); }
  if (gameRunning()) { console.error(`${GAME_EXE} is running: close the game first`); process.exit(2); }
  if (ours) try { console.log(`restored ts3native + ts3fixes: ${vanillaRestore(ourModsSpec())} files, sha read back`); }
  catch (e) { console.error(`manifest kept: ${ourModsMf()}; ${(e as Error).message}`); process.exit(1); }
  if (existsSync(LOTS_MANIFEST)) {
    const r = removeLots();
    console.log(`removed ${r.removed} ccLots copies from ${LIBRARY}`);
    for (const p of r.problems) console.error(`  ${p}`);
    if (r.problems.length) { console.error(`manifest kept: ${LOTS_MANIFEST}; fix by hand, then rerun --restore-content`); process.exit(1); }
  }
  for (const d of stashes) {
    const r = restoreContent(d);
    console.log(`restored ${r.restored} packages from ${d}`);
    for (const p of r.problems) console.error(`  ${p}`);
    if (r.problems.length) { console.error(`manifest kept: ${manifestOf(d)}; fix by hand, then rerun --restore-content`); process.exit(1); }
  }
  execFileSync(process.execPath, [fixesTool, 'install', '--only', 'cache-clear'], { windowsHide: true, stdio: 'inherit' });
  process.exit(0);
}

// ---------------------------------------------------------------- queue run
const file = positionals[0];
if (!file) { console.error('usage: node tools/harness/queue.ts <queue.json> [--from id] [--only id,id] [--dry-run] [--no-smoke] [--stop-on-fail] | --self-check | --restore-content'); process.exit(2); }
// an unfinished run's packages are still in the stash: put them back before measuring anything
// modSet (mandatory cleanup): a set left in Mods by a crash or kill goes back here, game closed; a problem refuses the start
if (existsSync(manifestOf(MOD_DIR)) && !values['dry-run']) {
  if (gameRunning()) { console.error(`refusing to start: modSet from an unfinished run in ${MOD_DIR} and ${GAME_EXE} is running; close the game`); process.exit(2); }
  const r = restoreContent(MOD_DIR);
  if (r.problems.length) { console.error(`refusing to start: modSet restore from an unfinished run: ${r.problems.slice(0, 3).join('; ')}; manifest kept: ${manifestOf(MOD_DIR)}`); process.exit(2); }
  console.log(`modSet from an unfinished run: ${r.restored} packages moved back to their set (the first job's cycle.ts --restart clears scriptCache)`);
}
const staleDir = [CONTENT_STASH, CC_DIR].find(d => existsSync(manifestOf(d)));
const staleFile = staleDir ? manifestOf(staleDir) : existsSync(LOTS_MANIFEST) ? LOTS_MANIFEST : '';
const stale = staleFile ? `content stash manifest from an unfinished run: ${staleFile}; run node tools/harness/queue.ts --restore-content` : '';
if (stale && !values['dry-run']) { console.error(`refusing to start: ${stale}`); process.exit(2); }
const queueName = basename(file).replace(/\.json$/i, '');
const queueJson = JSON.parse(readFileSync(resolve(file), 'utf8'));
const INDEPENDENT = independentJobs(queueJson);
// preflight.ts (2026-12-04): log rules against the pinned binaries' formats, pins, atlasRequires; FAIL refuses the queue
// (exit PREFLIGHT_EXIT, chain.ts logs FAIL-preflight). --dry-run prints it too. --no-preflight skips it (false FAIL at night);
// with --dry-run it also keeps missing pins and worlds from refusing the plan (queue-wiring-selftest.ts on CI, which has no game-copy).
if (!values['no-preflight']) {
  const rows = preflight(resolve(file), { cwd: ROOT });
  console.log(`preflight: ${failed(rows) ? 'FAIL' : 'ok'}`); for (const l of preflightReport(rows)) console.log(`  ${l}`);
  if (failed(rows) && !values['dry-run']) { console.error('refusing to start: preflight FAIL (node tools/harness/preflight.ts <queue> --all; --no-preflight skips)'); process.exit(PREFLIGHT_EXIT); }
}
const all = parseQueue(queueJson);
// vanilla mode (header): the env or the queue file turns it on; children (cycle.ts, save-matrix.ts) read TS3_VANILLA
const VANILLA = vanillaEnv() || queueJson?.vanilla === true;
if (VANILLA) {
  process.env.TS3_VANILLA = '1';
  const bad = all.flatMap(j => vanillaRefusals(j).map(r => `${j.id}: ${r}`));
  if (bad.length) { console.error(`vanilla mode: these need ts3native or ts3fixes: ${bad.join('; ')}`); process.exit(2); }
} else if (values['agent-package'] !== undefined) { // a vanilla start installs no agent
  try { pinJobs(all, values['agent-package'], p => existsSync(resolve(ROOT, p))); } catch (e) { console.error(`refusing to start: ${(e as Error).message}`); process.exit(2); }
}
const noOurs = (j: Job) => VANILLA || j.ourMods === false; // no asi, ini, ts3native.log or ts3fixes in this job's game start
// --from / --only over `all`; run again after a rewindGroupBySave reorder, so --from resumes the grouped order
function selectJobs(): Job[] {
  let js = all;
  if (values.from) {
    const i = all.findIndex(j => j.id === values.from);
    if (i < 0) { console.error(`--from: no job ${values.from}`); process.exit(2); }
    js = all.slice(i);
  }
  if (values.only) {
    // queue-level "dropped": { "<job id>": "<why>" } (12-09: EP worlds moved to the EA laptop): a job taken out of the queue file;
    // an --only list written before the drop (a chain's rerun round) skips that id instead of refusing the whole queue
    const dropped: Record<string, string> = (!Array.isArray(queueJson) && queueJson?.dropped) || {};
    const ids = values.only.split(',').map(s => s.trim()).filter(id => {
      if (!(id in dropped) || all.some(j => j.id === id)) return true;
      console.log(`--only: ${id} dropped from this queue (${dropped[id]})`); return false;
    });
    if (!ids.length) { console.log('--only: every named job was dropped from this queue, nothing to run'); process.exit(0); }
    const miss = ids.filter(id => !all.some(j => j.id === id));
    if (miss.length) { console.error(`--only: no job ${miss.join(', ')}`); process.exit(2); }
    js = js.filter(j => ids.includes(j.id));
  }
  if (values.rerun) js = rerunJobs(all, values.rerun, Number(values.times ?? 3));
  return js;
}
// --rerun <id> [--times N] (docs/270 §51 triage): N copies of one job (ids <id>-rr1..N, no stop gate, no rewindRequire); copy 1 runs the
// prefix (or derive chain start) and takes the snapshot, copies 2..N rewind to it and run only the job's own steps
export function rerunJobs(js: Job[], id: string, times: number): Job[] {
  const j = js.find(x => x.id === id);
  if (!j) { console.error(`--rerun: no job ${id}`); process.exit(2); }
  if (!(Number.isInteger(times) && times >= 2 && times <= 20)) { console.error('--times must be 2..20'); process.exit(2); }
  return Array.from({ length: times }, (_, i) => ({ ...j, id: `${id}-rr${i + 1}`, stopQueueOnFail: undefined, rewindRequire: undefined }));
}
let jobs = selectJobs();
// minutes a repro's steps always take: fixed waitS run to the end even after the window end, only until/waitUntil steps stop
// there (repro-loop.ts runSteps), so the job needs this plus load time (golive-checks-1115 2026-11-15: 31 min of crowd_go
// waits in a 10-min profile hit timeoutMin 30, the timeout kill was reported as a crash)
function fixedStepMin(steps: { waitS?: number; until?: unknown; waitUntil?: unknown }[] = []): number {
  let s = 0;
  for (const t of steps) { if (t.until || t.waitUntil) break; s += t.waitS ?? 0; }
  return s / 60;
}
const REPRO_LOAD_MIN = 3; // load + world ready before the window, measured ~2 min (bp-gf-g7-crowd: 31 min of waits, job 32.8 min)
const REPROS = JSON.parse(readFileSync(H('repros.json'), 'utf8')) as { id: string; save: string; loop?: Loop; steps?: { waitS?: number; until?: unknown; waitUntil?: unknown }[] }[];
const loopOfId = (id?: string) => REPROS.find(r => r.id === id)?.loop;
const loopOf = (j: Job) => { const l = loopOfId(j.run.profile?.repro); return l && withRule(l, j.run.profile?.loopRule); };
const asiPath = (j: Job) => (j.asi === 'tested' ? TESTED_ASI : resolve(ROOT, j.asi));
// a stale out/ build (0.10.1, async without the route gate) once ran as "tested" for 3 days and crashed bp-watch-stalk-worker
// (docs/113 §8.6); "tested" is now the newest master set, so stale = its game-copy file is not the version builds.json names
const SRC_VERSION = SRC_VERSION_RE.exec(readFileSync(join(ROOT, 'native', 'ts3native', 'ts3native.cpp'), 'utf8'))?.[1];
const staleAsi = (j: Job) => {
  if (j.asi !== 'tested' || !existsSync(TESTED_ASI)) return '';
  const v = asiVersion(readFileSync(TESTED_ASI));
  return v === TESTED?.version ? '' : `tested build ${TESTED_REL} is ts3native ${v ?? '?'}, builds.json says ${TESTED?.version}: recopy the master set`;
};
const saveOf = (j: Job) => j.save ?? (j.run.menuMemory ? 'menu' : REPROS.find(r => r.id === j.run.repro)?.save);
const saveFile = (s: string) => (/\.sims3$/i.test(s) ? s : `${s}.sims3`);
// story jobs (docs/171 safety): the game loads Story-<save>-s<seed>, a copy queue.ts makes, never the named save itself
function storyCopy(j: Job, s: string) { // a declaration: --self-check runs before this line
  return !j.run.profile?.story || s === 'menu' || /^Story-/i.test(s) ? s
    : `Story-${s.replace(/\.sims3$/i, '').replace(/[^A-Za-z0-9_-]/g, '_')}-s${(j.run.profile.story as any).seed ?? j.run.profile.seed ?? 1}`;
}
const ageName = (j: Job) => j.run.age?.save ?? `${j.id}-${new Date().toISOString().slice(0, 10)}`;
const tagTaken = (t: string) => {
  const sib = all.map(j => `${queueName}-${new Date().toISOString().slice(0, 10)}-${j.id}`);
  return [join(ROOT, 'probe-out', 'profile'), OUT].some(d => existsSync(d) && readdirSync(d).some(f => tagOwns(t, f, sib)));
};
const tagOf = new Map<Job, string>(); // resolved once per job: every artifact path, the row and the reports share it
const profileTag = (j: Job) => tagOf.get(j) ?? (tagOf.set(j, freeTag(`${queueName}-${new Date().toISOString().slice(0, 10)}-${j.id}`, tagTaken)), tagOf.get(j)!);
const rewindTag = (j: Job, k: number, arm: string) => subTag(profileTag(j), `g${k + 1}${arm ? `-${arm}` : ''}`);
// p: the job's profile, or for one repro of profile.repros that merged with the item (docs/170 §1); extra: session flags
const profileArgs = (j: Job, p: any = j.run.profile!, tag = profileTag(j), extra: string[] = []): string[] => [H('profile-world.ts'), '--tag', tag, '--minutes', String(p.minutes), ...(p.seed !== undefined ? ['--seed', String(p.seed)] : []),
      ...(p.repro ? ['--repro', p.repro] : []), ...(p.loopRule ? ['--loop-rule', JSON.stringify(p.loopRule)] : []),...(p.mainstack ? ['--mainstack', String(p.mainstack)] : []),
      ...(p.ab ? ['--ab', p.ab, '--slice', String(p.slice ?? 2), ...(p.abOnFirst ? ['--ab-on-first'] : []), ...(p.fixedwork ? ['--fixedwork', String(p.fixedwork === true ? 8 : p.fixedwork)] : [])] : []), ...(p.untilCompares ? ['--until-compares', String(p.untilCompares)] : []), ...(p.fixesOff ? ['--fixes-off', p.fixesOff] : []), ...(p.fixesOn ? ['--fixes-on', p.fixesOn] : []), ...(p.taskstall ? ['--taskstall', String(p.taskstall)] : []), ...(p.routelockDiag ? ['--routelock-diag'] : []),
      ...(p.inroom ? ['--inroom'] : []), ...(p.watchstalk ? ['--watchstalk'] : []), ...(p.watchstalk === 'worker' ? ['--watchstalk-worker'] : []), ...(p.livereads2 ? ['--livereads2'] : []), ...(p.f4b ? ['--f4b'] : []), ...(p.vres ? ['--vres'] : []), ...(p.vresDry ? ['--vres-dry', String(p.vresDry)] : []), ...(p.noSamplers ? ['--no-samplers'] : []), ...(p.noFrames ? ['--no-frames'] : []), ...(p.svcSplit ? ['--svcsplit'] : []), ...(p.cameraPan ? ['--camera-pan'] : []), ...(p.profOpts ? ['--prof-opts', JSON.stringify(p.profOpts)] : []), ...(p.quitJobs ? ['--quit-jobs'] : []), ...(p.noEnv ? ['--no-env'] : []), ...(p.envGuard === false ? ['--no-env-guard'] : []), ...(p.story ? ['--story', JSON.stringify(p.story)] : []), ...(Number(j.ini?.['ProbeSnap.Enabled']) || p.noProf ? ['--no-prof'] : []), ...(p.travel ? ['--travel', p.travel] : []), ...(p.loadWorld ? ['--load-world', p.loadWorld] : []), ...(p.fixesRequire ? ['--fixes-require', p.fixesRequire] : []), ...(p.frameLead ? ['--frame-lead', JSON.stringify(p.frameLead)] : []), ...(p.hitchTasks ? ['--hitch-tasks', JSON.stringify(p.hitchTasks)] : []), ...extra];
const runArgs = (j: Job): string[] | null =>
  j.run.script ? [H(j.run.script[0]), ...j.run.script.slice(1)] : j.run.repro ? [H('repro.ts'), 'run', j.run.repro, '--no-load', ...(j.sweepResumeOf ? ['--sweep-resume'] : []), ...(rwCutOf(j) ? ['--steps', `${rwCutOf(j)}:`] : [])] : j.run.saveReload ? [H('save-reload.ts'), ...j.run.saveReload, '--port', values.port!] : j.run.matrix ? [H('save-matrix.ts'), ...j.run.matrix, ...(j.saveMatrix?.fixes ? ['--fixes', j.saveMatrix.fixes] : [])]
    : j.run.profile ? profileArgs(j)
    : j.run.age ? [H('age-save.ts'), '--days', String(j.run.age.days), '--checkpoint', String(j.run.age.checkpoint), '--save', ageName(j), '--port', values.port!,
      '--keep-alive', String(j.run.age.keepAlive ?? -50)] : null;
const SAVES = join(USER, 'Saves');
const BUILDS: Build[] = loadDb(), FIXES_INST = join(USER, 'Mods', 'Packages', 'ts3fixes.package'), FIXES_BUILT = join(ROOT, 'build', 'ts3fixes.package');
const readOr = (p: string) => (existsSync(p) ? readFileSync(p) : null);
const fixesSrc = (j: Job) => (j.fixesPackage ? resolve(ROOT, j.fixesPackage) : FIXES_BUILT);
// after cycle.ts --restart (installs build/ts3fixes.package): the job's shipped package instead; the next restart puts build/ back
const installFixesPackage = (j: Job) => {
  if (!j.fixesPackage) return;
  copyFileSync(fixesSrc(j), FIXES_INST);
  rmSync(join(USER, 'scriptCache.package'), { force: true });
};
const LOG = join(BIN, 'ts3native.log');
// saves an age job would overwrite: <name>.sims3 and <name>-day*.sims3
const ageClash = (j: Job) => { const n = ageName(j).toLowerCase(); return existsSync(SAVES) ? readdirSync(SAVES).filter(f => f.toLowerCase() === `${n}.sims3` || f.toLowerCase().startsWith(`${n}-day`)) : []; };
const DEFAULT_INI = join(configBin(), 'Default.ini'), DEFAULT_INIS = [...new Set([DEFAULT_INI, join(BIN, 'Default.ini')])], S3PP_INI = join(BIN, 'Sims3Performance.ini'), S3SS_TOML = join(USER, 'S3SS', 'S3SS.toml'), DXVK_CONF = join(BIN, 'dxvk.conf'), OPTIONS_INI = join(USER, 'Options.ini'), D3D9_DLL = join(BIN, 'd3d9.dll'), D3D9_BAK = join(BIN, 'd3d9.dll.dxvk-bak'), D3D9_PROXY_LOG = join(BIN, 'd3d9on12-proxy.log');
// sha and asiVersion read pinned builds: unguarded on purpose, unreadable must fail the dry run and the real run
const sha = (p: string) => (existsSync(p) ? createHash('sha256').update(readFileSync(p)).digest('hex').slice(0, 12) : 'missing');
// the Apex asi in Bin, read back for every job (row apexAsi, log line, dry-run line): tests run on our fork build (Rodney 11-19),
// told by the fork install's fork.json asi sha256 (tools/turbo-compat.ts install-copy)
export function apexAsiLabel(asiSha: string | null, fork: { sha?: string; asi?: string } | null): string { // a declaration: the self-check runs above
  return !asiSha ? 'missing' : `${asiSha.slice(0, 12)} (${fork?.asi && asiSha === fork.asi ? `fork ${String(fork.sha).slice(0, 8)}` : 'NOT the fork build'})`;
}
function binApex(): string {
  const p = join(BIN, 'ApexRadiance.asi');
  let fork = null; try { fork = JSON.parse(readFileSync(join(ROOT, 'game-copy', 'rewind-bridge-1119', 'install', 'fork.json'), 'utf8')); } catch { /* no fork install */ }
  return apexAsiLabel(existsSync(p) ? createHash('sha256').update(readFileSync(p)).digest('hex') : null, fork);
}
// docs/170: jobs with the same key need the same game start (what is written before the launch); reuseOf null = reuse off
const reuseOf = (j: Job): ReuseOpts | null => parseReuse(j.reuseSession);
const keyOf = (j: Job) => stableKey({ asi: asiPath(j), sha: sha(asiPath(j)), ini: jobIni(j) ?? {}, fixes: j.fixes ?? null, fixesPackage: j.fixesPackage ?? null, save: saveFile(saveOf(j) ?? ''), ...(isDirect(j) ? { launch: 'direct' } : {}), content: j.content ?? 'as-is', ccSet: j.ccSet ?? null, ccLots: j.ccLots ?? null, modSet: j.modSet ?? null,
  gameArgs: j.gameArgs ?? [], defaultIni: j.defaultIni ?? null, optionsIni: j.optionsIni ?? null, s3ppIni: j.s3ppIni ?? null, s3ssToml: j.s3ssToml ?? null, apexProfiler: j.apexProfiler ?? false, apexToml: j.apexToml ?? null, dxvkConf: j.dxvkConf ?? null, d3d9Dll: j.d3d9Dll ?? null, pin: pinConfig(j.pin) ?? null, ...(j.extraAsi ? { extraAsi: j.extraAsi, extraAsiSha: sha(resolve(ROOT, j.extraAsi.asi)) } : {}), ...(j.agentPackage ? { agent: sha(resolve(ROOT, j.agentPackage)) } : {}) });
const itemsOf = (j: Job): ReproItem[] | null => (j.run.profile?.repros ? reproItems(j.run.profile.repros) : null);
// the next job may take over the running game: reuse on for it, same key, a profile run that can share a load
const canTakeOver = (key: string, next?: Job) => !!next && !!reuseOf(next) && !reuseBlock(next) && keyOf(next) === key;
// docs/270 §30: rewind groups (queue-rewind.ts); keyed with the ini and callSites the group adds, so they never split a group
// docs/270 §41: a Bin whose own bridge pair has rewind mode but no rewindMode line (the player's stock Apex 4.3.6) gets Bin state
// player-rewind after the player record (below, put back with it); rewind is then the default for queues without a "rewind" key
const BRIDGE_CONF = join(BIN, 'bridge.conf'), rwConf = existsSync(BRIDGE_CONF) && REWIND_ON.test(readFileSync(BRIDGE_CONF, 'utf8'));
// a pending player record under an active guard = a killed queue left rewindMode in the conf; the guard restores the player's conf (without it) below, so player-rewind is due
const rwStale = rwConf && !values['dry-run'] && !process.env.TS3_SMOKE_PARENT && process.env.TS3_PLAYER_GUARD !== '0' && playerPending();
const rwPlayer = (!rwConf || rwStale) && !VANILLA && !rewindPairWhy(BIN);
const REWIND = queueRewind(queueJson, process.env, rwPlayer ? 'auto' : undefined), rwBin = rwConf || rwPlayer;
// docs/270 §42: a save "menu" repro job's steps (menu-prefix groups); its key adds the steps up to the first Play (the world and its first load)
const reproSteps = (j: Job): any[] | undefined => j.save === 'menu' && j.run.repro ? REPROS.find(r => r.id === j.run.repro)?.steps : undefined;
const rwBlock = (j: Job) => rewindBlock(j, VANILLA, reproSteps(j));
const rwKey = (j: Job) => keyOf({ ...j, callSites: false, ini: { ...j.ini, ...REWIND_INI } }) + (reproSteps(j) ? `|fold:${j.foldGroup ?? ''}|prefix:${prefixKey(reproSteps(j)!)}|clear:${(j.clearUserDirs ?? []).join(',')}` : '');
// docs/272 §3: queue rewindGroupBySave reorders the whole list (barriers: no-rewind jobs, stopQueueOnFail gates, smoke jobs); the gain line is in every dry run
const rwBarrier = (j: Job) => rwBlock(j) || (j.stopQueueOnFail ? 'stopQueueOnFail' : '') || (/smoke/i.test(j.id) ? 'smoke job' : '');
const BY_SAVE = queueJson?.rewindGroupBySave === true, grouped = groupBySave(all, rwKey, rwBarrier);
const bySaveLine = bySaveGain(all, grouped, rwBarrier, rwKey, BY_SAVE);
if (BY_SAVE) { all.splice(0, all.length, ...grouped); jobs = selectJobs(); }
const rwGroups = rewindGroups(jobs, () => REWIND === 'auto', rwBlock, rwKey);
for (const j of jobs) if (j.rewindRequire && rewindRequireUnmet(jobs, rwGroups, j, j.rewindRequire)) {
  console.error(`${j.id}: rewindRequire ${j.rewindRequire} can never pass: no rewind group with the ${j.rewindRequire === 'snapshot' ? 'next' : 'previous'} job (rewind ${REWIND}${rwBlock(j) ? `, ${rwBlock(j)}` : ', start key differs'})`);
  process.exit(2);
}
// menu-prefix groups: the step cut per group (repro.ts --steps 0:cut before the snapshot, cut: for each job's own steps)
const rwCut = new Map<number, number>();
for (const g of new Set(rwGroups.values())) {
  const ms = jobs.filter(j => rwGroups.get(j) === g);
  if (!reproSteps(ms[0])) continue;
  const c = groupCut(ms.map(j => reproSteps(j)!));
  if (c) rwCut.set(g, c); else for (const j of ms) rwGroups.delete(j); // cannot happen with equal keys; never a group without a cut
}
// docs/270 §51: a job's rewindAt (S1 / S2 / S2b) sets its own cut; the group then holds one snapshot at a time (snapPlan per neighbour pair)
for (const j of all) if (j.rewindAt && !snapCut(REPROS.find(r => r.id === j.run.repro)?.steps ?? [], j.rewindAt)) throw new Error(`${j.id}: rewindAt ${j.rewindAt}: repro ${j.run.repro} has no such point (docs/270 §51)`);
function rwCutOf(j: Job): number { const g = rwGroups.get(j); return g === undefined ? 0 : j.rewindAt ? snapCut(reproSteps(j)!, j.rewindAt) : rwCut.get(g) ?? 0; }
// how j starts after prev kept the game: rewind / derive (rewind + the steps between the cuts + a new snapshot) / fresh; save groups always rewind
const rwPlan = (j?: Job, prev?: Job): 'rewind' | 'derive' | 'leave' | 'fresh' => !j || !prev || !rwGroups.has(j) || rwGroups.get(j) !== rwGroups.get(prev) ? 'fresh'
  : !reproSteps(j) ? 'rewind' : snapPlan({ cut: rwCutOf(prev), steps: reproSteps(prev)! }, { cut: rwCutOf(j), steps: reproSteps(j)!, leave: j.rewindAt === 'Final' });
// the job's own steps leave the world (menu, load, travel) or rewind by themselves (sweep): never with the snapshot held
const rwLeaves = (j: Job) => leavesWorld(reproSteps(j) ?? REPROS.find(r => r.id === j.run.repro)?.steps ?? [], rwCutOf(j));
// docs/370 §220.3a: a member whose own steps (from its cut) go to the menu, load or travel would hold a snapshot there: EA's LoadWorld fails
// (1208z reload failures). It runs fresh instead: out of its group, then groups left without a neighbour are dropped.
// a fold job with rewindAt "Final" reloads on purpose: its snapshot is dropped first (plan 'leave', fold-queue.ts)
for (const j of [...rwGroups.keys()]) {
  const why = j.run.repro && j.rewindAt !== 'Final' ? reloadStepAfter(REPROS.find(r => r.id === j.run.repro)?.steps ?? [], rwCutOf(j)) : '';
  if (why) { console.log(`${j.id}: rewind: not grouped: ${why} would reload with a snapshot held (docs/370 §220.3a); set "rewind": false to silence`); rwGroups.delete(j); }
}
for (const j of [...rwGroups.keys()]) { const n = jobs.indexOf(j); if (rwGroups.get(jobs[n - 1]) !== rwGroups.get(j) && rwGroups.get(jobs[n + 1]) !== rwGroups.get(j)) rwGroups.delete(j); }
const rwSnapName = (j: Job) => j.rewindAt ?? `cut ${rwCutOf(j)}`;
const rwPlanned = rewindSummary({ groups: new Set(rwGroups.values()).size, members: rwGroups.size, jobs: jobs.length, planned: jobs.filter((j, i) => rwPlan(j, jobs[i - 1]) !== 'fresh').length });
if (!values['dry-run'] && rwGroups.size && !rwBin) { log('rewind: Bin state is not apex-rewind (no rewindMode = True in Bin\\bridge.conf): every job starts fresh, no [Rewind] ini added'); rwGroups.clear(); }
const rwIniBefore = new Map([...rwGroups.keys()].map(j => [j, { ini: j.ini, callSites: j.callSites }] as const));
for (const j of rwGroups.keys()) { j.ini = { ...j.ini, ...REWIND_INI }; j.callSites ??= false; }
// docs/370 §81.2: a job with sweepRewind (clouded_sweep) holds its own rewind session in repro.ts for per-lot isolation: same Bin state and
// [Rewind] ini as a group; never in a group (save "menu"), so one serve process per game. No rewind Bin state: the sweep runs as before
const swRw = jobs.filter(j => REWIND === 'auto' && j.sweepRewind && !rwGroups.has(j) && !VANILLA && j.ourMods !== false && !j.d3d9Dll);
if (!values['dry-run'] && swRw.length && !rwBin) { log('rewind: Bin state is not apex-rewind / player-rewind: clouded sweeps run without rewind, no [Rewind] ini added'); swRw.length = 0; }
for (const j of swRw) { rwIniBefore.set(j, { ini: j.ini, callSites: j.callSites }); j.ini = { ...j.ini, ...REWIND_INI }; j.callSites ??= false; }
let rwOff = false, rwFails = 0;
const armRuns: ArmSummary[] = []; // docs/272 §4: this run's per-arm profile data for the A/B summary at the end
const rwRun = { rewinds: [] as number[], fresh: [] as number[], refused: 0, failed: 0 };
// preflight (docs/283): one line per problem for the whole queue, in the first second, --dry-run too
const pinsOptional = !!values['dry-run'] && !!values['no-preflight'];   // a checkout without game-copy (CI) can still check the plan
{
  const pf = preflightProblems(jobs, { edition: LAUNCH === 'ea' || LAUNCH === 'steam' ? LAUNCH : queueJson?.edition, read: p => readFileSync(p), vanilla: VANILLA, root: ROOT, mainRoot: MAIN_ROOT, exists: existsSync, link: (t, l) => symlinkSync(t, l, 'junction'), kind: p => { try { return lstatSync(p).isSymbolicLink() ? 'link' : 'other'; } catch { return 'none'; } }, real: p => realpathSync(p), unlink: p => rmSync(p, { force: true }), mkdir: p => { mkdirSync(p, { recursive: true }); }, log, knownRepros: new Set(REPROS.map(r => r.id)),
    reproIds: j => [j.run.repro, j.run.profile?.repro, ...(j.run.profile?.repros ? reproItems(j.run.profile.repros).map(i => i.id) : [])].filter((x): x is string => !!x) });
  if (/^release-/.test(queueName)) {
    const repo = readFileSync(join(ROOT, 'native', 'ts3native', 'ts3native.ini'), 'utf8'), ea = (LAUNCH === 'ea' || LAUNCH === 'steam' ? LAUNCH : queueJson?.edition) === 'ea';
    pf.push(...releaseIniDiffs(jobs, ea ? eaRcIni() : repo, queueJson?.iniDiffOk ?? {}, j => !j.iniBase ? repo : existsSync(resolve(ROOT, j.iniBase)) ? readFileSync(resolve(ROOT, j.iniBase), 'utf8') : undefined));
  }
  // a timing queue needs the full selftest set on this tree (lane stamps defer TIMING checks, Rodney 2026-12-12); a dry-run only says so
  if (jobs.some(isTimingJob)) { const ts = timingStampProblem(jobs, (() => { try { return treeStamp(ROOT).stamp; } catch { return undefined; } })()); if (ts) (values['dry-run'] ? log(`preflight (real run only): ${ts}`) : pf.push(ts)); }
  if (pf.length) { console.error(pf.map(l => `preflight: ${l}`).join('\n')); console.error(`preflight: ${pf.length} problem(s), ${pinsOptional ? 'ignored (--dry-run --no-preflight)' : 'queue refused before touching the game'}`); if (!pinsOptional) process.exit(2); }
}
// sweep world coverage (docs/370 §222): a queue with a clouded sweep job prints only what differs from docs/data/world-coverage.json; never blocks
if (hookNeeded(jobs)) { const wc = spawnSync(process.execPath, [join(ROOT, 'tools', 'harness', 'world-coverage.ts'), '--quiet'], { cwd: ROOT, encoding: 'utf8', timeout: 60_000, windowsHide: true }); if (wc.stdout?.trim()) log(wc.stdout.trim()); }
for (const j of jobs) {
  if (j.run.repro && !REPROS.some(r => r.id === j.run.repro)) { console.error(`${j.id}: no repro ${j.run.repro} in tools/harness/repros.json`); process.exit(2); }
  if (j.run.profile?.repro && !REPROS.some(r => r.id === j.run.profile!.repro)) { console.error(`${j.id}: no repro ${j.run.profile.repro} in tools/harness/repros.json`); process.exit(2); }
  if (j.run.profile?.repro) {
    const need = fixedStepMin(REPROS.find(r => r.id === j.run.profile!.repro)!.steps) + REPRO_LOAD_MIN;
    if (need > (j.timeoutMin ?? 60)) { console.error(`${j.id}: timeoutMin ${j.timeoutMin ?? 60} < ${need.toFixed(1)} min: repro ${j.run.profile.repro} fixed waits run past the window end (repro-loop.ts runSteps) plus ${REPRO_LOAD_MIN} min load`); process.exit(2); }
  }
  try { if (loopOf(j)) { checkLoop(loopOf(j)); if (j.run.profile!.ab || j.run.profile!.untilCompares) throw new Error('a loop repro takes no profile.ab / untilCompares'); } } catch (e: any) { console.error(`${j.id}: repro ${j.run.profile!.repro}: ${e.message}`); process.exit(2); }
  // a step key the job's runner passes over: a hollow PASS (save-removal-timers-day 2026-12-14); refused here, so --dry-run shows it
  for (const [id, runner] of [[j.run.repro, 'repro'], [j.run.profile?.repro, 'prof'], ...(itemsOf(j) ?? []).map(i => [i.id, 'prof'])] as [string | undefined, 'repro' | 'prof'][]) {
    const e = REPROS.find(r => r.id === id), ig = e ? ignoredKeys(e, runner) : [];
    if (ig.length) { console.error(`${j.id}: repro ${id}: keys the runner ignores: ${ig.join('; ')}`); process.exit(2); }
  }
  for (const it of itemsOf(j) ?? []) {
    if (!REPROS.some(r => r.id === it.id)) { console.error(`${j.id}: profile.repros: no repro ${it.id} in tools/harness/repros.json`); process.exit(2); }
    try { if (loopOfId(it.id)) checkLoop(loopOfId(it.id)); } catch (e: any) { console.error(`${j.id}: repro ${it.id}: ${e.message}`); process.exit(2); }
  }
  if (!saveOf(j)) { console.error(`${j.id}: no save`); process.exit(2); }
  const noWorld = [j.run.repro, j.run.profile?.repro, ...(itemsOf(j) ?? []).map(it => it.id)].flatMap(id => id ? missingWorlds(REPROS.find(r => r.id === id)?.steps, f => worldInstalled(f, USER, dirname(dirname(BIN))) || existsSync(join(WORLD_STORE, f)) /* staged at the start */ || (!!j.atlasSet && f === setWorld(j.atlasSet) && existsSync(stagedWorldPath(j.atlasSet)))) : []);
  if (noWorld.length) { console.error(`${j.id}: world not installed: ${[...new Set(noWorld)].join(', ')} not in ${join(USER, 'InstalledWorlds')} nor the game's GameData worlds (node tools/world-gen.ts install game-copy/worlds/...)`); if (!pinsOptional) process.exit(2); }
  const pinMiss = versionPinMiss(j, BUILDS as { name: string; version?: string }[]);
  if (pinMiss) { console.error(`${j.id}: ${pinMiss}`); process.exit(2); }
  const tuneMiss = tuningPinMiss(j, BUILDS as { name: string; tuning?: Record<string, unknown> }[]);
  if (tuneMiss) { console.error(`${j.id}: ${tuneMiss}`); process.exit(2); }
  if (j.fixesBuild && !BUILDS.some(b => b.name === j.fixesBuild && b.kind === 'ts3fixes')) { console.error(`${j.id}: fixesBuild ${j.fixesBuild} is not a ts3fixes entry in docs/data/builds.json (node tools/builds.ts list)`); process.exit(2); }
}

// docs/410 §4 (--dry-run only): static reachability per job: save / world / agent ops exist, hollow-repro risk. ERROR stops the dry run (exit 2), WARN is printed.
if (values['dry-run']) {
  const agentOps = agentOpsFrom(join(ROOT, 'mods', 'ts3agent', 'src')); let errs = 0;
  // saves an earlier job writes (writtenSaves); "savesFromEarlierQueue" = saves an earlier queue of the chain writes (dry run only; a missing one still N/As the job at start)
  const made = new Set<string>(((queueJson.savesFromEarlierQueue as string[] | undefined) ?? []).map(saveFile));
  for (const j of jobs) {
    // a wrong-edition asi loads but skips everything (swrenew snb-on, 12-28); a missing file is left to the job's own refusal
    if (j.asi && j.asi !== 'none' && existsSync(asiPath(j))) {
      const asiName = j.asi === 'tested' ? TESTED_REL : j.asi, asi = readFileSync(asiPath(j));
      const why = eaEditionProblem(asiName, asi, queueJson.edition === 'ea'), unsure = noEditionString(asiName, asi);
      if (why) { console.log(`edition: ERROR ${j.id}: ${why}`); errs++; }
      else if (unsure) console.log(`edition: ${j.id}: ${unsure}`);
    }
    const ids = [j.run.repro, j.run.profile?.repro, ...(itemsOf(j) ?? []).map(it => it.id)].filter((x): x is string => !!x);
    const sv = saveOf(j);
    for (const id of ids.length ? ids : [undefined]) {
      for (const r of reachProblems(sv, id ? REPROS.find(x => x.id === id)?.steps : undefined, { agentOps, saveOk: n => existsSync(join(SAVES, saveFile(n))) || existsSync(join(SAVE_STORE, saveFile(n))) /* staged at the start */ || made.has(saveFile(n)),
        worldOk: w => worldInstalled(w, USER, dirname(dirname(BIN))) || existsSync(join(WORLD_STORE, w)) || (!!j.atlasSet && w === setWorld(j.atlasSet)) })) {
        console.log(`reach: ${r.level} ${j.id}${id ? ` (${id})` : ''}: ${r.msg}`); if (r.level === 'ERROR' && !(pinsOptional && /^world .* not installed/.test(r.msg))) errs++;
      }
    }
    for (const n of writtenSaves(j, REPROS)) made.add(saveFile(n));
  }
  for (const m of namedRegexErrors(jobs, REPROS)) { console.log(`reach: ERROR regex: ${m}`); errs++; }
  console.log(`reach: ${errs} error(s)`); if (errs) process.exit(2);
}

// Keyboard/chassis RGB off while the queue runs (night runs in a dark room): Alienware Command Center turns the lights back
// on, so alienfx-cli (AlienFX Tools, if installed) sets them to black every minute. TS3_LIGHTS=on skips it.
const AFX = join(process.env.LOCALAPPDATA ?? '', 'AlienFX Tools', 'alienfx-cli.exe');
if (!values['dry-run'] && process.env.TS3_LIGHTS !== 'on' && existsSync(AFX)) {
  const lightsOff = () => { try { execFileSync(AFX, ['setall=0,0,0'], { stdio: 'ignore', timeout: 15000, windowsHide: true }); } catch { /* next tick retries */ } };
  lightsOff();
  setInterval(lightsOff, 60000).unref();
}
// Spotify costs CPU beside timing runs: stopped at night-run starts (TS3_NIGHT=1) or with --close-spotify (Rodney 2026-10-24);
// daytime runs keep his work apps (Rodney 2026-10-26); other apps stay behind night-run.ts --close
if (!values['dry-run'] && (process.env.TS3_NIGHT === '1' || values['close-spotify'])) {
  const spotify = () => { try { return execFileSync('tasklist', ['/NH', '/FI', 'IMAGENAME eq Spotify.exe'], { windowsHide: true }).toString().split(/\r?\n/).filter(l => /^Spotify\.exe/i.test(l)).length; } catch { return 0; } };
  const n = spotify();
  if (n) { try { execFileSync('taskkill', ['/F', '/T', '/IM', 'Spotify.exe'], { windowsHide: true, stdio: 'ignore', timeout: 15000 }); } catch { /* checked below */ } }
  log(n ? `Spotify: ${n} processes stopped${spotify() ? ` (${spotify()} still running)` : ''}` : 'Spotify: not running');
}
let fixesSrcAt = 0; // last commit time of the ts3fixes source (ms), for the stale package pin warning
try { fixesSrcAt = 1000 * Number(execFileSync('git', ['-C', ROOT, 'log', '-1', '--format=%ct', '--', 'mods/ts3fixes', 'tools/setup/build-fixes.ts'], { windowsHide: true }).toString().trim()); } catch { /* not a repo */ }
const pairs = [...pairWarnings(all), ...pinWarnings(all, SRC_VERSION, p => (existsSync(resolve(ROOT, p)) ? asiVersion(readFileSync(resolve(ROOT, p))) : undefined),
  p => existsSync(resolve(ROOT, p)) && statSync(resolve(ROOT, p)).mtimeMs < fixesSrcAt)];
const iniRefuse = VANILLA ? [] : iniPinRefusals(all, SRC_VERSION, p => (existsSync(resolve(ROOT, p)) ? asiVersion(readFileSync(resolve(ROOT, p))) : undefined));
if (iniRefuse.length && !values['dry-run']) { console.error(iniRefuse.map(r => `refusing to start: ${r}`).join('\n')); process.exit(2); }
// quality gate (AGENTS.md "Build lane quality gate"): a queue naming "gateBranch" (the lane branch its build comes from) starts only when
// tools/harness/gate-check.ts passed on the sha the pinned package set was built and gated from (gate-stamp.ts; the branch tip may move on); "gateWaived": "<reason>" skips it.
// Queues without gateBranch (master-set builds, harness-only) are not checked: the merger gates every input branch before the fold.
if (typeof queueJson?.gateBranch === 'string' && !values['dry-run']) {
  const gb: string = queueJson.gateBranch;
  if (typeof queueJson.gateWaived === 'string' && queueJson.gateWaived.trim()) console.log(`gate: ${gb} waived: ${queueJson.gateWaived}`);
  else {
    const r = queueGate(ROOT, gb, pinsOf(jobs as any[], v => v === 'tested' ? TESTED_ASI : resolve(ROOT, v), queueJson.agentPackage));
    if (!r.ok) { console.error(`refusing to start: no gate pass for the sha the pinned set of ${gb} was built from: ${r.line}; node tools/harness/gate-check.ts --branch ${gb}`); process.exit(2); }
    console.log(`gate: ${r.line}`);
  }
}

// measurement smoke (header): planned here so --dry-run shows it, run below before the queue touches the machine
const smoke = values['no-smoke'] || timingMinutes(jobs) <= SMOKE_OVER_MIN ? null : smokeJob(queueJson, jobs);
const smokeHeavy = smoke ? [...jobs.filter(isTimingJob), smoke].flatMap(j => heavyTools(j, readFileSync(REPO_INI, 'utf8')).map(t => `${j.id}: ${t}`)) : [];
let harnessCommit = '';
try { harnessCommit = execFileSync('git', ['-C', ROOT, 'log', '-1', '--format=%H', '--', 'tools/harness'], { windowsHide: true }).toString().trim(); } catch { /* not a repo */ }
const smokeAgent: string | undefined = VANILLA ? undefined : smoke?.agentPackage ?? queueJson.agentPackage ?? values['agent-package']; // a declared smoke has no pin of its own
// shortcut: uncommitted harness edits do not change the key, upgrade if smoke runs from a dirty tree ever matter
const smokeKey = smoke ? createHash('sha256').update(readFileSync(resolve(file))).update(existsSync(asiPath(smoke)) ? readFileSync(asiPath(smoke)) : 'no asi').update(smokeAgent ? sha(resolve(ROOT, smokeAgent)) : 'no agent').update(harnessCommit).digest('hex') : '';
const SMOKE_CACHE = join(OUT, 'smoke-cache.json');
const smokeCache: Record<string, { at: string }> = (() => { try { return JSON.parse(readFileSync(SMOKE_CACHE, 'utf8')); } catch { return {}; } })();
const smokeLine = smoke ? `measurement smoke ${smoke.id} (${smoke.run.profile!.minutes} min) before ${timingMinutes(jobs)} timing minutes${smokeCache[smokeKey] ? `: passed ${smokeCache[smokeKey].at}, skipped` : ''}${smokeHeavy.length ? `; heavy tools on, the queue would stop: ${smokeHeavy.join(', ')}` : ''}`
  : `measurement smoke: none (${values['no-smoke'] ? '--no-smoke' : `${timingMinutes(jobs)} timing minutes <= ${SMOKE_OVER_MIN}`})`;
const backupFull = jobs.some(j => !!j.run.matrix); // save-matrix jobs test the save path: full user-folder copy

if (values['dry-run']) {
  console.log(`queue ${queueName}: ${jobs.length} of ${all.length} jobs (dry run, nothing touched)`);
  if (VANILLA) console.log(`  vanilla mode (docs/236): ${existsSync(join(vanillaSpec().stash, 'manifest.json')) ? 'stash already installed: read back only, left in place' : `vanilla.ts install at the start (agent ${vanillaSpec().agent ?? '** TS3_AGENT_PACKAGE unset: a real run refuses **'}), restore at the end`}; N/A per row: ${VANILLA_NA.join(', ')}`);
  console.log(`  ${smokeLine}`);
  console.log(`  ${bySaveLine}${BY_SAVE ? `; order now: ${jobs.map(j => j.id).join(', ').slice(0, 600)}` : ''}`);
  if (swRw.length) console.log(`  clouded sweep rewind (docs/370 §81.2): ${swRw.map(j => j.id).join(', ')} hold their own rewind session per lot${rwBin ? `${rwPlayer ? ' (Bin state player-rewind at the start)' : ''}, [Rewind] ini added` : '; Bin state is not apex-rewind / player-rewind now: a real run sweeps without rewind'}`);
  console.log(`  rewind ${REWIND}: ${rwPlanned}${rwGroups.size && !rwBin ? '; Bin state is not apex-rewind now: a real run would start every job fresh' : rwGroups.size && rwPlayer ? '; Bin state player-rewind at the start (rewindMode = True and rewindMaxKeptMB = 4096 in both bridge.conf, put back at the end)' : ''}`);
  if (stale) console.log(`** a real run would refuse to start: ${stale}`);
  if (strayAsi(BIN).length) console.log(`** a real run would refuse to start: Bin holds ${strayAsi(BIN).join(', ')} (not a Bin-state module, no Bin/extra-asi.queue.json names it)`);
  for (const r of iniRefuse) console.log(`** a real run would refuse to start: ${r}`);
  if (existsSync(ourModsMf())) console.log(`** ts3native + ts3fixes are in the stash of an unfinished run (${ourModsSpec().stash}): a real run restores them first`);
  for (const w of pairs) console.log(`** ${w}`);
  let dryKey = '', dryWin = 0, dryPrev = '';
  for (const [di, j] of jobs.entries()) {
    const a = asiPath(j), s = saveOf(j)!, r = runArgs(j);
    console.log(`\n${j.id}${j.note ? ` - ${j.note}` : ''} (timeout ${j.timeoutMin ?? 60} min)`);
    console.log(`  0 Bin ApexRadiance.asi now: ${liveRead('Bin ApexRadiance.asi', true, binApex)} (the chain sets the queue's Bin state before the run)`);
    // docs/170: the game of the job before is taken over when both have reuse on, the same game start and the window budget left
    const rg = rwGroups.get(j), plan = rwPlan(j, jobs[di - 1]), rwPrev = plan !== 'fresh', rwNext = rwPlan(jobs[di + 1], j) !== 'fresh';
    if (rwCutOf(j)) console.log(`  0 snapshot plan (docs/270 §51): needs ${rwSnapName(j)} (steps 0-${rwCutOf(j) - 1}); start: ${plan === 'rewind' ? `rewind to ${rwSnapName(jobs[di - 1])}` : plan === 'derive' || plan === 'leave' ? `rewind to ${rwSnapName(jobs[di - 1])} + steps ${rwCutOf(jobs[di - 1])}-${rwCutOf(j) - 1} (${plan}), drop ${rwSnapName(jobs[di - 1])}${plan === 'leave' ? ' first' : ''}` : `fresh + steps 0-${rwCutOf(j) - 1}`}; after: ${rwNext ? `${plan === 'rewind' ? 'keep' : 'take'} snapshot ${rwSnapName(j)} for ${jobs[di + 1].id} (${rwPlan(jobs[di + 1], j)})` : 'no snapshot kept (the next job starts fresh)'}`);
    const ro = reuseOf(j), key = keyOf(j), items = itemsOf(j), reused = rwPrev || (!!ro && !reuseBlock(j) && key === dryKey && dryWin < ro.maxJobs);
    if (rwPrev) console.log(`  0 start: rewind to the snapshot after the load (rewind group ${rg}; refused or failed -> close + fresh load, row.start says which); steps 1-6 skipped`);
    else if (rwNext) console.log(`  0 start: fresh; after the load a rewind snapshot for the next job(s) of rewind group ${rg} (ini + ${Object.entries(REWIND_INI).map(([k, v]) => `${k}=${v}`).join(', ')}, callSites off)`);
    else if (REWIND === 'auto') console.log(`  0 start: fresh (no rewind: ${rwBlock(j) || 'game start differs from its neighbours'})`);
    if (rwCutOf(j)) console.log(`  0 rewind group ${rg} (${j.run.repro}, menu prefix): ${rwPrev ? 'after the rewind' : 'after the game start'}: clearUserDirs files ${rwPrev ? 'put back to the snapshot copy' : 'cleared'}; ${plan === 'rewind' ? '' : plan === 'derive' || plan === 'leave' ? `repro steps ${rwCutOf(jobs[di - 1])}-${rwCutOf(j) - 1} (--steps ${rwCutOf(jobs[di - 1])}:${rwCutOf(j)}, ts3native.log lines kept as part of the prefix)${rwNext ? ', then the new snapshot' : ''}; ` : `repro steps 0-${rwCutOf(j) - 1} (the shared prefix)${rwNext ? ', then the snapshot (+ copy of clearUserDirs files)' : ''}; `}ts3native.log copy = start-up + prefix lines + this job's own; then steps ${rwCutOf(j)}-${reproSteps(j)!.length - 1} (--steps ${rwCutOf(j)}:); a refused/failed rewind -> fresh start to the menu + the prefix again + a new snapshot`);
    if (rwNext) console.log(`  0 rewound after this job: profile-world --rewind-next (no frames session, no repro save; docs/270 §36-37)`);
    if (!rwPrev) console.log(`  0 session: ${reused ? `reuses the game of ${dryPrev} (window #${dryWin} since load, if its carry-over check passes: switches back to the load values, drift within ${JSON.stringify(ro)}); steps 1-6 skipped`
      : `fresh game start + load${ro && reuseBlock(j) ? ` (no reuse: ${reuseBlock(j)})` : ro && dryKey && key !== dryKey ? ' (game start differs from the job before)' : ro && dryKey ? ` (maxJobs ${ro.maxJobs} reached)` : ''}`}`);
    dryWin = (reused ? dryWin : 0) + (items?.length ?? 1); dryKey = ro && !reuseBlock(j) ? key : ''; dryPrev = j.id;
    if (!reused) {
    if (CONTENT[j.content ?? 'as-is'].length) {
      const n = contentFiles(join(USER, 'Mods'), contentSets(j.content!), fixFiles(FIXES_STATE, CONTENT[j.content!])).length;
      console.log(`  0 content ${j.content}: game closed, manifest, move ${n} packages now in Mods (${CONTENT[j.content!].join(' + ')} sets) to ${CONTENT_STASH}; cache-clear; back + cache-clear after the job`);
    }
    if (j.ccSet) {
      const n = ccSetReady(j.ccSet) ? ccPlan(j.ccSet).files.length : 0;
      console.log(`  0 ccSet ${[j.ccSet].flat().join(' + ')}: ${n ? `game closed, manifest, move ${n} packages to ${CC_DIR}; cache-clear; back to the set + cache-clear after the job` : '** MISSING or empty: make it with tools/cc-gen.ts; the job refuses before touching the game **'}`);
    }
    if (j.atlasSet) console.log(`  0 ${atlasSetPlan(j.atlasSet, USER)}`);
    if (j.modSet) {
      const inUse = ccSetReady(j.modSet) ? 0 : setInUse(j.modSet);
      const files = ccSetReady(j.modSet) ? ccPlan(j.modSet).files : [], clash = modClash(join(USER, 'Mods', 'Packages'), files, MOD_DIR);
      const msp = files.length ? modSetProblem(join(ROOT, j.modSet)) : '';
      console.log(`  0 modSet ${j.modSet}: ${inUse ? `${inUse} packages in ${MOD_DIR} for a running job (manifest names this set); they go back before this job starts`
        : !files.length ? '** MISSING or empty: build it with tools/mod-set.ts build; the job refuses before touching the game **'
        : msp ? `** REFUSED: ${msp} **`
        : clash.length ? `** REFUSED: already under Mods/Packages: ${clash.slice(0, 5).join(', ')}${clash.length > 5 ? ` +${clash.length - 5}` : ''} **`
        : `game closed, manifest, move ${files.length} packages to ${MOD_DIR}; cache-clear; inventory -> ${queueName}-<date>-${j.id}-modset.txt (set files, offload-override-scan --summary, script assemblies line); back + cache-clear after the job`}`);
    }
    if (j.ccLots) {
      const n = existsSync(join(ROOT, j.ccLots)) ? lotFiles(join(ROOT, j.ccLots)).length : 0;
      console.log(`  0 ccLots ${j.ccLots}: ${n ? `manifest ${LOTS_MANIFEST}, copy ${n} lots into ${LIBRARY}; deleted after the job` : '** MISSING or empty: make it with tools/cc-lot-gen.ts; the job refuses before touching the game **'}`);
    }
    console.log(`  1 node tools/harness/cycle.ts --restart`);
    if (VANILLA) console.log('  2 vanilla read-back (no *.asi, no ts3native.*, no ts3fixes, agent/wininet/d3d9 sha): a miss FAILs before the game starts; no asi, ini or ts3fixes copy');
    else if (j.ourMods === false) {
      const miss = community().filter(c => !existsSync(join(BIN, c)));
      console.log(`  2 ourMods false: move Bin/ts3native.asi + .ini + .log + autshadow.jsonl, Mods/Packages/ts3fixes*.package, scriptCache.package to ${ourModsSpec().stash} (manifest first, sha read back); no asi, ini or ts3fixes copy`);
      console.log(`  2 stays loaded: ${community().join(', ')}, the other Mods, ts3agent + ts3-nointro packages, Frida probe${miss.length ? `  ** MISSING: ${miss.join(', ')}: the job refuses **` : ''}`);
      console.log('  8 proof: FAIL if Bin/ts3native.log appears, /native answers, ts3fixes.applied is set or a patches counter rises; moved back + sha read back in every outcome');
    } else {
    console.log(`  2 asi ${j.asi === 'tested' ? 'tested build' : j.asi}${existsSync(a) ? '' : '  ** MISSING: the job refuses before touching the game **'}${staleAsi(j) ? `  ** STALE: ${staleAsi(j)}; the job refuses **` : ''} -> Bin/ts3native.asi`);
    // build check (what a real run verifies before the game starts; cycle.ts installs build/ts3fixes.package)
    if (existsSync(a)) {
      const ac = asiCheck(BUILDS, readFileSync(a), j.asi, readFileSync(a));
      console.log(`  2 build check: asi sha256 ${ac.sha.slice(0, 12)} = ${ac.names.join(', ') || 'not in DB'}, ts3native ${ac.version ?? '?'} (ts3native.log first line must say it)${ac.fails.length ? `  ** ${ac.fails.join('; ')}: the job refuses **` : ''}`);
    }
    const built = readOr(fixesSrc(j)), inst = readOr(FIXES_INST);
    if (j.fixesPackage) console.log(`  1 ts3fixes.package = ${j.fixesPackage} (${built ? createHash('sha256').update(built).digest('hex').slice(0, 12) : '** MISSING: the job refuses **'}) over the build/ copy, script cache cleared`);
    const fc = built ? fixesCheck(BUILDS, built, { name: j.fixesBuild, built })
      : { fails: [`${j.fixesPackage ?? 'build/ts3fixes.package'} missing (cycle.ts installs build/; node tools/setup/build-fixes.ts)`], names: [], digest: undefined, expected: (BUILDS.find(b => b.name === j.fixesBuild) as any)?.tuningDigest as string | undefined };
    let instT = 'missing';
    try { if (inst) instT = packageTuning(inst).digest.slice(0, 12); } catch (e: any) { instT = e.message; }
    console.log(`  2 build check: ts3fixes expected ${j.fixesBuild ?? j.fixesPackage ?? 'build/ts3fixes.package'} tuning ${fc.expected?.slice(0, 12) ?? '?'}; ${j.fixesPackage ? 'package' : 'build/'} tuning ${fc.digest?.slice(0, 12) ?? 'missing'} (${fc.names.join(', ') || 'not in DB'}); installed now ${instT}${fc.fails.length ? `  ** once cycle.ts installs build/: ${fc.fails.join('; ')}: the job refuses **` : ''}`);
    }
    console.log(`  2 save guard: ${guardedSaves(s).map(n => `${n} ${liveRead(`hash of save ${n}`, true, () => hashSave(join(SAVES, n)))}`).join(', ')} hashed before and after; a change FAILs the job and stops the queue`);
    const ji = jobIni(j);
    if (callSitesOffNote(j)) console.log(`  3 ${callSitesOffNote(j)}`);
    if (!noOurs(j)) console.log(`  3 Bin/ts3native.ini = ${j.iniBase ? `iniBase ${j.iniBase}` : dogfoodOn(j) ? `repo ini, dogfood base (${DOGFOOD!.id})` : 'repo ini'}${Object.keys(ji ?? {}).length ? ` + ${Object.entries(ji!).map(([k, v]) => `${k}=${v}`).join(', ')}` : ' (unchanged)'}`);
    if (j.run.worldimage && !existsSync(String(ji!['WorldImage.Helper']))) console.log(`  3 ** helper MISSING: build native\\worldimage\\build.cmd; the job refuses before touching the game **`);
    if (j.defaultIni) console.log(`  3 ${DEFAULT_INI} + ${Object.entries(j.defaultIni).map(([k, v]) => `${k}=${v}`).join(', ')}   (original kept at Default.ini.queue-bak, each key read back, put back after the job)${existsSync(DEFAULT_INI + INI_BAK) ? '  ** Default.ini.queue-bak PENDING **' : ''}`);
    if (j.optionsIni) console.log(`  3 <user>/Options.ini + ${Object.entries(j.optionsIni).map(([k, v]) => `${k}=${v}`).join(', ')}   (put back after the job)`);
    if (j.extraAsi) console.log(`  3 extraAsi Bin/${basename(j.extraAsi.asi)} from ${j.extraAsi.asi} (sha256 ${sha(resolve(ROOT, j.extraAsi.asi))})${j.extraAsi.sha256 ? (existsSync(resolve(ROOT, j.extraAsi.asi)) && createHash('sha256').update(readFileSync(resolve(ROOT, j.extraAsi.asi))).digest('hex') === j.extraAsi.sha256.toLowerCase() ? ', pin ok' : '  ** NOT THE PINNED sha256 **') : ', no pin'}${[basename(j.extraAsi.asi), extraIni(basename(j.extraAsi.asi))].filter(f => existsSync(join(BIN, f)) && !extraOwned(extraMarker(BIN)).includes(f)).map(f => `  ** ${f} ALREADY IN Bin **`).join('')} + ini ${Object.entries(j.extraAsi.ini ?? {}).map(([k, v]) => `${k}=${v}`).join(', ') || '(empty)'}; log rules ${Object.keys(j.extraAsi.logRequire ?? {}).length} required, ${Object.keys(j.extraAsi.logForbid ?? {}).length} forbidden   (removed after the job)`);
    if (j.s3ppIni) console.log(`  3 Bin/Sims3Performance.ini + ${Object.entries(j.s3ppIni).map(([k, v]) => `${k}=${v}`).join(', ')}   (put back after the job)`);
    if (j.d3d9Dll) console.log(`  3 Bin/d3d9.dll replaced by ${j.d3d9Dll}${existsSync(join(ROOT, j.d3d9Dll)) ? '' : '  ** MISSING **'}   (DXVK dll saved as d3d9.dll.dxvk-bak, put back and read back after the job)`);
    if (j.dxvkConf) console.log(`  3 Bin/dxvk.conf + ${Object.entries(j.dxvkConf).map(([k, v]) => `${k} = ${v}`).join(', ')}${existsSync(DXVK_CONF) ? '' : '  ** MISSING **'}   (put back after the job)`);
    if (j.s3ssToml) console.log(`  3 S3SS/S3SS.toml + ${Object.entries(j.s3ssToml).map(([k, v]) => `${k}=${v}`).join(', ')}${existsSync(S3SS_TOML) ? '' : '  ** MISSING **'}   (put back after the job)`);
    if (j.apexToml) console.log(`  3 Apex Radiance/ApexRadiance.toml + ${Object.entries(j.apexToml).map(([k, v]) => `${k}=${v}`).join(', ')}${existsSync(APEX_TOML) ? '' : '  ** MISSING **'}   (put back after the job)`);
    if (j.apexProfiler) console.log(`  3 Apex Radiance/ApexRadiance.toml + ${Object.entries(APEX_PROFILER_KEYS).map(([k, v]) => `${k}=${v}`).join(', ')}${existsSync(APEX_TOML) ? '' : '  ** MISSING **'}   (put back after the job; Developer Apex build only)`);
    if (j.routingFailFast) console.log(`  5 ${describeFailFast(j.routingFailFast)}`);
    if (j.needs) console.log(`  5 needs ${j.needs.join(', ')}: offline ${offlineFails(j).join('; ') || 'ok or not decidable offline'}; in-game abort HOLLOW-PRE`);
    if (j.earlyGates) console.log(`  5 ${describeGates(j.earlyGates)}`);
    if (j.logRequire && j.run.profile?.repro && j.checkAt !== 'end') console.log(`  5 early logRequire: at expectLog steps and the repro end (0-line rules) a missing line stops the job (FAIL early)${j.checkAt ? `; end only: ${Object.keys(j.checkAt).join(', ')}` : ''}`);
    if (j.agentPackage) console.log(`  0 agentPackage ${j.agentPackage}: ${existsSync(resolve(ROOT, j.agentPackage)) ? `${sha(resolve(ROOT, j.agentPackage))} -> build/ts3agent.package, put back at the end; builds.json: ${(d => d.text ? (d.refuse ? `** MISMATCH: ${d.text}, the job refuses **` : `WARN ${d.text}`) : 'registered, sha256 matches')(agentDb(j.agentPackage))}` : '** MISSING: the job refuses before touching the game **'}`);
    if (j.expectFail) console.log('  6 expectFail: a FAIL row is a PASS as expected (no rerun), a PASS row is a FAIL');
    if (j.stopQueueOnFail || values['stop-on-fail']) console.log('  9 stopQueueOnFail: a FAIL row stops the queue (STOP: line)');
    if (j.crashHunt) console.log('  9 crashHunt: crashes do not stop the queue (crash bisect)');
    if (j.fixes?.install?.length) console.log(`  4 node tools/setup/install-fixes.ts install --only ${j.fixes.install.join(',')}   (uninstalled after the job)`);
    if (j.fixes?.uninstall?.length) console.log(`  4 node tools/setup/install-fixes.ts uninstall --only ${j.fixes.uninstall.join(',')}   (reinstalled after the job)`);
    console.log(`  5 python tools/probe/ts3probe.py serve --launch${j.probeTestSqueeze ? " --test-squeeze (TEST-ONLY address-space squeeze allowed, released on probe unload)" : ""}${isDirect(j) ? ` --world ${saveFile(storyCopy(j, s))}` : ''} -- ${launchArgs(j.gameArgs).join(' ')}   (child, killed at job end)${isDirect(j) ? `; launch direct: TS3W.exe ... -worldFile:"${saveFile(storyCopy(j, s))}"${LAUNCH === 'steam' ? ' through steam://run/47890//' : ', SteamAppId=47890 unless set'}` : ''}${LAUNCH === 'ea' ? `; TS3_LAUNCH=ea: ${EA_LAUNCHER} ${EA_URI}, then waits for ${GAME_EXE} (game args are not passed)` : ''}`);
    console.log(`  5 ${describePin(pinConfig(j.pin, process.env, undefined, isTimingJob(j)))}; machine load every 30 s -> ${queueName}-<date>-${j.id}-machine.jsonl (noise verdict in the note)${j.run.profile ? (j.noiseCheck === false ? '; early noise check off (noiseCheck false)' : '; early noise check ~2.5 min in: other CPU >= 10% or clock drop stops the job; noisy -> rerun once as ' + (j.rerunOf ? 'none (this is the rerun)' : `${j.id}-rerun`) + ' at the end') : ''}`);
    if (storyCopy(j, s) !== s) console.log(`  6 copy Saves/${saveFile(s)} -> Saves/${saveFile(storyCopy(j, s))}   (story scratch copy, replaced each job; the Baseline file is only read)`);
    console.log(`  6 ${s === 'menu' ? 'wait for the main menu (agent ping)' : `node tools/harness/cycle.ts --save ${saveFile(storyCopy(j, s))}${isDirect(j) ? ' --direct   (no main menu, no load_save: waits for the world, reads load_file back, FAIL at the menu; needs its "direct load:" line)' : ''}`}`);
    }
    if (items) items.forEach((it, k) => {
      const p = { ...j.run.profile, ...it, repro: it.id }, l = loopOfId(it.id);
      console.log(`  7 repro ${k + 1}/${items.length} ${it.id} -> tag ${subTag(profileTag(j), it.id)}, cap ${p.minutes} min${l ? `, stop rule ${ruleText(l.until)}` : ''}${it.nativeRequire ? `, nativeRequire ${it.nativeRequire}` : ''}${p.fixesRequire ? `, fixesRequire ${p.fixesRequire}` : ''}${p.hitchTasks ? `, hitchTasks ${JSON.stringify(p.hitchTasks)}` : ''}${p.frameLead ? `, frameLead ${JSON.stringify(p.frameLead)}` : ''}`);
      if (k < items.length - 1) console.log(`    carry-over check (switches back, drift within ${JSON.stringify(ro ?? REUSE_DEFAULTS)}), reload on failure`);
    });
    if (j.run.age) { let c: string[] = []; liveRead('saves listing', true, () => { c = ageClash(j); return ''; }); console.log(`  7 saves ${ageName(j)}-dayN every ${j.run.age.checkpoint} sim days, final ${ageName(j)}; per checkpoint size/types/save ms/memory -> ${queueName}-<date>-${j.id}-age.csv${c.length ? `  ** REFUSED: would overwrite ${c.join(', ')} **` : ''}`); }
    if (!items) console.log(`  7 ${r ? `node ${r.map(x => x.replace(ROOT + '\\', '').replace(/\\/g, '/')).join(' ')}` : j.run.soak ? `soak ${j.run.soak.minutes} min at ${j.run.soak.speed ?? 'ultra'} (autopilot + watchdog.ts)`
      : j.run.routelock ? `routelock ${j.run.routelock.minutes} min at ${j.run.routelock.speed ?? 'ultra'}: autopilot, /routelock?start=1, watchdog.ts, /routelock?stop=1 -> row.routelock`
      : j.run.rewindGames ? `rewindGames: refuse unless rewindReady (NvRemixBridge.exe, bridge.conf rewindMode = True, [Rewind] Park/Offline on); park, pause, probe agent out, rewindSession snapshot (queue-rewind.ts), agent back${existsSync(REWIND_EXE) ? '' : '  ** rewind-spike.exe MISSING: tools\\harness\\rewind\\build.cmd; the job refuses **'}`
      : j.run.worldimage ? `worldimage: require 'OK   world image' in ts3native.log; autopilot ${j.run.worldimage.speed ?? 'normal'}, settle ${j.run.worldimage.settleS ?? 60} s; ${j.run.worldimage.captures} x (write <OutDir>\\request, wait for the new wi-* folder's header.txt 'loose' line: progress check every 30 s, 2 misses = FAIL; gap ${j.run.worldimage.gapS ?? 30} s) -> row.worldimage (stall ms, MB, loose, lock owners, G3-1 statics read)` : `menu memory after ${j.run.menuMemory?.waitS ?? 60} s${j.run.menuMemory?.draws ? `, ${j.run.menuMemory.draws} RandomGen draws` : ''}`}`);
    const rgm = j.run.rewindGames;
    if (rgm) rewindArms(rgm.n, rgm.ab).forEach((arm, k) => console.log(`  7 game ${k + 1}/${rgm.n}${arm ? ` ${arm}` : ''}: ${k ? 'park, pause, probe agent out, rewind, agent back (code 2/3: reload + new snapshot, row marked); ' : ''}node ${profileArgs(j, rewindGameProfile(rgm.profile, rgm.ab, arm), rewindTag(j, k, arm)).map(x => x.replace(ROOT + '\\', '').replace(/\\/g, '/')).join(' ')}; counters + ts3native.log slice -> <tag>-counters.json, <tag>-ts3native.log`));
    if (j.saveMatrix?.fixes === 'shipped') console.log(`  7 release mode (save-matrix.ts --fixes shipped); when its reload case is pending: for ON then OFF save: close game, cycle.ts --restart, asi + ini (+ fixesPackage) again, probe, cycle.ts --save <it>, save-matrix.ts --reload-check [--off]`);
    if (loopOf(j)) { const l = loopOf(j)!; console.log(`  7 stop rule: ${ruleText(l.until)} (fixed before the run), arms ${l.arms.join(',')} repeated; cap ${Math.min(l.maxMinutes ?? j.run.profile!.minutes, j.run.profile!.minutes)} min (profile.minutes = cap)`); }
    if (j.minCounters !== undefined) console.log(`  7 refuse unless /native after the load reports counters >= v${j.minCounters}; full /native -> ${queueName}-<date>-${j.id}-native.json${j.ini?.['Verify.Enabled'] ? ' ([Verify] maxima zeroed after that read: live window)' : ''}`);
    console.log(`  8 /memory + /native (${['version', ...Object.keys(j.ini ?? {}).map(k => k.split('.')[0]).filter((v, i, x) => x.indexOf(v) === i)].join(', ')}) before/after; close game; ai-usage.ts G ${j.id}`);
  }
  console.log(`backup: node tools/harness/backup-docs.ts${backupFull ? ' --full' : ''} --tag ${queueName} at the start (skipped when identical); end: cleanup.ts saves --apply --harness-only, backups --apply`);
  // test-audit.ts (docs/1011 §3.2): queue-write rules; a V line fails the dry-run (exit 2) unless TS3_AUDIT_EXIT=0 (repin.ts checks its
  // own rewrite, queue-wiring-selftest checks wiring: both print the lines but do not fail on rules about other keys)
  const audit = spawnSync(process.execPath, [H('test-audit.ts'), '--at', 'write', ...(process.env.TS3_AUDIT_BASE ? ['--base', process.env.TS3_AUDIT_BASE] : []), resolve(file) + (values.only || values.from ? `?${[values.only && `--only=${values.only}`, values.from && `--from=${values.from}`].filter(Boolean).join('&')}` : '')], { stdio: 'inherit', windowsHide: true, timeout: 300000 });
  process.exit(audit.status === 2 && process.env.TS3_AUDIT_EXIT !== '0' ? 2 : 0);
}

// user-folder backup before any game run, smoke included (CLAUDE.md, docs/283 §7): scoped; --full when a job runs the save matrix (save-path test)
if (!process.env.TS3_SMOKE_PARENT) { const b = backupGate(backupFull, queueName); log(b.line); if (!b.ok) { log('STOP: user-folder backup failed (backup-docs.ts): fix it, then start again'); process.exit(5); } }

// measurement smoke (header): the smoke job runs as a child queue (same game handling), then its outputs are judged
if (smoke) {
  log(smokeLine);
  if (smokeHeavy.length) { log('STOP: heavy measurement tools in timing jobs (docs/168 §9): turn them off, or --no-smoke for a correctness-only queue'); process.exit(4); }
  if (!smokeCache[smokeKey]) {
    const name = `${queueName}-smoke`, qf = join(OUT, `${name}.json`);
    const { jobs: _j, smoke: _s, ...queueLevel } = Array.isArray(queueJson) ? {} as any : queueJson;
    mkdirSync(OUT, { recursive: true });
    writeFileSync(qf, JSON.stringify({ ...queueLevel, jobs: [smoke] }, null, 1));
    await waitHold(log); // crash-triage build running (hold.ts): no smoke until it is done
    const code = await new Promise<number | null>(res => track(spawn(process.execPath, [import.meta.filename, qf, '--no-smoke', '--port', values.port!, ...(values['agent-package'] ? ['--agent-package', values['agent-package']] : [])],
      { windowsHide: true, cwd: ROOT, stdio: 'inherit', env: { ...process.env, TS3_SMOKE_PARENT: String(process.pid) } })).on('exit', c => res(c)));
    const qj = queueFile(name, undefined, OUT), row = qj ? jsonlRows(qj).filter(r => r.job === smoke.id || r.job === `${smoke.id}-rerun`).at(-1) ?? null : null;
    const p: any = smoke.run.profile, read = (f: string) => { try { return readFileSync(f, 'latin1'); } catch { return ''; } };
    const wins: SmokeWin[] = (row?.repros?.length ? row.repros.map((r: any) => ({ tag: r.tag, repro: r.id })) : row?.profileTag ? [{ tag: row.profileTag, repro: p.repro }] : [])
      .map(({ tag, repro }: { tag: string; repro?: string }) => {
        let iters = null, invalid: string | null = null, wait = null;
        try { const r = hitchRun(tag); iters = runIters(r); invalid = r.invalid; } catch (e) { invalid = `no hitch files (${String(e).split('\n')[0]})`; }
        try { const m = /: on (\d+) s, off (\d+) s/.exec(execFileSync(process.execPath, [H('wait-ab.ts'), tag], { windowsHide: true, cwd: ROOT, stdio: ['ignore', 'pipe', 'ignore'] }).toString()); if (m) wait = { on: +m[1], off: +m[2] }; } catch { /* no <tag>-ab.json */ }
        return { tag, arms: !!p.ab || (loopOfId(repro)?.arms.length ?? 0) > 1, iters, invalid, wait };
      });
    const probs = smokeProblems({ row, wins, log: qj && row ? read(qj.replace(/\.jsonl$/, `-${row.job}.log`)) : '', p6: Number(smoke.ini?.['P6Waits.Enabled']) === 1, nativeLog: row ? callsiteLogs(row).map(read).join('\n') : '' });
    if (probs.length) { log(`STOP: measurement smoke ${smoke.id} failed (child exit ${code}): ${probs.join('; ')}; the queue did not start (fix, or --no-smoke for a correctness-only queue)`); process.exit(4); }
    smokeCache[smokeKey] = { at: new Date().toISOString() };
    writeFileSync(SMOKE_CACHE, JSON.stringify(smokeCache, null, 1));
    log(`measurement smoke ${smoke.id}: PASS (${wins.map(w => `${w.tag} on ${w.iters?.on ?? '-'} / off ${w.iters?.off ?? '-'}`).join(', ')}); starting the queue`);
  }
}

// ---- helpers that touch the machine
async function get(path: string, timeoutMs = 20000): Promise<any> {
  try { return await (await fetch(`${base}/${path}`, { signal: AbortSignal.timeout(timeoutMs) })).json(); } catch { return null; }
}
const agent = (cmd: string, args?: object) => { const q = new URLSearchParams({ cmd, timeout: '8000' }); if (args) q.set('args', JSON.stringify(args)); return get(`agent?${q}`); };
const killTree = (pid?: number) => { if (pid) try { treeKill(pid); } catch { /* gone */ } };

// set while a job's game runs: '' when the game and the probe server are up, else why not; stall = the guard's verdict
let jobGuard: (() => string) | null = null, stall = '';
// a fail-fast stop of a healthy game (noise, routing, early gate, mode exit) takes the game down first: killing the child alone tore
// down its Frida sessions (stutter profiler, frame-times CModule hook) inside the running game, which crashed it
// (2026-11-03: AV in frida-agent.dll writing a code page, twice in a row, which stopped the queue). With the game gone the
// sessions just detach. Not a crash: the job's row reads guardClosed. (2026-11-06 al260: the mode guard killed the child alone
// after "household -> none", and the paused game ended 4 s later with 0xC0000409.)
let guardClosed = false;
// 2026-11-19 sv-gcgate-ab: the fail-fast guard killed the game after a ts3native self-check FAIL and EA wrote an xcpt ('?  at ?', no
// stack) 1 s later; the job was filed CRASH. A kill the harness started with a guard/stall reason owns an xcpt within 10 s after it:
// that row reads KILLED (row.killed = the reason), not CRASH. Same pattern as the 10-18 f4b and travel rows (not reclassified).
let harnessKill: { at: number; why: string } | null = null;
const noteKill = (why: string) => { if (why) harnessKill = { at: Date.now(), why }; };
export function killedByHarness(kill: { at: number; why: string } | null, xcptMs: number, windowMs = 10000): string {
  if (!kill) return '';
  return xcptMs === 0 || (xcptMs >= kill.at - 2000 && xcptMs - kill.at <= windowMs) ? kill.why : '';
}
const stopGameFirst = () => { if (gameRunning()) { guardClosed = true; noteKill(stall); try { execFileSync('taskkill', ['/F', '/IM', GAME_EXE], { windowsHide: true, stdio: 'ignore' }); } catch { /* gone */ } } };
// set while a timing (profile) job's child runs: '' = fine or not judged yet, else the early noise verdict (stops the child at once)
let noiseGuard: (() => string) | null = null;
// set while a routingFailFast job's profile runs: '' or the FAIL reason (stops the child at once, like noiseGuard)
let routeGuard: (() => string) | null = null;
// set while an earlyGates job's profile runs: '' or the FAIL reason. The guard is sync, so each call starts one async /native
// (+ agent patches when a gate reads fixes:) read and returns the verdict of the previous one (one GUARD_MS behind)
let gateGuard: (() => string) | null = null;
// set while a profile job with logRequire runs (not checkAt "end"): '' or the FAIL early reason, per child output line
let earlyLog: ((line: string) => string) | null = null;
// set while a job with `needs` runs (precheck.ts): '' or the HOLLOW-PRE abort reason per child output line; also reads new ts3native.log lines every 3 s
let preGuard: ((line: string) => string) | null = null;
function preCheckGuard(j: Job): (line: string) => string {
  const g = new PreGuard(parseNeeds(j.needs)); let off = 0, last = 0;
  return line => {
    const bad = g.feed(line); if (bad) return bad;
    if (Date.now() - last < 3000) return ''; last = Date.now();
    try {
      const size = statSync(LOG).size; if (size < off) off = 0;   // every game start rewrites ts3native.log
      if (size === off) return '';
      const fd = openSync(LOG, 'r'), buf = Buffer.alloc(size - off); try { readSync(fd, buf, 0, buf.length, off); } finally { closeSync(fd); }
      const cut = buf.lastIndexOf(10) + 1; off += cut;   // whole lines only
      for (const l of buf.subarray(0, cut).toString('utf8').split('\n')) { const b = g.feed(l); if (b) return b; }
    } catch { /* no log yet */ }
    return '';
  };
}
function earlyLogGuard(j: Job): (line: string) => string {
  return line => {
    const m = line.match(CHECKPOINT_RE);
    if (!m) return '';
    let text = ''; try { text = ruleLogText(LOG); } catch { return ''; } // no log: the end check names it
    const fails = earlyLogFails(text, j.logRequire!, j.checkAt, m[1]);
    return fails.length ? `FAIL early: ${fails.join('; ')}` : '';
  };
}
// set while a launched game runs: '' or "unrequested mode exit ..." / the autopilot's "no safe button" line (docs/236). Sync like
// gateGuard: each call starts one async game_state + /status read and returns the previous verdict. Log lines from `from` on only.
let modeGuard: (() => string) | null = null;
// vanilla (clicksFile set): no ts3native.log, so the autopilot poll is the click log; it starts after the load (clicksOn: the agent
// mailbox takes one call at a time, docs/236 finding 1). A dialog_expect accept-on-match counts as a requested state change.
let clicksOn = false;
const ACCEPT_WINDOW_S = 900;
function unrequestedModeGuard(from = 0, clicksFile = ''): () => string { // from 0: set at launch, and every start rewrites ts3native.log
  let prev: ModeSnap | null = null, verdict = '', busy = false, prevBlocked: string | null = null, acceptAt = 0, nAccept = 0, emptySince = 0;
  const recent: string[] = [];
  return () => {
    if (!busy && !verdict) {
      busy = true;
      (async () => {
        let ns = '', clicks: string[];
        if (clicksFile) {
          if (!clicksOn) return;
          const ap = (await agent('autopilot'))?.result, cl: string[] = (ap?.cleared ?? []).map(String);
          if (cl.length) appendFileSync(clicksFile, cl.map(c => `${stamp()} ${c}\n`).join(''));
          recent.push(...cl); recent.splice(0, Math.max(0, recent.length - 10));
          if (cl.some(c => c.startsWith('dialog_expect accept'))) acceptAt = Date.now();
          const b: string | null = ap ? ap.blocked ?? null : prevBlocked;
          if (!emptyButtons(b) || b !== prevBlocked) emptySince = Date.now();
          ns = vanillaBlockFor(prevBlocked, b, Date.now() - emptySince); prevBlocked = b;
          clicks = [...recent];
        } else {
          const tail = logTail(1 << 20, from);
          ns = noSafeButton(tail).replace(/^.*ap click: /, '');
          clicks = clickLines(tail).map(l => l.replace(/^.*ap click: /, ''));
          const na = (tail.match(/ap click: .* -> dialog_expect accept:/g) ?? []).length;
          if (na > nAccept) { nAccept = na; acceptAt = Date.now(); }
        }
        if (ns) { verdict = emptyButtons(ns) ? `autopilot: window with no buttons stayed over ${2 * GUARD_MS / 1000} s (${ns.slice(0, 300)})` : `autopilot: dialog with no safe button, nothing clicked (${ns.slice(0, 300)})`; return; }
        const ago = (await get('status'))?.state_cmd_ago_s, acc = acceptAt ? (Date.now() - acceptAt) / 1000 : null;
        // an accept the harness armed (dialog_expect accept) may leave live mode for a long time (a move): excused for ACCEPT_WINDOW_S
        const cur = modeSnap(await agent('game_state')), why = acc !== null && acc <= ACCEPT_WINDOW_S ? '' : modeExit(prev, cur, ago);
        if (why) verdict = `${why}; last clicks: ${clicks.join(' | ') || (clicksFile ? 'none in the autopilot poll' : 'none in ts3native.log')}`;
        if (cur) prev = cur;
      })().catch(() => { /* next round */ }).finally(() => { busy = false; });
    }
    return verdict;
  };
}
async function addAgentHistory(file: string) {
  try {
    const ap = (await agent('autopilot'))?.result;
    if (!ap) return;
    const have = existsSync(file) ? readFileSync(file, 'latin1').split(/\r?\n/) : [], cl: string[] = (ap.cleared ?? []).map(String);
    const add = missingHistory((ap.history ?? []).map(String), [...have, ...cl]);
    if (cl.length || add.length) appendFileSync(file, [...cl.map(c => `${stamp()} ${c}\n`), ...add.map(l => `${l}\n`)].join(''));
  } catch { /* the game is gone or busy: the file keeps what the polls got */ }
}
function earlyGateGuard(gs: EarlyGate[], report?: string[]): () => string {
  const t0 = Date.now(), needFixes = gs.some(g => g.counter.includes('fixes:'));
  let verdict = '', busy = false;
  return () => {
    if (!busy && !verdict) {
      busy = true;
      (async () => {
        const sec = (Date.now() - t0) / 1000, n = await get('native'), f = needFixes ? (await agent('patches'))?.result ?? null : null;
        verdict = gateFail(gs, sec, n, f, report);
      })().catch(() => { /* next round */ }).finally(() => { busy = false; });
    }
    return verdict;
  };
}
// child process with output to the console and the job log; killed (whole tree) at the deadline
function run(cmd: string, args: string[], logFile: string, deadline: number, onLine?: (l: string) => void, plannedEnd = false): Promise<{ code: number | null; signal: string | null; out: string; timedOut: boolean }> {
  return new Promise(res => {
    const p = track(spawn(cmd, args, { windowsHide: true, cwd: ROOT })), f = createWriteStream(logFile, { flags: 'a' });
    let out = '', timedOut = false, part = '';
    f.write(`\n${new Date().toISOString()} $ ${cmd} ${args.join(' ')}\n`);
    const on = (d: Buffer) => {
      const s = d.toString(); out += s; process.stdout.write(s); f.write(s);
      if (onLine || earlyLog || preGuard) { const ls = (part + s).split(/\r?\n/); part = ls.pop()!; for (const l of ls) { onLine?.(l); earlyStop(l); preStop(l); } }
    };
    // early logRequire check at a repro checkpoint line (earlyLogGuard): written directly, not through on() (part is mid-split)
    const earlyStop = (l: string) => {
      const el = earlyLog?.(l) ?? '';
      if (!el) return;
      earlyLog = null; stall ||= el; const msg = `FAIL: ${el}; child stopped\n`; out += msg; process.stdout.write(msg); f.write(msg); stopGameFirst(); killTree(p.pid);
    };
    const preStop = (l: string) => {   // precheck.ts: the world cannot test this job
      const pr = preGuard?.(l) ?? '';
      if (!pr) return;
      preGuard = null; stall ||= pr; const msg = `FAIL: ${pr}; child stopped\n`; out += msg; process.stdout.write(msg); f.write(msg); stopGameFirst(); killTree(p.pid);
    };
    p.stdout.on('data', on); p.stderr.on('data', on);
    const t = setTimeout(() => { timedOut = true; if (!plannedEnd) on(Buffer.from(`${dumpHungGame('job deadline')}\n`)); killTree(p.pid); }, Math.max(1000, deadline - Date.now()));
    // fail fast (Rodney 2026-10-16): once the game is launched, every 30 s the game and the probe server must still be up;
    // two misses in a row end the child instead of waiting for the job deadline (default 60 min)
    let misses = 0;
    const g = jobGuard && setInterval(() => {
      const nz = noiseGuard?.() ?? '';
      if (nz) { noiseGuard = null; stall ||= nz; on(Buffer.from(`FAIL: ${nz}; child stopped\n`)); stopGameFirst(); killTree(p.pid); return; }
      let rf = ''; try { rf = routeGuard?.() ?? ''; } catch (e) { on(Buffer.from(`routing fail-fast check failed (ignored): ${e}
`)); }
      if (rf) { routeGuard = null; stall ||= rf; on(Buffer.from(`FAIL: ${rf}; child stopped
`)); stopGameFirst(); killTree(p.pid); return; }
      const eg = gateGuard?.() ?? '';
      if (eg) { gateGuard = null; stall ||= eg; on(Buffer.from(`FAIL: ${eg}; child stopped\n`)); stopGameFirst(); killTree(p.pid); return; }
      const mx = modeGuard?.() ?? '';
      if (mx) { modeGuard = null; stall ||= mx; on(Buffer.from(`FAIL: ${mx}; child stopped\n`)); stopGameFirst(); killTree(p.pid); return; }
      const why = jobGuard!();
      misses = why ? misses + 1 : 0;
      if (misses >= 2) { stall ||= `${why} for ~${2 * GUARD_MS / 1000} s (fail-fast guard)`; on(Buffer.from(`FAIL: ${stall}; child stopped\n${dumpHungGame('fail-fast guard')}\n`)); noteKill(stall); killTree(p.pid); }
    }, GUARD_MS);
    p.on('error', e => on(Buffer.from(`spawn failed: ${e}\n`)));
    p.on('close', (code, signal) => { clearTimeout(t); if (g) clearInterval(g); f.end(); res({ code, signal, out, timedOut }); });
  });
}
// children that run with the game closed (--restart, install-fixes, cache-clear) have no game or probe for jobGuard to watch (docs/236 #18):
// they get 15 min, not the job deadline (default 60 min)
const noGameDeadline = (deadline: number) => Math.min(deadline, Date.now() + 15 * 60000);
// plannedEnd: the deadline is the end of the test (soak/routelock watchdog run for N min): no 2 GB hang dump of a healthy game (Round 6: every soak wrote one)
const node = (args: string[], logFile: string, deadline: number, onLine?: (l: string) => void, plannedEnd = false) => run(process.execPath, args, logFile, deadline, onLine, plannedEnd);

async function closeGame(probePid?: number) {
  // the game and probe go away on purpose: a guard still watching them fail-fasts the restart after 60 s (2026-12-25 bp/ip reload, cycle.ts --restart took 66 s); startProbe re-arms it
  jobGuard = null;
  await get('detach', 10000); // detach first: killing a host mid-call can take the game down
  killTree(probePid);
  // the kill is retried every 10 s: one kill did not take (2026-11-17), the game ran on for 2 min with the asi locked,
  // and the Bin restore failed with EBUSY
  const kill = () => { if (gameRunning()) noteKill(stall); try { execFileSync('taskkill', ['/F', '/IM', GAME_EXE], { windowsHide: true, stdio: 'ignore' }); } catch { /* gone, or it failed: the loop tries again */ } };
  kill();
  for (let i = 0; i < 60 && gameRunning(); i++) { await sleep(1000); if (i % 10 === 9) kill(); }
  if (gameRunning()) log(`closeGame: ${GAME_EXE} still running after 60 s`);
  else { const left = killLeftovers(); if (left.length) log(`closeGame: leftovers killed: ${left.join('; ')}`); } // EA helpers of a hung launch (docs/236 round 4)
  // the player's Options.ini values (audio keys, intro tutorial) go back once the game cannot rewrite the file; no-op when nothing was recorded
  if (!gameRunning()) { const r = spawnSync('python', [join(ROOT, 'tools', 'probe', 'ts3probe.py'), 'restore-options'], { windowsHide: true, encoding: 'utf8', timeout: 30000 }); if (r.status !== 0) log(`closeGame: Options.ini restore failed: ${(r.stderr || r.stdout || '').trim().slice(0, 200)}`); }
}
// an EA crash report (xcpt*.txt) written since the job started
const crashReportMs = (since: string): number => {
  try { return Math.max(0, ...readdirSync(USER).filter(n => /^xcpt .*\.txt$/i.test(n)).map(n => statSync(join(USER, n)).mtimeMs).filter(m => m >= new Date(since).getTime())); }
  catch { return 0; }
};
// docs/236 #19: ScriptError_*.xml newer than `since` in dir; a failed readdir or stat is a problem, never "0 new" (an unstat-able file counts as new)
export function newScriptErrors(dir: string, since: number): { files: string[]; problem: string } {
  let names: string[]; try { names = readdirSync(dir); } catch (e) { return { files: [], problem: `cannot read ${dir}: ${String(e).split('\n')[0]}` }; }
  const isNew = (f: string) => { try { return statSync(join(dir, f)).mtimeMs >= since; } catch { return true; } };
  return { files: names.filter(f => /^ScriptError_.*\.xml$/i.test(f) && isNew(f)), problem: '' };
}
// docs/16 §5 #2: every harness launch skips the DirtySock UPnP discovery (0xF73760, SSDP + AddPortMapping on the LAN); no firewall rule
export function launchArgs(a: string[] = []): string[] { return a.some(x => x.toLowerCase() === '-noupnp') ? a : ['-noupnp', ...a]; }
const triage = (since: string) => {
  try { return execFileSync(process.execPath, [H('crash-ledger.ts'), 'triage', '--since', since, ...(seenPids.size ? ['--pids', [...seenPids].join(',')] : [])], { windowsHide: true }).toString().trim().split(/\n\s*\n/).at(-1) ?? ''; }
  catch (e) { return `crash-ledger triage failed: ${String(e).split('\n')[0]}`; }
};

// worldimage run (docs/123 §8.6): settle with the autopilot on, then per capture write <OutDir>\request and wait for the new
// wi-* folder to finish (header.txt gets its last record `loose`). ts3native looks for the request every 30 sim ticks; the
// helper stalls the game a few seconds and writes ~2 GB per image. Fail fast (docs/TESTING.md): every 30 s the game must be up
// and the capture must have moved (request taken, folder made, mem.bin or header.txt grown); two misses in a row end it.
async function guardedSleep(ms: number) {
  let misses = 0;
  for (const end = Date.now() + ms; Date.now() < end;) {
    await sleep(Math.min(GUARD_MS, end - Date.now()));
    const why = jobGuard?.() ?? '';
    misses = why ? misses + 1 : 0;
    if (misses >= 2) throw new Error(`${why} for ~${2 * GUARD_MS / 1000} s (fail-fast guard)`);
  }
}
async function worldImageRun(j: Job, deadline: number) {
  const w = j.run.worldimage!, dir = String(jobIni(j)!['WorldImage.OutDir']), req = join(dir, 'request');
  const size = (p: string) => (existsSync(p) ? statSync(p).size : -1);
  const wiDirs = () => (existsSync(dir) ? readdirSync(dir).filter(n => n.startsWith('wi-')) : []);
  const nlog = () => (existsSync(LOG) ? readFileSync(LOG, 'latin1') : '');
  const on = nlog().match(/^.*(OK|SKIP|FAIL) +world image.*$|^.*world image disabled.*$/m)?.[0];
  if (!on || !/OK +world image/.test(on)) return [{ ok: false, why: `[WorldImage] not active: ${on?.trim() ?? 'no world image line in ts3native.log (asi without the section?)'}` }];
  await agent('autopilot', { enabled: true, speed: w.speed ?? 'normal', dialogs: true }); // meta searches fire while Sims run
  await guardedSleep((w.settleS ?? 60) * 1000);
  const out: any[] = [];
  for (let i = 0; i < w.captures; i++) {
    if (i) await guardedSleep((w.gapS ?? 30) * 1000);
    const before = new Set(wiDirs());
    mkdirSync(dir, { recursive: true });
    writeFileSync(req, `${j.id} ${i + 1} ${new Date().toISOString()}\n`);
    let misses = 0, last = '', found = '', why = '', checked = Date.now();
    for (;;) {
      await sleep(5000);
      found ||= wiDirs().find(d => !before.has(d)) ?? '';
      const h = found ? join(dir, found) : '';
      const hdr = h && existsSync(join(h, 'header.txt')) ? wiHeader(readFileSync(join(h, 'header.txt'), 'utf8')) : null;
      if (hdr?.done) {
        const user = existsSync(join(h, 'user.txt')) ? readFileSync(join(h, 'user.txt'), 'utf8') : '';
        const g = [...user.matchAll(/^g31\.(\w+) (\S+)$/gm)].filter(m => m[1] !== 'currentticks');
        const line = nlog().split(/\r?\n/).find(l => l.includes(found)) ?? '';
        out.push({ ok: true, dir: found, stallMs: Number(line.match(/(\d+) ms stall/)?.[1] ?? NaN) || null, g31: `${g.filter(m => m[2] !== 'none').length}/${g.length}`, ...hdr });
        log(`${j.id}: capture ${i + 1}: ${found}: ${hdr.storedMB} MB, dump ${hdr.dumpMs} ms, loose ${hdr.loose}`);
        break;
      }
      if (Date.now() > deadline) why = 'job deadline during the capture';
      else if (Date.now() - checked >= GUARD_MS) {
        checked = Date.now();
        const key = [existsSync(req), found, size(join(h, 'mem.bin')), size(join(h, 'header.txt'))].join('|'), dead = jobGuard?.() ?? '';
        misses = dead || key === last ? misses + 1 : 0;
        last = key;
        if (misses >= 2) why = `${dead || (existsSync(req) ? 'request not taken (ts3native sees it only while the sim ticks)' : 'capture made no progress')} for ~${2 * GUARD_MS / 1000} s (fail-fast guard)`;
      }
      if (why) break;
    }
    if (why) { rmSync(req, { force: true }); out.push({ ok: false, dir: found || null, why: `capture ${i + 1}: ${why}` }); log(`${j.id}: capture ${i + 1}: ${why}`); break; }
  }
  return out;
}

const date = new Date().toISOString().slice(0, 10);
mkdirSync(OUT, { recursive: true });
mkdirSync(join(ROOT, 'docs', 'data', 'results'), { recursive: true });
const jsonl = join(OUT, `${queueName}-${date}.jsonl`), md = join(ROOT, 'docs', 'data', 'results', `${date}-queue-${queueName}${machineTag() && `.${machineTag()}`}.md`); // other machines: own file, never mixed with the main machine's
const earlier: any[] = existsSync(jsonl) ? readFileSync(jsonl, 'utf8').split('\n').filter(Boolean).map(l => JSON.parse(l)) : [];
const pht = (iso: string) => new Date(Date.parse(iso) + 8 * 3600e3).toISOString().slice(11, 16);
let build = 'unknown';
try { build = execFileSync('git', ['-C', ROOT, 'rev-parse', '--short', 'HEAD'], { windowsHide: true }).toString().trim(); } catch { /* not a repo */ }
if (!existsSync(md)) writeFileSync(md, `# Queue ${queueName} ${date}\n\nTool: \`tools/harness/queue.ts\` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: \`probe-out/queue/${queueName}-${date}.jsonl\`.\n${machineTag() ? `\nMachine: ${MACHINE}\n` : ''}`);
appendFileSync(md, `\n## ${new Date().toISOString().slice(0, 16)} UTC, build ${build}, jobs ${jobs.map(j => j.id).join(', ')}\n\n| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |${machineCols(machineTag()).head}\n|---|---|---|---|---|---|---|---|---|${machineCols(machineTag()).sep}\n`);

// keep what Bin had, to restore the ini and fall back for the asi at the end
const BEFORE = join(OUT, 'bin-before');
// agentPackage (night run 11-24: the chain guessed the agent per queue): build/ts3agent.package is set from this file before the game
// starts (cycle.ts installs build/ into Mods and keeps a package copied over its own build), sha read back; the file found
// before the pin goes back at the next job without agentPackage and at the queue end (agent-pin.ts agentSlot)
const AGENT_PKG = join(ROOT, 'build', 'ts3agent.package'), AGENT_BAK = join(OUT, 'agent-before.package');
function agentDb(src: string) { return agentDbProblem(loadDb(), src, createHash('sha256').update(readFileSync(resolve(ROOT, src))).digest('hex'), isGateQueue(file, queueJson)); }  // a function: the dry run calls it above this line
const agentPkg = agentSlot({ root: ROOT, pkg: AGENT_PKG, bak: AGENT_BAK, db: loadDb, strict: isGateQueue(file, queueJson) });
// Mods/Packages ts3fixes/ts3agent/ts3-nointro at queue start (mods-restore.ts), put back at the end like the Bin pair
const MODS_BEFORE = join(OUT, 'mods-before'), MODS_PKGS = join(USER, 'Mods', 'Packages');
// player baseline guard: the whole queue, not in a smoke child (its parent holds the record); TS3_PLAYER_GUARD=0 = off (chain.ts sets it:
// the chain guards every queue itself, so a worktree queue.ts older than the guard is covered too)
const PLAYER_GUARD = !values['dry-run'] && !process.env.TS3_SMOKE_PARENT && process.env.TS3_PLAYER_GUARD !== '0';
let playerHeld = false;
// one queue at a time (2026-10-17: a queue whose parent shell was stopped kept running, and a second one fought it for the
// game: each restart killed the other's TS3W.exe)
if (!values['dry-run']) {
  const others = otherQueues(realProcs(), [process.pid, Number(process.env.TS3_SMOKE_PARENT) || 0]);
  if (others.length) { console.error(`another queue is running (node PID ${others.join(', ')}): stop it first (taskkill /PID <pid> /T /F)`); process.exit(3); }
}
// disk gate (docs/283, 2026-11-17: C: at 0 bytes broke builds and runs mid-job): < 30 GB free runs cleanup.ts --apply, < 15 GB refuses here
{ const s3 = s3mmFiles(); if (s3.length) { log(`STOP: Sims3MonoModder (S3MM) found in the game folder: ${s3.join(', ')}. We never install it (its profiler is not compatible with ts3native, docs/291); remove it, then start again`); process.exit(5); } }
if (!values['dry-run'] && !process.env.TS3_SMOKE_PARENT) { const g = diskGate(); log(g.line); if (!g.ok) { log('STOP: not enough free disk space to start (cleanup.ts gate)'); process.exit(5); } }
if (!values['dry-run']) { try { const l = reapLine(); if (l) log(l); } catch { /* never fails the queue */ } } // leaked tail/grep/sleep watchers (reap-watchers.ts)
if (!values['dry-run']) registerOwner(); // track.ts stop from another checkout leaves this queue alone (hold.ts owners/)
if (!values['dry-run']) saveForeground(); // the window to give focus back to once the game takes it (focus-game.ts)
// apps a killed run left on the narrowed CPUs go back first; the same on any exit of this run (pin.ts)
if (pinStatePending()) log(`pin: leftover from an earlier run: ${restorePins()}`);
if (sweepStatePending()) log(`sweep: leftover from an earlier run: ${restoreSweep()}`);
process.on('exit', () => { // a throw outside the job's try, a signal: with the game closed nothing has to wait for the next queue start
  if (pinStatePending()) restorePins(); if (sweepStatePending()) restoreSweep(); clearJob();
  try { if (existsSync(ourModsMf()) && !gameRunning()) log(`restored ts3native + ts3fixes on exit: ${vanillaRestore(ourModsSpec())} files`); } catch (e) { console.error(`ts3native + ts3fixes left in the stash: ${e}; run --restore-content`); }
  // a throw or signal before the end restore: Mods packages back now when the game is closed, else the next queue start / track.ts stop does it
  // extraAsi / defaultIni of a job that never reached restoreStart: gone now when the game is closed, else the next queue start does it
  try { if (!values['dry-run'] && (extraPending(BIN) || DEFAULT_INIS.some(f => existsSync(f + INI_BAK)))) log(gameRunning() ? `extraAsi files / Default.ini.queue-bak left in Bin (${GAME_EXE} running): the next queue start removes them` : `on exit: extraAsi ${extraSweep(BIN) || 'removed'}; Default.ini ${DEFAULT_INIS.map(f => iniBackupRestore(f)).filter(Boolean).join('; ') || 'as before'}`); } catch (e) { console.error(`extraAsi / Default.ini cleanup on exit failed: ${e}`); }
  try { if (!values['dry-run'] && !VANILLA && modsPending(MODS_BEFORE)) log(gameRunning() ? `Mods packages left as the job installed them (${GAME_EXE} running): node tools/harness/mods-restore.ts restore` : `on exit: ${restoreMods(MODS_BEFORE).line}`); } catch (e) { console.error(`Mods restore on exit failed: ${e}`); }
  // player baseline (docs/handoff/player-baseline-1205.md): his settings back, test saves/worlds out, when this run holds the record
  try { if (PLAYER_GUARD && playerHeld && playerPending()) log(gameRunning() ? `player record kept (${GAME_EXE} running): node tools/harness/player-baseline.ts restore` : `on exit: ${playerRestore().line}`); } catch (e) { console.error(`player restore on exit failed: ${e}`); }
});
for (const sig of ['SIGINT', 'SIGTERM', 'SIGHUP'] as const) process.on(sig, () => process.exit(130));
guardExit();   // every tracked child tree (probe+game helpers, job commands, smoke queue) ends with this process: exit, signal (tools/proctree.ts)
// tail/grep watchers of this queue's logs that outlived their Monitor (87 piled up 2026-11-29): reaped by pid on exit, count logged (watch.ts is the way to follow logs)
if (!values['dry-run']) process.on('exit', () => { try { const o = execFileSync(process.execPath, [join(import.meta.dirname, 'track.ts'), 'reap-watchers', '--log', queueName], { windowsHide: true, encoding: 'utf8', timeout: 40000 }).trim(); if (!/killed 0 /.test(o)) log(o); } catch { /* best effort */ } try { const r = execFileSync(process.execPath, [join(import.meta.dirname, 'reap-watchers.ts'), '--runs', '--kill'], { windowsHide: true, encoding: 'utf8', timeout: 60000 }).trim(); if (!/ 0 stale run/.test(r)) log(r); } catch { /* best effort */ } });
mkdirSync(BEFORE, { recursive: true });
// a d3d9Dll job of a killed queue left the proxy in Bin: the DXVK dll is in d3d9.dll.dxvk-bak, put it back before anything starts
if (!values['dry-run'] && existsSync(D3D9_BAK)) {
  const bak = readFileSync(D3D9_BAK); writeFileSync(D3D9_DLL, bak);
  const bad = readBack(D3D9_DLL, bak);
  if (bad) { console.error(`could not restore the DXVK Bin/d3d9.dll from d3d9.dll.dxvk-bak (${bad})`); process.exit(4); }
  rmSync(D3D9_BAK); log('restored the DXVK Bin/d3d9.dll from a leftover d3d9.dll.dxvk-bak (an earlier d3d9Dll run was killed)');
}
// an "ourMods": false job of a killed queue left ts3native and ts3fixes in the stash: back first, bin-before reads the pair next
if (!values['dry-run'] && existsSync(ourModsMf())) {
  await closeGame(); // the game of the killed queue may still run: the script cache is open
  try { log(`restored ts3native + ts3fixes: ${vanillaRestore(ourModsSpec())} files, sha read back (an earlier ourMods false job was killed)`); }
  catch (e) { console.error(`could not restore ts3native + ts3fixes from ${ourModsSpec().stash}, stash kept: ${(e as Error).message}`); process.exit(4); }
}
// an extraAsi / defaultIni job of a killed queue: the module leaves Bin and the Default.ini it found goes back before bin-before reads it
// (bin-before must never hold a job's Default.ini)
if (!values['dry-run'] && (extraPending(BIN) || DEFAULT_INIS.some(f => existsSync(f + INI_BAK)))) {
  await closeGame(); // the game of the killed queue may still run and hold the module
  const a = extraSweep(BIN), b = DEFAULT_INIS.map(f => iniBackupRestore(f)).filter(Boolean).join('; '); // the old Bin path too: a queue of an older harness
  if (a || b) { console.error(`leftovers of an earlier queue could not be cleaned: ${[a && `extraAsi (${a}; Bin/extra-asi.queue.json)`, b && `Default.ini (${b}; Bin/Default.ini.queue-bak)`].filter(Boolean).join('; ')}`); process.exit(4); }
  log('removed the extraAsi files / put back Default.ini of an earlier queue that was killed (extra-asi.queue.json, Default.ini.queue-bak)');
}
// an .asi no Bin state and no marker accounts for (a killed queue of an older harness, a hand copy): every job would load it
if (!values['dry-run'] && strayAsi(BIN).length) { console.error(`refusing to start: Bin holds ${strayAsi(BIN).join(', ')}, not a Bin-state module and not named by Bin/extra-asi.queue.json: remove it (and its .ini) first (your own module that stays in Bin: name it in TS3_STATE_ASI or tools/harness/local-state-asi.json, extra-asi.ts)`); process.exit(4); }
// a killed queue never reached its end restore: its test files go back before bin-before reads Bin (bin-marker.ts)
const binProcs = values['dry-run'] ? [] : realProcs();
if (binStale(BIN, binProcs) && !values['dry-run']) {
  await closeGame(); // the killed queue's game may still hold the asi
  if (!binRecover(BIN, binProcs, log)) process.exit(4);
}
for (const f of ['ts3native.asi', 'ts3native.ini', 'Default.ini', 'Sims3Performance.ini', 'dxvk.conf']) if (existsSync(join(BIN, f)) && !(f === 'Default.ini' && existsSync(DEFAULT_INI + INI_BAK))) copyFileSync(join(BIN, f), join(BEFORE, f));
if (!values['dry-run'] && !VANILLA) binHold(BIN, join(OUT, 'bin-orig'), process.pid, binProcs, [join(ROOT, 'native', 'ts3native', 'out', 'ts3native.asi')]);
// Mods packages: a killed queue's record goes back first (else this run would record its job's packages as the start state), then record
if (!values['dry-run'] && !VANILLA) {
  if (modsPending(MODS_BEFORE)) {
    await closeGame();
    const r = restoreMods(MODS_BEFORE); log(`${r.line} (an earlier queue was killed)`);
    if (r.problems.length) { console.error('Mods packages of an earlier run could not be restored: fix by hand, then rerun'); process.exit(4); }
  }
  log(snapshotMods(MODS_PKGS, MODS_BEFORE));
}
// player baseline (Rodney 12-05): a killed queue's record goes back first, then his configs + folder listings are recorded and the
// test saves / worlds this queue names are moved in from the harness stores; queue end (or exit) moves them out and puts configs back
if (PLAYER_GUARD) {
  if (playerPending()) await closeGame(); // the killed queue's game may still run
  { const l = sweepClaimed(USER); if (l) log(l); } // a killed job's scratch saves
  try { for (const l of playerGuardStart(resolve(file), ROOT)) log(l); playerHeld = true; } catch (e) { console.error(`player baseline: ${(e as Error).message}`); process.exit(4); }
}
// docs/270 §41: Bin state player-rewind once a player record (this queue's or chain.ts's) holds both bridge.conf; refused = fresh starts
if (!values['dry-run'] && rwPlayer && (rwGroups.size || swRw.length)) {
  try { log(playerRewindOn()); } catch (e) {
    log(`rewind: Bin state player-rewind not set (${(e as Error).message}): every job starts fresh, no [Rewind] ini added`);
    for (const [j, b] of rwIniBefore) { j.ini = b.ini; j.callSites = b.callSites; }
    rwGroups.clear(); swRw.length = 0;
  }
}
// vanilla: vanilla.ts moves the pair out and back (manifest + sha read-back); the pair is never copied into Bin here
let vanillaHere = false;
if (VANILLA && !values['dry-run']) {
  const vs = vanillaSpec();
  if (!existsSync(join(vs.stash, 'manifest.json'))) {
    if (!vs.agent) { console.error('vanilla mode: set TS3_AGENT_PACKAGE to the ts3agent build to install (with dialog_expect accept)'); process.exit(2); }
    await closeGame(); // files must not be open when they move
    vanillaInstall(vs); vanillaHere = true;
    log(`vanilla: installed (ts3native pair, its outputs, ts3fixes and scriptCache moved to ${vs.stash}; agent ${vs.agent})`);
  } else log(`vanilla: stash manifest found (${vs.stash}): installed before this run, read back only and left in place at the end`);
  const vp = vanillaProblems(vs);
  if (vp.length) { console.error(`vanilla mode: state check failed before any job: ${vp.join('; ')}`); process.exit(2); }
}
if (existsSync(S3SS_TOML)) copyFileSync(S3SS_TOML, join(BEFORE, 'S3SS.toml'));
if (existsSync(APEX_TOML)) copyFileSync(APEX_TOML, join(BEFORE, 'ApexRadiance.toml'));
const repoIni = readFileSync(REPO_INI, 'utf8');
// iniBase: a job's own base ini (path from the repo root, e.g. a release zip's ts3native.ini) instead of the repo one; job.ini still merges over it
const baseIni = (j: Job) => (j.iniBase ? readFileSync(resolve(ROOT, j.iniBase), 'utf8') : repoIni);
const memLine = (m: any) => (m ? `${m.commitMB}/${m.privateMB}/${m.largestFreeMB}` : '?');

let prevCrashed = !!earlier.at(-1)?.crashed, stopWhy = '', exitCode = 0;
const ledgerBlocks: string[] = [];  // mono ledger probe (docs/51, mono-ledger-report.ts): printed under the result table at the end
// the running game and what its start changed; kept across jobs only when reuseSession lets the next job take it over (docs/170 §2)
let d3d9Orig: Buffer | null = null; // DXVK d3d9.dll while a d3d9Dll job has the Bin swapped; not reset per job (a failed put-back must survive)
let stopPin = () => {}, probe: ReturnType<typeof spawn> | undefined, applied = { install: [] as string[], uninstall: [] as string[] }, launched = false, defaultIniOrig: string | null = null, s3ppIniOrig: string | null = null, s3ssTomlOrig: string | null = null, apexTomlOrig: string | null = null, dxvkConfOrig: string | null = null, optionsIniOrig: string | null = null, stashed = false, ccInstalled = false, modInstalled = false, lotsInstalled = false;
type Sess = { key: string; reuse: ReuseOpts | null; load: number; windows: number; logOff: number; base: WorldSnap | null; frames: string; carry?: string; rw?: ReturnType<typeof rewindSession>; rwUsed?: boolean; ext?: [number, number] };
let sess: Sess | null = null, loads = 0;
const logSize = () => { try { return statSync(LOG).size; } catch { return 0; } };
// build verification (2026-10-24: the whole v0.1.5 release check ran an old ts3fixes.package; docs/TESTING.md "Build verification"):
// before every game start Bin/ts3native.asi must be the job's asi (and match the build DB entry and its version) and the installed
// ts3fixes.package tuning must be fixesBuild's (DB) or, by default, build/ts3fixes.package's; after start-up the first line of
// ts3native.log must name that version. Any miss throws: the job FAILs with the reason, nothing run.
type BuildRec = { asiSha: string; asiDb: string[]; version?: string; fixesSha?: string; fixesTuning?: string; fixesDb: string[]; fixesExpected: string; fixesExpectedTuning?: string; logVersion?: string; launchedAt: number };
let lastBuild: BuildRec | null = null;
function buildCheck(j: Job, binAsi: Buffer): { fails: string[]; rec: BuildRec } {
  const a = asiCheck(BUILDS, readFileSync(asiPath(j)), j.asi === 'tested' ? TESTED_REL : j.asi, binAsi);
  const f = fixesCheck(BUILDS, readOr(FIXES_INST), { name: j.fixesBuild, built: readOr(fixesSrc(j)) });
  return { fails: [...a.fails, ...f.fails], rec: { asiSha: a.sha, asiDb: a.names, version: a.version, fixesSha: f.sha, fixesTuning: f.digest, fixesDb: f.names,
    fixesExpected: j.fixesBuild ?? j.fixesPackage ?? 'build/ts3fixes.package', fixesExpectedTuning: f.expected, launchedAt: Date.now() } };
}
const buildLine = (b: BuildRec | null) => !b ? '' : `build: asi ${b.asiSha.slice(0, 12)} ${b.asiDb.join('/') || 'not in DB'} ts3native ${b.version ?? '?'}${b.logVersion ? ' (log ok)' : ''}; `
  + `ts3fixes tuning ${b.fixesTuning?.slice(0, 12) ?? '?'} ${b.fixesDb.join('/') || 'not in DB'} (expected ${b.fixesExpected})`;
// after start-up (agent answering): ts3native.log was rewritten by this start and names the expected version
function logVersionGate() {
  const b = lastBuild;
  if (!b) return; // vanilla, ourMods false: no ts3native.log, N/A
  const why = !existsSync(LOG) ? 'Bin/ts3native.log missing after start-up (asi not loaded?)'
    : statSync(LOG).mtimeMs < b.launchedAt - 5000 ? 'Bin/ts3native.log not rewritten by this start (asi not loaded?)' : logVersionCheck(readFileSync(LOG, 'latin1'), b.version);
  if (why) throw new Error(`build check: ${why}; refused, nothing run`);
  b.logVersion = b.version;
  log(`build check ok: ${buildLine(b)}`);
}
const startProbe = (j: Job, world?: string) => { // world: the save of a launch direct start (-worldFile)
  const stray = strayAsi(BIN); // the job's own extraAsi is named by the Bin marker; anything else would load unasked
  if (stray.length) throw new Error(`Bin holds ${stray.join(', ')}: not a Bin-state module and not this job's extraAsi; refused before the game started`);
  if (noOurs(j)) lastBuild = null; // no asi or ts3fixes to check: N/A in the row
  else {
  const bc = buildCheck(j, readFileSync(join(BIN, 'ts3native.asi')));
  lastBuild = bc.rec;
  if (bc.fails.length) throw new Error(`build check: ${bc.fails.join('; ')}; refused before the game started`);
  }
  const sc = spawnSync('python', [join(ROOT, 'tools', 'probe', 'ts3probe.py'), 'session-check'], { windowsHide: true, encoding: 'utf8', timeout: 30000 });
  const scOut = sc.stdout.split(/\r?\n/);
  log(`${j.id}: ${scOut[0]}`);
  if (sc.status === 3) throw new Error(`${scOut[1]}; refused before the game started`); // FAIL, never PASS
  const pf =createWriteStream(join(OUT, `${queueName}-${date}-${j.id}-probe.log`), { flags: 'a' });
  const pr = probe = track(spawn('python', [join(ROOT, 'tools', 'probe', 'ts3probe.py'), 'serve', '--launch', '--port', values.port!, ...(j.probeTestSqueeze ? ['--test-squeeze'] : []), ...(world ? ['--world', world] : []), '--', ...launchArgs(j.gameArgs)], { windowsHide: true, cwd: ROOT }));
  if (world) log(`${j.id}: launch direct: -worldFile:"${world}" (Apex launcher path: no main menu, no load_save)${LAUNCH === 'steam' ? ', through steam://run' : ''}`);
  apexLogOff = sizeOf(APEX_LOG); apexLogHead = headOf(APEX_LOG); apexHitchesOff = j.apexProfiler ? sizeOf(APEX_HITCHES) : -1;
  pr.stdout?.pipe(pf); pr.stderr?.pipe(pf); launched = true;
  const clicksFile = noOurs(j) ? join(OUT, `${queueName}-${date}-${j.id}.clicks.log`) : '';
  if (clicksFile) process.env.TS3_CLICKS_LOG = clicksFile; // children (vanilla-steps.ts accept) read the accept lines from it
  modeGuard = unrequestedModeGuard(0, clicksFile);
  // quitsGame: the job's script quits the game and judges that exit itself (quit-cycle.ts); a gone game is not a stall
  jobGuard = () => j.quitsGame ? '' : pr.exitCode !== null || pr.signalCode !== null ? `probe server exited (${pr.exitCode ?? pr.signalCode})` : !gameRunning() ? `${GAME_EXE} process gone`
    : VANILLA ? vanillaProblems(vanillaSpec()).map(x => `vanilla state changed: ${x}`).join('; ') // a ts3native file or ts3fixes back in Bin/Mods
    : j.ourMods === false ? vanillaProblems(ourModsSpec()).map(x => `ourMods false state changed: ${x}`).join('; ')
    : existsSync(LOG) ? hookFailLine(readFileSync(LOG, 'latin1')) : ''; // a hook refused mid-run (lazy route worker hook) voids the run
};
// a fresh load of the job's game start (asi, ini, configs and fixes already in place): one Sess per load
const loaded = (j: Job): Sess => (sess = { key: keyOf(j), reuse: reuseOf(j), load: ++loads, windows: 0, logOff: logSize(), base: null,
  frames: join(ROOT, 'probe-out', 'profile', `${queueName}-${date}-${j.id}-load${loads}-${new Date().toISOString().slice(11, 19).replace(/:/g, '')}-frames.csv`) });
// windows that share a load (reuseSession or profile.repros) tell profile-world.ts so (first minute, lead-in, one frames session)
const sessionFlags = (j: Job) => sess && !sess.rw && (sess.reuse || itemsOf(j)) ? ['--since-load', String(sess.windows), '--frames-shared', sess.frames] : [];
const ioAgent = { ag: agent, get: (p: string) => get(p) };
// between two windows of one load: switches back to the load values, world snapshot vs the one after the load (session-reuse.ts)
async function carryCheck(o: ReuseOpts, x: Extra): Promise<{ reasons: string[]; line: string }> {
  const rs = await restoreSwitches(ioAgent, sess!.base!, await readSwitches(ioAgent));
  const cur = await snapshot(ioAgent), reasons = drift(sess!.base!, cur, o, x);
  if (rs.failed.length) reasons.push(`switch restore failed: ${rs.failed.join(', ')}`);
  return { reasons, line: `${rs.restored.length ? `switches back: ${rs.restored.join(', ')}; ` : ''}${driftLine(sess!.base!, cur, x, reasons)}` };
}
// the job's own load of `file` (the probe was started with startProbe(j, isDirect(j) ? file : undefined)): launch direct waits for
// the world only (cycle.ts --direct) and must log its "direct load:" proof for this save, else the load is a FAIL
async function cycleSave(j: Job, file: string, logFile: string, deadline: number) {
  const r = await node([H('cycle.ts'), '--save', file, ...(isDirect(j) ? ['--direct'] : [])], logFile, deadline);
  if (r.code !== 0 || !isDirect(j)) return r;
  const p = directLoadProof(r.out, file);
  if (!p.ok) throw new Error(`launch direct: ${p.why}`);
  log(`${j.id}: launch direct ok: ${file} in world ${p.s} s after launch`);
  return r;
}
const restartCycle = (j: Job, logFile: string, deadline: number) => restartPinned(j.agentPackage && resolve(ROOT, j.agentPackage), () => node([H('cycle.ts'), '--restart'], logFile, noGameDeadline(deadline)));
// a reload inside a job (drift or a failed repro between profile.repros): close, restart, the job's asi and ini again, load
async function reloadGame(j: Job, logFile: string, deadline: number, why: string) {
  log(`${j.id}: reload (${why})`);
  await rwDrop();
  await closeGame(probe?.pid); stopPin();
  const rr = await restartCycle(j, logFile, deadline);
  if (rr.code !== 0) throw new Error(`reload: cycle.ts --restart exit ${rr.code}${pinWhy(rr.out)}`);
  binNote(BIN, 'ts3native.asi', readFileSync(asiPath(j))); copyFileSync(asiPath(j), join(BIN, 'ts3native.asi')); // --restart installs the source build
  const ini = mergeIni(baseIni(j), jobIni(j)); binNote(BIN, 'ts3native.ini', ini); writeFileSync(join(BIN, 'ts3native.ini'), ini);
  installFixesPackage(j);
  if (rwCutOf(j)) { // docs/270 §42 menu-prefix group: back to the menu with the job's start files; the caller runs the prefix + a new snapshot
    if (j.clearUserDirs) log(`${j.id}: clearUserDirs ${j.clearUserDirs.join(', ')}: ${clearUserDirs(j.clearUserDirs)} files deleted`);
    startProbe(j); stopPin = startPinner(pinConfig(j.pin));
    const end = Math.min(deadline, Date.now() + 300000);
    while ((await agent('ping'))?.ok !== true) { if (Date.now() > end) throw new Error('reload: agent not answering at the menu within 300 s'); await sleep(2000); }
    logVersionGate();
    loaded(j); // base switches: read after the prefix, in world
    return;
  }
  startProbe(j, isDirect(j) ? saveFile(saveOf(j)!) : undefined); stopPin = startPinner(pinConfig(j.pin));
  const ls = await cycleSave(j, saveFile(saveOf(j)!), logFile, deadline);
  if (ls.code !== 0) throw new Error(`reload: cycle.ts --save exit ${ls.code}${ls.timedOut ? ' (timeout)' : ''}`);
  logVersionGate();
  loaded(j); sess!.base = await snapshot(ioAgent);
}
// docs/270 §42: a menu-prefix group job on a game at the menu (fresh start or a fallback): the group's shared repro steps; a failure
// throws (the job fails, the game closes, the next job starts fresh and runs the prefix again)
const RW_USER = join(ROOT, 'probe-out', 'queue', 'rewind-user');
// from > 0 (docs/270 §51 derive): after a rewind to the held snapshot, only the steps between its cut and this job's (S1 -> S2)
async function rwPrefix(j: Job, row: any, logFile: string, deadline: number, from = 0) {
  const cut = rwCutOf(j), l0 = logSize();
  log(`${j.id}: rewind group ${rwGroups.get(j)}: ${from ? `derive ${rwSnapName(j)}` : 'shared prefix'} = ${j.run.repro} steps ${from}-${cut - 1}`);
  const t = Date.now(), r = await node([H('repro.ts'), 'run', j.run.repro!, '--no-load', '--steps', `${from}:${cut}`], logFile, deadline);
  row.prefixFail = r.code !== 0;
  row.prefix = `${from ? `derive ${rwSnapName(j)}: ` : ''}steps ${from}-${cut - 1}: exit ${r.code} (${Math.round((Date.now() - t) / 1000)} s)`;
  if (r.code !== 0) throw new Error(`rewind group ${from ? 'derive' : 'prefix'} (${j.run.repro} steps ${from}-${cut - 1}) exit ${r.code}${r.timedOut ? ' (timeout)' : ''}: ${(r.out.match(/FAIL.*/g) ?? []).slice(-1)[0]?.slice(0, 300) ?? ''}`);
  // the prefix's ts3native.log lines (world loads, born lines) count as the load part of every group job's log copy; a derive adds its own range
  if (from) sess!.ext = [l0, logSize()]; else { sess!.logOff = logSize(); sess!.ext = undefined; }
}
// a group job's ts3native.log copy: start-up + prefix [+ derive steps] + its own lines from `from`
const sessLog = (b: Buffer, from: number) => sess?.ext ? Buffer.concat([b.subarray(0, sess.logOff), b.subarray(...sess.ext), b.subarray(Math.max(from, sess.ext[1]))]) : logCopy(b, sess!.logOff, from);
// docs/270 §30: the tool holds the snapshot; quit it before the game closes (puts the pool worker minimums back)
async function rwDrop() { if (sess?.rw) { const rw = sess.rw; sess.rw = undefined; log(`rewind: snapshot dropped (tool exit ${await rw.quit()})`); } }
// docs/270 §33: every refusal reason with its owner goes to probe-out/rewind-refusals.jsonl; a kind+owner pair not seen before is logged
function noteRefusals(j: Job, c: string, op: { code: number; why: string[] }) {
  if (!op.code) return;
  try { for (const m of recordRefusals(REFUSALS, { queue: queueName, job: j.id, op: c, code: op.code, why: op.why })) log(`${j.id}: rewind: new refusal kind: ${m}`); }
  catch (e) { log(`rewind: refusal tally not written (${(e as Error).message})`); }
}
// after the load of a group's job whose next job is in the same group: snapshot; nothing ready -> the next job starts fresh
async function rwSnapshot(j: Job, row: any, logFile: string, deadline: number) {
  let bridgeRuns = true;
  try { pidOf('NvRemixBridge.exe'); } catch { bridgeRuns = false; }
  const why = rewindReady({ exe: rewindExe(), conf: existsSync(BRIDGE_CONF) ? readFileSync(BRIDGE_CONF, 'utf8') : null, bridgeRuns, log: existsSync(LOG) ? readFileSync(LOG, 'latin1') : '' });
  if (why) { row.snapshot = `skipped: ${why}`; log(`${j.id}: rewind snapshot skipped: ${why} (the next job starts fresh)`); return; }
  const kept = existsSync(LOG) && COMBASE_KEPT.test(readFileSync(LOG, 'latin1'));  // docs/270 §32: combase patched: no idle-end wait; §36: busy-worker wait
  const rw = rewindSession(pidOf(GAME_EXE), { agent, get, log: m => log(`${j.id}: ${m}`), settleS: kept ? 0 : SETTLE_S, settleBusy: kept,
    later: jobs.slice(jobs.indexOf(j) + 1).filter(x => rwGroups.get(x) === rwGroups.get(j)).length });
  const op = await rw.snapshot();
  row.snapshot = op.code === 0 ? `taken (${op.ms} ms)` : `${op.code === 2 ? 'refused' : 'failed'}: ${op.why.join('; ').slice(0, 200)}`;
  log(`${j.id}: rewind snapshot ${row.snapshot}`);
  noteRefusals(j, 'snapshot', op);
  if (op.code === 0 && j.clearUserDirs && rwCutOf(j)) try { log(`${j.id}: rewind: kept ${keepUserDirs(j.clearUserDirs, RW_USER)} clearUserDirs files with the snapshot`); }
  catch (e) { row.snapshot = `dropped: clearUserDirs copy failed (${(e as Error).message})`; log(`${j.id}: rewind snapshot ${row.snapshot}; tool exit ${await rw.quit()}`); return; }
  if (op.code === 0) { sess!.rw = rw; sess!.rwUsed = true; return; }
  log(`rewind: tool exit ${await rw.quit()}`);
  if (op.code === 2) return; // refused before any change: the game plays on, the next job starts fresh
  rwRun.failed++; row.rewindFailed = true;
  if (++rwFails >= 2) { rwOff = true; log('rewind: 2 failures in this run: off for the rest of it'); }
  await reloadGame(j, logFile, deadline, `rewind snapshot failed: ${op.why.join('; ').slice(0, 160)}`);
}
// before a group's later job: back to the snapshot; anything but a verified rewind with equal switches -> close + the same start fresh
async function rwStart(j: Job, row: any, logFile: string, deadline: number) {
  const op = await sess!.rw!.rewind();
  if (op.code === 0 && sess!.base) { const d = switchDiff(sess!.base, await readSwitches(ioAgent)); if (d.length) Object.assign(op, { code: 3, why: [`switches differ from the load after the rewind: ${d.slice(0, 6).join(', ')}`] }); }
  if (op.code === 0 && j.clearUserDirs && rwCutOf(j)) try { log(`${j.id}: rewind: ${putBackUserDirs(j.clearUserDirs, RW_USER)} clearUserDirs files put back from the snapshot copy`); }
  catch (e) { Object.assign(op, { code: 3, why: [`clearUserDirs put-back failed: ${(e as Error).message}`] }); }
  row.start = startLine(op); row.startMs = op.ms;
  noteRefusals(j, 'rewind', op);
  log(`${j.id}: start: ${row.start}`);
  if (op.code) log(`${j.id}: rewind: why in full: ${op.why.join('; ')}`); // row.start cuts it at 200 characters
  if (op.code) try { const g = bridgeGivenUp(readFileSync(join(BIN, 'rtx-remix', 'logs', 'bridge64.log'), 'utf8')); if (g) log(`${j.id}: rewind: bridge64.log: ${g}`); } catch { /* no bridge log */ }
  if (op.code === 0) { rwRun.rewinds.push(op.ms); row.session = { load: sess!.load, window: sess!.windows, line: `rewind to the snapshot after load #${sess!.load}` }; return; }
  if (op.code === 2) rwRun.refused++; else { rwRun.failed++; row.rewindFailed = true; if (++rwFails >= 2) { rwOff = true; log('rewind: 2 failures in this run: off for the rest of it'); } }
  const t = Date.now();
  await reloadGame(j, logFile, deadline, row.start);
  row.startMs = Date.now() - t; rwRun.fresh.push(row.startMs);
  row.session = { line: `fresh load (${row.start.split(' -> ')[0]})` };
}
// close the running game (pins back first)
async function endGame(j: Job) {
  await rwDrop();
  jobGuard = null; modeGuard = null; clicksOn = false;
  stopPin(); stopPin = () => {};
  const pin = pinConfig(j.pin);
  if (pin?.others.length || pinStatePending()) log(`${j.id}: pin: apps back: ${restorePins(pin)}`);
  await closeGame(probe?.pid);
}
// undo what the game start changed (game closed): configs, installer, content; errors for the row (stopWhy set as well)
async function restoreStart(id: string, logFile: string): Promise<string[]> {
  const errs: string[] = [];
  sess = null;
  if (existsSync(ourModsMf())) { // the game is closed; the manifest exists from before the first move, so this covers a job stopped anywhere after it
    let why = 'not tried', n = 0;
    for (let t = 0; t < 5 && why; t++) { try { n = vanillaRestore(ourModsSpec()); why = ''; } catch (e) { why = String((e as Error).message ?? e); await new Promise(r => setTimeout(r, 2000)); } }
    if (why) { stopWhy ||= `could not put back ts3native + ts3fixes (${why}); stash kept at ${ourModsSpec().stash}; node tools/harness/queue.ts --restore-content`; errs.push(stopWhy); log(`${id}: ${stopWhy}`); }
    else log(`${id}: ts3native + ts3fixes put back (${n} files, sha read back)`);
  }
  if (defaultIniOrig !== null) try { writeFileSync(DEFAULT_INI, defaultIniOrig); } catch (e) { stopWhy ||= `could not put back Bin/Default.ini (${e}; copy in probe-out/queue/bin-before)`; }
  if (s3ppIniOrig !== null) try { writeFileSync(S3PP_INI, s3ppIniOrig); } catch (e) { stopWhy ||= `could not put back Bin/Sims3Performance.ini (${e}; copy in probe-out/queue/bin-before)`; }
  if (s3ssTomlOrig !== null) try { writeFileSync(S3SS_TOML, s3ssTomlOrig); } catch (e) { stopWhy ||= `could not put back S3SS/S3SS.toml (${e}; copy in probe-out/queue/bin-before)`; }
  if (apexTomlOrig !== null) try { writeFileSync(APEX_TOML, apexTomlOrig); } catch (e) { stopWhy ||= `could not put back Apex Radiance/ApexRadiance.toml (${e}; copy in probe-out/queue/bin-before)`; }
  if (optionsIniOrig !== null) try { writeFileSync(OPTIONS_INI, optionsIniOrig); } catch (e) { stopWhy ||= `could not put back Options.ini (${e})`; }
  if (dxvkConfOrig !== null) try { writeFileSync(DXVK_CONF, dxvkConfOrig); } catch (e) { stopWhy ||= `could not put back Bin/dxvk.conf (${e}; copy in probe-out/queue/bin-before)`; }
  if (extraPending(BIN)) { // the game is closed here; a locked file gets a few tries, a leftover stops the queue (the next job would load it); the marker stays until the files are gone
    const names = extraOwned(extraMarker(BIN)).join(', ');
    let why = 'not tried';
    for (let t = 0; t < 5 && why; t++) { why = extraSweep(BIN, true); if (why) await new Promise(r => setTimeout(r, 2000)); }
    if (why) { stopWhy ||= `could not remove extraAsi files from Bin (${names}: ${why}); marker kept at Bin/extra-asi.queue.json`; errs.push(stopWhy); log(`${id}: ${stopWhy}`); } else log(`${id}: extraAsi removed from Bin (${names} + log)`);
  }
  for (const [p, orig] of [[DEFAULT_INI, defaultIniOrig], [S3PP_INI, s3ppIniOrig], [S3SS_TOML, s3ssTomlOrig], [APEX_TOML, apexTomlOrig], [DXVK_CONF, dxvkConfOrig], [OPTIONS_INI, optionsIniOrig]] as const) {
    const why = orig === null ? '' : readBack(p, orig); // docs/236 #16: the next job must not start on a config we think we put back
    if (why) { stopWhy ||= why; errs.push(why); log(`${id}: ${why}`); }
  }
  if (defaultIniOrig !== null && !readBack(DEFAULT_INI, defaultIniOrig)) rmSync(DEFAULT_INI + INI_BAK, { force: true }); // the original is back and read back: the on-disk copy is done
  defaultIniOrig = s3ppIniOrig = s3ssTomlOrig = apexTomlOrig = dxvkConfOrig = optionsIniOrig = null;
  if (d3d9Orig !== null) { // the DXVK dll must never stay out of Bin: retry, read back, then drop the backup copy
    let why = 'not tried';
    for (let t = 0; t < 5 && why; t++) { try { writeFileSync(D3D9_DLL, d3d9Orig); why = readBack(D3D9_DLL, d3d9Orig); } catch (e) { why = String(e); } if (why) await new Promise(r => setTimeout(r, 2000)); }
    if (why) { stopWhy ||= `could not put back the DXVK Bin/d3d9.dll (${why}); copy at Bin/d3d9.dll.dxvk-bak`; errs.push(stopWhy); log(`${id}: ${stopWhy}`); }
    else { try { rmSync(D3D9_BAK); } catch { /* backup already gone */ } d3d9Orig = null; log(`${id}: DXVK d3d9.dll put back (read back ok)`); }
  }
  // undo installer changes (game closed, so files are not locked); state unknown when this fails, so stop
  for (const [k, undo] of [['install', 'uninstall'], ['uninstall', 'install']] as const) {
    if (!applied[k].length) continue;
    const r = await node([join(ROOT, 'tools', 'setup', 'install-fixes.ts'), undo, '--only', applied[k].join(',')], logFile, Date.now() + 600000);
    if (r.code !== 0) { stopWhy ||= `could not undo install-fixes ${k} ${applied[k].join(',')} (exit ${r.code})`; errs.push(stopWhy); }
  }
  applied = { install: [], uninstall: [] };
  // content back (game closed above); the next cycle.ts --restart sees the Mods change and clears scriptCache
  if (lotsInstalled) { // generated library lots out before their CC goes
    lotsInstalled = false;
    let why = '';
    try {
      const rl = gameRunning() ? { removed: 0, problems: [`${GAME_EXE} still running`] } : removeLots();
      log(`${id}: ccLots: ${rl.removed} lots removed from ${LIBRARY}${rl.problems.length ? `; problems: ${rl.problems.slice(0, 3).join('; ')}` : ''}`);
      if (rl.problems.length) why = `ccLots removal incomplete, manifest kept: ${LOTS_MANIFEST}`;
    } catch (e) { why = `ccLots removal failed: ${String(e).split('\n')[0]}; run --restore-content`; }
    if (why) { stopWhy ||= why; errs.push(why); }
  }
  if (modInstalled) { // mod set back to its set dir (cache-clear by the ccSet / content restore below when they run)
    modInstalled = false;
    let why = '';
    try {
      const rs = gameRunning() ? { restored: 0, problems: [`${GAME_EXE} still running`] } : restoreContent(MOD_DIR);
      log(`${id}: modSet: ${rs.restored} packages moved back${rs.problems.length ? `; ${rs.problems.length} problems: ${rs.problems.slice(0, 3).join('; ')}` : ''}`);
      if (rs.problems.length) why = `modSet restore incomplete (${rs.problems.length} problems), manifest kept: ${manifestOf(MOD_DIR)}`;
      else if (!stashed && !ccInstalled && (await node([fixesTool, 'install', '--only', 'cache-clear'], logFile, Date.now() + 600000)).code !== 0) why = 'install-fixes cache-clear failed after the modSet restore';
    } catch (e) { why = `modSet restore failed: ${String(e).split('\n')[0]}; run --restore-content`; }
    if (why) { stopWhy ||= why; errs.push(why); }
  }
  if (ccInstalled) { // synthetic CC back to its set dir before the content stash comes back
    ccInstalled = false;
    let why = '';
    try {
      const rs = gameRunning() ? { restored: 0, problems: [`${GAME_EXE} still running`] } : restoreContent(CC_DIR);
      log(`${id}: ccSet: ${rs.restored} packages moved back${rs.problems.length ? `; ${rs.problems.length} problems: ${rs.problems.slice(0, 3).join('; ')}` : ''}`);
      if (rs.problems.length) why = `ccSet restore incomplete (${rs.problems.length} problems), manifest kept: ${manifestOf(CC_DIR)}`;
      else if (!stashed && (await node([fixesTool, 'install', '--only', 'cache-clear'], logFile, Date.now() + 600000)).code !== 0) why = 'install-fixes cache-clear failed after the ccSet restore';
    } catch (e) { why = `ccSet restore failed: ${String(e).split('\n')[0]}; run --restore-content`; }
    if (why) { stopWhy ||= why; errs.push(why); }
  }
  if (stashed) {
    stashed = false;
    let why = '';
    try {
      const rs = gameRunning() ? { restored: 0, problems: [`${GAME_EXE} still running`] } : restoreContent(CONTENT_STASH);
      log(`${id}: content: ${rs.restored} packages moved back${rs.problems.length ? `; ${rs.problems.length} problems: ${rs.problems.slice(0, 3).join('; ')}` : ''}`);
      if (rs.problems.length) why = `content restore incomplete (${rs.problems.length} problems), manifest kept: ${manifestOf(CONTENT_STASH)}`;
      else if ((await node([fixesTool, 'install', '--only', 'cache-clear'], logFile, Date.now() + 600000)).code !== 0) why = 'install-fixes cache-clear failed after the content restore';
    } catch (e) { why = `content restore failed: ${String(e).split('\n')[0]}; run --restore-content`; }
    if (why) { stopWhy ||= why; errs.push(why); }
  }
  return errs;
}
const stuckOf = (tag: string) => { try { return JSON.parse(readFileSync(join(ROOT, 'probe-out', 'profile', `${tag}-stuck.json`), 'utf8')).length; } catch { return 0; } };
for (const w of pairs) log(w);
const queueT0 = Date.now();
for (const [n, j] of jobs.entries()) {
  await waitHold(log); // crash-triage build running (hold.ts, AGENTS.md Rules): no next job until it is done
  if (!values['dry-run']) await waitConsole(consoleCheck, log); // another user took the console: hold + wait, no job refuses (docs/236)
  if (!values['dry-run']) { try { const l = reapLine(); if (l) log(l); } catch { /* never fails the queue */ } }
  markJob(j.id); // hold.ts wait-job-end waits for this to go
  const t0 = new Date().toISOString(), deadline = Date.now() + (j.timeoutMin ?? 60) * 60000;
  relaunched.clear(); seenPids.clear(); // crash pickup: only this job's game PIDs (triage)
  // 2026-10-25: a child that threw left the game up; closing it here made the job a CRASH with an old xcpt (sv-jobyield-verify)
  let closedByUs = false;
  const closeLost = () => { closedByUs = gameRunning(); return closeGame(probe?.pid); };
  const logFile = join(OUT, `${queueName}-${date}-${j.id}.log`), logOff = existsSync(logFile) ? statSync(logFile).size : 0;
  process.env.TS3_AGENT_ARM = (j as any).agentArm ?? ''; // agentArm: agent command cycle.ts sends with {arm:true} before load_save
  process.env.TS3_HANG_DIR = join(OUT, `${profileTag(j)}-hang`); // children capture a hung game here before the kill (game-alive.ts captureHang)
  const sections = [...new Set(Object.keys(j.ini ?? {}).map(k => k.split('.')[0]))];
  const s = saveOf(j)!;
  log(`== ${j.id} (${n + 1}/${jobs.length})${j.note ? `: ${j.note}` : ''}; log ${logFile}`);
  const row: any = { time: t0, apexAsi: binApex(), ...machineField(machineTag()), queue: queueName, build, job: j.id, base: rowBase(j), note: j.note ?? null, asi: j.asi, asiSha: sha(asiPath(j)), ini: rowIni(j), fixes: j.fixes ?? null,
    save: s, content: j.content ?? 'as-is', contentMoved: 0, run: j.run, gameArgs: j.gameArgs ?? [], defaultIni: j.defaultIni ?? null, s3ppIni: j.s3ppIni ?? null, s3ssToml: j.s3ssToml ?? null, dxvkConf: j.dxvkConf ?? null, profileTag: j.run.profile ? profileTag(j) : null, exitCode: null, verdict: [], pass: false, crashed: false, crash: null, timedOut: false, memory: {}, counters: {}, error: null };
  log(`${j.id}: Bin ApexRadiance.asi ${row.apexAsi}`);
  const pin = pinConfig(j.pin, process.env, undefined, isTimingJob(j)), machineFile = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-machine.jsonl`);
  const sweepFile = machineFile.replace(/-machine\.jsonl$/, '-sweep.json');
  process.env.TS3_SWEEP_ON = pin?.sweep ? '1' : '0'; // machine-load.ts in children (profile-world.ts): rule figures from the apps on the game CPUs
  if (pin) process.env.TS3_GAME_CPUS = pin.cpus; // child samplers (profile-world.ts) split by the same set
  row.pin = describePin(pin);
  if (j.rerunOf) row.rerunOf = j.rerunOf;
  if (j.retryOf) row.retryOf = j.retryOf;
  if (j.kcOf) row.kcOf = j.kcOf;
  let miss: string[] = [];
  if (j.skipIfMissing) try { miss = missingFixes(execFileSync(process.execPath, [fixesTool, 'plan', '--only', j.fixes!.install!.join(',')], { windowsHide: true, cwd: ROOT, encoding: 'utf8' })); } catch (e) { log(`${j.id}: install-fixes plan: ${String(e).split('\n')[0]}`); } // the install below then decides
  if (miss.length) {
    row.verdict = [`N/A: skipped, download missing: ${miss.join('; ')}`]; row.end = t0; row.minutes = 0; row.na = naRow(row);
    appendFileSync(jsonl, JSON.stringify(row) + '\n');
    appendFileSync(md, `| ${j.id} | ${t0.slice(11, 16)} (${pht(t0)}) | 0 | **N/A** | ${row.verdict[0].replace(/\|/g, '/')} | - | - | - | - |${machineCols(machineTag()).cell(MACHINE)}\n`);
    log(`${j.id}: ${row.verdict[0]}`); clearJob(); continue;
  }
  // 2026-11-19 rc-1119a bp-save-bundle-big: BigSave-LR was not in Saves/; the game's load-error dialog and a 600 s wait read as a save-path FAIL
  if (!sess && s !== 'menu' && (j.run.profile || j.run.repro) && hashSave(join(SAVES, /\.sims3$/i.test(s) ? s : `${s}.sims3`)) === 'missing') {
    row.verdict = [`N/A: save ${s} missing in Saves/ (copy it back, then rerun)`]; row.end = t0; row.minutes = 0; row.na = naRow(row);
    appendFileSync(jsonl, JSON.stringify(row) + '\n');
    appendFileSync(md, `| ${j.id} | ${t0.slice(11, 16)} (${pht(t0)}) | 0 | **N/A** | ${row.verdict[0].replace(/\|/g, '/')} | - | - | - | - |${machineCols(machineTag()).cell(MACHINE)}\n`);
    log(`${j.id}: ${row.verdict[0]}`); clearJob(); continue;
  }
  const at = join(SAVES, saveFile(s));
  const unwritten = unwrittenSave(s, jobs.slice(0, n).flatMap(x => writtenSaves(x, REPROS)), existsSync(at) ? statSync(at).mtimeMs : undefined, queueT0);
  if (unwritten && !values['dry-run']) {
    row.verdict = [unwritten]; row.end = t0; row.minutes = 0; row.harnessVoid = true;
    appendFileSync(jsonl, JSON.stringify(row) + '\n');
    appendFileSync(md, `| ${j.id} | ${t0.slice(11, 16)} (${pht(t0)}) | 0 | **VOID** | ${unwritten} | - | - | - | - |${machineCols(machineTag()).cell(MACHINE)}\n`);
    log(`${j.id}: ${unwritten}`); clearJob(); continue;
  }
  // precheck.ts: an offline need the repo's world facts already refute: the job is not launched (HOLLOW-PRE, not a FAIL, the queue goes on)
  const pre = (() => { try { return offlineFails(j); } catch (e) { log(`${j.id}: precheck error, job runs: ${String(e).split('\n')[0]}`); return []; } })();
  if (pre.length) {
    row.verdict = [`N/A: HOLLOW-PRE ${pre.join('; ')}`]; row.end = t0; row.minutes = 0; row.na = naRow(row);
    appendFileSync(jsonl, JSON.stringify(row) + '\n');
    appendFileSync(md, `| ${j.id} | ${t0.slice(11, 16)} (${pht(t0)}) | 0 | **N/A** | ${row.verdict[0].replace(/\|/g, '/')} | - | - | - | - |${machineCols(machineTag()).cell(MACHINE)}\n`);
    log(`${j.id}: ${row.verdict[0]}`); clearJob(); continue;
  }
  // docs/377 skip-fixed: a hard step whose failure a ledger fix already covers (fix not in this job's build) is skipped inside a live chain; never fatal
  const sf = (() => { try { return skipFixedGate(file, queueJson, j, ROOT, m => log(m)); } catch (e) { log(`${j.id}: skip-fixed error, job runs: ${String(e).split('\n')[0]}`); return null; } })();
  if (sf?.skip) {
    row.verdict = [`N/A: SKIPPED-FIXED ${sf.skip}`]; row.end = t0; row.minutes = 0; row.na = naRow(row);
    appendFileSync(jsonl, JSON.stringify(row) + '\n');
    appendFileSync(md, `| ${j.id} | ${t0.slice(11, 16)} (${pht(t0)}) | 0 | **N/A** | ${row.verdict[0].replace(/\|/g, '/')} | - | - | - | - |${machineCols(machineTag()).cell(MACHINE)}\n`);
    log(`${j.id}: ${row.verdict[0]}`); clearJob(); continue;
  }
  if (sf?.known) row.knownFixed = sf.known;
  const guarded = guardedSaves(s);
  row.saveHashes = { before: hashSaves(SAVES, guarded) };
  let stopLoad: (() => Promise<void>) | null = null, iniUsed: string | undefined, stopSweep = () => {};
  // docs/170 §2: sess is still set only when the job before kept its game for this one (same key, reuse on, carry-over check ok)
  const reused = !!sess;
  row.session = reused ? { load: sess!.load, window: sess!.windows, line: `reused session (#${sess!.windows} since load)`, before: sess!.carry ?? null } : { line: 'fresh load' };
  row.start = reused ? 'reused session' : 'fresh';
  if (reused) log(`${j.id}: ${row.session.line}; game start steps skipped`);
  else { stopPin = () => {}; probe = undefined; applied = { install: [], uninstall: [] }; launched = false; defaultIniOrig = s3ppIniOrig = s3ssTomlOrig = apexTomlOrig = dxvkConfOrig = optionsIniOrig = null; stashed = false; ccInstalled = false; modInstalled = false; lotsInstalled = false; lastBuild = null; }
  let jobLogOff = 0, rwOffs: { sh: number; aut: number } | null = null; // rwOffs: Bin jsonl sizes at a rewound job's start (not truncated then)
  try {
    if (!noOurs(j) && !existsSync(asiPath(j))) throw new Error(`asi missing: ${j.asi} (refused before touching the game)`);
    if (j.ccSet && !ccSetReady(j.ccSet)) throw new Error(`ccSet missing or empty: ${[j.ccSet].flat().join(' + ')} (make it with tools/cc-gen.ts; refused before touching the game)`);
    if (j.ccLots && !(existsSync(join(ROOT, j.ccLots)) && lotFiles(join(ROOT, j.ccLots)).length)) throw new Error(`ccLots missing or empty: ${j.ccLots} (make it with tools/cc-lot-gen.ts; refused before touching the game)`);
    if (j.modSet && !ccSetReady(j.modSet)) throw new Error(`modSet missing or empty: ${j.modSet} (build it with tools/mod-set.ts build; refused before touching the game)`);
    if (!values['dry-run']) {
      if (j.agentPackage) log(`${j.id}: agentPackage ${j.agentPackage} (${agentPkg.install(j.agentPackage).slice(0, 12)}) in build/ts3agent.package`);
      else { const l = agentPkg.release(); if (l) log(`${j.id}: ${l}`); }
    }
    if (!reused) { // ---- game start and load (indent kept: the pre-docs/170 body)
    if (j.run.worldimage && !existsSync(String(jobIni(j)!['WorldImage.Helper']))) throw new Error(`worldimage helper missing: ${jobIni(j)!['WorldImage.Helper']} (build: native\\worldimage\\build.cmd; refused before touching the game)`);
    if (staleAsi(j)) console.log(`${stamp()} queue: WARN ${staleAsi(j)} (tested = newest master set in builds.json)`);
    if (!values['dry-run']) await ensureSteam();
    if (CONTENT[row.content].length) {
      await closeGame(); // files must not be open when they move
      if (gameRunning()) throw new Error(`content: ${GAME_EXE} still running, nothing moved`);
      const files = contentFiles(join(USER, 'Mods'), contentSets(row.content), fixFiles(FIXES_STATE, CONTENT[row.content]));
      stashed = true; // from here on the manifest exists, even if a move below throws
      stashContent(join(USER, 'Mods'), CONTENT_STASH, files, { queue: queueName, job: j.id, content: row.content });
      row.contentMoved = files.length;
      log(`${j.id}: content ${row.content}: ${files.length} packages moved to ${CONTENT_STASH}`);
      const rc = await node([fixesTool, 'install', '--only', 'cache-clear'], logFile, noGameDeadline(deadline));
      if (rc.code !== 0) throw new Error(`install-fixes cache-clear exit ${rc.code}`);
    }
    if (j.modSet) {
      await closeGame();
      if (gameRunning()) throw new Error(`modSet: ${GAME_EXE} still running, nothing moved`);
      const { dir, files } = ccPlan(j.modSet), clash = modClash(join(USER, 'Mods', 'Packages'), files, MOD_DIR), msp = modSetProblem(dir);
      if (msp) throw new Error(`modSet ${j.modSet}: ${msp} (nothing moved)`);
      if (clash.length) throw new Error(`modSet ${j.modSet}: already under Mods/Packages: ${clash.join(', ')} (a second copy of the same mod; drop it from the set; nothing moved)`);
      modInstalled = true; // manifest from here on, even if a move below throws
      stashContent(dir, MOD_DIR, files, { queue: queueName, job: j.id, modSet: j.modSet });
      row.modSet = j.modSet; row.modMoved = files.length;
      log(`${j.id}: modSet ${j.modSet}: ${files.length} packages moved to ${MOD_DIR}`);
      const rc = await node([fixesTool, 'install', '--only', 'cache-clear'], logFile, noGameDeadline(deadline));
      if (rc.code !== 0) throw new Error(`install-fixes cache-clear exit ${rc.code}`);
      // inventory (docs/302 §5): what was installed; before ccSet, so the scan never walks a 20k-package CC set; read-only, a failure is noted, not fatal
      const sc = spawnSync(process.execPath, [join(ROOT, 'tools', 'offload-override-scan.ts'), '--summary'], { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 600000 });
      const scan = sc.status === 0 ? sc.stdout.slice(Math.max(0, sc.stdout.lastIndexOf('\n{'))) : `scan failed (exit ${sc.status}${sc.error ? `, ${sc.error.message}` : ''}): ${(sc.stderr ?? '').slice(-300)}`;
      writeFileSync(row.modInventory = join(OUT, `${queueName}-${date}-${j.id}-modset.txt`), modInventory(j.modSet, join(ROOT, j.modSet), files, scan));
      log(`${j.id}: modSet inventory: ${row.modInventory}${sc.status === 0 ? '' : ' (offload-override-scan failed, see file)'}`);
    }
    if (j.ccSet) {
      await closeGame();
      if (gameRunning()) throw new Error(`ccSet: ${GAME_EXE} still running, nothing moved`);
      const { dir, files } = ccPlan(j.ccSet);
      ccInstalled = true; // manifest from here on, even if a move below throws
      stashContent(dir, CC_DIR, files, { queue: queueName, job: j.id, ccSet: j.ccSet });
      row.ccSet = j.ccSet; row.ccMoved = files.length;
      log(`${j.id}: ccSet ${j.ccSet}: ${files.length} packages moved to ${CC_DIR}`);
      const rc = await node([fixesTool, 'install', '--only', 'cache-clear'], logFile, noGameDeadline(deadline));
      if (rc.code !== 0) throw new Error(`install-fixes cache-clear exit ${rc.code}`);
    }
    if (j.ccLots) {
      await closeGame();
      if (gameRunning()) throw new Error(`ccLots: ${GAME_EXE} still running, nothing copied`);
      lotsInstalled = true; // manifest from here on
      const files = installLots(join(ROOT, j.ccLots));
      row.ccLots = j.ccLots; row.ccLotsCopied = files.length;
      log(`${j.id}: ccLots ${j.ccLots}: ${files.length} lots copied to ${LIBRARY}`);
    }
    if (j.clearUserDirs) {
      await closeGame();
      if (gameRunning()) throw new Error(`clearUserDirs: ${GAME_EXE} still running, nothing deleted`);
      log(`${j.id}: clearUserDirs ${j.clearUserDirs.join(', ')}: ${clearUserDirs(j.clearUserDirs)} files deleted`);
    }
    if (j.atlasSet && !values['dry-run']) { // atlas-set.ts: stage (offline, once) and install the generated set, game closed
      await closeGame();
      if (gameRunning()) throw new Error(`atlasSet: ${GAME_EXE} still running, nothing installed`);
      for (const l of atlasSetStage(j.atlasSet)) log(`${j.id}: ${l}`);
      const p = atlasSetInstall(j.atlasSet, USER);
      row.atlasSet = { set: j.atlasSet.set, copied: p.copy.length, same: p.same.length };
      log(`${j.id}: atlasSet ${j.atlasSet.set}: ${p.copy.length} files installed, ${p.same.length} already there`);
    }
    const r0 = await restartCycle(j, logFile, deadline);
    if (r0.code !== 0) throw new Error(`cycle.ts --restart exit ${r0.code}${pinWhy(r0.out)}`);
    if (VANILLA) { // read back before the game starts; a miss FAILs the job here (H-fault #4)
      const vp = vanillaProblems(vanillaSpec());
      row.vanilla = { readBack: vp.length ? vp : 'OK', na: VANILLA_NA };
      if (vp.length) throw new Error(`vanilla read-back: ${vp.join('; ')}; refused before the game started`);
    } else if (j.ourMods === false) { // after --restart, which installs build/ts3fixes.package; install read-back failing leaves the manifest for restoreStart
      if (gameRunning()) throw new Error(`ourMods false: ${GAME_EXE} still running, nothing moved`);
      const miss = community().filter(c => !existsSync(join(BIN, c)));
      if (miss.length) throw new Error(`ourMods false: community file ${miss.join(', ')} missing from Bin; refused before the game started`);
      const m = vanillaInstall(ourModsSpec());
      row.ourMods = { removed: m.entries.map(e => e.rel), kept: [...community(), 'other Mods', 'ts3agent.package', 'ts3-nointro.package', 'Frida probe'], na: OURMODS_NA };
      log(`${j.id}: ourMods false: ${row.ourMods.removed.join(', ')} moved to ${ourModsSpec().stash}, read back ok`);
    } else {
    installFixesPackage(j);
    binNote(BIN, 'ts3native.asi', readFileSync(asiPath(j))); copyFileSync(asiPath(j), join(BIN, 'ts3native.asi'));
    const ini = mergeIni(baseIni(j), jobIni(j)); binNote(BIN, 'ts3native.ini', ini); writeFileSync(join(BIN, 'ts3native.ini'), ini);
    // ts3native appends Bin/autshadow.jsonl across loads ([AutShadow] live-drop, dry-diff, dry-sim-mis): fresh per job
    try { writeFileSync(join(BIN, 'autshadow.jsonl'), ''); } catch (e) { log(`${j.id}: truncate autshadow.jsonl: ${e}`); }
    }
    if (callSitesOffNote(j)) log(`${j.id}: ${callSitesOffNote(j)}`);
    if (j.defaultIni) { // the original goes to Default.ini.queue-bak first (a killed queue is recoverable); every merged key is read back from the file
      defaultIniOrig = iniBackupWrite(DEFAULT_INI, mergeIni(readFileSync(DEFAULT_INI, 'utf8'), j.defaultIni));
      const back = readFileSync(DEFAULT_INI, 'utf8');
      for (const [k, v] of Object.entries(j.defaultIni)) {
        const line = iniLine(back, k), want = typeof v === 'boolean' ? (v ? '1' : '0') : String(v);
        if (line.slice(line.indexOf('=') + 1).trim() !== want) throw new Error(`defaultIni: ${k} read back as "${line}" from ${DEFAULT_INI}, want ${want}`);
        log(`${j.id}: ${DEFAULT_INI} read back [${k.slice(0, k.lastIndexOf('.'))}] ${line}`);
      }
    }
    if (j.extraAsi) {
      const src = resolve(ROOT, j.extraAsi.asi), name = basename(src);
      const got = extraAsiInstall(BIN, extraMarker(BIN), src, mergeIni('', j.extraAsi.ini ?? {}), j.extraAsi.sha256);
      log(`${j.id}: extraAsi Bin/${name} (sha256 ${got}${j.extraAsi.sha256 ? ', pinned' : ''}) + ${extraIni(name)}: ${Object.entries(j.extraAsi.ini ?? {}).map(([k, v]) => `${k}=${v}`).join(', ') || 'no keys'}`);
    }
    if (j.optionsIni) {
      if (!existsSync(OPTIONS_INI)) throw new Error('optionsIni: <user>/Options.ini missing (start the game once)');
      optionsIniOrig = readFileSync(OPTIONS_INI, 'utf8'); writeFileSync(OPTIONS_INI, mergeIni(optionsIniOrig, j.optionsIni));
    }
    if (j.s3ppIni) {
      if (!existsSync(S3PP_INI)) throw new Error('s3ppIni: Bin/Sims3Performance.ini missing (s3pp not installed)');
      s3ppIniOrig = readFileSync(S3PP_INI, 'utf8'); const s3 = mergeIni(s3ppIniOrig, j.s3ppIni); binNote(BIN, 'Sims3Performance.ini', s3); writeFileSync(S3PP_INI, s3);
    }
    if (j.s3ssToml) {
      if (!existsSync(S3SS_TOML)) throw new Error('s3ssToml: S3SS/S3SS.toml missing (s3ss-config not installed)');
      s3ssTomlOrig = readFileSync(S3SS_TOML, 'utf8'); writeFileSync(S3SS_TOML, mergeIni(s3ssTomlOrig, tomlSet(j.s3ssToml)));
    }
    if (j.apexProfiler || j.apexToml) { // apexToml: any Apex keys for the job (an Apex feature's A/B, docs/301)
      if (!existsSync(APEX_TOML)) throw new Error('apexProfiler/apexToml: Apex Radiance/ApexRadiance.toml missing (Bin state apex not set?)');
      apexTomlOrig = readFileSync(APEX_TOML, 'utf8');
      writeFileSync(APEX_TOML, mergeIni(apexTomlOrig, tomlSet({ ...(j.apexProfiler ? APEX_PROFILER_KEYS : {}), ...(j.apexToml ?? {}) })));
    }
    if (j.d3d9Dll) {
      const src = join(ROOT, j.d3d9Dll);
      if (!existsSync(src)) throw new Error(`d3d9Dll missing: ${j.d3d9Dll} (build it: node tools/d3d9on12-test/build.ts)`);
      if (d3d9Orig === null) { // first swap: backup on disk first, so a killed queue is recoverable at the next start
        const orig = readFileSync(D3D9_DLL); writeFileSync(D3D9_BAK, orig);
        const bad = readBack(D3D9_BAK, orig); if (bad) throw new Error(`d3d9Dll: backup of the DXVK dll failed (${bad}); Bin untouched`);
        d3d9Orig = orig;
      }
      try { rmSync(D3D9_PROXY_LOG); } catch { /* none yet */ }
      writeFileSync(D3D9_DLL, readFileSync(src));
      log(`${j.id}: Bin/d3d9.dll = ${j.d3d9Dll} (sha ${sha(D3D9_DLL)}); DXVK dll backed up to d3d9.dll.dxvk-bak`);
    }
    if (j.dxvkConf) {
      if (!existsSync(DXVK_CONF)) throw new Error('dxvkConf: Bin/dxvk.conf missing (dxvk-conf not installed)');
      dxvkConfOrig = readFileSync(DXVK_CONF, 'utf8'); const conf = mergeConf(dxvkConfOrig, j.dxvkConf); binNote(BIN, 'dxvk.conf', conf); writeFileSync(DXVK_CONF, conf);
    }
    for (const [k, ids] of [['install', j.fixes?.install], ['uninstall', j.fixes?.uninstall]] as const) {
      if (!ids?.length) continue;
      applied[k] = [...ids]; // before the run: a failed install may have placed part of its files, restoreStart undoes those too
      const r = await node([join(ROOT, 'tools', 'setup', 'install-fixes.ts'), k, '--only', ids.join(',')], logFile, noGameDeadline(deadline));
      if (r.code !== 0) throw new Error(`install-fixes ${k} exit ${r.code}`);
    }
    const ld = s === 'menu' ? s : storyCopy(j, s);
    if (ld !== s) { // fresh copy each job; the name starts with Story-, so the rm can never hit a Baseline save
      // before the launch: a launch direct game opens this file at start-up
      rmSync(join(SAVES, saveFile(ld)), { recursive: true, force: true });
      cpSync(join(SAVES, saveFile(s)), join(SAVES, saveFile(ld)), { recursive: true });
      log(`${j.id}: story scratch copy ${saveFile(s)} -> ${saveFile(ld)}`);
    }
    startProbe(j, isDirect(j) ? saveFile(ld) : undefined);
    stopPin = startPinner(pin); // waits for TS3W.exe, then keeps it (and the apps) on their CPUs
    stopLoad = startMachineLoad(machineFile, 30, pin?.cpus ?? gameCpus());
    stopSweep = startSweep(pin, sweepFile, machineFile); // timing jobs: every other process off the game CPUs (pin.ts)
    if (s === 'menu') {
      let up = false, misses = 0, nextCheck = Date.now() + GUARD_MS;
      const end = Math.min(deadline, Date.now() + 300000);
      while (!up && Date.now() < end) {
        up = (await agent('ping'))?.ok === true;
        if (!up && Date.now() >= nextCheck) { // same fail-fast rule as run(): two misses ~30 s apart
          nextCheck = Date.now() + GUARD_MS;
          const why = jobGuard();
          misses = why ? misses + 1 : 0;
          if (misses >= 2) { stall = `${why} for ~${2 * GUARD_MS / 1000} s (fail-fast guard)`; throw new Error(`waiting for the menu: ${stall}`); }
        }
        if (!up) await sleep(2000);
      }
      if (!up) throw new Error('agent not answering at the menu within 300 s');
    } else {
      const r = await cycleSave(j, saveFile(ld), logFile, deadline);
      if (r.code !== 0) throw new Error(`cycle.ts --save exit ${r.code}${r.timedOut ? ' (timeout)' : ''}`);
      row.launch = isDirect(j) ? 'direct' : 'menu';
      try { row.loadSplit = parseLoadSplit(readFileSync(logFile, 'utf8').slice(logOff)); if (row.loadSplit) log(`${j.id}: load split (${row.launch}): launch->menu ${row.loadSplit.menuS ?? '-'} s, menu->live ${row.loadSplit.liveS} s, peak private ${row.loadSplit.peakPrivateMB ?? '-'} MB, launch->live ${row.loadSplit.totalS ?? '-'} s`); } catch { /* the split is a measurement aid, never a job failure */ }
    }
    logVersionGate();
    loaded(j); clicksOn = true;
    row.startMs = Date.now() - Date.parse(t0); rwRun.fresh.push(row.startMs);
    } else {
      stopLoad = startMachineLoad(machineFile, 30, pin?.cpus ?? gameCpus());
      stopSweep = startSweep(pin, sweepFile, machineFile);
      if (sess!.rw) await rwStart(j, row, logFile, deadline); // docs/270 §30
      if (sess!.rw && rwLeaves(j)) await rwDrop(); // before its load / quit / travel, or its sweep's own session
    } // ---- end of game start and load
    sess!.reuse = reuseOf(j); // this job's limits decide whether the next one may take the game over
    const rwNext = !rwOff && rwPlan(jobs[n + 1], j) !== 'fresh' && !rwLeaves(j); // docs/270 §51: snapshot only when the next job rewinds to it or derives from it
    if (rwCutOf(j) && !/^rewind \(/.test(row.start)) await rwPrefix(j, row, logFile, deadline); // menu prefix (docs/270 §42): the game is at the menu
    else if (rwCutOf(j) && rwPlan(j, jobs[n - 1]) === 'leave') { await rwDrop(); await rwPrefix(j, row, logFile, deadline, rwCutOf(jobs[n - 1])); sess!.base = null; } // shared final: no snapshot over the reload
    else if (rwCutOf(j) && rwPlan(j, jobs[n - 1]) === 'derive') { await rwPrefix(j, row, logFile, deadline, rwCutOf(jobs[n - 1])); await rwDrop(); } // S1 -> S2: rewound to S1, its steps to S2, S1 dropped (one slot)
    if ((sess!.reuse || itemsOf(j) || rwNext) && !sess!.base) sess!.base = await snapshot(ioAgent); // switch values and world right after the load
    if (rwNext && !sess!.rw) await rwSnapshot(j, row, logFile, deadline);
    jobLogOff = logSize();
    const fsize = (f: string) => { try { return statSync(join(BIN, f)).size; } catch { return 0; } };
    if (/^rewind \(/.test(row.start)) rwOffs = { sh: fsize('ts3native-shadow.jsonl'), aut: fsize('autshadow.jsonl') };
    if (rwOffs) apexLogOff = sizeOf(APEX_LOG); // a rewound job keeps only its own Apex log lines
    if (j.run.menuMemory) await sleep((j.run.menuMemory.waitS ?? 60) * 1000);
    if (j.run.menuMemory?.draws) { // 0.0 means gRandomGen not cached yet (docs/27 §1.1)
      row.rngDraws = [];
      for (let i = 0; i < j.run.menuMemory.draws; i++) row.rngDraws.push((await agent('reflect_call', { path: 'Sims3.SimIFace.RandomGen.NextDouble' }))?.result ?? null);
    }
    const jobIniText = iniUsed = noOurs(j) ? '' : readFileSync(join(BIN, 'ts3native.ini'), 'utf8');
    row.featuresOn = iniFeaturesOn(jobIniText); log(`${j.id}: ts3native.ini features on: ${row.featuresOn.join(', ') || 'none'}${noOurs(j) ? ' (no ts3native)' : ''}`);
    // self check before any arm runs (fail fast): no ts3native hook FAIL line, route worker hook not refused. The hook installs at the
    // first worker plan, which comes only after profile-world's paused setup and profiler attach, so 'wait' is normal here: the run
    // guard (hookFailLine every GUARD_MS) and the post-run asyncIdle check catch a later refusal
    const why0 = noOurs(j) ? '' : hookFailLine(existsSync(LOG) ? readFileSync(LOG, 'latin1') : '') || routeHookState(jobIniText, await get('native'));
    if (why0 && why0 !== 'wait') throw new Error(why0);
    row.memory.before = await get('memory');
    const resetMax = !!j.ini?.['Verify.Enabled'];
    const c0 = await get(resetMax ? 'native?vfresetmax=1' : 'native'); // read first, then the [Verify] maxima start again
    const gate = counterGate(c0, j.minCounters);
    if (gate) throw new Error(`${gate}; refused, nothing run`);
    // docs/416: the re-cloud trigger off unless this job tests it (a fresh game start reads the tuning default), read back
    const rcAuto = recloudAutoFor(j, noOurs(j));
    const setRecloudAuto = async () => {
      if (rcAuto === null) return;
      const res = (await agent('patches', { cloudedrecloudauto: rcAuto }).catch(() => null))?.result, got = res?.cloudedrecloudauto ?? res?.unlisted?.cloudedrecloudauto; // an unlisted switch reads back under unlisted
      row.recloudAuto = got ?? null; log(`${j.id}: cloudedrecloudauto ${rcAuto ? 'on' : 'off'} (read back ${got ?? 'none'})`);
      if (rcAuto && got !== true) throw new Error(`cloudedrecloudauto on not read back (${got ?? 'none'}); refused, nothing run`);
    };
    await setRecloudAuto();
    // a reload mid-job (repro windows, rewind games) starts a new game: fresh /native counters and a rewritten ts3native.log.
    // nativeRequire adds up each game's own delta; the final log copy starts at the new load (ruleLogs reads the slices before)
    const nSegs: Record<string, number>[] = [];
    let nFrom = c0;
    const reloadJob = async (why: string) => {
      if (j.nativeRequire) { const n = await get('native'); if (!n) row.nativeSegLost = true; nSegs.push(flatDelta(nFrom, n)); }
      await reloadGame(j, logFile, deadline, why);
      await setRecloudAuto();
      if (j.nativeRequire) nFrom = await get('native');
      jobLogOff = sess!.logOff;
      if (rwOffs) rwOffs.sh = 0; // ts3native-shadow.jsonl is made anew at each game start (p4.cpp CREATE_ALWAYS); autshadow appends
    };
    const fixRead = async () => ({ p: (await agent('patches'))?.result, t: (await agent('time'))?.result }); // ts3fixes rows of ACTIVITY
    const fx0 = !VANILLA && (j.run.profile || j.run.soak || j.ourMods === false) ? await fixRead() : null;
    // rewound after this run (docs/270 §36): no kept frames session and no repro save
    const items = itemsOf(j), args = j.run.profile && !items ? profileArgs(j, j.run.profile, profileTag(j), [...sessionFlags(j), ...(rwNext && sess!.rw ? ['--rewind-next'] : [])]) : runArgs(j);
    let afterRun: { mem: any; native: any } | null = null;
    // early machine-load verdict (PLAN.md 2026-10-24): a timing run on a noisy machine stops ~2.5 min in instead of finishing void;
    // judged once, on the samples after the profiler's first minute. noiseCheck: false = correctness job, no timing read
    if (j.run.profile && j.noiseCheck !== false) {
      const from = Date.now();
      noiseGuard = () => { const v = earlyNoise(machineFile, from); if (v !== null) noiseGuard = null; return v ?? ''; };
    }
    if (j.routingFailFast) { routeGuard = routingGuard(j.routingFailFast, LOG, join(ROOT, 'probe-out', 'profile', profileTag(j))); log(`${j.id}: ${describeFailFast(j.routingFailFast)}`); }
    if (j.earlyGates) { gateGuard = earlyGateGuard(j.earlyGates, j.report); log(`${j.id}: ${describeGates(j.earlyGates)}`); }
    if (j.logRequire && j.run.profile?.repro && !items && j.checkAt !== 'end') earlyLog = earlyLogGuard(j);
    if (j.needs) { preGuard = preCheckGuard(j); log(`${j.id}: needs ${j.needs.join(', ')}`); }
    if (items) {
      // ---- profile.repros (docs/170 §1): one window per repro in this load, each its own tag, pass rules and log slice
      row.repros = [];
      const o = sess!.reuse ?? REUSE_DEFAULTS, stopOnFail = failMode(o) === 'stop';
      for (const [k, it] of items.entries()) {
        const prev = row.repros.at(-1);
        if (prev && !prev.reloadedAfter) {
          const c = await carryCheck(o, { windows: sess!.windows, stuck: prev.stuck, cleanupFailed: prev.cleanupFailed });
          prev.carry = c.line; log(`${j.id}: after ${prev.id}: ${c.line}`);
          // a fresh game rewrites ts3native.log: the windows so far live on in their slices only (ruleLogs)
          if (c.reasons.length) { await reloadJob(c.reasons.join('; ')); prev.reloadedAfter = true; }
        }
        const tag = subTag(profileTag(j), it.id), p = { ...j.run.profile, ...it, repro: it.id }, sinceLoad = sess!.windows;
        const n0 = await get('native'), from = logSize();
        log(`${j.id}: repro ${k + 1}/${items.length} ${it.id} (tag ${tag}, ${sinceLoad ? `reused session (#${sinceLoad} since load)` : 'first window after load'})`);
        appendFileSync(logFile, `\n${new Date().toISOString()} repro ${it.id}: profile-world.ts output in ${tag}.log\n`);
        const r = await node(profileArgs(j, p, tag, sessionFlags(j)), join(OUT, `${tag}.log`), deadline); // <tag>.log: the queue log the hitch reports read
        sess!.windows++;
        const rr: any = { id: it.id, tag, load: sess!.load, sinceLoad, exitCode: r.code, timedOut: r.timedOut, stop: STOP_LINE.exec(r.out)?.[1] ?? null, stuck: stuckOf(tag), cleanupFailed: /cleanup \S+: ERROR/.test(r.out) };
        rr.verdict = [`${r.code === 0 ? 'PASS' : 'FAIL'}: ${it.id}: profile ${rr.stop ? `${rr.stop}, cap ${p.minutes} min` : `${p.minutes} min`}, ${sinceLoad ? `reused session (#${sinceLoad} since load)` : 'first window after load'}`, ...(r.code === 0 ? verdicts(r.out).filter(isFail) : silentFail(r.code, r.out, r.timedOut))];
        const fo = r.code === 0 ? fixesOnFail((p as any).fixesOn, r.out) : '';
        if (fo) { rr.verdict.push(`FAIL: ${it.id}: ${fo}`); rr.exitCode = 1; }
        if (it.nativeRequire) {
          const f = checkRequire(it.nativeRequire, flatDelta(n0, await get('native')));
          rr.verdict.push(eventsLine(f, f.length ? hollowWhy(rr.verdict) : '', `${it.id}: `));
          if (f.length) rr.exitCode ||= 1;
        }
        if (existsSync(LOG)) try { writeFileSync(rr.nativeLog = join(OUT, `${tag}-${new Date().toISOString().slice(11, 16).replace(':', '')}-ts3native.log`), sessLog(readFileSync(LOG), from)); } catch (e) { log(`${j.id}: ${it.id}: ts3native.log slice: ${e}`); }
        row.repros.push(rr); row.verdict.push(...rr.verdict);
        const lost = r.timedOut || stall ? '' : await childLost('profile-world', r, closeLost, s => log(`${j.id}: ${s}`));
        if (lost) { row.error = lost; break; }
        if (rr.exitCode !== 0 || r.timedOut) {
          if (!gameRunning() || r.timedOut || k === items.length - 1) break; // crash or deadline: the job ends, the crash rules decide
          if (stopOnFail) { row.verdict.push(`STOP: ${it.id} failed: ${items.length - k - 1} repros not run (daytime rule; TS3_NIGHT=1 or reuseSession.onFail "restart" reloads and goes on)`); stopWhy ||= `repro ${it.id} of ${j.id} failed (daytime rule)`; break; }
          await reloadJob(`repro ${it.id} failed (night rule: fresh start, go on)`);
          rr.reloadedAfter = true;
        }
      }
      row.exitCode = row.repros.length === items.length && row.repros.every((x: any) => x.exitCode === 0) ? 0 : 1;
      row.timedOut = row.repros.some((x: any) => x.timedOut);
    } else if (j.run.rewindGames) {
      // ---- run.rewindGames (docs/270 §9.2, rewindArms above): one load, every game from the same snapshot
      const g = j.run.rewindGames, arms = rewindArms(g.n, g.ab);
      let bridgeRuns = true;
      try { pidOf('NvRemixBridge.exe'); } catch { bridgeRuns = false; }
      // the shared readiness check and snapshot/rewind ops of the queue's rewind reuse (queue-rewind.ts): one code path
      const notReady = rewindReady({ exe: rewindExe(), conf: existsSync(BRIDGE_CONF) ? readFileSync(BRIDGE_CONF, 'utf8') : null, bridgeRuns, log: existsSync(LOG) ? readFileSync(LOG, 'latin1') : '' });
      if (notReady) throw new Error(`run.rewindGames: ${notReady}; refused, nothing run`);
      let s: ReturnType<typeof rewindSession> | null = null;
      const snap = async () => {
        s = rewindSession(pidOf(GAME_EXE), { agent, get, log: m => log(`${j.id}: ${m}`), later: arms.length - 1 });
        const r = await s.snapshot();
        log(`${j.id}: rewind snapshot code ${r.code}, ${r.ms} ms${r.why.length ? `; ${r.why.join('; ')}` : ''}`);
        if (r.code) { await s.quit(); s = null; }
        return { code: r.code, ms: r.ms, why: r.why, stats: r.row?.stats };
      };
      row.games = [];
      try { // the tool host never outlives the branch (a throw in a reload too)
        row.rewindSnapshots = [await snap()];
        for (const [k, arm] of arms.entries()) {
          const gr: any = { game: k + 1, arm: arm || null, load: sess!.load };
          if (k > 0) {
            const r = s ? await s.rewind() : null;
            if (r) gr.rewind = { code: r.code, ms: r.ms, why: r.why, stats: r.row?.stats };
            if (!r || r.code !== 0) { // refused (2), target ended (3) or no snapshot: a fresh load and a new snapshot instead
              if (s) await (s as ReturnType<typeof rewindSession>).quit();
              s = null;
              await reloadJob(r ? `rewind code ${r.code}: ${r.why.join('; ') || 'no reason given'}` : 'no snapshot to rewind to');
              gr.reloaded = true; gr.load = sess!.load;
              row.rewindSnapshots.push(await snap());
            }
          }
          const p = rewindGameProfile(g.profile, g.ab, arm), tag = rewindTag(j, k, arm), how = gr.reloaded ? 'after a reload (rewind refused)' : k ? 'after a rewind' : 'first game after the load';
          const before = { native: await get('native'), patches: (await agent('patches'))?.result ?? null }, from = logSize();
          log(`${j.id}: game ${k + 1}/${arms.length}${arm ? ` ${arm}` : ''} (tag ${tag}, ${how})`);
          appendFileSync(logFile, `\n${new Date().toISOString()} game ${k + 1}: profile-world.ts output in ${tag}.log\n`);
          const r = await node(profileArgs(j, p, tag), join(OUT, `${tag}.log`), deadline);
          // read now: the next rewind puts the counters back, and the log keeps growing past this game
          writeFileSync(gr.counters = join(OUT, `${tag}-counters.json`), JSON.stringify({ before, after: { native: await get('native'), patches: (await agent('patches'))?.result ?? null } }, null, 1));
          if (existsSync(LOG)) try { writeFileSync(gr.nativeLog = join(OUT, `${tag}-ts3native.log`), sessLog(readFileSync(LOG), from)); } catch (e) { log(`${j.id}: game ${k + 1}: ts3native.log slice: ${e}`); }
          Object.assign(gr, { tag, exitCode: r.code, timedOut: r.timedOut });
          gr.verdict = [`${r.code === 0 ? 'PASS' : 'FAIL'}: game ${k + 1}${arm ? ` ${arm}` : ''}: profile ${p.minutes} min, ${how}`, ...(r.code === 0 ? verdicts(r.out).filter(isFail) : silentFail(r.code, r.out, r.timedOut))];
          // the arm's switches read back after the rewind
          const fo = r.code !== 0 ? '' : fixesOnFail(p.fixesOn, r.out) || (p.fixesOff && !r.out.includes(`fixes off: ${p.fixesOff} (verified)`) ? `fixes off: ${p.fixesOff} not read back` : '');
          if (fo) { gr.verdict.push(`FAIL: game ${k + 1}: ${fo}`); gr.exitCode = 1; }
          row.games.push(gr); row.verdict.push(...gr.verdict);
          const lost = r.timedOut || stall ? '' : await childLost('profile-world', r, closeLost, l => log(`${j.id}: ${l}`));
          if (lost) { row.error = lost; break; }
          if (gr.exitCode !== 0 && (!gameRunning() || r.timedOut)) break; // crash or deadline: the job ends, the crash rules decide
        }
      } finally { if (s) await (s as ReturnType<typeof rewindSession>).quit(); }
      for (const b of ['bridge32.log', 'bridge64.log']) { // the bridge's [Rewind] lines; the Bin copy goes with the Bin restore (docs/270 §26)
        const src = join(BIN, 'rtx-remix', 'logs', b);
        if (existsSync(src)) copyFileSync(src, join(OUT, `${profileTag(j)}-${b}`));
      }
      row.exitCode = row.games.length === arms.length && row.games.every((x: any) => x.exitCode === 0) ? 0 : 1;
      row.timedOut = row.games.some((x: any) => x.timedOut);
    } else if (j.run.age) {
      const clash = ageClash(j);
      if (clash.length) throw new Error(`age: would overwrite ${clash.join(', ')}; set run.age.save to a new name`);
      const csv = join(OUT, `${queueName}-${date}-${j.id}-age.csv`);
      if (!existsSync(csv)) writeFileSync(csv, CSV_HEADER + '\n');
      let logOff = existsSync(LOG) ? readFileSync(LOG).length : 0;
      row.ageSave = ageName(j); row.ageCsv = csv; row.checkpoints = [];
      const checkpoint = async (save: string, saved: boolean) => {
        if (saved) await sleep(3000); // let the flush worker and the folder settle
        let st: ReturnType<typeof saveStats> | null = null;
        try { st = saveStats(join(SAVES, saveFile(save))); } catch (e) { log(`${j.id}: save-stats ${save}: ${String(e).split('\n')[0]}`); }
        let sv: ReturnType<typeof lastSave> = null;
        if (saved && existsSync(LOG)) { const b = readFileSync(LOG); sv = lastSave(b.subarray(Math.min(logOff, b.length)).toString('latin1')); logOff = b.length; }
        const mem = await get('memory'), t = await agent('time');
        const day = Number(save.match(/-day(\d+)$/)?.[1] ?? t?.result?.day_number ?? NaN);
        const cp: AgeRow = { time: new Date().toISOString(), save, day: Number.isFinite(day) ? day : null, folderMB: st ? Math.round(st.total / 10485.76) / 100 : null,
          saveMs: sv?.totalMs ?? null, saveResult: sv?.result ?? null, commitMB: mem?.commitMB ?? null, privateMB: mem?.privateMB ?? null, largestFreeMB: mem?.largestFreeMB ?? null,
          types: st ? [...st.stats].sort((a, b) => b[1].bytes - a[1].bytes).map(([k, v]) => `${k}=${v.bytes}/${v.count}`).join(';') : '' };
        row.checkpoints.push(cp);
        appendFileSync(csv, csvLine(cp) + '\n');
        log(`${j.id}: checkpoint ${save} day ${cp.day ?? '?'}: ${cp.folderMB ?? '?'} MB, save ${cp.saveMs ?? '?'} ms, memory ${memLine(mem)}`);
      };
      await checkpoint(s.replace(/\.sims3$/i, ''), false); // the loaded save: the starting point of the growth fit
      let chain = Promise.resolve();
      const r = await node(args!, logFile, deadline, l => { const n = savedName(l); if (n) chain = chain.then(() => checkpoint(n, true)).catch(e => log(`${j.id}: checkpoint ${n}: ${e}`)); });
      await chain;
      const final = row.checkpoints.some((c: AgeRow) => c.save === row.ageSave);
      Object.assign(row, { exitCode: r.code, timedOut: r.timedOut });
      row.verdict = [`${r.code === 0 && final ? 'PASS' : 'FAIL'}: age ${j.run.age.days} days${final ? '' : ', no final save'}: ${summarize(row.checkpoints)}`];
    } else if (args) {
      // recordGif (repro-gif.ts): a screenshot every N s through the probe (game key C posted to the window, no focus); fail-soft, never touches the verdict
      const gifDir = j.recordGif ? join(OUT, `${queueName}-${date}-${j.id}-frames`) : '', gifLog = existsSync(LOG) ? statSync(LOG).size : 0;
      const rec = j.recordGif ? startRecorder({ dir: gifDir, cfg: j.recordGif, log: m => log(`${j.id}: ${m}`), shot: async () => {
        const r = await get(`agent?${new URLSearchParams({ cmd: 'screenshot', args: JSON.stringify({ name: j.id }) })}`, 30000);
        const f = r?.result?.file as string | undefined; // relative to the probe's checkout (a worktree queue run may use the main one)
        return f ? { file: [join(ROOT, f), join(ROOT, '..', '..', '..', f)].find(existsSync) } : { err: r?.error ?? 'no reply' };
      } }) : null;
      let gifOff = gifLog;
      const gifTail = rec ? setInterval(() => { try { const b = readFileSync(LOG); b.subarray(Math.min(gifOff, b.length)).toString('latin1').split(/\r?\n/).forEach(l => rec.feed(l)); gifOff = b.length; } catch { /* log not there yet */ } }, 1000) : null;
      const afterFile = j.quitsGame ? join(OUT, `${queueName}-${date}-${j.id}-afterrun.json`) : '';
      if (afterFile) { rmSync(afterFile, { force: true }); process.env.TS3_AFTERRUN_FILE = afterFile; } // the script's numbers before it quits
      const r = await node(args, logFile, deadline, rec ? l => rec.feed(l) : undefined);
      if (afterFile) { delete process.env.TS3_AFTERRUN_FILE; try { afterRun = JSON.parse(readFileSync(afterFile, 'utf8')); } catch { /* quit before the numbers: c1 stays null */ } }
      if (rec) { clearInterval(gifTail!); try { log(`${j.id}: ${await rec.finish(join(OUT, `${queueName}-${date}-${j.id}.gif`))}`); } catch (e) { log(`${j.id}: recordGif failed: ${e}`); } }
      if (j.run.profile) { sess!.windows++; row.stuck = stuckOf(profileTag(j)); row.cleanupFailed = /cleanup \S+: ERROR/.test(r.out); } // for the carry-over check
      Object.assign(row, { exitCode: r.code, verdict: silentFail(r.code, r.out, r.timedOut), timedOut: r.timedOut });
      const lost = r.timedOut || stall ? '' : await childLost(basename(args[0], '.ts'), r, closeLost, s => log(`${j.id}: ${s}`));
      if (lost) row.error = lost;
      // the matrix's reload case runs here (two restarts, as its printed commands), not by hand: release mode and any other matrix job
      // (2026-11-29 bp-yb-reload: a plain run.matrix reload job left PENDING and was rowed PASS)
      if (j.run.matrix && !lost && !r.timedOut && !stall && /\breload: PENDING/.test(r.out)) {
        afterRun = { mem: await get('memory'), native: await get('native') }; // the matrix load's numbers, not the reload loads'
        if (existsSync(LOG)) { const f = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-matrix-ts3native.log`); copyFileSync(LOG, f); row.phaseLogs = [...(row.phaseLogs ?? []), f]; }
        const pend = JSON.parse(readFileSync(join(ROOT, 'probe-out', 'save-matrix', 'reload-pending.json'), 'utf8'));
        const rcs: { side: string; code: number | null; timedOut: boolean; out: string }[] = [];
        const sides: string[] = ['on', 'off', ...(pend.extra ?? [])], missing: string[] = [];
        for (const side of sides) {
          // an extra load's save is made by an earlier load: read the file again
          const next = reloadLoad(JSON.parse(readFileSync(join(ROOT, 'probe-out', 'save-matrix', 'reload-pending.json'), 'utf8')), side);
          if ('hollow' in next) { missing.push(next.hollow); continue; }
          const name = next.name;
          log(`${j.id}: reload ${side.toUpperCase()}: restart, load ${name}, save-matrix.ts --reload-check`);
          await closeGame(probe?.pid);
          const kept = keepLoadLog(LOG, join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}`), rcs.at(-1)?.side);
          if (kept) row.phaseLogs = [...(row.phaseLogs ?? []), kept];
          const rr = await restartCycle(j, logFile, deadline);
          if (rr.code !== 0) throw new Error(`reload ${side}: cycle.ts --restart exit ${rr.code}${pinWhy(rr.out)}`);
          installFixesPackage(j); // --restart installs build/ts3fixes.package; a pinned job's package again
          binNote(BIN, 'ts3native.asi', readFileSync(asiPath(j))); copyFileSync(asiPath(j), join(BIN, 'ts3native.asi')); // --restart installs the source build; the job's asi and ini again
          const ini = mergeIni(baseIni(j), jobIni(j)); binNote(BIN, 'ts3native.ini', ini); writeFileSync(join(BIN, 'ts3native.ini'), ini);
          startProbe(j); // shortcut: the pinner watched the first TS3W.exe only; the reload loads run unpinned (no timing measured there)
          const ls = await node([H('cycle.ts'), '--save', saveFile(name), ...strictArgs(j.run.matrix)], logFile, deadline);
          if (ls.code !== 0) throw new Error(`reload ${side}: cycle.ts --save exit ${ls.code}${ls.timedOut ? ' (timeout)' : ''}${/unknown dialog ".*/.exec(ls.out)?.[0].replace(/^/, ': ') ?? ''}`);
          logVersionGate();
          const rc = await node([H('save-matrix.ts'), '--reload-check', ...(side === 'off' ? ['--off'] : side === 'on' ? [] : ['--extra', side]), ...strictArgs(j.run.matrix)], logFile, deadline);
          rcs.push({ side, code: rc.code, timedOut: rc.timedOut, out: rc.out });
          // a failed ON load still gets its OFF load (evidence; reloadFinal keeps the FAIL)
          if (rc.code !== 0 || rc.timedOut) { row.timedOut ||= rc.timedOut; if (rc.timedOut || !/\breload: PENDING/.test(rc.out)) { missing.push(...skippedLoads(sides, side)); break; } }
        }
        const fin = reloadFinal(row.verdict, row.exitCode, rcs); // the final reload result decides, not the first run's PENDING
        row.verdict = [...fin.verdict, ...missing]; row.exitCode = fin.exitCode || (missing.length ? 1 : 0);
      }
      if (j.run.profile) row.stop = STOP_LINE.exec(r.out)?.[1] ?? null; // loop repro: 'stopped at N events after M min (...)' or the cap line
      // a loop that met its stop rule is not a failure of its own: when the child named a FAIL (e.g. fixes counters), the profile
      // line says 'ran' so the row's first FAIL is the real reason (2026-11-01 sv-ur-car-loop: two FAILs, one cause)
      if (j.run.profile) row.verdict = [`${profileHead(r.code, r.timedOut, row.stop, r.out)}: profile ${row.stop ? `${row.stop}, cap ${j.run.profile.minutes} min` : `${j.run.profile.minutes} min`}, ${j.run.profile.seed !== undefined ? `seed ${j.run.profile.seed}` : 'unseeded'} (rng-compare.ts)`, ...(r.code === 0 ? verdicts(r.out).filter(isFail) : silentFail(r.code, r.out, r.timedOut))]; // keeps the child's FAIL reason, e.g. a failed repro step
      const fo = j.run.profile && r.code === 0 ? fixesOnFail((j.run.profile as any).fixesOn, r.out) : '';
      if (fo) { row.verdict.push(`FAIL: ${fo}`); row.selfCheckFail = fo; }
    } else if (j.run.soak) {
      await agent('autopilot', { enabled: true, speed: j.run.soak.speed ?? 'ultra', dialogs: true });
      const wd = await node([H('watchdog.ts'), '--every', '1', '--port', values.port!], logFile, Math.min(deadline, Date.now() + j.run.soak.minutes * 60000), undefined, true);
      const ranOut = wd.timedOut; // the watchdog only exits on its own with a diagnosis
      row.exitCode = ranOut ? 0 : 1;
      row.verdict = [ranOut ? `PASS: soak ${j.run.soak.minutes} min, watchdog quiet` : `FAIL: watchdog: ${wd.out.trim().split(/\r?\n/).at(-1) ?? `exit ${wd.code}`}`];
    } else if (j.run.routelock) {
      await agent('autopilot', { enabled: true, speed: j.run.routelock.speed ?? 'ultra', dialogs: true });
      const st = await get('routelock?start=1', 60000);
      if (!st?.hooked) throw new Error(`routelock start failed: ${JSON.stringify(st)?.slice(0, 300)}`); // byte check refused, or no probe
      const wd = await node([H('watchdog.ts'), '--every', '1', '--port', values.port!], logFile, Math.min(deadline, Date.now() + j.run.routelock.minutes * 60000), undefined, true);
      const rep = await get('routelock?stop=1', 60000); // detach the hooks before anything else
      writeFileSync(join(OUT, `${queueName}-${date}-${j.id}-routelock.json`), JSON.stringify(rep, null, 1));
      row.routelock = routelockSummary(rep);
      const g = rep?.g11;
      const lost = rep?.ring?.lost ?? 0; // events the probe's ring dropped: the g11 accounting is incomplete
      row.exitCode = wd.timedOut && g && !lost ? 0 : 1;
      row.verdict = [!wd.timedOut ? `FAIL: watchdog: ${wd.out.trim().split(/\r?\n/).at(-1) ?? `exit ${wd.code}`}`
        : !g ? `FAIL: /routelock report without g11: ${JSON.stringify(rep)?.slice(0, 200)}`
        : `${lost ? `FAIL: ring lost ${lost} of ${rep.ring.events + lost} events, numbers incomplete:` : 'PASS:'} routelock ${j.run.routelock.minutes} min: movable ${g.movableMsPerSec} ms/s of ${g.planMsPerSec} plan ms/s (${g.plans} plans), ` +
          `free ${g.freeShare}, unlocked gate entries ${g.unlockedGatePerSec}/s, hooks ${rep.acquireHooksPerSec}+${rep.gateHooksPerSec}/s; ${g11Gate(s, g.movableMsPerSec)}`];
    } else if (j.run.worldimage) {
      row.worldimage = await worldImageRun(j, deadline);
      const ok = row.worldimage.filter((c: any) => c.ok).length;
      row.exitCode = ok === j.run.worldimage.captures ? 0 : 1;
      row.verdict = [`${row.exitCode ? 'FAIL' : 'PASS'}: worldimage ${ok}/${j.run.worldimage.captures} captures` + row.worldimage.map((c: any) =>
        c.ok ? `; ${c.dir}: stall ${c.stallMs ?? '?'} ms (dump ${c.dumpMs} ms), ${c.storedMB} MB, loose ${c.loose}, G3-1 statics ${c.g31}, lock owners ${c.lockOwners.join(' ') || 'none'}` : `; ${c.why}`).join('')];
    } else {
      row.exitCode = row.memory.before ? 0 : 1;
      row.verdict = [row.memory.before ? `menu memory after ${j.run.menuMemory?.waitS ?? 60} s${row.rngDraws ? ` (draws ${row.rngDraws.map((d: unknown) => typeof d === 'number' ? d.toFixed(6) : '?').join(' ')})` : ''}` : 'FAIL: /memory did not answer'];
    }
    row.memory.after = afterRun?.mem ?? await get('memory');
    const c1 = afterRun?.native ?? await get('native');
    if (j.nativeRequire) row.nativeDelta = nSegs.length ? sumDeltas([...nSegs, flatDelta(nFrom, c1)]) : flatDelta(c0, c1);
    // no world loaded (save "menu", e.g. the dxdiag-cache menu arms 11-17): no route plan can run, so 0 async jobs is no void
    const idle = j.run.menuMemory || j.run.matrix || noOurs(j) || !j.save || j.save === 'menu' || earlyStopKeepsFail(row.verdict, c1) ? '' : asyncIdle(jobIniText, c0, c1, !!j.quitsGame); // the hook can still fail after the check: plans prove it ran
    if (idle) { row.verdict.push(`FAIL: ${idle}`); row.selfCheckFail = idle; }
    // forced repro loops exercise one path: a default-on feature the job's own ini does not name may idle there (2026-10-25:
    // DeferFootprint voided the boat and Overwatch verify jobs), so it is a note; natural and bundle runs keep the void
    const pr = j.run.profile, focused = !!(pr?.repro || pr?.repros);
    for (const f of pr ? featureIdle(jobIniText, c0, c1) : []) {
      if (focused && !Object.keys(j.ini ?? {}).some(k => f.includes(k.split('.')[1]))) { row.verdict.push(`note: ${f.replace(', run void', ' (forced repro: not the job subject)')}`); continue; }
      row.verdict.push(`FAIL: ${f}`); row.selfCheckFail ||= f;
    }
    if (j.ourMods === false) { // read while the game is up; a job that threw before this has row.error, and the jobGuard watched the Bin
      const fixesOnDisk = fixesPackagesOnDisk(join(USER, 'Mods', 'Packages'));
      const fails = ourModsFails({ logExists: existsSync(LOG), native: [c0, c1], patches: [fx0?.p, (await fixRead()).p], fixesOnDisk });
      row.ourMods.proof = fails.length ? fails : `clean: no Bin/ts3native.log, /native null, ${fixesOnDisk ? '' : 'no ts3fixes*.package on disk, '}ts3fixes.applied null, no counter above 0`;
      for (const f of fails) { row.verdict.push(`FAIL: our mods present: ${f}`); row.selfCheckFail ||= f; }
      if (!fails.length) row.verdict.push(`PASS: clean baseline: ${row.ourMods.proof}`);
    } else if (fx0) {
      const fx1 = await fixRead(), fcfg = jobFixesCfg(j.run.profile ?? scriptFixesCfg(j.run.script));
      let fa = fixActivity(fx0.p, fx1.p, fx0.t, fx1.t, fcfg);
      if (fa.needLater) { await new Promise(r => setTimeout(r, 30000)); fa = fixActivity(fx0.p, fx1.p, fx0.t, fx1.t, fcfg, (await fixRead()).p); } // a slow pass: still moving?
      row.fixActivity = { simStart: fx0.t?.clock, simMinutes: Number(fx1.t?.minutes_total) - Number(fx0.t?.minutes_total), counters: fa.counters, lists: fa.lists, notes: fa.notes };
      row.fixCensus = patchCensus(fx0.p, fx1.p);
      // 0->0 counters stay in the row only (a fixesReport prefix can match ~30 gates)
      const cs = Object.entries(fa.counters).filter(([, v]) => v.after || v.before).map(([k, v]) => `${k} ${v.before ?? '?'}->${v.after}`).join(', ');
      const ls = Object.entries(fa.lists).map(([k, v]) => `${k} [${v.slice(0, 12).join(' | ')}${v.length > 12 ? ` | +${v.length - 12}` : ''}]`).join('; ');
      if (cs || ls || fa.notes.length) row.verdict.push(`ts3fixes activity: ${[cs, ls, ...fa.notes].filter(Boolean).join('; ')}`);
      for (const f of fa.fails) { row.verdict.push(`FAIL: ${f}`); row.selfCheckFail ||= f; }
      for (const f of tunedFails(fx1.p?.applied)) { row.verdict.push(`FAIL: ${f}`); row.selfCheckFail ||= f; }
    }
    if (j.minCounters !== undefined) { row.nativeDump = join(OUT, `${queueName}-${date}-${j.id}-native.json`); writeFileSync(row.nativeDump, JSON.stringify({ before: c0, after: c1, maxReset: resetMax && Number(c0?.vfMaxReset) > 0 }, null, 1)); }
    if (c1?.autshadow?.ledger?.on & 1) {  // [AutShadow] Ledger=1: one line per docs/51 item (block is always exported; on bit 0 = probe ran)
      const lr = ledgerReport(c0, c1, j.run?.profile?.minutes ?? 10);
      row.ledger = lr.lines;
      row.verdict.push(`mono ledger ${lr.ok ? 'ok' : 'INCOMPLETE'}: per-item numbers below the table`);
      if (!lr.ok) { row.verdict.push('FAIL: UNKNOWN: mono ledger INCOMPLETE (items without numbers)'); row.selfCheckFail ||= 'mono ledger INCOMPLETE'; } // docs/236
      ledgerBlocks.push(`\n### ${j.id}: mono ledger probe (docs/51)\n\n${lr.lines.map(l => '    ' + l).join('\n')}\n`);
    }
    if (c1?.autshadow || /\baut/.test(j.run.profile?.fixesOn ?? '')) {
      // the game may be gone by now (2026-11-01: a crash after the early-gate stop left this empty): fall back to the read
      // made after load, which lacks only lines added later in the session
      const appEnd = (await agent('patches').catch(() => null))?.result?.applied;
      row.fixesApplied = fixesApplied(appEnd ?? fx0?.p?.applied);
      log(`${j.id}: ts3fixes.applied${appEnd === undefined && fx0?.p?.applied ? ' (read after load: the game did not answer at the end)' : ''}: ${row.fixesApplied.join(' | ') || '(no AutShadow/AutLedger or refused-patch lines)'}`);
      // shadowCheck false: a vanilla arm that keeps the autshadow switch for its counters but never posts (golive-unseen g8-off)
      if (j.shadowCheck !== false) for (const f of shadowFails(rowIni(j), j.run.profile?.fixesOn, c0, c1, row.fixesApplied, row.fixActivity?.counters)) { row.verdict.push(`FAIL: ${f}`); row.selfCheckFail ||= f; }
    }
    row.fixesApplied ??= fixesApplied(fx0?.p?.applied);  // bp-hitch-cause 2026-11-06: tuned and refused-patch lines live only in AppDomain data, a job stopped early left no trace
    row.counters ={ before: pickCounters(c0, sections), after: pickCounters(c1, sections) };
    // every counter, before and after, beside the row: the row keeps only the sections of the job's ini (COUNTERS), so a
    // module without an entry there lost its counters on a run without an A/B (2026-11-03)
    if (c0 || c1) try { writeFileSync(row.nativeFile = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-native.json`), JSON.stringify({ before: c0, after: c1 })); }
    catch (e) { log(`${j.id}: native counter file not written: ${e}`); }
    row.counters.delta = delta(row.counters.before, row.counters.after);
    if (j.d3d9Dll) { // proxy log: the arm is only valid when the game really went through D3D9On12
      let pl = ''; try { pl = readFileSync(D3D9_PROXY_LOG, 'utf8'); } catch { /* none */ }
      row.d3d9on12 = pl.trim().split(/\r?\n/).join(' | ') || 'no proxy log';
      if (/FELL BACK/.test(pl) || !/path=9On12/.test(pl)) { const f = `d3d9on12 proxy did not take the 9On12 path (${row.d3d9on12})`; row.verdict.push(`FAIL: ${f}`); row.selfCheckFail ||= f; }
      else row.verdict.push(`PASS: d3d9on12 proxy: ${row.d3d9on12}`);
    }
    for (const f of counterGaps(j.ini ?? {}, row.counters.after)) { row.verdict.push(`FAIL: ${f}`); row.selfCheckFail ||= f; }
  } catch (e) { row.error = String((e as Error).message ?? e); log(`${j.id}: ${row.error}`); if (!launched && consoleRefusal(row.error)) { row.harnessVoid = row.consoleVoid = true; row.verdict.push(`VOID: console inactive, no data (rerun): ${row.error}`); } else if (harnessSetupError(row.error, launched)) { row.harnessVoid = true; row.verdict.push(`VOID (harness): ${row.error}`); } }
  noiseGuard = null; routeGuard = null; gateGuard = null; earlyLog = null; preGuard = null; // modeGuard stays for the next job of a shared load
  // a machine-load failure never ends the queue (2026-11-15: EBUSY here killed ilpatch-b80-b87 mid-job)
  if (stopLoad) try { await stopLoad(); const ml = loadSummary(machineFile); Object.assign(row, { machine: ml.line, noise: ml.noise, noiseNote: ml.short, machineLog: machineFile }); log(`${j.id}: ${ml.line}`); if (/unread/.test(ml.short)) (row.verdict ??= []).push('note: machine load unread'); }
    catch (e) { Object.assign(row, { machine: `machine load unread: ${(e as Error).message ?? e}`, noise: 'unknown', machineLog: machineFile }); (row.verdict ??= []).push('note: machine load unread'); log(`${j.id}: machine load unread: ${(e as Error).message ?? e}`); }
  // timing sweep: everything it moved goes back now (also on a failed job); the count + og before/after joins the machine line
  if (pin?.sweep) try {
    stopSweep(); stopSweep = () => {};
    const sn = `${sweepNote(sweepFile, rowsOf(machineFile) ?? [])}; restore: ${restoreSweep() || 'nothing recorded'}`;
    row.sweep = sn; if (row.machine) row.machine += `; ${sn}`; log(`${j.id}: ${sn}`);
  } catch (e) { log(`${j.id}: sweep restore failed: ${(e as Error).message ?? e} (node tools/harness/pin.ts --restore-affinity)`); }
  if (stall && !row.error?.includes(stall)) row.error = [row.error, stall].filter(Boolean).join('; ');
  stall = '';
  // a fresh EA crash report also counts (2026-11-04: the game died while a read-back FAIL closed it, so closedByUs was set
  // and the job showed as FAIL; the queue's two-crashes stop then missed it)
  const xcptMs = launched ? crashReportMs(t0) : 0, killedWhy = killedByHarness(harnessKill, xcptMs);
  harnessKill = null;
  row.killed = killedWhy; // our own guard/stall kill (and the xcpt it caused): KILLED, not CRASH
  row.crashed = row.verdict.some((v: string) => /game died/.test(v)) ||
    !killedWhy && (launched && !closedByUs && !guardClosed && !j.quitsGame && !gameRunning() || // quitsGame: gone by design; its script's 'game died' line counts
    xcptMs > 0);
  guardClosed = false;
  if (launched && (row.crashed || row.timedOut)) { const ck = keepCrashFiles(join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-crash`), Date.parse(t0)); if (ck.length) { row.crashFiles = ck; log(`${j.id}: crash/hang files kept: ${ck.join(', ')}`); } }
  if (row.crashed) { row.crash = triage(t0); row.error = loadCrashError(row.error, row.crash); log(`${j.id}: game crashed\n${row.crash}`); await logUntrackedGame(s => log(`${j.id}: ${s}`)); } // EA only: names game processes this run never saw (docs/236 #20)
  let jobLogText = ''; try { jobLogText = readFileSync(logFile).subarray(logOff).toString(); } catch { /* no job log */ }
  try { row.hangCapture = hangCaptureLine(jobLogText); } catch { /* no job log */ }
  const retry = deadlockRetry(j, row, jobLogText, [...all, ...jobs].map(x => x.id));
  if (retry) { jobs.splice(n + 1, 0, retry); neutralizeRetried(row, retry.id); log(`${j.id}: ${DEADLOCK_RETRY}: ${retry.id} queued next`); }
  const swp = j.run.repro ? join(ROOT, 'probe-out', 'queue', 'clouded-sweep', `${j.run.repro}.jsonl`) : '';  // repro.ts sweepDeps progress file
  const resume = !retry && swp && existsSync(swp) && statSync(swp).mtimeMs >= Date.parse(t0) ? sweepResume(j, readFileSync(swp, 'utf8'), [...all, ...jobs].map(x => x.id)) : null;
  if (resume) { jobs.splice(n + 1, 0, resume); log(`${j.id}: clouded sweep did not end (crash or failed rewind): ${resume.id} queued next, the sweep goes on at the next lot`); }
  // known third-party cause (known-causes.json, Rodney 2026-11-16): the row is VOID and the job runs once more right after it; a hit on
  // that relaunch is a normal CRASH/FAIL row (today's stop rules: a crash right after the VOID crash is "two jobs in a row crashed")
  const kc = retry || j.expectHang ? null : matchCause({ crashed: row.crashed, crash: row.crash, jobLog: jobLogText });
  const kcId = `${j.id}${KC_SUFFIX}`;
  if (kc && !j.kcOf && ![...all, ...jobs].some(x => x.id === kcId)) {
    jobs.splice(n + 1, 0, { ...j, id: kcId, kcOf: j.id, note: `relaunch after known cause ${kc.id} in ${j.id}${j.note ? `: ${j.note}` : ''}` });
    voidRow(row, kc, kcId); log(`${j.id}: known cause ${kc.id} (${kc.owner})${kc.weak ? `, ${kc.weak}` : ''}: run void, ${kcId} queued next`);
  } else if (kc && j.kcOf) row.verdict.push(`note: known cause ${kc.id} again on the relaunch of ${j.kcOf}: this row counts (${kc.owner}; ${kc.upstream})`);
  expectedHang(j, row, jobLogText, j.expectHang ? logTail(1 << 20) : '');
  if (VANILLA) row.verdict.push(`N/A (vanilla): ${VANILLA_NA.join(', ')}`); // skipped, never PASS
  else if (j.ourMods === false) row.verdict.push(`N/A (ourMods false): ${OURMODS_NA.join(', ')}`);
  row.pass = !row.knownCause && row.exitCode === 0 && !row.crashed && !row.error && !row.timedOut && !row.selfCheckFail && !row.verdict.some(isFail); // any FAIL line counts, exit 0 or not (docs/236 #15)
  // docs/170 §2: the next job may take this game over (reuse on for both, same game start); else it closes now, as always
  const solo = soloRetry(j, row, [...all, ...jobs].map(x => x.id));
  if (solo) {
    jobs.splice(n + 1, 0, solo); row.retryWhy = SOLO_RETRY; neutralizeRetried(row, solo.id); row.pass = false; log(`${j.id}: ${SOLO_RETRY}: ${solo.id} queued next`);
    if (row.prefixFail) for (const x of jobs.slice(n + 2)) if (x.soloRepro && x.foldGroup === j.foldGroup && x.rewindAt === j.rewindAt) { rwGroups.delete(x); Object.assign(x, soloJob(x)); }
  }
  const next = jobs[n + 1];
  // docs/270 §43 detector: a FAIL while the tool holds a snapshot names the game's handles it closed since (the pins keep those
  // files open: an exclusive reopen, e.g. at a world load after the snapshot, fails); files and sections first
  if (!row.pass && sess?.rw && !row.crashed) try {
    const c = await sess.rw.closed();
    row.rwClosed = c.code ? `closed: ${c.why.join('; ')}` : `${c.stats?.closedFiles ?? 0} files, ${c.stats?.closedSections ?? 0} sections, ${c.stats?.closedOther ?? 0} other, ${c.stats?.closedHeld ?? 0} still held: ${(c.notes ?? []).slice(0, 12).join(' | ')}`;
    log(`${j.id}: rewind: handles the game closed since the snapshot (disk files are not held, held = kept open by the tool): ${row.rwClosed}`);
  } catch (e) { log(`${j.id}: rewind: closed-handle list failed (${(e as Error).message})`); }
  // docs/270 §30: a rewind group keeps the game for its next job whatever the verdict (the rewind puts it back), not after a crash or hang
  const rwKeep = !!sess?.rw && !rwOff && rwPlan(next, j) !== 'fresh' && !row.crashed && !row.timedOut && !row.error && !row.retriedAs && !row.knownCause && !stopWhy; // retried/VOID rows: error cleared, the game hung
  if (!rwKeep) await rwDrop();
  const mayKeep = rwKeep || (!!sess?.reuse && !reuseBlock(j) && !row.crashed && !row.knownCause && !stopWhy && canTakeOver(sess.key, next));
  if (!mayKeep) await endGame(j);
  // the game rewrites Bin/ts3native.log at every start: keep this job's copy (travel save lines, hook OK lines); in a shared load
  // the start-up part plus this job's own lines (session-reuse.ts logCopy)
  if (launched && existsSync(LOG)) try { writeFileSync(row.nativeLog = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-ts3native.log`), sess && (sess.reuse || sess.rwUsed || row.repros) ? sessLog(readFileSync(LOG), jobLogOff) : readFileSync(LOG)); } catch (e) { log(`${j.id}: copy ts3native.log: ${e}`); }
  // [Diag] ModTime (docs/298) writes these next to the log and the next job overwrites them: keep this job's copy
  for (const f of ['modtime-summary.txt', 'modtime.csv']) try {
    const p = join(BIN, f);
    if (launched && existsSync(p) && statSync(p).mtimeMs >= Date.parse(t0)) copyFileSync(p, (row.binDiag ??= {})[f] = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-${f}`));
  } catch (e) { log(`${j.id}: copy ${f}: ${e}`); }
  if (row.modInventory) try { appendFileSync(row.modInventory, `\nts3native.log (docs/188 §2): ${(row.nativeLog && existsSync(row.nativeLog) && scriptAsmLine(readFileSync(row.nativeLog, 'utf8'))) || 'no "ts3fixes: script assemblies" line'}\n`); } catch (e) { log(`${j.id}: modSet inventory: ${e}`); }
  // docs/133 §7: call-site coverage lines of this run into the cumulative DB (a failed merge only costs coverage)
  // every game start of the row: profile.repros reloads keep their starts only in the per-repro slices (docs/133 §8)
  if (launched && Number(rowIni(j)['ProbeSnap.CallSites'])) for (const f of callsiteLogs(row)) try { log(`${j.id}: ${mergeCallsites(f, j.id)}`); } catch (e) { log(`${j.id}: callsites merge ${f}: ${e}`); }
  // memAtLoad (default off, docs/66): the memory breakdown of the first world load, read from this job's log copy (the load sample is
  // taken before any timing window; nothing is asked of the game). One INFO verdict line + probe-out/memload/<queue>__<job>.json for mem-at-load-report.ts
  if (j.memAtLoad && launched && row.nativeLog) try {
    const ml = recordMemAtLoad(row.nativeLog, { queue: queueName, job: j.id, asi: j.asi, save: j.save, date });
    if (ml) { row.memAtLoad = ml; row.verdict.push(`REPORT: ${memAtLoadLine(ml)}`); } else row.verdict.push('REPORT: mem@load: no diag: mem load line in the log ([MemDiag] Light off?)');
    for (const l of saveLines(ruleLogs(row).map(ruleLogText).join('\n'))) row.verdict.push(`REPORT: ${l}`);
  } catch (e) { log(`${j.id}: memAtLoad: ${e}`); }
  // docs/12387: the last visitor-count sample carries every now/average/peak column
  if (launched) { const vc = lastVisitorCount(ruleLogs(row).map(ruleLogText).join('\n')); if (vc) row.verdict.push(`REPORT: ${vc}`); }
  // repro event checks (docs/169): the job passes only when the repro fired what it is for (native counter deltas, log lines)
  const forbid = jobLogForbid(j);
  const logGone = (j.logRequire || forbid) && !(row.nativeLog && existsSync(row.nativeLog));
  // log rules read every copy of the job: a save matrix restarts the game for its reloads, and the final copy only has the last
  // load (2026-11-04: the matrix phase's verdict lines were in the -matrix- copy and the rule saw 0)
  const ruleLog = ruleLogs(row).map(ruleLogText).join('\n');
  if (logGone && !row.consoleVoid) { row.verdict.push('FAIL: UNKNOWN: no ts3native.log copy, log rules not checked'); row.pass = false; } // docs/236: absent log is not "no lines"
  if (j.logReport) { row.report = logReport(ruleLog, j.logReport); console.log(`logReport: ${row.report.join('; ')}`); }
  if (j.nativeRequire || j.logRequire) {
    const fails = [...(j.nativeRequire ? checkRequire(j.nativeRequire, row.nativeDelta) : []),
      ...(j.nativeRequire && row.nativeSegLost ? ['nativeRequire: /native not read before a mid-job reload, that game\'s counts are missing'] : []),
      ...(j.logRequire ? logFails(ruleLog, j.logRequire) : [])];
    row.verdict.push(eventsLine(fails, fails.length ? hollowWhy(row.verdict, row.repros) : '')); // a hollow run's miss reads HOLLOW (hollowWhy)
    if (fails.length) row.pass = false;
  }
  if (forbid) {  // correctness lines that must not appear (a replay audit MISMATCH, a clone-run fault, savefail_ours in a saving job)
    const bad = logForbidFails(ruleLog, forbid);
    if (!logGone) row.verdict.push(bad.length ? `FAIL: forbidden log lines: ${bad.join('; ')}` : 'PASS: no forbidden log lines');
    if (bad.length) row.pass = false;
  }
  for (const f of neverLogVerdict(ruleLog, j.neverLogControl, j.neverLogAllow)) { row.verdict.push(f); row.pass = false; }
  const unjudged = notJudgedLine(ruleLog);
  if (unjudged) row.verdict.push(`REPORT: ${unjudged}`);
  const slots = slotReportLine(ruleLog);
  if (slots) row.verdict.push(`REPORT: ${slots}`);
  if (j.lotTypePair) {  // docs/370 sec. 200: a re-cloud census=differs passes only when the missing ids equal the logged forbidden-left ids
    const bad = lotTypePairFails(ruleLog, j.lotTypePair.eaMissing ?? []);
    row.verdict.push(bad.length ? `FAIL: lot-type pairing: ${bad.join('; ')}` : 'PASS: lot-type pairing exact');
    if (bad.length) row.pass = false;
  }
  if (j.rewindRequire) {  // docs/270 §40: a rewind smoke proves the snapshot / the rewind start itself, not only the run
    const bad = rewindRequireFail(j.rewindRequire, row);
    row.verdict.push(bad ? `FAIL: ${bad}` : `PASS: rewind ${j.rewindRequire} (${j.rewindRequire === 'snapshot' ? row.snapshot : row.start})`);
    if (bad) row.pass = false;
  }
  if (j.scriptErrorsMax !== undefined) {
    const se = newScriptErrors(USER, Date.parse(t0)), news = se.files;
    if (se.problem) { row.verdict.push(`FAIL: UNKNOWN: script errors not checked (${se.problem})`); row.pass = false; } // docs/236 #19: an unreadable folder is not "0 new"
    for (const f of news) { try { copyFileSync(join(USER, f), join(OUT, `${queueName}-${date}-${j.id}-${f}`)); } catch { /* listed below either way */ } } // docs/330 §8: keep the xml (the user folder is restored later)
    let before: number | null | undefined;
    if (j.scriptErrorsReportBefore !== undefined) { try { before = reproStepStart(readFileSync(join(OUT, `${queueName}-${date}-${j.id}.log`), 'utf8'), j.scriptErrorsReportBefore); } catch { before = null; } }
    const studied = news.filter(f => { try { return studiedError(readFileSync(join(USER, f), 'utf8'), j.scriptErrorsReport ?? [], before); } catch { return false; } });
    if (j.scriptErrorsReport) row.verdict.push(`REPORT: ${studied.length} script errors matching ${j.scriptErrorsReport.join(' | ')}${studied.length ? `: ${studied.slice(0, 3).join(', ')}` : ''}`);
    const unknown = news.filter(f => { try { const x = readFileSync(join(USER, f), 'utf8'); return !studied.includes(f) && !matchKnown(x) && !matchDump(x) && !allowedCorrection(x, j.scriptErrorsAllow ?? []); } catch { return true; } });
    row.scriptErrors = unknown;
    // triage (known-script-errors.ts): mod report dumps are not script errors; yield refusals grouped with their yieldrefuse line. No xml text is printed (names).
    const tri = scriptErrorTriage(news.flatMap(f => { try { return [readFileSync(join(USER, f), 'utf8')]; } catch { return []; } }), (() => { try { return ruleLogs(row).map(ruleLogText).join('\n'); } catch { return ''; } })());
    const dumpN = Object.values(tri.dumps).reduce((a, b) => a + b, 0), knownN = news.length - unknown.length - dumpN;
    for (const l of triageLines(tri)) row.verdict.push(`REPORT: ${l}`);
    { const loss = news.filter(f => !unknown.includes(f)).map(f => { try { return { f, ...correctionLoss(readFileSync(join(USER, f), 'utf8')) }; } catch { return { f, sims: 0, destroyed: 0, outOfWorld: 0 }; } }).filter(x => x.sims + x.destroyed + x.outOfWorld > 0);
      if (loss.length) row.verdict.push(`REPORT: ErrorTrap correction lines (not a FAIL, data loss to review): ${loss.reduce((a, x) => a + x.sims, 0)} SimDescription Removed, ${loss.reduce((a, x) => a + x.destroyed, 0)} Destroyed: Sims3, ${loss.reduce((a, x) => a + x.outOfWorld, 0)} Out of World in ${loss.slice(0, 3).map(x => x.f).join(', ')}`); }
    { const rn = news.filter(f => !unknown.includes(f)).flatMap(f => { try { return recoverNames(readFileSync(join(USER, f), 'utf8')); } catch { return []; } });
      if (rn.length) row.verdict.push(`REPORT: ErrorTrap Recover Missing Logs (allowed, not a FAIL; review that no household Sim is listed): ${rn.slice(0, 12).join(', ')}${rn.length > 12 ? ` (+${rn.length - 12})` : ''}`); }
    const bad = unknown.length > j.scriptErrorsMax;
    row.verdict.push(`${bad ? 'FAIL' : 'PASS'}: ${unknown.length} new script errors (max ${j.scriptErrorsMax}${knownN > 0 ? `, ${knownN} known EA ignored` : ''}${dumpN ? `, ${dumpN} mod report dump(s) not counted` : ''})${unknown.length ? `: ${unknown.slice(0, 3).join(', ')}` : ''}`);
    if (bad) row.pass = false;
  }
  if (noOurs(j)) { // safe-default clicks: WARN, never FAIL (no safe button still stops the run in the mode guard)
    if (clicksOn || gameRunning()) await addAgentHistory(join(OUT, `${queueName}-${date}-${j.id}.clicks.log`)); // lines a late poll lost
    const cf = join(OUT, `${queueName}-${date}-${j.id}.clicks.log`), w = existsSync(cf) ? safeDefaultWarns(readFileSync(cf, 'latin1').split(/\r?\n/)) : [];
    if (w.length) row.verdict.push(`WARN: ${w.length} safe-default click(s): ${w.join(' | ')}`);
  }
  // story jobs (docs/171): stories ran, story.jsonl written, story-report joins hitches (census-only jobs run no stories)
  const st = j.run.profile?.story as any;
  if (launched && st && !st.censusOnly) {
    const tag = profileTag(j), sf = storyFile(tag), lines = existsSync(sf) ? parseStory(readFileSync(sf, 'utf8')) : [];
    let run: Run | null = null; try { run = loadRun(tag); } catch (e) { log(`${j.id}: story-report load ${tag}: ${String(e).split('\n')[0]}`); }
    // day planner jobs (docs/171 §12): also >= 2 sim days, 0 unscripted deaths, attendance, pursuits free days > work days
    const fails = [...smokeFails(run, lines), ...(st.days ? dayFails(lines) : [])];
    row.verdict.push(fails.length ? `FAIL: story: ${fails.join('; ')}` : `PASS: story: ${lines.filter(l => !l.kind).length} steps logged, join ok (story-report.ts ${tag})`);
    if (fails.length) row.pass = false;
  }
  // P4 shadow records (RouteSnap Mode=1, docs/94 §13): rewritten at every start too (row.shadowLog; shadow-compare-report.ts)
  const SHADOW = join(BIN, 'ts3native-shadow.jsonl');
  const copyFrom = (src: string, dst: string, off = 0) => off ? writeFileSync(dst, readFileSync(src).subarray(off)) : copyFileSync(src, dst); // a rewound job: its own records only
  if (launched && existsSync(SHADOW)) try { copyFrom(SHADOW, row.shadowLog = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-shadow.jsonl`), rwOffs?.sh); } catch (e) { log(`${j.id}: copy ts3native-shadow.jsonl: ${e}`); } // shortcut: whole load's records in a shared load; slice like the log when a P4 job uses reuse
  // [AutShadow] records (go-live dry-diff / dry-sim-mis, docs/124 §17), truncated at job start (row.autshadowLog)
  const AUTSHADOW = join(BIN, 'autshadow.jsonl');
  if (launched && existsSync(AUTSHADOW) && statSync(AUTSHADOW).size > (rwOffs?.aut ?? 0)) try { copyFrom(AUTSHADOW, row.autshadowLog = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}-autshadow.jsonl`), rwOffs?.aut); } catch (e) { log(`${j.id}: copy autshadow.jsonl: ${e}`); }
  const ap = join(OUT, `${queueName}-${date}-${j.id}-${t0.slice(11, 16).replace(':', '')}`); let apexKept: string[] = [];
  if (launched) try { const k = apexKept = keepApexLogs(ap, apexLogOff, BIN, APEX_LOG, APEX_HITCHES, apexHitchesOff, apexLogHead); if (k.length) log(`${j.id}: kept ${k.join(', ')}`);
    if (j.apexProfiler) log(`${j.id}: Apex frame profiler ${existsSync(`${ap}-ApexRadiance_LOG.txt`) && APEX_PROFILER_STARTED.test(readFileSync(`${ap}-ApexRadiance_LOG.txt`, 'utf8')) ? 'ran (Timeline section line in the Apex log)' : 'did NOT start: no Timeline section line in the Apex log (public Apex build ignores developer_mode; needs the Developer build, docs/280)'}`); } catch (e) { log(`${j.id}: copy bridge/Apex logs: ${e}`); }
  if (j.apexLogRequire || j.apexLogForbid) { // Apex switch / version read-back (docs/301): the same rules over this job's kept Apex log
    if (!apexKept.includes('ApexRadiance_LOG.txt')) { row.verdict.push('FAIL: UNKNOWN: no ApexRadiance_LOG.txt copy, apex log rules not checked'); row.pass = false; }
    else {
      const at = readFileSync(`${ap}-ApexRadiance_LOG.txt`, 'utf8'), req = apexLogFails(at, j.apexLogRequire ?? {}), bad = apexLogFails(at, {}, j.apexLogForbid ?? {});
      if (j.apexLogRequire) row.verdict.push(req.length ? `FAIL: apex log events not fired: ${req.join('; ')}` : 'PASS: apex log lines present');
      if (j.apexLogForbid) row.verdict.push(bad.length ? `FAIL: forbidden apex log lines: ${bad.join('; ')}` : 'PASS: no forbidden apex log lines');
      if (req.length || bad.length) row.pass = false;
    }
  }
  if (j.extraAsi) { // the extra module's own log (this start's: removed before the launch) is always kept; restoreStart removes it with the module
    const src = extraLog(join(BIN, basename(j.extraAsi.asi))), name = basename(src), req = j.extraAsi.logRequire ?? {}, forb = j.extraAsi.logForbid ?? {};
    if (!launched || !existsSync(src)) { if (Object.keys(req).length + Object.keys(forb).length) { row.verdict.push(`FAIL: UNKNOWN: no Bin/${name}, extraAsi log rules not checked (module not loaded?)`); row.pass = false; } }
    else {
      const text = readFileSync(src, 'utf8'), fails = extraAsiLogFails(text, req, forb);
      try { writeFileSync(`${ap}-${name}`, text); } catch (e) { log(`${j.id}: keep ${name}: ${e}`); }
      if (Object.keys(req).length + Object.keys(forb).length) row.verdict.push(fails.length ? `FAIL: ${name} log rules: ${fails.join('; ')}` : `PASS: ${name} log rules (required present, forbidden absent) (${text.trim().split(/\r?\n/).join(' | ').slice(0, 300)})`);
      if (fails.length) row.pass = false;
    }
  }
  let keep = mayKeep && (rwKeep || row.pass);
  if (rwKeep) row.session.next = `rewind for ${next.id}`;
  else if (keep) {
    const c = await carryCheck(reuseOf(next)!, { windows: sess!.windows, stuck: row.repros?.at(-1)?.stuck ?? row.stuck ?? 0, cleanupFailed: !!(row.repros?.at(-1)?.cleanupFailed ?? row.cleanupFailed) });
    row.session.after = sess!.carry = c.line;
    log(`${j.id}: carry-over check for ${next.id}: ${c.line}`);
    if (c.reasons.length) { keep = false; row.session.next = `fresh start for ${next.id}`; }
    else row.session.next = `kept for ${next.id}`;
  }
  if (mayKeep && !keep) await endGame(j);
  if (!keep) { const errs = await restoreStart(j.id, logFile); if (errs.length) row.error = [row.error, ...errs].filter(Boolean).join('; '); }
  // docs/170: a crash or failed window of a session job ends the session; daytime that also stops the queue
  if (reuseOf(j) && !row.pass && !row.retriedAs && !row.relaunchedAs && !INDEPENDENT && failMode(reuseOf(j)!) === 'stop') stopWhy ||= `${j.id} ${row.crashed ? 'crashed' : 'failed'} in a reuseSession queue (daytime rule; TS3_NIGHT=1 or reuseSession.onFail "restart" goes on with a fresh start)`;
  // baseline save integrity: a changed Baseline-*/Story-*/ApexTest-Town save fails the job and stops the queue
  row.saveHashes.after = hashSaves(SAVES, guarded);
  const changedSaves = saveDrift(row.saveHashes.before, row.saveHashes.after);
  if (changedSaves.length) {
    row.verdict.push(`FAIL: baseline save changed: ${changedSaves.join('; ')}`); row.pass = false;
    stopWhy ||= `baseline save changed during ${j.id} (${changedSaves.join('; ')}): put it back from its .backup before any further run`;
  }
  row.buildCheck = lastBuild;
  if (row.retriedAs) neutralizeRetried(row, row.retriedAs); // checks above that ran on the hung game added their own FAIL lines
  if (row.knownCause) voidRow(row, row.knownCause, row.relaunchedAs);
  expectedFail(j, row);
  if (j.expectCrash) expectedCrash(j.expectCrash, row);
  // noisy timing job: once more at the end of this run as <id>-rerun (both rows kept; the note says which counts)
  const again = noisyRerun(j, row, [...all, ...jobs].map(x => x.id));
  if (again) { jobs.push(again); row.rerun = again.id; log(`${j.id}: noisy machine: ${again.id} queued at the end of this run`); }
  row.end = new Date().toISOString();
  row.minutes = Math.round((Date.parse(row.end) - Date.parse(t0)) / 6000) / 10;
  try { // timing verdict (docs/168 §10); never fails the job
    const tm = rowTiming(row, iniUsed);
    Object.assign(row, { timing: tm.timing, timingWhy: tm.why });
    for (const rr of row.repros ?? []) { const w = tm.windows?.[rr.id]; if (w) Object.assign(rr, { timing: w.timing, timingWhy: w.why }); }
  } catch (e) { row.timing = 'invalid'; row.timingWhy = `timing verdict failed: ${String(e).split('\n')[0]}`; }
  // docs/272 §4: per-arm sim ms/s, p99 / p99.9 / max and >= 300 / >= 1000 counts from this row's profile files (arm-ms.ts, hitch-ab.ts);
  // nothing when the run left no seconds.csv; never fails the job
  if (launched && j.run.profile) try {
    const tags: [string, string][] = row.repros?.length ? row.repros.map((r: any) => [r.id, r.tag]) : row.profileTag ? [['', row.profileTag]] : [];
    const parts = tags.flatMap(([id, t]) => { const a = armSummary(t); return a?.line ? [{ id, ...a }] : []; });
    if (parts.length) { row.armMs = { line: parts.map(x => `${x.id ? `${x.id}: ` : ''}${x.line}`).join('<br>'), runs: parts.map(x => ({ tag: x.tag, line: x.line })) }; armRuns.push(...parts); }
  } catch (e) { row.armMs = { line: `arm ms/s not read: ${String(e).split('\n')[0].slice(0, 200)}` }; }
  row.na = naRow(row);
  appendFileSync(jsonl, JSON.stringify(row) + '\n');
  clearJob();
  const cd = row.counters.delta ? Object.entries(row.counters.delta).map(([k, v]) => `${k} ${(v as number) > 0 ? '+' : ''}${v}`).join(', ') : '-';
  const cell = (x: string) => mdCell(x);
  appendFileSync(md, `| ${j.id} | ${t0.slice(11, 16)} (${pht(t0)}) | ${row.minutes} | ${row.pass ? 'PASS' : row.knownCause || row.harnessVoid ? '**VOID**' : row.na ? '**N/A**' : row.killed ? '**KILLED**' : row.crashed ? '**CRASH**' : '**FAIL**'} | ${cell(row.verdict.join('<br>') || row.error || '-')} | ${row.exitCode ?? '-'} | ${memLine(row.memory.before)} -> ${memLine(row.memory.after)} | ${cell(cd || '-')} | ${cell([countsNote(row), `timing: ${timingText({ timing: row.timing, why: row.timingWhy })}`, buildLine(row.buildCheck), row.saveHashes.after && saveDrift(row.saveHashes.before, row.saveHashes.after).length ? 'BASELINE SAVE CHANGED' : '', row.session.line !== 'fresh load' || row.session.after ? [row.session.line, row.session.after, row.session.next].filter(Boolean).join('; ') : '',
    rwGroups.size || row.start !== 'fresh' ? `start: ${row.start}${row.startMs ? ` (${Math.round(row.startMs / 1000)} s)` : ''}${row.snapshot ? `; snapshot ${row.snapshot}` : ''}` : '', row.noiseNote, row.hangCapture, j.note, row.content !== 'as-is' ? `content ${row.content} (${row.contentMoved} moved)` : '', row.crashed ? row.crash.split('\n')[1]?.trim() : '', row.killed ? `killed by the harness: ${row.killed}` : '', row.error && row.verdict.length ? row.error : ''].filter(Boolean).join('; ') || '')}${row.armMs ? `<br>${row.armMs.line}` : ''} |${machineCols(machineTag()).cell(MACHINE)}\n`);
  log(`${j.id}: ${row.pass ? 'PASS' : row.knownCause || row.harnessVoid ? 'VOID' : row.na ? 'N/A' : row.killed ? 'KILLED' : row.crashed ? 'CRASH' : 'FAIL'} in ${row.minutes} min${row.pass || row.na ? (row.pass && j.expectFail ? ' | failed as expected (expectFail)' : '') : row.knownCause ? ` | ${row.verdict[0]}` : ` | ${(failText(row.verdict) || row.error || '').replace(/\s+/g, ' ').slice(0, 400)}`}`); // after "in N min": log greps match that prefix
  if (!row.pass && !row.na && !row.knownCause) exitCode = 1;

  const earlierCrashes = earlier.filter(r => r.job === j.id && r.crashed).length;
  if (!row.knownCause) stopWhy ||= crashStop(row.crashed, earlierCrashes, prevCrashed && !j.foldGroup && !j.retryOf, !!j.crashHunt); // VOID: its relaunch runs next
  // stopQueueOnFail / --stop-on-fail (Rodney 2026-10-31): a FAIL row ends the queue; a noisy timing job with its rerun queued does not
  if (row.harnessVoid && !row.consoleVoid) stopWhy ||= `harness setup error, job VOID (not a game FAIL): ${String(row.error).slice(0, 300)}`;
  stopWhy ||= failStop(j, row, !!values['stop-on-fail']);
  prevCrashed = row.crashed;
  earlier.push(row);
  if (stopWhy) { log(`STOP: ${stopWhy}${next ? `; resume: node tools/harness/queue.ts ${file} --from ${next.id}` : ''}`); exitCode = 1; break; }
  // auto-repin (repin.ts --auto, docs/1010): a newer build of this queue's lineage was registered while it ran; stop at this job boundary,
  // the remaining job ids go into the marker and chain.ts runs them next from the repinned copy (never mid-job, this file untouched)
  {
    const rp = repinBoundary(QUEUE_DIR, resolve(file), jobs.map(x => x.id), n, !!values['dry-run']);
    if (rp) { log(`REPIN: ${rp.set} supersedes this queue's build; stop after ${j.id}, ${rp.remaining!.length} job(s) move to ${rp.repinned}`); appendFileSync(md, `\nStopped after ${j.id}: auto-repin to ${rp.set}; ${rp.remaining!.join(', ')} run from ${basename(rp.repinned)}.\n`); break; }
  }
  // AI budget (best effort): pause at >= 80% in either window, or at the percent in probe-out/queue/ai-pause-pct (a day's raised line; read from the main checkout's probe-out/queue, then this worktree's)
  try {
    const pausePct = (() => { for (const d of [QUEUE_DIR, join(ROOT, 'probe-out', 'queue')]) try { return Number(readFileSync(join(d, 'ai-pause-pct'), 'utf8').trim()) || 80; } catch { /* next */ } return 80; })(); // main checkout's file first: one raised line covers every worktree and kit (2026-12-18, Lenovo sv-workday-resave-on paused at 80%)
    const first = execFileSync(process.execPath, [join(ROOT, 'tools', 'ai-usage.ts'), 'G', j.id], { windowsHide: true, cwd: ROOT }).toString().split(/\r?\n/)[0];
    const u = parseUsage(first);
    log(`ai usage: ${first}`);
    if (next && Math.max(u.h5 ?? 0, u.d7 ?? 0) >= pausePct) {
      log(`PAUSE: AI usage ${first}; resume: node tools/harness/queue.ts ${file} --from ${next.id}`);
      appendFileSync(md, `\nPaused after ${j.id} (AI usage ${first}); resume with \`--from ${next.id}\`.\n`);
      break;
    }
  } catch (e) { log(`ai-usage.ts failed (ignored): ${String(e).split('\n')[0]}`); }
}

// a game kept for a job that does not run now (STOP after the keep decision, AI pause, --only end): close it and undo its start
if (sess) { const last = jobs.find(x => keyOf(x) === sess!.key)!; await endGame(last); const errs = await restoreStart(last.id, join(OUT, `${queueName}-${date}-${last.id}.log`)); if (errs.length) { log(`session end: ${errs.join('; ')}`); exitCode = 1; } }
// vanilla: vanilla.ts restore (sha read-back, stash kept on any loss) when this run installed it; else the pair is put back from bin-before
if (VANILLA) {
  if (vanillaHere) try { log(`vanilla: restored ${vanillaRestore(vanillaSpec())} files (sha read back)`); } catch (e) { log(`RESTORE FAILED: vanilla: ${String((e as Error).message ?? e)}`); exitCode = 1; }
  else if (!values['dry-run']) log('vanilla: state left installed (stash from before this run; node tools/harness/vanilla.ts restore)');
} else
// put back the asi and ini found at the start as a pair (game is closed after every job)
{
  const asiOk = !existsSync(join(BEFORE, 'ts3native.asi')) || await copyRetry(() => copyFileSync(join(BEFORE, 'ts3native.asi'), join(BIN, 'ts3native.asi')), 'restore Bin/ts3native.asi', () => closeGame(), log);
  const iniOk = !existsSync(join(BEFORE, 'ts3native.ini')) || await copyRetry(() => copyFileSync(join(BEFORE, 'ts3native.ini'), join(BIN, 'ts3native.ini')), 'restore Bin/ts3native.ini', () => closeGame(), log);
  const rb = asiOk && iniOk ? ['ts3native.asi', 'ts3native.ini'].filter(f => existsSync(join(BEFORE, f))).map(f => readBack(join(BIN, f), readFileSync(join(BEFORE, f)))).filter(Boolean) : []; // docs/236 #16
  if (rb.length) { log(`RESTORE FAILED: ${rb.join('; ')} (copies in ${BEFORE})`); exitCode = 1; }
  else if (asiOk && iniOk) {
    const sha = existsSync(join(BIN, 'ts3native.asi')) ? createHash('sha256').update(readFileSync(join(BIN, 'ts3native.asi'))).digest('hex') : '';
    const bs = loadDb().filter(x => x.sha256 === sha), b = bs.find(x => /^ts3native.asi.rel/.test(x.name)) ?? bs[0];
    log(`restored: Bin/ts3native.asi + ini from the start (asi ${b ? b.name : `unknown build ${sha.slice(0, 12)}`})`);
    if (!b || !/^ts3native\.asi\.rel/.test(b.name)) log('WARN: Bin/ts3native.asi is not a release build: install the release asi + ini before playing or before another harness (Apex runner) uses Bin');
  }
  else { log(`restore failed (copies in ${BEFORE})`); exitCode = 1; }
  if (!values['dry-run']) binDone(BIN, process.pid);
  // Mods packages the jobs installed (cycle.ts build/ copies, fixesPackage): back to the start state, sha read back
  if (!values['dry-run']) {
    if (gameRunning()) await closeGame();
    const r = restoreMods(MODS_BEFORE); log(r.line);
    if (r.problems.length) exitCode = 1;
  }
}
// player baseline: after the Mods / content / Bin pair restores above, so the compare sees the final state
if (PLAYER_GUARD && playerHeld) {
  if (gameRunning()) await closeGame();
  try { const r = playerRestore(); log(r.line); log(playerCheckLine()); if (r.problems.length || r.diffs.length) exitCode = 1; } catch (e) { log(`RESTORE FAILED: player baseline: ${(e as Error).message} (node tools/harness/player-baseline.ts restore)`); exitCode = 1; }
}
try { const l = agentPkg.release(); if (l) log(l); } catch (e) { log(`RESTORE FAILED: build/ts3agent.package (copy in ${AGENT_BAK}): ${(e as Error).message}`); exitCode = 1; }
for (const b of ledgerBlocks) appendFileSync(md, b);
{ const ab = abSummary(armRuns); if (ab.length) appendFileSync(md, `\nA/B summary of this run (sim ms/s = script + route + animPose + locomotion, arm-ms.ts; hitches per 10 min over the same arms, hitch-ab.ts):\n\n${ab.map(l => `- ${l}`).join('\n')}\n`); }
if (rwGroups.size && !values['dry-run']) { const l = rewindSummary({ ...rwRun, groups: new Set(rwGroups.values()).size, members: rwGroups.size, jobs: jobs.length }); log(l); appendFileSync(md, `\n${l}\n`); }
if (stopWhy) appendFileSync(md, `\nStopped: ${stopWhy}.\n`);
log(`results: ${jsonl}, ${md}`);
if (!values['dry-run'] && !gameRunning()) { const l = sweepClaimed(USER); if (l) log(l); } // a failed or timed-out job's scratch saves; a running game is never closed for this, the next start sweeps
if (!values['dry-run'] && !process.env.TS3_SMOKE_PARENT) log(`end sweep: ${sweepSaves()}`); // harness saves, dumps, frames older than 3 d (docs/283)
publishAtEnd(queueName);
process.exit(exitCode);
