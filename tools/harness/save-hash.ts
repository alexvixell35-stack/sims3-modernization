// Test-only repro steps run by the harness, not the game (repro.ts, clouded carry-save queue (e), docs/1001 §5):
//   save_hash  {name, label}            sha256 over every file of <user>\Saves\<name>.sims3 (relative path + bytes, sorted), kept under label
//   save_check {name, same?, bad?}      same: label -> the folder hash must equal it; bad: true|false -> <name>.sims3.bad must exist | not exist
//   save_check {name, keep}             keep: label -> at least one <name>.sims3.keep-<date>-<time> full copy must hash equal to it (byte-identical)
// Read-only: never writes, deletes or moves anything. Answers are strings for mustMatch:
//   "savehash <label> <name> files=N sha256=<64 hex>"  /  "savecheck <name> same=yes|NO bad=present|absent sha256=<hex>"
//   route_save {prefix, walks: [{cmd,args}], forbid: [...], maxS}  walk, save, scan; again until a save holds a RouteBackoffHook
//     frame (ours>0: a plan hook slept at the save). None within maxS answers {na} (repro.ts: N/A row). Any forbidden name fails.
//   save_classes {name, forbid: [class names]}  fails when the save's script class table holds one of them (tools/save-has-class.ts)
//   node tools/harness/save-hash.ts --self-test
import { saveAndCheck, type SaveIo } from './save-written.ts';
import { createHash } from 'node:crypto';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { found } from '../save-has-class.ts';
import { nhdObjs, openObjs } from '../save-objs.ts';

const saveClassNames = (dir: string) => readdirSync(dir).filter(f => f.endsWith('.nhd')).flatMap(f => openObjs(nhdObjs(join(dir, f))).classes.map(c => c.name));

// mutant: ["file name left out of the hash", ".update(n.replace(/\\\\/g, '/'))", ""]
// mutant: ["file content left out of the hash", ".update(readFileSync(p))", ""]
// mutant: ["missing folder counts as same", " && r.sha256 !== 'missing'", ""]
// mutant: ["changed save passes", "if (same === 'NO') fails.push", "if (false) fails.push"]
// mutant: ["absent .bad accepted", "a.bad === true && bad !== 'present'", "false"]
// mutant: ["present .bad accepted", "a.bad === false && bad !== 'absent'", "false"]
// mutant: ["partial copy counts as keep copy", " && /\\.keep-\\d{8}-\\d{6}$/.test(f)", ""]
// mutant: ["any keep copy counts", "hashFolder(join(saves, f)).sha256 === was", "true"]
// mutant: ["keep accepts a missing original", " || was === 'missing'", ""]
// mutant: ["save name not checked", " || !SAVE_NAME.test(a.name)", ""]
// mutant: ["present direction ignored", "!hit.length === !a.present", "!hit.length"]
// mutant: ["empty class table passes", "if (!names.length) return", "if (false) return"]
// mutant: ["route_save reuses an existing save name", "if (existsSync(join(user, 'Saves', `${name}.sims3`))) return", "if (false) return"]
// mutant: ["route_save passes without a hook frame", "if (!/ ours=0 /.test(c.result!))", "if (true)"]
// mutant: ["route_save ignores a forbidden name", "if (!c.ok) return fail(c.error!);", ""]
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

type Ans = { ok?: boolean; result?: any; error?: unknown };
type RouteDeps = { ag: (cmd: string, args?: object) => Promise<Ans>; sleep: (ms: number) => Promise<unknown>; now: () => number; log: (l: string) => void; save?: (io: SaveIo, name: string) => Promise<{ error?: string }> };
const PLAN_DELAYS_MS = [0, 200, 500, 1000, 2000]; // Go Here to save_game: the plan starts some ticks after the order

export async function routeSave(user: string, a: { prefix?: string; walks?: { cmd: string; args?: object }[]; forbid?: string[]; maxS?: number }, d: RouteDeps, read = saveClassNames): Promise<Ans & { na?: string }> {
  if (!a.walks?.length || !a.prefix || !a.forbid?.length) return { ok: false, error: 'route_save: prefix, walks and forbid needed' };
  const t0 = d.now(), tag = t0.toString(36), maxS = a.maxS ?? 360;
  const fail = (error: string): Ans => ({ ok: false, error: `route_save: ${error}` });
  let i = 0;
  for (; d.now() - t0 < maxS * 1000; i++) {
    const name = `${a.prefix}-${tag}-${i}`, w = a.walks[i % a.walks.length];
    if (existsSync(join(user, 'Saves', `${name}.sims3`))) return fail(`${name} exists`);
    await d.ag('set_speed', { speed: 'normal' });
    const went = await d.ag(w.cmd, w.args);
    if (!went?.ok) return fail(`${w.cmd}: ${went?.error}`);
    await d.sleep(PLAN_DELAYS_MS[i % PLAN_DELAYS_MS.length]); // selftest-pure-ok: sleep is injected, the self-check passes a fake
    const v = await (d.save ?? saveAndCheck)({ ag: d.ag, sleep: d.sleep, now: d.now, log: d.log, dir: join(user, 'Saves') }, name);
    if (v.error) return fail(v.error);
    const c = saveHashStep(user, 'save_classes', { name, forbid: a.forbid }, new Map(), read);
    if (!c.ok) return fail(c.error!);
    d.log(c.result!);
    if (!/ ours=0 /.test(c.result!)) return { ok: true, result: { name, attempts: i + 1, line: c.result } };
    await d.sleep(3000); // selftest-pure-ok: sleep is injected, the self-check passes a fake
  }
  return { ok: false, na: `no save held a plan hook frame (${i} saves in ${maxS} s, ours=0 in each)`, error: 'route_save: not triggered' };
}

export function saveHashStep(user: string, cmd: string, args: { name?: string; label?: string; same?: string; bad?: boolean; keep?: string; forbid?: string[]; present?: boolean } | undefined, store: Map<string, string>, read = saveClassNames): { ok: boolean; result?: string; error?: string } {
  const a = args ?? {};
  if (!a.name || !SAVE_NAME.test(a.name)) return { ok: false, error: `${cmd}: bad save name ${JSON.stringify(a.name)}` };
  const dir = join(user, 'Saves', `${a.name}.sims3`);
  if (cmd === 'save_classes') {
    if (!a.forbid?.length) return { ok: false, error: 'save_classes: forbid missing' };
    let names: string[];
    try { names = read(dir); } catch (e) { return { ok: false, error: `save_classes ${a.name}: cannot read: ${(e as Error).message}` }; }
    if (!names.length) return { ok: false, error: `save_classes ${a.name}: no classes read` };
    const hit = found(names, a.forbid);
    const line = `saveclasses ${a.name} classes=${names.length} ours=${found(names, ['RouteBackoffHook']).length} found=${hit.join(' ') || 'none'}`;
    // present: the control direction, the save must hold one of them
    return !hit.length === !a.present ? { ok: true, result: line } : { ok: false, error: line };
  }
  if (cmd === 'save_hash') {
    if (!a.label) return { ok: false, error: 'save_hash: label missing' };
    const r = hashFolder(dir);
    store.set(a.label, r.sha256);
    return { ok: true, result: `savehash ${a.label} ${a.name} files=${r.files} sha256=${r.sha256}` };
  }
  if (a.keep !== undefined) {
    const was = store.get(a.keep);
    if (was === undefined || was === 'missing') return { ok: false, error: `save_check: no hash of an existing save under label ${a.keep}` };
    const saves = join(user, 'Saves');
    const copies = (existsSync(saves) ? readdirSync(saves) : []).filter(f => f.startsWith(`${a.name}.sims3.keep-`) && /\.keep-\d{8}-\d{6}$/.test(f));
    const match = copies.filter(f => hashFolder(join(saves, f)).sha256 === was).length;
    const l = `savecheck ${a.name} keep=${copies.length} match=${match}`;
    return match ? { ok: true, result: l } : { ok: false, error: `${l}: no full copy is byte-identical to ${a.keep}` };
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
    renameSync(join(d, 'a.bin'), join(d, 'a2.bin'));
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev' }, st).ok, false, 'a renamed file changes the hash');
    renameSync(join(d, 'a2.bin'), join(d, 'a.bin'));
    saveHashStep(u, 'save_hash', { name: 'Gone', label: 'gone' }, st);
    assert.equal(saveHashStep(u, 'save_check', { name: 'Gone', same: 'gone' }, st).ok, false, 'missing then and now is not "same"');
    writeFileSync(join(u, 'Saves', 'Gone.sims3.keep-20261231-101112'), '');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Gone', keep: 'gone' }, st).ok, false, 'no original, no keep copy');
    writeFileSync(join(d, 'sub', 'b.bin'), 'BBC');
    const ch = saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev' }, st);
    assert.equal(ch.ok, false); assert.match(ch.error!, /same=NO/);
    writeFileSync(join(d, 'sub', 'b.bin'), 'BBB'); writeFileSync(join(d, 'sub', 'c.bin'), '');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', same: 'prev' }, st).ok, false, 'an added file changes the hash');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Gone', same: 'prev' }, st).ok, false, 'missing folder is never "same"');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', same: 'nolabel' }, st).ok, false);
    assert.equal(saveHashStep(u, 'save_hash', { name: '..\\x', label: 'l' }, st).ok, false, 'path traversal refused');
    assert.equal(saveHashStep(u, 'save_hash', { name: 'Foo' }, st).ok, false, 'label required');
    const cls = (names: string[]) => saveHashStep(u, 'save_classes', { name: 'Foo', forbid: ['UfLast'] }, st, () => names);
    assert.equal(cls(['Sims3.X']).ok, true);
    assert.match(cls(['Ts3Fixes.UfLast']).error!, /found=Ts3Fixes\.UfLast$/);
    assert.equal(cls([]).ok, false, 'an empty class table proves nothing');
    const has = (names: string[]) => saveHashStep(u, 'save_classes', { name: 'Foo', forbid: ['UfLast'], present: true }, st, () => names);
    assert.equal(has(['Ts3Fixes.UfLast']).ok, true);
    assert.equal(has(['Sims3.X']).ok, false, 'present: none found fails');
    assert.equal(saveHashStep(u, 'save_classes', { name: 'Foo', forbid: ['UfLast'] }, st).ok, false, 'no .nhd in the folder');
    writeFileSync(join(d, 'sub', 'b.bin'), 'BBB'); rmSync(join(d, 'sub', 'c.bin'));
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', keep: 'prev' }, st).ok, false, 'no copy');
    cpSync(d, `${d}.keep-20261231-101112.tmp`, { recursive: true });
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', keep: 'prev' }, st).ok, false, 'a partial copy is no keep copy');
    cpSync(d, `${d}.keep-20261231-101112`, { recursive: true });
    assert.match(saveHashStep(u, 'save_check', { name: 'Foo', keep: 'prev' }, st).result!, /keep=1 match=1$/);
    writeFileSync(join(`${d}.keep-20261231-101112`, 'a.bin'), 'AAB');
    assert.equal(saveHashStep(u, 'save_check', { name: 'Foo', keep: 'prev' }, st).ok, false, 'changed copy');
  {
    let t = 0, hook = 2, n = 0;
    const deps = { save: async () => ({}), ag: async () => ({ ok: true }), sleep: async (ms: number) => { t += ms; }, now: () => t, log: () => {} };
    const args = { prefix: 'RouteT', walks: [{ cmd: 'go_at' }], forbid: ['UfLast'], maxS: 100 };
    mkdirSync(join(u, 'Saves', `RouteT-${t.toString(36)}-0.sims3`));
    assert.match(String((await routeSave(u, args, deps, () => ['Sims3.X'])).error), /-0 exists$/, 'never saves over a save');
    t += 1;
    const hooked = () => (++n > hook ? ['Ts3Fixes.RouteBackoffHook'] : ['Sims3.X']);
    assert.equal((await routeSave(u, args, deps, hooked)).result.attempts, 3);
    n = 0; hook = 1e9;
    assert.match((await routeSave(u, args, deps, hooked)).na!, /ours=0 in each/, 'no hook frame is N/A, never a pass');
    assert.match(String((await routeSave(u, args, deps, () => ['Ts3Fixes.UfLast'])).error), /found=Ts3Fixes\.UfLast/);
  }
    console.log('save-hash selftest: PASS');
  } finally { rmSync(u, { recursive: true, force: true }); }
}
