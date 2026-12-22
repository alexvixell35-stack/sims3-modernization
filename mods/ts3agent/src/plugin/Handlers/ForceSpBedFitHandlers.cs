using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // spbedfit_force (repro spbedfit-force, docs/4003): EA's MoveToLargerHouse.IsInLittleHouse counts babies and toddlers
    // against bed spots (they sleep in cribs), and MoveToSmallerHouse.IsInBigHouse calls one spare spot a big house.
    //   {op: "setup"}   picks an NPC household on a house lot (not dorm or apartment), one with a baby or toddler when there
    //                   is one. Nothing changes yet.
    //   {op: "trigger"} sets the home lot's cached lot metrics to a bed count and calls EA's own predicates (the methods the
    //                   story actions' selectors call), then marks the metrics dirty so EA recounts the real beds:
    //                   little: bed spots = members child and older (needs a baby or toddler); big: bed spots = members + 1.
    //   {op: "read"}    line "spbedfit force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's answers (little true / big true), would counter up; FIXED = the fixed answers (false),
    //                   fixed counters up. With simler90's core mod loaded the big-house method is the mod's and not swapped.
    //   {op: "undo"}    marks the lot metrics dirty again.
    public static partial class Handlers
    {
        static void RegisterForceSpBedFit() { Dispatcher.Register("spbedfit_force", ForceSpBedFit); }

        static Household sBfHh;
        static int[] sBfBase, sBfAfter;
        static int sBfLittleAns = -1, sBfBigAns = -1, sBfSleepers, sBfMembers;
        static bool sBfSimler;
        const int kBfWould = 37630, kBfLittle = 37631, kBfBig = 37632, kBfErr = 37633;

        static int[] BfCounters()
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
                    int small = 0, n = 0;
                    foreach (SimDescription sd in h.SimDescriptions) { if (sd == null) continue; n++; if (!sd.ChildOrAbove) small++; }
                    if (n == 0) continue;
                    if (any == null) any = h;
                    if (small > 0 && n - small > 0) { pick = h; break; }
                }
                if (pick == null) pick = any;
                if (pick == null) throw new McpException("spbedfit_force: no NPC household on a house lot");
                sBfHh = pick;
                sBfSleepers = 0; sBfMembers = 0;
                foreach (SimDescription sd in pick.SimDescriptions) { if (sd == null) continue; sBfMembers++; if (sd.ChildOrAbove) sBfSleepers++; }
                sBfSimler = false;
                foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") sBfSimler = true;
                sBfBase = (int[])BfCounters().Clone(); sBfAfter = null; sBfLittleAns = sBfBigAns = -1;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = pick.Name; r["members"] = sBfMembers; r["sleep_in_beds"] = sBfSleepers; r["simler90"] = sBfSimler;
                return r;
            }
            if (op == "undo") { bool had = sBfHh != null; BfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sBfHh == null || sBfBase == null) throw new McpException("spbedfit_force: run op setup first");
            if (op == "trigger")
            {
                Type larger = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveToLargerHouse");
                Type smaller = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveToSmallerHouse");
                Lot lot = sBfHh.LotHome;
                sBfBase = (int[])BfCounters().Clone();
                try
                {
                    sBfLittleAns = -1;
                    if (sBfSleepers < sBfMembers) { BfSetBeds(lot, sBfSleepers, false); sBfLittleAns = BfCall(larger, "IsInLittleHouse", sBfHh) ? 1 : 0; }
                    BfSetBeds(lot, sBfMembers + 1, false);
                    sBfBigAns = BfCall(smaller, "IsInBigHouse", sBfHh) ? 1 : 0;
                }
                finally { BfSetBeds(lot, 0, true); }
                sBfAfter = (int[])BfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["little"] = sBfLittleAns; t["big"] = sBfBigAns;
                return t;
            }
            if (op != "read") throw new McpException("spbedfit_force: op setup|trigger|read|undo");
            if (sBfAfter == null) throw new McpException("spbedfit_force: run op trigger before read");
            int would = sBfAfter[kBfWould] - sBfBase[kBfWould], fl = sBfAfter[kBfLittle] - sBfBase[kBfLittle], fb = sBfAfter[kBfBig] - sBfBase[kBfBig], err = sBfAfter[kBfErr] - sBfBase[kBfErr];
            bool? on = ModOn("spbedfit");
            bool littleCase = sBfLittleAns >= 0, bigCase = !sBfSimler;
            bool eaLittle = !littleCase || sBfLittleAns == 1, eaBig = !bigCase || sBfBigAns == 1;
            bool fxLittle = !littleCase || sBfLittleAns == 0, fxBig = !bigCase || sBfBigAns == 0;
            string verdict = err > 0 || (!littleCase && !bigCase) ? "NOBUG"
                : eaLittle && eaBig && would > 0 && fl + fb == 0 ? "BROKEN"
                : fxLittle && fxBig && fl + fb > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spbedfit force (switch " + (on == true ? "on" : "off") + "): " + sBfHh.Name + " (" + sBfMembers + " members, " + sBfSleepers + " sleep in beds"
                + (sBfSimler ? ", simler90 core mod: big-house rule is the mod's" : "") + "), little house at " + sBfSleepers + " spots = "
                + (littleCase ? (sBfLittleAns == 1).ToString() : "n/a") + ", big house at " + (sBfMembers + 1) + " spots = " + (sBfBigAns == 1)
                + "; would " + would + ", fixed little " + fl + ", fixed big " + fb + ", errors " + err + "; verdict: " + verdict;
            res["would_37630"] = would; res["fixed_37631"] = fl; res["fixed_37632"] = fb; res["errors_37633"] = err;
            return res;
        }

        static void BfUndo()
        {
            if (sBfHh != null && sBfHh.LotHome != null) { try { BfSetBeds(sBfHh.LotHome, 0, true); } catch (Exception) { } }
        }
    }
}
