// Test-only repro step run by the harness, not the game (repro.ts, docs/handoff/save-empty-lot-tests-1212.md): takes our clouding page files
// away for one load, so a save is judged by what EA wrote, not by what our pages put back.
//   page_files {op: "mark", world, lot}   the one folder <user>\ts3native\lw\clouded\<world>\<guid> with a page of that lot written since this repro began
//   page_files {op: "away"}               that folder -> <guid>.away (only at the main menu, checked by repro.ts)
//   page_files {op: "back"}               back again; files the load wrote meanwhile stay, a file in both = the moved original wins
//   page_files {op: "defer-guid", world}  the guid in the head line of <user>\ts3native\lw\clouded\defer\<world>.txt (world as the file name, e.g. Sunset_Valley) is
//                                         changed, ticks, nhd (the save mark) and the rows stay: the next load finds no page files of that guid and must load-now. Main menu only.
//                                         Refused: a list without a nonzero nhd or a lot row, older than this run (startedAt), behind a link, or a head not as written by clouded.cpp.
// repro.ts also runs pageFilesBack at its start (a run that was killed) and from its exit handler (a FAIL exit, a game crash).
//   node tools/harness/page-files.ts --self-test
// mutant: ["another world's path accepted", "if (!WORLD.test(world) || !GUID.test(guid))", "if (!GUID.test(guid))"]
// mutant: ["a link is followed", "if (lstatSync(p).isSymbolicLink())", "if (false)"]
// mutant: ["an existing .away is replaced", "if (existsSync(`${dir}.away`))", "if (false)"]
// mutant: ["the new file wins over the original", "rmSync(to, { force: true }); renameSync(from, to);", "if (!existsSync(to)) renameSync(from, to);"]
// mutant: ["a list of an older run is changed", "st.mtimeMs < since", "false"]
// mutant: ["a list without a save mark is changed", "if (!/^0*[1-9a-f]/.test(h[3]))", "if (false)"]
// mutant: ["a list without rows is changed", "if (!rows)", "if (false)"]
// mutant: ["the guid is not changed", "const to = (BigInt(`0x${h[1]}`) ^ GUID_FLIP)", "const to = (BigInt(`0x${h[1]}`) ^ 0n)"]
// mutant: ["a page of an older run counts", "statSync(join(root, g, f)).mtimeMs >= since", "true"]
import { existsSync, lstatSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmdirSync, rmSync, statSync, symlinkSync, utimesSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const WORLD = /^[A-Za-z0-9]+$/, GUID = /^[0-9a-f]{16}$/;
const cloudedRoot = (user: string) => join(user, 'ts3native', 'lw', 'clouded');

// the only paths this file ever renames or deletes: <root>\<world>\<guid>[.away], no link or junction on the way
function pageDir(user: string, world: string, guid: string): string {
  if (!WORLD.test(world) || !GUID.test(guid)) throw new Error(`page_files: refused path ${JSON.stringify(`${world}/${guid}`)}`);
  const dir = join(cloudedRoot(user), world, guid);
  for (const p of [join(user, 'ts3native'), join(user, 'ts3native', 'lw'), cloudedRoot(user), join(cloudedRoot(user), world), dir, `${dir}.away`])
    if (lstatSync(p, { throwIfNoEntry: false })) if (lstatSync(p).isSymbolicLink()) throw new Error(`page_files: refused, ${p} is a link`);
  return dir;
}

// a file the game is still closing: EPERM / EBUSY for a moment
function retry(f: () => void): void {
  for (let i = 0; ; i++) try { return f(); } catch (e) { if (i >= 20) throw e; Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 100); }
}

function mergeBack(dir: string): number {
  const away = `${dir}.away`;
  if (!existsSync(dir)) { retry(() => renameSync(away, dir)); return readdirSync(dir).length; }
  const names = readdirSync(away);
  for (const n of names) retry(() => { const from = join(away, n), to = join(dir, n); rmSync(to, { force: true }); renameSync(from, to); });
  rmdirSync(away);
  return names.length;
}

// every left-over .away of every world; a folder that cannot be put back stays for the next start
export function pageFilesBack(user: string, log: (l: string) => void = () => {}): number {
  const root = cloudedRoot(user);
  let n = 0;
  if (!existsSync(root)) return 0;
  for (const w of readdirSync(root).filter(x => WORLD.test(x) && statSync(join(root, x)).isDirectory()))
    for (const g of readdirSync(join(root, w)).filter(x => x.endsWith('.away') && GUID.test(x.slice(0, -5))))
      try { const files = mergeBack(pageDir(user, w, g.slice(0, -5))); n++; log(`page_files: back ${w}/${g.slice(0, -5)} files=${files}`); }
      catch (e) { log(`page_files: NOT BACK ${w}/${g}: ${(e as Error).message} (the next repro start tries again)`); }
  return n;
}

const GUID_FLIP = 0x5a5a5a5a5a5a5a5an, DEFER_HEAD = /^# clouded defer 1 guid=([0-9a-f]{16}) ticks=([0-9a-f]{16}) nhd=([0-9a-f]{16})$/;
// the head line only: ticks, nhd and every row stay byte for byte
export function deferGuid(user: string, world: string, since: number): string {
  if (!/^[A-Za-z0-9_]+$/.test(world)) throw new Error(`page_files defer-guid: bad world ${JSON.stringify(world)}`);
  const dir = join(cloudedRoot(user), 'defer'), f = join(dir, `${world}.txt`);
  for (const p of [join(user, 'ts3native'), join(user, 'ts3native', 'lw'), cloudedRoot(user), dir, f]) if (lstatSync(p, { throwIfNoEntry: false })?.isSymbolicLink()) throw new Error(`page_files defer-guid: refused, ${p} is a link`);
  const st = statSync(f, { throwIfNoEntry: false });
  if (!st) throw new Error(`page_files defer-guid: no list ${world}.txt`);
  if (st.mtimeMs < since) throw new Error(`page_files defer-guid: ${world}.txt is older than this run`);
  const text = readFileSync(f, 'latin1'), nl = text.indexOf('\n'), head = (nl < 0 ? text : text.slice(0, nl)).replace(/\r$/, ''), h = DEFER_HEAD.exec(head);
  if (!h) throw new Error('page_files defer-guid: the head line is not "# clouded defer 1 guid= ticks= nhd="');
  if (!/^0*[1-9a-f]/.test(h[3])) throw new Error('page_files defer-guid: the list names no save file (nhd=0)');
  const rows = text.slice(nl + 1).split('\n').filter(l => l.trim() && !l.startsWith('#')).length;
  if (!rows) throw new Error('page_files defer-guid: the list has no lot row');
  const to = (BigInt(`0x${h[1]}`) ^ GUID_FLIP).toString(16).padStart(16, '0');
  if (readdirSync(cloudedRoot(user), { withFileTypes: true }).some(w => w.isDirectory() && existsSync(join(cloudedRoot(user), w.name, to)))) throw new Error(`page_files defer-guid: a game folder ${to} exists already`);
  writeFileSync(`${f}.tmp`, `# clouded defer 1 guid=${to} ticks=${h[2]} nhd=${h[3]}${text.slice(nl < 0 ? text.length : nl)}`, 'latin1');
  renameSync(`${f}.tmp`, f);
  return `pagefiles defer-guid ${world} guid ${h[1].slice(0, 8)}->${to.slice(0, 8)} rows=${rows} nhd=${h[3].slice(0, 8)}`;
}

export type PageMark = { world?: string; guid?: string };
export function pageFilesStep(user: string, args: { op?: string; world?: string; lot?: string } | undefined, m: PageMark, since: number): { ok: boolean; result?: string; error?: string } {
  try {
    const a = args ?? {};
    if (a.op === 'defer-guid') return { ok: true, result: deferGuid(user, String(a.world ?? ''), since) };
    if (a.op === 'mark') {
      const lot = String(a.lot ?? '').replace(/^0x/i, '').toLowerCase(), world = String(a.world ?? '');
      if (!WORLD.test(world) || !GUID.test(lot)) throw new Error(`page_files: bad world or lot ${JSON.stringify([a.world, a.lot])}`);
      const root = join(cloudedRoot(user), world);
      const hit = (existsSync(root) ? readdirSync(root) : []).filter(g => GUID.test(g) && readdirSync(join(root, g)).some(f => f.startsWith(`page.${lot}.`) && f.endsWith('.pkg') && statSync(join(root, g, f)).mtimeMs >= since));
      if (hit.length !== 1) throw new Error(`page_files: ${hit.length} game folders under ${world} hold a new page of ${lot} (want 1)`);
      pageDir(user, world, hit[0]);
      m.world = world; m.guid = hit[0];
      return { ok: true, result: `pagefiles mark ${world} files=${readdirSync(join(root, hit[0])).length}` };
    }
    if (!m.world || !m.guid) throw new Error(`page_files ${a.op}: no mark before`);
    const dir = pageDir(user, m.world, m.guid);
    if (a.op === 'away') {
      if (existsSync(`${dir}.away`)) throw new Error('page_files: an .away folder is there already');
      const n = readdirSync(dir).length;
      retry(() => renameSync(dir, `${dir}.away`));
      return { ok: true, result: `pagefiles away ${m.world} files=${n}` };
    }
    if (a.op === 'back') return { ok: true, result: `pagefiles back ${m.world} files=${existsSync(`${dir}.away`) ? mergeBack(dir) : 0}` };
    throw new Error(`page_files: unknown op ${a.op}`);
  } catch (e) { return { ok: false, error: (e as Error).message }; }
}

if (process.argv[1]?.endsWith('page-files.ts') && process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const u = mkdtempSync(join(tmpdir(), 'ts3pages-')), root = cloudedRoot(u), g = 'f87501f63f20c7d0', old = '00000000000000aa', lot = '6c11001cbf267060';
  try {
    const w = join(root, 'SunsetValley'), d = join(w, g), page = `page.${lot}.00000001.pkg`, put = (dir: string, n: string, t: string) => { mkdirSync(dir, { recursive: true }); writeFileSync(join(dir, n), t); };
    put(d, page, 'orig'); put(d, 'born.000000000000501c.txt', 'b'); put(join(w, old), page, 'old run');
    utimesSync(join(w, old, page), 1, 1);
    const since = Date.now() - 60000, m: PageMark = {}, step = (a: object) => pageFilesStep(u, a, m, since);
    assert.match(step({ op: 'away' }).error!, /no mark/);
    for (const world of ['..', '../x', 'Sunset Valley', '']) assert.equal(step({ op: 'mark', world, lot }).ok, false, world);
    assert.equal(step({ op: 'mark', world: 'SunsetValley', lot: '../x' }).ok, false);
    assert.match(step({ op: 'mark', world: 'Riverview', lot }).error!, /0 game folders/);
    assert.equal(step({ op: 'mark', world: 'SunsetValley', lot: '0x6C11001CBF267060' }).result, 'pagefiles mark SunsetValley files=2');
    assert.equal(m.guid, g);
    for (const bad of [{ world: '..', guid: g }, { world: 'SunsetValley', guid: '..' }, { world: 'SunsetValley', guid: `${g}x` }]) assert.match(pageFilesStep(u, { op: 'away' }, bad, since).error!, /refused path/);
    // away, the load makes the folder again, back: the original wins, a new file stays
    assert.equal(step({ op: 'away' }).result, 'pagefiles away SunsetValley files=2');
    assert.equal(existsSync(d), false);
    put(d, page, 'new'); put(d, 'born.0000000000006000.txt', 'n');
    assert.match(step({ op: 'away' }).error!, /there already/);
    assert.equal(step({ op: 'back' }).result, 'pagefiles back SunsetValley files=2');
    assert.equal(readFileSync(join(d, page), 'utf8'), 'orig');
    assert.equal(readdirSync(d).length, 3);
    assert.equal(existsSync(`${d}.away`), false);
    assert.equal(step({ op: 'back' }).result, 'pagefiles back SunsetValley files=0');
    // a killed run: the next start puts it back; other names ending in .away are not ours
    assert.equal(step({ op: 'away' }).ok, true);
    put(join(w, 'mine.away'), 'x', 'x');
    const lines: string[] = [];
    assert.equal(pageFilesBack(u, l => lines.push(l)), 1);
    assert.deepEqual(lines, [`page_files: back SunsetValley/${g} files=3`]);
    assert.equal(existsSync(join(w, 'mine.away', 'x')), true);
    assert.equal(pageFilesBack(u), 0);
    assert.equal(pageFilesBack(join(u, 'none')), 0);
    // two games with a new page: not guessed
    put(join(w, '00000000000000bb'), page, 'x');
    assert.match(step({ op: 'mark', world: 'SunsetValley', lot }).error!, /2 game folders/);
    // a junction in place of the game folder: refused, its target untouched
    const out = join(u, 'outside'); put(out, page, 'keep');
    symlinkSync(out, join(w, '00000000000000cc'), 'junction');
    assert.match(pageFilesStep(u, { op: 'away' }, { world: 'SunsetValley', guid: '00000000000000cc' }, since).error!, /is a link/);
    assert.equal(readFileSync(join(out, page), 'utf8'), 'keep');
    // defer-guid: only the guid in the head changes; the refusals leave the file as it was
    const df = join(root, 'defer', 'Sunset_Valley.txt'), body = '# lot id, objects at save, class census, worth, flags\n6c11001cbf267060 82 x 1 2\n6c11001b1fd9d1b0 3 y 1 0\n', hd = (gd: string, nhd = '00000000deadbeef') => `# clouded defer 1 guid=${gd} ticks=0000000000a1b2c3 nhd=${nhd}\n`;
    mkdirSync(join(root, 'defer'), { recursive: true });
    const dg = (since2 = since) => pageFilesStep(u, { op: 'defer-guid', world: 'Sunset_Valley' }, m, since2);
    assert.match(dg().error!, /no list/);
    writeFileSync(df, hd(g) + body);
    assert.equal(dg().result, 'pagefiles defer-guid Sunset_Valley guid f87501f6->a22f5bac rows=2 nhd=00000000');
    assert.equal(readFileSync(df, 'utf8'), hd('a22f5bac657a9d8a') + body, 'guid changed, ticks, nhd and rows kept');
    assert.equal(existsSync(`${df}.tmp`), false);
    writeFileSync(df, hd(g, '0000000000000000') + body); assert.match(dg().error!, /no save file/);
    writeFileSync(df, hd(g) + '# only comments\n'); assert.match(dg().error!, /no lot row/);
    writeFileSync(df, 'garbage\n' + body); assert.match(dg().error!, /head line is not/);
    writeFileSync(df, hd(g) + body); assert.match(dg(Date.now() + 60000).error!, /older than this run/);
    put(join(w, 'a22f5bac657a9d8a'), page, 'x'); assert.match(dg().error!, /exists already/);
    assert.equal(readFileSync(df, 'utf8'), hd(g) + body, 'refused: untouched');
    for (const bad of ['..', '../x', 'a b', '']) assert.match(pageFilesStep(u, { op: 'defer-guid', world: bad }, m, since).error!, /bad world/);
    // repro.ts asks for the menu before "away" and "defer-guid" and puts the files back at its start and at every exit
    const src = readFileSync(join(import.meta.dirname, 'repro.ts'), 'utf8');
    assert.match(src, /\nprocess\.on\('exit', \(\) => \{ pageFilesBack\(USER, console\.log\); \}\);/);
    assert.match(src, /\npageFilesBack\(USER, console\.log\);/);
    assert.match(src, /\(args\?\.op === 'away' \|\| args\?\.op === 'defer-guid'\) && \(await ag\('game_state'\)\)\.result\?\.in_world !== false/);
  } finally { rmSync(u, { recursive: true, force: true }); }
  console.log('page-files self-test ok');
}
