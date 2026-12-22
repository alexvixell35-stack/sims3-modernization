using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;

namespace Ts3Agent
{
    // wishtravellist_force (repro wishtravellist-force, docs/2900): a wish node rebuilt from a travel export loses the export's
    // data list ("which ones already counted"), because EA's ActiveDreamNode.SetupFromExport never reads it.
    //   {op: "setup"}   picks a selectable Sim with a wish manager and one of its active wish nodes, and builds EA's own
    //                   ActiveDreamExport from it (the ctor a trip uses). The export's list is set to two marker entries; its
    //                   promise slot and UI staging flag are cleared so rebuilding it cannot touch the Sim's promise slots.
    //                   The Sim's own node and manager are not changed.
    //   {op: "trigger"} EA's DreamExport.CreateNode(owner, activateListener: false) then EA's ActiveDreamNode.SetupFromExport,
    //                   the same two calls DreamsAndPromisesManager.SetupFromExport makes after a trip (the fix runs after the
    //                   latter). The rebuilt node is never added to a manager and has no listener.
    //   {op: "read"}    line "wishtravellist force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the trigger's counter
    //                   deltas and the markers in the rebuilt node's DataListNew. BROKEN = list dropped; FIXED = both entries kept.
    public static partial class Handlers
    {
        static void RegisterForceWishTravelList() { Dispatcher.Register("wishtravellist_force", ForceWishTravelList); }

        static Sim sWtfSim;
        static ActiveDreamExport sWtfExport;
        static int[] sWtfBase, sWtfAfter;
        static int sWtfMarkers = -1;
        static string sWtfInfo = "";
        const int kWtfFixed = 30400, kWtfEntries = 30401, kWtfWould = 30402, kWtfErr = 30403;
        const string kWtfA = "ts3fixes-wtl-a", kWtfB = "ts3fixes-wtl-b";
        const BindingFlags kWtfInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] WtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceWishTravelList(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sWtfSim = null; sWtfExport = null; sWtfAfter = null; sWtfMarkers = -1; sWtfInfo = "";
                FieldInfo list = typeof(ActiveDreamExport).GetField("mDataList", kWtfInst), prom = typeof(ActiveDreamExport).GetField("mPromiseIndex", kWtfInst),
                    staged = typeof(ActiveDreamExport).GetField("mIsUiStagedDream", kWtfInst);
                if (list == null || prom == null || staged == null) throw new McpException("wishtravellist_force: ActiveDreamExport fields not found");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.DreamsAndPromisesManager == null) continue;
                    foreach (ActiveNodeBase n in s.DreamsAndPromisesManager.ActiveNodes)
                    {
                        ActiveDreamNode d = n as ActiveDreamNode;
                        if (d == null || d.IsTimerNode || d.NodeInstance == null) continue;
                        ActiveDreamExport x = new ActiveDreamExport(d); // EA's export ctor, as a trip makes it
                        List<ActiveDreamNode.DataListEntry> l = new List<ActiveDreamNode.DataListEntry>();
                        l.Add(new ActiveDreamNode.DataListEntry(kWtfA));
                        l.Add(new ActiveDreamNode.DataListEntry(kWtfB));
                        list.SetValue(x, l);           // a fresh list (the ctor stores the node's own list object)
                        prom.SetValue(x, -1);          // never touch the Sim's promise slots
                        staged.SetValue(x, false);
                        sWtfSim = s; sWtfExport = x;
                        sWtfInfo = s.FullName + ", node " + d.NodeInstance.PrimitiveId;
                        break;
                    }
                    if (sWtfExport != null) break;
                }
                if (sWtfExport == null) throw new McpException("wishtravellist_force: no selectable Sim with an active wish node");
                sWtfBase = (int[])WtfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["node"] = sWtfInfo; r["export_entries"] = 2;
                return r;
            }
            if (sWtfExport == null || sWtfBase == null) throw new McpException("wishtravellist_force: run op setup first");
            if (op == "trigger")
            {
                sWtfBase = (int[])WtfCounters().Clone(); // deltas of this one synchronous call only
                ActiveDreamNode n2 = sWtfExport.CreateNode(sWtfSim, false) as ActiveDreamNode; // EA's
                if (n2 == null) throw new McpException("wishtravellist_force: EA's CreateNode returned no wish node");
                n2.SetupFromExport(sWtfExport); // EA's (the fix runs after its body)
                sWtfAfter = (int[])WtfCounters().Clone();
                sWtfMarkers = 0;
                if (n2.DataListNew != null)
                {
                    if (n2.DataListContains(kWtfA)) sWtfMarkers++;
                    if (n2.DataListContains(kWtfB)) sWtfMarkers++;
                }
                Dictionary<string, object> t = Util.Obj();
                t["markers"] = sWtfMarkers;
                return t;
            }
            if (op != "read") throw new McpException("wishtravellist_force: op setup|trigger|read");
            if (sWtfAfter == null) throw new McpException("wishtravellist_force: run op trigger before read");
            int[] c = sWtfAfter;
            int would = c[kWtfWould] - sWtfBase[kWtfWould], fix = c[kWtfFixed] - sWtfBase[kWtfFixed], ent = c[kWtfEntries] - sWtfBase[kWtfEntries], err = c[kWtfErr] - sWtfBase[kWtfErr];
            bool? on = ModOn("wishtravellist");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sWtfMarkers == 0 ? "BROKEN" : fix > 0 && would == 0 && sWtfMarkers == 2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "wishtravellist force (switch " + (on == true ? "on" : "off") + "): " + sWtfInfo + "; export entries 2, kept after SetupFromExport " + sWtfMarkers
                + "; dropped (would) " + would + ", restored " + fix + " (" + ent + " entries), errors " + err + "; verdict: " + verdict;
            res["would_30402"] = would; res["fixed_30400"] = fix; res["errors_30403"] = err;
            return res;
        }
    }
}
