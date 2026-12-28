using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.DreamsAndPromises;

namespace Ts3Fixes
{
    // workwishjob (docs/2976, tuning kWorkWishJobFix, on): no wish about work that the Sim's kind of job cannot fulfil.
    // EA has three kinds of jobs: Career (building jobs), the professions and the self-employed. Six wishes wait for something only some of
    // them do, and their checks do not ask: "Call In Sick", "Slack off at work", "Get demoted" and "Get fired" have no check at all, "Skip work"
    // only leaves out the self-employed and students, "Quit job" accepts a student. The answer "active, but not shown" is the one EA gives for
    // a wrong job, and its test of the shown wishes every two hours takes away one that is already there.
    public static partial class Fixes
    {
        static readonly int kSwWorkWishJob = SwSlot("workwishjob");

        static void ApplyWorkWishJob()
        {
            System.Type[] a = { typeof(ActiveDreamNode) };
            System.Type t = typeof(DreamsAndPromisesDelegateFunctions);
            Patch(t, "DefaultCheckFunction", a, typeof(WorkWishJobHook), "DefaultHook", "DefaultOrig");
            Patch(t, "HasNonSkillBasedCareer", a, typeof(WorkWishJobHook), "CareerHook", "CareerOrig");
            Patch(t, "HaveAJobCheckFunction", a, typeof(WorkWishJobHook), "JobHook", "JobOrig");
        }

        static bool WorkWishFits(uint wish, Sim s)
        {
            switch (wish)
            {
                case 202590135u: return s.Occupation != null && s.Occupation.IsEligibleForUnpaidTimeOff;  // Call In Sick: the phone's own test
                case 2426637644u:                                                                         // Skip work
                case 3352278683u:                                                                         // Slack off at work
                case 4052838794u: return s.Occupation is Career;                                          // Get demoted: only Career sends the three events
                case 179258286u: return s.Occupation is Career || s.Occupation is Daycare;                // Get fired: Daycare is the one profession that fires
                case 1910883327u: return s.Occupation == null || s.Occupation.CanQuit();                  // Quit job (no job: EA's check answers)
                default: return true;
            }
        }

        public static class WorkWishJobHook
        {
            static bool Wrong(ActiveDreamNode n)
            {
                return SwOn(kSwWorkWishJob) && n != null && n.NodeInstance != null && n.Owner != null && !WorkWishFits(n.NodeInstance.PrimitiveId, n.Owner);
            }

            public static ActiveNodeBase.CheckResult DefaultHook(ActiveDreamNode node) { return Wrong(node) ? ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible : DefaultOrig(node); }
            public static ActiveNodeBase.CheckResult DefaultOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives DefaultCheckFunction
            public static ActiveNodeBase.CheckResult CareerHook(ActiveDreamNode node) { return Wrong(node) ? ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible : CareerOrig(node); }
            public static ActiveNodeBase.CheckResult CareerOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives HasNonSkillBasedCareer
            public static ActiveNodeBase.CheckResult JobHook(ActiveDreamNode node) { return Wrong(node) ? ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible : JobOrig(node); }
            public static ActiveNodeBase.CheckResult JobOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives HaveAJobCheckFunction
        }
    }
}
