using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;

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
    // The private nested CheckinInformation is reached by reflection (its methods are not swapped). Numbers are statics read by ResortFix1215Check.
    public static partial class Fixes
    {
        static FieldInfo sRsrClosed, sRsrCheckins, sRsrOwnerLot;
        static Type sRsrCiType;
        static MethodInfo sRsrExpired, sRsrWarnTns;
        static PropertyInfo sRsrGroup;
        static int sRsrLogFrom = -1, sRsrLogTo = -1, sRsrCleaned, sRsrCloseRuns, sRsrCheckRuns, sRsrWarned, sRsrDropped, sRsrErrors;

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
                bool on = false;
                bool before = false;
                try
                {
                    sRsrCloseRuns++;
                    on = Rsr15On(m, ShortcutOn("resortbankruptclose"), ShortcutOn("resortbankruptclosehh"));
                    if (on) before = (bool)sRsrClosed.GetValue(m);
                }
                catch (Exception) { sRsrErrors++; on = false; }
                UpdateOrig();
                if (!on) return;
                try
                {
                    if (ResortFix1215Core.NeedsCloseCleanup(true, before, (bool)sRsrClosed.GetValue(m)))
                    {
                        sRsrCleaned++;
                        m.Closed = true;  // EA's own setter: field again, then check-ins / VIP rooms / guests / venue level
                    }
                }
                catch (Exception) { sRsrErrors++; }
            }
            public void UpdateOrig() { } // receives ResortManager.DoUpdate's body (DoorGen's hook on it, then EA's)

            public void CheckHook()
            {
                ResortManager m = (ResortManager)(object)this;
                bool done = false;
                try
                {
                    sRsrCheckRuns++;
                    if (Rsr15On(m, ShortcutOn("resortcheckinwarn"), ShortcutOn("resortcheckinwarnhh"))) done = Rsr15Checkins(m);
                }
                catch (Exception) { sRsrErrors++; }
                if (!done) CheckOrig();
            }
            public void CheckOrig() { } // receives ResortManager.UpdateCheckins's original body
        }

        // EA's UpdateCheckins with a flag per entry and null checks. Phase 1 reads only; if it throws EA's body runs instead.
        // Returns true when this replaced EA's body.
        static bool Rsr15Checkins(ResortManager m)
        {
            IDictionary d = sRsrCheckins.GetValue(m) as IDictionary;
            if (d == null) return false;
            int n = d.Count;
            ulong[] keys = new ulong[n];
            object[] infos = new object[n];
            bool[] assigned = new bool[n], flag = new bool[n], canWarn = new bool[n], gone = new bool[n], drop = new bool[n];
            Sim[] sims = new Sim[n];
            int k = 0;
            foreach (DictionaryEntry e in d)
            {
                keys[k] = (ulong)e.Key;
                infos[k] = e.Value;
                object[] args = new object[] { false };
                bool expired = (bool)sRsrExpired.Invoke(e.Value, args);
                flag[k] = (bool)args[0];
                assigned[k] = true;  // a fresh false per entry: what EA's shared bool should hold for it
                SimDescription desc = SimDescription.Find(keys[k]);
                gone[k] = desc == null;
                drop[k] = expired || gone[k];
                Sim s = desc == null ? null : desc.CreatedSim;
                canWarn[k] = s != null && s.IsSelectable;
                sims[k] = s;
                k++;
            }
            int w = ResortFix1215Core.WarnIndex(true, assigned, flag, canWarn, gone);
            // phase 2: EA's effects
            try
            {
                if (w >= 0)
                {
                    sRsrWarned++;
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
                    if (gone[i]) { sRsrDropped++; continue; }
                    Sim cs = sims[i];
                    if (cs != null)
                    {
                        if (cs.IsSelectable) cs.ShowTNSIfSelectable(TNSNames.NoLongerCheckedInResort, null, cs, cs, lot.Name);
                        else if (cs.LotCurrent == lot) Sim.MakeSimGoHome(cs, true);
                        ActiveTopic.RemoveTopicFromSim(cs, "VIP Topic");
                    }
                }
            }
            catch (Exception) { sRsrErrors++; }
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

        // 'status': swaps in place (2 on a full install), refused ones, how often each fix acted
        public static string ResortFix1215Check(string op)
        {
            if (op != "status") return "resortfix1215 <status>";
            return "resortfix1215: status hooks=" + EpSwapCount(typeof(Rsr15Hook)) + "/2 missed=" + Rsr15Missed()
                + " dailyruns=" + sRsrCloseRuns + " closecleanups=" + sRsrCleaned + " hourlyruns=" + sRsrCheckRuns + " warned=" + sRsrWarned
                + " goneDropped=" + sRsrDropped + " errors=" + sRsrErrors
                + " switches=" + (ShortcutOn("resortbankruptclose") ? "1" : "0") + (ShortcutOn("resortcheckinwarn") ? "1" : "0");
        }
    }
}
