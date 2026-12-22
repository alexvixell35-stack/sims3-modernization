using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Resort;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // checkinnobody_force (repro checkinnobody-force, docs/2808): "Check in" ordered on a resort front desk times out when no
    // clerk comes (ResortFrontDesk.AskToCheckInOffLot.Run, tuning kTimeoutDuration, shipped 90 sim-min) and EA drops the order silently.
    //   {op: "setup"}   picks a front desk on a resort lot with nobody attending it and the active Sim, and queues EA's Teleport Me
    //                   Here next to the desk (as setup_sims), so the order starts on the lot.
    //   {op: "trigger", timeout: 3} TEST ONLY: sets AskToCheckInOffLot.kTimeoutDuration to `timeout` sim-minutes (restored by
    //                   "undo"), so the wait runs out before the resort's hiring pass can send a clerk (a clerk also waits 10
    //                   sim-min in the tower first); then pushes EA's AskToCheckInOffLot on the desk for the active Sim
    //                   (UserDirected, as the player's click). The counters are taken right before.
    //   {op: "read"}    line "checkinnobody force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = the wait ran out silently (would up); FIXED = it ran out with the notice (fixed up);
    //                   NOBUG = a clerk came, the order is still running, or errors.
    //   {op: "undo"}    restores kTimeoutDuration and cancels the order if it still runs.
    public static partial class Handlers
    {
        static void RegisterForceCheckInNobody() { Dispatcher.Register("checkinnobody_force", ForceCheckInNobody); }

        const int kCinfWould = 30180, kCinfFixed = 30181, kCinfErr = 30182;
        static readonly Type sCinfOffLot = typeof(ResortFrontDesk).GetNestedType("AskToCheckInOffLot", BindingFlags.Public | BindingFlags.NonPublic);
        static ResortFrontDesk sCinfDesk;
        static Sim sCinfSim;
        static InteractionInstance sCinfInst;
        static object sCinfOldTimeout;
        static int[] sCinfBase;

        static int[] CinfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCinfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo CinfTimeoutField()
        {
            FieldInfo f = sCinfOffLot == null ? null : sCinfOffLot.GetField("kTimeoutDuration", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("checkinnobody_force: ResortFrontDesk.AskToCheckInOffLot.kTimeoutDuration not found");
            return f;
        }

        static bool CinfAttended(ResortFrontDesk d)
        {
            Sim c = d.GetSimAttendingDesk();
            return c != null && c.Posture != null && c.Posture.GetType().Name == "AttendingResortFrontDesk";
        }

        static object ForceCheckInNobody(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                u["timeout_restored"] = CinfUndo();
                return u;
            }
            if (op == "setup")
            {
                sCinfSim = Sim.ActiveActor;
                if (sCinfSim == null) throw new McpException("checkinnobody_force: no active Sim");
                sCinfDesk = null;
                foreach (ResortFrontDesk d in Sims3.Gameplay.Queries.GetObjects<ResortFrontDesk>())
                {
                    if (d == null || !d.InWorld || d.LotCurrent == null || d.LotCurrent.ResortManager == null || CinfAttended(d)) continue;
                    if (d.LotCurrent == sCinfSim.LotHome) continue;
                    sCinfDesk = d;
                    if (d.LotCurrent.ResortManager.IsCheckedIn(sCinfSim)) continue;  // prefer a resort the Sim is not checked in at
                    break;
                }
                if (sCinfDesk == null) throw new McpException("checkinnobody_force: no unattended front desk on a resort lot (needs Island Paradise and a resort in the world)");
                sCinfSim.InteractionQueue.CancelAllInteractions();
                Vector3 p = sCinfDesk.Position + sCinfDesk.ForwardVector * 2f;
                p.y = World.GetTerrainHeight(p.x, p.z);
                TerrainInteraction tp = new Terrain.TeleportMeHere.Definition(false).CreateInstance(Terrain.Singleton, sCinfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as TerrainInteraction;
                typeof(TerrainInteraction).GetField("Destination", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(tp, p);
                if (!sCinfSim.InteractionQueue.Add(tp)) throw new McpException("checkinnobody_force: the game refused Teleport Me Here");
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sCinfSim.FullName; r["desk"] = sCinfDesk.ObjectId.Value.ToString(); r["lot"] = sCinfDesk.LotCurrent.Name;
                return r;
            }
            if (sCinfSim == null || sCinfDesk == null) throw new McpException("checkinnobody_force: run op setup first");
            if (op == "trigger")
            {
                if (sCinfSim.LotCurrent != sCinfDesk.LotCurrent) throw new McpException("checkinnobody_force: the Sim is not on the desk's lot yet (wait longer after setup)");
                if (CinfAttended(sCinfDesk)) throw new McpException("checkinnobody_force: a clerk is at the desk now (rerun setup)");
                FieldInfo f = CinfTimeoutField();
                if (sCinfOldTimeout == null) sCinfOldTimeout = f.GetValue(null);
                f.SetValue(null, (float)a.Double("timeout", 3));
                FieldInfo single = sCinfOffLot.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("checkinnobody_force: AskToCheckInOffLot.Singleton not found");
                sCinfBase = (int[])CinfCounters().Clone();
                sCinfInst = def.CreateInstance(sCinfDesk, sCinfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!sCinfSim.InteractionQueue.Add(sCinfInst)) throw new McpException("checkinnobody_force: the game refused the check-in order");
                Dictionary<string, object> t = Util.Obj();
                t["pushed"] = true; t["timeout_min"] = f.GetValue(null);
                return t;
            }
            if (op != "read") throw new McpException("checkinnobody_force: op setup|trigger|read|undo");
            if (sCinfBase == null) throw new McpException("checkinnobody_force: run op trigger before read");
            int[] c = CinfCounters();
            int would = c[kCinfWould] - sCinfBase[kCinfWould], fix = c[kCinfFixed] - sCinfBase[kCinfFixed], err = c[kCinfErr] - sCinfBase[kCinfErr];
            bool running = sCinfInst != null && sCinfSim.InteractionQueue.HasInteraction(sCinfInst);
            bool attended = CinfAttended(sCinfDesk);
            bool? on = ModOn("checkinnobody");
            string verdict = err > 0 || running ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "checkinnobody force (switch " + (on == true ? "on" : "off") + "): check-in order of " + sCinfSim.FullName + " at the front desk of "
                + sCinfDesk.LotCurrent.Name + ": order still running " + running + ", clerk at the desk " + attended + "; silent timeouts " + would
                + ", notices " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30180"] = would; res["fixed_30181"] = fix; res["errors_30182"] = err;
            return res;
        }

        static bool CinfUndo()
        {
            bool restored = false;
            try { if (sCinfInst != null && sCinfSim != null && sCinfSim.InteractionQueue.HasInteraction(sCinfInst)) sCinfSim.InteractionQueue.CancelInteraction(sCinfInst, false); } catch (Exception) { }
            sCinfInst = null;
            if (sCinfOldTimeout != null) { CinfTimeoutField().SetValue(null, sCinfOldTimeout); sCinfOldTimeout = null; restored = true; }
            return restored;
        }
    }
}
