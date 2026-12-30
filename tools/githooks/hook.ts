// Git hook checks, one script for all three hooks (installed as shims by tools/githooks/install.ts):
//   node tools/githooks/hook.ts commit-msg <message file>   gitmoji summary, body, last line "Assisted with AI", no tool trailers
//   node tools/githooks/hook.ts pre-commit                  staged paths and added lines: EA files, personal paths/emails/names, new non-TS scripts
//   node tools/githooks/hook.ts pre-push <remote> <url>     branch name, public remote refused, pr-preflight warning (stdin = git's ref lines)
//   node tools/githooks/hook.ts check-range <base> <head>   CI: commit-msg rules on every commit of base..head
//   node tools/githooks/hook.ts --self-check
// Rules: CONTRIBUTING.md "Commit hooks". Exit 1 = refused, message says what is missing. Local names/words to refuse
// (machine names, first name, private world names) are read from the gitignored private-words.txt in the main checkout; absent = skipped.
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { strict as assert } from 'node:assert';

const git = (args: string[], cwd?: string) => execFileSync('git', args, { cwd, windowsHide: true, encoding: 'utf8', maxBuffer: 1 << 28 }).trim();

// ---- commit-msg ----
const FORBIDDEN: [RegExp, string][] = [
  [/^co-authored-by:.*(claude|copilot|anthropic)/i, 'tool trailer (Co-Authored-By naming Claude/Copilot/anthropic)'],
  [/^claude-session:/i, 'Claude-Session: trailer'],
  [/generated with/i, '"Generated with" line'],
  [/claude\.ai\/code\/session/i, 'claude.ai session link'],
];
const DOC_ONLY = (p: string) => /^docs\//.test(p) || /\.md$/i.test(p);

/** Problems with a commit message; staged = paths the commit touches (null = unknown: body not required). */
export function checkMessage(raw: string, staged: string[] | null, branch = '', merge = false): string[] {
  const lines = raw.split(/\r?\n/).filter(l => !l.startsWith('#'));
  while (lines.length && !lines[lines.length - 1].trim()) lines.pop();
  const first = lines[0] ?? '';
  if (merge || /^(Merge |Revert "|fixup! |squash! )/.test(first)) return [];
  const p: string[] = [];
  // mutant: ["gitmoji not required", "if (!/^\\p{Extended_Pictographic}", "if (false && !/^\\p{Extended_Pictographic}"]
  // mutant: ["blank line 2 not required", "if (lines.length > 1 && lines[1].trim())", "if (false)"]
  // mutant: ["body not required", "&& !body.length)", "&& false)"]
  if (!/^\p{Extended_Pictographic}\uFE0F? \S/u.test(first)) p.push('line 1 must be "<gitmoji> <summary>" (one emoji, a space, the summary)');
  if (lines.length > 1 && lines[1].trim()) p.push('line 2 must be blank');
  if (lines[lines.length - 1]?.trim() !== 'Assisted with AI' || lines.length < 2) p.push('last line must be exactly "Assisted with AI"');
  for (const l of lines) for (const [re, what] of FORBIDDEN) if (re.test(l)) p.push(`remove: ${what} ("${l.slice(0, 50)}")`);
  const body = lines.slice(1, -1).filter(l => l.trim());
  if (staged && staged.some(f => !DOC_ONLY(f)) && !body.length) p.push('body required (what changed, why, how checked): this commit touches more than docs');
  const issue = /^[a-z]+\/(\d+)-/.exec(branch)?.[1];
  if (issue && !new RegExp(`(Closes|Refs) #${issue}\\b`).test(raw)) p.push(`branch names issue #${issue}: body needs "Closes #${issue}" or "Refs #${issue}"`);
  return p;
}

// ---- pre-commit ----
export const DENY_PATH = /^(game-copy|probe-out)\/|\.(package|exe|dll|dmp|sims3pack|sims3|nhd)$/i;
// personal path: a Users folder whose next part is not a placeholder
export const PERSONAL_PATH = new RegExp(('(?:[A-Za-z]:[\\\\/]+|/)(?:Users|home)[\\\\/]+(?!(?:Public|Default|All Users|Shared|runner|ubuntu|vsts|user|username|you|name|me|x)\\b)[^\\\\/\\s"\'`<>*$%{}\\[\\]()|:;,]+'), 'i');
const EMAIL = /\b[\w.+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}\b/g;
const EMAIL_OK = /(^|@)(users\.noreply\.github\.com|noreply\.github\.com|anthropic\.com|example\.(com|org|net)|localhost)$|^noreply@|\.(png|jpg|jpeg|gif|dll|exe|ts|js|cs|json|cpp|h|md|ini|xml|txt)$/i;

export function scanLine(line: string, words: RegExp | null): string[] {
  const hit: string[] = [];
  const m = PERSONAL_PATH.exec(line);
  if (m) hit.push(`personal path`);
  for (const e of line.match(EMAIL) ?? []) if (!EMAIL_OK.test(e)) hit.push(`email (${e.slice(0, 3)}...)`);
  if (words && words.test(line)) hit.push('private word from private-words.txt');
  return hit;
}

/** Parse `git diff --cached -U0` into [file, added line] pairs. */
export function addedLines(diff: string): [string, string][] {
  const out: [string, string][] = []; let file = '';
  for (const l of diff.split('\n')) {
    if (l.startsWith('+++ ')) file = l.slice(4).replace(/^b\//, '');
    else if (l.startsWith('+') && file !== '/dev/null') out.push([file, l.slice(1)]);
  }
  return out;
}

export function checkStaged(status: [string, string][], diff: string, firstLines: (f: string) => string, words: RegExp | null): string[] {
  const p: string[] = [];
  for (const [s, f] of status) {
    if (s === 'A' && DENY_PATH.test(f)) p.push(`${f}: game files, probe-out and packages never go in git`);
    if (s === 'A' && /\.(ps1|py|sh)$/.test(f) && !/Windows-only:|why not TypeScript:/i.test(firstLines(f))) p.push(`${f}: new .ps1/.py/.sh needs a first-lines comment "Windows-only: <why>" or "why not TypeScript: <why>"`);
  }
  const seen = new Set<string>();
  for (const [f, l] of addedLines(diff)) for (const h of scanLine(l, words)) { const k = `${f}: ${h}`; if (!seen.has(k)) { seen.add(k); p.push(k); } }
  return p;
}

// ---- pre-push ----
export function checkPush(remote: string, url: string, refs: string[], publish: boolean): string[] {
  const p: string[] = [];
  const pub = /rodneypantonial\/sims3-modernization(\.git)?\/?$/i.test(url) || remote === 'pub';
  if (pub && !publish) p.push('push to the public repo is refused (only tools/publish-public.ts publishes; it sets TS3_PUBLISH=1)');
  for (const r of refs) {
    const m = /^refs\/heads\/(.+)$/.exec(r); if (!m) continue;
    if (!/^(master|main)$/.test(m[1]) && !/^[a-z0-9][a-z0-9-]*\/[\w./-]+$/.test(m[1])) p.push(`branch "${m[1]}": name must be <prefix>/<kebab-summary> (feature/, bugfix/, docs/, ...) or master/main`);
  }
  return p;
}

// Compare with the pushed remote's master (the default origin/main is stale or absent). The private dev repo takes maintainer
// numbers, so contributor ranges are off there only; every other remote keeps them.
export function preflightArgs(remote: string, url: string, hasRef: (ref: string) => boolean): string[] {
  return ['--no-prs', '--no-checks', ...(hasRef(`refs/remotes/${remote}/master`) ? ['--base', `${remote}/master`] : []),
    ...(/rodneypantonial\/sims3-modernization-dev(\.git)?\/?$/i.test(url) ? ['--maintainer'] : [])];
}
/** What the push output says about a preflight run; null = it ran and found nothing. */
export function preflightNote(r: { error?: NodeJS.ErrnoException; status: number | null; stdout?: string; stderr?: string }, args: string[]): string | null {
  const out = (r.stdout || '').trim(), end = out.split('\n').pop() ?? '';
  if (!r.error && end.startsWith('needs review:')) // the report's last line: without it the run did not finish
    return r.status ? `pre-push: pr-preflight warns (push goes on):\n${out.length > 1500 ? `${out.slice(0, 1500)}\n  ...\n${end}` : out}` : null;
  const why = r.error?.code === 'ETIMEDOUT' ? `timed out after ${PREFLIGHT_MS / 1000} s` : r.error ? r.error.message
    : `crashed, exit ${r.status}: ${(r.stderr || '').split('\n').find(l => /Error|fatal/.test(l))?.slice(0, 200) ?? 'no report'}`;
  return ['pre-push: !!! PR-PREFLIGHT DID NOT RUN !!!', `  ${why}`,
    '  NOT checked: doc numbers, docs/51 sections, counter slots and versions, ts3native version strings, merge conflicts with the base, regexCases',
    `  The push goes on. Run by hand: node tools/pr-preflight.ts ${args.join(' ')}`].join('\n');
}
const PREFLIGHT_MS = 60_000;

// ---- plumbing ----
const mainCheckout = () => resolve(git(['rev-parse', '--path-format=absolute', '--git-common-dir']), '..');
function privateWords(): RegExp | null {
  try {
    const f = resolve(mainCheckout(), 'private-words.txt');
    if (!existsSync(f)) return null;
    const w = readFileSync(f, 'utf8').split(/\r?\n/).map(s => s.trim()).filter(s => s && !s.startsWith('#'));
    return w.length ? new RegExp(`(?:${w.map(s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|')})`, 'i') : null;
  } catch { return null; }
}
const fail = (hook: string, p: string[]) => { console.error(`${hook}: refused\n` + p.map(x => `  - ${x}`).join('\n')); process.exit(1); };

function main(argv: string[]) {
  const [hook, ...rest] = argv;
  if (hook === 'commit-msg') {
    const gd = git(['rev-parse', '--absolute-git-dir']);
    const staged = git(['diff', '--cached', '--name-only']).split('\n').filter(Boolean);
    const branch = (() => { try { return git(['symbolic-ref', '--short', 'HEAD']); } catch { return ''; } })();
    const p = checkMessage(readFileSync(rest[0], 'utf8'), staged.length ? staged : null, branch, existsSync(resolve(gd, 'MERGE_HEAD')));
    if (p.length) fail('commit-msg', [...p, 'format: "<gitmoji> <summary>", blank line, body, last line "Assisted with AI"']);
  } else if (hook === 'pre-commit') {
    const status = git(['diff', '--cached', '--name-status', '--diff-filter=ACMR']).split('\n').filter(Boolean).map(l => { const t = l.split('\t'); return [t[0][0], t[t.length - 1]] as [string, string]; });
    const first = (f: string) => { try { return execFileSync('git', ['show', `:${f}`], { encoding: 'utf8', windowsHide: true }).split('\n').slice(0, 5).join('\n'); } catch { return ''; } };
    const p = checkStaged(status, git(['diff', '--cached', '-U0', '--no-color', '--diff-filter=ACMR']), first, privateWords());
    if (p.length) fail('pre-commit', p);
  } else if (hook === 'pre-push') {
    const refs = readFileSync(0, 'utf8').split('\n').filter(Boolean).map(l => l.split(' ')[2]);
    const p = checkPush(rest[0] ?? '', rest[1] ?? '', refs, process.env.TS3_PUBLISH === '1');
    if (p.length) fail('pre-push', p);
    if (existsSync('tools/pr-preflight.ts')) { // warn only: a lane's counters are settled at the merge
      const args = preflightArgs(rest[0] ?? '', rest[1] ?? '', ref => spawnSync('git', ['rev-parse', '-q', '--verify', ref], { windowsHide: true }).status === 0);
      const note = preflightNote(spawnSync('node', ['tools/pr-preflight.ts', ...args], { encoding: 'utf8', windowsHide: true, maxBuffer: 1 << 26, timeout: PREFLIGHT_MS }), args); // selftest-pure-ok: child timeout only, not exercised by the self-check
      if (note) console.error(note);
    }
  } else if (hook === 'check-range') {
    const bad: string[] = [];
    for (const sha of git(['rev-list', '--no-merges', `${rest[0]}..${rest[1]}`]).split('\n').filter(Boolean)) {
      const files = git(['diff-tree', '--no-commit-id', '--name-only', '-r', sha]).split('\n').filter(Boolean);
      for (const x of checkMessage(git(['log', '-1', '--format=%B', sha]), files)) bad.push(`${sha.slice(0, 10)}: ${x}`);
    }
    if (bad.length) fail('commit-check', bad);
    console.log('commit-check: ok');
  } else { console.error('usage: hook.ts commit-msg <file> | pre-commit | pre-push <remote> <url> | check-range <base> <head> | --self-check'); process.exit(2); }
}

function selfCheck() {
  const msg = (s: string) => s.replace(/\\n/g, '\n');
  const code = ['tools/a.ts'], docs = ['docs/a.md', 'README.md'];
  const good = msg('🐛 fix it\\n\\nwhy and how\\n\\nAssisted with AI\\n');
  assert.deepEqual(checkMessage(good, code), [], 'good message');
  assert.ok(checkMessage('fix it\n\nbody\n\nAssisted with AI', code).some(x => /gitmoji/.test(x)), 'no emoji');
  assert.deepEqual(checkMessage('⚡️ perf\n\nb\n\nAssisted with AI', code), [], 'emoji with variation selector');
  assert.ok(checkMessage('🐛 a\n\nb', code).some(x => /last line/.test(x)), 'no footer');
  assert.ok(checkMessage('🐛 a\n\nb\n\nAssisted with AI\nClaude-Session: https://x', code).some(x => /Claude-Session/.test(x) || /last line/.test(x)), 'trailer');
  assert.ok(checkMessage('🐛 a\n\nb\n\nCo-Authored-By: Claude <n@anthropic.com>\n\nAssisted with AI', code).some(x => /Co-Authored-By/.test(x)), 'co-author');
  assert.ok(checkMessage('🐛 a\n\nb\n\nsee https://claude.ai/code/session_x\n\nAssisted with AI', code).some(x => /session link/.test(x)), 'session link');
  assert.ok(checkMessage('🐛 a\n\nb\n\nGenerated with tool\n\nAssisted with AI', code).some(x => /Generated/.test(x)), 'generated with');
  assert.ok(checkMessage('🐛 a\n\nAssisted with AI', code).some(x => /body required/.test(x)), 'code commit needs body');
  assert.deepEqual(checkMessage('📝 a\n\nAssisted with AI', docs), [], 'doc-only commit, no body');
  assert.ok(checkMessage('📝 a\nbody\n\nAssisted with AI', docs).some(x => /line 2/.test(x)), 'line 2 blank');
  assert.deepEqual(checkMessage('Merge branch x', code), [], 'merge exempt');
  assert.deepEqual(checkMessage('whatever', code, '', true), [], 'MERGE_HEAD exempt');
  assert.deepEqual(checkMessage('🐛 a\n\n# comment\nb\n\nAssisted with AI\n# c', code), [], 'comment lines dropped');
  assert.ok(checkMessage(good, code, 'feature/12-x').some(x => /#12/.test(x)), 'issue branch needs Closes');
  assert.deepEqual(checkMessage('🐛 a\n\nCloses #12\n\nAssisted with AI', code, 'feature/12-x'), [], 'Closes ok');
  // pre-commit scanner (patterns built so this file holds no personal-looking text)
  const u = 'C:\\' + 'Users\\';
  assert.ok(scanLine(`path ${u}bob\\x`, null).length, 'personal path');
  assert.ok(scanLine('see /home/' + 'bob/x', null).length, 'unix personal path');
  assert.equal(scanLine(`${u}<name>\\x ${u}Public\\y ${u}%USERNAME%\\z`, null).length, 0, 'placeholders ok');
  assert.ok(scanLine('mail ab' + 'c@real-host.org now', null).length, 'email');
  assert.equal(scanLine('a@users.noreply.github.com tool@1.2.3 x@y.dll noreply@anthropic.com', null).length, 0, 'email allow-list');
  assert.ok(scanLine('machine FOOBOX here', /foobox/i).length, 'private word');
  const diff = '+++ b/a.ts\n+let p = "' + u + 'bob\\\\x";\n+ok\n+++ /dev/null\n-gone\n';
  assert.deepEqual(addedLines(diff).map(x => x[1]), ['let p = "' + u + 'bob\\\\x";', 'ok'], 'added lines');
  const first = (f: string) => f === 'a.sh' ? '#!/bin/sh\n# why not TypeScript: needs sh\n' : '#!/bin/sh\n';
  const p = checkStaged([['A', 'game-copy/x.txt'], ['A', 'a.package'], ['M', 'b.package'], ['A', 'a.sh'], ['A', 'b.sh'], ['A', 'probe-out/q.json']], diff, first, null);
  assert.equal(p.filter(x => /never go in git/.test(x)).length, 3, 'deny paths (added only)');
  assert.ok(p.some(x => /^b\.sh/.test(x)) && !p.some(x => /^a\.sh/.test(x)), 'new script comment');
  assert.ok(p.some(x => /^a\.ts: personal path/.test(x)), 'scan reports file');
  // pre-push
  assert.ok(checkPush('pub', 'https://github.com/rodneypantonial/sims3-modernization.git', [], false).length, 'public refused');
  assert.equal(checkPush('dev', 'https://github.com/rodneypantonial/sims3-modernization-dev.git', ['refs/heads/feature/x-1'], false).length, 0, 'dev ok');
  assert.equal(checkPush('pub', 'https://github.com/rodneypantonial/sims3-modernization.git', [], true).length, 0, 'TS3_PUBLISH lets it through');
  assert.ok(checkPush('dev', 'u', ['refs/heads/Weird'], false).length, 'bad branch');
  assert.equal(checkPush('dev', 'u', ['refs/heads/master', 'refs/tags/v1'], false).length, 0, 'master and tags ok');
  // pre-push preflight
  const devUrl = 'https://github.com/rodneypantonial/sims3-modernization-dev.git', base = ['--no-prs', '--no-checks'];
  assert.deepEqual(preflightArgs('dev', devUrl, r => r === 'refs/remotes/dev/master'), [...base, '--base', 'dev/master', '--maintainer'], 'dev: its master, maintainer');
  assert.deepEqual(preflightArgs('pub', 'https://github.com/rodneypantonial/sims3-modernization.git', () => true), [...base, '--base', 'pub/master'], 'public: ranges stay on');
  assert.deepEqual(preflightArgs('origin', 'https://github.com/x/sims3-modernization.git', () => false), base, 'no <remote>/master: default base');
  const rep = 'pr-preflight: b vs dev/master: 1 problem\n  doc: x\nneeds review: 1 item (doc)\n';
  assert.equal(preflightNote({ status: 0, stdout: 'pr-preflight: ok\nneeds review: none\n' }, base), null, 'clean is quiet');
  assert.match(preflightNote({ status: 1, stdout: rep }, base)!, /warns \(push goes on\)[\s\S]*needs review: 1 item/, 'problems warn');
  assert.match(preflightNote({ status: 1, stdout: rep.replace('doc: x', 'x'.repeat(3000)) }, base)!, /\.\.\.\nneeds review: 1 item/, 'long report keeps its summary');
  assert.match(preflightNote({ status: null, error: Object.assign(new Error('t'), { code: 'ETIMEDOUT' }) }, base)!, /DID NOT RUN[\s\S]*timed out[\s\S]*NOT checked: doc numbers/, 'timeout is loud');
  assert.match(preflightNote({ status: 1, stdout: '', stderr: 'x\nError: boom\n  at y' }, base)!, /DID NOT RUN[\s\S]*crashed, exit 1: Error: boom/, 'crash is loud');
  console.log('githooks hook self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else main(process.argv.slice(2));
