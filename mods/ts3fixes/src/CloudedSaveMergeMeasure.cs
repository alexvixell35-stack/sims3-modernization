using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/1005 §6 stage 0b, report only (kCloudedSaveMergeMeasure, default off, test queues): what an in-process save merge would meet.
    // At a page-out: live links into the page, counted per holder class and field. At a save: one "savemerge lot" line per clouded lot,
    // and one "savemerge cost" line per lot the save paged in. Reads only; nothing a Sim or a save uses is written.
    public static partial class Fixes
    {
        sealed class SmLinks { public int Objects, Alarms, Fields; public bool Failed; public Dictionary<string, int> By = new Dictionary<string, int>(); }
        static readonly Dictionary<ulong, SmLinks> sSmLinks = new Dictionary<ulong, SmLinks>();
        static int sSmSaveNo;

        static bool SmmOn() { return Instantiator.kCloudedSaveMergeMeasure; }

        static void SmmAdd(SmLinks l, string key) { int n; l.By.TryGetValue(key, out n); l.By[key] = n + 1; }

        // a value inside the page, or a list / dictionary holding one.
        // shortcut: one level deep, so links are a lower bound; walk further only if the kill criterion is close
        static int SmmHits(object v, Dictionary<object, bool> page)
        {
            if (v == null) return 0;
            if (page.ContainsKey(v)) return 1;
            int n = 0;
            IDictionary d = v as IDictionary;
            IList list = v as IList;
            if (d != null) { foreach (DictionaryEntry e in d) { if (page.ContainsKey(e.Key)) n++; if (e.Value != null && page.ContainsKey(e.Value)) n++; } }
            else if (list != null && !(v is byte[])) foreach (object o in list) if (o != null && !o.GetType().IsValueType && page.ContainsKey(o)) n++;
            return n;
        }

        static void SmmHolder(SmLinks l, object holder, Dictionary<object, bool> page)
        {
            if (holder == null || page.ContainsKey(holder)) return;
            foreach (FieldInfo f in RcRefFields(holder.GetType()))
            {
                int n = 0;
                try { n = SmmHits(f.GetValue(holder), page); } catch (Exception) { l.Failed = true; }
                for (int i = 0; i < n; i++) { l.Fields++; SmmAdd(l, holder.GetType().Name + "." + f.Name); }
            }
        }

        static void SmmAlarms(SmLinks l, AlarmManager mgr, string name, Dictionary<object, bool> page)
        {
            IDictionary timers = mgr == null ? null : sCxTimers.GetValue(mgr) as IDictionary;
            if (timers == null) return;
            foreach (DictionaryEntry e in timers)
            {
                IList ts = e.Value as IList;
                if (ts == null) continue;
                foreach (object t in ts)
                {
                    if (((byte)sCxData.GetValue(t) & 0x20) != 0) continue;   // cleared
                    object owner = sCxOwner.GetValue(t);
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    if (!(owner != null && page.ContainsKey(owner)) && !(cb != null && cb.Target != null && page.ContainsKey(cb.Target))) continue;
                    l.Alarms++;
                    SmmAdd(l, "alarm:" + name + ":" + (cb == null || cb.Method == null || cb.Method.DeclaringType == null ? "?" : cb.Method.DeclaringType.Name + "." + cb.Method.Name));
                }
            }
        }

        // just before a page-out's native cycle opens: kinds = RcPageSet's answer (object id to RecloudCore.k*)
        static void SmmPageOut(ulong id, Dictionary<ulong, int> kinds)
        {
            if (!SmmOn()) return;
            SmLinks l = new SmLinks();
            try
            {
                long t0 = CbNowUs();
                Dictionary<object, bool> page = new Dictionary<object, bool>(new RcByRef());
                foreach (KeyValuePair<ulong, int> e in kinds) if (e.Value == RecloudCore.kPaged) { GameObject g = RcObj(e.Key); if (g != null) page[g] = true; }
                l.Objects = page.Count;
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>()) SmmHolder(l, g, page);
                foreach (Lot lot in LotManager.AllLots) SmmHolder(l, lot, page);
                foreach (Household h in Household.sHouseholdList)
                {
                    SmmHolder(l, h, page);
                    foreach (SimDescription d in h.AllSimDescriptions) SmmHolder(l, d, page);
                }
                Lot mine = LotManager.GetLot(id);
                if (!AcReflect()) l.Failed = true;
                else { SmmAlarms(l, AlarmManager.Global, "global", page); if (mine != null) SmmAlarms(l, mine.AlarmManager, "lot", page); }
                DiagLine("savemerge scan lot=0x" + id.ToString("X16") + " objects=" + l.Objects + " links=" + l.Fields + " alarms=" + l.Alarms + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1"));
            }
            catch (Exception x) { l.Failed = true; DiagLine("savemerge scan lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            sSmLinks[id] = l;
        }

        static string SmmBy(SmLinks l)
        {
            List<KeyValuePair<string, int>> s = new List<KeyValuePair<string, int>>(l.By);
            s.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { int c = b.Value.CompareTo(a.Value); return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key); });
            string r = "";
            for (int i = 0; i < s.Count && i < 12; i++) r += (i == 0 ? "" : ",") + s[i].Key + "x" + s[i].Value;
            return s.Count > 12 ? r + ",+" + (s.Count - 12) : r.Length == 0 ? "-" : r;
        }

        // the save barrier, once per save, before the first settle pass pages anything in
        static void SmmSave(bool travel)
        {
            if (!SmmOn()) return;
            sSmSaveNo++;
            sSmCostId = 0;
            int lots = 0, page = 0, born = 0, deferred = 0, linked = 0, unknown = 0, homes = 0, withSims = 0;
            try
            {
                for (int i = 0; i < CloudedIc.Count(); i++)
                {
                    ulong id = CloudedIc.Id(i);
                    Lot lot = LotManager.GetLot(id);
                    if (lot == null) continue;
                    lots++;
                    bool def = CslDeferred(id), paged = !def && RcIsOut(id);
                    string state = def ? "deferred" : paged ? "page" : "never-loaded";
                    if (def) deferred++; else if (paged) page++; else born++;
                    // a page with no completed scan is "unknown", never "free": the kill criterion must not read a gap as a good lot
                    SmLinks l = null;
                    bool known = paged && sSmLinks.TryGetValue(id, out l) && !l.Failed;
                    if (paged && !known) unknown++;
                    if (known && l.Fields + l.Alarms > 0) linked++;
                    Household h = lot.Household;
                    if (h != null) homes++;
                    int sims = 0;
                    foreach (Sim s in lot.GetObjects<Sim>()) if (s != null) sims++;
                    if (sims > 0) withSims++;
                    DiagLine("savemerge lot=0x" + id.ToString("X16") + " save=" + sSmSaveNo + " state=" + state
                        + " kind=" + (h != null ? (h == Household.ActiveHousehold ? "household" : "npchome") : lot.IsCommunityLot ? "community" : "empty")
                        + " residents=" + (h == null ? 0 : h.AllSimDescriptions.Count) + " sims=" + sims
                        + " link=" + (!paged ? "-" : !known ? "unknown" : l.Fields + l.Alarms > 0 ? "yes" : "no")
                        + " fields=" + (known ? l.Fields : -1) + " alarms=" + (known ? l.Alarms : -1) + " objects=" + (known ? l.Objects : -1) + " by=" + (known ? SmmBy(l) : "-"));
                }
                DiagLine("savemerge save=" + sSmSaveNo + " kind=" + (travel ? "travel" : "game") + " lots=" + lots + " page=" + page + " never-loaded=" + born + " deferred=" + deferred
                    + " linked=" + linked + " unknown=" + unknown + " npchomes=" + homes + " with-sims=" + withSims);
            }
            catch (Exception x) { DiagLine("savemerge save=" + sSmSaveNo + " threw " + x.GetType().Name); }
        }

        // cost of one lot's page-in during the save: from its start to the next lot's start (or the write), Mono heap before and after
        static ulong sSmCostId;
        static long sSmCostT, sSmCostMem;
        static string sSmCostWhy;
        static void SmmCost(ulong id, string why)
        {
            if (!SmmOn()) return;
            long now = CbNowUs(), mem = GC.GetTotalMemory(false);
            if (sSmCostId != 0) DiagLine("savemerge cost lot=0x" + sSmCostId.ToString("X16") + " save=" + sSmSaveNo + " why=" + sSmCostWhy.Replace(' ', '-')
                + " ms=" + ((now - sSmCostT) / 1000.0).ToString("F1") + " heap-kb=" + (mem - sSmCostMem) / 1024);
            sSmCostId = id; sSmCostWhy = why ?? "-"; sSmCostT = now; sSmCostMem = mem;
        }
    }
}
