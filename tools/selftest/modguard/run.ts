// Offline self-check of the frozen-lot mod guard (mods/ts3fixes/src/ModGuard*.cs, docs/402). Windows (.NET Framework csc).
//   node tools/selftest/modguard/run.ts [--mutate] [--coverage]
// Always: compile + run the pure core (ModGuardTest.cs), queue-regex cases, wiring pins. --mutate: every core / wiring mutant must
// be caught. --coverage: statement coverage of the core (same instrumentation as tools/selftest/frozenpageout).
import { execFileSync, CSC } from '../csc-shim.ts';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'modguard');
mkdirSync(out, { recursive: true });
const MUTATE = process.argv.includes('--mutate'), COVER = process.argv.includes('--coverage');
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('ModGuardCore.cs');
const TEST = join(import.meta.dirname, 'ModGuardTest.cs');

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };

function runCore(coreSrc: string, tag: string, quiet: boolean, test = TEST): { ok: boolean; text: string } {
  const cf = join(out, `core-${tag}.cs`), exe = join(out, `test-${tag}.exe`);
  writeFileSync(cf, coreSrc);
  try {
    execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, cf], { stdio: quiet ? 'pipe' : 'inherit' });
  } catch { return { ok: false, text: 'compile failed' }; }
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; }
  catch (e) { return { ok: false, text: String((e as { stdout?: string }).stdout ?? e) }; }
}

const base = runCore(core, 'base', false);
process.stdout.write(base.text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
if (!base.ok) fail('core test failed');
const lines = base.text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));

// ---- queue regexes against the lines the code writes ----
export const reDirty = /^recloud: frozen dirty-why lot=0x[0-9A-F]{16} why=(none|mark|census|both) mark=(arrive|run|build|-) base=[01] census-add=\d+\(mod=\d+,ea=\d+,unknown=\d+\) census-gone=\d+ frozen-moved=\d+$/;
export const reGuard = /^recloud: guard act=(cancel|flush|tombstone) entry=E(2|3|5|6|10|11) by=(mod|ea|hh|unknown|unsampled) phase=[FD] lot=0x[0-9A-F]{16}$/;
export const reTomb = /^recloud: guard tombstone lot=0x[0-9A-F]{16} ids=\d+ destroyed=\d+$/;
export const reTarget = /^recloud: guard target lot=0x[0-9A-F]{16} id=[0-9A-F]{16} class=\S+ caller=\S+$/;
const cases: [RegExp, string, boolean][] = [
  [reDirty, lines[0], true], [reDirty, lines[1], true], [reDirty, lines[2], true],
  [reDirty, 'recloud: frozen dirty-why lot=0x7D6F001A00D62480 why=wet mark=- base=1 census-add=0(mod=0,ea=0,unknown=0) census-gone=0 frozen-moved=0', false],
  [reDirty, 'recloud: frozen dirty-why lot=0x7D6F001A00D62480 why=none mark=- base=1 census-add=0 census-gone=0 frozen-moved=0', false],
  [reGuard, lines[3], true], [reGuard, lines[4], true], [reGuard, lines[5], true],
  [reGuard, 'recloud: guard act=vanilla entry=E2 by=mod phase=F lot=0x7D6F001A00D62480', false],
  [reGuard, 'recloud: guard act=cancel entry=E4 by=mod phase=F lot=0x7D6F001A00D62480', false],
  [reGuard, 'recloud: guard act=cancel entry=E2 by=mod phase=W lot=0x7D6F001A00D62480', false],
  [reTomb, lines[6], true], [reTomb, 'recloud: guard tombstone lot=0x7D6F001A00D62480 ids=3', false], [reTomb, lines[3], false],
  [reTarget, lines.find((l) => l.includes('guard target')) ?? '', true], [reTarget, 'recloud: guard target lot=0x7D6F001A00D62480 id=00000000000000AB class=PuddleObject', false],
];
for (const [re, l, want] of cases) if (re.test(l ?? '') !== want) fail(`regex ${re} on "${l}" should be ${want}`);

// queues: settings read-back, FAIL forbidden, every frozen/guard key matches a line the code writes
// the harness op line is written by ModGuard.cs (game side): its format pinned below
const emitted = [...lines, 'recloud: frozen path=dirty lot=0x7D6F001A00D62480', 'recloud: guard-test kind=move phase=F lot=0x7D6F001A00D62480 obj=ChairDining'];
for (const [name, sw] of [['clouded-modguard-m-1210', ['kCloudedModGuardLog', 'kCloudedFrozenPageOut']], ['clouded-modguard-g-1210', ['kCloudedModGuardG1', 'kCloudedModGuardG2', 'kCloudedFrozenPageOut']]] as [string, string[]][]) {
  const qf = join(ROOT, 'tools', 'harness', 'queues', 'archive', name + '.json');
  if (!existsSync(qf)) { fail('queue missing: ' + name); continue; }
  const q = JSON.parse(readFileSync(qf, 'utf8'));
  for (const j of q.jobs as { id: string; logRequire?: Record<string, number>; logForbid?: Record<string, number>; scriptErrorsMax?: number }[]) {
    for (const s of sw) if (!(j.logRequire ?? {})[`^ts3fixes: settings on: (.*, )?${s}(, |$)`]) fail(`queue ${name} ${j.id}: settings read-back of ${s} missing`);
    if (j.logForbid?.['FAIL frozen-check'] !== 0) fail(`queue ${name} ${j.id}: FAIL frozen-check must be forbidden`);
    if (j.scriptErrorsMax !== 0) fail(`queue ${name} ${j.id}: scriptErrorsMax 0`);
    for (const k of Object.keys(j.logRequire ?? {}).filter((k) => /dirty-why|recloud: guard/.test(k))) {
      const re = new RegExp(k.replace(/^\^ts3fixes: /, '^'));
      if (!emitted.some((l) => re.test(l))) fail(`queue ${name} ${j.id}: ${k} matches no line the code writes`);
    }
  }
}

// ---- wiring pins (source shape) ----
const SRCS = ['ModGuard.cs', 'CloudedFrozenPageOut.cs', 'CloudedRecloud.cs', 'CloudedCreate.cs', 'CloudedBorn.cs', 'DeadRefsPerLot.cs', 'Fixes.cs', 'Instantiator.cs'];
function pins(s: Record<string, string>, xml: string): string[] {
  const f: string[] = [];
  const need = (ok: boolean, m: string) => { if (!ok) f.push(m); };
  const mg = s['ModGuard.cs'], fp = s['CloudedFrozenPageOut.cs'], rc = s['CloudedRecloud.cs'], inst = s['Instantiator.cs'];
  need(/sFpoOwn\.TryGetValue\(id, out own\) && ModGuardCore\.OwnCascade\(true, FpoDisposeOnStack\(own\)\)\) \{ PatchCounters\(\)\[9578\]\+\+; return false; \}[^\n]*\n\s*Lot l = MgLotOf\(g\);/.test(mg), 'E5 skips our own Dispose cascade before the guard');
  need(/if \(lot == 0\) return ModGuardCore\.kVanilla;[^\n]*\n(\s*\/\/[^\n]*\n)*\s*if \(MgOwnCascade\(a\) \|\| MgOwnCascade\(b\)\) \{ PatchCounters\(\)\[9579\]\+\+; return ModGuardCore\.kVanilla; \}\n\s*int act = MgGuard\(entry, lot\);/.test(mg)
    && mg.includes("return o != null && sFpoOwn.TryGetValue(o.ObjectId.Value, out own) && ModGuardCore.OwnCascade(true, FpoDisposeOnStack(own));"), 'E3/E6 skip our own Dispose cascade before the guard (9579, gapb2-generic-decay)');
  need(inst.includes('[Tunable] public static bool kCloudedModGuardLog = true;'), 'M switch defaults on');
  need(inst.includes('[Tunable] public static bool kCloudedModGuardG1 = true;'), 'G1 switch defaults ON (fold 1208z: all clouding ON)');
  need(inst.includes('[Tunable] public static bool kCloudedModGuardG2 = true;'), 'G2 switch defaults ON (fold 1208z: all clouding ON)');
  need(xml.includes('<kCloudedModGuardLog value="True" />') && xml.includes('<kCloudedModGuardG1 value="True" />') && xml.includes('<kCloudedModGuardG2 value="True" />'), 'tuning XML defaults');
  need(/static void ApplyModGuard\(\)\s*\{\s*if \(!Instantiator\.kCloudedModGuardG1\) return;/.test(mg), 'G1 hooks patched only with the switch');
  need(s['Fixes.cs'].includes('ApplyModGuard();  //') && s['Fixes.cs'].indexOf('ApplyModGuard();  //') > s['Fixes.cs'].indexOf('internal static void ApplyTuned(string when)') && s['Fixes.cs'].indexOf('ApplyModGuard();  //') < s['Fixes.cs'].indexOf('static void TunedLog('), 'ApplyModGuard called from ApplyTuned (after the tuning load)');
  need(/static bool MgLogOn\(\) \{ return Instantiator\.kCloudedModGuardLog && Instantiator\.kCloudedFrozenPageOut; \}/.test(mg), 'M needs both switches');
  need(/static void MgDirtyLater\([^)]*\)\s*\{\s*MgDirtyFlush\(\);\s*if \(!MgLogOn\(\) \|\| !FpoFrozen\(id\)\) return;/.test(mg), 'M only for a frozen lot, switch read');
  need(rc.includes('MgDirtyLater(id, before, born);   // docs/402 M') && rc.includes('static void RcStepBegin() { MgDirtyFlush();') && rc.indexOf('MgDirtyLater(id, before, born);') < rc.indexOf('bool same = FpoSame(id, RecloudCore.Unchanged(before, born, kept.Count));'), 'M line before the path decision');
  need(rc.includes('c[kFpo + 14]++; MgMovedNote(id);'), 'census-moved refusal noted');
  need(s['CloudedCreate.cs'].includes('p.Creator = CdCreator(); MgCreatorNote(g, p.Creator);'), 'creator noted from createdetect (no extra walk)');
  need(fp.includes('PatchCounters()[kFpo + counter]++; MgMarkNote(lot.LotId, counter); }'), 'first mark kind noted');
  need(fp.includes('sFpoDestroyCls.Clear(); MgBegin();'), 'tombstones cleared at each freeze');
  need(fp.includes('MgReset(); }   // world reset'), 'world reset clears the guard state');
  need(/static bool FpoForgive\(ulong id\)\s*\{\s*if \(MgForgive\(id\)\) return true;/.test(fp), 'end check forgives tombstones');
  need(rc.includes('sMgOwn++;   // docs/402') && rc.includes('finally { sMgOwn--;'), 'drop writes are own (never guarded)');
  need(mg.includes('(sFpoRunning && !sMgTestOuter) || sMgOwn > 0, player)'), 'F steps and drop are own');
  need(mg.includes('bool player = actor != null && IsPlayerSim(actor);'), 'household / selected / unknown scope read through IsPlayerSim');
  need(mg.includes('if (act == ModGuardCore.kCancel) { c[kMg + 6]++; FpoFCancel(lotId, why); }'), 'F cancel through FpoFCancel');
  need(mg.includes('RcSliceFlushLot(lot, why);\n                if (lot != null && !deferred) CbFirst(lot, why);'), 'D-flush = flush + sync page-in');
  need(/MgDestroy\(this, id\)\) return;/.test(s['DeadRefsPerLot.cs']) && s['DeadRefsPerLot.cs'].indexOf('MgDestroy(this, id)') < s['DeadRefsPerLot.cs'].indexOf('DestroyOrig();'), 'E5 guard before the original');
  need(s['DeadRefsPerLot.cs'].includes('if (sFpoId != 0 && Instantiator.kCloudedModGuardG2 && MgDestroy(this, id)) return;'), 'E5 needs G2');
  need(mg.includes('if (act == ModGuardCore.kTombstone)') && mg.includes('return false;   // vanilla destroy now'), 'tombstone keeps the vanilla destroy');
  need(/ulong was = sMgDying;\s*if \(sFpoId != 0 && sMgTombIds\.ContainsKey\(id\)\) sMgDying = id;[^\n]*\n\s*try \{ DestroyOrig\(\); \} finally \{ sMgDying = was; \}/.test(s['DeadRefsPerLot.cs']), 'a tombstoned destroy marks its object for the time of the vanilla destroy only');
  need(/static int MgObjects\([^)]*\)\s*\{\s*if \(sFpoId == 0\) return ModGuardCore\.kVanilla;\s*try\s*\{\s*if \(ModGuardCore\.Dying\(sMgDying, [^\n]*\) return ModGuardCore\.kVanilla;\s*ulong lot = MgTarget\(a, b\);/.test(mg), 'E3 / E6 of the dying object pass before the guard');
  need(mg.includes('sMgOwn = 0; sMgDying = 0;'), 'world reset clears the dying object');
  need(/sFpoKilled\.Clear\(\);\s*MgTombPageIn\(lot\);[^\n]*\n\s*if \(!sFpoKill\.TryGetValue\(lot, out ids\)\) return;/.test(fp), 're-cloud page-in replays tombstones, also with no kill list');
  need(fp.includes('return sFpoKill.ContainsKey(lot) || sMgTomb.ContainsKey(lot);'), 'a save pages a lot with tombstones in first');
  need(/sMgTomb\.Remove\(lotId\);\s*sFpoKilled\.AddRange\(t\);/.test(mg), 'tombstones replayed once, and their alarms are not missed');
  need(s['CloudedBorn.cs'].includes('if (rc == 0 && lot != null) MgTombPageIn(id);'), 'tombstones replayed after page-in');
  need((s['CloudedBorn.cs'].match(/MgLot\(ModGuardCore\.kE10, \(Lot\)\(object\)this\);/g) ?? []).length === 2, 'E10 move-in and move-out');
  need((fp.match(/MgLot\(ModGuardCore\.kE11, /g) ?? []).length === 2, 'E11 lot type and bulldoze');
  need(mg.includes('if (g is Sim) return;') && mg.includes('if (g == null || g is Sim || g.HasBeenDestroyed) return null;'), 'Sims are never E2 / E3 targets');
  need(mg.includes('return o is Sim ? null : o;'), 'Sim inventories are not lot state');
  need(mg.includes('if (sFpoId != 0 && !fromDispose && MgInvOwner('), 'dispose removals left to E5');
  for (const h of ['"SetPosition"', '"SetTransform"', '"ParentToSlot", new Type[] { typeof(IGameObject), typeof(uint), tr }', '"ParentToSlot", new Type[] { typeof(IGameObject), typeof(uint), typeof(float), typeof(bool) }', '"UnParent"', '"TryToAdd"', '"TryToMove"', '"RemoveInternal"']) need(mg.split('\n').some((l) => l.trim().startsWith('TunedLog("cloudedmodguard", Patch(') && l.includes(h)), 'G1 hook ' + h);
  for (const k of ['PosHook', 'XfHook']) need(new RegExp(`void ${k}\\([^)]*\\) \\{ if \\(sFpoId != 0\\) MgPlace\\(`).test(mg), k + ': one static read when not frozen');
  need(mg.includes("if (!FpoOn()) return \"recloud: REFUSED guard test needs") && s["CloudedRecloud.cs"].includes("if (op.StartsWith(\"recloud-guard:\")) return MgTestOp(op.Substring(14));"), "test op dispatched, needs the switch");
  need(mg.includes("if (o != null && !(o is Sim) && !o.HasBeenDestroyed"), "test op never picks a Sim");
  need(s["CloudedRecloud.cs"].includes("{ MgTestRun(false); if (sRcSlice != s) return; }"), "test D-flush ends the slice step");
  need(mg.includes('DiagLine("recloud: guard-test kind=" + (k == 1 ? "move" : "destroy") + " phase=" + (inF ? "F" : "D") + " lot=0x" + id.ToString("X16") + " obj=" + g.GetType().Name);'), 'guard-test line format');
  need(!/\bFunc<|\bAction<|\?\./.test(core + mg), 'no Func / Action / ?. in game code');
  need(!/^using Sims3/m.test(core), 'the core has no game types');
  need(!/SaveValue|Persistable|\[Persistable/.test(mg), 'no mod data in saves');
  return f;
}
const srcs: Record<string, string> = {};
for (const f of SRCS) srcs[f] = rd(f);
const xml = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const m of pins(srcs, xml)) fail('pin: ' + m);

// ---- coverage ----
if (COVER) {
  const ls = core.split('\n'); const stm: number[] = [];
  let prevEnd = true;
  const outL = ls.map((l, i) => {
    const t = l.trim();
    if (t === '' || t.startsWith('//')) return l;
    const starts = prevEnd; prevEnd = /[;{}]$/.test(t.replace(/\s*\/\/.*$/, ''));
    if (!starts || !t.includes(';') || /^(const|using|\[|else\b|namespace|public (class|static class|struct)|public const|static readonly)/.test(t)) return l;
    if (/^(public|static)\b/.test(t)) { const b = l.indexOf('{ '); if (b < 0 || !/\)\s*\{ /.test(l)) return l; stm.push(i); return l.slice(0, b + 2) + `Cov.H(${stm.length - 1}); ` + l.slice(b + 2); }
    stm.push(i); return l.replace(/^(\s*)/, `$1Cov.H(${stm.length - 1}); `);
  });
  const src = outL.join('\n').replace('namespace Ts3Fixes\n{', `namespace Ts3Fixes\n{\n    public static class Cov { public static int[] N = new int[${ls.length + 5}]; public static void H(int i) { N[i]++; } public static string Dump() { System.Text.StringBuilder b = new System.Text.StringBuilder(); for (int i = 0; i < N.Length; i++) b.Append(N[i]).Append(','); return b.ToString(); } }`);
  const tf = join(out, 'ModGuardTestCov.cs');
  writeFileSync(tf, readFileSync(TEST, 'utf8').replace('return sFail == 0 ? 0 : 1;', 'Console.WriteLine("COV " + Ts3Fixes.Cov.Dump()); return sFail == 0 ? 0 : 1;'));
  const r = runCore(src, 'cov', true, tf);
  const arr = (r.text.split('\n').find((l) => l.startsWith('COV ')) ?? '').slice(4).split(',').map(Number);
  const missed = stm.map((ln, i) => ({ ln, n: arr[i] })).filter((x) => !x.n);
  console.log(`coverage: ${stm.length - missed.length}/${stm.length} statement lines hit (${((100 * (stm.length - missed.length)) / stm.length).toFixed(1)}%)`);
  for (const m of missed) console.log('  not hit: line ' + (m.ln + 1) + ': ' + ls[m.ln].trim().slice(0, 100));
  if (!r.ok || missed.length > 0) fail('coverage below 100% or instrumented run failed');
}

// ---- mutants ----
if (MUTATE) {
  let caught = 0, total = 0;
  const cm: [string, string, string][] = [
    ['dying item not matched', '(a == dying || b == dying)', '(a == dying)'],
    ['dying owner not matched', '(a == dying || b == dying)', '(b == dying)'],
    ['nothing dying matches null', 'dying != 0 && (a', '(a'],
    ['everything passes while one dies', 'dying != 0 && (a == dying || b == dying)', 'dying != 0'],
    ['caller is the destroy', ' && !f.EndsWith(".Destroy", StringComparison.Ordinal)', ''],
    ['own cascade ignores noted', 'return noted && onStack;', 'return onStack;'],
    ['own cascade ignores owner Dispose', 'return noted && onStack;', 'return noted;'],
    ['own writes guarded', 'if (own) return kVanilla;', ''],
    ['W guarded', 'if (phase != kPhF && phase != kPhD) return kVanilla;', 'if (phase == kPhNone) return kVanilla;'],
    ['G2 ignores its switch', 'if (!g2) return kVanilla;', ''],
    ['G2 F tombstones', 'if (phase == kPhF) return kCancel;\n                return playerScope', 'return playerScope'],
    ['household tombstoned', 'return playerScope ? kFlush : kTombstone;', 'return kTombstone;'],
    ['NPC destroy flushed', 'return playerScope ? kFlush : kTombstone;', 'return kFlush;'],
    ['G1 ignores its switch', 'if (!g1) return kVanilla;', ''],
    ['G1 D cancels', 'return phase == kPhF ? kCancel : kFlush;', 'return kCancel;'],
    ['G1 F flushes', 'return phase == kPhF ? kCancel : kFlush;', 'return kFlush;'],
    ['phase F lost', 'if (inF) return kPhF;', ''],
    ['phase D as W', 'return slicing ? kPhD : kPhW;', 'return kPhW;'],
    ['phase unfrozen', 'if (!frozen) return kPhNone;', ''],
    ['ours counted as mod', '"Mono.", "Ts3Fixes." }', '"Mono." }'],
    ['creator unknown as mod', 'if (string.IsNullOrEmpty(creator) || creator == "unknown" || creator == "?") return kWhoUnknown;', 'if (string.IsNullOrEmpty(creator)) return kWhoUnknown;'],
    ['walk ignores mods', 'if (a != null && Array.IndexOf(kEaAsm, a) < 0) return kWhoMod;', ''],
    ['walk empty as EA', 'if (asms == null || asms.Count == 0) return kWhoUnknown;', 'if (asms == null) return kWhoUnknown;'],
    ['diff not a multiset', 'if (b.TryGetValue(s, out n) && n > 0) { b[s] = n - 1; continue; }', 'if (b.TryGetValue(s, out n)) continue;'],
    ['gone not counted', 'foreach (KeyValuePair<string, int> e in b) d.Gone += e.Value;', ''],
    ['id parse wrong width', 'if (c == 16 &&', 'if (c == 15 &&'],
    ['no baseline is clean', 'Why(marked, !d.Base || d.Add + d.Gone > 0)', 'Why(marked, d.Add + d.Gone > 0)'],
    ['why mark wins', 'return marked ? (changed ? "both" : "mark")', 'return marked ? "mark"'],
    ['all-mod with no adds', 'return d.Add > 0 && d.AddMod == d.Add;', 'return d.AddMod == d.Add;'],
    ['mark names swapped', 'counter == 32 ? "arrive" : counter == 33 ? "run"', 'counter == 32 ? "run" : counter == 33 ? "arrive"'],
  ];
  for (const [n, a, b] of cm) {
    total++;
    if (!core.includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    const r = runCore(core.replace(a, b), 'm' + total, true);
    if (r.ok) fail('core mutant survived: ' + n); else { caught++; console.log('mutant caught: ' + n); }
  }
  const wm: [string, string, string, string][] = [
    ['ModGuard.cs', 'test op picks Sims', 'if (o != null && !(o is Sim) && ', 'if (o != null && '],
    ['CloudedRecloud.cs', 'test D-flush runs the slice on', '{ MgTestRun(false); if (sRcSlice != s) return; }', '{ MgTestRun(false); }'],
    ['ModGuard.cs', 'hooks patched with G1 off', 'if (!Instantiator.kCloudedModGuardG1) return;', ''],
    ['ModGuard.cs', 'M without the frozen switch', 'Instantiator.kCloudedModGuardLog && Instantiator.kCloudedFrozenPageOut;', 'Instantiator.kCloudedModGuardLog;'],
    ['ModGuard.cs', 'M for any lot', 'if (!MgLogOn() || !FpoFrozen(id)) return;', 'if (!MgLogOn()) return;'],
    ['ModGuard.cs', 'own cascade tombstoned', 'sFpoOwn.TryGetValue(id, out own) && ModGuardCore.OwnCascade(true, FpoDisposeOnStack(own))', 'sFpoOwn.TryGetValue(id, out own) && false'],
    ['ModGuard.cs', 'E3/E6 own cascade flushed', 'if (MgOwnCascade(a) || MgOwnCascade(b)) { PatchCounters()[9579]++; return ModGuardCore.kVanilla; }', ''],
    ['ModGuard.cs', 'E3/E6 cascade skips un-noted objects', 'sFpoOwn.TryGetValue(o.ObjectId.Value, out own) && ModGuardCore.OwnCascade(true, FpoDisposeOnStack(own))', '(sFpoOwn.TryGetValue(o.ObjectId.Value, out own) || true)'],
    ['ModGuard.cs', 'own writes not passed', '(sFpoRunning && !sMgTestOuter) || sMgOwn > 0, player)', 'false, player)'],
    ['ModGuard.cs', 'actor never household', 'bool player = actor != null && IsPlayerSim(actor);', 'bool player = false;'],
    ['ModGuard.cs', 'F cancel missing', 'c[kMg + 6]++; FpoFCancel(lotId, why); }', 'c[kMg + 6]++; }'],
    ['ModGuard.cs', 'D-flush without page-in', 'if (lot != null && !deferred) CbFirst(lot, why);', ''],
    ['ModGuard.cs', 'tombstone drops the destroy', 'return false;   // vanilla destroy now', 'return true;   // vanilla destroy now'],
    ['ModGuard.cs', 'Sims placed by E2', 'if (g is Sim) return;', ''],
    ['ModGuard.cs', 'Sim inventories guarded', 'return o is Sim ? null : o;', 'return o;'],
    ['ModGuard.cs', 'dispose removal guarded', 'if (sFpoId != 0 && !fromDispose && MgInvOwner(', 'if (sFpoId != 0 && MgInvOwner('],
    ['ModGuard.cs', 'PosHook reads more than one static', 'public void PosHook(ObjectGuid id, Vector3 p) { if (sFpoId != 0) MgPlace(', 'public void PosHook(ObjectGuid id, Vector3 p) { if (true) MgPlace('],
    ['ModGuard.cs', 'UnParent hook missing', 'TunedLog("cloudedmodguard", Patch(typeof(GameObject), "UnParent"', '// TunedLog("cloudedmodguard", Patch(typeof(GameObject), "UnParent"'],
    ['CloudedRecloud.cs', 'M line not called', 'MgDirtyLater(id, before, born);   // docs/402 M', '// docs/402 M'],
    ['CloudedRecloud.cs', 'drop not own', 'sMgOwn++;   // docs/402', '// docs/402'],
    ['CloudedRecloud.cs', 'moved refusal not noted', 'c[kFpo + 14]++; MgMovedNote(id);', 'c[kFpo + 14]++;'],
    ['CloudedCreate.cs', 'creator not noted', 'p.Creator = CdCreator(); MgCreatorNote(g, p.Creator);', 'p.Creator = CdCreator();'],
    ['CloudedFrozenPageOut.cs', 'tombstones kept across freezes', 'sFpoDestroyCls.Clear(); MgBegin();', 'sFpoDestroyCls.Clear();'],
    ['CloudedFrozenPageOut.cs', 'tombstones not forgiven', 'if (MgForgive(id)) return true;', ''],
    ['CloudedFrozenPageOut.cs', 'world reset keeps the state', 'MgReset(); }   // world reset', '}   // world reset'],
    ['CloudedFrozenPageOut.cs', 'mark kind lost', 'MgMarkNote(lot.LotId, counter); }', '}'],
    ['DeadRefsPerLot.cs', 'destroy of a tombstone not marked', 'if (sFpoId != 0 && sMgTombIds.ContainsKey(id)) sMgDying = id;', ''],
    ['DeadRefsPerLot.cs', 'dying mark kept', 'finally { sMgDying = was; }', 'finally { }'],
    ['ModGuard.cs', 'UnParent of the dying object flushes', 'if (ModGuardCore.Dying(', 'if (false && ModGuardCore.Dying('],
    ['ModGuard.cs', 'dying mark across worlds', 'sMgOwn = 0; sMgDying = 0;', 'sMgOwn = 0;'],
    ['ModGuard.cs', 'tombstones replayed at every page-in', 'sMgTomb.Remove(lotId);', ''],
    ['ModGuard.cs', 'tombstone alarms count as lost', 'sFpoKilled.AddRange(t);', ''],
    ['CloudedFrozenPageOut.cs', 'tombstones not replayed for a re-cloud', 'MgTombPageIn(lot);', ''],
    ['CloudedFrozenPageOut.cs', 'save writes the destroyed object', ' || sMgTomb.ContainsKey(lot)', ''],
    ['CloudedBorn.cs', 'tombstones not replayed', 'if (rc == 0 && lot != null) MgTombPageIn(id);', ''],
    ['DeadRefsPerLot.cs', 'E5 without G2', 'if (sFpoId != 0 && Instantiator.kCloudedModGuardG2 && MgDestroy(this, id)) return;', 'if (sFpoId != 0 && MgDestroy(this, id)) return;'],
    ['Instantiator.cs', 'G1 default off', 'kCloudedModGuardG1 = true;', 'kCloudedModGuardG1 = false;'],
    ['Instantiator.cs', 'G2 default off', 'kCloudedModGuardG2 = true;', 'kCloudedModGuardG2 = false;'],
    ['Instantiator.cs', 'M default off', 'kCloudedModGuardLog = true;', 'kCloudedModGuardLog = false;'],
  ];
  for (const [file, n, a, b] of wm) {
    total++;
    if (!srcs[file].includes(a)) { fail('wiring mutant anchor missing: ' + n); continue; }
    const m = { ...srcs, [file]: srcs[file].replace(a, b) };
    if (pins(m, xml).length === 0) fail('wiring mutant survived: ' + n); else { caught++; console.log('mutant caught: ' + n); }
  }
  console.log(`mutants: ${caught}/${total} caught`);
}
if (bad) process.exit(1);
console.log('modguard wiring ok');
