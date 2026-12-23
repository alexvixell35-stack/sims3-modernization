// Slot spool (docs/906, docs/901 §4.6): agents drop job files into a spool; one runner packs compatible jobs into one game
// load, so N small repro jobs pay one load, one settle and one quit instead of N, and agents stop queueing on game.lock.
//   node tools/harness/spool.ts plan [--dry-run]           packing plan of the jobs now in the spool (nothing moves)
//   node tools/harness/spool.ts take --run sNNNN           pick the next load, move its jobs to spool/taken/sNNNN/, write
//                                                          plan.json there, print the load settings as shell assignments
//   node tools/harness/spool.ts drive <plan.json>          in the live game: every job's firings in turn, one result dir each
//                                                          exit 5 = the game hung and repros are left: end the game, load again, drive again
//   node tools/harness/spool.ts close <plan.json>          after a failed restart: keeps what the loads before it found
//   node tools/harness/spool.ts finish <plan.json> [--void <reason>]  verdict per job, its .done marker, the load timings
//   node tools/harness/spool.ts --self-check
// The runner around it is tools/harness/spool-run.sh (game.lock, Bin pair check, install, phasesoakr load, restore).
// Job file (spool/<id>.job.json; format in docs/906 §2): {id, repros | steps, save?, world? (either one: the job's, a repro's
// save is ignored; neither: the repros' save, which must exist in the game's Saves folder), arms?, earlyfix?, minutes,
// verdict?, resultDir?, done?, repo?, fixes?, agent?, native?}.
// verdict: {rule?, must?, mustNot?} are matched against the firings' agent output; mustLog? / mustNotLog? against the load's
// ts3native-full.log (lines ts3fixes writes only to the log, e.g. 'readwalk: readlane stepped off:'; rlr1210on FAILed a
// must on such a line because must reads the agent output). No log while mustLog / mustNotLog are set: VOID.
// Packing rules: same save (or a job with save "any" joins any load), same world for "any" loads, same fixes / agent / native
// packages, no earlyfix conflict (a switch on in one job and :false in another), no switch shared between one job's arms and
// another job's arms or earlyfix, repros of different jobs not in the same place (repro.ts run-many rule: numeric areas at least
// 150 m apart; a named area, e.g. "services", clashes with the same name) and no shared Sims, total minutes within --max-min.
// Jobs run one after another inside the load (the agent mailbox takes one command at a time); a job with two arms A,B fires
// A,B,B,A (repro-loop.ts ABBA order) and REPEAT times that cycle.
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, renameSync, rmSync, statSync, writeFileSync, appendFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';

const ROOT = resolve(import.meta.dirname, '..', '..');
const RUNS = process.env.TS3_RUNS ?? join(homedir(), 'dev', 'ts3-runs');
const SPOOL = process.env.SPOOL_DIR ?? join(RUNS, 'spool');
const DEF = {
  world: 'Sunset Valley.world',
  native: process.env.SPOOL_NATIVE ?? join(RUNS, 'native', 'ci-47036744316'),
  fixes: process.env.SPOOL_FIXES ?? join(RUNS, 'pkg', 'ts3fixes.reach-1204d.package'),
  agent: process.env.SPOOL_AGENT ?? join(RUNS, 'pkg', 'ts3agent.reach-1204d.package'),
};
const ANY = 'any';
// the game's Saves folder (read only: an existence check, nothing is written there)
const SAVES = process.env.TS3_SAVES ?? join(homedir(), 'Documents', 'The Sims 3 Collection', 'game', 'prefix', 'drive_c', 'users', 'Public', 'Documents', 'Electronic Arts', 'The Sims 3', 'Saves');
let saveExists = (save: string) => existsSync(join(SAVES, `${save}.sims3`));
// commands the harness runs itself (repro.ts), never sent to the agent
const HARNESS_CMDS = new Set(['delete_scratch']);
// The agent build's command table: the package's ts3agent DLL keeps every Dispatcher.Register name as a .NET user string
// (#US heap: length byte 2n+1, UTF-16LE, a final 0/1 byte), so an exact match there means the build has the command; with
// no package, the job repo's source (Dispatcher.Register("name", ...)); null = neither readable, nothing is checked.
// (ungreeted-frontdoor called native_set, which that agent build did not have, and spent a firing on it.)
const cmdTables = new Map<string, ((cmd: string) => boolean) | null>();
let agentCmds = (agentPkg: string, repo: string): ((cmd: string) => boolean) | null => {
  const key = `${agentPkg}|${repo}`;
  if (cmdTables.has(key)) return cmdTables.get(key)!;
  let t: ((cmd: string) => boolean) | null = null;
  if (existsSync(agentPkg)) {
    const b = readFileSync(agentPkg);
    t = (cmd: string) => {
      const u = Buffer.from(cmd, 'utf16le');
      if (u.length + 1 > 127) return b.includes(u);
      const head = Buffer.concat([Buffer.from([u.length + 1]), u]);
      return b.includes(Buffer.concat([head, Buffer.from([0])])) || b.includes(Buffer.concat([head, Buffer.from([1])]));
    };
  } else {
    const src = join(repo, 'mods', 'ts3agent', 'src');
    if (existsSync(src)) {
      const names = new Set<string>();
      const walk = (d: string): void => {
        for (const e of readdirSync(d, { withFileTypes: true }))
          if (e.isDirectory()) walk(join(d, e.name));
          else if (e.name.endsWith('.cs')) for (const m of readFileSync(join(d, e.name), 'utf8').matchAll(/Dispatcher\.Register\(\s*"([^"]+)"/g)) names.add(m[1]);
      };
      walk(src);
      if (names.size) t = (cmd: string) => names.has(cmd);
    }
  }
  cmdTables.set(key, t);
  return t;
};
// every agent command a job sends: its steps (and their until polls), or its repros' steps, until polls and cleanup
const jobCmds = (steps: any[]): string[] => steps.flatMap((s: any) => [s?.cmd, s?.until?.cmd]).filter((c: any) => typeof c === 'string' && !HARNESS_CMDS.has(c));

type Arm = { name: string; set?: Record<string, boolean> };
type Verdict = { rule?: 'pass' | 'fix' | 'report'; must?: string[]; mustNot?: string[]; mustLog?: string[]; mustNotLog?: string[] };
type Job = {
  id: string; repros?: string[]; steps?: any[]; save?: string; world?: string; arms?: Arm[]; repeat?: number;
  earlyfix?: string[]; minutes: number; verdict?: Verdict; resultDir?: string; done?: string; repo?: string;
  fixes?: string; agent?: string; native?: string; file?: string; at?: number;
};
type Load = { save: string; world: string; fixes: string; agent: string; native: string; earlyfix: string[]; minutes: number; jobs: Job[] };

const home = (p: string) => p.replace(/^~(?=\/|$)/, homedir()).replace(/\$HOME|\$\{HOME\}/g, homedir());
const libCache = new Map<string, any[]>();
const lib = (repo: string): any[] => {
  if (!libCache.has(repo)) libCache.set(repo, JSON.parse(readFileSync(join(repo, 'tools', 'harness', 'repros.json'), 'utf8')));
  return libCache.get(repo)!;
};

// a job with its defaults filled in; throws on a bad job (the runner moves it to spool/bad/)
export function normalize(j: any, libOf: (repo: string) => any[] = lib): Job {
  const err = (m: string) => { throw new Error(`job ${j?.id ?? '?'}: ${m}`); };
  if (!j || typeof j.id !== 'string' || !/^[\w.-]+$/.test(j.id)) err('id missing or not [A-Za-z0-9_.-]');
  if (!!j.repros === !!j.steps) err('give exactly one of repros (repros.json ids) or steps (ts3agent steps)');
  if (!(j.minutes > 0)) err('minutes (the job\'s share of the load, all firings) missing');
  const repo = home(j.repo ?? ROOT);
  // a job that names its own save or world keeps it: a repro's save only fills in for a job that names neither
  // (s2851: a job with world Bridgeport / save any took its repros' Baseline-BP, missing on the Deck, and ran nothing)
  const own = j.save !== undefined || j.world !== undefined;
  let save = j.save ?? ANY;
  if (j.repros) {
    if (!Array.isArray(j.repros) || !j.repros.length) err('repros: a list of ids');
    for (const id of j.repros) {
      const e = libOf(repo).find(x => x.id === id);
      if (!e) err(`repro ${id} not in ${repo}/tools/harness/repros.json`);
      if (e.loop) err(`repro ${id} has a loop: run it solo (profile-world.ts --repro), repro.ts does not run loops`);
      const s = /pure check|^any world/.test(e.save ?? '') ? ANY : e.save === 'menu' ? err(`repro ${id} needs the main menu`) : e.save;
      if (own) continue;
      if (s !== ANY && save !== ANY && s !== save) err(`repro ${id} is on save ${s}, the job on ${save}`);
      if (s !== ANY) save = s;
    }
    if (save !== ANY && !own && !saveExists(save)) err(`repro save ${save}.sims3 is not in ${SAVES}: give the job its own save / world (e.g. save "any", world "Bridgeport.world") or install the save`);
  } else if (!Array.isArray(j.steps) || j.steps.some((s: any) => typeof s?.cmd !== 'string')) err('steps: [{cmd, args?, waitS?, optional?}]');
  const arms: Arm[] = j.arms?.length ? j.arms : [{ name: 'def' }];
  if (arms.length > 2) err('arms: at most two (A,B fire as ABBA)');
  for (const a of arms) if (!a.name || Object.values(a.set ?? {}).some(v => typeof v !== 'boolean')) err('arm: {name, set?: {switch: true|false}}');
  const rule = j.verdict?.rule ?? 'pass';
  if (!['pass', 'fix', 'report'].includes(rule)) err('verdict.rule: pass | fix | report');
  if (rule === 'fix' && arms.length !== 2) err('verdict.rule fix needs two arms (off first, on second)');
  for (const r of [...(j.verdict?.must ?? []), ...(j.verdict?.mustNot ?? []), ...(j.verdict?.mustLog ?? []), ...(j.verdict?.mustNotLog ?? [])]) new RegExp(r);
  const agentPkg = home(j.agent ?? DEF.agent), has = agentCmds(agentPkg, repo);
  if (has) {
    const used = j.repros ? j.repros.flatMap((id: string) => { const e = libOf(repo).find(x => x.id === id)!; return jobCmds([...(e.steps ?? []), ...(e.cleanup ?? [])]).map(c => [id, c]); })
      : jobCmds(j.steps).map(c => ['steps', c]);
    const missing = [...new Set(used.filter(([, c]) => !has(c)).map(([w, c]) => `${c} (${w})`))];
    if (missing.length) err(`agent ${basename(agentPkg)} has no command ${missing.join(', ')}: build the agent from the branch that adds it, or fix the step`);
  }
  const rd = home(j.resultDir ?? join(RUNS, 'spool-results', j.id));
  return {
    ...j, repo, save, arms, repeat: j.repeat ?? 1, earlyfix: j.earlyfix ?? [], verdict: { ...j.verdict, rule },
    world: j.world ?? DEF.world, fixes: home(j.fixes ?? DEF.fixes), agent: agentPkg, native: home(j.native ?? DEF.native),
    resultDir: rd, done: home(j.done ?? join(rd, `${j.id}.done`)),
  };
}

// firing order of one job: ABBA per cycle (repro-loop.ts arms convention), `repeat` cycles; one arm = `repeat` firings
export const firings = (j: Job): Arm[] => {
  const a = j.arms!, cyc = a.length === 2 ? [a[0], a[1], a[1], a[0]] : [a[0]];
  return Array.from({ length: j.repeat ?? 1 }, () => cyc).flat();
};

const simsOf = (e: any) => new Set<string>([...(e.watch?.sims ?? []), ...(e.steps ?? []).map((s: any) => s.args?.sim).filter(Boolean)]);
const efMap = (l: string[]) => new Map(l.map(x => [x.replace(/:false$/, ''), !x.endsWith(':false')]));
const armKeys = (j: Job) => new Set(j.arms!.flatMap(a => Object.keys(a.set ?? {})));

// why job b cannot share a load with job a ('' = it can)
export function clash(a: Job, b: Job, libOf: (repo: string) => any[] = lib): string {
  if (a.save !== ANY && b.save !== ANY && a.save !== b.save) return `save ${a.save} / ${b.save}`;
  if (a.save === ANY && b.save === ANY && a.world !== b.world) return `world ${a.world} / ${b.world}`;
  for (const k of ['fixes', 'agent', 'native'] as const) if (a[k] !== b[k]) return `${k} package differs`;
  const ea = efMap(a.earlyfix!), eb = efMap(b.earlyfix!);
  for (const [k, v] of ea) if (eb.has(k) && eb.get(k) !== v) return `earlyfix ${k} on in one, off in the other`;
  const ka = armKeys(a), kb = armKeys(b);
  for (const k of ka) if (kb.has(k) || eb.has(k)) return `switch ${k} is an arm switch of ${a.id} and set by ${b.id}`;
  for (const k of kb) if (ea.has(k)) return `switch ${k} is an arm switch of ${b.id} and set by ${a.id}`;
  const ra = (a.repros ?? []).map(id => libOf(a.repo!).find(e => e.id === id)), rb = (b.repros ?? []).map(id => libOf(b.repo!).find(e => e.id === id));
  for (const x of ra) for (const y of rb) {
    if (!x || !y) continue;
    const ax = x.area, ay = y.area;
    if (Array.isArray(ax) && Array.isArray(ay) && Math.hypot(ax[0] - ay[0], ax[1] - ay[1]) < 150) return `${x.id} and ${y.id} under 150 m apart`;
    if (typeof ax === 'string' && ax === ay) return `${x.id} and ${y.id} both in area ${ax}`;
    const sx = simsOf(x); for (const n of simsOf(y)) if (sx.has(n)) return `${x.id} and ${y.id} share Sim ${n}`;
  }
  return '';
}

// greedy, oldest first: the oldest job seeds the load, every later compatible job that fits the minutes joins; the rest wait
export function pack(jobs: Job[], maxMin: number, libOf: (repo: string) => any[] = lib): { loads: Load[]; why: Record<string, string> } {
  const left = [...jobs].sort((x, y) => (x.at ?? 0) - (y.at ?? 0)), loads: Load[] = [], why: Record<string, string> = {};
  while (left.length) {
    const seed = left.shift()!, ld: Job[] = [seed];
    let min = seed.minutes;
    for (let i = 0; i < left.length; i++) {
      const j = left[i];
      const c = ld.map(x => clash(x, j, libOf)).find(Boolean) || (min + j.minutes > maxMin ? `load full (${min}+${j.minutes} > ${maxMin} min)` : '');
      if (c) { why[j.id] ??= `not with ${seed.id}: ${c}`; continue; }
      ld.push(j); min += j.minutes; left.splice(i--, 1); delete why[j.id];
    }
    const s = ld.find(j => j.save !== ANY)?.save ?? ANY;
    loads.push({ save: s, world: seed.world!, fixes: seed.fixes!, agent: seed.agent!, native: seed.native!,
      earlyfix: [...new Set(ld.flatMap(j => j.earlyfix!))], minutes: min, jobs: ld });
  }
  return { loads, why };
}

// verdict of one job from its firings: [{arm, pass, out}]; log: the load's ts3native-full.log (mustLog / mustNotLog)
export function judge(j: Job, fired: { arm: string; pass: boolean; out: string }[], log?: string): { verdict: string; reason: string } {
  if (!fired.length) return { verdict: 'VOID', reason: 'no firing ran' };
  const v = j.verdict!, all = fired.map(f => f.out).join('\n');
  if ((v.mustLog?.length || v.mustNotLog?.length) && log === undefined) return { verdict: 'VOID', reason: 'mustLog / mustNotLog set and no ts3native-full.log' };
  const miss = [...(v.must ?? []).filter(r => !new RegExp(r).test(all)), ...(v.mustLog ?? []).filter(r => !new RegExp(r, 'm').test(log!)).map(r => `log:${r}`)];
  const bad = [...(v.mustNot ?? []).filter(r => new RegExp(r).test(all)), ...(v.mustNotLog ?? []).filter(r => new RegExp(r, 'm').test(log!)).map(r => `log:${r}`)];
  const per = j.arms!.map(a => { const f = fired.filter(x => x.arm === a.name); return `${a.name} ${f.filter(x => x.pass).length}/${f.length} pass`; }).join(', ');
  if (fired.length < firings(j).length) return { verdict: 'VOID', reason: `${fired.length} of ${firings(j).length} firings ran (${per})` };
  // a repro firing that crashed before printing its verdict line ("<id>: <verdict> (expected: ...)") tested nothing:
  // VOID, never PASS under the report rule (s1540: ENOENT on probe-out/ before any game step was reported PASS)
  const unfinished = j.repros?.length ? fired.filter(f => /\$ node \S*repro\.ts run/.test(f.out) && !/\(expected: /.test(f.out)).length : 0;
  const lost = [...new Set([...all.matchAll(/^(HUNG|NOT RUN) (\S+?):/gm)].map(m => `${m[1].toLowerCase()} ${m[2]}`))].join(', ');
  if (unfinished) return { verdict: 'VOID', reason: `${unfinished} firing(s) ended before a repro verdict (${per})${lost ? `; ${lost}` : ''}` };
  if (miss.length || bad.length) return { verdict: 'FAIL', reason: `${per}; ${miss.length ? `missing /${miss.join('/, /')}/ ` : ''}${bad.length ? `found /${bad.join('/, /')}/` : ''}`.trim() };
  if (v.rule === 'report') return { verdict: 'PASS', reason: `report: ${per}${lost ? `; ${lost}` : ''}` };
  if (v.rule === 'fix') {
    if (lost) return { verdict: 'VOID', reason: `${per}; ${lost}` };
    const [off, on] = j.arms!.map(a => fired.filter(x => x.arm === a.name));
    return off.every(x => !x.pass) && on.every(x => x.pass) ? { verdict: 'PASS', reason: `fix shown: ${per}` } : { verdict: 'FAIL', reason: `fix not shown: ${per}` };
  }
  return fired.every(f => f.pass) ? { verdict: 'PASS', reason: per } : { verdict: 'FAIL', reason: `${per}${lost ? `; ${lost}` : ''}` };
}

function readSpool(): { jobs: Job[]; bad: [string, string][] } {
  const jobs: Job[] = [], bad: [string, string][] = [];
  if (!existsSync(SPOOL)) return { jobs, bad };
  for (const f of readdirSync(SPOOL).filter(f => f.endsWith('.job.json')).sort()) {
    const p = join(SPOOL, f);
    try { jobs.push({ ...normalize(JSON.parse(readFileSync(p, 'utf8'))), file: p, at: statSync(p).mtimeMs }); } catch (e) { bad.push([f, (e as Error).message]); }
  }
  return { jobs, bad };
}

const printPlan = (loads: Load[], why: Record<string, string>, bad: [string, string][]) => {
  loads.forEach((l, i) => {
    console.log(`load ${i + 1}${i ? ' (a later run)' : ' (next run)'}: save ${l.save}${l.save === ANY ? ` world ${l.world}` : ''}, ${l.jobs.length} job(s), ${l.minutes} min of jobs` +
      `, fixes ${basename(l.fixes)}, agent ${basename(l.agent)}, native ${basename(l.native)}${l.earlyfix.length ? `, earlyfix ${l.earlyfix.join(' ')}` : ''}`);
    for (const j of l.jobs) console.log(`  ${j.id}: ${j.repros ? `repros ${j.repros.join(',')}` : `${j.steps!.length} steps`}, firings ${firings(j).map(a => a.name).join(',')}, ${j.minutes} min, rule ${j.verdict!.rule} -> ${j.done}`);
  });
  for (const [id, w] of Object.entries(why)) console.log(`  (${id}: ${w})`);
  for (const [f, e] of bad) console.log(`bad job file ${f}: ${e}`);
  if (loads.length > 1) console.log(`packing saves ${loads.reduce((n, l) => n + l.jobs.length, 0) - loads.length} load(s) against one load per job`);
};

const sh = (s: string) => `'${s.replace(/'/g, `'\\''`)}'`;
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
const agent = async (cmd: string, args?: object): Promise<any> => {
  const q = new URLSearchParams({ cmd, timeout: '10000' }); if (args) q.set('args', JSON.stringify(args));
  try { return await (await fetch(`${process.env.TS3_PROBE_URL ?? 'http://127.0.0.1:47891'}/agent?${q}`, { signal: AbortSignal.timeout(30000) })).json(); } catch (e) { return { ok: false, error: String(e) }; }
};

// ---- a hang costs one repro, not the load ----
// A step that gets no reply is often only slow: the agent's task waits inside EA's code (an outfit switch, a route plan) while the game runs on
// (r22-q7: 4 repros lost in 4 s, the 5th worked; r22-w1: 18 lost in 10 s). So after a repro that failed the drive pings until the agent answers.
// No answer for HUNG_S seconds: the repro is noted as HUNG and never repeated, the place is kept in drive-state.json, and drive ends with 5:
// spool-run.sh ends the game, loads again and drives again, at most SPOOL_RESTARTS (2) times. A game that closed itself goes the same way.
const HUNG_S = +(process.env.SPOOL_HUNG_S ?? 90);
export type Progress = { job: number; firing: number; repro: number; out: string; pass: boolean; fired: any[]; hung: string[]; spentMs: number };
export const FRESH: Progress = { job: 0, firing: 0, repro: 0, out: '', pass: true, fired: [], hung: [], spentMs: 0 };

export async function answersAgain(ping: () => Promise<{ ok?: boolean }>, limitS: number, wait: (ms: number) => Promise<unknown>, now: () => number = Date.now): Promise<number> {
  const t0 = now();
  for (;;) {
    if ((await ping())?.ok) return (now() - t0) / 1000;
    if (now() - t0 >= limitS * 1000) return -1;
    await wait(2000);
  }
}

// One firing's repros from p.repro on. 'hung' = the game must be loaded again, p says where to go on.
export async function runRepros(repros: string[], p: Progress, run: (id: string) => { status: number | null; text: string }, answers: () => Promise<number>, tl: (m: string) => void, settle?: () => Promise<string>): Promise<'done' | 'hung'> {
  while (p.repro < repros.length) {
    const id = repros[p.repro];
    if (p.hung.includes(id)) { p.out += `NOT RUN ${id}: it hung the game in an earlier firing\n`; p.pass = false; p.repro++; continue; }
    const r = run(id);
    p.out += r.text; p.pass &&= r.status === 0; p.repro++;
    // a repro that left the game in buy, build or CAS mode would spoil every repro after it: back to live mode, else a restart
    const left = settle ? await settle() : '';
    if (left) { p.out += `${left}\n`; tl(`${id}: ${left}`); if (left.startsWith('HUNG')) { p.hung.push(id); return 'hung'; } }
    if (r.status === 0) continue;
    const s = await answers();
    if (s >= 0) { if (s > 2) { p.out += `the agent answered again after ${s.toFixed(0)} s\n`; tl(`${id}: the agent answered again after ${s.toFixed(0)} s, going on`); } continue; }
    p.out += `HUNG ${id}: no answer to a ping for ${HUNG_S} s after this repro\n`; p.hung.push(id);
    tl(`${id}: HUNG, no answer to a ping for ${HUNG_S} s`);
    return 'hung';
  }
  return 'done';
}

async function drive(planFile: string): Promise<number> {
  const plan = JSON.parse(readFileSync(planFile, 'utf8')) as Load & { run: string };
  const tl = (m: string) => { const l = `[${new Date().toISOString().slice(11, 19)}] ${m}`; console.log(l); appendFileSync(join(planFile, '..', 'drive.log'), l + '\n'); };
  const t = { driveStart: Date.now(), saveLoaded: 0, jobs: {} as Record<string, number> };
  const stateFile = join(planFile, '..', 'drive-state.json'), restarts = +(process.env.SPOOL_RESTARTS_LEFT ?? 0);
  const st: Progress = existsSync(stateFile) ? JSON.parse(readFileSync(stateFile, 'utf8')) : structuredClone(FRESH);
  if (st.hung.length) tl(`going on after a hang (${st.hung.join(', ')}): job ${st.job + 1}, firing ${st.firing + 1}, repro ${st.repro + 1}`);
  if (plan.save !== ANY) {
    // one save load for the whole pack (repro.ts run would load it once per repro)
    const r = spawnSync(process.execPath, [join(ROOT, 'tools', 'harness', 'cycle.ts'), '--save', `${plan.save}.sims3`], { encoding: 'utf8', timeout: 1200_000, windowsHide: true });
    tl(`save ${plan.save} load exit ${r.status}`);
    if (r.status !== 0) { tl('save load failed: every job VOID'); writeFileSync(join(planFile, '..', 'timing.json'), JSON.stringify(t)); return 0; }
    t.saveLoaded = Date.now();
  }
  for (const [jn, j] of plan.jobs.entries()) {
    if (jn < st.job) continue;
    mkdirSync(j.resultDir!, { recursive: true });
    const t0 = Date.now() - st.spentMs, fs = firings(j), cap = Math.max(120, Math.round(j.minutes * 60 / fs.length * 1.5)), fired = st.fired;
    for (const [n, arm] of fs.entries()) {
      if (n < st.firing) continue;
      if (Date.now() - t0 > j.minutes * 60_000 * 1.5) { tl(`${j.id}: over its minutes, firings stop`); break; }
      if (!(await agent('ping')).ok) { tl(`${j.id}: agent not answering, firings stop`); break; }
      let out = '', pass = true, end = 'done';
      const set = Object.entries(arm.set ?? {});
      if (j.repros) {
        end = await runRepros(j.repros, st, id => {
          const a = ['tools/harness/repro.ts', 'run', id, '--no-load', ...(set.length ? ['--set', set.map(([k, v]) => `${k}=${v}`).join(',')] : [])];
          const r = spawnSync(process.execPath, a, { cwd: j.repo, encoding: 'utf8', timeout: cap * 1000, windowsHide: true });
          return { status: r.status, text: `$ node ${a.join(' ')}\n${r.stdout ?? ''}${r.stderr ?? ''}exit ${r.status ?? 'timeout'}\n` };
        }, () => answersAgain(() => agent('ping'), HUNG_S, sleep), tl, async () => {
          const g = await agent('game_state'), sub = g.result?.sub_state;
          if (!g.ok || !g.result?.in_world || sub === 'LiveModeState') return '';
          await agent('enter_live_mode');
          const g2 = await agent('game_state');
          return g2.result?.sub_state === 'LiveModeState' ? `the repro left the game in ${sub}: back in live mode` : `HUNG: the repro left the game in ${sub} and live mode did not come back`;
        });
        const left = st.repro < j.repros.length || n + 1 < fs.length || jn + 1 < plan.jobs.length;
        if (end === 'hung' && restarts > 0 && left) {
          st.job = jn; st.firing = n; st.spentMs = Date.now() - t0;
          writeFileSync(stateFile, JSON.stringify(st));
          writeFileSync(join(j.resultDir!, `firing-${n + 1}-${arm.name}.txt`), st.out);
          return 5;
        }
        if (end === 'hung') { for (const id of j.repros.slice(st.repro)) st.out += `NOT RUN ${id}: the game hung and no restart is left\n`; if (left) tl(`${j.id}: no restart left, the rest is not run`); }
        out = st.out; pass = st.pass;
        st.repro = 0; st.out = ''; st.pass = true;
      } else {
        if (set.length) { const r = await agent('patches', Object.fromEntries(set)); out += `patches ${JSON.stringify(Object.fromEntries(set))}: ${r.ok ? 'ok' : 'ERROR ' + r.error}\n`; pass &&= !!r.ok; }
        for (const s of j.steps!) {
          const r = await agent(s.cmd, s.args);
          out += `step ${s.cmd} ${JSON.stringify(s.args ?? {})}: ${r.ok ? JSON.stringify(r.result) : 'ERROR ' + r.error}\n`;
          if (!r.ok && !s.optional) { pass = false; break; }
          if (s.waitS) await sleep(s.waitS * 1000);
        }
      }
      writeFileSync(join(j.resultDir!, `firing-${n + 1}-${arm.name}.txt`), out);
      fired.push({ arm: arm.name, pass, out });
      tl(`${j.id} firing ${n + 1}/${fs.length} arm ${arm.name}: ${pass ? 'pass' : 'fail'}`);
      if (end === 'hung') break;
    }
    writeFileSync(join(j.resultDir!, 'fired.json'), JSON.stringify(fired.map(f => ({ arm: f.arm, pass: f.pass }))));
    writeFileSync(join(j.resultDir!, 'fired-out.json'), JSON.stringify(fired));
    t.jobs[j.id] = (Date.now() - t0) / 60000;
    Object.assign(st, { job: jn + 1, firing: 0, repro: 0, out: '', pass: true, fired: [], spentMs: 0 });  // hung stays: another job may name the same repro
  }
  rmSync(stateFile, { force: true });
  writeFileSync(join(planFile, '..', 'timing.json'), JSON.stringify(t));
  return 0;
}

// after a failed restart: what the loads before it found is kept, the rest is NOT RUN
function close(planFile: string) {
  const plan = JSON.parse(readFileSync(planFile, 'utf8')) as Load, f = join(planFile, '..', 'drive-state.json');
  const st = JSON.parse(readFileSync(f, 'utf8')) as Progress, j = plan.jobs[st.job];
  for (const l of plan.jobs.slice(st.job + 1)) rmSync(join(l.resultDir!, 'fired-out.json'), { force: true });  // an older run's file is not this run's result
  if (j) {
    for (const id of j.repros!.slice(st.repro)) st.out += `NOT RUN ${id}: the load after the hang failed\n`;
    const arm = firings(j)[st.firing].name, fired = [...st.fired, { arm, pass: false, out: st.out }];
    writeFileSync(join(j.resultDir!, `firing-${st.firing + 1}-${arm}.txt`), st.out);
    writeFileSync(join(j.resultDir!, 'fired.json'), JSON.stringify(fired.map(x => ({ arm: x.arm, pass: x.pass }))));
    writeFileSync(join(j.resultDir!, 'fired-out.json'), JSON.stringify(fired));
  }
  rmSync(f, { force: true });
}

// Does this ts3native know every question this ts3fixes asks? ts3fixes asks through Route.GetOption2 with a value no option has: the
// top byte names the channel, the low bits the question. A ts3native that does not know a question hands it to the game, which may
// answer true. Every load from 12-19 to 12-22 ran that way: readyowndone asks JOBBUSY question 3, the test native knew 0 to 2, and
// each route plan waited 1000 frames for a "not busy" that never came (docs/2237).
// ASKS: a question added to a channel after its first release, the switch that asks it and the one that makes a wrong answer
// harmless. Add a row with every such question.
const ASKS = [{ name: 'JOBBUSY question 3', tunable: 'kReadyOwnDone', guard: 'kReadyOwnGuard', channel: 0x85, op: 3 }];
function nativeGaps(fixes: Buffer, asi: Buffer): string[] {
  const out: string[] = [], bin = asi.toString('latin1'), il = fixes.toString('latin1'), channels = new Set<number>();
  // the package's channels: IL ldc.i8 with a top byte 0x82-0x8F and 48 zero bits below
  for (const m of il.matchAll(/\x21\0{6}[^]([\x82-\x8f])/g)) channels.add(m[1].charCodeAt(0));
  // the native's: cmp r32 / eax with that top byte
  const cmp = (c: number) => `(?:\\x81[\\xf8-\\xff]|\\x3d)\\0\\0\\0\\x${c.toString(16)}`;
  if (!channels.size) out.push('no ts3native channel found in the package (compressed, or not a ts3fixes package)');
  for (const c of [...channels].sort()) if (!new RegExp(cmp(c)).test(bin)) out.push(`channel 0x${c.toString(16)} is unknown to the native`);
  const on = (t: string) => new RegExp(`<${t} value="True"`, 'i').test(il);
  for (const a of ASKS) {
    if (!on(a.tunable) || on(a.guard)) continue;
    // cmp r32, channel; jne; mov r32, [esp + n]; cmp r32, <highest question>; ja
    const m = new RegExp(cmp(a.channel) + '[^]{0,12}?\\x83[\\xf8-\\xff]([^])\\x0f\\x87').exec(bin), top = m ? m[1].charCodeAt(0) : -1;
    if (top < a.op) out.push(`${a.name} (${a.tunable}): ${m ? `the native knows 0 to ${top}` : 'not readable in the native'}`);
  }
  return out;
}

// The same fault seen from the log, whatever its cause: route plans that ran to their cap of 1000 frames (about 33 s at 30 frames/s).
function routeWaits(log?: string): string {
  const ms = [...(log ?? '').matchAll(/ufplan: kind \d+ (\d+) ms/g)].map(m => +m[1]), slow = ms.filter(x => x >= 30_000).length;
  return slow >= 5 && slow * 5 >= ms.length ? `ROUTES STUCK: ${slow} of ${ms.length} slow route plans took 30 s or more, results with a Sim on the way are doubtful` : '';
}

function finish(planFile: string, voidWhy?: string) {
  const dir = join(planFile, '..'), plan = JSON.parse(readFileSync(planFile, 'utf8')) as Load & { run: string };
  // timings from the runner (epoch seconds): start (phasesoakr launched), idle (live idle phase up), driveEnd, gone (game closed)
  const tm: Record<string, number> = {};
  if (existsSync(join(dir, 'times.txt'))) for (const l of readFileSync(join(dir, 'times.txt'), 'utf8').split('\n')) { const [k, v] = l.split(' '); if (k && v) tm[k] = +v; }
  // a save pack also pays its save load once (drive's cycle.ts), which every solo run would pay again
  const td = existsSync(join(dir, 'timing.json')) ? JSON.parse(readFileSync(join(dir, 'timing.json'), 'utf8')) : {};
  const saveLoad = td.saveLoaded ? (td.saveLoaded - td.driveStart) / 1000 : 0;
  const ov = tm.start && tm.idle && tm.driveEnd && tm.gone ? ((tm.idle - tm.start) + saveLoad + (tm.gone - tm.driveEnd)) / 60 : NaN;
  const n = plan.jobs.length, saved = Number.isFinite(ov) ? ov * (n - 1) : NaN;
  const lines: string[] = [];
  // the load's ts3native-full.log (spool-run.sh copies it into the phase dir named by phase-dir.txt) for mustLog / mustNotLog
  // one line per load: a restart after a hang adds one, and its log counts too
  const pd = [join(dir, 'phase-dirs.txt'), join(dir, 'phase-dir.txt')].find(f => existsSync(f)) ?? '', lfs = pd ? readFileSync(pd, 'utf8').split('\n').filter(Boolean).map(p => join(p.trim(), 'ts3native-full.log')).filter(f => existsSync(f)) : [];
  const fullLog = lfs.length ? lfs.map(f => readFileSync(f, 'utf8')).join('\n') : undefined, stuck = routeWaits(fullLog);
  for (const j of plan.jobs) {
    let r: { verdict: string; reason: string };
    const f = join(j.resultDir!, 'fired-out.json');
    if (voidWhy) r = { verdict: 'VOID', reason: voidWhy };
    else r = judge(j, existsSync(f) ? JSON.parse(readFileSync(f, 'utf8')) : [], fullLog);
    if (stuck) r.reason += `; ${stuck}`;
    mkdirSync(j.resultDir!, { recursive: true });
    const row = { id: j.id, run: plan.run, ...r, loadJobs: n, loadOverheadMin: +ov.toFixed(1), loadSavedMin: +saved.toFixed(1) };
    writeFileSync(join(j.resultDir!, 'verdict.json'), JSON.stringify(row, null, 1) + '\n');
    writeFileSync(j.done!, `${r.verdict} ${j.id} (${plan.run}): ${r.reason}\n`);
    lines.push(`${j.id}: ${r.verdict}: ${r.reason}`);
  }
  const sum = `${plan.run}: ${n} job(s) in one load; load+quit overhead ${ov.toFixed(1)} min; saved about ${saved.toFixed(1)} game minutes against ${n} solo runs\n${lines.join('\n')}\n`;
  writeFileSync(join(dir, 'summary.txt'), sum); process.stdout.write(sum);
}

async function selfCheck() {
  saveExists = (sv: string) => sv !== 'Gone';   // fixtures: every save but 'Gone' is installed
  const realCmds = agentCmds;
  agentCmds = () => (c: string) => c !== 'native_set';   // fixtures: the agent has every command but native_set
  const L: any[] = [
    { id: 'r1', save: 'Baseline-BP', area: [0, 0], steps: [{ cmd: 'x', args: { sim: 'Ann' } }] },
    { id: 'r2', save: 'Baseline-BP', area: [100, 0], steps: [] },
    { id: 'r3', save: 'Baseline-BP', area: [400, 0], steps: [{ cmd: 'x', args: { sim: 'Ann' } }] },
    { id: 'r4', save: 'Baseline-BP', area: [800, 0], steps: [] },
    { id: 'p1', save: 'any world (pure check)', steps: [] }, { id: 'p2', save: 'any world (pure check)', steps: [] },
    { id: 's1', save: 'Baseline-SV', steps: [] }, { id: 'n1', save: 'Baseline-BP', area: 'services', steps: [] },
    { id: 'n2', save: 'Baseline-BP', area: 'services', steps: [] }, { id: 'lp', save: 'Baseline-BP', loop: {} }, { id: 'g1', save: 'Gone', steps: [] },
    { id: 'nx', save: 'any world', steps: [{ cmd: 'ping' }, { cmd: 'native_set' }] }, { id: 'nc', save: 'any world', steps: [], cleanup: [{ cmd: 'native_set' }] },
  ];
  const lo = () => L, mk = (j: any, at: number) => ({ ...normalize({ minutes: 5, ...j }, lo), at });
  const ids = (l: Load) => l.jobs.map(j => j.id).join(',');
  let p = pack([mk({ id: 'a', repros: ['r1'] }, 1), mk({ id: 'b', repros: ['r2'] }, 2), mk({ id: 'c', repros: ['r4'] }, 3)], 25, lo);
  console.assert(ids(p.loads[0]) === 'a,c' && ids(p.loads[1]) === 'b' && /150 m/.test(p.why.b ?? ''), 'area rule', p);
  p = pack([mk({ id: 'a', repros: ['r1'] }, 1), mk({ id: 'b', repros: ['r3'] }, 2)], 25, lo);
  console.assert(p.loads.length === 2 && /share Sim Ann/.test(p.why.b), 'shared Sim rule');
  p = pack([mk({ id: 'a', repros: ['n1'] }, 1), mk({ id: 'b', repros: ['n2'] }, 2)], 25, lo);
  console.assert(p.loads.length === 2 && /area services/.test(p.why.b), 'named area rule');
  p = pack([mk({ id: 'a', repros: ['p1'] }, 1), mk({ id: 'b', repros: ['r1'] }, 2), mk({ id: 'c', repros: ['s1'] }, 3), mk({ id: 'd', repros: ['p2'] }, 4)], 25, lo);
  console.assert(ids(p.loads[0]) === 'a,b,d' && p.loads[0].save === 'Baseline-BP' && ids(p.loads[1]) === 'c', 'any-save joins, other save waits');
  p = pack([mk({ id: 'a', repros: ['p1'], minutes: 20 }, 1), mk({ id: 'b', repros: ['p2'], minutes: 10 }, 2)], 25, lo);
  console.assert(p.loads.length === 2 && /load full/.test(p.why.b), 'minutes cap');
  p = pack([mk({ id: 'a', repros: ['p1'], earlyfix: ['x'] }, 1), mk({ id: 'b', repros: ['p2'], earlyfix: ['x:false'] }, 2)], 25, lo);
  console.assert(p.loads.length === 2 && /earlyfix x/.test(p.why.b), 'earlyfix conflict');
  p = pack([mk({ id: 'a', repros: ['p1'], earlyfix: ['y'] }, 1), mk({ id: 'b', repros: ['p2'], arms: [{ name: 'off', set: { y: false } }, { name: 'on', set: { y: true } }] }, 2)], 25, lo);
  console.assert(p.loads.length === 2 && /switch y/.test(p.why.b), 'arm switch against earlyfix');
  p = pack([mk({ id: 'a', repros: ['p1'], fixes: '/x.package' }, 1), mk({ id: 'b', repros: ['p2'] }, 2)], 25, lo);
  console.assert(p.loads.length === 2 && /fixes package/.test(p.why.b), 'package rule');
  p = pack([mk({ id: 'b', repros: ['p2'] }, 9), mk({ id: 'a', repros: ['p1'], world: 'IslaParadiso.world' }, 1)], 25, lo);
  console.assert(p.loads[0].jobs[0].id === 'a' && p.loads.length === 2 && /world/.test(p.why.b), 'oldest seeds, any-loads keep their world');
  const ab = mk({ id: 'f', repros: ['p1'], repeat: 2, arms: [{ name: 'off', set: { z: false } }, { name: 'on', set: { z: true } }], verdict: { rule: 'fix' } }, 1);
  console.assert(firings(ab).map(a => a.name).join() === 'off,on,on,off,off,on,on,off', 'ABBA order');
  const F = (arm: string, pass: boolean, out = '') => ({ arm, pass, out });
  console.assert(judge(ab, [...Array(2)].flatMap(() => [F('off', false), F('on', true), F('on', true), F('off', false)])).verdict === 'PASS', 'fix rule pass');
  console.assert(judge(ab, [...Array(2)].flatMap(() => [F('off', true), F('on', true), F('on', true), F('off', false)])).verdict === 'FAIL', 'fix rule fail');
  console.assert(judge(ab, [F('off', false)]).verdict === 'VOID', 'short run is VOID');
  const one = mk({ id: 'g', repros: ['p1'], verdict: { must: ['verdict: FIXED'], mustNot: ['UNEXPECTED'] } }, 1);
  console.assert(judge(one, [F('def', true, 'x verdict: FIXED')]).verdict === 'PASS' && judge(one, [F('def', true, 'verdict: BROKEN')]).verdict === 'FAIL'
    && judge(one, [F('def', true, 'verdict: FIXED UNEXPECTED')]).verdict === 'FAIL' && judge(one, []).verdict === 'VOID', 'must / mustNot');
  const lg = mk({ id: 'l', repros: ['p1'], verdict: { rule: 'report', mustLog: ['^ts3fixes: readwalk: readlane stepped off:'], mustNotLog: ['readwalk: error'] } }, 1);
  console.assert(judge(lg, [F('def', true, 'readwalk: readlane stepped off: in the agent output only')]).verdict === 'VOID'
    && judge(lg, [F('def', true)], 'x\nts3fixes: readwalk: readlane stepped off: A\n').verdict === 'PASS'
    && judge(lg, [F('def', true, 'ts3fixes: readwalk: readlane stepped off: A')], 'x\n').verdict === 'FAIL'
    && judge(lg, [F('def', true)], 'ts3fixes: readwalk: readlane stepped off: A\nts3fixes: readwalk: error x\n').verdict === 'FAIL', 'mustLog / mustNotLog read the log only');
  const rj = { ...one, verdict: { rule: 'report' as const } }, rc = '$ node tools/harness/repro.ts run p1 --no-load\n';
  console.assert(judge(rj, [F('def', false, rc + 'Error: ENOENT\nexit 1')]).verdict === 'VOID'
    && judge(rj, [F('def', false, rc + 'p1: FAIL: 1 stuck (expected: y)\nexit 1')]).verdict === 'PASS', 'unfinished repro is VOID');
  const bad = (j: any) => { try { normalize({ minutes: 5, ...j }, lo); return false; } catch { return true; } };
  console.assert(bad({ id: 'h', repros: ['lp'] }) && bad({ id: 'h', repros: ['nope'] }) && bad({ id: 'h' }) && bad({ id: 'h', repros: ['p1'], steps: [] })
    && bad({ id: 'h b', repros: ['p1'] }) && bad({ id: 'h', repros: ['r1', 's1'] }) && bad({ id: 'h', repros: ['p1'], verdict: { rule: 'fix' } }) && bad({ id: 'h', repros: ['p1'], minutes: 0 }), 'bad jobs refused');
  console.assert(normalize({ id: 'w', repros: ['r1'], save: 'any', world: 'Bridgeport.world', minutes: 1 }, lo).save === ANY
    && normalize({ id: 'w', repros: ['r1'], world: 'Bridgeport.world', minutes: 1 }, lo).save === ANY
    && normalize({ id: 'w', repros: ['r1'], minutes: 1 }, lo).save === 'Baseline-BP', 'the job\'s own save / world wins over a repro save');
  console.assert(bad({ id: 'g', repros: ['g1'] }) && !bad({ id: 'g', repros: ['g1'], save: 'any' }), 'a missing repro save is refused');
  console.assert(normalize({ id: 'k', steps: [{ cmd: 'ping' }], minutes: 1, resultDir: '~/r' }, lo).done === join(homedir(), 'r', 'k.done'), 'default done marker');
  console.assert(bad({ id: 'c', steps: [{ cmd: 'ping' }, { cmd: 'native_set' }] }) && bad({ id: 'c', steps: [{ cmd: 'ping', until: { cmd: 'native_set' } }] })
    && bad({ id: 'c', repros: ['nx'], save: 'any' }) && bad({ id: 'c', repros: ['nc'], save: 'any' }) && !bad({ id: 'c', steps: [{ cmd: 'ping' }, { cmd: 'delete_scratch' }] }),
    'a step, until poll or cleanup command the agent build lacks is refused');
  agentCmds = () => null;
  console.assert(!bad({ id: 'c', steps: [{ cmd: 'native_set' }] }), 'no readable command table: nothing checked');
  agentCmds = realCmds;
  const tmp = join(tmpdir(), `spool-selfcheck-${process.pid}.package`);
  try {
    const us = (n: string) => Buffer.concat([Buffer.from([2 * n.length + 1]), Buffer.from(n, 'utf16le'), Buffer.from([0])]);
    writeFileSync(tmp, Buffer.concat([Buffer.from('DBPF'), us('ping'), us('strand_box_end')]));
    const t = agentCmds(tmp, ROOT)!;
    console.assert(t('ping') && t('strand_box_end') && !t('strand_box') && !t('native_set'), 'package user strings: exact names only');
  } catch { console.assert(false, 'package command table fixture'); }
  finally { try { rmSync(tmp); } catch { } }
  // a package and a native that do not match
  {
    const b = (s: string) => Buffer.from(s, 'latin1');
    const pkg = (on: string, guard = 'False') => b(`\x21\0\0\0\0\0\0\0\x85 <kReadyOwnDone value="${on}" /> <kReadyOwnGuard value="${guard}" />`);
    const asi = (top: string) => b(`\x81\xfb\0\0\0\x85\x75\x29\x8b\x4c\x24\x2c\x83\xf9${top}\x0f\x87`);
    console.assert(nativeGaps(pkg('True'), asi('\x03')).length === 0 && /knows 0 to 2/.test(nativeGaps(pkg('True'), asi('\x02')).join()), 'the question the native does not know is named');
    console.assert(!nativeGaps(pkg('False'), asi('\x02')).length && !nativeGaps(pkg('True', 'True'), asi('\x02')).length, 'switch off, or its guard on: nothing asked');
    console.assert(/channel 0x85/.test(nativeGaps(pkg('False'), b('MZ')).join()) && nativeGaps(b('DBPF'), asi('\x03')).length === 1, 'an unknown channel, an unreadable package');
    const l = (ms: number) => `ts3fixes: ufplan: kind 0 ${ms} ms why 4`;
    console.assert(/6 of 7/.test(routeWaits([l(300), ...Array(6).fill(l(42_000))].join('\n'))) && !routeWaits(Array(9).fill(l(900)).join('\n')) && !routeWaits(), 'stuck routes are seen in the log');
  }
  // hangs, with a fake game: which repros run, and where a second load goes on
  {
    let clock = 0;
    const wait = async (ms: number) => { clock += ms; }, now = () => clock;
    const answersAt = (s: number) => answersAgain(async () => ({ ok: clock >= s * 1000 }), 90, wait, now);
    console.assert(await answersAt(0) === 0 && await answersAt(12) === 12, 'a slow agent is waited for');
    clock = 0; console.assert(await answersAt(500) === -1 && clock === 90_000, 'no answer for 90 s = hung');
    const ran: string[] = [], say: string[] = [], p = structuredClone(FRESH), list = ['a', 'slow', 'b', 'hang', 'c', 'd'];
    let up = true, late = false;
    const run = (id: string) => { ran.push(id); if (id === 'hang') up = false; late = id === 'slow'; return { status: id === 'slow' || id === 'hang' ? 1 : 0, text: `$ node tools/harness/repro.ts run ${id} --no-load\n${id}: x (expected: y)\n` }; };
    const answers = async () => up ? (late ? 14 : 0) : -1;
    const first = await runRepros(list, p, run, answers, m => say.push(m));
    console.assert(first === 'hung' && ran.join() === 'a,slow,b,hang' && p.repro === 4 && p.hung.join() === 'hang', 'stops at the hang');
    up = true;
    const q = JSON.parse(JSON.stringify(p)) as Progress, second = await runRepros(list, q, run, answers, m => say.push(m));
    console.assert(second === 'done' && ran.join() === 'a,slow,b,hang,c,d' && !q.pass, 'the second load runs the rest, not the hung one');
    const hj = { ...one, repros: list, verdict: { rule: 'report' as const } };
    console.assert(/hung hang$/.test(judge(hj, [F('def', false, q.out)]).reason) && judge(hj, [F('def', false, q.out)]).verdict === 'PASS', 'the verdict names the hung repro');
    Object.assign(q, { repro: 0, out: '' });
    await runRepros(list, q, run, answers, () => {});
    console.assert(ran.filter(x => x === 'hang').length === 1 && /^NOT RUN hang:/m.test(q.out), 'not repeated in a later firing');
    console.assert(say.some(m => /slow: the agent answered again after 14 s/.test(m)), 'a slow answer is logged');
  }
  // the repo's own library loads and every repro there that a job could name has a save
  console.assert(lib(ROOT).length > 0, 'repros.json readable');
  console.log('spool self-check done');
}

const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, 'dry-run': { type: 'boolean' }, run: { type: 'string' }, 'max-min': { type: 'string', default: process.env.SPOOL_MAX_MIN ?? '25' }, void: { type: 'string' } } });
const maxMin = +values['max-min']!;
if (values['self-check']) await selfCheck();
else if (positionals[0] === 'plan') { const { jobs, bad } = readSpool(); const p = pack(jobs, maxMin); if (!jobs.length) console.log(`spool ${SPOOL}: no jobs`); printPlan(p.loads, p.why, bad); }
else if (positionals[0] === 'take') {
  if (!values.run || !/^[\w.-]+$/.test(values.run)) { console.error('take --run <name>'); process.exit(2); }
  const { jobs, bad } = readSpool();
  for (const [f, e] of bad) { mkdirSync(join(SPOOL, 'bad'), { recursive: true }); renameSync(join(SPOOL, f), join(SPOOL, 'bad', f)); writeFileSync(join(SPOOL, 'bad', f + '.why'), e + '\n'); console.error(`bad job ${f} -> spool/bad: ${e}`); }
  if (!jobs.length) { console.error('spool empty'); process.exit(4); }
  const { loads } = pack(jobs, maxMin), l = loads[0], dir = join(SPOOL, 'taken', values.run);
  mkdirSync(dir, { recursive: true });
  for (const j of l.jobs) { renameSync(j.file!, join(dir, basename(j.file!))); j.file = join(dir, basename(j.file!)); }
  writeFileSync(join(dir, 'plan.json'), JSON.stringify({ run: values.run, ...l }, null, 1));
  printPlan([l], {}, []);
  // shell assignments for spool-run.sh (eval)
  console.log(`#ENV PLAN=${sh(join(dir, 'plan.json'))} WORLD=${sh(l.save === ANY ? l.world : DEF.world)} NAT=${sh(l.native)} FIXP=${sh(l.fixes)} AGP=${sh(l.agent)} EF=${sh(l.earlyfix.join(' '))} JOBMIN=${Math.ceil(l.minutes)} SAVE=${sh(l.save)}`);
}
else if (positionals[0] === 'drive' && positionals[1]) process.exitCode = await drive(positionals[1]);
else if (positionals[0] === 'close' && positionals[1]) close(positionals[1]);
else if (positionals[0] === 'check-native' && positionals[2]) {
  const gaps = nativeGaps(readFileSync(positionals[1]), readFileSync(positionals[2]));
  console.log(gaps.length ? gaps.join('; ') : 'the native knows every question of the package');
  process.exitCode = gaps.length ? 1 : 0;
}
else if (positionals[0] === 'finish' && positionals[1]) finish(positionals[1], values.void);
else { console.error('usage: spool.ts plan [--dry-run] | take --run <name> | drive <plan.json> | finish <plan.json> [--void why] | check-native <ts3fixes.package> <ts3native.asi> | --self-check'); process.exit(2); }
