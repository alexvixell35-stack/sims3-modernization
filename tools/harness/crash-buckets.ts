// Crash buckets: every crashed queue job grouped by crash signature, with a rate per 100 game-hours, so the crashes that
// repeat stand out from one-offs (the idea of Crashpad / Sentry grouping: same fault site = same bucket).
// Bucket key: from the crash-ledger triage line (row.crash), the exception kind (with reading / writing) + fault module + RVA.
// The rest of the exception text (memory state, NULL, unmappable) is kept per bucket as details. A report without a module
// base is keyed by the low 16 bits of the address (module bases are 64 KB aligned) and joins the one bucket of the same kind
// and module whose RVA has those low bits, counted as weak (known-causes.ts matches the same way). A crashed job without a
// triage line is bucketed as "no crash report" with its exit code.
//   node tools/harness/crash-buckets.ts [--dir <dir>] [--since YYYY-MM-DD] [--queue <regex>] [--top N] [--md]
//        reads <dir>/<queue>-<date>.jsonl (default probe-out/queue); --since and --queue filter by file name
//   node tools/harness/crash-buckets.ts --self-check
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { CRASH_LINE, loadCauses, matchCause, type KnownCause } from './known-causes.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const ROWS = /^(.*)-(\d{4}-\d{2}-\d{2})\.jsonl$/;
// EA crash sites with a fix of ours (the adaptive diag kit's list, docs/316 §6): "TS3W+0x2824D0" -> "lotlevel1 ([EaCrashFixes] LotLevelPastEnd)"
const KNOWN_SITES = join(ROOT, 'tools', 'player', 'ts3-kit', 'payload', 'adaptdiag', 'ts3native.adaptdiag-known.tsv');
export function loadSites(path = KNOWN_SITES): Map<string, string> {
  const out = new Map<string, string>();
  let text = '';
  try { text = readFileSync(path, 'utf8'); } catch { return out; }
  for (const l of text.split('\n')) {
    const c = l.replace(/\r$/, '').split('\t'), m = /^([^+\s]+)\+0x([0-9a-f]+)$/i.exec(c[3] ?? '');
    if (c[1] === 'crash' && m) out.set(`${m[1].toLowerCase()}+${parseInt(m[2], 16)}`, `${c[0]}${c[7] && c[7] !== '-' ? ` (${c[7]})` : ''}`);
  }
  return out;
}
const siteKey = (module: string, rva: number) => `${module.toLowerCase().replace(/\.(exe|dll|asi)$/, '')}+${rva}`;

export type Row = { queue?: string; job?: string; minutes?: number; crashed?: boolean; crash?: string | null; save?: string; exitCode?: number | null };
export type Bucket = { sig: string; kind: string; module: string; rva: number | null; low16: number; n: number; weak: number; variants: Map<string, number>;
  queues: Set<string>; saves: Set<string>; first: string; last: string; stacks: Map<string, number>; jobs: string[]; cause: string; site: string };
export type Report = { rows: number; hours: number; crashed: number; files: number; buckets: Bucket[] };
type Crash = { sig: string; kind: string; detail: string; module: string; rva: number | null; low16: number; at: string; stack: string; line: string };

// one crash line: kind (exception + reading/writing), detail (the rest, addresses masked), fault module, RVA when the report had the
// module base, else the low 16 bits of the address (module bases are 64 KB aligned)
export function crashOf(m: RegExpMatchArray, rest: string): Crash {
  const t = m[1].replace(/\s+/g, ' ').trim(), k = /^(.*?)(?: (?:from|to) address 0x[0-9a-f]+)?(?:\s*[;(](.*))?$/i.exec(t)!;
  const kind = k[1].trim(), detail = (k[2] ?? '').replace(/0x[0-9a-f]+/gi, '0x?').replace(/[);\s]+$/, '').trim();
  const addr = parseInt(m[2], 16), rva = m[4] ? parseInt(m[4], 16) : null, low16 = (rva ?? addr) & 0xffff;
  const where = rva !== null ? `${m[3]}+0x${rva.toString(16)}` : `${m[3]}@~0x${low16.toString(16).padStart(4, '0')}`;
  return { sig: `${kind} | ${where}`, kind, detail, module: m[3], rva, low16, at: m[0].trim().split(/\s+/)[0], stack: rest, line: `${m[0].trim()} ${rest}` };
}

// crashes of one crashed row (each signature once)
export function crashesOf(row: Row): Crash[] {
  const text = row.crash ?? '', out = new Map<string, Crash>();
  for (const m of text.matchAll(CRASH_LINE)) {
    const c = crashOf(m, text.slice(m.index! + m[0].length).split('\n')[0].trim());
    if (!out.has(c.sig)) out.set(c.sig, c);
  }
  if (!out.size) { const sig = `no crash report | exit ${row.exitCode ?? '?'}`; return [{ sig, kind: sig, detail: '', module: '', rva: null, low16: 0, at: '', stack: '', line: '' }]; }
  return [...out.values()];
}

const add = <K>(m: Map<K, number>, k: K, n = 1) => m.set(k, (m.get(k) ?? 0) + n);

export function bucket(rows: Row[], causes: KnownCause[] = loadCauses(), sites: Map<string, string> = loadSites()): Omit<Report, 'files'> {
  const map = new Map<string, Bucket>();
  let hours = 0, crashed = 0;
  for (const r of rows) {
    hours += (r.minutes ?? 0) / 60;
    if (!r.crashed) continue;
    crashed++;
    for (const c of crashesOf(r)) {
      let b = map.get(c.sig);
      if (!b) map.set(c.sig, b = { sig: c.sig, kind: c.kind, module: c.module, rva: c.rva, low16: c.low16, n: 0, weak: 0, variants: new Map(), queues: new Set(), saves: new Set(), first: '', last: '', stacks: new Map(), jobs: [], cause: '', site: '' });
      b.n++;
      if (c.detail) add(b.variants, c.detail);
      if (r.queue) b.queues.add(r.queue);
      if (r.save) b.saves.add(r.save);
      if (c.at && (!b.first || c.at < b.first)) b.first = c.at;
      if (c.at && c.at > b.last) b.last = c.at;
      if (c.stack) add(b.stacks, c.stack);
      if (b.jobs.length < 3 && r.job) b.jobs.push(`${r.queue ?? '?'}/${r.job}`);
      if (!b.cause && c.line) b.cause = matchCause({ crashed: true, crash: c.line }, causes)?.id ?? '';
    }
  }
  // a report without a module base joins the one bucket of the same kind and module whose RVA has the same low 16 bits (weak, as
  // known-causes.ts matches); with no such bucket, or more than one, it stays on its own
  for (const b of [...map.values()]) {
    if (b.rva !== null || !b.module) continue;
    const to = [...map.values()].filter(x => x.rva !== null && x.kind === b.kind && x.module.toLowerCase() === b.module.toLowerCase() && (x.rva & 0xffff) === b.low16);
    if (to.length !== 1) continue;
    const t = to[0];
    t.n += b.n; t.weak += b.n;
    for (const [k, n] of b.variants) add(t.variants, k, n);
    for (const [k, n] of b.stacks) add(t.stacks, k, n);
    b.queues.forEach(q => t.queues.add(q)); b.saves.forEach(s => t.saves.add(s));
    if (b.first && (!t.first || b.first < t.first)) t.first = b.first;
    if (b.last > t.last) t.last = b.last;
    t.jobs = [...t.jobs, ...b.jobs].slice(0, 3);
    t.cause ||= b.cause;
    map.delete(b.sig);
  }
  for (const b of map.values()) if (b.rva !== null && b.module) { const s = sites.get(siteKey(b.module, b.rva)); if (s) b.site = s; }
  return { rows: rows.length, hours, crashed, buckets: [...map.values()].sort((a, b) => b.n - a.n || a.sig.localeCompare(b.sig)) };
}

export function readRows(dir: string, since = '', queue?: RegExp): { rows: Row[]; files: number } {
  const rows: Row[] = [];
  let files = 0;
  for (const f of readdirSync(dir)) {
    const m = ROWS.exec(f);
    if (!m || m[2] < since || (queue && !queue.test(m[1]))) continue;
    files++;
    for (const l of readFileSync(join(dir, f), 'utf8').split('\n')) {
      if (!l.trim()) continue;
      try { const r = JSON.parse(l) as Row; rows.push({ ...r, queue: r.queue ?? m[1] }); } catch { /* a torn last line of a running queue */ }
    }
  }
  return { rows, files };
}

const per100 = (n: number, h: number) => (h > 0 ? (n / h) * 100 : 0).toFixed(2);
const day = (iso: string) => iso.slice(0, 10) || '-';

export function render(r: Report, top: number, md: boolean): string {
  const head = `crash buckets: ${r.crashed} crashed of ${r.rows} jobs, ${r.hours.toFixed(1)} game-hours, ${r.files} row files; ${r.buckets.length} buckets`;
  const bs = r.buckets.slice(0, top);
  const top1 = (m: Map<string, number>) => [...m].sort((x, y) => y[1] - x[1]);
  if (md) return [head, '', '| crashes | per 100 h | queues | worlds | first | last | known cause / EA site | fault site | details | top stack |', '|---:|---:|---:|---:|---|---|---|---|---|---|',
    ...bs.map(b => `| ${b.n}${b.weak ? ` (${b.weak} weak)` : ''} | ${per100(b.n, r.hours)} | ${b.queues.size} | ${b.saves.size} | ${day(b.first)} | ${day(b.last)} | ${[b.cause, b.site].filter(Boolean).join('; ') || '-'} | \`${b.sig}\` | ${top1(b.variants).map(([v, n]) => `${v} (${n})`).join('; ') || '-'} | ${top1(b.stacks)[0]?.[0] ?? '-'} |`)].join('\n');
  return [head, ...bs.flatMap(b => [
    `${String(b.n).padStart(5)} ${per100(b.n, r.hours).padStart(7)}/100h  ${b.queues.size} queues, ${b.saves.size} worlds, ${day(b.first)}..${day(b.last)}${b.weak ? `, ${b.weak} weak (no module base, low 16 bits)` : ''}${b.cause ? `, known cause ${b.cause}` : ''}${b.site ? `, EA site ${b.site}` : ''}  ${b.sig}`,
    ...(b.variants.size ? [`        details: ${top1(b.variants).map(([v, n]) => `${v} (${n})`).join('; ')}`] : []),
    ...top1(b.stacks).slice(0, 2).map(([s, n]) => `        stack (${n}): ${s}`),
    `        e.g. ${b.jobs.join(', ')}`])].join('\n');
}

if (import.meta.main) {
  const { values: o } = parseArgs({ options: { dir: { type: 'string' }, since: { type: 'string' }, queue: { type: 'string' }, top: { type: 'string' }, md: { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
  if (o['self-check']) {
    const assert = (await import('node:assert')).strict;
    const av = (addr: string, rva: string, st = 'MEM_FREE') => `xcpt X.txt\n    2026-12-01T11:52:01.000Z  ACCESS_VIOLATION reading from address ${addr}; State: ${st}  at 0x006824d0 in TS3W.exe+${rva}  stack: TS3W.exe, ts3native.asi\n`;
    const rows: Row[] = [
      { queue: 'q1', job: 'a', minutes: 60, crashed: true, crash: av('0x000337d3', '0x2824d0'), save: 'SV' },
      { queue: 'q2', job: 'b', minutes: 30, crashed: true, crash: av('0x0badf00d', '0x2824D0'), save: 'BP' }, // other address, same site: same bucket
      { queue: 'q2', job: 'c', minutes: 30, crashed: true, crash: av('0x1', '0x2824d0', 'MEM_COMMIT') },       // other memory state: same site, a detail
      { queue: 'q2', job: 'd', minutes: 60, crashed: true, crash: 'xcpt Y.txt\n  no report', exitCode: -1073741819 },
      { queue: 'q2', job: 'e', minutes: 120, crashed: false },
      { queue: 'q3', job: 'f', minutes: 60, crashed: true, crash: '    2026-12-02T01:00:00.000Z  ACCESS_VIOLATION writing to address 0x00000000 (NULL)  at 0x0a12f00c in Foo.dll  stack: Foo.dll\n' },
      // no module base, low 16 bits 0x24d0: joins the one TS3W.exe reading bucket at RVA ...24d0
      { queue: 'q4', job: 'g', minutes: 60, crashed: true, crash: '    2026-11-12T01:00:00.000Z  ACCESS_VIOLATION reading from address 0x00000010; State: MEM_FREE  at 0x006824d0 in TS3W.exe  stack: TS3W.exe\n' },
    ];
    const r = bucket(rows, [], new Map());
    assert.equal(r.rows, 7); assert.equal(r.crashed, 6); assert.equal(r.hours, 7);
    const b0 = r.buckets[0];
    assert.equal(b0.sig, 'ACCESS_VIOLATION reading | TS3W.exe+0x2824d0');
    assert.equal(b0.n, 4, 'other address or state, same site: one bucket; the no-base report joins it');
    assert.equal(b0.weak, 1);
    assert.deepEqual([...b0.variants], [['State: MEM_FREE', 3], ['State: MEM_COMMIT', 1]]);
    assert.deepEqual([...b0.queues], ['q1', 'q2', 'q4']); assert.equal(b0.saves.size, 2);
    assert.equal(b0.stacks.get('TS3W.exe, ts3native.asi'), 3);
    assert.equal(b0.first, '2026-11-12T01:00:00.000Z');
    assert.ok(r.buckets.some(b => b.sig === 'no crash report | exit -1073741819'));
    const foo = r.buckets.find(b => b.sig === 'ACCESS_VIOLATION writing | Foo.dll@~0xf00c');
    assert.ok(foo, 'no module base and no based bucket: low 16 bits, own bucket');
    assert.deepEqual([...foo.variants], [['NULL', 1]]);
    assert.equal(r.buckets.length, 3);
    assert.equal(per100(2, 6), '33.33');
    // two based buckets with the same low 16 bits: the no-base report stays on its own
    const two = bucket([...rows, { queue: 'q5', job: 'h', minutes: 60, crashed: true, crash: av('0x2', '0x3824d0') }], [], new Map());
    assert.ok(two.buckets.some(b => b.sig === 'ACCESS_VIOLATION reading | TS3W.exe@~0x24d0'));
    // a known cause is named on its bucket
    const kc: KnownCause[] = [{ id: 'kc-x', kind: 'crash', owner: 'o', upstream: 'u', doc: 'd', exception: 'ACCESS_VIOLATION', module: 'TS3W.exe', rva: '0x2824d0' }];
    assert.equal(bucket(rows, kc, new Map()).buckets[0].cause, 'kc-x');
    // an EA site with a fix of ours is named (the kit's list: module without extension, RVA)
    assert.equal(bucket(rows, [], new Map([[siteKey('TS3W', 0x2824d0), 'lotlevel1 (x)']])).buckets[0].site, 'lotlevel1 (x)');
    assert.match(loadSites().get(siteKey('TS3W.exe', 0x2824d0)) ?? '', /^lotlevel1 /, 'the kit list is read');
    assert.match(render({ ...r, files: 1 }, 10, false), /^crash buckets: 6 crashed of 7 jobs, 7\.0 game-hours, 1 row files; 3 buckets/);
    assert.match(render({ ...r, files: 1 }, 10, true), /\| 4 \(1 weak\) \| 57\.14 \| 3 \| 2 \| 2026-11-12 \| 2026-12-01 \| - \|/);
    console.log('crash-buckets self-check ok');
    process.exit(0);
  }
  const dir = o.dir ?? join(ROOT, 'probe-out', 'queue');
  const { rows, files } = readRows(dir, o.since ?? '', o.queue ? new RegExp(o.queue) : undefined);
  console.log(render({ ...bucket(rows), files }, Number(o.top ?? 20), !!o.md));
}
