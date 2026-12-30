// One-time check of the build laptop before the R7 poller is installed (docs/1022 §6): Windows edition and build, the Windows
// Sandbox feature, virtualization, free disk, node / git / csc / tar for the Sandbox run, both reference folders, the REA
// projects, the busy-guard files and the token file. Reads only; changes nothing. One line per check: OK | WARN | FAIL.
//   node tools/ci/preflight.ts [--config <probe-out/ci/config.json>]     exit 1 when a check FAILs
//   node tools/ci/preflight.ts --self-check                              fakes only (runs on Linux)
// mutant: ["Home edition accepted", "EDITIONS.includes(ed)", "true"]
// mutant: ["old Windows build accepted", "build >= 19041", "build >= 0"]
// mutant: ["missing reference DLL ignored", "const miss = REFS.filter(r => !p.exists(join(dir, `${r}.dll`)));", "const miss: string[] = [];"]
// mutant: ["low disk accepted", "free >= MIN_FREE_GB", "free >= 0"]
// mutant: ["old node accepted", "maj > 22 || (maj === 22 && min >= 18)", "maj > 0"]
// mutant: ["elevated run not flagged", "if (p.elevated())", "if (false)"]
// mutant: ["wsb CLI claimed from the build number", "const wsb = p.ps(WSB_CHECK).trim() === 'yes';", "const wsb = build >= 26100;"]
// mutant: ["host git not checked", "add(p.exists(cfg.git) ? 'OK' : 'FAIL', 'git for the mirror'", "add('OK', 'git for the mirror'"]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync, statfsSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { busyNow, ciPaths, type Config, configWarnings, parseConfig, type Proc, TOKEN } from './ci-common.ts';
import { mapsProblem, sandboxMaps } from './mod-poller.ts';

// the reference assemblies tools/setup/build-fixes.ts compiles against (its REFS list)
export const REFS = ['mscorlib', 'System', 'System.Xml', 'ScriptCore', 'SimIFace', 'Sims3Metadata', 'Sims3GameplaySystems', 'Sims3GameplayObjects', 'Sims3StoreObjects', 'UI'];
// Windows Sandbox needs Pro, Enterprise or Education (and their variants); Home has no Sandbox
export const EDITIONS = ['Professional', 'ProfessionalWorkstation', 'ProfessionalEducation', 'Enterprise', 'EnterpriseS', 'Education', 'ServerRdsh'];
export const MIN_FREE_GB = 15;   // tools/harness/cleanup.ts gate refuses below 15 GB; a run needs about 1 GB more
// `reg query ... /v EditionID` prints "    EditionID    REG_SZ    Professional"
export const REG_LINE = /^\s*(\w+)\s+REG_(?:SZ|DWORD)\s+(\S+)\s*$/m;
export const NODE_VER = /^v(\d+)\.(\d+)\.(\d+)\s*$/;
// the wsb CLI is there only once the Sandbox feature is on, whatever the build: ask PowerShell, never infer it from the build number
export const WSB_CHECK = "if (Get-Command wsb -ErrorAction SilentlyContinue) { 'yes' } else { 'no' }";

export type Probe = {
  reg: (name: string) => string;   // `reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v <name>` output
  ps: (expr: string) => string;    // a fixed PowerShell expression's output
  exists: (p: string) => boolean; freeGB: (p: string) => number; nodeVersion: (exe: string) => string;
  read: (p: string) => string | null; token: () => string; elevated: () => boolean; procs: () => Proc[];
  busy: () => string[];            // ci-common busyNow with the real harness files
  queueDir: string; ciDir: string;
};
type Line = { s: 'OK' | 'WARN' | 'FAIL'; what: string; detail: string };

export function preflight(cfg: Config, p: Probe): Line[] {
  const L: Line[] = [], add = (s: Line['s'], what: string, detail: string) => L.push({ s, what, detail });
  const reg = (n: string) => REG_LINE.exec(p.reg(n))?.[2] ?? '';
  const ed = reg('EditionID'), build = Number(reg('CurrentBuild'));
  add(EDITIONS.includes(ed) ? 'OK' : 'FAIL', 'Windows edition', ed || 'unknown');
  add(build >= 19041 ? (build >= 22621 ? 'OK' : 'WARN') : 'FAIL', 'Windows build', `${build || 'unknown'} (19041+ needed, 22621+ tested by others)`);
  add(p.exists('C:\\Windows\\System32\\WindowsSandbox.exe') ? 'OK' : 'FAIL', 'Windows Sandbox feature', p.exists('C:\\Windows\\System32\\WindowsSandbox.exe') ? 'WindowsSandbox.exe present' : 'enable "Windows Sandbox" in Windows Features (admin, reboot)');
  const wsb = p.ps(WSB_CHECK).trim() === 'yes';
  add(wsb ? 'OK' : 'WARN', 'wsb CLI', wsb ? 'Get-Command wsb found it (fallback launcher)' : 'Get-Command wsb found nothing: only WindowsSandbox.exe can start a run (fallback missing)');
  const virt = p.ps('(Get-CimInstance Win32_Processor | Select-Object -First 1).VirtualizationFirmwareEnabled').trim(), hyp = p.ps('(Get-CimInstance Win32_ComputerSystem).HypervisorPresent').trim();
  add(hyp === 'True' || virt === 'True' ? 'OK' : 'FAIL', 'virtualization', `firmware ${virt || '?'}, hypervisor present ${hyp || '?'}`);
  const free = p.freeGB(p.ciDir);
  add(free >= MIN_FREE_GB ? 'OK' : 'FAIL', 'free disk', `${free.toFixed(1)} GB on the probe-out/ci drive (${MIN_FREE_GB} GB minimum)`);
  const node = join(cfg.toolsDir, 'node', 'node.exe'), nv = p.exists(node) ? p.nodeVersion(node) : '';
  const m = NODE_VER.exec(nv), maj = Number(m?.[1] ?? 0), min = Number(m?.[2] ?? 0);
  add(m && (maj > 22 || (maj === 22 && min >= 18)) ? 'OK' : 'FAIL', 'node for the Sandbox', m ? `${nv.trim()} in <tools>\\node (22.18+ runs .ts)` : 'no <tools>\\node\\node.exe (unzip the official node-v22 win-x64 zip there)');
  add(p.exists(join(cfg.toolsDir, 'git', 'cmd', 'git.exe')) ? 'OK' : 'WARN', 'git for the Sandbox', p.exists(join(cfg.toolsDir, 'git', 'cmd', 'git.exe')) ? 'PortableGit in <tools>\\git' : 'no <tools>\\git\\cmd\\git.exe: self-checks that call git or bash will FAIL in the Sandbox');
  add(p.exists('C:\\Windows\\Microsoft.NET\\Framework\\v4.0.30319\\csc.exe') ? 'OK' : 'FAIL', 'csc', '.NET Framework 4 csc.exe (the Sandbox runs the host\'s own Windows image)');
  add(p.exists('C:\\Windows\\System32\\tar.exe') ? 'OK' : 'FAIL', 'tar', 'C:\\Windows\\System32\\tar.exe extracts the git archive (by absolute path, never PATH)');
  add(p.exists(cfg.git) ? 'OK' : 'FAIL', 'git for the mirror', p.exists(cfg.git) ? 'config git present (used by absolute path)' : 'config "git" not found: the poller never takes git from PATH');
  const refs = (what: string, dir: string | undefined, need: boolean) => {
    if (!dir) { add(need ? 'FAIL' : 'WARN', what, 'not configured: that edition is SKIP in every run'); return; }
    const miss = REFS.filter(r => !p.exists(join(dir, `${r}.dll`)));
    add(miss.length ? 'FAIL' : 'OK', what, miss.length ? `missing ${miss.join(', ')}` : `${REFS.length} reference DLLs present`);
  };
  refs('Steam 1.67 reference folder', cfg.steamRefDir, true); refs('EA 1.69 reference folder', cfg.eaRefDir, false);
  for (const w of configWarnings(cfg)) add('WARN', 'host identity', w);
  if (!cfg.rea) add('WARN', 'REA', 'no rea section: rea-runner answers every request "not set up"');
  else {
    add(p.exists(cfg.rea.headless) ? 'OK' : 'FAIL', 'Ghidra headless', p.exists(cfg.rea.headless) ? 'analyzeHeadless present' : 'not found');
    for (const ed of ['steam167', 'ea169', 'retail167'] as const) {
      const e = cfg.rea.editions[ed];
      if (!e) { add('WARN', `REA ${ed}`, ed === 'ea169' ? 'no project: answers "needs Lenovo" until it arrives' : 'no project: answers "not available here"'); continue; }
      const gpr = p.exists(join(e.project, `${e.name}.gpr`)), ix = !e.managedIndex || p.exists(e.managedIndex);
      add(gpr && ix ? 'OK' : 'FAIL', `REA ${ed}`, `${gpr ? 'Ghidra project found' : `no ${e.name}.gpr in the project folder`}; ${e.managedIndex ? (ix ? 'managed index found' : 'managed index missing') : 'no managed index (il-* queries answer "not set up")'}`);
    }
  }
  const qok = p.exists(join(p.queueDir, 'owners'));
  add(qok ? 'OK' : 'FAIL', 'busy-guard folder', qok ? 'TS3_QUEUE_DIR has owners\\ (the main checkout\'s queue folder, readable by this user)' : 'TS3_QUEUE_DIR has no owners\\ folder, or this user cannot read it: the poller stays busy');
  const present = ['hold', 'job-running', 'main.lock', 'chain-run.lock', 'night-chain.lock'].filter(f => p.exists(join(p.queueDir, f)));
  const b = p.busy();
  add('OK', 'busy guard', `${b.length ? `busy now: ${b.join('; ')}` : 'idle now'}${present.length ? ` (present: ${present.join(', ')})` : ''}; process list ${p.procs().length} entries`);
  const tok = p.token().trim();
  add(TOKEN.test(tok) ? 'OK' : 'FAIL', 'token', TOKEN.test(tok) ? 'fine-grained PAT present (scope: dev repo only, issues read/write, contents read)' : 'TS3_CI_TOKEN unset or not a GitHub PAT');
  const probeRun = join(p.ciDir, 'runs', 'preflight');
  const mp = mapsProblem(sandboxMaps({ src: join(probeRun, 'src'), out: join(probeRun, 'out'), stage: join(probeRun, 'stage'), tools: cfg.toolsDir, steamRef: cfg.steamRefDir, eaRef: cfg.eaRefDir }), cfg.tokenFile, p.ciDir);
  add(mp ? 'FAIL' : 'OK', 'Sandbox maps', mp ?? 'five read-only maps, one writable, none reaches the token or probe-out/ci');
  if (p.elevated()) add('WARN', 'user', 'running elevated: the scheduled task should run as the separate low-rights user');
  else add('OK', 'user', 'not elevated');
  return L;
}

export function selfCheck(): void {
  assert.equal(REG_LINE.exec('\r\nHKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\r\n    EditionID    REG_SZ    Professional\r\n')?.[2], 'Professional');
  assert.equal(REG_LINE.exec('    CurrentBuild    REG_SZ    26100\r\n')?.[2], '26100');
  assert.equal(REG_LINE.exec('ERROR: The system was unable to find the specified registry key or value.'), null);
  assert.ok(NODE_VER.test('v22.18.0\n') && !NODE_VER.test('22.18.0') && !NODE_VER.test('v22.x'));
  // paths of this platform (the build laptop runs selftest-all on Windows)
  const win = process.platform === 'win32', X = (...q: string[]) => join(win ? 'C:\\' : '/', ...q), S = X('refs', 'steam'), E = X('refs', 'ea'), T = X('ci-tools'), G = X('g');
  const cfg = parseConfig(JSON.stringify({ repo: 'o/r', pr: 3, git: join(T, 'git', 'cmd', 'git.exe'), steamRefDir: S, eaRefDir: E, toolsDir: T, tokenFile: X('secret', 'token'),
    rea: { headless: join(G, 'analyzeHeadless.bat'), editions: { steam167: { project: join(G, 'proj'), name: 'TS3', program: 'TS3W.exe', managedIndex: join(G, 'index.json') } } } }), win ? 'win32' : 'linux');
  const Q = X('r', 'probe-out', 'queue');
  const have = new Set(['C:\\Windows\\System32\\WindowsSandbox.exe', 'C:\\Windows\\Microsoft.NET\\Framework\\v4.0.30319\\csc.exe', 'C:\\Windows\\System32\\tar.exe',
    join(T, 'node', 'node.exe'), join(T, 'git', 'cmd', 'git.exe'), join(G, 'analyzeHeadless.bat'), join(G, 'proj', 'TS3.gpr'), join(G, 'index.json'), Q, join(Q, 'owners'), join(Q, 'hold'),
    ...REFS.map(r => join(S, `${r}.dll`)), ...REFS.map(r => join(E, `${r}.dll`))]);
  const probe = (over: Partial<Probe> = {}): Probe => ({
    reg: n => n === 'EditionID' ? '    EditionID    REG_SZ    Professional' : '    CurrentBuild    REG_SZ    26100', ps: e => e === WSB_CHECK ? 'yes\r\n' : 'True\r\n',
    exists: f => have.has(f), freeGB: () => 120, nodeVersion: () => 'v22.18.0\n', read: () => null, token: () => 'github_pat_' + 'A'.repeat(40), elevated: () => false, procs: () => [],
    busy: () => [], queueDir: Q, ciDir: X('r', 'probe-out', 'ci'), ...over });
  const fails = (L: Line[]) => L.filter(l => l.s === 'FAIL').map(l => l.what);
  const ok = preflight(cfg, probe());
  assert.deepEqual(fails(ok), [], JSON.stringify(ok.filter(l => l.s !== 'OK')));
  assert.ok(ok.some(l => l.what === 'busy guard' && l.detail.includes('present: hold')));
  assert.ok(ok.some(l => l.what === 'REA ea169' && l.s === 'WARN' && l.detail.includes('needs Lenovo')));
  assert.deepEqual(fails(preflight(cfg, probe({ reg: n => n === 'EditionID' ? '    EditionID    REG_SZ    Core' : '    CurrentBuild    REG_SZ    26100' }))), ['Windows edition']);
  assert.deepEqual(fails(preflight(cfg, probe({ reg: n => n === 'EditionID' ? '    EditionID    REG_SZ    Enterprise' : '    CurrentBuild    REG_SZ    18363' }))), ['Windows build']);
  assert.deepEqual(fails(preflight(cfg, probe({ ps: e => e === WSB_CHECK ? 'yes' : 'False' }))), ['virtualization']);
  // wsb: Get-Command, never the build number (the Alienware: build 26300, Sandbox off, no wsb on PATH)
  const noWsb = preflight(cfg, probe({ ps: e => e === WSB_CHECK ? 'no\r\n' : 'True' }));
  assert.ok(noWsb.some(l => l.what === 'wsb CLI' && l.s === 'WARN') && !noWsb.some(l => /wsb\.exe CLI available/.test(l.detail)), JSON.stringify(noWsb));
  assert.ok(ok.some(l => l.what === 'wsb CLI' && l.s === 'OK'));
  assert.equal(WSB_CHECK, "if (Get-Command wsb -ErrorAction SilentlyContinue) { 'yes' } else { 'no' }");
  assert.deepEqual(fails(preflight(cfg, probe({ exists: f => have.has(f) && f !== cfg.git }))), ['git for the mirror']);
  assert.deepEqual(fails(preflight(cfg, probe({ exists: f => have.has(f) && f !== join(Q, 'owners') }))), ['busy-guard folder']);
  assert.deepEqual(fails(preflight(cfg, probe({ freeGB: () => 9.5 }))), ['free disk']);
  assert.deepEqual(fails(preflight(cfg, probe({ nodeVersion: () => 'v22.17.1' }))), ['node for the Sandbox']);
  assert.deepEqual(fails(preflight(cfg, probe({ nodeVersion: () => 'v24.1.0' }))), []);
  assert.deepEqual(fails(preflight(cfg, probe({ exists: f => have.has(f) && f !== join(E, 'UI.dll') }))), ['EA 1.69 reference folder']);
  assert.deepEqual(fails(preflight(cfg, probe({ exists: f => have.has(f) && f !== 'C:\\Windows\\System32\\WindowsSandbox.exe' }))), ['Windows Sandbox feature']);
  assert.deepEqual(fails(preflight(cfg, probe({ token: () => 'hunter2' }))), ['token']);
  assert.deepEqual(fails(preflight({ ...cfg, tokenFile: join(T, 'token') }, probe())), ['Sandbox maps']);
  assert.equal(preflight(cfg, probe()).filter(l => l.what === 'host identity').length, 2, 'old config: host and prefixes warned');
  assert.equal(preflight({ ...cfg, host: 'x', prefixes: ['duet/**'] }, probe()).filter(l => l.what === 'host identity').length, 0);
  assert.ok(preflight(cfg, probe({ elevated: () => true })).some(l => l.what === 'user' && l.s === 'WARN'));
  assert.ok(preflight(cfg, probe({ exists: f => have.has(f) && f !== join(T, 'git', 'cmd', 'git.exe') })).some(l => l.what === 'git for the Sandbox' && l.s === 'WARN'));
  console.log('preflight self-check ok');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values } = parseArgs({ options: { 'self-check': { type: 'boolean' }, config: { type: 'string' } } });
  if (values['self-check']) selfCheck();
  else {
    if (process.platform !== 'win32') { console.error('preflight runs on the Windows build laptop (use --self-check elsewhere)'); process.exit(3); }
    const { realProcsWithOwners } = await import('./mod-poller.ts');
    const P = ciPaths(process.env, { isDir: d => { try { return statSync(d).isDirectory(); } catch { return false; } } });
    if ('why' in P) { console.log(`FAIL queue and CI folders: ${P.why}`); process.exit(1); }
    const { queueDir: QUEUE_DIR, mainRoot: MAIN_ROOT, ciDir: CI_DIR } = P;
    console.log(`OK   queue and CI folders: TS3_QUEUE_DIR is the main checkout's queue folder; TS3_CI_DIR set`);
    const { busyReasons } = await import('../harness/idle-watchdog.ts');
    const rp = await realProcsWithOwners();
    const cfg = parseConfig(readFileSync(values.config ?? join(CI_DIR, 'config.json'), 'utf8'));
    const sh = (cmd: string, args: string[]) => { try { return execFileSync(cmd, args, { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] }); } catch (x: any) { return `${x.stdout ?? ''}`; } };
    const procs = rp.procs();
    const L = preflight(cfg, {
      reg: n => sh('reg', ['query', 'HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion', '/v', n]),
      ps: e => sh('C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', e]), exists: existsSync,
      freeGB: p => { try { const s = statfsSync(existsSync(p) ? p : MAIN_ROOT); return (s.bavail * s.bsize) / 2 ** 30; } catch { return 0; } },
      nodeVersion: exe => sh(exe, ['--version']), read: p => { try { return readFileSync(p, 'utf8'); } catch { return null; } }, token: () => process.env.TS3_CI_TOKEN ?? '',
      elevated: () => { try { execFileSync('net', ['session'], { stdio: 'ignore', windowsHide: true }); return true; } catch { return false; } },
      procs: () => procs, queueDir: QUEUE_DIR, ciDir: CI_DIR,
      busy: () => busyNow({ queueDir: QUEUE_DIR, mainRoot: MAIN_ROOT, ciDir: CI_DIR, procs, now: Date.now(), exists: existsSync, read: f => { try { return readFileSync(f, 'utf8'); } catch { return null; } },
        list: d => { try { return readdirSync(d); } catch { return []; } }, harnessBusy: busyReasons, allowedUtcHours: cfg.allowedUtcHours, me: rp.me }),
    });
    for (const l of L) console.log(`${l.s.padEnd(4)} ${l.what}: ${l.detail}`);
    process.exit(L.some(l => l.s === 'FAIL') ? 1 : 0);
  }
}
