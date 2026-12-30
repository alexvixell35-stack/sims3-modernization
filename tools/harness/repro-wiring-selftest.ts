// repro.ts "until" wiring (delta, progress, sameMaxS, soft; audit rule 22): the pure rules are checked by repro-loop.ts --self-check, this
// runs the real repro.ts on one fixture entry per case. The same file is preloaded into that child (node --import, REPRO_WIRE=<case>):
// it answers fetch, gives a virtual clock (a sleep advances it at once), the fixture repros.json and a fake tasklist. No port is
// opened, no game process is looked at, and probe-out/repro-active.json (a live run's file) is not written.
// The save cases (save-written.ts) also run age-save.ts, new-save.ts, quit-cycle.ts and the reproStep of profile-world.ts; LINT names every
// script that sends save_game or load_save without that check.
// Not covered: the reload loop in sweepDeps (it needs a real rewind session).
//   node tools/harness/repro-wiring-selftest.ts --self-check
//   node tools/harness/run-mutants.ts tools/harness/repro.ts --check "node tools/harness/repro-wiring-selftest.ts --self-check"
// mutant: ["virtual clock stands still","{ now += ms; return setImmediate(f); }","{ return setImmediate(f); }"]
// mutant: ["soft flag lost","soft: c.soft, until","until"]
// mutant: ["agent signal never moves","n: c.sig?.(t()) ?? 0","n: 0"]
// mutant: ["host signals never move","c.tick?.(t()); ",""]
// mutant: ["case rules lost","everyS: 5, ...c.until","everyS: 5"]
import assert from 'node:assert/strict';
import cp from 'node:child_process';
import fs from 'node:fs';
import { stripTypeScriptTypes, syncBuiltinESMExports } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { menuReload } from './repro-loop.ts';
import { HOLLOW_LINE } from './verdict.ts';

// t = virtual seconds since the start. val: the polled value (undefined = no answer); sig: the agent signal; tick: host signals
// steps replaces the poll fixture, run = another script with its args; save: the answers while a save runs (no `result`: an older agent without save_result)
type SaveAns = { result?: object; dialog?: boolean; inProgress?: boolean };
type Case = { until?: any; steps?: any[]; run?: string[]; reply?: object; save?: (s: number, write: () => void) => SaveAns; soft?: boolean; hollow?: boolean; agent?: (cmd: string, query: string) => object | undefined; val?: (t: number) => number | undefined; ans?: (t: number) => unknown; sig?: (t: number) => number; tick?: (t: number) => void; log?: string; exit: number; out: RegExp; not?: RegExp };
const SIG = { cmd: 'sig', path: 'n', maxS: 60 }, DONE = [{ path: 'v', atLeast: 1 }];
const at = (s: number) => (t: number) => t >= s ? 1 : 0, quiet = (s: number) => (t: number) => t >= 40 && t < 140 ? undefined : at(s)(t);
const MET = (s: number) => new RegExp(`until met after ${s} s[^]*: PASS`);
const PAIR = 'take sim=A B lot=1\ntake sim=C lot=2\narrive sim=C lot=2\n';
const OWN = 'own lot=0x[0-9A-F]{16} fact=keep ', OWN_ANS = 'cloudedresort: own lot=0x08F30054A57E8950 fact=keep skip=False mark yes 0 kept 1';
const LM = { cmd: 'log_match', args: { match: '^take sim=(.+) lot=([0-9]+)$[^]*^arrive sim=\\1 lot=\\2$' }, all: [{ path: '', matches: '^log_match: arrive sim=C' }], maxS: 60 };
const add = (l: string) => () => fs.appendFileSync(join(process.env.TS3_BIN!, 'ts3native.log'), l);
const CASES: Record<string, Case> = {
  logPair: { until: LM, val: at(0), tick: add(PAIR), exit: 0, out: MET(0) },
  logOtherSim: { until: LM, val: at(0), tick: add('take sim=C lot=2\narrive sim=D lot=2\narrive sim=C lot=3\n'), exit: 1, out: /not met in 60 s: "log_match: none"/, not: /until met/ },
  logBeforeRun: { until: LM, val: at(0), log: PAIR, exit: 1, out: /not met in 60 s: "log_match: none"/, not: /until met/ },
  delta: { until: { all: [{ path: 'v', atLeast: 10, delta: true }], maxS: 600 }, val: t => 1000 + t / 10, exit: 0, out: MET(100) },
  stuck: { until: { all: DONE, maxS: 600, progress: SIG, hollow: 'no visit' }, val: at(400), exit: 1, out: /FAIL: hollow repro: no visit; poll until .*: no progress \(sig n\)/, not: /until met|not met in/ },
  stuckPlain: { until: { all: DONE, maxS: 600, progress: SIG }, val: at(400), exit: 1, out: /FAIL: poll until .*: no progress \(sig n\)/, not: /hollow/ },
  ownMoves: { until: { all: [{ path: 'v', atLeast: 20 }], maxS: 600, progress: SIG }, val: t => t / 10, exit: 0, out: MET(200) },
  sigMoves: { until: { all: DONE, maxS: 600, progress: SIG }, val: at(200), sig: t => t, exit: 0, out: MET(200) },
  nativeLog: { until: { all: DONE, maxS: 600, progress: { cmd: 'native_log', args: { match: '^recloud ' }, maxS: 60 } }, val: at(200), tick: t => fs.appendFileSync(join(process.env.TS3_BIN!, 'ts3native.log'), `recloud ${t}\n`), exit: 0, out: MET(200) },
  savesMark: { until: { all: DONE, maxS: 600, progress: { cmd: 'saves_mark', maxS: 60 } }, val: at(200), tick: () => fs.appendFileSync(join(process.env.TS3_USER!, 'Saves', 'A.sims3', 'w.nhd'), 'x'), exit: 0, out: MET(200) },
  silent: { until: { all: DONE, maxS: 600, progress: SIG }, val: quiet(190), exit: 0, out: MET(190) },
  silentSame: { until: { all: DONE, maxS: 600, sameMaxS: 60 }, val: quiet(190), exit: 0, out: MET(190) },
  badEntry: { until: { all: DONE, maxS: 600, progress: { cmd: 'sig' } }, val: at(50), exit: 1, out: /FAIL: harness: step 0: until\.progress needs/, not: /until met/ },
  longLimit: { until: { all: DONE, maxS: 900, progress: { ...SIG, maxS: 400 } }, val: at(50), exit: 0, out: MET(50) },
  soft: { until: { all: DONE, maxS: 600, progress: SIG }, soft: true, val: at(400), exit: 1, out: /SOFT FAIL step 0 poll: .*no progress[^]*step after [^]*soft failures \(1\)/, not: /until met/ },
  // ans: the poll answers a bare value as reflect_call does ({ok, result: <the method's string>}); path "" reads it, a key path reads undefined
  // (PR #3 c8208743745: resortstaff-smoke-ip polled path "result" and went hollow on a matching answer). Undefined (strKey) and null never match.
  strWhole: { until: { all: [{ path: '', matches: OWN }], maxS: 300, sameMaxS: 120, hollow: 'no resort' }, ans: () => OWN_ANS, exit: 0, out: MET(0) },
  strKey: { until: { all: [{ path: 'result', matches: OWN }], maxS: 300, sameMaxS: 120, hollow: 'no resort' }, ans: () => OWN_ANS, exit: 1, out: /FAIL: hollow repro: no resort; poll until .*: answer undefined unchanged for 12\d s \(sameMaxS 120\)/, not: /until met/ },
  strOther: { until: { all: [{ path: '', matches: OWN }], maxS: 300, sameMaxS: 120, hollow: 'no resort' }, ans: () => OWN_ANS.replace('fact=keep', 'fact=none'), exit: 1, out: /FAIL: hollow repro: no resort; .*unchanged for 12\d s/, not: /until met/ },
  strNull: { until: { all: [{ path: '', matches: OWN }], maxS: 300, sameMaxS: 120, hollow: 'no resort' }, ans: () => null, exit: 1, out: /FAIL: hollow repro: no resort; .*answer null unchanged/, not: /until met/ }, // the agent's Json writes a null return as null
};

const SAVE = { cmd: 'save_game', args: { name: 'Foo' } }, AFTER = { cmd: 'after' }, IDLE = { cmd: 'game_state', all: [{ path: 'save_in_progress', equals: false }], everyS: 2, maxS: 60 };
const WRITES = (s: number, write: () => void): SaveAns => { if (s >= 6) write(); return { result: { state: s < 6 ? 'saving' : 'ok' }, inProgress: s < 6 }; };
const NEVER = (): SaveAns => ({ result: { state: 'ok' } }), BLOCKED = (): SaveAns => ({ result: { state: 'saving' }, dialog: true, inProgress: true });
const LOAD = (file: string, x = {}) => ({ cmd: 'load_save', args: { file, reload: true }, ...x });
const TIME = (t: number) => Math.round(t), NOT = /FAIL: save not written: Foo was not written: the game ended the save; no save folder/;
Object.assign(CASES, {
  // the check's time comes off waitS: the step after it starts 30 s (not 30 s + the check) after the save
  saveOk: { steps: [{ ...SAVE, waitS: 30 }, AFTER], save: WRITES, sig: TIME, exit: 0, out: /save check Foo: written[^]*step after \{\}: \{"n":(29|3[0-3])\}[^]*: PASS/ },
  saveOldAgent: { steps: [SAVE, AFTER], save: (s, w) => ({ inProgress: WRITES(s, w).inProgress }), exit: 0, out: /save check Foo: written[^]*step after[^]*: PASS/ },
  saveOldAgentNever: { steps: [SAVE, AFTER], save: () => ({}), exit: 1, out: NOT, not: /step after/ },
  saveLostReply: { steps: [SAVE, AFTER], reply: { ok: false, error: 'no reply' }, save: WRITES, exit: 0, out: /save check Foo: written[^]*step after[^]*: PASS/ },
  saveNever: { steps: [SAVE, AFTER], save: NEVER, exit: 1, out: NOT, not: /step after/ },
  saveNeverUntil: { steps: [{ ...SAVE, optional: true, until: IDLE }, AFTER], save: NEVER, exit: 1, out: NOT, not: /step after|until met/ },
  saveAs: { steps: [{ cmd: 'save_game', args: { name: 'Foo', save_as: true } }, AFTER], save: NEVER, exit: 0, out: /step after[^]*: PASS/, not: /save check/ },
  saveSoft: { steps: [{ ...SAVE, soft: true }, AFTER], save: NEVER, exit: 1, out: /SOFT FAIL step 0 save_game: FAIL: save not written[^]*step after[^]*soft failures \(1\)/ },
  saveRefused: { steps: [{ ...SAVE, expectRefused: true }, AFTER], save: BLOCKED, exit: 0, out: /refused as expected[^]*step after[^]*: PASS/ },
  saveRefusedWritten: { steps: [{ ...SAVE, expectRefused: true }, AFTER], save: WRITES, exit: 1, out: /FAIL: save not written: Foo was written, but the step expects a refusal/, not: /step after/ },
  loadMissing: { steps: [LOAD('Gone.sims3', { soft: true, optional: true }), AFTER], exit: 1, out: /FAIL: step 0 load_save: no save Gone\.sims3/, not: /step load_save|step after/ },
  loadThere: { steps: [SAVE, LOAD('Foo.sims3'), AFTER], save: WRITES, exit: 0, out: /leaving to the main menu first[^]*step load_save \{"file":"Foo\.sims3"\}[^]*step after[^]*: PASS/ },
  loadInWorld: { steps: [SAVE, LOAD('Foo.sims3'), AFTER].map((s: any) => s.cmd === 'load_save' ? { ...s, args: { ...s.args, inWorld: true } } : s), save: WRITES, exit: 0, out: /step load_save \{"file":"Foo\.sims3","reload":true\}[^]*step after[^]*: PASS/, not: /leaving to the main menu/ },
  ageOk: { run: ['age-save.ts', '--days', '0', '--save', 'Foo'], save: WRITES, exit: 0, out: /^\S+ saved Foo$/m },
  ageNever: { run: ['age-save.ts', '--days', '0', '--save', 'Foo'], save: NEVER, exit: 0, out: /save Foo FAILED: Foo was not written/, not: / saved Foo/ },
  newOk: { run: ['new-save.ts', '--world', 'X.world', '--save', 'Foo'], save: WRITES, exit: 0, out: /created Foo\.sims3/ },
  newNever: { run: ['new-save.ts', '--world', 'X.world', '--save', 'Foo'], save: NEVER, exit: 1, out: /NOT OK: Foo was not written/, not: /created Foo/ },
  quitOk: { run: ['quit-cycle.ts', '--minutes', '0', '--save-name', 'Foo', '--exit-s', '3'], save: WRITES, exit: 1, out: / saved Foo[^]*quit_game/ }, // the fake game never exits
  quitNever: { run: ['quit-cycle.ts', '--minutes', '0', '--save-name', 'Foo', '--exit-s', '3'], save: NEVER, exit: 1, out: /FAIL: save_game Foo: Foo was not written/, not: /saved Foo|quit_game/ },
} satisfies Record<string, Case>);

// farFrom (fixes-require.ts farRetry): lot 1 is 100 m from the point, lot 2 is 100 m or 2000 m
const FAR_STEPS = [{ cmd: 'pick_lot', args: { role: 'community', minDistance: 1000 }, keep: { FAR: 'id' } }, { cmd: 'camera', args: { lot: 'lot:{{FAR}}' }, farFrom: { from: '0,0', m: 700 } }, { cmd: 'after', args: { at: '{{FAR}}' } }];
const farAgent = (x2: number) => (cmd: string, q: string) => cmd === 'pick_lot' ? { id: q.includes('1700') ? '2' : '1', role: 'community', distance: 1000 }
  : cmd === 'camera' ? { lot_centre: { x: /lot:2/.test(q) ? x2 : 100, z: 0 } } : undefined;
Object.assign(CASES, {
  farMissHit: { steps: FAR_STEPS, agent: farAgent(2000), hollow: false, exit: 0, out: /tried one more lot[^]*step after \{"at":"2"\}[^]*: PASS/ },
  farMissTwice: { steps: FAR_STEPS, agent: farAgent(100), hollow: true, exit: 1, out: /tried one more lot[^]*FAIL: hollow repro: camera lot is 100 m/, not: /step after|: PASS/ },
} satisfies Record<string, Case>);

// scripts that send the two commands without the check; save-matrix.ts has its own disk check, the others are open (docs/handoff/save-step-1213.md)
const UNCHECKED = ['repro-wiring-selftest.ts', 'save-matrix.ts', 'save-reload.ts', 'story-fuzzer.ts', 'tests-be.ts', 'travel-trip.ts'];
function lint(): void {
  const sends = (c: string) => new RegExp(`\\b(ag|agent)\\('${c}'`);
  for (const f of fs.readdirSync(import.meta.dirname).filter(n => n.endsWith('.ts') && !UNCHECKED.includes(n) && n !== 'save-written.ts')) {
    const src = fs.readFileSync(join(import.meta.dirname, f), 'utf8');
    assert.ok(!sends('save_game').test(src), `${f}: sends save_game without saveAndCheck (save-written.ts)`);
    const at = src.search(sends('load_save'));
    assert.ok(at < 0 || src.slice(0, at).includes('= direct ? \'\' : missingSave('), `${f}: sends load_save without missingSave (save-written.ts)`);
  }
}

// reflect_call answers the method's return value itself as `result` (loader Dispatcher.cs: ok["result"] = result; ReflectHandlers.cs
// Describe keeps a string as is), so an until on a method that returns a string reads it with path "" (the whole answer, repro.ts get).
// A key path walks into the string and reads undefined, which never matches: the wait goes hollow on a good answer (PR #3 c8208743745,
// resortstaff-smoke-ip). The return types come from the mods' C# (every overload of the name returns string); an unknown target is skipped.
export function stringOps(srcs: string[]): Set<string> {
  const types = new Map<string, Set<string>>();
  for (const t of srcs) for (const m of t.matchAll(/\bstatic\s+([\w.<>\[\], ]+?)\s+(\w+)\s*\(/g)) { const k = m[2]; if (!types.has(k)) types.set(k, new Set()); types.get(k)!.add(m[1].trim()); }
  return new Set([...types].filter(([, v]) => v.size === 1 && (v.has('string') || v.has('String'))).map(([k]) => k));
}
export function stringKeyPaths(repros: any[], ops: Set<string>): string[] {
  const out: string[] = [];
  const walk = (id: string, o: any): void => {
    if (!o || typeof o !== 'object') return;
    if (Array.isArray(o)) { o.forEach(x => walk(id, x)); return; }
    const u = o.until, target = String(u?.args?.path ?? '');
    if (u?.cmd === 'reflect_call' && !target.startsWith('@') && ops.has(target.split('.').pop()!)) {
      // failOn (a truthy value at a path, no text match) is not judged: a string method has no path for it that fails only on a bad answer
      const paths = [...(u.all ?? []).map((c: any) => c?.path), u.naOn?.path, u.retryOn?.path];
      for (const p of paths) if (typeof p === 'string' && p !== '') out.push(`${id}: ${target} ${JSON.stringify(u.args?.args ?? [])} path "${p}"`);
    }
    for (const v of Object.values(o)) walk(id, v);
  };
  for (const r of repros) walk(r.id, r);
  return out;
}
function stringPaths(): void {
  const ops = stringOps(['ts3fixes', 'ts3agent'].flatMap(m => (fs.readdirSync(join(import.meta.dirname, '..', '..', 'mods', m, 'src'), { recursive: true }) as string[])
    .filter(f => f.endsWith('.cs')).map(f => fs.readFileSync(join(import.meta.dirname, '..', '..', 'mods', m, 'src', f), 'utf8'))));
  assert.ok(ops.has('CloudedBornCheck'), 'stringOps: CloudedBornCheck (public static string) not found in mods/ts3fixes/src');
  assert.ok(!ops.has('OutfitWaitCheck'), 'stringOps: OutfitWaitCheck returns object');
  // the rule on a fixture: path "" passes, a key path (also naOn / retryOn) is named, another target or an @ root is not judged
  const fx = (p: string, extra = {}) => ({ id: 'fx', steps: [{ cmd: 'reflect_call', until: { cmd: 'reflect_call', args: { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: ['resort-own'] }, all: [{ path: p, matches: 'x' }], ...extra } }] });
  assert.deepEqual(stringKeyPaths([fx('')], ops), []);
  assert.deepEqual(stringKeyPaths([fx('result')], ops), ['fx: Ts3Fixes.Fixes.CloudedBornCheck ["resort-own"] path "result"']);
  assert.equal(stringKeyPaths([fx('', { naOn: { path: 'result', matches: 'x' } })], ops).length, 1);
  assert.equal(stringKeyPaths([fx('', { retryOn: { path: 'result', matches: 'x' } })], ops).length, 1);
  assert.deepEqual(stringKeyPaths([{ id: 'r', steps: [{ until: { cmd: 'reflect_call', args: { path: '@route.Replan' }, all: [{ path: 'result' }] } }] }], ops), []);
  assert.deepEqual(stringKeyPaths([{ id: 'o', steps: [{ until: { cmd: 'reflect_call', args: { path: 'Ts3Fixes.Fixes.OutfitWaitCheck' }, all: [{ path: 'wait_ended' }] } }] }], ops), []);
  // the real library
  const bad = stringKeyPaths(JSON.parse(fs.readFileSync(join(import.meta.dirname, 'repros.json'), 'utf8')), ops);
  assert.deepEqual(bad, [], `reflect_call until on a string method reads a key path (use path ""):\n  ${bad.join('\n  ')}`);
}

// profile-world.ts runs a whole profile, so its reproStep is cut out of the source and run alone
async function profileStep(): Promise<void> {
  const src = fs.readFileSync(join(import.meta.dirname, 'profile-world.ts'), 'utf8').replace(/\r/g, ''), from = src.indexOf('const reproStep = async'), end = src.indexOf('\n};\n', from);
  assert.ok(from > 0 && end > from);
  const run = async (s: any, v: object, gone = '') => {
    const log: string[] = []; let opts: any;
    const deps: Record<string, unknown> = { get: async () => null, ag: async (c: string) => { log.push(`send ${c}`); return (v as any).reply ?? { ok: true, result: {} }; }, stamp: () => '-', values: { repro: 'x' }, isSetup: () => false, pre: '-', stepAnswers: [], sleep: async () => {},
      mustMatchRetry: async (_: any, r: any) => ({ r, fail: null }), appendFileSync: () => {}, reproFail: async (w: string) => { throw new Error(w); }, missingSave: () => gone, menuReload, reproEntry: {}, verdictFail: () => null,
      startSave: () => { log.push('start'); return { finish: async (_: any, o: any) => { opts = o; return { line: 'save check', spentMs: 7000, ...v }; } }; }, console: { log: (l: string) => log.push(l) } };
    const f = new Function(...Object.keys(deps), `let reproSeq = 0, pauseDeclared = false; ${stripTypeScriptTypes(src.slice(from, end + 3))}; return reproStep;`)(...Object.values(deps));
    const r = await f(s).catch((e: Error) => e.message);
    return { r, log, opts };
  };
  const ok = await run({ ...SAVE, expectRefused: true }, {});
  assert.equal(ok.r.saveCheckMs, 7000); assert.deepEqual(ok.opts, { name: 'Foo', expectRefused: true }); assert.deepEqual(ok.log.slice(0, 2), ['start', 'send save_game']); assert.equal(ok.log.at(-1), '- save check');
  assert.equal((await run(SAVE, { reply: { ok: false, error: 'no reply' } })).r.ok, true);
  assert.equal((await run({ ...SAVE, optional: true }, { error: 'why' })).r, 'save not written: why');
  const no = await run(LOAD('Gone'), {}, 'no save Gone'); assert.equal(no.r, 'repro step load_save: no save Gone'); assert.deepEqual(no.log, []);
  assert.equal((await run(AFTER, {})).r.saveCheckMs, undefined);
}

// repro-save.ts on a refused save: no name back, and the autopilot it switched off is on again
async function stuckSave(dir: string): Promise<void> {
  process.env.TS3_USER = dir;
  const { reproSave } = await import('./repro-save.ts'), sent: string[] = [], log = console.log; console.log = () => {};
  try { assert.equal(await reproSave(async (c, a) => { sent.push(`${c} ${JSON.stringify(a ?? null)}`); return c === 'save_game' ? { ok: false, error: 'busy' } : { ok: true }; }, 't', [{}]), null); } finally { console.log = log; }
  assert.equal(sent.at(-1), 'autopilot {"enabled":true}');
}

function preload(c: Case): void {
  let now = 0;
  const t = () => now / 1000, start = Date.now(); // start stamp of the virtual clock
  Date.now = () => start + now;
  globalThis.setTimeout = ((f: () => void, ms = 0) => { now += ms; return setImmediate(f); }) as any; // virtual clock, no wait
  globalThis.setInterval = (() => ({ unref() {} })) as any; // watchGame's tick; repro.ts calls check() itself at the end
  globalThis.fetch = (async (url: string) => {
    const u = new URL(url), cmd = u.searchParams.get('cmd');
    const json = (x: unknown) => ({ json: async () => x });
    if (u.pathname !== '/agent') return json({ heartbeat: now, worldLoaded: true });
    if (cmd === 'poll' && c.ans) { c.tick?.(t()); return json({ ok: true, result: c.ans(t()) }); }
    const own = c.agent?.(cmd!, decodeURIComponent(u.search)); if (own) return json({ ok: true, result: own });
    if (cmd === 'poll') { c.tick?.(t()); const v = c.val!(t()); if (v === undefined) throw new Error('no answer'); return json({ ok: true, result: { v } }); }
    if (cmd === 'save_game') { sentAt = now; return json(c.reply ?? { ok: true, result: { saving: 'Foo' } }); }
    if (cmd === 'load_world' || cmd === 'load_save') inWorld = true;
    if (cmd === 'main_menu') inWorld = false;
    const a = sentAt < 0 ? {} : c.save?.((now - sentAt) / 1000, write) ?? {};
    if (cmd === 'save_result' && c.save) return json(a.result ? { ok: true, result: { name: 'Foo', age_ms: now - sentAt, ...a.result } } : { ok: false, error: "McpException: unknown command 'save_result'" });
    if (cmd === 'game_state') return json({ ok: true, result: { in_world: inWorld, sub_state: 'LiveModeState', active_household: 'H', save_in_progress: !!a.inProgress, modal: !!a.dialog } });
    if (cmd === 'pending_dialogs') return json({ ok: true, result: { dialog: a.dialog ? { text: ['cannot save'], buttons: ['OK'] } : null } });
    if (cmd === 'world_households') return json({ ok: true, result: [{ name: 'H', members: 2, lot: 'L' }] });
    if (cmd === 'keep_alive') return json({ ok: true, result: { topped_up: [] } });
    return json({ ok: true, result: cmd === 'autopilot' ? { cleared: [] } : /^(time|set_speed)$/.test(cmd!) ? { day_number: 1, minutes_total: now / 1000 } : { n: c.sig?.(t()) ?? 0 } });
  }) as any;
  let sentAt = -1, inWorld = c.run?.[0] !== 'new-save.ts', wrote = false;
  const write = () => {
    if (wrote) return; wrote = true;
    const d = join(process.env.TS3_USER!, 'Saves', 'Foo.sims3'), w = new Date(Date.now()); fs.mkdirSync(d);
    for (const f of ['SV.nhd', '1a5tf1l3.dat', 'Meta.data']) { fs.writeFileSync(join(d, f), 'x'); fs.utimesSync(join(d, f), w, w); }
  };
  const entry = { id: 'fixture', bug: '-', fix: '-', save: '-', expect: '-', steps: c.steps ?? [{ cmd: 'poll', soft: c.soft, until: { cmd: 'poll', everyS: 5, ...c.until } }, { cmd: 'after' }] };
  const { readFileSync, writeFileSync } = fs, active = (p: unknown) => /(repro-active\.json|[\\/]probe-out[\\/]saving)$/.test(String(p));
  fs.readFileSync = ((p: any, o: any) => String(p).endsWith('repros.json') ? JSON.stringify([entry]) : readFileSync(p, o)) as any;
  fs.writeFileSync = ((p: any, ...a: [any]) => active(p) ? undefined : writeFileSync(p, ...a)) as any;
  const rm = fs.rmSync; fs.rmSync = (p, o) => active(p) ? undefined : rm(p, o);
  cp.execFileSync = ((exe: string) => { if (exe === 'tasklist') return '"TS3W.exe","1","Console","1","1 K"'; throw new Error(`blocked in the wiring check: ${exe}`); }) as any;
  cp.execFile = ((...a: any[]) => a.at(-1)(new Error('blocked in the wiring check'), '', '')) as any;
  syncBuiltinESMExports();
}

if (process.env.REPRO_WIRE) preload(CASES[process.env.REPRO_WIRE]);
else if (process.argv[2] !== '--self-check') { console.error('usage: node tools/harness/repro-wiring-selftest.ts --self-check'); process.exit(2); }
else {
  lint(); stringPaths(); await profileStep();
  const me = fileURLToPath(import.meta.url), dir = fs.mkdtempSync(join(tmpdir(), 'rwire-'));
  try {
    await stuckSave(dir);
    await Promise.all(Object.entries(CASES).map(([name, c]) => new Promise<void>((done, bad) => {
      const d = join(dir, name); fs.mkdirSync(join(d, 'Saves', 'A.sims3'), { recursive: true }); fs.writeFileSync(join(d, 'ts3native.log'), c.log ?? '');
      cp.execFile(process.execPath, ['--import', pathToFileURL(me).href, join(import.meta.dirname, c.run?.[0] ?? 'repro.ts'), ...c.run?.slice(1) ?? ['run', 'fixture', '--no-load']],
        { env: { ...process.env, REPRO_WIRE: name, TS3_BIN: d, TS3_USER: d, TS3_EXE: 'TS3W.exe', TS3_HANG_DIR: d, TS3_DUMP_DIR: d }, timeout: 45000, windowsHide: true }, (e, out, err) => {
          const all = `${name}: exit ${e?.code ?? 0}\n${out}${err}`.slice(0, 3000);
          try { assert.equal(Number(e?.code ?? 0), c.exit, all); assert.match(out, c.out, all); if (c.not) assert.doesNotMatch(out, c.not, all); if (c.hollow !== undefined) assert.equal(out.split(/\r?\n/).some(l => HOLLOW_LINE.test(l)), c.hollow, all); done(); } catch (x) { bad(x); }
        });
    })));
  } finally { fs.rmSync(dir, { recursive: true, force: true, maxRetries: 5 }); }
  console.log(`repro-wiring-selftest ok (${Object.keys(CASES).length} cases)`);
}
