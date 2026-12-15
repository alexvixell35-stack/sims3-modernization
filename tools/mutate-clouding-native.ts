// Mutation run for the native clouded units (docs/393): mutates one of native/ts3native/clouded*.cpp/.inl at a time,
// builds selftest.exe of the tree (cl, ~1 min) and runs `selftest.exe --clouded`; a mutant is killed when that fails.
//   node tools/mutate-clouding-native.ts --tree <repo root> [--n 5] [--only <regex>] [--out <json>]
import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { mutants, sample } from './mutate-clouding.ts';

const { values: v } = parseArgs({ options: { tree: { type: 'string' }, n: { type: 'string' }, only: { type: 'string' }, out: { type: 'string' } } });
const tree = resolve(v.tree ?? '.'), N = Number(v.n ?? 5);
const dir = join(tree, 'native', 'ts3native'), tmp = join(tmpdir(), 'mutnat'); mkdirSync(tmp, { recursive: true });
const vsw = join(process.env['ProgramFiles(x86)'] ?? '', 'Microsoft Visual Studio', 'Installer', 'vswhere.exe');
const vs = execFileSync(vsw, ['-latest', '-products', '*', '-requires', 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], { encoding: 'utf8' }).trim();
const cmd = join(tmp, 'b.cmd');
const P = (f: string) => join(tmp, f);
writeFileSync(cmd, ['@echo off', `call "${join(vs, 'VC', 'Auxiliary', 'Build', 'vcvars32.bat')}" >nul || exit /b 1`, `cd /d "${dir}"`,
  `cl /nologo /O1 /MT /W3 /wd4505 /wd4127 /wd4702 /Fo${P('x.obj')} /Fe${P('selftest.exe')} selftest.cpp kernel32.lib /link /BASE:0x20000000 >${P('cl.log')} 2>&1 || exit /b 2`,
  `${P('selftest.exe')} --clouded >${P('run.log')} 2>&1 || exit /b 1`].join(String.fromCharCode(13, 10)) + String.fromCharCode(13, 10));
const build = (): 'pass' | 'killed' | 'invalid' => { try { execFileSync('taskkill', ['/F', '/IM', 'selftest.exe'], { stdio: 'ignore' }); } catch {} /* a hung mutant (killed with its cmd parent only) would lock selftest.exe and fail every later link */ try { execFileSync('cmd.exe', ['/c', cmd], { stdio: 'pipe', timeout: 120000, windowsHide: true }); return 'pass'; } catch (e: any) { return e.status === 2 || e.code === 'ETIMEDOUT' ? 'invalid' : 'killed'; } };
console.log('baseline:', build());
const files = ['clouded.cpp', 'clouded-recskip.inl', 'clouded-recskip-ops.inl', 'clouded-sliced.inl', 'clouded-sliced-ops.inl', 'clouded-destroyrec.inl', 'clouded-stubs.inl', 'clouded-offload.inl', 'clouded-carry.inl'].filter(f => !v.only || new RegExp(v.only).test(f));
const res: any[] = [];
for (const f of files) {
  const p = join(dir, f), orig = readFileSync(p, 'utf8'), eol = orig.includes('\r\n') ? '\r\n' : '\n', lines = orig.split(/\r?\n/);
  const r: any = { file: f, killed: 0, survived: 0, invalid: 0, survivors: [] as string[] };
  try {
    let done = 0;
    for (const m of sample(mutants(orig), N * 3, 777)) {
      if (done >= N) break;
      const l2 = lines.slice(); l2[m.line] = m.text; writeFileSync(p, l2.join(eol));
      const s = build();
      if (s === 'invalid') { r.invalid++; continue; }
      done++;
      if (s === 'killed') r.killed++; else { r.survived++; r.survivors.push(`${m.line + 1}:${m.op}: ${lines[m.line].trim().slice(0, 90)}`); }
    }
  } finally { writeFileSync(p, orig); }
  console.log(`${f}: ${r.killed}/${r.killed + r.survived} killed (${r.invalid} invalid)`);
  res.push(r);
}
if (v.out) writeFileSync(v.out, JSON.stringify(res, null, 1));
