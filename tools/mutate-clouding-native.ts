// Mutation run for the native clouded units (docs/393): mutates one of native/ts3native/clouded*.cpp/.inl at a time,
// builds selftest.exe of the tree (cl, ~1 min) and runs `selftest.exe --clouded`; a mutant is killed when that fails.
//   node tools/mutate-clouding-native.ts --tree <repo root> [--n 5] [--only <regex>] [--out <json>]
//   node tools/mutate-clouding-native.ts --self-check   result mapping and file restore; needs no compiler
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { mutants, sample } from './mutate-clouding.ts';

const { values: v } = parseArgs({ options: { tree: { type: 'string' }, n: { type: 'string' }, only: { type: 'string' }, out: { type: 'string' }, 'self-check': { type: 'boolean' } } });
type Result = 'pass' | 'killed' | 'invalid';
// exit 2 = did not compile, a timeout = no answer: neither counts as a killed mutant
const failed = (e: any): Result => e.status === 2 || e.code === 'ETIMEDOUT' ? 'invalid' : 'killed';
function mutateFile(p: string, file: string, n: number, build: () => Result) {
  const orig = readFileSync(p, 'utf8'), eol = orig.includes('\r\n') ? '\r\n' : '\n', lines = orig.split(/\r?\n/);
  const r = { file, killed: 0, survived: 0, invalid: 0, survivors: [] as string[] };
  try {
    let done = 0;
    for (const m of sample(mutants(orig), n * 3, 777)) {
      if (done >= n) break;
      const l2 = lines.slice(); l2[m.line] = m.text; writeFileSync(p, l2.join(eol));
      const s = build();
      if (s === 'invalid') { r.invalid++; continue; }
      done++;
      if (s === 'killed') r.killed++; else { r.survived++; r.survivors.push(`${m.line + 1}:${m.op}: ${lines[m.line].trim().slice(0, 90)}`); }
    }
  } finally { writeFileSync(p, orig); }
  return r;
}

if (v['self-check']) {
  const exits = (code: string, timeout?: number): Result => { try { execFileSync(process.execPath, ['-e', code], { stdio: 'pipe', windowsHide: true, timeout }); return 'pass'; } catch (e) { return failed(e); } };
  assert.equal(exits('process.exit(1)'), 'killed'); assert.equal(exits('process.exit(2)'), 'invalid');
  assert.equal(exits('setInterval(() => {}, 1000)', 300), 'invalid', 'a hung mutant is not a kill');
  const d = mkdtempSync(join(tmpdir(), 'mutnat-')), p = join(d, 'a.cpp');
  try {
    const src = 'bool f(int a, int b) {\r\n  if (a == 1 && b != 2) return true;\r\n  return false;\r\n}\r\n';
    writeFileSync(p, src);
    const seen: string[] = [], answers: Result[] = ['invalid', 'killed', 'pass', 'killed'];
    const r = mutateFile(p, 'a.cpp', 3, () => { seen.push(readFileSync(p, 'utf8')); return answers[seen.length - 1]; });
    assert.deepEqual([r.killed, r.survived, r.invalid, r.survivors.length, seen.length], [2, 1, 1, 1, 4]);
    assert.ok(seen.every(s => s !== src && s.split('\r\n').length === 5), 'each build sees one mutant, line ends kept');
    assert.equal(readFileSync(p, 'utf8'), src, 'restored after a run');
    assert.throws(() => mutateFile(p, 'a.cpp', 3, () => { throw new Error('stop'); }), /stop/);
    assert.equal(readFileSync(p, 'utf8'), src, 'restored after an error');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('mutate-clouding-native self-check ok');
  process.exit(0);
}

const tree = resolve(v.tree ?? '.'), N = Number(v.n ?? 5);
const dir = join(tree, 'native', 'ts3native'), tmp = join(tmpdir(), 'mutnat'); mkdirSync(tmp, { recursive: true });
const vsw = join(process.env['ProgramFiles(x86)'] ?? '', 'Microsoft Visual Studio', 'Installer', 'vswhere.exe');
const vs = execFileSync(vsw, ['-latest', '-products', '*', '-requires', 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], { windowsHide: true, encoding: 'utf8' }).trim();
const cmd = join(tmp, 'b.cmd');
const P = (f: string) => join(tmp, f);
writeFileSync(cmd, ['@echo off', `call "${join(vs, 'VC', 'Auxiliary', 'Build', 'vcvars32.bat')}" >nul || exit /b 1`, `cd /d "${dir}"`,
  `cl /nologo /O1 /MT /W3 /wd4505 /wd4127 /wd4702 /Fo${P('x.obj')} /Fe${P('selftest.exe')} selftest.cpp kernel32.lib /link /BASE:0x20000000 >${P('cl.log')} 2>&1 || exit /b 2`,
  `${P('selftest.exe')} --clouded >${P('run.log')} 2>&1 || exit /b 1`].join(String.fromCharCode(13, 10)) + String.fromCharCode(13, 10));
const build = (): Result => { try { execFileSync('taskkill', ['/F', '/IM', 'selftest.exe'], { windowsHide: true, stdio: 'ignore' }); } catch {} /* a hung mutant (killed with its cmd parent only) would lock selftest.exe and fail every later link */ try { execFileSync('cmd.exe', ['/c', cmd], { stdio: 'pipe', timeout: 120000, windowsHide: true }); return 'pass'; } catch (e: any) { return failed(e); } };
console.log('baseline:', build());
const files = ['clouded.cpp', 'clouded-recskip.inl', 'clouded-recskip-ops.inl', 'clouded-sliced.inl', 'clouded-sliced-ops.inl', 'clouded-destroyrec.inl', 'clouded-stubs.inl', 'clouded-offload.inl', 'clouded-carry.inl'].filter(f => !v.only || new RegExp(v.only).test(f));
const res: any[] = [];
for (const f of files) {
  const r = mutateFile(join(dir, f), f, N, build);
  console.log(`${f}: ${r.killed}/${r.killed + r.survived} killed (${r.invalid} invalid)`);
  res.push(r);
}
if (v.out) writeFileSync(v.out, JSON.stringify(res, null, 1));
