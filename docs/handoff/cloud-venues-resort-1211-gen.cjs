// cloud venues 1211: add 3 repros (resort IP, resort-own IP, venuetype SV) to repros.json and write queue clouded-venues-resort-1211 (independentJobs).
// node docs/handoff/cloud-venues-resort-1211-gen.cjs <worktree>
const fs = require('fs'), path = require('path');
const W = process.argv[2]; const H = path.join(W, 'tools/harness'), QD = path.join(H, 'queues');
const SET = 'clouded-cost-1208y', FX = 'cloud-venues-1211';
const rd = f => JSON.parse(fs.readFileSync(f, 'utf8')), wr = (f, o) => fs.writeFileSync(f, JSON.stringify(o, null, 2) + '\n');
const RF = path.join(H, 'repros.json'); const R = rd(RF);
const PW = st => st.map(x => x.cmd === 'picker_play' && !x.waitS ? { ...x, waitS: 20 } : x);   // reach-check: no hollow check right after Play
const get = id => { const x = R.find(y => y.id === id); if (!x) throw new Error('no repro ' + id); return x; };
const rc = (a, extra = {}) => ({ cmd: 'reflect_call', args: { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [a] }, ...extra });
const ip = get('clouded-venue-ip'), sv = get('clouded-venue-sv'); ip.steps = PW(ip.steps); sv.steps = PW(sv.steps);
const RCASES = {
  '^cloudedresort: on=True mark yes [1-9][0-9]* kept [0-9]+ ': { match: ['cloudedresort: on=True mark yes 3 kept 0 skipped 0 caught-up 0 fail 0 pending 0'], noMatch: ['cloudedresort: on=True mark yes 0 kept 3 skipped 0 caught-up 0 fail 0 pending 0'] },
  '^cloudedresort: on=True .* skipped [1-9][0-9]* caught-up 0 fail 0 pending [1-9]': { match: ['cloudedresort: on=True mark yes 0 kept 0 skipped 3 caught-up 0 fail 0 pending 3'], noMatch: ['cloudedresort: on=True mark yes 0 kept 0 skipped 0 caught-up 0 fail 0 pending 0'] },
  '^cloudedresort: on=True .* skipped [1-9][0-9]* caught-up [1-9][0-9]* fail 0 pending 0$': { match: ['cloudedresort: on=True mark yes 0 kept 0 skipped 3 caught-up 3 fail 0 pending 0'], noMatch: ['cloudedresort: on=True mark yes 0 kept 0 skipped 3 caught-up 2 fail 1 pending 0', 'cloudedresort: on=True mark yes 0 kept 0 skipped 3 caught-up 0 fail 0 pending 3'] },
  '^ts3fixes: cloudedresort: catch-up lot=0x[0-9A-F]{16} missed=1 closed=False rating-before=\\S+ rating=\\S+ same=': { match: ['ts3fixes: cloudedresort: catch-up lot=0x0908001F397A8970 missed=1 closed=False rating-before=3 rating=3 same=True'], noMatch: ['ts3fixes: cloudedresort: catch-up lot=0x0908001F397A8970 missed=2 closed=True rating-before=3 rating=0 same=False'] },
  '^cloudedresort: own lot=0x[0-9A-F]{16} fact=keep skip=False mark yes 0 kept 1$': { match: ['cloudedresort: own lot=0x0908001F397A8970 fact=keep skip=False mark yes 0 kept 1'], noMatch: ['cloudedresort: own lot=0x0908001F397A8970 fact=born skip=True mark yes 1 kept 0'] },
  '^cloudedresort: on=True mark yes 0 kept 1 skipped 0 caught-up 0 fail 0 pending 0$': { match: ['cloudedresort: on=True mark yes 0 kept 1 skipped 0 caught-up 0 fail 0 pending 0'], noMatch: ['cloudedresort: on=True mark yes 0 kept 1 skipped 1 caught-up 0 fail 0 pending 1'] },
  '^cloudedborn: venuetype mark yes [1-9][0-9]* no 0 page-in yes [1-9][0-9]* no 0 ': { match: ['cloudedborn: venuetype mark yes 26 no 0 page-in yes 11 no 0 ep-venue runs 0 born 0 left 0'], noMatch: ['cloudedborn: venuetype mark yes 26 no 1 page-in yes 11 no 0 ep-venue runs 0 born 0 left 0', 'cloudedborn: venuetype mark yes 26 no 0 page-in yes 0 no 0 ep-venue runs 0 born 0 left 0'] },
};
const own = r => { const ms = new Set(r.steps.map(x => x.mustMatch).filter(Boolean)); r.regexCases = Object.fromEntries(Object.entries(r.regexCases).filter(([k]) => ms.has(k) || Object.keys(RCASES).indexOf(k) < 0)); return r; };   // fixes-require: a case belongs to a mustMatch of its own steps
const upsert = r0 => { const r = own(r0); const i = R.findIndex(y => y.id === r.id); if (i >= 0) R[i] = r; else R.push(r); };
// IP: game 1 marks the quiet resorts, game 2 holds the fill, the resort's DailyUpdate runs while out (skipped), unhold + fill pages it in (catch-up once)
const ipHead = ip.steps.slice(0, 9);   // accept dialogs .. status in game 2 (hold + Play)
upsert({ id: 'clouded-resort-ip', bug: 'docs/415 §2: a born resort never runs DoUpdate on 0 objects (GetMaxOccupancy 0 closes it, UpdateRating on 0 objects)', fix: 'ts3fixes CloudedResort.cs kCloudedResorts', save: 'menu',
  note: 'Written 2026-12-11. IP game 1: quiet resorts marked (check-ins 0, active household not owner). Game 2: fill held, EA DailyUpdate while out -> skipped, pending; unhold, fill pages the lot in -> DoUpdate once (missed=1, open, rating logged before/after).',
  expect: 'game 1 mark yes>=1; game 2 skipped>=1 pending>=1; after fill caught-up>=1 fail 0 pending 0; catch-up line closed=False missed=1',
  regexCases: RCASES, steps: [
    ...ip.steps.slice(0, 5).slice(0, 5),
    rc('resort', { mustMatch: '^cloudedresort: on=True mark yes [1-9][0-9]* kept [0-9]+ ', note: 'game 1: quiet resorts marked born' }),
    ...ip.steps.slice(5, 9),
    rc('resort-daily', { mustMatch: '^cloudedresort: on=True .* skipped [1-9][0-9]* caught-up 0 fail 0 pending [1-9]', note: 'EA DailyUpdate while the resort lots are out: DoUpdate skipped, counted' }),
    rc('unhold', { note: 'release the fill' }),
    { cmd: 'set_speed', args: { speed: 'normal' }, waitS: 150, note: 'the background fill pages every born lot in; the resort catch-up runs once at page-in' },
    rc('resort', { mustMatch: '^cloudedresort: on=True .* skipped [1-9][0-9]* caught-up [1-9][0-9]* fail 0 pending 0$', note: 'DoUpdate ran once per skipped lot' }),
    rc('status', { soft: true, note: 'informational' }),
  ] });
// IP household-owned resort stays loaded: the active household buys the first resort (test world), fact + skip predicate keep it
upsert({ id: 'clouded-resort-own-ip', bug: 'docs/415 §2: a resort the active household owns stays loaded', fix: 'ts3fixes CloudedResort.cs RzResortFact / RzSkip', save: 'menu',
  note: 'Written 2026-12-11. IP game 1 (test world, never saved): resort-own adds a Venue property to the first resort for the active household; the mark fact must be keep, the skip predicate false, then EA DailyUpdate runs as vanilla (skipped 0).',
  expect: 'own fact=keep skip=False mark yes 0 kept 1; resort-daily skipped 0', regexCases: RCASES, steps: [
    ...ip.steps.slice(0, 4),
    rc('resort-own', { mustMatch: '^cloudedresort: own lot=0x[0-9A-F]{16} fact=keep skip=False mark yes 0 kept 1$', note: 'owned resort: kept' }),
    rc('resort-daily', { mustMatch: '^cloudedresort: on=True mark yes 0 kept 1 skipped 0 caught-up 0 fail 0 pending 0$', note: 'DailyUpdate runs EA body for the owned resort' }),
    { cmd: 'main_menu', waitS: 5, note: 'quit without saving (the purchase is test-only)' },
  ] });
// SV regression: the 10 untagged venue lots, equal=yes at page-in
upsert({ id: 'clouded-venuetype-sv', bug: 'docs/415 §1: untagged SV venue lots keep their venue type across clouding (B3, regression)', fix: 'ts3fixes CloudedVenueType.cs', save: 'menu',
  note: 'Written 2026-12-11. clouded-venue-sv plus a venuetype read at the end: mark no 0, page-in yes>=1 no 0 (mismatch 0).', expect: sv.expect + '; venuetype mark no 0 page-in no 0', regexCases: RCASES,
  steps: [...sv.steps, rc('venuetype', { mustMatch: '^cloudedborn: venuetype mark yes [1-9][0-9]* no 0 page-in yes [1-9][0-9]* no 0 ', note: 'venue types equal at the mark and at page-in' })] });
{ // append the new repros as text so the 1500-repro file keeps its formatting (a re-stringify rewrites thousands of lines)
  let t = fs.readFileSync(RF, 'utf8'); const have = new Set(rd(RF).map(x => x.id));
  const add = R.filter(x => !have.has(x.id)); const i = t.lastIndexOf(']');
  if (add.length) { fs.writeFileSync(RF, t.slice(0, i).replace(/\s*$/, '') + ',\n' + add.map(o => JSON.stringify(o, null, 2).replace(/^/gm, '  ')).join(',\n') + '\n]\n'); }
}

// ---- queue from the careers-settle 1208y job template
const T = rd(path.join(QD, 'clouded-careers-settle-1208y.json')); const job0 = T.jobs[0];
const DROP = /KeepObjects=0|rhsettle|careers|keep-lots|stays-in|338-cc1208x|RabbitHole|Ownables|BornIdentity|ReaderProxy|DesimStub|clouded-desim|mark world .* lots (1\[0-9\]|\d)|kept lot=|spawn lot=|arch-twins|hold left|manifest|npcpick|roundtrip|counters marks/;
const keep = o => Object.fromEntries(Object.entries(o).filter(([k]) => !DROP.test(k)));
const REQ = {
  '^OK   clouded: born version 1 Born=1 ': 1,
  '^ts3fixes: settings on: (.*, )?kCloudedVenues(, |$)': 1, '^ts3fixes: settings on: (.*, )?kCloudedResorts(, |$)': 1,
};
const mkJob = (id, repro, note, extraReq, mins) => ({ ...job0, id, note, run: { repro }, timeoutMin: mins, needs: undefined, clearUserDirs: job0.clearUserDirs,
  fixesPackage: 'game-copy/ts3fixes.package.' + FX, ini: { 'Clouded.Born': 1, 'Startup.DxDiagCache': 1, 'Clouded.Verbose': 0 },
  logRequire: { ...keep(job0.logRequire), ...REQ, ...extraReq }, logForbid: { ...job0.logForbid, '^ts3fixes: cloudedresort: .* threw': 0, 'cloudedresort: catch-up .* threw': 0 } });
const jobs = [
  mkJob('ip-resort-daily', 'clouded-resort-ip', 'docs/415 §2: IP resort born, DailyUpdate skipped while out, one DoUpdate at page-in (open, rating before/after logged). [' + FX + ']',
    { '^ts3fixes: cloudedresort: mark lot=0x[0-9A-F]{16} manager=True checkins=0 born=yes': 1, '^ts3fixes: cloudedresort: daily skipped lot=0x[0-9A-F]{16} missed=1 \\(lot out\\)': 1,
      '^ts3fixes: cloudedresort: catch-up lot=0x[0-9A-F]{16} missed=1 closed=False rating-before=\\S+ rating=\\S+ same=': 1 }, 75),
  mkJob('ip-resort-owned', 'clouded-resort-own-ip', 'docs/415 §2: IP household-owned resort stays loaded (fact keep, skip false). [' + FX + ']', { '^ts3fixes: cloudedresort: own lot=0x[0-9A-F]{16} fact=keep skip=False mark yes 0 kept 1$': 1 }, 40),
  mkJob('sv-venuetype', 'clouded-venuetype-sv', 'docs/415 §1 regression: SV untagged venue lots page in equal=yes, venue type mismatch 0. [' + FX + ']',
    { '^ts3fixes: cloudedborn: venue-type mark lot=0x[0-9A-F]{16} .*equal=yes': 1 }, 60),
];
for (const j of jobs) { delete j.needs; }
const rcs = {}; for (const [k, v] of Object.entries(T.regexCases)) if (!DROP.test(k)) rcs[k] = v;
for (const j of jobs) for (const k of Object.keys(j.logRequire)) if (!rcs[k]) rcs[k] = null;
const NEWC = {
  '^ts3fixes: settings on: (.*, )?kCloudedVenues(, |$)': { match: ['ts3fixes: settings on: kCloudedBorn, kCloudedVenues'], noMatch: ['ts3fixes: settings on: kCloudedVenuesX'] },
  '^ts3fixes: settings on: (.*, )?kCloudedResorts(, |$)': { match: ['ts3fixes: settings on: kCloudedVenues, kCloudedResorts'], noMatch: ['ts3fixes: settings on: kCloudedResortsX'] },
  '^ts3fixes: cloudedresort: mark lot=0x[0-9A-F]{16} manager=True checkins=0 born=yes': { match: ['ts3fixes: cloudedresort: mark lot=0x0908001F397A8970 manager=True checkins=0 born=yes'], noMatch: ['ts3fixes: cloudedresort: mark lot=0x0908001F397A8970 manager=True checkins=2 born=no'] },
  '^ts3fixes: cloudedresort: daily skipped lot=0x[0-9A-F]{16} missed=1 \\(lot out\\)': { match: ['ts3fixes: cloudedresort: daily skipped lot=0x0908001F397A8970 missed=1 (lot out)'], noMatch: ['ts3fixes: cloudedresort: daily skipped lot=0x0908001F397A8970 missed=2 (lot out)'] },
  '^ts3fixes: cloudedresort: own lot=0x[0-9A-F]{16} fact=keep skip=False mark yes 0 kept 1$': { match: ['ts3fixes: cloudedresort: own lot=0x0908001F397A8970 fact=keep skip=False mark yes 0 kept 1'], noMatch: ['ts3fixes: cloudedresort: own lot=0x0908001F397A8970 fact=born skip=True mark yes 1 kept 0'] },
  '^ts3fixes: cloudedresort: catch-up lot=0x[0-9A-F]{16} missed=1 closed=False rating-before=\\S+ rating=\\S+ same=': RCASES['^ts3fixes: cloudedresort: catch-up lot=0x[0-9A-F]{16} missed=1 closed=False rating-before=\\S+ rating=\\S+ same='],
  '^ts3fixes: cloudedborn: venue-type mark lot=0x[0-9A-F]{16} .*equal=yes': { match: ['ts3fixes: cloudedborn: venue-type mark lot=0x7D6F001A00D62480 type=kCommercialUndefined equal=yes'], noMatch: ['ts3fixes: cloudedborn: venue-type mark lot=0x7D6F001A00D62480 type=kCommercialUndefined equal=no'] },
  '^ts3fixes: cloudedresort: .* threw': { match: ['ts3fixes: cloudedresort: own threw NullReferenceException'], noMatch: ['ts3fixes: cloudedresort: own lot=0x1 fact=keep'] },
  'cloudedresort: catch-up .* threw': { match: ['ts3fixes: cloudedresort: catch-up lot=0x1 threw X'], noMatch: ['ts3fixes: cloudedresort: catch-up lot=0x1 missed=1'] },
};
for (const [k, v] of Object.entries(NEWC)) rcs[k] = v;
for (const k of Object.keys(rcs)) if (rcs[k] === null) { console.error('no regexCase for', k); process.exit(1); }
wr(path.join(QD, 'clouded-venues-resort-1211.json'), { note: '[' + FX + '] docs/415 cloud venues + resorts (feature/cloud-venues-resort-1211), correctness only, independent jobs (a FAIL does not stop the rest). Set clouded-cost-1208y asi/ini/agent + ts3fixes.package.' + FX + '. 3 jobs: IP resort DoUpdate skip + one catch-up, IP household-owned resort stays loaded, SV venue types equal (regression). NOT STARTED.',
  independentJobs: true, rewind: 'auto', stopQueueOnFail: false, agentPackage: 'game-copy/ts3agent.package.' + SET, regexCases: rcs, jobs });
