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
    // Forced repro for ts3fixes socialteen (docs/2516): SocialWorkerChildAbuseSituation.VerifyChildren drops a Sim who is
    // no longer a child from mChildAndBelowSims only; mSimsToCollect keeps him, so he is taken with the others.
    // socialteen_force {op: "setup"|"trigger"|"read"}:
    //   setup    an NPC child and an NPC teen (known non-active households, not selectable or selected, instantiated) and a
    //            free NPC adult as the worker; EA's targeted constructor SocialWorkerChildAbuseSituation(service, the
    //            child's home lot, [child, teen], worker, 0, null): both on mSimsToCollect, as for a child who aged up
    //            to teen during the visit's wait.
    //   trigger  EA's VerifyChildren() (the hooked method; EA calls it on arrival).
    //   read     "line" = "socialteen force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas, then EA's
    //            Exit() on the visit and AgingManager.AddSimDescription for the Sims EA's WaitToRoute froze.
    // BROKEN: the teen is still on mSimsToCollect; FIXED: he was taken off and the child stays on it.
    public static partial class Handlers
    {
        static void RegisterForceSocialTeen()
        {
            Dispatcher.Register("socialteen_force", ForceSocialTeen);
        }

        static readonly int[] sFstSlots = { 14300, 13300, 13303 };  // would, fixed, errors
        static SocialWorkerChildAbuseSituation sFstSit;
        static Sim sFstKid, sFstTeen;
        static bool sFstVerified, sFstAnswer;
        static int[] sFstBase;

        static int[] FstCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static bool FstNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && !s.IsSelectable
                && s != PlumbBob.SelectedActor && s.Household != null && s.Household != Household.ActiveHousehold && s.Household != Household.NpcHousehold
                && s.Service == null && ServiceSituation.FindServiceSituationInvolving(s) == null;
        }

        static List<Sim> FstCollect()
        {
            FieldInfo f = typeof(SocialWorkerChildAbuseSituation).GetField("mSimsToCollect", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return f != null && sFstSit != null ? f.GetValue(sFstSit) as List<Sim> : null;
        }

        static object ForceSocialTeen(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Type tSw = typeof(SocialWorkerChildAbuseSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse");  // internal class
                PropertyInfo pInst = tSw != null ? tSw.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                Service service = pInst != null ? pInst.GetValue(null, null) as Service : null;
                if (service == null) throw new McpException("socialteen_force: no SocialWorkerChildAbuse service in this world");
                Sim kid = null, teen = null, worker = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (!FstNpc(s)) continue;
                    SimDescription d = s.SimDescription;
                    if (kid == null && d.Child && s.LotHome != null) kid = s;
                    else if (teen == null && d.Teen) teen = s;
                }
                // a worker from the home of the child or the teen would be one of the visit's own household Sims
                if (kid != null && teen != null)
                    foreach (Sim s in LotManager.Actors)
                        if (FstNpc(s) && s.SimDescription.YoungAdultOrAbove && s.Household != kid.Household && s.Household != teen.Household) { worker = s; break; }
                if (kid == null || teen == null || worker == null) throw new McpException("socialteen_force: need an NPC child, an NPC teen and a free NPC adult from another home");
                sFstKid = kid; sFstTeen = teen; sFstVerified = false;
                int[] c = FstCounters();
                sFstBase = new int[sFstSlots.Length];
                for (int i = 0; i < sFstSlots.Length; i++) sFstBase[i] = c != null && c.Length > sFstSlots[i] ? c[sFstSlots[i]] : 0;
                sFstSit = new SocialWorkerChildAbuseSituation(service, kid.LotHome, new List<ObjectGuid>(new ObjectGuid[] { kid.ObjectId, teen.ObjectId }), worker, 0, null);
                List<Sim> l = FstCollect();
                if (sFstSit.SituationExited || l == null || !l.Contains(teen) || !l.Contains(kid))
                    throw new McpException("socialteen_force: EA's visit does not hold the child and the teen on mSimsToCollect");
                r["line"] = "socialteen force setup: visit on " + kid.LotHome.Name + " to collect a child and a teen";
                return r;
            }
            if (sFstSit == null) throw new McpException("socialteen_force: run op setup first");
            if (op == "trigger")
            {
                sFstAnswer = sFstSit.VerifyChildren();
                sFstVerified = true;
                r["line"] = "socialteen force trigger: VerifyChildren answered " + sFstAnswer;
                return r;
            }
            if (!sFstVerified) throw new McpException("socialteen_force: run op trigger first");
            bool? on = ModOn("socialteen");
            List<Sim> left = FstCollect();
            bool teenOn = left != null && left.Contains(sFstTeen), kidOn = left != null && left.Contains(sFstKid);
            string verdict = teenOn ? "BROKEN" : kidOn ? "FIXED" : "NOBUG";
            int[] cc = FstCounters();
            string[] names = { "would", "fixed", "errors" };
            string deltas = "";
            for (int i = 0; i < sFstSlots.Length; i++)
            {
                int d = (cc != null && cc.Length > sFstSlots[i] ? cc[sFstSlots[i]] : 0) - sFstBase[i];
                r[names[i] + "_delta"] = d;
                deltas += (i > 0 ? ", " : "") + names[i] + " " + sFstSlots[i] + " +" + d;
            }
            r["line"] = "socialteen force (switch " + (on == true ? "on" : "off") + "): after VerifyChildren (" + sFstAnswer + ") teen "
                + (teenOn ? "still on" : "off") + " the collect list, child " + (kidOn ? "on" : "off") + " it; " + deltas + "; verdict: " + verdict;
            // put things back: end the visit, and list the two NPCs in AgingManager again (EA's WaitToRoute took them out)
            if (!sFstSit.SituationExited) sFstSit.Exit();
            FieldInfo fs = typeof(AgingManager).GetField("AgingStates", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            IList states = AgingManager.Singleton != null && fs != null ? fs.GetValue(AgingManager.Singleton) as IList : null;
            foreach (Sim s in new Sim[] { sFstKid, sFstTeen })
            {
                SimDescription d = s.SimDescription;
                if (states != null && d != null && d.IsValidDescription && !d.IsDead && d.AgingEnabled && d.AgingState != null && !states.Contains(d.AgingState))
                    AgingManager.Singleton.AddSimDescription(d);
            }
            sFstSit = null;
            return r;
        }
    }
}
