using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // oceanswimtired_force (repro oceanswimtired-force, docs/2690): EA's autonomous ocean entry (SwimAroundInOcean) has no
    // tired-Sim refusal, GetInPool has one.
    //   {op: "setup", lot?}  picks a human NPC (young adult or adult, not selectable, not in the active household, not
    //                        Hydrophobic, not swimming), queues EA's Teleport Me Here to the beach lot (named, else the first
    //                        community lot of subtype kBeach) with setup_sims' rules (motives maxed, moodlets cleared,
    //                        autonomy off; "autonomy {enabled: true}" in cleanup restores it).
    //   {op: "status"}       on_lot true once the Sim stands on that lot (poll with until).
    //   {op: "trigger"}      Energy to -95 and EA's Exhausted buff (Origin.None), then EA's own SwimAroundInOcean definition
    //                        Test(ref parameters) with autonomous true; counters taken right before this synchronous call.
    //   {op: "read"}         line "oceanswimtired force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                        BROKEN = EA's test passed for the exhausted Sim and the would counter rose; FIXED = refused and
    //                        a fixed counter rose; NOBUG otherwise (EA's test failed for another reason: not on a beach lot).
    //   {op: "undo"}         removes the Exhausted buff and fills Energy again.
    public static partial class Handlers
    {
        static void RegisterForceOceanSwimTired() { Dispatcher.Register("oceanswimtired_force", ForceOceanSwimTired); }

        static Sim sOstfSim;
        static Lot sOstfLot;
        static int[] sOstfBase, sOstfAfter;
        static string sOstfResult;
        static bool sOstfPass;
        const int kOstfNpc = 28950, kOstfHh = 28951, kOstfWould = 28952, kOstfErr = 28953;

        static int[] OstfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOstfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceOceanSwimTired(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Lot lot = a.Has("lot") ? FindLotByName(a.Str("lot")) : null;
                if (lot == null)
                    foreach (Lot l in LotManager.Lots)
                        if (l != null && l.IsCommunityLot && l.CommercialLotSubType == CommercialLotSubType.kBeach) { lot = l; break; }
                if (lot == null) throw new McpException("oceanswimtired_force: no beach community lot in this world (Isla Paradiso has them)");
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.BuffManager == null || s.Motives == null || s.Posture is SwimmingInPool) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.TraitManager != null && s.TraitManager.HasElement(TraitNames.Hydrophobic)) continue;
                    pick = s;
                    break;
                }
                if (pick == null) throw new McpException("oceanswimtired_force: no human young adult or adult NPC in the world");
                sOstfSim = pick;
                sOstfLot = lot;
                sOstfBase = null; sOstfAfter = null; sOstfResult = null;
                List<Sim> one = new List<Sim>();
                one.Add(pick);
                Dictionary<string, object> r = Util.Obj();
                r["sims"] = SetupSimsAt(one, lot, lot.GetCenterPosition(), true, true, true, false);
                r["lot"] = lot.Name;
                return r;
            }
            if (sOstfSim == null || sOstfLot == null) throw new McpException("oceanswimtired_force: run op setup first");
            if (op == "status")
            {
                Dictionary<string, object> st = Util.Obj();
                st["on_lot"] = !sOstfSim.HasBeenDestroyed && sOstfSim.LotCurrent == sOstfLot;
                st["lot"] = sOstfSim.LotCurrent != null ? sOstfSim.LotCurrent.Name : null;
                return st;
            }
            if (op == "undo")
            {
                if (!sOstfSim.HasBeenDestroyed)
                {
                    sOstfSim.BuffManager.RemoveElement(BuffNames.Exhausted);
                    sOstfSim.Motives.SetMax(CommodityKind.Energy);
                }
                Dictionary<string, object> u = Util.Obj();
                u["undone"] = true;
                return u;
            }
            if (op == "trigger")
            {
                Type t = typeof(Sim).Assembly.GetType("Sims3.Gameplay.Pools.SwimAroundInOcean");
                FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                InteractionDefinition def = f == null ? null : f.GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("oceanswimtired_force: SwimAroundInOcean.Singleton not found");
                sOstfSim.Motives.SetValue(CommodityKind.Energy, -95f);
                sOstfSim.BuffManager.AddElement(BuffNames.Exhausted, Origin.None);
                bool exhausted = sOstfSim.BuffManager.HasElement(BuffNames.Exhausted);
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, sOstfSim), sOstfSim,
                    new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                GreyedOutTooltipCallback cb = null;
                sOstfBase = (int[])OstfCounters().Clone();
                InteractionTestResult res = def.Test(ref p, ref cb);
                sOstfAfter = (int[])OstfCounters().Clone();
                sOstfPass = res == InteractionTestResult.Pass;
                sOstfResult = res + (exhausted ? "" : " (Exhausted buff not on)");
                Dictionary<string, object> tr = Util.Obj();
                tr["test"] = sOstfResult;
                return tr;
            }
            if (op != "read") throw new McpException("oceanswimtired_force: op setup|status|trigger|read|undo");
            if (sOstfAfter == null) throw new McpException("oceanswimtired_force: run op trigger before read");
            int[] c = sOstfAfter;
            int would = c[kOstfWould] - sOstfBase[kOstfWould], npc = c[kOstfNpc] - sOstfBase[kOstfNpc], hh = c[kOstfHh] - sOstfBase[kOstfHh], err = c[kOstfErr] - sOstfBase[kOstfErr];
            bool? on = ModOn("oceanswimtired");
            string verdict = err > 0 ? "NOBUG" : sOstfPass && would > 0 && npc + hh == 0 ? "BROKEN" : !sOstfPass && npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> rr = Util.Obj();
            rr["line"] = "oceanswimtired force (switch " + (on == true ? "on" : "off") + "): " + sOstfSim.FullName + " on " + (sOstfSim.LotCurrent != null ? sOstfSim.LotCurrent.Name : "no lot")
                + ", Exhausted, autonomous SwimAroundInOcean test = " + sOstfResult + "; would " + would + ", refused " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            rr["would_28952"] = would; rr["fixed_npc_28950"] = npc; rr["fixed_hh_28951"] = hh; rr["errors_28953"] = err;
            return rr;
        }
    }
}
