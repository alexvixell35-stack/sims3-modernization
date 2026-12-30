// Run a file's mutants and write its mutation record (docs/1011 rule 53, docs/407): no hand-written record.
//   node tools/harness/run-mutants.ts <file> [--check "<cmd>"] [--dry]   (gate-check.ts --run-mutants <file> calls this)
//   node tools/harness/run-mutants.ts --self-check
// Mutants are marker lines in the file itself, one JSON array per line, in any comment style:
//   // mutant: ["name", "exact text from the code", "replacement text"]
// The marker lines are masked while a mutant is applied, so the `from` text is found in the code and never in a marker. A mutant is
// KILLED when the check fails with the mutant in, SURVIVED when it passes, INVALID when the check fails to compile (not counted as a
// kill), NO-DATA when the file no longer held the mutant at the end of its check (no record is written then, exit 2: run it again).
// The unmutated file must pass first. The file is restored always (finally, exit and signal handlers). The record is
// probe-out/mutation/<blob sha of the unmutated file>.json {killed, survived, equivalent: [], ran: true, mutants: [...]}; a survivor
// stays a survivor until a person lists it as equivalent in the record, so a run never hides one.
// Default check for a .ts: node tools/selftest-all.ts --only <file> --timing --no-lock (its own self-check; ./tools/selftest-pure.txt
// class does not matter). Other files: give --check "<cmd>" (run in the repo root, exit 0 = pass).
import { execFileSync, spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, utimesSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { pidAlive } from '../selftest-lock.ts';
import { inputsHash, publish } from './mutation-store.ts';
import { listProcs } from './reap-watchers.ts';
import { cleanGitEnv } from '../git-env.ts';

// mutant: ["survivor counted killed", "r.pass ? 'survived'", "r.pass ? 'killed'"]
// mutant: ["marker line searched", "masked.indexOf(m.from)", "text.indexOf(m.from)"]
// mutant: ["failing baseline ignored", "if (!base.pass) throw", "if (false) throw"]
// mutant: ["from == to accepted", "a[1] !== '' && a[1] !== a[2]", "a[1] !== ''"]
// mutant: ["not-found not a survivor", "survived: n('survived') + n('not-found')", "survived: n('survived')"]
// mutant: ["marker errors ignored", "if (errors.length) throw", "if (false) throw"]
export type Mutant = { name: string; from: string; to: string };
const MARK = /^\s*(?:\/\/|#|--)\s*mutant:\s*(.*?)\s*$/;

export function parseMutants(text: string): { mutants: Mutant[]; errors: string[] } {
  const mutants: Mutant[] = [], errors: string[] = [];
  text.split(/\r?\n/).forEach((l, i) => {
    const m = MARK.exec(l); if (!m) return;
    try {
      const a = JSON.parse(m[1]);
      if (Array.isArray(a) && a.length === 3 && a.every(x => typeof x === 'string') && a[1] !== '' && a[1] !== a[2]) mutants.push({ name: a[0], from: a[1], to: a[2] });
      else errors.push(`line ${i + 1}: need ["name", "from", "to"] with from non-empty and from != to`);
    } catch { errors.push(`line ${i + 1}: marker is not JSON`); }
  });
  return { mutants, errors };
}

// text with the mutant applied to the first occurrence of `from` outside marker lines; undefined = `from` not found
export function applyMutant(text: string, m: Mutant): string | undefined {
  const marks: string[] = [];
  const masked = text.split('\n').map(l => MARK.test(l) ? `\u0000M${marks.push(l) - 1}\u0000` : l).join('\n');
  const at = masked.indexOf(m.from);
  if (at < 0) return undefined;
  const out = masked.slice(0, at) + m.to + masked.slice(at + m.from.length);
  return out.replace(/\u0000M(\d+)\u0000/g, (_, i) => marks[+i]);
}

export type MutantResult = { name: string; result: 'killed' | 'survived' | 'invalid' | 'not-found' | 'no-data' };
export type RunOpts = { check: (file: string) => { pass: boolean; out: string }; read?: (f: string) => string; write?: (f: string, t: string) => void; invalid?: RegExp; log?: (s: string) => void };
// Runs every mutant of `file` (absolute path). Throws when the unmutated file fails its check or has no mutants.
export function runMutants(file: string, o: RunOpts): { killed: number; survived: number; invalid: number; noData: number; results: MutantResult[] } {
  const read = o.read ?? (f => readFileSync(f, 'utf8')), write = o.write ?? ((f, t) => writeFileSync(f, t)), log = o.log ?? (() => {});
  const orig = read(file), { mutants, errors } = parseMutants(orig);
  if (errors.length) throw new Error(`bad mutant marker(s): ${errors.join('; ')}`);
  if (!mutants.length) throw new Error(`no '// mutant: ["name","from","to"]' lines in ${file}`);
  const restore = () => { try { write(file, orig); } catch { /* best effort */ } };
  const onExit = () => restore();
  process.on('exit', onExit);
  const results: MutantResult[] = [];
  try {
    const base = o.check(file);
    if (!base.pass) throw new Error(`the unmutated file fails its check first:\n${base.out.slice(-600)}`);
    for (const m of mutants) {
      const t = applyMutant(orig, m);
      if (t === undefined) { results.push({ name: m.name, result: 'not-found' }); log(`  NOT FOUND ${m.name}`); continue; }
      write(file, t);
      let r: { pass: boolean; out: string }, held = false;
      // mutant: ["reverted mutant still counted", "held = read(file) === t", "held = true"]
      try { r = o.check(file); held = read(file) === t; } finally { restore(); }
      const res = !held ? 'no-data' : r.pass ? 'survived' : o.invalid?.test(r.out) ? 'invalid' : 'killed';
      results.push({ name: m.name, result: res }); log(`  ${res.toUpperCase().padEnd(8)} ${m.name}`);
    }
  } finally { restore(); process.removeListener('exit', onExit); }
  const n = (k: string) => results.filter(r => r.result === k).length;
  return { killed: n('killed'), survived: n('survived') + n('not-found'), invalid: n('invalid'), noData: n('no-data'), results };
}

// docs/1015 (12-12): a killed run (taskkill /F) skips the exit handler and left MUTATED files in the worktree. Before each mutant
// write a journal (<mutDir>/inflight/<hash of path>.json: file, original text, hashes of the mutants written) is on disk; the
// next run repairs a file whose content is still one of its mutants, and gate-check refuses a file equal to a recorded mutant
// (mutation records keep mutantHashes). Hashes ignore CRLF so a committed (LF) mutant still matches.
export const textHash = (t: string) => createHash('sha1').update(t.replace(/\r\n/g, '\n')).digest('hex');
export const inflightDir = (mutDir: string) => join(mutDir, 'inflight');
// The journal dir is in the main checkout, shared by every worktree: a journal of a LIVE run (12-12: a run in another worktree reverted
// its mutant mid-check) is left alone. Owner = pid + process start, since pids are reused; an unreadable start counts as alive.
type Journal = { file: string; orig: string; mutants: string[]; pid?: number; start?: number };
const CHECK_TIMEOUT_MS = 3_600_000, START = Date.now() - process.uptime() * 1000;
// mutant: ["live owner ignored", "if (!pidAlive(j.pid)) return false;", "return false;"]
// mutant: ["dead owner counts as alive", "if (!pidAlive(j.pid)) return false;", "if (!pidAlive(j.pid)) return true;"]
// mutant: ["reused pid counts as the owner", "Math.abs(at - j.start) < 5000", "true"]
// mutant: ["old-format journal of a live run repaired", "< CHECK_TIMEOUT_MS + 60_000", "< -Infinity"]
// mutant: ["old-format journal never repaired", "< CHECK_TIMEOUT_MS + 60_000", "< Infinity"]
export function ownerAlive(p: string, j: Journal): boolean {
  // journals written before the owner was recorded: every mutant rewrites the journal, so one older than a check can take is dead
  if (j.pid === undefined || j.start === undefined) return Date.now() - statSync(p).mtimeMs < CHECK_TIMEOUT_MS + 60_000;
  if (!pidAlive(j.pid)) return false;
  let at = NaN; try { at = Date.parse(listProcs().find(x => x.pid === j.pid)?.start ?? ''); } catch { /* no process list */ }
  return Number.isNaN(at) || Math.abs(at - j.start) < 5000;   // process lists give whole seconds
}
// mutant: ["repair skips a left mutant", "if (j.mutants.includes(textHash(cur)))", "if (false)"]
export function repairInflight(mutDir: string): string[] {
  const d = inflightDir(mutDir), out: string[] = [];
  if (!existsSync(d)) return out;
  for (const n of readdirSync(d).filter(x => x.endsWith('.json'))) {
    const p = join(d, n); let j: Journal;
    try { j = JSON.parse(readFileSync(p, 'utf8')); if (ownerAlive(p, j)) continue; } catch { continue; }
    const cur = existsSync(j.file) ? readFileSync(j.file, 'utf8') : undefined;
    if (cur === undefined || textHash(cur) === textHash(j.orig)) { rmSync(p, { force: true }); continue; }
    if (j.mutants.includes(textHash(cur))) { writeFileSync(j.file, j.orig); rmSync(p, { force: true }); out.push(`restored ${j.file} (a killed mutant run left a mutant in it)`); }
    else out.push(`left ${j.file}: changed since a killed mutant run and not one of its mutants; check it by hand, then delete ${p}`);
  }
  return out;
}
// journal first, then the mutant: a kill between the two leaves a journal and an unmutated file (repair drops the journal)
// mutant: ["no journal before a mutant write", "if (t !== orig) {", "if (false) {"]
export const journaledWrite = (jp: string, file: string, orig: string, hashes: string[]) => (f: string, t: string) => {
  if (t !== orig) { hashes.push(textHash(t)); mkdirSync(dirname(jp), { recursive: true }); writeFileSync(jp, JSON.stringify({ file, orig, mutants: hashes, pid: process.pid, start: START } satisfies Journal)); }
  writeFileSync(f, t);
};

// CLI body shared with gate-check --run-mutants: <root> is the repo/worktree the file lives in
// 2026-12-18: mutant runs are a fold / master-gate job (only the ts3-merger agent, hook-enforced, sends TS3_SELFTEST_FULL=1 in the command); lanes test only what changed. --dry only lists.
// mutant: ["mutants need the env gate", "env.TS3_SELFTEST_FULL === '1' || dry", "true"]
export const mutantGateRefusal = (env: NodeJS.ProcessEnv, dry: boolean): string | undefined => env.TS3_SELFTEST_FULL === '1' || dry ? undefined : 'REFUSED: mutant runs need TS3_SELFTEST_FULL=1 (sent by the ts3-merger agent at a fold / master gate; lanes run no mutants). --dry lists the mutants without running them.';
// mutant: ["record without mutantCount", "mutantCount: parseMutants(readFileSync(abs, 'utf8')).mutants.length", "mutantCount: undefined"]
// mutant: ["record without inputs", "inputs: store.inputs,", "inputs: undefined,"]
// mutant: ["record not published", "if (store.publish) console.log(", "if (false) console.log("]
export function runMutantsCli(root: string, rel: string, checkCmd: string | undefined, blobSha: (p: string) => string, mutDir: string, dry = false, store: { inputs?: string; publish?: (blob: string, rec: object) => boolean } = {}): number {
  const abs = resolve(root, rel);
  if (!existsSync(abs)) { console.error(`no such file: ${rel}`); return 2; }
  const blob = blobSha(rel);
  const check = (f: string) => {
    const r = checkCmd
      ? spawnSync(checkCmd, { cwd: root, shell: true, encoding: 'utf8', timeout: CHECK_TIMEOUT_MS, maxBuffer: 1 << 26, windowsHide: true })
      : spawnSync(process.execPath, [join(root, 'tools', 'selftest-all.ts'), '--only', rel, '--timing', '--no-lock'], { cwd: root, encoding: 'utf8', timeout: CHECK_TIMEOUT_MS, maxBuffer: 1 << 26, windowsHide: true });
    void f;
    return { pass: r.status === 0, out: `${r.stdout ?? ''}${r.stderr ?? ''}` };
  };
  for (const l of repairInflight(mutDir)) console.log(`run-mutants: ${l}`);
  const jp = join(inflightDir(mutDir), `${textHash(abs)}.json`), hashes: string[] = [];
  // a live run on this same file: its mutant would be read as our original
  // mutant: ["second run on the same file accepted", "if (live) {", "if (false) {"]
  let live = false; try { live = ownerAlive(jp, JSON.parse(readFileSync(jp, 'utf8'))); } catch { /* no journal */ }
  if (live) { console.error(`run-mutants: another run has a mutant in ${rel} now; wait for it (if it was killed: restore the file, then delete ${jp})`); return 2; }
  let res;
  try { res = runMutants(abs, { check, write: journaledWrite(jp, abs, readFileSync(abs, 'utf8'), hashes), invalid: /COMPILE FAIL|SyntaxError/, log: s => console.log(s) }); } catch (e) { console.error(`run-mutants: ${(e as Error).message}`); return 2; }
  if (blobSha(rel) !== blob) { console.error('run-mutants: the file was not restored to its original content'); return 2; }
  rmSync(jp, { force: true });
  console.log(`mutants of ${rel}: ${res.killed} killed, ${res.survived} survived, ${res.invalid} invalid (not counted), ${res.noData} no data`);
  // mutant: ["record written without data", "if (res.noData) {", "if (false) {"]
  if (res.noData) { console.error('run-mutants: the file changed under a mutant (reverted by another run or an edit); no record written, run it again'); return 2; }
  if (!dry) {
    mkdirSync(mutDir, { recursive: true });
    // inputs + mutantCount: the shared store (mutation-store.ts) accepts the record only while both still match the file
    const rec = { file: rel, killed: res.killed, survived: res.survived, equivalent: [], ran: true, mutants: res.results, mutantHashes: hashes, mutantCount: parseMutants(readFileSync(abs, 'utf8')).mutants.length, inputs: store.inputs, at: new Date().toISOString() };
    writeFileSync(join(mutDir, `${blob}.json`), JSON.stringify(rec));
    console.log(`mutation record written (${blob.slice(0, 10)})`);
    if (store.publish) console.log(store.publish(blob, rec) ? 'mutation record published to the store' : 'run-mutants: record NOT published (store unreachable); the local record stays');
  }
  return res.survived || !res.killed ? 1 : 0;
}

function selfCheck() {
  cleanGitEnv();
  console.assert(!!mutantGateRefusal({}, false) && !!mutantGateRefusal({ TS3_SELFTEST_FULL: '0' }, false) && !mutantGateRefusal({ TS3_SELFTEST_FULL: '1' }, false) && !mutantGateRefusal({}, true), 'mutant gate: env TS3_SELFTEST_FULL=1 or --dry');
  if (!mutantGateRefusal({}, false) || mutantGateRefusal({ TS3_SELFTEST_FULL: '1' }, false)) process.exit(1);
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const src = 'const a = 1;\n// mutant: ["m1", "a = 1", "a = 2"]\nconst b = a + 1;\n';
  const p = parseMutants(src);
  ok(p.mutants.length === 1 && p.mutants[0].name === 'm1' && !p.errors.length, 'marker parsed');
  ok(parseMutants('// mutant: [1,2]\n// mutant: nope\n// mutant: ["n","x","x"]').errors.length === 3, 'bad markers reported (non-string, not JSON, from == to)');
  ok(applyMutant(src, p.mutants[0]) === 'const a = 2;\n// mutant: ["m1", "a = 1", "a = 2"]\nconst b = a + 1;\n', 'from found in code, not in the marker line');
  ok(applyMutant('x\n// mutant: ["m", "only here", "y"]\n', { name: 'm', from: 'only here', to: 'y' }) === undefined, 'a from that only occurs in a marker is not found');
  ok(applyMutant('a\r\nb', { name: 'm', from: 'b', to: 'c' }) === 'a\r\nc', 'CRLF kept');
  // end to end on a temp fixture: one killed, one survivor, one invalid, one not found; the file is restored
  const dir = mkdtempSync(join(tmpdir(), 'run-mutants-'));
  try {
    const f = join(dir, 'fx.mjs');
    const body = [
      "const x = process.argv.includes('--double') ? 2 : 1;", 'const add = (a, b) => a + b;', 'const dead = 5;',
      '// mutant: ["add to minus", "a + b", "a - b"]', '// mutant: ["unused const", "dead = 5", "dead = 6"]', '// mutant: ["syntax", "const x", "const x ="]', '// mutant: ["gone", "no such text", "y"]',
      "if (add(2, 3) !== 5) { console.error('bad add'); process.exit(1); }", 'void x; void dead;', ''].join('\n');
    writeFileSync(f, body);
    const check = (file: string) => { const r = spawnSync(process.execPath, [file], { encoding: 'utf8', windowsHide: true }); return { pass: r.status === 0, out: `${r.stdout}${r.stderr}` }; };
    const r = runMutants(f, { check, invalid: /SyntaxError/ });
    ok(readFileSync(f, 'utf8') === body, 'file restored');
    ok(r.killed === 1 && r.survived === 2 && r.invalid === 1, `counts killed 1, survived 2 (one survivor + one not-found), invalid 1: ${JSON.stringify(r)}`);
    const names = Object.fromEntries(r.results.map(x => [x.name, x.result]));
    ok(names['add to minus'] === 'killed' && names['unused const'] === 'survived' && names.syntax === 'invalid' && names.gone === 'not-found', `per-mutant: ${JSON.stringify(names)}`);
    let t = ''; try { runMutants(f, { check: () => ({ pass: false, out: 'boom' }) }); } catch (e) { t = (e as Error).message; }
    ok(/unmutated file fails/.test(t) && readFileSync(f, 'utf8') === body, 'a failing baseline throws, file untouched');
    writeFileSync(f, 'const z = 1;\n// mutant: nope\n'); t = ''; try { runMutants(f, { check }); } catch (e) { t = (e as Error).message; }
    ok(/bad mutant marker/.test(t), 'a bad marker throws');
    writeFileSync(f, 'const z = 1;\n'); t = ''; try { runMutants(f, { check }); } catch (e) { t = (e as Error).message; }
    ok(/no '\/\/ mutant:/.test(t), 'no markers throws');
    writeFileSync(f, 'const z = 1;\n// mutant: ["m", "z = 1", "z = 2"]\n'); t = '';
    ok(runMutants(f, { check: () => ({ pass: true, out: '' }) }).survived === 1 && readFileSync(f, 'utf8') === 'const z = 1;\n// mutant: ["m", "z = 1", "z = 2"]\n', 'always-pass check = survived, restored');
    // a killed run: journal written, mutant on disk, no restore; the next run's repair puts the original back
    { const md = join(dir, 'mut'), g = join(dir, 'k.ts'), o = 'const k = 1;\n', hs: string[] = [], jp = join(inflightDir(md), 'x.json');
      writeFileSync(g, o); journaledWrite(jp, g, o, hs)(g, 'const k = 2;\n');
      ok(readFileSync(g, 'utf8') === 'const k = 2;\n' && existsSync(jp), 'journal on disk before the mutant');
      ok(!repairInflight(md).length && readFileSync(g, 'utf8') === 'const k = 2;\n' && existsSync(jp), 'a live owner keeps its mutant and journal');
      const owner = (o: object) => { const { pid: _p, start: _s, ...j } = JSON.parse(readFileSync(jp, 'utf8')); writeFileSync(jp, JSON.stringify({ ...j, ...o })); };
      const dead = spawnSync(process.execPath, ['-e', ''], { windowsHide: true }).pid, left = () => { journaledWrite(jp, g, o, hs)(g, 'const k = 2;\n'); };
      owner({ pid: process.pid, start: START - 3_600_000 });
      ok(/restored/.test(repairInflight(md)[0] ?? '') && readFileSync(g, 'utf8') === o && !existsSync(jp), 'a reused pid (other start time) is a dead owner');
      left(); owner({});
      ok(!repairInflight(md).length && existsSync(jp), 'a fresh journal without an owner (older run-mutants) is left alone');
      const old = new Date(Date.now() - 2 * 3_600_000); utimesSync(jp, old, old);
      ok(/restored/.test(repairInflight(md)[0] ?? ''), 'an old journal without an owner is repaired');
      left(); owner({ pid: dead, start: START });
      const rep = repairInflight(md); ok(readFileSync(g, 'utf8') === o && !existsSync(jp) && /restored/.test(rep[0] ?? ''), `repair restores a left mutant: ${rep}`);
      journaledWrite(jp, g, o, hs)(g, 'const k = 3;\n'); writeFileSync(g, 'hand edit\n'); owner({ pid: dead, start: START });
      ok(/check it by hand/.test(repairInflight(md)[0] ?? '') && readFileSync(g, 'utf8') === 'hand edit\n', 'a hand-edited file is left alone, reported');
      ok(textHash('a\r\nb') === textHash('a\nb'), 'hash ignores CRLF'); }
    // a mutant reverted by someone else during its check: no data, no record; a second run on a file with a live mutant is refused
    { const md = join(dir, 'mut2'), g = join(dir, 'r.mjs'), o = 'const k = 1;\n// mutant: ["m", "k = 1", "k = 2"]\n', sha = () => textHash(readFileSync(g, 'utf8'));
      writeFileSync(g, o); writeFileSync(join(dir, 'o.txt'), o); writeFileSync(join(dir, 'revert.mjs'), "import { copyFileSync } from 'node:fs'; copyFileSync('o.txt', 'r.mjs');\n");
      for (const pass of [true, false]) {
        let n = 0; const q = runMutants(g, { check: () => { if (n++) writeFileSync(g, o); return { pass: pass || n === 1, out: '' }; } });
        ok(q.noData === 1 && !q.survived && !q.killed && q.results[0].result === 'no-data', `reverted mid-run = no data (check ${pass ? 'passes' : 'fails'}): ${JSON.stringify(q)}`); }
      ok(runMutantsCli(dir, 'r.mjs', 'node revert.mjs', sha, md) === 2 && !readdirSync(md).some(x => x.endsWith('.json')), 'no data: exit 2, no record');
      const jp = join(inflightDir(md), `${textHash(resolve(g))}.json`); journaledWrite(jp, g, o, [])(g, o.replace('k = 1', 'k = 2'));
      const m = readFileSync(g, 'utf8');
      ok(runMutantsCli(dir, 'r.mjs', 'node -e 0', sha, md) === 2 && readFileSync(g, 'utf8') === m && existsSync(jp), 'a second run on a file with a live mutant is refused, file untouched'); }
  { // a record carries inputs + mutantCount and goes to publish
    const md = join(dir, 'mut3'), f = join(dir, 'p.mjs'); let pub: any;
    writeFileSync(f, 'const z = 1;\n// mutant: ["m", "z = 1", "z = 2"]\nprocess.exit(process.argv.includes("x") ? 0 : 0);\n');
    runMutantsCli(dir, 'p.mjs', 'node -e 1', () => 'blobx', md, false, { inputs: 'in1', publish: (b, r) => { pub = [b, r]; return true; } });
    const r = JSON.parse(readFileSync(join(md, 'blobx.json'), 'utf8'));
    ok(r.inputs === 'in1' && r.mutantCount === 1 && pub?.[0] === 'blobx' && pub[1].inputs === 'in1', 'record has inputs + mutantCount and is published');
  }
  { // the CLI end to end in a temp clone: --publish pushes the record to records/mutation of a local bare 'dev' remote; without --publish nothing is pushed
    const q = join(dir, 'cli'), bare = join(dir, 'cli-bare.git'), G = (...a: string[]) => execFileSync('git', ['-C', q, ...a], { encoding: 'utf8', windowsHide: true }).trim();
    execFileSync('git', ['init', '-q', '--bare', bare], { windowsHide: true }); execFileSync('git', ['init', '-q', q], { windowsHide: true }); G('config', 'user.email', 't@t'); G('config', 'user.name', 't'); G('remote', 'add', 'dev', bare);
    mkdirSync(join(q, 'tools')); for (const n of ['x', 'z']) writeFileSync(join(q, 'tools', `${n}.ts`), `const k = 1;\n// mutant: ["k", "k = 1", "k = 2"]\nif (k !== 1) process.exit(1);\n// ${n}\n`);
    G('add', '.'); G('commit', '-qm', 'x');
    const cli = (f: string, ...a: string[]) => spawnSync(process.execPath, [fileURLToPath(import.meta.url), f, '--check', `node ${f}`, ...a], { cwd: q, encoding: 'utf8', windowsHide: true, env: { ...process.env, TS3_SELFTEST_FULL: '1', PERSONAL_GITHUB_TOKEN: '' } });
    const bx = G('hash-object', 'tools/x.ts'), bz = G('hash-object', 'tools/z.ts'), store = (b: string) => { try { return JSON.parse(execFileSync('git', ['--git-dir', bare, 'show', `refs/heads/records/mutation:${b}.json`], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] })); } catch { return undefined; } };
    const r1 = cli('tools/x.ts', '--publish'), loc = JSON.parse(readFileSync(join(q, 'probe-out', 'mutation', `${bx}.json`), 'utf8'));
    ok(r1.status === 0 && /published to the store/.test(r1.stdout) && store(bx)?.killed === 1 && store(bx)?.ran === true, `--publish: record in the store: ${r1.stdout}${r1.stderr}`);
    ok(/^[0-9a-f]{40}$/.test(loc.inputs ?? '') && store(bx)?.inputs === loc.inputs && loc.mutantCount === 1, `CLI record carries its inputs hash and mutantCount: ${JSON.stringify(loc)}`);
    const r2 = cli('tools/z.ts'); ok(r2.status === 0 && existsSync(join(q, 'probe-out', 'mutation', `${bz}.json`)) && store(bz) === undefined && !/published/.test(r2.stdout), 'without --publish: local record only');
  }
  } finally { rmSync(dir, { recursive: true, force: true }); }
  console.log('run-mutants self-check ok');
}

// mutant: ["--publish ignored", "publish: v.publish ? (b, r) => publish(root, b, r) : undefined", "publish: undefined"]
// mutant: ["published without --publish", "publish: v.publish ? (b, r) => publish(root, b, r) : undefined", "publish: (b, r) => publish(root, b, r)"]
// mutant: ["CLI record without inputs", "{ inputs: inputsHash(root, positionals[0]),", "{ inputs: undefined,"]
if (process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url))) {
  const { values: v, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, check: { type: 'string' }, dry: { type: 'boolean' }, publish: { type: 'boolean' } } });
  if (v['self-check']) selfCheck();
  else if (!positionals[0]) { console.error('usage: run-mutants.ts <file> [--check "<cmd>"] [--dry] [--publish] | --self-check'); process.exit(2); }
  else if (mutantGateRefusal(process.env, !!v.dry)) { console.error(mutantGateRefusal(process.env, !!v.dry)); process.exit(2); }
  else {
    const root = process.cwd(), g = (...a: string[]) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true }).trim();
    process.exit(runMutantsCli(root, positionals[0], v.check, p => g('hash-object', p), join(dirname(resolve(root, g('rev-parse', '--git-common-dir'))), 'probe-out', 'mutation'), !!v.dry,
      { inputs: inputsHash(root, positionals[0]), publish: v.publish ? (b, r) => publish(root, b, r) : undefined }));
  }
}
