using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Fairy-werewolf tag and tutoring: two Sims share one invisible jig (docs/6400). Four switches, all ON (EA bug fixes), every
    // Sim (docs/1024). No tuning value changes. [verified, decompiled Sim.cs] each.
    //
    // fairytaglink (kFairyTagLink): Sim.FairyWerewolfPlayTag queues the werewolf's half without LinkedInteractionInstance and makes
    //   it not cancellable. If the fairy's half ends before the other one runs, EA puts Canceled on whatever the werewolf does now;
    //   the queued half stays, routes in and waits in DoLoop for a Finished nobody sends. If the werewolf's own route fails, the
    //   fairy plays the two-Sim animation alone. Fix: the halves are linked at the fairy's first look at the other one (same tick
    //   as EA's AddNext), as EA links Tutoring, so either end cancels the other (InteractionQueue.CleanupInteraction). Both can be
    //   cancelled by the player until both Sims stand in place; the animation itself is still not cut, as in EA's code.
    //   Counters [53000] would (a pair seen without a link, switch off), [53001] fixed (linked), [53002] errors.
    // tagjigleak (kTagJigLeak), tutorjigleak (kTutorJigLeak): the first half makes a SocialJigTwoPerson at opacity 0 and nothing
    //   destroys it: one invisible object per game / lesson, saved with the lot. Fix: the half that ends last destroys it (Cleanup
    //   runs on every end, a reset too). Counters [53003-53005] tag, [53006-53008] tutoring: would / fixed / errors.
    // tutorjigspot (kTutorJigSpot): Tutoring.Run looks for a free spot with the student's own shape and then puts the jig there; the
    //   tag, right above it, passes the jig. Fix: that one search gets the jig. Counters [53009] would, [53010] fixed, [53011] errors.
    // 53012-53019 spare.
    public static partial class Fixes
    {
        const int kFtlWould = 53000, kFtlFixed = 53001, kFtlErrors = 53002;
        const int kTjlWould = 53003, kTjlErrors = 53005, kTulWould = 53006, kTulErrors = 53008;
        const int kTusWould = 53009, kTusFixed = 53010, kTusErrors = 53011;
        static readonly FieldInfo sTagJig = typeof(Sim.FairyWerewolfPlayTag).GetField("mJig", kInstAll);
        static readonly FieldInfo sTagOther = typeof(Sim.FairyWerewolfPlayTag).GetField("mInteractionPersonB", kInstAll);
        static readonly FieldInfo sTutorJig = typeof(Sim.Tutoring).GetField("mJig", kInstAll);
        static readonly FieldInfo sTutorFirst = typeof(Sim.Tutoring).GetField("mSimAId", kInstAll);
        static Sim.Tutoring sTutorSearch;             // a lesson whose jig has no place yet
        static WeakReference sFtlCounted;             // the last unlinked half counted with the switch off (one count per game)

        static void ApplyFairyTag()
        {
            if (sTagJig == null || sTagOther == null || sTutorJig == null || sTutorFirst == null) { AppliedLog().Add("fairytag: not found: FairyWerewolfPlayTag / Tutoring fields"); return; }
            if (ShortcutOn("fairytaglink"))
                Patch(typeof(Sim.FairyWerewolfPlayTag), "get_RoutingCompleted", Type.EmptyTypes, typeof(FtlHook), "RoutedHook", "RoutedOrig");
            if (ShortcutOn("tagjigleak"))
                Patch(typeof(Sim.FairyWerewolfPlayTag), "Cleanup", Type.EmptyTypes, typeof(TjlHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("tutorjigleak"))
                Patch(typeof(Sim.Tutoring), "Cleanup", Type.EmptyTypes, typeof(TulHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("tutorjigspot")
                && Patch(typeof(GlobalFunctions), "FindGoodLocationNearby", new Type[] { typeof(IGameObject), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType(),
                    typeof(GlobalFunctions.FindGoodLocationStrategies), typeof(bool) }, typeof(TusFindHook), "FindHook", "FindOrig"))
                Patch(typeof(Sim.Tutoring), "Run", Type.EmptyTypes, typeof(TusRunHook), "RunHook", "RunOrig");
        }

        // EA reads this property in one place: the fairy's wait asks the other half every tick, first right after queueing it.
        public class FtlHook
        {
            public bool RoutedHook()
            {
                bool routed = RoutedOrig();
                int[] c = PatchCounters();
                try
                {
                    Sim.FairyWerewolfPlayTag b = (Sim.FairyWerewolfPlayTag)(object)this;
                    Sim.FairyWerewolfPlayTag a = b.mFairy != null ? b.mFairy.CurrentInteraction as Sim.FairyWerewolfPlayTag : null;
                    if (a == null || !object.ReferenceEquals(sTagOther.GetValue(a), b)) return routed;
                    if (!ShortcutOn("fairytaglink"))
                    {
                        if (b.LinkedInteractionInstance == null && (sFtlCounted == null || !object.ReferenceEquals(sFtlCounted.Target, b))) { sFtlCounted = new WeakReference(b); c[kFtlWould]++; }
                        return routed;
                    }
                    if (b.LinkedInteractionInstance == null) { b.LinkedInteractionInstance = a; c[kFtlFixed]++; }
                    if (a.CancellableByPlayer == routed) a.CancellableByPlayer = !routed;  // both in place: the animation starts now
                    if (b.CancellableByPlayer == routed) b.CancellableByPlayer = !routed;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFtlErrors]++; }
                return routed;
            }
            public bool RoutedOrig() { return false; }
        }

        public class TjlHook
        {
            public void CleanupHook() { PairJigDone((InteractionInstance)(object)this, sTagJig, "tagjigleak", kTjlWould); CleanupOrig(); }
            public void CleanupOrig() { }
        }

        public class TulHook
        {
            public void CleanupHook() { PairJigDone((InteractionInstance)(object)this, sTutorJig, "tutorjigleak", kTulWould); CleanupOrig(); }
            public void CleanupOrig() { }
        }

        // One half has left its queue. The other half routes to the same jig, so the last one to leave destroys it.
        static void PairJigDone(InteractionInstance half, FieldInfo field, string sw, int would)
        {
            int[] c = PatchCounters();
            try
            {
                SocialJigTwoPerson jig = field.GetValue(half) as SocialJigTwoPerson;
                if (jig == null || jig.HasBeenDestroyed) return;
                Sim other = half.Target as Sim;
                if (other != null && !other.HasBeenDestroyed && other.InteractionQueue != null)
                    foreach (InteractionInstance i in other.InteractionQueue.InteractionList)
                        if (i != half && i.GetType() == half.GetType() && object.ReferenceEquals(field.GetValue(i), jig)) return;
                if (!ShortcutOn(sw)) { c[would]++; return; }
                jig.Destroy();
                c[would + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[would + 2]++; }
        }

        public class TusRunHook
        {
            public bool RunHook()
            {
                Sim.Tutoring t = (Sim.Tutoring)(object)this;
                if (((ObjectGuid)sTutorFirst.GetValue(t)) == ObjectGuid.InvalidObjectGuid) sTutorSearch = t;  // the first half: it makes and places the jig
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public static class TusFindHook
        {
            public static bool FindHook(IGameObject obj, ref Vector3 position, ref Vector3 forward, GlobalFunctions.FindGoodLocationStrategies searches, bool tempPlacement)
            {
                Sim.Tutoring t = sTutorSearch;
                if (t != null && object.ReferenceEquals(obj, t.Target))
                {
                    int[] c = PatchCounters();
                    try
                    {
                        sTutorSearch = null;
                        SocialJigTwoPerson jig = sTutorJig.GetValue(t) as SocialJigTwoPerson;
                        if (jig != null)
                        {
                            if (ShortcutOn("tutorjigspot")) { obj = jig; c[kTusFixed]++; }
                            else c[kTusWould]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kTusErrors]++; }
                }
                return FindOrig(obj, ref position, ref forward, searches, tempPlacement);
            }
            public static bool FindOrig(IGameObject obj, ref Vector3 position, ref Vector3 forward, GlobalFunctions.FindGoodLocationStrategies searches, bool tempPlacement) { return false; }
        }
    }
}
