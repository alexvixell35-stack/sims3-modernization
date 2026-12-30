// SubagentStart / SubagentStop hook (rules-to-code L7, design C14 + C18, 2026-12-21).
//  SubagentStart: injects the standard brief footer (two lines); for ts3-rule-reviewer also the verdict-line demand.
//  SubagentStop (ts3-rule-reviewer): parses the last line `VERDICT: PASS|FAIL sha=<sha>` and writes
//    <main checkout>/probe-out/gate/<full sha>.review.json {verdict, sha, at}. gate-check.ts check 7 (--full-timing) wants a PASS
//    stamp for the branch head. A reviewer that forgets the line gets a stop-hook message telling it (it may answer again once).
//   node .claude/hooks/rule-review-stamp.ts --self-check
// Fails open on bad input (exit 0, no output). Registered in .claude/settings.json (SubagentStart, SubagentStop).
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { cleanGitEnv } from '../../tools/git-env.ts';

export const FOOTER = 'Stay out of the main checkout (work in your own worktree). Wait only by running the long command in the background; no background sleep/poll shells, short sleeps only.';
export const REVIEWER_FOOTER = 'Your LAST line must be exactly `VERDICT: PASS sha=<head sha reviewed>` or `VERDICT: FAIL sha=<head sha reviewed>`; the merge gate reads it.';
// mutant: ["verdict line must be last", ".filter(Boolean).reverse();", ".filter(Boolean);"]
// mutant: ["trailing blank line hides the verdict", ".filter(Boolean).reverse()", ".reverse()"]
// mutant: ["VERDICT not anchored at the start", "/^`?VERDICT:", "/`?VERDICT:"]
// mutant: ["VERDICT not anchored at the end", "`?\\.?$/i", "`?\\.?/i"]
// mutant: ["any verdict word", "(PASS|FAIL)\\s+sha=", "(\\w+)\\s+sha="]
// mutant: ["sha any text", "sha=([0-9a-f]{7,40})", "sha=(\\S+?)"]
// mutant: ["short sha accepted", "{7,40}", "{1,40}"]
// mutant: ["verdict case-sensitive", "`?\\.?$/i.exec", "`?\\.?$/.exec"]
// mutant: ["FAIL read as PASS", "verdict: m[1].toUpperCase() as", "verdict: 'PASS' as"]
// mutant: ["sha not lower-cased", "sha: m[2].toLowerCase()", "sha: m[2]"]
// mutant: ["reviewer footer to every agent", "(type === 'ts3-rule-reviewer' ? ' ' + REVIEWER_FOOTER : '')", "(' ' + REVIEWER_FOOTER)"]
// mutant: ["standard footer dropped", "additionalContext: FOOTER +", "additionalContext: '' +"]
// mutant: ["other agents stamped", " || type !== 'ts3-rule-reviewer') return null;", ") return null;"]
// mutant: ["stamp written as PASS on a FAIL verdict", "write(v.sha, v.verdict)", "write(v.sha, 'PASS')"]
// mutant: ["unknown sha accepted", "if (!v || !write(v.sha, v.verdict))", "if (!v)"]
// mutant: ["missing verdict not blocked (open where it must close)", "input.stop_hook_active ? null : {", "true ? null : {"]
// mutant: ["blocks forever", "input.stop_hook_active ? null", "false ? null"]
// mutant: ["hook fails closed on bad JSON", "catch { return; }", "catch { process.exit(2); }"]
// mutant: ["hook fails closed on an error", "} catch { /* fail open */ }", "} catch { process.exitCode = 2; }"]
// mutant: ["sha not checked to be a commit", "`${sha}^{commit}`", "`${sha}`"]
// mutant: ["stamp named by the short sha", "stampPath(mainRoot(cwd), full)", "stampPath(mainRoot(cwd), sha)"]
// mutant: ["stamp in the worktree, not the main checkout", "stampPath(mainRoot(cwd), full)", "stampPath(cwd, full)"]
// mutant: ["stamp holds the short sha", "{ verdict, sha: full, at", "{ verdict, sha, at"]
// mutant: ["stamp verdict forced PASS", "JSON.stringify({ verdict, sha: full", "JSON.stringify({ verdict: 'PASS', sha: full"]
export function parseVerdict(text: string): { verdict: 'PASS' | 'FAIL'; sha: string } | null {
  const lines = text.split(/\r?\n/).map(l => l.trim()).filter(Boolean).reverse();
  const m = /^`?VERDICT:\s*(PASS|FAIL)\s+sha=([0-9a-f]{7,40})`?\.?$/i.exec(lines[0] ?? '');
  return m ? { verdict: m[1].toUpperCase() as 'PASS' | 'FAIL', sha: m[2].toLowerCase() } : null;
}
export const stampPath = (main: string, fullSha: string) => join(main, 'probe-out', 'gate', `${fullSha}.review.json`);
export const mainRoot = (cwd: string) => dirname(resolve(cwd, execFileSync('git', ['-C', cwd, 'rev-parse', '--git-common-dir'], { encoding: 'utf8', windowsHide: true }).trim()));

// returns the hook's stdout JSON (or null for nothing)
export function handle(input: any, write: (sha: string, v: string) => boolean): object | null {
  const type = String(input?.agent_type ?? '');
  if (input?.hook_event_name === 'SubagentStart')
    return { hookSpecificOutput: { hookEventName: 'SubagentStart', additionalContext: FOOTER + (type === 'ts3-rule-reviewer' ? ' ' + REVIEWER_FOOTER : '') } };
  if (input?.hook_event_name !== 'SubagentStop' || type !== 'ts3-rule-reviewer') return null;
  const v = parseVerdict(String(input.last_assistant_message ?? ''));
  if (!v || !write(v.sha, v.verdict)) return input.stop_hook_active ? null : { decision: 'block', reason: 'End with the line `VERDICT: PASS sha=<sha>` or `VERDICT: FAIL sha=<sha>` (sha of the head you reviewed, resolvable in the repo); the merge gate reads it.' };
  return null;
}

function main() {
  let input: any; try { input = JSON.parse(readFileSync(0, 'utf8')); } catch { return; }
  try {
    const cwd = input.cwd || process.env.CLAUDE_PROJECT_DIR || process.cwd();
    const out = handle(input, (sha, verdict) => {
      let full: string; try { full = execFileSync('git', ['-C', cwd, 'rev-parse', '--verify', `${sha}^{commit}`], { encoding: 'utf8', windowsHide: true }).trim(); } catch { return false; }
      const p = stampPath(mainRoot(cwd), full); mkdirSync(dirname(p), { recursive: true });
      writeFileSync(p, JSON.stringify({ verdict, sha: full, at: new Date().toISOString() }));
      return true;
    });
    if (out) process.stdout.write(JSON.stringify(out));
  } catch { /* fail open */ }
}

function selfCheck() {
  cleanGitEnv();
  const ok = (t: string) => parseVerdict(t);
  assert.deepEqual(ok('findings\nverdict: merge\nVERDICT: PASS sha=ABCDEF1\n'), { verdict: 'PASS', sha: 'abcdef1' });
  assert.deepEqual(ok('x\n`VERDICT: FAIL sha=0123456789abcdef0123456789abcdef01234567`'), { verdict: 'FAIL', sha: '0123456789abcdef0123456789abcdef01234567' });
  assert.equal(ok('VERDICT: PASS sha=abcdef1\nthanks'), null, 'must be the last line');
  assert.equal(ok('VERDICT: PASS'), null); assert.equal(ok('VERDICT: MAYBE sha=abcdef1'), null); assert.equal(ok('VERDICT: PASS sha=xyz'), null); assert.equal(ok(''), null);
  const saved: string[] = [], w = (s: string, v: string) => (saved.push(s + v), true);
  assert.match(JSON.stringify(handle({ hook_event_name: 'SubagentStart', agent_type: 'ts3-rule-reviewer' }, w)), /VERDICT/);
  assert.doesNotMatch(JSON.stringify(handle({ hook_event_name: 'SubagentStart', agent_type: 'ts3-lean' }, w)), /VERDICT/);
  assert.equal(handle({ hook_event_name: 'SubagentStop', agent_type: 'ts3-lean', last_assistant_message: 'x' }, w), null, 'other agents ignored');
  assert.equal(handle({ hook_event_name: 'SubagentStop', agent_type: 'ts3-rule-reviewer', last_assistant_message: 'VERDICT: PASS sha=abcdef1' }, w), null);
  assert.deepEqual(saved, ['abcdef1PASS']);
  assert.equal((handle({ hook_event_name: 'SubagentStop', agent_type: 'ts3-rule-reviewer', last_assistant_message: 'no verdict' }, w) as any).decision, 'block');
  assert.equal(handle({ hook_event_name: 'SubagentStop', agent_type: 'ts3-rule-reviewer', last_assistant_message: 'no verdict', stop_hook_active: true }, w), null, 'asks once');
  assert.equal((handle({ hook_event_name: 'SubagentStop', agent_type: 'ts3-rule-reviewer', last_assistant_message: 'VERDICT: PASS sha=abcdef1' }, () => false) as any).decision, 'block', 'unknown sha asks again');
  // L7 mutation kills (test-only, 2026-12-21): regex anchors and sha length, FAIL stamps, footer, and main() end to end in a temp repo + worktree
  assert.equal(ok('I would say VERDICT: PASS sha=abcdef1'), null, 'anchored at the start');
  assert.equal(ok('VERDICT: PASS sha=abcdef1 pending'), null, 'anchored at the end');
  assert.equal(ok('VERDICT: PASS sha=' + 'a'.repeat(41)), null, 'sha longer than 40');
  assert.equal(ok('VERDICT: PASS sha=abcdef'), null, 'sha shorter than 7');
  assert.deepEqual(ok('VERDICT: fail sha=abcdef1.'), { verdict: 'FAIL', sha: 'abcdef1' }, 'lower-case verdict, trailing dot');
  assert.equal(handle({ hook_event_name: 'SubagentStop', agent_type: 'ts3-rule-reviewer', last_assistant_message: 'x\nVERDICT: FAIL sha=abcdef2' }, w), null);
  assert.deepEqual(saved, ['abcdef1PASS', 'abcdef2FAIL'], 'a FAIL verdict is stamped as FAIL');
  assert.match(JSON.stringify(handle({ hook_event_name: 'SubagentStart', agent_type: 'ts3-lean' }, w)), /main checkout/, 'standard footer for every agent');
  { const fs = process.getBuiltinModule('node:fs') as typeof import('node:fs'), os = process.getBuiltinModule('node:os') as typeof import('node:os');
    const cp = process.getBuiltinModule('node:child_process') as typeof import('node:child_process');
    const d = fs.realpathSync(fs.mkdtempSync(join(os.tmpdir(), 'rrstamp-'))), main = join(d, 'main'), wt = join(d, 'wt');
    const g = (cwd: string, ...a: string[]) => execFileSync('git', ['-C', cwd, '-c', 'user.name=t', '-c', 'user.email=t', ...a], { encoding: 'utf8', windowsHide: true }).trim();
    try {
      fs.mkdirSync(main); g(main, 'init', '-q'); fs.writeFileSync(join(main, 'f'), 'x'); g(main, 'add', 'f'); g(main, 'commit', '-q', '-m', 'c');
      g(main, 'worktree', 'add', '-q', '--detach', wt);
      const full = g(main, 'rev-parse', 'HEAD'), tree = g(main, 'rev-parse', 'HEAD^{tree}');
      const hook = (input: string) => cp.spawnSync(process.execPath, [import.meta.filename], { input, encoding: 'utf8', windowsHide: true });
      const stop = (msg: string) => hook(JSON.stringify({ hook_event_name: 'SubagentStop', agent_type: 'ts3-rule-reviewer', last_assistant_message: msg, cwd: wt }));
      let r = stop(`VERDICT: FAIL sha=${full.slice(0, 9)}`);
      assert.equal(r.status, 0); assert.equal(r.stdout, '', 'a resolvable sha: no block');
      const st = JSON.parse(fs.readFileSync(stampPath(main, full), 'utf8'));
      assert.equal(st.verdict, 'FAIL'); assert.equal(st.sha, full, 'stamp holds the full sha, in the main checkout, named by the full sha');
      assert.ok(!fs.existsSync(join(wt, 'probe-out')), 'nothing written in the worktree');
      r = stop(`VERDICT: PASS sha=${tree.slice(0, 9)}`);
      assert.match(r.stdout, /"decision":"block"/, 'a tree sha is not a commit'); assert.ok(!fs.existsSync(stampPath(main, tree)));
      for (const bad of ['not json', 'null']) { r = hook(bad); assert.equal(r.status, 0, `fails open on ${bad}`); assert.equal(r.stdout, ''); }
    } finally { fs.rmSync(d, { recursive: true, force: true }); } }
  assert.ok(stampPath('/m', 'abc').endsWith('probe-out/gate/abc.review.json') || stampPath('/m', 'abc').endsWith('probe-out\\gate\\abc.review.json'));
  console.log('rule-review-stamp self-check ok');
}
if (process.argv.includes('--self-check')) selfCheck(); else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) main();
