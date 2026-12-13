using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveGuard.cs --check "node tools/selftest/saveguard/run.ts"
// mutant: ["guard off lists plain rows", "if (sSgOff ? def : ", "if ("]
// mutant: ["carried lot listed as out", "sCarry.ContainsKey(id), def", "false, def"]
// mutant: ["no retry", "while (CloudedCore.SaveRetry(left,", "while (false && CloudedCore.SaveRetry(left,"]
// mutant: ["retry keeps the old count", "left = SgRetryLeft(); tries++;", "tries++;"]
// mutant: ["one way to page in only", "sRcLots.ContainsKey(id) && tries % 2 == 0", "sRcLots.ContainsKey(id)"]
// mutant: ["retried lot not noted for re-cloud", "paged.Add(id);", ""]
// mutant: ["a loss in play is not judged", "if ((k.Flags & CloudedCore.kFlagRefill)", "if (!sSaveBarrier || (k.Flags & CloudedCore.kFlagRefill)"]
// mutant: ["a loss in a save counts as one in play", "if (sSaveBarrier) return;", ""]
// mutant: ["a loss in play is not counted", "PatchCounters()[9335]++;", ""]
// mutant: ["a throwing short line makes the lot loaded", "catch (Exception x) { SgThrew(k.Id, \"short page-in line\", x); }", "catch (Exception) { return rc; }"]
// mutant: ["unreadable ids count as loaded", "catch (Exception y) { SgThrew(k.Id, \"page-in ids\", y); }", "catch (Exception) { return rc; }"]
// mutant: ["a throwing repaired line stops the page-in end", "catch (Exception x) { SgThrew(k.Id, \"repaired line\", x); }", "finally { }"]
// mutant: ["a check that threw is never judged", "SgThrew(k.Id, \"check\", x); SgJudge(k, null, null, 0);", "SgThrew(k.Id, \"check\", x);"]
// mutant: ["a check that threw leaves graves empty", "SgJudge(k, null, null, 0); CiLotIn(k.Id, k.Rc); }", "SgJudge(k, null, null, 0); }"]
// mutant: ["partial load not kept out", "sSgPartial[k.Id] = 1;", ""]
// mutant: ["a short page-in counts as in", "int verdict = sSgOff ? rc : CloudedSaveGuardCore.kRcShort;", "int verdict = rc;"]
// mutant: ["every -21 is short", "if (!SgPageShort(e, null, 0)) return rc;", "SgPageShort(e, null, 0);"]
// mutant: ["an equal count is whole", "if (!(rc == 0 || rc == -21) || !sRcLots", "if (rc != -21 || !sRcLots"]
// mutant: ["an unreadable short lot counts as in", "&& !SgValid(o))) return rc;", "&& false)) return rc;"]
// mutant: ["an unreadable whole lot is short", "&& !SgValid(o))) return rc;", "&& true)) return rc;"]
// mutant: ["a refused page-in is judged", "if (!(rc == 0 || rc == -21) || !sRcLots", "if (!sRcLots"]
// mutant: ["a short page-in without a line", "ShortcutLog(l); DiagLine(l);   // FAIL page-in short", "// FAIL page-in short"]
// mutant: ["a short page-in is not counted", "PatchCounters()[9336]++;", ""]
// mutant: ["a repair is not told", "PatchCounters()[9337]++; ShortcutLog(r);", ""]
// mutant: ["a lot given up on is not told", "PatchCounters()[9338]++; ShortcutLog(g);", ""]
// mutant: ["retries without a ceiling", "if (n == CloudedSaveGuardCore.kShortLoads) sCbBackoff", "if (false) sCbBackoff"]
// mutant: ["loads are not counted", "sSgPartial[k.Id] = ++n;", "sSgPartial[k.Id] = n;"]
// mutant: ["no wait between retries", "sSgPartial.ContainsKey(id) && !sSaveBarrier && CbBackedOff(id)", "false"]
// mutant: ["a save waits for the retry time", " && !sSaveBarrier && CbBackedOff(id)", " && CbBackedOff(id)"]
// mutant: ["every lot waits for its retry time", "sSgPartial.ContainsKey(id) && !sSaveBarrier && CbBackedOff(id)", "!sSaveBarrier && CbBackedOff(id)"]
// mutant: ["the page's own objects are placeholders", "return sRcLots.TryGetValue(lot, out r) && r.Census.Exists(", "return sRcLots.TryGetValue(lot, out r) && !r.Census.Exists("]
// mutant: ["partial load has no entry", "SgJudge(k, null, null, 0);   // an entry", "// an entry"]
// mutant: ["guard off still blocks a partial lot", "if (sSgOff || !CloudedSaveGuardCore.Partial", "if (!CloudedSaveGuardCore.Partial"]
// mutant: ["partial lots kept over a world quit", "sSgPartial.Clear(); ", ""]
// mutant: ["a half loaded lot is waited for without the native skip", "SgOut().FindAll(id => !SgHold(id)).Count", "SgOut().Count"]
// mutant: ["a half loaded lot is never tried again", "&& CloudedIc.Reserve(15, 0, 0) != 1", ""]
// mutant: ["every lot waits without the native skip", "return sSgPartial.ContainsKey(id) && CloudedIc", "return CloudedIc"]
// mutant: ["the mark outlives a whole load", "if (sSgPartial.Remove(k.Id))", "if (sSgPartial.ContainsKey(k.Id))"]
// mutant: ["the half load's entry outlives a whole load", "sSgShort.RemoveAll(e => e.Id == k.Id); sSgAsked.Remove(k.Id);", "sSgAsked.Remove(k.Id);"]
// mutant: ["the half load's question outlives a whole load", "sSgShort.RemoveAll(e => e.Id == k.Id); sSgAsked.Remove(k.Id);", "sSgShort.RemoveAll(e => e.Id == k.Id);"]
// mutant: ["every retry is a new loss", "SgLoadedAgain(k, n); return;", "SgLoadedAgain(k, n);"]
// mutant: ["the lot's own half counts as spawns", "return sSgPartial.ContainsKey(id) ? new List<GameObject>() : sp;", "return sp;"]
// mutant: ["no lot has spawns", "return sSgPartial.ContainsKey(id) ? new List<GameObject>() : sp;", "return new List<GameObject>();"]
// mutant: ["a deferred lot is not loaded beside content", "if (left > 0 && (travel || sSgMove)) left = SgLastTry(paged);", ""]
// mutant: ["a normal save loads beside everything", "if (left > 0 && (travel || sSgMove))", "if (left > 0)"]
// mutant: ["a town move has no last try", "if (left > 0 && (travel || sSgMove))", "if (left > 0 && travel)"]
// mutant: ["a lot with a page gets the last try", "if (!CslDeferred(id) || sCbHhBorn", "if (sCbHhBorn"]
// mutant: ["a household-born lot gets the last try", " || sCbHhBorn.ContainsKey(id) || ", " || "]
// mutant: ["a lot without a Lot object gets the last try", " || LotManager.GetLot(id) == null || SgHold(id)", " || SgHold(id)"]
// mutant: ["a half loaded lot is loaded twice by the last try", " || SgHold(id)) continue;", ") continue;"]
// mutant: ["the rule stays on after the last try", "finally { sSgLastTry = 0; }", "finally { }"]
// mutant: ["the rule is not on in the last try", "sSgLastTry = id;", ""]
// mutant: ["the reason is not kept", "sSgRc[k.Id] = rc;", ""]
// mutant: ["the last save's reason is shown", "sSgRc.Clear(); ", ""]
// mutant: ["town move has the short retry", "travel || sSgMove, unchecked", "travel, unchecked"]
// mutant: ["short lot refuses the town move", "Refuses(bad, ignored, hh,", "Refuses(bad, travel, hh,"]
// mutant: ["a background save uses up the question", "kind != CloudedSaveGuardCore.kBackground && ", ""]
// mutant: ["beside noted in play", "if (!sSaveBarrier || sSgOff) return;", "if (sSgOff) return;"]
// mutant: ["old beside note used", " sSgBeside.Remove(k.Id);", ""]
// mutant: ["a save's beside note used in play", "if (sSaveBarrier && sSgBeside", "if (sSgBeside"]
// mutant: ["beside note of the last save used", "sSgBeside.Clear();", ""]
// mutant: ["beside loss not judged", "return bad || e.BesideLost.Count > 0;", "return bad;"]
// mutant: ["page loss hidden by the beside check", "return bad || e.BesideLost.Count > 0;", "return e.BesideLost.Count > 0;"]
// mutant: ["what left later is a beside loss", "ids, SgValid), e.BesideLost);", "ids, SgValid), null);"]
// mutant: ["doubled objects not logged", "out e.Beside)) SgDoubled(e);", "out e.Beside)) { }"]
// mutant: ["kind not read from the stack", "return CloudedSaveGuardCore.Kind(f);", "return CloudedSaveGuardCore.kGame;"]
// mutant: ["refill row judged", "if ((k.Flags & CloudedCore.kFlagRefill) != 0)", "if (false)"]
// mutant: ["refill row is silent", "try { SgNotJudged(k, st != null", "if (false) try { SgNotJudged(k, st != null"]
// mutant: ["refill: CbFinish's count not used", "st != null ? st.Count : CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), \"refill\"", "CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), \"refill\""]
// mutant: ["guard off names rows", "if (sSgOff) return;   // harness only", ""]
// mutant: ["an extra object hides a loss", "if (n != e.K.N || st.Census != e.K.C)", "if (st.Census != e.K.C)"]
// mutant: ["another class hides a loss", "if (n != e.K.N || st.Census != e.K.C)", "if (n != e.K.N)"]
// mutant: ["a whole lot is named", "if (n != e.K.N || st.Census != e.K.C)", "if (true)"]
// mutant: ["deferred row named as born", "e.K.Defer ? \"deferred\" : \"born\"", "\"born\""]
// mutant: ["pending check not judged", "foreach (CbCheck k in sCbChecks) if", "foreach (CbCheck k in new List<CbCheck>()) if"]
// mutant: ["unreadable lot is written", "catch (Exception x) { bad = true;", "catch (Exception x) { bad = false;"]
// mutant: ["household lot refused", "bool hh = CarryExempt(LotManager.GetLot(e.Id));", "bool hh = false;"]
// mutant: ["travel refused", "Refuses(bad, ignored, hh,", "Refuses(bad, false, hh,"]
// mutant: ["last lot decides alone", "refuse |= r;", "refuse = r;"]
// mutant: ["healed lot stays refused", "if (!bad) { sSgShort.RemoveAt(i); sSgAsked.Remove(e.Id); continue; }", "if (!bad) { }"]
// mutant: ["guard off still refuses", "if (sSgOff) return false;", ""]
// mutant: ["mark of another source used", "CloudedCore.ClassCensus(cls) == k.C", "true"]
// mutant: ["mark never used", "CloudedCore.ClassCensus(cls) == k.C", "false"]
// mutant: ["saved census of a re-cloud row not used", "if (sSgSaved != null && sSgSaved.TryGetValue(k.Id, out src)) return src;", ""]
// mutant: ["later loss refuses", "StillLost(lost, e.Lost)", "StillLost(lost, null)"]
// mutant: ["merged trees lost", "List<ulong> gone = CbTreeMergedIds(e.Id, want, ids, new List<ulong>());", "List<ulong> gone = new List<ulong>();"]
// mutant: ["station pieces lost", "gone.AddRange(drop);", ""]
// mutant: ["refused station rule used", "CbStationsNow(e.Id, want, ids, drop) != null", "CbStationsNow(e.Id, want, ids, drop) != drop"]
// mutant: ["boat objects hide or count", "if (sail != null) { src", "if (false) { src"]
// mutant: ["kept set piece not counted", "n += Math.Max(0, SgKeptPieces(e.Id) - paired);", ""]
// mutant: ["paired set piece counted twice", "SgKeptPieces(e.Id) - paired", "SgKeptPieces(e.Id)"]
// mutant: ["waiting check without the pass delta", "CwtPassAdjust(e.Id, st, true);", ""]
// mutant: ["the guard's look takes the pass delta", "CwtPassAdjust(e.Id, st, true);", "CwtPassAdjust(e.Id, st, false);"]
// mutant: ["waiting check without the merged trees", "CbPageInTreeMerged(e.Id, st);", ""]
// mutant: ["waiting check without what a Sim took", "CbLeftDuringWait(e.Id, st);", ""]
// mutant: ["CbFinish's state adjusted twice", "if (st == null)", "if (true)"]
// mutant: ["retry does not refresh the save gate", "SbAlive();   // the retry", "// the retry"]
// mutant: ["every save is the first", "if (!sCarryRedo) sSgSave++;", ""]
// mutant: ["the redo counts as the next save", "if (!sCarryRedo) sSgSave++;", "sSgSave++;"]
// mutant: ["asked in this save counts as asked", "asked < sSgSave", "asked <= sSgSave"]
// mutant: ["a refusal is not remembered", "&& !sSgAsked.ContainsKey(e.Id)) sSgAsked[e.Id] = sSgSave;", "&& false) { }"]
// mutant: ["a lot that was only logged counts as asked", "if (r && kind !=", "if (kind !="]
// mutant: ["the setting is not read", "hh, before, Instantiator.kCloudedSaveRefuseShort", "hh, before, false"]
// mutant: ["a later save is silent", "PatchCounters()[9333]++;", "if (before) continue; PatchCounters()[9333]++;"]
// mutant: ["healed lot still counts as asked", "sSgShort.RemoveAt(i); sSgAsked.Remove(e.Id); continue;", "sSgShort.RemoveAt(i); continue;"]
// mutant: ["healthy page-in drops an unasked loss", "if (!sSgAsked.ContainsKey(id) || ", "if ("]
// mutant: ["healthy page-in keeps an asked loss", "SgHealthy(k.Id); return;", "return;"]
// mutant: ["cleared lot still counts as asked", "sSgAsked.Remove(id);", ""]
// mutant: ["old entry beside the new one", "sSgShort.RemoveAll(o => o.Id == k.Id);", ""]
// mutant: ["short lots kept over a world quit", "sSgShort.Clear(); ", ""]
// mutant: ["asked lots kept over a world quit", "sSgAsked.Clear(); ", ""]
// mutant: ["no setting line", "ShortcutLog(s); DiagLine(s);", ""]
// mutant: ["no load line", "if (ScOn()) return;", "return;"]
// mutant: ["load line always", "if (ScOn()) return;", ""]
namespace Ts3Fixes
{
    // Save guard (docs/handoff/save-empty-lot-1212.md): always on with clouding, no player switch. A normal save is refused as long as a
    // lot is out (its content exists only as our page). A short lot (its page-in lost objects) refuses the first save only; later saves
    // write it, log it and count it, unless kCloudedSaveRefuseShort (test builds). Rules: CloudedSaveGuardCore.
    public static partial class Fixes
    {
        static bool sSgOff, sSgFailIn;   // harness only (saveguard-off / -fail), cleared by saveguard-on; every save logs them
        static int sSgT0;
        // Source = census lines of the page-in's source, null = only the object count N is known; Lost = what was lost at the first look
        // Beside = what stood on the lot before its page loaded beside it (a page-in of this save), BesideLost as Lost
        sealed class SgEntry { public CbCheck K; public ulong Id; public List<string> Source, Lost, Beside, BesideLost; public string What; }
        static readonly List<SgEntry> sSgShort = new List<SgEntry>();   // stays over saves, until the lot is whole again or the world quits
        static Dictionary<ulong, List<string>> sSgSaved;   // sRcSaved as it was before this save

        static readonly Dictionary<ulong, int> sSgAsked = new Dictionary<ulong, int>();   // short lot -> the save that was first refused for it
        static int sSgSave;   // number of this save; the second write of a failed save keeps it

        static readonly Dictionary<ulong, int> sSgPartial = new Dictionary<ulong, int>();   // half loaded (lot -> loads so far): out until a later try loads the rest, or the world quits
        static readonly Dictionary<ulong, int> sSgRc = new Dictionary<ulong, int>();   // this save: lot -> result of its last refused page-in
        static readonly Dictionary<ulong, List<string>> sSgBeside = new Dictionary<ulong, List<string>>();
        static bool sSgMove;   // the running save is the town move's (CloudedSaveGuardCore.Ignored)

        static void SgShortReset() { sSgShort.Clear(); sSgAsked.Clear(); sSgPartial.Clear(); }

        static string SgSaveKind()
        {
            List<string> f = new List<string>();
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(1, false);
                for (int i = 0; i < st.FrameCount; i++)
                {
                    System.Reflection.MethodBase m = st.GetFrame(i).GetMethod();
                    if (m != null && m.DeclaringType != null) f.Add(m.DeclaringType.FullName + "." + m.Name);
                }
            }
            catch (Exception x) { ShortcutLog("save-guard: caller threw " + x.GetType().Name); }   // the frames read so far decide, else a normal save
            return CloudedSaveGuardCore.Kind(f);
        }

        // CbPageIn, right after native's result
        static void SgPageInEnd(CbCheck k, int rc)
        {
            if (rc == 0 || rc == -21)
            {   // the rest of a half loaded lot is in: this page-in gets its own verdict
                int was;
                if (sSgPartial.TryGetValue(k.Id, out was) && sRcLots.ContainsKey(k.Id)) try
                {
                    string r = CloudedSaveGuardCore.RepairedLine(k.Id, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), k.N, was + 1);
                    PatchCounters()[9337]++; ShortcutLog(r); DiagLine(r);
                }
                catch (Exception x) { SgThrew(k.Id, "repaired line", x); }
                if (sSgPartial.Remove(k.Id)) { sSgShort.RemoveAll(e => e.Id == k.Id); sSgAsked.Remove(k.Id); ShortcutLog("save-guard: lot=0x" + k.Id.ToString("X16") + " the rest of its page is in rc=" + rc); }
                return;
            }
            sSgRc[k.Id] = rc; sSgBeside.Remove(k.Id);
            if (sSgOff || !CloudedSaveGuardCore.Partial(rc, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)))) return;
            int n;
            if (sSgPartial.TryGetValue(k.Id, out n)) { SgLoadedAgain(k, n); return; }   // tried again, still in part: named and counted already
            sSgPartial[k.Id] = 1;
            string l = "save-guard: ERROR lot=0x" + k.Id.ToString("X16") + " loaded only in part rc=" + rc + ": its page is kept, " + (SgHold(k.Id) ? "no second load, saves are refused until the world is loaded again" : "the rest is tried again, saves are refused until it is in");
            ShortcutLog(l); DiagLine(l);
            SgJudge(k, null, null, 0);   // an entry, so the write names what is missing
        }

        // counts the loads, a save's too; after the last one CbPageIn's backoff never ends and only a save loads this lot again
        static void SgLoadedAgain(CbCheck k, int n)
        {
            if (n >= CloudedSaveGuardCore.kShortLoads) return;
            sSgPartial[k.Id] = ++n;
            if (n < CloudedSaveGuardCore.kShortLoads) return;
            string g = CloudedSaveGuardCore.GaveUpLine(k.Id, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), k.N, n);
            PatchCounters()[9338]++; ShortcutLog(g); DiagLine(g);
        }

        // CbPageIn's backoff for a failed page-in (us from now); a lot given up on is asked by a save only
        static void SgBackoff(ulong id)
        {
            int n; sSgPartial.TryGetValue(id, out n);
            if (n == CloudedSaveGuardCore.kShortLoads) sCbBackoff[id] = long.MaxValue;
        }

        // the retry of a half loaded lot waits for its backoff whoever asks, except a save
        static bool SgWait(ulong id) { return sSgPartial.ContainsKey(id) && !sSaveBarrier && CbBackedOff(id); }

        // CbClearEnsure: an object of the lot's own page is no placeholder, also when EnsureLotObjects makes such a class
        static bool SgOnPage(ulong lot, ulong obj)
        {
            RcLot r; ulong id;
            return sRcLots.TryGetValue(lot, out r) && r.Census.Exists(s => CloudedSaveGuardCore.Id(s, out id) && id == obj);
        }

        // CbPageIn, right after the native load and before anything reads the lot as loaded: a re-clouded lot against the census of its
        // page (SgPageShort, the rule of RcFinish). Not lost: effects (their lines carry no object id, their owners make them again),
        // objects alive elsewhere (kept, taken by a Sim), replaced ones, boat objects, trees and stations EA merged.
        // native's count cannot tell: 35 of 47 with 12 effects is whole, and an object beside the page hides a lost one. kRcShort keeps the row and its page (ClRowEnds).
        static int SgLoaded(CbCheck k, int rc, bool sliced)
        {
            RcLot r;
            if (!(rc == 0 || rc == -21) || !sRcLots.TryGetValue(k.Id, out r)) return rc;
            SgEntry e = new SgEntry(); e.K = k; e.Id = k.Id; e.Source = r.Census;
            try { if (!SgPageShort(e, null, 0)) return rc; }
            catch (Exception x)
            {   // the page's ids decide then (a tree or station EA merged reads as lost: the page stays, nothing is lost)
                SgThrew(k.Id, "page-in check", x);
                e.What = "unreadable";
                try { ulong o; if (!r.Census.Exists(s => CloudedSaveGuardCore.Id(s, out o) && !SgValid(o))) return rc; }
                catch (Exception y) { SgThrew(k.Id, "page-in ids", y); }   // not even the ids: short
            }
            int verdict = sSgOff ? rc : CloudedSaveGuardCore.kRcShort;   // before the line: a throw there never changes it
            try { SgShortLog(k, e, rc, sliced); }
            catch (Exception x) { SgThrew(k.Id, "short page-in line", x); }
            return verdict;
        }

        static void SgShortLog(CbCheck k, SgEntry e, int rc, bool sliced)
        {
            PatchCounters()[9336]++;
            int n; sSgPartial.TryGetValue(k.Id, out n);
            string before; sRcDropEnd.TryGetValue(k.Id, out before);
            if (n < CloudedSaveGuardCore.kShortLoads)   // a save's retries after the last one only count
            {
                string l = CloudedSaveGuardCore.ShortLine(k.Id, CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), k.N, e.What, rc, before, RcSinceFlushUs(k.Id), k.Why, sliced, n + 1);
                ShortcutLog(l); DiagLine(l);   // FAIL page-in short
            }
        }

        // CbFinish threw and its check is off the list: judged here, else no save would ever ask about the lot
        static void SgFinishThrew(CbCheck k, Exception x) { SgThrew(k.Id, "check", x); SgJudge(k, null, null, 0); CiLotIn(k.Id, k.Rc); }   // the dead Sims its page-out released go back all the same

        // a caught throw of a page-in or drop, in both logs; the log itself never throws into the result
        static void SgThrew(ulong id, string what, Exception x)
        {
            try { string l = "save-guard: ERROR lot=0x" + id.ToString("X16") + " " + what + " threw " + x.GetType().Name + ": " + x.Message; ShortcutLog(l); DiagLine(l); }
            catch (Exception) { }
        }

        // CbClearEnsure, right before the page loads beside objects. In play the spawns come and go by themselves: in a save only
        static void SgBesideNote(ulong id)
        {
            if (!sSaveBarrier || sSgOff) return;
            try { List<string> b = RcCensus(id, null); if (b.Count > 0) sSgBeside[id] = b; }
            catch (Exception x) { ShortcutLog("save-guard: beside lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static string SgOutReason(ulong id)
        {
            int rc; sSgRc.TryGetValue(id, out rc);
            return CloudedSaveGuardCore.Reason(LotManager.GetLot(id) != null, sCbHhBorn.ContainsKey(id), sSgPartial.ContainsKey(id), CslDeferred(id), rc);
        }

        // a second load of a half loaded lot doubles what is in, unless native skips the objects that stand there (ClBesideSkip)
        static bool SgHold(ulong id) { return sSgPartial.ContainsKey(id) && CloudedIc.Reserve(15, 0, 0) != 1; }

        // what stands on a half loaded lot is its own page's content: no kept spawn, so the check counts it.
        // shortcut: a spawn placed there after the half load counts too and can hide one lost object; a born row has the census ids against that
        static List<GameObject> SgSpawns(ulong id, List<GameObject> sp) { return sSgPartial.ContainsKey(id) ? new List<GameObject>() : sp; }

        static int SgRetryLeft() { return SgOut().FindAll(id => !SgHold(id)).Count; }

        static void SgBegin()
        {
            sSgT0 = 0; sSgRc.Clear(); sSgBeside.Clear();
            if (!sCarryRedo) sSgSave++;
            if (sSgOff || sSgFailIn) { string l = "save-guard: TEST MODE" + (sSgOff ? " guard off" : "") + (sSgFailIn ? " page-ins refused" : ""); ShortcutLog(l); DiagLine(l); }
        }

        // at every world load: the setting, and loud: without save-complete a born or re-clouded lot is never paged in for the save
        static void SgLoadLine()
        {
            if (!ShortcutOn("cloudedborn")) return;
            string s = "save-guard: kCloudedSaveRefuseShort=" + (Instantiator.kCloudedSaveRefuseShort ? "1 (short lot: every save refused)" : "0 (short lot: refused once, then written)");
            ShortcutLog(s); DiagLine(s);
            if (ScOn()) return;
            string l = "save-guard: ERROR kCloudedSaveComplete is OFF: lots that are clouded at a save are not paged in, the save is not complete without this mod. Set it to True.";
            ShortcutLog(l); DiagLine(l);
        }

        // the lots EA would write without their objects (saveguard-off: deferred ones only, the rule before 1212)
        static List<ulong> SgOut()
        {
            List<ulong> r = new List<ulong>();
            if (!CslNative()) return r;
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                ulong id = CloudedIc.Id(i);
                bool def = CslDeferred(id);
                if (sSgOff ? def : CloudedSaveGuardCore.Out(sCarry.ContainsKey(id), def, CloudedIc.PagedState(Lo(id), Hi(id)), ScOn())) r.Add(id);
            }
            return r;
        }

        // pages in every lot still out until none is left or the ceiling. The flush wait (RecloudCore.kFlushSettleUs) is waited out here,
        // with frames (Sleep(0)): the game finishes a drop's destroys between frames. Returns the lots paged in. A half loaded lot is waited for only with the native skip (SgHold).
        static int SgRetry(bool travel, List<ulong> paged)
        {
            int n0 = SgRetryLeft(), left = n0, tries = 0;
            if (n0 == 0) return 0;
            if (sSgT0 == 0) sSgT0 = System.Environment.TickCount | 1;
            while (CloudedCore.SaveRetry(left, travel || sSgMove, unchecked(System.Environment.TickCount - sSgT0)))
            {
                SbAlive();   // the retry can take 30 s, the gate must not look left
                long w0 = CbNowUs();
                while (CbNowUs() - w0 < 50000) { try { Simulator.Sleep(0); } catch (Exception) { } }   // not in a task: wall time only
                foreach (ulong id in SgOut())
                {
                    try
                    {
                        if (sRcLots.ContainsKey(id) && tries % 2 == 0) RcSavePageInLot(id);   // with its keep census
                        else CbPageIn(id, "savecomplete");   // last-try rules (CbClearEnsure)
                        if (CbIndex(id) < 0 && ScOn() && !paged.Contains(id)) paged.Add(id);
                    }
                    catch (Exception x) { ShortcutLog("save-guard: retry lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                }
                left = SgRetryLeft(); tries++;
            }
            if (left > 0 && (travel || sSgMove)) left = SgLastTry(paged);
            if (tries > 0) ShortcutLog("cloudedsaveload: save retry tries=" + tries + " left=" + left + " ms=" + unchecked(System.Environment.TickCount - sSgT0));
            return Math.Max(0, n0 - left);
        }

        static ulong sSgLastTry;   // the lot in its last try (CbClearEnsure: loads beside whatever stands there)

        // A travel or town-move save is never refused, and a deferred lot's content is only in the save file it replaces: loaded beside what
        // stands on the lot, a doubled spawn is better than a lost lot. Never a household-born lot, never one without a Lot object.
        static int SgLastTry(List<ulong> paged)
        {
            foreach (ulong id in SgOut())
            {
                if (!CslDeferred(id) || sCbHhBorn.ContainsKey(id) || LotManager.GetLot(id) == null || SgHold(id)) continue;
                try
                {
                    sSgLastTry = id;
                    CbPageIn(id, "savecomplete");
                    bool inNow = CbIndex(id) < 0;
                    if (inNow && ScOn() && !paged.Contains(id)) paged.Add(id);
                    ShortcutLog("save-guard: last try beside lot=0x" + id.ToString("X16") + " in=" + (inNow ? 1 : 0));
                }
                catch (Exception x) { ShortcutLog("save-guard: last try lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                finally { sSgLastTry = 0; }
            }
            return SgRetryLeft();
        }

        // a page-in is finished, in a save or in play (the next save asks): its lot against its source, once. recloud = the lot's census at its re-cloud, null = a born or
        // deferred row with the check's state st. Never throws into the page-in: an unreadable lot is looked at again right before the write.
        static void SgJudge(CbCheck k, List<string> recloud, CbLotState st, int paired)
        {
            if (sSgOff) return;   // harness only
            if ((k.Flags & CloudedCore.kFlagRefill) != 0)
            {   // the old count is stale: named, never judged
                try { SgNotJudged(k, st != null ? st.Count : CloudedIc.LotCount(Lo(k.Id), Hi(k.Id)), "refill"); }
                catch (Exception x) { ShortcutLog("save-guard: refill lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }
                return;
            }
            SgEntry e = new SgEntry();
            e.K = k; e.Id = k.Id; e.What = "unreadable";
            try
            {
                e.Source = recloud ?? SgSource(k);
                if (sSaveBarrier && sSgBeside.TryGetValue(k.Id, out e.Beside)) SgDoubled(e);
                if (!SgIsShort(e, st, paired)) { SgHealthy(k.Id); return; }
                sSgShort.RemoveAll(o => o.Id == k.Id);   // the newest verdict; an unreadable lot is none, its entry comes beside the old one
            }
            catch (Exception x) { ShortcutLog("save-guard: judge lot=0x" + k.Id.ToString("X16") + " threw " + x.GetType().Name); }
            sSgShort.Add(e);
            if (sSaveBarrier) return;
            PatchCounters()[9335]++;
            string l = "save-guard: lot=0x" + k.Id.ToString("X16") + " " + e.What + " kind=play (the next save asks)";
            ShortcutLog(l); DiagLine(l);
        }

        // Nothing can say by id whether this first load is whole. Healthy lots print it too (scripts make objects the source does not count), so
        // queue.ts counts it (REPORT) and never fails on it; the prefix is not "save-guard: lot=", which healthy jobs forbid
        static void SgNotJudged(CbCheck k, int found, string row)
        { DiagLine("save-guard: not judged by id lot=0x" + k.Id.ToString("X16") + " found=" + found + " stored=" + k.N + " row=" + row); }

        // a lot that is whole against its newest source. That source may already have the loss in it (lost in play, then re-clouded)
        static void SgHealthy(ulong id)
        {
            if (!sSgAsked.ContainsKey(id) || sSgShort.RemoveAll(e => e.Id == id) == 0) return;   // a loss nobody was asked about stays
            sSgAsked.Remove(id);
            string l = "save-guard: lot=0x" + id.ToString("X16") + " paged in whole, its earlier loss was asked and is dropped";
            ShortcutLog(l); DiagLine(l);
        }

        static List<string> SgSource(CbCheck k)
        {
            List<string> src, cls; List<ulong> ids; RcLot r;
            if (sRcLots.TryGetValue(k.Id, out r)) return r.Census;
            if (sSgSaved != null && sSgSaved.TryGetValue(k.Id, out src)) return src;   // a re-cloud row of the save, reloaded
            // the world mark is this row's source only when the census is the row's (a save-load deferred lot has its own)
            if (!sCbMarkIds.TryGetValue(k.Id, out ids) || !sCbMarkClasses.TryGetValue(k.Id, out cls) || ids.Count != cls.Count || !(CloudedCore.ClassCensus(cls) == k.C)) return null;
            src = new List<string>();
            for (int i = 0; i < ids.Count; i++) src.Add(RecloudCore.CensusLine(ids[i], cls[i]));
            return src;
        }

        // doubled, not lost: the save goes on. The ids are reserved while a lot is out; native logs a clash as "identity collisions="
        static void SgDoubled(SgEntry e)
        {
            if (e.Source == null) return;
            List<string> d = CloudedSaveGuardCore.Doubled(e.Source, e.Beside, RcCensus(e.Id, null));
            if (d.Count == 0) return;
            string l = "save-guard: lot=0x" + e.Id.ToString("X16") + " doubled=" + d.Count + " beside=" + e.Beside.Count + " first " + string.Join(",", d.GetRange(0, Math.Min(8, d.Count)).ToArray());
            ShortcutLog(l); DiagLine(l);
        }

        static bool SgIsShort(SgEntry e, CbLotState st, int paired)
        {
            bool bad = SgPageShort(e, st, paired);
            if (e.Beside == null) return bad;
            List<ulong> ids = new List<ulong>();
            RcCensus(e.Id, ids);
            e.BesideLost = CloudedSaveGuardCore.StillLost(CloudedSaveGuardCore.BesideLost(e.Beside, e.Source, ids, SgValid), e.BesideLost);
            if (e.BesideLost.Count > 0) e.What += " beside-lost=" + e.BesideLost.Count + " first " + e.BesideLost[0];
            return bad || e.BesideLost.Count > 0;
        }

        static bool SgPageShort(SgEntry e, CbLotState st, int paired)
        {
            if (e.Source == null)
            {   // shortcut: a count hides a loss behind an extra object; the ids of a deferred lot exist only in native (g_clDefIdV, no icall)
                if (st == null)
                {   // the same corrections as CbFinish, in its order; CbSettleKept is left out, it moves objects
                    st = CbStateMk(LotManager.GetLot(e.Id), e.Id, null, null, CbCarryLedger(e.Id));
                    CwtPassAdjust(e.Id, st, true);
                    CbPageInTreeMerged(e.Id, st);
                    CbLeftDuringWait(e.Id, st);
                }
                int n = st.Count;
                n += Math.Max(0, SgKeptPieces(e.Id) - paired);
                e.What = "objects=" + n + " source=" + e.K.N;
                if (CloudedSaveGuardCore.Lower(n, e.K.N)) return true;
                if (n != e.K.N || st.Census != e.K.C) SgNotJudged(e.K, n, e.K.Defer ? "deferred" : "born");   // the same classes as often: nothing is lost
                return false;
            }
            List<ulong> ids = new List<ulong>();
            List<string> src = e.Source, live = RcCensus(e.Id, ids);
            Dictionary<ulong, bool> sail = HsSkip(e.Id);   // kept and visiting boat objects are out of every compare
            if (sail != null) { src = RecloudCore.WithoutIds(src, sail); live = RecloudCore.WithoutIds(live, sail); }
            List<string> lost = CloudedSaveGuardCore.Lost(src, ids, live, new List<ulong>(), SgValid);
            if (lost.Count > 0)
            {   // what EA itself removed: merged trees, reassembled stations
                List<ulong> want = new List<ulong>(), drop = new List<ulong>();
                ulong id;
                foreach (string s in src) if (CloudedSaveGuardCore.Id(s, out id)) want.Add(id);
                List<ulong> gone = CbTreeMergedIds(e.Id, want, ids, new List<ulong>());
                if (CbStationsNow(e.Id, want, ids, drop) != null) gone.AddRange(drop);
                lost = CloudedSaveGuardCore.Lost(src, ids, live, gone, SgValid);
            }
            e.Lost = lost = CloudedSaveGuardCore.StillLost(lost, e.Lost);
            e.What = "lost=" + lost.Count + " source=" + src.Count + " first " + string.Join(",", lost.GetRange(0, Math.Min(8, lost.Count)).ToArray());
            return lost.Count > 0;
        }

        static bool SgValid(ulong id) { return Sims3.SimIFace.Objects.IsValid(new ObjectGuid(id)); }

        // script-made MovieSetPieces kept on the lot are not in the state's count, the source counted the piece they replaced
        static int SgKeptPieces(ulong id)
        {
            List<ObjectGuid> keep;
            int n = 0;
            if (sCbKept.TryGetValue(id, out keep))
                foreach (ObjectGuid o in keep) { GameObject g = GameObject.GetObject<GameObject>(o); if (g != null && !g.HasBeenDestroyed && g.GetType().FullName == CloudedCore.kMovieSetPiece) n++; }
            return n;
        }

        // right before EA's write: every lot found short, in this save or an earlier one, unless it is whole again by now. No page-in attempt
        // here: a short lot is in, its page is used up (a lot that is out gets its attempts in SgRetry). An unreadable lot counts as short.
        static bool SgRefuse(bool travel, string kind)
        {
            if (sSgOff) return false;
            bool ignored = CloudedSaveGuardCore.Written(travel, kind);
            foreach (CbCheck k in sCbChecks) if (!sSgShort.Exists(e => e.K == k)) SgJudge(k, null, null, 0);   // paged in, check still waiting
            bool refuse = false;
            for (int i = sSgShort.Count - 1; i >= 0; i--)
            {
                SgEntry e = sSgShort[i];
                bool bad;
                try { bad = SgIsShort(e, null, 0); }
                catch (Exception x) { bad = true; e.What = "unreadable (" + x.GetType().Name + ")"; }
                if (!bad) { sSgShort.RemoveAt(i); sSgAsked.Remove(e.Id); continue; }
                bool hh = CarryExempt(LotManager.GetLot(e.Id));
                int asked;
                bool before = sSgAsked.TryGetValue(e.Id, out asked) && asked < sSgSave;
                bool r = CloudedSaveGuardCore.Refuses(bad, ignored, hh, before, Instantiator.kCloudedSaveRefuseShort);
                // EA ignores a background save's result: refused, but the player was not asked yet
                if (r && kind != CloudedSaveGuardCore.kBackground && !sSgAsked.ContainsKey(e.Id)) sSgAsked[e.Id] = sSgSave;
                refuse |= r;
                PatchCounters()[9333]++;
                string l = "save-guard: lot=0x" + e.Id.ToString("X16") + " " + e.What + " kind=" + kind
                    + (ignored ? " (travel or town move: not refused)" : hh ? " (household or unknown scope: not refused)" : r ? " (save refused: EA keeps the old file)" : " (refused before: written as it is)");
                ShortcutLog(l); DiagLine(l);
            }
            return refuse;
        }

        static string SgOp(string op)
        {
            if (op == "saveguard-off") sSgOff = true;
            else if (op == "saveguard-fail") sSgFailIn = true;
            else if (op == "saveguard-on") sSgOff = sSgFailIn = false;
            else return "save-guard: unknown op " + op;
            string r = "save-guard: off=" + (sSgOff ? 1 : 0) + " fail=" + (sSgFailIn ? 1 : 0);
            DiagLine(r);
            return r;
        }
    }
}
