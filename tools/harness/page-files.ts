// Test-only repro step run by the harness, not the game (repro.ts, docs/handoff/save-empty-lot-tests-1212.md): takes our clouding page files
// away for one load, so a save is judged by what EA wrote, not by what our pages put back.
//   page_files {op: "mark", world, lot}   the one folder <user>\ts3native\lw\clouded\<world>\<guid> with a page of that lot written since this repro began
//   page_files {op: "away"}               that folder -> <guid>.away (only at the main menu, checked by repro.ts)
//   page_files {op: "back"}               back again; files the load wrote meanwhile stay, a file in both = the moved original wins
//   page_files {op: "defer-guid", world}  the guid in the head line of <user>\ts3native\lw\clouded\defer\<world>.txt (world as the file name, e.g. Sunset_Valley) is
//                                         changed, ticks, nhd (the save mark) and the rows stay: the next load finds no page files of that guid and must load-now. Main menu only.
//                                         Refused: a list without a nonzero nhd or a lot row, older than this run (startedAt), behind a link, or a head not as written by clouded.cpp.
//   page_files {op: "damage", lot}          one byte of the lot's newest page of the marked folder is flipped; only a page written since this repro began
//                                         (never an older page, header, manifest or .keep)
//                                         part "hdr": the header cut short instead; part "copy": the page's second copy
//                                         ([Clouded] PageCopy) is flipped, after the page itself was damaged
//   page_files {op: "intact", lot, save}    that damaged page is still there with the same bytes and its header, and Saves holds a <save>.sims3.keep-*
//                                         copy of this run with a .nhd
//   page_files {op: "healed"}                after a second copy was used: the damaged page is written again with its old bytes, the damaged
//                                         bytes are in <page>.damaged and copy.<lot>.<gen>.pkg holds the old bytes too ([Clouded] PageCopy)
//   page_files {op: "bad", lot}             the lot is still on the world's damaged list (bad.txt)
//   page_files {op: "absent", save}         fails when Saves already holds anything named <save>.sims3*
//   page_files {op: "log-mark", lot}        counts the lot's page-refused lines before the reload
//   page_files {op: "lot-back", lot, before, now}  FAIL when the lot holds fewer objects than before and no newer page-refused line reports it
// mutant: ["a lot off the damaged list passes", "|| !readFileSync(f, 'latin1').split('\\n').includes(id)", ""]
// mutant: ["a page still damaged passes", "sha(f) !== m.page.orig", "false"]
// mutant: ["a silently empty lot passes", "now < before && again < 1", "false"]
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
// mutant: ["an older run's page is damaged", "p.mtimeMs >= since", "true"]
// mutant: ["a rewritten page counts as kept", "sha(f) !== m.page.sha", "false"]
// mutant: ["no save copy needed", "if (!copy)", "if (false)"]
// mutant: ["a page of an older run counts", "statSync(join(root, g, f)).mtimeMs >= since", "true"]
import { createHash } from 'node:crypto';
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

export type PageMark = { world?: string; guid?: string; refused?: number; page?: { name: string; sha: string; orig: string; hdr?: string } };
const SAVE = /^Repro-[A-Za-z0-9-]+$/, LOT_HEX = /^(0x)?[0-9a-fA-F]{16}$/;
const sha = (f: string) => createHash('sha256').update(readFileSync(f)).digest('hex');

function damage(dir: string, lot: string, m: PageMark, since: number, part?: string): string {
  if (!LOT_HEX.test(lot)) throw new Error(`page_files damage: bad lot ${JSON.stringify(lot)}`);
  const pre = `page.${lot.replace(/^0x/i, '').toLowerCase()}.`;
  // names are page.<lot>.<gen as 8 hex>.pkg, so the last by name is the newest generation
  const name = readdirSync(dir).filter(f => f.startsWith(pre) && f.endsWith('.pkg')).sort().pop();
  const p = name ? lstatSync(join(dir, name)) : null;
  if (!name || !p || !p.isFile() || !(p.mtimeMs >= since)) throw new Error('page_files damage: no page of this lot written since this repro began');
  const f = join(dir, name), b = readFileSync(f);
  if (!b.length) throw new Error('page_files damage: the page is empty already');
  const orig = sha(f);
  if (part === 'copy') { // shipped PageCopy=1: with page and copy both bad the load goes on to the older page
    const c = join(dir, name.replace(/^page/, 'copy')), cb = existsSync(c) ? readFileSync(c) : null;
    if (!cb?.length) throw new Error('page_files damage: no second copy of this page');
    cb[cb.length >> 1] ^= 0xff;
    writeFileSync(c, cb);
    return `pagefiles damage ${name.replace(/^page/, 'copy')} bytes=${cb.length} at=${cb.length >> 1}`;
  }
  if (part === 'hdr') { // the header cut short, the page bytes untouched
    const h = `${f}.hdr`, hb = readFileSync(h);
    if (hb.length <= 10) throw new Error('page_files damage: the header is short already');
    m.page = { name, sha: orig, orig, hdr: sha(h) };
    writeFileSync(h, hb.subarray(0, 10));
    return `pagefiles damage ${name} header bytes=10 of ${hb.length}`;
  }
  b[b.length >> 1] ^= 0xff;
  writeFileSync(f, b);
  m.page = { name, sha: sha(f), orig };
  return `pagefiles damage ${name} bytes=${b.length} at=${b.length >> 1}`;
}

function intact(user: string, dir: string, save: string, m: PageMark, since: number): string {
  if (!SAVE.test(save)) throw new Error(`page_files intact: bad save ${JSON.stringify(save)}`);
  if (!m.page) throw new Error('page_files intact: no damage before');
  const f = join(dir, m.page.name);
  if (!existsSync(f) || !existsSync(`${f}.hdr`) || sha(f) !== m.page.sha) throw new Error(`page_files intact: ${m.page.name} or its header is gone or changed`);
  const saves = join(user, 'Saves');
  const copy = readdirSync(saves).find(n => n.startsWith(`${save}.sims3.keep-`) && !n.endsWith('.part') && statSync(join(saves, n)).birthtimeMs >= since &&
    readdirSync(join(saves, n)).some(x => x.endsWith('.nhd') && statSync(join(saves, n, x)).size > 0));
  if (!copy) throw new Error(`page_files intact: no ${save}.sims3.keep-* copy of this run`);
  return `pagefiles intact page=${m.page.name} copy=${copy}`;
}
function healed(dir: string, m: PageMark): string {
  if (!m.page) throw new Error('page_files healed: no damage before');
  const f = join(dir, m.page.name), copy = join(dir, m.page.name.replace(/^page/, 'copy'));
  if (!existsSync(f) || sha(f) !== m.page.orig) throw new Error(`page_files healed: ${m.page.name} is not written again`);
  if (!existsSync(`${f}.damaged`) || sha(`${f}.damaged`) !== m.page.sha) throw new Error(`page_files healed: the damaged bytes of ${m.page.name} are not kept`);
  if (!existsSync(copy) || sha(copy) !== m.page.orig) throw new Error(`page_files healed: no good copy of ${m.page.name}`);
  if (m.page.hdr && (!existsSync(`${f}.hdr`) || sha(`${f}.hdr`) !== m.page.hdr)) throw new Error(`page_files healed: the header of ${m.page.name} is not written again`);
  return `pagefiles healed ${m.page.name}`;
}
function bad(dir: string, lot: string): string {
  if (!LOT_HEX.test(lot)) throw new Error(`page_files bad: bad lot ${JSON.stringify(lot)}`);
  const f = join(dir, 'bad.txt'), id = lot.replace(/^0x/i, '').toLowerCase();
  if (!existsSync(f) || !readFileSync(f, 'latin1').split('\n').includes(id)) throw new Error(`page_files bad: lot ${lot} is not on the damaged list`);
  return `pagefiles bad ${lot} listed`;
}
// the damaged lot after the reload: its content is back, or the load / recloud-in refused its page again (a line newer than the mark)
const refusals = (log: string, lot: string) => log.split(`clouded: recloud page-refused lot=0x${lot.toUpperCase()} `).length - 1;
function lotBack(lot: string, before: number, now: number, m: PageMark, log: string): string {
  if (m.refused === undefined) throw new Error('page_files lot-back: no log-mark before');
  if (!(before > 0) || !(now >= 0)) throw new Error(`page_files lot-back: bad object counts before=${before} now=${now}`);
  const again = refusals(log, lot) - m.refused;
  if (now < before && again < 1) throw new Error(`page_files lot-back: present and not reported, objects ${now} of ${before}, no page-refused line since the reload`);
  return `pagefiles lot-back objects=${now}/${before} refused=${again}`;
}
export function pageFilesStep(user: string, args: { op?: string; world?: string; lot?: string; save?: string; before?: string | number; now?: string | number } | undefined, m: PageMark, since: number, log: () => string = () => ''): { ok: boolean; result?: string; error?: string } {
  try {
    const a = args ?? {};
    if (a.op === 'defer-guid') return { ok: true, result: deferGuid(user, String(a.world ?? ''), since) };
    if (a.op === 'absent') { // the run writes this save itself: a file of that name from before is not ours
      const save = String(a.save ?? '');
      if (!SAVE.test(save)) throw new Error(`page_files absent: bad save ${JSON.stringify(save)}`);
      const saves = join(user, 'Saves'), old = (existsSync(saves) ? readdirSync(saves) : []).filter(n => n.toLowerCase().startsWith(`${save}.sims3`.toLowerCase()));
      if (old.length) throw new Error(`page_files absent: ${old.join(', ')} exists from before the run`);
      return { ok: true, result: `pagefiles absent ${save}` };
    }
    if (a.op === 'log-mark') { m.refused = refusals(log(), String(a.lot ?? '')); return { ok: true, result: `pagefiles log-mark refused=${m.refused}` }; }
    if (a.op === 'lot-back') return { ok: true, result: lotBack(String(a.lot ?? ''), Number(a.before ?? NaN), Number(a.now ?? NaN), m, log()) };
    if (a.op === 'mark') {
      // no lot: any lot's new page marks the folder (a repro whose own lot's page is still pending, e.g. the ep-venue save)
      const lot = a.lot == null ? '' : String(a.lot).replace(/^0x/i, '').toLowerCase(), world = String(a.world ?? '');
      if (!WORLD.test(world) || (lot && !GUID.test(lot))) throw new Error(`page_files: bad world or lot ${JSON.stringify([a.world, a.lot])}`);
      const root = join(cloudedRoot(user), world), pre = lot ? `page.${lot}.` : 'page.';
      const hit = (existsSync(root) ? readdirSync(root) : []).filter(g => GUID.test(g) && readdirSync(join(root, g)).some(f => f.startsWith(pre) && f.endsWith('.pkg') && statSync(join(root, g, f)).mtimeMs >= since));
      if (hit.length !== 1) throw new Error(`page_files: ${hit.length} game folders under ${world} hold a new page of ${lot || 'any lot'} (want 1)`);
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
    if (a.op === 'damage') return { ok: true, result: damage(dir, String(a.lot ?? ''), m, since, (a as { part?: string }).part) };
    if (a.op === 'healed') return { ok: true, result: healed(dir, m) };
    if (a.op === 'bad') return { ok: true, result: bad(dir, String(a.lot ?? '')) };
    if (a.op === 'intact') return { ok: true, result: intact(user, dir, String(a.save ?? ''), m, since) };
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
    { // damaged lot after the reload: good and bad sample logs; a save of the run's name from before stops it
      const line = `ts3native: clouded: recloud page-refused lot=0x${lot.toUpperCase()} gen=1: page crc\n`, mk: PageMark = {};
      let text = line;
      const run = (a: object) => pageFilesStep(u, a, mk, since, () => text), back = (before: number, now: number) => run({ op: 'lot-back', lot, before, now });
      assert.match(back(100, 100).error!, /no log-mark/);
      assert.equal(run({ op: 'log-mark', lot }).result, 'pagefiles log-mark refused=1');
      assert.match(back(100, 0).error!, /present and not reported/);
      assert.equal(back(100, 100).result, 'pagefiles lot-back objects=100/100 refused=0');
      assert.match(back(0, 0).error!, /bad object counts/);
      text += line.replace(lot.toUpperCase(), '6C11001D27D24720');
      assert.equal(back(100, 0).ok, false);
      text += line;
      assert.equal(back(100, 0).result, 'pagefiles lot-back objects=0/100 refused=1');
      assert.equal(run({ op: 'absent', save: 'Repro-Damaged-1' }).ok, true);
      put(join(u, 'Saves'), 'Repro-Damaged-1.sims3', 's');
      assert.match(run({ op: 'absent', save: 'Repro-Damaged-1' }).error!, /exists from before/);
      rmSync(join(u, 'Saves'), { recursive: true, force: true });
    }
    for (const world of ['..', '../x', 'Sunset Valley', '']) assert.equal(step({ op: 'mark', world, lot }).ok, false, world);
    assert.equal(step({ op: 'mark', world: 'SunsetValley', lot: '../x' }).ok, false);
    assert.match(step({ op: 'mark', world: 'Riverview', lot }).error!, /0 game folders/);
    assert.match(step({ op: 'mark', world: 'SunsetValley', lot: '0x7D6F001A00D62480' }).error!, /0 game folders/, 'named lot without a page');
    assert.equal(step({ op: 'mark', world: 'SunsetValley' }).result, 'pagefiles mark SunsetValley files=2', 'no lot: any new page');
    assert.match(step({ op: 'mark', world: 'Riverview' }).error!, /0 game folders .* any lot/, 'no lot, no new page: hollow');
    assert.equal(step({ op: 'mark', world: 'SunsetValley', lot: '0x6C11001CBF267060' }).result, 'pagefiles mark SunsetValley files=2');
    assert.equal(m.guid, g);
    assert.match(step({ op: 'bad', lot }).error!, /not on the damaged list/);
    put(d, 'bad.txt', '6c11001cbf267060\n');
    assert.match(step({ op: 'bad', lot: '0x6C11001D27D24720' }).error!, /not on the damaged list/);
    assert.equal(step({ op: 'bad', lot: '0x6C11001CBF267060' }).result, 'pagefiles bad 0x6C11001CBF267060 listed');
    rmSync(join(d, 'bad.txt'));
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
    // damage / intact: only a page of this run, and it counts as kept only with the same bytes, its header and a save copy
    const g2 = '00000000000000dd', d2 = join(w, g2), m2: PageMark = { world: 'SunsetValley', guid: g2 }, p2 = 'page.6c11001cbf267060.00000002.pkg';
    const run = (a: object, s2 = since) => pageFilesStep(u, a, m2, s2), lot2 = '0x6C11001CBF267060';
    put(d2, p2, 'abcd'); put(d2, `${p2}.hdr`, 'h');
    assert.match(run({ op: 'damage', lot: lot2 }, Date.now() + 60000).error!, /no page of this lot/);
    assert.match(run({ op: 'intact', save: 'Repro-X' }).error!, /no damage before/);
    assert.equal(run({ op: 'damage', lot: lot2 }).result, `pagefiles damage ${p2} bytes=4 at=2`);
    assert.notEqual(readFileSync(join(d2, p2), 'latin1'), 'abcd');
    assert.equal(readFileSync(join(d2, `${p2}.hdr`), 'utf8'), 'h');
    mkdirSync(join(u, 'Saves'), { recursive: true });
    assert.match(run({ op: 'intact', save: 'Repro-X' }).error!, /no Repro-X\.sims3\.keep/);
    put(join(u, 'Saves', 'Repro-X.sims3.keep-20261228-000000'), 'a.nhd', 'n');
    assert.equal(run({ op: 'intact', save: 'Repro-X' }).ok, true);
    writeFileSync(join(d2, p2), 'abcd');
    assert.match(run({ op: 'intact', save: 'Repro-X' }).error!, /gone or changed/);
    assert.match(run({ op: 'healed' }).error!, /damaged bytes .* not kept/);
    const g3 = '00000000000000ee', d3 = join(w, g3), m3: PageMark = { world: 'SunsetValley', guid: g3 }, run3 = (a: object) => pageFilesStep(u, a, m3, since);
    put(d3, p2, 'abcd'); put(d3, `${p2}.hdr`, '0123456789abcdef');
    assert.equal(run3({ op: 'damage', lot: lot2, part: 'hdr' }).result, `pagefiles damage ${p2} header bytes=10 of 16`);
    put(d3, `${p2}.damaged`, 'abcd'); put(d3, p2.replace(/^page/, 'copy'), 'abcd');
    assert.match(run3({ op: 'healed' }).error!, /header of .* not written again/);
    put(d3, `${p2}.hdr`, '0123456789abcdef');
    assert.equal(run3({ op: 'healed' }).ok, true);
    rmSync(join(d3, p2.replace(/^page/, 'copy')), { force: true });
    assert.match(run3({ op: 'damage', lot: lot2, part: 'copy' }).error!, /no second copy/);
    const c2 = p2.replace(/^page/, 'copy'); writeFileSync(join(d3, c2), 'abcd');
    assert.equal(run3({ op: 'damage', lot: lot2, part: 'copy' }).result, `pagefiles damage ${c2} bytes=4 at=2`);
    assert.notEqual(readFileSync(join(d3, c2), 'latin1'), 'abcd');
    put(d2, `${p2}.damaged`, Buffer.from([0x61, 0x62, 0x63 ^ 0xff, 0x64]).toString('latin1'));
    writeFileSync(join(d2, `${p2}.damaged`), Buffer.from([0x61, 0x62, 0x63 ^ 0xff, 0x64]));
    assert.match(run({ op: 'healed' }).error!, /no good copy/);
    put(d2, p2.replace('page', 'copy'), 'abcd');
    assert.equal(run({ op: 'healed' }).ok, true);
    writeFileSync(join(d2, p2), 'abXd');
    assert.match(run({ op: 'healed' }).error!, /not written again/);
  } finally { rmSync(u, { recursive: true, force: true }); }
  console.log('page-files self-test ok');
}
