// Offline self-check of the kit benchmark runner (tools/player/ts3-kit/tools/TS3Bench.ps1, docs/315): its pure helpers, and an
// end-to-end mailbox round trip against a fake game built from the real ts3agent loader (Mailbox.cs, Dispatcher.cs, Json.cs),
// including the session_lock token rules. Windows (.NET Framework csc + Windows PowerShell 5.1, and pwsh 7 when installed).
//   node tools/selftest/kitbench/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { execFileSync as run, spawnSync } from 'node:child_process';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'kitbench-fakegame.exe');
const loader = join(ROOT, 'mods', 'ts3agent', 'src', 'loader');
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FakeGame.cs'),
  join(loader, 'Mailbox.cs'), join(loader, 'Dispatcher.cs'), join(loader, 'Json.cs')], { windowsHide: true, stdio: 'inherit' });
const kit = join(ROOT, 'tools', 'player');
const ps1 = join(kit, 'ts3-kit', 'tools', 'TS3Bench.ps1');
const hosts = ['powershell'];
try { run('pwsh', ['-NoProfile', '-Command', 'exit 0'], { stdio: 'ignore', timeout: 30000 }); hosts.push('pwsh'); } catch { /* PowerShell 7 not installed */ }
// stderr printed last, so the PowerShell message survives a tailed log
function ps(host: string, file: string, args: string[], env = process.env) {
  const r = spawnSync(host, ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', file, ...args], { env, stdio: ['ignore', 'inherit', 'pipe'], encoding: 'utf8', timeout: 120000, windowsHide: true });
  if (r.status === 0) return;
  console.error(`FAIL ${host} ${file} ${args.join(' ')} (exit ${r.status}${r.error ? `, ${r.error.message}` : ''})\n${r.stderr ?? ''}`);
  process.exit(1);
}
for (const h of hosts) {
  console.log(`-- ${h}`);
  ps(h, ps1, ['-SelfCheck', '-FakeTarget', exe]);
}
// Windows PowerShell 5.1 under a PowerShell 7 window (via cmd.exe): PS7's own modules come first on PSModulePath
if (hosts.includes('pwsh')) {
  console.log('-- powershell, PowerShell 7 PSModulePath');
  const ps7 = String(run('pwsh', ['-NoProfile', '-Command', 'Join-Path $PSHOME Modules'], { timeout: 30000 })).trim();
  const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => k.toLowerCase() !== 'psmodulepath'));
  env.PSModulePath = `${ps7};${join(process.env.SystemRoot!, 'System32', 'WindowsPowerShell', 'v1.0', 'Modules')}`;
  ps('powershell', ps1, ['-SelfCheck'], env);
  ps('powershell', join(kit, 'ts3-kit', 'tools', 'TS3Kit.ps1'), ['-Mode', 'SelfTest'], env);
  ps('powershell', join(kit, 'ts3fixes-doctor.ps1'), ['-SelfTest'], env);
} else console.log('SKIP PowerShell 7 PSModulePath case: pwsh 7 not installed');
