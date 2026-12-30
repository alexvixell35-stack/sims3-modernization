// Test-only repro steps run by the harness, not the game (repro.ts, recskip copy-fail queue, docs/370 sec. 57.10):
//   save_lock   {name, file?, maxS?}  opens one file inside <user>\Saves\<name>.sims3 with no sharing, so nothing else can read it: the save guard's full copy
//                                     of the old save then fails. file = a plain file name (default: the first file that is not .nhd). maxS caps the hold (default 300, max 900).
//   save_unlock {name}                releases it (waits until the file opens again)
// Only Repro-* scratch saves (scratch-files.ts rule); never a Baseline, Story or player save. Nothing is written, moved or deleted in the save.
// The lock lives in a small PowerShell holder process that ends on its own when the release marker appears, when this process is gone, or after maxS,
// so a failed job or a dead game cannot leave the file locked. Answers are strings for mustMatch: "savelock <name> <file> held" / "saveunlock <name> <file> released".
//   node tools/harness/save-lock.ts --self-test
import { spawn, type ChildProcess } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const held = new Map<string, { child: ChildProcess; marker: string; file: string }>();

// mutant: ["a non-scratch save can be locked", "if (!/^Repro-[A-Za-z0-9-]+$/.test(a.name ?? ''))", "if (false)"]
// mutant: ["a path in the file name is accepted", "if (!file || !/^[A-Za-z0-9][A-Za-z0-9._ -]*$/.test(file)", "if (!file || false"]
export function lockTarget(user: string, a: { name?: string; file?: string }): string {
  if (!/^Repro-[A-Za-z0-9-]+$/.test(a.name ?? '')) throw new Error(`save_lock: ${a.name} is no Repro-* scratch save name`);
  const dir = join(user, 'Saves', `${a.name}.sims3`);
  if (!existsSync(dir) || !statSync(dir).isDirectory()) throw new Error(`save_lock: ${a.name}.sims3 does not exist`);
  const file = a.file ?? readdirSync(dir).sort().find(f => !/\.nhd$/i.test(f) && statSync(join(dir, f)).isFile());
  if (!file || !/^[A-Za-z0-9][A-Za-z0-9._ -]*$/.test(file) || /\.\./.test(file)) throw new Error(`save_lock: bad or missing file ${JSON.stringify(file)}`);
  if (!statSync(join(dir, file), { throwIfNoEntry: false })?.isFile()) throw new Error(`save_lock: ${file} is not a file of ${a.name}.sims3`);
  return join(dir, file);
}

const HOLDER = `$p=$env:SL_PATH;$m=$env:SL_MARK;$s=[int]$env:SL_MAX;$pp=[int]$env:SL_PPID;$f=[IO.File]::Open($p,'Open','Read','None');[Console]::Out.WriteLine('LOCKED');[Console]::Out.Flush();$t=[Diagnostics.Stopwatch]::StartNew();while(-not(Test-Path -LiteralPath $m) -and $t.Elapsed.TotalSeconds -lt $s -and (Get-Process -Id $pp -ErrorAction SilentlyContinue)){Start-Sleep -Milliseconds 200};$f.Dispose()`;

function release(h: { marker: string }) { try { writeFileSync(h.marker, 'x'); } catch { /* the holder ends on its own */ } }
process.on('exit', () => { for (const h of held.values()) release(h); });

export async function saveLockStep(user: string, cmd: string, args: { name?: string; file?: string; maxS?: number } | undefined): Promise<{ ok: boolean; result?: string; error?: string }> {
  const a = args ?? {};
  try {
    if (cmd === 'save_lock') {
      if (held.has(a.name ?? '')) throw new Error(`save_lock: ${a.name} is already locked`);
      const path = lockTarget(user, a), file = path.split(/[\\/]/).at(-1)!;
      const marker = join(mkdtempSync(join(tmpdir(), 'savelock-')), 'release');
      const maxS = Math.min(900, Math.max(5, a.maxS ?? 300));
      const child = spawn('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', HOLDER], { env: { ...process.env, SL_PATH: path, SL_MARK: marker, SL_MAX: String(maxS), SL_PPID: String(process.pid) }, stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true });
      const ok = await new Promise<boolean>(res => { let out = ''; const to = setTimeout(() => res(false), 20000); child.stdout!.on('data', d => { out += d; if (out.includes('LOCKED')) { clearTimeout(to); res(true); } }); child.on('exit', () => res(false)); });
      if (!ok) { release({ marker }); throw new Error(`save_lock: the holder did not lock ${file}`); }
      held.set(a.name!, { child, marker, file });
      return { ok: true, result: `savelock ${a.name} ${file} held` };
    }
    const h = held.get(a.name ?? '');
    if (!h) throw new Error(`save_unlock: ${a.name} is not locked by this run`);
    release(h);
    await new Promise<void>(res => { if (h.child.exitCode !== null) res(); else { const to = setTimeout(() => res(), 10000); h.child.on('exit', () => { clearTimeout(to); res(); }); } });
    held.delete(a.name!);
    const p = lockTarget(user, { name: a.name, file: h.file });
    try { readFileSync(p); } catch (e) { throw new Error(`save_unlock: ${h.file} is still locked: ${e}`); }
    return { ok: true, result: `saveunlock ${a.name} ${h.file} released` };
  } catch (e) { return { ok: false, error: String((e as Error).message ?? e) }; }
}

if (process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const u = mkdtempSync(join(tmpdir(), 'savelock-self-'));
  try {
    const d = join(u, 'Saves', 'Repro-Lk.sims3');
    mkdirSync(d, { recursive: true });
    for (const x of ['Saves/Baseline-X.sims3', 'Saves/Repro-Lk.sims3/sub']) { mkdirSync(join(u, x), { recursive: true }); writeFileSync(join(u, x, 'b.dat'), 'B'); }
    writeFileSync(join(d, 'a.nhd'), 'N'); writeFileSync(join(d, 'b.dat'), 'B'); writeFileSync(join(d, 'c.dat'), 'C');
    assert.equal(lockTarget(u, { name: 'Repro-Lk' }), join(d, 'b.dat'), 'default: first file that is not .nhd');
    assert.equal(lockTarget(u, { name: 'Repro-Lk', file: 'c.dat' }), join(d, 'c.dat'));
    // these two exist on disk, so only the name rules refuse them
    assert.throws(() => lockTarget(u, { name: 'Baseline-X' }), /no Repro-\* scratch save name/);
    assert.throws(() => lockTarget(u, { name: 'Repro-Lk', file: 'sub/b.dat' }), /bad or missing file/);
    for (const bad of [{ name: 'ApexTest-Town' }, { name: 'Repro-Gone' }, { name: 'Repro-Lk', file: '..\\x' }, { name: 'Repro-Lk', file: 'nope.dat' }, {}]) assert.throws(() => lockTarget(u, bad), /save_lock/, JSON.stringify(bad));
    assert.equal((await saveLockStep(u, 'save_unlock', { name: 'Repro-Lk' })).ok, false, 'unlock without lock');
    if (process.platform === 'win32') {
      const r = await saveLockStep(u, 'save_lock', { name: 'Repro-Lk', maxS: 60 });
      assert.equal(r.result, 'savelock Repro-Lk b.dat held');
      assert.throws(() => readFileSync(join(d, 'b.dat')), 'locked: no reader');
      assert.equal(readFileSync(join(d, 'c.dat'), 'utf8'), 'C', 'the other files stay readable');
      assert.equal((await saveLockStep(u, 'save_lock', { name: 'Repro-Lk' })).ok, false, 'no second lock');
      assert.equal((await saveLockStep(u, 'save_unlock', { name: 'Repro-Lk' })).result, 'saveunlock Repro-Lk b.dat released');
      assert.equal(readFileSync(join(d, 'b.dat'), 'utf8'), 'B', 'released');
    }
    console.log('save-lock selftest: PASS');
  } finally { rmSync(u, { recursive: true, force: true }); }
}
