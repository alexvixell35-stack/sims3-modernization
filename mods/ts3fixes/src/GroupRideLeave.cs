using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // grouprideleave (tuning kGroupRideLeave, ON by default: the user's 2026-12-22 decision for car / taxi logic
    // improvements; wait kGroupRideLeaveMinutes; docs/2745). Logic improvement, group trips by car, boat and hover train.
    //
    // [verified, decompiled GoHereWithSituation+GoToPointState, GoHereWithHoldingInteraction, GoHereWithSituation]
    // PreCarRouteCallback runs on the leader's route when the leader is ready to drive off and waits in
    //   while ((mSimsRouting.Count > 1 || Parent.FollowersStarted < Parent.Followers.Count) && Parent.IsRunning) Sleep(0)
    // (PreBoatRouteCallback and PreHoverTrainRouteCallback hold the same loop). FollowersStarted goes up only in
    // StartingCallback, when a follower's FollowerMeetUpAtPoint begins to run, and every follower is put into mSimsRouting
    // by RouteFollowersToMeetingPoint whether its interaction runs or not. A follower whose interaction never gets to run
    // (asleep, in a rabbit hole, held by an interaction that does not end) therefore keeps both tests true. Nothing in the
    // loop looks at the follower; the only exit is Parent.IsRunning going false, which the 5-minute GoHereWith_TimeoutAlarm
    // does after kMinutesToTimeout (60 sim-minutes, 180 with a mummy, horse or swim group) without any group event. Then
    // the whole trip ends (Exit), the leader's too.
    // Rule: kGroupRideLeaveMinutes sim-minutes after the leader's wait began, a follower that is an NPC and whose
    // FollowerMeetUpAtPoint still holds the route request it was given (mRoutingCallback not taken: it has not begun to
    // walk) and is not the follower's running interaction is taken out of the group with EA's own two calls for a
    // follower that fails (AddToFailedSimList + NotifyParticipantDeleted, as EA's RouteCompleteCallback does). EA's loop
    // then ends by its own test and the leader leaves with the rest.
    // Never touched: a household or selectable Sim (IsPlayerSim; unknown scope counts as household), the leader and its
    // order, a follower that walks or boards, a group whose failure behaviour is RemoveFromWorld (the moving-out trip).
    // EA's kMinutesToTimeout is not read or changed. What happens to the follower is EA's failure path for that trip:
    // nothing for OnFailBehavior.None (the player's group Go Here), EA's faded teleport to the destination for Teleport.
    //
    // Counters: [29950] followers taken out; [29951] would (switch off); [29952] errors; [29953] leader waits armed;
    // [29954] household followers left to EA; [29955] checks that found the wait already over. Check: GroupRideLeaveChecks.cs.
    public static partial class Fixes
    {
        const int kGrlFixed = 29950, kGrlWould = 29951, kGrlErrors = 29952, kGrlArmed = 29953, kGrlHousehold = 29954, kGrlOver = 29955;
        static readonly Type sGrlState = typeof(GoHereWithSituation).GetNestedType("GoToPointState", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sGrlRouting = sGrlState == null ? null : sGrlState.GetField("mSimsRouting", kInstAll);
        static readonly FieldInfo sGrlPostCar = sGrlState == null ? null : sGrlState.GetField("mbPostCar", kInstAll);
        static readonly FieldInfo sGrlPostBoat = sGrlState == null ? null : sGrlState.GetField("mbPostBoat", kInstAll);
        static readonly FieldInfo sGrlPostTrain = sGrlState == null ? null : sGrlState.GetField("mbPostHoverTrain", kInstAll);
        static readonly FieldInfo sGrlCallback = typeof(GoHereWithHoldingInteraction).GetField("mRoutingCallback", kInstAll);
        static readonly FieldInfo sGrlFail = typeof(GoHereWithSituation).GetField("mOnFailBehavior", kInstAll);
        internal static string sGrlMissing = "";
        internal static string sGrlLast = "";  // last check's outcome, for the harness

        static void ApplyGroupRideLeave()
        {
            sGrlMissing = sGrlState == null ? "GoToPointState" : sGrlRouting == null ? "mSimsRouting" : sGrlPostCar == null ? "mbPostCar" : sGrlPostBoat == null ? "mbPostBoat"
                : sGrlPostTrain == null ? "mbPostHoverTrain" : sGrlCallback == null ? "mRoutingCallback" : sGrlFail == null ? "mOnFailBehavior" : "";
            if (sGrlMissing.Length > 0) { AppliedLog().Add("grouprideleave: not found: " + sGrlMissing); return; }
            Type[] sig = new Type[] { typeof(Sim) };
            Patch(typeof(GoHereWithSituation).GetNestedType("GoToPointState", BindingFlags.Public | BindingFlags.NonPublic), "PreCarRouteCallback", sig, typeof(GrlHook), "CarHook", "CarOrig");
            Patch(typeof(GoHereWithSituation).GetNestedType("GoToPointState", BindingFlags.Public | BindingFlags.NonPublic), "PreBoatRouteCallback", sig, typeof(GrlHook), "BoatHook", "BoatOrig");
            Patch(typeof(GoHereWithSituation).GetNestedType("GoToPointState", BindingFlags.Public | BindingFlags.NonPublic), "PreHoverTrainRouteCallback", sig, typeof(GrlHook), "TrainHook", "TrainOrig");
        }

        internal static float GrlMinutes() { return Math.Max(1f, Instantiator.kGroupRideLeaveMinutes); }

        // Pure (also used by the check): is EA's wait loop still held? Its own test, plus the state being the live one
        // and the callback not finished.
        internal static bool GrlStillWaiting(bool running, bool childIsState, bool postDone, int routing, int started, int followers)
        {
            return running && childIsState && !postDone && (routing > 1 || started < followers);
        }

        // Pure: what to do with one follower. 0 = leave (it walks, boards, or runs its interaction), 1 = household: leave
        // to EA and count, 2 = take out of the group.
        internal static int GrlFollower(bool hasInteraction, bool routeRequestNotTaken, bool isRunningIt, bool playerSim)
        {
            if (!hasInteraction || !routeRequestNotTaken || isRunningIt) return 0;
            return playerSim ? 1 : 2;
        }

        // Pure: groups whose failure path removes Sims from the world (the moving-out trip) are EA's.
        internal static bool GrlBehaviorOk(int onFail) { return onFail == 0 || onFail == 1; }  // None, Teleport

        // The hooks, before EA's callback: one alarm per leader wait.
        static void GrlArm(object state, Sim leader, int kind)
        {
            try
            {
                if (state == null || leader == null || leader.HasBeenDestroyed) return;
                GoHereWithSituation parent = ((ChildSituation<GoHereWithSituation>)state).Parent;
                if (parent == null || !parent.IsRunning || parent.Child != state || parent.Followers.Count == 0) return;
                PatchCounters()[kGrlArmed]++;
                AlarmManager.Global.AddAlarm(GrlMinutes(), TimeUnit.Minutes, delegate { GrlTick(state, parent, kind); },
                    "Ts3Fixes grouprideleave", AlarmType.NeverPersisted, leader);
            }
            catch (Exception) { PatchCounters()[kGrlErrors]++; }
        }

        static void GrlTick(object state, GoHereWithSituation parent, int kind)
        {
            int[] c = PatchCounters();
            try
            {
                List<Sim> routing = sGrlRouting.GetValue(state) as List<Sim>;
                bool post = (bool)(kind == 0 ? sGrlPostCar : kind == 1 ? sGrlPostBoat : sGrlPostTrain).GetValue(state);
                if (routing == null || !GrlStillWaiting(parent.IsRunning, parent.Child == state, post, routing.Count, parent.FollowersStarted, parent.Followers.Count))
                {
                    c[kGrlOver]++; sGrlLast = "over";
                    return;
                }
                if (!GrlBehaviorOk(Convert.ToInt32(sGrlFail.GetValue(parent)))) { sGrlLast = "remove-from-world group left to EA"; return; }
                bool on = ShortcutOn("grouprideleave");
                int took = 0, would = 0, hh = 0;
                foreach (Sim f in new List<Sim>(parent.Followers))
                {
                    if (f == null || f.HasBeenDestroyed || f == parent.Leader || f == parent.Owner) continue;
                    FollowerMeetUpAtPoint inst;
                    parent.FollowerInteractions.TryGetValue(f, out inst);
                    bool pending = inst != null && sGrlCallback.GetValue(inst) != null;
                    bool runningIt = inst != null && f.InteractionQueue != null && f.InteractionQueue.GetCurrentInteraction() == inst;
                    int a = GrlFollower(inst != null, pending, runningIt, IsPlayerSim(f));
                    if (a == 0) continue;
                    if (a == 1) { hh++; c[kGrlHousehold]++; continue; }
                    if (!on) { would++; c[kGrlWould]++; continue; }
                    parent.AddToFailedSimList(f);
                    parent.NotifyParticipantDeleted(f);
                    took++; c[kGrlFixed]++;
                }
                sGrlLast = "took " + took + ", would " + would + ", household " + hh;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGrlErrors]++; sGrlLast = "error"; }
        }

        public class GrlHook
        {
            public void CarHook(Sim sim) { GrlArm((object)this, sim, 0); CarOrig(sim); }
            public void CarOrig(Sim sim) { } // receives GoToPointState.PreCarRouteCallback's original header
            public void BoatHook(Sim sim) { GrlArm((object)this, sim, 1); BoatOrig(sim); }
            public void BoatOrig(Sim sim) { } // receives GoToPointState.PreBoatRouteCallback's original header
            public void TrainHook(Sim sim) { GrlArm((object)this, sim, 2); TrainOrig(sim); }
            public void TrainOrig(Sim sim) { } // receives GoToPointState.PreHoverTrainRouteCallback's original header
        }
    }
}
