using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // NRaas ErrorTrap together with clouding (kCloudedErrorTrap, on, acts only while clouding is live; docs/370 sec. 229).
    // One sim-minute after a load ErrorTrap deletes objects that no reported holder keeps. A holder on a lot that is out was never
    // reported, so while lots are out, or came in since the load, nothing is deleted: not from its delete lists
    // (ErrorTrap.ProcessToBeDeleted), and DereferenceManager.Perform answers "a holder keeps it" for live objects, Sim
    // descriptions and event listeners. Everything else it repairs or reports goes on. Every object is kept, so household,
    // selected and unknown-scope Sims' objects need no exemption of their own.
    // Our page-in reads report to its lists as before, but never change a list its scan is walking ("Collection was modified").
    // ErrorTrap missing or without the members used here: no guard, one line. The version number is only logged.
    public static partial class Fixes
    {
        const int kEtcLines = 200;
        static bool sEtcTried, sEtcOutAtLoad, sEtcRead, sEtcScanDone;   // sEtcScanDone: from the end of the load scan to the world quit
        static string sEtcOff = "not tried";   // null = guarded
        static FieldInfo sEtcRaw, sEtcWindow, sEtcList, sEtcSilent;
        static object sEtcHeld;   // ErrorTrap's lists while one of our reads runs
        static object sEtcFresh;  // what a sliced read reported so far, merged when the read is complete
        static int sEtcLines, sEtcVersion = -1;
        static readonly Dictionary<object, bool> sEtcSeen = new Dictionary<object, bool>();   // kept in this load's scan, each once

        static bool EtcOn() { return sEtcOff == null && Instantiator.kCloudedErrorTrap && CbLive(); }

        static void EtcInstall()
        {
            if (sEtcTried) return;
            sEtcTried = true;
            try
            {
                ApplyEtDerefDiag();   // its hook on DereferenceManager.Perform asks EtcKeep
                Assembly et = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "NRaasErrorTrap") { et = a; break; }
                const BindingFlags b = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                Type t = et == null ? null : et.GetType("NRaas.ErrorTrap"), look = et == null ? null : et.GetType("NRaas.ErrorTrapSpace.ObjectLookup"), vs = et == null ? null : et.GetType("NRaas.VersionStamp");
                FieldInfo v = vs == null ? null : vs.GetField("sVersion", b);
                if (v != null && v.FieldType == typeof(int)) sEtcVersion = (int)v.GetValue(null);
                Type[] args = { typeof(List<GameObject>), typeof(bool) };
                if (t != null && look != null)
                {
                    sEtcList = t.GetField("sToBeDeleted", b); sEtcSilent = t.GetField("sSilentToBeDeleted", b);
                    sEtcRaw = look.GetField("sRawList", b); sEtcWindow = look.GetField("sDisposedEvent", b);
                }
                MethodInfo del = t == null ? null : t.GetMethod("ProcessToBeDeleted", b, null, args, null);
                bool shape = del != null && del.ReturnType == typeof(void) && sEtcWindow != null && sEtcWindow.FieldType == typeof(EventListener) && EpSwapCount(typeof(EtdHook)) > 0
                    && sEtcList != null && sEtcList.FieldType == args[0] && sEtcSilent != null && sEtcSilent.FieldType == args[0]
                    && sEtcRaw != null && !sEtcRaw.IsInitOnly && ErrorTrapCloudCore.ListsOk(sEtcRaw.FieldType);
                sEtcOff = ErrorTrapCloudCore.Refuse(et != null, sEtcVersion, shape);
                if (sEtcOff != null) return;
                Patch(t, "ProcessToBeDeleted", args, typeof(EtcDeleteHook), "ProcessHook", "ProcessOrig");
                if (EpSwapCount(typeof(EtcDeleteHook)) == 0) sEtcOff = "version " + sEtcVersion + ", delete step not hooked";
            }
            catch (Exception x) { sEtcOff = "install threw " + x.GetType().Name; }
        }

        // lots: born lots out at this load (-1 = unknown, counts as out)
        static void EtcWorldLoaded(int lots)
        {
            EtcInstall();
            sEtcOutAtLoad = lots != 0; sEtcLines = 0; sEtcFresh = null; sEtcSeen.Clear();
            sEtcRead = sEtcScanDone; sEtcScanDone = false;   // still set = the quit was missed, so this load's own references may be gone: keep everything
            DiagLine("errortrapcloud: " + (sEtcOff != null ? "ErrorTrap " + sEtcOff + ", nothing guarded"
                : "ErrorTrap found version=" + sEtcVersion + (sEtcVersion == ErrorTrapCloudCore.kKnownVersion ? "" : " (not the version read, same members)") + " guard=" + (EtcOn() ? "on" : "off") + " (delete lists, reference clearing, load scan lists) lots-out=" + lots));
        }

        // A paged-in object's load check can queue it after the scan; ErrorTrap keeps its queue over a world change and would
        // destroy by that object's id in the next world
        static void EtcWorldQuit()
        {
            sEtcScanDone = false; sEtcFresh = null; sEtcSeen.Clear();
            try
            {
                if (!EtcOn()) return;
                foreach (FieldInfo f in new FieldInfo[] { sEtcList, sEtcSilent })
                {
                    List<GameObject> l = (List<GameObject>)f.GetValue(null);
                    if (l == null || l.Count == 0) continue;
                    DiagLine("errortrapcloud: world quit, " + l.Count + " queued deletes dropped");
                    l.Clear();
                }
            }
            catch (Exception x) { DiagLine("errortrapcloud: world quit threw " + x.GetType().Name); }
        }

        static string EtcVeto()
        {
            bool on = EtcOn();
            bool outNow = on && (CbCount() != 0 || sRcLots.Count > 0 || sRcSlice != null || sSpiLoading.Count > 0 || sSpiFlight != 0);
            return ErrorTrapCloudCore.Veto(on, outNow, sEtcOutAtLoad, sEtcRead);
        }

        static void EtcKept(object obj, string why)
        {
            if (sEtcSeen.ContainsKey(obj)) return;
            sEtcSeen.Add(obj, true);
            bool test = sEtcTestId != 0 && obj is GameObject && ((GameObject)obj).ObjectId.Value == sEtcTestId;
            if (test) sEtcTestKept = true;
            if (++sEtcLines > kEtcLines && !test) return;   // the test object's line is written past the cap
            string id = "", lot = "none";
            try
            {
                GameObject g = obj as GameObject; SimDescription d = obj as SimDescription;
                if (g != null) { id = " id=0x" + g.ObjectId.Value.ToString("X"); if (g.LotCurrent != null) lot = "0x" + g.LotCurrent.LotId.ToString("X16"); }
                else if (d != null) id = " id=0x" + d.SimDescriptionId.ToString("X");
            }
            catch (Exception) { lot = "unreadable"; }
            DiagLine("errortrapcloud: kept " + obj.GetType().FullName + id + " lot=" + lot + " reason=" + why + (test ? " test=1" : "") + (sEtcLines == kEtcLines ? " (last line of this load)" : ""));
        }

        // One line per load: shows whether what stays grows from save to save
        static void EtcSummary(string why)
        {
            if (!EtcOn()) return;
            int sims = 0, listeners = 0;
            foreach (object o in sEtcSeen.Keys) { if (o is SimDescription) sims++; else if (o is EventListener) listeners++; }
            DiagLine(ErrorTrapCloudCore.Summary(sEtcSeen.Count, sims, listeners, why));
            sEtcSeen.Clear();
        }

        // EtdHook, before ErrorTrap's own Perform changes anything (perform) or after it found no holder that objects
        internal static bool EtcKeep(object obj, bool log)
        {
            if (!(obj is GameObject) && !(obj is SimDescription) && !(obj is EventListener)) return false;
            string why = EtcVeto();
            if (why == null) return false;
            GameObject g = obj as GameObject;
            bool dead = g != null && g.HasBeenDestroyed, ours = false;
            ulong id = dead ? g.ObjectId.Value : 0;   // 0 when its script proxy was taken away (ScriptProxy): it cannot be told apart, so it counts as ours
            if (dead) foreach (RcLot r in sRcLots.Values) if (r.Dropped != null && r.Dropped.Count > 0 && (id == 0 || r.Dropped.Contains(id))) { ours = true; break; }
            if (!ErrorTrapCloudCore.Keep(why, dead, ours)) return false;
            if (log) EtcKept(obj, why);
            return true;
        }

        static void EtcKeepAll(List<GameObject> list, string why)   // not in the hook: its frame can sleep, no enumerator there
        {
            foreach (GameObject o in list) if (o != null) EtcKept(o, why);
            list.Clear();
        }

        // Test only (repro clouded-errortrap-sv): armed by the harness through CloudedBornCheck, one shot, in memory only. ErrorTrap's
        // silent delete list then gets one plain loaded object, so the veto above has something to keep (or, broken, to lose).
        static bool sEtcTestArm, sEtcTestScan, sEtcTestKept;
        static ulong sEtcTestId, sEtcTestLot;
        static int sEtcTestLots = -1;
        static string sEtcTestVeto = "none";

        static void EtcTestAdd(List<GameObject> list)
        {
            sEtcTestArm = false;
            sEtcTestScan = true;
            try
            {
                // counted here, not asked of EtcVeto: a veto that misses lots that are out must lose the object and FAIL
                sEtcTestLots = Math.Max(CbCount(), 0) + sRcLots.Count;
                if (sEtcTestLots == 0) { DiagLine("errortrapcloud: test armed, no lot out"); return; }
                GameObject g = EtcTestPick();
                if (g == null) { DiagLine("errortrapcloud: test armed, no plain object"); return; }
                sEtcTestId = g.ObjectId.Value; sEtcTestLot = g.LotCurrent.LotId;
                sEtcTestVeto = EtcVeto() ?? "none";
                sEtcSeen.Remove(g);   // kept once already (reference clearing): its line is wanted again
                list.Add(g);
                DiagLine("errortrapcloud: test fired id=0x" + sEtcTestId.ToString("X") + " type=" + g.GetType().FullName + " lot=0x" + sEtcTestLot.ToString("X16") + " veto=" + sEtcTestVeto);
            }
            catch (Exception x) { DiagLine("errortrapcloud: test op failed " + x.GetType().Name); }
        }

        // furniture or decor on a community lot, else an NPC home, else the world lot; never a household's or an unknown owner's
        static GameObject EtcTestPick()
        {
            bool known;
            Household ah = CbScopeHousehold(out known);
            if (!known || ah == null) return null;
            GameObject best = null; int rank = 3;
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                try
                {
                    if (g == null || g is Sim || g.HasBeenDestroyed || g.Parent != null || g.InUse) continue;
                    if (g.ItemComp != null && g.ItemComp.InventoryParent != null) continue;
                    string t = g.GetType().FullName;
                    if (t.IndexOf(".Seating.") < 0 && t.IndexOf(".Tables.") < 0 && t.IndexOf(".Lighting.") < 0 && t.IndexOf(".Decorations.") < 0) continue;
                    Lot lot = g.LotCurrent, owner = g.GetOwnerLot();   // a throw = unknown scope: skipped
                    if (lot == null || lot == LotManager.ActiveLot || lot.Household == ah || HhDeedHolds(ah, lot.LotId)) continue;  // a bought community lot shows no Household
                    if (owner != null && owner != lot && HhDeedHolds(ah, owner.LotId)) continue;
                    if (owner != null && owner.Household != null && (owner != lot || owner.Household == ah)) continue;
                    int r = lot.IsWorldLot ? 2 : lot.Household == null ? 0 : 1;
                    if (r < rank && !CbInUse(g, true)) { best = g; rank = r; }
                }
                catch (Exception) { }
            }
            return best;
        }

        static string EtcTestOp(string op)
        {
            if (op == "etctest-arm")
            {
                sEtcTestScan = false; sEtcTestId = 0; sEtcTestLot = 0; sEtcTestLots = -1; sEtcTestVeto = "none"; sEtcTestKept = false;
                sEtcTestArm = true;
            }
            bool et = false;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "NRaasErrorTrap") { et = true; break; }
            GameObject g = null;
            if (sEtcTestId != 0)
            {
                if (CslDeferred(sEtcTestLot)) { CbPageIn(sEtcTestLot, "harness etctest"); return "etctest: pending"; }
                g = RcObj(sEtcTestId);
            }
            return "etctest: armed=" + (sEtcTestArm ? 1 : 0) + " et=" + (et ? 1 : 0) + " guard=" + (sEtcOff == null ? "on" : "off") + " scan=" + (sEtcTestScan ? 1 : 0)
                + " lots=" + sEtcTestLots + " fired=" + (sEtcTestId != 0 ? 1 : 0) + " veto=" + sEtcTestVeto + " kept=" + (sEtcTestKept ? 1 : 0) + " alive=" + (g != null ? 1 : 0)
                + " samelot=" + (g != null && g.LotCurrent != null && g.LotCurrent.LotId == sEtcTestLot ? 1 : 0)
                + " id=0x" + sEtcTestId.ToString("X") + " lot=0x" + sEtcTestLot.ToString("X16");
        }

        public class EtcDeleteHook
        {
            public static void ProcessHook(List<GameObject> list, bool log)
            {
                if (sEtcWindow.GetValue(null) != null) sEtcScanDone = true;   // null = the world was quit during the scan
                if (!log && sEtcTestArm) EtcTestAdd(list);
                string why = EtcVeto();
                if (why == null) ProcessOrig(list, log);
                else EtcKeepAll(list, why);
                if (!log) EtcSummary(why);   // ErrorTrap empties its silent list last
            }
            public static void ProcessOrig(List<GameObject> list, bool log) { }   // receives ErrorTrap.ProcessToBeDeleted's body
        }

        // around one synchronous read of saved objects: ErrorTrap collects into empty lists, EtcReadEnd adds them to its own
        // when the read is complete. From the world load to the end of its scan (sDisposedEvent is set exactly then). After the scan
        // nothing reads the lists until the world quit clears them, and they would hold every paged-in object alive: thrown away.
        // True = pass it to EtcReadEnd
        static bool EtcReadBegin()
        {
            try
            {
                if (sEtcHeld != null || !EtcOn()) return false;
                sEtcRead = true;
                bool scan = sEtcWindow.GetValue(null) != null;
                if (!scan && !sEtcScanDone) return false;
                object was = sEtcRaw.GetValue(null);
                if (was == null) return false;
                if (sEtcFresh == null || !scan) sEtcFresh = Activator.CreateInstance(sEtcRaw.FieldType);
                sEtcRaw.SetValue(null, sEtcFresh);
                sEtcHeld = was;
                return true;
            }
            catch (Exception x) { DiagLine("errortrapcloud: read threw " + x.GetType().Name + ", its lists stay"); return false; }
        }
        static void EtcReadEnd(bool begun, bool complete)
        {
            if (!begun) return;
            object was = sEtcHeld; sEtcHeld = null;
            try
            {
                sEtcRaw.SetValue(null, was);
                bool scan = sEtcWindow.GetValue(null) != null;
                if (scan && !complete) return;
                object fresh = sEtcFresh; sEtcFresh = null;
                if (scan) ErrorTrapCloudCore.Merge((IDictionary)was, (IDictionary)fresh);
            }
            catch (Exception x) { DiagLine("errortrapcloud: merge threw " + x.GetType().Name); }   // holders lost: sEtcRead keeps every object of this load
        }
    }
}
