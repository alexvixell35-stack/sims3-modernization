using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Sims at work who stop working after a reset (docs/12610). Two switches, ON by default (EA bug fixes). No tuning change.
    //   resetjobdrive [120940-120942] what makes a maid clean or a bartender tend the bar is one of her motives. Motives.RecreateMotives (the
    //     resetSim command, reset mods) removes every motive and makes only the ordinary ones again. After it, the motives of the job a
    //     Sim is at are made again, and the needs that were frozen for the job are frozen again at the value they had.
    //   resetworker [120944-120946] the resetSim command deletes every Sim without a home, which is every service Sim, and sends a worker who
    //     has a home away from work. A Sim at work is reset where she stands instead. After any reset at work, a role Sim (bartender,
    //     bouncer, merchant) gets the start of her role again, as EA gives it when the shift begins.
    // Hooks: Commands.ResetSim; shared with SeasonListenerLeak.cs (RecreateMotives) and ServiceLeave.cs (SituationComponent.OnReset).
    // Checks: ServiceResetChecks.cs.
    public static partial class Fixes
    {
        const int kSrDrive = 120940, kSrWorker = 120944;

        // every motive a service situation creates for its worker (Sims3.Gameplay.Services)
        static readonly CommodityKind[] sSrJob = new CommodityKind[] {
            CommodityKind.BeMaid, CommodityKind.BeRepairman, CommodityKind.BeButler, CommodityKind.BeBartender, CommodityKind.BeDancer,
            CommodityKind.BeTimeTraveler, CommodityKind.BeResortMaintenance, CommodityKind.RolePerformObjectService,
            CommodityKind.LookAfterBabyOrToddler, CommodityKind.LookAfterChild, CommodityKind.BabysitterClean };
        static readonly CommodityKind[] sSrNeeds = new CommodityKind[] {
            CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social,
            CommodityKind.Temperature, CommodityKind.BatteryPower, CommodityKind.Maintenence };

        static void ApplyServiceReset()
        {
            Patch(typeof(Commands), "ResetSim", new Type[] { typeof(object[]) }, typeof(ResetWorkerHook), "ResetHook", "ResetOrig");
        }

        static Role SrRole(Sim s)
        {
            Role r = s == null || s.SimDescription == null ? null : s.SimDescription.AssignedRole;
            return r != null && r.IsActive && r.SimInRole == s ? r : null;
        }

        static ServiceSituation SrService(Sim s)
        {
            ServiceSituation v = s == null ? null : ServiceSituation.FindServiceSituationInvolving(s);
            return v != null && v.Worker == s && !v.SituationExited ? v : null;
        }

        internal static bool SrAtWork(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && !s.IsSelectable && (SrRole(s) != null || SrService(s) != null);
        }

        // ---- resetjobdrive: called around Motives.RecreateMotives (SeasonListenerLeak.cs) ----
        internal static CommodityKind[] SrJobBefore(Motives m, Sim s)
        {
            try
            {
                if (!SrAtWork(s)) return null;
                List<CommodityKind> had = new List<CommodityKind>();
                for (int i = 0; i < sSrJob.Length; i++) if (m.HasMotive(sSrJob[i])) had.Add(sSrJob[i]);
                Role r = SrRole(s);
                if (r != null && r.Data != null)
                    foreach (CommodityKind k in r.Data.Motives) if (m.HasMotive(k) && !had.Contains(k)) had.Add(k);
                return had.ToArray();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrDrive + 2]++; return null; }
        }

        // the values of the frozen needs, NaN for a need that is not frozen
        internal static float[] SrFrozenBefore(Motives m, CommodityKind[] job)
        {
            if (job == null) return null;
            float[] v = new float[sSrNeeds.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Motive x = m.GetMotive(sSrNeeds[i]);
                v[i] = x != null && !x.HasDecay ? x.Value : float.NaN;
            }
            return v;
        }

        internal static void SrAfter(Motives m, Sim s, CommodityKind[] job, float[] frozen)
        {
            if (job == null || frozen == null) return;
            try
            {
                int[] c = PatchCounters();
                bool lost = false;
                for (int i = 0; i < job.Length; i++) if (!m.HasMotive(job[i])) lost = true;
                if (!lost) return;
                if (!ShortcutOn("resetjobdrive")) { c[kSrDrive]++; return; }
                for (int i = 0; i < job.Length; i++) m.CreateMotive(job[i]);  // EA's own: does nothing when it is there
                for (int i = 0; i < frozen.Length; i++)
                {
                    if (float.IsNaN(frozen[i]) || !m.HasMotive(sSrNeeds[i])) continue;
                    m.SetValue(sSrNeeds[i], frozen[i]);
                    m.SetDecay(sSrNeeds[i], false);
                }
                c[kSrDrive + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrDrive + 2]++; }
        }

        // ---- resetworker ----
        public class ResetWorkerHook
        {
            public static int ResetHook(object[] parameters)
            {
                int done = 0;
                try { done = SrResetCommand(parameters); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrWorker + 2]++; done = 0; }
                return done > 0 ? done : ResetOrig(parameters);
            }
            public static int ResetOrig(object[] parameters) { return 0; }
        }

        // EA's command for the Sims it means, when one of them is at work; 0 = nobody is, EA's own code runs.
        static int SrResetCommand(object[] parameters)
        {
            if (parameters == null) return 0;
            string[] words = new string[parameters.Length];
            for (int i = 0; i < words.Length; i++) words[i] = parameters[i] == null ? "" : parameters[i].ToString();
            string name = string.Join(" ", words).ToLower();
            if (name.Length == 0) return 0;
            List<Sim> meant = new List<Sim>();
            bool work = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (name == "*" || (s.Name != null && s.Name.ToLower() == name)) { meant.Add(s); work |= SrAtWork(s); }
            if (!work) return 0;
            int[] c = PatchCounters();
            if (!ShortcutOn("resetworker")) { c[kSrWorker]++; return 0; }
            foreach (Sim s in meant)
            {
                try
                {
                    Sims3.Gameplay.ActorSystems.OccultImaginaryFriend f;
                    if (SrAtWork(s))
                    {
                        s.Autonomy.Motives.RecreateMotives(s);
                        s.SetObjectToReset();
                        c[kSrWorker + 1]++;
                    }
                    else if (s.LotHome == null && !(Sims3.Gameplay.ActorSystems.OccultImaginaryFriend.TryGetOccultFromSim(s, out f) && !f.IsReal)) s.Destroy();
                    else
                    {
                        s.AttemptToPutInSafeLocation(true);
                        s.Autonomy.Motives.RecreateMotives(s);
                        s.SetObjectToReset();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSrWorker + 2]++; }
            }
            return meant.Count;
        }

        // a minute after a reset at work a role Sim gets what EA pushes at the start of the shift. Not at once: the bar still names her
        // as its bartender then, and refuses her (BarAdvanced.Tend's test).
        class SrAgain
        {
            readonly Sim mSim;
            public SrAgain(Sim s) { mSim = s; }
            public void Go()
            {
                try
                {
                    Role r = SrAtWork(mSim) ? SrRole(mSim) : null;
                    if (r == null || r.RoleGivingObject == null || mSim.InteractionQueue == null) return;
                    foreach (Sims3.Gameplay.Interactions.InteractionInstance i in mSim.InteractionQueue.InteractionList)
                        if (i != null && i.Target == r.RoleGivingObject) return;  // she is at it already
                    r.RoleGivingObject.PushRoleStartingInteraction(mSim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrWorker + 2]++; }
            }
        }

        // called by the reset hook (ServiceLeave.cs)
        internal static void SrBackToRole(SituationComponent comp)
        {
            try
            {
                if (comp == null || sSlActor == null || !ShortcutOn("resetworker")) return;
                Sim s = sSlActor.GetValue(comp) as Sim;
                if (SrRole(s) == null || !SrAtWork(s)) return;
                Sims3.Gameplay.Utilities.AlarmManager.Global.AddAlarm(1f, Sims3.Gameplay.Utilities.TimeUnit.Minutes, new SrAgain(s).Go, "Back to work after a reset", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, s);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrWorker + 2]++; }
        }
    }
}
