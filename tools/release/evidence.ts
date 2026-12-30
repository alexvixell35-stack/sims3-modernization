// Release test-evidence gate (docs/RELEASE.md "Test evidence"; handoff docs/handoff/release-evidence-1220.md).
// For every fix that changed between two releases: who made it, which PR, how it was tested, tested build, stale flag.
//   node tools/release/evidence.ts --list <prev tag> <release commit>      new fixes (default diff), then older fixes whose code changed
//   node tools/release/evidence.ts --check <tag> [prev] [rel] [--full]      exit 1 + short list of what is missing
//   node tools/release/evidence.ts --write-notes <tag> [prev] [rel]         Tested section (markdown, stdout)
//   node tools/release/evidence.ts --collect <tag> <queue[=build sha]>...   our verdicts from `verdict.ts --json` into <tag>-ours.json
//   node tools/release/evidence.ts --self-test
// Data in docs/data/release-evidence/ (override: EVIDENCE_DIR): <tag>-contributor.json (reviewed; <tag>-contributor-raw.json is never
// read as evidence), <tag>-ours.json (rows from verdict.ts, written by --collect), <tag>-lenovo.json (verdicts of our second machine, source = PR comment id), <tag>-open-proofs.json, manual-items.json (changes
// --list cannot see, ignored commits), acceptances.json (explicit human acceptance of an untested fix; agents never add entries), ranges.json
// ({<tag>: {prev, rel}}; prev/rel args override). Statuses best to worst: ours (a PASS row of ours, full situation), contrib-in-game,
// decision-step (only the fix's decision step was forced), offline, none. Only ours and contrib-in-game pass on their own; the rest need an
// acceptance. Every fix is in one of two groups with its own counts: new (its default differs between the two releases, or a manual item) and older
// (same default, changed code). Both groups block --check. A stale flag (evidence build older than the last commit that mentions the fix) blocks; "unknown" build is shown, not blocking.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync, mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..');
const git = (args: string[]) => execFileSync('git', args, { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 29, timeout: 120000, windowsHide: true });
const show = (ref: string, file: string) => git(['show', `${ref}:${file}`]);
export const tunables = (src: string) => Object.fromEntries([...src.matchAll(/<(k\w+) value="([^"]*)"/g)].map(m => [m[1], m[2]]));
export function iniKeys(src: string): Record<string, string> {
  const out: Record<string, string> = {};
  let section = '';
  for (const l of src.split(/\r?\n/)) {
    const s = /^\[(.+)\]/.exec(l), k = /^(\w+)\s*=\s*([^;]*)/.exec(l);
    if (s) section = s[1]; else if (k) out[`[${section}] ${k[1]}`] = k[2].trim();
  }
  return out;
}
// new switches that ship off change nothing for a player, so they are left out
// mutant: ["evidence: a new switch shipping off listed", "&& !(a[k] === undefined && /^(False|0)$/.test(b[k]))", ""]
export const changed = (a: Record<string, string>, b: Record<string, string>) => [...new Set([...Object.keys(a), ...Object.keys(b)])]
  .filter(k => a[k] !== b[k] && !(a[k] === undefined && /^(False|0)$/.test(b[k]))).map(k => ({ id: k, from: a[k] ?? null, to: b[k] ?? null }));
const listChanged = (prev: string, rel: string) => ([['tools/setup/build-fixes.ts', tunables], ['native/ts3native/ts3native.ini', iniKeys]] as const)
  .flatMap(([f, p]) => changed(p(show(prev, f)), p(show(rel, f))));

// ---- model ----
export type Status = 'ours' | 'contrib-in-game' | 'decision-step' | 'ran-on' | 'offline' | 'none';
const RANK: Status[] = ['ours', 'contrib-in-game', 'decision-step', 'ran-on', 'offline', 'none'];
const LABEL: Record<Status, string> = { ours: 'tested by us', 'contrib-in-game': 'contributor in game', 'decision-step': 'contributor decision-step probe only',
  'ran-on': 'ran switched on, effect not asserted', offline: 'offline only', none: 'none' };
// mutant: ["evidence: decision-step passes on its own", "const SELF_PASSING: Status[] = ['ours', 'contrib-in-game'];", "const SELF_PASSING: Status[] = ['ours', 'contrib-in-game', 'decision-step'];"]
const SELF_PASSING: Status[] = ['ours', 'contrib-in-game'];
export type Contrib = { pr: number; title?: string; author: string; fixes: string[]; status: string; result?: string; build: string | null; sourceUrl?: string; quote?: string; notes?: string };
export type OurRow = { queue: string; job: string | null; kind: string; fixes: string[]; build: string | null; scope?: 'full' | 'decision-step'; level?: 'asserted' | 'ran-on'; source?: string };
export type MapEntry = { queue: string; job: string; switches: string[]; level: 'asserted' | 'ran-on'; buildSha: string | null; source?: string; note?: string };
// net shipped-source diff, attributed to switches
// lines without their sign; add[i] = line i is on the candidate side; at = first candidate line
export type Hunk = { file: string; head: string; lines: string[]; add?: boolean[]; at?: number };
export type Net = { on: Map<string, { id: string; hunks: number; fileLevel: boolean }>; unattributed: { file: string; head: string; lines: number; at?: number }[];
  dropped: { testLines: number; commentLines: number; offHunks: number; mechanical: number; saveHold: number; mapped?: number }; hunks: number; files: number };
export type SwInfo = Map<string, { id: string; on: boolean }>;
export type Manual = { items: { id: string; title: string; pr?: number; author?: string; names: string[]; commits?: string[]; note?: string }[]; ignoreCommits?: { sha: string; reason: string }[]; ignorePatterns?: { pattern: string; reason: string }[] };
export type Proof = { id: string; title: string; state: 'open' | 'done'; verdict?: string; source?: string; build?: string | null };
export type Acceptance = { ids: string[]; by: string; date: string; reason: string };
export type Commit = { sha: string; author: string; subject: string; tokens: Set<string> };
export type Inputs = { tag: string; switches: { id: string; from: string | null; to: string | null }[]; commits: Commit[]; net: Net; contributor: Contrib[]; ours: OurRow[]; manual: Manual;
  proofs: Proof[]; acceptances: Acceptance[]; changedSince: (sha: string) => Set<string> | null };
export type Group = 'new' | 'older';
const GROUPS: [Group, string][] = [['new', 'new fixes'], ['older', 'older fixes with changed code']];
export type Row = { group: Group; baseOnly?: boolean; id: string; author: string; pr: string; manual: boolean; status: Status; build: string | null; stale: 'yes' | 'unknown' | 'no'; accepted: boolean; why: string[] };

// mutant: ["evidence: household twin does not join its hh entry", ".replace(/household/g, 'hh');", ";"]
export const norm = (s: string) => s.replace(/^\[.*\]\s*/, '').replace(/^k(?=[A-Z])/, '').toLowerCase().replace(/[^a-z0-9]/g, '').replace(/household/g, 'hh');
const keyName = (id: string) => id.replace(/^\[.*\]\s*/, '');
const isSha = (b: string | null): b is string => !!b && /^[0-9a-f]{7,40}$/.test(b);
const CONTRIB_STATUS: Record<string, Status> = { 'in-game': 'contrib-in-game', 'decision-step': 'decision-step', offline: 'offline' };

// fixes hit by the net diff whose default did not change
export function olderFixes(switches: { id: string }[], net: Net) {
  const listed = new Set(switches.map(s => norm(s.id)));
  return [...net.on].filter(([k]) => !listed.has(k)).map(([, v]) => v);
}
export function evaluate(i: Inputs) {
  const items = [
    ...i.switches.map(s => ({ group: 'new' as Group, id: s.id, names: [s.id], manual: false as boolean, pr: undefined as number | undefined, author: undefined as string | undefined })),
    ...olderFixes(i.switches, i.net).map(v => ({ group: 'older' as Group, id: v.id, names: [v.id], manual: false as boolean, pr: undefined as number | undefined, author: undefined as string | undefined })),
    ...i.manual.items.map(m => ({ group: 'new' as Group, id: m.id, names: m.names, manual: true as boolean, pr: m.pr, author: m.author })),
  ];
  const problems: string[] = [];
  const rows: Row[] = items.map(it => {
    // mutant: ["evidence: a VOID or FAIL row of ours counts as a pass", "if (o.kind === 'PASS') cands.push(", "if (o.kind !== 'MISSING') cands.push("]
    // mutant: ["evidence: a ran-on row counts as tested", "o.level === 'ran-on' ? 'ran-on' : 'ours'", "'ours'"]
    // mutant: ["evidence: worst evidence ranked first", "cands.sort((a, b) => RANK.indexOf(a.st) - RANK.indexOf(b.st) ||", "cands.sort((a, b) => RANK.indexOf(b.st) - RANK.indexOf(a.st) ||"]
    // mutant: ["evidence: stale evidence not put behind fresh", "|| age(a.build) - age(b.build));", ");"]
    // mutant: ["evidence: a build that is no sha read as a commit", "const ch = best.st === 'none' || !isSha(best.build) ? null", "const ch = best.st === 'none' ? null"]
    // mutant: ["evidence: an unknown commit counts as fresh", "const stale: Row['stale'] = !ch ? 'unknown'", "const stale: Row['stale'] = !ch ? 'no'"]
    // mutant: ["evidence: stale evidence passes", "const ok = (SELF_PASSING.includes(best.st) && stale !== 'yes') || accepted;", "const ok = SELF_PASSING.includes(best.st) || accepted;"]
    // mutant: ["evidence: a recorded acceptance ignored", "const ok = (SELF_PASSING.includes(best.st) && stale !== 'yes') || accepted;", "const ok = (SELF_PASSING.includes(best.st) && stale !== 'yes');"]
    const keys = new Set([it.id, ...it.names].map(norm));
    const touched = i.commits.filter(c => it.names.some(n => c.tokens.has(keyName(n))));
    const intro = touched.at(-1);
    const cands: { st: Status; build: string | null; who: string; why: string }[] = [];
    for (const o of i.ours) if (o.fixes.some(f => keys.has(norm(f)))) {
      if (o.kind === 'PASS') cands.push({ st: o.scope === 'decision-step' ? 'decision-step' : o.level === 'ran-on' ? 'ran-on' : 'ours', build: o.build, who: 'us', why: `${o.queue}${o.job ? '/' + o.job : ''} PASS` });
      else cands.push({ st: 'none', build: null, who: 'us', why: `${o.queue}${o.job ? '/' + o.job : ''} ${o.kind} (not a pass)` });
    }
    let contribPr: number | undefined, contribAuthor: string | undefined;
    for (const c of i.contributor) if (c.fixes.some(f => keys.has(norm(f))) || (it.manual && it.pr !== undefined && c.pr === it.pr)) {
      contribPr = c.pr; contribAuthor = c.author;
      cands.push({ st: CONTRIB_STATUS[c.status] ?? 'none', build: c.build, who: c.author, why: `PR #${c.pr} ${c.status}${c.status === 'unclear' ? ' (unclear)' : ''}` });
    }
    // equal status: evidence that is still fresh first, then a known build
    const age = (b: string | null) => { const ch = isSha(b) ? i.changedSince(b) : null; return !ch ? 1 : [...keys].some(k => ch.has(k)) ? 2 : 0; };
    cands.sort((a, b) => RANK.indexOf(a.st) - RANK.indexOf(b.st) || age(a.build) - age(b.build));
    // twin without its own entry: the base entry (kFooHousehold -> kFoo) does not test it
    const baseOnly = !cands.length && /hh$/.test([...keys][0] ?? '') && (i.ours.some(o => o.fixes.some(f => norm(f) === [...keys][0].slice(0, -2))) || i.contributor.some(c => c.fixes.some(f => norm(f) === [...keys][0].slice(0, -2))));
    const best = cands[0] ?? { st: 'none' as Status, build: null, who: '', why: baseOnly ? 'covered by base entry only (not tested)' : 'no evidence row' };
    // stale: a hunk of this fix changed between the evidence build commit and the candidate; no known commit = build unknown
    const ch = best.st === 'none' || !isSha(best.build) ? null : i.changedSince(best.build);
    const stale: Row['stale'] = !ch ? 'unknown' : [...keys].some(k => ch.has(k)) ? 'yes' : 'no';
    const pr = it.pr ?? (/#(\d+)/.exec(intro?.subject ?? '')?.[1] ?? contribPr);
    const accepted = i.acceptances.some(a => a.ids.some(x => keys.has(norm(x))));
    const ok = (SELF_PASSING.includes(best.st) && stale !== 'yes') || accepted;
    const why = [best.why, ...cands.slice(1, 3).map(c => c.why)];
    if (!ok && stale === 'yes') why.push('hunks of this fix changed after the evidence build');
    return { group: it.group, baseOnly, id: it.id, author: it.author ?? contribAuthor ?? intro?.author ?? '?', pr: pr ? `#${pr}` : '?', manual: it.manual, status: best.st, build: best.build, stale, accepted, why,
      ok } as Row & { ok: boolean };
  });
  // mutant: ["evidence: older fixes do not block", "const bad = (rows as (Row & { ok: boolean })[]).filter(r => !r.ok);", "const bad = (rows as (Row & { ok: boolean })[]).filter(r => !r.ok && r.group === 'new');"]
  // mutant: ["evidence: a done proof without a verdict passes", "i.proofs.filter(p => p.state !== 'done' || !p.verdict)", "i.proofs.filter(p => p.state !== 'done')"]
  // mutant: ["evidence: unattributed hunks do not block", "if (unattributed.length) problems.push(", "if (false) problems.push("]
  const bad = (rows as (Row & { ok: boolean })[]).filter(r => !r.ok);
  for (const [g, name] of GROUPS) {
    const b = bad.filter(r => r.group === g);
    if (b.length) problems.push(`${b.length} ${name} without an accepted status: ${RANK.map(s => [b.filter(r => r.status === s).length, LABEL[s]] as const).filter(x => x[0]).map(x => x.join(' ')).join(', ')}`);
  }
  const openProofs = i.proofs.filter(p => p.state !== 'done' || !p.verdict);
  for (const p of openProofs) problems.push(`open proof: ${p.id} (${p.title})`);
  const net = i.net, nd = net.dropped;
  const unattributed = net.unattributed;
  if (unattributed.length) problems.push(`${unattributed.length} changed hunks (${unattributed.reduce((n, h) => n + h.lines, 0)} lines) in ${new Set(unattributed.map(h => h.file)).size} files of shipped source map to no switch (add a manual item, or attribute them)`);
  const netNote = `net diff: ${net.hunks} hunks in ${net.files} files; dropped ${nd.offHunks} hunks that reach only switches shipping off, ${nd.testLines} test lines, ${nd.commentLines} comment-only lines, ${nd.mechanical} mechanical hunks; ${nd.saveHold} hunks belong to the manual item save-stack-savehold; ${nd.mapped ?? 0} hunks pinned by the hunk map`;
  return { rows: rows as (Row & { ok: boolean })[], bad, openProofs, unattributed, netNote, problems };
}

// ---- data files ----
const DIR = () => process.env.EVIDENCE_DIR ?? join(ROOT, 'docs/data/release-evidence');
function load<T>(name: string, optional?: T): T {
  const f = join(DIR(), name);
  if (!existsSync(f)) { if (optional !== undefined) return optional; throw new Error(`missing evidence file: ${f}`); }
  return JSON.parse(readFileSync(f, 'utf8'));
}
export function loadContributor(tag: string, file?: string): Contrib[] {
  // mutant: ["evidence: the unreviewed raw contributor file read as evidence", "if (/-raw\\.json$/.test(file ?? '')) throw", "if (false) throw"]
  if (/-raw\.json$/.test(file ?? '')) throw new Error('the unreviewed -raw contributor file is not evidence');
  const rows = load<Contrib[]>(file ?? `${tag}-contributor.json`);
  if (!Array.isArray(rows)) throw new Error(`${tag}-contributor.json is not an array`);
  return rows;
}
const forTag = <T extends { release?: string }>(rows: T[], tag: string) => rows.filter(r => !r.release || r.release === tag);

function history(prev: string, rel: string): Commit[] {
  const out = git(['log', '--no-merges', '-p', '-U0', '--format=@@@%H|%an|%s', `${prev}..${rel}`, '--', ...SRC]);
  return out.split('@@@').slice(1).map(b => {
    const nl = b.indexOf('\n'), [sha, author, ...s] = b.slice(0, nl).split('|');
    const tokens = new Set(b.slice(nl).split('\n').filter(l => /^[+-][^+-]/.test(l)).join('\n').match(/\w+/g) ?? []);
    return { sha, author, subject: s.join('|'), tokens };
  });
}
const SRC = ['tools/setup/build-fixes.ts', 'native/ts3native', 'mods/ts3fixes/src', ':(exclude)native/ts3native/out*'];

// ---- net diff of shipped source ----
export const isTestFile = (f: string) => /(-test\.(h|cpp)|selftest[^/]*|\.cmd)$/i.test(f) || /(^|\/)selftest/i.test(f);
const isComment = (l: string) => { const t = l.trim(); return !t || /^(\/\/|\/\*|\*(\s|\/|$)|;)/.test(t); };
// A hunk that cannot change what a player sees: only using lines, only new C# declarations without code (extern, delegate), only a hook kept under
// its _v035 name, or only `case "x": return EpLive(typeof(Hook), n);` rows of the live map. Every changed line must match, both sides.
const codeOf = (h: Hunk, add: boolean) => h.lines.filter((l, i) => h.add?.[i] === add && !isComment(l)).map(l => l.replace(/\s+\/\/ .*$/, '').trim());
export function mechanical(h: Hunk): boolean {
  if (!h.add) return false;
  const plus = codeOf(h, true), minus = codeOf(h, false), all = [...plus, ...minus];
  // mutant: ["evidence: a hunk with one using line swallowed as mechanical", "if (/\\.cs$/.test(h.file) && all.every(l => /^using [\\w.]+;$/.test(l))) return true;", "if (/\\.cs$/.test(h.file) && all.some(l => /^using [\\w.]+;$/.test(l))) return true;"]
  // mutant: ["evidence: a _v035 signature change swallowed as mechanical", "minus.length === plus.length && plus.every((l, i) => l.replace(/_v035\\(/, '(') === minus[i])", "minus.length === plus.length"]
  if (/\.cs$/.test(h.file) && all.every(l => /^using [\w.]+;$/.test(l))) return true;
  if (!minus.length && plus.every(l => /^(private |internal |public )?delegate [\w.<>]+ \w+\([^()]*\);$/.test(l))) return true;
  if (plus.some(l => /_v035\(/.test(l)) && minus.length === plus.length && plus.every((l, i) => l.replace(/_v035\(/, '(') === minus[i])) return true;
  return /CheckLiveMap\.cs$/.test(h.file) && all.every(l => /^case "\w+": return (EpLive\(typeof\(\w+\), \d+\)|EpJoin\((EpLive\(typeof\(\w+\), \d+\)(, )?)+\));$/.test(l));
}
// the save fix keeps a record in SaveHold and only its number on the sleeping frame (manual item save-stack-savehold). A hunk that also touches
// who a fix applies to (docs/1024, household or unseen tests, snap scope) is a second change and stays listed.
// mutant: ["evidence: a household test next to SaveHold swallowed", "const SCOPE = /IsPlayerSim|", "const SCOPE = /"]
const SCOPE = /IsPlayerSim|HouseholdExempt|IsSelectable|IsNpcSim|ActiveHousehold|docs\/1024|WhyCut|UnseenCut|SnapRun|SnapUnseenOnly|cutWhy/;
// mutant: ["evidence: a SaveHold hunk that changes who a fix applies to swallowed", " && !h.lines.some(l => SCOPE.test(l));", ";"]
export const saveHoldHunk = (h: Hunk) => !!h.add && /\.cs$/.test(h.file) && codeOf(h, true).some(l => /\bSaveHold\.(Put|Get|Drop)\b/.test(l)) && !h.lines.some(l => SCOPE.test(l));
export function parseDiff(text: string): Hunk[] {
  const out: Hunk[] = [];
  let file = '', cur: Hunk | null = null;
  for (const l of text.split('\n')) {
    const d = /^diff --git a\/.+? b\/(.+)$/.exec(l), h = /^@@ -\S+ \+(\d+)\S* @@ ?(.*)$/.exec(l);
    if (d) { file = d[1]; cur = null; } else if (h) { cur = { file, head: h[2], lines: [], add: [], at: +h[1] }; out.push(cur); }
    else if (cur && /^[+-]/.test(l) && !/^(\+\+\+|---) /.test(l)) { cur.lines.push(l.slice(1)); cur.add!.push(l[0] === '+'); }
  }
  return out;
}
export function swInfo(src: Record<string, string>[]): SwInfo {
  const m: SwInfo = new Map();
  for (const rec of src) for (const [k, v] of Object.entries(rec)) {
    const n = norm(keyName(k)), on = !/^(False|0)$/.test(v), p = m.get(n);
    if (!n) continue;
    m.set(n, { id: p?.id ?? keyName(k), on: (p?.on ?? false) || on });
  }
  return m;
}
// exact match wins; by containment a name that sits inside a longer contained name is dropped (kMopClaimHh must not credit kMopClaim)
const longest = (c: string[]) => c.filter(a => !c.some(b => b !== a && b.includes(a)));
// tokens of a text -> norm names of the switches it names (exact; containment only for names of 8+ chars)
function namedSwitches(sw: SwInfo, memo: Map<string, string[]>) {
  const long = [...sw.keys()].filter(n => n.length >= 8);
  const hit = (t: string): string[] => {
    let v = memo.get(t);
    if (!v) { const n = norm(t); v = !n ? [] : sw.has(n) ? [n] : n.length >= 8 ? longest(long.filter(l => n.includes(l))) : []; memo.set(t, v); }
    return v;
  };
  return (text: string) => [...new Set((text.match(/\w+/g) ?? []).flatMap(hit))];
}
// fileRefs: switches the whole file names at the candidate (file-level fallback, only used when at most 3)
// hunk map (<tag>-hunk-map.json): a hunk pinned by file and line at the candidate to a manual item or to switches, with the reason (commit or code). Attribution only, never evidence.
export type HunkMap = { file: string; at: number; item?: string; switches?: string[]; reason: string };
export function classify(hunks: Hunk[], sw: SwInfo, fileRefs: (file: string) => string[], hmap: HunkMap[] = []): Net {
  const net: Net = { on: new Map(), unattributed: [], dropped: { testLines: 0, commentLines: 0, offHunks: 0, mechanical: 0, saveHold: 0 }, hunks: 0, files: 0 };
  const named = namedSwitches(sw, new Map()), files = new Set<string>();
  for (const h of hunks) {
    if (isTestFile(h.file)) { net.dropped.testLines += h.lines.length; continue; }
    if (h.lines.every(isComment)) { net.dropped.commentLines += h.lines.length; continue; }
    net.hunks++; files.add(h.file);
    const base = h.file.replace(/^.*\//, '').replace(/\.\w+$/, '');
    // the file name counts only when the file names at most 3 switches (Instantiator.cs wires all of them: its name is not a switch hit)
    const fr = fileRefs(h.file);
    let hit = named([h.head, fr.length <= 3 ? base : '', ...h.lines.filter(l => !isComment(l))].join('\n')), fileLevel = false;
    // mutant: ["evidence: file-level fallback for a file naming 4+ switches", "if (!hit.length && fr.length && fr.length <= 3) { hit = fr; fileLevel = true; }", "if (!hit.length && fr.length) { hit = fr; fileLevel = true; }"]
    // mutant: ["evidence: a hunk of only switches shipping off credited", "if (!ons.length) { net.dropped.offHunks++; continue; }", "if (false) { net.dropped.offHunks++; continue; }"]
    if (!hit.length && fr.length && fr.length <= 3) { hit = fr; fileLevel = true; }
    if (!hit.length && mechanical(h)) { net.dropped.mechanical++; continue; }
    if (!hit.length && saveHoldHunk(h)) { net.dropped.saveHold++; continue; }
    const mp = hit.length ? undefined : hmap.find(m => m.file === h.file && m.at === h.at);
    if (mp?.item) { net.dropped.mapped = (net.dropped.mapped ?? 0) + 1; continue; }
    if (mp?.switches) hit = mp.switches.map(norm).filter(n => sw.has(n));
    if (!hit.length) { net.unattributed.push({ file: h.file, head: h.head, lines: h.lines.length, at: h.at }); continue; }
    const ons = hit.filter(n => sw.get(n)?.on);
    if (!ons.length) { net.dropped.offHunks++; continue; }
    for (const n of ons) { const p = net.on.get(n); net.on.set(n, { id: sw.get(n)!.id, hunks: (p?.hunks ?? 0) + 1, fileLevel: (p?.fileLevel ?? true) && fileLevel }); }
  }
  net.files = files.size;
  return net;
}
// ini keys join by bare key name, so only distinctive ones count: 8+ characters and used in one section (Enabled, Mode, Log, Skip are everywhere)
export function distinctIni(ini: Record<string, string>): Record<string, string> {
  const cnt = new Map<string, number>();
  for (const k of Object.keys(ini)) cnt.set(norm(keyName(k)), (cnt.get(norm(keyName(k))) ?? 0) + 1);
  return Object.fromEntries(Object.entries(ini).filter(([k]) => norm(keyName(k)).length >= 8 && cnt.get(norm(keyName(k))) === 1).map(([k, v]) => [keyName(k), v]));
}
const swAt = (ref: string) => ({ ...tunables(show(ref, 'tools/setup/build-fixes.ts')), ...distinctIni(iniKeys(show(ref, 'native/ts3native/ts3native.ini'))) });
// on/off as shipped at rel; switches only in the base (removed) count as off here, --list reports them
export function releaseSw(prev: string, rel: string): SwInfo {
  const sw = swInfo([swAt(rel)]);
  for (const k of Object.keys(swAt(prev))) { const n = norm(k); if (n && !sw.has(n)) sw.set(n, { id: keyName(k), on: false }); }
  return sw;
}
export function netDiff(base: string, rel: string, sw: SwInfo, hmap: HunkMap[] = []): Net {
  const memo = new Map<string, string[]>(), named = namedSwitches(sw, new Map());
  const fileRefs = (f: string) => { let v = memo.get(f); if (!v) { try { v = named(show(rel, f)); } catch { v = []; } memo.set(f, v); } return v; };
  return classify(parseDiff(git(['diff', '-w', '-U0', base, rel, '--', ...SRC])), sw, fileRefs, hmap);
}
// a ours-map entry turns one verdict row into rows for the exact switch ids it proves, at the entry's level and build; a mapped row
// proves only those ids (its family name, "fireclip" or an off arm's "showerpeeplan-off", credits nothing)
// mutant: ["evidence: a mapped row still credits its family name", "mapped(r) ? { ...r, fixes: [] } : r", "r"]
export function applyMap(rows: OurRow[], map: MapEntry[]): OurRow[] {
  const mapped = (r: OurRow) => map.some(m => m.queue === r.queue && m.job === r.job);
  return [...rows.map(r => mapped(r) ? { ...r, fixes: [] } : r), ...rows.flatMap(r => map.filter(m => m.queue === r.queue && m.job === r.job).map(m => ({ ...r, fixes: m.switches, level: m.level, build: m.buildSha ?? r.build, source: m.source ?? r.source })))];
}

export function gather(tag: string, prevArg?: string, relArg?: string): Inputs {
  const range = load<Record<string, { prev: string; rel: string; base?: string }>>('ranges.json', {})[tag];
  const prev = prevArg ?? range?.base ?? range?.prev, rel = relArg ?? range?.rel;
  if (!prev || !rel) throw new Error(`no range for ${tag}: pass <prev> <rel> or add it to ranges.json`);
  const contributor = loadContributor(tag);
  const map = load<MapEntry[]>(`${tag}-ours-map.json`, []);
  const ours = applyMap([...load<{ rows: OurRow[] }>(`${tag}-ours.json`).rows, ...load<{ rows: OurRow[] }>(`${tag}-lenovo.json`, { rows: [] }).rows], map);
  const sw = releaseSw(prev, rel);
  const since = new Map<string, Set<string> | null>();
  const changedSince = (sha: string) => {
    if (!since.has(sha)) { let r: Set<string> | null = null; try { r = new Set(netDiff(sha, rel, sw).on.keys()); } catch { /* unknown commit */ } since.set(sha, r); }
    return since.get(sha)!;
  };
  return { tag, switches: listChanged(prev, rel), net: netDiff(prev, rel, sw, load<HunkMap[]>(`${tag}-hunk-map.json`, [])), commits: history(prev, rel), contributor, ours,
    manual: { ...load<Manual>('manual-items.json', { items: [] }), items: forTag(load<Manual>('manual-items.json', { items: [] }).items as any[], tag) as any },
    proofs: forTag(load<(Proof & { release?: string })[]>(`${tag}-open-proofs.json`, []), tag), acceptances: forTag(load<(Acceptance & { release?: string })[]>('acceptances.json', []), tag), changedSince };
}

// ---- outputs ----
export function report(r: ReturnType<typeof evaluate>, full: boolean) {
  const cnt = (name: string, x: Row[]) => `${x.length} ${name}: ${RANK.map(s => `${x.filter(y => y.status === s).length} ${LABEL[s]}`).join(', ')}; ${x.filter(y => y.stale === 'yes').length} stale, ${x.filter(y => y.stale === 'unknown').length} build unknown, ${x.filter(y => y.accepted).length} accepted by record`;
  const lines = [r.netNote, cnt('fixes', r.rows), ...GROUPS.map(([g, name]) => '  ' + cnt(name, r.rows.filter(x => x.group === g)))];
  if (!r.problems.length) return lines.concat('evidence check PASS').join('\n');
  lines.push(...r.problems.map(p => 'MISSING: ' + p));
  const cap = full ? Infinity : 12;
  for (const [g, name] of GROUPS) {
    const b = r.bad.filter(x => x.group === g);
    if (b.length) lines.push(`${name}:`);
    lines.push(...b.slice(0, cap).map(x => `  ${x.id}  ${x.pr}  ${x.author}  ${LABEL[x.status]}${x.stale === 'yes' ? ' STALE' : x.stale === 'unknown' ? ' build unknown' : ''}  (${x.why[0]})`));
    if (b.length > cap) lines.push(`  ... ${b.length - cap} more (--full)`);
  }
  const g = new Map<string, { hunks: number; lines: number }>();
  for (const h of r.unattributed) { const p = g.get(h.file) ?? { hunks: 0, lines: 0 }; g.set(h.file, { hunks: p.hunks + 1, lines: p.lines + h.lines }); }
  const gl = [...g].sort((a, b) => b[1].lines - a[1].lines);
  if (full) lines.push(...r.unattributed.map(h => `  hunk ${h.file}:${h.at ?? '?'} ${h.lines} lines`));
  lines.push(...gl.slice(0, cap).map(([f, v]) => `  unattributed ${f}: ${v.hunks} hunks, ${v.lines} lines`));
  if (gl.length > cap) lines.push(`  ... ${gl.length - cap} more files (--full)`);
  return lines.join('\n');
}
export function notes(r: ReturnType<typeof evaluate>, proofs: Proof[], acc: Acceptance[]) {
  const grp = (g: Group, s: Status, head: string) => {
    const x = r.rows.filter(y => y.group === g && y.status === s);
    return x.length ? [`**${head}** (${x.length}): ${x.map(y => `${y.id} (${y.pr}, ${y.author}${y.baseOnly ? ', covered by base entry only' : ''}${y.stale === 'yes' ? ', stale' : y.stale === 'unknown' ? ', build unknown' : ''})`).join(', ')}`, ''] : [];
  };
  return ['### Tested', '',
    ...GROUPS.flatMap(([g, name]) => r.rows.some(y => y.group === g) ? [`#### ${name[0].toUpperCase()}${name.slice(1)} (${r.rows.filter(y => y.group === g).length})`, '',
      ...grp(g, 'ours', 'Tested by us in the full situation (queue verdict PASS)'),
      ...grp(g, 'contrib-in-game', 'Contributor, in game (their own build)'),
      ...grp(g, 'decision-step', 'Contributor, only the fix\'s decision step was forced (not the whole situation)'),
      ...grp(g, 'ran-on', 'Ran with the switch on, effect not asserted (not a test)'),
      ...grp(g, 'offline', 'Offline checks only'),
      ...grp(g, 'none', 'No test')] : []),
    ...(acc.length ? ['**Accepted without a passing test (recorded):** ' + acc.map(a => `${a.ids.join(', ')} (${a.by}, ${a.date}: ${a.reason})`).join('; '), ''] : []),
    ...(proofs.length ? ['**Required proofs:**', ...proofs.map(p => `- ${p.id}: ${p.state === 'done' && p.verdict ? p.verdict + (p.source ? ` (${p.source})` : '') : 'OPEN'}`), ''] : []),
  ].join('\n');
}
// an expectFail arm reads PASS when the bug shows: it proves the bug, never the fix
export function collect(tag: string, specs: string[], run: (q: string) => string): OurRow[] {
  return specs.flatMap(sp => {
    const [queue, build] = sp.split('='), b = build ?? null;
    let jobs: any[] = [];
    try { jobs = JSON.parse(run(queue)).jobs ?? []; } catch { /* no output = no rows */ }
    // mutant: ["evidence: a queue with no verdict rows counts as a pass", "if (!jobs.length) return [{ queue, job: null, kind: 'MISSING'", "if (!jobs.length) return [{ queue, job: null, kind: 'PASS'"]
    // mutant: ["evidence: an expectFail arm counts as proof of the fix", "kind: (/expectFail/.test(j.suggest ?? '') ? 'EXPECTED-FAIL' : j.kind) as string", "kind: j.kind as string"]
    if (!jobs.length) return [{ queue, job: null, kind: 'MISSING', fixes: [], build: b, source: 'verdict.ts --json: no rows' }];
    return jobs.map(j => ({ queue, job: j.job as string, kind: (/expectFail/.test(j.suggest ?? '') ? 'EXPECTED-FAIL' : j.kind) as string, fixes: [...new Set([j.switch, ...(j.switches ?? []).map((s: any) => s.sw)].filter(Boolean))] as string[], build: b, scope: 'full' as const, source: 'verdict.ts --json' }));
  });
}
const runVerdict = (q: string) => { try { return execFileSync(process.execPath, ['tools/harness/verdict.ts', q, '--json'], { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 26, timeout: 120000, windowsHide: true }); } catch (e: any) { return e.stdout?.toString() ?? ''; } };

// ---- CLI ----
const [cmd, ...rest] = process.argv.slice(2);
const pos = rest.filter(x => !x.startsWith('--'));
if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  try {
    if (cmd === '--self-test') selfTest();
    else if (cmd === '--list' && pos[0] && pos[1]) {
      const rows = listChanged(pos[0], pos[1]);
      for (const r of rows) console.log(`${r.id}\t${r.from ?? 'new'}\t${r.to ?? 'removed'}`);
      const older = olderFixes(rows, netDiff(pos[0], pos[1], releaseSw(pos[0], pos[1])));
      for (const o of older) console.log(`${o.id}\tolder\t${o.hunks} hunks${o.fileLevel ? ' (file level)' : ''}`);
      console.log(`${rows.length} new fixes (default changed), ${older.length} older fixes with changed code`);
    } else if (cmd === '--check' && pos[0]) {
      const i = gather(pos[0], pos[1], pos[2]), r = evaluate(i);
      console.log(report(r, rest.includes('--full')));
      // mutant: ["evidence: --check exits 0 with problems", "process.exit(r.problems.length ? 1 : 0);", "process.exit(0);"]
      process.exit(r.problems.length ? 1 : 0);
    } else if (cmd === '--write-notes' && pos[0]) {
      const i = gather(pos[0], pos[1], pos[2]);
      console.log(notes(evaluate(i), i.proofs, i.acceptances));
    } else if (cmd === '--collect' && pos[0] && pos[1]) {
      mkdirSync(DIR(), { recursive: true });
      const rows = collect(pos[0], pos.slice(1), runVerdict);
      writeFileSync(join(DIR(), `${pos[0]}-ours.json`), JSON.stringify({ about: 'our verdicts from verdict.ts --json; MISSING = no rows found, VOID is not a pass', rows }, null, 1) + '\n');
      const k: Record<string, number> = {}; for (const r of rows) k[r.kind] = (k[r.kind] ?? 0) + 1;
      console.log(`${rows.length} rows: ${JSON.stringify(k)}`);
    } else { console.error('usage: evidence.ts --list <prev> <rel> | --check <tag> [prev] [rel] [--full] | --write-notes <tag> [prev] [rel] | --collect <tag> <queue[=sha]>... | --self-test'); process.exit(2); }
  } catch (e: any) { console.error(`evidence: ${e.message}`); process.exit(1); }
}

function selfTest() {
  assert.deepEqual(changed(tunables('<kA value="False" /><kC value="1" />'), tunables('<kA value="True" /><kB value="True" /><kD value="False" /><kC value="1" />')),
    [{ id: 'kA', from: 'False', to: 'True' }, { id: 'kB', from: null, to: 'True' }], 'flipped and new-on listed; new-off and equal not');
  assert.deepEqual(changed({ kA: 'True' }, {}), [{ id: 'kA', from: 'True', to: null }], 'removed switch listed');
  assert.deepEqual(iniKeys('[S]\nA=1 ; note\n;B=2'), { '[S] A': '1' });
  const cm = (sha: string, author: string, subject: string, ...t: string[]): Commit => ({ sha, author, subject, tokens: new Set(t) });
  const noNet = (): Net => ({ on: new Map(), unattributed: [], dropped: { testLines: 0, commentLines: 0, offHunks: 0, mechanical: 0, saveHold: 0 }, hunks: 0, files: 0 });
  const base = (): Inputs => ({ tag: 't', switches: [{ id: 'kFooBar', from: 'False', to: 'True' }], commits: [cm('bbbbbbb1', 'rodney', 'fix again', 'kFooBar'), cm('aaaaaaa1', 'dal', 'add foo (#5)', 'kFooBar')],
    contributor: [], ours: [], manual: { items: [] }, proofs: [], acceptances: [], net: noNet(), changedSince: () => new Set() });
  const probs = (i: Inputs) => evaluate(i).problems.join('|');
  assert.equal(probs(base()).includes('1 new fixes without an accepted status'), true, 'no evidence: refused');
  assert.equal(evaluate(base()).rows[0].pr, '#5');
  assert.equal(evaluate(base()).rows[0].author, 'dal', 'author = commit that introduced it');
  // contributor evidence
  const c = (status: string, build: string | null = null): Contrib => ({ pr: 5, author: 'dal', fixes: ['foobar'], status, build });
  assert.equal(probs({ ...base(), contributor: [c('in-game')] }), '', 'contributor in game passes (build unknown only shown)');
  assert.equal(evaluate({ ...base(), contributor: [c('in-game')] }).rows[0].stale, 'unknown');
  for (const s of ['decision-step', 'offline', 'none', 'n/a-result', 'unclear']) assert.notEqual(probs({ ...base(), contributor: [c(s)] }), '', `${s} alone is refused`);
  assert.equal(evaluate({ ...base(), contributor: [c('decision-step')] }).rows[0].status, 'decision-step', 'decision-step kept apart');
  assert.equal(probs({ ...base(), contributor: [c('decision-step')], acceptances: [{ ids: ['kFooBar'], by: 'r', date: 'd', reason: 'x' }] }), '', 'recorded acceptance passes');
  // stale
  assert.notEqual(probs({ ...base(), contributor: [c('in-game', 'abcdef1')], changedSince: () => new Set(['foobar']) }), '', 'known-stale evidence refused');
  assert.equal(evaluate({ ...base(), contributor: [c('in-game', 'abcdef1')], changedSince: () => new Set(['foobar']) }).rows[0].stale, 'yes');
  assert.equal(evaluate({ ...base(), contributor: [c('in-game', 'abcdef1')], changedSince: () => null }).rows[0].stale, 'unknown', 'unknown commit is build unknown, not fresh');
  assert.equal(evaluate({ ...base(), contributor: [c('in-game', 'abcdef1')], changedSince: () => new Set(['other']) }).rows[0].stale, 'no', 'other hunks changed: still fresh');
  assert.equal(evaluate({ ...base(), contributor: [c('in-game', 'not a sha')], changedSince: () => new Set(['foobar']) }).rows[0].stale, 'unknown', 'no sha: unknown');
  assert.equal(probs({ ...base(), contributor: [c('in-game', 'abcdef1')] }), '', 'fresh known build passes');
  // ours: VOID/missing never pass
  const o = (kind: string): OurRow => ({ queue: 'q', job: 'j', kind, fixes: ['foobar'], build: null });
  assert.equal(probs({ ...base(), ours: [o('PASS')] }), '');
  assert.equal(evaluate({ ...base(), ours: [o('PASS')] }).rows[0].status, 'ours');
  for (const k of ['VOID', 'MISSING', 'FAIL', 'HOLLOW', 'MISMATCH']) assert.notEqual(probs({ ...base(), ours: [o(k)] }), '', `${k} is not a pass`);
  assert.deepEqual(collect('t', ['q1', 'q2=abc1234'], q => q === 'q1' ? JSON.stringify({ jobs: [{ job: 'j', kind: 'VOID', switch: 'x', switches: [{ sw: 'y' }] }] }) : 'not json')
    .map(r => [r.queue, r.kind, r.fixes.join(','), r.build]), [['q1', 'VOID', 'x,y', null], ['q2', 'MISSING', '', 'abc1234']]);
  // manual items still need evidence
  assert.equal(probs({ ...base(), contributor: [c('in-game')], manual: { items: [{ id: 'buff', title: 't', pr: 9, names: ['kOther'] }] } }).includes('without an accepted'), true, 'manual item needs evidence too');
  // ran-on: ranked below decision-step, never passes, only an acceptance does
  const ro: OurRow = { ...o('PASS'), level: 'ran-on' };
  assert.equal(evaluate({ ...base(), ours: [ro] }).rows[0].status, 'ran-on');
  assert.notEqual(probs({ ...base(), ours: [ro] }), '', 'ran-on is not a test');
  assert.equal(evaluate({ ...base(), ours: [ro], contributor: [c('decision-step')] }).rows[0].status, 'decision-step', 'decision-step ranks above ran-on');
  assert.equal(evaluate({ ...base(), ours: [ro, o('PASS')] }).rows[0].status, 'ours', 'asserted beats ran-on');
  assert.equal(probs({ ...base(), ours: [ro], acceptances: [{ ids: ['kFooBar'], by: 'r', date: 'd', reason: 'x' }] }), '');
  // contributor join: lowercase, no leading k, household = hh; twin without own entry is base-only, never tested
  assert.equal(norm('kFireClipHousehold'), norm('FireClipHh'));
  const tw = (inp: Inputs) => evaluate({ ...inp, switches: [{ id: 'kFireClipHousehold', from: null, to: 'True' }, { id: 'kFireClip', from: null, to: 'True' }] });
  const twc = (fixes: string[]): Contrib => ({ pr: 7, author: 'dal', fixes, status: 'in-game', build: null });
  let t = tw({ ...base(), contributor: [twc(['fireclip'])] }).rows;
  assert.equal(t[1].status, 'contrib-in-game'); assert.equal(t[0].status, 'none'); assert.equal(t[0].baseOnly, true, 'household twin: base entry only');
  assert.match(t[0].why[0], /covered by base entry only/);
  t = tw({ ...base(), contributor: [twc(['fireclip']), twc(['FireClipHh'])] }).rows;
  assert.equal(t[0].status, 'contrib-in-game', 'twin with its own entry joins by norm'); assert.equal(!!t[0].baseOnly, false);
  // net diff: attribution
  const sw = swInfo([{ kBuffGridTick: 'True', kFireClip: 'False', kFooOn: 'True', kBarOn: 'True', kBazOn: 'True', kQuxOn: 'True', kFlag: '1' }]);
  const hk = (file: string, head: string, ...lines: string[]): Hunk => ({ file, head, lines });
  const refs: Record<string, string[]> = { 'a/Solo.cs': ['fooon'], 'a/Many.cs': ['fooon', 'baron', 'bazon', 'quxon'] };
  const n = classify([
    hk('mods/ts3fixes/src/BuffGridTick.cs', 'void Tick()', 'x++;'),                  // file basename names an ON switch
    hk('mods/ts3fixes/src/Other.cs', 'class FireClipCore', 'y++;'),                     // OFF switch by containment: dropped
    hk('mods/ts3fixes/src/Other.cs', '', 'if (kFireClip && kFooOn) z();'),                // OFF + ON: item for the ON
    hk('native/ts3native/x-test.h', '', 'whatever'), hk('mods/ts3fixes/src/Other.cs', '', '// only a comment', ''),
    hk('a/Solo.cs', '', 'plain();'), hk('a/Many.cs', '', 'plain();'), hk('a/None.cs', 'void F()', 'plain();'),
  ], sw, f => refs[f] ?? []);
  assert.deepEqual([...n.on.keys()].sort(), ['buffgridtick', 'fooon'], 'ON switches become items (BuffGridTick from file/class name)');
  assert.equal(n.on.get('buffgridtick')!.fileLevel, false);
  assert.equal(n.on.get('fooon')!.fileLevel, false, 'a direct hit keeps file-level off');
  assert.equal(n.dropped.offHunks, 1, 'off-only hunk dropped and counted');
  assert.deepEqual([n.dropped.testLines, n.dropped.commentLines], [1, 2], 'test and comment lines dropped and counted');
  assert.deepEqual(n.unattributed.map(u => u.file).sort(), ['a/Many.cs', 'a/None.cs'], 'more than 3 file refs or none: listed, not dropped');
  assert.equal(classify([hk('a/Solo.cs', '', 'plain();')], sw, f => refs[f] ?? []).on.get('fooon')!.fileLevel, true, 'file-level fallback marked');
  assert.equal(isTestFile('native/ts3native/crashreport-test.h') && isTestFile('x/selftest-a.ts') && isTestFile('a/b.cmd') && !isTestFile('a/Test.cs'), true);
  assert.deepEqual(parseDiff('diff --git a/f.cs b/f.cs\n--- a/f.cs\n+++ b/f.cs\n@@ -1,2 +1,1 @@ void M()\n-old\n+new\n@@ -9 +8 @@\n+x').map(h => [h.file, h.head, h.lines.join('|'), h.add!.join(), h.at]), [['f.cs', 'void M()', 'old|new', 'false,true', 1], ['f.cs', '', 'x', 'true', 8]]);
  // false attribution: twin token does not credit its base; a wiring file's name is no hit; generic ini keys are not switches
  const sw2 = swInfo([{ kMopClaim: 'True', kMopClaimHh: 'True', kWiring: 'True', kA1: 'True', kB2: 'True', kC3: 'True', kD4: 'True' }]);
  const n2 = classify([hk('x/Other.cs', '', 'if (kMopClaimHh) y();'), hk('x/Wiring.cs', 'void F()', 'z++;')], sw2, f => f === 'x/Wiring.cs' ? ['a1', 'b2', 'c3', 'd4'] : []);
  assert.deepEqual([...n2.on.keys()], ['mopclaimhh'], 'twin token credits the twin only');
  assert.equal(n2.unattributed.length, 1, 'file name of a file naming 4+ switches is not a hit');
  assert.deepEqual(Object.keys(distinctIni({ '[A] Enabled': '1', '[B] Enabled': '1', '[A] Skip': '1', '[A] RetiredModules': '1' })), ['RetiredModules'], 'only distinctive ini keys');
  // a hit net item needs evidence; unattributed hunks refuse the check
  const nn = { ...noNet(), on: new Map([['buffgridtick', { id: 'kBuffGridTick', hunks: 1, fileLevel: false }]]) };
  assert.equal(evaluate({ ...base(), contributor: [c('in-game')], net: nn }).rows.some(r => r.id === 'kBuffGridTick' && r.status === 'none'), true, 'net item listed without evidence');
  // new and older fixes: own counts, both block
  const two = evaluate({ ...base(), net: nn });
  assert.deepEqual(two.rows.map(r => [r.id, r.group]), [['kFooBar', 'new'], ['kBuffGridTick', 'older']]);
  assert.match(two.problems.join('|'), /1 new fixes without .*\|1 older fixes with changed code without /, 'older fixes block on their own line');
  assert.match(probs({ ...base(), contributor: [c('in-game')], net: nn }), /^1 older fixes/, 'older alone still blocks');
  assert.match(report(two, false), /2 fixes: [^]*1 new fixes: [^]*1 older fixes with changed code: /);
  assert.match(notes(two, [], []), /#### New fixes \(1\)[^]*kFooBar[^]*#### Older fixes with changed code \(1\)[^]*kBuffGridTick/);
  assert.match(probs({ ...base(), contributor: [c('in-game')], net: { ...noNet(), unattributed: [{ file: 'a/None.cs', head: '', lines: 4 }] } }), /1 changed hunks \(4 lines\) in 1 files/);
  // mechanical and SaveHold rules: the real logic next to them is never swallowed
  const dh = (file: string, text: string): Hunk => ({ file, head: '', lines: text.split('\n').map(l => l.slice(1)), add: text.split('\n').map(l => l[0] === '+') });
  for (const [t, f] of [['+using Sims3.SimIFace;', 'a.cs'], ['+delegate float WlsScoreFn(Lot lot);', 'a.cs'], ['-public static bool XHook(Sim s)\n+public static bool XHook_v035(Sim s)', 'a.cs'],
    ['+case "a": return EpLive(typeof(AHook), 1);', 'CheckLiveMap.cs']]) assert.equal(mechanical(dh(f, t)), true, t);
  for (const [t, f] of [['+using Sims3.SimIFace;\n+x();', 'a.cs'], ['+using (var x = Y()) z();', 'a.cs'], ['+delegate float F(Lot l);\n-if (a) b();', 'a.cs'],
    ['-public static bool XHook(Sim s)\n+public static bool XHook_v035(Sim s, int n)', 'a.cs'], ['-return XHook(s);\n+return !XHook_v035(s);', 'a.cs'], ['+case "a": return EpLive(typeof(AHook), 1);', 'b.cs'],
    ['+case "a": return Run(1);', 'CheckLiveMap.cs'], ['-if (IsPlayerSim(s)) return false;', 'a.cs']]) assert.equal(mechanical(dh(f, t)), false, t);
  assert.equal(saveHoldHunk(dh('a.cs', '-Rec r = Begin();\n+long h = SaveHold.Put(Begin());')), true);
  for (const t of ['-long h = SaveHold.Put(Begin());\n+Begin();', '+x();  // SaveHold.Put', '-if (IsPlayerSim(s)) return;\n+long h = SaveHold.Put(Begin());', '+SaveHold.Drop(h);  // docs/1024: every Sim'])
    assert.equal(saveHoldHunk(dh('a.cs', t)), false, t);
  const n3 = classify([dh('a/None.cs', '+using A.B;'), dh('a/None.cs', '+SaveHold.Drop(h);'), dh('a/None.cs', '-if (x) return;')], sw, () => []);
  assert.deepEqual([n3.dropped.mechanical, n3.dropped.saveHold, n3.unattributed.length], [1, 1, 1], 'counted, and the real hunk stays listed');
  // ours-map
  const mr = applyMap([{ queue: 'q', job: 'j', kind: 'PASS', fixes: ['fam'], build: 'old' }, { queue: 'q', job: 'k', kind: 'PASS', fixes: ['x'], build: null }],
    [{ queue: 'q', job: 'j', switches: ['kFoo'], level: 'ran-on', buildSha: 'abc1234', source: 's' }]);
  assert.deepEqual(mr.map(r => [r.job, r.fixes.join(), r.level ?? '-', r.build]), [['j', '', '-', 'old'], ['k', 'x', '-', null], ['j', 'kFoo', 'ran-on', 'abc1234']]);
  assert.equal(collect('t', ['q'], () => JSON.stringify({ jobs: [{ job: 'j', kind: 'PASS', switch: 'foobar', suggest: 'none (expectFail arm)' }] }))[0].kind, 'EXPECTED-FAIL', 'before arm is no proof of the fix');
  assert.notEqual(probs({ ...base(), ours: [o('EXPECTED-FAIL')] }), '');
  const two2 = evaluate({ ...base(), ours: [{ ...o('PASS'), build: 'aaaaaa1' }, { ...o('PASS'), build: 'bbbbbb2' }], changedSince: sha => new Set(sha === 'aaaaaa1' ? ['foobar'] : []) }).rows[0];
  assert.deepEqual([two2.build, two2.stale], ['bbbbbb2', 'no'], 'a fresh PASS is preferred over an older stale one');
  // live: PR #1178 (BuffGridTick, BuffGridReuse default True at both ends) must be caught without a manual entry
  const live = (r: string) => { try { git(['cat-file', '-e', r + '^{commit}']); return true; } catch { return false; } };
  if (live('b817d1aa21') && live('c3b4b3e957')) {
    const ln = netDiff('b817d1aa21', 'c3b4b3e957', swInfo([swAt('c3b4b3e957')]));
    assert.equal(ln.on.has('buffgridtick') && ln.on.has('buffgridreuse'), true, 'live: PR #1178 attributed by the net diff');
    console.log(`live net diff: ${ln.hunks} hunks, ${ln.files} files, ${ln.on.size} ON switches hit, ${ln.unattributed.length} unattributed, dropped ${JSON.stringify(ln.dropped)}`);
  } else console.log('live net diff skipped (refs not present)');
  // open proofs
  const pf: Proof = { id: 'p', title: 'T', state: 'open' };
  const ok = { ...base(), contributor: [c('in-game')] };
  assert.notEqual(probs({ ...ok, proofs: [pf] }), '', 'open proof refused');
  assert.notEqual(probs({ ...ok, proofs: [{ ...pf, state: 'done' }] }), '', 'done without verdict refused');
  assert.equal(probs({ ...ok, proofs: [{ ...pf, state: 'done', verdict: 'PASS' }] }), '');
  // files
  const d = mkdtempSync(join(tmpdir(), 'evid-')), old = process.env.EVIDENCE_DIR;
  process.env.EVIDENCE_DIR = d;
  try {
    assert.throws(() => loadContributor('t'), /missing evidence file/, 'missing contributor file fails clearly');
    writeFileSync(join(d, 't-contributor-raw.json'), '{}');
    assert.throws(() => loadContributor('t'), /missing evidence file/, 'raw file next to it is not read');
    assert.throws(() => loadContributor('t', 't-contributor-raw.json'), /not evidence/, 'raw file refused');
    writeFileSync(join(d, 't-contributor.json'), '[]');
    assert.deepEqual(loadContributor('t'), []);
    writeFileSync(join(d, 't-ours.json'), '{"rows":[]}');
    writeFileSync(join(d, 't-open-proofs.json'), '[{"id":"p","title":"t","state":"open"}]');
    assert.throws(() => execFileSync(process.execPath, [import.meta.filename, '--check', 't', 'HEAD', 'HEAD'], { cwd: ROOT, encoding: 'utf8', stdio: 'pipe', timeout: 120000, windowsHide: true }), (e: any) => e.status === 1 && /open proof: p/.test(e.stdout), '--check exits 1 with problems');
  } finally { if (old === undefined) delete process.env.EVIDENCE_DIR; else process.env.EVIDENCE_DIR = old; rmSync(d, { recursive: true, force: true }); }
  assert.match(notes(evaluate({ ...base(), contributor: [c('decision-step')] }), [], []), /only the fix's decision step was forced/);
  assert.match(report(evaluate(base()), false), /MISSING/);
  console.log('evidence self-test ok');
}
