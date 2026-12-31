using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of RenoClientBody.cs (docs/12629). Forced: the job (a renovation at a townie's home, made with the game's own constructor), that it is
    // under way, and the loss of the body. Real: the new body (SimDescription.Instantiate) and the game's own test for "Complete Renovation".
    public static partial class Fixes
    {
        static Lot sRcbLot; static SimDescription sRcbWho; static InteriorDesigner.Renovation sRcbJob;

        static string RcbHandIn(Sim me)
        {
            MethodInfo m = typeof(InteriorDesigner).GetMethod("TestHelper", sRcbAny);
            try { return Sims3.Gameplay.Interactions.InteractionTestResult.Pass.Equals(m.Invoke(null, new object[] { me, sRcbLot, null, true, null })) ? "passes" : "refuses"; }
            catch (Exception ex) { return "fails with " + (ex.InnerException ?? ex).GetType().Name; }
        }
        static string RcbMake(Sim me)
        {
            if (!(me.Occupation is InteriorDesigner))
            {
                AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.InteriorDesigner, false, false);
                p.ForceAutomaticChange = true;
                me.AcquireOccupation(p);
            }
            InteriorDesigner job = me.Occupation as InteriorDesigner;
            if (job == null) return "no architect";
            FieldInfo jobs = typeof(Occupation).GetField("mJobs", sRcbAny);
            Dictionary<Lot, Job> all = jobs.GetValue(job) as Dictionary<Lot, Job>;
            if (all == null) { all = new Dictionary<Lot, Job>(); jobs.SetValue(job, all); }
            Lot last = sRcbLot; sRcbLot = null;
            if (last != null) all.Remove(last);
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || lot == last || lot.Household == null || lot.Household == Household.ActiveHousehold || !lot.IsResidentialLot || all.ContainsKey(lot)) continue;
                Sim c = null;
                foreach (Sim s in lot.Household.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAdult && s.Parent == null && !s.SimDescription.IsPregnant) { c = s; break; }
                if (c == null) continue;
                Type spec = typeof(InteriorDesigner).GetNestedType("RenovationCreationSpec", BindingFlags.NonPublic | BindingFlags.Public);
                object sp = spec.GetConstructor(new Type[] { typeof(InteriorDesigner), typeof(JobId), typeof(ulong) }).Invoke(new object[] { job, JobId.LivingRoomRedesign, lot.LotId });
                spec.GetField("PrimaryClient").SetValue(sp, c.SimDescription);
                sRcbJob = (InteriorDesigner.Renovation)typeof(InteriorDesigner.Renovation).GetConstructor(sRcbAny, null, new Type[] { spec }, null).Invoke(new object[] { sp });
                FieldInfo money = typeof(InteriorDesigner.Renovation).GetField("mBalance", sRcbAny);
                money.SetValue(sRcbJob, (int)money.GetValue(sRcbJob) - 1);  // money spent: under way
                typeof(Job).GetField("bMapTagEnabled", sRcbAny).SetValue(sRcbJob, true);
                all[lot] = sRcbJob;
                sRcbLot = lot; sRcbWho = c.SimDescription;
                string before = RcbHandIn(me);
                DiagLine("renoclientbody numbers: before the birthday handing in " + before);
                c.Destroy();
                return "client without a body, before that handing in passes: " + (before == "passes");
            }
            return "no home fits";
        }
        static string RcbForce(Sim me)
        {
            if (sRcbLot == null || sRcbWho == null) return "no job; verdict: SETUP";
            if (sRcbWho.CreatedSim != null) return "the old body is still there; verdict: SETUP";
            Sim now = sRcbWho.Instantiate(sRcbLot.EntryPoint());
            if (now == null) return "no new body; verdict: SETUP";
            bool same = sRcbJob.Client == now;
            string hand = RcbHandIn(me);
            return "the job knows the new body: " + same + ", handing in " + hand + "; verdict: " + (same && hand == "passes" ? "FIXED" : "BROKEN");
        }

        public static object RenoClientBodyCheck(string what)
        {
            string line = "renoclientbody " + what + " (switch " + (ShortcutOn("renoclientbody") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kRcbWould + "=" + (c[kRcbWould] > 0 ? 1 : 0) + ", done " + (kRcbWould + 1) + "=" + (c[kRcbWould + 1] > 0 ? 1 : 0) + ", errors " + (kRcbWould + 2) + "=" + c[kRcbWould + 2];
                else if (me == null) line += "no selected Sim";
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kRcbWould + i] = 0;
                    line += RcbMake(me);
                }
                else line += RcbForce(me);
            }
            catch (Exception ex) { line += "failed: " + (ex.InnerException ?? ex).GetType().Name + " " + (ex.InnerException ?? ex).Message; }
            DiagLine(line);
            return line;
        }
    }
}
