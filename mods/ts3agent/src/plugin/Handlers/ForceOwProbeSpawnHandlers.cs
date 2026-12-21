using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // owprobespawn_force (repro owprobespawn-force, docs/2075): EA checks NPC spawn spots with
    // PlumbBob.SelectedActor.IsPointInLotSafelyRoutable(lot, spot) (Service.CreateSim, SimDescription.Instantiate, Role.StartRole),
    // so each plan of that check is a plan of the selected Sim for NRaas Overwatch's StuckCheck.OnPostPlan.
    //   {op: "setup"}   needs Overwatch's OnPostPlan patched by ts3fixes (owprobeplans on at load); picks the selected Sim and a
    //                   lot it is not on (one not used by an earlier setup) and a spot on it with EA's World.FindGoodLocation from
    //                   the lot centre, as Service.CreateSim's fallback does.
    //   {op: "trigger"} EA's own Sim.IsPointInLotSafelyRoutable(lot, spot) on the selected Sim (the spawn check's call). The
    //                   counters are taken right before and after this synchronous call, so "read" shows only its deltas.
    //   {op: "read"}    line "owprobespawn force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    //                   BROKEN = the probe was left counted (would 9811 up) and no plan was hidden (293 unchanged): Overwatch
    //                   saw the plans as the selected Sim's own. FIXED = the probe was marked (9810 up) and its plans were
    //                   hidden from Overwatch (293 up).
    public static partial class Handlers
    {
        static void RegisterForceOwProbeSpawn() { Dispatcher.Register("owprobespawn_force", ForceOwProbeSpawn); }

        static Sim sOpsSim;
        static Lot sOpsLot;
        static Vector3 sOpsPos;
        static bool sOpsOk;
        static int[] sOpsBase, sOpsAfter;
        static readonly List<ulong> sOpsUsed = new List<ulong>();
        const int kOpsMarked = 9810, kOpsWould = 9811, kOpsErr = 24640, kOpsHidden = 293;

        static int[] OpsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOpsErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool OpsHooked()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t != null ? t.GetField("sOwPostPlanHooked", BindingFlags.NonPublic | BindingFlags.Static) : null;
                if (f != null) return (bool)f.GetValue(null);
            }
            return false;
        }

        static object ForceOwProbeSpawn(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (!OpsHooked()) throw new McpException("owprobespawn_force: NRaas Overwatch's StuckCheck.OnPostPlan is not patched (Overwatch missing, or owprobeplans off at load): the case cannot happen");
                Sim s = PlumbBob.SelectedActor;
                if (s == null || s.HasBeenDestroyed || !s.InWorld) throw new McpException("owprobespawn_force: no selected Sim in the world");
                Lot pick = null;
                Vector3 pos = Vector3.Invalid;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || lot.Corners == null || lot == s.LotCurrent || sOpsUsed.Contains(lot.LotId)) continue;
                    Vector3 c = lot.GetCenterPosition();
                    if ((c - s.Position).Length() < 10f) continue;
                    World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(c);
                    Vector3 p, fwd;
                    if (!GlobalFunctions.FindGoodLocation(s, fgl, out p, out fwd)) continue;
                    LotLocation loc = LotLocation.Invalid;
                    if (World.GetLotLocation(p, ref loc) != lot.LotId || (p - s.Position).Length() < 10f) continue;
                    pick = lot; pos = p;
                    break;
                }
                if (pick == null) throw new McpException("owprobespawn_force: no unused lot away from the selected Sim with a good spot on it");
                sOpsUsed.Add(pick.LotId);
                sOpsSim = s; sOpsLot = pick; sOpsPos = pos;
                sOpsBase = (int[])OpsCounters().Clone();
                sOpsAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["lot"] = pick.Name + " (" + pick.LotId + ")"; r["distance"] = (pos - s.Position).Length();
                return r;
            }
            if (sOpsSim == null || sOpsBase == null) throw new McpException("owprobespawn_force: run op setup first");
            if (op == "trigger")
            {
                sOpsBase = (int[])OpsCounters().Clone(); // deltas of this one synchronous call only
                sOpsOk = sOpsSim.IsPointInLotSafelyRoutable(sOpsLot, sOpsPos);
                sOpsAfter = (int[])OpsCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["routable"] = sOpsOk;
                return t;
            }
            if (op != "read") throw new McpException("owprobespawn_force: op setup|trigger|read");
            if (sOpsAfter == null) throw new McpException("owprobespawn_force: run op trigger before read");
            int[] k = sOpsAfter;
            int would = k[kOpsWould] - sOpsBase[kOpsWould], marked = k[kOpsMarked] - sOpsBase[kOpsMarked];
            int err = k[kOpsErr] - sOpsBase[kOpsErr], hidden = k[kOpsHidden] - sOpsBase[kOpsHidden];
            bool? on = ModOn("owprobespawn");
            string verdict = err > 0 ? "NOBUG" : would > 0 && marked + hidden == 0 ? "BROKEN" : marked > 0 && hidden > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "owprobespawn force (switch " + (on == true ? "on" : "off") + "): " + sOpsSim.FullName + " (selected) checks a spot "
                + (sOpsPos - sOpsSim.Position).Length().ToString("0.0") + " m away on lot " + sOpsLot.LotId + ", routable " + sOpsOk
                + "; left counted for Overwatch " + would + ", marked " + marked + ", plans hidden " + hidden + ", errors " + err + "; verdict: " + verdict;
            res["would_9811"] = would; res["fixed_9810"] = marked; res["hidden_293"] = hidden; res["errors_24640"] = err;
            return res;
        }
    }
}
