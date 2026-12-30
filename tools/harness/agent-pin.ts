// The ts3agent package a queue job is pinned to (queue.ts agentPackage / --agent-package, docs/handoff/agent-package-pin-1219.md).
//   node tools/harness/agent-pin.ts --self-check
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { agentDbProblem, type Build } from '../builds.ts';

const sha = (p: string) => existsSync(p) ? createHash('sha256').update(readFileSync(p)).digest('hex') : 'missing';

// --agent-package (night-plan.ts passes the chain's agent): an explicit pin on every job that names none
export function pinJobs(jobs: { agentPackage?: string }[], agent: string, exists: (p: string) => boolean): void {
  if (!/^ts3agent\.package(\.[\w.-]+)?$/.test(agent.replace(/\\/g, '/').split('/').pop()!)) throw new Error(`--agent-package ${agent}: not a ts3agent.package file name`);
  if (!exists(agent)) throw new Error(`--agent-package ${agent}: missing`);
  for (const j of jobs) j.agentPackage ??= agent;
}

// build/ts3agent.package (cycle.ts installs it into Mods). install: a pinned job's file, sha read back. release: an unpinned job and
// the queue end get the agent from before the pin back. Backed up at every change from unpinned to pinned, not once: an unpinned job
// may rebuild the package and its .built, and the two must stay in step.
export function agentSlot(o: { root: string; pkg: string; bak: string; db: () => Build[]; strict: boolean }) {
  let held: 'no' | 'file' | 'none' = 'no'; // what release() puts back; none: there was no package
  return {
    install(src: string): string {
      const p = resolve(o.root, src);
      if (!existsSync(p)) throw new Error(`agentPackage missing: ${src} (refused before touching the game)`);
      const dbp = agentDbProblem(o.db(), src, sha(p), o.strict);
      if (dbp.refuse) throw new Error(`agentPackage ${src} ${dbp.text} (refused before touching the game)`);
      if (dbp.text) console.log(`WARN: agentPackage ${src} ${dbp.text}`);
      if (held === 'no') { if (existsSync(o.pkg)) { copyFileSync(o.pkg, o.bak); held = 'file'; } else held = 'none'; }
      mkdirSync(dirname(o.pkg), { recursive: true }); // a fresh worktree has no build/ (2026-12-04: ENOENT stopped a queue at its first job)
      if (sha(o.pkg) !== sha(p)) copyFileSync(p, o.pkg);
      if (sha(o.pkg) !== sha(p)) throw new Error(`agentPackage ${src}: build/ts3agent.package read-back differs`);
      return sha(p);
    },
    release(): string | undefined {
      if (held === 'no') return undefined;
      if (held === 'file') { copyFileSync(o.bak, o.pkg); if (sha(o.pkg) !== sha(o.bak)) throw new Error('build/ts3agent.package read-back differs'); }
      else rmSync(o.pkg, { force: true });
      held = 'no';
      return `agentPackage: build/ts3agent.package put back (${sha(o.pkg).slice(0, 12)})`;
    },
  };
}

// every cycle.ts --restart of a queue job: cycle.ts installs exactly this file (no rebuild, installed file checked) or refuses.
// '' = no pin. Left set after start(): another child may restart the same job's game.
export function restartPinned<T>(pinFile: string | undefined, start: () => T): T {
  process.env.TS3_AGENT_PIN = pinFile ? sha(pinFile) : '';
  return start();
}

// the real cycle.ts --restart in a temp root: its own Bin, user folder and probe port, a game name that does not exist, stub builds
async function cycleCheck(d: string) {
  const put = (n: string, s: string | Buffer) => { mkdirSync(dirname(join(d, n)), { recursive: true }); writeFileSync(join(d, n), s); };
  const seen = new Set<string>(), tools = dirname(import.meta.dirname);
  const copy = (p: string) => { // cycle.ts and what it imports
    if (seen.has(p)) return;
    seen.add(p);
    const s = readFileSync(p, 'utf8');
    put(join('tools', relative(tools, p)), s);
    for (const m of s.matchAll(/(?:from |import\()'(\.[^']+\.ts)'/g)) if (existsSync(resolve(dirname(p), m[1]))) copy(resolve(dirname(p), m[1]));
  };
  copy(join(import.meta.dirname, 'cycle.ts'));
  const stub = (pkg: string, body: string) => `import { writeFileSync } from 'node:fs'; const b = (n: string) => import.meta.dirname + '/../../build/' + n; writeFileSync(b('${pkg}'), 'built'); ${body}`;
  put('tools/harness/build-agent.ts', stub('ts3agent.package', ''));
  put('tools/harness/nointro.ts', stub('ts3-nointro.package', ''));
  put('tools/setup/build-fixes.ts', stub('ts3fixes.package', "if (process.env.STUB_SWAP) writeFileSync(b('ts3agent.package'), 'swapped');"));
  for (const n of ['mods/ts3agent/src', 'mods/ts3fixes/src', 'bin', 'user/Mods/Packages']) mkdirSync(join(d, n), { recursive: true });
  put('pin.package', 'pinned');
  const server = createServer((_, r) => r.end('{}')); // without an answer cycle.ts retries its detach for 10 s
  await new Promise<void>(r => server.listen(0, '127.0.0.1', r));
  const port = String((server.address() as { port: number }).port), before = process.env.TS3_AGENT_PIN;
  const inMods = join(d, 'user', 'Mods', 'Packages', 'ts3agent.package');
  const go = (pinFile: string | undefined, build: string, env: Record<string, string> = {}) => {
    put('build/ts3agent.package', build); put('user/Mods/Packages/ts3agent.package', 'old');
    return restartPinned(pinFile && join(d, pinFile), () => new Promise<{ ok: boolean; out: string; mods: string }>(r => execFile(process.execPath, ['--no-warnings', join(d, 'tools', 'harness', 'cycle.ts'), '--restart', '--port', port],
      { windowsHide: true, cwd: d, timeout: 60000, env: { ...process.env, TS3_VANILLA: '', TS3_USER: join(d, 'user'), TS3_BIN: join(d, 'bin'), TS3_EXE: 'ts3-agent-pin-no-game.exe', ...env } },
      (e, so, se) => r({ ok: !e, out: so + se, mods: readFileSync(inMods, 'utf8') }))));
  };
  const refused = (r: { ok: boolean; out: string; mods: string }, why: RegExp, mods: string, what: string) => { assert.ok(!r.ok, `${what}: exit 0`); assert.match(r.out, why, what); assert.equal(r.mods, mods, what); };
  try {
    let r = await go('pin.package', 'pinned');
    assert.ok(r.ok, r.out); assert.equal(r.mods, 'pinned', 'fresh worktree without .built: the pin is installed, not rebuilt'); assert.match(r.out, /= the pinned agentPackage \(read back\)/);
    r = await go(undefined, 'pinned');
    assert.ok(r.ok, r.out); assert.equal(r.mods, 'built', 'no pin, also right after a pinned start: rebuilt');
    refused(await go('pin.package', 'other'), /^Error: agentPackage pin \w{12}, but the ts3agent\.package to run is \w{12} \(refused before/m, 'old', 'build/ holds another agent');
    refused(await go('gone.package', 'pinned'), /^Error: agentPackage pin missing, but /m, 'old', 'pin file gone');
    refused(await go('pin.package', 'pinned', { STUB_SWAP: '1' }), /^Error: agentPackage pin \w{12}, but /m, 'swapped', 'installed file differs from the pin');
    refused(await go('pin.package', 'pinned', { TS3_VANILLA: '1' }), /^Error: agentPackage pin \w{12} on a vanilla start/m, 'old', 'vanilla start with a pin');
  } finally { server.close(); if (before === undefined) delete process.env.TS3_AGENT_PIN; else process.env.TS3_AGENT_PIN = before; }
}

async function selfCheck() {
  const jobs: { agentPackage?: string }[] = [{ agentPackage: 'game-copy/ts3agent.package.own' }, {}];
  pinJobs(jobs, 'C:\\wt\\game-copy\\ts3agent.package.x1', () => true);
  assert.deepEqual(jobs.map(j => j.agentPackage), ['game-copy/ts3agent.package.own', 'C:\\wt\\game-copy\\ts3agent.package.x1'], 'own pin kept, the rest get the option');
  assert.throws(() => pinJobs([{}], 'game-copy/ts3agent.package.x1', () => false), /missing/);
  assert.throws(() => pinJobs([{}], 'game-copy/ts3fixes.package.x1', () => true), /not a ts3agent\.package/);
  const d = mkdtempSync(join(tmpdir(), 'agent-pin-'));
  try {
    const pkg = join(d, 'build', 'ts3agent.package'), put = (n: string, s: string) => writeFileSync(join(d, n), s), now = () => readFileSync(pkg, 'utf8');
    put('ts3agent.package.a', 'A'); put('ts3agent.package.b', 'B');
    const db = [{ kind: 'ts3agent', name: 'ts3agent.package.a', sha256: sha(join(d, 'ts3agent.package.a')) }] as Build[];
    const slot = (strict = false) => agentSlot({ root: d, pkg, bak: join(d, 'bak'), db: () => db, strict });
    const s = slot();
    assert.equal(s.release(), undefined, 'never pinned: nothing touched');
    s.install('ts3agent.package.a'); assert.equal(now(), 'A');
    s.release(); assert.ok(!existsSync(pkg), 'no package before the pin: none after it, cycle.ts builds one');
    writeFileSync(pkg, 'start');
    s.install('ts3agent.package.a'); s.install('ts3agent.package.b'); assert.equal(now(), 'B');
    s.release(); assert.equal(now(), 'start', 'pinned, pinned, unpinned: the starting agent, not the first pin');
    writeFileSync(pkg, 'rebuilt'); assert.equal(s.release(), undefined); assert.equal(now(), 'rebuilt', 'a second unpinned job keeps its own rebuild');
    s.install('ts3agent.package.a'); s.release(); assert.equal(now(), 'rebuilt', 'backed up per change: in step with .built');
    const strict = slot(true);
    strict.install('ts3agent.package.a'); strict.release();
    assert.throws(() => strict.install('ts3agent.package.b'), /agentPackage ts3agent\.package\.b not registered in builds\.json .*\(refused before touching the game\)/, 'unregistered pin on a gate or release queue');
    put('ts3agent.package.a', 'other'); assert.throws(() => s.install('ts3agent.package.a'), /is not ts3agent\.package\.a of builds\.json .*refused before/);
    assert.throws(() => s.install('ts3agent.package.c'), /agentPackage missing: ts3agent\.package\.c \(refused before/);
    assert.equal(now(), 'rebuilt', 'a refused pin leaves build/ alone'); assert.equal(s.release(), undefined);
    await cycleCheck(join(d, 'root'));
  } finally { rmSync(d, { recursive: true, force: true }); }
  // queue.ts cannot run without a game: its one job start and its end are checked as text
  const qu = readFileSync(join(import.meta.dirname, 'queue.ts'), 'utf8');
  assert.match(qu, /if \(j\.agentPackage\) log\([^\n]*agentPkg\.install\(j\.agentPackage\)[^\n]*\n\s*else \{[^\n]*agentPkg\.release\(\)/, 'queue.ts: an unpinned job releases the pin');
  assert.equal(qu.split('agentPkg.release()').length, 3, 'queue.ts: released at an unpinned job and at the queue end');
  assert.match(qu, /const restartCycle = [^\n]*restartPinned\(j\.agentPackage && resolve\(ROOT, j\.agentPackage\)/, 'queue.ts: the pin goes to cycle.ts');
  assert.equal(qu.split("'--restart']").length, 2, 'queue.ts: every cycle.ts --restart goes through restartCycle');
}

if (import.meta.main) {
  if (!process.argv.includes('--self-check')) { console.log('node tools/harness/agent-pin.ts --self-check'); process.exit(2); }
  await selfCheck();
  console.log('agent-pin self-check OK');
}
