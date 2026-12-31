// RecordSkip player-path gates: the pure core (cases + mutants) and the hook wiring by text. Windows (.NET Framework csc).
//   node tools/selftest/recskipensure/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// the // mutant: markers repeat the code: drop them, or a pin or a mutant hits the comment
const rd = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r\n/g, '\n').replace(/^ *\/\/ mutant: .*\n/gm, '');
const core = rd('RecSkipEnsureCore.cs');

function run(tag: string, text?: string): boolean {
  let src = join(SRC, 'RecSkipEnsureCore.cs');
  if (text !== undefined) writeFileSync(src = join(out, `recskipensure-${tag}.cs`), text, 'latin1');
  const exe = join(out, `recskipensure-${tag}.exe`);
  const io = text === undefined ? 'inherit' : 'ignore';
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'Test.cs'), src], { stdio: 'inherit' });
  return testPasses(exe, text === undefined ? '' : tag, 30000);   // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
if (!run('real')) fail('behaviour cases');

const MUTANTS: [string, string][] = [
  ['w.Allow = lot != 0 && sWaitLot', 'w.Allow = true || lot != 0 && sWaitLot'],
  ['lot != 0 && sWaitLot != 0 && ', 'sWaitLot != 0 && '],
  ['sWaitLot != 0 && lot', 'lot'],
  ['lot != sWaitLot && ', ''],
  ['&& peek() == 0', ''],
  ['w.Before = joined != null ? joined() : pagedIn();', 'w.Before = pagedIn();'],
  ['w.Clean = joined == null || pagedIn() == joined();\n                Advance(', 'w.Clean = true;\n                Advance('],
  ['w.Clean = w.Joined == null || w.PagedIn() == w.Joined();', ''],
  ['sWaitPaged = w.Clean ? w.PagedIn() : -1;', ''],
  [' || pagedIn() == sWaitPaged', ''],
  ['(joined == null || pagedIn() == joined() || pagedIn() == sWaitPaged)', 'true'],
  ['now - sWaitAt < 2 * TimeoutMs', 'now - sWaitAt < 2000 * TimeoutMs'],
  ['rc == Busy && w.CanYield()', 'rc == Busy'],
  ['&& w.Clock() - w.Start < TimeoutMs', ''],
  ['if (w.Cancelled()) { Finish(token, w, false); return; }', ''],
  ['if (rc != 0) { Finish(token, w, false); return; }', 'if (rc > 0) { Finish(token, w, false); return; }'],
  ['if (rc != 0) { Finish(token, w, false); return; }', ''],
  ['if (w.PagedIn() == w.Before) { Finish(token, w, true); return; }', ''],
  ['if (!w.CanYield()) { Finish(token, w, false); return; }', 'if (!w.CanYield()) { Finish(token, w, true); return; }'],
  ['catch (Exception) { sWaits[token] = w; w.Failed = true; Finish(token, w, false); }', 'catch (Exception) { sWaits[token] = w; w.Failed = true; Finish(token, w, true); }'],
  ['catch (Exception) { sWaits[token] = w; w.Failed = true; Finish(token, w, false); }', 'catch (Exception) { sWaits[token] = w; Finish(token, w, false); }'],
  ['Failed = false;\n            Wait w', 'Wait w'],
  ['w.Failed = rc != 0', 'w.Failed = false && rc != 0'],
  ['w.Lot == lot ? w : null', 'true ? w : null'],
  ['static long sToken = System.DateTime.UtcNow.Ticks;', 'static long sToken;'],
  ['long token = ++sToken;', 'long token = sToken;'],
  ['{ sWaits.Clear(); sWaitAt = -1; }', '{ sWaitAt = -1; }'],
  ['{ sWaits.Clear(); sWaitAt = -1; }', '{ sWaits.Clear(); }'],
  ['foreach (long t in dead) sWaits.Remove(t);', ''],
  ['sWaits.Remove(token);\n            Failed', 'Failed'],
    ['w.Failed = rc != 0 && rc != Busy && rc != NotReady;', 'w.Failed = rc != 0;'],
  [' && rc != NotReady;', ';'],
  ['!owned && ', 'true && '],
  ['|| !household', '|| true'],
  ['if (rc != 0) failed.Add(lot);', 'if (rc != 0) return rc;'],
  ['if (rc != 0) failed.Add(lot);', ''],
  ['if (rc == Busy || rc == NotReady) return rc;', ''],
  ['foreach (ulong lot in lots) sBlocked.Remove(lot);', ''],
  ['epoch == sBlockedEpoch && ', ''],
  ['sPassed.Contains(lot) && ', ''],
  ['epoch == sPassEpoch && ', ''],
  [' && outOf(lot) == 0;', ';'],
  ['{ sPassed.Remove(lot); }', '{ }'],
  // the old logic: the gate's refresh waits like the drain's
  ['if (lot != 0) { if', 'if (sWaitAt >= 0) return r;\n            if (lot != 0) { if'],
  ['|| outBefore > 0', ''],
  ['listed.Remove(lot) || ', ''],
  ['if (outOf(listed[i]) == 0) {', '{'],
  ['listed.RemoveAt(i); }', '}'],
  ['if (sWaitOwner == token) sWaitAt = -1;', ''],
  ['sWaitOwner = token; sWaitAt = w.Start;', 'sWaitOwner = token;'],
];
let killed = 0;
MUTANTS.forEach(([a, b], i) => {
  if (isKilled(`${a} -> ${b}`, () => run('m' + i, once(core, a, b)))) killed++; else bad++;
});

const player = rd('CloudedRecSkipPlayer.cs'), sk = rd('CloudedRecSkip.cs'), born = rd('CloudedBorn.cs');
// every gated path: [what, the hook text that must be there, a mutant of it that lets EA run past a failed page-in]
const G = (lot: string, what: string) => `RsGateId(${lot}, "${what}", false)`;
const PATHS: [string, string, string][] = [
  ...['Build:build:BuildOrig()', 'BuildLot:build:BuildLotOrig(lot, a)', 'Buy:buy:BuyOrig()', 'BuyLot:buy:BuyLotOrig(lot, a)', 'Blueprint:blueprint:BlueprintOrig(lot, buy)'].map((x): [string, string, string] => {
    const [n, what, call] = x.split(':'), head = `if (RsGate(${n.endsWith('Lot') || n === 'Blueprint' ? 'lot' : 'RsModeLot()'}, "${what}")) `;
    return [n, head + call, call];
  }),
  ['bulldoze, Edit Town', 'if (RsGateId(lotId, "bulldoze", false)) EtBulldozeOrig(lotId);', 'EtBulldozeOrig(lotId);'],
  ['bulldoze this lot', 'return (lot == null || RsGate(lot, "bulldoze")) && ThisLotOrig();', 'return ThisLotOrig();'],
  ['evict and bulldoze', 'if (!RsGateId(id, "bulldoze", false)) return;', ''],
  ['evict and bulldoze clears the later gate', 'RecSkipEnsureCore.Pass(id, sCbEpoch);', ''],
  ['evict and bulldoze ends the pass', 'finally { RecSkipEnsureCore.Unpass(id); }', 'finally { }'],
  ['a cleared lot passes the later gate', 'if (RecSkipEnsureCore.Passed(id, sCbEpoch, RsOutOf)) {', 'if (false) {'],
  ['venue purchase', 'if (RsGate(lot, "purchase")) return VenueBuyOrig(lot, forFree);', 'return VenueBuyOrig(lot, forFree);'],
  ['venue purchase, unloaded lot', 'RsRefusedPurchase(lot);\n                    return null;', 'RsRefusedPurchase(lot);'],
  ['free purchase never blocks', '"purchase-free", true); return VenueBuyOrig(lot, forFree); }', '"purchase-free", false); }'],
  ['bulldoze', 'if (RsGate((Lot)(object)this, "bulldoze")) BulldozeOrig(', 'BulldozeOrig('],
  ['place from library', `${G('lotId', 'place')} && PlaceOrig(info, lotId, out rot)`, 'PlaceOrig(info, lotId, out rot)'],
  ['place from library, new game', `${G('lotId', 'place')} && NewPlaceOrig(c, lotId, out rot)`, 'NewPlaceOrig(c, lotId, out rot)'],
  ['move / rotate: source', `(info == null || ${G('info.LotId', 'move')}) && `, ''],
  ['move / rotate: target', `${G('lotId', 'move')} && MoveRotateOrig(`, 'MoveRotateOrig('],
  ['save to library / export', `${G('lotId', 'store')} ? StoreOrig(c, lotId) : 0;`, 'StoreOrig(c, lotId);'],
  ['place household, game bin', `${G('lotId', 'household')} ? GameBinOrig(info, lotId, a) : PlaceResult.ContentFailure;`, 'GameBinOrig(info, lotId, a);'],
  ['place household, export bin', `${G('lotId', 'household')} ? ExportBinOrig(info, lotId, a, confirm) : PlaceResult.ContentFailure;`, 'ExportBinOrig(info, lotId, a, confirm);'],
  ['place household, new game', 'RsGate(lot, "household") ? BinPlaceOrig(c, lot, a, furnished, ref active) : PlaceResult.ContentFailure;', 'BinPlaceOrig(c, lot, a, furnished, ref active);'],
  ['change lot type', `${G('info.LotId', 'lot-type')}) LotTypeOrig(o);`, 'true) LotTypeOrig(o);'],
  ['resort purchase', 'if (!RsGateId(0, "resort", false, targets, unloaded)) return;', ''],
  ['resort purchase blocks unloaded lots', 'RecSkipEnsureCore.Block(unloaded, sCbEpoch);', ''],
  ['resort purchase clears its block', 'RecSkipEnsureCore.Unblock(unloaded);', ''],
  ['resort free offer given back', 'if (!prompted && sRsFreeRefused) RsFreePrompted().SetValue(rem, false);', ''],
  ['resort free offer: an unanswered or declined offer stays used', 'sRsFreeRefused = false;\n', '\n'],
  ['resort free offer: a purchase blocked for an unloaded lot counts', 'RsRefusedPurchase(lot);\n                    return null;', 'return null;'],
  ['resort free offer: a gate-refused purchase counts', 'if (RsGate(lot, "purchase")) return VenueBuyOrig(lot, forFree);\n                RsRefusedPurchase(lot);', 'if (RsGate(lot, "purchase")) return VenueBuyOrig(lot, forFree);'],
  ['resort free offer: only the free lot', 'if (lot != null && lot.LotId == ResortManager.kFreeLotId) sRsFreeRefused = true;', 'sRsFreeRefused = true;'],
  ['resort gate learns its targets', 'RsResortTargets(rem, targets, all);', ''],
  ['resort gate pages in the targets', 'return targets == null ? page(id) : RecSkipEnsureCore.Several(targets, page, unloaded);', 'return page(id);'],
  ['resort clears only complete lots for the purchase', 'if (!unloaded.Contains(all[i]) && RsOutOf(all[i]) == 0) { RecSkipEnsureCore.Pass(all[i], sCbEpoch); passed.Add(all[i]); }', '{ RecSkipEnsureCore.Pass(all[i], sCbEpoch); passed.Add(all[i]); }'],
  ['resort does not clear a lot it could not load', '!unloaded.Contains(all[i]) && ', ''],
  ['resort ends its passes', 'for (int i = 0; i < passed.Count; i++) RecSkipEnsureCore.Unpass(passed[i]);', ''],
  ['resort lists complete lots too', 'all.Add(id);\n                if (RsOutOf(id) == 0) continue;', 'if (RsOutOf(id) == 0) continue;\n                all.Add(id);'],
  ['a cleared lot still gets its values refreshed', '{ RsRefreshGated(id, 0); return true; }   // cleared', 'return true;   // cleared'],
  ['resort type change, unloaded lot', '(lot == null || !RecSkipEnsureCore.Blocked(lot.LotId, sCbEpoch)) && ResortTypeOrig(', 'ResortTypeOrig('],
  ['convert to resort', '(lot == null || !RecSkipEnsureCore.Blocked(lot.LotId, sCbEpoch)) && RsGate(lot, "resort")) ResortConvertOrig(lot);', 'ResortConvertOrig(lot);'],
  ['forced venue placement', `${G('id', 'venue')}) VenueOrig(o);\n                else RsVenueBlocked(this);`, 'true) VenueOrig(o);'],
  ['bulldoze this lot, unreadable lot', 'catch (Exception x) { RsHookThrew("bulldoze", x); return false; }', 'catch (Exception) { lot = null; }'],
  ['forced venue placement, unreadable lot', 'catch (Exception x) { RsHookThrew("venue", x); RsVenueBlocked(this); return; }', 'catch (Exception) { id = 0; }'],
];
const pins = (p: string, b: string): [string, boolean][] => [
  ...PATHS.map(([what, pin]): [string, boolean] => [`${what}: EA runs only when the gate allows`, p.includes(pin)]),
  ['twenty-two gates are patched', (p.match(/ok &?= Patch\(/g) ?? []).length === 22],
  ['the eviction is gated, not only the bulldoze', p.includes('Patch(typeof(EditTownController), "EvictAndBulldozeTask", ')],
  ['evict: gate, then pass, then EA', /"bulldoze", false\)\) return;[^\n]*\n\s+RecSkipEnsureCore\.Pass\(id, sCbEpoch\);\s+try \{ EvictBulldozeOrig\(o\); \}/.test(p)],
  ['no refresh while a gate waits', p.includes('if (RecSkipEnsureCore.Waiting(DateTime.UtcNow.Ticks / 10000)) return;')],
  ['a completed lot is refreshed', p.includes('else if (n == 0 && sRsOutLots.Remove(id)) RsRefreshLot(l);') && p.includes('static void RsRefreshLot(Lot l) { l.UpdateCachedValues(true);')],
  ['the gate refreshes its own lot when nothing is out', p.includes('sRsPgJoined) { RsRefreshGated(id, 0); return true; }')],
  ['the gate refreshes its own lot after its page-in', p.includes('if (allow) { RsRefreshGated(id, before); RsRefreshPaged(); }')],
  ['the gate refresh asks the core', p.includes('RecSkipEnsureCore.Gated(lot, outBefore, sRsOutLots, RsOutOf);') && p.includes('if (l != null && ids.Contains(l.LotId)) RsRefreshLot(l);')],
  ['the gate refreshes before the nothing-out answer', /RsRefreshPaged\(\);[^\n]*\n\s+if \(RecSkipNative\.Stat\(2\) == 0 && RecSkipNative\.Stat\(3\) == sRsPgJoined\) \{/.test(p)],
  ['the gate refreshes after its page-in', p.includes('RsRefreshGated(id, before); RsRefreshPaged(); }')],
  ['the drain refreshes', sk.includes('RsRefreshPaged();   // ahead')],
  ['the gate passes its lot and join total to the core', p.includes('id, delegate { return RsOutOf(id); }, delegate { return sRsPgJoined; });')],
  ['the join total is one tick old', p.includes('sRsPgJoined = sRsPgSeen;\n') && p.includes('finally { sRsPgSeen = RecSkipNative.Stat(3); }')],
  ['CbStep counts the tick', b.includes('try { RsFrame(CbNowUs()); }')],
  ['a gate yield joins what preceded it', p.includes('int n = RecSkipNative.Stat(3); Simulator.Sleep(0); RsSlept(token, id, n);') && p.includes('sRsPgJoined = paged;\n')],
  ['no refresh of unjoined objects', /if \(RecSkipNative\.Stat\(3\) != sRsPgJoined\) return;[^\n]*\n\s+int moved =/.test(p)],
  ['a skip has no household filter', sk.includes('if (!RsLotOk(l)) continue;')],
  ['the gates are applied with the cloudedborn patches', b.includes('ApplyRecSkipPlayer();')],
  ['move-in pages in before EA', /if \(!bOnLoad\) RsMoveIn\(\(Lot\)\(object\)this\);\s+MoveInOrig\(household, bOnLoad\);/.test(b)],
  ['move-in is quiet, ignores the answer and cannot wait', p.includes('RsEnd(RsBegin(id, null, null, false), id, "move-in", true, before);') && p.includes('return mayWait && CanYield();')],
  ['move-in lists what was out', p.includes('if (id != 0 && before > 0) RsListOut(id);')],
  ['world quit and load clear the waiting gates', (b.match(/sCbEpoch\+\+; RecSkipEnsureCore\.Clear\(\);/g) ?? []).length === 2],
  ['no player list without every gate', sk.includes('if (sRsGates && sRsEp != sCbEpoch) { sRsEp = sCbEpoch; RsWritePlayer(); }')],
  ['the move-in patch result is kept', b.includes('sRsMoveInGate = Patch(typeof(Lot), "MoveIn",')],
  ['the move-in gate counts as a gate', p.includes('bool ok = sRsMoveInGate;')],
  ['the gate state is reported after patching', p.includes('sRsGates = ok;') && p.includes('RsReportGates();   // now')],
  ['the stamp is nonzero only with every gate', p.includes('ViewerSend(39, sRsGates ? ') && p.includes('Substring(0, 8), 16) | 1u : 0u);')],
  ['the report is retried', /RsReportGates\(\);\r?\n\s+RsRefreshPaged/.test(sk)],
  ['the load that marks the world skips no record', /ClReadList\(world\);[^\n]*\n\s*if \(RkMarkLoad\(g_rkPlayer, g_rkPickN, g_clSkipN\)\) [^\n]*g_rkPickN = 0, g_rkPlayer = false;/.test(rd('../../../native/ts3native/clouded-recskip-ops.inl'))],
  ['code 39 reaches recskip', rd('../../../native/ts3native/unseen.cpp').includes('if (code == 39) return RkGatesMsg(lo);')],
  ['nothing out: allowed without a page-in', p.includes('if (RecSkipNative.Stat(2) == 0 && RecSkipNative.Stat(3) == sRsPgJoined) {')],
  ['a block tells the player', p.includes('if (!allow && !quiet) RsTell(failed ? kRsFailText : kRsBlockText);') && p.includes('failed = RecSkipEnsureCore.Failed;')],
  ['the gate step is op 17', p.includes('return RecSkipNative.Pick(17, Lo(l), Hi(l), 0, 0); };')],
];
const shape = pins(player, born);
for (const [what, ok] of shape) if (!ok) fail(what);

const WIRING: [string, string][] = [...PATHS.map(([, pin, m]): [string, string] => [pin, m]),
  ['"move-in", true', '"move-in", false'], ['null, null, false), id', 'null, null, true), id'], ['return mayWait && CanYield();', 'return CanYield();'], ['if (id != 0 && before > 0) RsListOut(id);', ''], ['sRsGates ? Convert', 'true ? Convert'], ['RsReportGates();   // now', '// now'], ['!allow && !quiet', '!allow'], ['bool ok = sRsMoveInGate;', 'bool ok = true;'],
  ['sRsOutLots.Remove(id)) RsRefreshLot(l);', 'sRsOutLots.Remove(id)) { }'], ['RsRefreshGated(id, before); ', ''], ['RsRefreshGated(id, 0); ', ''], ['failed ? kRsFailText : kRsBlockText', 'kRsBlockText'], ['failed = RecSkipEnsureCore.Failed;', ''], [' RsRefreshPaged(); }', ' }'], ['if (RecSkipEnsureCore.Waiting(DateTime.UtcNow.Ticks / 10000)) return;', ''], ['id, delegate { return RsOutOf(id); }, ', 'delegate { return 0; }, '],
  ['sRsPgJoined = sRsPgSeen;\n', '\n'],
  ['sRsPgSeen = RecSkipNative.Stat(3);', ''],
  ['sRsPgJoined = paged;\n', '\n'],
  ['if (RecSkipNative.Stat(3) != sRsPgJoined) return;', ''],
  [' && RecSkipNative.Stat(3) == sRsPgJoined) { RsRefreshGated', ') { RsRefreshGated'],
  [', delegate { return sRsPgJoined; });', ');'],
];
let wired = 0;
for (const [a, b] of WIRING) {
  if (!player.includes(a)) { fail('wiring anchor gone: ' + a); continue; }
  if (pins(player.replace(a, () => b), born).every(([, ok]) => ok)) fail(`wiring mutant survived: ${a} -> ${b}`); else wired++;
}

if (pins(player, born.replace('sRsMoveInGate = ', '')).every(([, ok]) => ok)) fail('wiring mutant survived: move-in patch result dropped'); else wired++;

console.log(bad ? `recskipensure FAILED (${bad})` : `recskipensure ok (mutants ${killed}/${MUTANTS.length}, wiring ${wired}/${WIRING.length + 1}, shape ${shape.length})`);
process.exit(bad ? 1 : 0);
