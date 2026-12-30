// Public sync + release (docs/RELEASE.md "Publishing"): automates the manual steps of the v0.1.5 release.
//   node tools/publish-public.ts sync --message-file <f> [--yes]
//        clone the public repo into a temp dir, new branch, replace the tree with `git archive <ref>` of this repo, apply
//        tools/public-strip.json (held-back files and hooks), scrub personal names, check-docs-code, secret scan of the staged diff, commit, the public CI `node` job steps on the commit; with --yes: push, PR, watch checks,
//        squash-merge with --admin; --no-merge stops after the PR (left open, no merged marker), e.g. to share an RC branch
//   node tools/publish-public.ts sync --branch-only --branch <name> --ref <sha> [--strip-extra <json>] [--readme-notice <f>] --message-file <f> [--yes]
//        share a tree for review: same checks, then push the one branch; no PR, no merge, no sync marker, never the default branch or an
//        existing branch. --strip-extra: a second strip list for this publish only (same format as tools/public-strip.json);
//        --readme-notice: text put as a quote at the top of README.md in the published tree only
//        --append <tip sha>: add the new tree as a child commit of an existing branch whose public tip is exactly <tip sha> (history
//        kept, plain fast-forward push, never a force push); a missing branch or another tip refuses
//   node tools/publish-public.ts release v0.1.6 --native-version 0.36.40 --prev-ini <prev ts3native.ini> --prev-package <prev ts3fixes.package> --message-file <f> [--yes]
//        sync, then (with --yes) tag the merge commit, watch the tag's build.yml run, download the draft's ts3native zip and
//        verify it (asi version string, ini sha256 = the tested ini, enabled sections), check and attach the ts3fixes
//        package (four shortcuts True, release-features tunables), publish the draft as latest
//   node tools/publish-public.ts sync --if-behind [--min-gap-min 60] --message-file <f> --yes
//        automatic mode (queue.ts calls it after a run): does nothing (one "skip" line, exit 0) unless master has commits
//        newer than the marker probe-out/publish-public-last.json (sha + time, written after each successful --yes sync)
//        and the last sync is at least --min-gap-min old; otherwise the normal flow with all its safety stops
//   node tools/publish-public.ts --self-check     offline: scrub, secret scan, zip/package checks, sync --dry-run against a
//                                                  local temp bare repo (no network, nothing pushed)
// Options: --repo <owner/name> (rodneypantonial/sims3-modernization) --remote <clone url> (default https://github.com/<repo>.git)
//   --strip-extra <json>: every publish (release, sync, --branch-only) applies a second strip list; default tools/public-strip-preview.json of this checkout.
//   A real push (--yes) without one is refused, a dry run warns. Final check on the commit to push: guard patterns (private mail domains, private
//   repo names, session links, folders...) live only in the private strip list; a hit means no push (reports "file: kind", never the value).
//   Prints the count of files stripped; 0, or under 50% of the last real publish (probe-out/publish-strip-last.json), refuses: --accept-low-strip.
//   --ref <private ref> (master) --branch <name> --message <m> | --message-file <f> (first line = commit summary + PR title,
//   rest = PR body) --author-name/--author-email (default: the GitHub noreply address, never git config) --ini <tested ts3native.ini>
//   (native/ts3native/out/ts3native.ini) --package <ts3fixes.package> (build/ts3fixes.package)
// Default is a dry run: every step is printed, local steps run in the temp clone, and the script stops before the first
// network write (push, PR, merge, tag, upload, publish). --yes performs them. gh reads GH_TOKEN from the environment
// (personal account: GH_TOKEN="$PERSONAL_GITHUB_TOKEN"); the script never prints it.
import { execFileSync } from 'node:child_process';
import { childEnv as ghChildEnv } from './harness/gh-dev.ts';
import { existsSync, mkdtempSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync, copyFileSync, realpathSync } from 'node:fs';
import { basename, join, resolve, relative, win32 } from 'node:path';
import { tmpdir } from 'node:os';
import { createHash } from 'node:crypto';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
import { unzip, zip } from './mts-zip.ts';
import { FEATURES, status } from './release-features.ts';
import { check as checkReleaseDefaults, parseIni, parseTuning, pinnedTuningOff } from './release-defaults-check.ts';
import { defaultBranch } from './default-branch.ts';
import { cleanGitEnv } from './git-env.ts';

const ROOT = resolve(import.meta.dirname, '..');
// built from pieces so this file survives its own scrub
// mutant: ["package without the save switch published","    bad.push(...pinnedTuningOff(","    void (pinnedTuningOff("]
// mutant: ["made-up name scrubbed", "Public|Default|someone)", "Public|Default)"]
// mutant: ["kept name matches as a prefix", "Public|Default|someone)(?:[^\\w~.-]|$))", "Public|Default|someone))"]
// mutant: ["branch-only opens a PR", "if (o.branchOnly) { log(", "if (false) { log("]
// mutant: ["branch-only takes the default branch", "if (o.branchOnly) refuseBranch(", "if (false) refuseBranch("]
// mutant: ["branch-only takes an existing branch", "else if (taken) throw", "else if (false) throw"]
// mutant: ["append to a moved tip", "if (!taken.startsWith(o.appendTip)) throw", "if (false) throw"]
// mutant: ["append starts a new history", "o.appendTip ? ['FETCH_HEAD'] : []", "[]"]
// mutant: ["removeNew deletes public files too", "rx.test(f) && !pub.has(f)", "rx.test(f)"]
// mutant: ["extra strip list ignored", "for (const l of [base, ...(extra ? [extra] : [])])", "for (const l of [base])"]
// mutant: ["stale match rule accepted", "if (!changed.length) throw", "if (false) throw"]
// mutant: ["real push without an extra list", "if (o.yes) throw new Error('no extra strip list", "if (false) throw new Error('no extra strip list"]
// mutant: ["strip count 0 accepted", "if (count === 0) return", "if (false) return"]
// mutant: ["strip count far below accepted", "count < last.count * 0.5", "count < 0"]
// mutant: ["strip count warning dropped", "count < last.count * 0.8", "count < 0"]
// mutant: ["guard path rule ignored", "for (const [kind, re] of guard.paths", "for (const [kind, re] of []"]
// mutant: ["guard counts already public paths", "if (!pub.has(e.path)) for", "if (true) for"]
// mutant: ["WSL bash.exe taken on Windows","    if (wsl(c)) continue;","    if (false) continue;"]
// mutant: ["guard text rule ignored", "for (const [kind, re] of guard.text", "for (const [kind, re] of []"]
// mutant: ["guard skips the secret scan", "for (const [kind, re] of SECRETS) if (re.test(t))", "for (const [kind, re] of []) if (re.test(t))"]
// mutant: ["guard skips personal names", "for (const p of leftovers(t))", "for (const p of [])"]
// mutant: ["guard list without patterns accepted", "if (o.yes) throw new Error('guard: no guard.text", "if (false) throw new Error('guard: no guard.text"]
// mutant: ["guard hit does not stop the push", "if (hits.length) throw new Error(`final check", "if (false) throw new Error(`final check"]
// mutant: ["readme notice dropped", "if (o.readmeNotice) {", "if (false) {"]
// mutant: ["public CI node job skipped","for (const args of ciJobCommands(readFileSync(join(clone, '.github/workflows/build.yml'), 'utf8'), 'node')) {","for (const args of [] as string[][]) {"]
// mutant: ["non-node CI step accepted","throw new Error(`CI job ${job}: step not runnable","if (0) throw new Error(`CI job ${job}: step not runnable"]
// mutant: ["CI job end not found","i > at && /^  \\S/.test(l)","i > at && /^NEVER/.test(l)"]
// mutant: ["missing CI job accepted","if (at < 0) throw","if (at < -1) throw"]
// mutant: ["empty CI job accepted","if (!cmds.length) throw","if (false) throw"]
// mutant: ["CI sweep gets the short timeout","? 1_800_000 : 600_000","? 600_000 : 600_000"]
// mutant: ["release job: one-line run: steps dropped","if (m[2].trim() !== '|') { out.push(m[2].trim()); continue; }","if (m[2].trim() !== '|') continue;"]
// mutant: ["release job: next job taken","i < lines.length && !/^  \\S/.test(lines[i]); i++","i < lines.length; i++"]
// mutant: ["release job: block ends at a blank line","lines[i + 1].trim() === '' || lines[i + 1].search","lines[i + 1].search"]
// mutant: ["release job: missing job accepted","if (at === -1) throw","if (at === -2) throw"]
// mutant: ["release job: empty job accepted","if (!out.length) throw","if (false) throw"]
// mutant: ["release job: no TAG","TAG: tag, GH_TOKEN","GH_TOKEN"]
// mutant: ["rcBase: plain -vNNN kept", "(v\\d+(rc\\d[0-9a-z]*)?|", "(v\\d+rc\\d[0-9a-z]*|"]
// mutant: ["rcBase: -vNNN takes a letter", "(v\\d+(rc\\d[0-9a-z]*)?|", "(v\\d+[a-z]?(rc\\d[0-9a-z]*)?|"]
// mutant: ["rcBase: bare -v stripped", "(v\\d+(rc\\d[0-9a-z]*)?|", "(v\\d*(rc\\d[0-9a-z]*)?|"]
// mutant: ["rcBase: bare -rc stripped", "|(rc|m)\\d[0-9a-z]*)$/", "|(rc|m)\\d*[0-9a-z]*)$/"]
// mutant: ["rcBase: not anchored at the end", "[0-9a-z]*)$/, '')", "[0-9a-z]*)/, '')"]
// mutant: ["asiVersions: cut at the -", "[a-z]?(?:-[0-9a-z]+)?)(?![0-9a-z.-])/g)", "[a-z]?)\\b/g)"]
// mutant: ["asiVersions: suffix not bounded", "(?:-[0-9a-z]+)?)(?![0-9a-z.-])/g)", "(?:-[0-9a-z]+)?)/g)"]
// mutant: ["asiVersions: suffix takes a dot", "(?:-[0-9a-z]+)?)(?![0-9a-z.-])/g)", "(?:-[0-9a-z.]+)?)(?![0-9a-z.-])/g)"]
// mutant: ["verifyZip: base of the tag not accepted", "new Set([nativeVersion, rcBase(nativeVersion)])", "new Set([nativeVersion])"]
// mutant: ["release job: without -e","'--norc', '-e', '-c'","'--norc', '-c'"]
// mutant: ["release job: ini not in the artifact place","copyFileSync(join(clone, 'native/ts3native/ts3native.ini'), join(clone, 'ts3native/ts3native.ini'));",""]
// mutant: ["release job: red step passes","throw new Error(`public CI release job fails","if (0) throw new Error(`public CI release job fails"]
// mutant: ["release job: steps after the first skipped","for (const s of scripts) {","for (const s of scripts.slice(0, 1)) {"]
// mutant: ["CI step without CI=true","run(process.execPath, args, clone, undefined, { CI: 'true' });","run(process.execPath, args, clone, undefined, {});"]
const SCRUB: [RegExp, string][] = [[new RegExp('rod' + 'ne\\b', 'gi'), '<user>'], [new RegExp('LAPTOP' + '-M15', 'gi'), '<pc>'], [new RegExp('ALRPan' + 'tonial1', 'gi'), '<pc2>'], [new RegExp('RPan' + 'tonial', 'gi'), '<user>'], // host before user: the host name contains the user name
  // any Windows home folder: back/forward/doubled slashes, 8.3 names (ABC~1); Public/Default stay, <user> and other <placeholders> never match.
  // `someone` is the made-up name for test data (queue regexCases, self-check paths): it stays, or the scrubbed copy fails its own checks (PR 1060)
  [/(C:[\\/]+Users[\\/]+)(?!(?:Public|Default|someone)(?:[^\w~.-]|$))[^\\/\s"'<>:*?|%$`{}()]+/gi, '$1<user>']];
const SECRETS: [string, RegExp][] = [
  ['GitHub token', /\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{22,})/],
  ['Slack token', /\bxox[bp]-[A-Za-z0-9-]{10,}/],
  ['AWS access key', /\b(?:AKIA|ASIA)[0-9A-Z]{16}\b/],
  ['private key', /-----BEGIN (?:[A-Z]+ )?PRIVATE KEY-----/],
];
const SHORTCUTS = ['GoHome', 'BuildingTrip', 'LotTrip', 'VirtualHome'];
// the main checkout's probe-out: a queue run from a worktree reads the same marker (2026-11-16/17: each worktree had none, so
// every worktree queue end re-synced as "no sync marker yet")
const MAIN = (() => { try { return resolve(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 30_000, stdio: ['ignore', 'pipe', 'ignore'] }).trim(), '..'); } catch { return ROOT; } })();
export const MARKER = join(MAIN, 'probe-out', 'publish-public-last.json');
const sha256 = (b: Buffer | string) => createHash('sha256').update(b).digest('hex');

// --- pure checks (self-checked) ---

// poll ready() every intervalMs until it returns true, at most timeoutMs; a throw counts as not ready (gh errors right after
// the PR); returns the polls made, throws with the last error when the time runs out
export function waitUntil(ready: () => boolean, what: string, timeoutMs: number, intervalMs: number, sleepFn: (ms: number) => void, now = Date.now): number {
  const end = now() + timeoutMs;
  let last = '';
  for (let polls = 1; ; polls++) {
    try { if (ready()) return polls; last = ''; } catch (e: any) { last = String(e?.message ?? e).split('\n')[0]; }
    if (now() >= end) throw new Error(`${what}: not after ${Math.round(timeoutMs / 1000)} s${last ? ` (last error: ${last})` : ''}`);
    sleepFn(intervalMs);
  }
}

// --if-behind: sync only when master moved since the marker and the last sync is at least minGapMin old
export function behindDecision(master: string, marker: { sha: string; at: string } | null, nowMs: number, minGapMin: number): { go: boolean; reason: string } {
  if (!marker) return { go: true, reason: 'no sync marker yet: first automatic sync' };
  if (marker.sha === master) return { go: false, reason: `master ${master.slice(0, 8)} is already synced` };
  const ageMin = (nowMs - Date.parse(marker.at)) / 60000;
  if (Number.isFinite(ageMin) && ageMin < minGapMin) return { go: false, reason: `master moved, but the last sync was ${Math.round(ageMin)} min ago (< ${minGapMin} min)` };
  return { go: true, reason: `master ${master.slice(0, 8)} is ahead of the last sync ${marker.sha.slice(0, 8)}` };
}
export function readMarker(file = MARKER): { sha: string; at: string } | null {
  try { const m = JSON.parse(readFileSync(file, 'utf8')); return typeof m?.sha === 'string' && typeof m?.at === 'string' ? m : null; } catch { return null; }
}

// latin1 keeps every byte as is; the replacements are ASCII
export function scrub(text: string): string { return SCRUB.reduce((t, [re, to]) => t.replace(re, to), text); }
export const isText = (b: Buffer) => !b.subarray(0, 8000).includes(0);
export function leftovers(text: string): string[] { return SCRUB.filter(([re]) => new RegExp(re.source, re.flags.replace('g', '')).test(text)).map(([re]) => re.source); }

// added lines of a unified diff that look like secrets: "file: kind"
export function secretScan(diff: string): string[] {
  const hits: string[] = [];
  let file = '';
  for (const l of diff.split('\n')) {
    if (l.startsWith('+++ ')) { file = l.slice(6); continue; }
    if (!l.startsWith('+')) continue;
    for (const [kind, re] of SECRETS) if (re.test(l)) hits.push(`${file}: ${kind}`);
  }
  return hits;
}

// tools/public-strip.json (private: it lists itself in remove): what stays off the public repo even though master has it.
// { remove: [paths], edits: [{ file | match, replace: [[regex (gm), to]] }], banned: regex }. A rule that matches nothing or a banned
// hit afterwards throws, so a hook that moved on master stops the sync instead of going public. Returns the edited files.
// edits[].match: regex on repo-relative paths (/): the rules run on every matching file, each rule must change at least one.
// removeNew: regexes on paths; a matching file goes unless the public repo (HEAD of the clone) already has it.
// extra: a second list for one publish (--strip-extra); both lists apply, both `banned` count.
type Guard = { paths?: [string, string][]; text?: [string, string][] };
type Strip = { guard?: Guard; remove?: string[]; removeMatch?: string[]; removeNew?: string[]; banned?: string; edits?: { file?: string; match?: string; replace: [string, string][] }[] };
export function publicStrip(clone: string, extra?: Strip, publicPaths: string[] = []): string[] {
  const p = join(clone, 'tools/public-strip.json');
  if (!existsSync(p)) { if (extra) throw new Error('public-strip: an extra list needs tools/public-strip.json in the source tree'); return []; }
  const base = JSON.parse(readFileSync(p, 'utf8')) as Strip;
  const paths = () => walk(clone).map(f => relative(clone, f).replaceAll('\\', '/'));
  const edited = new Set<string>(), pub = new Set(publicPaths);
  const lists: Strip[] = [];
  for (const l of [base, ...(extra ? [extra] : [])]) lists.push(l);
  for (const e of lists.flatMap(l => l.edits ?? [])) {
    const files = e.match ? paths().filter(f => new RegExp(e.match!).test(f)) : [e.file!];
    for (const [re, to] of e.replace) {
      const changed = files.filter(f => {
        const t = readFileSync(join(clone, f), 'latin1'), n = t.replace(new RegExp(re, 'gm'), to);
        if (n !== t) writeFileSync(join(clone, f), n, 'latin1');
        return n !== t;
      });
      if (!changed.length) throw new Error(`public-strip: ${e.file ?? e.match}: /${re}/ matched nothing`);
      for (const f of changed) edited.add(f);
    }
  }
  for (const r of lists.flatMap(l => l.remove ?? [])) rmSync(join(clone, r), { recursive: true, force: true });
  // removeMatch: regexes on repo-relative paths (/); every match goes; a rule that matches nothing throws
  for (const re of lists.flatMap(l => l.removeMatch ?? [])) {
    const rx = new RegExp(re), hit = paths().filter(f => rx.test(f));
    if (!hit.length) throw new Error(`public-strip: removeMatch /${re}/ matched nothing`);
    for (const f of hit) rmSync(join(clone, f), { force: true });
  }
  for (const re of lists.flatMap(l => l.removeNew ?? [])) {
    const rx = new RegExp(re), hit = paths().filter(f => rx.test(f) && !pub.has(f));
    if (!hit.length) throw new Error(`public-strip: removeNew /${re}/ matched nothing`);
    for (const f of hit) rmSync(join(clone, f), { force: true });
  }
  const banned = lists.flatMap(l => l.banned ? [new RegExp(l.banned)] : []);
  const left = paths().filter(f => { const t = readFileSync(join(clone, f), 'latin1'); return banned.some(b => b.test(t)); });
  if (left.length) throw new Error(`public-strip: banned text left in:\n${left.join('\n')}`);
  return [...edited];
}

// Public commits carry only a GitHub noreply address (2026-12-17: the default was the private git config e-mail).
export const PUBLIC_AUTHOR = { name: 'rodneypantonial', email: '45840128+rodneypantonial@users.noreply.github.com' };
export function badCommitEmails(lines: string): string[] { return [...new Set(lines.split(/\r?\n/).map(l => l.trim()).filter(l => l && !/@users\.noreply\.github\.com$/i.test(l)))]; }

// --- last check on the exact pushed tree (2026-12-13: a --branch-only push without --strip-extra made 181 private files public) ---
// guard patterns live only in the private strip list (tools/public-strip.json, removed from the public tree): { guard: { paths: [[kind, regex on
// paths]], text: [[kind, regex on file text (i)]] } }, both lists merged. Report = "file: kind", never the matched text.
type GuardRx = { paths: [string, RegExp][]; text: [string, RegExp][] };
export function mergeGuard(lists: Strip[]): GuardRx {
  const rx = (a: [string, string][] | undefined, fl: string) => (a ?? []).map(([k, p]) => [k, new RegExp(p, fl)] as [string, RegExp]);
  return { paths: lists.flatMap(l => rx(l.guard?.paths, '')), text: lists.flatMap(l => rx(l.guard?.text, 'i')) };
}
export function guardHits(entries: { path: string; data: Buffer }[], guard: GuardRx, pub: Set<string>): string[] {
  const hits = new Set<string>();
  for (const e of entries) {
    // a path that is already public stays (same rule as removeNew)
    if (!pub.has(e.path)) for (const [kind, re] of guard.paths) if (re.test(e.path)) hits.add(`${e.path}: ${kind}`);
    const t = e.data.toString('latin1');
    for (const [kind, re] of guard.text) if (re.test(t)) hits.add(`${e.path}: ${kind}`);
    for (const [kind, re] of SECRETS) if (re.test(t)) hits.add(`${e.path}: ${kind}`);
    for (const p of leftovers(t)) hits.add(`${e.path}: personal name, machine or path`);
  }
  return [...hits];
}
// the files of a commit, read from the object database (not the working folder)
function readTree(clone: string, commit: string): { path: string; data: Buffer }[] {
  const ls = execFileSync('git', ['-c', 'core.quotePath=false', 'ls-tree', '-r', '-z', commit], { cwd: clone, ...BIG, timeout: 60_000, windowsHide: true });
  const items = ls.toString('latin1').split('\0').filter(Boolean).map(l => { const m = /^(\d+) (\w+) ([0-9a-f]+)\t([\s\S]*)$/.exec(l)!; return { type: m[2]!, sha: m[3]!, path: Buffer.from(m[4]!, 'latin1').toString('utf8') }; }).filter(i => i.type === 'blob');
  const out = execFileSync('git', ['cat-file', '--batch'], { cwd: clone, input: items.map(i => i.sha).join('\n') + '\n', ...BIG, timeout: 300_000, windowsHide: true });
  const res: { path: string; data: Buffer }[] = []; let pos = 0;
  for (const i of items) {
    const nl = out.indexOf(10, pos), size = Number(out.subarray(pos, nl).toString().split(' ')[2]);
    res.push({ path: i.path, data: out.subarray(nl + 1, nl + 1 + size) }); pos = nl + 1 + size + 1;
  }
  return res;
}
// strip count: 0 or far below the last real publish of the same public repo means a list that was not applied
// The `run:` commands of one job in a workflow file (block-style YAML as in .github/workflows/build.yml). Only `node <args>` steps
// are allowed: anything else throws, so a new CI step cannot be skipped silently by the release dry run.
export function ciJobCommands(yml: string, job: string): string[][] {
  const lines = yml.replace(/\r/g, '').split('\n'), at = lines.indexOf(`  ${job}:`);
  if (at < 0) throw new Error(`CI job ${job} not found in the workflow`);
  const end = lines.findIndex((l, i) => i > at && /^  \S/.test(l)), body = lines.slice(at + 1, end < 0 ? undefined : end);
  const cmds: string[][] = [];
  for (const l of body) {
    const m = /^\s+(?:- )?run:\s*(.*)$/.exec(l);
    if (!m) continue;
    const c = m[1].trim();
    if (!/^node [^'"|>&;$`\\]+$/.test(c)) throw new Error(`CI job ${job}: step not runnable by the dry run (only 'node <args>'): run: ${c}`);
    cmds.push(c.split(/\s+/).slice(1));
  }
  if (!cmds.length) throw new Error(`CI job ${job} has no run: step`);
  return cmds;
}
// Every `run:` script of one job, in order: block scalars (`run: |`) dedented, one-line `run:` as is.
export function ciJobScripts(yml: string, job: string): string[] {
  const lines = yml.replace(/\r/g, '').split('\n'), at = lines.indexOf(`  ${job}:`);
  if (at === -1) throw new Error(`CI job ${job} not found in the workflow`);
  const out: string[] = [];
  for (let i = at + 1; i < lines.length && !/^  \S/.test(lines[i]); i++) {
    const m = /^(\s+)(?:- )?run:\s*(.*)$/.exec(lines[i]);
    if (!m) continue;
    if (m[2].trim() !== '|') { out.push(m[2].trim()); continue; }
    const block: string[] = [];
    while (i + 1 < lines.length && (lines[i + 1].trim() === '' || lines[i + 1].search(/\S/) > m[1].length)) block.push(lines[++i]);
    const ind = Math.min(...block.filter(l => l.trim()).map(l => l.search(/\S/)));
    out.push(block.map(l => l.slice(ind)).join('\n').trim() + '\n');
  }
  if (!out.length) throw new Error(`CI job ${job} has no run: step`);
  return out;
}
// The public CI `release` job on the committed tree (tag dry runs; the v0.3.5 tag build failed there on docs/PLAYERS.md after a green
// dry run). Each run: script goes to bash -e as GitHub runs a step without `shell:`; gh, zip and sha256sum are stubbed (no draft, and
// no built ts3native.asi here), ts3native/ts3native.ini is the ini build.cmd puts in the `ts3native` artifact. The native jobs are not run.
// shortcut: steps with `shell: bash` run with -o pipefail on GitHub, not here; add it when the release job gets such a step.
export const RELEASE_STUBS = 'gh() { echo "[stub] gh $*"; }\nzip() { :; }\nsha256sum() { echo "stub  $1"; }\n';
// The bash that runs those scripts. On Windows a bare `bash` can resolve to System32\bash.exe (or the WindowsApps alias), the WSL
// launcher: it hands its command line to a Linux shell once more, so $(...) and $vars of a -c script expand before the script runs and
// the release job's `on=$(grep ... | sort -u)` runs its second switch name as a command (pre-gate --self-check P7 on Windows:
// "kGoHomeShortcut: command not found"; WSL also drops TAG from the env). Git Bash takes the script as one argument, as on CI.
export function bashExe(platform: string = process.platform, env: NodeJS.ProcessEnv = process.env, exists: (p: string) => boolean = existsSync): string {
  if (platform !== 'win32') return 'bash';
  const wsl = (p: string) => /\\(system32|sysnative|syswow64|windowsapps)\\/i.test(p);
  const dirs = [win32.join(env.ProgramFiles ?? 'C:\\Program Files', 'Git', 'bin'), ...(env.PATH ?? env.Path ?? '').split(';').filter(Boolean)];
  for (const d of dirs) {
    const c = win32.join(d, 'bash.exe');
    if (wsl(c)) continue;
    if (exists(c)) return c;
  }
  throw new Error('no Git Bash: install Git for Windows or put its bin folder on PATH (System32\\bash.exe is the WSL launcher and re-parses -c scripts)');
}
export function releaseJobDry(clone: string, tag: string): number {
  const scripts = ciJobScripts(readFileSync(join(clone, '.github/workflows/build.yml'), 'utf8'), 'release');
  mkdirSync(join(clone, 'ts3native'), { recursive: true });
  copyFileSync(join(clone, 'native/ts3native/ts3native.ini'), join(clone, 'ts3native/ts3native.ini'));
  const bash = bashExe();
  for (const s of scripts) {
    try {
      execFileSync(bash, ['--noprofile', '--norc', '-e', '-c', RELEASE_STUBS + s], { cwd: clone, windowsHide: true, timeout: 600_000, // ~850 grep spawns: ~100 s on Windows
        env: { ...process.env, TAG: tag, GH_TOKEN: '' }, stdio: ['ignore', 'pipe', 'pipe'] });
    } catch (e: any) {
      const out = [e?.stdout, e?.stderr].map(x => String(x ?? '').trim()).filter(Boolean).join('\n').split('\n').slice(-10).join('\n');
      throw new Error(`public CI release job fails for ${tag} (the tag build would fail):\n${out || e?.message}`);
    }
  }
  return scripts.length;
}
export function stripCountVerdict(count: number, last: { count: number } | null): { refuse: string; warn: string } {
  if (count === 0) return { refuse: 'the strip removed 0 files: the strip lists did not apply', warn: '' };
  if (last && count < last.count * 0.5) return { refuse: `the strip removed ${count} files, the last publish removed ${last.count} (under 50%)`, warn: '' };
  if (last && count < last.count * 0.8) return { refuse: '', warn: `the strip removed ${count} files, the last publish removed ${last.count}` };
  return { refuse: '', warn: '' };
}
const stripMarkerFile = join(MAIN, 'probe-out', 'publish-strip-last.json');
function readStripMarker(file: string, repo: string): { count: number } | null {
  try { const m = JSON.parse(readFileSync(file, 'utf8'))[repo]; return typeof m?.count === 'number' ? m : null; } catch { return null; }
}
function writeStripMarker(file: string, repo: string, count: number): void {
  let all: any = {}; try { all = JSON.parse(readFileSync(file, 'utf8')); } catch { /* first one */ }
  all[repo] = { count, at: new Date().toISOString() }; mkdirSync(resolve(file, '..'), { recursive: true }); writeFileSync(file, JSON.stringify(all) + '\n');
}

// --branch-only: a plain name that can never be the default branch
export function refuseBranch(branch: string, defaultName: string): void {
  if (!/^[a-z][\w.-]*(\/[\w.-]+)+$/i.test(branch) || branch === defaultName) throw new Error(`--branch-only: "${branch}" must be a <prefix>/<name> branch, not the default branch (${defaultName})`);
}

// built files and kits never go public as tree files (Atlas asi/kit zips, our asi, EA exe/dll/package): release assets only
const BINARY_PATH = /\.(asi|dll|exe|zip|7z|package|world)$/i;
export const binaryPaths = (paths: string[]) => paths.filter(p => BINARY_PATH.test(p));

export function enabledSections(ini: string): string[] {
  let s = ''; const on: string[] = [];
  for (const raw of ini.split(/\r?\n/)) {
    const l = raw.trim();
    if (l.startsWith('[')) s = l;
    else { const m = /^Enabled\s*=\s*(\d+)/.exec(l); if (m && +m[1]) on.push(s); }
  }
  return on;
}

// 0.36.295-rc1119b -> 0.36.295, 0.36.350-v035rc1 -> 0.36.350, 0.36.374-v037 -> 0.36.374; other versions unchanged
// RC builds carry -rc<date>, the release RC -v<NNN>rc<N> (0.36.350-v035rc1), the release build -v<NNN> (0.36.374-v037) or the master
// build tag -m<date> (0.36.305-m1124d); CI builds the tag as the base version
export const rcBase = (v: string) => v.replace(/-(v\d+(rc\d[0-9a-z]*)?|(rc|m)\d[0-9a-z]*)$/, '');

// every 'ts3native <version>' in an asi, the whole version with its suffix ('ts3native 0.36.374-v037 2026-...'). It was cut at
// the '-', so any other build of the same number passed verifyZip (0.36.374-rc1119b for 0.36.374-v037).
export const asiVersions = (asi: string) => [...asi.matchAll(/ts3native (\d+\.\d+\.\d+[a-z]?(?:-[0-9a-z]+)?)(?![0-9a-z.-])/g)].map(m => m[1]);

// the draft's ts3native-<tag>.zip: asi version, ini = tested ini; returns the enabled sections
export function verifyZip(z: Buffer, nativeVersion: string, testedIni: Buffer): string[] {
  const files = unzip(z);
  const asi = files.get('ts3native.asi'), ini = files.get('ts3native.ini');
  if (!asi || !ini) throw new Error(`zip holds ${[...files.keys()].join(', ')}, want ts3native.asi + ts3native.ini`);
  // the tested build itself, or the base version CI builds for the tag
  const versions = new Set(asiVersions(asi.toString('latin1')));
  const want = new Set([nativeVersion, rcBase(nativeVersion)]);
  if (versions.size !== 1 || !want.has([...versions][0])) throw new Error(`asi version ${[...versions].join(', ') || 'none'}, want ts3native ${nativeVersion}`);
  // CI zips a CRLF ini, the tested one is LF; the game reads it via GetPrivateProfile, so compare without CRs
  const noCr = (b: Buffer) => Buffer.from(b.toString('latin1').replace(/\r/g, ''), 'latin1');
  if (sha256(noCr(ini)) !== sha256(noCr(testedIni))) throw new Error(`zip ini sha256 ${sha256(noCr(ini))} != tested ini ${sha256(noCr(testedIni))} (CRs stripped)`);
  return enabledSections(ini.toString('latin1'));
}

// ts3fixes.package: four shortcuts True, every release-features tunable at the value the repo defaults ship
export function verifyPackage(pkg: Buffer, ini: string, tuning: string): string[] {
  const s = pkg.toString('latin1'), bad: string[] = [];
  for (const k of SHORTCUTS) if (!s.includes(`<k${k}Shortcut value="True"`)) bad.push(`k${k}Shortcut not True`);
  const on = new Set(status(ini, tuning));
  for (const [id, f] of Object.entries(FEATURES)) for (const t of f.tuning ?? []) {
    const want = on.has(id) ? 'True' : 'False';
    if (!s.includes(`<${t} value="${want}"`)) bad.push(`${t} not ${want} (release-features ${id})`);
  }
  return bad;
}

// the build.yml run of this tag push: same head SHA, created after the push (allowing 60 s clock skew), newest first. A
// re-tag (failed run, tag moved) leaves the old run under the same tag name; picking `.[0]` of the list watched that one.
export type TagRun = { databaseId: number; headSha: string; createdAt: string };
export function pickTagRun(runs: TagRun[], sha: string, pushedAtMs: number): number | undefined {
  return runs.filter(r => r.headSha === sha && Date.parse(r.createdAt) >= pushedAtMs - 60_000)
    .sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt))[0]?.databaseId;
}

// --- runner ---

type Opts = { yes: boolean; repo: string; remote: string; src: string; ref: string; branch: string; message: string;
  authorName: string; authorEmail: string; tag?: string; nativeVersion?: string; ini: string; pkg: string; prevIni?: string; prevPkg?: string; quiet?: boolean; noMerge?: boolean; tmpRoot?: string;
  branchOnly?: boolean; stripExtra?: Strip; stripMarker?: string; acceptLowStrip?: boolean; readmeNotice?: string; appendTip?: string; gh?: (args: string[]) => string };  // gh: self-check stub

// Every child gets a timeout and no prompts (a credential helper waiting for input hung the queue-end sync 3x on 2026-11-09).
// Network git/gh: 120 s, local git/tar: 30 s, node check scripts: 600 s. Auth for git over https comes from the env token as an
// http extraheader passed through GIT_CONFIG_* (never on a command line, never logged); without a token the gh credential helper stays.
const token = () => ghChildEnv(process.env).GH_TOKEN || ''; // personal token only (never the PostNord GITHUB_TOKEN)
export function childEnv(base: NodeJS.ProcessEnv, tok: string): NodeJS.ProcessEnv {
  const env: NodeJS.ProcessEnv = { ...ghChildEnv(base), GIT_TERMINAL_PROMPT: '0', GCM_INTERACTIVE: 'never', GH_PROMPT_DISABLED: '1' };
  if (tok) {
    env.GH_TOKEN = tok;
    Object.assign(env, { GIT_CONFIG_COUNT: '2', GIT_CONFIG_KEY_0: 'credential.helper', GIT_CONFIG_VALUE_0: '',
      GIT_CONFIG_KEY_1: 'http.https://github.com/.extraheader', GIT_CONFIG_VALUE_1: `AUTHORIZATION: basic ${Buffer.from(`x-access-token:${tok}`).toString('base64')}` });
  }
  return env;
}
export function timeoutFor(cmd: string, args: string[]): number {
  if (cmd === 'git' && (args.includes('clone') || args.includes('push') || args.includes('--cached'))) return 600_000;
  if (cmd === 'gh' || (cmd === 'git' && args.some(x => ['fetch', 'pull'].includes(x)))) return 120_000;
  if (cmd === process.execPath) return args[0] === 'tools/selftest-all.ts' ? 1_800_000 : 600_000; // the public CI node job: full --ci sweep
  // add / commit hash the whole mirror tree (thousands of files, AV scan on each new blob): 30 s timed out 3x on 2026-11-17
  if (cmd === 'git' && args.some(x => ['add', 'commit', 'rm'].includes(x))) return 300_000;
  return 30_000;
}
const BIG = { maxBuffer: 1 << 30 };
function run(cmd: string, args: string[], cwd?: string, input?: Buffer | string, extraEnv: Record<string, string> = {}): string {
  const timeout = timeoutFor(cmd, args);
  try {
    return execFileSync(cmd, args, { windowsHide: true, cwd, input, ...BIG, timeout, killSignal: 'SIGKILL', env: childEnv({ ...process.env, ...extraEnv }, token()),
      stdio: [input === undefined ? 'ignore' : 'pipe', 'pipe', 'pipe'] }).toString().trim();
  } catch (e: any) {
    if (e?.code === 'ETIMEDOUT') {
      const what = `${cmd === 'git' ? 'git ' + (args.find(x => /^[a-z]+$/.test(x) && !['core', 'credential'].includes(x)) ?? '') : cmd}`.trim();
      throw new Error(`${what} timed out after ${timeout / 1000} s; public sync skipped, run it by hand: node tools/publish-public.ts sync --yes --message-file <file> (check gh auth status / GH_TOKEN)`);
    }
    // the child's own output says why (stderr is printed by the CLI) (a bare "Command failed" hid a stripped-tree selftest FAIL, 2026-12-16)
    const tail = `${e?.stdout ?? ''}`.trim().split(/\r?\n/).filter(Boolean).slice(-15).join('\n');
    if (tail && e instanceof Error) e.message += `\n--- last output lines ---\n${tail}`;
    throw e;
  }
}
const git = (cwd: string, ...a: string[]) => run('git', ['-c', 'core.autocrlf=false', ...a], cwd);
const sleep = (ms: number) => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);

function walk(dir: string, out: string[] = []): string[] {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    if (e.name === '.git') continue;
    const p = join(dir, e.name);
    if (e.isDirectory()) walk(p, out); else if (e.isFile()) out.push(p);
  }
  return out;
}

// The clone lives in a temp dir (the old code leaked ~456 per day: every error path, every dry run, every self-check run). Removed on every
// error and on --yes; only a successful dry run keeps it, for review (the CLI prints the path).
export function publish(o: Opts): { clone: string; commit: string } {
  const tmp = realpathSync.native(mkdtempSync(join(o.tmpRoot ?? tmpdir(), 'ts3-publish-'))); let keep = false; // long path: git never answers with a short 8.3 one
  try { const r = publishIn(o, tmp); keep = !o.yes; return r; } finally { if (!keep) rmSync(tmp, { recursive: true, force: true }); }
}
function publishIn(o: Opts, tmp: string): { clone: string; commit: string } {
  cleanGitEnv();
  const log = (s: string) => { if (!o.quiet) console.log(s); };
  const gh = o.gh ?? ((args: string[]) => run('gh', args));
  if (o.branchOnly && o.tag) throw new Error('--branch-only is for sync only');
  let n = 0, stopped = false;
  const step = (s: string) => log(`${++n}. ${s}`);
  // a network write (or anything after one): runs only with --yes; a dry run prints it and every later step
  const remote = <T>(s: string, f: () => T, placeholder: T): T => {
    step(s);
    if (o.yes) return f();
    if (!stopped) log('   [dry run] stopped here: the steps below need --yes'); stopped = true;
    return placeholder;
  };

  // checks that need no network first, so a release fails before anything is written
  const testedIni = o.tag ? readFileSync(o.ini) : undefined;
  if (o.tag) {
    if (!/^v\d+\.\d+\.\d+$/.test(o.tag)) throw new Error(`tag ${o.tag}: want vX.Y.Z`);
    if (!o.nativeVersion) throw new Error('release needs --native-version X.Y.Z (the ts3native build that was tested)');
    step(`tested ini ${o.ini}: sha256 ${sha256(testedIni!)}, enabled ${enabledSections(testedIni!.toString('latin1')).join(' ')}`);
  }
  if (o.yes) {
    const login = gh(['api', 'user', '-q', '.login']);
    if (login !== o.repo.split('/')[0]) throw new Error(`gh is logged in as ${login}, not ${o.repo.split('/')[0]}: set GH_TOKEN to the personal token`);
    step(`gh account ${login}`);
  }

  // the extra strip list is part of every publish (CLI: --strip-extra, else tools/public-strip-preview.json)
  if (!o.stripExtra) {
    if (o.yes) throw new Error('no extra strip list (--strip-extra <json>, or tools/public-strip-preview.json in this checkout): a real push needs it');
    log('!!! WARNING: no extra strip list (--strip-extra): a real push would be refused; this dry run strips less than the real one !!!');
  }
  const clone = join(tmp, 'pub');
  step(`clone ${o.remote} -> ${clone}`);
  run('git', ['clone', '-q', '--depth', '1', '--filter=blob:none', '--no-checkout', '-c', 'core.autocrlf=false', ...(token() ? [] : ['-c', 'credential.helper=', '-c', 'credential.helper=!gh auth git-credential']), o.remote, clone]);
  if (o.branchOnly) refuseBranch(o.branch, git(clone, 'rev-parse', '--abbrev-ref', 'origin/HEAD').replace(/^origin\//, ''));
  if (o.appendTip && !o.branchOnly) throw new Error('--append is for --branch-only');
  if (o.branchOnly) {
    const taken = git(clone, 'ls-remote', '--heads', 'origin', `refs/heads/${o.branch}`);
    if (o.appendTip) {
      if (!taken) throw new Error(`--append: ${o.branch} is not on the remote`);
      if (!taken.startsWith(o.appendTip)) throw new Error(`--append: ${o.branch} is at ${taken.slice(0, 10)}, not ${o.appendTip}`);
      git(clone, 'fetch', '-q', '--depth', '1', 'origin', `refs/heads/${o.branch}`);
    } else if (taken) throw new Error(`--branch-only: ${o.branch} already exists on the remote`);
  }
  step(`branch ${o.branch}`);
  const publicPaths = git(clone, '-c', 'core.quotePath=false', 'ls-tree', '-r', '--name-only', 'HEAD').split('\n');
  git(clone, 'switch', '-q', '-c', o.branch, ...(o.appendTip ? ['FETCH_HEAD'] : []));  // --append: child of the public tip
  step('empty the tree (git rm -rq . + clean)');
  if (git(clone, 'ls-files')) git(clone, 'rm', '-rq', '.');
  git(clone, 'clean', '-fdxq');
  step(`git archive ${o.ref} of ${o.src} | tar -x`);
  git(o.src, 'archive', '--format=tar', '-o', join(tmp, 'src.tar'), o.ref);
  run('tar', ['-xf', '../src.tar'], clone);  // relative: GNU tar reads "C:" as a remote host
  rmSync(join(tmp, 'src.tar'));

  step('public-strip.json: held-back files and hooks');
  const guardLists = [JSON.parse(existsSync(join(clone, 'tools/public-strip.json')) ? readFileSync(join(clone, 'tools/public-strip.json'), 'utf8') : '{}') as Strip, ...(o.stripExtra ? [o.stripExtra] : [])];
  const guard = mergeGuard(guardLists);
  if (!guard.text.length) { if (o.yes) throw new Error('guard: no guard.text patterns in the strip lists; a real push needs them'); log('!!! WARNING: no guard patterns in the strip lists: the final check is empty !!!'); }
  const before = new Set(walk(clone));
  const stripped = publicStrip(clone, o.stripExtra, publicPaths);
  const removed = [...before].filter(f => !existsSync(f)).length;
  log(`   ${removed} files stripped (removed), ${stripped.length} files edited`);
  const stripFile = o.stripMarker ?? stripMarkerFile, lastStrip = readStripMarker(stripFile, o.repo);
  const verdict = stripCountVerdict(removed, lastStrip);
  if (verdict.warn) log(`!!! WARNING: ${verdict.warn}`);
  if (verdict.refuse && !o.acceptLowStrip) throw new Error(`strip count: ${verdict.refuse} (--accept-low-strip if intended)`);
  const bins = binaryPaths(walk(clone).map(f => relative(clone, f).replaceAll('\\', '/')));
  if (bins.length) throw new Error(`binary or kit files in the tree (release assets only, never synced):\n${bins.join('\n')}`);

  if (o.readmeNotice) {
    step('notice at the top of README.md (published tree only)');
    const f = join(clone, 'README.md'), quote = o.readmeNotice.trim().split(/\r?\n/).map(l => `> ${l}`.trimEnd()).join('\n');
    writeFileSync(f, `${quote}\n\n${readFileSync(f, 'utf8')}`);
  }

  step('scrub personal names');
  let changed = 0; const left: string[] = [];
  for (const f of walk(clone)) {
    const b = readFileSync(f), t = b.toString('latin1');
    if (isText(b)) { const s = scrub(t); if (s !== t) { writeFileSync(f, s, 'latin1'); changed++; } }
    for (const p of leftovers(isText(b) ? scrub(t) : t)) left.push(`${relative(clone, f)}: ${p}`);
  }
  log(`   ${changed} files scrubbed`);
  if (left.length) throw new Error(`still found after scrub (binary files are not scrubbed):\n${left.join('\n')}`);

  step('node tools/check-docs-code.ts');
  run(process.execPath, ['tools/check-docs-code.ts'], clone);
  if (existsSync(join(clone, 'native/ts3native/ts3addr-ea169.h'))) { // the self-check fixture has no native tree
    step('node tools/ts3addr-check.ts (EA 1.69 address table covers every TS3A literal, ts3addr_count matches)');
    run(process.execPath, ['tools/ts3addr-check.ts'], clone);
  }

  step('stage + secret scan of the staged diff');
  git(clone, 'add', '-A');
  const stat = git(clone, 'diff', '--cached', '--shortstat');
  if (!stat) { log('   nothing to sync: the public repo already matches'); return { clone, commit: '' }; }
  log(`   ${stat}`);
  const secrets = secretScan(git(clone, 'diff', '--cached', '-U0', '--no-color', '--no-ext-diff'));
  if (secrets.length) throw new Error(`possible secrets in the staged diff:\n${secrets.join('\n')}`);

  step(`commit as ${o.authorName} <${o.authorEmail}>`);
  writeFileSync(join(tmp, 'msg.txt'), o.message);
  git(clone, '-c', `user.name=${o.authorName}`, '-c', `user.email=${o.authorEmail}`, 'commit', '-q', '-F', join(tmp, 'msg.txt'));
  const bad = badCommitEmails(git(clone, 'log', '--format=%ae%n%ce', `${git(clone, 'rev-parse', 'origin/HEAD')}..HEAD`));
  if (bad.length) throw new Error(`outgoing commit author/committer must be a GitHub noreply address, got: ${bad.join(', ')} (--author-email, or unset GIT_COMMITTER_EMAIL)`);
  const commit = git(clone, 'rev-parse', 'HEAD');
  log(`   ${commit} ${o.message.split('\n')[0]}`);

  if (o.tag) {
    step(`verify ${o.pkg} tuning (shortcuts, release-features tunables)`);
    const bad = verifyPackage(readFileSync(o.pkg), readFileSync(join(clone, 'native/ts3native/ts3native.ini'), 'latin1'), readFileSync(join(clone, 'tools/setup/build-fixes.ts'), 'latin1'));
    bad.push(...pinnedTuningOff(parseTuning(readFileSync(o.pkg).toString('latin1')), parseIni(readFileSync(join(clone, 'native/ts3native/ts3native.ini'), 'latin1')), o.pkg));
    if (bad.length) throw new Error(`package: ${bad.join('; ')}`);
    log(`   ok, sha256 ${sha256(readFileSync(o.pkg))}`);
    step('release defaults: everything ON in the previous release is ON in master (tools/release-defaults-check.ts)');
    if (!o.prevIni || !o.prevPkg) throw new Error('release needs --prev-ini and --prev-package: the previous release ts3native.ini and ts3fixes.package');
    const dropped = checkReleaseDefaults(o.prevIni, o.prevPkg, clone);
    if (dropped.length) throw new Error('ON in the previous release, not in master defaults (flip, or list in docs/data/release-default-exceptions.json): ' + dropped.join('; '));
    log('   ok');
  }
  // the public CI `node` job on the committed, stripped tree: a red public check stops here, before any push (v0.3.5 PR #1129)
  for (const args of ciJobCommands(readFileSync(join(clone, '.github/workflows/build.yml'), 'utf8'), 'node')) {
    step(`public CI node job: node ${args.join(' ')}`);
    run(process.execPath, args, clone, undefined, { CI: 'true' }); // GitHub Actions sets CI=true; scripts skip private-history checks on it
  }
  if (o.tag) {
    step(`public CI release job for ${o.tag} (CHANGELOG section, stable sections, pinned keys, docs/PLAYERS.md; gh, zip stubbed)`);
    log(`   ok, ${releaseJobDry(clone, o.tag)} run: step(s)`);
  }
  step('final check of the committed tree (private patterns from the strip list)');
  const pub = new Set(publicPaths);
  const hits = guardHits(readTree(clone, commit), guard, pub);
  if (hits.length) throw new Error(`final check: ${hits.length} private hits in the tree to push (nothing pushed):\n${hits.slice(0, 50).join('\n')}${hits.length > 50 ? `\n... and ${hits.length - 50} more` : ''}`);
  log('   ok');
  const R = ['--repo', o.repo];
  remote(`push ${o.branch}`, () => { git(clone, 'push', '-q', 'origin', `refs/heads/${o.branch}:refs/heads/${o.branch}`); writeStripMarker(stripFile, o.repo, removed); return ''; }, '');
  if (o.branchOnly) { log(`   branch only: no PR, no merge (${commit})`); return { clone, commit }; }
  const [title, ...body] = o.message.split('\n');
  const pr = remote('gh pr create', () => gh(['pr', 'create', ...R, '--head', o.branch, '--title', title, '--body', body.join('\n').trim() || title]), '<pr url>');
  // --no-merge: share a branch (e.g. an RC for the EA laptop) as an open PR; merged later by a normal sync
  if (o.noMerge) { log(`   left open (--no-merge): ${pr}`); return { clone, commit }; }
  remote(`gh pr checks ${pr} --watch`, () => {
    // checks show up seconds to minutes after the PR, and `gh pr checks` exits 1 ("no checks reported") until then, the same
    // code as a failed check: wait for the rollup to list any, then watch
    waitUntil(() => Number(run('gh', ['pr', 'view', pr, ...R, '--json', 'statusCheckRollup', '-q', '.statusCheckRollup | length'])) > 0,
      `checks on ${pr}`, 180_000, 10_000, sleep);
    try { execFileSync('gh', ['pr', 'checks', pr, ...R, '--watch', '--interval', '20'], { windowsHide: true, stdio: 'inherit', timeout: 45 * 60_000, env: childEnv(process.env, token()) }); }
    catch { throw new Error(`gh pr checks ${pr}: a check failed`); }
  }, undefined);
  remote(`gh pr merge ${pr} --squash --admin`, () => run('gh', ['pr', 'merge', pr, ...R, '--squash', '--admin']), '');
  const sha = remote('merge commit', () => run('gh', ['pr', 'view', pr, ...R, '--json', 'mergeCommit', '-q', '.mergeCommit.oid']), '<merge sha>');
  if (o.yes) log(`   merged as ${sha}`);
  if (!o.tag) return { clone, commit };

  const tag = o.tag;
  const pushedAt = Date.now();
  remote(`tag ${tag} on ${sha}`, () => run('gh', ['api', `repos/${o.repo}/git/refs`, '-f', `ref=refs/tags/${tag}`, '-f', `sha=${sha}`]), '');
  remote(`watch the ${tag} build.yml run for ${sha}`, () => {
    for (let i = 0; ; i++) {
      const runs = JSON.parse(run('gh', ['run', 'list', ...R, '--workflow', 'build.yml', '--branch', tag, '--json', 'databaseId,headSha,createdAt']) || '[]');
      const id = pickTagRun(runs, sha, pushedAt);
      if (id) { execFileSync('gh', ['run', 'watch', String(id), ...R, '--exit-status', '--interval', '30'], { windowsHide: true, stdio: 'inherit', timeout: 45 * 60_000, env: childEnv(process.env, token()) }); return; }
      if (i >= 18) throw new Error(`no build.yml run for ${tag} at ${sha} after 3 min (older runs of the tag name are skipped)`);
      sleep(10_000);
    }
  }, undefined);
  remote(`download ts3native-${tag}.zip from the draft and verify (ts3native ${o.nativeVersion}, ini sha256, sections)`, () => {
    const dl = join(tmp, 'dl'); mkdirSync(dl);
    run('gh', ['release', 'download', tag, ...R, '--pattern', `ts3native-${tag}.zip`, '--dir', dl]);
    log(`   ok, enabled: ${verifyZip(readFileSync(join(dl, `ts3native-${tag}.zip`)), o.nativeVersion!, testedIni!).join(' ')}`);
  }, undefined);
  remote(`gh release upload ${tag} ts3fixes.package`, () => run('gh', ['release', 'upload', tag, assetAs(o.pkg, 'ts3fixes.package', tmp), ...R]), '');
  remote(`gh release edit ${tag} --draft=false --latest`, () => run('gh', ['release', 'edit', tag, ...R, '--draft=false', '--latest']), '');
  return { clone, commit };
}

// gh names an asset after the file (path#label is only a display label), so a differently named local file is copied under the asset name first.
export function assetAs(file: string, name: string, dir: string): string {
  if (basename(file) === name) return file;
  const d = mkdtempSync(join(dir, 'asset-')), p = join(d, name);
  copyFileSync(file, p);
  return p;
}

// --- self-check (offline) ---

function selfCheck(): void {
  cleanGitEnv();
  { // noreply-only authors
    assert.deepEqual(badCommitEmails(`${PUBLIC_AUTHOR.email}\n${PUBLIC_AUTHOR.email}\n`), []);
    assert.deepEqual(badCommitEmails('1+a@users.noreply.github.com\nme@example.com\r\nme@example.com'), ['me@example.com']);
    assert.ok(/^\d+\+[\w-]+@users\.noreply\.github\.com$/.test(PUBLIC_AUTHOR.email));
  }
  { // asset upload name
    const d = mkdtempSync(join(tmpdir(), 'ts3-asset-check-')), f = join(d, 'ts3fixes.package.m1203d');
    writeFileSync(f, 'x');
    const p = assetAs(f, 'ts3fixes.package', d);
    assert.equal(basename(p), 'ts3fixes.package'); assert.equal(readFileSync(p, 'latin1'), 'x');
    assert.equal(assetAs(p, 'ts3fixes.package', d), p, 'right name: no copy');
    rmSync(d, { recursive: true, force: true });
  }
  { // non-interactive env + timeouts
    const e = childEnv({ A: '1' }, 'tok');
    assert.equal(e.GIT_TERMINAL_PROMPT, '0'); assert.equal(e.GCM_INTERACTIVE, 'never'); assert.equal(e.GIT_CONFIG_VALUE_0, '');
    assert.match(e.GIT_CONFIG_VALUE_1!, /^AUTHORIZATION: basic /); assert.equal(childEnv({}, '').GIT_CONFIG_COUNT, undefined);
    assert.equal(timeoutFor('git', ['clone', 'x']), 600_000); assert.equal(timeoutFor('git', ['fetch']), 120_000); assert.equal(timeoutFor('git', ['status']), 30_000); assert.equal(timeoutFor('git', ['-c', 'core.autocrlf=false', 'add', '-A']), 300_000); assert.equal(timeoutFor('gh', ['api']), 120_000);
    assert.throws(() => execFileSync(process.execPath, ['-e', 'setTimeout(()=>{},9e4)'], { windowsHide: true, timeout: 300, killSignal: 'SIGKILL' }), (x: any) => x.code === 'ETIMEDOUT');
  }
  const user = 'rod' + 'ne', pc = 'LAPTOP' + '-M15', pc2 = 'ALRPan' + 'tonial1', user2 = 'RPan' + 'tonial';
  assert.equal(scrub(`C:\\Users\\${user}\\x ${pc} ${user}y`), `C:\\Users\\<user>\\x <pc> ${user}y`, 'scrub');
  assert.equal(scrub(`ScriptError_${pc2}__11-02.xml ${pc2}`), 'ScriptError_<pc2>__11-02.xml <pc2>', 'scrub second host');
  assert.equal(scrub(`xcpt ${pc.toUpperCase()} 26-11-02.mdmp ${pc2.toUpperCase()} ${user.toUpperCase()}`), 'xcpt <pc> 26-11-02.mdmp <pc2> <user>', 'scrub upper-case names');
  assert.equal(leftovers(pc.toLowerCase()).length, 1, 'lower-case host is a leftover');
  assert.deepEqual(leftovers(scrub(`/home/${user}/ ${pc} ${pc2}`)), [], 'nothing left after scrub');
  assert.equal(leftovers(pc2).length, 2, 'second host is a leftover (host pattern and the user name inside it)');
  assert.equal(scrub(`C:\\Users\\${user2}\\x ${pc2}`), 'C:\\Users\\<user>\\x <pc2>', 'scrub second user; host first');
  assert.deepEqual(leftovers(scrub(user2)), [], 'second user scrubbed');
  { // any C:\Users\<name>; synthetic names only
    const B = String.fromCharCode(92), L = 'C:' + B + 'Users' + B, n = 'Jd' + 'oe', D = 'C:' + B + B + 'Users' + B + B; // pieces: the file survives its own scrub
    assert.equal(scrub(`${L}${n}${B}x`), `${L}<user>${B}x`, 'back-slash home');
    assert.equal(scrub(`c:/users/${n}/x C:/Users/${n}`), 'c:/users/<user>/x C:/Users/<user>', 'forward-slash home');
    assert.equal(scrub(`"${D}${n}${B}${B}x"`), `"${D}<user>${B}${B}x"`, 'doubled-backslash home');
    assert.equal(scrub(`${L}AB${'C'}~1${B}x`), `${L}<user>${B}x`, '8.3 short name');
    const keep = `${L}Public${B}x ${L}Public ${L}<user>${B}x C:/Users/Default/x C:/Users/someone/x c:/users/someone/y`;
    assert.equal(scrub(keep), keep, 'Public, Default, someone and scrubbed paths stay');
    assert.equal(scrub(`${L}someone${n}${B}x`), `${L}<user>${B}x`, 'name that starts with someone');
    assert.equal(scrub(`${L}Public${n}${B}x`), `${L}<user>${B}x`, 'name that starts with Public');
    assert.equal(leftovers(`${L}${n}`).length, 1, 'real-looking home is a leftover');
    assert.deepEqual(leftovers(keep), [], 'Public and scrubbed paths are not leftovers');
    assert.deepEqual(leftovers(scrub(`${L}${n}${B}x C:/Users/${n}~1`)), [], 'nothing left after home scrub');
  }
  { // waitUntil on a fake clock: checks appear on poll 4 after two gh errors; never = throws at the timeout with the last error
    let t = 0, n = 0;
    const clock = () => t, tick = (ms: number) => { t += ms; };
    const seq = [() => { throw new Error('no checks reported\nmore'); }, () => { throw new Error('x'); }, () => false, () => true];
    assert.equal(waitUntil(() => seq[n++](), 'c', 180_000, 10_000, tick, clock), 4, 'ready on poll 4');
    assert.equal(t, 30_000, 'slept 3 intervals');
    t = 0; n = 0;
    assert.throws(() => waitUntil(() => { n++; throw new Error('gh: no checks reported'); }, 'checks on #1', 180_000, 10_000, tick, clock),
      /checks on #1: not after 180 s \(last error: gh: no checks reported\)/, 'timeout names the last error');
    assert.equal(n, 19, '19 polls in 3 min at 10 s');
  }
  { // re-tag: the failed run of the old tag commit is listed first; the new commit's run is picked, none before it exists
    const push = Date.parse('2026-10-29T10:00:00Z');
    const old = { databaseId: 1, headSha: 'aaa', createdAt: '2026-10-29T08:00:00Z' };
    const rerunOld = { databaseId: 2, headSha: 'bbb', createdAt: '2026-10-29T09:00:00Z' };  // same SHA, before this push
    const cur = { databaseId: 3, headSha: 'bbb', createdAt: '2026-10-29T10:00:20Z' };
    assert.equal(pickTagRun([old], 'bbb', push), undefined, 'old tag run not picked');
    assert.equal(pickTagRun([old, rerunOld], 'bbb', push), undefined, 'run of the same SHA before the push not picked');
    assert.equal(pickTagRun([old, rerunOld, cur], 'bbb', push), 3, 'current run picked');
    assert.equal(pickTagRun([cur, old], 'bbb', push + 30_000), 3, 'clock skew tolerated');
  }
  { // public-strip.json: edit, remove (itself too), a stale rule and a banned hit stop the sync, no list = nothing to do
    const d = mkdtempSync(join(tmpdir(), 'ts3-strip-check-'));
    try {
      const put = (cfg: object) => { writeFileSync(join(d, 'a.ts'), 'keep\nhook();\n'); writeFileSync(join(d, 'b.ts'), 'x'); mkdirSync(join(d, 'tools'), { recursive: true }); writeFileSync(join(d, 'tools/public-strip.json'), JSON.stringify(cfg)); };
      const cfg = { remove: ['b.ts', 'tools/public-strip.json'], banned: 'hook', edits: [{ file: 'a.ts', replace: [['^hook.*\n', '']] }] };
      assert.deepEqual(publicStrip(d), [], 'no list');
      put(cfg);
      assert.deepEqual(publicStrip(d), ['a.ts'], 'edited files');
      assert.equal(readFileSync(join(d, 'a.ts'), 'utf8'), 'keep\n', 'hook line gone');
      assert.ok(!existsSync(join(d, 'b.ts')) && !existsSync(join(d, 'tools/public-strip.json')), 'files removed');
      put({ ...cfg, remove: ['tools/public-strip.json'], banned: 'zzz', removeMatch: ['^b[.]ts$'], edits: [] });
      publicStrip(d);
      assert.ok(!existsSync(join(d, 'b.ts')), 'removeMatch removed');
      put({ ...cfg, removeMatch: ['^nomatch$'], edits: [] });
      assert.throws(() => publicStrip(d), /removeMatch .* matched nothing/, 'stale removeMatch refused');
      put({ ...cfg, edits: [{ file: 'a.ts', replace: [['^gone', '']] }] });
      assert.throws(() => publicStrip(d), /matched nothing/, 'stale rule refused');
      put({ ...cfg, edits: [] });
      assert.throws(() => publicStrip(d), /banned text left in:\s+a\.ts/, 'banned hit refused');
      const self = { ...cfg, remove: ['tools/public-strip.json'], banned: 'zzz', edits: [] };
      put({ ...self, edits: [{ match: '[.]ts$', replace: [['^hook.*\n', '']] }] });
      assert.deepEqual(publicStrip(d), ['a.ts'], 'match: only the changed file is listed');
      put({ ...self, edits: [{ match: '[.]ts$', replace: [['^gone', '']] }] });
      assert.throws(() => publicStrip(d), /matched nothing/, 'stale match rule refused');
      put(self);
      publicStrip(d, { removeNew: ['^[ab][.]ts$'] }, ['a.ts']);
      assert.ok(existsSync(join(d, 'a.ts')) && !existsSync(join(d, 'b.ts')), 'extra removeNew: the public file stays, the new one goes');
      put(self);
      assert.throws(() => publicStrip(d, { removeNew: ['^a[.]ts$'] }, ['a.ts']), /removeNew .* matched nothing/, 'stale removeNew refused');
      const real = join(ROOT, 'tools/public-strip.json'); // private: not in the public copy
      if (existsSync(real)) {
        const rx = ((JSON.parse(readFileSync(real, 'utf8')) as Strip).removeMatch ?? []).map(r => new RegExp(r)), off = (f: string) => rx.some(r => r.test(f));
        assert.ok(off('native/ts3native/out-e1122/ts3native.map') && off('native/ts3native/out-new/ts3native.map'), 'old build folders with .map files stay private');
        assert.ok(!off('native/ts3native/ts3native.cpp') && !off('native/ts3native/ts3native.ini') && !off('native/ts3native/output.h'), 'sources and the release ini stay public');
        // Rodney's R7 Q5 answer (docs/1022 §7): the build-laptop CI tools and the dev-only workflow stay private
        assert.ok(off('tools/ci/mod-poller.ts') && off('tools/ci/rea-requests/x.json') && !off('tools/ci-ok.ts') && !off('tools/citations.ts'), 'tools/ci/ stays private');
        assert.ok(((JSON.parse(readFileSync(real, 'utf8')) as Strip).remove ?? []).includes('.github/workflows/dev-native.yml'), 'dev-native.yml stays private');
      }
      put(self);
      assert.throws(() => publicStrip(d, { banned: 'hook' }), /banned text left in:\s+a\.ts/, 'extra banned counts');
    } finally { rmSync(d, { recursive: true, force: true }); }
  }
  assert.deepEqual(binaryPaths(['docs/367-atlas-x.md', 'tools/harness/queues/atlas-p0.json', 'game-copy/atlas-main/atlas.asi', 'kits/atlas-kit-12.zip', 'Bin/TS3W.EXE', 'a/ts3fixes.package']),
    ['game-copy/atlas-main/atlas.asi', 'kits/atlas-kit-12.zip', 'Bin/TS3W.EXE', 'a/ts3fixes.package'], 'binaries and kits refused, Atlas docs and queues pass');
  if (existsSync(join(import.meta.dirname, 'public-strip.json'))) { // private only: the strip list is not in the public tree; repros.json strip rule: pretty-printed gif_* steps go, other steps stay, result is JSON (after trailing comma fix)
    const cfg = JSON.parse(readFileSync(join(import.meta.dirname, 'public-strip.json'), 'utf8')) as { edits: { file: string; replace: [string, string][] }[] };
    const re = new RegExp(cfg.edits.find(e => e.file === 'tools/harness/repros.json')!.replace[0][0], 'gm');
    const pretty = '[\n  {\n    "cmd": "gi' + 'f_begin",\n    "args": {\n      "label": "a {arm}, \\"q\\""\n    },\n    "waitS": 0\n  },\n  {\n    "cmd": "stove_wall_goto",\n    "args": {}\n  },\n  {\n    "cmd": "gi' + 'f_end",\n    "args": { "name": "w" }\n  }\n]\n';
    const out = pretty.replace(re, '');
    assert.ok(!out.includes('gi' + 'f_') && out.includes('stove_wall_goto'), 'pretty gif steps removed, others kept');
    assert.equal(JSON.parse(out.replace(/,\s*]/g, ']')).length, 1, 'result is JSON');
    // profile-world.ts gif block rule: matches with and without the reproSeq line before reproStep (4f2afb56a added it), not before other code
    const pw = new RegExp(cfg.edits.find(e => e.file === 'tools/harness/profile-world.ts')!.replace[1][0], 'gm');
    const blk = '// Repro GIF windows (x):\nconst gs = async () => {\n  return 1;\n};\n';
    assert.equal((blk + 'let reproSeq = 0; // n\nconst reproStep = 1;\n').replace(pw, ''), 'let reproSeq = 0; // n\nconst reproStep = 1;\n', 'gif block before reproSeq removed');
    assert.equal((blk + 'const reproStep = 1;\n').replace(pw, ''), 'const reproStep = 1;\n', 'gif block before reproStep removed');
    assert.equal((blk + 'const other = 1;\n').replace(pw, ''), blk + 'const other = 1;\n', 'gif block before other code not matched');
    assert.equal((blk + 'const kept = {};\nlet reproSeq = 0;\n').replace(pw, ''), blk + 'const kept = {};\nlet reproSeq = 0;\n', 'a declaration between the gif block and reproSeq is not swallowed (declare it above the block)');
    for (const e of cfg.edits.filter(x => x.file)) { // `match` rules (path regex) have no single file // every rule still matches its real file, so a stale rule fails here, not in a chain's publish step
      const f = join(ROOT, e.file);
      if (!existsSync(f)) continue;
      const t = readFileSync(f, 'utf8');
      for (const [r] of e.replace) assert.ok(new RegExp(r, 'm').test(t), `public-strip rule matches ${e.file}: /${r}/`);
    }
  }
  { // public CI job commands: only the named job, node steps only, a non-node step or a missing job refused
    const y = 'jobs:\r\n  native:\n    steps:\n      - run: native\\build.cmd\n  node:\n    runs-on: x\n    steps:\n      - name: a\n        run: node tools/selftest-all.ts --ci\n      - run: node x.ts\n  release:\n    steps:\n      - run: gh y\n';
    assert.deepEqual(ciJobCommands(y, 'node'), [['tools/selftest-all.ts', '--ci'], ['x.ts']], 'node job steps');
    assert.throws(() => ciJobCommands(y, 'release'), /not runnable by the dry run/, 'non-node step refused');
    assert.throws(() => ciJobCommands(y.replace('node x.ts', 'node x.ts && rm y'), 'node'), /not runnable/, 'shell operators refused');
    assert.throws(() => ciJobCommands(y, 'lint'), /not found/, 'missing job refused');
    assert.throws(() => ciJobCommands('jobs:\n  node:\n    steps: []\n', 'node'), /no run: step/, 'job without a step refused');
    const real = join(ROOT, '.github/workflows/build.yml');
    if (existsSync(real)) assert.ok(ciJobCommands(readFileSync(real, 'utf8'), 'node').some(a => a[0] === 'tools/selftest-all.ts' && a.includes('--ci')), 'real node job runs selftest-all --ci');
    assert.equal(timeoutFor(process.execPath, ['tools/selftest-all.ts', '--ci']), 1_800_000, 'CI sweep timeout');
  }
  { // public CI release job: its run: scripts in bash -e on the tree, gh/zip/sha256sum stubbed; a red step names its message
    const y = ['jobs:', '  release:', '    steps:', '      - uses: a@v4', '      - name: Draft', '        env:', '          TAG: x', '        run: |',
      '          # notes', '          grep -qF "## $TAG" CHANGELOG.md || { echo "CHANGELOG.md has no section $TAG"; exit 1; }', '',
      "          sha=$(sha256sum ts3native/ts3native.asi | cut -d' ' -f1)", '          grep -q "^Enabled=1" ts3native/ts3native.ini',
      '          (cd ts3native && zip -q ../z.zip ts3native.asi)', '          gh release create "$TAG" --draft > gh.txt', '      - run: echo one >> one.txt',
      '  after:', '    steps:', '      - run: echo after > after.txt', ''].join('\n');
    const s = ciJobScripts(y, 'release');
    assert.equal(s.length, 2, 'block and one-line run: steps'); assert.ok(s[0].startsWith('# notes\ngrep -qF') && s[0].includes('\n\nsha='), 'block dedented, blank line kept');
    assert.equal(s[1], 'echo one >> one.txt', 'one-line step'); assert.ok(!s.join('').includes('after'), 'next job not taken');
    assert.throws(() => ciJobScripts(y, 'lint'), /not found/, 'missing job refused');
    assert.throws(() => ciJobScripts('jobs:\n  release:\n    steps: []\n', 'release'), /no run: step/, 'job without a step refused');
    // Windows: never the WSL launcher (System32 or the WindowsApps alias), even first on PATH; Git Bash from Program Files or PATH
    const has = (...ok: string[]) => (p: string) => ok.includes(p);
    const wslFirst = 'C:\\WINDOWS\\system32;C:\\Users\\user\\AppData\\Local\\Microsoft\\WindowsApps;D:\\Git\\usr\\bin';
    assert.equal(bashExe('win32', { PATH: wslFirst }, has('C:\\WINDOWS\\system32\\bash.exe', 'C:\\Users\\user\\AppData\\Local\\Microsoft\\WindowsApps\\bash.exe', 'D:\\Git\\usr\\bin\\bash.exe')), 'D:\\Git\\usr\\bin\\bash.exe', 'WSL bash.exe skipped');
    assert.equal(bashExe('win32', { ProgramFiles: 'C:\\Program Files', PATH: wslFirst }, has('C:\\Program Files\\Git\\bin\\bash.exe', 'C:\\WINDOWS\\system32\\bash.exe')), 'C:\\Program Files\\Git\\bin\\bash.exe', 'Git Bash in Program Files first');
    assert.throws(() => bashExe('win32', { PATH: 'C:\\Windows\\System32' }, has('C:\\Windows\\System32\\bash.exe')), /no Git Bash/, 'only WSL bash: refused, not run');
    assert.equal(bashExe('linux', {}, () => false), 'bash', 'bash on PATH elsewhere');
    const d = mkdtempSync(join(tmpdir(), 'ts3-release-job-'));
    try {
      mkdirSync(join(d, '.github/workflows'), { recursive: true }); mkdirSync(join(d, 'native/ts3native'), { recursive: true });
      writeFileSync(join(d, '.github/workflows/build.yml'), y); writeFileSync(join(d, 'native/ts3native/ts3native.ini'), '[GC]\nEnabled=1\n'); writeFileSync(join(d, 'CHANGELOG.md'), '## v1.2.3\n');
      assert.equal(releaseJobDry(d, 'v1.2.3'), 2, 'green release job');
      assert.equal(readFileSync(join(d, 'gh.txt'), 'utf8'), '[stub] gh release create v1.2.3 --draft\n', 'gh stubbed, TAG set');
      assert.equal(readFileSync(join(d, 'one.txt'), 'utf8'), 'one\n', 'second step ran'); assert.ok(!existsSync(join(d, 'after.txt')), 'other job not run');
      assert.ok(!existsSync(join(d, 'z.zip')), 'zip stubbed');
      assert.throws(() => releaseJobDry(d, 'v9.9.9'), /fails for v9\.9\.9[\s\S]*CHANGELOG.md has no section v9\.9\.9/, 'red step stops with its message');
      writeFileSync(join(d, 'native/ts3native/ts3native.ini'), '[GC]\nEnabled=0\n');
      assert.throws(() => releaseJobDry(d, 'v1.2.3'), /fails for v1\.2\.3/, 'a failing command without echo stops too (bash -e), ini taken from native/');
    } finally { rmSync(d, { recursive: true, force: true }); }
    const real = join(ROOT, '.github/workflows/build.yml');
    if (existsSync(real)) assert.ok(ciJobScripts(readFileSync(real, 'utf8'), 'release').some(x => x.includes('docs/PLAYERS.md does not list')), 'real release job checks docs/PLAYERS.md');
  }
  assert.equal(leftovers(`${pc}`).length, 1, 'leftover found');
  assert.ok(!isText(Buffer.from([65, 0, 66])) && isText(Buffer.from('abc')), 'binary detection');

  const fake = ['gh' + 'p_' + 'a'.repeat(36), 'xo' + 'xb-' + '1234567890ab', 'AK' + 'IA' + 'ABCDEFGHIJKLMNOP', '-----BEGIN RSA ' + 'PRIVATE KEY-----'];
  for (const f of fake) assert.equal(secretScan(`+++ b/x.txt\n+${f}\n`).length, 1, `secret found: ${f.slice(0, 4)}`);
  assert.deepEqual(secretScan(`+++ b/x.txt\n-${fake[0]}\n+harmless ghp_ mention\n`), [], 'removed lines and plain mentions pass');
  assert.deepEqual(secretScan(readFileSync(import.meta.filename, 'utf8').split('\n').map(l => '+' + l).join('\n')), [], 'this file passes its own scan');

  const ini = Buffer.from('[GC]\nEnabled=1\n[RouteSnap]\nEnabled=0\n[RouteAsync]\r\nEnabled=1\r\n');
  const asi = (v: string) => Buffer.concat([Buffer.from('MZ\0\0'), Buffer.from(`ts3native crash report 1\0ts3native ${v}\r\n\0`)]);
  const z = (v: string, i = ini) => zip([['ts3native.asi', asi(v)], ['ts3native.ini', i]]);
  assert.deepEqual(verifyZip(z('0.36.40'), '0.36.40', ini), ['[GC]', '[RouteAsync]'], 'zip ok');
  assert.throws(() => verifyZip(z('0.36.39'), '0.36.40', ini), /asi version 0.36.39/, 'wrong version refused');
  assert.deepEqual(verifyZip(z('0.36.37a'), '0.36.37a', ini), ['[GC]', '[RouteAsync]'], 'hotfix letter suffix ok');
  assert.throws(() => verifyZip(z('0.36.37a'), '0.36.37', ini), /asi version 0.36.37a/, 'hotfix asi is not the base release');
  assert.throws(() => verifyZip(z('0.36.40', Buffer.from('[GC]\nEnabled=0\n')), '0.36.40', ini), /ini sha256/, 'other ini refused');
  // regexCases rcBase: match '0.36.295-rc1119b', '0.36.305-m1124d'; non-match '0.36.37a', '0.36.295-rc', '0.36.295-beta1', '0.36.305-m'
  assert.equal(rcBase('0.36.295-rc1119b'), '0.36.295', 'rc suffix stripped');
  assert.equal(rcBase('0.36.37a'), '0.36.37a', 'hotfix letter kept');
  assert.equal(rcBase('0.36.295-rc'), '0.36.295-rc', 'bare -rc kept');
  assert.equal(rcBase('0.36.295-beta1'), '0.36.295-beta1', 'other suffix kept');
  assert.equal(rcBase('0.36.305-m1124d'), '0.36.305', 'master build tag stripped');
  assert.equal(rcBase('0.36.305-m'), '0.36.305-m', 'bare -m kept');
  // regexCases rcBase -vNNNrcN (docs/data/builds.json 0.36.350-v035rc1): match '0.36.350-v035rc1', '0.36.350-v035rc12', 'v0.3.5-v035rc1', 'v0.3.5-rc2', 'v0.2.13-rc1';
  // non-match 'v0.3.5', '0.36.350-v035rc', '0.36.350-v', '0.36.350-v035b', 'v0.2.13-exp.20261118'
  assert.equal(rcBase('0.36.350-v035rc1'), '0.36.350', 'release RC suffix stripped (real builds.json version)');
  assert.equal(rcBase('0.36.350-v035rc12'), '0.36.350', 'two-digit release RC stripped');
  assert.equal(rcBase('v0.3.5'), 'v0.3.5', 'release tag kept');
  assert.equal(rcBase('v0.3.5-v035rc1'), 'v0.3.5', 'release RC suffix stripped from a tag');
  assert.equal(rcBase('v0.3.5-rc2'), 'v0.3.5', 'plain rc stripped from a tag');
  assert.equal(rcBase('v0.2.13-rc1'), 'v0.2.13', 'real RC tag stripped');
  assert.equal(rcBase('0.36.350-v035rc'), '0.36.350-v035rc', 'bare -vNNNrc kept');
  // regexCases rcBase -vNNN (release build, PR #3 8087976295): match '0.36.374-v037', 'v0.3.8-v038'; non-match '0.36.374-v', '0.36.374-v037b'
  assert.equal(rcBase('0.36.374-v037'), '0.36.374', 'plain release suffix stripped');
  assert.equal(rcBase('0.36.350-v035'), '0.36.350', 'another plain release suffix stripped');
  assert.equal(rcBase('v0.3.8-v038'), 'v0.3.8', 'plain release suffix stripped from a tag');
  assert.equal(rcBase('0.36.374-v'), '0.36.374-v', 'bare -v kept');
  assert.equal(rcBase('0.36.374-v037b'), '0.36.374-v037b', '-vNNN with a letter kept');
  assert.equal(rcBase('0.36.37a-v037'), '0.36.37a', 'hotfix letter stays in the base');
  assert.equal(rcBase('v0.2.13-exp.20261118'), 'v0.2.13-exp.20261118', 'experimental tag kept');
  // regexCases asi version: match 'ts3native 0.36.350-v035rc1 2026-12-12 13:21:55' (reads 0.36.350-v035rc1), 'ts3native 0.36.37a\r\n',
  // 'ts3native 0.36.376-thirdfold1223t PC check'; non-match 'ts3native crash report 1', 'ts3native %s mod cost report', 'ts3native 0.36.1.2', 'ts3native 0.36.374-v037.1'
  const read = asiVersions;
  assert.deepEqual(read('ts3native 0.36.350-v035rc1 2026-12-12 13:21:55'), ['0.36.350-v035rc1'], 'asi version read with its suffix');
  assert.deepEqual(read('ts3native 0.36.37a\r\n'), ['0.36.37a'], 'asi hotfix version read');
  assert.deepEqual(read('ts3native 0.36.376-thirdfold1223t PC check'), ['0.36.376-thirdfold1223t'], 'asi lane version read');
  assert.deepEqual(read('ts3native crash report 1\0ts3native %s mod cost report\0ts3native 0.36.1.2 '), [], 'no version in other lines');
  assert.deepEqual(read('ts3native 0.36.374-v037.1 '), [], 'a version with more after its suffix is no version');
  assert.deepEqual(verifyZip(z('0.36.350-v035rc1'), '0.36.350-v035rc1', ini), ['[GC]', '[RouteAsync]'], 'tested release RC asi ok');
  assert.throws(() => verifyZip(z('0.36.338-rc1211b'), '0.36.350-v035rc1', ini), /asi version 0.36.338/, 'older RC asi refused for a release RC');
  assert.deepEqual(verifyZip(z('0.36.295'), '0.36.295-rc1119b', ini), ['[GC]', '[RouteAsync]'], 'CI base build of an RC tag ok');
  assert.deepEqual(verifyZip(z('0.36.295-rc1119b'), '0.36.295-rc1119b', ini), ['[GC]', '[RouteAsync]'], 'tested RC asi ok');
  assert.throws(() => verifyZip(z('0.36.294'), '0.36.295-rc1119b', ini), /asi version 0.36.294/, 'other base refused for an RC');
  assert.deepEqual(verifyZip(z('0.36.374-v037'), '0.36.374-v037', ini), ['[GC]', '[RouteAsync]'], 'tested release build asi ok');
  assert.deepEqual(verifyZip(z('0.36.374'), '0.36.374-v037', ini), ['[GC]', '[RouteAsync]'], 'CI base build of a release tag ok');
  assert.throws(() => verifyZip(z('0.36.373-v037'), '0.36.374-v037', ini), /asi version 0.36.373/, 'other number with -v037 refused');
  assert.throws(() => verifyZip(z('0.36.37a'), '0.36.37-v037', ini), /asi version 0.36.37a/, 'hotfix asi is not the base of a release build');
  assert.throws(() => verifyZip(z('0.36.374-rc1119b'), '0.36.374-v037', ini), /asi version 0.36.374-rc1119b/, 'another build of the same number refused');
  assert.throws(() => verifyZip(z('0.36.374-v036'), '0.36.374-v037', ini), /asi version 0.36.374-v036/, 'other release suffix refused');
  assert.deepEqual(verifyZip(z('0.36.40', Buffer.from(ini.toString('latin1').replace(/\r?\n/g, '\r\n'), 'latin1')), '0.36.40', ini), ['[GC]', '[RouteAsync]'], 'CRLF ini accepted');

  const tunables = Object.values(FEATURES).flatMap(f => f.tuning ?? []);
  const repoIni = readFileSync(join(ROOT, 'native/ts3native/ts3native.ini'), 'latin1'), repoTun = readFileSync(join(ROOT, 'tools/setup/build-fixes.ts'), 'latin1');
  const on = new Set(status(repoIni, repoTun).flatMap(id => FEATURES[id].tuning ?? []));
  const pkg = (shortcut: string, flip = '') => Buffer.from('DBPF' + SHORTCUTS.map(k => `<k${k}Shortcut value="${shortcut}" />`).join('') +
    tunables.map(t => `<${t} value="${on.has(t) !== (t === flip) ? 'True' : 'False'}" />`).join(''));
  assert.deepEqual(verifyPackage(pkg('True'), repoIni, repoTun), [], 'package ok');
  assert.match(readFileSync(import.meta.filename, 'utf8').replace(/\r/g, ''), /\n    bad\.push\(\.\.\.pinnedTuningOff\(parseTuning\(/, 'publish checks the pinned tuning of the package');
  assert.equal(verifyPackage(pkg('False'), repoIni, repoTun).length, 4, 'shortcuts off refused');
  assert.match(verifyPackage(pkg('True', tunables[0]), repoIni, repoTun).join(), new RegExp(tunables[0]), 'wrong tunable refused');

  // sync --dry-run end to end: private = a small temp repo, public = a local bare repo; nothing leaves this machine
  const tmp = mkdtempSync(join(tmpdir(), 'ts3-publish-check-'));
  try {
    const src = join(tmp, 'src'), bare = join(tmp, 'pub.git'), seed = join(tmp, 'seed');
    const g = (cwd: string, ...a: string[]) => run('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.com', '-c', 'core.autocrlf=false', ...a], cwd);
    run('git', ['init', '-q', '--bare', '-b', 'main', bare]);
    run('git', ['clone', '-q', bare, seed]);
    writeFileSync(join(seed, 'OLD.md'), 'removed by the sync\n');
    g(seed, 'add', '-A'); g(seed, 'commit', '-qm', 'seed'); g(seed, 'push', '-q', 'origin', 'HEAD:main');
    mkdirSync(join(src, 'tools'), { recursive: true }); mkdirSync(join(src, 'docs'));
    run('git', ['init', '-q', '-b', 'master', src]);
    copyFileSync(join(ROOT, 'tools/check-docs-code.ts'), join(src, 'tools/check-docs-code.ts'));
    mkdirSync(join(src, '.github/workflows'), { recursive: true }); // public CI node job: the dry run runs its node steps in the clone
    writeFileSync(join(src, '.github/workflows/build.yml'), 'jobs:\n  native:\n    steps:\n      - run: native\\build.cmd\n  node:\n    steps:\n      - name: ci\n        run: node tools/ci-ok.ts\n  release:\n    steps:\n      - run: |\n          gh x\n');
    writeFileSync(join(src, 'tools/ci-ok.ts'), "import { writeFileSync } from 'node:fs';\nwriteFileSync('ci-ran.txt', String(process.env.CI));\n");
    writeFileSync(join(src, 'docs/a.md'), `log in C:\\Users\\${user}\\Documents on ${pc}\n`);
    writeFileSync(join(src, 'bin.dat'), Buffer.from([1, 0, 2]));
    // strip lists: base (private, removes itself) with guard patterns, and an extra list; both must remove something
    const mail = 'x@priv' + '.example';
    mkdirSync(join(src, 'docs/extra'), { recursive: true }); writeFileSync(join(src, 'docs/private.md'), 'private\n'); writeFileSync(join(src, 'docs/extra/e.md'), 'extra\n');
    writeFileSync(join(src, 'tools/public-strip.json'), JSON.stringify({ remove: ['docs/private.md', 'tools/public-strip.json'], guard: { text: [['private mail', mail.replace('.', '\\.')]], paths: [['private handoff folder', '^docs/handoff/']] } }));
    g(src, 'add', '-A'); g(src, 'commit', '-qm', 'one');
    const head = () => run('git', ['--git-dir', bare, 'rev-parse', 'main']);
    const before = head();
    const o: Opts = { yes: false, repo: 'example/public', remote: bare, src, ref: 'master', branch: 'sync/test', message: 'Sync\n\nbody',
      authorName: 't', authorEmail: '1+t@users.noreply.github.com', ini: '', pkg: '', quiet: true, stripExtra: { remove: ['docs/extra'] }, stripMarker: join(tmp, 'strip-last.json') };
    const tmpRoot = join(tmp, 'tmproot'); mkdirSync(tmpRoot); o.tmpRoot = tmpRoot;
    const r = publish(o);
    assert.equal(readdirSync(tmpRoot).length, 1, 'dry run keeps exactly its clone dir for review');
    assert.equal(readFileSync(join(r.clone, 'docs/a.md'), 'utf8'), 'log in C:\\Users\\<user>\\Documents on <pc>\n', 'clone scrubbed');
    assert.ok(!existsSync(join(r.clone, 'OLD.md')), 'old tree removed');
    assert.equal(run('git', ['show', '-s', '--format=%an <%ae>|%s'], r.clone), 't <1+t@users.noreply.github.com>|Sync', 'commit author + summary');
    assert.equal(head(), before, 'dry run pushed nothing');
    assert.throws(() => publish({ ...o, authorEmail: 'me@example.com', tmpRoot: undefined }), /must be a GitHub noreply address/, 'a private author e-mail is refused');
    assert.equal(readFileSync(join(r.clone, 'ci-ran.txt'), 'utf8'), 'true', 'public CI node job ran in the clone with CI=true like GitHub Actions');
    assert.equal(run('git', ['--git-dir', bare, 'branch', '--list', 'sync/test']), '', 'no branch on the remote');
    const nm = publish({ ...o, branch: 'sync/test-nm', noMerge: true }); // dry run: stops after the PR step, nothing pushed
    assert.ok(nm.commit, '--no-merge still commits in the clone');
    for (const k of [r, nm]) rmSync(resolve(k.clone, '..'), { recursive: true, force: true }); assert.equal(readdirSync(tmpRoot).length, 0, 'review clones removed'); assert.equal(head(), before, '--no-merge dry run pushed nothing');
    { // a red public CI node step stops the dry run after the commit, before any push; the fix commit makes it pass again
      writeFileSync(join(src, 'tools/ci-ok.ts'), "console.log('FAIL ci fixture'); process.exit(1);\n"); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'red ci');
      assert.throws(() => publish({ ...o, branch: 'sync/red-ci' }), /FAIL ci fixture/, 'red CI node job stops the dry run');
      assert.equal(head(), before, 'red CI: nothing pushed');
      for (const d of readdirSync(tmpRoot)) rmSync(join(tmpRoot, d), { recursive: true, force: true });
      writeFileSync(join(src, 'tools/ci-ok.ts'), "import { writeFileSync } from 'node:fs';\nwriteFileSync('ci-ran.txt', 'x');\n"); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'green ci');
    }
    // --branch-only --yes against the local bare repo: one new branch, main untouched, no gh call but the login
    writeFileSync(join(src, 'README.md'), '# T\n'); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'readme');
    const ghCalls: string[] = [], bo: Opts = { ...o, yes: true, branchOnly: true, branch: 'preview/t', readmeNotice: 'PREVIEW\nsecond', gh: a => { ghCalls.push(a[0]!); if (a[0] !== 'api') throw new Error('gh ' + a.join(' ')); return 'example'; } };
    const br = publish(bo);
    assert.equal(run('git', ['--git-dir', bare, 'rev-parse', 'preview/t']), br.commit, '--branch-only pushed the branch');
    assert.equal(run('git', ['--git-dir', bare, 'show', 'preview/t:README.md']), '> PREVIEW\n> second\n\n# T', 'notice on top of README.md');
    assert.equal(head(), before, '--branch-only leaves main alone'); assert.deepEqual(ghCalls, ['api'], '--branch-only opens no PR');
    assert.throws(() => publish(bo), /already exists on the remote/, '--branch-only never updates a branch');
    { // --append: a child commit of the exact public tip, plain push; a wrong tip or a missing branch refuses
      assert.throws(() => publish({ ...bo, appendTip: 'deadbeef' }), /is at .*, not deadbeef/, '--append refuses another tip');
      assert.throws(() => publish({ ...bo, branch: 'preview/none', appendTip: br.commit }), /not on the remote/, '--append refuses a missing branch');
      const ap = publish({ ...bo, appendTip: br.commit, readmeNotice: 'PREVIEW 2' });
      assert.equal(run('git', ['--git-dir', bare, 'rev-parse', 'preview/t']), ap.commit, '--append moved the branch');
      assert.equal(run('git', ['--git-dir', bare, 'rev-parse', 'preview/t^']), br.commit, '--append commit is a child of the old tip');
      assert.equal(head(), before, '--append leaves main alone');
    }
    assert.throws(() => publish({ ...bo, branch: 'main' }), /not the default branch/, '--branch-only refuses main');
    assert.throws(() => refuseBranch('release/main', 'release/main'), /not the default branch/); refuseBranch('preview/x-1', 'main');
    // strip guards (2026-12-13)
    const noExtra: Opts = { ...bo, branch: 'preview/noextra', stripExtra: undefined }, heads = () => run('git', ['--git-dir', bare, 'branch', '--list']);
    const heads0 = heads();
    assert.throws(() => publish(noExtra), /no extra strip list/, 'real push without the extra list refused');
    assert.equal(heads(), heads0, 'nothing pushed without the extra list');
    { const lines: string[] = [], orig = console.log; console.log = (m: string) => { lines.push(String(m)); };
      try { publish({ ...o, branch: 'sync/dry-noextra', stripExtra: undefined, quiet: false }); } finally { console.log = orig; }
      assert.ok(lines.some(l => /WARNING: no extra strip list/.test(l)), 'dry run without the extra list warns loudly'); }
    rmSync(tmpRoot, { recursive: true, force: true }); mkdirSync(tmpRoot);
    // final check on the committed tree: private text, private folder, nothing pushed; the report never holds the matched text
    writeFileSync(join(src, 'docs/leak.md'), `mail ${mail}\n`); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'leak');
    assert.throws(() => publish({ ...bo, branch: 'preview/leak' }), (e: any) => /final check[\s\S]*docs\/leak.md: private mail/.test(e.message) && !e.message.includes(mail), 'private text stops the push, value not printed');
    g(src, 'rm', '-q', 'docs/leak.md'); mkdirSync(join(src, 'docs/handoff')); writeFileSync(join(src, 'docs/handoff/h.md'), 'h\n'); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'handoff');
    assert.throws(() => publish({ ...bo, branch: 'preview/handoff' }), /final check[\s\S]*docs\/handoff\/h.md: private handoff folder/, 'private folder stops the push');
    g(src, 'rm', '-rq', 'docs/handoff'); g(src, 'commit', '-qm', 'no handoff');
    assert.equal(heads(), heads0, 'no guard hit pushed anything');
    // strip count: the marker of the last real publish
    assert.equal(JSON.parse(readFileSync(join(tmp, 'strip-last.json'), 'utf8'))['example/public'].count, 3, 'count of the real publish recorded');
    { const src0 = join(tmp, 'src0'); mkdirSync(src0); run('git', ['init', '-q', '-b', 'master', src0]); writeFileSync(join(src0, 'a.md'), 'a\n'); g(src0, 'add', '-A'); g(src0, 'commit', '-qm', 'z');
      assert.throws(() => publish({ ...o, src: src0, branch: 'sync/zero', stripExtra: undefined, stripMarker: join(tmp, 'none.json') }), /strip removed 0 files:/, 'a strip of 0 files refused');
      const src1 = join(tmp, 'src1'); mkdirSync(join(src1, 'tools'), { recursive: true }); run('git', ['init', '-q', '-b', 'master', src1]); writeFileSync(join(src1, 'x.md'), 'x\n');
      writeFileSync(join(src1, 'tools/public-strip.json'), JSON.stringify({ remove: ['x.md', 'tools/public-strip.json'] })); g(src1, 'add', '-A'); g(src1, 'commit', '-qm', 'y');
      assert.throws(() => publish({ ...bo, src: src1, branch: 'preview/noguard', stripExtra: { remove: [] } }), /no guard\.text patterns/, 'a real push without guard patterns refused'); }
    writeStripMarker(join(tmp, 'low.json'), 'example/public', 10);
    assert.throws(() => publish({ ...o, branch: 'sync/low', stripMarker: join(tmp, 'low.json') }), /removed 3 files, the last publish removed 10/, 'far below the last count refused');
    publish({ ...o, branch: 'sync/low2', acceptLowStrip: true, stripMarker: join(tmp, 'low.json') }); rmSync(tmpRoot, { recursive: true, force: true }); mkdirSync(tmpRoot);
    assert.equal(stripCountVerdict(3, null).refuse, '', 'no earlier count: ok'); assert.match(stripCountVerdict(0, null).refuse, /removed 0 files:/);
    assert.equal(stripCountVerdict(5, { count: 10 }).refuse, '', '50% is the edge'); assert.match(stripCountVerdict(4, { count: 10 }).refuse, /under 50%/);
    assert.match(stripCountVerdict(7, { count: 10 }).warn, /removed 7 files/); assert.equal(stripCountVerdict(8, { count: 10 }).warn, '', '80% quiet');
    { // guardHits on bytes: text, secret, name, folder, public exemption, binary
      const gd = mergeGuard([{ guard: { text: [['k-text', 'sec' + 'ret-word']], paths: [['k-dir', '^priv/']] } }]), pubSet = new Set(['priv/old.md']);
      const hit = (path: string, data: string | Buffer) => guardHits([{ path, data: Buffer.from(data) }], gd, pubSet);
      assert.deepEqual(hit('a.md', 'a SEC' + 'RET-WORD b'), ['a.md: k-text'], 'text, case-insensitive');
      assert.deepEqual(hit('priv/new.md', 'x'), ['priv/new.md: k-dir'], 'private folder'); assert.deepEqual(hit('priv/old.md', 'x'), [], 'already public path stays');
      assert.deepEqual(hit('s.md', fake[2]!), ['s.md: AWS access key'], 'secret'); assert.deepEqual(hit('p.md', 'on ' + pc), ['p.md: personal name, machine or path'], 'machine name');
      assert.deepEqual(hit('b.bin', Buffer.concat([Buffer.from([0]), Buffer.from('sec' + 'ret-word')])), ['b.bin: k-text'], 'binary scanned too'); assert.deepEqual(hit('ok.md', 'fine'), []);
    }
    // a secret in the source stops the sync before the commit
    writeFileSync(join(src, 'docs/b.md'), `token ${fake[2]}\n`); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'two');
    assert.throws(() => publish({ ...o, branch: 'sync/test2' }), /possible secrets[\s\S]*docs\/b.md: AWS access key/, 'secret stops the sync');
    // a personal name in a binary file cannot be scrubbed: stop
    g(src, 'rm', '-q', 'docs/b.md'); writeFileSync(join(src, 'bin.dat'), Buffer.concat([Buffer.from([0]), Buffer.from(pc)])); g(src, 'add', '-A'); g(src, 'commit', '-qm', 'three');
    assert.throws(() => publish({ ...o, branch: 'sync/test3' }), /still found after scrub[\s\S]*bin.dat/, 'binary leftover stops the sync');
    assert.equal(head(), before, 'still nothing pushed');
    assert.equal(readdirSync(tmpRoot).length, 0, 'failed syncs (secret, binary leftover) leave no ts3-publish- dir behind');
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  { // --if-behind decision
    const m = { sha: 'a'.repeat(40), at: '2026-11-08T10:00:00Z' }, t = (min: number) => Date.parse(m.at) + min * 60000, b = 'b'.repeat(40);
    assert.equal(behindDecision(b, null, t(0), 60).go, true, 'no marker: sync');
    assert.equal(behindDecision(m.sha, m, t(500), 60).go, false, 'same sha: nothing to do');
    assert.match(behindDecision(m.sha, m, t(500), 60).reason, /already synced/);
    assert.equal(behindDecision(b, m, t(59), 60).go, false, 'behind but inside the gap');
    assert.match(behindDecision(b, m, t(59), 60).reason, /< 60 min/);
    assert.equal(behindDecision(b, m, t(60), 60).go, true, 'behind and gap reached');
    assert.equal(readMarker(join(tmpdir(), 'no-such-marker.json')), null);
  }
  console.log('publish-public self-check ok');
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  const { values: a, positionals: p } = parseArgs({ allowPositionals: true, options: {
    yes: { type: 'boolean' }, 'dry-run': { type: 'boolean' }, 'self-check': { type: 'boolean' },
    repo: { type: 'string', default: 'rodneypantonial/sims3-modernization' }, remote: { type: 'string' }, ref: { type: 'string', default: 'master' },
    branch: { type: 'string' }, message: { type: 'string' }, 'message-file': { type: 'string' },
    'if-behind': { type: 'boolean' }, 'no-merge': { type: 'boolean' }, 'branch-only': { type: 'boolean' }, 'strip-extra': { type: 'string' }, 'accept-low-strip': { type: 'boolean' }, 'readme-notice': { type: 'string' }, append: { type: 'string' }, 'min-gap-min': { type: 'string', default: '60' },
    'author-name': { type: 'string' }, 'author-email': { type: 'string' }, 'native-version': { type: 'string' },
    'prev-ini': { type: 'string' }, 'prev-package': { type: 'string' },
    ini: { type: 'string', default: join(ROOT, 'native/ts3native/out/ts3native.ini') }, package: { type: 'string', default: join(ROOT, 'build/ts3fixes.package') },
  } });
  try {
    if (a['self-check']) selfCheck();
    else if (p[0] === 'sync' || (p[0] === 'release' && p[1])) {
      if (a.yes && a['dry-run']) throw new Error('--yes and --dry-run together');
      if (a['if-behind'] && p[0] !== 'sync') throw new Error('--if-behind is for sync only');
      if (a['no-merge'] && (p[0] !== 'sync' || a['if-behind'])) throw new Error('--no-merge is for a manual sync only');
      if (a.append && !a['branch-only']) throw new Error('--append needs --branch-only');
      if (a['branch-only'] && (p[0] !== 'sync' || a['if-behind'] || a['no-merge'] || !a.branch)) throw new Error('--branch-only is for a manual sync and needs --branch <name>');
      const synced = a['if-behind'] || a.yes ? run('git', ['rev-parse', (a.ref ?? defaultBranch(ROOT))], ROOT) : ''; // read before the sync starts: a later commit is not marked synced
      if (a['if-behind']) {
        const d = behindDecision(synced, readMarker(), Date.now(), Number(a['min-gap-min']));
        console.log(`publish-public: ${d.go ? 'syncing' : 'skip'}: ${d.reason}`);
        if (!d.go) process.exit(0);
      }
      const message = a['message-file'] ? readFileSync(a['message-file'], 'utf8').trim() : a.message;
      if (!message) throw new Error('--message or --message-file is required (first line = commit summary and PR title)');
      const cfg = (k: string) => { try { return run('git', ['config', k], ROOT); } catch { return ''; } };
      const authorName = a['author-name'] ?? PUBLIC_AUTHOR.name, authorEmail = a['author-email'] ?? PUBLIC_AUTHOR.email;
      if (!authorName || !authorEmail) throw new Error('no author: pass --author-name/--author-email or set git config');
      const tag = p[0] === 'release' ? p[1] : undefined;
      // the extra strip list: --strip-extra, else the usual one of this checkout; an unreadable path stops here, a missing one stops a real push
      const usual = join(ROOT, 'tools/public-strip-preview.json'), extraFile = a['strip-extra'] ?? (existsSync(usual) ? usual : undefined);
      let stripExtra: Strip | undefined;
      if (extraFile) { try { stripExtra = JSON.parse(readFileSync(extraFile, 'utf8')); } catch (e: any) { throw new Error(`extra strip list ${extraFile} is not readable: ${e.message.split('\n')[0]}`); } console.log(`publish-public: extra strip list ${a['strip-extra'] ? extraFile : 'found by itself: ' + relative(ROOT, extraFile).replaceAll('\\', '/')}`); }
      const r = publish({ yes: !!a.yes, repo: a.repo!, remote: a.remote ?? `https://github.com/${a.repo}.git`, src: ROOT, ref: (a.ref ?? defaultBranch(ROOT)),
        branch: a.branch ?? (tag ? `release/${tag}` : `sync/${new Date().toISOString().slice(0, 16).replace(/[-:]/g, '').replace('T', '-')}`), message, authorName, authorEmail,
        tag, nativeVersion: a['native-version'], ini: a.ini!, pkg: a.package!, prevIni: a['prev-ini'], prevPkg: a['prev-package'], noMerge: !!a['no-merge'],
        branchOnly: !!a['branch-only'], stripExtra, acceptLowStrip: !!a['accept-low-strip'], readmeNotice: a['readme-notice'] ? readFileSync(a['readme-notice'], 'utf8') : undefined, appendTip: a.append });
      console.log(a.yes ? 'done' : `dry run done; the clone stays for review: ${r.clone}`);
      if (a.yes) {
        rmSync(resolve(r.clone, '..'), { recursive: true, force: true });
        if (!tag && !a['no-merge'] && !a['branch-only']) { mkdirSync(resolve(MARKER, '..'), { recursive: true }); writeFileSync(MARKER, JSON.stringify({ sha: synced, at: new Date().toISOString() }) + '\n'); }
      }
    } else {
      console.error('usage: node tools/publish-public.ts sync|release <vX.Y.Z> --message-file <f> [--native-version X.Y.Z] [--yes] | --self-check');
      process.exit(2);
    }
  } catch (e: any) {
    console.error(`publish-public: ${e.message}${e.stderr?.length ? `\n${e.stderr.toString().trim()}` : ''}`);
    process.exit(1);
  }
}
