// Compiles native/ts3native/selftest.cpp and runs `selftest.exe --clouded` (exit 0 = pass). The check command for the `// mutant:` lines of
// clouded.cpp. Own folder and exe name, nothing on the machine is killed. Windows only (MSVC x86).
// A new exe can be silent for over a minute on its first run (Defender): slow, not hung.
//   node tools/selftest/bornensure/native-check.ts
import { spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest', 'bornnative');
mkdirSync(out, { recursive: true });
const vsw = join(process.env['ProgramFiles(x86)'] ?? '', 'Microsoft Visual Studio', 'Installer', 'vswhere.exe');
const vs = spawnSync(vsw, ['-latest', '-products', '*', '-requires', 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], { windowsHide: true, encoding: 'utf8' }).stdout?.trim();
if (!vs) { console.log('COMPILE FAIL: Visual Studio with the C++ tools not found'); process.exit(1); }
const cmd = join(out, 'b.cmd'), exe = join(out, 'bornnative.exe');
writeFileSync(cmd, ['@echo off', `call "${join(vs, 'VC', 'Auxiliary', 'Build', 'vcvars32.bat')}" >nul || exit /b 1`, `cd /d "${join(ROOT, 'native', 'ts3native')}"`,
  `cl /nologo /O1 /MT /W3 /wd4505 /wd4127 /wd4702 "/Fo${join(out, 'x.obj')}" "/Fe${exe}" selftest.cpp kernel32.lib /link /BASE:0x20000000 || exit /b 1`, ''].join('\r\n'));
const c = spawnSync('cmd.exe', ['/d', '/c', cmd], { windowsHide: true, encoding: 'utf8', timeout: 300000 });
if (c.status !== 0) { console.log('COMPILE FAIL\n' + (c.stdout ?? '').slice(-2000)); process.exit(1); }
const r = spawnSync(exe, ['--clouded'], { windowsHide: true, encoding: 'utf8', timeout: 400000, cwd: out });
console.log(((r.stdout ?? '') + (r.stderr ?? '')).split('\n').slice(-6).join('\n'));
if (r.error) console.log('run: ' + r.error.message);
process.exit(r.status === 0 ? 0 : 1);
