// Offline check (AW24, docs/handoff/pagein-collections-1214.md): every collection a page-in changes outside EA's world-load moment,
// enumerated by its other reader while a page-in model changes it. The game's old Mono throws "Collection was modified" when a List
// or Dictionary changed since its enumerator started (version bump on add, remove, clear, RemoveAll, indexer set); an array or a
// copy never throws. Each row: the reader's loop shape, what the page-in does to the collection, and the verdict if the page-in runs
// inside that walk (whether it can is the handoff's "reach" column). The source anchors must still be in mods/ts3fixes/src.
// Mutants: the `// mutant:` lines, one per collection plus two on the model (gate-check.ts --run-mutants).
//   node tools/selftest/pageincollections/run.ts
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const SRC = join(resolve(import.meta.dirname, '..', '..', '..'), 'mods', 'ts3fixes', 'src');
type Shape = 'foreach' | 'copy' | 'array' | 'index';          // the reader: live enumerator, over a copy, over a GetObjects array, by index to Count
type Change = 'add' | 'remove' | 'set' | 'swap' | 'none';     // the page-in: Add, Remove/RemoveAll, indexer set (Dictionary), field replaced by a new object
type Row = { id: string; kind: 'list' | 'dict'; reader: Shape; change: Change; outer?: boolean; expect: 'ok' | 'throws'; anchors: [string, string | RegExp][] };

// Mono 2.x shape: one version counter per collection object; an enumerator remembers it at start and checks it at every MoveNext
class Coll {
  ver = 0; items: string[];
  constructor(items: string[]) { this.items = items.slice(); }
  add(x: string) { this.items.push(x); this.ver++; }
  remove() { this.items.pop(); this.ver++; }
  set(i: number, x: string) { this.items[i] = x; this.ver++; }  // Dictionary this[key] = v on a present key bumps too [inferred, Mono 2.x]
}
// the reader walks field.cur; after its first step the page-in runs once (a sleep inside the walk); 'swap' points the field at a new object
function walk(r: Row): 'ok' | 'throws' {
  const field = { cur: new Coll(['a', 'b', 'c']) };
  const pageIn = () => {
    const c = field.cur;
    if (r.change === 'add') c.add('new');
    else if (r.change === 'remove') c.remove();
    else if (r.change === 'set') c.set(0, 'a2');
    else if (r.change === 'swap') field.cur = new Coll([...c.items, 'new']);
  };
  const c = r.reader === 'copy' || r.reader === 'array' ? new Coll(field.cur.items) : field.cur;
  if (r.reader === 'index') { for (let i = 0, n = 0; i < field.cur.items.length; i++, n++) if (n === 0) pageIn(); return 'ok'; }
  const v0 = c.ver;
  // MoveNext checks the version also on the last call (the one that returns false): i == length is that call
  for (let i = 0; i <= c.items.length; i++) { if (c.ver !== v0) return 'throws'; if (i === 0) pageIn(); }
  return 'ok';
}

const ROWS: Row[] = [
  // ErrorTrap's per-type reference lists: our read collects into fresh lists, Merge puts a longer copy in (sec. 229)
  { id: 'errortrap-list', kind: 'list', reader: 'foreach', change: 'swap', expect: 'ok',
    anchors: [['ErrorTrapCloudCore.cs', 'IList all = (IList)Activator.CreateInstance(was.GetType());'], ['ErrorTrapCloudCore.cs', 'lists[e.Key] = all;']] },
  // the type -> list Dictionary itself: Merge adds the key of a type the scan did not know yet (and sets present keys); a scan
  // that walks the Dictionary live across its sleep breaks (NRaas loop shape not in this repo: QUESTION in the handoff)
  { id: 'errortrap-dict', kind: 'dict', reader: 'foreach', change: 'add', outer: true, expect: 'throws',
    anchors: [['ErrorTrapCloudCore.cs', 'if (was == null) { lists[e.Key] = add; continue; }'], ['ErrorTrapCloud.cs', 'if (scan) ErrorTrapCloudCore.Merge((IDictionary)was, (IDictionary)fresh);']] },
  // the same read when it does not go through the sliced read swap: ErrorTrap appends to its live list (sec. 229 "without that swap")
  { id: 'errortrap-noswap', kind: 'list', reader: 'foreach', change: 'add', expect: 'throws',
    anchors: [['CloudedReadSlice.cs', 'try { ReadObjectsOrig(); } finally { EtcReadEnd(etc, true); }']] },
  // our page-in checks: CbPageIn appends; the save flush walks a copy, so a page-in from a replay cannot break it
  { id: 'cbchecks-saveflush', kind: 'list', reader: 'copy', change: 'add', expect: 'ok',
    anchors: [['CloudedBorn.cs', 'sCbFails.Remove(id); sCbBackoff.Remove(id); sCbChecks.Add(k);'], ['CloudedBorn.cs', /foreach \(CbCheck k in new List<CbCheck>\(sCbChecks\)\)\s*\{[^{}]*SaveForceReplay/], ['CloudedBorn.cs', 'try { k.Dropped = CbDropArchTwins(lot, k.Id); if (!k.PreStart) { k.ReplayFail = CbWorldStartReplay(lot, k.Flags); CwtReplay(lot); } }']] },
  // held post-load lots: walked over a copy of the keys
  { id: 'ensureheld', kind: 'dict', reader: 'copy', change: 'remove', expect: 'ok',
    anchors: [['CloudedBorn.cs', 'foreach (ulong id in new List<ulong>(sCbEnsureHeld.Keys))']] },
  // lot object lists: native vectors; every managed reader gets a GetObjects array (ours: CbHomeInventories, RcFxOnList)
  { id: 'lot-objects', kind: 'list', reader: 'array', change: 'add', expect: 'ok',
    anchors: [['CloudedBorn.cs', 'World.MoveObjectToObjectManager(g.ObjectId, global);'], ['CloudedRecloud.cs', 'World.MoveObjectToObjectManager(h, g.LotCurrent.LotId);']] },
  // mailbox invisible list: CbMailboxFixup RemoveAll at the page-in's finish; EA's own readers of that list are not in this repo
  { id: 'mailbox-invisible', kind: 'list', reader: 'foreach', change: 'remove', expect: 'throws',
    anchors: [['CloudedBorn.cs', 'm.InvisibleObjectList.RemoveAll(']] },
  // alarm tables: carried / held timers go back with EA's InternalAddAlarm; EA's own Simulate takes adds from callbacks as in vanilla,
  // a reader that walks the timer list live across a sleep would break (none known)
  { id: 'alarms', kind: 'list', reader: 'foreach', change: 'add', expect: 'throws',
    anchors: [['CloudedAlarmCarry.cs', 'sAcAdd = typeof(AlarmManager).GetMethod("InternalAddAlarm", kInstAll);'], ['CloudedBornScript.cs', 'sBsAddM.Invoke(AlarmManager.Global, new object[] { t }); sBsAlarmBack++;']] },
  // our one-shot scan at the page-out walks EA's one-shot list live; nothing of ours changes it inside that walk
  { id: 'alarm-oneshots', kind: 'list', reader: 'foreach', change: 'none', expect: 'ok',
    anchors: [['CloudedAlarmCarry.cs', 'IList shots = m == null ? null : sAcShots.GetValue(m) as IList;']] },
  // the catch-up reads the lot's timer Dictionary live into a snapshot list and fires the callbacks from that list, never in the walk
  { id: 'catchup-timers', kind: 'dict', reader: 'foreach', change: 'none', expect: 'ok',
    anchors: [['CloudedCatchUp.cs', 'CloudedCore.CatchUpSnapshot snap = delegate'], ['CloudedCatchUp.cs', 'IDictionary timers = sCxTimers.GetValue(mgr) as IDictionary;']] },
];

let bad = 0;
const fail = (s: string) => { bad++; console.log('FAIL ' + s); };
const src = new Map<string, string>();
const read = (f: string) => src.get(f) ?? src.set(f, readFileSync(join(SRC, f), 'utf8')).get(f)!;
const has = (f: string, t: string | RegExp) => typeof t === 'string' ? read(f).includes(t) : t.test(read(f));
if (has('CloudedBorn.cs', 'pageincollections: no such text')) fail('anchor check: finds a text that is not there');
for (const r of ROWS) {
  const got = walk(r);
  if (got !== r.expect) fail(`${r.id}: ${r.kind} ${r.reader} with page-in ${r.change}: ${got}, the source says ${r.expect}`);
  for (const [f, t] of r.anchors) if (!has(f, t)) fail(`${r.id}: anchor gone from ${f}: ${t}`);
}
// the model itself: each shape against each change
const m = (reader: Shape, change: Change) => walk({ id: 'm', kind: 'list', reader, change, expect: 'ok', anchors: [] });
if (m('foreach', 'add') !== 'throws' || m('foreach', 'remove') !== 'throws' || m('foreach', 'set') !== 'throws') fail('model: a live walk must break on a change');
if (m('foreach', 'swap') !== 'ok' || m('copy', 'add') !== 'ok' || m('array', 'remove') !== 'ok' || m('index', 'add') !== 'ok') fail('model: swap, copy, array, index never break');
if (m('foreach', 'none') !== 'ok') fail('model: no change, no break');
const open = ROWS.filter(r => r.expect === 'throws').map(r => r.id);
console.log(`pageincollections: ${ROWS.length} collections, ${ROWS.length - open.length} safe, can throw: ${open.join(', ')}`);
if (bad) process.exit(1);
console.log('pageincollections ok');

// mutant: ["errortrap list grown in place", "id: 'errortrap-list', kind: 'list', reader: 'foreach', change: 'swap'", "id: 'errortrap-list', kind: 'list', reader: 'foreach', change: 'add'"]
// mutant: ["errortrap dict walked over a copy", "reader: 'foreach', change: 'add', outer: true", "reader: 'copy', change: 'add', outer: true"]
// mutant: ["read without the swap counted safe", "id: 'errortrap-noswap', kind: 'list', reader: 'foreach', change: 'add'", "id: 'errortrap-noswap', kind: 'list', reader: 'foreach', change: 'swap'"]
// mutant: ["page-in checks walked over a copy", "id: 'cbchecks-saveflush', kind: 'list', reader: 'copy'", "id: 'cbchecks-saveflush', kind: 'list', reader: 'foreach'"]
// mutant: ["held lots walked live", "id: 'ensureheld', kind: 'dict', reader: 'copy'", "id: 'ensureheld', kind: 'dict', reader: 'foreach'"]
// mutant: ["lot objects walked live", "id: 'lot-objects', kind: 'list', reader: 'array'", "id: 'lot-objects', kind: 'list', reader: 'foreach'"]
// mutant: ["mailbox fixup changes nothing", "id: 'mailbox-invisible', kind: 'list', reader: 'foreach', change: 'remove'", "id: 'mailbox-invisible', kind: 'list', reader: 'foreach', change: 'none'"]
// mutant: ["alarms walked by index", "id: 'alarms', kind: 'list', reader: 'foreach'", "id: 'alarms', kind: 'list', reader: 'index'"]
// mutant: ["one-shot list changed in our walk", "id: 'alarm-oneshots', kind: 'list', reader: 'foreach', change: 'none'", "id: 'alarm-oneshots', kind: 'list', reader: 'foreach', change: 'add'"]
// mutant: ["catch-up fires inside its walk", "id: 'catchup-timers', kind: 'dict', reader: 'foreach', change: 'none'", "id: 'catchup-timers', kind: 'dict', reader: 'foreach', change: 'add'"]
// mutant: ["live walk never breaks", "if (c.ver !== v0) return 'throws';", "if (false) return 'throws';"]
// mutant: ["anchor check always true", "const has = (f: string, t: string | RegExp) =>", "const has = (f: string, t: string | RegExp) => true ||"]
