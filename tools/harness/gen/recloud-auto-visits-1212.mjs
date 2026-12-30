// Generates the recloud-auto-visits repros (replaced in tools/harness/repros.json when present) and the queue
// integration-1212d-recloud-auto.json. Run from the worktree root: node tools/harness/gen/recloud-auto-visits-1212.mjs <worktree>
//   --self-check: writes nothing; the committed repros equal what this generates, and every regexCase holds
import { readFileSync, writeFileSync } from 'node:fs';
const SELF = process.argv[2] === '--self-check', W = SELF ? new URL('../../../', import.meta.url).pathname.replace(/^\/(?=[A-Za-z]:)/, '') : process.argv[2], rpPath = `${W}/tools/harness/repros.json`;
const rpText = readFileSync(rpPath, 'utf8'), EOL = rpText.includes('\r\n') ? '\r\n' : '\n', all = JSON.parse(rpText);
const first4 = all.find(e => e.id === 'recloud-sv-move').steps.slice(0, 4);
// Sunset Valley lots; metres from the Alto home 0x6C11001BCDB06290 (lot corners, Sunset Valley.world 0xD063545B)
const LIB = { id: 0x6C11001CC6D05A30n, name: 'library', m: 438 }, PARK = { id: 0x090800218A79BDF0n, name: 'suburban park', m: 501 };
const BEACH = { id: 0x0908001F397A8970n, name: 'Sunnyside Strand', m: 493 };
const JHOME = { id: 0x6C11001CBF267060n, name: 'home of Jamie Jolina', m: 559 };
const hex = l => '0x' + l.id.toString(16).toUpperCase().padStart(16, '0');
const call = (m, args = []) => ({ cmd: 'reflect_call', args: { path: `Ts3Fixes.Fixes.${m}`, args } });
const isOut = l => call('RcIsOut', [String(l.id)]);
const readBack = (m, v) => ({ ...call(m), mustMatch: `^${v}$`, note: `switch read back in game: ${m} is ${v}` });
const inNow = (l, note) => ({ ...isOut(l), mustMatch: '^false$', note: `${l.name} ${hex(l)} is loaded: ${note}` });
const cam = l => ({ cmd: 'camera', args: { lot: l ? `lot:${l.id}` : 'home' }, waitS: 2, note: 'camera goes with the household: its own ring (390 m, wider at a high lot LOD) must not hold a lot the Sim has left' });
// JSON numbers lose the last digits of a lot id; both sides are parsed to the same double, so equals still holds
// VisitLot refuses the Sim's own home (Def_TestFailed, run 2026-12-13): the way home is sim_go_home (Sim.MakeSimGoHome)
const go = (l, maxS = 420) => ({ ...(l ? { cmd: 'sim_visit_lot', args: { sim: 'active', lot: `lot:${l.id}`, autonomous: false } } : { cmd: 'sim_go_home', args: { sim: 'active' } }), mustMatch: '"queued":true', waitS: 5,
  until: { cmd: 'reflect_get', args: { path: '@sim.LotCurrent.LotId' }, all: [{ path: '', equals: Number(l ? l.id : 0x6C11001BCDB06290n) }], everyS: 5, maxS, hollow: `the selected Sim never reached ${l ? l.name : 'home'}`,
    progress: { cmd: 'sim_where', args: { sim: 'active' }, maxS: 180 } }, note: `the selected Sim travels to ${l ? `${l.name} ${hex(l)} (${l.m} m from home)` : 'home'}` });
const LEFT = 480;   // s: 300 live after a page-in + 120 idle + a few scans; both arms wait this long
const goesOut = (l, on, waitS) => on
  ? { ...isOut(l), waitS, until: { ...isOut(l), all: [{ path: '', equals: true }], everyS: 10, maxS: 900, progress: { cmd: 'native_log', args: { match: '^ts3fixes: recloud' }, maxS: 600 } }, note: `${l.name} goes out by the trigger after the household left it` }
  : { ...isOut(l), waitS, mustMatch: '^false$', note: `control: ${l.name} stays loaded, same wait` };
// any lot the trigger took out and that came back equal; the back reference ties both lines to one lot
const BACK = 'recloud-auto: lot=(0x[0-9A-F]{16}) out [^]*recloud in lot=\\1 census=equal ';
const comesBack = { cmd: 'log_match', args: { match: BACK }, waitS: LEFT, until: { cmd: 'log_match', args: { match: BACK }, all: [{ path: '', matches: 'census=equal' }], everyS: 10, maxS: 900, hollow: 'the trigger took no lot that came back equal' }, note: 'any lot the trigger took out comes back with an equal census' };
const STATUS0 = '^recloud: status out [0-9]+ reload equal [0-9]+ differs 0 pending 0 damaged 0';
const reload = name => [
  { cmd: 'save_game', args: { name }, waitS: 60, note: 'the save pages every changed out lot in' },
  { cmd: 'main_menu', waitS: 5, until: { cmd: 'game_state', all: [{ path: 'in_world', equals: false }], everyS: 3, maxS: 600 } },
  { cmd: 'load_save', args: { file: `${name}.sims3` }, waitS: 10, until: { cmd: 'game_state', all: [{ path: 'in_world', equals: true }, { path: 'sub_state', equals: 'LiveModeState' }], everyS: 5, maxS: 600 } },
  { cmd: 'set_speed', args: { speed: 'normal' }, waitS: 30 },
  { ...call('CloudedBornCheck', ['recloud-status']), mustMatch: STATUS0, note: 'every lot reloads equal to the save' }];
const start = [...first4, { cmd: 'autonomy', args: { sim: 'household', enabled: false }, waitS: 1, note: 'the others stay at home, the visitor stays where he is sent' },
  { cmd: 'set_speed', args: { speed: 'normal' }, waitS: 2, note: 'normal speed throughout: the day runs from Sunday 08:04 to early Monday, before work' }];
const mark = tag => ({ cmd: 'mem_mark', args: { tag }, waitS: 3, optional: true, note: 'information only, no limit' });
const visits = on => [...start, readBack('RtOn', on), readBack('RtHomesOn', false), mark('rcauto-start'),
  go(LIB), cam(LIB), { ...inNow(LIB, 'the Sim stands on it'), waitS: 30 },
  go(PARK), cam(PARK), { ...inNow(PARK, 'the Sim stands on it'), waitS: 30 },
  go(BEACH), cam(BEACH), inNow(BEACH, 'the Sim stands on it'),
  ...(on ? [] : [goesOut(LIB, on, LEFT), goesOut(PARK, on, 1)]), mark('rcauto-beach'),
  go(LIB), cam(LIB), { ...inNow(LIB, 'second visit'), waitS: 30 },
  go(null), cam(null), on ? comesBack : goesOut(BEACH, on, LEFT), mark('rcauto-home'),
  ...reload(on ? 'Rtvisits-on' : 'Rtvisits-ctl'), mark('rcauto-reload')];
const JAMIE = 'Jamie Jolina', jAt = (name, hollow) => ({ cmd: 'sim_where', args: { sim: JAMIE }, all: [{ path: 'lot', equals: name }], everyS: 5, maxS: 420, hollow, progress: { cmd: 'sim_where', args: { sim: JAMIE }, path: 'x', maxS: 180 } });
// docs/416 sec. 6: Sim and object counts of the home before and after (test-only ops), and zero homes out = HOLLOW
const HSTAT = 'home-outs=[1-9]', SNAP = '^recloud-auto: counts snap objects=[1-9][0-9]* sims=[1-9][0-9]* residents=[1-9]', SAME = '^recloud-auto: counts objects=[0-9]+/[0-9]+ classes=[a-z]+ lost=0( jigs=0)? sims=[0-9]+/[0-9]+ gone=0 new=[0-9]+ moved=0$';
const rt = op => call('CloudedBornCheck', [`recloud-auto:${op}`]);
const same = note => ({ ...rt(`counts-diff:${JHOME.id}`), mustMatch: SAME, note: `no object lost, no Sim gone, residents in the same household and home: ${note}` });
const out0 = goesOut(JHOME, true, LEFT), homeOut = { ...out0, until: { ...out0.until, hollow: 'no home was paged out: nothing tested' } };
// the first wait is shared with the other two; its progress guard is added here only
const startH = start.map(x => x.cmd === 'game_state' && x.until ? { ...x, until: { ...x.until, sameMaxS: 330 } } : x);
const homes = [...startH, readBack('RtOn', true), readBack('RtHomesOn', true), { cmd: 'autonomy', args: { sim: JAMIE, enabled: false }, waitS: 1, note: 'the only resident (Sunset Valley.world script stream) goes only where she is sent' },
  go(JHOME), cam(JHOME), { ...inNow(JHOME, 'the household visits it'), waitS: 30 },
  { cmd: 'sim_visit_lot', args: { sim: JAMIE, lot: `lot:${LIB.id}`, autonomous: false }, mustMatch: '"queued":true', waitS: 5, until: jAt('Papyrus Memorial Library', 'the resident never left for the library'), note: 'the resident leaves for the library' },
  { ...rt(`counts-snap:${JHOME.id}`), mustMatch: SNAP, note: 'the home before it goes out' },
  go(null), cam(null), homeOut,
  { ...rt('status'), until: { ...rt('status'), all: [{ path: '', matches: HSTAT }], everyS: 5, maxS: 60, hollow: 'home-outs=0, no home was paged out' }, note: 'the trigger counts the home as paged out' },
  { cmd: 'sim_go_home', args: { sim: JAMIE }, waitS: 5, until: jAt('House Plan B - 2br, 1ba', 'the resident never came home'), note: 'the resident returns: the home pages in before she is on it' },
  { ...inNow(JHOME, 'the resident is back'), waitS: 60 },
  { cmd: 'reflect_call', args: { path: 'Ts3Fixes.Fixes.RtHhOut', args: [] }, mustMatch: '^0$', note: 'no household lot is out' },
  { cmd: 'sim_where', args: { sim: JAMIE }, mustMatch: '"lot":"House Plan B - 2br, 1ba"', note: 'she stays at home one sim hour later' },
  same('after she is back'), rt('sum'),
  ...reload('Rtvisits-home'), same('after save and reload')];
// save and reload while the home is still out (the resident is away): the save's own page-in brings it back, together with the park
const homeSave = [...startH, readBack('RtOn', true), readBack('RtHomesOn', true), { cmd: 'autonomy', args: { sim: JAMIE, enabled: false }, waitS: 1, note: 'the only resident goes only where she is sent' },
  go(PARK), cam(PARK), { ...inNow(PARK, 'the household visits it'), waitS: 30 },
  go(JHOME), cam(JHOME), { ...inNow(JHOME, 'the household visits it'), waitS: 30 },
  { cmd: 'sim_visit_lot', args: { sim: JAMIE, lot: `lot:${LIB.id}`, autonomous: false }, mustMatch: '"queued":true', waitS: 5, until: jAt('Papyrus Memorial Library', 'the resident never left for the library'), note: 'the resident leaves for the library' },
  { ...rt(`counts-snap:${JHOME.id}`), mustMatch: SNAP, note: 'the home before it goes out' },
  go(null), cam(null), homeOut, goesOut(PARK, true, 1),
  { ...rt('status'), until: { ...rt('status'), all: [{ path: '', matches: HSTAT }], everyS: 5, maxS: 60, hollow: 'home-outs=0, no home was paged out' }, note: 'a home and the park are out at the save' },
  { ...isOut(JHOME), mustMatch: '^true$', note: 'the home is still out directly before the save' },
  ...reload('Rtvisits-homeout'),
  { ...inNow(JHOME, 'the loaded save has the home'), waitS: 1 },
  { cmd: 'reflect_call', args: { path: 'Ts3Fixes.Fixes.RtHhOut', args: [] }, mustMatch: '^0$', note: 'no household lot is out' },
  same('after a save made with the home out, and reload')];
const sc = { [STATUS0]: { match: ['recloud: status out 0 reload equal 2 differs 0 pending 0 damaged 0 pose equal 1 differs 0'], noMatch: ['recloud: status out 0 reload equal 1 differs 1 pending 0 damaged 0'] },
  [HSTAT]: { match: ['recloud-auto: on=1 homes=1 home-outs=2 ins=0'], noMatch: ['recloud-auto: on=1 homes=1 home-outs=0 ins=0'] },
  [SNAP]: { match: ['recloud-auto: counts snap objects=57 sims=260 residents=1'], noMatch: ['recloud-auto: REFUSED counts, lot not loaded 1', 'recloud-auto: counts snap objects=0 sims=260 residents=1', 'recloud-auto: counts snap objects=57 sims=260 residents=0'] },
  [SAME]: { match: ['recloud-auto: counts objects=57/57 classes=same lost=0 sims=260/260 gone=0 new=0 moved=0', 'recloud-auto: counts objects=58/57 classes=differ lost=0 sims=264/260 gone=0 new=4 moved=0'], noMatch: ['recloud-auto: counts objects=56/57 classes=differ lost=1 sims=260/260 gone=0 new=0 moved=0', 'recloud-auto: counts objects=57/57 classes=differ lost=10 sims=260/260 gone=0 new=0 moved=0', 'recloud-auto: counts objects=57/57 classes=same lost=0 sims=259/260 gone=1 new=0 moved=0', 'recloud-auto: counts objects=57/57 classes=same lost=0 sims=260/260 gone=0 new=0 moved=1'] },
  '^true$': { match: ['true'], noMatch: ['false'] }, '^false$': { match: ['false'], noMatch: ['true'] }, '^0$': { match: ['0'], noMatch: ['1', '-1', '10'] },
  '"queued":true': { match: ['{"queued":true,"lot":"x"}'], noMatch: ['{"queued":false,"test":"Def_TestFailed"}'] },
  '"lot":"House Plan B - 2br, 1ba"': { match: ['{"sim":"Jamie Jolina","lot":"House Plan B - 2br, 1ba"}'], noMatch: ['{"sim":"Jamie Jolina","lot":"Papyrus Memorial Library"}'] },
  'census=equal': { match: ['log_match: ts3fixes: recloud in lot=0x0908001F397A8970 census=equal '], noMatch: ['log_match: no match'] },
  [BACK]: { match: [`ts3fixes: ${'recloud-auto: lot=0x0908001F397A8970 out home=0'}\nts3fixes: recloud in lot=0x0908001F397A8970 census=equal objects=8/8`], noMatch: [`ts3fixes: recloud-auto: lot=0x0908001F397A8970 out home=0\nts3fixes: recloud in lot=0x090800218A79BDF0 census=equal objects=8/8`] },
  '^ts3fixes: recloud': { match: ['ts3fixes: recloud-auto: start lot=0x0908001F397A8970 d-m=812'], noMatch: ['ts3fixes: cloudedborn: pagein ok'] } };
const used = steps => { const t = new Set(); const walk = o => { if (o && typeof o === 'object') for (const [k, v] of Object.entries(o)) { if (k === 'mustMatch' || k === 'match' || k === 'matches') t.add(v); else walk(v); } }; walk(steps);
  return Object.fromEntries([...t].map(k => { if (!sc[k]) throw new Error('no case ' + k); return [k, sc[k]]; })); };
const R = (id, note, expect, steps) => ({ id, memory: true, save: 'menu', bug: 'docs/416 in-play re-cloud trigger: lots the household visited must go out again and come back the same', fix: 'ts3fixes integration-1212d (kCloudedRecloudAuto, kCloudedRecloudHomes)', note: 'NOT RUN (2026-12-12). ' + note, expect, regexCases: used(steps), steps });
const repros = [
  R('recloud-auto-visits-sv', 'Sunset Valley, Alto: library, suburban park, beach (library and park go out), library again, home (beach goes out), save, reload. Nothing is asked from the trigger.', 'each visited lot loaded while visited and out after the household left; second library page-in census equal; recloud status differs 0 after the reload', visits(true)),
  R('recloud-auto-visits-sv-ctl', 'Control of recloud-auto-visits-sv with both trigger switches off: same trips and minimum waits.', 'the visited lots stay loaded, no trigger start', visits(false)),
  R('recloud-auto-homes-sv', 'Occupied home 559 m from the Alto home: the household visits and leaves, the only resident is away, the home goes out, she returns and enters; save, reload.', 'home out with nobody there, loaded when the resident is back, recloud status differs 0', homes),
  R('recloud-auto-homesave-sv', 'As recloud-auto-homes-sv, but saved and reloaded while the home (and the suburban park) are out.', 'the save brings both lots back, no object of the home lost, no Sim gone, recloud status differs 0', homeSave)];
const ids = new Set(repros.map(r => r.id)), old = all.filter(e => ids.has(e.id));
const fmt = o => ',' + EOL + JSON.stringify(o, null, 2).split('\n').map(l => '  ' + l).join(EOL);
const rest = old.reduce((t, e) => t.replace(fmt(e), () => ''), rpText);   // regenerate in place: the old entries go first
if (SELF) { for (const r of repros) if (JSON.stringify(r) !== JSON.stringify(all.find(e => e.id === r.id))) throw new Error('repros.json differs from the generator: ' + r.id); }
else if (JSON.parse(rest).some(e => ids.has(e.id))) throw new Error('repros.json: an old entry is not in the generated layout');
const tail = rest.indexOf(',' + EOL + '  {' + EOL + '    "id": "sweep-');  // the sweep-* block stays last (interaction-sweep-report.ts)
if (tail < 0) throw new Error('repros.json: no sweep-* block');
const at = old.length ? rpText.indexOf(fmt(old[0])) : tail;   // where the old block stood
if (!SELF) writeFileSync(rpPath, rest.slice(0, at) + repros.map(fmt).join('') + rest.slice(at));

const S = k => `^ts3fixes: settings on: (.*, )?${k}(, |$)`, NAT = '^ts3native 0[.]36[.]354-int1212d ', A = '^ts3fixes: recloud-auto: ', L = '0x[0-9A-F]{16}';
const START = `${A}start lot=${L} `, outOf = l => `${A}lot=${l ? hex(l) : L} out `, CENSUS = `^ts3fixes: recloud in lot=${L} census=differs`, EQ = l => `^ts3fixes: recloud in lot=${l ? hex(l) : L} census=equal `;
const NIN = `${A}in lot=${L} .*n-in=(9|[1-9][0-9]+) `, HOUR = `${A}lot=${L} out .*hour=([4-9]|[1-9][0-9]+) `, HHREF = `^ts3fixes: recloud refused lot=${L}: (active lot|household|unknown fact)`;
const outL = (l, n, h) => `ts3fixes: recloud-auto: lot=${hex(l)} out home=0 n=${n} hour=${h} answer=recloud: recloud out lot=${hex(l)} objects=8`;
const inL = n => `ts3fixes: recloud-auto: in lot=${hex(LIB)} home=0 n-out=${n} n-in=${n} out-s=300 why=near a household Sim`;
const qc = { [NAT]: { match: ['ts3native 0.36.354-int1212d 2026-12-12 21:00:00'], noMatch: ['ts3native 0.36.348-int1212c 2026-12-12 21:00:00'] },
  ...Object.fromEntries(['kCloudedRecloud', 'kCloudedRecloudAuto', 'kCloudedRecloudHomes'].map(k => [S(k), { match: [`ts3fixes: settings on: kCloudedBorn, ${k}, kCloudedVacant`], noMatch: [`ts3fixes: settings on: kCloudedBorn, ${k}X`] }])),
  [START]: { match: ['ts3fixes: recloud-auto: start lot=0x0908001F397A8970 d-m=493 idle-s=130 tight=0 out-m=370 cam-m=390'], noMatch: [outL(BEACH, 1, 1)] },
  ...Object.fromEntries([LIB, PARK, BEACH, JHOME].map(l => [outOf(l), { match: [outL(l, 1, 1)], noMatch: [outL(l === LIB ? PARK : LIB, 1, 1), `ts3fixes: recloud-auto: lot=${hex(l)} retry answer=x`] }])),
  [EQ(LIB)]: { match: [`ts3fixes: recloud in lot=${hex(LIB)} census=equal objects=256/256`], noMatch: [`ts3fixes: recloud in lot=${hex(LIB)} census=differs objects=255/256`] }, [EQ(JHOME)]: { match: [`ts3fixes: recloud in lot=${hex(JHOME)} census=equal objects=112/112`], noMatch: [`ts3fixes: recloud in lot=${hex(JHOME)} census=differs objects=111/112`] },
  [outOf(null)]: { match: [outL(PARK, 1, 1)], noMatch: [`ts3fixes: recloud-auto: lot=${hex(PARK)} retry answer=x`] }, [EQ(null)]: { match: [`ts3fixes: recloud in lot=${hex(PARK)} census=equal objects=8/8`], noMatch: [`ts3fixes: recloud in lot=${hex(PARK)} census=differs objects=7/8`] },
  [CENSUS]: { match: [`ts3fixes: recloud in lot=${hex(LIB)} census=differs objects=255/256`], noMatch: [`ts3fixes: recloud in lot=${hex(LIB)} census=equal objects=256/256`] },
  [NIN]: { match: [inL(9), inL(12)], noMatch: [inL(8), inL(1)] }, [HOUR]: { match: [outL(LIB, 4, 4), outL(LIB, 10, 10)], noMatch: [outL(LIB, 4, 3)] },
  [HHREF]: { match: [`ts3fixes: recloud refused lot=${hex(LIB)}: household home`], noMatch: [`ts3fixes: recloud refused lot=${hex(LIB)}: walk stale, x`] },
  'clouded: native fault': { match: ['clouded: native fault at 0x1'], noMatch: ['clouded: native ok'] }, 'cloudedborn: .* threw': { match: ['ts3fixes: cloudedborn: pagein threw NullReferenceException'], noMatch: ['ts3fixes: cloudedborn: pagein ok'] },
  'recloud-auto: round threw': { match: ['ts3fixes: recloud-auto: round threw NullReferenceException'], noMatch: ['ts3fixes: recloud-auto: start lot=0x1'] },
  'clouded-desim: household-touched': { match: ['ts3fixes: clouded-desim: household-touched sim=X'], noMatch: ['ts3fixes: clouded-desim: far gate open'] } };
const forbid = Object.fromEntries([CENSUS, NIN, HOUR, HHREF, 'clouded: native fault', 'cloudedborn: .* threw', 'recloud-auto: round threw', 'clouded-desim: household-touched'].map(k => [k, 0]));
const G = 'game-copy/ts3', SET = 'integration-1212d', base = { [NAT]: 1, [S('kCloudedRecloud')]: 1 };
const job = (id, repro, pkg, on, req, no, timeoutMin, note) => ({ id, note, asi: `${G}native.asi.${SET}`, iniBase: `${G}native.ini.${SET}`, fixesPackage: `${G}fixes.package.${SET}-${pkg}`,
  releaseDefaults: true, noiseCheck: false, rewind: false, save: 'menu', gameArgs: ['-disablestoryprogression'], scriptErrorsMax: 0, timeoutMin, ...(on ? { recloudAuto: true } : {}),
  ini: { 'Clouded.Born': 1, 'Startup.DxDiagCache': 1, 'Clouded.Verbose': 0, 'UserDiag.LinesPerPrefix': 8000, 'Far.Surface': 1 }, run: { repro }, clearUserDirs: ['ts3native/lw/clouded/skip'], logRequire: { ...base, ...req }, logForbid: { ...forbid, ...no } });
const ON = { [S('kCloudedRecloudAuto')]: 1, [START]: 1 };
const jobs = [
  job('sv-rcauto-visits', 'recloud-auto-visits-sv', 'on', true, { ...ON, [outOf(null)]: 1, [EQ(null)]: 1 }, { [S('kCloudedRecloudHomes')]: 0 }, 75, 'CORRECTNESS (~45 min, not measured), default distance 370 m. Safety, not memory gain: visited lots go out and come back equal. n-in over 8 is a provisional limit: set it after the first run (the cap of 3 outs an hour is checked by hour=). Memory and max-tick-ms are information.'),
  job('sv-rcauto-visits-ctl', 'recloud-auto-visits-sv-ctl', 'noauto', false, {}, { [S('kCloudedRecloudAuto')]: 0, [S('kCloudedRecloudHomes')]: 0, [START]: 0 }, 70, 'CONTROL (~40 min, not measured): both trigger switches off, same trips and minimum waits.'),
  job('sv-rcauto-homes', 'recloud-auto-homes-sv', 'homes', true, { ...ON, [S('kCloudedRecloudHomes')]: 1, [outOf(JHOME)]: 1, [EQ(JHOME)]: 1 }, {}, 60, 'CORRECTNESS (~30 min, not measured): occupied home of Jamie Jolina, 559 m from the Alto home.')];
const keys = new Set(jobs.flatMap(j => [...Object.keys(j.logRequire), ...Object.keys(j.logForbid)]));
if (!SELF) writeFileSync(`${W}/tools/harness/queues/integration-1212d-recloud-auto.json`, JSON.stringify({ note: 'In-play re-cloud test, docs/416 (2026-12-12). NOT RUN, not armed. Generated by tools/harness/gen/recloud-auto-visits-1212.mjs.', gateBranch: 'merge/integration-1212d', rewind: 'off', rewindReason: 'each job starts a new game with another ts3fixes package', independentJobs: true, stopQueueOnFail: false, agentPackage: `${G}agent.package.${SET}`, regexCases: Object.fromEntries([...keys].map(k => { if (!qc[k]) throw new Error('no case ' + k); return [k, qc[k]]; })), jobs }, null, 2) + '\n');
for (const c of [sc, qc]) for (const [k, v] of Object.entries(c)) { if (v.match.some(x => !new RegExp(k).test(x)) || v.noMatch.some(x => new RegExp(k).test(x))) throw new Error('regexCases wrong: ' + k); }
console.log(`ok: ${repros.map(r => r.id + ' ' + r.steps.length).join(', ')}; ${keys.size} queue regexes`);
