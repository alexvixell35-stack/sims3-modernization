// "tiers": [{args}, ...] on a repro.ts step (Rodney 2026-12-19, hard-coded names in clouding repros): the step runs its command with each
// tier's args in order. Tier 1 = a run-time pick by type, role or state (e.g. "@type:Vehicle", "active"); a later tier = the hard-coded
// name or id; none works = "hollow repro: no target ..." (a HOLLOW row, never a PASS, never a product FAIL). The tier used is logged.
// "optional" does not soften it: a missing target is a hollow repro, not a skipped step.
import assert from 'node:assert/strict';
export type Tier = { args?: unknown; note?: string };
type Ans = { ok: boolean; result?: unknown; error?: unknown };
export const TIER_HOLLOW = /^hollow repro: no target for /;
// mutant: ["a working tier is not used","if (r.ok) {","if (!r.ok) {"]
// mutant: ["every tier called with the first args","const r = await call(t.args);","const r = await call(tiers[0].args);"]
// mutant: ["miss texts not joined with ;","errs.join('; ')","errs.join(', ')"]
// mutant: ["empty tiers pass as a miss","if (!Array.isArray(tiers) || !tiers.length) return { ok: false,","if (!Array.isArray(tiers) || !tiers.length) return { ok: true,"]
export async function runTiers(cmd: string, tiers: Tier[], call: (args: unknown) => Promise<Ans>, log: (l: string) => void): Promise<Ans> {
  if (!Array.isArray(tiers) || !tiers.length) return { ok: false, error: `hollow repro: no target for ${cmd}: tiers is empty` };
  const errs: string[] = [];
  for (const [i, t] of tiers.entries()) {
    const r = await call(t.args);
    if (r.ok) { log(`tiers: ${cmd} tier ${i + 1} of ${tiers.length} used${t.note ? ` (${t.note})` : ''}: ${JSON.stringify(t.args ?? {}).slice(0, 200)}`); return r; }
    errs.push(`tier ${i + 1}${t.note ? ` (${t.note})` : ''}: ${String(r.error).slice(0, 160)}`);
    log(`tiers: ${cmd} tier ${i + 1} of ${tiers.length} found no target: ${String(r.error).slice(0, 160)}`);
  }
  return { ok: false, error: `hollow repro: no target for ${cmd}: ${errs.join('; ')}` };
}
if (process.argv.includes('--self-check') && /tiers.ts$/.test(process.argv[1] ?? '')) {
  const lines: string[] = [], log = (l: string) => lines.push(l);
  const mk = (ok: Record<string, boolean>) => async (a: any) => ok[a.sim] ? { ok: true, result: a.sim } : { ok: false, error: `no Sim named ${a.sim}` };
  // tier 1 works: tier 2 never called
  let r = await runTiers('cancel_interactions', [{ args: { sim: 'active' }, note: 'role' }, { args: { sim: 'Nick Alto' } }], mk({ active: true, 'Nick Alto': true }), log);
  assert.deepEqual([r.ok, r.result], [true, 'active']); assert.match(lines.at(-1)!, /tier 1 of 2 used \(role\)/);
  // tier 1 misses, the hard-coded tier answers
  r = await runTiers('cancel_interactions', [{ args: { sim: 'x' } }, { args: { sim: 'Nick Alto' } }], mk({ 'Nick Alto': true }), log);
  assert.deepEqual([r.ok, r.result], [true, 'Nick Alto']); assert.match(lines.at(-1)!, /tier 2 of 2 used/);
  // both miss: hollow, text names both errors
  r = await runTiers('cancel_interactions', [{ args: { sim: 'x' } }, { args: { sim: 'y' } }], mk({}), log);
  assert.equal(r.ok, false); assert.match(String(r.error), TIER_HOLLOW); assert.match(String(r.error), /tier 1: no Sim named x; tier 2: no Sim named y/);
  assert.match(String(r.error), /^hollow repro: /);
  assert.ok(!TIER_HOLLOW.test('FAIL: step failed') && !TIER_HOLLOW.test('hollow repro: no lot'));
  const empty = await runTiers('c', [], mk({}), log); assert.equal(empty.ok, false); assert.match(String(empty.error), TIER_HOLLOW);
  console.log('tiers self-check ok');
}
