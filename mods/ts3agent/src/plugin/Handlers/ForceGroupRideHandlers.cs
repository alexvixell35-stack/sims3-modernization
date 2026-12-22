using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // groupride_force (repro grouprideleave-force, docs/2745): GoHereWithSituation+GoToPointState.PreCarRouteCallback keeps
    // the leader waiting for as long as a follower's FollowerMeetUpAtPoint has not begun to run; the only exit is EA's
    // 60 sim-minute timeout, which ends the whole trip.
    //   {op: "setup"}  the active Sim (teen or older) as leader, the nearest NPC (not selectable, not of the active
    //                  household, human, teen or older, in the world, not in a rabbit hole) as follower, the community
    //                  lot farthest from the leader as destination (so EA plans a car leg). The follower's queue gets a
    //                  QueueChanged listener that takes EA's FollowerMeetUpAtPoint out of the queue list the moment EA
    //                  adds it, without any callback: the interaction then exists in the situation but never gets to
    //                  run, as for a follower held by an interaction that does not end. Then EA's own GoToLot with
    //                  Followers = [follower] is queued on the leader as a player order. Counters taken.
    //   {op: "read"}   line "grouprideleave force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the deltas since
    //                  setup. BROKEN = the follower's interaction was held and would (29951) is up, nothing taken out;
    //                  FIXED = it was held and fixed (29950) is up.
    //   {op: "undo"}   the listener removed, the leader's queue cleared (EA ends the situation), nothing else to restore.
    public static partial class Handlers
    {
        const int kGrfFixed = 29950, kGrfWould = 29951, kGrfErr = 29952, kGrfArmed = 29953, kGrfLast = 29955;
        static Sim sGrfLeader, sGrfFollower;
        static InteractionQueue.QueueChangedCallback sGrfListener;
        static int sGrfHeld;
        static int[] sGrfBase;
        static string sGrfFacts;

        static void RegisterForceGroupRide() { Dispatcher.Register("groupride_force", ForceGroupRide); }

        static void GrfOnQueueChanged()
        {
            try
            {
                Sim f = sGrfFollower;
                if (f == null || f.HasBeenDestroyed || f.InteractionQueue == null) return;
                FieldInfo fi = typeof(InteractionQueue).GetField("mInteractionList", BindingFlags.Instance | BindingFlags.NonPublic);
                List<InteractionInstance> list = fi == null ? null : fi.GetValue(f.InteractionQueue) as List<InteractionInstance>;
                if (list == null) return;
                for (int i = list.Count - 1; i >= 0; i--)
                    if (list[i] is FollowerMeetUpAtPoint && f.InteractionQueue.GetCurrentInteraction() != list[i]) { list.RemoveAt(i); sGrfHeld++; }
            }
            catch (Exception) { }
        }

        static void GrfUnlisten()
        {
            if (sGrfListener != null && sGrfFollower != null && !sGrfFollower.HasBeenDestroyed && sGrfFollower.InteractionQueue != null) sGrfFollower.InteractionQueue.QueueChanged -= sGrfListener;
            sGrfListener = null;
        }

        static object ForceGroupRide(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                GrfUnlisten();
                bool cleared = false;
                if (sGrfLeader != null && !sGrfLeader.HasBeenDestroyed && sGrfLeader.InteractionQueue != null) { sGrfLeader.InteractionQueue.CancelAllInteractions(); cleared = true; }
                u["leader_queue_cleared"] = cleared;
                return u;
            }
            if (op == "setup")
            {
                GrfUnlisten();
                Sim leader = Sim.ActiveActor;
                if (leader == null || leader.HasBeenDestroyed || !leader.InWorld || leader.SimDescription == null || !leader.SimDescription.TeenOrAbove)
                    throw new McpException("groupride_force: no active Sim of teen age or older in the world");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= kGrfLast) throw new McpException("groupride_force: ts3fixes counters too short (this ts3fixes build has no grouprideleave)");
                Household act = Household.ActiveHousehold;
                Sim follower = null;
                float best = float.MaxValue;
                if (LotManager.Actors != null)
                    foreach (Sim s in new List<Sim>(LotManager.Actors))
                    {
                        if (s == null || s == leader || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.InteractionQueue == null) continue;
                        if (s.IsSelectable || s.Household == null || s.Household == act || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.RabbitHoleCurrent != null) continue;
                        float d = (s.Position - leader.Position).LengthSqr();
                        if (d < best) { best = d; follower = s; }
                    }
                if (follower == null) throw new McpException("groupride_force: no NPC of teen age or older in the world (the case cannot be shown in this save now)");
                Lot dest = null;
                float far = -1f;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == leader.LotCurrent) continue;
                    float d = (l.GetCenterPosition() - leader.Position).LengthSqr();
                    if (d > far) { far = d; dest = l; }
                }
                if (dest == null) throw new McpException("groupride_force: no community lot to go to");
                leader.InteractionQueue.CancelAllInteractions();
                sGrfLeader = leader; sGrfFollower = follower; sGrfHeld = 0;
                sGrfListener = new InteractionQueue.QueueChangedCallback(GrfOnQueueChanged);
                follower.InteractionQueue.QueueChanged += sGrfListener;
                GoToLot g = GoToLot.Singleton.CreateInstance(dest, leader, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as GoToLot;
                if (g == null) { GrfUnlisten(); throw new McpException("groupride_force: GoToLot not made"); }
                g.Followers = new List<Sim>(new Sim[] { follower });
                sGrfBase = (int[])c.Clone();
                if (!leader.InteractionQueue.Add(g)) { GrfUnlisten(); throw new McpException("groupride_force: the leader's queue refused GoToLot"); }
                sGrfFacts = "leader " + leader.FullName + ", NPC follower " + follower.FullName + " (" + Math.Sqrt(best).ToString("F0") + " m away), to " + dest.Name + " (" + Math.Sqrt(far).ToString("F0") + " m)";
                Dictionary<string, object> r0 = Util.Obj();
                r0["facts"] = sGrfFacts;
                return r0;
            }
            if (op != "read") throw new McpException("groupride_force: op setup|read|undo");
            if (sGrfBase == null || sGrfLeader == null || sGrfFollower == null) throw new McpException("groupride_force: run op setup first");
            int[] n = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int fixd = n[kGrfFixed] - sGrfBase[kGrfFixed], would = n[kGrfWould] - sGrfBase[kGrfWould], err = n[kGrfErr] - sGrfBase[kGrfErr], armed = n[kGrfArmed] - sGrfBase[kGrfArmed];
            GoHereWithSituation sit = sGrfLeader.HasBeenDestroyed ? null : sGrfLeader.GetSituationOfType<GoHereWithSituation>();
            bool inGroup = sit != null && sit.Followers != null && sit.Followers.Contains(sGrfFollower);
            bool seated = !sGrfLeader.HasBeenDestroyed && sGrfLeader.Posture != null && sGrfLeader.Posture.Container is Vehicle;
            bool? on = ModOn("grouprideleave");
            string verdict = err > 0 || sGrfHeld == 0 ? "NOBUG" : on == true ? (fixd > 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "grouprideleave force (switch " + (on == true ? "on" : "off") + "): " + sGrfFacts + "; follower interaction held " + sGrfHeld + ", trip running " + (sit != null && sit.IsRunning)
                + ", follower in the group " + inGroup + ", leader in a vehicle " + seated + "; armed " + armed + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kGrfWould] = would; res["fixed_" + kGrfFixed] = fixd; res["errors_" + kGrfErr] = err;
            return res;
        }
    }
}
