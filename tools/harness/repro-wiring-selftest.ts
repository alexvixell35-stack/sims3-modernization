// repro.ts "until" wiring (delta, progress, sameMaxS, soft; audit rule 22): the pure rules are checked by repro-loop.ts --self-check, this
// runs the real repro.ts on one fixture entry per case. The same file is preloaded into that child (node --import, REPRO_WIRE=<case>):
// it answers fetch, gives a virtual clock (a sleep advances it at once), the fixture repros.json and a fake tasklist. No port is
// opened, no game process is looked at, and probe-out/repro-active.json (a live run's file) is not written.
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
import { syncBuiltinESMExports } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

// t = virtual seconds since the start. val: the polled value (undefined = no answer); sig: the agent signal; tick: host signals
type Case = { until: any; soft?: boolean; val: (t: number) => number | undefined; raw?: (t: number) => any; world?: boolean; sig?: (t: number) => number; tick?: (t: number) => void; log?: string; exit: number; out: RegExp; not?: RegExp };
const SIG = { cmd: 'sig', path: 'n', maxS: 60 }, DONE = [{ path: 'v', atLeast: 1 }];
const at = (s: number) => (t: number) => t >= s ? 1 : 0, quiet = (s: number) => (t: number) => t >= 40 && t < 140 ? undefined : at(s)(t);
const MET = (s: number) => new RegExp(`until met after ${s} s[^]*: PASS`);
const MENU = { cmd: 'auto_dialog', args: { accept: true }, all: [{ path: 'title' }], everyS: 2, maxS: 330 }, GS = { cmd: 'game_state', path: 'sub_state', maxS: 150 }, none = () => ({ open: false });
const PAIR = 'take sim=A B lot=1\ntake sim=C lot=2\narrive sim=C lot=2\n';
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
  menuNone: { until: { ...MENU, progress: GS }, val: at(0), raw: none, exit: 0, out: /no menu dialog in this game[^]*until met after 15\d s/, not: /FAIL/ },
  menuNoneMax: { until: MENU, val: at(0), raw: none, exit: 0, out: /no menu dialog in this game[^]*until met after 33\d s/, not: /FAIL/ },
  menuLate: { until: { ...MENU, progress: GS }, val: at(0), raw: t => t < 140 ? none() : { open: true, title: 'Mod Scripts Found' }, exit: 0, out: /until met after 140 s: .*Mod Scripts Found/, not: /no menu dialog/ },
  menuUntitled: { until: { ...MENU, progress: GS }, val: at(0), raw: () => ({ open: true, title: null }), exit: 1, out: /FAIL: poll until/, not: /until met|no menu dialog/ },
  menuInWorld: { until: { ...MENU, progress: GS }, val: at(0), raw: none, world: true, exit: 1, out: /FAIL: poll until/, not: /until met|no menu dialog/ },
  badEntry: { until: { all: DONE, maxS: 600, progress: { cmd: 'sig' } }, val: at(50), exit: 1, out: /FAIL: harness: step 0: until\.progress needs/, not: /until met/ },
  longLimit: { until: { all: DONE, maxS: 900, progress: { ...SIG, maxS: 400 } }, val: at(50), exit: 0, out: MET(50) },
  soft: { until: { all: DONE, maxS: 600, progress: SIG }, soft: true, val: at(400), exit: 1, out: /SOFT FAIL step 0 poll: .*no progress[^]*step after [^]*soft failures \(1\)/, not: /until met/ },
};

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
    if (cmd === 'poll') { c.tick?.(t()); const v = c.val(t()); if (v === undefined) throw new Error('no answer'); return json({ ok: true, result: { v } }); }
    if (cmd === 'auto_dialog' && c.raw) return json({ ok: true, result: c.raw(t()) });
    if (cmd === 'game_state') return json({ ok: true, result: { in_world: !!c.world, sub_state: null } });
    return json({ ok: true, result: { n: c.sig?.(t()) ?? 0 } });
  }) as any;
  const entry = { id: 'fixture', bug: '-', fix: '-', save: '-', expect: '-', steps: [{ cmd: 'poll', soft: c.soft, until: { cmd: 'poll', everyS: 5, ...c.until } }, { cmd: 'after' }] };
  const { readFileSync, writeFileSync } = fs, active = (p: unknown) => String(p).endsWith('repro-active.json');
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
  const me = fileURLToPath(import.meta.url), dir = fs.mkdtempSync(join(tmpdir(), 'rwire-'));
  try {
    await Promise.all(Object.entries(CASES).map(([name, c]) => new Promise<void>((done, bad) => {
      const d = join(dir, name); fs.mkdirSync(join(d, 'Saves', 'A.sims3'), { recursive: true }); fs.writeFileSync(join(d, 'ts3native.log'), c.log ?? '');
      cp.execFile(process.execPath, ['--import', pathToFileURL(me).href, join(import.meta.dirname, 'repro.ts'), 'run', 'fixture', '--no-load'],
        { env: { ...process.env, REPRO_WIRE: name, TS3_BIN: d, TS3_USER: d, TS3_EXE: 'TS3W.exe', TS3_HANG_DIR: d, TS3_DUMP_DIR: d }, timeout: 45000, windowsHide: true }, (e, out, err) => {
          const all = `${name}: exit ${e?.code ?? 0}\n${out}${err}`.slice(0, 3000);
          try { assert.equal(Number(e?.code ?? 0), c.exit, all); assert.match(out, c.out, all); if (c.not) assert.doesNotMatch(out, c.not, all); done(); } catch (x) { bad(x); }
        });
    })));
  } finally { fs.rmSync(dir, { recursive: true, force: true, maxRetries: 5 }); }
  console.log(`repro-wiring-selftest ok (${Object.keys(CASES).length} cases)`);
}
