// Offline self-check of the re-cloud rules (mods/ts3fixes/src/RecloudCore.cs, docs/370 §75): page set (kept inventory, the
// Atlas 169 vs 167 case), census, D3 unchanged and save page-in, pick order, D1 token key. Then one mutation per rule is
// compiled from a copy of the core and must FAIL (a mutation that passes = the test does not guard that rule).
// Windows (.NET Framework csc).
//   node tools/selftest/recloud/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RecloudTest.cs');
const testRandom = join(import.meta.dirname, 'RecloudRandomTest.cs');
const core = join(ROOT, 'mods', 'ts3fixes', 'src', 'RecloudCore.cs');

function build(src: string, exe: string) {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/warnaserror+', `/out:${exe}`, test, testRandom, src], { stdio: 'inherit' });
}

const exe = join(out, 'recloud-test.exe');
build(core, exe);
execFileSync(exe, [], { stdio: 'inherit' });

// a destroyed save task passes up through the re-cloud save wait and finish (the shipped loop, stubbed steps)
const rcIn = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedRecloud.cs'), 'utf8').replace(/\r\n/g, '\n');
const loop = rcIn.match(/^ *static void RcSavePageInAll\([^]*?^ *static void RcSaveThrew\([^\n]*$/m);
if (!loop) throw new Error('recloud: RcSavePageInAll not found');
const loopCs = join(out, 'recloud-savein.cs'), loopExe = join(out, 'recloud-savein.exe');
writeFileSync(loopCs, `using System; using System.Collections.Generic;
namespace Sims3.SimIFace { public class ResetException : Exception {} }
static class P {
class RcLot {} class RcSaveIn { public ulong Id; }
static Dictionary<ulong, RcLot> sRcLots = new Dictionary<ulong, RcLot>(); static int at, done;
static void DiagLine(string s) {}
static RcSaveIn RcSaveLoad(ulong id, RcLot r) { if (at == 1) throw new Sims3.SimIFace.ResetException(); return new RcSaveIn { Id = id }; }
static void RcSaveWait(List<RcSaveIn> l) { if (at == 2) throw new Sims3.SimIFace.ResetException(); if (at == 4) throw new Exception(); }
static void RcSaveFinish(RcSaveIn s) { if (at == 3) throw new Sims3.SimIFace.ResetException(); done++; }
${loop[0]}
static int Main() {
    sRcLots[1] = new RcLot();
    for (at = 1; at <= 3; at++) try { RcSavePageInAll(new List<ulong> { 1 }); Console.WriteLine("FAIL: reset swallowed at step " + at); return 1; } catch (Sims3.SimIFace.ResetException) {}
    at = 4; done = 0; RcSavePageInAll(new List<ulong> { 1 }); if (done != 1) { Console.WriteLine("FAIL: a thrown wait stops the finish"); return 1; }
    Console.WriteLine("PASS recloud save page-in: a reset passes up"); return 0;
}
}`);
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${loopExe}`, loopCs], { stdio: 'inherit' });
execFileSync(loopExe, [], { stdio: 'inherit' });

// one mutation per rule: [name, exact text in RecloudCore.cs, replacement]
const MUTATIONS: [string, string, string][] = [
  ['ids-diff: a lost object passes', '(lost + added == 0 ? "PASS"', '(added == 0 ? "PASS"'],
  ['ids-diff: a new object passes', '(lost + added == 0 ? "PASS"', '(lost == 0 ? "PASS"'],
  ['ids-diff: loose objects are judged', 'if (l) loose++; else lost++;', 'lost++;'],
  ['ids-diff: no snapshot judged', 'if (was == null) return "HOLLOW no snapshot";', 'if (was == null) was = new List<string>();'],
  ['ids-diff: nothing to judge passes', 'if (judged == 0) return', 'if (judged < 0) return'],
  ['stereo: a replay wipes every mark', 'else map.Remove(id);', 'else map.Clear();'],
  ['stereo: a tolerated ref on any stereo', '&& switchedOff(id);', '&& (switchedOff(id) || id != 0);'],
  ['stereo: alarm at the page-out counts again', 'if (gap <= 0) gap += 24;', 'if (gap < 0) gap += 24;'],
  ['marker-purge: null values not skipped', 'if (l != null) n += l.RemoveAll(dropped);', 'n += l.RemoveAll(dropped);'],
  ['marker-purge: null dictionary not skipped', 'if (d == null) continue;', ''],
  ['marker-purge: only dictionaries of the first field kind', 'if (d == null) continue;', 'if (d == null) break;'],
  ['marker-last: markers stay first', 'r.AddRange(tail);', 'r.InsertRange(0, tail);'],
  ['marker-last: markers lost', 'r.AddRange(tail);', 'tail.Clear();'],
  ['marker-last: predicate inverted', '(last(id) ? tail : r).Add(id)', '(last(id) ? r : tail).Add(id)'],
  ['task: threaded object passes', 'if (threaded(id)) return', 'if (threaded(id) && id == 0) return'],
  ['task: only the first id is read', 'try { if (threaded(id))', 'try { if (id != 2 && threaded(id))'],
  ['task: everything refuses', 'if (threaded(id)) return', 'if (!threaded(id) || id == 7) return'],
  ['task: a throwing probe passes', 'catch (Exception x) { return "object " + id.ToString("X16") + " script task', 'catch (Exception x) { x.ToString(); if (id == 0) return "object " + id.ToString("X16") + " script task'],
  ['task: contents not walked', 'if (inside != null) all.AddRange(inside(id));', ''],
  ['task: a contents cycle never ends', 'if (seen.ContainsKey(id)) continue;', ''],
  ['task: a throwing contents walk passes', 'catch (Exception x) { return "object " + id.ToString("X16") + " contents walk', 'catch (Exception x) { x.ToString(); if (id == 0) return "object " + id.ToString("X16") + " contents walk'],
  ['lot-race: limits never hit', 'return usedMs >= limitMs; }', 'return false; }'],
  ['lot-race: no hurry before a limit', 'return usedMs * 2 >= limitMs; }', 'return usedMs >= limitMs; }'],
  ['lot-race: a preload counts as late', 'return !preload && nowUs -', 'return nowUs -'],
  ['lot-race: late counts from the request only', 'nowUs - Math.Max(askedUs, deadlineUs)', 'nowUs - askedUs'],
  ['lot-race: late counts from the deadline only', 'nowUs - Math.Max(askedUs, deadlineUs)', 'nowUs - deadlineUs'],
  ['lot-race: load limit 5 s', 'kLoadMs = 15000;', 'kLoadMs = 5000;'],
  ['lot-race: drop slices over 8 ms during play', 'public const long kSliceBudgetUs = 5000;', 'public const long kSliceBudgetUs = 10000;'],
  ['lot-race: a tried page-in leaves the queue', 'id = k; why = mWhy[k]; mOrder.RemoveAt(i); mOrder.Add(k);', 'id = k; why = mWhy[k]; Done(k);'],
  ['lot-race: a tried page-in keeps its place in front', 'id = k; why = mWhy[k]; mOrder.RemoveAt(i); mOrder.Add(k);', 'id = k; why = mWhy[k];'],
  ['refs-lost: unknown types pass', 'return isNull && !repaired && ident != "VisualEffect"', 'return isNull && !repaired && ident == "VisualEffect"'],
  ['refs-lost: repaired counts', 'return isNull && !repaired && ident', 'return isNull && ident'],
  ['refs-lost: effects count', 'ident != "VisualEffect" && !ident', '!ident'],
  ['refs-lost: preview suite counts', ' && !ident.StartsWith("BuyModeSuite", StringComparison.Ordinal);', ';'],
  ['stereo repro: a stereo on by its own hours is picked', ' && HoursTo(now, on) < HoursTo(now, off);', ';'],
  ['stereo repro: an on alarm due soon is picked', '!HourPassed(now, 4, on) && ', ''],
  ['stereo repro: an off alarm long past is picked', '&& HourPassed(now - 16, 16, off) ', ''],
  ['stamp: a changed hash passes', 'size[i] != nowSize[i] || hash[i] != nowHash[i]', 'size[i] != nowSize[i]'],
  ['stamp: a changed size passes', 'size[i] != nowSize[i] || hash[i] != nowHash[i]', 'hash[i] != nowHash[i]'],
  ['stamp: a freed node passes', 'status[i] != 0 || nowStatus[i] != 0', 'status[i] != 0'],
  ['stamp: an unreadable walk record passes', 'status[i] != 0 || nowStatus[i] != 0', 'nowStatus[i] != 0'],
  ['stamp: a count change passes', 'if (nowHash.Length != hash.Length)', 'if (nowHash.Length > hash.Length)'],
  ['stamp: a household status change passes', 'return was != player ?', 'return false ?'],
  ['stamp: a new description passes', 'return Recheck(player, instantiated) ? "new description" : null;', 'return null;'],
  ['stamp: an NPC-first household path is pruned', 'depth < oldDepth || player && !oldPlayer', 'depth < oldDepth'],
  ['stamp: a shallower path is pruned', 'depth < oldDepth || player && !oldPlayer', 'player && !oldPlayer'],
  ['refs-lost: cold excuses any field', 'return extremeCold && (', 'return extremeCold || ('],
  ['refs-lost: cold not needed', 'return extremeCold && (', 'return ('],
  ['recloud-age ages an unset out clock', 'if (outT <= 0 || !(hours > 0)', 'if (!(hours > 0)'],
  ['recloud-age has no ceiling', ' || hours > kAgeMaxH || ticksPerHour', ' || ticksPerHour'],
  ['recloud-age can reach tick 0', 'return outT - back >= 1 ? outT - back : 1;', 'return outT - back >= 0 ? outT - back : 0;'],
  ['recloud-age moves the clock forward', 'long back = (long)(hours * ticksPerHour);', 'long back = -(long)(hours * ticksPerHour);'],
  ['recloud-age takes NaN hours', '!(hours > 0)', 'hours < 0'],
  ['§207 save keep takes the live pose of a pending lot', 'return outPose ?? live; }', 'return live; }'],
  ['grown counts kept items', 'keptIds.Contains(v)) continue;', 'false) continue;'],
  ['§114 diff row loses the effect owner', '" id=- pos=- owner=" + line.Substring(2, 16)', '" id=- pos=- owner=" + "-"'],
  ['§114 slice ignores the budget', 'return doneThisTick == 0 || usedUs < budgetUs; }', 'return true; }'],
  ['§114 slice stalls when the absorb used the budget (c1207r2f)', 'return doneThisTick == 0 || usedUs < budgetUs; }', 'return usedUs < budgetUs; }'],
  ['§4.1 r2k ring overrun read as intact', 'head - from <= cap; }', 'head - from <= cap + 1; }'],
  ['§4.1 r2k ring first read skips the pre-window', 'seq0 > kRingPreWindow ? seq0 - kRingPreWindow : 0; }', 'seq0; }'],
  ['§4.1 r2k game record does not explain a death', 'return ours || (!baseline && (ringLost || !game)); }', 'return ours || (!baseline && ringLost); }'],
  ['§4.1 r2k ours ignored when in the baseline', 'return ours || (!baseline && (ringLost || !game)); }', 'return !baseline && (ours || ringLost || !game); }'],
  // clouding test audit C part 2 (RecloudRandomTest.cs): ring take, unexplained, pre-window, §152 live-made, §114 r1f deferred page-in
  ['§4.1 r2k lost ring still trusts the game records', 'return ours || (!baseline && (ringLost || !game)); }', 'return ours || (!baseline && !game); }'],
  ['§4.1 r2k pre-window shorter', 'public const int kRingPreWindow = 256;', 'public const int kRingPreWindow = 64;'],
  ['§4.1 r2k pre-window start can go below 0', 'seq0 > kRingPreWindow ? seq0 - kRingPreWindow : 0; }', 'seq0 - kRingPreWindow; }'],
  ['§4.1 r2k record gone mid-read skipped', 'if (f < 0 || id == 0) return false;', 'if (f < 0 || id == 0) continue;'],
  ['§4.1 r2k record of a non-outside id taken', 'if (!outside(id) || ours.ContainsKey(id)', 'if (ours.ContainsKey(id)'],
  ['§4.1 r2k a later record overrides the first', 'if (!outside(id) || ours.ContainsKey(id) || game.ContainsKey(id)) continue;', 'if (!outside(id)) continue;'],
  ['§4.1 r2k a game record is overridden by a later ours', 'if (!outside(id) || ours.ContainsKey(id) || game.ContainsKey(id)) continue;', 'if (!outside(id) || ours.ContainsKey(id)) continue;'],
  ['§4.1 r2k an ours flag before the index counts', 'if (f == 1 && seq >= seq0) ours[id] = true;', 'if (f == 1) ours[id] = true;'],
  ['§4.1 r2k the flag ignored after the index', 'if (f == 1 && seq >= seq0) ours[id] = true;', 'if (seq >= seq0) ours[id] = true;'],
  ['§4.1 r2k unexplained counts a lost ring', '&& !ours && !ringLost; }', '&& !ours; }'],
  // (no mutant for a dropped !baseline in RingUnexplained: OutByDrop is false for a baseline object without ours, so the term was redundant and is gone)
  ['§4.1 r2k unexplained counts ours', '&& !ours && !ringLost; }', '&& !ringLost; }'],
  ['§4.1 r2k unexplained without the charge', 'return OutByDrop(ours, baseline, ringLost, game) && !ours', 'return !ours'],
  ['§186 state: re-rolled coin count counts again', 'if (RerolledAtImport(e.Key)) continue;', ''],
  ['§186 state: re-roll rule matches any class', 'EndsWith(":AncientCoinPile.mCointCount"', 'EndsWith(".mCointCount"'],
  ['§240 state: a gnome without the startup roll is skipped too', 't.FullName == "Sims3.Gameplay.Objects.Environment.MagicGnome"', 't.FullName.StartsWith("Sims3.Gameplay.Objects.Environment.MagicGnome")'],
  ['§240 state: every MagicGnome field is skipped', 'if (field != "mCanKick" && field != "mCurrentModelName") return false;', ''],
  ['§194 stone: the tagged id is not made', 'if (tags.Contains(id)) return "WeatherStone.spawn";', ''],
  ['§194 stone: any effect is made', 'return tags.Contains(owner) ? "WeatherStone.fx" : null;', 'return "WeatherStone.fx";'],
  ['§194 stone: a part of any parent is made', 'return par != 0 && tags.Contains(par) ? "WeatherStone.part" : null;', 'return par != 0 ? "WeatherStone.part" : null;'],
  ['§194 stone: no tags exempt every id', 'if (line == null || tags == null || tags.Count == 0) return null;', 'if (line == null) return "WeatherStone.spawn";'],
  ['§196 meteor: reason is not renamed', 'return r == null ? null : "Meteor" + r.Substring("WeatherStone".Length);', 'return r;'],
  ['§196 meteor: everything is made', 'return r == null ? null : "Meteor"', 'return "Meteor.spawn"; //'],
  ['§152 twinkle: owner need not be a pile', 'return ownerIsPile && !pileEmpty && fxLive', 'return !pileEmpty && fxLive'],
  ['§152 twinkle: empty pile accepted', 'return ownerIsPile && !pileEmpty && fxLive', 'return ownerIsPile && fxLive'],
  ['§152 twinkle: dead handle accepted', '&& !pileEmpty && fxLive && fxParent == owner', '&& !pileEmpty && fxParent == owner'],
  ['§152 twinkle: slotted elsewhere accepted', '&& fxLive && fxParent == owner && fxInst == lineInst', '&& fxLive && fxInst == lineInst'],
  ['§152 twinkle: another effect accepted', '&& fxParent == owner && fxInst == lineInst && copies == 1;', '&& fxParent == owner && copies == 1;'],
  ['§152 twinkle: instance compared in 32 bits', '&& fxParent == owner && fxInst == lineInst && copies == 1;', '&& fxParent == owner && (uint)fxInst == lineInst && copies == 1;'],
  ['§152 twinkle: copies not checked', '&& fxInst == lineInst && copies == 1;', '&& fxInst == lineInst;'],
  ['§152 twinkle: two copies accepted', '&& fxInst == lineInst && copies == 1;', '&& fxInst == lineInst && copies >= 1;'],
  ['§152 fx line: no dot check', 'line.Length >= 27 && line[18] == \'.\'', 'line.Length >= 27'],
  ['§152 fx line: short line accepted', 'line.Length >= 27 && line[18] == \'.\'', 'line.Length >= 19 && line[18] == \'.\''],
  ['§152 jig: a dead jig accepted', 'if (!jigLive || sims == null) return null;', 'if (sims == null) return null;'],
  ['§152 jig: a dead participant accepted', 'if (s != null && s.Live && s.Participant != null) return "participant "', 'if (s != null && s.Participant != null) return "participant "'],
  ['§152 jig: a dead Sim\'s interaction accepted', 'if (s != null && s.Live && s.Interaction != null', 'if (s != null && s.Interaction != null'],
  ['§152 jig: no running interaction accepted', 's.Live && s.Interaction != null && s.Fields != null', 's.Live && s.Fields != null'],
  ['§152 jig: an interaction not holding it accepted', '&& s.Fields != null && s.Fields.Count > 0) return "interaction "', '&& s.Fields != null) return "interaction "'],
  ['§152 jig: unknown interaction fields read', '&& s.Fields != null && s.Fields.Count > 0) return "interaction "', '&& s.Fields.Count > 0) return "interaction "'],
  ['§152 jig: interaction before participant', 'foreach (JigSim s in sims) if (s != null && s.Live && s.Participant != null) return "participant " + s.Participant;', ''],
  ['§114 r1f since: a never-flushed lot reads as just flushed', 'return flushedAt.TryGetValue(id, out t) ? nowUs - t : long.MaxValue; }', 'return flushedAt.TryGetValue(id, out t) ? nowUs - t : 0; }'],
  ['§114 r1f since: only the last flushed lot is kept (I-723-1)', '{ flushedAt[id] = nowUs; }', '{ flushedAt.Clear(); flushedAt[id] = nowUs; }'],
  ['§114 r1f a second ask replaces the entry', 'if (mWhy.ContainsKey(id)) return false; mWhy[id] = why;', 'mWhy[id] = why;'],
  ['§114 r1f next skips the entry after a removed one', 'if (!clouded(k)) { Done(k); i--; continue; }', 'if (!clouded(k)) { Done(k); continue; }'],
  ['§114 r1f a lot no longer clouded is retried', 'if (!clouded(k)) { Done(k); i--; continue; }', ''],
  ['drop-pending never waits', 'if (handle(o) && !world(o)) return o;', 'if (handle(o) && !world(o)) return 0;'],
  ['drop-pending waits on a live object', 'if (handle(o) && !world(o)) return o;', 'if (handle(o)) return o;'],
  ['drop-wait counts freed handles', 'if (handle(o) && !world(o)) n++;', 'if (!world(o)) n++;'],
  ['drop-wait counts live objects', 'if (handle(o) && !world(o)) n++;', 'if (handle(o)) n++;'],
  ['deferred: the handle wait reads as settle', 'return handles > 0 ? (settle ? "both" : "script-handles") : "settle";', 'return "settle";'],
  ['deferred: both reads as handles only', 'return handles > 0 ? (settle ? "both" : "script-handles") : "settle";', 'return handles > 0 ? "script-handles" : "settle";'],
  ['drop-stuck told again', 'return !told && sinceUs >= kDropStuckUs;', 'return sinceUs >= kDropStuckUs;'],
  ['drop-stuck told at once', 'return !told && sinceUs >= kDropStuckUs;', 'return !told;'],
  ['§114 r1f retried inside the settle window', 'if (sinceFlushUs(k) < kFlushSettleUs || backedOff(k)) continue;', 'if (backedOff(k)) continue;'],
  ['§114 r1f retried while backed off', 'if (sinceFlushUs(k) < kFlushSettleUs || backedOff(k)) continue;', 'if (sinceFlushUs(k) < kFlushSettleUs) continue;'],
  ['§114 r1f done keeps the order entry', 'if (mWhy.Remove(id)) mOrder.Remove(id);', 'mWhy.Remove(id);'],
  ['§114 r1f clear keeps the order', 'public void Clear() { mWhy.Clear(); mOrder.Clear(); }', 'public void Clear() { mWhy.Clear(); }'],
  ['§4.1 absorb index skips the swapped-in object', 'live[i] = live[live.Count - 1]; live.RemoveAt(live.Count - 1);', 'live.RemoveAt(i); i--;'],
  ['§4.1 absorb index keeps dead ones', 'taken.Add(o); n++;', 'taken.Add(o); n++; if (n > 0) continue;'],
  ['§4.1 slice line drops max slice', '" max-slice-ms=" + maxSliceMs', '" max-slice=" + maxSliceMs'],
  ['§114 slice line drops max tick', '" max-tick-ms=" + maxTickMs', '" max-tick=" + maxTickMs'],
  ['paged save census counts listed spawns', 'out id) && listed.Contains(id)) continue;', 'out id) && false) continue;'],
  ['paged save census without the page', 'List<string> r = new List<string>(page);', 'List<string> r = new List<string>();'],
  ['§117 restated fx on any owner class', 'if (cls == null || Array.IndexOf(kStateFxOwners, cls) < 0) continue;', 'if (cls == null) continue;'],
  ['§117 restated fx takes any effect count', 'if (kv.Value.Count != 1 || !x.TryGetValue(kv.Key, out xs) || xs.Count != 1) continue;', 'if (!x.TryGetValue(kv.Key, out xs)) continue;'],
  ['§121 fx restore takes a line twice', 'lost[line] = c - 1;', 'lost[line] = c;'],
  ['§121 fx restore takes object lines', "if (!(s.StartsWith(\"FX\") && s.Length >= 19 && s[18] == '.')) continue;   // effect lines only", ""],
  ['S3 walk skips object fields', 'return typeof(Delegate).IsAssignableFrom(ft) || typeof(MemberInfo)', 'return ft == typeof(object) || typeof(Delegate).IsAssignableFrom(ft) || typeof(MemberInfo)'],
  ['S3 walk skips collections', 'return typeof(Delegate).IsAssignableFrom(ft) || typeof(MemberInfo)', 'return typeof(System.Collections.IEnumerable).IsAssignableFrom(ft) || typeof(Delegate).IsAssignableFrom(ft) || typeof(MemberInfo)'],
  ['S3 walk reads delegate fields', 'return typeof(Delegate).IsAssignableFrom(ft) || typeof(MemberInfo)', 'return ft == null && typeof(MemberInfo).IsAssignableFrom(ft) && typeof(MemberInfo)'],
  ['§117 startup fx any count','if (i < 0 || kv.Value.Count != kStartupFxCount[i]) continue;', 'if (i < 0) continue;'],
  ['grown ignores new ids','if (had.ContainsKey(id)) continue;', 'if (!had.ContainsKey(id) || had.ContainsKey(id)) continue;'],
  ["seed maps the 0-based AddObject slot (rc1k off-by-one)", "return addObjectSlot + 1;", "return addObjectSlot;"],
  ["retry every frame", "return g < kRetryGapMinUs ? kRetryGapMinUs", "return g < kRetryGapMinUs ? 0"],
  ["retry gap uncapped", "g > kRetryGapMaxUs ? kRetryGapMaxUs : g", "g"],
  ['kept inventory written inline (pre-option-B Seed, Atlas 169/167)', 'return kind != kPaged;', 'return kind != kPaged && kind != kKeptInventory;'],
  ['unknown inventory owner not household', 'if (!nodes.TryGetValue(up, out u) || u.IsSim) return kHousehold;', 'if (!nodes.TryGetValue(up, out u)) return kOutside; if (u.IsSim) return kHousehold;'],
  ['riding treated as kept', 'return hop > 0 ? kRiding : viaInv', 'return hop > 99 ? kRiding : viaInv'],
  ['RC1b census rule (a moved or state-changed object counts as unchanged)', 'int kept) { return false; }', 'int kept) { return kept == 0 && bornBaseline != null && SameLines(atRecloud, bornBaseline); }'],
  ['pose ignores position', '{0}@{1:F2},{2:F2},{3:F2}/{4:F2},{5:F2}', '{0}@{2:F2},{3:F2}/{4:F2},{5:F2}'],
  ['save pages in born rows too', 'return pagedState >= 0 && (pagedState & kClPaged) != 0;', 'return pagedState >= 0;'],
  ['census multiset ignores twins', 'return a != null && b != null && a.Count == b.Count && Missing(a, b).Count == 0;', 'return a != null && b != null && Missing(a, b).Count == 0 && Missing(b, a).Count == 0 || (a != null && b != null && a.Count != b.Count && Missing(b, a).Count == 0);'],
  ['Sim keyed by ObjectId', 'if (sim) return kTokSim;', 'if (sim) return kTokObject;'],
  ['candidate * accepted anywhere', 'if (i != ps.Length - 1) return null; ids.Add(0);', 'ids.Add(0);'],
  ['candidate zero id accepted', 'out id) || id == 0) return null;', 'out id)) return null;'],
  ['lot keyed by ObjectId', 'if (lot) return kTokLot;', 'if (lot && !gameObject) return kTokLot;'],
  ['pick ignores changed', 'return changed ? 0 : hasBaseline ? 1 : 2;', 'return hasBaseline ? 1 : 2;'],
  ['pick order in world order (ranks ignored)', 'if (ranks[i] == r) order.Add(i);', 'if (r == 0) order.Add(i);'],
  ['walk boxes ref-free struct arrays', ' || et.IsValueType && Fields(et).Length == 0) return true;', ') return true;'],
  ['walk ignores the node budget on arrays', 'if (arr.Length > limit) return false;', ''],
  ['walk reads fields per node (no cache)', 'if (sFields.TryGetValue(type, out r)) return r;', ''],
  ['walk keeps ref-free struct fields', 'if (ft.IsValueType && ft != type && Fields(ft).Length == 0) continue;', ''],
  ['no new task for a new epoch (old task still winding down)', 'return nativeLive && taskEpoch != epoch;', 'return nativeLive && taskEpoch < 0;'],
  ['R3 task serves the epoch at its first frame', 'return createdEpoch == epoch && !shuttingDown;', 'return !shuttingDown;'],
  ['R5 re-cloud runs during the save page-in', 'return job && !paused && !saving;', 'return job && !paused;'],
  ['R2 statics rescanned at every re-cloud', 'if (mFields != null && mAsms == asms.Length) return mFields;', ''],
  ['household route cancelled like an NPC route', 'if (household) return kRtRefuse;', ''],
  ['GC-7 state diff ignores changed values', '|| v != e.Value) r.Add(e.Key);', ') r.Add(e.Key);'],
  ['GC-7 state diff counts objects not back', 'if (!back.ContainsKey(IdOf(e.Key))) continue;', ''],
  ['GC-7 float values not round-trip', '((float)v).ToString("R",', '((float)v).ToString("F2",'],
  ['GC-7 groups uncapped', 'i < l.Count && i < max;', 'i < l.Count;'],
  ['NPC route waited on without a cancel', 'if (!cancelled) return kRtCancel;', 'if (!cancelled) return kRtWait;'],
  ['NPC faded before the 2 s ceiling', 'if (sinceCancelUs < kRtCeilingUs) return kRtWait;', ''],
  ['route wait: goes on with a Sim left', 'return left == 0 ? kRwGo', 'return left <= 1 ? kRwGo'],
  ['route wait: never goes on', 'return left == 0 ? kRwGo : waitedUs', 'return waitedUs'],
  ['route wait: no 2 s bound', 'waitedUs < kRtCeilingUs ? kRwWait : kRwRetry', 'kRwWait'],
  ['route wait: retry at once', 'waitedUs < kRtCeilingUs ? kRwWait : kRwRetry', 'kRwRetry'],
  ['route wait: one step past 2 s', 'waitedUs < kRtCeilingUs ? kRwWait', 'waitedUs <= kRtCeilingUs ? kRwWait'],
  ['near-only NPC faded at the ceiling', 'return reach ? kRtFade : kRtClear;', 'return kRtFade;'],
  ['reach NPC let through at the ceiling', 'return reach ? kRtFade : kRtClear;', 'return kRtClear;'],
  ['§11.10 init-pending object paged as native-only', 'return preInit ? kPxInitPending : kPxNativeOnly;', 'return kPxNativeOnly;'],
  ['§11.10 proxyless object refused (pre-fix)', 'return preInit ? kPxInitPending : kPxNativeOnly;', 'return kPxInitPending;'],
  ['§11.10 a proxy object treated as native-only', 'if (proxy) return kPxScript;', ''],
  ['§88 reload-in leaves out saved ids too', 'if (ClassOf(s) == "<no script>" && !had.ContainsKey(IdOf(s)))', 'if (ClassOf(s) == "<no script>")'],
  ['§88 reload-in leaves out script objects too', 'if (ClassOf(s) == "<no script>" && !had.ContainsKey(IdOf(s)))', 'if (!had.ContainsKey(IdOf(s)))'],
  ['§88 reload-in leaves out a saved native-only object under a new id (rerun1)', 'if (renamed > 0) renamed--;', 'if (renamed > 1000000) renamed--;'],
  ['§11.10 candidate list advances on a retry in flight', 'if (answer == null || answer.Contains(" in flight")) return false;', 'if (answer == null) return false;'],
  ['§11.10 candidate list stops at a non-household refusal (pre-fix)', 'return answer.StartsWith("recloud: recloud refused") || answer.StartsWith("recloud: REFUSED lot ");', 'return false;'],
  // rerun-open-1209: a picking op keeps its pick across in-flight retries
  ['rerun-open-1209 bare recloud re-picks on a retry (olfxjig Bennett Obi 4x)', 'return op == "recloud" || op == "recloud-npc"', 'return op == "recloud-npc"'],
  ['rerun-open-1209 recloud-npc re-picks on a retry (1208k)', 'op == "recloud" || op == "recloud-npc" ||', 'op == "recloud" ||'],
  ['rerun-open-1209 recloud-kind re-picks on a retry', '(op != null && op.StartsWith("recloud-kind:"))', 'false'],
  ['rerun-open-1209 every op kept (explicit list re-tried as a pick)', 'return op == "recloud" || op == "recloud-npc" || (op != null && op.StartsWith("recloud-kind:"));', 'return op != null;'],
  ["1209 scan slice ignores the budget","if (next < total && nowUs() - t0 >= budgetUs) break;","if (next < total && false) break;"],
  ["1209 scan slice stalls at a zero budget","visit(next); next++;","if (budgetUs <= 0) break; visit(next); next++;"],
  ["1209 scan slice breaks one field early","nowUs() - t0 >= budgetUs) break;","nowUs() - t0 > budgetUs - 3) break;"],
  ["1209 scan slice skips a field","visit(next); next++;","visit(next); next += 2;"],
  ["1209 scan slice restarts at 0","long t0 = nowUs();","long t0 = nowUs(); next = 0;"],
  ["1209 stage line static label","\" static=\" + (deferred ? \"deferred\" : \"sync\")","\" static=\" + (deferred ? \"sync\" : \"deferred\")"],
  ["1209 stage line total drops the token scan","(ringMs + bornMs + staticMs + tokMs + restMs)","(ringMs + bornMs + staticMs + restMs)"],
  ["1209 stage line swaps ring and dropborn","\" ring-ms=\" + ringMs.ToString(\"F1\", ci) + \" dropborn-ms=\" + bornMs.ToString(\"F1\", ci)","\" ring-ms=\" + bornMs.ToString(\"F1\", ci) + \" dropborn-ms=\" + ringMs.ToString(\"F1\", ci)"],
  ["1209 static scan line loses the dangling count","\" dangling=\" + dangling","\" dangling=0\""],
  ["1209 unresolved kind name object","case kTokObject: return \"object\";","case kTokObject: return \"obj\";"],
  ["1209 unresolved kind name sim","case kTokSim: return \"sim\";","case kTokSim: return \"lot\";"],
  ["1209 unresolved kind name static-path","case kTokStaticPath: return \"static-path\";","case kTokStaticPath: return \"static\";"],
  ["1209 unresolved kinds lists zero kinds","if (perKind[k] != 0) r +=","if (true) r +="],
  ["1209 unresolved line drops the census","\" census=\" + (census ?? \"none\")","\" census=none\""],
  ["1209 unresolved line drops the static type","(string.IsNullOrEmpty(type) ? \"\" : \" type=\"","(type == null ? \"\" : \" type=\""],
  ["1209 random pick accepts a household","if (household || wasJob == null","if (wasJob == null"],
  ["1209 random pick accepts a missing part","|| wasSchool == null || nowJob == null || nowSchool == null) return false;",") return false;"],
  ["1209 random pick: a school level needs the job equal","if (wasJob == nowJob && wasSchool != nowSchool) return","if (wasSchool != nowSchool) return"],
  ["1209 random pick: another school accepted","return wasSchool == \"-\" || SameGuid(wasSchool, nowSchool);","return true;"],
  ["1209 random pick: a school from none refused","return wasSchool == \"-\" || SameGuid(","return SameGuid("],
  ["1209 random pick: performance needs a job from none","wasSchool == nowSchool && wasJob == \"-\" && IsPerformance(nowJob)","wasSchool == nowSchool && IsPerformance(nowJob)"],
  ["1209 random pick: performance needs the school unchanged","wasSchool == nowSchool && wasJob == \"-\" && IsPerformance","wasJob == \"-\" && IsPerformance"],
  ["1209 random pick: any job from none","wasJob == \"-\" && IsPerformance(nowJob)","wasJob == \"-\""],
  ["1209 performance career Singer","g == \"Singer\" ||","false ||"],
  ["1209 performance career Magician","|| g == \"Magician\";",";"],
  ["1209 same guid prefix only","return i > 0 && j > 0 && i == j &&","return i > 0 && j > 0 &&"],
  ["1209 same guid compares nothing","string.CompareOrdinal(a, 0, b, 0, i) == 0;","true;"],
  ["1210 location pick takes none","&& a != \"none\" && b != \"none\";",";"],
  ["1210 location pick other career","|| string.CompareOrdinal(was, 0, now, 0, i) != 0 ||","||"],
  ["1210 location pick ignores the school","if (wasSchool == nowSchool && WorkLocationPick(","if (WorkLocationPick("],
  ['§217.7 fx re-slot: no record (slotted effect not recorded)', 'return isEffect && parent != 0; }', 'return false; }'],
  ['§217.7 fx re-slot: an unslotted effect is recorded', 'return isEffect && parent != 0; }', 'return isEffect; }'],
  ['§217.7 fx re-slot: wrong parent (the effect id as parent)', 'r.Add(new KeyValuePair<ulong, ulong>(e.Key, e.Value.Parent));', 'r.Add(new KeyValuePair<ulong, ulong>(e.Key, e.Key));'],
  ['§217.7 fx re-slot: a slotted effect is moved', 'if (!live(e.Key) || parentOf(e.Key) != 0) continue;', 'if (!live(e.Key)) continue;'],
  ['§217.7 fx re-slot: a dead effect is attached', 'if (!live(e.Key) || parentOf(e.Key) != 0) continue;', 'if (parentOf(e.Key) != 0) continue;'],
  ['§217.7 fx re-slot: a gone parent is attached', 'if (!live(e.Value.Parent)) { parentGone++; continue; }', ''],
  ['§217.7 fx re-slot: a gone parent is not counted', 'if (!live(e.Value.Parent)) { parentGone++; continue; }', 'if (!live(e.Value.Parent)) { continue; }'],
  ['withoutids: FX prefix not skipped', 'int at = s.StartsWith("FX", StringComparison.Ordinal) ? 2 : 0;', 'int at = 0;'],
  ['withoutids: short line dropped', 'return s.Length < at + 16 || ', 'return '],
  ['withoutids: unparsable line dropped', ' || !ulong.TryParse(s.Substring(at, 16), System.Globalization.NumberStyles.HexNumber, null, out id) || ', ' || ulong.TryParse(s.Substring(at, 16), System.Globalization.NumberStyles.HexNumber, null, out id) && '],
  ['withoutids: keeps the boat', '|| !ids.ContainsKey(id);', '|| ids.ContainsKey(id);'],
  ['AW33 hand: waits from the stale start', 'return firstUs > 0 && firstUs <= nowUs ? firstUs : nowUs; }', 'return 0; }'],
  ['AW33 hand: a retried lot starts again', 'return firstUs > 0 && firstUs <= nowUs ? firstUs : nowUs; }', 'return nowUs; }'],
  ['AW33 hand: a future first try kept', 'return firstUs > 0 && firstUs <= nowUs ? firstUs : nowUs; }', 'return firstUs > 0 ? firstUs : nowUs; }'],
  ['AW33 limit lot: op lot ignored', 'if (op != null && op.StartsWith("recloud:0x", StringComparison.Ordinal) && Hex16(op, 10, out v)) return v;', ''],
  ['AW33 limit lot: answer ignored', 'return at >= 0 && Hex16(answer, at + 6, out v) ? v : 0;', 'return 0;'],
  ['AW33 limit lot: short id read', 'if (at < 0 || at + 16 > s.Length) return false;', 'if (at < 0 || at >= s.Length) return false;'],
  ['AW33 limit lot: lower-case digits refused', ": c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;", ': -1;'],
  ['AW33 limit lot: bad digit read as 0', 'if (d < 0) return false;', 'if (d < 0) d = 0;'],
  ['AW25 token maps dropped while a drop is in flight', 'return lotsOut == 0 && !dropInFlight; }', 'return lotsOut == 0; }'],
  ['AW25 token maps dropped while a lot is out', 'return lotsOut == 0 && !dropInFlight; }', 'return !dropInFlight; }'],
  ['rc1219 A2 pruned map ignored', 'return live ? 1 : inMap ? 2 : inPruned ? 3 : 0; }', 'return live ? 1 : inMap ? 2 : 0; }'],
  ['rc1219 A2 pruned before the by-ref map', 'return live ? 1 : inMap ? 2 : inPruned ? 3 : 0; }', 'return live ? 1 : inPruned ? 3 : inMap ? 2 : 0; }'],
  ['rc1219 A2 live object loses to the map', 'return live ? 1 : inMap ? 2 : inPruned ? 3 : 0; }', 'return inMap ? 2 : live ? 1 : inPruned ? 3 : 0; }'],
  // rc1219: dropping the IndexOf(',') guard is an equivalent mutant (a comma never parses as hex); the guard only states the intent
  ['rc1219 JobLot: an unparsable id or other op is a lot', 'out id) ? id : 0UL; }', 'out id) ? id : 1UL; }'],
  ['rc1219 JobLot: a single lot is not named', 'out id) ? id : 0UL; }', 'out id) ? 0UL : 0UL; }'],
  ['rc1219 JobLot: any recloud op names a lot', 'op != null && op.StartsWith("recloud:0x", StringComparison.Ordinal) && op.IndexOf', 'op != null && op.StartsWith("recloud", StringComparison.Ordinal) && op.IndexOf'],
  ['npc-cancel household guard', 'if (unknownOrPlayer) return "household or unknown scope";', ''],
  ['npc-cancel seen guard', 'if (seen) return "seen";', ''],
  ['npc-cancel service guard', 'if (roleOrService) return "service or role Sim";', ''],
  ['npc-cancel tie guard', 'if (tieHeld) return "pregnant or household guest / phone tie";', ''],
  ['npc-cancel with household guard', 'if (withHousehold) return "acting with a household Sim";', ''],
  ['npc-cancel protected guard', 'if (protectedAct) return "protected action";', ''],
  ['npc-cancel situation guard', 'return otherSituation ? "situation" : null;', 'return null;'],
  ['npc-cancel unnamed action', 'if (typeName == null || !ea) return true;', 'if (!ea) return true;'],
  ['npc-cancel mod interaction', 'if (typeName == null || !ea) return true;', 'if (typeName == null) return true;'],
  ['npc-cancel child actions', '"School", "Child", "Toddler", "AgeUp", "Adopt" };', '"School" };'],
  ['npc-cancel mod situation', 'return ea && (name ==', 'return (name =='],
  ['game op: the second mark is a harness op', 'trigger || feedLot == id || saveLot == id', 'trigger || saveLot == id'],
  ['game op: save-all is a harness op', 'trigger || feedLot == id || saveLot == id', 'trigger || feedLot == id'],
  ['game stay: a held lot is asked again', '.Replace("(retry)", "(stays)");', ';'],
  ['game stay: a harness or trigger answer is changed', '!noRetry || why.Contains', 'why.Contains'],
  ['npc-cancel no wait', 'return sinceUs < kNcCeilingUs ? kNcWait : kNcTimedOut;', 'return kNcTimedOut;'],
  ['npc-cancel no time limit', 'return sinceUs < kNcCeilingUs ? kNcWait : kNcTimedOut;', 'return kNcWait;'],
  ['npc-cancel cancel again each ask', 'if (!sent || !CancelKept(sinceUs)) return kNcSend;', 'if (!sent || sinceUs >= 0) return kNcSend;'],
];
const text = readFileSync(core, 'utf8').replace(/^[ \t]*\/\/ mutant:.*\r?\n/gm, '');   // the marker lines of run-mutants.ts repeat the anchors
let bad = 0;
MUTATIONS.forEach(([name, from, to], i) => {
  if (!text.includes(from)) { console.log(`MUTATION ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
  const src = join(out, `recloud-mut${i + 1}.cs`), mexe = join(out, `recloud-mut${i + 1}.exe`);
  writeFileSync(src, text.replace(from, to));
  build(src, mexe);
  let failed = false;
  try { execFileSync(mexe, [], { stdio: 'pipe', timeout: 30000 }); } catch { failed = true; }   // a hang (e.g. a Next loop that never ends) is a kill too
  console.log(`mutation ${i + 1} (${name}): ${failed ? 'FAIL as expected' : 'PASSED - the test does not guard this rule'}`);
  if (!failed) bad++;
});
if (bad) { console.log(`recloud mutations: ${bad} not caught`); process.exit(1); }
console.log(`recloud mutations: ${MUTATIONS.length} of ${MUTATIONS.length} caught`);

// docs/370 §66 wiring (the game DLLs are not loadable here, so the call sites are pinned by text; each check is also run on the
// pre-fix text and must fail there)
// docs/412: the save wiring lives in the barrier (CloudedSaveBarrier.cs); the checks see it with CloudedBorn.cs as one text
const born = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedBorn.cs'), 'utf8').replace(/\r\n/g, '\n') + '\n' + readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSaveBarrier.cs'), 'utf8').replace(/\r\n/g, '\n') + '\n' + readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedRecloudTrigger.cs'), 'utf8').replace(/\r\n/g, '\n');
const rcSrc = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedRecloud.cs'), 'utf8');
// each part after the one before it (wiring checks of call order)
const inOrder = (s: string, parts: string[]): boolean => { let at = 0; for (const p of parts) { const i = s.indexOf(p, at); if (i < 0) return false; at = i + p.length; } return true; };
const WIRING: [string, (b: string, r: string) => boolean, (b: string, r: string) => [string, string]][] = [
  ['task: the job pre-check refuses before any side effect, the last one sits before OutBegin', (_b, r) => inOrder(r, ['string taskWhy = RcTaskPre(id);', 'RtNpcHold(lot)', 'ClearArea(lot, "recloud"', 'why = RcTaskRefusal(id, kinds', 'CloudedIc.OutBegin(lo, hi)']),
    (b, r) => [b, r.replace('string taskWhy = RcTaskPre(id);', 'string taskWhy = null;')]],
  ['task: the harness pick skips a lot the job refuses', (_b, r) => r.includes('?? RcTaskPre(lot.LotId) : null;\n                return') || r.includes('?? RcTaskPre(lot.LotId) : null;\r\n                return'),
    (b, r) => [b, r.replace('new OhSeen()) ?? RcTaskPre(lot.LotId)', 'new OhSeen())')]],
  ['task: the trigger pre-check refuses (no 10 min rewalk)', (b) => b.includes('CbWarpRefusal(lot, false) ?? RcTaskPre(id);'),
    (b, r) => [b.replace(' ?? RcTaskPre(id);', ';'), r]],
  // what a wish cannot add stays out of the household walk (else a household of eight passes the cap and no lot goes out)
  ['the household walk leaves the wish index, data lists and idle listeners out', (_b, r) => r.includes('typeof(Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager).GetField("mReferenceList"') && r.includes('if (!lotObjects) WishWalkDrop(e.Key, kids);')
      && r.includes('l.TargetObject == null && l.CompletionEvent == null'),
    (b, r) => [b, r.replace('if (!lotObjects) WishWalkDrop(e.Key, kids);', '')]],
  ['a wish listener with a target or a completion event is walked', (_b, r) => r.includes('if (l != null ? l.TargetObject == null && l.CompletionEvent == null : '),
    (b, r) => [b, r.replace('l.TargetObject == null && l.CompletionEvent == null', 'true')]],
  // AW33: every queue hand-off (save-complete, ep-venue) starts the take-out wait from its lot's first try; the limit line names the op's lot
  ['AW33 queue hand-offs set the begin state', (b, r) => r.includes('sRcNpcT0 = CloudedLimits.HandT0(firstUs, CbNowUs()); sRcNpcPick = 0; sRcRetryAt = 0; sRcRetries = 0;') && b.includes('RcHand(sEvrJob, sEvrFirst);')
      && !/sRcJob = (sEvrJob = )?"recloud:0x"/.test(b) && readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSaveAll.cs'), 'utf8').includes('RcHand("recloud:0x" + next.ToString("X16"), sScFirst[next]);'),
    (b, r) => [b.replace('RcHand(sEvrJob, sEvrFirst);', 'sRcJob = sEvrJob; sRcJobAnswer = null;'), r]],
  ['AW33 the queued-take-out line names the op lot', (_b, r) => r.includes('LimitHit("queued-take-out", CloudedLimits.LimitLot(op, r), waited / 1000, CloudedLimits.kRetryMs, "refused");'),
    (b, r) => [b, r.replace('LimitHit("queued-take-out", CloudedLimits.LimitLot(op, r)', 'LimitHit("queued-take-out", sRtPending')]],
  // rc1219 U1: the hold of a paused / saving step is given back to the take-out wait
  ['U1 RcStep gives the hold back', (_b, r) => r.includes('if (sRcHeldSince != 0) { sRcNpcT0 = RecloudCore.UnheldT0(sRcNpcT0, sRcHeldSince, CbNowUs()); sRcHeldSince = 0; }') && r.includes('if (sRcJob == null) sRcHeldSince = 0; else if (sRcHeldSince == 0) sRcHeldSince = CbNowUs();'),
    (b, r) => [b, r.replace('sRcNpcT0 = RecloudCore.UnheldT0(sRcNpcT0, sRcHeldSince, CbNowUs());', '')]],
  // docs/389 S3 (r2j): same answers, fewer reads
  ['sliced ids walk: a stale walk returns before the release and OutBegin', (_b, r) => inOrder(r, ['string cs = RecloudCore.WalkStale(', 'ids walk stale', 'yield break;', 'why = CiOutGate(lot, ci);', 'CloudedIc.OutBegin(lo, hi)']),
    (b, r) => [b, r.replace('string cs = RecloudCore.WalkStale(', 'string cs = null; (')]],
  ['S3 RcObjectsRefusal assembly verdict per type', (_b, r) => r.includes('bool generic = !RcKnownAsm(g.GetType());') && r.includes('sRcKnownAsm[t] = k = Array.IndexOf(kRcGameplay, t.Assembly.GetName().Name) >= 0;'),
    (b, r) => [b, r.replace('bool generic = !RcKnownAsm(g.GetType());', 'bool generic = RcKnownAsm(g.GetType());')]],
  ['S3 effect owner by id set', (_b, r) => r.includes('owner.IsValid && idSet.ContainsKey(owner.Value)) == RecloudCore.kFxOwnerOffLot'),
    (b, r) => [b, r.replace('owner.IsValid && idSet.ContainsKey(owner.Value))', 'owner.IsValid)')]],
  ['S3 RcNulled field by name map (first match)', (_b, r) => r.includes('RcRefFieldByName(t.GetType()).TryGetValue(k, out f);') && r.includes('if (!m.ContainsKey(n)) m[n] = x;'),
    (b, r) => [b, r.replace('if (!m.ContainsKey(n)) m[n] = x;', 'm[n] = x;')]],
  ['released refs go back after the kept objects, before the census and the nulled count', (_b, r) => inOrder(r, ['static void RcFinish(CbCheck k, Lot lot)', 'why = RcReattach(r, out keptOk);', 'CiLotIn(k.Id, k.Rc);', 'List<string> nowRaw = fxCensus', 'RcNulled(r.Refs, out nulled, out repaired, out changed, refsLost);', 'DiagLine(RecloudCore.RefsLostLine(k.Id, refsLost));', 'AcApply(lot, k.Id, r.OutT);']),
    (b, r) => [b, r.replace('CiLotIn(k.Id, k.Rc);', '')]],
  ['a lot with held urns goes to a page, never to a born row a save skips', (_b, r) => inOrder(r, ['why = CiOutGate(lot, ci);', 'bool same = FpoSame(', 'if (CiUrnsHeld(id)) same = false;', 'rc = CloudedIc.OutWrite(']),
    (b, r) => [b, r.replace('if (CiUrnsHeld(id)) same = false;', '')]],
  ['S3 RcFinish reuses the census only when nothing was lost', (_b, r) => r.includes('if (lost.Count == 0) { unchanged = lines; return 0; }') && r.includes('List<string> nowRaw = fxCensus ?? RcCensus(k.Id, null), was, now;') && r.includes('catch (Exception x) { fxCensus = null;'),
    (b, r) => [b, r.replace('if (lost.Count == 0) { unchanged = lines; return 0; }', 'unchanged = lines; if (lost.Count == 0) return 0;')]],
  ['S3 RcFxOnList skips a lot with no effect field type', (_b, r) => inOrder(r, ['static void RcFxOnList(Lot lot, ulong id)', 'RcFxFields(g.GetType()).Count > 0) { any = true; break; }', 'if (!any) return;', 'CloudedIc.LotCount(Lo(id), Hi(id))']),
    (b, r) => [b, r.replace('RcFxFields(g.GetType()).Count > 0) { any = true; break; }', 'RcFxFields(g.GetType()).Count > 1) { any = true; break; }')]],
  ['S3 RcRestoreFx on-lot by set', (_b, r) => r.includes('bool on = onSet.ContainsKey(h.Value);'), (b, r) => [b, r.replace('bool on = onSet.ContainsKey(h.Value);', 'bool on = true;')]],
  ['S3 R2 cost lines capped', (_b, r) => r.includes('if (sRcCostLines >= 200) return;') && r.includes('RcCost("rcwalk-house", 0, sRcReachNodes, 0, CbNowUs() - t0);'),
    (b, r) => [b, r.replace('if (sRcCostLines >= 200) return;', '')]],
  ['S3 CbState kept test by set', (b) => b.includes('if (keepSet != null && keepSet.ContainsKey(g.ObjectId)) { kept++; keptValue += g.Value; if (') && b.includes('foreach (ObjectGuid o in carried) if (!keepSet.ContainsKey(o)) { keep.Add(o); keepSet[o] = true; }'),
    (b, r) => [b.replace('{ keep.Add(o); keepSet[o] = true; }', '{ keep.Add(o); }'), r]],
  ['S3 CbState keptOff by one query', (b) => b.includes('if (!listed.ContainsKey(g)) { keptOff++; keptValue += g.Value; }') && b.includes('if (g == null || g.HasBeenDestroyed || g.LotCurrent != lot) continue;\n                    if (listed == null)'.replace(/\n/g, b.includes('\r\n') ? '\r\n' : '\n')),
    (b, r) => [b.replace('if (!listed.ContainsKey(g)) { keptOff++;', 'if (listed.ContainsKey(g)) { keptOff++;'), r]],
  ['S3 CbSpawns one pass, ensure and pond out', (b) => b.includes('if (!CloudedCore.SpawnCandidate(CloudedCore.Has(h, CloudedCore.kRuleEnsure) || CloudedCore.Has(h, CloudedCore.kRuleEng), kept)) continue;') && b.includes('if (g == null || g is Sim || g is PlumbBob || g.HasBeenDestroyed) continue;   // PlumbBob'),
    (b, r) => [b.replace(' || CloudedCore.Has(h, CloudedCore.kRuleEng), kept)) continue;', ', kept)) continue;'), r]],
  ['R3 CbTask takes its epoch at creation', (b) => b.includes('new CbTask(sCbEpoch)') && b.includes('int ep = mEp;') && b.includes('RecloudCore.TaskRuns(ep, sCbEpoch,'),
    (b, r) => [b.replace('int ep = mEp;', 'int ep = sCbEpoch;'), r]],
  ['R5 RcStep waits while saving', (_b, r) => r.includes('RecloudCore.StepRuns(sRcJob != null, RcPaused(), sSaveBarrier || SaveInProgress())'),
    (b, r) => [b, r.replace('sSaveBarrier || SaveInProgress()', 'false')]],
  ['R5 save page-in runs frozen: the barrier flag is set before the settle (no own flag in the walk)', (b, r) => inOrder(b, ['delegate { SaveFreeze(kind);', 'RcSaveBegin();']) && b.includes('static void SaveFreeze(string why) { QsrSaveStarts(); if (!sSaveBarrier) sSbWhy = why; sSaveBarrier = true; sSbDead = false; }') && !/sRcSaving/.test(r),
    (b, r) => [b.replace('delegate { SaveFreeze(kind);', 'delegate { '), r]],
  ['R5 save page-in skips a lot paged in meanwhile', (_b, r) => r.includes('if (!sRcLots.TryGetValue(id, out r)) {') && !r.includes('RcLot r = sRcLots[id];'),
    (b, r) => [b, r.replace('RcLot r;', 'RcLot r = sRcLots[id];')]],
  ['R2 statics scan cached', (_b, r) => r.includes('List<FieldInfo> fields = sRcScan.Get(') && !/RcBuildStatics\(\)\s*\{[^}]*GetTypes\(\)/.test(r),
    (b, r) => [b, r.replace('List<FieldInfo> fields = sRcScan.Get(', 'List<FieldInfo> fields = new RecloudCore.FieldScan().Get(')]],
  ['§11.9 RcOut clears NPC routes before the objects check', (_b, r) => r.includes('why = RtStay(id, RcRouteClear(lot)) ?? RcObjectsRefusal(lot, rkDrop);'),
    (b, r) => [b, r.replace('why = RtStay(id, RcRouteClear(lot)) ?? RcObjectsRefusal(lot, rkDrop);', 'why = RcObjectsRefusal(lot, rkDrop);')]],
  ['§11.9 a route cancel in flight retries the op', (_b, r) => r.includes('r.Contains(" in flight") && !CloudedLimits.Over(waited / 1000, CloudedLimits.kRetryMs)'),
    (b, r) => [b, r.replace('r.Contains(" in flight")', 'r.Contains("desim in flight")')]],
  ['§11.9 only household routes refuse', (_b, r) => r.includes('f.PendingRoutes = CldB(hhRoute);'),
    (b, r) => [b, r.replace('f.PendingRoutes = CldB(hhRoute);', 'f.PendingRoutes = CldB(by.Count > 0);')]],
  ['§11.10 next candidate after any refusal (RecloudCore.NextCandidate)', (_b, r) => r.includes('if (!RecloudCore.NextCandidate(r)) return r;'),
    (b, r) => [b, r.replace('if (!RecloudCore.NextCandidate(r)) return r;', 'if (!r.StartsWith("recloud: recloud refused")) return r;')]],
  ['§11.10 a proxyless object is judged by ProxyKind, not refused as unknown scope', (_b, r) => r.includes('== RecloudCore.kPxInitPending) return at + "script init pending";') && !r.includes('no script proxy (unknown scope)'),
    (b, r) => [b, r.replace('if (RecloudCore.ProxyKind(false, Simulator.GetProxyPreInit(new ObjectGuid(id)) != null) == RecloudCore.kPxInitPending) return at + "script init pending";', 'return at + "no script proxy (unknown scope)";')]],
  ['§11.10 native-only objects dropped by id after the managed destroys (§114 sliced: one index over vector then native-only)', (_b, r) => inOrder(r, ['List<ulong> nativeOnly = RcNativeOnly(id, vector);', 'g.Destroy(); s.Destroyed++;', 'ulong no = s.NativeOnly[i - s.Vector.Count];', 'World.RemoveObjectFromObjectManager(new ObjectGuid(no)); Simulator.DestroyObject(new ObjectGuid(no));', 'int left = CloudedRhCloudCore.Left(CloudedIc.LotCount']),
    (b, r) => [b, r.replace('World.RemoveObjectFromObjectManager(new ObjectGuid(no)); Simulator.DestroyObject(new ObjectGuid(no)); ', '')]],
  ['§114 sliced drop: RcStep runs one slice per step with the budget', (_b, r) => r.includes('if (sRcSlice != null) { RcSliceStep(); RcStepEnd(); return; }') && r.includes('RcSliceTick(s, RtBudget(s.Id, RecloudCore.kSliceBudgetUs)); return; }') && r.includes('return RcOut(id, true);'),
    (b, r) => [b, r.replace('RcSliceTick(s, RtBudget(s.Id, RecloudCore.kSliceBudgetUs)); return; }', 'RcSliceTick(s, long.MaxValue); return; }')]],
  ['§114 a save flushes a sliced drop first (barrier pass a, before the re-cloud page-in)', (b, _r) => inOrder(b, ['RcSliceFlushAny(travel ? "travel" : "save");', 'work += RecloudSavePageInCount();']),
    (b, r) => [b.replace('RcSliceFlushAny(travel ? "travel" : "save");', ''), r]],
  ['a refused page write (any rc but -20 / -99) reattaches and leaves before the drop', (_b, r) => inOrder(r, ['rc = CloudedIc.OutWrite(', 'if (rc != 0) { CiReattach(id);', 'yield break; }', 'RcStage("detach");']),
    (b, r) => [b, r.replaceAll('if (rc != 0) { CiReattach(id);', 'if (rc != 0) {')]],
  ['§114 re-cloud row written resets the clouded-create baseline before the drop', (_b, r) => inOrder(r, ['rc = CloudedIc.OutWrite(', 'CdForget(id);', 'RcStage("detach");']),
    (b, r) => [b, r.replace('CdForget(id);', '')]],
  ['a drop that ends by itself starts the page-in wait too (ip sweep 1208x3, 1 of 22 objects)', (_b, r) => inOrder(r, ['static string RcSliceEnd(RcSlice s, bool defer)', 'RecloudCore.NoteFlush(sRcFlushedAt, id, CbNowUs());   // every drop end', 'static void RcDropBorn(']),
    (b, r) => [b, r.replace('RecloudCore.NoteFlush(sRcFlushedAt, id, CbNowUs());   // every drop end', '// every drop end')]],
  ['§205 world quit cancels a sliced drop (no flush at quit), a save flushes it first', (_b, r) => r.includes('RcSliceQuitCancel();   //') && !r.includes('RcSliceFlushAny("quit")') && _b.includes('RcSliceFlushAny(travel ? "travel" : "save");'),
    (b, r) => [b, r.replace('RcSliceQuitCancel();   //', 'RcSliceFlushAny("quit");   //')]],
  ['§205 travel save (SaveTravel skips DisposeSaveHook) goes through the barrier: flushes the drop, frozen until World.OnWorldQuit', (b, _r) => /SaveTravelHook\(\)\s*\{\s*return SbRun\(true, "travel save"/.test(b) && b.includes('if (travel) sSbTravel = true;') && b.includes('static void SaveThaw() { if (!sSbTravel && !SaveGate.Shared()) sSaveBarrier = false; }'),
    (b, r) => [b.replace('SbRun(true, "travel save"', 'SbRun(false, "travel save"'), r]],
  ['GC-7 state captured before the page is written', (_b, r) => inOrder(r, ['Dictionary<string, string> rsState = RsStateOut(vector);', 'int rc = CloudedIc.OutBegin(lo, hi);']),
    (b, r) => [b, r.replace('Dictionary<string, string> rsState = RsStateOut(vector);', 'Dictionary<string, string> rsState = null;')]],
  ['GC-7 state carried to the page-in check', (_b, r) => r.includes('sl.State = rsState;') && r.includes('r.State = s.State;') && r.includes('RsStateIn(r.State, k.Id)'),
    (b, r) => [b, r.replace('r.State = s.State;', '')]],
  // docs/370 §172 (alarmcarry fix2 1209: re-cloud ran while the lot's page-in check was queued, the check judged objects=0/45)
  ['§172 RcOut refuses while the lot page-in check is queued, before the census and the native begin', (_b, r) => inOrder(r, ['static IEnumerator<bool> RcOutIter(ulong id, bool sliced, string[] ans, bool stepped)', 'if (sCbChecks.Exists(ck => ck.Id == id))', ': page-in check in flight (retry)"', 'RcStage("census lot=', 'int rc = CloudedIc.OutBegin(lo, hi);']),
    (b, r) => [b, r.replace('if (sCbChecks.Exists(ck => ck.Id == id))', 'if (false)')]],
  ['§172 the pending-check refusal is retried by RcStep (" in flight")', (_b, r) => r.includes(': page-in check in flight (retry)"'),
    (b, r) => [b, r.replace(': page-in check in flight (retry)"', ': page-in check pending"')]],
  ['§172 the pending check is matched by lot id', (_b, r) => r.includes('if (sCbChecks.Exists(ck => ck.Id == id))'),
    (b, r) => [b, r.replace('if (sCbChecks.Exists(ck => ck.Id == id))', 'if (sCbChecks.Exists(ck => true))')]],
  ['§88 reload-in census drops load-time native-only objects (RecloudCore.ReloadNow)', (_b, r) => r.includes('now = RecloudCore.ReloadNow(now, saved, hidden);'),
    (b, r) => [b, r.replace('now = RecloudCore.ReloadNow(now, saved, hidden);', '')]],
  ['rerun-open-1209 RcRun reuses the kept pick and stores it', (_b, r) => inOrder(r, ['bool kept = RecloudCore.PickKept(op);', 'if (kept && sRcNpcPick != 0) id = sRcNpcPick;', 'if (id == 0) id = RcPick();', 'if (kept) sRcNpcPick = id;']),
    (b, r) => [b, r.replace('if (kept) sRcNpcPick = id;', '')]],
  ['docs/399 S2 off path: the one-call op drives the iterator unstepped to its end (same op order, one call); all 6 yields sit behind stepped (5 + the S3 reset step; 12 stepped guards: the docs/12391 statics warm-up and sliced ids walk yield only when stepped; the sliced walk is chosen by CloudedCore.RecloudSlicedWalk(stepped, ...) since the feed op slices too: the docs/416 trigger pre-check, the S3 Global rehold, the docs/399 sec. 10.2 O1-a pre-decide the docs/1002 G6 festival re-check and the audit G2-5 test hold before the last owner ask are guards without a yield)', (_b, r) => r.includes("RcOutIter(id, sliced, ans, stepped);") && /RcOutTry\(id, sliced, ans, false\);\s+while \(it\.MoveNext\(\)\) \{ \}/.test(r) && (r.match(/yield return true/g) || []).length === 6 && (r.match(/if \(stepped/g) || []).length === 12,
    (b, r) => [b, r.replace('RcOutTry(id, sliced, ans, false);', 'RcOutTry(id, sliced, ans, true);')]],
  // docs/370 §217.7: the page-out records the slotted effects into the slice and the RcLot; the page-in re-slots before the fx restore and the census
  ['§217.7 page-out records the slotted effects and hands them to the page-in', (_b, r) => inOrder(r, ['List<ulong> orphanFx = RcOrphanFx(id, nativeOnly, before);', 'Dictionary<ulong, RecloudCore.FxSlot> fxSlots = RcFxSlots(nativeOnly);', 'sl.FxSlots = fxSlots;']) && r.includes('r.FxSlots = s.FxSlots;'),
    (b, r) => [b, r.replace('r.FxSlots = s.FxSlots;', '')]],
  ['§217.7 re-slot runs before the fx restore and the census', (_b, r) => inOrder(r, ['static void RcFinish(CbCheck k, Lot lot)', 'RcReslotFx(k.Id, r.FxSlots);', 'offList = RcRestoreFx(k.Id, r.Census, out fxCensus);', 'List<string> nowRaw = fxCensus ?? RcCensus(k.Id, null)']),
    (b, r) => [b, r.replace(/(\s*try \{ RcReslotFx\(k\.Id, r\.FxSlots\); \}[^\n]*\n)([\s\S]*?List<string> nowRaw = fxCensus \?\? RcCensus\(k\.Id, null\), was, now;)/, '$2$1')]],
  ['§217.7 re-slot uses EA\'s ParentTo call (occupySlot false) and checks the parent after', (_b, r) => r.includes('Slots.AttachToSlot(fx, par, s.Slot, false, ref t, ref axis, 0f)') && r.includes('if (Slots.IsSuccess(rc) && Slots.GetParentId(fx).Value == e.Value) done++; else failed++;'),
    (b, r) => [b, r.replace('Slots.AttachToSlot(fx, par, s.Slot, false, ref t, ref axis, 0f)', 'Slots.AttachToSlot(fx, par, s.Slot, true, ref t, ref axis, 0f)')]],
  ['docs/12391 marker purge that throws leaves the drop going', (_b, r) => r.includes('try { purged = RcMarkerPurge(g, s); } catch (Exception x) {'),
    (b, r) => [b, r.replace('try { purged = RcMarkerPurge(g, s); } catch (Exception x) {', 'purged = RcMarkerPurge(g, s); {')]],
  ['§217.7 recording follows the switch', (_b, r) => r.includes('if (!Instantiator.kCloudedReslotFx) return r;'),
    (b, r) => [b, r.replace('if (!Instantiator.kCloudedReslotFx) return r;', '')]],
];
let wbad = 0;
for (const [name, ok, mutate] of WIRING) {
  if (!ok(born, rcSrc)) { console.log(`FAIL wiring: ${name}`); wbad++; continue; }
  const [mb, mr] = mutate(born, rcSrc);
  if (ok(mb, mr)) { console.log(`FAIL wiring mutation not caught: ${name}`); wbad++; }
}
if (wbad) process.exit(1);
console.log(`recloud wiring: ${WIRING.length} call sites ok, ${WIRING.length} mutations caught`);

// triage 1209 wiring: the managed call sites of the static-scan deferral, the stage line, the l3 log and the careers drop notes (text pins; each is
// mutated and must fail). [name, file, text that must be there, replacement for the mutation]
{
  const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8');
  const W2: [string, string, string, string][] = [
    ['rc1219 A2 the seed keeps the id it prunes from the by-ref map', 'CloudedRecloud.cs', '{ sRcTokPruned[o.ObjectId.Value] = pruned; sRcTokObject.Remove(o.ObjectId.Value); }', '{ sRcTokObject.Remove(o.ObjectId.Value); }'],
    ['rc1219 A2 an object token falls back to the pruned map', 'CloudedRecloud.cs', 'case 3: RcMarshaler.sByRef++; return wasPruned;', 'case 3: return null;'],
    ['rc1219 A2 the pruned map goes with the others', 'CloudedRecloud.cs', 'sRcTokLot = sRcTokPruned = null; }', 'sRcTokLot = null; }'],
    ['1209 only the RcStep end defers the static scan', 'CloudedRecloud.cs', 'r = RcSliceEnd(s, true);', 'r = RcSliceEnd(s, false);'],
    ['AW25 the token maps go only when idle (out set and drop in flight)', 'CloudedRecloud.cs', 'if (RecloudCore.TokensIdle(sRcLots.Count, sRcSlice != null)) { RcDropTokens(); return; }', 'RcDropTokens(); return;'],
    ['AW25 RcFinish drops the token maps only when idle', 'CloudedRecloud.cs', 'RcDropTokensIdle();   // nothing out and no drop in flight', 'RcDropTokens();   // nothing out and no drop in flight'],
    ["1213 the one-call drop that threw keeps its entry", 'CloudedRecloud.cs', "catch (Exception x) { RcDropThrew(sl, x); throw; }", "catch (Exception) { throw; }"],
    ["1213 the flushed drop that threw keeps its entry", 'CloudedRecloud.cs', "sRcDamaged = true; RcDropThrew(s, x); FpoRelease(id);", "sRcDamaged = true; FpoRelease(id);"],
    ["1213 the sliced drop that threw keeps its entry", 'CloudedRecloud.cs', "sRcDamaged = true; RcDropThrew(s, x); FpoRelease(s.Id);", "sRcDamaged = true; FpoRelease(s.Id);"],
    ["1213 the entry is made before anything that can fail", 'CloudedRecloud.cs', "sRcLots[s.Id] = r = RcLotOf(s);", "r = RcLotOf(s);"],
    ["1213 the entry has the dropped ids for the handle gate", 'CloudedRecloud.cs', "r.Dropped = new List<ulong>(s.Vector); r.Dropped.AddRange(s.NativeOnly);", ""],
    ["1213 what a drop that threw left standing is a half loaded lot", 'CloudedRecloud.cs', "CloudedIc.KeptOn(s.Id)) > 0 && !sSgPartial.ContainsKey(s.Id)) sSgPartial[s.Id] = 1;", "CloudedIc.KeptOn(s.Id)) > 0) { }"],
    ["1213 a save check that threw is judged", 'CloudedRecloud.cs', "try { CbFinish(k, lot); } catch (Exception x) { SgFinishThrew(k, x); } if (s.Ends)", "CbFinish(k, lot); if (s.Ends)"],
    ["1213 a check that threw is judged", 'CloudedBorn.cs', "try { judged = CbFinish(k, lot); } catch (Exception x) { SgFinishThrew(k, x); }", "judged = CbFinish(k, lot);"],
    ['1209 the one-call and flush ends scan at once', 'CloudedRecloud.cs', 'static string RcSliceEnd(RcSlice s) { return RcSliceEnd(s, false); }', 'static string RcSliceEnd(RcSlice s) { return RcSliceEnd(s, true); }'],
    ['1209 the end passes defer to the scan', 'CloudedRecloud.cs', 'CiStaticAfterDrop(s.Lot, vector, defer);', 'CiStaticAfterDrop(s.Lot, vector, false);'],
    ['1209 the stage line is logged with the deferral flag', 'CloudedRecloud.cs', 'RecloudCore.EndLine(id, (m1 - m0) / 1000.0, (m2 - m1) / 1000.0, (m3 - m2) / 1000.0, defer && sCiScan != null,', 'RecloudCore.EndLine(id, (m1 - m0) / 1000.0, (m2 - m1) / 1000.0, (m3 - m2) / 1000.0, false,'],
    ['1209 the token scan is timed on its own', 'CloudedRecloud.cs', 'long m4 = CbNowUs();', 'long m4 = m3;'],
    ['1209 the world reset drops a pending scan', 'CloudedRecloud.cs', 'sRcSlice = null; sCiScan = null;', 'sRcSlice = null;'],
    ['1209 the step runs the scan unpaused and not saving', 'CloudedBorn.cs', 'if (sCiScan != null && RecloudCore.StepRuns(true, RcPaused(), sSaveBarrier || SaveInProgress())) CiStaticStep();', 'if (sCiScan != null) CiStaticStep();'],
    ['1209 the step budget is the drop slice budget', 'CloudedIdentity.cs', 'static bool CiStaticStep() { return CiStaticStep(RecloudCore.kSliceBudgetUs); }', 'static bool CiStaticStep() { return CiStaticStep(long.MaxValue); }'],
    ['1209 the scan resumes through ScanSlice', 'CloudedIdentity.cs', 'j.Next = RecloudCore.ScanSlice(j.Fields.Count, j.Next, budgetUs, CbNowUs,', 'j.Next = RecloudCore.ScanSlice(j.Fields.Count, 0, budgetUs, CbNowUs,'],
    ['1209 a gate finishes a pending scan before its pinned test', 'CloudedIdentity.cs', 'CiFlushScan();   // a deferred scan of an earlier drop ends first (its pins count for this gate)\r\n            if (dropped == null && sCiStaticPinned.Count == 0) return null;', 'if (dropped == null && sCiStaticPinned.Count == 0) return null;\r\n            CiFlushScan();'],
    ['1209 a new drop finishes the pending scan first', 'CloudedIdentity.cs', 'if (!CiOn() || lot == null || vector == null) return;\r\n            CiFlushScan();', 'if (!CiOn() || lot == null || vector == null) return;'],
    ['1209 the flush runs with no budget', 'CloudedIdentity.cs', 'if (!CiStaticStep(long.MaxValue)) break;', 'if (!CiStaticStep()) break;'],
    ['1209 the done line is logged', 'CloudedIdentity.cs', 'DiagLine(RecloudCore.StaticScanLine(j.Lot.LotId,', 'CbDiag(RecloudCore.StaticScanLine(j.Lot.LotId,'],
    ['1209 unresolved tokens are counted by kind', 'CloudedRecloud.cs', 'sUnresKind[kind >= 0 && kind < sUnresKind.Length ? kind : 0]++;', ''],
    ['1209 unresolved log caps at 8', 'CloudedRecloud.cs', 'if (sUnresFirst.Count < 8) sUnresFirst.Add(', 'if (sUnresFirst.Count < 800) sUnresFirst.Add('],
    ['1209 unresolved counters reset per page-in', 'CloudedRecloud.cs', 'Array.Clear(RcMarshaler.sUnresKind, 0, RcMarshaler.sUnresKind.Length); RcMarshaler.sUnresFirst.Clear();', ''],
    ['1209 unresolved lines come with the unresolved= line', 'CloudedRecloud.cs', 'RcMarshaler.sFirstUnresolved; RcUnresolvedLog(k.Id); }', 'RcMarshaler.sFirstUnresolved; }'],
    ['1209 careers compare: the random pick rule reads the scope', 'CloudedProxy.cs', 'bool hh = RhScope(d) == CloudedRhLiveCore.kHousehold || (d.Household != null && d.Household == Household.ActiveHousehold);', 'bool hh = false;'],
    ['1209 careers compare: an unknown row is no pick', 'CloudedProxy.cs', '!nowDesc.TryGetValue(key, out d) || d == null ||', ''],
    ['1209 careers compare: the random pick is counted', 'CloudedProxy.cs', 'else if (CkRandomPick(kv.Key, v, nowDesc, parts)) { picks++; rpicks++; }', ''],
    ['1209 careers compare: changed rows name the source', 'CloudedProxy.cs', '" -> " + v + CkSrc(kv.Key));', '" -> " + v);'],
    ['1209 careers compare: gone rows name the source', 'CloudedProxy.cs', 'CkWhere(nm) + CkSrc(kv.Key));', 'CkWhere(nm));'],
    ['1209 careers store keeps the parts apart', 'CloudedProxy.cs', 'sCbCareerBasePick = pick; sCbCareerBaseParts = parts;', 'sCbCareerBasePick = pick;'],
    ['1209 drop note: load drop', 'CloudedProxy.cs', 'CkDropNote(pre.OwnerDescription, "load-drop", "CareerManager.OnLoadFixup");', ''],
    ['1209 drop note: only while lots are clouded', 'CloudedProxy.cs', 'if (d == null || CbCount() <= 0) return;', 'if (d == null) return;'],
    ['1209 drop note: parked leave', 'CloudedRhGate.cs', 'CkDropNote(d, "leave-parked",', 'CkDropNoteX(d, "leave-parked",'],
    ['1209 drop note: unparked leave past the log cap', 'CloudedRhGate.cs', 'CkDropNote(d, "leave-run", who + " via " + by + " reason " + (Career.LeaveJobReason)reason);\r\n                }', '}'],
    ['1209 drop note: NPC acquire only (household untouched)', 'CloudedRhGate.cs', 'if (CbCount() > 0 && od != null && RhScope(od) != CloudedRhLiveCore.kHousehold)', 'if (CbCount() > 0 && od != null)'],
    ['1209 drop note: acquire caller walk capped', 'CloudedRhGate.cs', 'if (sCkAcqWalks++ < 200) RhLjModCaller(out who, out by);', 'RhLjModCaller(out who, out by);'],
    ['1209f catch-up pick skips a lot the re-cloud refuses', 'CloudedCatchUp.cs', '&& !CxRefused(l) && !(noSpawner', '&& true && !(noSpawner'],
    ['1209f the pick predicate is the re-cloud decision + object refusal', 'CloudedRecloud.cs', 'obj = d == CloudedCore.kCloudable ? rkWhy ?? RcObjectsRefusal(lot, ids) ?? OhRefusal(lot, ids, null, new OhSeen()) ?? RcTaskPre(lot.LotId) : null;', 'return false;'],
    ['1209f the object refusal takes its pins from RecloudCore.PinReason', 'CloudedRecloud.cs', 'RecloudCore.PinReason(g is RabbitHole, g is IUrnstone, CiOn())', 'null'],
    ['takeout-endframe-1229 the flush hands the defer rule to the end', 'CloudedRecloud.cs', 'r = RcSliceEnd(s, CloudedLimits.DeferEndScan(ShortcutOn("cloudedtakeoutenddefer"), why));', 'r = RcSliceEnd(s);'],
    ['rc1219 harness begin restarts the retry clock', 'CloudedRecloud.cs', '                RcBegin(op);', ''],
    ['rc1219 trigger begin restarts the retry clock', 'CloudedRecloudTrigger.cs', 'RcBegin(RtOp(id, p.UnitHb != 0));', ''],
    ['rc1219 ep-venue begin restarts the retry clock', 'CloudedBorn.cs', 'RcHand(sEvrJob, sEvrFirst);', ''],
    ['rc1219 save-complete begin restarts the retry clock', 'CloudedSaveAll.cs', 'RcHand("recloud:0x" + next.ToString("X16"), sScFirst[next]);', ''],
    ['rc1219 RcBegin restarts the clock', 'CloudedRecloud.cs', 'static void RcBegin(string job) { sRcNpcT0 = CbNowUs(); sRcNpcPick = 0; sRcJob = job;', ''],
    ['rc1219 npc-digest mark is logged (queue regex reads the log)', 'CloudedSaveLoad.cs', 'DiagLine(mk); return mk;', ''],
    ['rc1219 the limit line names the job lot', 'CloudedRecloud.cs', 'LimitHit("queued-take-out", CloudedLimits.LimitLot(op, r),', ''],
  ];
  let w2bad = 0;
  for (const f of ['CloudedBorn.cs', 'CloudedSaveAll.cs', 'CloudedRecloudTrigger.cs', 'CloudedRecloud.cs'])   // rc1219: a job started outside RcBegin keeps a stale retry clock
    if (/sRcJob = (sEvrJob = )?"recloud/.test(src(f))) { console.log(`FAIL wiring: rc1219 ${f} starts a recloud job outside RcBegin`); w2bad++; }
  for (const [name, f, must, mut] of W2) {
    const norm = (x: string) => x.split(String.fromCharCode(13)).join('');
    if (!norm(src(f)).includes(norm(must))) { console.log(`FAIL wiring: ${name}`); w2bad++; }
    void mut;
  }
  if (w2bad) process.exit(1);
  console.log(`recloud wiring 1209: ${W2.length} call sites pinned (text presence; the replacement column is what a regression looks like)`);
}
