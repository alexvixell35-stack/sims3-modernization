using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // groupride_force (repro grouprideleave-force, docs/2745): SIMULATED, op run only, one command per arm, no trip.
    // GoHereWithSituation+GoToPointState.PreCarRouteCallback keeps the leader waiting while
    //   (mSimsRouting.Count > 1 || Parent.FollowersStarted < Parent.Followers.Count) && Parent.IsRunning
    // The command builds that state with EA's own classes: the active Sim as leader (read only, it gets no order), one town
    // Sim as follower, EA's GoHereWithSituation (not begun, so nothing routes) in its GoToPointState, and a
    // FollowerMeetUpAtPoint that never went into the follower's queue and still holds its route request. Then
    // Ts3Fixes.Fixes.GrlTick is called as our alarm calls it, and EA's own loop test is read before and after.
    // BROKEN = the test still holds the leader (would 29951 up); FIXED = the follower is out of the group and the test no
    // longer holds (fixed 29950 up). EA's Exit ends the situation in the same command (roles, alarm, route callback).
    // Not covered: the hook on EA's callback and the alarm's time.
    public static partial class Handlers
    {
        const int kGrfFixed = 29950, kGrfWould = 29951, kGrfErr = 29952, kGrfLast = 29955;

        static void RegisterForceGroupRide() { Dispatcher.Register("groupride_force", ForceGroupRide); }

        static void GrfNoRoute(Sim sim, bool success) { }

        // EA's loop test in PreCarRouteCallback, from the live objects.
        static bool GrfHeld(GoHereWithSituation sit, List<Sim> routing)
        {
            return (routing.Count > 1 || sit.FollowersStarted < sit.Followers.Count) && sit.IsRunning;
        }

        static object ForceGroupRide(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") != "run") throw new McpException("groupride_force: op run");
            const BindingFlags kAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type fixes = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fixes = asm.GetType("Ts3Fixes.Fixes", false); if (fixes != null) break; }
            MethodInfo tick = fixes == null ? null : fixes.GetMethod("GrlTick", kAny);
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (tick == null || c == null || c.Length <= kGrfLast) throw new McpException("groupride_force: this ts3fixes build has no grouprideleave");
            Type stateType = typeof(GoHereWithSituation).GetNestedType("GoToPointState", kAny);
            ConstructorInfo make = stateType == null ? null : stateType.GetConstructor(kAny, null, new Type[] { typeof(GoHereWithSituation) }, null);
            FieldInfo routingF = stateType == null ? null : stateType.GetField("mSimsRouting", kAny);
            FieldInfo childF = typeof(Situation).GetField("mChild", kAny), runningF = typeof(GoHereWithSituation).GetField("mbRunning", kAny);
            FieldInfo requestF = typeof(GoHereWithHoldingInteraction).GetField("mRoutingCallback", kAny);
            if (make == null || routingF == null || childF == null || runningF == null || requestF == null) throw new McpException("groupride_force: GoHereWithSituation members not found");

            Sim leader = Sim.ActiveActor;
            if (leader == null || leader.HasBeenDestroyed || !leader.InWorld || leader.SimDescription == null || !leader.SimDescription.TeenOrAbove || leader.GetSituationOfType<GoHereWithSituation>() != null)
                throw new McpException("groupride_force: no active Sim of teen age or older outside a group trip");
            Household act = Household.ActiveHousehold;
            Sim follower = null;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s == leader || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.InteractionQueue == null || s.Autonomy == null || s.Posture == null) continue;
                if (s.IsSelectable || s.Household == null || s.Household == act || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.RabbitHoleCurrent != null) continue;
                if (s.Posture.Container is Sim || s.GetSituationOfType<GoHereWithSituation>() != null) continue;
                follower = s;
                break;
            }
            if (follower == null) throw new McpException("groupride_force: no town Sim of teen age or older in the world");

            GoHereWithSituation sit = null;
            try
            {
                sit = new GoHereWithSituation(leader, leader, new List<Sim>(new Sim[] { follower }), null, null, GoHereWithSituation.OnFailBehavior.None, Vector3.Invalid);
                if (!sit.Followers.Contains(follower)) throw new McpException("groupride_force: EA's situation did not take the follower");
                InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                // EA's follower interaction reads its target from the leader's interaction; neither goes into a queue
                LeaderGoHereWith lead = LeaderGoHereWith.Singleton.CreateInstance(Terrain.Singleton, leader, prio, false, true) as LeaderGoHereWith;
                if (lead == null) throw new McpException("groupride_force: LeaderGoHereWith not made");
                lead.SetTargetPosition(leader.Position);
                sit.LeaderInteraction = lead;
                FollowerMeetUpAtPoint meet = new FollowerMeetUpAtPoint.Definition(sit).CreateInstance(Terrain.Singleton, follower, prio, false, true) as FollowerMeetUpAtPoint;
                if (meet == null) throw new McpException("groupride_force: FollowerMeetUpAtPoint not made");
                requestF.SetValue(meet, new GoHereWithSituation.RouteCompleteDelegate(GrfNoRoute));
                sit.FollowerInteractions[follower] = meet;
                object state = make.Invoke(new object[] { sit });
                List<Sim> routing = (List<Sim>)routingF.GetValue(state);
                routing.Add(leader);
                routing.Add(follower);
                childF.SetValue(sit, state);  // not SetState: its Init starts the routes
                runningF.SetValue(sit, true);

                bool before = GrfHeld(sit, routing);
                int f0 = c[kGrfFixed], w0 = c[kGrfWould], e0 = c[kGrfErr];
                tick.Invoke(null, new object[] { state, sit, 0 });
                int fixd = c[kGrfFixed] - f0, would = c[kGrfWould] - w0, err = c[kGrfErr] - e0;
                bool after = GrfHeld(sit, routing), inGroup = sit.Followers.Contains(follower), running = sit.IsRunning;
                bool? on = ModOn("grouprideleave");
                string verdict = err > 0 || !before || !running ? "NOBUG"
                    : on != true && after && inGroup && would > 0 && fixd == 0 ? "BROKEN"
                    : on == true && !after && !inGroup && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "grouprideleave force (switch " + (on == true ? "on" : "off") + "): simulated, a leader and one town Sim whose meet-up never starts; leader held before " + before + ", after " + after
                    + ", follower in the group " + inGroup + ", trip running " + running + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
                res["would_" + kGrfWould] = would; res["fixed_" + kGrfFixed] = fixd; res["errors_" + kGrfErr] = err;
                return res;
            }
            finally
            {
                if (sit != null) sit.Exit();
            }
        }
    }
}
