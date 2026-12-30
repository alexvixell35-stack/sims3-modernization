// Mandatory disk cleanup (docs/283). Drive C: hit 0 bytes on 2026-11-17 (~120 bridge worktrees, agent worktrees, build
// intermediates, harness saves, dumps) and broke builds and game runs. Dry run unless --apply; every line also goes to
// probe-out/cleanup/<date>.log (main checkout).
//   node tools/harness/cleanup.ts [all|worktrees|builds|saves|backups|...] [--apply] [--harness-only] [--min-free-gb N] [--days 3] [--branch <b>] [--target <ref>]
//   node tools/harness/cleanup.ts gate [--auto-gb 60] [--min-free-gb 20]   free < auto: all --apply; still < min: exit 3 (REFUSED)
//   node tools/harness/cleanup.ts --self-check
// worktrees: agent worktrees of this repo (.claude/worktrees) and every worktree of the separate repos under game-copy
//   (Apex, GI, DXVK, remix: game-copy/*/.git, game-copy/*/*/.git; each repo's own git). Removed only when ALL hold: branch
//   merged into a target (this repo: master; others: feature/realtime-gi, main, master, origin/*; --target overrides) or its
//   PR is merged/closed (gh, GH_TOKEN=$PERSONAL_GITHUB_TOKEN); `git status` clean; no commit outside the remotes and targets;
//   probe-out of the worktree has no raw/result file (-hitches.jsonl ..., *.jsonl) missing from docs/PLAN.md tokens (not dropped);
//   path or name not in a running process's command line, a running chain script (probe-out/queue/*.sh), a queue json those
//   name, or job-running; not git-locked; no agent reservation (docs/data/registry-reservations.json) younger than 24 h and no
//   commit/checkout in the last 2 h (a fresh worktree looks merged: the 11-17 one-off sweep removed one). --branch <b> names
//   the worktree (agent-merge.cjs finish): skips the 24 h / 2 h guards, and any other blocker is exit 1 with the reason.
//   Removal is tools/worktree-clean.ts removeWorktree: game-copy link unlinked first (never followed), then git worktree remove; prune.
// builds: in every worktree (and main checkout) with no process naming it and no intermediate newer than 30 min, delete only
//   git-IGNORED rebuildable intermediates: dirs obj (beside a .csproj/.vcxproj/.sln), *.tlog, meson *.p (beside build.ninja),
//   files .obj .o .iobj .ipdb .pch .ilk .idb. Outputs (.asi .dll .exe .pdb .package) stay. Never follows links, never enters
//   a nested repo, game-copy or probe-out.
// saves: live Saves pruning (pruneSaves below, docs/283 §8): a save goes only when a backup-docs.ts backup holds it unchanged and
//   it is not baseline/story, not named in a queue json < 14 d, tools/harness/*.ts, repros.json, docs/*.md, docs/archive/**.md, PLAN.md, and not among
//   the newest 2 of its family; --harness-only (queue-end sweep, `all`, the gate) limits deletes to TEMP_SAVE names (ApexRunner-*,
//   Matrix-*, QuitCrash-*, QuitStop-*, Repro-<tag>-HHMM*). Apply refuses while the game or a job runs. Then probe-out dumps (dumps
//   rule below), *-frames dirs, probe-out/rewind-* dirs: older than --days, not referenced (as above).
// backups: rotation of backup-docs.ts backups and older backup sets (doBackups below, docs/283 §7).
// dumps: any .dmp under probe-out/dumps (any depth) and CrashDumps TS3W*/NvRemixBridge*: deleted once <name>-stacks.txt holds cdb stacks (marker line; extracted by
//   dump-stacks.ts first); no stacks and extraction fails: kept --days, then deleted. Kept: `keep` file in the folder, name in docs/ or the ledger.
//   Every delete logs its path relative to its dump dir + size; dry run unless --apply. Never through a junction/symlink, never outside these dirs.
// leftovers (docs/283 §6; in `all` and the queue.ts end sweep) = temp + probe (gamecopy only by name, Rodney 2026-11-23). Locked/AV-held files: skipped + counted.
//   temp: %TEMP% (TS3_TEMP) top-level entries whose prefix is in TEMP_CLEAN (frida-, ts3-publish-; creators scanned from
//     tools/ each run, creator listed) or TEMP_EXTRA (Frida), newest file > --temp-hours (2; was 2 days: ~456 ts3-publish- dirs a day piled up), no link inside, not named by a process.
//   probe: RAW_OUT files in probe-out/{profile,queue} > --probe-days (14), not of a running queue, name / job stem not a token in
//     docs/ (any depth), PLAN.md, README.md. Results (<queue>-<date>.jsonl), logs, json, reports, gifs, scripts never match.
//   gamecopy: cc-synth/<set> unused > --gc-days (14) and not named by a queue json/chain written < --gc-days; compat-mods/<mod>
//     once every compat-matrix.csv row for it is 'no overlap' or 'overlap' with a status. rewind-bridge-*, apex-*, fix-review-* (also in
//     leftovers): newest file > --gc-days (14) and the name is in no queue json (tools/harness/queues, probe-out/queue, any age), builds.json,
//     tools/*.ts source (queue.ts reads rewind-bridge-1119/install/fork.json) or running process; no nested repo, no link inside.
//   probe also: probe-out/mod-audit-* of the main checkout, same age + not-referenced rule.
//   outside (report only, in leftovers by count): boundless-atlas* and ba-* roots beside the repo, never deleted.
// worktrees also (2026-12-07): a branch whose commits are all on a remote with a clean tree counts as done once idle > --days (3; idle =
//   newest of HEAD commit time and the worktree's creation time); the newest --keep-newest (40) such worktrees stay regardless. Its probe-out is
//   archived (tar.gz, verified) to D:\Sims3-backup\worktree-probe-out\<name>.tar.gz, else probe-out/archive/worktree-probe-out/, instead of blocking.
//   The dry run reads `git status` of all worktrees in parallel (prefetchStatus).
// lane --branch <b> (agent-merge finish): game-copy/<builds.json name> copies of that lane. dropped --branch <b>: + its worktree
//   even unmerged (clean, branch ref must exist and is kept) + its raw probe-out outputs at any age.
// --min-free-gb N (not gate): do nothing while free >= N GB. Env: TS3_CLEANUP_AUTO_GB, TS3_CLEANUP_MIN_GB, TS3_USER.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { childEnv } from './gh-dev.ts';
import { appendFileSync, copyFileSync, existsSync, lstatSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync, statfsSync, statSync, symlinkSync, utimesSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir, userInfo } from 'node:os';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { CDB_MARK, extractStacks, hasStacks } from './dump-stacks.ts';
import { removeWorktree } from '../worktree-clean.ts';
import { classify, realProcs, type Proc } from './track.ts';
import { markRunning, runningIn } from '../selftest-lock.ts';
import { CONFIG as MERGE_DRIVER } from '../merge-driver.ts';
import { BASELINE_LIST, baselineGone } from './audit/input-exists.ts';
import { BASELINE_BACKUP, backup as backupDocs, backupRoots, collect as collectFiles, listBackups, type Entry } from './backup-docs.ts';
import { cleanGitEnv } from '../git-env.ts';

const win = process.platform === 'win32';
const H = 3600e3, GB = 1024 ** 3;
const low = (p: string) => p.replace(/\\/g, '/').toLowerCase();
const gb = (b: number) => `${(b / GB).toFixed(1)} GB`;
const git = (cwd: string, ...a: string[]) => execFileSync('git', a, { windowsHide: true, cwd, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], timeout: 300e3 }).trimEnd(); // never the start: porcelain columns
const gitOk = (cwd: string, ...a: string[]) => spawnSync('git', a, { windowsHide: true, cwd, stdio: 'ignore', timeout: 300e3 }).status === 0;
const mtime = (p: string) => { try { return lstatSync(p).mtimeMs; } catch { return 0; } };
const read = (f: string) => { try { return readFileSync(f, 'utf8'); } catch { return ''; } };
export const freeBytes = (p: string) => { const s = statfsSync(p); return s.bavail * s.bsize; };

// regexes (self-check has real match / non-match cases)
export const TEMP_SAVE = /^(ApexRunner-|Matrix-|QuitCrash-|QuitStop-|Repro-.*-\d{4}(?=[-.]|$))/;
export const GH_REPO = /github\.com[:/]([\w.-]+\/[\w.-]+?)(?:\.git)?\/?$/;
export const JSON_REF = /[\w.$/\\-]+\.json\b/g;
export const INTER_FILE = /\.(obj|o|iobj|ipdb|pch|ilk|idb)$/i;
export const refRe = (name: string) => new RegExp(`(^|[^\\w-])${name.toLowerCase().replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}([^\\w-]|$)`, 'm');

type Ctx = {
  main: string; apply: boolean; days: number; recentH: number; now: number; savesDir: string; log: (m: string) => void;
  procs: Proc[]; gh: (repo: string, branch: string) => string; target?: string;
  tempH: number; keepNewest?: number; archiveDir?: string; status?: Map<string, string>; newest?: Set<string>; ct?: Map<string, number>; probeDays: number; gcDays: number; tempDir?: string; rm?: (p: string) => void; harnessOnly?: boolean; backupRoots?: string[];
};
type Wt = { repo: string; path: string; head: string; branch: string; locked: string | null; ours: boolean };

function mainCheckout(): string {
  if (process.env.TS3_REPO) return resolve(process.env.TS3_REPO);
  return dirname(git(import.meta.dirname, 'rev-parse', '--path-format=absolute', '--git-common-dir'));
}
function procsNow(): Proc[] {
  let all: Proc[];
  if (win) all = realProcs();
  else {
    const out = execFileSync('ps', ['-eo', 'pid=,ppid=,comm=,args='], { windowsHide: true, encoding: 'utf8', timeout: 30e3 });
    all = out.split('\n').map(l => l.trim().match(/^(\d+)\s+(\d+)\s+(\S+)\s+(.*)$/)).filter(Boolean).map(m => ({ pid: +m![1], ppid: +m![2], name: basename(m![3]), cmd: m![4] }));
  }
  return notSelf(all, process.pid);
}
// Our own process and its callers (`agent-merge.cjs finish <branch>`, the shell that ran it) name the worktree in their
// command lines: they are not users of it (every finish was refused as "referenced by a running ... process"). Git Bash
// forks break the parent chain on Windows, so a command line that runs the cleaner itself counts as self too.
const CLEANER = /agent-merge\.cjs["']?\s+finish\s|cleanup\.ts["']?\s+(worktrees|all|builds|saves)\b/;
export function notSelf(all: Proc[], pid: number): Proc[] {
  const by = new Map(all.map(p => [p.pid, p])), self = new Set<number>();
  for (let p = by.get(pid); p && !self.has(p.pid); p = by.get(p.ppid)) self.add(p.pid);
  return all.filter(p => !self.has(p.pid) && !CLEANER.test(p.cmd));
}
function ghState(repo: string, branch: string): string {
  const r = spawnSync('gh', ['pr', 'list', '--repo', repo, '--head', branch, '--state', 'all', '--limit', '1', '--json', 'state', '--jq', '.[0].state // ""'], { windowsHide: true, env: childEnv(process.env), encoding: 'utf8', timeout: 60e3 });
  return r.status === 0 ? r.stdout.trim() : '';
}

// Lowercased, /-separated text of everything a running chain or queue may still use.
// every folder with queue jsons: a moved queue (archive/, lenovo/) keeps what it pins
// mutant: ["archived queue pins unprotected", "['', 'archive', 'lenovo'].map", "[''].map"]
const queueDirs = (main: string) => [...['', 'archive', 'lenovo'].map(s => join(main, 'tools', 'harness', 'queues', s)), join(main, 'probe-out', 'queue')];
export function references(main: string, procs: Proc[]): string {
  const c = classify(procs), qd = join(main, 'probe-out', 'queue'), texts = procs.map(p => p.cmd);
  // a chain.ts chain (chain-<name>.ts, no script file): its state chain-<name>.json names the worktrees of the queues it will run (12-05: an
  // end sweep removed six merged worktrees that waiting chain.ts queues needed)
  const scripts = c.chains.flatMap(ch => [read(join(qd, ch.script)), read(join(qd, ch.script.replace(/.ts$/, '.json')))]);
  const jsons = [...scripts, ...c.queues.map(q => q.cmd)].flatMap(t => t.match(JSON_REF) ?? []).map(j => basename(j.replace(/\\/g, '/')));
  for (const j of new Set(jsons)) texts.push(...queueDirs(main).map(d => read(join(d, j))));
  texts.push(...scripts, read(join(qd, 'job-running')));
  return low(texts.join('\n'));
}
const referenced = (refs: string, p: string) => refs.includes(low(p)) || refRe(basename(p)).test(refs);

function size(p: string): number {
  let st; try { st = lstatSync(p); } catch { return 0; }
  if (st.isSymbolicLink() || !st.isDirectory()) return st.isSymbolicLink() ? 0 : st.size;
  let n = 0; for (const e of readdirSync(p)) n += size(join(p, e)); return n;
}

function repos(main: string): string[] {
  const out = [main], gc = join(main, 'game-copy');
  const isRepo = (d: string) => { try { return statSync(join(d, '.git')).isDirectory() && !lstatSync(d).isSymbolicLink(); } catch { return false; } };
  const kids = (d: string) => { try { return readdirSync(d, { withFileTypes: true }).filter(e => e.isDirectory()).map(e => join(d, e.name)); } catch { return []; } };
  for (const a of kids(gc)) { if (isRepo(a)) out.push(a); else for (const b of kids(a)) if (isRepo(b)) out.push(b); }
  return out;
}
function worktrees(repo: string, ours: boolean): Wt[] {
  const root = low(join(repo, '.claude', 'worktrees')) + '/';
  return git(repo, 'worktree', 'list', '--porcelain').split(/\r?\n\r?\n/).slice(1).map(b => ({
    repo, path: resolve((b.match(/^worktree (.+)$/m) || [])[1] ?? ''), head: (b.match(/^HEAD (\w+)/m) || [])[1] ?? '',
    branch: (b.match(/^branch refs\/heads\/(.+)$/m) || [])[1] ?? '', locked: /^locked/m.test(b) ? ((b.match(/^locked ?(.*)$/m) || [])[1] || 'locked') : null, ours,
  })).filter(w => w.head && (!ours || low(w.path).startsWith(root)));
}

// A worktree's own (git-ignored) probe-out holds queue results and raw dumps that die with it (11-26: nonsim-split-1122 lost its
// ME-1 band dumps). It no longer blocks the removal (undigested files kept ~250 worktrees for weeks): it is archived first, verified.
export const archiveRoot = (main: string) => (win && existsSync('D:\\Sims3-backup') ? 'D:\\Sims3-backup\\worktree-probe-out' : join(main, 'probe-out', 'archive', 'worktree-probe-out'));
const tarBin = () => (win ? join(process.env.SystemRoot ?? 'C:\\Windows', 'System32', 'tar.exe') : 'tar'); // Git's GNU tar reads "D:" as a host
export function archiveProbe(wtPath: string, name: string, x: Ctx): string {
  let n = 0; try { n = readdirSync(join(wtPath, 'probe-out')).length; } catch { return ''; }
  if (!n) return '';
  const dir = x.archiveDir ?? archiveRoot(x.main); mkdirSync(dir, { recursive: true });
  let tgz = join(dir, `${name}.tar.gz`); if (existsSync(tgz)) tgz = join(dir, `${name}-${new Date(x.now).toISOString().replace(/\D/g, '').slice(0, 14)}.tar.gz`);
  const t = spawnSync(tarBin(), ['-czf', tgz, '-C', wtPath, 'probe-out'], { windowsHide: true, encoding: 'utf8', timeout: 1800e3 });
  const v = t.status === 0 ? spawnSync(tarBin(), ['-tzf', tgz], { windowsHide: true, encoding: 'utf8', timeout: 1800e3, maxBuffer: 1 << 30 }) : t;
  if (t.status !== 0 || v.status !== 0 || !existsSync(tgz)) { rmSync(tgz, { force: true }); return `probe-out archive failed (${(t.stderr || v.stderr || '').toString().trim().split('\n')[0]})`; }
  x.log(`archived probe-out of ${name} (${n} entries) to ${tgz}`); return '';
}
// git status as NUL entries, stdout untouched: a trim ate the leading space of " M path", the cut path matched nothing and the worktree read as clean.
const STATUS = ['status', '--porcelain', '-z', '--untracked-files=normal'];
const STATUS_ERR = /^(error:|fatal:|warning: could not )/m; // exit 0 with an unreadable folder: untracked files silently missing
function statusZ(p: string): string {
  const r = spawnSync('git', STATUS, { windowsHide: true, cwd: p, encoding: 'utf8', maxBuffer: 1 << 28, timeout: 300e3 });
  if (r.status !== 0 || STATUS_ERR.test(r.stderr)) throw new Error(`git status failed in ${p}: ${(r.stderr || String(r.error ?? r.status)).trim().split('\n')[0]}`);
  // mutant: ["status output trimmed at the start", "return r.stdout;", "return r.stdout.trim();"]
  return r.stdout;
}
// git status of many worktrees at once (a dry run over ~260 worktrees took minutes serially): one child, 8 parallel gits.
export function prefetchStatus(paths: string[]): Map<string, string> {
  const out = new Map<string, string>(); if (paths.length < 4) return out;
  const code = "const {execFile}=require('node:child_process');const ps=JSON.parse(require('fs').readFileSync(0,'utf8'));const o={};let i=0;"
    + `const nx=()=>{const p=ps[i++];if(!p)return Promise.resolve();return new Promise(r=>execFile('git',${JSON.stringify(STATUS)},{cwd:p,maxBuffer:1<<28,windowsHide:true,timeout:300e3},(e,s,se)=>{if(!e&&!${STATUS_ERR}.test(se))o[p]=String(s);r()})).then(nx)};`
    + "Promise.all(Array.from({length:8},nx)).then(()=>process.stdout.write(JSON.stringify(o)));";
  const r = spawnSync(process.execPath, ['-e', code], { windowsHide: true, input: JSON.stringify(paths), encoding: 'utf8', maxBuffer: 1 << 29, timeout: 1800e3 });
  try { for (const [k, v] of Object.entries(JSON.parse(r.stdout || '{}'))) out.set(k, String(v)); } catch { /* serial fallback in dirtyReal */ }
  return out;
}
// commit times of many heads in ONE git call (a per-worktree `git log` inside a sort comparator took minutes over ~280 worktrees)
export function commitTimes(repo: string, heads: string[]): Map<string, number> {
  const m = new Map<string, number>(); if (!heads.length) return m;
  try { for (const l of git(repo, 'log', '--no-walk=unsorted', '--format=%H %ct', ...heads).split(/\r?\n/)) { const [h, t] = l.split(' '); if (h && t) m.set(h, +t * 1000); } } catch { /* unknown: treated as just now */ }
  return m;
}
const idleSince = (w: { path: string; head: string }, ct: Map<string, number>): number => {
  let b = 0; try { b = statSync(w.path).birthtimeMs; } catch { /* unknown */ }
  return Math.max(ct.get(w.head) ?? Date.now(), b);
};

// Generated by every queue/agent run, never hand work: a merged branch must not stay forever because of them (docs/283).
const AUTOGEN = /^(docs\/ai-usage\.md|docs\/data\/change-ledger.*\.jsonl|docs\/data\/registry-reservations\.json)$/;
const SALVAGE = /^(docs\/data\/results\/.*\.md|tools\/harness\/queues\/.*\.json|native\/ts3native\/out-[^/]*\/.*)$/;
// Real uncommitted work: porcelain minus autogen files, CRLF-only noise and untracked result/queue files (salvaged to main before removal).
// porcelain: `git status --porcelain -z` output. Anything not understood counts as dirty; a git failure throws (the caller keeps the worktree).
export function dirtyReal(p: string, porcelain?: string): string {
  const t = (porcelain ?? statusZ(p)).split('\0'), out: string[] = [];
  if (t.pop() !== '') out.push('unparsable git status');
  for (let i = 0; i < t.length; i++) {
    const m = t[i].match(/^([ MTADRCU?!]{2}) (.+)$/s);
    if (!m) { out.push(`unparsable: ${t[i]}`); continue; }
    const [e, xy, f] = m;
    if (/[RC]/.test(xy)) i++; // -z: the old path is the next field
    if (xy === '??') { if (!SALVAGE.test(f)) out.push(e); continue; }
    if (/^( M|M |MM)$/.test(xy) && AUTOGEN.test(f)) continue;
    // only an unstaged edit can be CRLF noise; staged, added, deleted, renamed, unmerged is work
    if (xy === ' M' && gitOk(p, '--literal-pathspecs', 'diff', '--ignore-cr-at-eol', '--quiet', '--', f)) continue;
    out.push(e);
  }
  return out.join('\n');
}
// Copy untracked results/queues of a worktree about to go into the main checkout (never overwrite). '' = all preserved, else why it must stay.
function salvage(w: string, main: string, log: (m: string) => void): string {
  for (const f of git(w, 'ls-files', '-z', '--others', '--exclude-standard', 'docs/data/results', 'tools/harness/queues').split('\0').filter(Boolean)) {
    const to = join(main, f);
    try {
      // mutant: ["differing salvage target ignored", "if (!readFileSync(to).equals(readFileSync(join(w, f)))) return", "if (false) return"]
      if (existsSync(to)) { if (!readFileSync(to).equals(readFileSync(join(w, f)))) return `${f} differs from the main checkout's copy`; continue; }
      mkdirSync(dirname(to), { recursive: true }); copyFileSync(join(w, f), to); log(`salvaged ${f}`);
    } catch (e) { return `salvage of ${f} failed: ${(e as Error).message.split('\n')[0]}`; }
  }
  return '';
}
// Autogen files read as clean, so their uncommitted edits are saved as a patch before --force. '' = saved or nothing to save.
function saveDiff(w: string, name: string, x: Ctx): string {
  const r = spawnSync('git', ['diff', 'HEAD', '--binary'], { windowsHide: true, cwd: w, maxBuffer: 1 << 29, timeout: 300e3 });
  if (r.status !== 0) return 'git diff failed';
  if (!r.stdout.length) return '';
  try { const dir = x.archiveDir ?? archiveRoot(x.main); mkdirSync(dir, { recursive: true }); writeFileSync(join(dir, `${name}-${new Date(x.now).toISOString().replace(/\D/g, '').slice(0, 14)}.patch`), r.stdout); } catch (e) { return `diff save failed: ${(e as Error).message.split('\n')[0]}`; }
  return '';
}
// Why a worktree must stay ('' = removable).
function blocker(w: Wt, x: Ctx, refs: string, named: boolean, dropped = false): string {
  if (w.locked) return `git-locked (${w.locked}): git worktree unlock when the agent is done`;
  if (referenced(refs, w.path)) return 'referenced by a running chain / queue / process';
  // mutant: ["selftest marker ignored", "if (run) return `selftest running", "if (false) return `selftest running"]
  // a selftest whose cwd is the worktree is not in any command line: its marker (selftest-lock.ts markRunning) names it
  const run = runningIn(join(x.main, 'probe-out', 'selftest'), w.path); if (run) return `selftest running in it (${run})`;
  if (!named) {
    const user = userInfo().username, rs = (() => { try { return JSON.parse(read(join(x.main, 'docs', 'data', 'registry-reservations.json'))).reservations ?? []; } catch { return []; } })();
    const r = rs.find((r: any) => r.worktree && low(String(r.worktree).replace('<user>', user)) === low(w.path) && x.now - Date.parse(r.at) < 24 * H);
    if (r) return `agent reservation ${r.id} by ${r.by} (< 24 h)`;
    const gd = (read(join(w.path, '.git')).match(/^gitdir: (.+)$/m) || [])[1]?.trim();
    if (gd && x.now - Math.max(mtime(join(gd, 'logs', 'HEAD')), mtime(join(gd, 'HEAD'))) < x.recentH * H) return `commit/checkout < ${x.recentH} h ago (fresh worktrees look merged)`;
  }
  if (dirtyReal(w.path, x.status?.get(w.path))) return 'uncommitted changes';
  // dropped design: unmerged is fine, the branch ref keeps every commit (never deleted here)
  if (dropped) return w.branch && gitOk(w.repo, 'rev-parse', '-q', '--verify', `refs/heads/${w.branch}`) ? '' : 'detached HEAD: no branch keeps its commits';
  const cands = x.target ? [x.target] : w.ours ? ['master'] : ['feature/realtime-gi', 'main', 'master'].flatMap(b => [b, `origin/${b}`]);
  const targets = cands.filter(t => gitOk(w.repo, 'rev-parse', '-q', '--verify', `${t}^{commit}`));
  let done = targets.some(t => gitOk(w.repo, 'merge-base', '--is-ancestor', w.head, t)), how = 'merged';
  // pushed: every commit is on a remote branch (remote-tracking refs, fetch first for a fresh check), clean (above), idle > --days; the newest N stay
  if (!done && w.branch && +git(w.repo, 'rev-list', '--count', w.head, '--not', '--remotes') === 0) {
    const idle = (x.now - idleSince(w, x.ct ?? new Map())) / (24 * H);
    if (idle <= x.days) return `pushed to a remote, but idle ${idle.toFixed(1)} d <= ${x.days} d`;
    if (x.newest?.has(w.path)) return `among the newest ${x.keepNewest} worktrees (kept regardless)`;
    done = true; how = `pushed, idle ${idle.toFixed(1)} d`;
  }
  if (!done) { // a PR lookup cannot free a worktree whose commits are on no remote (checked below anyway): skip the ~1.5 s gh call per such worktree
    const a0 = +git(w.repo, 'rev-list', '--count', w.head, '--not', '--remotes', ...targets);
    if (a0) return `not merged into ${targets.join(' / ') || '(no target ref)'}; ${a0} commit(s) not on any remote or target (no PR lookup)`;
  }
  if (!done && w.branch) {
    const url = spawnSync('git', ['remote', 'get-url', 'origin'], { windowsHide: true, cwd: w.repo, encoding: 'utf8', timeout: 300e3 }).stdout ?? '';
    const repo = (url.trim().match(GH_REPO) || [])[1];
    const st = repo ? x.gh(repo, w.branch) : '';
    done = st === 'MERGED' || st === 'CLOSED'; how = `PR ${st.toLowerCase()}`;
  }
  if (!done) return `not merged into ${targets.join(' / ') || '(no target ref)'} and no merged/closed PR`;
  const ahead = +git(w.repo, 'rev-list', '--count', w.head, '--not', '--remotes', ...targets);
  if (ahead) return `${ahead} commit(s) not on any remote or target (${how})`;
  return '';
}

function doWorktrees(x: Ctx, branch?: string, dropped = false): number {
  const T0 = Date.now(), tr = (m: string) => { if (process.env.TS3_CLEANUP_TRACE) console.error(`trace +${Date.now() - T0} ms ${m}`); };
  const refs = references(x.main, x.procs); let freed = 0, bad = 0; tr('references');
  for (const repo of repos(x.main)) { tr(`repo ${repo}`);
    let wts: Wt[]; try { wts = worktrees(repo, repo === x.main); } catch (e) { x.log(`skip repo ${repo}: ${(e as Error).message.split('\n')[0]}`); continue; }
    if (branch) wts = wts.filter(w => w.branch === branch);
    const keepN = x.keepNewest ?? 40, ct = commitTimes(repo, wts.map(w => w.head)), at = new Map(wts.map(w => [w.path, idleSince(w, ct)] as const));
    const ranked = [...wts].sort((a, b) => at.get(b.path)! - at.get(a.path)!).slice(0, keepN);
    tr(`ranked ${wts.length}`); x = { ...x, ct, newest: new Set(ranked.map(w => w.path)), keepNewest: keepN, status: prefetchStatus(wts.filter(w => existsSync(w.path)).map(w => w.path)) }; tr('prefetched');
    for (const w of wts) {
      if (!existsSync(w.path)) { x.log(`${x.apply ? '' : 'would '}prune missing ${w.path}`); if (x.apply) git(repo, 'worktree', 'prune'); continue; }
      let why: string; try { why = blocker(w, x, refs, !!branch, dropped); } catch (e) { why = `check failed: ${(e as Error).message.split('\n')[0]}`; }
      if (why) { x.log(`keep ${w.path} [${w.branch || 'detached'}]: ${why}`); if (branch) bad++; continue; }
      const sz = size(w.path);
      if (!x.apply) { x.log(`would remove ${w.path} [${w.branch || 'detached'}] ${gb(sz)}`); freed += sz; continue; }
      const sv = salvage(w.path, x.main, x.log) || saveDiff(w.path, basename(w.path), x); if (sv) { x.log(`keep ${w.path}: ${sv}`); if (branch) bad++; continue; }
      const ar = archiveProbe(w.path, basename(w.path), x); if (ar) { x.log(`keep ${w.path}: ${ar}`); bad++; continue; }
      // read again, uncached: salvage, the archive and PR lookups take minutes and --force follows
      try { if (dirtyReal(w.path)) throw new Error('uncommitted changes since the first check'); } catch (e) { x.log(`keep ${w.path}: ${(e as Error).message.split('\n')[0]}`); bad++; continue; }
      const r = removeWorktree(repo, w, true);
      if (r === 'ok') { freed += sz; x.log(`removed ${w.path} ${gb(sz)}`); } else { x.log(`REFUSED ${w.path} (${r})`); bad++; if (r === 'stop') return 1; }
    }
    if (x.apply) try { git(repo, 'worktree', 'prune'); } catch { /* next run */ }
  }
  x.log(`worktrees: ${x.apply ? 'freed' : 'would free'} ${gb(freed)}${branch ? ` (branch ${branch})` : ''}`);
  return bad ? 1 : 0;
}

// Bytes and newest mtime under p (links not followed).
function walk(p: string): { s: number; m: number } {
  let st; try { st = lstatSync(p); } catch { return { s: 0, m: 0 }; }
  if (st.isSymbolicLink()) return { s: 0, m: 0 };
  if (!st.isDirectory()) return { s: st.size, m: st.mtimeMs };
  const r = { s: 0, m: 0 }; for (const e of readdirSync(p)) { const k = walk(join(p, e)); r.s += k.s; r.m = Math.max(r.m, k.m); } return r;
}
const isProjObj = (p: string) => basename(p).toLowerCase() === 'obj' && readdirSync(dirname(p)).some(f => /\.(csproj|vcxproj|sln)$/i.test(f));
// Rebuildable intermediates under an ignored path, not following links or entering nested repos.
function collect(p: string, out: string[], ninja = false): void {
  let st; try { st = lstatSync(p); } catch { return; }
  if (st.isSymbolicLink()) return;
  if (!st.isDirectory()) { if (INTER_FILE.test(p)) out.push(p); return; }
  const b = basename(p);
  if (isProjObj(p) || /\.tlog$/i.test(b) || (ninja && /\.p$/.test(b))) { out.push(p); return; }
  if (/^(\.git|node_modules)$/.test(b) || existsSync(join(p, '.git'))) return; // nested repo / worktree: its own entry
  const kids = readdirSync(p), nj = kids.includes('build.ninja');
  for (const k of kids) collect(join(p, k), out, nj);
}
function doBuilds(x: Ctx): number {
  const busy = low(x.procs.map(p => p.cmd).join('\n')); let freed = 0;
  for (const repo of repos(x.main)) {
    let paths: string[]; try { paths = [repo, ...worktrees(repo, repo === x.main).map(w => w.path)]; } catch { continue; }
    for (const wt of paths.filter(existsSync)) {
      if (busy.includes(low(wt) + '/') || busy.includes(low(wt) + '"') || busy.endsWith(low(wt))) { x.log(`builds: skip ${wt}: a process names it`); continue; }
      let ign: string[]; try { ign = git(wt, 'ls-files', '-o', '-i', '--exclude-standard', '--directory').split(/\r?\n/).filter(Boolean); } catch { continue; }
      const hits: string[] = [];
      for (const rel of ign) if (!/^(game-copy|probe-out)(\/|$)/i.test(rel) && !/(^|\/)\.claude\/worktrees/.test(rel)) {
        const p = join(wt, rel.replace(/\/$/, '')); collect(p, hits, existsSync(join(dirname(p), 'build.ninja')));
      }
      const w = hits.map(walk), n = w.reduce((a, k) => a + k.s, 0), m = Math.max(0, ...w.map(k => k.m));
      if (!n) continue;
      if (x.now - m < 0.5 * H) { x.log(`builds: skip ${wt}: intermediate written < 30 min ago (build running?)`); continue; }
      if (x.apply) for (const h of hits) rmSync(h, { recursive: true, force: true });
      if (n >= 10 * 1024 ** 2) x.log(`builds: ${x.apply ? 'stripped' : 'would strip'} ${gb(n)} in ${wt}`); // smaller: total only
      freed += n;
    }
  }
  x.log(`builds: ${x.apply ? 'freed' : 'would free'} ${gb(freed)}`);
  return 0;
}

// Dump rule (docs/283): a .dmp under probe-out/dumps (any depth) or %LOCALAPPDATA%\CrashDumps (TS3W*/NvRemixBridge*) goes as soon as
// <name>-stacks.txt is non-empty (all .txt stay). No stacks: extract first (dump-stacks.ts); still none: kept < --days, then deleted with a log line.
// Kept: a `keep` file in its folder, the dump's name in docs/ or the data ledger, a running process/chain naming it, written < 10 min ago.
function dumpFiles(dir: string, out: string[] = []): string[] {
  let es; try { es = readdirSync(dir, { withFileTypes: true }); } catch { return out; }
  for (const e of es) { const f = join(dir, e.name); if (e.isSymbolicLink()) continue; if (e.isDirectory()) dumpFiles(f, out); else if (/\.dmp$/i.test(e.name)) out.push(f); }
  return out;
}
// docs/archive (any depth): finished handoffs and old PLAN.md text moved out of docs/ and docs/handoff (docs/archive/README.md);
// what they name stays kept, as it did before the move.
// mutant: ["archive not read", "for (const e of es) { const p = join(d, e.name); if (e.isDirectory() && !e.isSymbolicLink()) walk(p);", "for (const e of es) { const p = join(d, e.name); if (false) walk(p);"]
export function archiveDocs(main: string): string[] {
  const out: string[] = [], walk = (d: string) => { let es; try { es = readdirSync(d, { withFileTypes: true }); } catch { return; }
    for (const e of es) { const p = join(d, e.name); if (e.isDirectory() && !e.isSymbolicLink()) walk(p); else if (e.isFile() && /\.md$/i.test(e.name)) out.push(p); } };
  walk(join(main, 'docs', 'archive')); return out;
}
// mutant: ["dumps: archive not read", "for (const f of archiveDocs(main)) t += readFileSync(f, 'utf8').toLowerCase();", ""]
export function docsText(main: string): string {
  let t = ''; const add = (d: string) => { try { for (const f of readdirSync(d)) if (/\.(md|json|jsonl)$/.test(f)) t += readFileSync(join(d, f), 'utf8').toLowerCase(); } catch { /* none */ } };
  add(join(main, 'docs')); add(join(main, 'docs', 'data')); add(join(main, 'docs', 'data', 'change-ledger'));
  for (const f of archiveDocs(main)) t += readFileSync(f, 'utf8').toLowerCase();
  return t;
}
// Worktree guard: a dump is touched only under one of the dump roots, with no junction/symlink from the root down to it
// (game-copy is a junction in worktrees; a link could point the delete at a real game or another checkout). Returns the root.
export function dumpRoot(p: string, roots: string[]): string | null {
  const f = resolve(p), r = roots.map(x => resolve(x)).find(x => low(f).startsWith(`${low(x).replace(/\/$/, '')}/`));
  if (!r) return null;
  for (let q = f; ; q = dirname(q)) { try { if (lstatSync(q).isSymbolicLink()) return null; } catch { return null; } if (low(q) === low(r) || dirname(q) === q) break; }
  return r;
}
export function doDumps(x: Ctx, refs: string, extra: string[] = []): number {
  const pr = join(x.main, 'probe-out'), po = join(pr, 'dumps'), cd = process.env.TS3_CRASHDUMPS ?? join(process.env.LOCALAPPDATA ?? join(homedir(), 'AppData', 'Local'), 'CrashDumps');
  const roots = [po, pr, cd], label = (r: string) => (r === po ? 'dumps' : r === pr ? 'probe-out' : 'CrashDumps');
  const dmps = [...dumpFiles(po), ...dumpFiles(cd).filter(f => /^(TS3W|NvRemixBridge)/i.test(basename(f))), ...extra]; let freed = 0, docs: string | null = null;
  for (const p of dmps) {
    const r = dumpRoot(p, roots);
    if (!r || !/\.dmp$/i.test(p)) { x.log(`skip ${p}: not a .dmp under probe-out/dumps, probe-out or CrashDumps, or behind a junction/symlink`); continue; }
    const s = size(p), name = basename(p).toLowerCase(), rel = `${label(r)}/${relative(r, p).replace(/\\/g, '/')}`;
    if (x.now - mtime(p) < 10 * 60e3 || referenced(refs, p)) continue;
    if (existsSync(join(dirname(p), 'keep'))) { x.log(`keep ${rel}: keep marker`); continue; }
    docs ??= docsText(x.main); if (docs.includes(name)) { x.log(`keep ${rel}: named in docs/ or the ledger`); continue; }
    let why = '';
    if (hasStacks(p)) why = 'stacks file exists';
    else if (x.apply && extractStacks(p)) why = 'stacks extracted';
    else if (!x.apply) { x.log(`would extract stacks of ${rel} ${(s / 2 ** 20).toFixed(1)} MB, then delete it`); continue; }
    else if (x.now - mtime(p) > x.days * 24 * H) why = `no stacks and extraction failed, > ${x.days} d`;
    else { x.log(`keep ${rel}: no stacks file yet, < ${x.days} d`); continue; }
    freed += s; x.log(`${x.apply ? 'deleted' : 'would delete'} ${rel} ${(s / 2 ** 20).toFixed(1)} MB (${why})`); if (x.apply) rmSync(p, { force: true });
  }
  return freed;
}
// Backup rotation (docs/283 §7). Per backup root (backup-docs.ts backupRoots: D:\Sims3-backup, ts3-save-backups): docs-* scoped
// newest 2, *-full newest 1; Documents/ts3-backup-gate-*: newest 1; game-copy/backups/*: newest 1. Baseline sets (BASELINE_BACKUP)
// and other names are never listed; a family always keeps >= 1, so the only backup never goes. Hard-linked files free less than listed.
export const SCOPED_BACKUP = /^docs-(?!.*-full$)/;
export function backupDrops(dir: string, re: RegExp, keep: number): string[] {
  let es: string[] = []; try { es = readdirSync(dir).filter(n => re.test(n) && !BASELINE_BACKUP.test(n) && statSync(join(dir, n)).isDirectory()); } catch { return []; }
  return es.sort((a, b) => mtime(join(dir, b)) - mtime(join(dir, a))).slice(Math.max(1, keep)).map(n => join(dir, n));
}
function doBackups(x: Ctx): number {
  const docs = dirname(dirname(dirname(x.savesDir)));
  const sets: [string, RegExp, number][] = [...(x.backupRoots ?? backupRoots(dirname(x.savesDir))).flatMap(r => [[r, SCOPED_BACKUP, 2], [r, /-full$/, 1]] as [string, RegExp, number][]),
    [docs, /^ts3-backup-gate-/, 1], [join(x.main, 'game-copy', 'backups'), /./, 1]];
  let freed = 0;
  for (const [dir, re, keep] of sets) for (const p of backupDrops(dir, re, keep)) {
    const r = scan(p); if (r.links) { x.log(`keep ${p}: contains a junction/symlink`); continue; }
    if (x.apply) try { rmSync(p, { recursive: true, force: true }); if (/-full$/.test(p)) rmSync(p.replace(/-full$/, '-robocopy.log'), { force: true }); } catch { x.log(`keep ${p}: locked`); continue; }
    freed += r.s; x.log(`backups: ${x.apply ? 'deleted' : 'would delete'} ${p} ${gb(r.s)} (older than the newest ${keep})`);
  }
  x.log(`backups: ${x.apply ? 'freed' : 'would free'} ${gb(freed)}`); return 0;
}

// Live Saves pruning (docs/283 §8). A save = X.sims3 + X.sims3.backup. Kept: Baseline-*/Story-* (queue.ts guards them), a name in a
// queue json < 14 d, tools/harness/*.ts, repros.json, docs/*.md, PLAN.md or a running chain/queue, the newest 2 of its family
// (saveFamily), every save no backup-docs backup holds byte-for-byte (same files, sizes, mtimes), and with harnessOnly (queue-end
// sweep, `all`) every name TEMP_SAVE does not match. Apply refuses while the game or a job runs (track.ts status game/job).
// harness names (TEMP_SAVE, ApexTest-*): one family per prefix (Repro, Matrix, ApexRunner, ...); other names: without trailing -N / -rN
export const saveFamily = (n: string) => TEMP_SAVE.exec(n)?.[1].replace(/-.*$/, '') ?? (/^ApexTest-/.test(n) ? 'ApexTest' : n.replace(/(-r?\d+)+$/, '') || n);
export function saveRefs(main: string, now: number): Set<string> {
  const ls = (d: string) => { try { return readdirSync(d); } catch { return []; } }, texts: string[] = [read(join(main, 'PLAN.md'))];
  for (const d of queueDirs(main)) for (const f of ls(d)) if (f.endsWith('.json') && now - mtime(join(d, f)) < 14 * 24 * H) texts.push(read(join(d, f)));
  for (const f of ls(join(main, 'tools', 'harness'))) if (f.endsWith('.ts') || f === 'repros.json') texts.push(read(join(main, 'tools', 'harness', f)));
  for (const f of ls(join(main, 'docs'))) if (f.endsWith('.md')) texts.push(read(join(main, 'docs', f)));
  // mutant: ["saves: archive not read", "for (const f of archiveDocs(main)) texts.push(read(f));", ""]
  for (const f of archiveDocs(main)) texts.push(read(f));
  const set = new Set<string>();
  for (const t of texts) for (const m of t.matchAll(/[A-Za-z0-9][\w.-]*/g)) set.add(m[0].toLowerCase().replace(/\.+$/, '').replace(/\.sims3(\.backup)?$/, ''));
  return set;
}
function pruneSaves(x: Ctx): number {
  const user = dirname(x.savesDir), c = classify(x.procs), job = read(join(x.main, 'probe-out', 'queue', 'job-running')).split(' ');
  const busy = c.game.length ? `${c.game[0].name} pid ${c.game[0].pid} runs` : job[0] && c.alive(Number(job[1])) ? `job ${job[0]} runs` : '';
  if (x.apply && busy) { x.log(`saves: REFUSED live Saves pruning: ${busy} (track.ts status)`); return 0; }
  const refs = saveRefs(x.main, x.now), live = references(x.main, x.procs);
  const held = (x.backupRoots ?? backupRoots(user)).flatMap(r => listBackups(r)).map(b => ({ dir: b.dir, s: new Set(b.m.files.map(e => e.join('\0'))) }));
  const units = new Map<string, { ents: string[]; files: Entry[] }>();
  for (const e of collectFiles(user, false)) {
    const m = e[0].match(/^Saves\/((.+?)\.sims3(\.backup)?)(\/|$)/i); if (!m) continue;
    const u = units.get(m[2]) ?? { ents: [], files: [] }; if (!u.ents.includes(m[1])) u.ents.push(m[1]); u.files.push(e); units.set(m[2], u);
  }
  const fams = new Map<string, string[]>();
  for (const n of units.keys()) fams.set(saveFamily(n), [...(fams.get(saveFamily(n)) ?? []), n]);
  const keep: Record<string, [number, number]> = {}, k = (why: string, b: number) => { const v = keep[why] ??= [0, 0]; v[0]++; v[1] += b; };
  let del = 0, delB = 0;
  for (const [fam, ns] of fams) {
    const at = (n: string) => Math.max(...units.get(n)!.ents.map(e => mtime(join(x.savesDir, e))));
    ns.sort((a, b) => at(b) - at(a)).forEach((n, i) => {
      const u = units.get(n)!, b = u.files.reduce((s, e) => s + e[1], 0);
      if (/^(baseline|story)-/i.test(n)) return k('baseline', b);
      if (refs.has(n.toLowerCase()) || referenced(live, n)) return k('referenced', b);
      if (i < 2) return k('newest 2 of family', b);
      if (x.harnessOnly && !TEMP_SAVE.test(n)) return k('not harness-generated', b);
      const h = held.find(hb => u.files.every(e => hb.s.has(e.join('\0'))));
      if (!h) return k('no backup holds it', b);
      del++; delB += b; x.log(`${x.apply ? 'deleted' : 'would delete'} Saves/${u.ents.sort((a, c) => a.length - c.length).join(' + ')} ${gb(b)} (family ${fam}, #${i + 1}; in ${h.dir})`);
      if (x.apply) for (const e of u.ents) rmSync(join(x.savesDir, e), { recursive: true, force: true });
    });
  }
  const kn = Object.values(keep).reduce((s, v) => s + v[0], 0), kb = Object.values(keep).reduce((s, v) => s + v[1], 0);
  x.log(`saves: live Saves keep ${kn} (${gb(kb)}: ${Object.entries(keep).map(([w, v]) => `${w} ${v[0]} ${gb(v[1])}`).join(', ')}); ${x.apply ? 'deleted' : 'would delete'} ${del} (${gb(delB)})${x.harnessOnly ? ' [harness families only]' : ''}${busy ? ` [${busy}: dry run only]` : ''}`);
  return delB;
}
function doSaves(x: Ctx): number {
  const refs = references(x.main, x.procs), old = (p: string) => x.now - mtime(p) > x.days * 24 * H; let freed = 0;
  const drop = (p: string, why: string) => { const s = size(p); freed += s; x.log(`${x.apply ? 'deleted' : 'would delete'} ${p} ${gb(s)} (${why})`); if (x.apply) rmSync(p, { recursive: true, force: true }); };
  const ls = (d: string) => { try { return readdirSync(d); } catch { return []; } };
  freed += pruneSaves(x);
  // probe-out artifacts
  const po = join(x.main, 'probe-out');
  freed += doDumps(x, refs, ls(po).filter(f => /\.dmp$/i.test(f)).map(f => join(po, f)));
  const cand = [...ls(po).filter(f => /^rewind-/.test(f)).map(f => join(po, f)),
    ...['queue', 'profile'].flatMap(d => ls(join(po, d)).filter(f => /-frames$/.test(f)).map(f => join(po, d, f)))];
  for (const p of cand) if (old(p) && !referenced(refs, p)) drop(p, `artifact > ${x.days} d`);
  x.log(`saves: ${x.apply ? 'freed' : 'would free'} ${gb(freed)}`);
  return 0;
}

// ---- leftovers: %TEMP%, probe-out raw outputs, game-copy experiment copies (docs/283 §6) ----
// Bytes, newest mtime and link count under p; unreadable parts count as 0 (Kaspersky / locked files).
function scan(p: string): { s: number; m: number; links: number } {
  let st; try { st = lstatSync(p); } catch { return { s: 0, m: 0, links: 0 }; }
  if (st.isSymbolicLink()) return { s: 0, m: 0, links: 1 };
  if (!st.isDirectory()) return { s: st.size, m: st.mtimeMs, links: 0 };
  const r = { s: 0, m: st.mtimeMs, links: 0 }; let es: string[] = []; try { es = readdirSync(p); } catch { /* locked */ }
  for (const e of es) { const k = scan(join(p, e)); r.s += k.s; r.m = Math.max(r.m, k.m); r.links += k.links; }
  return r;
}
// Delete; a locked or AV-held file (EPERM/EBUSY/EACCES) is skipped and counted, never fatal. Returns false when anything stayed.
type Rm = (p: string) => void;
const rmTree: Rm = p => rmSync(p, { recursive: true, force: true, maxRetries: 0 });
function tryRm(x: Ctx, p: string, held: { n: number }): boolean {
  try { (x.rm ?? rmTree)(p); return true; } catch (e) { if (/^(EPERM|EBUSY|EACCES|ENOTEMPTY)$/.test((e as any).code)) { held.n++; return false; } throw e; }
}

// %TEMP% prefixes our scripts create, read from the source (mkdtemp under tmpdir(), python tempfile prefix=, ps1 $env:TEMP).
export const TEMP_SRC = /(?:tmpdir\(\)|\$env:TEMP|process\.env\.TEMP\b[^,]{0,40}|gettempdir\(\))\s*,?\s*['"`]([A-Za-z][\w.]*-(?:[A-Za-z][\w.]*-)*)(?=['"`$])|mkdtemp\(\s*prefix\s*=\s*['"]([A-Za-z][\w.]*-(?:[A-Za-z][\w.]*-)*)(?=['"])/g;
// Made by tools we run, not by a literal in our source (creator in the value).
export const TEMP_EXTRA: Record<string, string> = {
  'frida-': 'Frida agent/helper dirs (tools/probe/*.py attach to TS3W; left when the game or probe dies)',
};
// Prefixes `temp` deletes (Rodney 2026-11-23: only these two; the source scan still names every creator for the log/docs)
export const TEMP_CLEAN = ['frida-', 'ts3-publish-'];
export function tempPrefixes(main: string): Map<string, string[]> {
  const out = new Map<string, string[]>(Object.entries(TEMP_EXTRA).map(([k, v]) => [k, [v]]));
  const walkSrc = (d: string) => { let es; try { es = readdirSync(d, { withFileTypes: true }); } catch { return; }
    for (const e of es) { const p = join(d, e.name);
      if (e.isDirectory() && !e.isSymbolicLink() && !/^(node_modules|\.git|bin|obj)$/.test(e.name)) walkSrc(p);
      else if (e.isFile() && /\.(ts|cjs|mjs|js|py|ps1)$/.test(e.name))
        for (const m of read(p).matchAll(TEMP_SRC)) { const k = (m[1] ?? m[2]).toLowerCase(); if (k.length < 4) continue; // 'x-' etc.: too generic
          const r = relative(main, p).replace(/\\/g, '/'); out.set(k, [...new Set([...(out.get(k) ?? []), r])]); } } };
  walkSrc(join(main, 'tools'));
  return out;
}
// Longest prefix that owns a %TEMP% entry name ('' = not ours). The rest must look like a mkdtemp/pid suffix.
export function tempOwner(name: string, prefixes: Iterable<string>): string {
  const n = name.toLowerCase(); let best = '';
  for (const k of prefixes) if (n.startsWith(k) && k.length > best.length && /^[\w.-]+$/.test(n.slice(k.length))) best = k;
  return best;
}
function doTemp(x: Ctx, refs: string): number {
  const dir = x.tempDir ?? process.env.TS3_TEMP ?? tmpdir(), all = tempPrefixes(x.main), pre = new Map([...all].filter(([k]) => TEMP_CLEAN.includes(k))), held = { n: 0 };
  const by = new Map<string, { n: number; s: number; kept: number; why: Set<string> }>(); let freed = 0;
  let es: string[] = []; try { es = readdirSync(dir); } catch { x.log(`temp: cannot list ${dir}`); return 0; }
  for (const e of es) {
    const k = tempOwner(e, pre.keys()); if (!k) continue;
    const p = join(dir, e), r = scan(p), row = by.get(k) ?? { n: 0, s: 0, kept: 0, why: new Set() }; by.set(k, row);
    const why = x.now - r.m < x.tempH * H ? `newer than ${x.tempH} h` : r.links ? 'contains a junction/symlink' : referenced(refs, p) ? 'named by a running process / chain' : '';
    if (why) { row.kept++; row.why.add(why); continue; }
    if (x.apply && !tryRm(x, p, held)) { row.kept++; row.why.add('locked (EPERM/EBUSY, AV?)'); continue; }
    row.n++; row.s += r.s; freed += r.s;
  }
  for (const [k, r] of [...by].sort((a, b) => b[1].s - a[1].s))
    x.log(`temp: ${x.apply ? 'deleted' : 'would delete'} ${r.n} x ${k}* ${gb(r.s)}${r.kept ? `, kept ${r.kept} (${[...r.why].join('; ')})` : ''} [${(pre.get(k) ?? []).join(', ')}]`);
  x.log(`temp: ${x.apply ? 'freed' : 'would free'} ${gb(freed)} in ${dir}${held.n ? `; ${held.n} locked entries skipped` : ''}`);
  return freed;
}

// Raw per-job data in probe-out/{profile,queue}; results (<queue>-<date>.jsonl), logs, reports, json, gifs, chain scripts stay.
export const RAW_OUT = /-(frames\.csv|hitches\.jsonl|seconds\.csv|freezes\.jsonl|simstack\.jsonl|activity\.jsonl|moved\.jsonl|shadow\.jsonl|autshadow\.jsonl|machine\.jsonl|samplers\.jsonl|probe\.log)$/i;
// Tokens of docs/, docs/data (any depth, results and crashes included), PLAN.md, README.md: a raw file whose name or job stem
// (name without the raw suffix) is a token is linked and stays. Tokens, not substring search: change-ledger/*.jsonl is ~50 MB a month.
export function docTokens(main: string): Set<string> {
  const t = new Set<string>();
  const add = (f: string) => { for (const m of read(f).toLowerCase().matchAll(/[a-z0-9][\w.-]{7,}/g)) t.add(m[0].replace(/[.-]+$/, '')); };
  const walkD = (d: string) => { let es; try { es = readdirSync(d, { withFileTypes: true }); } catch { return; }
    for (const e of es) { const p = join(d, e.name); if (e.isDirectory() && !e.isSymbolicLink()) walkD(p); else if (/\.(md|json|jsonl|csv|txt)$/i.test(e.name)) add(p); } };
  walkD(join(main, 'docs')); add(join(main, 'PLAN.md')); add(join(main, 'README.md'));
  return t;
}
export const rawStem = (f: string) => f.replace(RAW_OUT, '').toLowerCase();
// Queue names a running chain/queue/job-running uses: their outputs stay whatever their age.
const liveQueues = (refs: string) => [...new Set((refs.match(JSON_REF) ?? []).map(j => basename(j.replace(/\\/g, '/')).replace(/\.json$/i, '')))].filter(q => q.length >= 3);
// probe-out/mod-audit-* of the main checkout (docs/283 §6): same rule as the game-copy experiment copies.
function doModAudit(x: Ctx, refs: string): number {
  const po = join(x.main, 'probe-out'), ever = everRefs(x), held = { n: 0 }; let freed = 0, n = 0; let es: string[] = []; try { es = readdirSync(po); } catch { return 0; }
  for (const f of es) if (/^mod-audit-/i.test(f)) { const p = join(po, f); try { if (lstatSync(p).isSymbolicLink()) continue; } catch { continue; } n++; freed += dropUnused(x, p, ever, refs, held, 'mod audit output'); }
  x.log(`probe-out: mod-audit-* ${x.apply ? 'freed' : 'would free'} ${gb(freed)} (${n} entries)${held.n ? `, ${held.n} locked` : ''}`); return freed;
}
// boundless-atlas* and ba-* roots beside the main checkout (outside .claude): report only, never deleted (their own repos and worktrees).
export const OUTSIDE = /^(boundless-atlas|ba-)/i;
function doOutside(x: Ctx, sizes: boolean): number {
  const par = dirname(x.main); let es: string[] = []; try { es = readdirSync(par).filter(n => OUTSIDE.test(n) && lstatSync(join(par, n)).isDirectory()); } catch { /* none */ }
  let tot = 0; for (const n of es) { const s = sizes ? scan(join(par, n)).s : 0; tot += s; if (sizes) x.log(`outside: ${join(par, n)} ${gb(s)} (report only)`); }
  x.log(`outside: ${es.length} boundless-atlas*/ba-* roots in ${par}${sizes ? `, ${gb(tot)}` : ' (sizes: cleanup.ts outside)'}; report only, nothing deleted`); return 0;
}
function doProbe(x: Ctx, refs: string, lane?: RegExp): number {
  const docs = docTokens(x.main), live = liveQueues(refs), held = { n: 0 }; let freed = 0, n = 0, linked = 0, young = 0, running = 0;
  for (const d of ['profile', 'queue']) {
    const dir = join(x.main, 'probe-out', d); let es: string[] = []; try { es = readdirSync(dir); } catch { continue; }
    for (const f of es) {
      if (!RAW_OUT.test(f) || (lane && !lane.test(f.toLowerCase()))) continue;
      const p = join(dir, f), lf = f.toLowerCase();
      if (live.some(q => lf.startsWith(q.toLowerCase()))) { running++; continue; }
      if (!lane && x.now - mtime(p) < x.probeDays * 24 * H) { young++; continue; }
      if (docs.has(lf) || docs.has(rawStem(f))) { linked++; continue; }
      let st; try { st = lstatSync(p); } catch { continue; } if (!st.isFile()) continue;
      if (x.apply && !tryRm(x, p, held)) continue;
      n++; freed += st.size;
    }
  }
  x.log(`probe-out: ${x.apply ? 'deleted' : 'would delete'} ${n} raw files ${gb(freed)}${lane ? ` (lane ${lane.source})` : ` (> ${x.probeDays} d)`}; kept ${linked} linked from docs, ${young} younger, ${running} of a running queue${held.n ? `, ${held.n} locked` : ''}`);
  return freed;
}

// Queue jsons written in the last --gc-days (tools/harness/queues, probe-out/queue): a game-copy copy they name may still run.
function pendingRefs(x: Ctx): string {
  const t: string[] = [];
  for (const d of queueDirs(x.main)) {
    let es: string[] = []; try { es = readdirSync(d); } catch { continue; }
    for (const f of es) if (/\.(json|sh)$/.test(f) && x.now - mtime(join(d, f)) < x.gcDays * 24 * H) t.push(read(join(d, f)));
  }
  return low(t.join('\n'));
}
// compat-mods/<dir>: removable when every compat-matrix.csv row for it has a recorded verdict: 'no overlap', or 'overlap' with an in-game status.
export function compatDone(csv: string): Map<string, boolean> {
  const out = new Map<string, boolean>();
  for (const line of csv.split(/\r?\n/).slice(1)) {
    const c = [...`${line},`.matchAll(/(?:"((?:[^"]|"")*)"|([^,"]*)),/g)].map(m => (m[1] ?? m[2] ?? '').replace(/""/g, '"'));
    const dir = (c[1]?.match(/^compat-mods\/([^/]+)\//) || [])[1]; if (!dir) continue;
    const done = c[4] === 'no overlap' || (c[4] === 'overlap' && !!c[6]?.trim());
    out.set(dir, (out.get(dir) ?? true) && done);
  }
  return out;
}
// Names any queue json (any age), builds.json or our own tool source mentions: such a copy may still be rebuilt from or read (queue.ts reads
// rewind-bridge-1119/install/fork.json). Lowercased text; matched by refRe (whole name, '-' counts as part of a name).
// Kept as a list of texts (not one string: probe-out/queue holds files of 100+ MB; files over 16 MB are state dumps, not queues).
function everRefs(x: Ctx): string[] {
  const rd = (f: string) => { try { return statSync(f).size > 16e6 ? '' : read(f); } catch { return ''; } };
  const t: string[] = [rd(join(x.main, 'docs', 'data', 'builds.json'))];
  for (const d of queueDirs(x.main)) { let es: string[] = []; try { es = readdirSync(d); } catch { continue; } for (const f of es) if (/\.(json|sh)$/.test(f)) t.push(rd(join(d, f))); }
  for (const d of [join(x.main, 'tools'), join(x.main, 'tools', 'harness')]) { let es: string[] = []; try { es = readdirSync(d); } catch { continue; } for (const f of es) if (/\.(ts|cjs|mjs|js)$/.test(f)) t.push(rd(join(d, f))); }
  return t.map(low);
}
// Old and unreferenced: newest file under p older than gcDays, name not in everRefs or running refs, no nested repo, no link inside.
export const GC_AUTO = /^(rewind-bridge-|apex-|fix-review-)/;
function dropUnused(x: Ctx, p: string, ever: string[], refs: string, held: { n: number }, what: string): number {
  if (existsSync(join(p, '.git'))) { x.log(`keep ${p}: nested repo`); return 0; }
  const nm = basename(p), r = scan(p);
  if (x.now - r.m < x.gcDays * 24 * H) return 0;
  if (ever.some(t => refRe(nm).test(t)) || referenced(refs, p)) { x.log(`keep ${p}: named by a queue json, builds.json, tool source or running process`); return 0; }
  if (r.links) { x.log(`keep ${p}: contains a junction/symlink`); return 0; }
  if (x.apply && !tryRm(x, p, held)) { x.log(`keep ${p}: locked`); return 0; }
  x.log(`${x.apply ? 'deleted' : 'would delete'} ${p} ${gb(r.s)} (${what}, unused > ${x.gcDays} d)`); return r.s;
}
function doGameCopy(x: Ctx, refs: string, auto = false): number {
  const gc = join(x.main, 'game-copy'), pend = pendingRefs(x), held = { n: 0 }; let freed = 0;
  { const ever = everRefs(x); let n = 0;
    try { for (const e of readdirSync(gc, { withFileTypes: true })) if (e.isDirectory() && !e.isSymbolicLink() && GC_AUTO.test(e.name)) { n++; freed += dropUnused(x, join(gc, e.name), ever, refs, held, 'experiment copy'); } } catch { /* no game-copy */ }
    if (auto) { x.log(`game-copy: ${x.apply ? 'freed' : 'would free'} ${gb(freed)} (rewind-bridge-*, apex-*, fix-review-*: ${n} dirs)${held.n ? `; ${held.n} locked` : ''}`); return freed; } }
  const ls = (d: string) => { try { return readdirSync(d, { withFileTypes: true }).filter(e => e.isDirectory() && !e.isSymbolicLink()).map(e => e.name); } catch { return []; } };
  const drop = (p: string, why: string) => { const r = scan(p); if (r.links) { x.log(`keep ${p}: contains a junction/symlink`); return; }
    if (x.apply && !tryRm(x, p, held)) { x.log(`keep ${p}: locked`); return; } freed += r.s; x.log(`${x.apply ? 'deleted' : 'would delete'} ${p} ${gb(r.s)} (${why})`); };
  const busy = (p: string) => referenced(refs, p) || refRe(basename(p)).test(pend);
  // cc-synth sets: generated by cc-gen*.ts (rerun with the same --seed to rebuild)
  for (const s of ls(join(gc, 'cc-synth'))) { const p = join(gc, 'cc-synth', s);
    if (busy(p)) { x.log(`keep ${p}: named by a running or recent (< ${x.gcDays} d) queue`); continue; }
    if (x.now - scan(p).m < x.gcDays * 24 * H) continue;
    drop(p, `generated CC set, unused > ${x.gcDays} d`); }
  // compat-mods: MTS downloads whose matrix verdict is recorded
  const done = compatDone(read(join(x.main, 'docs', 'data', 'compat-matrix.csv')));
  let noVerdict = 0;
  for (const m of ls(join(gc, 'compat-mods'))) { const p = join(gc, 'compat-mods', m);
    if (done.get(m) !== true) { noVerdict++; continue; }
    if (busy(p)) { x.log(`keep ${p}: named by a running or recent queue`); continue; }
    drop(p, 'compat verdict recorded in docs/data/compat-matrix.csv'); }
  x.log(`game-copy: ${x.apply ? 'freed' : 'would free'} ${gb(freed)}; compat-mods kept ${noVerdict} without a recorded verdict${held.n ? `; ${held.n} locked` : ''}`);
  return freed;
}

// Lane outputs (agent-merge finish after merge: builds; `dropped`: + unmerged worktree + raw probe-out outputs, any age).
export const laneOf = (branch: string) => branch.replace(/^.*\//, '').replace(/^\d+-/, '').toLowerCase();
export const laneBuild = (lane: string) => new RegExp(`\\.${lane.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?:[a-z]|-[\\w-]+)?$`, 'i');
// lane tag as a whole word in a probe-out file name ('-' counts as a separator there)
export const laneFile = (lane: string) => new RegExp(`(^|[^a-z0-9])${lane.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}([^a-z0-9]|$)`, 'i');
function doLane(x: Ctx, refs: string, branch: string, dropped: boolean): number {
  const lane = laneOf(branch), re = laneBuild(lane), pend = pendingRefs(x), held = { n: 0 }; let freed = 0, rc = 0;
  let names: string[] = []; try { names = JSON.parse(read(join(x.main, 'docs', 'data', 'builds.json'))).builds.map((b: any) => String(b.name)); } catch { /* none */ }
  for (const nm of names.filter(n => re.test(n))) {
    const p = join(x.main, 'game-copy', nm); let st; try { st = lstatSync(p); } catch { continue; }
    if (st.isSymbolicLink()) { x.log(`keep ${p}: a link`); continue; }
    if (referenced(refs, p) || refRe(nm).test(pend)) { x.log(`keep ${p}: named by a running or recent (< ${x.gcDays} d) queue`); continue; }
    const s = scan(p).s; if (x.apply && !tryRm(x, p, held)) { x.log(`keep ${p}: locked`); continue; }
    freed += s; x.log(`${x.apply ? 'deleted' : 'would delete'} ${p} ${gb(s)} (lane build ${lane}; hash stays in builds.json)`);
  }
  if (dropped) { rc |= doWorktrees(x, branch, true); freed += doProbe(x, refs, laneFile(lane)); }
  x.log(`lane ${lane}: ${x.apply ? 'freed' : 'would free'} ${gb(freed)}${dropped ? ' (dropped)' : ''}`);
  return rc;
}

function ctxNow(apply: boolean, v: Record<string, any>): Ctx {
  const main = mainCheckout(), day = new Date().toISOString().slice(0, 10), dir = join(main, 'probe-out', 'cleanup');
  mkdirSync(dir, { recursive: true });
  const log = (m: string) => { const l = `${new Date().toISOString().slice(11, 19)} cleanup: ${m}`; console.log(l); try { appendFileSync(join(dir, `${day}.log`), l + '\n'); } catch { /* disk full: console only */ } };
  const user = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
  return { main, apply, days: Number(v.days ?? 3), recentH: 2, now: Date.now(), savesDir: join(user, 'Saves'), log, procs: procsNow(), gh: ghState, target: v.target,
    tempH: Number(v['temp-hours'] ?? 2), keepNewest: Number(v['keep-newest'] ?? 40), probeDays: Number(v['probe-days'] ?? 7), gcDays: Number(v['gc-days'] ?? 14), harnessOnly: !!v['harness-only'] };
}
export const MODES = ['all', 'worktrees', 'builds', 'saves', 'temp', 'probe', 'gamecopy', 'outside', 'backups', 'leftovers', 'lane', 'dropped', 'gate'];
function runAll(x: Ctx, what: string, branch?: string): number {
  let rc = 0;
  if (what === 'lane' || what === 'dropped') { if (!branch) { x.log(`${what} needs --branch <b>`); return 2; } return doLane(x, references(x.main, x.procs), branch, what === 'dropped'); }
  if (what === 'all' || what === 'worktrees') rc |= doWorktrees(x, branch);
  if (branch) return rc;
  if (what === 'all' || what === 'builds') rc |= doBuilds(x);
  if (what === 'all' || what === 'saves') rc |= doSaves(what === 'all' ? { ...x, harnessOnly: true } : x);
  if (what === 'all' || what === 'backups') rc |= doBackups(x);
  const left = what === 'all' || what === 'leftovers', refs = left || ['temp', 'probe', 'gamecopy'].includes(what) ? references(x.main, x.procs) : '';
  if (left || what === 'temp') doTemp(x, refs);
  if (left || what === 'probe') { doProbe(x, refs); doModAudit(x, refs); }
  if (left) doGameCopy(x, refs, true);
  if (what === 'gamecopy') doGameCopy(x, refs);
  if (left) doOutside(x, false);
  if (what === 'outside') doOutside(x, true);
  return rc;
}

// Free-space gate for queue.ts / apex-run.ts / night-run.ts: runs this script as a child (own PID, timeout 30 min).
export function diskGate(): { ok: boolean; line: string } {
  const r = spawnSync(process.execPath, [join(import.meta.dirname, 'cleanup.ts'), 'gate'], { windowsHide: true, encoding: 'utf8', timeout: 1800e3 });
  const out = `${r.stdout ?? ''}${r.stderr ?? ''}`.trim().split(/\r?\n/).filter(l => / gate|REFUSED/.test(l)).pop() ?? `cleanup gate exit ${r.status}`;
  return { ok: r.status === 0, line: out };
}
export function sweepSaves(): string {
  const r = spawnSync(process.execPath, [join(import.meta.dirname, 'cleanup.ts'), 'saves', '--apply', '--harness-only'], { windowsHide: true, encoding: 'utf8', timeout: 600e3 });
  const sl = `${r.stdout ?? ''}`.trim().split(/\r?\n/), last = [sl.filter(l => /saves: (live Saves|REFUSED)/.test(l)).pop(), sl.pop()].filter(Boolean).map(l => l!.replace(/^.*?cleanup: /, '')).join('; ') || `cleanup saves exit ${r.status}`;
  // backup-docs.ts rotation (docs/283 §7): queue start made a new backup
  const b = spawnSync(process.execPath, [join(import.meta.dirname, 'cleanup.ts'), 'backups', '--apply'], { windowsHide: true, encoding: 'utf8', timeout: 1800e3 });
  const bl = `${b.stdout ?? ''}`.trim().split(/\r?\n/).filter(l => /backups: .*fre/.test(l)).pop()?.replace(/^.*?cleanup: /, '') ?? `backups exit ${b.status}`;
  // merged worktrees whose agent-merge finish was blocked by a running chain never got a retry, and the gate sweep only runs below 30 GB free
  const w = spawnSync(process.execPath, [join(import.meta.dirname, 'cleanup.ts'), 'worktrees', '--apply'], { windowsHide: true, encoding: 'utf8', timeout: 1800e3 });
  // %TEMP%, raw probe-out outputs, game-copy experiment copies (docs/283 §6); own child: the first %TEMP% pass walks ~165 GB
  const o = spawnSync(process.execPath, [join(import.meta.dirname, 'cleanup.ts'), 'leftovers', '--apply'], { windowsHide: true, encoding: 'utf8', timeout: 3600e3 });
  const ol = `${o.stdout ?? ''}`.trim().split(/\r?\n/).filter(l => /cleanup: (temp|probe-out|game-copy): .*fre/.test(l)).map(l => l.replace(/^.*?cleanup: /, '')).join('; ') || `leftovers exit ${o.status}`;
  return `${last}; ${bl}; ${`${w.stdout ?? ''}`.trim().split(/\r?\n/).filter(l => /worktrees: /.test(l)).pop() ?? `worktrees exit ${w.status}`}; ${ol}`;
}

function selfCheck(): number {
  cleanGitEnv();
  process.env.TS3_CRASHDUMPS = join(tmpdir(), 'ts3-cleanup-no-crashdumps'); // fixtures never touch the real CrashDumps
  const d = realpathSync.native(mkdtempSync(join(tmpdir(), 'ts3-cleanup-check-'))), main = join(d, 'repo'), tgt = join(d, 'real-game-copy');
  const g = (cwd: string, ...a: string[]) => git(cwd, '-c', 'user.name=t', '-c', 'user.email=t@example.invalid', '-c', 'core.autocrlf=false', ...a);
  const lines: string[] = [];
  const ctx = (o: Partial<Ctx> = {}): Ctx => ({ main, apply: true, days: 3, recentH: 0, now: Date.now(), savesDir: join(d, 'Saves'), log: m => lines.push(m), procs: [], gh: () => '', tempH: 2, keepNewest: 0, archiveDir: join(d, 'archive'), probeDays: 14, gcDays: 14, ...o });
  const old = (p: string) => { const t = new Date(Date.now() - 10 * 24 * H); utimesSync(p, t, t); };
  try {
    // backups: newest N of a family stay, baselines and other names are never listed
    { const bd = join(d, 'bk'); for (const [n, ago] of [['a-full', 3], ['b-full', 2], ['c-full', 1], ['spring-baseline', 9]] as const) { mkdirSync(join(bd, n), { recursive: true }); const t = new Date(Date.now() - ago * 24 * H); utimesSync(join(bd, n), t, t); }
      assert.deepEqual(backupDrops(bd, /-full$/, 2).map(p => basename(p)), ['a-full'], 'backups: only the oldest -full goes, newest 2 stay'); }
    // docs/archive (any depth) counts like docs/: saves and dumps a moved handoff names stay kept
    { const am = join(d, 'arch'), ad = join(am, 'docs', 'archive', 'handoff'); mkdirSync(ad, { recursive: true });
      writeFileSync(join(ad, 'lane-1201.md'), 'kept: Repro-Arch-1201-3.sims3 and dumps/TS3W-arch.dmp');
      mkdirSync(join(am, 'docs', 'archive', 'empty'), { recursive: true }); writeFileSync(join(am, 'docs', 'archive', 'notes.txt'), 'Repro-Txt-1.sims3');
      assert.deepEqual(archiveDocs(am).map(f => basename(f)), ['lane-1201.md'], 'archiveDocs: .md files at any depth only');
      assert.ok(saveRefs(am, Date.now()).has('repro-arch-1201-3'), 'saveRefs: a save named in docs/archive/handoff is kept');
      assert.ok(!saveRefs(am, Date.now()).has('repro-txt-1'), 'saveRefs: only .md files in the archive count');
      assert.ok(docsText(am).includes('ts3w-arch.dmp'), 'docsText: a dump named in docs/archive is kept');
      assert.deepEqual(archiveDocs(join(d, 'no-such-repo')), [], 'archiveDocs: no archive folder = nothing'); }
    // dirtyReal: autogen files and CRLF-only noise are not work, a real edit is
    { const r = join(d, 'dr'); mkdirSync(join(r, 'docs'), { recursive: true }); g(r, 'init', '-q'); writeFileSync(join(r, 'docs', 'ai-usage.md'), 'a\n'); writeFileSync(join(r, 'x.cs'), 'l1\nl2\n'); g(r, 'add', '.'); g(r, 'commit', '-qm', 'i');
      writeFileSync(join(r, 'docs', 'ai-usage.md'), 'b\n'); writeFileSync(join(r, 'x.cs'), 'l1\r\nl2\r\n');
      assert.equal(dirtyReal(r), '', 'dirtyReal: ai-usage + CRLF noise ignored'); writeFileSync(join(r, 'x.cs'), 'l1\nCHANGED\n'); assert.ok(dirtyReal(r), 'dirtyReal: real edit counts'); }
    // dirtyReal: every status shape on a fresh repo; a lone " M" is the first line (the trim bug)
    { const r = join(d, 'st'); mkdirSync(join(r, 'a dir'), { recursive: true }); g(r, 'init', '-q'); g(r, 'config', 'core.autocrlf', 'false');
      const f = join(r, 'a dir', 'x y.cs'); writeFileSync(f, 'one\n'); writeFileSync(join(r, 'z.cs'), 'zed\n'); g(r, 'add', '.'); g(r, 'commit', '-qm', 'i');
      const is = (want: string, msg: string) => { assert.equal(dirtyReal(r), want, msg); g(r, 'reset', '-q', '--hard'); };
      is('', 'clean repo');
      assert.match('warning: could not open directory', STATUS_ERR); assert.doesNotMatch('warning: in the working copy of x, LF will be replaced', STATUS_ERR);
      writeFileSync(f, 'two\n'); is(' M a dir/x y.cs', 'lone unstaged edit, path with spaces');
      writeFileSync(f, 'two\n'); g(r, 'add', '.'); is('M  a dir/x y.cs', 'staged edit');
      g(r, 'mv', 'z.cs', 'w w.cs'); is('R  w w.cs', 'rename');
      rmSync(f); is(' D a dir/x y.cs', 'deleted file');
      g(r, 'rm', '-q', 'z.cs'); is('D  z.cs', 'staged delete');
      writeFileSync(join(r, 'new.cs'), 'n'); assert.equal(dirtyReal(r), '?? new.cs', 'untracked'); g(r, 'add', '.'); assert.equal(dirtyReal(r), 'A  new.cs', 'staged add'); g(r, 'reset', '-q', '--hard');
      assert.ok(dirtyReal(r, ' M z.cs'), 'no closing NUL: dirty'); assert.ok(dirtyReal(r, 'M z.cs\0'), 'bad columns: dirty');
      const bare = join(d, 'not-a-repo'); mkdirSync(bare); writeFileSync(join(bare, '.git'), 'gitdir: nowhere\n');
      assert.throws(() => dirtyReal(bare), /git status failed/, 'git failure never reads clean'); }
    // regexes on real names / lines
    for (const s of ['Repro-stove-wall-player-1107-0930-stove-wall-player-r2-1', 'Repro-jit-verify-1115-2210', 'Matrix-NewDowntownWorld-ow-1', 'QuitCrash-0412', 'QuitStop-sv-2', 'ApexRunner-town'])
      assert.ok(TEMP_SAVE.test(s), `temp save ${s}`);
    for (const s of ['Baseline-BP-Spring', 'Repro-family-v021', 'ApexTest-Town', 'Story-BP-s1', 'Validation-SV-fixes']) assert.ok(!TEMP_SAVE.test(s), `not temp ${s}`);
    assert.equal(('https://github.com/loinyx/Sims3-ApexRadiance.git'.match(GH_REPO) || [])[1], 'loinyx/Sims3-ApexRadiance');
    { // finish's own caller chain is not a user of the worktree; a sibling chain is
      const ps: Proc[] = [{ pid: 1, ppid: 0, name: 'bash.exe', cmd: 'bash' }, { pid: 2, ppid: 1, name: 'node.exe', cmd: 'node tools/agent-merge.cjs finish bugfix/x-1117' },
        { pid: 3, ppid: 2, name: 'node.exe', cmd: 'node cleanup.ts worktrees --branch bugfix/x-1117' }, { pid: 4, ppid: 0, name: 'bash.exe', cmd: 'bash probe-out/queue/chain-x.sh' },
        { pid: 5, ppid: 9, name: 'bash.exe', cmd: 'bash.exe -c "cd /c/r && node tools/agent-merge.cjs finish bugfix/x-1117"' }];
      assert.deepEqual(notSelf(ps, 3).map(p => p.pid), [4], 'own process + ancestors dropped, others kept');
    }
    assert.equal(('git@github.com:rodneypantonial/dxvk-remix.git'.match(GH_REPO) || [])[1], 'rodneypantonial/dxvk-remix');
    assert.equal('https://gitlab.com/a/b.git'.match(GH_REPO), null);
    assert.deepEqual('node tools/harness/queue.ts $QD/gc-idle-gate-correct-1117-master-1117b.json --only bp'.match(JSON_REF), ['$QD/gc-idle-gate-correct-1117-master-1117b.json']);
    assert.ok(refRe('apex-gi').test(low('async-pick off / on (apex-gi = feature/realtime-gi b74d192')));
    assert.ok(refRe('jit-hot-reserve-1117').test('ws=$w/jit-hot-reserve-1117/tools'));
    assert.ok(!refRe('apex-gi').test('apex-gi-lamps worktree') && !refRe('apex-gi').test('my-apex-gi'));
    assert.ok(INTER_FILE.test('d3d9.cpp.obj') && INTER_FILE.test('x.ipdb') && !INTER_FILE.test('ts3native.asi') && !INTER_FILE.test('ApexRadiance.pdb'));

    // repo + agent worktrees
    mkdirSync(join(tgt, 'Game'), { recursive: true }); writeFileSync(join(tgt, 'Game', 'TS3W.exe'), 'keep me');
    mkdirSync(main); g(main, 'init', '-q', '-b', 'master'); writeFileSync(join(main, '.gitignore'), 'game-copy\nprobe-out\nbuild/\n.claude/worktrees/\n');
    mkdirSync(join(main, 'assets')); writeFileSync(join(main, 'assets', 'mesh.obj'), 'tracked model'); mkdirSync(join(main, 'tools', 'harness', 'queues'), { recursive: true }); writeFileSync(join(main, 'tools', 'harness', 'queues', 't.json'), '[]'); mkdirSync(join(main, 'docs'), { recursive: true }); writeFileSync(join(main, 'docs', 'ai-usage.md'), 'base'); mkdirSync(join(main, 'docs', 'data', 'results'), { recursive: true }); writeFileSync(join(main, 'docs', 'data', 'results', 'base.md'), 'base'); g(main, 'add', '-A'); g(main, 'commit', '-qm', 'base'); g(main, 'remote', 'add', 'origin', 'https://github.com/o/r.git');
    const wt = (n: string) => join(main, '.claude', 'worktrees', n);
    for (const n of ['merged', 'unmerged', 'dirty', 'chained', 'chaints', 'reserved', 'lockedwt', 'rawout', 'qmod', 'clash']) g(main, 'worktree', 'add', '-q', wt(n), '-b', `b/${n}`);
    symlinkSync(tgt, join(wt('merged'), 'game-copy'), 'junction');
    mkdirSync(join(wt('rawout'), 'probe-out', 'queue'), { recursive: true }); writeFileSync(join(wt('rawout'), 'probe-out', 'queue', 'qq-1126-hitches.jsonl'), 'band dump');
    writeFileSync(join(wt('unmerged'), 'u.txt'), 'u'); g(wt('unmerged'), 'add', '-A'); g(wt('unmerged'), 'commit', '-qm', 'not in master');
    writeFileSync(join(wt('dirty'), 'wip.txt'), 'wip');
    writeFileSync(join(wt('merged'), 'docs', 'ai-usage.md'), 'uncommitted autogen');
    writeFileSync(join(wt('qmod'), 'tools', 'harness', 'queues', 't.json'), '["uncommitted"]');
    for (const [r, t] of [[main, 'main'], [wt('clash'), 'worktree']]) { mkdirSync(join(r, 'docs', 'data', 'results'), { recursive: true }); writeFileSync(join(r, 'docs', 'data', 'results', 'c.md'), t); }
    g(main, 'worktree', 'lock', '--reason', 'agent', wt('lockedwt'));
    mkdirSync(join(main, 'probe-out', 'queue'), { recursive: true });
    writeFileSync(join(main, 'probe-out', 'queue', 'chain-x.sh'), `W=$M/.claude/worktrees\nnode tools/harness/queue.ts $QD/q-x.json\n`);
    writeFileSync(join(main, 'probe-out', 'queue', 'q-x.json'), JSON.stringify({ jobs: [{ id: 'a', asi: 'chained/out.asi', save: 'Matrix-BP-off-1' }] }));
    mkdirSync(join(main, 'docs', 'data'), { recursive: true });
    writeFileSync(join(main, 'docs', 'data', 'registry-reservations.json'), JSON.stringify({ reservations: [{ id: 'doc-1', kind: 'doc', by: 'b/reserved', worktree: wt('reserved'), at: new Date().toISOString() }] }));
    writeFileSync(join(main, 'probe-out', 'queue', 'chain-y.json'), JSON.stringify({ name: 'y', queues: [{ spec: `${wt('chaints')}:tools/harness/queues/q-y.json`, status: 'wait' }] }));
    const chainProc: Proc[] = [{ pid: 999001, ppid: 1, name: 'bash.exe', cmd: 'bash probe-out/queue/chain-x.sh' }, { pid: 999002, ppid: 1, name: 'node.exe', cmd: 'node C:/r/tools/harness/chain.ts run y' }];
    // a separate repo under game-copy (Apex-like) with a merged worktree
    const apex = join(main, 'game-copy', 'rb', 'apex-repo'); mkdirSync(apex, { recursive: true });
    g(apex, 'init', '-q', '-b', 'feature/realtime-gi'); writeFileSync(join(apex, 'a.cpp'), 'x'); g(apex, 'add', '-A'); g(apex, 'commit', '-qm', 'a');
    g(apex, 'worktree', 'add', '-q', join(main, 'game-copy', 'rb', 'apex-done'), '-b', 'fix/done');

    // dry run changes nothing
    assert.equal(runAll(ctx({ apply: false, procs: chainProc }), 'worktrees'), 0);
    assert.ok(existsSync(wt('merged')) && lines.some(l => /would remove .*merged/.test(l)), 'dry run: plan only');
    lines.length = 0;
    // recency guard (default 2 h): every fixture is fresh
    runAll(ctx({ recentH: 2, procs: chainProc }), 'worktrees');
    assert.ok(existsSync(wt('merged')) && lines.some(l => /keep .*merged.*fresh worktrees look merged/.test(l)), 'fresh worktree kept');
    lines.length = 0;
    assert.equal(runAll(ctx({ procs: chainProc }), 'worktrees'), 0);
    assert.ok(!existsSync(wt('merged')), 'merged clean worktree removed');
    assert.ok(readdirSync(join(d, 'archive')).some(n => n.startsWith('merged-') && n.endsWith('.patch') && readFileSync(join(d, 'archive', n), 'utf8').includes('+uncommitted autogen')), 'autogen edit saved as a patch');
    assert.ok(existsSync(join(tgt, 'Game', 'TS3W.exe')), 'junction target intact');
    assert.ok(!existsSync(join(main, 'game-copy', 'rb', 'apex-done')), 'separate-repo merged worktree removed with its own git');
    for (const [n, re] of [['unmerged', /not merged/], ['dirty', /uncommitted/], ['chained', /referenced by a running chain/], ['chaints', /referenced by a running chain/], ['reserved', /agent reservation doc-1/], ['lockedwt', /git-locked/], ['qmod', /uncommitted/], ['clash', /differs from the main/]] as const)
      assert.ok(existsSync(wt(n)) && lines.some(l => l.includes(wt(n)) && re.test(l)), `kept ${n}`);
    // a live selftest marker keeps a merged clean worktree (its cwd only); released -> it goes
    g(main, 'worktree', 'add', '-q', wt('strun'), '-b', 'b/strun'); g(wt('strun'), 'commit', '--allow-empty', '-qm', 'x'); g(main, 'merge', '-q', 'b/strun');
    const relRun = markRunning(join(main, 'probe-out', 'selftest'), wt('strun'));
    lines.length = 0; runAll(ctx(), 'worktrees'); assert.ok(existsSync(wt('strun')) && lines.some(l => l.includes(wt('strun')) && /selftest running in it \(pid /.test(l)), 'kept strun (live selftest marker)');
    relRun(); lines.length = 0; runAll(ctx(), 'worktrees'); assert.ok(!existsSync(wt('strun')), 'marker released: worktree removed');
    // probe-out no longer blocks: archived (verified tar.gz) first, then the worktree goes
    lines.length = 0; mkdirSync(join(main, 'docs'), { recursive: true }); writeFileSync(join(main, 'docs', 'r.md'), 'see qq-1126-hitches.jsonl'); runAll(ctx(), 'worktrees');
    assert.ok(!existsSync(wt('rawout')) && existsSync(join(d, 'archive', 'rawout.tar.gz')), 'probe-out archived, worktree removed');
    assert.ok(spawnSync(win ? 'C:/Windows/System32/tar.exe' : 'tar', ['-tzf', join(d, 'archive', 'rawout.tar.gz')], { encoding: 'utf8', windowsHide: true }).stdout.includes('qq-1126-hitches.jsonl'), 'archive holds the raw file');
    // chain gone: chained worktree goes
    lines.length = 0; runAll(ctx(), 'worktrees'); assert.ok(!existsSync(wt('chained')), 'unreferenced once the chain ended');
    // PR closed per gh: unmerged commit pushed? no remote -> still blocked by unpushed commits
    lines.length = 0; runAll(ctx({ gh: () => 'MERGED' }), 'worktrees');
    assert.ok(existsSync(wt('unmerged')) && lines.some(l => /unmerged.*1 commit\(s\) not on any remote/.test(l)), 'PR merged but commit only local: kept');
    // pushed rule: all commits on a remote + clean + idle > 3 d = done; newest N stay; dirty / local-only commits stay; prefetched status = serial status
    { const bare = join(d, 'bare.git'); g(d, 'init', '-q', '--bare', '-b', 'main', bare); g(main, 'remote', 'add', 'dev', bare);
      const sleep = () => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 60);
      for (const n of ['pdirty', 'p1', 'p2']) { g(main, 'worktree', 'add', '-q', wt(n), '-b', `b/${n}`); writeFileSync(join(wt(n), `${n}.txt`), n); g(wt(n), 'add', '-A'); g(wt(n), 'commit', '-qm', n); g(main, 'push', '-q', 'dev', `b/${n}`); sleep(); }
      writeFileSync(join(wt('pdirty'), 'wip.txt'), 'wip');
      const st = prefetchStatus([wt('pdirty'), wt('p1'), wt('p2'), wt('unmerged')]);
      assert.ok(st.get(wt('pdirty'))?.includes('wip.txt') && st.get(wt('p1')) === '', 'prefetchStatus = git status per worktree');
      assert.equal(dirtyReal(wt('pdirty'), st.get(wt('pdirty'))), dirtyReal(wt('pdirty')), 'prefetched status gives the same dirtyReal');
      const later = Date.now() + 10 * 24 * H;
      lines.length = 0; runAll(ctx(), 'worktrees');
      assert.ok(existsSync(wt('p1')) && lines.some(l => l.includes(wt('p1')) && /pushed to a remote, but idle/.test(l)), 'pushed but younger than 3 d: kept');
      lines.length = 0; runAll(ctx({ now: later, keepNewest: 1 }), 'worktrees');
      assert.ok(!existsSync(wt('p1')) && existsSync(wt('p2')) && lines.some(l => l.includes(wt('p2')) && /among the newest 1 worktrees/.test(l)), 'pushed + clean + idle > 3 d: removed; newest 1 kept');
      assert.ok(existsSync(wt('pdirty')) && lines.some(l => l.includes(wt('pdirty')) && /uncommitted/.test(l)), 'pushed but dirty: kept');
      assert.ok(existsSync(wt('unmerged')) && lines.some(l => /unmerged.*not merged/.test(l)), 'commit on no remote: kept');
      lines.length = 0; runAll(ctx({ now: later, keepNewest: 0 }), 'worktrees'); assert.ok(!existsSync(wt('p2')), 'keepNewest 0: the newest goes too');
      assert.ok(gitOk(main, 'rev-parse', '-q', '--verify', 'refs/heads/b/p1'), 'branch kept'); }
    // --branch strict: blocker = exit 1 with reason; named skips the reservation guard
    lines.length = 0; assert.equal(runAll(ctx(), 'worktrees', 'b/unmerged'), 1);
    assert.equal(runAll(ctx(), 'worktrees', 'b/reserved'), 0); assert.ok(!existsSync(wt('reserved')), '--branch ignores the reservation guard');
    assert.equal(runAll(ctx(), 'worktrees', 'b/nothere'), 0, 'no worktree for the branch: nothing to do');

    // builds: only ignored intermediates; outputs, tracked files and junction targets stay
    const b = join(main, 'build'); mkdirSync(join(b, 'Release'), { recursive: true }); mkdirSync(join(b, 'proj', 'obj'), { recursive: true });
    writeFileSync(join(b, 'proj', 'p.csproj'), ''); writeFileSync(join(b, 'proj', 'obj', 'x.dll'), 'i'.repeat(100));
    writeFileSync(join(b, 'Release', 'ts3native.asi'), 'out'); writeFileSync(join(b, 'Release', 'a.obj'), 'o'); writeFileSync(join(b, 'Release', 'a.pch'), 'p');
    writeFileSync(join(b, 'build.ninja'), ''); mkdirSync(join(b, 'd3d9.dll.p')); writeFileSync(join(b, 'd3d9.dll.p', 'x.o'), 'o'); writeFileSync(join(b, 'd3d9.dll'), 'out');
    writeFileSync(join(tgt, 'keep.obj'), 'target'); symlinkSync(tgt, join(b, 'linked'), 'junction');
    for (const f of [join(b, 'Release', 'a.obj'), join(b, 'Release', 'a.pch'), join(b, 'd3d9.dll.p', 'x.o'), join(b, 'proj', 'obj', 'x.dll')]) old(f);
    lines.length = 0; doBuilds(ctx());
    assert.ok(!existsSync(join(b, 'Release', 'a.obj')) && !existsSync(join(b, 'Release', 'a.pch')) && !existsSync(join(b, 'd3d9.dll.p')) && !existsSync(join(b, 'proj', 'obj')), 'intermediates gone');
    assert.ok(existsSync(join(b, 'Release', 'ts3native.asi')) && existsSync(join(b, 'd3d9.dll')) && existsSync(join(main, 'assets', 'mesh.obj')), 'outputs + tracked .obj kept');
    assert.ok(existsSync(join(tgt, 'keep.obj')), 'junction never followed');
    writeFileSync(join(b, 'Release', 'b.obj'), 'fresh'); lines.length = 0; doBuilds(ctx());
    assert.ok(existsSync(join(b, 'Release', 'b.obj')) && lines.some(l => /< 30 min/.test(l)), 'fresh intermediate = build running: skipped');

    // saves + artifacts
    const S = join(d, 'Saves'); mkdirSync(S);
    for (const n of ['Repro-x-1200-1.sims3', 'Repro-x-1200-2.sims3', 'Baseline-BP.sims3', 'Matrix-BP-off-1.sims3', 'Matrix-BP-off-1.sims3.backup', 'QuitCrash-0412.sims3']) { mkdirSync(join(S, n)); old(join(S, n)); }
    const t2 = new Date(Date.now() - 5 * 24 * H); utimesSync(join(S, 'Repro-x-1200-2.sims3'), t2, t2);
    mkdirSync(join(main, 'probe-out', 'dumps')); writeFileSync(join(main, 'probe-out', 'dumps', 'old.dmp'), 'd'); old(join(main, 'probe-out', 'dumps', 'old.dmp'));
    writeFileSync(join(main, 'probe-out', 'dumps', 'new.dmp'), 'd');
    const D = join(main, 'probe-out', 'dumps'), put = (n: string, stacks: boolean, keep = false, aged = false) => { mkdirSync(join(D, n), { recursive: true }); const f = join(D, n, 'a.dmp');
      writeFileSync(f, 'd'); if (stacks) writeFileSync(join(D, n, 'a-stacks.txt'), n === 'lock-only' ? '# lock-wait text only' : `${CDB_MARK}
frames`); if (keep) writeFileSync(join(D, n, 'keep'), ''); if (aged) old(f); const t = new Date(Date.now() - 3600e3); if (!aged) utimesSync(f, t, t); };
    put('with-stacks', true); put('no-stacks-new', false); put('keep-marker', true, true); put('no-stacks-old', false, false, true); put('lock-only', true);
    // junction inside dumps (as game-copy is in worktrees) to a folder outside the repo, and an outside path passed in directly: never deleted
    const outside = join(d, 'outside-dumps'); mkdirSync(outside); writeFileSync(join(outside, 'b.dmp'), 'd'); writeFileSync(join(outside, 'b-stacks.txt'), `${CDB_MARK}\nframes`); old(join(outside, 'b.dmp'));
    symlinkSync(outside, join(D, 'linked'), 'junction');
    assert.equal(dumpRoot(join(D, 'linked', 'b.dmp'), [D]), null, 'path through a junction refused');
    assert.equal(dumpRoot(join(outside, 'b.dmp'), [D]), null, 'path outside the dump dirs refused');
    assert.equal(dumpRoot(join(D, 'with-stacks', 'a.dmp'), [D]), resolve(D), 'plain path under dumps allowed');
    // dry run (no --apply): logs relative path + size, deletes nothing
    lines.length = 0; doDumps(ctx({ apply: false }), '', [join(D, 'linked', 'b.dmp'), join(outside, 'b.dmp')]);
    assert.ok(existsSync(join(D, 'with-stacks', 'a.dmp')), 'dry run deletes nothing');
    assert.ok(lines.some(l => /^would delete dumps\/with-stacks\/a\.dmp 0\.0 MB \(stacks file exists\)$/.test(l)), 'dry run logs path relative to dumps + size');
    assert.equal(lines.filter(l => /^skip .*b\.dmp: /.test(l)).length, 2, 'junction and outside dumps skipped with a line');
    lines.length = 0; doSaves(ctx({ procs: chainProc }));
    assert.ok(lines.some(l => /^deleted dumps\/with-stacks\/a\.dmp 0\.0 MB/.test(l)), 'apply logs every deleted dump');
    assert.ok(existsSync(join(outside, 'b.dmp')), 'dump behind the junction kept');
    assert.ok(existsSync(join(S, 'Repro-x-1200-1.sims3')) && existsSync(join(S, 'Repro-x-1200-2.sims3')), 'newest 2 of a family kept (and no backup holds them)');
    assert.ok(existsSync(join(S, 'Baseline-BP.sims3')), 'baseline never touched');
    assert.ok(existsSync(join(S, 'Matrix-BP-off-1.sims3')), 'save named by a running queue kept');
    assert.ok(existsSync(join(S, 'QuitCrash-0412.sims3')), 'sole family member kept');
    assert.ok(!existsSync(join(main, 'probe-out', 'dumps', 'old.dmp')) && existsSync(join(main, 'probe-out', 'dumps', 'new.dmp')), 'old dump deleted, new kept');
    assert.ok(!existsSync(join(D, 'with-stacks', 'a.dmp')) && existsSync(join(D, 'with-stacks', 'a-stacks.txt')), 'stacks present: dmp deleted, txt kept');
    assert.ok(existsSync(join(D, 'no-stacks-new', 'a.dmp')), 'no stacks, < 3 d: kept');
    assert.ok(existsSync(join(D, 'keep-marker', 'a.dmp')), 'keep marker: kept');
    assert.ok(existsSync(join(D, 'lock-only', 'a.dmp')), 'lock-wait text only (no cdb stacks): dmp kept');
    assert.ok(!existsSync(join(D, 'no-stacks-old', 'a.dmp')), 'no stacks, > 3 d: deleted');

    // live Saves pruning: backup-held, newest 2 of a family, references, baseline, harness-only, busy game
    { const u = join(d, 'pu'), S2 = join(u, 'Saves'), r = join(d, 'pbk'), q = 'Repro-q-2026-11-01-';
      const mk = (n: string, agoH: number) => { for (const e of [`${n}.sims3`, `${n}.sims3.backup`]) { mkdirSync(join(S2, e), { recursive: true }); writeFileSync(join(S2, e, 'Meta.data'), n); const t = new Date(Date.now() - agoH * H); utimesSync(join(S2, e, 'Meta.data'), t, t); utimesSync(join(S2, e), t, t); } };
      mk(`${q}ref-0050`, 40); mk(`${q}a-0100`, 30); mk(`${q}b-0200`, 20); mk(`${q}c-0300`, 10); mk(`${q}d-0400`, 5); mk('MyHouse-1', 30); mk('MyHouse-2', 20); mk('MyHouse-3', 10); mk('Baseline-X', 50);
      assert.equal(backupDocs({ full: false, root: r, user: u, log: () => {} }), 0);
      writeFileSync(join(S2, `${q}a-0100.sims3`, 'Meta.data'), 'changed after the backup'); mk(`${q}new-0500`, 1);
      const qd = join(main, 'tools', 'harness', 'queues'); mkdirSync(qd, { recursive: true }); writeFileSync(join(qd, 'zz-prune.json'), `[{ "save": "${q}ref-0050" }]`);
      const px = (o: Partial<Ctx>) => { lines.length = 0; pruneSaves(ctx({ savesDir: S2, backupRoots: [r], ...o })); return lines.filter(l => /^(would delete|deleted) /.test(l)).map(l => l.split(' ')[2 - +/^deleted/.test(l)].replace(/^Saves\/|\.sims3$/g, '')).sort(); };
      assert.deepEqual(px({ apply: false }), ['MyHouse-1', `${q}b-0200`, `${q}c-0300`], 'dry run: held, not newest 2, not referenced/baseline/changed');
      assert.ok(lines.some(l => [/keep 7 /, /referenced 1 /, /newest 2 of family 4 /, /no backup holds it 1 /, /baseline 1 /, /would delete 3 /].every(re => re.test(l))), `keep counts: ${lines.at(-1)}`);
      assert.ok(existsSync(join(S2, `${q}c-0300.sims3`)), 'dry run deletes nothing');
      assert.deepEqual(px({ procs: [{ pid: 7, ppid: 0, name: 'TS3W.exe', cmd: 'TS3W.exe' }] }), [], 'game running: apply refused');
      assert.ok(lines.some(l => /REFUSED live Saves pruning: TS3W\.exe pid 7/.test(l)));
      assert.deepEqual(px({ harnessOnly: true }), [`${q}b-0200`, `${q}c-0300`], 'harness-only: TEMP_SAVE names only');
      assert.ok(!existsSync(join(S2, `${q}c-0300.sims3.backup`)) && existsSync(join(S2, 'MyHouse-1.sims3')) && existsSync(join(S2, `${q}a-0100.sims3`)) && existsSync(join(S2, `${q}ref-0050.sims3`)) && existsSync(join(S2, 'Baseline-X.sims3')));
      assert.deepEqual(px({}), ['MyHouse-1'], 'full apply: other held saves too'); assert.ok(!existsSync(join(S2, 'MyHouse-1.sims3')) && existsSync(join(S2, 'MyHouse-3.sims3')));
      rmSync(join(qd, 'zz-prune.json'));
      for (const [n, f] of [['ApexRunner-261117-113910-make-night-1117-1-on-6', 'ApexRunner'], ['Repro-castrim-live-2026-11-08-bp-castrim-live-off-0440', 'Repro'], ['Repro-x-1200-1', 'Repro'], ['Repro-family-v021', 'Repro-family-v021'],
        ['ApexTest-Night', 'ApexTest'], ['Matrix-NewDowntownWorld-ow-1', 'Matrix'], ['LaneA-cp4b-1123', 'LaneA-cp4b'], ['QuitExit-stock-r2-3', 'QuitExit-stock'], ['Baseline-BP-Spring', 'Baseline-BP-Spring'], ['2026', '2026']] as const)
        assert.equal(saveFamily(n), f, `saveFamily ${n}`);
      // rotation: scoped newest 2, full newest 1, baselines never, a family keeps >= 1
      const rb = join(d, 'rot'); for (const [n, ago] of [['docs-20261101-000000', 5], ['docs-20261102-000000', 4], ['docs-20261103-000000-q', 3], ['docs-20261101-000000-full', 5], ['docs-20261102-000000-full', 4], ['spring-2026-10-17', 9], ['test-saves', 9]] as const) { mkdirSync(join(rb, n), { recursive: true }); const t = new Date(Date.now() - ago * 24 * H); utimesSync(join(rb, n), t, t); }
      lines.length = 0; doBackups(ctx({ apply: false, backupRoots: [rb], savesDir: join(d, 'x', 'y', 'z', 'Saves') }));
      assert.deepEqual(lines.filter(l => /would delete/.test(l)).map(l => basename(l.split(' ')[3])).sort(), ['docs-20261101-000000', 'docs-20261101-000000-full'], 'rotation drops');
      assert.deepEqual(backupDrops(rb, SCOPED_BACKUP, 0).length, 2, 'keep 0 still keeps the newest'); }

    // leftovers regexes on real source lines / names
    const src = (t: string) => [...t.matchAll(TEMP_SRC)].map(m => m[1] ?? m[2]);
    assert.deepEqual(src("const d = mkdtempSync(join(tmpdir(), 'ts3-publish-'));"), ['ts3-publish-']);
    assert.deepEqual(src("d = tempfile.mkdtemp(prefix='f4b-test-')"), ['f4b-test-']);
    assert.deepEqual(src('$d = Join-Path $env:TEMP "ts3-diag-fixture-$PID"'), ['ts3-diag-fixture-']);
    assert.deepEqual(src('const f = join(tmpdir(), `wh-session-${process.pid}-b`)'), ['wh-session-']);
    assert.deepEqual(src("const lock = join(tmpdir(), 'mts-helper.lock'); mkdtempSync(join(tmp, 'x-')); join(tmpdir(), 'ts3-cleanup-no-crashdumps')"), [], 'lock file, non-tmpdir base, no trailing dash: not prefixes');
    const P = ['frida-', 'ts3-publish-', 'ts3-publish-check-', 'mts-root-'];
    assert.equal(tempOwner('frida-0000ca9d3e1a41a29f057091e6eaf717', P), 'frida-');
    assert.equal(tempOwner('ts3-publish-check-Ab12Cd', P), 'ts3-publish-check-', 'longest prefix wins');
    for (const n of ['claude', 'ts3-publish', 'remoteIpMoProxy_CimCmdlets_1.0.0.0_localhost_0075', 'mts-root-a b', 'Frida']) assert.equal(tempOwner(n, P), '', `not ours: ${n}`);
    for (const f of ['adaptdiag-kit-correct-1121-m1121b-2026-11-21-bp-adaptdiag-induced-600-frames.csv', 'q-2026-11-21-bp-shadow.jsonl', 'q-2026-11-21-bp-probe.log', 'q-x-hitches.jsonl']) assert.ok(RAW_OUT.test(f), `raw ${f}`);
    for (const f of ['q-2026-11-21.jsonl', 'q-2026-11-21-bp.log', 'q-x-hitches.jsonl.bak', 'q-report.txt', 'q-x-counters.json', 'chain-x.sh']) assert.ok(!RAW_OUT.test(f), `kept kind ${f}`);
    assert.equal(rawStem('q-2026-11-21-bp-600-frames.csv'), 'q-2026-11-21-bp-600');
    const cd = compatDone('mod,file,kind,overlap,verdict,evidence,status,note\n"A","compat-mods/1-a/A.zip","tuning","","no overlap","[scan, MTS 1] ","",""\n"B","compat-mods/2-b/B, v2.zip","script","x","overlap","e","",""\n'
      + '"C","compat-mods/3-c/C.zip","script","x","overlap","e","tested 11-22: ok",""\n"C2","compat-mods/3-c/C2.zip","script","","no overlap","","",""\n"D","compat-mods/4-d/D.zip","script","","unknown","","",""\n"P","player/p.package","script","","overlap","","",""\n');
    assert.deepEqual([...cd], [['1-a', true], ['2-b', false], ['3-c', true], ['4-d', false]], 'verdict recorded: no overlap, or overlap with a status');
    assert.equal(laneOf('feature/cleanup-auto-1123'), 'cleanup-auto-1123'); assert.equal(laneOf('feature/12-kebab-x'), 'kebab-x');
    assert.ok(laneBuild('compat-resolve-1122').test('ts3fixes.package.compat-resolve-1122h') && laneBuild('compat-resolve-1122').test('ApexRadiance.asi.compat-resolve-1122-dev'));
    assert.ok(laneFile('lanex-1123').test('lanex-1123-2026-11-23-a-frames.csv') && laneFile('lanex-1123').test('q-lanex-1123-x-shadow.jsonl'));
    assert.ok(!laneFile('lanex-1123').test('lanex-11234-a-frames.csv') && !laneFile('lanex-1123').test('xlanex-1123-a-frames.csv'));
    assert.ok(!laneBuild('compat-resolve-1122').test('ts3fixes.package.compat-resolve-11223') && !laneBuild('m1122').test('ts3fixes.package.xm1122') && !laneBuild('m1122').test('ts3fixes.package.m11220'));

    // temp sweep: ours + old + unreferenced goes; young, foreign, linked, named, locked stay (locked counted, not fatal)
    mkdirSync(join(main, 'tools'), { recursive: true });
    writeFileSync(join(main, 'tools', 'a.ts'), "mkdtempSync(join(tmpdir(), 'ts3-publish-')); mkdtempSync(join(tmpdir(), 'mts-root-')); mkdtempSync(join(tmpdir(), 'jit-replay-'));\n");
    const T = join(d, 'tmp'); mkdirSync(T);
    const tdir = (n: string, aged = true) => { mkdirSync(join(T, n)); writeFileSync(join(T, n, 'f.bin'), 'x'.repeat(10)); if (aged) { old(join(T, n, 'f.bin')); old(join(T, n)); } };
    for (const n of ['ts3-publish-old111', 'claude', 'ts3-publish-ref333', 'frida-lck444', 'jit-replay-old555', 'frida-abc']) tdir(n);
    tdir('ts3-publish-new222', false); symlinkSync(tgt, join(T, 'frida-abc', 'link'), 'junction'); old(join(T, 'frida-abc'));
    const tp: Proc[] = [{ pid: 999002, ppid: 1, name: 'chrome.exe', cmd: `chrome --user-data-dir=${join(T, 'ts3-publish-ref333')}` }];
    const epermRm = (p: string) => { if (p.endsWith('frida-lck444')) throw Object.assign(new Error('EPERM'), { code: 'EPERM' }); rmSync(p, { recursive: true, force: true }); };
    lines.length = 0; doTemp(ctx({ apply: false, tempDir: T }), references(main, tp));
    assert.ok(existsSync(join(T, 'ts3-publish-old111')) && lines.some(l => /would delete 1 x ts3-publish-\* .*\[tools\/a\.ts\]/.test(l)), 'temp dry run: plan with creator');
    lines.length = 0; doTemp(ctx({ tempDir: T, rm: epermRm }), references(main, tp));
    assert.ok(!existsSync(join(T, 'ts3-publish-old111')) && existsSync(join(T, 'ts3-publish-new222')), 'old ours deleted, young kept');
    assert.ok(existsSync(join(T, 'claude')) && existsSync(join(T, 'frida-abc')) && existsSync(join(tgt, 'Game', 'TS3W.exe')), 'foreign kept; linked entry kept; junction target intact');
    assert.ok(existsSync(join(T, 'ts3-publish-ref333')) && existsSync(join(T, 'frida-lck444')) && existsSync(join(T, 'jit-replay-old555')), 'named by a process kept; EPERM kept; prefix outside TEMP_CLEAN kept');
    assert.ok(lines.some(l => /1 locked entries skipped/.test(l)), 'locked entry counted');
    { // age gate is 2 h: 3 h old goes, 1 h old stays
      const hrs = (n: string, h: number) => { tdir(n, false); const t = new Date(Date.now() - h * H); for (const q of [join(T, n, 'f.bin'), join(T, n)]) utimesSync(q, t, t); };
      hrs('ts3-publish-3h777', 3); hrs('ts3-publish-1h888', 1); hrs('frida-3h999', 3);
      lines.length = 0; doTemp(ctx({ tempDir: T }), references(main, tp));
      assert.ok(!existsSync(join(T, 'ts3-publish-3h777')) && !existsSync(join(T, 'frida-3h999')) && existsSync(join(T, 'ts3-publish-1h888')), 'temp: 3 h old deleted, 1 h old kept');
      assert.ok(existsSync(join(T, 'ts3-publish-ref333')), 'temp: a dir named by a live process stays however old'); }

    // probe-out raw outputs: old + unlinked goes; results, docs-linked, young, running queue stay
    const PP = join(main, 'probe-out', 'profile'), PQ = join(main, 'probe-out', 'queue'); mkdirSync(PP, { recursive: true });
    const pf = (dir: string, n: string, aged = true) => { writeFileSync(join(dir, n), 'r'); if (aged) old(join(dir, n)); };
    pf(PP, 'q1-2026-11-01-a-600-frames.csv'); pf(PP, 'q1-2026-11-01-a-hitches.jsonl'); pf(PP, 'q1-2026-11-01-b-frames.csv', false); pf(PQ, 'q1-2026-11-01.jsonl'); pf(PQ, 'q-x-2026-11-01-a-shadow.jsonl');
    mkdirSync(join(main, 'docs', 'data', 'results'), { recursive: true }); writeFileSync(join(main, 'docs', 'data', 'results', 'r.md'), 'see `probe-out/profile/q1-2026-11-01-a-hitches.jsonl`.\n');
    lines.length = 0; doProbe(ctx({ probeDays: 5 }), references(main, chainProc));
    assert.ok(!existsSync(join(PP, 'q1-2026-11-01-a-600-frames.csv')), 'old raw deleted');
    assert.ok(existsSync(join(PP, 'q1-2026-11-01-a-hitches.jsonl')) && existsSync(join(PP, 'q1-2026-11-01-b-frames.csv')) && existsSync(join(PQ, 'q1-2026-11-01.jsonl')) && existsSync(join(PQ, 'q-x-2026-11-01-a-shadow.jsonl')), 'linked, young, result, running queue kept');
    assert.ok(lines.some(l => /deleted 1 raw files .*kept 1 linked from docs, 1 younger, 1 of a running queue/.test(l)), 'probe summary line');

    { // probe-out/mod-audit-*: old + not in any queue json goes; young, referenced stay
      const ma = (n: string, aged = true) => { const p = join(main, 'probe-out', n); mkdirSync(p, { recursive: true }); writeFileSync(join(p, 'r.txt'), 'x'); if (aged) { old(join(p, 'r.txt')); old(p); } };
      ma('mod-audit-old'); ma('mod-audit-ref'); ma('mod-audit-new', false);
      mkdirSync(join(main, 'tools', 'harness', 'queues'), { recursive: true }); writeFileSync(join(main, 'tools', 'harness', 'queues', 'ma.json'), JSON.stringify({ note: 'reads probe-out/mod-audit-ref/r.txt' }));
      lines.length = 0; doModAudit(ctx({ gcDays: 5 }), '');
      assert.ok(!existsSync(join(main, 'probe-out', 'mod-audit-old')) && existsSync(join(main, 'probe-out', 'mod-audit-ref')) && existsSync(join(main, 'probe-out', 'mod-audit-new')), 'mod-audit: old unreferenced deleted; referenced, young kept'); }
    // game-copy: old unused cc set + compat mods with a recorded verdict go
    const GC = join(main, 'game-copy'), cc = (n: string, aged = true) => { mkdirSync(join(GC, 'cc-synth', n), { recursive: true }); writeFileSync(join(GC, 'cc-synth', n, 'a.package'), 'p'); if (aged) { old(join(GC, 'cc-synth', n, 'a.package')); old(join(GC, 'cc-synth', n)); } };
    cc('cc-old'); cc('cc-pend'); cc('cc-new', false);
    mkdirSync(join(main, 'tools', 'harness', 'queues'), { recursive: true }); writeFileSync(join(main, 'tools', 'harness', 'queues', 'p.json'), JSON.stringify({ jobs: [{ modSet: 'game-copy/cc-synth/cc-pend' }] }));
    for (const m of ['1-a', '2-b', '3-c', '4-d', '5-none']) { mkdirSync(join(GC, 'compat-mods', m), { recursive: true }); writeFileSync(join(GC, 'compat-mods', m, 'm.zip'), 'z'); }
    writeFileSync(join(main, 'docs', 'data', 'compat-matrix.csv'), 'mod,file,kind,overlap,verdict,evidence,status,note\n"A","compat-mods/1-a/A.zip","t","","no overlap","","",""\n"B","compat-mods/2-b/B.zip","s","x","overlap","","",""\n"C","compat-mods/3-c/C.zip","s","x","overlap","","ok 11-22",""\n"D","compat-mods/4-d/D.zip","s","","unknown","","",""\n');
    lines.length = 0; doGameCopy(ctx({ gcDays: 5 }), '');
    assert.ok(!existsSync(join(GC, 'cc-synth', 'cc-old')) && existsSync(join(GC, 'cc-synth', 'cc-pend')) && existsSync(join(GC, 'cc-synth', 'cc-new')), 'cc: old unused deleted; queued, young kept');
    assert.deepEqual(['1-a', '2-b', '3-c', '4-d', '5-none'].map(m => existsSync(join(GC, 'compat-mods', m))), [false, true, false, true, true], 'compat: recorded verdicts deleted, open/unknown/no row kept');
    { // rewind-bridge-* / apex-* / fix-review-*: 14 d + not referenced by a queue json, builds.json or tool source
      const gcd = (n: string, aged = true, git = false) => { const p = join(GC, n); mkdirSync(p, { recursive: true }); writeFileSync(join(p, 'f.bin'), 'x'); if (git) mkdirSync(join(p, '.git')); if (aged) { old(join(p, 'f.bin')); old(p); } };
      for (const n of ['rewind-bridge-9901', 'apex-9902', 'rewind-bridge-9903', 'apex-9904', 'fix-review-9905', 'apex-9906', 'other-9907', 'apex-9909', 'apex-9910']) gcd(n, n !== 'fix-review-9905');
      gcd('apex-9908', true, true);
      writeFileSync(join(main, 'tools', 'harness', 'queues', 'gcref.json'), JSON.stringify({ note: 'from game-copy/rewind-bridge-9903/install' }));
      for (const [s, n] of [['archive', '9909'], ['lenovo', '9910']]) { mkdirSync(join(main, 'tools', 'harness', 'queues', s)); writeFileSync(join(main, 'tools', 'harness', 'queues', s, 'r.json'), `{"asi":"game-copy/apex-${n}/a.asi"}`); }
      writeFileSync(join(main, 'tools', 'harness', 'gcref.ts'), "const f = join(ROOT, 'game-copy', 'apex-9904', 'x');\n");
      writeFileSync(join(main, 'docs', 'data', 'builds.json'), JSON.stringify({ builds: [{ name: 'apex-9906' }] }));
      const procRef: Proc[] = [{ pid: 999003, ppid: 1, name: 'node.exe', cmd: 'node q.ts ' + join(GC, 'apex-9902') }];
      lines.length = 0; doGameCopy(ctx({ gcDays: 5, apply: false }), references(main, procRef), true);
      assert.ok(['rewind-bridge-9901'].every(n => existsSync(join(GC, n))) && lines.some(l => /would delete .*rewind-bridge-9901/.test(l)), 'gamecopy dry run lists, deletes nothing');
      lines.length = 0; doGameCopy(ctx({ gcDays: 5 }), references(main, procRef), true);
      assert.deepEqual(['rewind-bridge-9901', 'apex-9902', 'rewind-bridge-9903', 'apex-9904', 'fix-review-9905', 'apex-9906', 'other-9907', 'apex-9908', 'apex-9909', 'apex-9910'].map(n => existsSync(join(GC, n))),
        [false, true, true, true, true, true, true, true, true, true], 'gamecopy prefixes: only old + unreferenced goes (process, queue json (archive/, lenovo/ too), tool source, builds.json, young, foreign name, nested repo stay)'); }
    { // outside the repo: report only
      for (const n of ['boundless-atlas', 'ba-far-1126', 'unrelated']) { mkdirSync(join(d, n), { recursive: true }); writeFileSync(join(d, n, 'f.bin'), 'xxxx'); }
      lines.length = 0; assert.equal(runAll(ctx(), 'outside'), 0);
      assert.ok(lines.some(l => /outside: .*boundless-atlas /.test(l)) && lines.some(l => /outside: .*ba-far-1126 /.test(l)) && !lines.some(l => /unrelated/.test(l)) && existsSync(join(d, 'ba-far-1126', 'f.bin')), 'outside: boundless-atlas* / ba-* listed, never deleted'); }
    lines.length = 0; runAll(ctx({ apply: false, tempDir: T }), 'leftovers');
    assert.ok(lines.some(l => /^game-copy: /.test(l)) && lines.some(l => /^probe-out: mod-audit/.test(l)) && lines.some(l => /^outside: /.test(l)) && lines.some(l => /^probe-out: /.test(l)) && lines.some(l => /^temp: /.test(l)), 'leftovers = temp + probe + mod-audit + gamecopy prefixes + outside report');

    // lane (merge finish): lane builds go, other lanes and the unmerged worktree stay; dropped: worktree too (branch ref kept) + raw outputs any age
    writeFileSync(join(main, 'docs', 'data', 'builds.json'), JSON.stringify({ builds: [{ name: 'ts3fixes.package.lanex-1123b' }, { name: 'ts3fixes.package.other-1123' }] }));
    for (const n of ['ts3fixes.package.lanex-1123b', 'ts3fixes.package.other-1123']) writeFileSync(join(GC, n), 'pkg');
    g(main, 'worktree', 'add', '-q', wt('lanex'), '-b', 'feature/lanex-1123'); writeFileSync(join(wt('lanex'), 'l.txt'), 'l'); g(wt('lanex'), 'add', '-A'); g(wt('lanex'), 'commit', '-qm', 'parked design');
    pf(PP, 'lanex-1123-2026-11-23-a-frames.csv', false);
    lines.length = 0; assert.equal(runAll(ctx(), 'lane', 'feature/lanex-1123'), 0);
    assert.ok(!existsSync(join(GC, 'ts3fixes.package.lanex-1123b')) && existsSync(join(GC, 'ts3fixes.package.other-1123')) && existsSync(wt('lanex')), 'lane: own build deleted only');
    assert.equal(runAll(ctx(), 'lane'), 2, 'lane without --branch refused');
    lines.length = 0; assert.equal(runAll(ctx(), 'dropped', 'feature/lanex-1123'), 0);
    assert.ok(!existsSync(wt('lanex')) && gitOk(main, 'rev-parse', '-q', '--verify', 'refs/heads/feature/lanex-1123'), 'dropped: unmerged worktree removed, branch ref keeps its commits');
    assert.ok(!existsSync(join(PP, 'lanex-1123-2026-11-23-a-frames.csv')), 'dropped: lane raw output deleted at any age');
    assert.equal(runAll(ctx(), 'dropped', 'b/dirty'), 1, 'dropped: dirty worktree refused');
    console.log('ok   cleanup self-check');
    return 0;
  } catch (e) { console.log('FAIL', (e as Error).message); console.log(lines.join('\n')); return 1; }
  finally {
    for (const p of [join(main, 'build', 'linked')]) try { rmSync(p); } catch { /* gone */ }
    // unlink every junction left in fixtures before the recursive delete (never through a link)
    const unlinkAll = (dir: string) => { let es; try { es = readdirSync(dir, { withFileTypes: true }); } catch { return; } for (const e of es) { const p = join(dir, e.name); if (e.isSymbolicLink() || lstatSync(p).isSymbolicLink()) { try { rmSync(p); } catch { try { execFileSync('cmd', ['/c', 'rmdir', p], { windowsHide: true }); } catch { /* */ } } } else if (e.isDirectory()) unlinkAll(p); } };
    unlinkAll(d); rmSync(d, { recursive: true, force: true });
  }
}

if (import.meta.main) {
  const { values: v, positionals } = parseArgs({ allowPositionals: true, options: {
    apply: { type: 'boolean' }, 'harness-only': { type: 'boolean' }, 'dry-run': { type: 'boolean' }, 'self-check': { type: 'boolean' }, days: { type: 'string' }, branch: { type: 'string' },
    target: { type: 'string' }, 'min-free-gb': { type: 'string' }, 'auto-gb': { type: 'string' }, 'temp-hours': { type: 'string' }, 'keep-newest': { type: 'string' }, 'probe-days': { type: 'string' }, 'gc-days': { type: 'string' } } });
  if (v['self-check']) process.exit(selfCheck());
  const what = positionals[0] ?? 'all';
  if (!MODES.includes(what)) { console.error(`usage: node tools/harness/cleanup.ts [${MODES.join('|')}] [--apply] [--min-free-gb N] [--days N] [--temp-hours N] [--keep-newest N] [--probe-days N] [--gc-days N] [--branch b] [--target ref] | --self-check`); process.exit(2); }
  if (what === 'gate') {
    const auto = Number(v['auto-gb'] ?? process.env.TS3_CLEANUP_AUTO_GB ?? 60), min = Number(v['min-free-gb'] ?? process.env.TS3_CLEANUP_MIN_GB ?? 20);
    const x = ctxNow(true, v); let free = freeBytes(x.main);
    if (free < auto * GB) { x.log(`gate: free ${gb(free)} < ${auto} GB: cleanup --apply`); runAll(x, 'all'); free = freeBytes(x.main); }
    if (free < min * GB) { x.log(`REFUSED: free ${gb(free)} < ${min} GB after cleanup: free space by hand (node tools/harness/cleanup.ts shows what is left), then start again`); process.exit(3); }
    // docs/1015 F3: the keyed-json merge driver lives in .git/config (shared by every worktree); an unset driver falls back to a silent text merge
    let cur = ''; try { cur = git(x.main, 'config', '--get', 'merge.keyed-json.driver'); } catch { /* unset: exit 1 */ }
    if (cur !== MERGE_DRIVER) try { git(x.main, 'config', 'merge.keyed-json.driver', MERGE_DRIVER); x.log('gate: set merge.keyed-json.driver (tools/merge-driver.ts)'); } catch (e) { x.log(`gate: merge driver not set: ${(e as Error).message.split('\n')[0]}`); }
    // docs/1015 gap 10: a Baseline-* save that was here before and is gone; a warning, the queues that need it are refused by test-audit rule 86
    try { const g = baselineGone(); if (g.length) x.log(`gate: WARN baseline save(s) gone: ${g.join(', ')}: copy back into game-copy/harness-saves, or take the name off ${BASELINE_LIST}`); } catch (e) { x.log(`gate: baseline save list not checked: ${(e as Error).message.split('\n')[0]}`); }
    x.log(`gate ok: free ${gb(free)} (auto cleanup < ${auto} GB, refuse < ${min} GB)`); process.exit(0);
  }
  const x = ctxNow(!!v.apply && !v['dry-run'], v), free = freeBytes(x.main);
  if (v['min-free-gb'] && free >= Number(v['min-free-gb']) * GB) { x.log(`free ${gb(free)} >= ${v['min-free-gb']} GB: nothing to do`); process.exit(0); }
  x.log(`${x.apply ? 'APPLY' : 'dry run'} ${what}${v.branch ? ` --branch ${v.branch}` : ''}: free ${gb(free)}`);
  const rc = runAll(x, what, v.branch);
  if (x.apply) x.log(`free now ${gb(freeBytes(x.main))}`);
  process.exit(rc);
}
