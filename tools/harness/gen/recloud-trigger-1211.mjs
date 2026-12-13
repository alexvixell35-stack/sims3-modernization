// Generates the recloud-trigger-1211 repros (appended to tools/harness/repros.json) and the 4 queues. Run from the worktree root.
import { readFileSync, writeFileSync } from 'node:fs';
const W = process.argv[2];
const rpPath = `${W}/tools/harness/repros.json`;
const rpText = readFileSync(rpPath, 'utf8');
const all = JSON.parse(rpText);
const mv = all.find(e => e.id === 'recloud-sv-move');
const common = [...mv.steps.slice(0, 4), { cmd: 'set_speed', args: { speed: 'normal' }, waitS: 10, note: 'live, normal speed: the trigger scans every 10 s real time' }];
const RC = 'Ts3Fixes.Fixes.CloudedBornCheck';
const call = (op, extra = {}) => ({ cmd: 'reflect_call', args: { path: RC, args: [op] }, ...extra });
const poll = (op, re, everyS, maxS, hollow) => ({ cmd: 'reflect_call', args: { path: RC, args: [op] }, all: [{ path: '', matches: re }], everyS, maxS, hollow });

const ON = '^recloud-auto: on=1 ';
const OUTS = '^recloud-auto: on=1 .* outs=[1-9]';
const HH0 = '^recloud-auto: on=1 .* hh-out=0 last ';
const STALE = '^recloud-auto: on=1 .* stale=[1-9]';
const STARTS3 = '^recloud-auto: on=1 scans=[0-9]+ starts=([3-9]|[1-9][0-9]+) ';
const JOBUS = '^recloud-auto: on=1 .* job-max-step-us=1?[0-9]{1,3} ';
const STATUS0 = '^recloud: status out [0-9]+ reload equal [0-9]+ differs 0 pending 0 damaged 0';
const st = (seen, extra) => `recloud-auto: on=1 scans=${seen.scans ?? 4} starts=${seen.starts ?? 1} outs=${seen.outs ?? 1} refused=0 cool=0 tight=0 pre-refused=2 tight-early=0 tight-scans=0 max-step-us=${seen.max ?? 980} job-max-step-us=${seen.job ?? 1450} stale=${seen.stale ?? 0} round=none pending=0x0000000000000000 hh-out=${seen.hh ?? 0} last ${extra ?? 'lot=0x0908001F397A8970 out answer=recloud: ok'}`;
const rcases = {
  [ON]: { match: [st({})], noMatch: [st({}).replace('on=1', 'on=0')] },
  [OUTS]: { match: [st({ outs: 2 })], noMatch: [st({ outs: 0 })] },
  [HH0]: { match: [st({})], noMatch: [st({ hh: 1 }), st({ hh: -1 })] },
  [STALE]: { match: [st({ stale: 1 })], noMatch: [st({ stale: 0 })] },
  [STARTS3]: { match: [st({ starts: 3 }), st({ starts: 12 })], noMatch: [st({ starts: 2 }), st({ starts: 0 })] },
  [JOBUS]: { match: [st({ job: 1999 }), st({ job: 7 })], noMatch: [st({ job: 2000 }), st({ job: 25000 })] },
  [STATUS0]: { match: ['recloud: status out 0 reload equal 2 differs 0 pending 0 damaged 0 pose equal 1 differs 0'], noMatch: ['recloud: status out 0 reload equal 1 differs 1 pending 0 damaged 0', 'recloud: status out 0 reload equal 1 differs 0 pending 0 damaged 1'] },
  '^recloud-auto: now asked$': { match: ['recloud-auto: now asked'], noMatch: ['recloud-auto: REFUSED unknown op nowx'] },
  '^recloud-auto: cam-home$': { match: ['recloud-auto: cam-home'], noMatch: ['recloud-auto: cam-home no selected Sim'] },
};
const pick = (...k) => Object.fromEntries(k.map(x => [x, rcases[x]]));
const base = { save: 'menu', bug: 'docs/416 in-play re-cloud trigger (kCloudedRecloudAuto): idle far unseen lots re-cloud on their own; household / selected / unknown scope never', fix: 'ts3fixes.recloud-trigger-1211 (RecloudTriggerCore + CloudedRecloudTrigger + sliced job walk with refusal-input stale stamp, docs/416 §5)' };
const repros = [
  { id: 'recloud-auto-out-sv', ...base, note: 'NOT RUN (2026-12-11). New game Sunset Valley (every lot loads), Play; the trigger (on for this job: queue key recloudAuto) is asked for a scan now; it must re-cloud at least one far idle unseen lot through the frozen sliced page-out, never a household-scope lot (hh-out=0); save (the save pages the auto-out lots in), reload, re-cloud status differs 0.',
    expect: 'status on=1, outs >= 1, hh-out=0 before and after the reload, recloud status differs 0 pending 0 damaged 0',
    regexCases: pick(ON, OUTS, HH0, STATUS0, '^recloud-auto: now asked$'),
    steps: [...common,
      call('recloud-auto:status', { mustMatch: ON, note: 'switch read back in game: the trigger is on in this job' }),
      call('recloud-auto:now', { mustMatch: '^recloud-auto: now asked$', note: 'one scan now (idle and harness quiet time waived; every other rule stays)', until: poll('recloud-auto:status', OUTS, 10, 600, 'no auto re-cloud in 600 s (the status line names the last answer)') }),
      call('recloud-auto:status', { mustMatch: HH0, note: 'no household-scope lot (home, active, selected Sim lot, household Sim on it) is out' }),
      { cmd: 'save_game', args: { name: 'Rtauto-out' }, waitS: 60, note: 'the save pages every changed out lot in (docs/370 §67)' },
      { cmd: 'main_menu', waitS: 5, until: { cmd: 'game_state', all: [{ path: 'in_world', equals: false }], everyS: 3, maxS: 600 }, note: 'quit to the main menu' },
      { cmd: 'load_save', args: { file: 'Rtauto-out.sims3' }, waitS: 10, until: { cmd: 'game_state', all: [{ path: 'in_world', equals: true }, { path: 'sub_state', equals: 'LiveModeState' }], everyS: 5, maxS: 600 }, note: 'reload the save' },
      { cmd: 'set_speed', args: { speed: 'normal' }, waitS: 30 },
      call('recloud-status', { mustMatch: STATUS0, note: 'every re-clouded lot reloads equal to the save' }),
      call('recloud-auto:status', { mustMatch: HH0, note: 'after the reload: no household-scope lot out' }),
    ] },
  { id: 'recloud-auto-hh-sv', ...base, note: 'NOT RUN (2026-12-11). New game Sunset Valley, Play at fast speed for up to 15 min while the trigger runs on its own (no now): at least 3 starts; no household-scope lot ever out (hh-out=0), no household-touched de-sim line, no household-rule refusal inside a triggered job (the pre-check uses the same rules first).',
    expect: 'starts >= 3, hh-out=0',
    regexCases: pick(STARTS3, HH0),
    steps: [...common, { cmd: 'set_speed', args: { speed: 'fast' }, waitS: 5 },
      call('recloud-auto:status', { note: 'natural trigger rounds (120 s idle)', until: poll('recloud-auto:status', STARTS3, 15, 900, 'fewer than 3 trigger starts in 15 min (status names the last answer)') }),
      call('recloud-auto:status', { mustMatch: HH0, note: 'household untouched: no household-scope lot out' }),
    ] },
  { id: 'recloud-auto-stale-sv', ...base, note: 'NOT RUN (2026-12-11). New game Sunset Valley, Play; stale-probe asks a scan and, once a triggered job is pending, moves the camera onto its lot during the sliced walk: the camera band flips, the job must refuse "walk stale ... (retry)" (stale >= 1) and never page the lot out under the camera. cam-home, then the status: hh-out=0; job-max-step-us under 2 ms is reported (soft: the refs read, census, seed+write and one Destroy are not sliced).',
    expect: 'stale >= 1, the walk-stale refusal line, hh-out=0',
    regexCases: pick(STALE, HH0, JOBUS, '^recloud-auto: cam-home$'),
    steps: [...common,
      call('recloud-auto:stale-probe', { note: 'drive a triggered job and move the camera onto its lot while its walk runs', until: poll('recloud-auto:stale-probe', STALE, 1, 600, 'no stale abort in 600 s (camera move landed before or after every walk)') }),
      call('recloud-auto:cam-home', { mustMatch: '^recloud-auto: cam-home$' }),
      call('recloud-auto:status', { waitS: 5, mustMatch: HH0, note: 'household untouched' }),
      { soft: true, ...call('recloud-auto:status', { mustMatch: JOBUS, note: 'docs/416 §5 target: a triggered job step under 2 ms (soft, unsliceable steps remain)' }) },
    ] },
];
for (const r of repros) if (all.some(e => e.id === r.id)) throw new Error('exists ' + r.id);
const ind = (o) => JSON.stringify(o, null, 2).split('\n').map(l => '  ' + l).join('\r\n');
const tail = rpText.lastIndexOf('\r\n]');
writeFileSync(rpPath, rpText.slice(0, tail) + ',\r\n' + repros.map(ind).join(',\r\n') + rpText.slice(tail));

// queues
const GB = 'feature/clouded-recloud-trigger-1211';
const PIN = { asi: 'game-copy/ts3native.asi.clouded-cost-1208y', iniBase: 'game-copy/ts3native.ini.clouded-cost-1208y', fixesPackage: 'game-copy/ts3fixes.package.recloud-trigger-1211' };
const pinReason = 'native.clouded-cost-1208y (0.36.341-cc1208y, the far-clouding-1208y line this branch is built on) + ts3fixes.recloud-trigger-1211 (builds.json; docs/416 trigger + sliced walk + refusal-input stale stamp + test ops)';
const S = (k) => `^ts3fixes: settings on: (.*, )?${k}(, |$)`;
const NAT = '^ts3native 0[.]36[.]341-cc1208y ';
const STALELINE = '^ts3fixes: recloud refused lot=0x[0-9A-F]{16}: walk stale, ';
const HHREF = '^ts3fixes: recloud refused lot=0x[0-9A-F]{16}: (active lot|household|unknown fact)';
const qcases = {
  [S('kCloudedBorn')]: { match: ['ts3fixes: settings on: kCastFill, kCloudedBorn, kCloudedVacant', 'ts3fixes: settings on: kCloudedBorn'], noMatch: ['ts3fixes: settings on: kCloudedBornX'] },
  [S('kCloudedRecloud')]: { match: ['ts3fixes: settings on: kCloudedBorn, kCloudedRecloud, kCloudedVacant'], noMatch: ['ts3fixes: settings on: kCloudedRecloudAuto, kCloudedBorn'] },
  [S('kCloudedRecloudAuto')]: { match: ['ts3fixes: settings on: kCloudedRecloud, kCloudedRecloudAuto'], noMatch: ['ts3fixes: settings on: kCloudedRecloud, kCloudedRecloudAutoX'] },
  [NAT]: { match: ['ts3native 0.36.341-cc1208y 2026-12-10 21:00:00'], noMatch: ['ts3native 0.36.341-cc1208x 2026-12-10 21:00:00'] },
  '^ts3fixes: recloud-auto: start lot=0x[0-9A-F]{16} ': { match: ['ts3fixes: recloud-auto: start lot=0x0908001F397A8970 d-m=812 idle-s=now tight=0'], noMatch: ['ts3fixes: recloud-auto: lot=0x0908001F397A8970 out answer=x'] },
  '^ts3fixes: recloud-auto: lot=0x[0-9A-F]{16} out ': { match: ['ts3fixes: recloud-auto: lot=0x0908001F397A8970 out answer=recloud: recloud out lot=0x0908001F397A8970 objects=13'], noMatch: ['ts3fixes: recloud-auto: lot=0x0908001F397A8970 retry answer=x'] },
  [STALELINE]: { match: ['ts3fixes: recloud refused lot=0x0908001F397A8970: walk stale, a refusal input (household-scope Sim band, route end, target, Sim on the lot, camera band or objects in use) changed since the walk began (retry)'], noMatch: ['ts3fixes: recloud refused lot=0x0908001F397A8970: page-in check in flight (retry)'] },
  [HHREF]: { match: ['ts3fixes: recloud refused lot=0x0908001F397A8970: active lot', 'ts3fixes: recloud refused lot=0x0908001F397A8970: household home'], noMatch: ['ts3fixes: recloud refused lot=0x0908001F397A8970: walk stale, the lot\'s objects changed'] },
  'clouded-desim: household-touched': { match: ['ts3fixes: clouded-desim: household-touched sim=X'], noMatch: ['ts3fixes: clouded-desim: far gate open'] },
  'clouded: native fault': { match: ['clouded: native fault at 0x1'], noMatch: ['clouded: native ok'] },
  'cloudedborn: .* threw': { match: ['ts3fixes: cloudedborn: pagein threw NullReferenceException'], noMatch: ['ts3fixes: cloudedborn: pagein ok'] },
  'recloud-auto: round threw': { match: ['ts3fixes: recloud-auto: round threw NullReferenceException'], noMatch: ['ts3fixes: recloud-auto: start lot=0x1'] },
  '^ts3fixes: recloud refused lot=0x[0-9A-F]{16}: sliced walk threw': { match: ['ts3fixes: recloud refused lot=0x0908001F397A8970: sliced walk threw (unknown scope)'], noMatch: ['ts3fixes: recloud refused lot=0x0908001F397A8970: walk stale, x'] },
  '^ts3fixes: recloud: FAIL slice': { match: ['ts3fixes: recloud: FAIL slice lot=0x1'], noMatch: ['ts3fixes: recloud: slice ok'] },
  '[/]Users[/][^<]': { match: ['C:/Users/someone/x'], noMatch: ['C:/Users/<user>/x'] },
};
const forbid = { 'clouded: native fault': 0, 'cloudedborn: .* threw': 0, 'recloud-auto: round threw': 0, '^ts3fixes: recloud refused lot=0x[0-9A-F]{16}: sliced walk threw': 0, '^ts3fixes: recloud: FAIL slice': 0, 'clouded-desim: household-touched': 0, [HHREF]: 0, '[/]Users[/][^<]': 0 };
const reqBase = { [NAT]: 1, [S('kCloudedBorn')]: 1, [S('kCloudedRecloud')]: 1, [S('kCloudedRecloudAuto')]: 1 };
const job = (id, note, repro, req, mins) => ({ id, note, ...PIN, pinReason, releaseDefaults: true, noiseCheck: false, save: 'menu', gameArgs: ['-disablestoryprogression'], scriptErrorsMax: 0, timeoutMin: mins, recloudAuto: true,
  ini: { 'Clouded.Born': 1, 'Startup.DxDiagCache': 1, 'Clouded.Verbose': 0 }, run: { repro }, clearUserDirs: ['ts3native/lw/clouded/skip'], logRequire: { ...reqBase, ...req }, logForbid: forbid });
const qnote = (what) => `recloud-trigger-1211 ${what} (2026-12-11, docs/416 §4). Branch ${GB}; pair native.clouded-cost-1208y + ts3fixes.recloud-trigger-1211. Bin state apex (Apex latest + RTX Remix bridge). Dry-run clean, NOT RUN, not armed.`;
const usedCases = (q) => { const keys = new Set(); for (const j of q.jobs) for (const k of [...Object.keys(j.logRequire ?? {}), ...Object.keys(j.logForbid ?? {})]) keys.add(k); return Object.fromEntries([...keys].map(k => { if (!qcases[k]) throw new Error('no regexCases for ' + k); return [k, qcases[k]]; })); };
const mk = (name, what, jobs, extra = {}) => { const q = { note: qnote(what), gateBranch: GB, stopQueueOnFail: false, agentPackage: 'game-copy/ts3agent.package.recloud-trigger-1211', ...extra, jobs }; q.regexCases = usedCases(q); const o = { note: q.note, gateBranch: q.gateBranch, stopQueueOnFail: q.stopQueueOnFail, agentPackage: q.agentPackage, ...extra, regexCases: q.regexCases, jobs }; writeFileSync(`${W}/tools/harness/queues/${name}.json`, JSON.stringify(o, null, 2) + '\n'); };
const outReq = { '^ts3fixes: recloud-auto: start lot=0x[0-9A-F]{16} ': 1, '^ts3fixes: recloud-auto: lot=0x[0-9A-F]{16} out ': 1 };
mk('recloud-trigger-c1-1211', 'CORRECTNESS C1: the trigger re-clouds a far idle unseen lot, save and reload equal', [job('sv-rtauto-out', 'CORRECTNESS (~25 min): repro recloud-auto-out-sv. Pass: switch read-back (kCloudedRecloudAuto in settings + in-game status on=1 + queue.ts unlisted cloudedrecloudauto), a trigger start and an out, hh-out=0 before and after save/reload, recloud status differs 0, 0 script errors. Household untouched: FarLotExempt lots never candidates, the job refuses household rules (forbidden here: the pre-check refuses them first).', 'recloud-auto-out-sv', outReq, 45)]);
mk('recloud-trigger-c2-1211', 'CORRECTNESS C2: household untouched while the trigger runs on its own', [job('sv-rtauto-hh', 'CORRECTNESS (~25 min): repro recloud-auto-hh-sv, 15 min fast speed without forcing. Pass: >= 3 starts, hh-out=0, no household-touched de-sim line, no household-rule refusal in a triggered job, 0 script errors.', 'recloud-auto-hh-sv', { '^ts3fixes: recloud-auto: start lot=0x[0-9A-F]{16} ': 3 }, 45)]);
mk('recloud-trigger-c3-1211', 'CORRECTNESS C3: stale-walk abort when a refusal input flips (camera band), per-step cost read', [job('sv-rtauto-stale', 'CORRECTNESS (~20 min): repro recloud-auto-stale-sv. Pass: a walk-stale refusal line (counter 6284 >= 1), the lot never paged out under the camera (stale or facts refusal), hh-out=0, 0 script errors. Reports job-max-step-us (soft, target under 2 ms).', 'recloud-auto-stale-sv', { [STALELINE]: 1 }, 40)]);
// timing: ABBA ON / OFF on Bridgeport, profile 12 min each
const tj = (id, on) => { const j = { id, note: `TIMING ${on ? 'A: trigger ON (recloudAuto)' : 'B: trigger OFF (queue.ts default)'}; profile 12 min Baseline-BP; per-arm sim ms/s and hitch p99 / p99.9 / max from the profile files (armMs). Needs quiet machine.`, ...PIN, fixesPackage: PIN.fixesPackage + '-pc', pinReason, releaseDefaults: true, noiseCheck: true, save: 'Baseline-BP-Spring', gameArgs: ['-disablestoryprogression'], scriptErrorsMax: 0, timeoutMin: 30,
  ini: { 'Clouded.Born': 1, 'Startup.DxDiagCache': 1, 'Clouded.Verbose': 0, 'HitchAttr.Enabled': 1 }, run: { profile: { minutes: 12, seed: 12345, noSamplers: true } }, clearUserDirs: ['ts3native/lw/clouded/skip'], logRequire: { ...reqBase, ...(on ? { '^ts3fixes: recloud-auto: start lot=0x[0-9A-F]{16} ': 1 } : {}) }, logForbid: forbid };
  if (on) j.recloudAuto = true; return j; };
mk('recloud-trigger-hitch-1211', 'TIMING: hitch p99 with the trigger ON vs OFF (ABBA, needs quiet machine)', [tj('bp-rtauto-on-a1', true), tj('bp-rtauto-off-b1', false), tj('bp-rtauto-off-b2', false), tj('bp-rtauto-on-a2', true)]);
console.log('ok');
