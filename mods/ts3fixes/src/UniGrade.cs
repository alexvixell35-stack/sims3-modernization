using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;

namespace Ts3Fixes
{
    // docs/12367: two University orders that promise a better grade and give none. Read per call; the hooks always go in.
    // [verified, IL and shipped XML] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   followergrade   [118531-118533] ON  "Ask Followers for Help with Academics" gives what a question in a lecture gives, times EA's follower multiplier
    //   skeletongrade   [118534-118536] ON  "Test Skeletal Structure" gives Physical Education and Science what Bone Up gives
    //
    // Both only book a gain with the order (BeginCommodityUpdate). EA's EndCommodityUpdates pays or ends it, EA's Cleanup drops it.
    public static partial class Fixes
    {
        const int kUgrFollower = 118531, kUgrSkeleton = 118534;
        const string kUgrSkelName = "Sims3.Gameplay.Objects.HobbiesSkills.Science.AnatomySkeleton";
        static readonly Type sUgrTest = typeof(AnatomySkeleton).GetNestedType("TestSkeletal", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyUniGrade()
        {
            Patch(typeof(Phone.AskFollowersForHelpWithSchool), "GetIncreasedAcademicPerformance", Type.EmptyTypes, typeof(UgrFollowerHook), "GradeHook", "GradeOrig");
            Patch(typeof(InteractionInstance), "BeginCommodityUpdatesAccountingForAcademicPerformance", new Type[] { typeof(List<AcademicDegreeNames>) }, typeof(UgrSkeletonHook), "BeginHook", "BeginOrig");
        }

        // The grade row of an order's tuning as the game has it loaded, null when there is none.
        static CommodityChange UgrRow(InteractionTuning t)
        {
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return null;
            foreach (CommodityChange c in t.mTradeoff.mOutputs)
                if (c.Commodity == CommodityKind.AcademicPerformance) return c;
            return null;
        }

        // Another order's row, when it has the form and an amount that can be used.
        static CommodityChange UgrModel(string interaction, string target, OutputUpdateType form)
        {
            CommodityChange c = UgrRow(AutonomyTuning.GetTuning(interaction, target));
            return c != null && c.mActualValue > 0f && c.mUpdateType == form ? c : null;
        }

        // A student whose grade can move now: between terms EA freezes it, and then no gain counts.
        static AcademicCareer UgrStudent(InteractionInstance i)
        {
            Sim s = i.InstanceActor;
            AcademicCareer c = s != null ? s.OccupationAsAcademicCareer : null;
            return c != null && c.IsMotiveUnlocked ? c : null;
        }

        static void UgrBook(string sw, int slot, InteractionInstance i, CommodityChange row, float multiplier)
        {
            bool on = ShortcutOn(sw);
            if (on) i.BeginCommodityUpdate(row, multiplier);
            PatchCounters()[on ? slot + 1 : slot]++;
        }

        static void UgrError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- followergrade: EA's Run asks for the multiplier once, just before it begins the gains. The row booked here is an immediate one:
        // EA's EndCommodityUpdates(true) pays it once, times the multiplier. EA's own row (0 per hour) is then skipped, because the grade
        // is already booked. Whoever gives EA's row an amount of its own keeps it.

        public class UgrFollowerHook  // `this` is the order
        {
            public float GradeHook()
            {
                float m = GradeOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (UgrStudent(i) == null) return m;
                    CommodityChange own = UgrRow(i.InteractionObjectPair.Tuning);
                    if (own != null && own.mActualValue != 0f) return m;
                    CommodityChange row = UgrModel("Sims3.Gameplay.Situations.AskQuestion+Definition", "Sims3.Gameplay.Actors.Sim", OutputUpdateType.ImmediateDelta);
                    if (row != null) UgrBook("followergrade", kUgrFollower, i, row, m);
                }
                catch (Exception e) { UgrError("followergrade", kUgrFollower, e); }
                return m;
            }
            public float GradeOrig() { return 1f; }  // receives AskFollowersForHelpWithSchool.GetIncreasedAcademicPerformance
        }

        // ---- skeletongrade: the majors are the ones EA's order hands over. Works with simler90's body of the order too, which makes the same call.

        public class UgrSkeletonHook  // `this` is any order that gives a grade by major
        {
            public void BeginHook(List<AcademicDegreeNames> namesNeeded)
            {
                BeginOrig(namesNeeded);
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (sUgrTest == null || i.GetType() != sUgrTest) return;
                    AcademicCareer c = UgrStudent(i);
                    if (c == null || c.DegreeInformation == null || namesNeeded == null || !namesNeeded.Contains(c.DegreeInformation.AcademicDegreeName)) return;
                    if (UgrRow(i.InteractionObjectPair.Tuning) != null) return;  // a tuning mod gives this order its own row
                    CommodityChange row = UgrModel(kUgrSkelName + "+BoneUp+Definition", kUgrSkelName, OutputUpdateType.ContinuousFlow);
                    if (row != null) UgrBook("skeletongrade", kUgrSkeleton, i, row, 1f);
                }
                catch (Exception e) { UgrError("skeletongrade", kUgrSkeleton, e); }
            }
            public void BeginOrig(List<AcademicDegreeNames> namesNeeded) { }  // receives InteractionInstance.BeginCommodityUpdatesAccountingForAcademicPerformance
        }
    }
}
