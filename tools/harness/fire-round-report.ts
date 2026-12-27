// fire-round-report.ts (docs/1055): reads the <pre>-repro.jsonl of the fire-clip-rounds jobs (one file per job), applies the result rule
// written before any run (docs/1055 "Result rule") and prints per-arm numbers plus one verdict line. Reads only.
//   node tools/harness/fire-round-report.ts <jobA-repro.jsonl> [<jobB-repro.jsonl>] [--log ts3native.log]   (no args: self-check, offline cases + mutants)
// Stuck = standing in Fire!!! within NEAR_M of a fire (Fire!!! standing farther away also occurs in the off arm: reported, not stuck). HOLLOW = no stuck Sim and no react_would in any clean round (the case never arose); FAIL = it arose but flee + ring counters (stuck-fix build) rose in < 3 clean on rounds.
// Verdict order: INSUFFICIENT, HOLLOW, FAIL, WORSE, HELPS, else NOT WORSE (no benefit seen). "RemoveFire UNTESTED" is a separate flag.
// No significance claim: humans judge. Per-Sim repairs are not counted by the fix; a counter delta goes to a Sim only when exactly one
// household Sim was in Fire!!! or routing at that tick, else "shared".
import { readFileSync } from 'node:fs';

export const MIN_CLEAN = 15;
export const NEAR_M = 4; // stuck needs the Sim within NEAR_M of a fire: the stuck-fix build flees non-brave Sims at least 4 m (FleeMin lower bound)
const REMOVE = ['clip_room', 'clip_any', 'near_walks', 'normal_place', 'snaps'];
const sum = (a: number[]) => a.reduce((x, y) => x + y, 0);
const mean = (a: number[]) => (a.length ? sum(a) / a.length : 0);
const pct = (a: number[], p: number) => { if (!a.length) return 0; const s = [...a].sort((x, y) => x - y); return s[Math.min(s.length - 1, Math.ceil(p * s.length) - 1)]; };
const median = (a: number[]) => pct(a, 0.5);
const r1 = (x: number) => Math.round(x * 10) / 10;

export type Round = { job: string; round: number; arm: 'on' | 'off'; clean: boolean; why: string; deaths: string[]; dying: string[]; stuckS: number; fireAfterOutS: number; farS: number; haveD: boolean; movingTicks: number; out: number; capped: boolean; delta: Record<string, number>; repairsBySim: Record<string, number>; cause: Record<string, string> };

export function parseJob(job: string, jsonl: string): { rounds: Round[]; roster: string[] } {
  const rows = jsonl.split('\n').filter(Boolean).map(l => { try { return JSON.parse(l); } catch { return null; } }).filter(Boolean);
  const starts = new Map<number, any>(), watches = new Map<number, any>(), full = new Map<number, boolean>();
  for (const x of rows) {
    if (x.cmd === 'fire_watch' && x.r?.ok) (x.r.result.phase === 'start' ? starts : watches).set(x.r.result.round, x.r.result);
    const m = x.cmd === 'start_room_fire' && /^room full r(\d+)/.exec(x.note ?? '');
    if (m) full.set(Number(m[1]), !!x.r?.ok && x.r.result?.room_full === true && Number(x.r.result?.room_tiles) <= 10);
  }
  const nums = [...new Set([...starts.keys(), ...watches.keys()])].sort((a, b) => a - b);
  const first = nums.map(n => starts.get(n)).find(Boolean);
  const roster: string[] = first ? first.ticks[0].sims.map((s: any) => String(s.id)) : [];
  const lost = new Set<string>(), rounds: Round[] = [];
  for (const n of nums) {
    const st = starts.get(n), w = watches.get(n), arm = (st ?? w).arm as 'on' | 'off';
    const ticks: any[] = w?.ticks ?? [];
    const why: string[] = [];
    if (!st) why.push('no start tick');
    else for (const id of roster) { const s = st.ticks[0].sims.find((x: any) => String(x.id) === id); if (!s || !s.in || s.ghost) why.push(`roster Sim ${id} not alive at start`); }
    if (!full.get(n)) why.push('room_full not proven');
    if (ticks.length < 3) why.push(`${ticks.length} ticks`);
    const wasLost = roster.some(id => lost.has(id));
    if (wasLost) why.push('a Sim was lost in an earlier round');
    const dead: string[] = [], dying: string[] = [], cause: Record<string, string> = {};
    for (const id of roster) {
      let began = false, gone = false;
      for (const tk of ticks) {
        const s = tk.sims.find((x: any) => String(x.id) === id); if (!s) continue;
        if (s.b?.length) cause[id] = s.b.join('/');
        if (s.in && !s.sel && !began && (st?.ticks[0].sims.find((x: any) => String(x.id) === id)?.sel ?? true)) { began = true; dying.push(id); }
        if (s.ghost || !s.in) gone = true;
      }
      if (gone && !lost.has(id)) { dead.push(id); }
    }
    dead.forEach(id => lost.add(id));
    let stuck = 0, after = 0, moving = 0;
    const out = w?.outAt ?? null;
    ticks.forEach((tk, k) => {
      const gap = k + 1 < ticks.length ? ticks[k + 1].t - tk.t : k > 0 ? tk.t - ticks[k - 1].t : 0;
      for (const s of tk.sims) {
        if (!s.in || !/Fire!!!/.test(s.i ?? '')) continue;
        if (s.r) moving++;
        else if (s.st && typeof s.d === 'number' && s.d < NEAR_M) { stuck += gap; if (out !== null && tk.t >= out) after += gap; }
      }
    });
    let farS = 0;
    ticks.forEach((tk, k) => { const gap = k + 1 < ticks.length ? ticks[k + 1].t - tk.t : k > 0 ? tk.t - ticks[k - 1].t : 0; for (const s of tk.sims) if (s.in && /Fire!!!/.test(s.i ?? '') && !s.r && s.st && typeof s.d === 'number' && s.d >= NEAR_M) farS += gap; });
    const base = st?.ticks.find((t: any) => t.c)?.c, delta: Record<string, number> = {}, by: Record<string, number> = {};
    let prev = base;
    for (const tk of ticks) {
      if (!tk.c) continue;
      if (prev) {
        for (const k of Object.keys(tk.c)) delta[k] = (delta[k] ?? 0) + (tk.c[k] - (prev[k] ?? 0));
        const rep = tk.c.react_repaired - (prev.react_repaired ?? 0);
        if (rep > 0) { const act = tk.sims.filter((s: any) => s.in && (/Fire!!!/.test(s.i ?? '') || s.r)); const key = act.length === 1 ? String(act[0].id) : 'shared'; by[key] = (by[key] ?? 0) + rep; }
      }
      prev = tk.c;
    }
    const lastT = ticks.length ? ticks[ticks.length - 1].t : 0;
    rounds.push({ job, round: n, arm, clean: why.length === 0, why: why.join('; '), deaths: dead, dying, stuckS: stuck, fireAfterOutS: after, farS, haveD: ticks.some(tk => tk.sims.some((s: any) => typeof s.d === 'number')), movingTicks: moving, out: out ?? lastT, capped: out === null, delta, repairsBySim: by, cause });
  }
  return { rounds, roster };
}

export type Verdict = { verdict: string; flags: string[]; arms: Record<'on' | 'off', any> };
export function judge(all: Round[]): Verdict {
  const arms: any = {}, flags: string[] = [];
  for (const a of ['on', 'off'] as const) {
    const c = all.filter(r => r.arm === a && r.clean), st = c.map(r => r.stuckS), out = c.map(r => r.out);
    arms[a] = { rounds: all.filter(r => r.arm === a).length, clean: c.length, deaths: sum(all.filter(r => r.arm === a).map(r => r.deaths.length)), dying: sum(all.filter(r => r.arm === a).map(r => r.dying.length)),
      stuck: { total: r1(sum(st)), mean: r1(mean(st)), median: r1(median(st)), p90: r1(pct(st, 0.9)), max: r1(Math.max(0, ...st)) },
      out: { median: r1(median(out)), mean: r1(mean(out)), p90: r1(pct(out, 0.9)), capped: c.filter(r => r.capped).length },
      fireAfterOut: r1(sum(c.map(r => r.fireAfterOutS))), farStanding: r1(sum(c.map(r => r.farS))), flee: sum(c.map(r => r.delta.react_flee ?? 0)), ring: sum(c.map(r => r.delta.react_ring ?? 0)), stay: sum(c.map(r => r.delta.react_stay ?? 0)), moving: sum(c.map(r => r.movingTicks)),
      repairs: sum(c.map(r => r.delta.react_repaired ?? 0)), would: sum(c.map(r => r.delta.react_would ?? 0)), removeActs: sum(c.map(r => sum(REMOVE.map(k => r.delta[k] ?? 0)))) };
  }
  const on = arms.on, off = arms.off;
  const react = all.filter(r => r.arm === 'on' && r.clean && ((r.delta.react_flee ?? 0) + (r.delta.react_ring ?? 0)) > 0).length;
  if (on.stay > on.flee + on.ring) flags.push('stay not rare (stay > flee + ring)');
  if (on.removeActs <= 0) flags.push('RemoveFire UNTESTED');
  let verdict: string;
  const onDead = on.deaths + 0, offDead = off.deaths;
  if (all.length && !all.some(r => r.haveD)) verdict = 'HOLLOW (no Sim distance to a fire in any tick: the agent build lacks start_room_fire fire_pos, stuck cannot be measured)';
  else if (on.clean < MIN_CLEAN || off.clean < MIN_CLEAN) verdict = `INSUFFICIENT (clean on ${on.clean}, off ${off.clean}, need ${MIN_CLEAN} each): rerun`;
  else if (off.would <= 0 && on.would <= 0 && off.stuck.total <= 0 && on.stuck.total <= 0) verdict = 'HOLLOW (no Sim stuck in Fire!!! and no react_would in any clean round: the case never arose)';
  else if (react < 3) verdict = `FAIL (the case arose: stuck s on ${on.stuck.total} off ${off.stuck.total}, react_would on ${on.would} off ${off.would}, but flee + ring rose in ${react} clean on rounds, need 3: the fix did not act)`;
  else if (onDead > offDead) verdict = `WORSE (deaths on ${onDead} > off ${offDead})`;
  else if (on.stuck.mean > 1.2 * off.stuck.mean + 2) verdict = `WORSE (mean stuck s on ${on.stuck.mean} > 1.2 x off ${off.stuck.mean} + 2)`;
  else if (on.out.median > off.out.median + 4) verdict = `WORSE (median fire-out on ${on.out.median} > off ${off.out.median} + 4 s)`;
  else if ((on.stuck.mean <= 0.75 * off.stuck.mean && off.stuck.mean - on.stuck.mean >= 4) || (off.out.median - on.out.median >= 4 && on.out.p90 <= off.out.p90) || onDead < offDead) verdict = 'HELPS';
  else verdict = 'NOT WORSE (no benefit seen)';
  return { verdict, flags, arms };
}

export function render(jobs: { job: string; rounds: Round[]; roster: string[] }[], log?: string): string {
  const all = jobs.flatMap(j => j.rounds), v = judge(all), L: string[] = [];
  L.push(`fire-clip rounds report: ${jobs.map(j => `${j.job} (${j.rounds.length} rounds, roster ${j.roster.length})`).join(', ')}`);
  L.push(`VERDICT: ${v.verdict}${v.flags.length ? ' | ' + v.flags.join(' | ') : ''}`);
  for (const a of ['off', 'on'] as const) { const x = v.arms[a]; L.push(`${a}: rounds ${x.rounds} clean ${x.clean} deaths ${x.deaths} (dying began ${x.dying}) | stuck s total ${x.stuck.total} mean ${x.stuck.mean} median ${x.stuck.median} p90 ${x.stuck.p90} max ${x.stuck.max} | out s median ${x.out.median} mean ${x.out.mean} p90 ${x.out.p90} capped ${x.out.capped} | Fire!!! after out ${x.fireAfterOut} s, Fire!!! standing >= ${NEAR_M} m (not stuck) ${x.farStanding} s, flee ${x.flee} ring ${x.ring} stay ${x.stay}, moving ticks ${x.moving} | react_repaired ${x.repairs} react_would ${x.would} removeActs ${x.removeActs}`); }
  const notClean = all.filter(r => !r.clean);
  L.push(`not clean (${notClean.length}, listed, not hidden): ${notClean.map(r => `${r.job}#${r.round} ${r.arm}: ${r.why}`).join(' | ') || 'none'}`);
  for (const r of all.filter(r => r.deaths.length || r.dying.length)) {
    const ids = [...new Set([...r.deaths, ...r.dying])];
    L.push(`DEATH ${r.job}#${r.round} arm ${r.arm}: ${ids.map(id => `Sim ${id} ${r.deaths.includes(id) ? 'lost' : ''}${r.dying.includes(id) ? ' dying began' : ''} moodlets ${r.cause[id] ?? 'none seen'}`).join('; ')}`);
    if (log) for (const id of ids) { const lines = log.split('\n').filter(l => /Grim|death|died/i.test(l) && l.includes(id)).slice(0, 3); if (lines.length) L.push(`  log: ${lines.join(' || ')}`); }
  }
  const sh = all.filter(r => Object.keys(r.repairsBySim).length);
  L.push(`repairs by Sim (shared = more than one Sim active): ${sh.map(r => `${r.job}#${r.round} ${JSON.stringify(r.repairsBySim)}`).join(' | ') || 'none'}`);
  return L.join('\n');
}

// Positional files = every arg that is not a flag or the --log value. (The old test `i !== li + 1` dropped args[0] when there was no --log: li = -1.)
export const reportFiles = (args: string[]) => args.filter((a, i) => !a.startsWith('--') && !(i > 0 && args[i - 1] === '--log'));

if (process.argv[1]?.endsWith('fire-round-report.ts')) {
  const args = process.argv.slice(2), li = args.indexOf('--log'), log = li >= 0 ? readFileSync(args[li + 1], 'latin1') : undefined;
  const files = reportFiles(args);
  if (files.length) { console.log(render(files.map(f => ({ job: f.split(/[\\/]/).pop()!.replace(/-repro\.jsonl$/, ''), ...parseJob(f, readFileSync(f, 'utf8')) })).map(j => ({ ...j, rounds: j.rounds.map(r => ({ ...r, job: j.job })) })), log)); }
  else {
    const { strict: assert } = await import('node:assert');
    assert.deepEqual(reportFiles(['a.jsonl', 'b.jsonl']), ['a.jsonl', 'b.jsonl'], 'no --log: both jobs read');
    assert.deepEqual(reportFiles(['a.jsonl', '--log', 'x.log', 'b.jsonl']), ['a.jsonl', 'b.jsonl']);
    const sim = (id: string, o: any = {}) => ({ n: 'S' + id, id, in: true, sel: true, ghost: false, i: 'Idle', r: false, st: true, d: 1, ...o });
    const C = (o: any = {}) => ({ react_flee: 0, react_ring: 0, cases: 0, would: 0, near_walks: 0, normal_place: 0, clip_room: 0, clip_any: 0, snaps: 0, react_repaired: 0, react_would: 0, ...o });
    // one round as repro.jsonl rows: ticks = [{t, sims}], counters on the first and last tick
    const rows = (round: number, arm: string, o: { start?: any[]; ticks: any[]; out?: number | null; full?: boolean; c0?: any; c1?: any }) => [
      { cmd: 'start_room_fire', note: `room full r${round}`, r: { ok: true, result: { room_full: o.full ?? true, room_tiles: 8 } } },
      { cmd: 'fire_watch', r: { ok: true, result: { round, arm, phase: 'start', ticks: [{ t: 0, c: o.c0 ?? C(), sims: o.start ?? [sim('1'), sim('2')] }] } } },
      { cmd: 'fire_watch', r: { ok: true, result: { round, arm, phase: 'watch', outAt: o.out ?? 10, ticks: o.ticks.map((t, k) => ({ ...t, ...(k === o.ticks.length - 1 && o.c1 ? { c: o.c1 } : {}) })) } } }];
    const stuckTicks = (n: number, who = '1') => Array.from({ length: n }, (_, k) => ({ t: k * 2, sims: [sim(who, { i: 'Fire!!!' }), sim(who === '1' ? '2' : '1')] }));
    const job = (spec: { arm: string; stuck: number; out?: number; rep?: number; would?: number; rm?: number }[]) => parseJob('j', spec.flatMap((s, k) => rows(k + 1, s.arm, { ticks: stuckTicks(s.stuck + 3), out: s.out ?? 10, c0: C(), c1: C({ react_flee: s.rep ?? 0, react_repaired: s.rep ?? 0, react_would: s.would ?? 0, clip_room: s.rm ?? 0 }) }).map(x => JSON.stringify(x))).join('\n'));
    const mk = (n: number, on: any, off: any) => Array.from({ length: n }, (_, k) => (k % 2 ? { arm: 'on', ...on } : { arm: 'off', ...off }));
    const J = (spec: any[]) => judge(job(spec).rounds);
    // mutant: ["clean threshold dropped", "on.clean < MIN_CLEAN || off.clean < MIN_CLEAN", "false"]
    assert.match(J(mk(20, { stuck: 3, rep: 1, rm: 1 }, { stuck: 3, would: 1 })).verdict, /^INSUFFICIENT/, '10 clean each');
    const big = (on: any, off: any) => J(mk(34, on, off));
    // mutant: ["fix-not-acting is a FAIL", "verdict = `FAIL (the case arose", "verdict = `HOLLOW (the case arose"]
    assert.match(big({ stuck: 3, rep: 0, rm: 1 }, { stuck: 3, would: 1 }).verdict, /^FAIL \(the case arose.*flee \+ ring rose in 0/);
    // would 0 with stuck Sims in the off arm is NOT hollow (react_would counts only failed EA plans)
    assert.match(big({ stuck: 3, rep: 1, rm: 1 }, { stuck: 3, would: 0 }).verdict, /^NOT WORSE/);
    // mutant: ["never arose is HOLLOW", "off.would <= 0 && on.would <= 0 && off.stuck.total <= 0", "off.would <= 0 && on.would <= 0 && off.stuck.total <= 99999"]
    const calm = job(mk(34, { stuck: 0, rep: 0 }, { stuck: 0, would: 0 })); calm.rounds.forEach(r => { r.stuckS = 0; });
    assert.match(judge(calm.rounds).verdict, /^HOLLOW \(no Sim stuck/);
    // the case arose in the off arm only (stuck there, none on): not HOLLOW
    const offOnly = job(mk(34, { stuck: 3, rep: 1, rm: 1 }, { stuck: 3, would: 0 })); offOnly.rounds.filter(r => r.arm === 'on').forEach(r => { r.stuckS = 0; });
    assert.doesNotMatch(judge(offOnly.rounds).verdict, /^HOLLOW/);
    const nod = job(mk(34, { stuck: 3, rep: 1, rm: 1 }, { stuck: 3, would: 1 })); nod.rounds.forEach(r => (r.haveD = false)); assert.match(judge(nod.rounds).verdict, /^HOLLOW \(no Sim distance/);
    const same = big({ stuck: 3, rep: 1, rm: 1 }, { stuck: 3, would: 1 });
    assert.match(same.verdict, /^NOT WORSE/); assert.equal(same.flags.length, 0);
    assert.deepEqual(big({ stuck: 3, rep: 1 }, { stuck: 3, would: 1 }).flags, ['RemoveFire UNTESTED']);
    // mutant: ["stuck bound loosened", "1.2 * off.stuck.mean + 2", "9 * off.stuck.mean + 2"]
    assert.match(big({ stuck: 8, rep: 1, rm: 1 }, { stuck: 3, would: 1 }).verdict, /^WORSE \(mean stuck/);
    assert.match(big({ stuck: 1, rep: 1, rm: 1 }, { stuck: 8, would: 1 }).verdict, /^HELPS/);
    assert.match(big({ stuck: 3, rep: 1, rm: 1, out: 4 }, { stuck: 3, would: 1, out: 12 }).verdict, /^HELPS/);
    assert.match(big({ stuck: 3, rep: 1, rm: 1, out: 20 }, { stuck: 3, would: 1, out: 10 }).verdict, /^WORSE \(median fire-out/);
    // a death in the on arm only
    const dj = job(mk(34, { stuck: 3, rep: 1, rm: 1 }, { stuck: 3, would: 1 })), lastOn = dj.rounds.find(r => r.arm === 'on')!; lastOn.deaths = ['2'];
    assert.match(judge(dj.rounds).verdict, /^WORSE \(deaths/);
    // death parse: Sim 2 turns ghost in round 1, round 2 is then not clean
    const dead = parseJob('d', [...rows(1, 'on', { ticks: [{ t: 0, sims: [sim('1'), sim('2')] }, { t: 2, sims: [sim('1'), sim('2', { sel: false, b: ['On Fire'] })] }, { t: 4, sims: [sim('1'), sim('2', { in: false, ghost: true })] }] }), ...rows(2, 'off', { start: [sim('1'), sim('2', { in: false, ghost: true })], ticks: stuckTicks(4) })].map(x => JSON.stringify(x)).join('\n'));
    assert.deepEqual([dead.rounds[0].deaths, dead.rounds[0].dying, dead.rounds[0].cause['2'], dead.rounds[1].clean], [['2'], ['2'], 'On Fire', false]);
    assert.match(dead.rounds[1].why, /not alive at start/);
    // stuck seconds: standing + Fire!!! + not routing, real gaps; routing ticks are moving; after out counted
    const s = job([{ arm: 'on', stuck: 4, out: 2 }]).rounds[0];
    assert.deepEqual([s.stuckS, s.fireAfterOutS], [14, 12], "7 ticks at 2 s, last gap reused; 6 ticks from out at t 2");
    const mv = parseJob('m', rows(1, 'on', { ticks: [{ t: 0, sims: [sim('1', { i: 'Fire!!!', r: true }), sim('2')] }, { t: 2, sims: [sim('1', { i: 'Fire!!!', r: true }), sim('2')] }, { t: 4, sims: [sim('1'), sim('2')] }] }).map(x => JSON.stringify(x)).join('\n')).rounds[0];
    assert.deepEqual([mv.stuckS, mv.movingTicks], [0, 2]);
    const far = parseJob('x', rows(1, 'on', { ticks: [{ t: 0, sims: [sim('1', { i: 'Fire!!!', d: 9 }), sim('2')] }, { t: 2, sims: [sim('1', { i: 'Fire!!!', d: 9 }), sim('2')] }] }).map(x => JSON.stringify(x)).join('\n')).rounds[0];
    assert.deepEqual([far.stuckS, far.farS], [0, 4], 'Fire!!! standing 9 m from the fire is not stuck');
    // room not proven full: not clean; repair attribution: one active Sim = that Sim, two = shared
    assert.equal(parseJob('f', rows(1, 'on', { full: false, ticks: stuckTicks(4) }).map(x => JSON.stringify(x)).join('\n')).rounds[0].why, 'room_full not proven');
    const at = parseJob('a', rows(1, 'on', { ticks: [{ t: 0, sims: [sim('1'), sim('2')] }, { t: 2, c: C({ react_repaired: 1 }), sims: [sim('1', { i: 'Fire!!!' }), sim('2')] }, { t: 4, c: C({ react_repaired: 3 }), sims: [sim('1', { i: 'Fire!!!' }), sim('2', { r: true })] }, { t: 6, sims: [sim('1'), sim('2')] }] }).map(x => JSON.stringify(x)).join('\n')).rounds[0];
    assert.deepEqual(at.repairsBySim, { '1': 1, shared: 2 });
    assert.ok(render([{ job: 'a', ...job(mk(34, { stuck: 1, rep: 1, rm: 1 }, { stuck: 8, would: 1 })) }]).includes('VERDICT: HELPS'));
    console.log('fire-round-report selftest OK');
  }
}
