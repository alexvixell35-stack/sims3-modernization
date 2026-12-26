using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles.PrivateEyePoliceWorkTones;
using Sims3.SimIFace;
using System.Collections;
using System.Reflection;
using System;

namespace Ts3Fixes
{
    // People at work (docs/12535). Two switches, both ON, read per call. No tuning value changes, nothing new is saved.
    // [verified, decompiled]
    // exbosstown: CareerManager.IsBoss / IsCoworker protect the people the player works with from moving away and dying by story.
    // Nobody takes the entry out when the played Sim leaves the job, so every former boss and colleague stays protected. The
    // entries stay ("Beg For Job Back" and the boss's own leaving use them), only a job its owner still has counts.
    // hangswitch: Hang With Coworkers sets its time back to 0 at every change of partners AND divides it by the number of
    // changes, so they change after 120, then 240, then 360 minutes. The Private Eye's talk with the police does the same.
    public static partial class Fixes
    {
        const int kWpeBoss = 120470, kWpeHang = 120473;  // would (both arms) / fixed / errors

        static readonly FieldInfo sWpeBossOf = typeof(CareerManager).GetField("mBossOf", kInstAll), sWpeWorksAt = typeof(CareerManager).GetField("mCoworkerAt", kInstAll);
        static readonly FieldInfo sWpeCount = typeof(HangWithCoworkersTone).GetField("mNumSwitches", kInstAll), sWpeCopCount = typeof(PrivateEyeHangWithCopsTone).GetField("mNumSwitches", kInstAll);

        static void ApplyWorkPeople()
        {
            if (sWpeBossOf == null || sWpeWorksAt == null) AppliedLog().Add("exbosstown: not found: CareerManager.mBossOf / mCoworkerAt");
            else
            {
                // not inlined by the game: both getters test and branch (InlineShape 0, docs/293)
                Patch(typeof(CareerManager), "get_IsBoss", Type.EmptyTypes, typeof(WpeBossHook), "BossHook", "BossOrig");
                Patch(typeof(CareerManager), "get_IsCoworker", Type.EmptyTypes, typeof(WpeWorkerHook), "WorkerHook", "WorkerOrig");
            }
            Type[] args = new Type[] { typeof(InteractionInstance), typeof(float), typeof(float) };
            if (sWpeCount == null) AppliedLog().Add("hangswitch: not found: HangWithCoworkersTone.mNumSwitches");
            else Patch(typeof(HangWithCoworkersTone), "OnTimePassed", args, typeof(WpeHangHook), "TimeHook", "TimeOrig");
            if (sWpeCopCount == null) AppliedLog().Add("hangswitch: not found: PrivateEyeHangWithCopsTone.mNumSwitches");
            else Patch(typeof(PrivateEyeHangWithCopsTone), "OnTimePassed", args, typeof(WpeCopsHook), "TimeHook", "TimeOrig");
        }

        // ---- exbosstown ----------------------------------------------------------------------------------------------------

        // Does the owner still have this job (or go to this school: classmates are colleagues too)?
        static bool WpeStillHas(Occupation job)
        {
            CareerManager m = job == null || job.OwnerDescription == null ? null : job.OwnerDescription.CareerManager;
            return m != null && (m.Occupation == job || m.School == job);
        }

        // EA's yes, unless every job behind it is over.
        static bool WpeCounts(CareerManager who, FieldInfo jobsOf)
        {
            try
            {
                IDictionary jobs = (IDictionary)jobsOf.GetValue(who);
                foreach (object job in jobs.Keys) if (WpeStillHas(job as Occupation)) return true;
                PatchCounters()[kWpeBoss]++;
                if (!ShortcutOn("exbosstown")) return true;
                PatchCounters()[kWpeBoss + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWpeBoss + 2]++; return true; }
        }

        public class WpeBossHook
        {
            public bool BossHook() { return BossOrig() && WpeCounts((CareerManager)(object)this, sWpeBossOf); }
            public bool BossOrig() { return false; }
        }

        public class WpeWorkerHook
        {
            public bool WorkerHook() { return WorkerOrig() && WpeCounts((CareerManager)(object)this, sWpeWorksAt); }
            public bool WorkerOrig() { return false; }
        }

        // ---- hangswitch ----------------------------------------------------------------------------------------------------

        // The count of changes is used for nothing but the division: back to 1 after a change, so the next one is on time.
        static void WpeCountBack(object tone, FieldInfo count)
        {
            try
            {
                if ((int)count.GetValue(tone) <= 1) return;
                PatchCounters()[kWpeHang]++;
                if (!ShortcutOn("hangswitch")) return;
                count.SetValue(tone, 1);
                PatchCounters()[kWpeHang + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWpeHang + 2]++; }
        }

        public class WpeHangHook
        {
            public void TimeHook(InteractionInstance interactionInstance, float totalTime, float deltaTime)
            {
                WpeCountBack(this, sWpeCount);
                TimeOrig(interactionInstance, totalTime, deltaTime);
            }
            public void TimeOrig(InteractionInstance interactionInstance, float totalTime, float deltaTime) { }
        }

        public class WpeCopsHook
        {
            public void TimeHook(InteractionInstance interactionInstance, float totalTime, float deltaTime)
            {
                WpeCountBack(this, sWpeCopCount);
                TimeOrig(interactionInstance, totalTime, deltaTime);
            }
            public void TimeOrig(InteractionInstance interactionInstance, float totalTime, float deltaTime) { }
        }

        // reflect_call Ts3Fixes.Fixes.WorkPeopleCheck: "run" = the hooks are in, a switch name = its counters.
        public static object WorkPeopleCheck(string what)
        {
            int at = what == "exbosstown" ? kWpeBoss : what == "hangswitch" ? kWpeHang : 0;
            if (at != 0)
            {
                int[] c = PatchCounters();
                string line = what + " result (switch " + (ShortcutOn(what) ? "on" : "off") + "): would " + at + "=" + c[at] + ", fixed " + (at + 1) + "=" + c[at + 1] + ", errors " + (at + 2) + "=" + c[at + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "workpeople <run|exbosstown|hangswitch>";
            int hooks = EpSwapCount(typeof(WpeBossHook)) + EpSwapCount(typeof(WpeWorkerHook)) + EpSwapCount(typeof(WpeHangHook)) + EpSwapCount(typeof(WpeCopsHook));
            return "workpeople check: hooks " + hooks + " of 4; verdict: " + (hooks == 4 ? "OK" : "UNEXPECTED");
        }
    }
}
