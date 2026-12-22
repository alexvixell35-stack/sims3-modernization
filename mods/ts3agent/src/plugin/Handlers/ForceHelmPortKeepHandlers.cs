using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // helmportkeep_force (repro helmportkeep-force, docs/2650): EA's Helm.AbandonPort.Run unsets the port even when
    // Houseboat.LeavePort failed and the boat is still Docked.
    //   {op: "setup"}   picks a Docked houseboat with a port gangway and an instantiated teen-or-older Sim of its
    //                   household; remembers boat, gangway, Sim and the counters.
    //   {op: "trigger"} EA's Houseboat.FreezeHouseboatMovement (the 15-minute freeze a gangway crossing sets), then the Sim's
    //                   queue is cancelled and EA's Helm.AbandonPort is pushed: LeavePort now waits in WaitForSafeToRoute.
    //   {op: "cancel"}  the Sim gets ExitReason.CanceledByScript, the wait loop's own exit: LeavePort returns false, Docked.
    //   {op: "read"}    line "helmportkeep force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = boat still Docked, port gone, would up; FIXED = boat still Docked, same port, kept up.
    //   {op: "undo"}    puts the remembered port back with EA's SetPortGangway if the boat lost it (off arm).
    public static partial class Handlers
    {
        static void RegisterForceHelmPortKeep() { Dispatcher.Register("helmportkeep_force", ForceHelmPortKeep); }

        static Houseboat sHpfBoat;
        static Gangway sHpfPort;
        static Sim sHpfSim;
        static int[] sHpfBase;
        const int kHpfAbandon = 108012, kHpfMove = 108013, kHpfWould = 108014, kHpfErr = 108015, kHpfTaken = 108016;

        static int[] HpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHpfTaken) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Helm HpfHelm(Houseboat hb)
        {
            Lot l = hb.GetHouseboatLot();
            if (l == null) return null;
            foreach (Helm h in Sims3.Gameplay.Queries.GetObjects<Helm>())
                if (h != null && !h.HasBeenDestroyed && h.LotCurrent == l) return h;
            return null;
        }

        static object ForceHelmPortKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sHpfBoat = null; sHpfPort = null; sHpfSim = null;
                int boats = 0;
                foreach (Houseboat hb in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                {
                    if (hb == null || hb.HasBeenDestroyed || hb.CurrentStatus != Houseboat.Status.Docked || hb.GetPortGangway() == null) continue;
                    boats++;
                    Lot l = hb.GetHouseboatLot();
                    Helm helm = HpfHelm(hb);
                    if (l == null || l.Household == null || helm == null) continue;
                    foreach (Sim s in l.Household.Sims)
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.TeenOrAbove) continue;
                        sHpfBoat = hb; sHpfPort = hb.GetPortGangway(); sHpfSim = s;
                        break;
                    }
                    if (sHpfSim != null) break;
                }
                if (sHpfSim == null) throw new McpException("helmportkeep_force: no Docked houseboat with a port and an instantiated household Sim (" + boats + " docked boats)");
                sHpfBase = (int[])HpfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sHpfSim.FullName; r["port"] = sHpfPort.LotCurrent != null ? sHpfPort.LotCurrent.Name : "?";
                return r;
            }
            if (sHpfBoat == null || sHpfBase == null) throw new McpException("helmportkeep_force: run op setup first");
            if (op == "undo")
            {
                bool put = false;
                if (!sHpfBoat.HasBeenDestroyed && sHpfPort != null && !sHpfPort.HasBeenDestroyed && sHpfBoat.GetPortGangway() != sHpfPort
                    && (sHpfPort.GetHouseboat() == null || sHpfPort.GetHouseboat() == sHpfBoat))
                {
                    sHpfBoat.SetPortGangway(sHpfPort);
                    sHpfBoat.RefreshReturnToPortButton();
                    put = true;
                }
                Dictionary<string, object> u = Util.Obj(); u["port_put_back"] = put; return u;
            }
            if (op == "trigger")
            {
                Helm helm = HpfHelm(sHpfBoat);
                if (helm == null) throw new McpException("helmportkeep_force: the boat's helm is gone");
                sHpfBase = (int[])HpfCounters().Clone();
                sHpfBoat.FreezeHouseboatMovement();
                sHpfSim.InteractionQueue.CancelAllInteractions();
                bool added = sHpfSim.InteractionQueue.Add(Helm.AbandonPort.Singleton.CreateInstance(helm, sHpfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                Dictionary<string, object> t = Util.Obj(); t["pushed"] = added; return t;
            }
            if (op == "cancel")
            {
                InteractionInstance cur = sHpfSim.InteractionQueue.GetCurrentInteraction();
                bool waiting = cur is Helm.AbandonPort;
                sHpfSim.AddExitReason(ExitReason.CanceledByScript);
                Dictionary<string, object> k = Util.Obj(); k["was_in_abandon_port"] = waiting; return k;
            }
            if (op != "read") throw new McpException("helmportkeep_force: op setup|trigger|cancel|read|undo");
            int[] c = HpfCounters();
            int would = c[kHpfWould] - sHpfBase[kHpfWould], kept = c[kHpfAbandon] - sHpfBase[kHpfAbandon] + c[kHpfMove] - sHpfBase[kHpfMove];
            int err = c[kHpfErr] - sHpfBase[kHpfErr], taken = c[kHpfTaken] - sHpfBase[kHpfTaken];
            bool docked = sHpfBoat.CurrentStatus == Houseboat.Status.Docked;
            Gangway now = sHpfBoat.GetPortGangway();
            bool lost = now != sHpfPort;
            bool? on = ModOn("helmportkeep");
            string verdict = err > 0 || !docked ? "NOBUG" : lost && would > 0 && kept == 0 ? "BROKEN" : !lost && kept > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "helmportkeep force (switch " + (on == true ? "on" : "off") + "): " + sHpfSim.FullName + ", boat " + (docked ? "Docked" : sHpfBoat.CurrentStatus.ToString())
                + ", port " + (now == null ? "none" : lost ? "changed" : "kept") + "; would " + would + ", kept " + kept + ", taken " + taken + ", errors " + err + "; verdict: " + verdict;
            res["would_28702"] = would; res["kept_28700_28701"] = kept; res["errors_28703"] = err;
            return res;
        }
    }
}
