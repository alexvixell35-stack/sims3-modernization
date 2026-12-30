// Start a long-running command outside the claude process tree, with no visible window, output to a file; prints the pid (exit 1 = launch failed).
//   node tools/harness/detach.ts --out <file> [--cwd <dir>] -- <command> [args...]
// The command's tree gets hide-spawns.ts hideEnv(): child_process calls of node processes below default to windowsHide (no console pop-ups).
// Windows: WMI Win32_Process Create with ShowWindow=0 (the parent is WmiPrvSE, so a claude terminal restart does not kill it). It starts this script in
// --child mode, which runs the command with stdout and stderr in <file> and waits. WMI gives the child the system environment, not ours (user-level env
// vars are missing), so the child reads PERSONAL_GITHUB_TOKEN from HKCU\Environment and sets GH_TOKEN from it (Rodney 2026-12-20; never GITHUB_TOKEN, which is PostNord).
// Elsewhere: a plain detached spawn. node tools/harness/detach.ts --self-check
import { strict as assert } from 'node:assert';
import { execFileSync, spawn } from 'node:child_process';
import { childEnv } from './gh-dev.ts';
import { closeSync, openSync } from 'node:fs';
import { resolve } from 'node:path';
import { hideEnv } from './hide-spawns.ts';

/** CommandLineToArgvW-safe quoting. */
export const quote = (a: string) => (a !== '' && !/[\s"]/.test(a) ? a : `"${a.replace(/(\\*)"/g, '$1$1\\"').replace(/(\\+)$/, '$1$1')}"`);

const HERE = import.meta.filename;
const i = process.argv.indexOf('--');
const flag = (n: string) => { const k = process.argv.indexOf(n); return k >= 0 && k < (i < 0 ? 1e9 : i) ? process.argv[k + 1] : undefined; };

function selfCheck() {
  assert.equal(quote('a'), 'a');
  assert.equal(quote('a b'), '"a b"');
  assert.equal(quote('a"b'), '"a\\"b"');
  assert.equal(quote('C:\\x y\\'), '"C:\\x y\\\\"');
  assert.equal(quote(''), '""');
  assert.deepEqual([childEnv({ GITHUB_TOKEN: 'pn', GH_TOKEN: 'pn' }, () => 'me')].map(e => [e.GH_TOKEN, e.GITHUB_TOKEN, e.PERSONAL_GITHUB_TOKEN]), [['me', undefined, 'me']]);
  assert.equal(childEnv({ GITHUB_TOKEN: 'pn', GH_TOKEN: 'pn', PERSONAL_GITHUB_TOKEN: 'env' }, () => 'reg').GH_TOKEN, 'env');
  assert.equal(childEnv({ GITHUB_TOKEN: 'pn', GH_TOKEN: 'pn' }, () => undefined).GH_TOKEN, undefined); // no fallback to PostNord
  console.log('detach self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else if (i < 0 || !process.argv[i + 1] || !flag('--out')) { console.error('usage: node tools/harness/detach.ts --out <file> [--cwd <dir>] -- <command> [args...]'); process.exit(2); }
else {
  const out = resolve(flag('--out')!), cwd = resolve(flag('--cwd') ?? process.cwd()), cmd = process.argv.slice(i + 1);
  if (process.argv.includes('--child')) { // runs the command and waits; stdout/stderr go to the file
    const fd = openSync(out, 'a');
    const c = spawn(cmd[0], cmd.slice(1), { cwd, stdio: ['ignore', fd, fd], windowsHide: true, env: hideEnv(childEnv(process.env)) }); // hideEnv: every node process below hides its children by default
    c.on('error', e => { process.stderr.write(String(e)); process.exit(1); });
    c.on('exit', code => { closeSync(fd); process.exit(code ?? 1); });
  } else if (process.platform !== 'win32') {
    const fd = openSync(out, 'a');
    const c = spawn(cmd[0], cmd.slice(1), { cwd, stdio: ['ignore', fd, fd], detached: true, windowsHide: true, env: hideEnv(childEnv(process.env)) });
    c.on('error', e => { console.error(String(e)); process.exit(1); });
    c.on('spawn', () => { console.log(c.pid); c.unref(); closeSync(fd); });
  } else {
    const commandLine = [process.execPath, HERE, '--out', out, '--cwd', cwd, '--child', '--', ...cmd].map(quote).join(' ');
    const ps = '$s=New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ShowWindow=[uint16]0};'
      + '$r=Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{CommandLine=$env:DETACH_CL;CurrentDirectory=$env:DETACH_CWD;ProcessStartupInformation=$s};'
      + 'if($r.ReturnValue -ne 0){[Console]::Error.WriteLine("Create failed: "+$r.ReturnValue);exit 1};$r.ProcessId';
    try { process.stdout.write(execFileSync('powershell', ['-NoProfile', '-NonInteractive', '-Command', ps], { encoding: 'utf8', windowsHide: true, timeout: 30000, env: { ...process.env, DETACH_CL: commandLine, DETACH_CWD: cwd } })); } // selftest-pure-ok: spawn timeout option, not a clock read
    catch (e) { console.error(`detach: launch failed: ${(e as Error).message}`); process.exit(1); }
  }
}
