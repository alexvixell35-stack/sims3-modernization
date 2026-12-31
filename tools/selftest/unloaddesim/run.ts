// Offline self-check of the Sim-blocked unload stub (mods/ts3fixes/src/UnloadDesimCore.cs + UnloadDesim.cs, docs/370 §42).
// Windows (.NET Framework csc).
//   node tools/selftest/unloaddesim/run.ts            rules + source shape
//   node tools/selftest/unloaddesim/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, cloud: string, tag: string): boolean {
  const c = join(out, `unloaddesim-core${tag}.cs`), k = join(out, `unloaddesim-cloud${tag}.cs`), exe = join(out, `unloaddesim-test${tag}.exe`);
  writeFileSync(c, core); writeFileSync(k, cloud);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'UnloadDesimTest.cs'), c, k], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill
}

const rdn = (p: string, enc: BufferEncoding) => readFileSync(p, enc).replace(/\r\n/g, '\n');   // pins are written LF; the tree is CRLF on Windows
const core = rdn(join(SRC, 'UnloadDesimCore.cs'), 'utf8');
const cloud = rdn(join(SRC, 'CloudedCore.cs'), 'latin1');

// game side: pinned by text (the game DLLs are not loadable here)
const ud = rdn(join(SRC, 'UnloadDesim.cs'), 'utf8');
const born = rdn(join(SRC, 'CloudedBorn.cs'), 'latin1');
const t4 = rdn(join(SRC, 'FarSimT4.cs'), 'utf8');
const ft = rdn(join(SRC, 'FarTake.cs'), 'utf8'), fp = rdn(join(SRC, 'FarSimPark.cs'), 'utf8'), inst = rdn(join(SRC, 'Instantiator.cs'), 'latin1');
const ds = rdn(join(SRC, 'DesimSave.cs'), 'utf8');
const dsv = rdn(join(SRC, 'DirectSave.cs'), 'utf8');
const sbar = rdn(join(SRC, 'CloudedSaveBarrier.cs'), 'latin1');
// SaveSleep is yield, Simulator.Sleep, back (932a38b54): the drain before the make must call it, and it must sleep
const drain = 'try { if (!CanYield()) break; SaveSleep(0); }';
const drainWaits = (d: string, b: string) => { const a = d.indexOf('static string DsBeforeSave'), w = d.indexOf(drain, a);
  return a >= 0 && w > a && w < d.indexOf('UD.SaveMake(', a) && /static void SaveSleep\(uint ticks\) \{[^\n]*try \{ Simulator\.Sleep\(ticks\); \}/.test(b); };
const rcl13 = rdn(join(SRC, 'CloudedRecloud.cs'), 'utf8'), fpo13 = rdn(join(SRC, 'CloudedFrozenPageOut.cs'), 'utf8'), trg13 = rdn(join(SRC, 'CloudedRecloudTrigger.cs'), 'utf8');
const frb = rdn(join(SRC, 'FarSimRebuild.cs'), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, ''), fhs = rdn(join(SRC, 'FarHoldSims.cs'), 'utf8'), fpo = rdn(join(SRC, 'CloudedFrozenPageOut.cs'), 'latin1');
const dr = rdn(join(SRC, 'DesimReturn.cs'), 'utf8'), rcl = rdn(join(SRC, 'CloudedRecloud.cs'), 'latin1');
// the live IdleHook body (up to the next method) calls FpIdle(me) after QwIdleAfter(me)
function liveIdleFp(src: string): boolean { const m = /public void IdleHook\(\)\s*\{([\s\S]*?)\n            \}/.exec(src); return !!m && /QwIdleAfter\(me\);\s*FpIdle\(me\);/.test(m[1]); }
// the frozen v0.3.4 body must not call it (merge 401741db5 put it there)
function frozenIdleFp(src: string): boolean { const m = /public void IdleHook_v034\(\)[\s\S]*?\n            \}/.exec(src); return !!m && m[0].includes('FpIdle'); }
const shape: [string, boolean][] = [
  // docs/handoff/far-rebuild-1212.md
  ['rebuild: the three switches default on (far-Sim set, 2026-12-12)', ['kFarRebuildUnseen', 'kCloudedDesimWake', 'kCloudedDesimTied'].every(k => inst.includes(`public static bool ${k} = true;`))],
  ['rebuild: household, selected, unknown keep the caller\'s spot and never wait', frb.split('if (!FrbOn() || IsPlayerDesc(d)) return false;').length === 3],
  ['rebuild: an unseen spot by UfPosUnseen, a home that is out gives none', frb.includes('if (UfPosUnseen(p, kUfSimRadiusM)) return true;') && frb.includes('if (CbIndex(home.LotId) < 0)')],
  ['rebuild: the wait is bounded', frb.includes('if (!UD.RebuildWaits(FrbFind(d, own, ownFirst, out at), have ? us - w.Since : 0)) { sFrbWaits.Remove(d.SimDescriptionId); return false; }')],
  ['rebuild: the last save try does not look at the view', ds.includes('if (attempt != 1) at = home.EntryPoint();') && ds.includes('else if (!FrbAt(d, Vector3.Zero, false, "save", out at)) at = Service.GetPositionInRandomLot(home);')],
  ['rebuild: the return lists and the approach wake wait, nothing else', dr.includes('(FrbOn() ? !FrbWaits(d, home.EntryPoint(), true) : DrUnseen(home))') && ud.includes('d.VirtualLotHome == null && FrbWaits(d, home.EntryPoint(), true)) return UnloadDesimCore.kRetSeen;')
    && t4.includes('if (k == T4.KNear && near && FrbWaits(d, at, Ft4OwnFirst(live, id, at))) continue;')],
  ['return: homes kept loaded counts homes, not calls', dr.includes('if (who != null && !sKoKept.ContainsKey(lot.LotId)) { sKoKept[lot.LotId] = true; DrAdd(kDrKept); }') && dr.includes('sDrDue.Clear(); sOppHot.Clear(); sKoKept.Clear();')],
  // docs/handoff/far-gap-fix-1213.md
  ['G2: the save asks SaveScope, in the rule, the fade loop and the drain', ds.includes('static bool DsScope(SimDescription d) { return UD.SaveScope(DsActive() == null, d == null, d != null && d.Household == null, PlayerDescRead(d)); }')
    && ds.includes('static Household DsActive() { return Household.ActiveHousehold ?? sDsDeselected; }') && ds.includes('bool player = DsScope(d);') && ds.includes('return UD.SaveDecide(d == null || DsHasSim(d), player, home != null && UdAway(d, home)') && ds.includes('e.Value.D.CreatedSim != s || DsPlayer(e.Value.D)) continue;')
    && ds.includes('Exists(r => DsDoomed(r.D))')],
  ['far takes are drained before the save makes Sims', ds.includes('|| new List<SimDescription>(sFt4Desc.Values).Exists(DsDoomed)); k++)')],
  ['travel shows hidden scene Sims before the flush', rdn(join(SRC, 'FarSimLive.cs'), 'utf8').includes('try { ScnTravelShow(); }') && rdn(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8').includes('if (travel || sSgMove) try { ScnTravelShow(); }')],
  ['no scene cast while a save yields', rdn(join(SRC, 'FarScene.cs'), 'utf8').includes('if (sSaveBarrier || !sScn.MayCast(us, sScnL.Count) || !FlsRoom()) return;')],
  ['G2: unreadable scope stays household; IsPlayerDesc itself unchanged', /static bool DsPlayer\(SimDescription d\)\s*\{\s*try \{[^}]*\}\s*catch \(Exception\) \{ return true; \}/.test(ds)
    && rdn(join(SRC, 'PlayerScopeCore.cs'), 'utf8').includes('return descNull || householdNull || activeNull || sameHousehold || simSelectedOrSelectable;')],
  ['G2: detection: counter and log tail', ds.includes('if (noActive) { sDsNoActive += n.Made; PatchCounters()[kDsNoActive] = sDsNoActive; }') && ds.includes('(noActive ? " no-active-household=1" : "")')],
  ['G1: a placeholder taken by ClearArea answers (retry) before the object walk', /int phTakes = sFt4PhTakes;[\s\S]{0,900}ClearArea\(lot, "recloud"[\s\S]{0,900}else if \(sFt4PhTakes != phTakes\) why = "placeholder taken \(retry\)";\s*else why = RtStay\(id, RcRouteClear\(lot\)\) \?\? RcObjectsRefusal/.test(rcl)],
  ['G1: ClearArea asks the placeholder rule last', /if \(!FarSurface\.UnloadConfirmed\(lot\.LotId, out far\)\) \{ refs \+= "far in flight " \+ far; return false; \}\r?\n(\s*\/\/[^\n]*\n)*\s*return Ft4UnloadLot\(lot, ref refs\);\r?\n        \}/.test(ud)],
  ['G1: take = placeholder destroyed, record marked no-placeholder, counted; scope and unreadable keep the lot', t4.includes('a = UnloadDesimCore.PlaceholderOnUnload(live, live && p.LotCurrent == lot, IsPlayerDesc(d)); }')
    && t4.includes('catch (Exception) { a = UnloadDesimCore.kPhKeep; }') && t4.includes('if (a == UnloadDesimCore.kPhKeep) { keep++; continue; }\n                sFt4Ph.Remove(e.Key); sUhNoPh[e.Key] = true; sFt4PhTakes++;')
    && t4.includes('return keep == 0;')],
  ['refusal release: a placeholder turned take is registered for the lot it was taken for', t4.includes('sFt4Ph.Remove(e.Key); sUhNoPh[e.Key] = true; sFt4PhTakes++;\n                sUhRelease.Taken(e.Key, lot.LotId, CbNowUs());')],
  ['G1 belt: orphan rule with exact type, own object, age-up, Sim or record, scope', t4.includes('if (!UnloadDesimCore.PlaceholderOrphan(p.GetType() == typeof(Sim.Placeholder), d != null, d != null && sFt4Ph.TryGetValue(id, out own) && own == p,')
    && t4.includes('d != null && Ft4AgeUpNamed(d), d != null && d.CreatedSim != null, rec, IsPlayerDesc(d))) continue;') && t4.includes('if (rec) { sFt4Ph.Remove(id); sUhNoPh[id] = true; UhHomeOutAtHold(id); }')],
  ['G1 belt: after both page-in checks and before the load pass asks UdAway', born.includes('PcFinish(k, pf0, pf1, pfr, pfr); if (lot != null) Ft4Orphans(lot, "page-in"); return true; }')
    && born.includes('PcFinish(k, pf0, pf1, pf2, CbNowUs());\n            if (lot != null) Ft4Orphans(lot, "page-in");') && ud.indexOf('Ft4Orphans(null, "load");') > ud.indexOf('static void UdReinstate()') && ud.indexOf('Ft4Orphans(null, "load");') < ud.indexOf('int r = UdRsDecide(d, home);')],
  ['G1: counters 5558 / 5559', t4.includes('k[kFt4 + 18] = sFt4PhTakes; k[kFt4 + 19] = sFt4Orphans;')],
  // far-review-1212 M2
  ['rebuild: a take without a placeholder asks its own spot first when known and not on a lot that is out', t4.includes('if (sFt4AsPlaced != id && FrbAt(d, at, Ft4OwnFirst(false, id, at), "far take", out spot)) at = spot;')
    && t4.includes('return UnloadDesimCore.TakeOwnFirst(placeholder, sFt4Pos.ContainsKey(id), sFt4Pos.ContainsKey(id) && CbOut(LotManager.GetLotAtPoint(at)));')],
  ['rebuild: the spot source is logged', frb.includes('if (FrbFind(d, own, ownFirst, out at)) { FrbAdd(0); FrbSpot(d, why, ownFirst); return true; }') && frb.includes('" src=" + UD.SrcName(sFrbSrc)')],
  ['rebuild: reset per world', ud.includes('DrReset(); FrbReset();') && frb.includes('sFrbWaits.Clear(); sFrbLines = 0; sTieLots.Clear(); Array.Clear(sTieN, 0, sTieN.Length);')],
  ['claim wake: scope, dead, odd, away through ClaimWakes before Instantiate', /if \(!UD\.ClaimWakes\(d\.CreatedSim != null, GameStates\.IsGameShuttingDown \|\| GameStates\.IsWorldShuttingDown, DrReturnable\(d\), home != null && UdAway\(d, home\)\)\) return;[\s\S]*?s = d\.Instantiate\(at\);/.test(frb)],
  ['claim wake: switch and claims asked first', frb.includes('static bool ClwAny() { return sDs.Count != 0 && ShortcutOn("clouddesimwake") && UdOn(); }') && frb.includes('if (!ClwHas(d)) return;')],
  ['gap2-rerun12: a visitor take waits for its take lot to be out, then the home-in wake', ft.includes('if (UD.VisitorTake(home != null ? home.LotId : 0, from)) sUhFrom[t.Id] = from;')
    && t4.includes('if (sUhFrom.TryGetValue(id, out from) && UnloadDesimCore.VisitorOut(true, CbIndex(from) >= 0, RcSlicing(from))) { sUhHomeOut[id] = true; sUhFrom.Remove(id); sUhOutFrom[id] = from; }')
    && !ft.includes('sUhHomeOut[t.Id] = true') && ft.includes('sUhFrom.Clear();') && t4.includes('sUhHomeOut.Remove(id); sUhFrom.Remove(id);')],
  ['claims-tied r15 gap: load, orphan-placeholder and home-not-in takes count as out at the hold; a placeholder take elsewhere is a visitor take', ft.includes('if (t.HomeNotIn) UhHomeOutAtHold(t.Id);')
    && ft.includes('UhHomeOutAtHold(id);\n            PatchCounters()[kUhLoadHeld]++;') && dsv.includes('UhHomeOutAtHold(id);') && t4.includes('sUhNoPh[id] = true; UhHomeOutAtHold(id); }')
    && t4.includes('if (UD.VisitorTake(h != null ? h.LotId : 0, lot.LotId)) sUhFrom[e.Key] = lot.LotId;') && t4.includes('hOut || busy, sUhHomeOut.ContainsKey(id)')],
  ['far-claims-tied rerun13: the home wake records the take lot that went out (tied-control), cleared per Sim and per world', t4.includes('if (hw) { ulong of; sUhWokeFrom[id] = sUhOutFrom.TryGetValue(id, out of) ? of : 0; sUhOutFrom.Remove(id);')
    && t4.includes('sUhFrom.Remove(id); sUhOutFrom.Remove(id); sUhRelease.Gone(id);') && ft.includes('sUhOutFrom.Clear();\n            sUhWokeFrom.Clear();')
    && (t4.match(/sUhWokeFrom\[/g) ?? []).length === 3],
  ['refusal release: every try, the ended wait, the frozen cancel and the pre-check', rcl13.includes('while (it.MoveNext()) yield return it.Current;\n            UhRefused(id, ans[0], false);') && rcl13.includes('UhRefused(CloudedLimits.LimitLot(op, r), r, true);')
    && fpo13.includes('sFpoIt = RcOutTry(') && fpo13.includes('UhRefused(id, "recloud: REFUSED frozen lot cancelled (') && trg13.includes('UhRefused(id, "refused: " + why, false);')],
  ['refusal release: a cancel between two F steps gives the takes back', fpo13.includes('string gone = "recloud: REFUSED frozen lot cancelled (" + why + ")";\n                UhRefused(id, gone, false);')],
  ['refusal release: asked before the takes, cleared per Sim and per world', rcl13.indexOf('why = RcBeforeTakes(id);') > 0 && rcl13.indexOf('why = RcBeforeTakes(id);') < rcl13.indexOf('!ClearArea(lot, "recloud"')
    && ft.includes('sUhRelease.Taken(id, lotId, CbNowUs());') && ft.includes('sUhRelease.Reset();') && t4.includes('sUhFrom.Remove(id); sUhOutFrom.Remove(id); sUhRelease.Gone(id);') && t4.includes('if (rw) { sUhRelease.Gone(id);') && inst.includes('kRecloudRefusalRelease = true;')],
  ['refusal release: stale takes asked once a second, never beside a job', t4.includes('Ft4DropHomeLost(); UhStale(us); }') && ft.includes('if (sRcJob != null || sRcSlice != null || sFpoIt != null || !ShortcutOn("recloudrefusalrelease")) return;\n            foreach (ulong lot in sUhRelease.Lots())')],
  ['claim wake: reached from the far hooks', t4.includes('if (sFt4.Count == 0 || !sFt4.Has(d.SimDescriptionId)) { ClwWake(d, kind); return; }') && t4.includes('(owner == d && ClwHas(d))') && fhs.includes('sFt4.Count != 0 || ClwAny(); }') && fhs.includes('(sFt4.Count != 0 || ClwAny())) Ft4DueNote(o, t);')],
  ['claim wake: elder back, scope first', frb.includes('if (!ShortcutOn("clouddesimwake") || IsPlayerDesc(d) || !d.Elder') && ds.includes('ClwElder(d);')],
  ['tied: switch first, no household or an error = tied', /static int UdTieWhy\(Sim s\)\s*\{\s*if \(!ShortcutOn\("clouddesimtied"\) \|\| !UdOn\(\)\) return 0;[\s\S]*?if \(d == null \|\| hh == null\) return UD\.kTieUnknown;\s*return UD\.TieWhy\(OsPregHolds\(d\), TieRomance\(d\), TieGuest\(s, d, hh\), TiePhone\(hh\)\);\s*\}\s*catch \(Exception\) \{ return UD\.kTieUnknown; \}/.test(frb)],
  ['tied: romance only with a household Sim', frb.includes('if (r.AreRomantic() && IsPlayerDesc(r.GetOtherSimDescription(d))) return true;')],
  ['tied: guest: on the way, same situation, invited', frb.includes('if (home != null && UdHeading(s, home)) return true;') && frb.includes('if (x.Lot == home) return true;') && frb.includes('if (his.Contains(x)) return true;') && frb.includes('party.InvitedGuests().Contains(d)) return true;')],
  ['tied: phone: calls, relation-panel calls, answers', frb.includes('if (ii is Phone.Call) return true;') && frb.includes('if (n.StartsWith("Call") || n.StartsWith("Answer")) return true;')],
  ['tied: keeps the lot, the walk, the route and the interaction', ud.includes('Contains(d.SimDescriptionId) || FqOppTie(Household.ActiveHousehold, s) || UdTied(s) || DhKeeps(s);') && ud.includes('if (alive && !player && UdTied(w.S)) player = true;')
    && /if \(UdTied\(x\.S\)\) (\{ if \(x\.Reach\) )?return [\s\S]*?x\.S\.InteractionQueue\.CancelAllInteractions\(\)/.test(rcl) && /if \(UdTied\(u\)\) return [\s\S]*?u\.InteractionQueue\.CancelAllInteractions\(\)/.test(fpo)],
  // fold-fade-odd-1222: the route fade and the object-user fade never asked, so a genie or friend lost its body for good
  ['no return: role Sims, genies and friends, unreadable too, keep the area', ud.includes('carriers.ContainsKey(s) || UdNoReturn(s)\n') && /static bool UdNoReturn\(Sim s\)\s*\{\s*(?:\/\/[^\n]*\n\s*)*if \(!sCbSaveHooked\) return true;\s*try \{ SimDescription d = s\.SimDescription; return d\.AssignedRole != null \|\| \(d\.IsGenie && !OsFreeGenie\(d\)\) \|\| d\.IsImaginaryFriend; \}\s*catch \(Exception\) \{ return true; \}/.test(ud)],
  // the save makes a removed Sim again only through its hook: with no hook the area keeps everyone (above), and no removal runs
  ['save hook missing: stub start, fade, urn ghost and T4 demote refuse first', (() => {
    const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n');
    const at = (s: string, head: string, guard: string, first: string) => { const b = s.slice(s.indexOf(head)); const g = b.indexOf(guard); return s.includes(head) && g > 0 && g < b.indexOf(first); };
    return at(ud, 'static bool UdStart(Sim s, Lot lot)', '\n            if (!sCbSaveHooked) return false;\n', 'if (CiGhostTake(s))')
      && at(ud, 'static void UdFade(Sim s)', '\n            if (!sCbSaveHooked) { UdLog(', 'DsNote(s);')
      && src('CloudedIdentityUrn.cs').includes('\n            bool player = alive && (!sCbSaveHooked || UdPlayer(w.G));\n')
      && src('FarSimT4.cs').includes('\n            f.On = Ft4On() && sCbSaveHooked;');
  })()],
  // the refusal is asked again ("(retry)"), so the Sim's cancel must outlive the op: refused before any cancel, never cancelled per rerun
  ['no return: the route fade and the object-user fade refuse at the fade and keep the cancel',
    /\n\s*if \(st == RecloudCore\.kRtFade && UdNoReturn\(x\.S\)\) \{ RcKeepCancel\(x\.S, t\); return RcNoReturnRoute\(x\); \}[^\n]*\n\s*wait\+\+;[\s\S]*?UdFade\(x\.S\);/.test(rcl)
    && /\n\s*if \(st == FrozenPageOutCore\.kUsFade && UdNoReturn\(u\)\) \{ RcKeepCancel\(u, t\); return FpoNoReturnUser\(g, u\); \}[^\n]*\n\s*ready = false; wait\+\+;[\s\S]*?UdFade\(u\);/.test(fpo)],
  ['no return: a rerun refuses before any cancel, a near Sim is not cancelled again',
    /if \(!x\.Household && x\.Reach && RcCancelKept\(x\.S\)\) return RcNoReturnRoute\(x\);[\s\S]*?if \(st == RecloudCore\.kRtCancel && RcCancelKept\(x\.S\)\) continue;[\s\S]*?x\.S\.InteractionQueue\.CancelAllInteractions\(\)/.test(rcl.slice(rcl.indexOf('static string RcRouteClear(')))
    && /if \(RcCancelKept\(u\) && !TownieUnseen\(u, null\)\) return FpoNoReturnUser\(g, u\);[\s\S]*?u\.InteractionQueue\.CancelAllInteractions\(\)/.test(fpo.slice(fpo.indexOf('static string FpoResetScan(')))],
  ['no return: only the world reset and the age limit drop a kept cancel', rcl.split('sRcKeptCancel.Clear()').length === 2 && rcl.includes('sRcKeepWant.Clear(); sRcKeptCancel.Clear();')],
  ['no return: both refusals ask for a retry without "in flight"; an unreadable route has its own text',
    [...rcl.matchAll(/"a role Sim, genie or imaginary friend [^"]*"/g)].length === 2 && !/a role Sim, genie or imaginary friend [^\n]*in flight/.test(rcl + fpo)
    && /return \(x\.Unread \? "a role Sim[^"]*unreadable route[^\n]*\(retry\)";/.test(rcl) && /static string FpoNoReturnUser\([^\n]*\(retry\)";/.test(fpo) && rcl.includes('if (!named) by[s].Unread = true;')],
  ['tied: counted once per lot and reason', ud.includes('keep++; UdTieCount(s, lot, carriers);') && frb.includes('if (why == 0 || (had & (1 << why)) != 0) return;') && frb.includes('sTieN[why]++; FrbAdd(5);')],
  ['return: on by default (2026-12-13), keep-occupied off', /public static bool kCloudedDesimReturn = true;/.test(inst) && /public static bool kCloudedHomesKeepOccupied = false;/.test(inst)],
  ['later (R3): a throw goes to DrFail, waits for its retry time, and never clears the list', ud.includes('return DrFail(d, us, "threw "') && ud.includes('if (sDrDue.TryGetValue(d.SimDescriptionId, out due) && us < due) return UnloadDesimCore.kRetRate;') && ud.split('sUdRsLater.Clear();').length === 2],
  ['return: DrTick in UdTick only with the switch', /if \(DrOn\(\)\)\s*\{[^}]*DrTick\(\)/.test(ud)],
  ['return: scope by IsPlayerDesc, unreadable = scope', /UD\.RetDecide\(hasSim, IsPlayerDesc\(d\), clouded,/.test(dr) && /catch \(Exception\) \{ return UD\.kRsScope; \}/.test(dr)],
  ['return: one make per pass', /rate = !made && us >= due;/.test(dr) && /made = true;/.test(dr)],
  ['return: moved out = dropped', /if \(home == null\) return UD\.kRetDrop;/.test(dr)],
  ['return: away asked before the act', dr.indexOf('&& UdAway(d, home)) return UD.kRetAway;') > 0 && dr.indexOf('&& UdAway(d, home)) return UD.kRetAway;') < dr.indexOf('sDrPageAt = us +')],
  ['return: held in save, pause, travel, CAS, build, Edit Town', ['RcPaused()', 'sSaveBarrier', 'SaveInProgress()', 'GameStates.IsTravelling', 'GameStates.IsCasState', 'GameStates.IsBuildBuyLikeState', 'GameStates.IsEditTownState'].every(x => dr.slice(dr.indexOf('static bool DrHeld()'), dr.indexOf('static void DrTick()')).includes(x)) && dr.includes('|| DrHeld()) return;')],
  ['return: a lot already out removes nobody, before the hand-off', ud.indexOf('if (clouded && touch.Count > 0 && DrOn())') > 0 && ud.indexOf('if (clouded && touch.Count > 0 && DrOn())') < ud.indexOf('if (UdHandOff(s, lot, reason)) walk++;')],
  ['return: reset per world', /DsReset\(\); DhReset\(\); DrReset\(\);/.test(ud) && /sUdRsLater\.Clear\(\);/.test(ud)],
  ['keep: game-started jobs only, after RtNpcHold', /why = RtStay\(id, RtNpcHold\(lot\)\);[^\n]*\n\s*if \(why == null && KoOurs\(id\)\) why = KoHold\(lot\);/.test(rcl) && /KoOn\(\) && RtGameOp\(id\)/.test(dr) && /RecloudCore\.GameOp\(id, RtOurs\(id\), sCb2FeedLot, sScRunning\)/.test(dr)],
  ['keep: only a claim pages a home in or holds it', dr.includes('UD.RetLoadsHome(KoOn(), sDs.ContainsKey(id))') && !dr.slice(dr.indexOf('static string KoHold(')).includes('sUdRsLater')],
  ['return: a directly saved NPC DvTick still holds is far-Sim\'s', /DrFar\(DsRec r\) \{ return sDvHold\.Contains\(r\.D\) \|\|/.test(dr)],
  ['return: every way we leave an NPC without a Sim is a claim', /DsClaim\(s\.SimDescription, s\);/.test(ds) && /if \(!sDs\.ContainsKey\(d\.SimDescriptionId\)\) DrNote\(d\);\s*sDs\[d\.SimDescriptionId\] = r;/.test(ds) && /public void Lost\(ulong id\)[^}]*DsClaim\(d, null\);[^}]*UdReinstateLater/.test(t4)],
  ['keep: far-held and away residents do not hold a home', /DrReturnable\(r\.D\) && !DrFar\(r\) && !UdAway\(r\.D, lot\)/.test(dr)],
  ['save: a destroyed Sim not yet disposed is no Sim (rule and both tries)', (ds.match(/DsHasSim\(d\)/g) ?? []).length === 16 && !ds.includes('return d.CreatedSim != null;')],
  ['travel save: later build rounds after the make, never for a refusable game save', ds.includes('if (travel || sSgMove || kind == CloudedSaveGuardCore.kHold)\n') && ds.indexOf('UD.SaveRounds(') > ds.indexOf('UD.SaveMake(')],
  ['barrier: parked Sims flushed before the desim make, also on the travel save', (b => b.indexOf('try { FpSaveFlush(); }') > b.indexOf('try { ScnTravelShow(); }') && b.indexOf('try { FpSaveFlush(); }') < b.indexOf('noSim = DsBeforeSave('))(rdn(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8'))],
  ['save: the disposal is waited for before the make', drainWaits(ds, sbar)],
  // mutants of that pin: no drain sleep, drain after the make, a SaveSleep that does not sleep
  ['save: drain pin kills its mutants', [[ds.replace(drain, 'break; }'), sbar], [ds.replace(drain, 'break; }').replace('UD.SaveMake(', 'UD.SaveMake( ' + drain), sbar],
    [ds, sbar.replace('Simulator.Sleep(ticks);', '')]].every(([d, b]) => (d !== ds || b !== sbar) && !drainWaits(d, b))],
  ['save: a fading Sim keeps its claim', ds.includes('d.CreatedSim == r.Old) return;')],
  // docs/handoff/far-household-1212.md F5
  ['car: off the Sim before the reset and fade of the stub, after the scope refusal', (() => { const b = ud.slice(ud.indexOf('static void UdFade(Sim s)'), ud.indexOf('static readonly Dictionary<ulong, Sims3.Gameplay.Objects.Vehicles.Vehicle> sUdCar')); const p = b.indexOf('if (UdPlayer(s))'), c = b.indexOf('UdCarOff(s);'), f = b.indexOf('s.SetObjectToReset();'); return p > 0 && c > p && f > c; })()],
  ['car: only when EA would park or sell it, reservation cleared', ud.includes('if (!UnloadDesimCore.CarOff(car != null, homeless || s.LotHome != null)) return;') && /sUdCar\[s\.SimDescription\.SimDescriptionId\] = car;\s*s\.SetReservedVehicle\(null\);/.test(ud)],
  ['car: back on the next Sim of the description, never the one that fades', ud.includes('if (s != null && !had && sUdCar.Count > 0 && !sDsStrict.Holds(this)) UdCarBack((SimDescription)(object)this, s);') && ud.includes('if (!FarSimT4Core.CarBack(car != null, car != null && !car.HasBeenDestroyed, s.GetReservedVehicle() != null)) return;')],
  ['car: reset per world', ud.includes('sUdCar.Clear(); sUdCarsOff = sUdCarsBack = 0;')],
  // docs/handoff/far-household-1212.md F9
  ['switch: polled each frame before the far takes, in every game state', /try \{ DsHouseholdTick\(\); \}[^\n]*\n\s*UhTick\(\);/.test(ud) && !ds.slice(ds.indexOf('static void DsHouseholdTick()'), ds.indexOf('Household act = Household.ActiveHousehold;')).includes('IsLiveState')],
  ['switch: unknown scope (no active household) = nothing destroyed, nothing made', /Household act = Household\.ActiveHousehold;\s*if \(act == null\) return;/.test(ds)],
  ['switch: only the active household or the selected Sim, by the rule', ds.includes('bool active = d.Household == act || (c != null && c == PlumbBob.SelectedActor);') && ds.split('if (!active) continue;').length === 2 && ds.includes('bool hb = HhbOn(), ours = hb ? DsPlayer(d) : d.Household == act;') && ds.includes('return UD.HouseholdClaim(ours || (c != null && c == PlumbBob.SelectedActor), c != null && c == r.Old, DsDoomed(d), c != null, skip, false);') && ds.includes('int w = UD.HouseholdClaim(active, c != null && c == r.Old, DsDoomed(d), c != null,')],
  ['switch: the fade ends as before a save (destroy + EA alarm cleanup)', /if \(a == UD\.kHhEnd\)\s*\{\s*Sim s = hit\.Old;\s*try \{ s\.Destroy\(\); AlarmManager\.Global\.OnDispose\(s\); \}/.test(ds)],
  ['switch: made as EA makes a missing member (entry point, reset), no yield, one a second', ds.includes('try { s = hit.D.Instantiate(DsHome(hit.D).EntryPoint()); if (s != null) s.SetObjectToReset(); }') && ds.includes('sDsHhUs = CbNowUs() + 1000000;') && ds.includes('|| GameStates.IsPlayFlowState || CbNowUs() < sDsHhUs;')],
  // docs/handoff/cand-review-1213.md F-D: a save before the tick's make (Edit Town, buy mode, one a second) wrote a member with no Sim
  ['switch save: the save ends the fade before its drain and makes the member after it, by the tick\'s rule with nothing held',
    ds.indexOf('DsHouseholdSave(false, ref names);') > ds.indexOf('static string DsBeforeSave(') && ds.indexOf('DsHouseholdSave(false, ref names);') < ds.indexOf('Exists(r => DsDoomed(r.D))')
    && ds.indexOf('DsHouseholdSave(true, ref names);') > ds.indexOf('Exists(r => DsDoomed(r.D))') && ds.indexOf('DsHouseholdSave(true, ref names);') < ds.indexOf('UD.SaveCount n = UD.SaveMake(')
    && /static List<ulong> DsHouseholdSave\(bool make, ref string names\)\s*\{\s*Household act = Household\.ActiveHousehold;\s*bool hb = HhbOn\(\);[^\n]*\s*if \(act == null && !hb\) return new List<ulong>\(\);/.test(ds)
    && ds.includes('desimsave: ERROR household member has no Sim in this save sim=')],
  ['hhbodiless: an NPC leaves the household pass before the reads that can throw, only with the switch',
    /ours = hb \? DsPlayer\(d\) : d\.Household == act;\s*(\/\/[^\n]*\n\s*)?if \(hb && !ours && \(c == null \|\| c != PlumbBob\.SelectedActor\)\) return UD\.kHhNone;\s*Lot home = DsHome\(d\);/.test(ds)],
  ['hhbodiless: the copy flag and the skip are the tested rules, the tick keeps the switch-off one', /all\.Add\(o\);\s*if \(o == UD\.kHbFine\) continue;/.test(ds) && ds.includes('sHhbCopy = UD.HbCopy(all);') && ds.includes('bool skip = DsHhSkip(d, home, hb);') && ds.includes('DsHhSkip(d, home, false), held);')
    && ds.includes('return UD.HhSkip(hb, home == null, delegate { return !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost) || UdAway(d, home); });')],
  ['hhbodiless: no home means no reset, the reset waits for the copy of a game save, the trip warns, far records are asked too',
    ds.includes('if (home != null) reset = delegate (ulong x)') && ds.includes('UD.SaveAsk copied = delegate { return sHhbGame && (sCn.CoveredStill(id, CloudedIc.Carry) || CnSureNow() && sCn.CopyIs(sCnName) && sCn.Recheck(ClearNpcCore.kClear, CloudedIc.Carry) == ClearNpcCore.kClear); };') && ds.split('CnSureNow()').length === 9 && ds.includes('delegate { return sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry); }, parts,') && ds.includes('sHhbGame = !travel && kind == CloudedSaveGuardCore.kGame && !sCarryRedo;')
    && ds.includes('if (sHhbCopy && sHhbGame && CnSureNow()) sCnCopy = true;') && ds.includes('if (sHhbNames.Length > 0) SgNotice(UD.HbWarnText(sHhbNames));') && ds.includes('foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc)   // far records')],
  // docs/handoff/clouding-fold-1221.md leg 19, A1 + S2
  ['save refuses: a lost household member, a throw of that pass and every NPC left over reach the names the refusal reads',
    /hhLost = DsHouseholdSave\(true, ref names\); \}[^\n]*\n\s*catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}\s*catch \(Exception x\) \{ if \(DsCheckThrew\("switched-to save pass", x, true\)\) \{ names = "\?"; hhThrew = true; \} \}/.test(ds) && ds.includes('foreach (ulong id in n.Lost) if (!hhLost.Contains(id)) DsAddName(ref names, desc[id]);') && ds.includes('return names.Length == 0 ? null : names;')],
  ['save refuses: unreadable, or a fade we could not end, is unsure and not household scope', ds.includes('if (!player && DsFades(d)) return UD.kRsUnsure;') && ds.includes('catch (Exception) { return UD.kRsUnsure; }') && !ds.includes('return UD.kRsScope;')],
  ['switch: a far take waits for the disposal of its Sim', ft.includes('if (!alive && t.S != null && t.D != null && t.D.CreatedSim == t.S) continue;') && ft.indexOf('t.D.CreatedSim == t.S) continue;') < ft.indexOf('int r = UD.PendStep(now - t.T0, alive);')],
  ['switch gate unloaddesim + cloudedborn', /ShortcutOn\("unloaddesim"\) && ShortcutOn\("cloudedborn"\)/.test(ud)],
  ['household rule IsPlayerSim (unknown = household: null description)', /s == null \|\| s\.SimDescription == null \|\| IsPlayerSim\(s\)/.test(ud)],
  ['cancel before walk-off or fade', ud.indexOf('CancelAllInteractions()') >= 0 && ud.indexOf('CancelAllInteractions()') < ud.indexOf('Terrain.GoHere')],
  ['EA fade-and-destroy (FadeOut destroyObject)', /FadeOut\(false, true\)/.test(ud)],
  ['off-screen spot from EA', /Service\.GetPositionInRandomLot\(lot\)/.test(ud)],
  ['walkoff log line', /clouded-desim: walkoff sim=.*ms=.*result=/.test(ud)],
  ['lot log line', /clouded-desim: lot=0x.*sims=.*walkoff=.*refs=/.test(ud)],
  ['pagein-for log line', /clouded-desim: pagein-for sim=/.test(ud)],
  ['destination hooks', ['"Instantiate"', '"InstantiateOffScreen"', '"MakeSimGoHome"'].every(s => ud.includes(s))],
  ['page-in before EA body', /BeforeEnter\(lot, "instantiate"[^]{0,200}return InstOrig/.test(ud)],
  ['mark lifts with the switch', /if \(UdOn\(\)\) f\.DesimClear = CloudedCore\.kYes;/.test(born)],
  ['live scan calls UdLive', /UdLive\(lot, f, vac, r\)/.test(born)],
  ['walk-offs polled each frame', /UdTick\(\);/.test(born)],
  // docs/handoff/clouding-fold-1221.md R2
  ['fade undo: a throw in UdFade reaches it, the ceiling reaches it for every caller, reset per world', /catch \(Exception x\) \{ UdUndo\(s, "fade threw "/.test(ud) && ud.indexOf('sUdFading[s] = SimClock') < ud.indexOf('int st = UdKeepState(s);') && /FadePass<Sim>\(sUdFading,[^]{0,200}UdUndo\(x, /.test(ud) && ud.indexOf('FadePass<Sim>(') < ud.indexOf('if (sUdWalks.Count == 0) return;') && ud.includes('sUdFading.Clear();')],
  ['fade undo: alarm by its callback first, opacity, items without a copy swap, car, own claim', /alarms = UdFadeAlarmOff\(s\);[^]*?s\.FadeIn\(\);[^]*?sUdStashOps, null\);[^]*?UdCarBack\(d, s\);[^]*?r\.Old != s\) return;\s*sDs\.Remove\(d\.SimDescriptionId\);[^\n]*\n\s*DrBuilt\(d\);/.test(ud) && ud.includes('if (cb != null && cb.Target == (object)s && cb.Method.Name == "DestroyObjectOnFadeOutCallBack") { m.RemoveAlarm(')],
  ['fade undo: alarm not removed = only alarm and opacity ran, the ceiling keeps the Sim, the log says it', /new string\[\] \{ "alarm", "opacity", "items", "car", "claim", "route" \}/.test(ud) && /\}, 2, delegate\(string step/.test(ud) && /if \(!ended\)[^\n]*\n\s*\{\s*UdLog\("clouded-desim: fade-undo REFUSED [^\n]*\n\s*return;\s*\}\s*sUdFading\.Remove\(s\);/.test(ud)],
  // §42.1 gap closures (2026-12-05)
  ['D2/D13 EA reset before the fade (DaycareSituation pattern), state kept first', /int st = UdKeepState\(s\);[^]{0,500}?s\.SetObjectToReset\(\);[^\n]*\n\s*s\.FadeOut\(false, true\);/.test(ud)],
  ['D2 bed owner released (EA RelinquishOwnership)', /b\.RelinquishOwnership\(s, s\.Household\)/.test(ud)],
  ['D13 inventory to family inventory and back', /fam\.TryToAdd\(o\)\) \{ n\+\+; sUdStash\.Note\(/.test(ud) && /if \(s != null && !had && sUdStash\.Count > 0 && !sDsStrict\.Holds\(this\)\) UdRestore\(s\);/.test(ud)],
  ['items: one in use is moved too, not lost with the Sim', /if \(!inv\.TryToRemove\(o\)\) \{ inv\.RemoveByForce\(o\); if \(inv\.Contains\(o\)\) continue; \}/.test(ud)],
  ['items: a failed move never ends in the NPC purge', /else inv\.TryToAddTemporary\(o\);/.test(ud)],
  ['area held until the touched Sims are gone (fade alarm)', /refs \+= "desim in flight " \+ held; return false;/.test(ud) && /if \(w\.Fade\) \{ if \(UnloadDesimCore\.FadeHolds\(alive, alive && sUdFading\.ContainsKey\(w\.S\), /.test(ud)],
  ['D7 odd Sims keep the area (carried, carriers, role, statue, genie, imaginary)', /s\.Parent != null \|\| carriers\.ContainsKey\(s\) \|\| UdNoReturn\(s\)/.test(ud) && /bool p = UdPlayer\(s\); player = UnloadDesimCore\.KeepScope\(p, onLot, heading, !p && \(onLot \|\| heading\) && UdOdd\(s, carriers\)\);/.test(ud)
    && /KeepScope\(bool player, bool onLot, bool heading, bool odd\) \{ return player \|\| \(\(onLot \|\| heading\) && odd\); \}/.test(core)],
  ['D7 babies and toddlers fade (no Go Here)', /if \(small \|\| TownieUnseen\(s, null\)\) \{ w\.Fade = true; UdFade\(s\);/.test(ud)],
  ['D4 base Instantiate(Vector3, ResourceKey, bool, bool) hooked, page-in by point', /typeof\(Vector3\), typeof\(ResourceKey\), typeof\(bool\), typeof\(bool\) \}, typeof\(UdDescHook\), "PosHook", "PosOrig"/.test(ud) && /BeforeEnter\(LotManager\.GetLotAtPoint\(position\)/.test(ud)],
  ['heading includes a target that is the lot itself', /t == lot \|\| t\.LotCurrent == lot/.test(ud)],
  // docs/385 far hand-off (unloaddesimfar)
  ['ClearArea hands off (never UdStart directly)', /if \(UdHandOff\(s, lot, reason\)\) walk\+\+;/.test(ud) && !/if \(UdStart\(s, lot\)\) walk\+\+;/.test(ud)],
  ['hand-off off = stub', /if \(!UhOn\(\)\) return UdStart\(s, lot\);/.test(ud)],
  ['stub-owned Sims never offered', /foreach \(UdWalk x in sUdWalks\) if \(x\.S == s\) return UdStart\(s, lot\);/.test(ud)],
  ['area waits on far confirm', /if \(!FarSurface\.UnloadConfirmed\(lot\.LotId, out far\)\) \{ refs \+= "far in flight " \+ far; return false; \}/.test(ud)],
  ['far takes polled and reset', /UhTick\(\);/.test(ud) && /UdReset\(\) \{ UhReset\(\);/.test(ud)],
  // docs/410 S1 gate truth: every far-first input in UD / FS-16 order, then FS-5, FS-14 (only with NRaas SP), surface, driver, stand-down
  ['gate: UhOn is the gate', /static bool UhOn\(\) \{ return UhGate\(\) == 0; \}/.test(ft)],
  ['gate: input order', (() => { const m = ft.match(/int g = ([^;]+);/); const g = m ? m[1] : '';
    const keys = ['"unloaddesimfar"', '"unloaddesim"', '"cloudedborn"', '"farsimt3"', '"farsimshadow"', '"farsimt4"', '"farhold"', '"farsimoneinst"', '"farsimnraas") || FsnSp() < 0', 'FxSurface(OnSimThread())', 'sFs == null', 'sFs.StoodDown'];
    let at = -1; return keys.every((k, i) => { const p = g.indexOf(k); const ok = p > at && g.includes('? ' + (i + 1)); at = p; return ok; }); })()],
  ['gate: names line up with the indexes', /\{ "open", "unloaddesimfar", "unloaddesim", "cloudedborn", "farsimt3", "farsimshadow off",\s*"farsimt4", "farhold", "farsimoneinst", "farsimnraas", "\[Far\] Surface", "far driver", "stood down", "save hook" \}/.test(ft)],
  ['gate: read-back on change, capped, reset per world', /if \(g != sUhGateLast\)/.test(ft) && /sUhGateLines\+\+ < 20/.test(ft) && /sUhGateLast = -1; sUhGateLines = 0;/.test(ft) && / CbLogBoth\("clouded-desim: far gate "/.test(ft)],   // ShortcutLog alone never reaches ts3native.log
  ['harness: trip picks a venue that is open now', /if \(l\.IsCommunityLot && VisitCommunityLot\.SharedVisitVenueTests\(sTgSim, l, ref why\)\) return l;/.test(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedTeleportGate.cs'), 'utf8'))],
  ['farnpc: career holders first in all three picks, answers unchanged', (() => { const b = ft.match(/static string UhPlaceNpc\(bool teen = false\)\r?\n([\s\S]*?)\r?\n        \}\r?\n/)?.[1] ?? ''; return b.includes('for (int pass = 0; pass < UD.kPlacePasses; pass++)') && b.split('UhPlaceTakes(pass, ').length === 4 && b.indexOf('for (int pass') < b.indexOf('UhPlaced(s, at, "on-lot")') && ft.includes('static bool UhPlaceTakes(int pass, SimDescription d) { return UD.PlaceTakes(pass, d.Occupation is Sims3.Gameplay.Careers.Career); }') && ft.includes('return "clouded-desim: farnpc " + at + " sim=" + s.FullName + " placed=" + how;') && ['UhPlaced(s, at, "on-lot");', 'UhPlaced(s, at, "instantiated");', 'UhPlaced(s, at, "moved on " + (s.LotCurrent == lot));'].every(x => b.includes(x)); })()],
  ['farnpc: its home is the pick of recloud-npc while it is a loaded NPC home', rcl.includes('return UnloadDesimCore.NpcPick(pre, still, still ? 0 : RcRankNpc());')
    && rcl.includes('still = l != null && !l.IsWorldLot && l.Household != null && l.Household != Household.ActiveHousehold && CbIndex(pre) < 0;') && rcl.includes('if (!still) sRcNpcPrepared = 0;')
    && rcl.split('RcRankNpc()').length === 3 && ft.includes('sRcNpcPrepared = id;') && /sRcNpcPrepared = 0;\r?\n\s*return "clouded-desim: farnpc " \+ at \+ " none eligible";/.test(ft)],
  ['farcensus: wired, changes nothing', (() => { const b = ft.match(/static string UhCensus\(\)\r?\n([\s\S]*?)\r?\n        \}\r?\n/)?.[1] ?? ''; return b.includes('UD.CensusWhy(') && !/UhCount|Instantiate|Destroy\(|SetPosition|Ft4Wake|sFt4\.(Held|Wake|Refuse)/.test(b); })()],
  ['go-live log: at the rebuild, where the viewers are', /if \(r == 1\) Ft4GoLog\(d, kind, heldAt\);/.test(t4)],
  ['gate: farstate names the gate and save keep', /" gate=" \+ sUhGateName\[g\] \+ " save-keep=" \+ ShortcutOn\("unloaddesimfarsave"\)/.test(ft)],
  // docs/410 S2 save keep
  ['save keep: only on the save / travel path with the switch on, clouding takes only', /sFt4\.Flush\(sFt4Ops, save, savePath && ShortcutOn\("unloaddesimfarsave"\) \? sUhNoPh : null\)/.test(t4)],
  ['save keep: save hook and travel pass the save path, frame switch-off does not', /static void Ft4Flush\(bool save\) \{ Ft4Flush\(save, save\); \}/.test(t4) && /Ft4Flush\(false, flush\);/.test(fp) && /if \(!on \|\| sFs == null\) \{ Ft4Flush\(false\); return; \}/.test(t4)],
  ['save keep: switch defaults on', /public static bool kUnloadDesimFarSave = true;/.test(inst)],
  ['take: scope Other only (unknown = household)', /bool other = d != null && !IsPlayerSim\(s\) && FxDescScope\(d\) == FarScope\.Other;/.test(ft)],
  ['take: EA reset then fade-and-destroy', /s\.SetObjectToReset\(\);[^\n]*\n\s*s\.FadeOut\(false, true\);/.test(ft)],
  ['take: inventory kept, vehicle off the Sim before dispose', /UdKeepState\(s\);/.test(ft) && /s\.SetReservedVehicle\(null\)/.test(ft)],
  ['take: T3 park dropped first', /Fp\.Parked\(id\)\) \{ Fp\.Drop\(id, FpOpsFor\(s\)\)/.test(ft)],
  ['take: a throw after the car left the Sim gives car, items and claim back (UdUndo), a registered take stands', /began = t;[^\n]*\n\s*t\.Car = s\.GetReservedVehicle\(\);/.test(ft) && /if \(began == null\) return FarTake\.Refused;[^\n]*\n\s*if \(UhTaken\(s\)\) return FarTake\.Pending;[^\n]*\n\s*if \(began\.Car != null\) sUdCar\[began\.Id\] = began\.Car;[^\n]*\n\s*sUdFading\[s\] = began\.T0;[^\n]*\n\s*UdUndo\(s, "far take threw "/.test(ft)],
  ['held = FS-16 record with no placeholder', /sFt4Desc\[t\.Id\] = t\.D; sFt4Pos\[t\.Id\] = t\.At; sUhNoPh\[t\.Id\] = true;/.test(ft) && /sFt4\.Held\(t\.Id/.test(ft)],
  ['timeout = stub', /UdStart\(t\.S, t\.L\)/.test(ft)],
  ['key log lines', ['far-take sim=', 'far-held sim=', 'far-confirm lot=', 'far-cancel sim=', 'far-fallback sim='].every(x => ft.includes(x) || ud.includes(x))],
  ['FS-7 restore on a clouded lot pages in (must 0)', /UhRestoreCheck\(s\);/.test(fp)],
  ['take: near (inside R_far + gap) refused, both rule callers', /(?:Ft4CareerOk\(d\)|FbpCareerOk\(d, true\)), !TownieUnseen\(s, null\), !UhHoldStays\(s\)\);/.test(ft)
    && /UD\.HoldStays\(FsDistCm\(s\.Position\), UhWakeCm\(\), kFt4GapCm\)/.test(ft)],
  ['switch defaults on', /public static bool kUnloadDesimFar = true;/.test(inst)],
  // docs/370 §42.4 reinstate at load
  ['reinstate armed after the load snapshot via ArmOn (stub switch, save load, home world incl. travel return)', /CbLoadSnapTake\(\); \} catch \(Exception\) \{ \}[^\n]*\n(\s*try \{ CphWorldStart\(\);[^\n]*\n)?\s*try \{ UdReinstateArm\(\); \}/.test(born) && /sUdRsPending = UnloadDesimCore\.ArmOn\(UdOn\(\), GameStates\.IsNewGame, GameUtils\.IsOnVacation\(\) \|\| GameUtils\.IsUniversityWorld\(\) \|\| GameUtils\.IsFutureWorld\(\)\)/.test(ud)],
  ['reinstate waits for world start + active household', /sUdRsPending && sCbWorldStarted && Household\.ActiveHousehold != null/.test(ud)],
  ['reinstate scope by IsPlayerDesc, clouded home by CbIndex', /Reinstate\(d == null \|\| d\.CreatedSim != null, IsPlayerDesc\(d\), CbIndex\(home\.LotId\) >= 0, UdAway\(d, home\)/.test(ud)],
  ['reinstate through EA resident-at-home path', /d\.VirtualLotHome != null \? d\.Instantiate\(home\) : d\.Instantiate\(FrbAt\(d, home\.EntryPoint\(\), true, "return", out at\) \? at : home\.EntryPoint\(\)\)/.test(ud)],
  ['reinstate log lines', /"desim: reinstate sim=" \+ d\.FullName \+ " lot=0x"/.test(ud) && /" why=load"/.test(ud) && /"desim: reinstate count made="/.test(ud)],
  ['reinstate reset per world (pending + retry list)', /sUdRsPending = false; sUdRsRetry\.Clear\(\); \}/.test(ud)],
  ['retry bounded by AfterTry, re-decided, only after the pass', /int next = UnloadDesimCore\.AfterTry\(s != null, tries\);\s*if \(next == UnloadDesimCore\.kRtRetry\) sUdRsRetry\.Add/.test(ud) && /if \(UdRsDecide\(d, home\) != UnloadDesimCore\.kRsYes\) \{ gone\+\+; return UnloadDesimCore\.kRetDrop; \}/.test(ud) && /UdRsMake\(d, home, 2\)/.test(ud) && /sUdRsRetry\.Count > 0 && !sUdRsPending/.test(ud)],
  ['retry: a throw goes through DrFail to the later list, only the world reset clears the list', /LaterPass<SimDescription, Lot>\(sUdRsRetry, [^]{0,700}RetryFail<SimDescription, Lot>\(sUdRsRetry, sUdRsLater, d, at, x, delegate\(SimDescription f, Exception y\)\s*\{\s*int r = DrFail\(f, us, /.test(ud) && ud.split('sUdRsRetry.Clear();').length === 2],
  ['save make: in SbRun before the barrier, both removal sites noted', /noSim = DsBeforeSave\(travel, kind\)/.test(rdn(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8')) && /DsNote\(s\);/.test(ud) && /DsNote\(s\);/.test(ft)],
  ['retry count line', /"desim: reinstate retry made="/.test(ud)],
  // docs/410 S3/S4/S6
  ['S3: take + T4 wake use WakeCm (clouding radius for no-placeholder holds)', /UD\.WakeCm\(true, ShortcutOn\("unloaddesimfarwake"\), sFs\.C\.FarRadiusCm, kUhCldCm\)/.test(ft) && /UnloadDesimCore\.WakeCm\(sUhNoPh\.ContainsKey\(id\), cld, sFs\.C\.FarRadiusCm, kUhCldCm\)/.test(t4)],
  ['S4: visitor held at home via HoldAtHome', /UD\.HoldAtHome\(ShortcutOn\("unloaddesimfarblock"\), home != null \? home\.LotId : 0, from\)\) \{ t\.At = home\.EntryPoint\(\)/.test(ft)],
  ['S6: reinstate holds clouded-home residents far, scope first', /r == UnloadDesimCore\.kRsClouded && UdRsHoldFar\(d, home\)/.test(ud) && /d\.CreatedSim != null \|\| IsPlayerDesc\(d\)\) return false;/.test(ft)],
  ['S6 switches: farfirst ON (far-Sim set, 2026-12-12), farsim/t3/t4/oneinst follow it', /public static bool kFarFirst = true;/.test(inst) && /case "farsim": case "farsimt3": case "farsimt4": case "farsimoneinst": return ShortcutOn\("farfirst"\);/.test(rdn(join(SRC, 'Fixes.cs'), 'latin1'))],
  // 2026-12-19: merge 401741db5 dropped FpIdle from the live IdleHook and put it into the frozen IdleHook_v034, so no far Sim parked (goFar=0)
  ['far park: the live IdleHook calls FpIdle after QwIdleAfter', liveIdleFp(rdn(join(SRC, 'LoopIdleHook.cs'), 'utf8'))],
  ['far park pin: a live IdleHook without FpIdle is caught (mutant)', !liveIdleFp(rdn(join(SRC, 'LoopIdleHook.cs'), 'utf8').replace(/(public void IdleHook\(\)[\s\S]*?QwIdleAfter\(me\);)\s*FpIdle\(me\);[^\n]*/, '$1'))],
  ['far park: the frozen IdleHook_v034 has no FpIdle (v0.3.4 body)', !frozenIdleFp(rdn(join(SRC, 'LoopIdleHook.cs'), 'utf8'))],
  ['far park pin: FpIdle in the frozen body is caught (mutant)', frozenIdleFp(rdn(join(SRC, 'LoopIdleHook.cs'), 'utf8').replace(/(public void IdleHook_v034\(\)[\s\S]*?QwIdleAfter\(me\);)/, '$1 FpIdle(me);'))],
  ['farnpc: UhPlaceNpc asks UhHomeRefusal before it prepares the home, farnpc-visit again after the visitor', /string refused = UhHomeRefusal\(lot\);\r?\n\s*if \(refused != null\) \{ sRcNpcPrepared = 0; return "clouded-desim: farnpc " \+ at \+ " none accepted \(" \+ refused \+ "\)"; \}/.test(ft)
    && ft.indexOf('string refused = UhHomeRefusal(lot);') < ft.indexOf('sRcNpcPrepared = id;') && ft.includes('string after = UhHomeRefusal(lot);') && ft.includes('if (UD.PlaceHomeOk(npc, own != null && own == hh, hh == null, pick && held == null)) return null;')],
  // far-claims-tied rerun14 (12-22): farnpc picked a home under the refusal-release hold; the tied re-cloud answered the hold, not the tie
  ['far-claims-tied rerun14: the NPC home pick and farnpc refuse a home under the release hold, as the re-cloud does before ClearArea',
    rcl13.includes('string held = pickOk ? RcBeforeTakes(lot.LotId) : null;') && rcl13.includes('bool keep = pickOk && held == null && UdOn() && UdKeepers(lot, out kr);')
    && rcl13.includes('return UnloadDesimCore.HomeRefusal(npcHome, active, clouded, pickOk, obj, held, keep, kr);')
    && ft.includes('string held = pick ? RcBeforeTakes(lot.LotId) : null;') && ft.includes(': own == hh ? "household home" : held ?? CloudedCore.Name(d)')],
  ['recover-return: removal opens the window', dr.includes('DrAdd(kDrRemoved); DrRecover(id, UD.kRecoverOpenMin); }')],
  ['recover-return: the return restarts it, short', dr.includes('DrRecover(d.SimDescriptionId, UD.kRecoverBackMin); }')],
  ['recover-return: a failed make that gives up drops it', dr.includes('if (end) { DrAdd(kDrGaveUp); sDrRecover.Remove(id); }')],
  ['recover-return: a dropped entry with no Sim drops it', dr.includes('if (s == UD.kRetDrop && d.CreatedSim == null) sDrRecover.Remove(d.SimDescriptionId);')],
  ['recover-return: world reset clears it', dr.includes('sDrRecover.Clear(); sDrRecoverHits = sDrRecoverBody = 0;')],
  ['recover-return: the line has its own cap, not UdLog\'s', ud.includes('if (sDrRecoverHits++ < 32)') && ud.includes('ShortcutLog(l); CbDiag(l);') && !ud.includes('UdLog("clouded-desim: recover-refused-return')],
  ['recover-return: asked with desim-return on, NPC test, sim time', ud.includes('DrOn(), IsPlayerDesc(d), ow, has, SimClock.CurrentTicks, until);') && ud.includes('ow = mod == "NRaasOverwatch", has = d.CreatedSim != null;')],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string, 'core' | 'cloud'][] = [
    ['farnpc: a refused home is taken', '{ return npcHome && !household && !unknownScope && pickOk; }', '{ return npcHome && !household && !unknownScope; }', 'core'],
    ['farnpc: the player\'s home is taken', '{ return npcHome && !household && !unknownScope && pickOk; }', '{ return npcHome && !unknownScope && pickOk; }', 'core'],
    ['farnpc: an unknown-scope home is taken', '{ return npcHome && !household && !unknownScope && pickOk; }', '{ return npcHome && !household && pickOk; }', 'core'],
    ['farnpc: the prepared home is not the pick', 'public static ulong NpcPick(ulong prepared, bool stillNpcHome, ulong ranked) { return prepared != 0 && stillNpcHome ? prepared : ranked; }', 'public static ulong NpcPick(ulong prepared, bool stillNpcHome, ulong ranked) { return ranked; }', 'core'],
    ['farnpc: a prepared home that went is the pick', 'public static ulong NpcPick(ulong prepared, bool stillNpcHome, ulong ranked) { return prepared != 0 && stillNpcHome ? prepared : ranked; }', 'public static ulong NpcPick(ulong prepared, bool stillNpcHome, ulong ranked) { return prepared != 0 ? prepared : ranked; }', 'core'],
    ['return: far claim taken', 'return !far && !listed &&', 'return !listed &&', 'core'],
    ['return: listed twice', 'return !far && !listed &&', 'return !far &&', 'core'],
    ['return: no try limit', '&& tries < kRetMaxTries && returnable', '&& returnable', 'core'],
    ['return: try off by one', 'tries < kRetMaxTries && returnable', 'tries <= kRetMaxTries && returnable', 'core'],
    ['return: not returnable listed', 'tries < kRetMaxTries && returnable', 'tries < kRetMaxTries', 'core'],
    ['return: household made', 'Reinstate(hasSim, player, false, false, dead, odd)', 'Reinstate(hasSim, false, false, false, dead, odd)', 'core'],
    ['return: already remade', 'Reinstate(hasSim, player, false, false, dead, odd)', 'Reinstate(false, player, false, false, dead, odd)', 'core'],
    ['return: dead / odd page a home in', 'return r == kRsYes && homeClouded ?', 'return homeClouded ?', 'core'],
    ['return: scope dropped from the step', 'if (rs != kRsYes && rs != kRsClouded) return kRetDrop;', '', 'core'],
    ['return: home being clouded', 'if (busy) return kRetBusy;', '', 'core'],
    ['return: page-in not finished', 'if (!ready) return kRetBusy;', '', 'core'],
    ['return: rate', 'if (!rate) return kRetRate;', '', 'core'],
    ['return: made in view', 'return unseen ? kRetMake : kRetSeen;', 'return kRetMake;', 'core'],
    ['return: page-in with keep off', 'return keep && pageOk ?', 'return pageOk ?', 'core'],
    ['return: page-in for a Sim vanilla has not either', 'return keep && claim;', 'return keep;', 'core'],
    ['return: page-in, keep not asked', 'return keep && claim;', 'return claim;', 'core'],
    ['return: page-in gap', 'return keep && pageOk ?', 'return keep ?', 'core'],
    ['save: second group skipped', 'if (!ids.Contains(id)) ids.Add(id);', ';', 'core'],
    ['save: household made', 'return Reinstate(hasSim, player, false, away', 'return Reinstate(hasSim, false, false, away', 'core'],
    ['save: one try', 't <= kSaveTries && !ok', 't <= 1 && !ok', 'core'],
    ['save: both lists twice', 'if (!ids.Contains(id)) ids.Add(id);', 'ids.Add(id);', 'core'],
    ['save: no read-back', 'if (r == kRsYes || r == kRsUnsure) n.Lost.Add(id);', ';', 'core'],
    ['save: unreadable skipped', 'r == kRsYes || r == kRsUnsure', 'r == kRsYes', 'core'],
    ['household save: not asked again after the make', 'make(id); a = claim(id);', 'make(id); a = kHhNone;', 'core'],
    ['household save: a doomed or fading member written', 'ok = a == kHhNone;', 'ok = true;', 'core'],
    ['save: written with one Sim-less', 'return left && !travel;', 'return false;', 'core'],
    ['save: travel refused', 'return left && !travel;', 'return left;', 'core'],
    ['save: resume household', 'return ours && !player && !seen', 'return ours && !seen', 'core'],
    ['save: resume seen', 'return ours && !player && !seen', 'return ours && !player', 'core'],
    ['save: resume home in', '(wasFar || homeOut)', 'true', 'core'],
    ['G2: no active household still household', 'return activeNull ? descNull || householdNull : playerDesc;', 'return activeNull ? true : playerDesc;', 'core'],
    ['G2: no household made', 'return activeNull ? descNull || householdNull : playerDesc;', 'return activeNull ? descNull : playerDesc;', 'core'],
    ['G2: no description made', 'return activeNull ? descNull || householdNull : playerDesc;', 'return activeNull ? householdNull : playerDesc;', 'core'],
    ['G2: active household ignored', 'return activeNull ? descNull || householdNull : playerDesc;', 'return descNull || householdNull;', 'core'],
    ['G2: IsPlayerDesc with nobody played', 'return activeNull ? descNull || householdNull : playerDesc;', 'return playerDesc;', 'core'],
    ['G1: household record taken', 'return player ? kPhKeep : kPhTake;', 'return kPhTake;', 'core'],
    ['G1: never a take', 'return player ? kPhKeep : kPhTake;', 'return kPhKeep;', 'core'],
    ['G1: a placeholder on another lot', 'if (!live || !onLot) return kPhNone;', 'if (!live) return kPhNone;', 'core'],
    ['G1: a destroyed placeholder', 'if (!live || !onLot) return kPhNone;', 'if (!onLot) return kPhNone;', 'core'],
    ['G1 belt: ChildPlaceholder destroyed', 'return exactType && descKnown && !oursLive', 'return descKnown && !oursLive', 'core'],
    ['G1 belt: no description', 'return exactType && descKnown && !oursLive', 'return exactType && !oursLive', 'core'],
    ['G1 belt: our own placeholder destroyed', '&& !oursLive && !ageUpNamed', '&& !ageUpNamed', 'core'],
    ['G1 belt: EA age-up placeholder destroyed', '&& !oursLive && !ageUpNamed', '&& !oursLive', 'core'],
    ['G1 belt: the only mark of a Sim destroyed', '&& (hasSim || hasRecord) && !player;', '&& !player;', 'core'],
    ['G1 belt: needs both', '&& (hasSim || hasRecord) && !player;', '&& (hasSim && hasRecord) && !player;', 'core'],
    ['G1 belt: household scope destroyed', '&& (hasSim || hasRecord) && !player;', '&& (hasSim || hasRecord);', 'core'],
    ['save: later mid page-in', 'return live && !pipeline && !checking;', 'return live && !checking;', 'core'],
    ['save: later mid checks', 'return live && !pipeline && !checking;', 'return live && !pipeline;', 'core'],
    ['save: later native off', 'return live && !pipeline', 'return !pipeline', 'core'],
    ['recover: stub off refuses', 'if (!stubOn || hasSim || player) return false;', 'if (hasSim || player) return false;', 'core'],
    ['recover: Sim present refuses', 'if (!stubOn || hasSim || player) return false;', 'if (!stubOn || player) return false;', 'core'],
    ['recover: household refused', 'if (!stubOn || hasSim || player) return false;', 'if (!stubOn || hasSim) return false;', 'core'],
    ['recover: far-held ignored', 'return homeClouded || farHeld;', 'return homeClouded;', 'core'],
    ['recover: clouded ignored', 'return homeClouded || farHeld;', 'return farHeld;', 'core'],
    ['homeforce: scope ignored', 'if (player) return kHfScope;', '', 'core'],
    ['homeforce: out home recloud', 'if (homeOut) return kHfOut;', '', 'core'],
    ['homeforce: retried forever', 'if (tried) return kHfTried;', '', 'core'],
    ['homeforce: no home', 'if (!hasHome) return kHfNoHome;', '', 'core'],
    ['household kept', 'if (player || !scopeKnown) return kKeep;', 'if (player) return kKeep;', 'core'],
    ['unknown scope = household', 'if (player || !scopeKnown) return kKeep;', 'if (!scopeKnown && player) return kKeep;', 'core'],
    ['seen walks off (no wait/destroy in view)', 'return seen ? kWalkOff : kDestroy;', 'return kDestroy;', 'core'],
    ['destination page-in', 'if (heading && clouded) return kPageIn;', '', 'core'],
    ['ceiling', 'if (walkFailed || elapsedMs >= kCeilingMs) return kDoneFade;', 'if (walkFailed) return kDoneFade;', 'core'],
    ['page-in holds lot', 'if (a == kKeep || a == kPageIn) return false;', 'if (a == kKeep) return false;', 'core'],
    ['far: scope first', 'if (!scopeOther) return kRefScope;', '', 'core'],
    ['reinstate: scope first', 'if (player) return kRsScope;', '', 'core'],
    ['reinstate: clouded home stays', 'if (homeClouded) return kRsClouded;', '', 'core'],
    ['reinstate: has-sim first', 'if (hasSim) return kRsHasSim;', '', 'core'],
    ['reinstate: away', 'if (away) return kRsAway;', '', 'core'],
    ['reinstate: dead', 'if (dead) return kRsDead;', '', 'core'],
    ['reinstate: odd', 'if (odd) return kRsOdd;', '', 'core'],
    ['reinstate: name bounds', 'r >= 0 && r < sRs.Length ? sRs[r]', 'r >= 0 ? sRs[r]', 'core'],
    ['arm: new game', 'return stubOn && !newGame && !awayWorld;', 'return stubOn && !awayWorld;', 'core'],
    ['arm: away world', 'return stubOn && !newGame && !awayWorld;', 'return stubOn && !newGame;', 'core'],
    ['arm: stub switch', 'return stubOn && !newGame && !awayWorld;', 'return !newGame && !awayWorld;', 'core'],
    ['retry: bounded', 'return tries < kRsMaxTries ? kRtRetry : kRtGiveUp;', 'return kRtRetry;', 'core'],
    ['retry: off by one', 'return tries < kRsMaxTries ? kRtRetry : kRtGiveUp;', 'return tries <= kRsMaxTries ? kRtRetry : kRtGiveUp;', 'core'],
    ['retry: made is done', 'if (made) return kRtDone;', '', 'core'],
    ['retry tail', 'next == kRtRetry ? " failed (retry next frame)"', 'next == kRtGiveUp ? " failed (retry next frame)"', 'core'],
    ['give-up tail', 'next == kRtGiveUp ? " failed (after retry)" : ""', 'next == kRtGiveUp ? "" : ""', 'core'],
    ['far: never both', 'if (stubOwns) return kRefBoth;', '', 'core'],
    ['far: seen goes to stub', 'if (seen) return kRefSeen;', '', 'core'],
    ['far: near goes to stub (1208n loop)', 'if (near) return kRefSeen;', '', 'core'],
    ['far: hold gap', 'return distCm > farCm + gapCm;', 'return distCm > farCm;', 'core'],
    ['far: hold boundary', 'return distCm > farCm + gapCm;', 'return distCm >= farCm + gapCm;', 'core'],
    ['far: take window', 'return simMin >= kTakeWindowMin ? kPendStub : kPendWait;', 'return kPendWait;', 'core'],
    ['S3: wake radius needs no-placeholder', 'return noPh && cloudRule ? cldCm : farCm;', 'return cloudRule ? cldCm : farCm;', 'core'],
    ['S3: wake radius needs switch', 'return noPh && cloudRule ? cldCm : farCm;', 'return noPh ? cldCm : farCm;', 'core'],
    ['S4: switch', 'return on && homeId != 0 && homeId != lotId;', 'return homeId != 0 && homeId != lotId;', 'core'],
    ['S4: homeless', 'return on && homeId != 0 && homeId != lotId;', 'return on && homeId != lotId;', 'core'],
    ['S4: same lot', 'return on && homeId != 0 && homeId != lotId;', 'return on && homeId != 0;', 'core'],
    ['npc lift: gate', 'return on && gateOpen && f != null', 'return on && f != null', 'core'],
    ['npc lift: switch', 'return on && gateOpen && f != null', 'return gateOpen && f != null', 'core'],
    ['npc lift: household known', 'f.HouseholdKnown == Y && ', '', 'core'],
    ['npc lift: household home', 'f.HouseholdHome == N', 'f.HouseholdHome != Y', 'core'],
    ['npc lift: household property', '&& f.HouseholdProperty == N', '', 'core'],
    ['npc lift: active lot', '&& f.ActiveLot == N', '', 'core'],
    ['npc lift: sims on', '&& f.SimsOn == N', '', 'core'],
    ['npc lift: sim refers', '&& f.SimRefers == N;', ';', 'core'],
    ['npc lift: residential', 'f.Residential == Y && ', '', 'core'],
    ['npc lift: occupied', 'f.Occupied == Y && ', '', 'core'],
    ['hold at load: home out', 'return homeOut && rsIfLoaded == kRsYes', 'return rsIfLoaded == kRsYes', 'core'],
    ['hold at load: reinstate answer', 'return homeOut && rsIfLoaded == kRsYes', 'return homeOut', 'core'],
    ['hold at load: switch', '&& on && gateOpen && ageCareerOk;', '&& gateOpen && ageCareerOk;', 'core'],
    ['hold at load: gate', '&& on && gateOpen && ageCareerOk;', '&& on && ageCareerOk;', 'core'],
    ['hold at load: age/career', '&& on && gateOpen && ageCareerOk;', '&& on && gateOpen;', 'core'],
    ['refusal release: a retry is final', 'return timedOut || !(answer.Contains("(retry)") || answer.Contains(" in flight"));', 'return true;', 'core'],
    ['refusal release: (retry) is final', '!(answer.Contains("(retry)") || answer.Contains(" in flight"))', '!answer.Contains(" in flight")', 'core'],
    ['refusal release: in flight is final', '!(answer.Contains("(retry)") || answer.Contains(" in flight"))', '!answer.Contains("(retry)")', 'core'],
    ['refusal release: an ended wait is no end', 'return timedOut || !(', 'return !(', 'core'],
    ['refusal release: a lot that is out', 'return loaded && UnloadDesimCore.FinalRefusal', 'return UnloadDesimCore.FinalRefusal', 'core'],
    ['refusal release: every lot', 'if (t.Value == lot) ids.Add', 'ids.Add', 'core'],
    ['refusal release: released again', '{ mLot.Remove(s); mFree[s] = true; }', '{ mFree[s] = true; }', 'core'],
    ['refusal release: no hold after it (wake loop)', 'if (ids.Count > 0) mAt[lot] = nowUs;', '', 'core'],
    ['refusal release: hold with nothing released', 'if (ids.Count > 0) mAt[lot] = nowUs;', 'mAt[lot] = nowUs;', 'core'],
    ['refusal release: wakes while the home is out', 'return noPh && !homeOut && mFree', 'return noPh && mFree', 'core'],
    ['refusal release: wakes again', '{ mLot.Remove(sim); mFree.Remove(sim); }', '{ mLot.Remove(sim); }', 'core'],
    ['refusal release: stale at once', 'return nowUs - t >= kStaleUs ? Free', 'return nowUs >= t ? Free', 'core'],
    ['refusal release: stale never', 'return nowUs - t >= kStaleUs ? Free(lot, nowUs) : 0;', 'return 0;', 'core'],
    ['refusal release: a newer take restarts the clock', 'if (!mSince.ContainsKey(lot)) mSince[lot] = nowUs;', 'mSince[lot] = nowUs;', 'core'],
    ['refusal release: out lot keeps its marks', 'foreach (ulong s in Of(lot)) mLot.Remove(s);', '', 'core'],
    ['refusal release: out lot keeps its clock', '                mSince.Remove(lot);\n                return 0;', '                return 0;', 'core'],
    ['refusal release: release keeps the clock', 'List<ulong> ids = Of(lot);\n            mSince.Remove(lot);', 'List<ulong> ids = Of(lot);', 'core'],
    ['refusal release: reset keeps the clock', 'mSince.Clear(); ', '', 'core'],
    ['home wake: only with the switch', '{ return noPh && on && homeId != 0 && !homeOut && wasOut; }', '{ return noPh && homeId != 0 && !homeOut && wasOut; }', 'core'],
    ['home wake: not while the home is out', '{ return noPh && on && homeId != 0 && !homeOut && wasOut; }', '{ return noPh && on && homeId != 0 && wasOut; }', 'core'],
    ['home wake: only after the home was out', '{ return noPh && on && homeId != 0 && !homeOut && wasOut; }', '{ return noPh && on && homeId != 0 && !homeOut; }', 'core'],
    ['visitor wake: only after the take lot is out', '{ return visitor && fromOut && !fromDropping; }', '{ return visitor && !fromDropping; }', 'core'],
    ['visitor wake: not while the take lot\'s drop runs (rerun13)', '{ return visitor && fromOut && !fromDropping; }', '{ return visitor && fromOut; }', 'core'],
    ['home: active household refused', '            if (active) return "active household";\n', '', 'core'],
    ['home: pick refusal kept', 'if (!pickOk) return pickWhy', 'if (false) return pickWhy', 'core'],
    ['home: keepers refused', 'if (keepers) return "a household', 'if (false) return "a household', 'core'],
    ['home: a released (held) home is picked (far-claims-tied rerun14)', '    if (held != null) return held;', '    ', 'core'],
    ['recover-return: stub switch dropped', 'return stubOn && returnOn && !player && !(overwatch && hasSim) && now < until;', 'return returnOn && !player && !(overwatch && hasSim) && now < until;', 'core'],
    ['recover-return: desim-return switch dropped', 'return stubOn && returnOn && !player && !(overwatch && hasSim) && now < until;', 'return stubOn && !player && !(overwatch && hasSim) && now < until;', 'core'],
    ['recover-return: household refused too', 'return stubOn && returnOn && !player && !(overwatch && hasSim) && now < until;', 'return stubOn && returnOn && !(overwatch && hasSim) && now < until;', 'core'],
    ['recover-return: deadline still refused', 'return stubOn && returnOn && !player && !(overwatch && hasSim) && now < until;', 'return stubOn && returnOn && !player && !(overwatch && hasSim) && now <= until;', 'core'],
    ['recover-return: never ends', 'return stubOn && returnOn && !player && !(overwatch && hasSim) && now < until;', 'return stubOn && returnOn && !player;', 'core'],
    ['lift gated by DesimClear', 'venue: page-in on destination\n                if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;', 'venue: page-in on destination\n                if (UnloadDesimCore.Lifts(rule[i])) continue;', 'cloud'],   // Decide; RecloudDecide has the same line
    ['re-cloud: lift gated by DesimClear', '{\n                if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;', '{\n                if (UnloadDesimCore.Lifts(rule[i])) continue;', 'cloud'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b, where], i) => {
    const ok = isKilled(n, () => run(where === 'core' ? once(core, a, b) : core, where === 'cloud' ? once(cloud, a, b) : cloud, `-m${i}`));
    if (ok) console.log(`killed mutation: ${n}`); else survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, cloud, '') || bad) process.exit(1);
console.log(`unloaddesim source shape ok (${shape.length} checks)`);
