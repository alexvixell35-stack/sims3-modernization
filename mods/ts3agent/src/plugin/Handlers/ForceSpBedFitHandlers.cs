using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // spbedfit_force (repro spbedfit-force, docs/4003): EA's MoveToLargerHouse.IsInLittleHouse counts only bed spots (a crib
    // is not an IBed) against all members, so babies and toddlers in cribs make a household "in a little house".
    //   {op: "setup"}   picks an NPC household on a house lot (not dorm or apartment) with a crib on its home lot, one with a
    //                   baby or toddler when there is one. Nothing changes yet.
    //   {op: "trigger"} sets the home lot's cached bed count to members - cribs (so bed spots + cribs = members) and calls EA's
    //                   own IsInLittleHouse (the method the story action's selector calls), then marks the metrics dirty so EA
    //                   recounts the real beds.
    //   {op: "read"}    line "spbedfit force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's answer (true), would counter up; FIXED = the fixed answer (false), fixed counter up.
    //   {op: "undo"}    marks the lot metrics dirty again.
    public static partial class Handlers
    {
        static void RegisterForceSpBedFit() { Dispatcher.Register("spbedfit_force", ForceSpBedFit); }

        static Household sBfHh;
        static int[] sBfBase, sBfAfter;
        static int sBfLittleAns = -1, sBfCribs, sBfMembers, sBfBeds;
        const int kBfWould = 37630, kBfLittle = 37631, kBfErr = 37633;

        static int[] BfCounters1515()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo BfMetricsField() { return typeof(Lot).GetField("mLotMetrics", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }

        static void BfSetBeds(Lot lot, int beds, bool dirty)
        {
            FieldInfo f = BfMetricsField();
            if (f == null) throw new McpException("spbedfit_force: Lot.mLotMetrics not found");
            Lot.LotMetrics m = default(Lot.LotMetrics);
            lot.GetLotMetrics(ref m); // fills the cache (and FridgeCount / HasBotBed) first
            Lot.LotMetrics cur = (Lot.LotMetrics)f.GetValue(lot);
            if (!dirty) cur.BedCount = beds;
            cur.Dirty = dirty;
            f.SetValue(lot, cur);
        }

        static bool BfCall(Type t, string name, Household h)
        {
            MethodInfo mi = t == null ? null : t.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (mi == null) throw new McpException("spbedfit_force: " + name + " not found");
            return (bool)mi.Invoke(null, new object[] { h });
        }

        static object ForceSpBedFit(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                BfUndo();
                Household pick = null, any = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h.IsActive || h.LotHome == null || h.LotHome.IsDormitoryLot || h.LotHome.IsApartmentLot) continue;
                    if (h.SimDescriptions.Count == 0 || h.LotHome.CountObjects<ICrib>() == 0) continue;
                    if (any == null) any = h;
                    bool small = false;
                    foreach (SimDescription sd in h.SimDescriptions) if (sd != null && !sd.ChildOrAbove) small = true;
                    if (small) { pick = h; break; }
                }
                if (pick == null) pick = any;
                if (pick == null) throw new McpException("spbedfit_force: no NPC household on a house lot with a crib");
                sBfHh = pick;
                sBfMembers = pick.SimDescriptions.Count;
                sBfCribs = (int)pick.LotHome.CountObjects<ICrib>();
                sBfBeds = Math.Max(0, sBfMembers - sBfCribs);
                sBfBase = (int[])BfCounters1515().Clone(); sBfAfter = null; sBfLittleAns = -1;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = pick.Name; r["members"] = sBfMembers; r["cribs"] = sBfCribs;
                return r;
            }
            if (op == "undo") { bool had = sBfHh != null; BfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sBfHh == null || sBfBase == null) throw new McpException("spbedfit_force: run op setup first");
            if (op == "trigger")
            {
                Type larger = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveToLargerHouse");
                Lot lot = sBfHh.LotHome;
                sBfBase = (int[])BfCounters1515().Clone();
                try
                {
                    BfSetBeds(lot, sBfBeds, false);
                    sBfLittleAns = BfCall(larger, "IsInLittleHouse", sBfHh) ? 1 : 0;
                }
                finally { BfSetBeds(lot, 0, true); }
                sBfAfter = (int[])BfCounters1515().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["little"] = sBfLittleAns;
                return t;
            }
            if (op != "read") throw new McpException("spbedfit_force: op setup|trigger|read|undo");
            if (sBfAfter == null) throw new McpException("spbedfit_force: run op trigger before read");
            int would = sBfAfter[kBfWould] - sBfBase[kBfWould], fl = sBfAfter[kBfLittle] - sBfBase[kBfLittle], err = sBfAfter[kBfErr] - sBfBase[kBfErr];
            bool? on = ModOn("spbedfit");
            string verdict = err > 0 ? "NOBUG"
                : sBfLittleAns == 1 && would > 0 && fl == 0 ? "BROKEN"
                : sBfLittleAns == 0 && fl > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spbedfit force (switch " + (on == true ? "on" : "off") + "): " + sBfHh.Name + " (" + sBfMembers + " members, " + sBfCribs + " cribs), little house at "
                + sBfBeds + " bed spots = " + (sBfLittleAns == 1) + "; would " + would + ", fixed little " + fl + ", errors " + err + "; verdict: " + verdict;
            res["would_37630"] = would; res["fixed_37631"] = fl; res["errors_37633"] = err;
            return res;
        }

        static void BfUndo()
        {
            if (sBfHh != null && sBfHh.LotHome != null) { try { BfSetBeds(sBfHh.LotHome, 0, true); } catch (Exception) { } }
        }
    }
}
