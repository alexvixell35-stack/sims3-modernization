// gen-fire-rounds.ts (docs/1055): writes the repros fire-clip-rounds and fire-clip-rounds-2 (tools/harness/repros.json) and the queue Self-check: `--check` runs the offline self-test cases.
// tools/harness/queues/v036-fireclip-rounds-1220.json. Test tooling only. Run again after changing PIN; it rewrites those three files.
//   node tools/harness/gen-fire-rounds.ts           regenerate
//   node tools/harness/gen-fire-rounds.ts --check   selftest of the generator (no writes)
// REPIN THE BUILD HERE, in PIN (the one place): set = the builds.json suffix of the asi / ini / ts3fixes / ts3agent set,
// version = the regex body of the asi version line (ts3native <version> ...), versionOk / versionBad = its regexCases samples.
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

export const PIN = {
  // REPIN THESE TWO: set = asi / ini / ts3fixes suffix, agentSet = ts3agent suffix. They must be a build with the fireclip-stuck counters (flee / ring / stay, 7980-7982)
  // and an agent with start_room_fire fire_pos (StoryHandlers.cs); the pin-guard steps of repro() fail the job in minute 1 otherwise.
  // version: the asi of v036rc5d is the rc5c native build, unchanged, and still reports 0.36.372-v036rc4 (checked in the asi bytes); the version line alone does not tell the sets apart.
  set: 'v036rc5d-steam167', agentSet: 'v036rc5d-steam167',
  version: '0[.]36[.]372-v036rc4', versionOk: 'ts3native 0.36.372-v036rc4 2026-12-19 12:00:00',
  versionBad: ['ts3native 0.36.350-v035rc1 2026-12-19 12:00:00', 'ts3native 0.36.372-v036rc4x 2026-12-19 12:00:00', 'ts3native 0.36.371-v036rc0 2026-12-19 12:00:00'],
  reason: 'v0.3.6 rc5d set v036rc5d-steam167 (docs/data/builds.json): ts3native.asi / ini, ts3fixes, ts3agent; clouding off, Born=0, kMoveFinishHh off',
};
export const ROUNDS_PER_JOB = 20, MAX_WATCH_S = 45;
const FIRE = { max: 10, radius: 6, force: true, pick: 'fits' };
const ROOM = { all: [{ path: 'room_full', equals: true }, { path: 'room_tiles', atMost: 10 }], everyS: 3, maxS: 24,
  hollow: 'the picked room is over 10 tiles or never burned in full (the 10-fire cap): no crowded way, nothing to test' };

// Round order ABBA: job 1 starts off,on,on,off; job 2 starts on,off,off,on (so a drift in the load does not favour one arm).
export const armOf = (job: 1 | 2, k: number): 'on' | 'off' => { const abba = ['off', 'on', 'on', 'off'][k % 4] as 'on' | 'off'; return job === 1 ? abba : abba === 'on' ? 'off' : 'on'; };

export function roundSteps(round: number, arm: 'on' | 'off') {
  const sw = arm === 'on', t = `r${round}`;
  return [
    { cmd: 'patches', args: { fireclip: sw, firecliphh: sw }, waitS: 1, note: `arm ${arm} ${t}` },
    { cmd: 'start_room_fire', args: { clear: true }, waitS: 3, note: `clear ${t}` },
    { cmd: 'start_room_fire', args: { ...FIRE, call: false, outside: true }, waitS: 1, note: `fire ${arm} ${t}: the smallest indoor room (2..10 tiles) lit, household by the mailbox; fire department called after the room is proven full` },
    { cmd: 'start_room_fire', args: { status: true }, waitS: 1, note: `room full ${t}`, until: { cmd: 'start_room_fire', args: { status: true }, ...ROOM } },
    { cmd: 'fire_watch', args: { round, arm, phase: 'start' }, waitS: 1, timeoutS: 60, note: `roster at start ${arm} ${t}` },
    { cmd: 'start_room_fire', args: { ...FIRE, call: true, doors: true }, waitS: 1, note: `fire department called ${t}`, optional: true },
    { cmd: 'set_speed', args: { speed: 'fast' }, waitS: 1, note: `fast ${t}` },
    { cmd: 'fire_watch', args: { round, arm, phase: 'watch', everyS: 2, maxS: MAX_WATCH_S, settleS: 6, detailsEvery: 3 }, waitS: 1, timeoutS: 200, note: `watch ${arm} ${t}` },
    { cmd: 'set_speed', args: { speed: 'normal' }, waitS: 2, note: `normal ${t}` },
    { cmd: 'start_room_fire', args: { status: true }, waitS: 1, note: `fires left ${t}`, optional: true },
  ];
}

export function repro(job: 1 | 2) {
  const guard = [
    { cmd: 'patches', args: {}, waitS: 1, mustMatch: '"fireclip_react_stay":', note: 'pin: ts3fixes counters 7980-7982 and an agent that maps them' },
    { cmd: 'start_room_fire', args: { status: true }, waitS: 1, mustMatch: '"fire_pos":', note: 'pin: agent with fire_pos' },
  ];
  const steps = [...guard, ...Array.from({ length: ROUNDS_PER_JOB }, (_, k) => roundSteps((job - 1) * ROUNDS_PER_JOB + k + 1, armOf(job, k))).flat()];
  return {
    id: job === 1 ? 'fire-clip-rounds' : 'fire-clip-rounds-2',
    bug: 'kFireClip / kFireClipHh on household Sims in a burning small room: does the react half (a Sim stuck in Fire!!! is moved on) act, is it safe (no on-only death, no longer stuck), does it help. Result rule: docs/1055 "Result rule", read by tools/harness/fire-round-report.ts.',
    fix: 'ts3fixes FireClip.cs: fireclip / firecliphh, docs/629, docs/1055',
    save: 'Baseline-BP (home lot with a room of 2..10 tiles)',
    note: `Fire-clip rounds proof (docs/1055), job ${job} of 2: rounds ${(job - 1) * ROUNDS_PER_JOB + 1}-${job * ROUNDS_PER_JOB}, ${ROUNDS_PER_JOB / 2} per arm in ABBA order, one load per job. Per round: arm (patches runtime toggle), fires cleared, the smallest indoor room (2..10 tiles, pick fits) lit with call:false, wait until room_full (hollow otherwise), fire_watch start (roster), fire department called, fast speed, fire_watch watch (every 2 s up to ${MAX_WATCH_S} s: fires, counters, per Sim interaction / routing / standing / alive, moodlets and queue every 3rd tick), normal speed. Reads only besides the arm toggle. Report: node tools/harness/fire-round-report.ts <job1>-repro.jsonl <job2>-repro.jsonl.`,
    expect: 'Verdict comes from fire-round-report.ts (INSUFFICIENT / HOLLOW / WORSE / HELPS / NOT WORSE), not from this job. The job itself passes when all rounds ran (stepsRequire fire_watch>=40) and the room was full every round.',
    steps,
    stepsRequire: 'fire_watch>=40',
    cleanup: [{ cmd: 'start_room_fire', args: { clear: true } }, { cmd: 'patches', args: { fireclip: true, firecliphh: true } }],
  };
}

export function queue(p = PIN) {
  const sfx = `.${p.set}`;
  const rx = {
    ver: `^ts3native ${p.version} `,
    fc: '^ts3fixes: settings on: (.*, )?kFireClip(, |$)', hh: '^ts3fixes: settings on: (.*, )?kFireClipHh(, |$)',
  };
  const job = (n: 1 | 2) => ({
    id: `v036-fireclip-rounds-${n}`,
    note: `[est 25 min game time, needs a quiet machine for nothing: not a timing run] fire-clip rounds proof job ${n} of 2 (docs/1055): ${ROUNDS_PER_JOB} rounds, ${ROUNDS_PER_JOB / 2} per arm, ABBA, per-Sim fire watch. Pass = all rounds ran with the room full; the verdict is fire-round-report.ts over both jobs. Room over 10 tiles or never full = HOLLOW (rerun). Nothing is saved.`,
    asi: `game-copy/ts3native.asi${sfx}`, iniBase: `game-copy/ts3native.ini${sfx}`, fixesPackage: `game-copy/ts3fixes.package${sfx}`,
    pinReason: p.reason, releaseDefaults: true, noiseCheck: false, gameArgs: ['-disablestoryprogression'], scriptErrorsMax: 0, save: 'Baseline-BP',
    run: { profile: { minutes: 33, seed: 12345, noSamplers: true, noProf: true, repro: n === 1 ? 'fire-clip-rounds' : 'fire-clip-rounds-2', fixesReport: 'fireclip', fixesRequire: 'fireclip_errors<1' } },
    timeoutMin: 45,
    logRequire: { [rx.ver]: 1, [rx.fc]: 1, [rx.hh]: 1 },
    logForbid: { '^FAIL\\b': 0, '^ts3fixes: settings on: .*kClouded': 0, '^ts3fixes: settings on: .*kMoveFinishHh(, |$)': 0, '^ts3fixes: settings on: .*kSaveStackMap': 0 },
    regexCases: {
      [rx.ver]: { match: [p.versionOk], noMatch: p.versionBad },
      '^FAIL\\b': { match: ['FAIL uaf check: ring (err 8)'], noMatch: ['FAILED to open x', 'SKIP uaf check: x'] },
      '^ts3fixes: settings on: .*kClouded': { match: ['ts3fixes: settings on: kAgeUpAbort, kCloudedBorn, kZzz'], noMatch: ['ts3fixes: settings on: kAgeUpAbort, kZzz', 'ts3fixes: settings off: kCloudedBorn'] },
      '^ts3fixes: settings on: .*kMoveFinishHh(, |$)': { match: ['ts3fixes: settings on: kA, kMoveFinishHh, kZ', 'ts3fixes: settings on: kMoveFinishHh'], noMatch: ['ts3fixes: settings on: kMoveFinish, kZ', 'ts3fixes: settings off: kMoveFinishHh'] },
      '^ts3fixes: settings on: .*kSaveStackMap': { match: ['ts3fixes: settings on: kA, kSaveStackMap'], noMatch: ['ts3fixes: settings on: kA, kSaveStackDump'] },
      [rx.fc]: { match: ['ts3fixes: settings on: kAgeUpAbort, kFireClip, kZzz', 'ts3fixes: settings on: kFireClip'], noMatch: ['ts3fixes: settings on: kFireClipHh, kZzz', 'ts3fixes: settings off: kFireClip'] },
      [rx.hh]: { match: ['ts3fixes: settings on: kAgeUpAbort, kFireClipHh, kZzz', 'ts3fixes: settings on: kFireClipHh'], noMatch: ['ts3fixes: settings on: kFireClip, kZzz', 'ts3fixes: settings off: kFireClipHh'] },
    },
  });
  return {
    note: `v0.3.6 fire-clip rounds proof (docs/1055, 2026-12-20), pin ${p.set}: two jobs, each its own load of Baseline-BP, 20 rounds (10 off, 10 on, ABBA) with a per-Sim fire watch. Tests only. kFireClip / kFireClipHh ship ON; the arms are the runtime toggle, the only difference between them. Read the result with: node tools/harness/fire-round-report.ts <probe-out>/<job1>-repro.jsonl <job2>-repro.jsonl. Repin: PIN set + agentSet in tools/harness/gen-fire-rounds.ts (then rerun it), or the asi / iniBase / fixesPackage fields of both jobs, the agentPackage field and the version regex plus its regexCases.`,
    independentJobs: true, gateBranch: 'bugfix/fireclip-react-proof-1220', agentPackage: `game-copy/ts3agent.package.${p.agentSet}`, edition: 'steam', rewind: 'off',
    jobs: [job(1), job(2)],
  };
}

const ROOT = resolve(import.meta.dirname, '..', '..');
if (process.argv[1]?.endsWith('gen-fire-rounds.ts')) {
  if (process.argv.includes('--check')) {
    const { strict: assert } = await import('node:assert');
    // mutant: ["ABBA order broken", "['off', 'on', 'on', 'off'][k % 4]", "['off', 'on', 'off', 'on'][k % 4]"]
    assert.deepEqual(Array.from({ length: 8 }, (_, k) => armOf(1, k)), ['off', 'on', 'on', 'off', 'off', 'on', 'on', 'off']);
    assert.deepEqual(Array.from({ length: 4 }, (_, k) => armOf(2, k)), ['on', 'off', 'off', 'on']);
    for (const j of [1, 2] as const) {
      const r = repro(j), arms = r.steps.filter(s => s.cmd === 'fire_watch' && s.args.phase === 'watch').map(s => (s.args as any).arm);
      assert.equal(arms.filter((a: string) => a === 'on').length, 10); assert.equal(arms.filter((a: string) => a === 'off').length, 10);
      assert.equal(r.steps.filter(s => s.cmd === 'fire_watch' && s.args.phase === 'start').length, 20);
      assert.ok(r.steps.filter(s => s.until).every(s => (s.until as any).maxS >= 15 && (s.until as any).hollow));
    }
    const q = queue();
    assert.ok(q.jobs.every(j => j.timeoutMin >= 35 && j.run.profile.minutes < j.timeoutMin && j.run.profile.minutes >= 30));
    for (const j of q.jobs) for (const [rx, c] of Object.entries(j.regexCases)) { const re = new RegExp(rx); assert.ok(c.match.every(m => re.test(m)) && c.noMatch.every(m => !re.test(m)), rx); }
    assert.ok(Object.keys(q.jobs[0].logRequire).every(k => k in q.jobs[0].regexCases));
    console.log('gen-fire-rounds check OK');
  } else {
    const rp = resolve(ROOT, 'tools/harness/repros.json'), all: any[] = JSON.parse(readFileSync(rp, 'utf8'));
    // the sweep-* block must stay last (interaction-sweep-report.ts withSweepBlock): our entries sit just before it
    const mine = [repro(1), repro(2)], rest = all.filter(x => !mine.some(m => m.id === x.id)), at = rest.findIndex(x => String(x.id).startsWith('sweep-'));
    all.splice(0, all.length, ...rest.slice(0, at < 0 ? rest.length : at), ...mine, ...(at < 0 ? [] : rest.slice(at)));
    writeFileSync(rp, JSON.stringify(all, null, 2).replace(/\n/g, '\r\n') + '\r\n'); // repros.json is CRLF
    writeFileSync(resolve(ROOT, 'tools/harness/queues/v036-fireclip-rounds-1220.json'), JSON.stringify(queue(), null, 2) + '\n');
    console.log('wrote repros fire-clip-rounds, fire-clip-rounds-2 and the queue');
  }
}
