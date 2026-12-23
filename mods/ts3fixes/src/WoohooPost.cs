using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // woohoopost (tuning kWoohooPost, ON by default, restores EA intent; docs/5005). Two WooHoo spots never run EA's common
    // after-WooHoo step, so the WooHoo there does not count as WooHoo.
    //
    // [verified, decompiled] SocialCallback.RunPostWoohoo(actor, target, obj) sends kWooHooed for both Sims (wishes,
    // opportunities, achievements) and runs RunPostWhoohooInternal: first-WooHoo flags, the Kissed / WooHoo LTR bits,
    // cheating events, celebrity disgrace checks, Stride of Pride off home, the Incredible Time buff. Every WooHoo spot calls
    // it (beds, showers, hot tubs, elevator, treehouse, rocket, ...), except:
    //  - UnderwaterCave.WoohooInCave.Run (and TryForBabyInCave, which runs it): only MileLowClub, an LTR bump and
    //    kWooHooInUnderwaterCave;
    //  - HoverTrainStation.TravelToWith.Run with mIsWooHoo (WooHoo / Try for Baby on the train): only MissedMyStop and,
    //    for Try for Baby, the pregnancy roll.
    // Fix: after EA's Run, EA's RunPostWoohoo once per WooHoo with EA's own pair and object:
    //  - cave: on the master's instance (mMaster) when Run returned true (the only true return is after the WooHoo);
    //  - train: under EA's own condition for the WooHoo block (mIsWooHoo, the train did not stop at the start station,
    //    exactly one follower), with the actor and that follower, and only when the trip succeeded.
    // The trip [verified, decompiled]: TravelToWith.Run keeps the result of RouteOutside but tests it nowhere, so a trip that was
    // cancelled or found no way still gave both Sims Missed My Stop and rolled for a baby. Now EA's WooHoo block is left out for
    // such a trip (its flag in the order is off until Run has ended), and the after-WooHoo step does not run either.
    // Counters: [43650] after-WooHoo step run (on), [43651] would (runtime switch off), [43652] errors, [43653] of 43650 in a
    // cave, [43654] of 43650 on the train, [43655] failed train trips without a WooHoo (on), [43656] the same seen with the
    // switch off. Check: WoohooPostChecks.cs.
    public static partial class Fixes
    {
        const int kWpFixed = 43650, kWpWould = 43651, kWpErrors1602 = 43652, kWpCave = 43653, kWpTrain = 43654, kWpNoTrip = 43655, kWpNoTripOff = 43656;
        static Type sWpTrip;
        static readonly List<InteractionDefinition> sWpHeld = new List<InteractionDefinition>();  // orders whose WooHoo flag is off until their Run has ended
        static FieldInfo sWpMaster, sWpWooer, sWpWooee, sWpIsWoo, sWpDest;

        static void ApplyWoohooPost()
        {
            if (!ShortcutOn("woohoopost")) return;
            Type cave = typeof(UnderwaterCave).GetNestedType("WoohooInCave", BindingFlags.NonPublic | BindingFlags.Public);
            Type train = typeof(HoverTrainStation).GetNestedType("TravelToWith", BindingFlags.NonPublic | BindingFlags.Public);
            sWpMaster = cave != null ? cave.GetField("mMaster", kInstAll) : null;
            sWpWooer = cave != null ? cave.GetField("mWoohooer", kInstAll) : null;
            sWpWooee = cave != null ? cave.GetField("mWoohooee", kInstAll) : null;
            if (cave == null || sWpMaster == null || sWpWooer == null || sWpWooee == null) AppliedLog().Add("woohoopost: UnderwaterCave.WoohooInCave not found, cave not patched");
            else Patch(cave, "Run", Type.EmptyTypes, typeof(WpCaveHook), "RunHook", "RunOrig");
            Type item = train != null ? train.GetNestedType("ItemDefinition", BindingFlags.NonPublic | BindingFlags.Public) : null;
            sWpIsWoo = item != null ? item.GetField("mIsWooHoo", kInstAll) : null;
            sWpDest = item != null ? item.GetField("mDestination", kInstAll) : null;
            if (train == null || sWpIsWoo == null || sWpDest == null) AppliedLog().Add("woohoopost: HoverTrainStation.TravelToWith not found, train not patched");
            else
            {
                sWpTrip = train;
                Patch(train, "Run", Type.EmptyTypes, typeof(WpTrainHook), "RunHook", "RunOrig");
                Patch(typeof(RabbitHole), "RouteOutside", new Type[] { typeof(Sim), typeof(List<Sim>) }, typeof(WpRouteHook), "RouteHook", "RouteOrig");
            }
        }

        // Pure (also used by the check): 0 nothing, 1 would (off), 2 run EA's after-WooHoo step.
        internal static int WpAction(bool on, bool wooHooDone, bool pairOk)
        {
            if (!wooHooDone || !pairOk) return 0;
            return on ? 2 : 1;
        }

        // Pure (also used by the check): leave EA's WooHoo block out? The trip failed and the order is a WooHoo on the train.
        internal static bool WpNoTrip(bool arrived, bool wooHooOrder) { return !arrived && wooHooOrder; }

        // also the harness entry (repro woohoopost-force): kind 0 cave, 1 train
        internal static int WpAfter(Sim a, Sim b, IGameObject obj, bool wooHooDone, int kind)
        {
            int act = WpAction(ShortcutOn("woohoopost"), wooHooDone, a != null && b != null && a != b && !a.HasBeenDestroyed && !b.HasBeenDestroyed
                && a.SimDescription != null && b.SimDescription != null);
            int[] c = PatchCounters();
            if (act == 1) c[kWpWould]++;
            else if (act == 2)
            {
                SocialCallback.RunPostWoohoo(a, b, obj);
                c[kWpFixed]++;
                c[kind == 0 ? kWpCave : kWpTrain]++;
            }
            return act;
        }

        // harness: the after-step for a WooHoo EA's Run finished, on a real pair; obj = the pair's lot when no cave is given
        public static string WoohooPostAfterRun(Sim a, Sim b, int kind)
        {
            IGameObject obj = a != null ? a.LotCurrent : null;
            return "act " + WpAfter(a, b, obj, true, kind);
        }

        public class WpCaveHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    if (r && (bool)sWpMaster.GetValue(this)) WpAfter(sWpWooer.GetValue(this) as Sim, sWpWooee.GetValue(this) as Sim, ii.Target, true, 0);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWpErrors1602]++; }
                return r;
            }
            public bool RunOrig() { return false; } // UnderwaterCave+WoohooInCave.Run
        }

        public class WpTrainHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                InteractionDefinition d = ii.InteractionDefinition;
                bool r;
                try { r = RunOrig(); }
                finally { if (d != null && sWpHeld.Remove(d)) sWpIsWoo.SetValue(d, true); }
                if (!r) return false;  // no trip, no WooHoo
                try
                {
                    Sim a = ii.InstanceActor as Sim;
                    bool woo = d != null && sWpIsWoo.DeclaringType.IsInstanceOfType(d) && (bool)sWpIsWoo.GetValue(d);
                    object dest = woo ? sWpDest.GetValue(d) : null;
                    if (woo && a != null && dest != null && ii.Target != dest)
                    {
                        List<Sim> f = Terrain.GoHereWith.GetFollowersFromSelectedObjects(a, ii.SelectedObjects);
                        WpAfter(a, f != null && f.Count == 1 ? f[0] : null, ii.Target, true, 1);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWpErrors1602]++; }
                return r;
            }
            public bool RunOrig() { return false; } // HoverTrainStation+TravelToWith.Run
        }

        // The end of the trip, called from EA's TravelToWith.Run right before its WooHoo block.
        public class WpRouteHook
        {
            public bool RouteHook(Sim s, List<Sim> followers)
            {
                bool r = RouteOrig(s, followers);
                try
                {
                    InteractionInstance ii = r || s == null ? null : s.CurrentInteraction;
                    if (ii == null || sWpTrip == null || !sWpTrip.IsInstanceOfType(ii)) return r;
                    InteractionDefinition d = ii.InteractionDefinition;
                    if (d == null || !sWpIsWoo.DeclaringType.IsInstanceOfType(d) || !WpNoTrip(r, (bool)sWpIsWoo.GetValue(d))) return r;
                    if (!ShortcutOn("woohoopost")) { PatchCounters()[kWpNoTripOff]++; return r; }
                    sWpHeld.Add(d);
                    sWpIsWoo.SetValue(d, false);
                    PatchCounters()[kWpNoTrip]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWpErrors1602]++; }
                return r;
            }
            public bool RouteOrig(Sim s, List<Sim> followers) { return false; } // RabbitHole.RouteOutside(Sim, List<Sim>)
        }
    }
}
