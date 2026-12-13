// Test-only repro steps run by the harness, not the game (repro.ts, clouded carry-save queue (e), docs/1001 §5):
//   save_hash  {name, label}            sha256 over every file of <user>\Saves\<name>.sims3 (relative path + bytes, sorted), kept under label
//   save_check {name, same?, bad?}      same: label -> the folder hash must equal it; bad: true|false -> <name>.sims3.bad must exist | not exist
// Read-only: never writes, deletes or moves anything. Answers are strings for mustMatch:
//   "savehash <label> <name> files=N sha256=<64 hex>"  /  "savecheck <name> same=yes|NO bad=present|absent sha256=<hex>"
//   node tools/harness/save-hash.ts --self-test
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

export const SAVE_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]*$/;

export function hashFolder(dir: string): { files: number; sha256: string } {
  if (!existsSync(dir) || !statSync(dir).isDirectory()) return { files: 0, sha256: 'missing' };
  const h = createHash('sha256');
  let files = 0;
  for (const n of readdirSync(dir, { recursive: true }).map(String).sort()) {
    const p = join(dir, n);
    if (statSync(p).isFile()) { h.update(n.replace(/\\/g, '/')).update('\0').update(readFileSync(p)).update('\0'); files++; }
  }
  return { files, sha256: h.digest('hex') };
}

export function saveHashStep(user: string, cmd: string, args: { name?: string; label?: string; same?: string; bad?: boolean } | undefined, store: Map<string, string>): { ok: boolean; result?: string; error?: string } {
  const a = args ?? {};
  if (!a.name || !SAVE_NAME.test(a.name)) return { ok: false, error: `${cmd}: bad save name ${JSON.stringify(a.name)}` };
  const dir = join(user, 'Saves', `${a.name}.sims3`);
  if (cmd === 'save_hash') {
    if (!a.label) return { ok: false, error: 'save_hash: label missing' };
    const r = hashFolder(dir);
    store.set(a.label, r.sha256);
    return { ok: true, result: `savehash ${a.label} ${a.name} files=${r.files} sha256=${r.sha256}` };
  }
  const r = hashFolder(dir);
  let same = 'n/a';
  if (a.same !== undefined) {
    const was = store.get(a.same);
    if (was === undefined) return { ok: false, error: `save_check: no hash stored under label ${a.same}` };
    same = was === r.sha256 && r.sha256 !== 'missing' ? 'yes' : 'NO';
  }
  const bad = existsSync(`${dir}.bad`) ? 'present' : 'absent';
  const fails: string[] = [];
  if (same === 'NO') fails.push('previous save folder changed or missing');
  if (a.bad === true && bad !== 'present') fails.push(`${a.name}.sims3.bad missing`);
  if (a.bad === false && bad !== 'absent') fails.push(`${a.name}.sims3.bad exists`);
  const line = `savecheck ${a.name} same=${same} bad=${bad} sha256=${r.sha256}`;
  return fails.length ? { ok: false, error: `${line}: ${fails.join('; ')}` } : { ok: true, result: line };
}

if (process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const u = mkdtempSync(join(tmpdir(), 'savehash-'));
  try {
    const d = join(u, 'Saves', 'Foo.sims3');
    mkdirSync(join(d, 'sub'), { recursive: true });
    writeFileSync(join(d, 'a.bin'), 'AAA'); writeFileSync(join(d, 'sub', 'b.bin'), 'BBB');
    const st = new Map<string, string>();
    const r1 = saveHashStep(u, 'save_hash', { name: 'Foo', label: 'prev' }, st);
    assert.match(r1.result!, /^savehash prev Foo files=2 sha256=[0-9a-f]{64}$/);
    assert.match(saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev', bad: false }, st).result!, /same=yes bad=absent/);
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', bad: true }, st).ok, false, 'bad expected but absent');
    mkdirSync(`${d}.bad`);
    assert.match(saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev', bad: true }, st).result!, /same=yes bad=present/);
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', bad: false }, st).ok, false, 'bad present but forbidden');
    writeFileSync(join(d, 'sub', 'b.bin'), 'BBC');
    const ch = saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev' }, st);
    assert.equal(ch.ok, false); assert.match(ch.error!, /same=NO/);
    writeFileSync(join(d, 'sub', 'b.bin'), 'BBB'); writeFileSync(join(d, 'sub', 'c.bin'), '');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev' }, st).ok, false, 'an added file changes the hash');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Gone', same: 'prev' }, st).ok, false, 'missing folder is never "same"');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', same: 'nolabel' }, st).ok, false);
    assert.equal(saveHashStep(u, 'save_hash', { name: '..\\x', label: 'l' }, st).ok, false, 'path traversal refused');
    assert.equal(saveHashStep(u, 'save_hash', { name: 'Foo' }, st).ok, false, 'label required');
    console.log('save-hash selftest: PASS');
  } finally { rmSync(u, { recursive: true, force: true }); }
}
