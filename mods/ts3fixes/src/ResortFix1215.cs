using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2067, two EA resort bugs. Switches default on (EA bugs: the owner's household too, twins "...hh"). Rules in ResortFix1215Core.cs.
    //  resortbankruptclose  ResortManager.DoUpdate (daily, private) writes the field mClosed = true in the no-tower branch and in the
    //                       bankruptcy branch; the Closed setter (front desk toggle) also clears mCheckedInSims, evicts the VIP rooms and
    //                       sends the non-workers home. Hook on DoUpdate (chained after DoorGen's): note mClosed before, and when EA flipped it
    //                       false -> true call EA's own public setter Closed = true (it sets the field again and does the cleanup).
    //  resortcheckinwarn    ResortManager.UpdateCheckins (hourly, private): one shared bool shouldDoOneDayWarning, written by
    //                       HasCheckinExpired only for some entries, so the test inside the loop and the one after it read another entry's
    //                       value; SimDescription.Find(key) is dereferenced unchecked. Replacement: EA's body with a flag per entry and a
    //                       null check (an entry whose SimDescription is gone is dropped like an expired one, minus the Sim part).
    // The private nested CheckinInformation is reached by reflection (its methods are not swapped). Counters below, read by ResortFix1215Check.
    public static partial class Fixes
    {
        static FieldInfo sRsrClosed, sRsrCheckins, sRsrOwnerLot;
        static Type sRsrCiType;
        static MethodInfo sRsrExpired, sRsrWarnTns;
        static PropertyInfo sRsrGroup;
        static int sRsrLogFrom = -1, sRsrLogTo = -1;
        // Counters (block 24400-24439): resortbankruptclose 24400 would (EA closed the resort with the runtime switch off, or the
        // household's resort with ...hh off: no cleanup) / 24401 fixed (setter cleanup run, NPC-owned resort) / 24402 fixed household /
        // 24403 errors; resortcheckinwarn 24404 would (EA's shared flag would warn another entry or throw, switch off) / 24405 fixed
        // (the per-entry body changed EA's outcome) / 24406 fixed household / 24407 errors; 24408 daily runs, 24409 hourly runs,
        // 24410 warnings sent, 24411 entries with a gone SimDescription dropped.
        const int kRsrBcWould = 24400, kRsrBcFixed = 24401, kRsrBcFixedHh = 24402, kRsrBcErr = 24403;
        const int kRsrCwWould = 24404, kRsrCwFixed = 24405, kRsrCwFixedHh = 24406, kRsrCwErr = 24407;
        const int kRsrDaily = 24408, kRsrHourly = 24409, kRsrWarned = 24410, kRsrDropped = 24411;

        static void ApplyResortFix1215()
        {
            sRsrLogFrom = AppliedLog().Count;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sRsrClosed = typeof(ResortManager).GetField("mClosed", all);
            sRsrCheckins = typeof(ResortManager).GetField("mCheckedInSims", all);
            sRsrOwnerLot = typeof(ResortManager).GetField("mOwnerLot", all);
            sRsrCiType = typeof(ResortManager).GetNestedType("CheckinInformation", BindingFlags.NonPublic | BindingFlags.Public);
            sRsrWarnTns = typeof(ResortManager).GetMethod("TryDoWarningTNS", all);
            if (sRsrCiType != null)
            {
                sRsrExpired = sRsrCiType.GetMethod("HasCheckinExpired", all);
                sRsrGroup = sRsrCiType.GetProperty("SimsInGroup", all);
            }
            if (sRsrClosed == null || sRsrOwnerLot == null) AppliedLog().Add("resortbankruptclose: ResortManager.mClosed / mOwnerLot not found, not patched");
            else Patch(typeof(ResortManager), "DoUpdate", Type.EmptyTypes, typeof(Rsr15Hook), "UpdateHook", "UpdateOrig");
            if (sRsrCheckins == null || sRsrOwnerLot == null || sRsrExpired == null || sRsrGroup == null || sRsrWarnTns == null) AppliedLog().Add("resortcheckinwarn: ResortManager check-in members not found, not patched");
            else Patch(typeof(ResortManager), "UpdateCheckins", Type.EmptyTypes, typeof(Rsr15Hook), "CheckHook", "CheckOrig");
            sRsrLogTo = AppliedLog().Count;
        }

        // the household twin: off = only a resort the active household does not own is covered
        static bool Rsr15On(ResortManager m, bool sw, bool swHh)
        {
            if (!sw) return false;
            if (swHh) return true;
            Lot lot = sRsrOwnerLot == null ? null : sRsrOwnerLot.GetValue(m) as Lot;
            Household a = Household.ActiveHousehold;
            return lot == null || a == null || a.RealEstateManager == null || a.RealEstateManager.FindProperty(lot) == null;
        }

        public class Rsr15Hook
        {
            public void UpdateHook()
            {
                ResortManager m = (ResortManager)(object)this;
                int[] c = PatchCounters();
                bool before = true;
                try
                {
                    c[kRsrDaily]++;
                    before = (bool)sRsrClosed.GetValue(m); // read-only, same on and off (would count)
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsrBcErr]++; before = true; }
                UpdateOrig();
                try
                {
                    if (!ResortFix1215Core.NeedsCloseCleanup(true, before, (bool)sRsrClosed.GetValue(m))) return;
                    if (!Rsr15On(m, ShortcutOn("resortbankruptclose"), ShortcutOn("resortbankruptclosehh"))) { c[kRsrBcWould]++; return; }
                    c[Rsr15On(m, true, false) ? kRsrBcFixed : kRsrBcFixedHh]++;
                    m.Closed = true;  // EA's own setter: field again, then check-ins / VIP rooms / guests / venue level
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsrBcErr]++; }
            }
            public void UpdateOrig() { } // receives ResortManager.DoUpdate's body (DoorGen's hook on it, then EA's)

            public void CheckHook()
            {
                ResortManager m = (ResortManager)(object)this;
                int[] c = PatchCounters();
                bool done = false;
                try
                {
                    c[kRsrHourly]++;
                    // Rsr15Scan only reads (HasCheckinExpired reads the clock), hourly per resort: it runs the same way with the switch off.
                    Rsr15Scan s = Rsr15DoScan(m);
                    if (s != null)
                    {
                        bool bug = ResortFix1215Core.WarnIndex(false, s.assigned, s.flag, s.canWarn, s.gone) != s.warn;
                        if (!Rsr15On(m, ShortcutOn("resortcheckinwarn"), ShortcutOn("resortcheckinwarnhh"))) { if (bug) c[kRsrCwWould]++; }
                        else
                        {
                            if (bug) c[Rsr15On(m, true, false) ? kRsrCwFixed : kRsrCwFixedHh]++;
                            done = Rsr15Checkins(m, s);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsrCwErr]++; }
                if (!done) CheckOrig();
            }
            public void CheckOrig() { } // receives ResortManager.UpdateCheckins's original body
        }

        class Rsr15Scan
        {
            public IDictionary d;
            public ulong[] keys;
            public object[] infos;
            public bool[] assigned, flag, canWarn, gone, drop;
            public Sim[] sims;
            public int warn;  // the per-entry warning index (WarnIndex on)
        }

        // Phase 1 of EA's UpdateCheckins, read only: per entry HasCheckinExpired's out value and whether it wrote it at all (called
        // with false and with true: the same out value both times = written), the Sim, a gone SimDescription. null = no check-ins.
        static Rsr15Scan Rsr15DoScan(ResortManager m)
        {
            IDictionary d = sRsrCheckins.GetValue(m) as IDictionary;
            if (d == null) return null;
            int n = d.Count;
            Rsr15Scan s = new Rsr15Scan();
            s.d = d; s.keys = new ulong[n]; s.infos = new object[n]; s.sims = new Sim[n];
            s.assigned = new bool[n]; s.flag = new bool[n]; s.canWarn = new bool[n]; s.gone = new bool[n]; s.drop = new bool[n];
            int k = 0;
            foreach (DictionaryEntry e in d)
            {
                s.keys[k] = (ulong)e.Key;
                s.infos[k] = e.Value;
                object[] a0 = new object[] { false }, a1 = new object[] { true };
                bool expired = (bool)sRsrExpired.Invoke(e.Value, a0);
                sRsrExpired.Invoke(e.Value, a1);
                s.flag[k] = (bool)a0[0];
                s.assigned[k] = (bool)a0[0] == (bool)a1[0];
                SimDescription desc = SimDescription.Find(s.keys[k]);
                s.gone[k] = desc == null;
                s.drop[k] = expired || s.gone[k];
                Sim sim = desc == null ? null : desc.CreatedSim;
                s.canWarn[k] = sim != null && sim.IsSelectable;
                s.sims[k] = sim;
                k++;
            }
            s.warn = ResortFix1215Core.WarnIndex(true, s.assigned, s.flag, s.canWarn, s.gone);
            return s;
        }

        // EA's UpdateCheckins with a flag per entry and null checks, on a scan from Rsr15DoScan. Returns true when this replaced EA's body.
        static bool Rsr15Checkins(ResortManager m, Rsr15Scan s)
        {
            int[] c = PatchCounters();
            IDictionary d = s.d;
            int n = s.keys.Length, w = s.warn;
            ulong[] keys = s.keys;
            object[] infos = s.infos;
            bool[] gone = s.gone, drop = s.drop;
            Sim[] sims = s.sims;
            // phase 2: EA's effects
            try
            {
                if (w >= 0)
                {
                    c[kRsrWarned]++;
                    sRsrWarnTns.Invoke(m, new object[] { sims[w], sRsrGroup.GetValue(infos[w], null) as List<ulong> });
                }
                Lot lot = sRsrOwnerLot.GetValue(m) as Lot;
                for (int i = 0; i < n; i++)
                {
                    if (!drop[i]) continue;
                    ulong item = keys[i];
                    d.Remove(item);
                    ResortManager.VIPRoomData room = m.FindVIPRoomDataBySimId(item);
                    if (room != null && room.GroupId != 0) m.EvictVIP(room.GroupId);
                    if (gone[i]) { c[kRsrDropped]++; continue; }
                    Sim cs = sims[i];
                    if (cs != null)
                    {
                        if (cs.IsSelectable) cs.ShowTNSIfSelectable(TNSNames.NoLongerCheckedInResort, null, cs, cs, lot.Name);
                        else if (cs.LotCurrent == lot) Sim.MakeSimGoHome(cs, true);
                        ActiveTopic.RemoveTopicFromSim(cs, "VIP Topic");
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRsrCwErr]++; }
            return true;
        }

        static string Rsr15Missed()
        {
            if (sRsrLogFrom < 0 || sRsrLogTo < sRsrLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sRsrLogFrom; i < sRsrLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (2 on a full install), refused ones, the counters.
        // 'result-close' / 'result-warn': one line "<sw> result (switch on|off): would N=, fixed N=, fixed hh N=, errors N="
        //   (also to ts3native.log for the queue's logRequire); 'result' writes both.
        public static string ResortFix1215Check(string op)
        {
            int[] c = PatchCounters();
            string close = Rsr15Line(c, "resortbankruptclose", kRsrBcWould), warn = Rsr15Line(c, "resortcheckinwarn", kRsrCwWould);
            if (op == "result-close" || op == "result") DiagLine(close);
            if (op == "result-warn" || op == "result") DiagLine(warn);
            if (op == "result-close") return close;
            if (op == "result-warn") return warn;
            if (op == "result") return close + "\n" + warn;
            if (op != "status") return "resortfix1215 <status|result|result-close|result-warn>";
            return "resortfix1215: status hooks=" + EpSwapCount(typeof(Rsr15Hook)) + "/2 missed=" + Rsr15Missed()
                + " dailyruns=" + c[kRsrDaily] + " closecleanups=" + (c[kRsrBcFixed] + c[kRsrBcFixedHh]) + " hourlyruns=" + c[kRsrHourly]
                + " warned=" + c[kRsrWarned] + " goneDropped=" + c[kRsrDropped] + " errors=" + (c[kRsrBcErr] + c[kRsrCwErr])
                + " switches=" + (ShortcutOn("resortbankruptclose") ? "1" : "0") + (ShortcutOn("resortcheckinwarn") ? "1" : "0");
        }

        // slots from: would, fixed, fixed hh, errors
        static string Rsr15Line(int[] c, string sw, int from)
        {
            return sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + from + "=" + c[from] + ", fixed " + (from + 1) + "="
                + c[from + 1] + ", fixed hh " + (from + 2) + "=" + c[from + 2] + ", errors " + (from + 3) + "=" + c[from + 3];
        }
    }
}
