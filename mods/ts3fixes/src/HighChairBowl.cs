using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Seating;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // highchairbowl / highchairbowlfirst (tunings kHighChairBowl / kHighChairBowlFirst, ON by default; docs/4103). EA bug fix
    // and logic improvement in the high chair's food bowl.
    //
    // [verified, decompiled HighChairBase]
    //   highchairbowl: ToddlerEatFood.Cleanup calls DestroyBowlCallback, which dereferences Target.FoodBowl with no check (the
    //     bottle twin, CleanupBabyBottle, checks it). HighChairBase.DoReset destroys the bowl and nulls FoodBowl BEFORE its base
    //     reset resets the chair's users; the toddler's queue reset then runs ToddlerEatFood.Cleanup on the null bowl: a
    //     NullReferenceException in the reset, and the rest of the interaction's cleanup is skipped. Second hole in the same
    //     flow: GiveBabyFood.Run and ServeHeldFood.Run set Target.FoodBowl and only then queue ToddlerEatFood on the toddler
    //     (InteractionQueue.AddNext, result unused). If that add fails, or the adult is reset or throws between the two, no
    //     one ever destroys the bowl, and GiveBabyFood / GiveBottle / ServeFood refuse the chair (FoodBowl != null) until the
    //     chair itself is reset. Fix: DestroyBowlCallback returns at once when there is no bowl; when one of those Runs ends
    //     (any path) with the bowl IT placed still on the chair (no bowl at Run start, no other adult on the chair's use list)
    //     and no ToddlerEatFood for this chair in the toddler's queue,
    //     EA's own release runs (Destroy, FoodBowl = null), as DestroyBowlCallback does.
    //   highchairbowlfirst: both Runs check "the chair already has a bowl" only after RouteToSlot and
    //     ChildUtils.StartObjectInteractionWithChild (which pushes a sync interaction on the toddler), then return false. The
    //     check moves before the route: same result, no wasted walk and no cancelled placeholder on the toddler. The
    //     Definition's Test makes the same check when the interaction is queued, so this only acts when a second feeder
    //     queued before the first one's bowl appeared.
    // Not a save change beyond EA's own release, not a teleport, applies to every Sim (docs/1024).
    //
    // Counters: [38230] null bowl at cleanup skipped, [38231] orphan bowl released, [38232] early "bowl already there" return,
    // [38233] would (null bowl or orphan, highchairbowl off), [38234] would (late check, highchairbowlfirst off), [38235] errors.
    // Check: HighChairBowlChecks.cs.
    public static partial class Fixes
    {
        const int kHcbNull = 38230, kHcbOrphan = 38231, kHcbFirst = 38232, kHcbWould = 38233, kHcbWouldFirst = 38234, kHcbErrors = 38235;
        const BindingFlags kHcbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sHcbEat = typeof(HighChairBase).GetNestedType("ToddlerEatFood", kHcbAll);
        static readonly Type sHcbGive = typeof(HighChairBase).GetNestedType("GiveBabyFood", kHcbAll);

        static void ApplyHighChairBowl()
        {
            bool on = ShortcutOn("highchairbowl"), first = ShortcutOn("highchairbowlfirst");
            if (!on && !first) return;
            if (sHcbEat == null || sHcbGive == null) { AppliedLog().Add("highchairbowl: HighChairBase nested types not found, not patched"); return; }
            if (on) Patch(typeof(HighChairBase).GetNestedType("ToddlerEatFood", BindingFlags.Public | BindingFlags.NonPublic), "DestroyBowlCallback", Type.EmptyTypes, typeof(HcbDestroyHook), "DestroyHook", "DestroyOrig");
            Patch(typeof(HighChairBase).GetNestedType("GiveBabyFood", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(HcbGiveHook), "RunHook", "RunOrig");
            Patch(typeof(HighChairBase).GetNestedType("ServeHeldFood", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(HcbServeHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check). Before Run: 0 = EA's Run, 1 = return false now, 2 = would (switch off).
        internal static int HcbFirstDecide(bool on, bool bowlAtStart)
        {
            if (!bowlAtStart) return 0;
            return on ? 1 : 2;
        }

        // Pure. After Run: 0 = leave, 1 = release the bowl, 2 = would (switch off).
        internal static int HcbOrphanDecide(bool on, bool placedByThisRun, bool stillOnChair, bool eatQueued)
        {
            if (!placedByThisRun || !stillOnChair || eatQueued) return 0;
            return on ? 1 : 2;
        }

        static bool HcbEatQueued(Sim toddler, HighChairBase chair)
        {
            if (toddler == null || toddler.HasBeenDestroyed || toddler.InteractionQueue == null) return false;
            foreach (InteractionInstance ii in toddler.InteractionQueue.InteractionList)
                if (ii != null && ii.GetType() == sHcbEat && ii.Target == chair) return true;
            return false;
        }

        // Before EA's Run. True = return false now (the chair already has a bowl).
        static bool HcbPre(InteractionInstance ii, out Bowl before)
        {
            before = null;
            int[] c = PatchCounters();
            try
            {
                HighChairBase chair = ii.Target as HighChairBase;
                if (chair == null) return false;
                before = chair.FoodBowl;
                int d = HcbFirstDecide(ShortcutOn("highchairbowlfirst"), before != null);
                if (d == 2) c[kHcbWouldFirst]++;
                if (d != 1) return false;
                c[kHcbFirst]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHcbErrors]++; }
            return false;
        }

        // After EA's Run, any path (reset included).
        static void HcbPost(InteractionInstance ii, Bowl before)
        {
            int[] c = PatchCounters();
            try
            {
                HighChairBase chair = ii.Target as HighChairBase;
                if (chair == null || chair.HasBeenDestroyed) return;
                Bowl now = chair.FoodBowl;
                // ours only if no other adult is using the chair right now (a second feeder whose bowl appeared during our walk)
                bool ours = before == null && now != null;
                if (ours) foreach (Sim u in chair.ActorsUsingMe) if (u != null && u != ii.InstanceActor && u != chair.Toddler) { ours = false; break; }
                int d = HcbOrphanDecide(ShortcutOn("highchairbowl"), ours, now != null, HcbEatQueued(chair.Toddler, chair));
                if (d == 2) { c[kHcbWould]++; return; }
                if (d != 1) return;
                chair.FoodBowl = null;  // EA's release, as ToddlerEatFood's DestroyBowlCallback does it
                if (!now.HasBeenDestroyed) { if (chair.Toddler != null && now.IsActorUsingMe(chair.Toddler)) now.RemoveFromUseList(chair.Toddler); now.Destroy(); }
                c[kHcbOrphan]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHcbErrors]++; }
        }

        public class HcbGiveHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Bowl before;
                if (HcbPre(ii, out before)) return false;
                try { return RunOrig(); }
                finally { HcbPost(ii, before); }
            }
            public bool RunOrig() { return false; } // receives HighChairBase+GiveBabyFood.Run's original body
        }

        public class HcbServeHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Bowl before;
                if (HcbPre(ii, out before)) return false;
                try { return RunOrig(); }
                finally { HcbPost(ii, before); }
            }
            public bool RunOrig() { return false; } // receives HighChairBase+ServeHeldFood.Run's original body
        }

        public class HcbDestroyHook
        {
            public void DestroyHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                HighChairBase chair = ii.Target as HighChairBase;
                if (chair != null && chair.FoodBowl == null)
                {
                    int[] c = PatchCounters();
                    if (ShortcutOn("highchairbowl")) { c[kHcbNull]++; return; }
                    c[kHcbWould]++;  // switch flipped off after load: EA's callback runs and throws
                }
                DestroyOrig();
            }
            public void DestroyOrig() { } // receives HighChairBase+ToddlerEatFood.DestroyBowlCallback's original body
        }
    }
}
