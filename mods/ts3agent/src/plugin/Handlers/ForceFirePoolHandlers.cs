using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/2367 (repros firesvcnull-force, reporeschedfire-force; op run prints "<switch> force
    // (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas). Both use a townie as the repoman and put
    // everything back before they return.
    public static partial class Handlers
    {
        const BindingFlags kFfpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FfpReact(GameObject nearestObjectOnFire, Route r);

        static void RegisterForceFirePool()
        {
            Dispatcher.Register("firesvcnull_force", FfpFireSvcNull);
            Dispatcher.Register("reporeschedfire_force", FfpRepoResched);
        }

        static object FfpFireSvcNull(Args a)
        {
            RequireLive();
            return FfpRun("firesvcnull", 16351, 12790);
        }

        static object FfpRepoResched(Args a)
        {
            RequireLive();
            return FfpRun("reporeschedfire", 12792, 12791);
        }

        static object FfpRun(string sw, int wouldSlot, int fixedSlot)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 16352) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (Repoman.Instance == null) throw new McpException("this town has no repoman service");
            int w = c[wouldSlot], f = c[fixedSlot], e = c[12794];
            bool bug;
            string what = sw == "firesvcnull" ? FfpVisitOver(out bug) : FfpSecondVisit(out bug);
            int would = c[wouldSlot] - w, fixd = c[fixedSlot] - f, err = c[12794] - e;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static Sim FfpTownie()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsEP11Bot
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.Household != null && !s.Household.IsServiceNpcHousehold && !s.IsSleeping && s.Parent == null
                    && ServiceSituation.FindServiceSituationInvolving(s) == null)
                    return s;
            throw new McpException("no townie without a job for the town in the world");
        }

        // A repoman reacts to a fire that is out by the time he looks (no burning object found), and his visit is over too.
        static string FfpVisitOver(out bool bug)
        {
            Sim s = FfpTownie();
            InteractionInstance i = FireSource.ReactToFire.Singleton.CreateInstance(Sims3.Gameplay.Core.Mailbox.GetMailboxOnLot(Sim.ActiveActor.LotHome), s, new InteractionPriority(InteractionPriorityLevel.Fire), false, true);
            FfpReact react = (FfpReact)Delegate.CreateDelegate(typeof(FfpReact), i, typeof(FireSource.ReactToFire).GetMethod("DoHumanReactions", kFfpAll));  // bind-ok: EA's concrete method
            string threw = "nothing";
            s.SimDescription.Service = Repoman.Instance;
            try { react(null, null); }
            catch (Exception e) { threw = e.GetType().Name; }
            finally { s.SimDescription.Service = null; }
            bug = threw == "NullReferenceException";
            return s.FullName + " as a repoman without a visit reacts to a fire: thrown " + threw;
        }

        // The second visit after a fire put off the first one, and it burns again.
        static string FfpSecondVisit(out bool bug)
        {
            Lot lot = Sim.ActiveActor.LotHome;
            Sim s = FfpTownie();
            Fire fire = null;
            for (int k = 0; k < 60 && fire == null; k++) fire = FireManager.AddFire(lot.GetRandomPosition(false, true), true);
            if (fire == null || lot.FireManager.NoFire) throw new McpException("no fire on the home lot");
            RepomanSituation visit = null;
            try
            {
                visit = new RepomanSituation(Repoman.Instance, lot, s, 0);
                s.SimDescription.Service = Repoman.Instance;
                typeof(RepomanSituation).GetField("mbRescheduledVisit", kFfpAll).SetValue(visit, true);
                visit.SetState(new RepomanSituation.RepoWithRegularRouting(visit));
                bug = !(visit.Child is RepomanSituation.Leave);
                return "second visit of " + s.FullName + " while it burns: he is now in " + (visit.Child == null ? "nothing" : visit.Child.GetType().Name) + (bug ? ", with nothing to do and no way out" : ", on his way");
            }
            finally
            {
                fire.Destroy();
                if (visit != null) visit.EndService();
                s.SimDescription.Service = null;
            }
        }
    }
}
