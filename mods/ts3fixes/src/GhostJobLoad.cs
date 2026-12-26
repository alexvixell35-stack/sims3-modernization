using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ghostjobload (tuning kGhostJobLoad, ON by default, restores EA intent; docs/4801). After a load, a Ghost Hunter job
    // that was set up but is not the career's current job gets its interactions back, as the current job does.
    //
    // [verified, decompiled ActiveCareer / GhostHunter / Job] ActiveCareer.OnLoadFixup calls only CurrentJob.OnLoadFixup().
    // GhostHunterJob.OnLoadFixup is what puts back the runtime (unsaved) interactions of a set-up job: Scan for Ghosts on the
    // terrain (with ScanForGhosts.NumberOfInstances++), BanishWithGhostGun / AngryHaunt on the angry ghosts, Exorcise on the
    // possessed objects, InvestigateRabbitHole on the rabbit hole. A job is set up but not current after the hunter set it up
    // and went to a second job (SetCurrentJobLocation moves the current lot), or after the day end cleared the current
    // location. EA expects that case (ScanForGhosts.Test falls back to FindJobForLot(..).HasBeenSetup), but
    // GoToOccupationJobLocation returns at `if (job.HasBeenSetup) return true;` and puts nothing back. After a save/load the
    // hunter can go back to the lot but cannot scan, banish or exorcise; the job times out with its XP loss. Its later
    // ShutDown also decrements NumberOfInstances below what was added, so the next Ghostly Presence job's Scan entry stays.
    // ScanForGhosts.NumberOfInstances is a static that EA never resets on a world quit, so a quit and load counts one live
    // job twice.
    // Fix: after EA's OnLoadFixup (same conditions EA uses for the current job: not a quit career, not on vacation, the
    // future world only when the career is available there), EA's own GhostHunterJob.OnLoadFixup runs once for every other
    // set-up Ghost Hunter job of the career; on a world quit the static count goes back to 0. Firefighter jobs are left
    // alone (their set is handled elsewhere).
    //
    // Counters: [42410] would: switch off at runtime, a set-up job other than the current one was left without its load
    // fixup, [42411] fixed: jobs given EA's load fixup, [42412] errors, [42413] world quits that reset the static count.
    // Check: GhostJobLoadChecks.cs.
    public static partial class Fixes
    {
        const int kGjlWould = 42410, kGjlFixed = 42411, kGjlErrors = 42412, kGjlReset = 42413;

        static readonly FieldInfo sGjlInstances = GjlInstancesField();
        static bool sGjlQuitHooked;

        static FieldInfo GjlInstancesField()
        {
            Type t = typeof(GhostHunter).GetNestedType("ScanForGhosts", BindingFlags.Public | BindingFlags.NonPublic);
            return t == null ? null : t.GetField("NumberOfInstances", kStaticAll);
        }

        static void ApplyGhostJobLoad()
        {
            if (!ShortcutOn("ghostjobload")) return;
            bool a = Patch(typeof(ActiveCareer), "OnLoadFixup", new Type[] { typeof(bool) }, typeof(GjlHook), "OnLoadFixupHook", "OnLoadFixupOrig");
            if (!sGjlQuitHooked && sGjlInstances != null)
            {
                sGjlQuitHooked = true;
                World.OnWorldQuitEventHandler += delegate
                {
                    try
                    {
                        if (!ShortcutOn("ghostjobload")) return;
                        sGjlInstances.SetValue(null, 0);
                        PatchCounters()[kGjlReset]++;
                    }
                    catch (Exception) { PatchCounters()[kGjlErrors]++; }
                };
            }
            AppliedLog().Add("tuned: kGhostJobLoad on: ActiveCareer.OnLoadFixup " + (a && sGjlInstances != null ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): does EA's own load path fix up the career's jobs now (EA's condition for the current job)?
        internal static bool GjlLoadsJobs(bool isQuitCareer, bool onVacation, bool futureWorld, bool availableInFuture)
        {
            if (isQuitCareer) return false;
            return futureWorld ? availableInFuture : !onVacation;
        }

        // The set-up Ghost Hunter jobs of the career that are not its current job.
        internal static List<Job> GjlStrayJobs(ActiveCareer ac)
        {
            List<Job> list = new List<Job>();
            if (!(ac is GhostHunter) || ac.Jobs == null) return list;
            Job current = ac.CurrentJob;
            foreach (Job j in ac.Jobs)
                if (j != null && j != current && j is GhostHunter.GhostHunterJob && j.HasBeenSetup) list.Add(j);
            return list;
        }

        public class GjlHook
        {
            public bool OnLoadFixupHook(bool isQuitCareer)
            {
                bool ok = OnLoadFixupOrig(isQuitCareer);
                if (!ok) return ok;
                int[] c = PatchCounters();
                try
                {
                    ActiveCareer ac = (ActiveCareer)(object)this;
                    if (!(ac is GhostHunter)) return ok;
                    if (!GjlLoadsJobs(isQuitCareer, Sims3.SimIFace.GameUtils.IsOnVacation(), Sims3.SimIFace.GameUtils.IsFutureWorld(), ac.AvailableInFutureWorld)) return ok;
                    List<Job> stray = GjlStrayJobs(ac);
                    if (stray.Count == 0) return ok;
                    if (!ShortcutOn("ghostjobload")) { c[kGjlWould] += stray.Count; return ok; }
                    for (int i = 0; i < stray.Count; i++)  // by index: no enumerator in a frame that can be saved asleep
                    {
                        Job j = stray[i];
                        try { j.OnLoadFixup(); c[kGjlFixed]++; }
                        catch (ResetException) { throw; }
                        catch (Exception) { c[kGjlErrors]++; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGjlErrors]++; }
                return ok;
            }
            public bool OnLoadFixupOrig(bool isQuitCareer) { return false; } // the original
        }
    }
}
