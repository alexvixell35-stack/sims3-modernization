using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two slips of Showtime (docs/12644), both ON by default (EA bugs). No tuning change, nothing new in a save.
    // crowdontime: every member of a stage's drawn crowd waits up to a quarter of a Sim minute before the next reaction. The crowd's update compares that
    //   moment with the time of the last stage event instead of the time now, so the reaction waits for the next event. After loading in the middle of a show
    //   the update task (not saved) is missing as well. Here: the time now, and a stage event starts the task again when none is there. The crowd keeps the
    //   task's id where the game keeps it, so the game stops it at the end of the show.
    // gignoticeonce: more than half of the wanted audience cannot come: the notice comes again with each further guest. Here: only when the half is passed.
    public static partial class Fixes
    {
        const int kCotWould = 121190;  // stage events for a crowd that reacts late (off) / on time (on) / errors / update tasks started again
        const int kGnoWould = 121194;  // notices shown again (off) / held back (on) / errors
        static readonly FieldInfo sCotSacs = typeof(CrowdMonsterBase).GetField("mSACSSlaves", kInstAll);
        static readonly FieldInfo sCotTask = typeof(CrowdMonsterBase).GetField("mUpdateId", kInstAll);
        static readonly FieldInfo sGnoFails = typeof(Gig).GetField("mAudienceFailures", kInstAll);
        static readonly FieldInfo sGnoSpec = typeof(Job).GetField("Specification", kInstAll);

        // Each Apply stands right before its own methods: check-live-map.ts reads the switch of a hook from there.
        static void ApplyCrowdOnTime()
        {
            if (sCotSacs == null || sCotTask == null) { AppliedLog().Add("crowdontime: not found: CrowdMonsterBase.mSACSSlaves / mUpdateId"); return; }
            Patch(typeof(CrowdMonsterBase), "Update", Type.EmptyTypes, typeof(CotHook), "UpdateHook", "UpdateOrig");
            Patch(typeof(CrowdMonsterBase), "CueNextPerformanceState", new Type[] { typeof(ShowEventType) }, typeof(CotHook), "CueHook", "CueOrig");
        }

        // After EA's method. A crowd that is not active (before the show, after the clean-up) needs no task.
        static void CotAfterEvent(CrowdMonsterBase crowd)
        {
            int[] c = PatchCounters();
            try
            {
                if (!crowd.IsActive) return;
                if (!ShortcutOn("crowdontime")) { c[kCotWould]++; return; }
                c[kCotWould + 1]++;
                if (((ObjectGuid)sCotTask.GetValue(crowd)).IsValid) return;
                sCotTask.SetValue(crowd, Simulator.AddObject(new CrowdMonsterUpdate(crowd)));
                c[kCotWould + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCotWould + 2]++; }
        }

        public abstract class CotHook : CrowdMonsterBase
        {
            // Runs every frame of a show: no allocation (the array is read by reference; writing the clock into EA's float field would box it each time).
            public void UpdateHook()
            {
                if (!ShortcutOn("crowdontime")) { UpdateOrig(); return; }
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                CrowdMonsterSACSSlave[] drawn = (CrowdMonsterSACSSlave[])sCotSacs.GetValue(this);
                for (int i = 0; i < drawn.Length; i++) if (drawn[i] != null) drawn[i].Update(now, false);
                CrowdMonsterVFXSlave[] effects = mVFXSlaves;
                for (int i = 0; i < effects.Length; i++) if (effects[i] != null) effects[i].Update(now, false);
            }
            public void UpdateOrig() { } // receives CrowdMonsterBase.Update
            public void CueHook(ShowEventType eventType) { CueOrig(eventType); CotAfterEvent(this); }
            public void CueOrig(ShowEventType eventType) { } // receives CrowdMonsterBase.CueNextPerformanceState
        }

        static void ApplyGigNoticeOnce()
        {
            if (sGnoFails == null || sGnoSpec == null) { AppliedLog().Add("gignoticeonce: not found: Gig.mAudienceFailures / Job.Specification"); return; }
            Patch(typeof(Gig), "OnAudienceRouteFail", new Type[] { typeof(Sim), typeof(float) }, typeof(GnoHook), "FailHook", "FailOrig");
        }

        // True when the half was passed before this guest and the switch is on: the guest is counted here and EA's method is not needed.
        static bool GnoCounted(Gig gig)
        {
            int[] c = PatchCounters();
            try
            {
                int before = (int)sGnoFails.GetValue(gig);
                if (before <= gig.DesiredAudienceSize * 0.5f) return false;
                if (!ShortcutOn("gignoticeonce")) { c[kGnoWould]++; return false; }
                sGnoFails.SetValue(gig, before + 1);
                c[kGnoWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGnoWould + 2]++; return false; }
        }

        public abstract class GnoHook : Gig
        {
            public void FailHook(Sim actor, float x)
            {
                if (GnoCounted(this)) actor.RemoveSimGreetedOnLot(((JobCreationSpec)sGnoSpec.GetValue(this)).mLot);  // the rest of EA's method
                else FailOrig(actor, x);
            }
            public void FailOrig(Sim actor, float x) { } // receives Gig.OnAudienceRouteFail
        }
    }
}
