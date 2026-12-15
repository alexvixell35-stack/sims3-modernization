// Which script does a node process really run? Decided by the script argument, never by text elsewhere in the command line: on 2026-12-13
// `gate-check.ts --run-mutants tools/harness/queue.ts` and a waitfor pattern counted as a running queue and held a chain for 4 minutes.
// Pure: no process list here (the callers read it: track.ts, status.ts, queue.ts, waitfor.ts, idle-watchdog.ts, player-baseline.ts).
//   node tools/harness/proc-role.ts --self-check
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';

export const argv = (cmd: string) => [...cmd.matchAll(/(?:"[^"]*"|[^\s"])+/g)].map(m => m[0].replace(/"/g, ''));
// node options whose value is the next argument; every other option is a flag or --name=value
const VALUE = /^(-r|-C|--(?:require|import|loader|experimental-loader|conditions|env-file|env-file-if-exists|input-type|disable-warning|watch-path|inspect-port))$/;
const INLINE = /^(-e|-p|-pe|--eval|--print)(=|$)/;
const SCRIPT = /\.[cm]?[jt]s$/i;
// index of the script in a node command line; -1 = none (inline code, bare node), undefined = cannot tell
export function scriptIndex(a: string[]): number | undefined {
  for (let i = 1; i < a.length; i++) {
    if (INLINE.test(a[i])) return -1;
    if (a[i] === '--') return i + 1 < a.length ? i + 1 : -1;
    if (VALUE.test(a[i])) { i++; continue; }
    if (a[i].startsWith('-')) continue;
    return SCRIPT.test(a[i]) ? i : undefined; // the value of an option this list does not know
  }
  return -1;
}
// true when the node process runs a script called <name>.ts (any folder: started from tools/harness it is a bare name).
// Unsure (value of an unknown option, unbalanced quotes) falls back to the text, so a real one is never missed.
export function runsScript(cmd: string, ...names: string[]): boolean {
  const any = `(?:${names.join('|')})\\.ts`;
  if (!new RegExp(`(^|[\\s"'\\\\/])${any}(?=$|[\\s"'])`, 'i').test(cmd)) return false;
  if ((cmd.match(/"/g) ?? []).length % 2) return true;
  const a = argv(cmd), i = scriptIndex(a);
  if (i === undefined) return true;
  return i >= 0 && new RegExp(`(^|[\\\\/])${any}$`, 'i').test(a[i]);
}
// a queue run that can touch the game: --self-check and --dry-run as arguments of their own do not
export const runsQueue = (cmd: string) => runsScript(cmd, 'queue') && !argv(cmd).some(x => x === '--self-check' || x === '--dry-run');

// running queues of a process list, without the caller's own pids
export const isQueue = (p: { name: string; cmd: string }) => /^node(\.exe)?$/i.test(p.name) && runsQueue(p.cmd);
export const otherQueues = (ps: { pid: number; name: string; cmd: string }[], mine: number[]) => ps.filter(p => !mine.includes(p.pid) && isQueue(p)).map(p => p.pid);

// mutant: ["own pid counted", "!mine.includes(p.pid) && ", ""]
// mutant: ["shell or editor with the text counted", "/^node(\\.exe)?$/i.test(p.name) && ", ""]
// mutant: ["text anywhere counts", "return i >= 0 && new RegExp(", "return true || new RegExp("]
// mutant: ["unknown option value: queue missed", "if (i === undefined) return true;", "if (i === undefined) return false;"]
// mutant: ["unbalanced quote: queue missed", "% 2) return true;", "% 2) return false;"]
// mutant: ["option value taken as the script", "if (VALUE.test(a[i])) { i++; continue; }", ""]
// mutant: ["inline code read as a script", "if (INLINE.test(a[i])) return -1;", ""]
// mutant: ["end of options ignored", "return i + 1 < a.length ? i + 1 : -1;", "return -1;"]
// mutant: ["self-check counts as a run", "x === '--self-check' || ", ""]
// mutant: ["dry run counts as a run", " || x === '--dry-run'", ""]
// mutant: ["quoted path split at spaces", "(?:\"[^\"]*\"|[^\\s\"])+/g", "[^\\s]+/g"]
function selfCheck() {
  const yes = (c: string) => assert.equal(runsQueue(c), true, c), no = (c: string) => assert.equal(runsQueue(c), false, c);
  // a real queue, every way it is started
  yes('node tools/harness/queue.ts tools/harness/queues/a.json'); yes('node --no-warnings tools/harness/queue.ts --queue a.json');
  yes('"C:\\Program Files\\nodejs\\node.exe" tools\\harness\\queue.ts q.json --only a'); yes('node queue.ts queues/a.json'); yes('node ../queue.ts a.json');
  yes('node C:/r/.claude/worktrees/lane-1/tools/harness/queue.ts q.json'); yes('"C:\\a b\\node.exe" "C:\\a b\\tools\\harness\\queue.ts" q.json'); // worktree, spaces
  yes('node --import ./x.ts tools/harness/queue.ts q.json'); yes('node -- tools/harness/queue.ts q.json'); yes('node --env-file=.env tools/harness/queue.ts q.json');
  yes('node tools/harness/queue.ts --restore-content'); yes('node tools/harness/queue.ts q--dry-run.json');
  yes('node --new-option 5 tools/harness/queue.ts q.json'); yes('node "C:\\x tools/harness/queue.ts q.json'); // unsure: counted
  // names it only
  no('node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts'); no('"C:\\n\\node.exe" --no-warnings C:/r/tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts');
  no('node tools/harness/waitfor.ts no-proc harness/queue.ts --timeout 4h'); no('node tools/harness/chain.ts start n tools/harness/queue.ts');
  no('node --import ./queue.ts tools/harness/status.ts'); no('node -e "run(1)" tools/harness/queue.ts');
  no('"C:\\a b\\node.exe" tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts');
  no('node tools/harness/lead-queue.ts --seed'); no('node tools/harness/queue-merge.ts a.json'); no('node'); no('');
  // no game
  no('node tools/harness/queue.ts --self-check'); no('node tools/harness/queue.ts q.json --dry-run'); no('"node" "C:\\a b\\harness\\queue.ts" "--dry-run" q.json');
  assert.ok(runsScript('node C:/r/tools/harness/chain.ts run n1', 'queue', 'chain')); assert.ok(!runsScript('node tools/x.ts chain.ts', 'queue', 'chain'));
  const P = (pid: number, cmd: string, name = 'node.exe') => ({ pid, name, cmd });
  assert.deepEqual(otherQueues([P(1, 'node tools/harness/queue.ts a.json'), P(2, 'node C:/r/.claude/worktrees/w/tools/harness/queue.ts b.json'), P(3, 'node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts'),
    P(4, 'node tools/harness/waitfor.ts no-proc harness/queue.ts'), P(5, 'node tools/harness/queue.ts --self-check'), P(6, 'node tools/harness/queue.ts a.json --dry-run'), P(7, 'node tools/harness/queue.ts smoke.json'),
    P(8, 'vim tools/harness/queue.ts', 'bash.exe'), P(9, 'node tools/harness/queue.ts c.json', 'node')], [7]), [1, 2, 9]);
  console.log('proc-role self-check ok');
}
if (process.argv.includes('--self-check') && process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) selfCheck();
