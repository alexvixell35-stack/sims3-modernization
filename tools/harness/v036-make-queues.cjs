// Writes the v0.3.6 release-candidate queues from their models (re-run after a rebuild with a new set/version).
//   node tools/harness/v036-make-queues.cjs <version e.g. 0.36.372-v036rc3> <set-tag e.g. v036rc3>
const fs = require('fs'); const Q = 'tools/harness/queues/';
const [ver, tag] = [process.argv[2] || '0.36.372-v036rc3', process.argv[3] || 'v036rc3'];
const vre = '^ts3native ' + ver.replace(/\./g, '[.]') + ' ';
const NOT = { m: ['ts3native ' + ver + ' 2026-12-19 12:00:00'], n: ['ts3native 0.36.350-v035rc1 2026-12-19 12:00:00', 'ts3native ' + ver + 'x 2026-12-19 12:00:00', 'ts3native 0.36.371-v036rc0 2026-12-19 12:00:00'] };
const offRe = { // Clouded / MoveFinishHh / savestackmap read-backs: nothing of them may be on
  '^ts3fixes: settings on: .*kClouded': { match: ['ts3fixes: settings on: kAgeUpAbort, kCloudedBorn, kZzz'], noMatch: ['ts3fixes: settings on: kAgeUpAbort, kZzz', 'ts3fixes: settings off: kCloudedBorn'] },
  '^ts3fixes: settings on: .*kMoveFinishHh(, |$)': { match: ['ts3fixes: settings on: kA, kMoveFinishHh, kZ', 'ts3fixes: settings on: kMoveFinishHh'], noMatch: ['ts3fixes: settings on: kMoveFinish, kZ', 'ts3fixes: settings off: kMoveFinishHh'] },
  '^ts3fixes: settings on: .*kSaveStackMap': { match: ['ts3fixes: settings on: kA, kSaveStackMap'], noMatch: ['ts3fixes: settings on: kA, kSaveStackDump'] },
  '^FAIL\\b': { match: ['FAIL uaf check: ring (err 8)'], noMatch: ['FAILED to open x', 'SKIP uaf check: x'] },
};
function pin(j, ed) {
  if (j.ourMods === false) return j; // mod removed on purpose: vanilla job, no pins or read-backs (queue.ts refuses them)
  const e = ed === 'ea' ? 'ea169' : 'steam167';
  Object.assign(j, { asi: `game-copy/ts3native.asi.${tag}-${e}`, iniBase: `game-copy/ts3native.ini.${tag}-${e}`, fixesPackage: `game-copy/ts3fixes.package.${tag}-${e}`,
    pinReason: `v0.3.6 release candidate, set ${tag}-${e} (release/0.3.6): ts3native.asi / ini, ts3fixes, ts3agent .${tag}-${e} (docs/data/builds.json), clouding off, Born=0, kMoveFinishHh off`, releaseDefaults: true });
  const lr = {}; for (const [k, v] of Object.entries(j.logRequire || {})) if (!/^\^(ts3native|release:)/.test(k)) lr[k] = v;
  j.logRequire = { [vre]: 1, ...lr };
  j.logForbid = { '^FAIL\\b': 0, '^ts3fixes: settings on: .*kClouded': 0, '^ts3fixes: settings on: .*kMoveFinishHh(, |$)': 0, '^ts3fixes: settings on: .*kSaveStackMap': 0 };
  const rc = {}; for (const [k, v] of Object.entries(j.regexCases || {})) if (!/^\^(ts3native|release:)/.test(k)) rc[k] = v;
  j.regexCases = { [vre]: { match: NOT.m, noMatch: NOT.n }, ...rc, ...offRe };
  j.scriptErrorsMax = 0; return j;
}
const load = f => JSON.parse(fs.readFileSync(Q + f, 'utf8'));
const find = (q, id) => { const j = q.jobs.find(x => x.id === id); if (!j) throw new Error('model job ' + id); return JSON.parse(JSON.stringify(j)); };
const head = (note, ed) => ({ note, stopQueueOnFail: true, gateBranch: 'release/0.3.6', agentPackage: `game-copy/ts3agent.package.${tag}-${ed === 'ea' ? 'ea169' : 'steam167'}`, edition: ed === 'ea' ? 'ea' : 'steam', rewind: 'off' });
const smoke = ed => { const j = find(load('v035-final3-smoke-1214-ea.json'), 'v035-final3-smoke-ea'); j.id = 'v036-smoke-' + ed; j.note = '[est 11 min] ' + j.note.replace(/^\[est 11 min\] /, '').replace('v0.3.5', 'v0.3.6') + ' Also: no kClouded*, kMoveFinishHh, kSaveStackMap in the settings-on line.'; delete j.gateBranch; return pin(j, ed); };
const hh = load('household-on-1215-ea.json'), rm = load('save-removal-all-1214-steam.json');
// Steam ~60 min: smoke 11, household stair landing 14 (highest risk: ~120 household twins act), NPC stall venue ~22, save make + remove-mod 16
const npc = (() => { const j = { id: 'v036-npcstall-venue-steam', note: '[est 22 min] npcstallend + npcloopexit on Baseline-BP: the active Sim visits the busy venue, goes home, time runs past 3 sim-hours; NPC (and household) stalls end, no script error, shipped switches read back. Pass: repro steps ok, 0 FAIL lines, 0 script errors, no kClouded in settings on, npcstallend: cut lines are logged by the shipped build. Does not exercise the household 12 h cut (no repro exists).', save: 'Baseline-BP', gameArgs: ['-disablestoryprogression'], noiseCheck: false, run: { profile: { minutes: 22, seed: 12345, noSamplers: true, noProf: true, repro: 'npcloopexit-venue' } }, timeoutMin: 35, logRequire: { '^ts3fixes: settings on: (.*, )?kNpcStallEnd(, |$)': 1 }, regexCases: { '^ts3fixes: settings on: (.*, )?kNpcStallEnd(, |$)': { match: ['ts3fixes: settings on: kA, kNpcStallEnd, kZ', 'ts3fixes: settings on: kNpcStallEnd'], noMatch: ['ts3fixes: settings on: kNpcStallEndHours', 'ts3fixes: settings off: kNpcStallEnd'] } } }; return j; })();
// showerpeeplan (ON in v0.3.6, rc3): Judy Bunch near-urgent bladder + shower; FAILs when ShpNote never logs the plan line
const spp = ed => { const j = JSON.parse(JSON.stringify(find(hh, 'hh-privacyshoo-household-ea')));
  j.id = 'v036-showerpeeplan-' + ed; j.note = '[est 6 min] showerpeeplan + showerpeeplanhh at the release defaults (Bunch house, Baseline-SV-Spring): Judy Bunch (household) Hygiene -50, Bladder -55, Take Shower on the tub. Pass: the settings-on line has kShowerPeePlan and kShowerPeePlanHh, and a "showerpeeplan: ... fills the bladder too" line appears; no such line = FAIL (plan never happened).';
  j.run.profile.minutes = 5; j.run.profile.repro = 'showerpeeplan-fill'; j.timeoutMin = 15;
  j.logRequire = { '^showerpeeplan: .*fills the bladder too': 1, '^ts3fixes: settings on: .*kShowerPeePlan(, |$)': 1, '^ts3fixes: settings on: .*kShowerPeePlanHh(, |$)': 1 };
  j.regexCases = {
    '^showerpeeplan: .*fills the bladder too': { match: ['showerpeeplan: Judy Bunch (household), bladder -55 (urgent in 20 sim-min), no toilet free: the shower in BathtubShowerModern fills the bladder too'], noMatch: ['showerpee: Judy Bunch (household), none: no usable toilet, takes a shower in BathtubShowerModern', 'showerpeeplan: Judy Bunch, would not fill the bladder'] },
    '^ts3fixes: settings on: .*kShowerPeePlan(, |$)': { match: ['ts3fixes: settings on: kA, kShowerPeePlan, kZ', 'ts3fixes: settings on: kShowerPeePlan'], noMatch: ['ts3fixes: settings on: kA, kShowerPeePlanHh, kZ', 'ts3fixes: settings off: kShowerPeePlan'] },
    '^ts3fixes: settings on: .*kShowerPeePlanHh(, |$)': { match: ['ts3fixes: settings on: kA, kShowerPeePlanHh', 'ts3fixes: settings on: kShowerPeePlanHh, kZ'], noMatch: ['ts3fixes: settings on: kA, kShowerPeePlan, kZ', 'ts3fixes: settings off: kShowerPeePlanHh'] } };
  return pin(j, ed); };
const steam = { ...head('v036-steam-0.3.6 (2026-12-19, written, not started): Steam 1.67 correctness for the v0.3.6 release candidate, ~60 min on Apex + bridge. Order: smoke, highest-risk household stair/lane job, NPC stall, save + remove-mod. A FAIL stops the queue.', 'steam'),
  jobs: [smoke('steam'), pin(find(hh, 'hh-stairwaitendhh-landing-ea'), 'steam'), pin(npc, 'steam'), pin(find(rm, 'srm3-make-fix-steam'), 'steam'), pin(find(rm, 'srm3-day-fix-removed-steam'), 'steam'), spp('steam')] };
steam.jobs[1].id = 'v036-hh-stairlanding-steam'; steam.jobs[1].timeoutMin = 25;
const ea = { ...head('v036-ea-0.3.6 (2026-12-19, written, not started): EA 1.69 correctness for Lenovo, ~30 min. Order: smoke, household stair job, household privacy-shoo job. A FAIL stops the queue.', 'ea'),
  jobs: [smoke('ea'), pin(find(hh, 'hh-stairwaitendhh-landing-ea'), 'ea'), pin(find(hh, 'hh-privacyshoo-household-ea'), 'ea'), spp('ea')] };
ea.jobs[1].id = 'v036-hh-stairlanding-ea'; ea.jobs[2].id = 'v036-hh-privacyshoo-ea';
const out = { ['v036-steam-' + tag + '-0306.json']: steam, ['v036-ea-' + tag + '-0306.json']: ea };
for (const [f, q] of Object.entries(out)) { for (const j of q.jobs) { if (j.save === undefined) j.save = j.save; } fs.writeFileSync(Q + f, JSON.stringify(q, null, 2) + '\n'); console.log(f, q.jobs.map(j => j.id).join(' ')); }
