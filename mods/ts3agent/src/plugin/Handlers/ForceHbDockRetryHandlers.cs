using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hbdockretry_force (repro hbdockretry-force, docs/2652): EA's Gangway.EnableDockingFootprint gives up after one push when a
    // Sim stays on the docking footprint. Forced on the undock side (Houseboat.LeavePort runs the same step while Docked), so the
    // boat never has to be sailed out first.
    //   {op: "setup"}   picks a Docked houseboat with a port gangway, a teen-or-older Sim of its household (the driver) and an
    //                   NPC outside that household (the blocker); remembers them and the counters.
    //   {op: "trigger"} the blocker: queue cancelled, autonomy off (the agent's tracked autonomy command), placed on the docking
    //                   footprint (EA's Queries.GetSimsIntersectingFootprint must list it) and given EA's StartPushImmunity, so
    //                   EA's push cannot move it. Then EA's FreezeHouseboatMovement (so the boat never actually undocks) and
    //                   EA's Helm.AbandonPort pushed on the driver: LeavePort runs the footprint step and fails once.
    //   {op: "release"} EA's StopPushImmunity on the blocker: the next retry's EA push can move it.
    //   {op: "cancel"}  the driver gets ExitReason.CanceledByScript: the frozen LeavePort ends (boat stays Docked).
    //   {op: "read"}    line "hbdockretry force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = EA's single try failed (would up); FIXED = a retry cleared the footprint (left up).
    //   {op: "undo"}    puts the remembered port back if Abandon Port dropped it, autonomy back on for the blocker.
    public static partial class Handlers
    {
        static void RegisterForceHbDockRetry() { Dispatcher.Register("hbdockretry_force", ForceHbDockRetry); }

        static Houseboat sHdfBoat;
        static Gangway sHdfPort;
        static Sim sHdfDriver, sHdfBlocker;
        static int[] sHdfBase;
        const uint kHdfFootprint = 1263281558u; // the gangway's docking footprint (EA's Gangway.EnableDockingFootprint)
        const int kHdfDocked = 28720, kHdfLeft = 28721, kHdfWould = 28722, kHdfErr = 28723, kHdfGaveUp = 28724, kHdfRetries = 28727;

        static int[] HdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHdfRetries) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Helm HdfHelm(Houseboat hb)
        {
            Lot l = hb.GetHouseboatLot();
            if (l == null) return null;
            foreach (Helm h in Sims3.Gameplay.Queries.GetObjects<Helm>())
                if (h != null && !h.HasBeenDestroyed && h.LotCurrent == l) return h;
            return null;
        }

        static bool HdfOnFootprint(Gangway g, Sim s)
        {
            foreach (Sim x in Sims3.Gameplay.Queries.GetSimsIntersectingFootprint(g.ObjectId, kHdfFootprint, 0.123f))
                if (x == s) return true;
            return false;
        }

        static object ForceHbDockRetry(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sHdfBoat = null; sHdfPort = null; sHdfDriver = null; sHdfBlocker = null;
                foreach (Houseboat hb in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                {
                    if (hb == null || hb.HasBeenDestroyed || hb.CurrentStatus != Houseboat.Status.Docked || hb.GetPortGangway() == null) continue;
                    Lot l = hb.GetHouseboatLot();
                    if (l == null || l.Household == null || HdfHelm(hb) == null) continue;
                    foreach (Sim s in l.Household.Sims)
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription.TeenOrAbove) { sHdfDriver = s; break; }
                    if (sHdfDriver != null) { sHdfBoat = hb; sHdfPort = hb.GetPortGangway(); break; }
                }
                if (sHdfDriver == null) throw new McpException("hbdockretry_force: no Docked houseboat with a port and an instantiated household Sim");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    if (s.Household == sHdfDriver.Household || (s.Household != null && s.Household == Sims3.Gameplay.CAS.Household.ActiveHousehold)) continue;
                    sHdfBlocker = s; break;
                }
                if (sHdfBlocker == null) throw new McpException("hbdockretry_force: no NPC to stand on the gangway");
                sHdfBase = (int[])HdfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["driver"] = sHdfDriver.FullName; r["blocker"] = sHdfBlocker.FullName;
                return r;
            }
            if (sHdfBoat == null || sHdfBase == null) throw new McpException("hbdockretry_force: run op setup first");
            if (op == "trigger")
            {
                Helm helm = HdfHelm(sHdfBoat);
                if (helm == null) throw new McpException("hbdockretry_force: the boat's helm is gone");
                sHdfBlocker.InteractionQueue.CancelAllInteractions();
                AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", sHdfBlocker.SimDescription.SimDescriptionId.ToString() }, { "enabled", false } }));
                bool on = false;
                // the gangway's own point and slot first, then a grid around it (in the first runs neither of the two was on the footprint)
                List<Vector3> spots = new List<Vector3> { sHdfPort.Position, sHdfPort.GetPositionOfSlot(Slot.RoutingSlot_0) };
                for (int ring = 1; ring <= 14; ring++)
                    for (int x = -ring; x <= ring; x++)
                        for (int z = -ring; z <= ring; z++)
                            if (Math.Max(Math.Abs(x), Math.Abs(z)) == ring) spots.Add(sHdfPort.Position + new Vector3(x, 0f, z));
                foreach (Vector3 p in spots)
                {
                    sHdfBlocker.SetPosition(p);
                    if (HdfOnFootprint(sHdfPort, sHdfBlocker)) { on = true; break; }
                }
                sHdfBlocker.SimRoutingComponent.StartPushImmunity(60f);
                sHdfBase = (int[])HdfCounters().Clone();
                sHdfBoat.FreezeHouseboatMovement();
                sHdfDriver.InteractionQueue.CancelAllInteractions();
                bool added = sHdfDriver.InteractionQueue.Add(Helm.AbandonPort.Singleton.CreateInstance(helm, sHdfDriver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                Dictionary<string, object> t = Util.Obj(); t["blocker_on_footprint"] = on; t["pushed"] = added; return t;
            }
            if (op == "release")
            {
                sHdfBlocker.SimRoutingComponent.StopPushImmunity();
                Dictionary<string, object> rl = Util.Obj(); rl["released"] = true; return rl;
            }
            if (op == "cancel")
            {
                sHdfDriver.AddExitReason(ExitReason.CanceledByScript);
                Dictionary<string, object> k = Util.Obj(); k["cancelled"] = true; return k;
            }
            if (op == "undo")
            {
                bool put = false;
                if (!sHdfBoat.HasBeenDestroyed && sHdfPort != null && !sHdfPort.HasBeenDestroyed && sHdfBoat.GetPortGangway() != sHdfPort
                    && sHdfBoat.CurrentStatus == Houseboat.Status.Docked && (sHdfPort.GetHouseboat() == null || sHdfPort.GetHouseboat() == sHdfBoat))
                {
                    sHdfBoat.SetPortGangway(sHdfPort);
                    sHdfBoat.RefreshReturnToPortButton();
                    put = true;
                }
                if (sHdfBlocker != null && !sHdfBlocker.HasBeenDestroyed)
                {
                    sHdfBlocker.SimRoutingComponent.StopPushImmunity();
                    AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", sHdfBlocker.SimDescription.SimDescriptionId.ToString() }, { "enabled", true } }));
                }
                Dictionary<string, object> u = Util.Obj(); u["port_put_back"] = put; return u;
            }
            if (op != "read") throw new McpException("hbdockretry_force: op setup|trigger|release|cancel|read|undo");
            int[] c = HdfCounters();
            int would = c[kHdfWould] - sHdfBase[kHdfWould], left = c[kHdfLeft] - sHdfBase[kHdfLeft] + c[kHdfDocked] - sHdfBase[kHdfDocked];
            int err = c[kHdfErr] - sHdfBase[kHdfErr], gaveUp = c[kHdfGaveUp] - sHdfBase[kHdfGaveUp], tries = c[kHdfRetries] - sHdfBase[kHdfRetries];
            bool? sw = ModOn("hbdockretry");
            string verdict = err > 0 ? "NOBUG" : would > 0 && left == 0 && tries == 0 ? "BROKEN" : left > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hbdockretry force (switch " + (sw == true ? "on" : "off") + "): driver " + sHdfDriver.FullName + ", blocker " + sHdfBlocker.FullName
                + "; would " + would + ", cleared after retry " + left + ", retries " + tries + ", gave up " + gaveUp + ", errors " + err + "; verdict: " + verdict;
            res["would_28722"] = would; res["fixed_28720_28721"] = left; res["errors_28723"] = err;
            return res;
        }
    }
}
