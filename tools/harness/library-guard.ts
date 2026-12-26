// The game's Library folder (<user>\Library) around a test that really moves a household to another town: EA's move writes one package
// there and deletes it itself on arrival (repro.ts local step "library_guard", docs/12485). A manifest next to the user folder holds the
// SHA-256 of every file that was there before; it is written before the move.
//   mark   a leftover this guard noted in an earlier, broken-off run goes first; then the manifest is written
//   note   waits for the one new file and writes its name and SHA-256 into the manifest
//   clean  deletes only the noted file, only while its SHA-256 is unchanged; then every file from before must still be there, unchanged
// Nothing else is ever deleted: a new file nobody noted is kept and fails the step. File names hold household names, so no line shows one.
//   node tools/harness/library-guard.ts --self-test
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';

type Manifest = { time: string; before: Record<string, string>; own: Record<string, string> };
export const manifestFor = (user: string) => join(dirname(user), 'The Sims 3 library-guard.json');
const lib = (user: string) => join(user, 'Library');
const sha = (p: string) => createHash('sha256').update(readFileSync(p)).digest('hex');
const files = (dir: string) => existsSync(dir) ? readdirSync(dir).filter(f => statSync(join(dir, f)).isFile()) : [];
const load = (user: string) => JSON.parse(readFileSync(manifestFor(user), 'utf8')) as Manifest;
const store = (user: string, m: Manifest) => writeFileSync(manifestFor(user), JSON.stringify(m, null, 1));

function removeOwn(user: string, m: Manifest): { removed: number; problems: string[] } {
  let removed = 0;
  const problems: string[] = [];
  for (const [f, want] of Object.entries(m.own)) {
    const p = join(lib(user), f);
    if (f in m.before || !existsSync(p)) continue; // EA deleted it itself on arrival
    if (sha(p) !== want) { problems.push(`the noted file changed since (was ${want.slice(0, 12)}): kept`); continue; }
    try { rmSync(p); removed++; } catch (e) { problems.push(`the noted file could not be deleted: ${(e as { code?: string }).code}`); }
  }
  return { removed, problems };
}

export function mark(user: string): string {
  if (!existsSync(user)) throw new Error('library_guard mark: the game\'s user folder is not where it was looked for (set TS3_USER): no move without the guard');
  let old = 0;
  if (existsSync(manifestFor(user))) {
    const r = removeOwn(user, load(user));
    if (r.problems.length) throw new Error(`library_guard mark: leftover of an earlier run: ${r.problems.join('; ')}`);
    old = r.removed;
  }
  const before: Record<string, string> = {};
  for (const f of files(lib(user))) before[f] = sha(join(lib(user), f));
  store(user, { time: new Date().toISOString(), before, own: {} });
  return `marked ${Object.keys(before).length} file(s); leftovers of an earlier run removed: ${old}`;
}

export async function note(user: string, maxS: number, sleep: (ms: number) => Promise<unknown>): Promise<string> {
  if (!existsSync(manifestFor(user))) throw new Error('library_guard note: no manifest (mark first)');
  const m = load(user);
  let last = '';
  for (let s = 0; s <= maxS; s += 2) {
    const fresh = files(lib(user)).filter(f => !(f in m.before));
    if (fresh.length > 1) throw new Error(`library_guard note: ${fresh.length} new files, one expected: none noted`);
    if (fresh.length === 1) {
      const now = `${fresh[0]} ${statSync(join(lib(user), fresh[0])).size}`;
      if (now === last && !now.endsWith(' 0')) { // the same size twice: written
        m.own[fresh[0]] = sha(join(lib(user), fresh[0]));
        store(user, m);
        return `noted 1 new file, sha256 ${m.own[fresh[0]].slice(0, 12)}`;
      }
      last = now;
    }
    await sleep(2000);
  }
  throw new Error(`library_guard note: no new file within ${maxS} s: the household was not exported`);
}

export function clean(user: string): string {
  if (!existsSync(manifestFor(user))) return 'nothing marked';
  const m = load(user), { removed, problems } = removeOwn(user, m);
  const now = files(lib(user));
  for (const [f, want] of Object.entries(m.before)) if (!now.includes(f) || sha(join(lib(user), f)) !== want) problems.push(`a file from before the test is ${now.includes(f) ? 'changed' : 'gone'} (was ${want.slice(0, 12)})`);
  const unknown = now.filter(f => !(f in m.before) && !(f in m.own)).length;
  if (unknown) problems.push(`${unknown} new file(s) nobody noted: kept`);
  if (problems.length) throw new Error(`library_guard clean: ${problems.join('; ')}`);
  rmSync(manifestFor(user));
  return `clean: noted ${Object.keys(m.own).length}, deleted by the game ${Object.keys(m.own).length - removed}, by us ${removed}; the ${Object.keys(m.before).length} file(s) from before are unchanged`;
}

// The save after a move to another town (movesavename): did it go into the file the player named, or over the save that was loaded?
//   save_mark {start}              SHA-256 of the loaded start save, kept for this run
//   save_check {start, typed, arm} the start save is compared, the typed name's file looked for; reads only
const marks: Record<string, string> = {};
const saveFile = (user: string, n?: string) => {
  if (!/^Repro-[A-Za-z0-9-]+$/.test(n ?? '')) throw new Error('library_guard: Repro-* save names only');
  return join(user, 'Saves', `${n}.sims3`);
};
// a save is a folder: the SHA-256 of its files with their names
const saveSha = (p: string) => createHash('sha256').update(files(p).sort().map(f => `${f} ${sha(join(p, f))}`).join('\n')).digest('hex');
export function saveMark(user: string, start?: string): string {
  if (files(saveFile(user, start)).length) marks[start!] = saveSha(saveFile(user, start)); else throw new Error('library_guard save_mark: setup: no start save');
  return `start save marked, sha256 ${marks[start!].slice(0, 12)}`;
}
export function saveCheck(user: string, args: { start?: string; typed?: string; arm?: string }): string {
  const p = saveFile(user, args.start), named = existsSync(saveFile(user, args.typed));
  if (!marks[args.start!]) throw new Error('library_guard save_check: setup: no mark');
  const kept = existsSync(p) && saveSha(p) === marks[args.start!];
  const verdict = args.arm === 'on' && kept && named ? 'FIXED' : args.arm === 'off' && !kept && !named ? 'BROKEN' : kept && named ? 'NOBUG' : 'BAD';
  return `movesavename real move (switch ${args.arm}): the loaded save's files are unchanged ${kept}, a file with the typed name is there ${named}; verdict: ${verdict}`;
}

export async function libraryGuard(user: string, args: { op?: string; maxS?: number; start?: string; typed?: string; arm?: string }, sleep: (ms: number) => Promise<unknown>): Promise<string> {
  if (args.op === 'mark') return mark(user);
  if (args.op === 'note') return note(user, args.maxS ?? 300, sleep);
  if (args.op === 'clean') return clean(user);
  if (args.op === 'save_mark') return saveMark(user, args.start);
  if (args.op === 'save_check') return saveCheck(user, args);
  throw new Error('library_guard: op mark | note | clean | save_mark | save_check');
}

if (process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const root = mkdtempSync(join(tmpdir(), 'ts3-library-guard-')), user = join(root, 'The Sims 3'), at = (f: string) => join(user, 'Library', f), nap = async () => {};
  try {
    mkdirSync(join(user, 'Library'), { recursive: true });
    writeFileSync(at('player.package'), 'player');
    assert.equal(clean(user), 'nothing marked');
    mark(user);
    await assert.rejects(note(user, 4, nap), /no new file/);
    writeFileSync(at('move.package'), 'move');
    assert.match(await note(user, 4, nap), /noted 1 new file/);
    assert.match(clean(user), /by the game 0, by us 1; the 1 file/);
    assert.deepEqual(files(lib(user)), ['player.package']);
    mark(user); writeFileSync(at('move.package'), 'move'); await note(user, 4, nap); rmSync(at('move.package')); // EA deleted it
    assert.match(clean(user), /by the game 1, by us 0/);
    mark(user); writeFileSync(at('move.package'), 'move'); await note(user, 4, nap); // a run that broke off
    assert.match(mark(user), /removed: 1/);
    writeFileSync(at('other.package'), 'x'); // never noted: kept, the step fails
    assert.throws(() => clean(user), /nobody noted: kept/);
    assert.ok(existsSync(at('other.package')));
    writeFileSync(at('third.package'), 'x');
    await assert.rejects(note(user, 4, nap), /2 new files/);
    rmSync(at('third.package')); await note(user, 4, nap); writeFileSync(at('other.package'), 'changed');
    assert.throws(() => clean(user), /changed since/);
    assert.ok(existsSync(at('other.package')));
    rmSync(at('other.package')); writeFileSync(at('player.package'), 'other');
    assert.throws(() => clean(user), /from before the test is changed/);
    mkdirSync(join(user, 'Saves'));
    const save = (n: string, t: string) => { const d = join(user, 'Saves', `${n}.sims3`); mkdirSync(d, { recursive: true }); writeFileSync(join(d, 'town.nhd'), t); }, ask = (arm: string) => saveCheck(user, { start: 'Repro-a', typed: 'Repro-b', arm });
    save('Repro-a', 'old town');
    assert.throws(() => ask('on'), /no mark/);
    assert.throws(() => saveMark(user, 'Mine'), /Repro-\* save names only/);
    saveMark(user, 'Repro-a');
    assert.match(ask('on'), /verdict: BAD/); // nothing was saved at all
    save('Repro-a', 'new town'); assert.match(ask('off'), /verdict: BROKEN/); assert.match(ask('on'), /verdict: BAD/);
    save('Repro-a', 'old town'); save('Repro-b', 'new town'); assert.match(ask('on'), /verdict: FIXED/); assert.match(ask('off'), /verdict: NOBUG/);
  } finally { rmSync(root, { recursive: true, force: true }); }
  console.log('library-guard selftest: PASS');
}
