// node tools/selftest/cloudwarm/covmut.ts [--only <id,id>] [--list]: mutation check of [MonoJit] CloudWarm (docs/396 §5) against the native
// selftest. Each mutant flips one decision (or drops one statement) of the new code in a copy of native/ts3native; the selftest built
// from it must fail (killed). A mutant whose copy does not compile is "stillborn" (anchor or syntax: fix the mutant). Branch coverage
// is read off the same table: a decision counts as covered on a side when the mutant forcing the other side is killed.
// Windows + Visual Studio C++ x86 tools (as native/ts3native/build.cmd); ~1-2 min a mutant. Each copy sits at native/cwcovmut-<id> (the
// sources include ../worldimage) and is removed after its run; results in build/selftest/cwcovmut/result.txt.
import { execFileSync } from 'node:child_process';
import { copyFileSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'native', 'ts3native'), OUT = join(ROOT, 'build', 'selftest', 'cwcovmut');
// id, the decision it attacks, anchor (must occur once in monojit.cpp), replacement
export const MUTANTS: [string, string, string, string][] = [
  ['defer-off', 'JitOne: queue when no world / no first tick / another thread (true side)', 'if (cw && (!g_jitSimTid ||', 'if (false && cw && (!g_jitSimTid ||'],
  ['defer-always', 'JitOne: queue (false side: in play on the sim thread compiles at once)', 'if (cw && (!g_jitSimTid ||', 'if (cw || (!g_jitSimTid ||'],
  ['thread-refuse', 'JitOne: another thread refuses a warm body', '&& !cw) return "another thread";', ') return "another thread";'],
  ['queue-dedupe', 'JitCwQueue: queued already', 'if (g_jitCwPend[i].rm == rm) return NULL;', 'if (false) return NULL;'],
  ['queue-compact', 'JitCwQueue: compaction of the drained front', 'if (g_jitCwPendN == JIT_CW_PEND && g_jitCwPendHead) {', 'if (false) {'],
  ['queue-full', 'JitCwQueue: the cap', 'if (g_jitCwPendN == JIT_CW_PEND) return g_jitCwFull++, "CloudWarm queue full";', 'if (false) return g_jitCwFull++, "CloudWarm queue full";'],
  ['done-used', 'JitCwDone: the warm KB taken', 'g_jitCwUsed += g_jitCodeUsed - used0, g_jitCwMeth++;', 'g_jitCwMeth++;'],
  ['done-refused', 'JitCwDone: a refusal counts', 'if (why) { g_jitCwRefused++; return; }', 'if (why) { return; }'],
  ['done-split', 'JitCwDone: drained vs first call', 'if (drained) g_jitCwDrained++', 'if (!drained) g_jitCwDrained++'],
  ['done-loadus', 'JitCwDone: the load-screen clock only with no world', 'if (!JitCwWorldUp()) g_jitCwLoadUs += us;', 'if (JitCwWorldUp()) g_jitCwLoadUs += us;'],
  ['hold-kb', 'JitCompile: general bodies leave the unused warm KB', 'const size_t cwHold = !g_jitCwNow && g_jitCwBytes > g_jitCwUsed', 'const size_t cwHold = false && g_jitCwBytes > g_jitCwUsed'],
  ['hold-kb-warm', 'JitCompile: a warm body is not held by its own reserve', 'const size_t cwHold = !g_jitCwNow && g_jitCwBytes > g_jitCwUsed', 'const size_t cwHold = g_jitCwBytes > g_jitCwUsed'],
  ['hold-slots', 'JitCompile: general bodies leave the unused warm slots', 'if (!g_jitCwNow && g_jitCwSlots > g_jitCwMeth && g_jitMethN >=', 'if (false && g_jitCwSlots > g_jitCwMeth && g_jitMethN >='],
  ['warm-kb', 'JitCompile: warm bodies stop at their own KB', 'if (g_jitCwNow && g_jitCwUsed >= g_jitCwBytes) return "CloudWarm KB used up";', 'if (false) return "CloudWarm KB used up";'],
  ['key-dot', 'JitCwKey: a suffix starts at a dot', "if (p != full && p[-1] != '.') continue;", 'if (false) continue;'],
  ['key-switch', 'JitCwKey: off = no key', 'if (!g_jitCw) return false;\n    for (const char* p', 'for (const char* p'],
  ['hash-rows', 'JitHashKnown: the warm rows', 'for (int i = 0; g_jitCw && i < g_jitCwRowCnt; i++)\n        if (g_jitCwRowP[i].size', 'for (int i = 0; false && i < g_jitCwRowCnt; i++)\n        if (g_jitCwRowP[i].size'],
  ['norm-rows', 'JitCwNormHit: the warm normalized rows', 'for (int i = 0; g_jitCw && i < g_jitCwNormCnt; i++)', 'for (int i = 0; false && i < g_jitCwNormCnt; i++)'],
  ['drain-world', 'JitCwDrain: no world = nothing', 'if (!JitCwWorldUp()) { g_jitCwUpT0 = 0; return; }', 'if (false) { g_jitCwUpT0 = 0; return; }'],
  ['drain-reset', 'JitCwDrain: no world resets the delay clock', 'if (!JitCwWorldUp()) { g_jitCwUpT0 = 0; return; }', 'if (!JitCwWorldUp()) { return; }'],
  ['drain-delay', 'JitCwDrain: CloudWarmDelayMs', 'if (now - g_jitCwUpT0 < g_jitCwDelayMs) return;', ''],
  ['drain-empty', 'JitCwDrain: the queue reset when empty', 'g_jitCwEmptyLogged = true, g_jitCwPendHead = g_jitCwPendN = 0, JitCwSummary', 'g_jitCwEmptyLogged = true, JitCwSummary'],
  ["one-ban","JitCwOne: a FaultRecover ban","if (JitFrBanned(name)) return \"faulted earlier this session (FaultRecover)\";\n    for (int i = 0; i < g_jitMethN; i++) if (g_jitMeth[i].rm == rm) return NULL;\n    if (*g_jitForceJit","if (false) return \"faulted earlier this session (FaultRecover)\";\n    for (int i = 0; i < g_jitMethN; i++) if (g_jitMeth[i].rm == rm) return NULL;\n    if (*g_jitForceJit"],
  ["one-force","JitCwOne: ForceJIT","if (*g_jitForceJit != 0x75) return \"MonoPatcher ForceJIT is on\";\n    if (*(const DWORD*)(rm + 0x24)) return \"an EA native body (+0x24)\";\n    g_jitClauseOk = false, g_jitDomain = p.domain","if (false) return \"MonoPatcher ForceJIT is on\";\n    if (*(const DWORD*)(rm + 0x24)) return \"an EA native body (+0x24)\";\n    g_jitClauseOk = false, g_jitDomain = p.domain"],
  ["one-native","JitCwOne: an EA native body","if (*g_jitForceJit != 0x75) return \"MonoPatcher ForceJIT is on\";\n    if (*(const DWORD*)(rm + 0x24)) return \"an EA native body (+0x24)\";\n    g_jitClauseOk = false, g_jitDomain = p.domain","if (*g_jitForceJit != 0x75) return \"MonoPatcher ForceJIT is on\";\n    if (false) return \"an EA native body (+0x24)\";\n    g_jitClauseOk = false, g_jitDomain = p.domain"],
  ['one-dup', 'JitCwOne: compiled once', 'if (g_jitMeth[i].rm == rm) return NULL;\n    if (*g_jitForceJit != 0x75) return "MonoPatcher ForceJIT is on";\n    if (*(const DWORD*)(rm + 0x24))', 'if (false) return NULL;\n    if (*g_jitForceJit != 0x75) return "MonoPatcher ForceJIT is on";\n    if (*(const DWORD*)(rm + 0x24))'],
  ["init-kbcap","JitCwInit: CloudWarmKB at most a quarter of the region","if (g_jitCwBytes > g_jitCodeBytes / 4) g_jitCwBytes","if (false) g_jitCwBytes"],
  ["init-slotcap","JitCwInit: CloudWarmSlots at most a quarter of the table","slots > g_jitMethCap / 4 ? g_jitMethCap / 4 : slots","slots"],
  ["init-us","JitCwInit: CloudWarmUs clamped 50-5000","(DWORD)(us < 50 ? 50 : us > 5000 ? 5000 : us)","(DWORD)us"],
  ["init-on","JitCwInit: CloudWarm=1 turns it on","JitCwSetBuild();\n    g_jitCw = true;","JitCwSetBuild();\n    g_jitCw = false;"],
  ['listed', 'JitListed: the warm keys', 'if (!hit) hit = JitCwKey(full);', ''],
];

function vcCmd(dir: string, exe: string): string {
  return ['@echo off', 'for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\\Microsoft Visual Studio\\Installer\\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"',
    'call "%VSDIR%\\VC\\Auxiliary\\Build\\vcvars32.bat" >nul || exit /b 9', `cd /d "${dir}"`,
    `cl /nologo /O2 /MT /W3 /wd4505 /Fo"${dir}\\obj\\\\" /Fe"${exe}" selftest.cpp kernel32.lib /link /BASE:0x20000000 >"${dir}\\cl.log" 2>&1 || exit /b 8`, ''].join('\r\n');
}
function runOne(id: string, src: string): 'killed' | 'survived' | 'stillborn' {
  const dir = join(ROOT, 'native', `cwcovmut-${id}`);
  mkdirSync(join(dir, 'obj'), { recursive: true });
  for (const f of readdirSync(SRC)) if (!/\.(exe|obj|pdb|asi|lib|exp|map|ilk|log)$/i.test(f) && statSync(join(SRC, f)).isFile()) copyFileSync(join(SRC, f), join(dir, f));
  writeFileSync(join(dir, 'monojit.cpp'), src);
  const exe = join(dir, 'selftest.exe'), cmd = join(dir, 'b.cmd');
  writeFileSync(cmd, vcCmd(dir, exe));
  try { execFileSync('cmd.exe', ['/c', cmd], { windowsHide: true, stdio: 'ignore', timeout: 900000 }); } catch { copyFileSync(join(dir, 'cl.log'), join(OUT, `${id}-cl.log`)); rmSync(dir, { recursive: true, force: true }); return 'stillborn'; }
  try { execFileSync(exe, ['--monojit'], { cwd: dir, windowsHide: true, stdio: 'ignore', timeout: 900000 }); return 'survived'; } catch { return 'killed'; } finally { if (!process.env.CWCOVMUT_KEEP) rmSync(dir, { recursive: true, force: true }); }
}

const argv = process.argv.slice(2);
if (argv.includes('--list')) { for (const m of MUTANTS) console.log(`${m[0].padEnd(14)} ${m[1]}`); process.exit(0); }
const only = argv.includes('--only') ? argv[argv.indexOf('--only') + 1].split(',') : null;
const base = readFileSync(join(SRC, 'monojit.cpp'), 'utf8').replace(/\r\n/g, '\n');
const bad = MUTANTS.filter(([, , a]) => base.split(a).length !== 2).map(m => m[0]);
if (bad.length) { console.log(`anchor not found exactly once: ${bad.join(', ')}`); process.exit(2); }
mkdirSync(OUT, { recursive: true });
const t0 = Date.now(), res: string[] = [];
const b = only && !argv.includes('--baseline') ? 'skipped' : runOne('baseline', base);
if (b !== 'survived' && b !== 'skipped') { console.log(`baseline: ${b} (the unmutated selftest must pass)`); process.exit(1); }
let killed = 0, n = 0;
for (const [id, what, a, r] of MUTANTS) {
  if (only && !only.includes(id)) continue;
  const v = runOne(id, base.replace(a, r));
  n++, killed += v === 'killed' ? 1 : 0;
  res.push(`${v.padEnd(9)} ${id.padEnd(14)} ${what}`);
  console.log(res.at(-1));
}
const line = `cloudwarm covmut: ${killed}/${n} killed (baseline ${b}), ${Math.round((Date.now() - t0) / 1000)} s`;
console.log(line);
writeFileSync(join(OUT, 'result.txt'), [...res, line, ''].join('\n'));
process.exitCode = killed === n ? 0 : 1;
