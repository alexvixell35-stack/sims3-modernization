using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishtravellist (tuning kWishTravelList, ON by default, restores EA intent; docs/2900).
    //
    // [verified, decompiled ActiveDreamExport / ActiveDreamNode / DnPExportData] A trip (vacation, university, future, the return
    // home, a passport visit) carries each active and sleeping wish node across in DnPExportData. ActiveDreamExport's ctor stores
    // the node's DataListNew (the "which ones already counted" list of the "N different ..." wishes) in mDataList, ExportContent
    // writes it and ImportContent reads it back, but the field has no accessor and ActiveDreamNode.SetupFromExport copies only
    // TimeActive, RepeatTimer, InternalCount and the promise slot. So after every trip InternalCount survives while the list is
    // empty: the same bar, meal, venue or Sim counts again ("Have a drink at 3 different bars"), and a two-part wish ("Eat ice
    // cream and spaghetti", DataListCount >= 2) loses its first half. 20 feedback functions use the list.
    // Fix: after EA's SetupFromExport, the export's own list entries (EA's DataListEntry objects, read from the export, compared
    // with EA's DataListEntry.Equals) that the node does not hold yet are appended to DataListNew. Nothing else changes: no save
    // data is added (EA already writes and reads the list), all Sims.
    // Not done: the "Object" node subject's object id, which NodeSubject.ImportContent reads into a discard. Object ids are
    // world-local (an id from the vacation world names nothing, or another object, at home), so keeping it is not provably right.
    //
    // Counters: [30400] nodes whose list was restored, [30401] entries restored, [30402] would (a non-empty exported list dropped
    // with the runtime switch off), [30403] errors. Check: WishTravelListCheck (below).
    public static partial class Fixes
    {
        const int kWtlFixed = 30400, kWtlEntries = 30401, kWtlWould = 30402, kWtlErrors = 30403;
        static readonly FieldInfo sWtlList = typeof(ActiveDreamExport).GetField("mDataList", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyWishTravelList()
        {
            if (!ShortcutOn("wishtravellist")) return;
            if (sWtlList == null) { AppliedLog().Add("wishtravellist: ActiveDreamExport.mDataList not found, not patched"); return; }
            Patch(typeof(ActiveDreamNode), "SetupFromExport", new Type[] { typeof(DreamExport) }, typeof(WtlHook), "SetupHook", "SetupOrig");
        }

        // The export's list as EA stored it (null when unreadable).
        internal static List<ActiveDreamNode.DataListEntry> WtlExported(ActiveDreamExport x)
        {
            return x == null || sWtlList == null ? null : sWtlList.GetValue(x) as List<ActiveDreamNode.DataListEntry>;
        }

        // Pure (also used by the check): the exported entries the node does not hold yet, in export order, each once.
        internal static List<object> WtlMissing(IList<object> exported, IList<object> current)
        {
            List<object> r = new List<object>();
            if (exported == null) return r;
            foreach (object e in exported)
            {
                if (e == null) continue;
                bool have = false;
                if (current != null) foreach (object h in current) if (h != null && e.Equals(h)) { have = true; break; }
                if (!have) foreach (object h in r) if (e.Equals(h)) { have = true; break; }
                if (!have) r.Add(e);
            }
            return r;
        }

        static void WtlApply(ActiveDreamNode node, DreamExport d)
        {
            ActiveDreamExport x = d as ActiveDreamExport;
            if (node == null || x == null) return;
            int[] c = PatchCounters();
            try
            {
                List<ActiveDreamNode.DataListEntry> src = WtlExported(x);
                if (src == null || src.Count == 0) return;
                if (object.ReferenceEquals(src, node.DataListNew)) return; // the same list object (an export made and read in one session from this node)
                List<object> missing = WtlMissing(new List<object>(src.ToArray()), node.DataListNew == null ? null : new List<object>(node.DataListNew.ToArray()));
                if (missing.Count == 0) return;
                if (!ShortcutOn("wishtravellist")) { c[kWtlWould]++; return; } // runtime switch off: EA drops the list
                if (node.DataListNew == null) node.DataListNew = new List<ActiveDreamNode.DataListEntry>();
                foreach (object e in missing) node.DataListNew.Add((ActiveDreamNode.DataListEntry)e);
                c[kWtlFixed]++;
                c[kWtlEntries] += missing.Count;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWtlErrors]++; }
        }

        public class WtlHook
        {
            public void SetupHook(DreamExport d)
            {
                SetupOrig(d);
                WtlApply((ActiveDreamNode)(object)this, d);
            }
            public void SetupOrig(DreamExport d) { } // receives ActiveDreamNode.SetupFromExport's original body
        }

        // WishTravelListCheck run: decision rows (missing entries found, duplicates and held entries skipped, nulls ignored).
        //   result  one line "wishtravellist result (switch on|off): restored 30400=, entries 30401=, would 30402=, errors 30403="
        //           (also to ts3native.log for the queue's logRequire)
        public static object WishTravelListCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("wishtravellist");
            string counters = "restored 30400=" + c[kWtlFixed] + ", entries 30401=" + c[kWtlEntries] + ", would 30402=" + c[kWtlWould] + ", errors 30403=" + c[kWtlErrors];
            if (what == "result")
            {
                string line = "wishtravellist result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "wishtravellist <run|result>";
            ActiveDreamNode.DataListEntry a = new ActiveDreamNode.DataListEntry("BarA"), a2 = new ActiveDreamNode.DataListEntry("BarA"),
                b = new ActiveDreamNode.DataListEntry("BarB"), g = new ActiveDreamNode.DataListEntry(42UL);
            List<object> m1 = WtlMissing(new object[] { a, b, g }, new object[0]);
            List<object> m2 = WtlMissing(new object[] { a, b }, new object[] { a2 });
            List<object> m3 = WtlMissing(new object[] { a, a2, null }, null);
            List<object> m4 = WtlMissing(null, new object[] { a });
            bool rows = m1.Count == 3 && m2.Count == 1 && m2[0] == (object)b && m3.Count == 1 && m4.Count == 0 && sWtlList != null;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "wishtravellist check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
