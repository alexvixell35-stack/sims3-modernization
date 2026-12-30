// Chain attention file (rules-to-code F7, hole 4 of F6): probe-out/chain/attention.json lists chain queues that need a look
// (a FAIL / HOLLOW end, a failed propagation = STALE-PIN) until verdict.ts says "needs agent: no" or a triage agent acknowledges them.
// .claude/hooks/chain-attention.ts prints "chain X: n untriaged" at session start and on every prompt while an entry is open.
//   node tools/harness/attention.ts show                 open entries
//   node tools/harness/attention.ts ack <chain>|--all    acknowledge (triaged, or a verdict of "needs agent: no")
//   node tools/harness/attention.ts --self-test
// chain.ts writes (addAttention); the file is JSON, written atomically, never read as instructions (the text is data for a human).
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { QUEUE_DIR } from './hold.ts';

export type Att = { at: string; chain: string; queue: string; kind: 'FAIL' | 'STALE-PIN'; why: string; ack?: string };
export const ATT_FILE = join(dirname(QUEUE_DIR), 'chain', 'attention.json');
const stamp = () => new Date().toISOString().slice(0, 19);

export const readAtt = (f = ATT_FILE): Att[] => { try { const j = JSON.parse(readFileSync(f, 'utf8')); return Array.isArray(j) ? j : []; } catch { return []; } };
const save = (a: Att[], f: string) => { mkdirSync(dirname(f), { recursive: true }); writeFileSync(f + '.tmp', JSON.stringify(a, null, 1)); renameSync(f + '.tmp', f); };
// one open entry per chain + queue + kind: a repeat only refreshes the text
// mutant: ["repeat opens a duplicate entry", "x.kind === kind && !x.ack)", "x.kind === kind && false)"]
// mutant: ["ack ignores the chain", "(chain === '--all' || x.chain === chain)", "(true)"]
// mutant: ["ack count not counted", "x.ack = stamp(); n++;", "x.ack = stamp();"]
export function addAttention(chain: string, queue: string, kind: Att['kind'], why: string, f = ATT_FILE): void {
  const a = readAtt(f), old = a.find(x => x.chain === chain && x.queue === queue && x.kind === kind && !x.ack);
  if (old) { old.why = why.slice(0, 300); old.at = stamp(); } else a.push({ at: stamp(), chain, queue, kind, why: why.slice(0, 300) });
  save(a.slice(-200), f);
}
export function ackAttention(chain: string | '--all', f = ATT_FILE): number {
  const a = readAtt(f); let n = 0;
  for (const x of a) if (!x.ack && (chain === '--all' || x.chain === chain)) { x.ack = stamp(); n++; }
  if (n) save(a, f); return n;
}
export const openByChain = (a: Att[]): Map<string, Att[]> => { const m = new Map<string, Att[]>(); for (const x of a) if (!x.ack) m.set(x.chain, [...(m.get(x.chain) ?? []), x]); return m; };

function selfTest() {
  const d = mkdtempSync(join(tmpdir(), 'attention-')), f = join(d, 'chain', 'attention.json');
  try {
    assert.deepEqual(readAtt(f), [], 'missing file = empty');
    addAttention('c1', 'qa', 'FAIL', 'exit 1', f); addAttention('c1', 'qa', 'FAIL', 'exit 3', f); addAttention('c1', 'qa', 'STALE-PIN', 'WARNING', f); addAttention('c2', 'qb', 'FAIL', 'x', f);
    assert.equal(readAtt(f).length, 3, 'a repeat of chain+queue+kind only refreshes'); assert.equal(readAtt(f)[0].why, 'exit 3');
    assert.deepEqual([...openByChain(readAtt(f))].map(([k, v]) => [k, v.length]), [['c1', 2], ['c2', 1]]);
    assert.equal(ackAttention('c1', f), 2); assert.equal(ackAttention('c1', f), 0, 'already acknowledged'); assert.deepEqual([...openByChain(readAtt(f)).keys()], ['c2']);
    addAttention('c1', 'qa', 'FAIL', 'again', f); assert.equal(openByChain(readAtt(f)).get('c1')!.length, 1, 'a new failure after an ack opens a new entry');
    assert.equal(ackAttention('--all', f), 2); assert.equal(openByChain(readAtt(f)).size, 0);
    writeFileSync(f, '{not json'); assert.deepEqual(readAtt(f), [], 'garbage = empty, never throws'); addAttention('c3', 'q', 'FAIL', 'y', f); assert.equal(readAtt(f).length, 1);
    assert.ok(existsSync(f) && !existsSync(f + '.tmp'));
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('attention self-test ok');
}

if (process.argv[1] && process.argv[1].replace(/\\/g, '/').endsWith('tools/harness/attention.ts')) {
  const [cmd, arg] = process.argv.slice(2);
  if (cmd === '--self-test') selfTest();
  else if (cmd === 'ack' && arg) console.log(`acknowledged ${ackAttention(arg)} entries of ${arg}`);
  else if (cmd === 'show') { const o = readAtt().filter(x => !x.ack); console.log(o.length ? o.map(x => `${x.chain}/${x.queue}: ${x.kind} ${x.why} (${x.at})`).join('\n') : 'no open entries'); }
  else { console.error('usage: attention.ts show | ack <chain>|--all | --self-test'); process.exit(2); }
}
