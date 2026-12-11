// recloud_all repro step (docs/270 §43): re-cloud every eligible loaded lot at runtime, one "recloud" op at a time (the managed op
// takes one lot: changed lots first, then lots with a born baseline, then the rest; RecloudPick in CloudedRecloud.cs), until it
// answers "REFUSED no lot RecloudDecide accepts". Used to build snapshot S2 (= S1 + every eligible lot clouded at runtime).
//   args: { max?: lots (default 400), lotS?: s per op (default 90), pollS?: s (default 2) }
//   result: "recloud_all: out <n> lots, refused <r>, stop: <last answer>"; a FAIL/threw answer, a stall or no stop line -> ok false
//   node tools/harness/recloud-all.ts --self-check
import assert from 'node:assert/strict';

type AgRes = { ok: boolean; result?: any; error?: string };
export type Deps = { ag: (cmd: string, args?: object) => Promise<AgRes>; sleep: (ms: number) => Promise<void>; now: () => number; out: (l: string) => void };
const PATH = 'Ts3Fixes.Fixes.CloudedBornCheck';
const text = (r: AgRes) => typeof r.result === 'string' ? r.result : JSON.stringify(r.result ?? r.error ?? '');
export const DONE = /^recloud: REFUSED no lot RecloudDecide accepts/, OUT = /^recloud: recloud out lot=0x[0-9A-F]{16} /;

export async function recloudAll(args: { max?: number; lotS?: number; pollS?: number } = {}, d: Deps): Promise<AgRes> {
  const max = args.max ?? 400, lotMs = (args.lotS ?? 90) * 1000, poll = (args.pollS ?? 2) * 1000, call = (op: string) => d.ag('reflect_call', { path: PATH, args: [op] });
  let n = 0, refused = 0, last = '';
  for (let i = 0; i < max; i++) {
    const b = await call('recloud');
    if (!b.ok || !/^recloud: begun recloud$/.test(text(b))) return { ok: false, error: `recloud_all: op ${i + 1} not begun: ${text(b).slice(0, 300)} (out ${n})` };
    const end = d.now() + lotMs;
    for (;;) { const p = await call('recloud-poll'); last = text(p); if (p.ok && !/^recloud: running/.test(last)) break; if (d.now() > end) return { ok: false, error: `recloud_all: op ${i + 1} still running after ${lotMs / 1000} s (out ${n})` }; await d.sleep(poll); }
    if (DONE.test(last)) return { ok: true, result: `recloud_all: out ${n} lots, refused ${refused}, stop: ${last.slice(0, 200)}` };
    if (OUT.test(last)) { n++; d.out(`recloud_all: ${n}: ${last.slice(0, 160)}`); continue; }
    // shortcut: any other REFUSED answer (busy, native not live) ends the loop as a failure; a per-lot refusal would need a skip list
    return { ok: false, error: `recloud_all: op ${i + 1}: ${last.slice(0, 300)} (out ${n})` };
  }
  return { ok: false, error: `recloud_all: ${max} lots re-clouded and the op still picks one (max reached; last ${last.slice(0, 160)})` };
}

async function selfCheck() {
  const fake = (answers: string[], beginOk = true) => {
    const q = [...answers];
    let t = 0;
    const d: Deps = { now: () => t, sleep: async ms => { t += ms; }, out: () => {}, ag: async (_c, a: any) => {
      const op = a.args[0];
      if (op === 'recloud') return beginOk ? { ok: true, result: 'recloud: begun recloud' } : { ok: true, result: 'recloud: REFUSED busy with recloud:1' };
      return { ok: true, result: q.shift() ?? 'recloud: running recloud' };
    } };
    return d;
  };
  const out = (id: string) => `recloud: recloud out lot=0x${id} objects=12 census=0x0000ABCD same=0 `;
  let r = await recloudAll({}, fake([out('6C11001AFEEEF710'), 'recloud: running recloud', out('6C11001AF257C5D0'), 'recloud: REFUSED no lot RecloudDecide accepts']));
  assert.equal(r.ok, true); assert.match(r.result, /^recloud_all: out 2 lots/);
  r = await recloudAll({}, fake(['recloud: REFUSED no lot RecloudDecide accepts']));
  assert.equal(r.ok, true, 'no eligible lot: done, 0 out (the step mustMatch decides)'); assert.match(r.result, /out 0 lots/);
  r = await recloudAll({}, fake([], false));
  assert.equal(r.ok, false, 'mutation: a busy op is a failure'); assert.match(r.error!, /not begun/);
  r = await recloudAll({ lotS: 10 }, fake([]));
  assert.equal(r.ok, false, 'mutation: a stalled op fails'); assert.match(r.error!, /still running/);
  r = await recloudAll({}, fake(['recloud: FAIL threw NullReferenceException: x']));
  assert.equal(r.ok, false, 'mutation: a threw answer fails');
  r = await recloudAll({ max: 2 }, fake([out('6C11001AFEEEF710'), out('6C11001AF257C5D0')]));
  assert.equal(r.ok, false, 'mutation: max reached fails'); assert.match(r.error!, /max reached/);
  assert.ok(!OUT.test('recloud: recloud out lot=0x6C11 objects=1') && !DONE.test('recloud: REFUSED busy'));
  console.log('recloud-all self-check ok');
}
if (import.meta.main && process.argv.includes('--self-check')) await selfCheck();
