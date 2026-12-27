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

        static Sim sWtfqSim;
        static ActiveDreamExport sWtfqExport;
        static int[] sWtfqBase, sWtfqAfter;
        static int sWtfqMarkers = -1;
        static string sWtfqInfo = "";
        const int kWtfqFixed = 30400, kWtfqEntries = 30401, kWtfqWould = 30402, kWtfqErr = 30403;
        const string kWtfqA = "ts3fixes-wtl-a", kWtfqB = "ts3fixes-wtl-b";
        const BindingFlags kWtfqInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] WtfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWtfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceWishTravelList(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sWtfqSim = null; sWtfqExport = null; sWtfqAfter = null; sWtfqMarkers = -1; sWtfqInfo = "";
                FieldInfo list = typeof(ActiveDreamExport).GetField("mDataList", kWtfqInst), prom = typeof(ActiveDreamExport).GetField("mPromiseIndex", kWtfqInst),
                    staged = typeof(ActiveDreamExport).GetField("mIsUiStagedDream", kWtfqInst);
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
                        l.Add(new ActiveDreamNode.DataListEntry(kWtfqA));
                        l.Add(new ActiveDreamNode.DataListEntry(kWtfqB));
                        list.SetValue(x, l);           // a fresh list (the ctor stores the node's own list object)
                        prom.SetValue(x, -1);          // never touch the Sim's promise slots
                        staged.SetValue(x, false);
                        sWtfqSim = s; sWtfqExport = x;
                        sWtfqInfo = s.FullName + ", node " + d.NodeInstance.PrimitiveId;
                        break;
                    }
                    if (sWtfqExport != null) break;
                }
                if (sWtfqExport == null) throw new McpException("wishtravellist_force: no selectable Sim with an active wish node");
                sWtfqBase = (int[])WtfqCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["node"] = sWtfqInfo; r["export_entries"] = 2;
                return r;
            }
            if (sWtfqExport == null || sWtfqBase == null) throw new McpException("wishtravellist_force: run op setup first");
            if (op == "trigger")
            {
                sWtfqBase = (int[])WtfqCounters().Clone(); // deltas of this one synchronous call only
                ActiveDreamNode n2 = sWtfqExport.CreateNode(sWtfqSim, false) as ActiveDreamNode; // EA's
                if (n2 == null) throw new McpException("wishtravellist_force: EA's CreateNode returned no wish node");
                n2.SetupFromExport(sWtfqExport); // EA's (the fix runs after its body)
                sWtfqAfter = (int[])WtfqCounters().Clone();
                sWtfqMarkers = 0;
                if (n2.DataListNew != null)
                {
                    if (n2.DataListContains(kWtfqA)) sWtfqMarkers++;
                    if (n2.DataListContains(kWtfqB)) sWtfqMarkers++;
                }
                Dictionary<string, object> t = Util.Obj();
                t["markers"] = sWtfqMarkers;
                return t;
            }
            if (op != "read") throw new McpException("wishtravellist_force: op setup|trigger|read");
            if (sWtfqAfter == null) throw new McpException("wishtravellist_force: run op trigger before read");
            int[] c = sWtfqAfter;
            int would = c[kWtfqWould] - sWtfqBase[kWtfqWould], fix = c[kWtfqFixed] - sWtfqBase[kWtfqFixed], ent = c[kWtfqEntries] - sWtfqBase[kWtfqEntries], err = c[kWtfqErr] - sWtfqBase[kWtfqErr];
            bool? on = ModOn("wishtravellist");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sWtfqMarkers == 0 ? "BROKEN" : fix > 0 && would == 0 && sWtfqMarkers == 2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "wishtravellist force (switch " + (on == true ? "on" : "off") + "): " + sWtfqInfo + "; export entries 2, kept after SetupFromExport " + sWtfqMarkers
                + "; dropped (would) " + would + ", restored " + fix + " (" + ent + " entries), errors " + err + "; verdict: " + verdict;
            res["would_30402"] = would; res["fixed_30400"] = fix; res["errors_30403"] = err;
            return res;
        }
    }
}
