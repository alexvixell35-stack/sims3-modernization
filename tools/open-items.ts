// Open-items collector: what is parked, not built, not run or not merged, across PLAN.md, docs/handoff/*.md and an optional memory dir.
//   node tools/open-items.ts [--topic <regex>] [--memory <dir>] [--status <regex>] [--branch-state [--base master]] [--self-test]
// --branch-state: adds per item the branches named in its text (gaps|feature|bugfix|docs|import|... /name) with: tip short hash, MERGED (is-ancestor of base) or UNMERGED+ahead count, or MISSING.
// One line per item: `file:line  status  summary(<=160 chars)`, then counts per status. An item is a bullet / numbered / table line that carries a
// status keyword, or any bullet / numbered line under a heading containing "Next" (status NEXT). --topic filters on the whole line, case-insensitive
// (e.g. "cloud|page-in|spawn"). Read-only; the memory dir is never hard-coded (pass --memory).
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..');
// first match wins; order = strongest claim first
export const STATUS: [string, RegExp][] = [
  ['NOT-BUILT', /\bnot (?:yet )?built\b/i],
  ['NOT-RUN', /\bnot (?:yet )?run\b/i],
  ['NOT-MERGED', /\b(?:not (?:yet )?merged|unmerged)\b/i],
  ['PARKED', /\bparked\b/i],
  ['OPEN', /\bopen (?:item|question|decision|gap)s?\b|\(open\)|\bOPEN\b|\bD\d open\b/],
];
const BULLET = /^\s*(?:[-*+]|\d+[.)])\s+\S|^\s*\|.*\|\s*$/;
const NEXT_HEAD = /^\s{0,3}(?:#{1,6}\s+.*\bnext\b|\*\*next\b[^*]*\*\*)/i;
const HEAD = /^\s{0,3}#{1,6}\s/;

export type Item = { file: string; line: number; status: string; summary: string };

const clean = (s: string) => s.replace(/^\s*(?:[-*+]|\d+[.)])\s+/, '').replace(/[*`_]|\|/g, ' ').replace(/\s+/g, ' ').trim();
const cut = (s: string, n = 160) => (s.length <= n ? s : s.slice(0, n - 3) + '...');

export function scan(text: string, file: string): Item[] {
  const out: Item[] = [];
  let inNext = false;
  text.split(/\r?\n/).forEach((raw, i) => {
    if (HEAD.test(raw)) inNext = NEXT_HEAD.test(raw);
    else if (NEXT_HEAD.test(raw)) { inNext = true; return; } // "**Next, in order:**" bold lead-in
    const isBullet = BULLET.test(raw), isDesc = /^description:/.test(raw);
    if (!isBullet && !isDesc) { if (inNext && raw.trim() === '' ) return; return; }
    let status = STATUS.find(([, re]) => re.test(raw))?.[0];
    if (!status && inNext && isBullet) status = 'NEXT';
    if (status) out.push({ file, line: i + 1, status, summary: cut(clean(isDesc ? raw.slice(12) : raw)) });
  });
  return out;
}

export function collect(root: string, memoryDir?: string): Item[] {
  const files: [string, string][] = [];
  if (existsSync(join(root, 'PLAN.md'))) files.push([join(root, 'PLAN.md'), 'PLAN.md']);
  const h = join(root, 'docs', 'handoff');
  if (existsSync(h)) for (const f of readdirSync(h).sort()) if (f.endsWith('.md')) files.push([join(h, f), `docs/handoff/${f}`]);
  if (memoryDir && existsSync(memoryDir)) for (const f of readdirSync(memoryDir).sort()) if (f.endsWith('.md') && f !== 'MEMORY.md') files.push([join(memoryDir, f), `memory/${f}`]);
  return files.flatMap(([p, name]) => scan(readFileSync(p, 'utf8'), name));
}

export const BRANCH_RE = /\b(?:feature|bugfix|hotfix|release|docs|gaps|import|integration|test)\/(?!\d|handoff\b)[A-Za-z0-9._-]*[A-Za-z0-9_]/g;
export const branchesOf = (s: string) => [...new Set(s.match(BRANCH_RE) ?? [])];
type Git = (a: string[]) => string | null;
const realGit: Git = a => { try { return execFileSync('git', a, { windowsHide: true, cwd: ROOT, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], timeout: 30000 }).trim(); } catch { return null; } };
// one branch: local or origin/dev remote ref; MERGED when its tip is an ancestor of base
export function branchState(b: string, base: string, git: Git = realGit): string {
  const ref = [b, 'refs/remotes/dev/' + b, 'refs/remotes/origin/' + b].find(r => git(['rev-parse', '--verify', '-q', r + '^{commit}']) !== null);
  if (!ref) return b + ' MISSING';
  const tip = git(['rev-parse', '--short=9', ref + '^{commit}']);
  if (git(['merge-base', '--is-ancestor', ref, base]) !== null) return b + '@' + tip + ' MERGED';
  return b + '@' + tip + ' UNMERGED+' + (git(['rev-list', '--count', base + '..' + ref]) ?? '?');
}

export const format = (items: Item[]) => {
  const counts = new Map<string, number>(); for (const i of items) counts.set(i.status, (counts.get(i.status) ?? 0) + 1);
  return [...items.map(i => `${i.file}:${i.line}  ${i.status}  ${i.summary}`),
    `total ${items.length}: ${[...counts].map(([k, v]) => `${k} ${v}`).join(', ') || '-'}`];
};

function main(argv: string[]) {
  const arg = (k: string) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : undefined; };
  const topic = arg('--topic'), status = arg('--status'), mem = arg('--memory');
  if (argv.includes('--topic') && !topic) { console.error('--topic needs a regex'); process.exit(2); }
  let items = collect(ROOT, mem ? resolve(mem) : undefined);
  if (topic) { const re = new RegExp(topic, 'i'); items = items.filter(i => re.test(i.summary) || re.test(i.file)); }
  if (status) { const re = new RegExp(status, 'i'); items = items.filter(i => re.test(i.status)); }
  const base = arg('--base') ?? 'master';
  for (const l of format(items)) console.log(argv.includes('--branch-state') && !l.startsWith('total ') ? l + branchesOf(l).map(b => '\n    -> ' + branchState(b, base)).join('') : l);
}

async function selfTest() {
  const assert = (await import('node:assert')).strict;
  const t = `# Title
- 2026-12-05 (born script state, NOT RUN): docs/370 queue ready
- plain done item
* Spawn gate is NOT BUILT yet for generic objects
| row | parked until Thursday |
1. branch feature/x is not merged
- Question D3 (open) for Rodney
- this has an open door, no status
## Next, in order
1. do the first thing
- second thing, clouded
text line that is no bullet, parked
## Other
- a bullet after the next section
**Next, in order:**
- bold lead-in item
`;
  const r = scan(t, 'f.md').map(i => `${i.line}:${i.status}`);
  assert.deepEqual(r, ['2:NOT-RUN', '4:NOT-BUILT', '5:PARKED', '6:NOT-MERGED', '7:OPEN', '10:NEXT', '11:NEXT', '16:NEXT']);
  assert.equal(scan('- ' + 'x'.repeat(300) + ' parked', 'f')[0].summary.length, 160);
  assert.equal(scan('- **bold** `code` | x parked', 'f')[0].summary, 'bold code x parked');
  assert.deepEqual(scan('description: "READ FIRST: ready queues, 12 unmerged branches"', 'm')[0].status, 'NOT-MERGED');
  assert.equal(format([{ file: 'a', line: 1, status: 'OPEN', summary: 's' }, { file: 'b', line: 2, status: 'OPEN', summary: 't' }]).at(-1), 'total 2: OPEN 2');
  assert.equal(format([]).at(-1), 'total 0: -');
  assert.deepEqual(branchesOf('x (branch gaps/born-urn-1205 , on bugfix/a.b-1) and gaps/born-urn-1205, docs/370 docs/handoff/x.md'), ['gaps/born-urn-1205', 'bugfix/a.b-1']);
  const fake = (m: Record<string, string | null>): Git => a => (a.join(' ') in m ? m[a.join(' ')] : null);
  assert.equal(branchState('gaps/x', 'master', fake({})), 'gaps/x MISSING');
  const g = fake({ 'rev-parse --verify -q gaps/x^{commit}': 'h', 'rev-parse --short=9 gaps/x^{commit}': 'abc', 'rev-list --count master..gaps/x': '3' });
  assert.equal(branchState('gaps/x', 'master', g), 'gaps/x@abc UNMERGED+3');
  assert.equal(branchState('gaps/x', 'master', fake({ 'rev-parse --verify -q gaps/x^{commit}': 'h', 'rev-parse --short=9 gaps/x^{commit}': 'abc', 'merge-base --is-ancestor gaps/x master': '' })), 'gaps/x@abc MERGED');
  assert.ok(relative(ROOT, join(ROOT, 'PLAN.md')) === 'PLAN.md');
  console.log('open-items self-test ok');
}

if (process.argv.includes('--self-test')) await selfTest(); else main(process.argv.slice(2));
