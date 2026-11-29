// World-loop scaling table (docs/872, AP-1): joins the steady-play rows of docs/data/world-query-census.csv
// (freq tick-loop, alarm-repeating, interaction-test) with the hand-filled annotations in
// docs/data/world-loop-scaling.csv by the key `class.method|family|type|line`.
//
//   node tools/world-loop-scaling.ts               count table (per freq, claim, exact_cut, scale), Markdown
//   node tools/world-loop-scaling.ts --rank [n]    top n (default 15) by items walked per sim-day (NOMINAL below)
//   node tools/world-loop-scaling.ts --self-check  the join and value checks on the real files, then mutants
//
// Works on Windows, Linux and macOS (Node >= 22.18, no dependencies).
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
const EXPECT: Record<string, number> = { 'tick-loop': 14, 'alarm-repeating': 58, 'interaction-test': 46 };
const COLS = ['key', 'pack', 'period', 'scale', 'per_item', 'exact_cut', 'writes_household', 'claim', 'note'];
const LISTS: Record<string, string[]> = {
  per_item: ['cheap', 'medium', 'heavy'],
  exact_cut: ['index', 'memo', 'early-exit', 'spread', 'none'],
  writes_household: ['yes', 'no', 'unknown'],
  claim: ['verified', 'inferred'],
};
const TERM = /^(lots|sims|households|venues|objects:[A-Za-z_]\w*)$/;
// Items per walk on a town of today's size, for ranking only (docs/872 §2). `tick` counts as one run per sim-minute.
const NOMINAL: Record<string, number> = { lots: 150, sims: 150, households: 60, venues: 10, objects: 30 };

type Row = Record<string, string>;
export interface Joined extends Row { freq: string }

// shortcut: plain comma split (neither file quotes a field; the note column may not hold a comma); switch to a CSV parser if one ever does.
function parse(text: string): { head: string[]; rows: string[][] } {
  const lines = text.split(/\r?\n/).filter((l) => l !== '');
  return { head: lines[0].split(','), rows: lines.slice(1).map((l) => l.split(',')) };
}

export function steady(censusText: string): { key: string; freq: string }[] {
  const { head, rows } = parse(censusText);
  const c = (n: string) => head.indexOf(n);
  return rows.filter((r) => r[c('freq')] in EXPECT)
    .map((r) => ({ key: `${r[c('class')]}.${r[c('method')]}|${r[c('family')]}|${r[c('type')]}|${r[c('line')]}`, freq: r[c('freq')] }));
}

/** Returns the joined rows and every problem found (empty = pass). */
export function check(censusText: string, annotText: string, packs: Set<string>): { rows: Joined[]; errors: string[] } {
  const errors: string[] = [];
  const a = parse(annotText);
  if (a.head.join(',') !== COLS.join(',')) errors.push(`header is not ${COLS.join(',')}`);
  const byKey = new Map<string, Row[]>();
  a.rows.forEach((r, i) => {
    if (r.length !== COLS.length) { errors.push(`annotation line ${i + 2}: ${r.length} columns, want ${COLS.length}`); return; }
    const row: Row = Object.fromEntries(COLS.map((n, j) => [n, r[j]]));
    byKey.set(row.key, [...(byKey.get(row.key) ?? []), row]);
  });
  const rows: Joined[] = [];
  const census = steady(censusText);
  const seen = new Set<string>();
  for (const { key, freq } of census) {
    if (seen.has(key)) errors.push(`census key twice: ${key}`);
    seen.add(key);
    const hit = byKey.get(key) ?? [];
    if (hit.length !== 1) { errors.push(`${key}: ${hit.length} annotations, want 1`); continue; }
    const r = hit[0];
    for (const [col, list] of Object.entries(LISTS)) if (!list.includes(r[col])) errors.push(`${key}: ${col} '${r[col]}' not in ${list.join('|')}`);
    if (!packs.has(r.pack)) errors.push(`${key}: pack '${r.pack}' is not BG, Store or a code of ep-pack-types.csv`);
    if (r.period !== 'tick' && r.period !== 'event' && !(/^\d+(\.\d+)?$/.test(r.period) && Number(r.period) > 0)) errors.push(`${key}: period '${r.period}' is not tick, event or sim-minutes`);
    if (!r.scale.split('*').every((t) => TERM.test(t))) errors.push(`${key}: scale '${r.scale}' is not a product of lots|sims|households|venues|objects:<Type>`);
    if (r.exact_cut !== 'none' && r.note.trim() === '') errors.push(`${key}: exact_cut ${r.exact_cut} needs a note`);
    rows.push({ ...r, freq });
  }
  for (const k of byKey.keys()) if (!seen.has(k)) errors.push(`annotation without a steady census row: ${k}`);
  for (const [f, n] of Object.entries(EXPECT)) {
    const inCensus = census.filter((r) => r.freq === f).length, joined = rows.filter((r) => r.freq === f).length;
    if (inCensus !== n) errors.push(`census has ${inCensus} ${f} rows, want ${n}`);
    if (joined !== n) errors.push(`${joined} annotated ${f} rows, want ${n}`);
  }
  return { rows, errors };
}

const runsPerDay = (period: string): number => period === 'event' ? 0 : 1440 / (period === 'tick' ? 1 : Number(period));
const items = (scale: string): number => scale.split('*').reduce((n, t) => n * NOMINAL[t.split(':')[0]], 1);
/** Items walked per sim-day on the nominal town; `event` rows score 0 (their rate is not known statically). */
export const score = (r: Row): number => runsPerDay(r.period) * items(r.scale);

function load(): { rows: Joined[]; errors: string[] } {
  const data = (n: string) => readFileSync(join(ROOT, 'docs', 'data', n), 'utf8');
  const packs = new Set(['BG', 'Store', ...parse(data('ep-pack-types.csv')).rows.map((r) => r[0])]);
  return check(data('world-query-census.csv'), data('world-loop-scaling.csv'), packs);
}

function table(rows: Joined[]): string {
  const out: string[] = [];
  const count = (title: string, f: (r: Joined) => string) => {
    const m = new Map<string, number>();
    for (const r of rows) m.set(f(r), (m.get(f(r)) ?? 0) + 1);
    out.push(`| ${title} | Rows |`, '|---|---:|', ...[...m].sort((x, y) => y[1] - x[1] || x[0].localeCompare(y[0])).map(([k, n]) => `| \`${k}\` | ${n} |`), '');
  };
  count('freq', (r) => r.freq);
  count('freq / claim', (r) => `${r.freq} ${r.claim}`);
  count('exact_cut', (r) => r.exact_cut);
  count('scale', (r) => r.scale.replace(/objects:\w+/g, 'objects:<Type>'));
  return out.join('\n');
}

function rank(rows: Joined[], n: number): string {
  const top = rows.filter((r) => score(r) > 0).sort((x, y) => score(y) - score(x) || x.key.localeCompare(y.key)).slice(0, n);
  return ['| # | Key | Pack | Period | Scale | Per item | Cut | Items per sim-day |', '|---:|---|---|---|---|---|---|---:|',
    ...top.map((r, i) => `| ${i + 1} | \`${r.key}\` | ${r.pack} | ${r.period} | ${r.scale} | ${r.per_item} | ${r.exact_cut} | ${Math.round(score(r))} |`)].join('\n');
}

function selfCheck(): void {
  let fail = 0;
  const ok = (cond: boolean, what: string) => { if (!cond) { fail++; console.log(`FAIL ${what}`); } };
  const real = load();
  real.errors.forEach((e) => console.log(`FAIL ${e}`));
  fail += real.errors.length;
  // Mutants on a 3-row world: each must be reported.
  const census = ['family,assembly,file,line,class,method,type,ask,freq,via', 'lots-all,A,f.cs,1,C,M,,iterate-read,tick-loop,',
    'objects-all,A,f.cs,2,C,M,T,exists,alarm-repeating,', 'lots-all,A,f.cs,3,C,N,,find-first,interaction-test,', 'lots-all,A,f.cs,4,C,L,,iterate-read,load,'].join('\n');
  const good = [COLS.join(','), 'C.M|lots-all||1,BG,tick,lots,cheap,index,no,verified,why', 'C.M|objects-all|T|2,EP3,60,objects:T,cheap,none,no,verified,',
    'C.N|lots-all||3,Store,event,lots*venues,heavy,memo,unknown,inferred,why'].join('\n');
  const packs = new Set(['BG', 'Store', 'EP3']);
  const errs = (annot: string) => check(census, annot, packs).errors.filter((e) => !/want (14|58|46)$/.test(e));
  ok(errs(good).length === 0, `good sample flagged: ${errs(good).join('; ')}`);
  const mutants: [string, string, RegExp][] = [
    ['row missing', good.split('\n').slice(0, 3).join('\n'), /0 annotations/],
    ['row twice', good + '\n' + good.split('\n')[1], /2 annotations/],
    ['pack outside list', good.replace(',EP3,', ',EP99,'), /pack 'EP99'/],
    ['period outside list', good.replace(',60,', ',daily,'), /period 'daily'/],
    ['scale outside list', good.replace('lots*venues', 'lots*cars'), /scale 'lots\*cars'/],
    ['per_item outside list', good.replace(',heavy,', ',huge,'), /per_item 'huge'/],
    ['exact_cut outside list', good.replace(',memo,', ',cache,'), /exact_cut 'cache'/],
    ['writes_household outside list', good.replace(',unknown,', ',maybe,'), /writes_household 'maybe'/],
    ['claim outside list', good.replace(',inferred,', ',guessed,'), /claim 'guessed'/],
    ['cut without note', good.replace('index,no,verified,why', 'index,no,verified,'), /needs a note/],
    ['orphan annotation', good + '\nC.L|lots-all||4,BG,tick,lots,cheap,none,no,verified,', /without a steady census row/],
  ];
  for (const [name, annot, want] of mutants) ok(errs(annot).some((e) => want.test(e)), `mutant not caught: ${name}`);
  ok(check(census, good, packs).errors.some((e) => /census has 1 tick-loop rows, want 14/.test(e)), 'mutant not caught: counts per freq');
  ok(score({ period: '720', scale: 'lots*venues' }) === 2 * 150 * 10 && score({ period: 'event', scale: 'lots' }) === 0, 'score');
  console.log(fail ? `self-check: ${fail} FAIL` : `self-check: PASS (${real.rows.length} rows joined, ${mutants.length + 1} mutants caught)`);
  process.exit(fail ? 1 : 0);
}

if (process.argv[1]?.endsWith('world-loop-scaling.ts')) {
  const args = process.argv.slice(2);
  if (args.includes('--self-check')) selfCheck();
  const { rows, errors } = load();
  if (errors.length) { errors.forEach((e) => console.error(e)); process.exit(1); }
  const i = args.indexOf('--rank');
  console.log(i >= 0 ? rank(rows, Number(args[i + 1]) || 15) : table(rows));
}
