// repro.ts step "recloud_free" {path, op, accept, maxS?}: asks for one re-cloud and removes the NPC visits that refuse it, so a
// repro reaches its own check (docs/handoff/clouding-gap-repros-1219.md). A blocker that stays is "hollow: ...", never a pass.
//   Blockers: "a role, situation or service refers to the lot" (visits on that lot) and "a Sim a running situation names routes to
//   the lot: sim=X" (X's visit, on the lot of its last "desimrefs: kept" line). Both go through the agent command situation_clear,
//   which ends VisitSituation only and refuses household, selected and unknown-scope Sims and every NpcParty.
//   A party is never ended. Its Sim refuses the lot only while it routes there or near it, so the step asks again every second or
//   two, to hit a moment between two routes, until maxS (default 60 s), then hollow with the number of asks.
//   "a tied Sim routes to the lot: sim=X" or "a tied Sim uses T: X (retry)" (clouddesimtied: a pregnant NPC, or one tied to the household): its queue is cancelled with the
//   agent command cancel_interactions, then the step asks again. A name in household_where is never cancelled: hollow.
//   "recloud: REFUSED busy with X" (another re-cloud holds the single slot): wait 1 s and ask again until maxS, then hollow naming X.
//   A clear situation_clear refuses (the blocker's lot or Sim is household or unknown scope) on a "recloud:a,b,.." list: that home goes
//   last and the next one is asked, each home once; a single lot, or every home refused, is hollow naming each refusal.
//   Except a routing NPC whose situation is no visit on a lot without household (GoHereWithSituation or GroupingSituation on a
//   community lot, lines of 12-19 and 12-21): situation_clear has nothing to end, so its queue is cancelled (never a household_where name), 2x per home, then rotate.
//   A refused route blocker on a single lot ("(retry)") ends nothing and is asked again each second until maxS.
//   "REFUSED frozen lot cancelled (guard-E<n>)" (docs/402 G1: an outside placement, parenting or move-in hit the lot in the F freeze)
//   or "(first-npc-move-in-lot)" (EA's NPC move-in pick) leaves the lot live: asked again like the transient ones, TRANSIENT_TRIES
//   asks; a "(household)" cancel is not (FarLotExempt: a household, selected or unknown-scope Sim reads the lot).
//   clearKept (a control step, after the tie under test is cleared): "a household lives here (desim kept: keep X; ...)" where X's
//   last "desimrefs: kept" line names a situation is cleared as a route blocker (X's visit, situation_clear refuses household);
//   without clearKept that refusal is the answer under test (gap2-claims-tied 12-19: Erin's visit kept host Jamie Jolina).
//   "native begin -7" (clouded.cpp: a page-in in flight, lot already out or set full) and "desim kept: desim in flight N" clear on
//   a later ask: the same home is asked again after 3 s, up to 3 times, then (on a list) it goes last and the next home is asked.
//   settleS (gap2-far-away 12-20): an out home whose resident is on or heading to it pages back in by design (CloudedBorn must-load,
//   UnloadDesim.cs:113/120); the step waits settleS after "recloud out lot=X" and, on "recloud in-why lot=X" in the log, asks the
//   next home of the list, each home once. Every home tried: the last answer goes to accept, as before (the repro's gate counts).
//   clearKept, keep line with no "desimrefs: kept" line (a Sim ClearArea keeps on the lot, e.g. a pregnant guest, savematrix-slot 12-19:
//   "desim kept: keep Cora Francisco; " 8x): sim_go_home on that Sim (household_where members and unknown scope refused: hollow), ask again.
//   A "(retry)" refusal that accept does not take (route cancel in flight, desim in flight) is asked again after 1 s until maxS.
//   held (a repro with recloud-quithold on): the job stays "running" after its first slice, so recloud-quitstate is asked too and its
//   "quitstate lot=X at=N" line with N > 0 (the drop began) is the answer.
//   Answers "recloud: ..." when it matches accept. node tools/harness/recloud-free.ts --self-check
import { strict as assert } from 'node:assert';

export interface FreeIO { ag(cmd: string, args?: object, timeoutS?: number): Promise<any>; sleep(ms: number): Promise<unknown>; now(): number; out(l: string): void; log(): string } // selftest-pure-ok: interface only, the caller passes the clock
const ON_LOT = /^recloud: recloud refused lot=(0x[0-9A-F]{16}): a role, situation or service refers to the lot/;
const ROUTES = /^recloud: recloud refused lot=0x[0-9A-F]{16}: a Sim a running situation names routes to the lot: sim=(.+?) route=/;
const TIED = /^recloud: recloud refused lot=0x[0-9A-F]{16}: a tied Sim routes to the lot: sim=(.+?) route=/;
const KEPT = /^recloud: recloud refused lot=0x[0-9A-F]{16}: a household lives here \(desim kept: keep (.+?); /;
const TIED_USES = /^recloud: recloud refused lot=0x[0-9A-F]{16}: a tied Sim uses \S+: (.+?) \(retry\)/; // the same tie, found on the Sim's object instead of its route
const RETRY = /^recloud: recloud refused lot=0x[0-9A-F]{16}: .*\(retry\)$/;
const POLL = { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: ['recloud-poll'] }, QUIT = { ...POLL, args: ['recloud-quitstate'] };
const PARTY_MS = 1000; // a party names its Sim the whole time: only the end of the route helps, so ask often
const KEEP_MEMO_MS = 6000; // DH.kKeepMemoS is 5 s: an earlier "keeps" answer is reused that long
export const TRANSIENT = /^recloud: recloud refused lot=(0x[0-9A-F]{16}): (native begin -7 |a household lives here \(desim kept: desim in flight \d+\))/;
// docs/402 G1 (c): the guard cancels the F freeze, the lot stays live and is asked again like TRANSIENT
// mutant: ["an npc pick cancel is the answer", "|first-npc-move-in-lot)\\)$/", ")\\)$/"]
export const GUARD = /^recloud: REFUSED frozen lot cancelled \((guard-E\d+|first-npc-move-in-lot)\)$/;
const TRANSIENT_TRIES = 3, TRANSIENT_MS = 3000, CANCEL_TRIES = 2;
// page-in lines of a lot ('recloud in-why lot=X why=...'): their count and the newest reason
export const inWhy = (log: string, lot: string) => { const m = [...log.matchAll(new RegExp(`recloud in-why lot=${lot} why=([^\r\n]*)`, 'g'))]; return { n: m.length, why: m.at(-1)?.[1] ?? '?' }; };

export function keptAt(log: string, sim: string): { type: string; lot: string } | null {
  let r: { type: string; lot: string } | null = null;
  for (const m of log.matchAll(/desimrefs: kept sim=(.+?) situation=(\S+) lot=(0x[0-9A-F]{16}) /g)) if (m[1] === sim) r = { type: m[2], lot: m[3] };
  return r;
}

export async function recloudFree(a: { path: string; op: string; accept: string; maxS?: number; clearKept?: boolean; settleS?: number; held?: boolean; alreadyOut?: boolean }, io: FreeIO): Promise<{ ok: boolean; result?: string; error?: string }> {
  const end = io.now() + (a.maxS ?? 60) * 1000, hollow = (why: string) => ({ ok: false, error: `hollow: ${why}` });
  let last = 'no answer', why = '', asks = 0, holder = '', op = a.op;
  const skipped: string[] = [];
  let tries = 0, snap = '';
  const cancels = new Map<string, number>(); // routing NPC cancels per home (lot without household)
  // the home that answered goes last and the next one is asked; false when every home of the list was tried once
  const rotate = (lot: string, why: string) => {
    const ids = op.startsWith('recloud:') ? op.slice(8).split(',') : [];
    // mutant: ["a rotation runs without bound", "skipped.length + 1 >= ids.length", "false"]
    if (!ids.includes(lot) || skipped.length + 1 >= ids.length) return false;
    skipped.push(`${lot} ${why}`); op = `recloud:${[...ids.filter(i => i !== lot), lot].join(',')}`; tries = 0;
    io.out(`recloud_free skip: ${lot} (${why}), next home ${op.slice(8, 26)}`);
    return true;
  };
  while (io.now() < end) {
    const b = await io.ag('reflect_call', { path: a.path, args: [op] });
    // another re-cloud holds the single slot (the release ep-venue job retries and frees it between tries): wait, then ask again
    // mutant: ["a busy slot ends the step at once", "if (busy) {", "if (false) {"]
    const busy = /^(?:armed: )?recloud: REFUSED busy with (\S+)/.exec(String(b?.result))?.[1];
    if (busy) { holder = busy; await io.sleep(1000); continue; } // selftest-pure-ok: injected clock, the self-check passes a fake one
    holder = '';
    if (!b?.ok || !/recloud: begun /.test(String(b.result))) return hollow(`re-cloud not begun: ${b?.result ?? b?.error}`);
    asks++; if (a.settleS) snap = io.log();
    do {
      await io.sleep(1000); last = String((await io.ag('reflect_call', POLL))?.result ?? 'no answer'); // selftest-pure-ok: injected clock, the self-check passes a fake one
      // mutant: ["a held drop is never seen", "if (a.held && /^recloud: running /.test(last))", "if (false)"]
      if (a.held && /^recloud: running /.test(last)) { const q = String((await io.ag('reflect_call', QUIT))?.result); if (/^recloud: quitstate lot=0x[0-9A-F]{16} at=[1-9]/.test(q)) { last = q; break; } }
    } while (!/^recloud: (recloud (out|refused) |REFUSED|FAIL)/.test(last) && io.now() < end);
    const tr = TRANSIENT.exec(last);
    // mutant: ["a transient refusal is the answer", "if (tr || GUARD.test(last)) {", "if (GUARD.test(last)) {"]
    // mutant: ["a guard cancel is the answer", "if (tr || GUARD.test(last)) {", "if (tr) {"]
    if (tr || GUARD.test(last)) {
      if (++tries < TRANSIENT_TRIES) { io.out(`recloud_free transient: ${last} | ask again (${tries})`); await io.sleep(TRANSIENT_MS); continue; } // selftest-pure-ok: injected clock, the self-check passes a fake one
      if (tr && rotate(tr[1], tr[2].trim())) continue;
    }
    const tied = TIED.exec(last)?.[1] ?? TIED_USES.exec(last)?.[1];
    if (tied) {
      const members = (await io.ag('household_where'))?.result?.members;
      // mutant: ["a household Sim is cancelled", "members.some((m: any) => m.name === tied)", "false"]
      if (!members?.length || members.some((m: any) => m.name === tied)) return hollow(`${last}; not cancelled: ${members?.length ? 'a household Sim' : 'household unknown'}`);
      const c = await io.ag('cancel_interactions', { sim: tied });
      if (!c?.ok) return hollow(`${last}; cancel_interactions: ${c?.error}`);
      io.out(`recloud_free tied: ${last} | queue cancelled`);
      why = 'tied Sim, queue cancelled each ask';
      continue;
    }
    const onLot = ON_LOT.exec(last);
    // mutant: ["a kept Sim is cleared without clearKept", "a.clearKept ? KEPT.exec(last)", "KEPT.exec(last)"]
    const routes = ROUTES.exec(last) ?? (a.clearKept ? KEPT.exec(last) : null);
    // mutant: ["a blocked re-cloud passes", "if (!onLot && !routes)", "if (true)"]
    // mutant: ["a retry refusal ends the step", "RETRY.test(last) && !new RegExp(a.accept).test(last)", "false"]
    const already = a.alreadyOut && /REFUSED lot (0x[0-9A-F]{16}) is clouded already/g;
    const out1 = already && [...last.matchAll(already)].find(m => op.startsWith('recloud:') && op.slice(8).split(',').includes(m[1]))?.[1];
    if (out1) return { ok: true, result: last };
    if (!onLot && !routes && (RETRY.test(last) || /^recloud: REFUSED every candidate/.test(last)) && !new RegExp(a.accept).test(last)) { why = 'retry refusal'; await io.sleep(1000); continue; } // selftest-pure-ok: injected clock
    if (!onLot && !routes) {
      const out = /^recloud: recloud out lot=(0x[0-9A-F]{16})/.exec(last)?.[1];
      if (out && a.settleS) {
        await io.sleep(a.settleS * 1000); // selftest-pure-ok: injected clock, the self-check passes a fake one
        const now = inWhy(io.log(), out);
        // mutant: ["a home that paged back in counts", "now.n > inWhy(snap, out).n", "false"]
        if (now.n > inWhy(snap, out).n && rotate(out, `paged back in: ${now.why}`)) continue;
      }
      return new RegExp(a.accept).test(last) ? { ok: true, result: last } : hollow(`${last} (accept ${a.accept})`);
    }
    const at = onLot ? { type: '?', lot: onLot[1] } : keptAt(io.log(), routes![1]);
    const keptOnly = !at && !onLot && !ROUTES.test(last) ? routes![1] : '';
    if (keptOnly) {
      const members = (await io.ag('household_where'))?.result?.members;
      // mutant: ["a kept household Sim is sent home", "members.some((m: any) => m.name === keptOnly)", "false"]
      if (!members?.length || members.some((m: any) => m.name === keptOnly)) return hollow(`${last}; not sent home: ${members?.length ? 'a household Sim' : 'household unknown'}`);
      const g = await io.ag('sim_go_home', { sim: keptOnly });
      if (!g?.ok) return hollow(`${last}; sim_go_home: ${g?.error}`);
      io.out(`recloud_free kept: ${last} | ${keptOnly} sent home ${JSON.stringify(g.result)}`);
      why = 'kept Sim sent home each ask'; await io.sleep(KEEP_MEMO_MS); continue; // selftest-pure-ok: injected clock
    }
    if (!at) {
      // a list: that home goes last, the next is asked (gap2 rerun12 12-21: Hank Goddard on lot 0x6C11001B58EF05C0, no kept line)
      const lot = /^recloud: recloud refused lot=(0x[0-9A-F]{16})/.exec(last)?.[1], r = `no "desimrefs: kept" line names the Sim's situation`;
      // mutant: ["an unnamed situation ends a list at once", "lot && rotate(lot, `${routes![1]}: ${r}`)", "false"]
      if (lot && rotate(lot, `${routes![1]}: ${r}`)) continue;
      return hollow(skipped.length ? `every home blocked: ${[...skipped, `${last}; ${r}`].join('; ')}` : `${last}; ${r}`);
    }
    const args = { lot: at.lot, ...(routes ? { sim: routes[1] } : {}) };
    const p = (await io.ag('situation_clear', { ...args, poll: true }));
    if (!p?.ok) return hollow(`situation_clear: ${p?.error}`);
    io.out(`recloud_free blocked: ${last} | ${at.type} ${JSON.stringify(p.result).slice(0, 600)}`);
    const party = /Party/.test(at.type) || (p.result.listed_types ?? []).some((t: string) => /Party/.test(t));
    why = `${at.type} listed ${JSON.stringify(p.result.listed_types)}`;
    if (!party) {
      // mutant: ["a refused clear is ignored", "if (p.result.refused !== 0", "if (false"]
      if (p.result.refused !== 0 || p.result.errors !== 0) {
        // a blocker we may not end (household or unknown-scope lot, e.g. a GoHereWithSituation on a community venue, gap2-far-away
        // 12-19): the refused home goes last and the next home of the list is asked; every home refused once = hollow naming each
        const r = `situation_clear refused: ${JSON.stringify(p.result.refused_why)} ${JSON.stringify(p.result.errors_what)}`;
        const lot = /^recloud: recloud refused lot=(0x[0-9A-F]{16})/.exec(last)?.[1];
        // a routing NPC whose situation is no visit and sits on a lot nobody lives on (gap2-far-away 12-19: GoHereWithSituation on
        // a community lot; rerun14 12-21: GroupingSituation at a gym, found 0, one Sim blocked all homes): situation_clear has nothing to end, so its queue is cancelled like a tied
        // Sim's and the home asked again, CANCEL_TRIES per home, then it goes last. A household name is never cancelled.
        const noHh = ROUTES.test(last) && p.result.found === 0 && p.result.errors === 0 && p.result.refused_why?.every((w: string) => w === 'lot: unknown scope (no household)');
        // mutant: ["a routing NPC on a community lot is never cancelled", "noHh && (cancels.get(lot!) ?? 0) < CANCEL_TRIES", "false"]
        if (noHh && (cancels.get(lot!) ?? 0) < CANCEL_TRIES) {
          const members = (await io.ag('household_where'))?.result?.members;
          // mutant: ["a household Sim on a community lot is cancelled", "!members?.length || members.some((m: any) => m.name === routes![1])", "false"]
          if (!members?.length || members.some((m: any) => m.name === routes![1])) return hollow(`${last}; ${r}; not cancelled: ${members?.length ? 'a household Sim' : 'household unknown'}`);
          const c = await io.ag('cancel_interactions', { sim: routes![1] });
          if (!c?.ok) return hollow(`${last}; cancel_interactions: ${c?.error}`);
          cancels.set(lot!, (cancels.get(lot!) ?? 0) + 1);
          io.out(`recloud_free routing: ${last} | ${at.type} on a lot without household, queue cancelled (${cancels.get(lot!)})`);
          // the situation runs on and may push a new route: ask soon. The keep memo is read only for a Sim that still routes
          await io.sleep(PARTY_MS); // selftest-pure-ok: injected clock, the self-check passes a fake one
          continue;
        }
        // a "route=... (retry)" blocker on a single lot (savematrix-slot rerun3 12-19: Agnes Crumplebottom's GoHereWithSituation on no lot,
        // refused as unknown scope): nothing is ended, the step asks again like for a party until maxS (the route ends on its own)
        // mutant: ["a refused route blocker ends the step", "if (!op.includes(',') && ROUTES.test(last) && RETRY.test(last))", "if (false)"]
        if (!op.includes(',') && ROUTES.test(last) && RETRY.test(last)) { why = `route blocker refused, asked again: ${r}`; await io.sleep(PARTY_MS); continue; } // selftest-pure-ok: injected clock
        if (!lot || !rotate(lot, r)) return hollow(skipped.length ? `every home blocked: ${[...skipped, `${lot} ${r}`].join('; ')}` : r);
        continue;
      }
      if (p.result.found === 0 && onLot) return hollow(`${last}; no visit on the lot (a role, a service request or ${why})`);
      const c = await io.ag('situation_clear', args), x = c?.result;
      // mutant: ["a visit that stays counts as ended", "x.still_listed !== 0", "false"]
      if (!c?.ok || x.refused !== 0 || x.errors !== 0 || x.still_listed !== 0 || x.exited !== x.found) return hollow(`visit not ended: ${JSON.stringify(x ?? c?.error).slice(0, 600)}`);
      io.out(`recloud_free cleared: lot=${at.lot} found=${x.found} exited=${x.exited} listed=${x.listed} guests=${x.guests_on_lot}`);
    }
    // mutant: ["asks again inside the 5 s keep memo", "party ? PARTY_MS : KEEP_MEMO_MS", "PARTY_MS"]
    // mutant: ["a party is asked as rarely as a visit", "party ? PARTY_MS : KEEP_MEMO_MS", "KEEP_MEMO_MS"]
    if (routes) await io.sleep(party ? PARTY_MS : KEEP_MEMO_MS); // selftest-pure-ok: injected clock, the self-check passes a fake one
  }
  if (holder) return hollow(`slot held by ${holder} for ${a.maxS ?? 60} s`);
  return hollow(`still blocked after ${a.maxS ?? 60} s, ${asks} asks: ${last}; ${why}`);
}

async function selfCheck() {
  const L = '0x6C11001CBF267060', H = '0x6C11001CBE300EE0';
  const out = `recloud: recloud out lot=${L} objects=3`, ref = `recloud: recloud refused lot=${L}: a role, situation or service refers to the lot`;
  const near = `recloud: recloud refused lot=${L}: a Sim a running situation names routes to the lot: sim=Xander Clavell route=near (retry)`;
  const kept = (t: string) => `ts3fixes: desimrefs: kept sim=Xander Clavell situation=${t} lot=${H} home=1\n`;
  const ok = { found: 1, exited: 1, still_listed: 0, refused: 0, refused_why: [], errors: 0, errors_what: [], listed: 1, listed_types: ['VisitSituation'], guests_on_lot: 1 };
  const run = async (answers: string[], o: { clear?: object; log?: string | (() => string); settleS?: number; held?: boolean; quit?: string[]; accept?: string; members?: object[]; begins?: string[]; op?: string; clearKept?: boolean; alreadyOut?: boolean } = {}) => {
    let t = 0, i = -1; const calls: any[] = [], asked: number[] = [], ops: string[] = [];
    const r = await recloudFree({ path: 'P', op: o.op ?? 'op', accept: o.accept ?? '^recloud: recloud out ', maxS: 30, clearKept: o.clearKept, settleS: o.settleS, held: o.held, alreadyOut: o.alreadyOut }, { now: () => t, out: () => {}, log: () => typeof o.log === 'function' ? o.log() : o.log ?? '', sleep: async ms => { t += ms; },
      ag: async (cmd, args: any) => {
        if (cmd === 'situation_clear') { calls.push(args); return { ok: true, result: { ...ok, ...o.clear, ...(args.poll ? { exited: 0 } : {}) } }; }
        if (cmd === 'household_where') return { ok: true, result: { members: o.members ?? [{ name: 'Nick Alto' }] } };
        if (cmd === 'cancel_interactions') { calls.push(args); return { ok: true }; }
        if (cmd === 'sim_go_home') { calls.push({ home: args.sim }); return { ok: true, result: { queued: true } }; }
        if (args.args[0] === 'recloud-quitstate') return { ok: true, result: o.quit?.shift() ?? 'recloud: quitstate lot=0x0000000000000000 at=0 hold=1' };
        if (args.args[0] === 'recloud-poll') return { ok: true, result: answers[Math.min(i, answers.length - 1)] };
        if (o.begins?.length) return { ok: true, result: o.begins.shift() };
        i++; asked.push(t); ops.push(args.args[0]); return { ok: true, result: 'recloud: begun op' };
      } });
    return { r, calls, asked, ops };
  };
  let x = await run([out]); assert.equal(x.r.result, out); assert.equal(x.calls.length, 0, 'nothing blocked, nothing cleared');
  x = await run([ref, out]); assert.equal(x.r.result, out); assert.deepEqual(x.calls, [{ lot: L, poll: true }, { lot: L }]);
  x = await run([ref], { accept: '^recloud: recloud (out|refused) lot=' }); assert.match(x.r.error!, /^hollow: still blocked/, 'a blocker never matches accept');
  x = await run([ref], { clear: { refused: 1, refused_why: ['household'] } }); assert.match(x.r.error!, /^hollow: situation_clear refused/); assert.equal(x.calls.length, 1, 'a refusal ends nothing');
  x = await run([ref], { clear: { found: 0, listed_types: [] } }); assert.match(x.r.error!, /no visit on the lot/);
  x = await run([ref, out], { clear: { still_listed: 1 } }); assert.match(x.r.error!, /^hollow: visit not ended/);
  x = await run([near, out], { log: kept('VisitSituation') }); assert.equal(x.r.result, out); assert.deepEqual(x.calls[1], { lot: H, sim: 'Xander Clavell' }); assert.ok(x.asked[1] - x.asked[0] > 5000, 'past the keep memo');
  x = await run([near], { log: kept('NpcParty') }); assert.match(x.r.error!, /^hollow: still blocked.*NpcParty/); assert.ok(x.calls.every(c => c.poll), 'a party is never cleared');
  x = await run([near, near, near, out], { log: kept('NpcParty') }); assert.equal(x.r.result, out, 'the party Sim stopped routing: the lot goes out'); assert.ok(x.calls.every(c => c.poll)); assert.ok(x.asked[1] - x.asked[0] < 5000, 'a party is asked often');
  x = await run([near]); assert.match(x.r.error!, /no "desimrefs: kept" line/);
  // real line, gap2 rerun12 2026-12-21 (job log 08:01:34): no kept line names Hank's situation; on a list the next home is asked
  const P = '0x6C11001B58EF05C0', hank = `recloud: recloud refused lot=${P}: a Sim a running situation names routes to the lot: sim=Hank Goddard route=near (retry)`;
  x = await run([hank, out], { op: `recloud:${P},${L}` }); assert.equal(x.r.result, out, 'unnamed blocker: next home'); assert.deepEqual(x.ops, [`recloud:${P},${L}`, `recloud:${L},${P}`]); assert.equal(x.calls.length, 0);
  x = await run([hank], { op: `recloud:${P},${L}` }); assert.match(x.r.error!, /^hollow: every home blocked: .*Hank Goddard.*no "desimrefs: kept" line/); assert.equal(x.ops.length, 2, 'each home once');
  x = await run([`recloud: recloud refused lot=${L}: household`]); assert.match(x.r.error!, /^hollow: .*household/);
  // real line, gap2-festival 2026-12-19
  const tied = `recloud: recloud refused lot=${L}: a tied Sim routes to the lot: sim=Justine Keaton route=near (retry)`, any = '^recloud: recloud (out|refused) lot=';
  x = await run([tied, tied, out], { accept: any }); assert.equal(x.r.result, out, 'a tied Sim is a blocker, not an accepted answer'); assert.deepEqual(x.calls, [{ sim: 'Justine Keaton' }, { sim: 'Justine Keaton' }]);
  x = await run([tied], { accept: any }); assert.match(x.r.error!, /^hollow: still blocked/);
  for (const members of [[{ name: 'Justine Keaton' }], []]) { x = await run([tied, out], { members }); assert.match(x.r.error!, /^hollow: .*not cancelled/); assert.equal(x.calls.length, 0, 'household or unknown: no cancel'); }
  const usesT = `recloud: recloud refused lot=${L}: a tied Sim uses TrashcanIndoorWithLid: Justine Keaton (retry)`; // real line, gap2-destroy-gate 2026-12-19
  x = await run([usesT, out], { accept: any }); assert.equal(x.r.result, out); assert.deepEqual(x.calls, [{ sim: 'Justine Keaton' }]);
  x = await run([usesT, out], { members: [{ name: 'Justine Keaton' }] }); assert.match(x.r.error!, /^hollow: .*not cancelled/); assert.equal(x.calls.length, 0);
  const kept2 = `recloud: recloud refused lot=${L}: a household lives here (desim kept: keep Jamie Jolina; )`;
  x = await run([kept2], { accept: any }); assert.equal(x.r.result, kept2, 'the tie refusal is the answer under test'); assert.equal(x.calls.length, 0);
  // real lines, gap2-claims-tied 2026-12-19 control: after the tie is cleared, Erin's visit keeps host Jamie Jolina on his home
  const keptJ = 'ts3fixes: desimrefs: kept sim=Jamie Jolina situation=VisitSituation lot=0x6C11001CBF267060 home=1\n';
  x = await run([kept2, out], { accept: any, clearKept: true, log: keptJ }); assert.equal(x.r.result, out, 'control: the visit is ended, the lot goes out'); assert.deepEqual(x.calls, [{ lot: L, sim: 'Jamie Jolina', poll: true }, { lot: L, sim: 'Jamie Jolina' }]);
  // real line, save-matrix-recloud-slot-rerun2 2026-12-19: ClearArea keeps the pregnant guest Cora Francisco (no desimrefs line): she is sent home
  const keptC = `recloud: recloud refused lot=${L}: a household lives here (desim kept: keep Cora Francisco; )`;
  x = await run([keptC, out], { accept: any, clearKept: true }); assert.equal(x.r.result, out); assert.deepEqual(x.calls, [{ home: 'Cora Francisco' }]);
  x = await run([keptC], { accept: any, clearKept: true }); assert.match(x.r.error!, /^hollow: still blocked.*kept Sim sent home/, 'she stays: hollow at maxS');
  for (const members of [[{ name: 'Cora Francisco' }], []]) { x = await run([keptC, out], { clearKept: true, members }); assert.match(x.r.error!, /^hollow: .*not sent home/); assert.equal(x.calls.length, 0, 'household or unknown: not sent home'); }
  x = await run([keptC, out]); assert.match(x.r.error!, /^hollow: .*desim kept/, 'without clearKept the keep is the answer under test, nobody sent home'); assert.equal(x.calls.length, 0);
  // "(retry)" refusals (route cancel in flight: CloudedRecloud.cs, desim in flight) are asked again unless accept takes them
  const rcif = `recloud: recloud refused lot=${L}: route cancel in flight 2 (retry)`, dif = `recloud: recloud refused lot=${L}: desim in flight (retry)`;
  x = await run([rcif, dif, out]); assert.equal(x.r.result, out); assert.equal(x.asked.length, 3);
  x = await run([rcif], { accept: any }); assert.equal(x.r.result, rcif, 'accept takes it: unchanged');
  x = await run([rcif]); assert.match(x.r.error!, /^hollow: still blocked .*retry refusal/);
  // held: quithold keeps the job "running"; the quitstate line of a begun drop answers (real format, rerun2 repro note)
  const run1 = 'recloud: running recloud:0x6C11001CBF267060', q0 = 'recloud: quitstate lot=0x0000000000000000 at=0 hold=1', q1 = `recloud: quitstate lot=${L} at=3 hold=1`;
  const acceptQ = `^recloud: quitstate lot=${L} at=[1-9][0-9]* hold=1$`;
  x = await run([run1], { held: true, quit: [q0, q0, q1], accept: acceptQ }); assert.equal(x.r.result, q1);
  x = await run([run1], { quit: [q1], accept: acceptQ }); assert.match(x.r.error!, /^hollow: recloud: running /, 'not held: quitstate never asked');
  x = await run([keptC, run1], { held: true, clearKept: true, quit: [q1], accept: acceptQ }); assert.equal(x.r.result, q1, 'sent home, then the drop begins'); assert.deepEqual(x.calls, [{ home: 'Cora Francisco' }]);
  x = await run([`recloud: recloud refused lot=${L}: a household lives here (desim kept: far in flight 2)`], { accept: '^recloud: recloud out ', clearKept: true }); assert.match(x.r.error!, /^hollow: .*far in flight/, 'not a keep line: no clear');
  const busy = 'recloud: REFUSED busy with recloud:0x7D6F001A00D62480'; // real line, gap2-destroy-gate 2026-12-19
  x = await run([out], { begins: [busy, busy, busy] }); assert.equal(x.r.result, out, 'a busy slot is waited out'); assert.equal(x.asked.length, 1);
  x = await run([out], { begins: ['armed: ' + busy] }); assert.equal(x.r.result, out, 'a busy slot behind an armed: prefix is waited out');
  x = await run([out], { begins: Array(100).fill(busy) }); assert.match(x.r.error!, /^hollow: slot held by recloud:0x7D6F001A00D62480 /);
  // real lines, gap2-far-away 2026-12-19: Miraj Alvi's GoHereWithSituation sits on a community lot (no household), the clear is refused
  const L2 = '0x6C11001B93EA37D0', goHere = `recloud: recloud refused lot=${L}: a Sim a running situation names routes to the lot: sim=Miraj Alvi route=near (retry)`;
  const keptG = 'ts3fixes: desimrefs: kept sim=Miraj Alvi situation=GoHereWithSituation lot=0x6C11001C113080A0 home=0\n', comm = { refused: 1, refused_why: ['lot: unknown scope (no household)'], found: 0, listed_types: ['GoHereWithSituation'] };
  const out2 = `recloud: recloud out lot=${L2} objects=9`;
  // Miraj's GoHereWithSituation is no visit, so situation_clear ends nothing; his queue is cancelled (not household)
  const cancelled = (c: any[]) => c.filter(k => !('poll' in k) && !('lot' in k));
  x = await run([goHere, out2], { op: `recloud:${L},${L2}`, log: keptG, clear: comm, accept: any });
  assert.equal(x.r.result, out2, 'the routing NPC stopped: the home goes out'); assert.deepEqual(cancelled(x.calls), [{ sim: 'Miraj Alvi' }]); assert.ok(x.calls.every(c => c.poll || !('lot' in c)), 'no situation ended');
  // real lines, gap2-far-away rerun14 12-21: a group outing at a gym, found 0; asked again before the group pushes a new route
  const buster = `recloud: recloud refused lot=${L}: a Sim a running situation names routes to the lot: sim=Buster Clavell route=near (retry)`, keptB = 'ts3fixes: desimrefs: kept sim=Buster Clavell situation=GroupingSituation lot=0x6C11001D27D24720 home=0\n';
  x = await run([buster, out], { op: `recloud:${L},${L2}`, log: keptB, clear: { ...comm, listed_types: ['GroupingSituation'] }, accept: any });
  assert.equal(x.r.result, out); assert.deepEqual(cancelled(x.calls), [{ sim: 'Buster Clavell' }]); assert.ok(x.asked[1] - x.asked[0] < 5000, 'asked again soon after the cancel');
  x = await run([goHere], { op: `recloud:${L},${L2}`, log: keptG, clear: comm, accept: any });
  assert.match(x.r.error!, /^hollow: every home blocked: 0x6C11001CBF267060 situation_clear refused: \["lot: unknown scope \(no household\)"\]/); assert.equal(x.ops.length, 4, 'two cancels, then each home once'); assert.equal(cancelled(x.calls).length, 2);
  x = await run([goHere], { op: `recloud:${L}`, log: keptG, clear: comm }); assert.match(x.r.error!, /^hollow: still blocked.*route blocker refused/, 'one lot: asked again until maxS'); assert.equal(cancelled(x.calls).length, 2);
  x = await run([goHere], { op: `recloud:${L}`, log: keptG, clear: comm, members: [{ name: 'Miraj Alvi' }] }); assert.match(x.r.error!, /not cancelled: a household Sim/); assert.equal(cancelled(x.calls).length, 0, 'a household Sim is never cancelled');
  x = await run([goHere], { op: `recloud:${L}`, log: keptG, clear: { ...comm, refused_why: ['lot: active household'] } }); assert.match(x.r.error!, /^hollow: still blocked.*situation_clear refused: \["lot: active household"\]/); assert.equal(cancelled(x.calls).length, 0, 'only a lot without household');
  // real lines, save-matrix-recloud-slot-rerun3 2026-12-19: Agnes Crumplebottom's route=near is cancelled, the drop begins (single lot, held)
  const goA = `recloud: recloud refused lot=${L}: a Sim a running situation names routes to the lot: sim=Agnes Crumplebottom route=near (retry)`;
  const keptA = 'ts3fixes: desimrefs: kept sim=Agnes Crumplebottom situation=GoHereWithSituation lot=0xFFFFFFFFFFFFFFFF home=0\n', qA = `recloud: quitstate lot=${L} at=4 hold=1`;
  x = await run([goA, goA, run1], { op: `recloud:${L}`, log: keptA, clear: comm, held: true, clearKept: true, quit: [qA], accept: acceptQ });
  assert.equal(x.r.result, qA, 'the route ended: the held drop begins'); assert.ok(x.calls.every(c => c.poll || !('lot' in c)), 'unknown scope: no situation ended'); assert.deepEqual(cancelled(x.calls), [{ sim: 'Agnes Crumplebottom' }, { sim: 'Agnes Crumplebottom' }], 'not household: her queue is cancelled first');
  const hh = `recloud: recloud refused lot=${L}: a role, situation or service refers to the lot`;
  x = await run([hh], { op: `recloud:${L}`, clear: { refused: 1, refused_why: ['household'] } }); assert.match(x.r.error!, /^hollow: situation_clear refused/, 'not a route blocker: hollow at once');
  // real lines, gap2-far-away 2026-12-19 (job log 37, ts3native.log 3404): transient, asked again; other "in flight" refusals are not
  const m7 = `recloud: recloud refused lot=0x6C11001B58EF05C0: native begin -7 (lot untouched)`, difH = `recloud: recloud refused lot=${L}: a household lives here (desim kept: desim in flight 1)`;
  for (const [l, lot] of [[m7, '0x6C11001B58EF05C0'], [difH, L]]) assert.equal(TRANSIENT.exec(l)?.[1], lot);
  for (const l of [`recloud: recloud refused lot=${L}: a household lives here (desim kept: far in flight 2)`, `recloud: recloud refused lot=${L}: route cancel in flight 2 (retry)`, `recloud: recloud refused lot=${L}: native begin -3 (lot untouched)`, out]) assert.equal(TRANSIENT.exec(l), null, l);
  x = await run([m7, difH, out], { accept: any }); assert.equal(x.r.result, out, 'a transient refusal is asked again'); assert.deepEqual(x.ops, ['op', 'op', 'op']); assert.ok(x.asked[1] - x.asked[0] >= 3000);
  const M7 = '0x6C11001B58EF05C0';
  x = await run([m7], { op: `recloud:${M7},${L2}`, accept: any }); assert.equal(x.r.result, m7, 'every home tried: the answer goes to accept'); assert.deepEqual(x.ops, [...Array(3).fill(`recloud:${M7},${L2}`), ...Array(3).fill(`recloud:${L2},${M7}`)]);
  x = await run([m7], { op: `recloud:${M7},${L2}` }); assert.match(x.r.error!, /^hollow: .*native begin -7/);
  // real line, gap2-far-away 2026-12-19 (ts3native.log 5262): the home that went out pages back in, the next home is asked
  const A = '0x6C11001AE960E9F0', outA = `recloud: recloud out lot=${A} objects=250`, back = `ts3fixes: recloud in-why lot=${A} why=must-load: a Sim refers to the lot\n`;
  let n = 0; const later = () => (++n > 1 ? back : '');
  x = await run([outA, out2], { op: `recloud:${A},${L2}`, settleS: 15, log: later }); assert.equal(x.r.result, out2, 'the home that paged back in is skipped'); assert.deepEqual(x.ops, [`recloud:${A},${L2}`, `recloud:${L2},${A}`]);
  x = await run([outA], { op: `recloud:${A},${L2}`, settleS: 15, log: back }); assert.equal(x.r.result, outA, 'an older page-in line does not count'); assert.equal(x.ops.length, 1);
  n = 0; x = await run([outA], { op: `recloud:${A},${L2}`, log: later }); assert.equal(x.r.result, outA, 'no settleS: no check'); assert.equal(x.ops.length, 1);
  n = 0; x = await run([outA], { op: `recloud:${A}`, settleS: 15, log: later }); assert.equal(x.r.result, outA, 'one home: the answer goes to accept');
  assert.equal(inWhy(back + back.replace(A, L2), A).why, 'must-load: a Sim refers to the lot'); assert.equal(inWhy(back, L2).n, 0);
  // real lines, season-preshow rerun2/rerun3 2026-12-22: a guard or npc pick cancel is asked again; a household cancel is not
  const g2 = 'recloud: REFUSED frozen lot cancelled (guard-E2)', gh = 'recloud: REFUSED frozen lot cancelled (household)';
  const fn = 'recloud: REFUSED frozen lot cancelled (first-npc-move-in-lot)';
  assert.ok(GUARD.test(g2)); assert.ok(GUARD.test(fn)); assert.ok(GUARD.test('recloud: REFUSED frozen lot cancelled (guard-E3)')); assert.ok(!GUARD.test(gh));
  assert.ok(!GUARD.test(`${g2} x`)); assert.ok(!GUARD.test(`${fn} x`)); assert.ok(!GUARD.test('recloud: REFUSED frozen lot cancelled (first-move-in)'));
  x = await run([g2, out]); assert.equal(x.r.result, out, 'a guard cancel is asked again'); assert.equal(x.ops.length, 2); assert.ok(x.asked[1] - x.asked[0] >= 3000);
  x = await run([g2]); assert.match(x.r.error!, /^hollow: recloud: REFUSED frozen lot cancelled \(guard-E2\) \(accept /, 'three cancels: hollow'); assert.equal(x.ops.length, 3);
  x = await run([fn, out]); assert.equal(x.r.result, out, 'an npc pick cancel is asked again'); assert.equal(x.ops.length, 2);
  x = await run([gh, out]); assert.match(x.r.error!, /^hollow: recloud: REFUSED frozen lot cancelled \(household\)/, 'a household cancel is never asked again'); assert.equal(x.ops.length, 1);
  const gone = (l: string) => `recloud: REFUSED lot ${l} is clouded already`, every = (w: string) => `recloud: REFUSED every candidate: ${w}`, two = `recloud:${L},${H}`;
  x = await run([every('a; b; c'), out]); assert.equal(x.r.result, out, 'every candidate refused is asked again');
  x = await run([every(gone(H).slice(9))], { op: two, alreadyOut: true }); assert.ok(x.r.ok, 'a compared lot that is out counts'); assert.equal(x.ops.length, 1);
  x = await run([gone(H)], { op: `recloud:${L}`, alreadyOut: true }); assert.match(x.r.error!, /^hollow: /, 'another lot does not count');
  x = await run([gone(L)], { op: two }); assert.match(x.r.error!, /^hollow: /, 'only with alreadyOut');
  console.log('recloud-free self-check OK');
}
if (import.meta.main) { if (process.argv.includes('--self-check')) await selfCheck(); else { console.error('usage: recloud-free.ts --self-check'); process.exit(2); } }
