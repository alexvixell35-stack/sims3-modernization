using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for ts3fixes takenaging (docs/2514): SocialWorkerChildAbuseSituation.WaitToRoute.Init takes every Sim to
    // collect out of AgingManager (AgingState.DeathTransitionStarted) and nothing ever adds them back.
    // takenaging_force {op: "setup"|"trigger"|"read"}:
    //   setup    an NPC child (known non-active household, not selectable or selected, instantiated, aging on and listed in
    //            AgingManager) and a free NPC adult as the social worker; EA's targeted constructor
    //            SocialWorkerChildAbuseSituation(service, child's home lot, [child], worker, 0, null): TargetedInit, then
    //            WaitToRoute.Init freezes the child (EA's own code, the hooked Init).
    //   trigger  EA's Situation.Exit() on the visit (CleanUp, the hooked method), as at any end of the visit.
    //   read     "line" = "takenaging force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas; a child
    //            still left out is then given back with EA's AgingManager.AddSimDescription so the NPC ages again.
    // BROKEN: the child is not in AgingManager after the visit; FIXED: it is.
    public static partial class Handlers
    {
        static void RegisterForceTakenAging()
        {
            Dispatcher.Register("takenaging_force", ForceTakenAging);
        }

        static readonly int[] sFtaSlots = { 14280, 13280, 13282 };  // would, fixed, errors
        static SimDescription sFtaKid;
        static SocialWorkerChildAbuseSituation sFtaSit;
        static bool sFtaFrozen, sFtaEnded;
        static int[] sFtaBase;

        static int[] FtaCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static IList FtaStates()
        {
            FieldInfo f = typeof(AgingManager).GetField("AgingStates", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return AgingManager.Singleton != null && f != null ? f.GetValue(AgingManager.Singleton) as IList : null;
        }

        static bool FtaNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && !s.IsSelectable && s != PlumbBob.SelectedActor
                && s.Household != null && s.Household != Household.ActiveHousehold && s.Household != Household.NpcHousehold
                && s.Service == null && ServiceSituation.FindServiceSituationInvolving(s) == null;
        }

        static object ForceTakenAging(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            IList states = FtaStates();
            if (states == null) throw new McpException("takenaging_force: no AgingManager.AgingStates");
            if (op == "setup")
            {
                Type tSw = typeof(SocialWorkerChildAbuseSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse");  // internal class
                PropertyInfo pInst = tSw != null ? tSw.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                Service service = pInst != null ? pInst.GetValue(null, null) as Service : null;
                if (service == null) throw new McpException("takenaging_force: no SocialWorkerChildAbuse service in this world");
                Sim kid = null, worker = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (!FtaNpc(s)) continue;
                    SimDescription d = s.SimDescription;
                    if (kid == null && d.IsHuman && d.Child && d.AgingEnabled && d.AgingState != null && states.Contains(d.AgingState) && s.LotHome != null) kid = s;
                    else if (worker == null && d.IsHuman && d.YoungAdultOrAbove) worker = s;
                    if (kid != null && worker != null) break;
                }
                if (kid == null || worker == null) throw new McpException("takenaging_force: need an instantiated NPC child with aging on and a free NPC adult");
                if (worker.Household == kid.Household) throw new McpException("takenaging_force: child and worker in one household");
                sFtaKid = kid.SimDescription; sFtaEnded = false;
                int[] c = FtaCounters();
                sFtaBase = new int[sFtaSlots.Length];
                for (int i = 0; i < sFtaSlots.Length; i++) sFtaBase[i] = c != null && c.Length > sFtaSlots[i] ? c[sFtaSlots[i]] : 0;
                sFtaSit = new SocialWorkerChildAbuseSituation(service, kid.LotHome, new List<ObjectGuid>(new ObjectGuid[] { kid.ObjectId }), worker, 0, null);
                sFtaFrozen = !states.Contains(sFtaKid.AgingState);
                if (!sFtaFrozen || sFtaSit.SituationExited)
                    throw new McpException("takenaging_force: EA's visit did not freeze " + kid.FullName + " (exited " + sFtaSit.SituationExited + ")");
                r["line"] = "takenaging force setup: visit for " + kid.FullName + " on " + kid.LotHome.Name + " by " + worker.FullName + ", child out of AgingManager";
                return r;
            }
            if (sFtaSit == null) throw new McpException("takenaging_force: run op setup first");
            if (op == "trigger")
            {
                sFtaSit.Exit();
                sFtaEnded = true;
                r["line"] = "takenaging force trigger: visit ended (exited " + sFtaSit.SituationExited + ")";
                return r;
            }
            if (!sFtaEnded) throw new McpException("takenaging_force: run op trigger first");
            bool? on = ModOn("takenaging");
            bool back = sFtaKid.AgingState != null && states.Contains(sFtaKid.AgingState);
            string verdict = back ? "FIXED" : sFtaFrozen ? "BROKEN" : "NOBUG";
            int[] cc = FtaCounters();
            string[] names = { "would", "fixed", "errors" };
            string deltas = "";
            for (int i = 0; i < sFtaSlots.Length; i++)
            {
                int d = (cc != null && cc.Length > sFtaSlots[i] ? cc[sFtaSlots[i]] : 0) - sFtaBase[i];
                r[names[i] + "_delta"] = d;
                deltas += (i > 0 ? ", " : "") + names[i] + " " + sFtaSlots[i] + " +" + d;
            }
            r["line"] = "takenaging force (switch " + (on == true ? "on" : "off") + "): visit ended, child " + sFtaKid.FullName
                + (back ? " back in AgingManager" : " still out of AgingManager") + "; " + deltas + "; verdict: " + verdict;
            if (!back && sFtaKid.IsValidDescription && !sFtaKid.IsDead) AgingManager.Singleton.AddSimDescription(sFtaKid);  // the NPC ages again
            sFtaSit = null;
            return r;
        }
    }
}
