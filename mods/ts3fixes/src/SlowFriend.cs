using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Group trips (GoHereWithSituation) with one companion who is far behind (docs/12768). Three switches, all on.
    //
    // lonelywalk: when a trip ends without success, EA's CleanUp only sets a flag on the companions' meet-up orders, and that order reads the flag after its walk.
    //   So an elder, a cat or a child walks on for hours to a place where nobody waits. Here the order of such a companion is taken back as EA's RemoveFollower does,
    //   once the leader is neither at the goal nor still on the way there. Looked at every sim-minute, from two minutes after the end: EA's visits try a second time
    //   at once, and that try fetches the companion itself.
    // putdowntoddler: a companion who carries a toddler nobody chose makes the toddler wait (FollowerWaitForPickUpPutDown). Nothing ends that wait when the carrier's
    //   own wait is over before it began. Here it ends once neither of the two is a companion of a trip. Noted when it begins, and again when a trip ends: the list is
    //   not in a save, and a wait that was saved goes on without beginning again.
    // nolatefriend: a trip succeeds only when all have come. After an hour it fails, and both visits try again with the same list. When the leader is already there,
    //   the companions who are not are left out of every later try of that visit; they keep their walk. The visit's own list stays as it is.
    //
    // What a player ordered: her trip always keeps everybody (nolatefriend), and lonelywalk leaves her own Sims walking, whom she can stop herself.
    // Nobody is moved. Not touched: trips that end with a teleport or out of the world (moving, travel), Sims in a vehicle.
    //
    // Counters, each: would (off) / done (on) / errors. 125370 lonelywalk, 125380 putdowntoddler, 125390 nolatefriend.
    public static partial class Fixes
    {
        const int kSlfrLonely = 125370, kSlfrPut = 125380, kSlfrLate = 125390;
        const float kSlfrGrace = 2f;      // sim-minutes after the end of a trip before a companion is looked at
        const float kSlfrNear = 15f;      // metres from the goal that count as being there: the way to a mailbox can end outside the lot

        static readonly FieldInfo sSlfrFail = typeof(GoHereWithSituation).GetField("mOnFailBehavior", kInstAll);

        sealed class SlfrWalk
        {
            public Sim Friend, Leader, Owner;
            public InteractionInstance Order, LeadOrder, OwnOrder;
            public Lot Goal;
            public Vector3 Point;
            public bool Chosen;
            public DateAndTime Ended;
        }
        sealed class SlfrWait { public Sim Who, With; public InteractionInstance Order; }
        sealed class SlfrTry { public InteractionInstance Order; public Sim Leader; public Vector3 Point; }

        static readonly List<SlfrWalk> sSlfrWalks = new List<SlfrWalk>();
        static readonly List<SlfrWait> sSlfrWaits = new List<SlfrWait>();
        static readonly List<SlfrTry> sSlfrTries = new List<SlfrTry>();
        static AlarmHandle sSlfrAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sSlfrBy;   // who gave that handle out; every world has its own
        static bool sSlfrLeaving;      // from the order to leave a world until the next one loads
        // Which of the harness check's own Sims the three switches helped; empty in play.
        static readonly List<ulong> sSlfrFreed = new List<ulong>(), sSlfrPutDown = new List<ulong>(), sSlfrWent = new List<ulong>(), sSlfrCalled = new List<ulong>();

        static void ApplySlowFriend()
        {
            World.OnWorldQuitEventHandler -= SlfrWorldQuit;
            World.OnWorldQuitEventHandler += SlfrWorldQuit;
            World.OnWorldLoadStartedEventHandler -= SlfrWorldLoads;
            World.OnWorldLoadStartedEventHandler += SlfrWorldLoads;
            World.OnWorldLoadFinishedEventHandler -= SlfrWorldLoads;
            World.OnWorldLoadFinishedEventHandler += SlfrWorldLoads;
            if (sSlfrFail == null) AppliedLog().Add("lonelywalk: not found: mOnFailBehavior");
            else Patch(typeof(GoHereWithSituation), "CleanUp", Type.EmptyTypes, typeof(SlfrEndHook), "EndHook", "EndOrig");
            Patch(typeof(FollowerWaitForPickUpPutDown), "Run", Type.EmptyTypes, typeof(SlfrWaitHook), "WaitHook", "WaitOrig");
            // FollowVeh.cs (main) and WalkInstead.cs swap the same method. Any order works: each hands on the list it was given or a shorter copy.
            Patch(typeof(SimRoutingComponent), "DoRouteWithFollowers",
                new Type[] { typeof(Route), typeof(List<Sim>), typeof(GoHereWithSituation.OnFailBehavior), typeof(Vector3) },
                typeof(SlfrAgainHook), "AgainHook", "AgainOrig");
        }

        // ---- shared ----

        static bool SlfrGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.Autonomy == null; }

        static bool SlfrFollows(Sim s) { return !SlfrGone(s) && s.Autonomy.SituationComponent != null && s.Autonomy.SituationComponent.InSituationOfType(typeof(GoHereWithSituation)); }

        static bool SlfrRuns(Sim s, InteractionInstance order) { return order != null && !SlfrGone(s) && s.InteractionQueue.IsRunning(order, true); }

        static bool SlfrAt(Sim s, Lot goal, Vector3 point)
        {
            if (SlfrGone(s) || !s.InWorld) return false;
            if (goal != null && s.LotCurrent == goal) return true;
            return point != Vector3.Invalid && (s.Position - point).LengthSqr() < kSlfrNear * kSlfrNear;
        }

        static bool SlfrPlayers(Sim s) { return s != null && (s.IsSelectable || IsPlayerSim(s)); }

        static bool SlfrIsVisit(InteractionInstance order) { return order is VisitLot || order is VisitCommunityLot; }

        static void SlfrForget()
        {
            sSlfrWalks.Clear(); sSlfrWaits.Clear(); sSlfrTries.Clear();
            sSlfrAlarm = AlarmHandle.kInvalidHandle; sSlfrBy = null;
        }

        static void SlfrWorldQuit(object sender, EventArgs e) { sSlfrLeaving = true; SlfrForget(); }

        static void SlfrWorldLoads(object sender, EventArgs e) { sSlfrLeaving = false; }

        // Before anything is noted. EA ends every trip after the quit event, while the old alarms still live: those trips are not noted (false).
        // Lists and handle of another world's alarms are dropped.
        static bool SlfrReady()
        {
            AlarmManager now = AlarmManager.Global;
            if (sSlfrLeaving || now == null) return false;
            if (!ReferenceEquals(sSlfrBy, now)) { SlfrForget(); sSlfrBy = now; }
            return true;
        }

        // For the harness check: remembers a test Sim who was helped.
        static void SlfrMark(List<ulong> helped, Sim s) { if (sSlfrMade.Contains(s.SimDescription)) helped.Add(s.SimDescription.SimDescriptionId); }

        static void SlfrArm()
        {
            if (sSlfrAlarm == AlarmHandle.kInvalidHandle && (sSlfrWalks.Count > 0 || sSlfrWaits.Count > 0))
                sSlfrAlarm = AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, SlfrTick, "Slow friend", AlarmType.NeverPersisted, null);
        }

        static void SlfrTick()
        {
            if (!SlfrReady()) return;
            sSlfrAlarm = AlarmHandle.kInvalidHandle;
            for (int i = sSlfrWalks.Count - 1; i >= 0; i--)
                try { if (SlfrWalkDone(sSlfrWalks[i])) sSlfrWalks.RemoveAt(i); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSlfrLonely + 2]++; sSlfrWalks.RemoveAt(i); }
            for (int i = sSlfrWaits.Count - 1; i >= 0; i--)
                try { if (SlfrWaitDone(sSlfrWaits[i])) sSlfrWaits.RemoveAt(i); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSlfrPut + 2]++; sSlfrWaits.RemoveAt(i); }
            SlfrArm();
        }

        // ---- lonelywalk ----

        public class SlfrEndHook
        {
            public void EndHook()
            {
                SlfrTripWaits((GoHereWithSituation)(object)this);
                SlfrTripEnds((GoHereWithSituation)(object)this);
                EndOrig();
            }
            public void EndOrig() { } // receives GoHereWithSituation.CleanUp's body
        }

        // Before EA empties the trip: who still has his meet-up order, and where the leader was going.
        static void SlfrTripEnds(GoHereWithSituation trip)
        {
            try
            {
                if (!SlfrReady() || trip.Success || trip.Leader == null || trip.Owner == null || trip.RouteToFollow == null || trip.FollowerInteractions.Count == 0 || TravelUtil.PlayerMadeTravelRequest
                    || (GoHereWithSituation.OnFailBehavior)sSlfrFail.GetValue(trip) != GoHereWithSituation.OnFailBehavior.None) return;
                InteractionInstance own = trip.Owner.CurrentInteraction;
                Vector3 point = trip.RouteToFollow.GetDestPoint();
                Lot goal = SlfrIsVisit(own) ? own.Target as Lot : point == Vector3.Invalid ? null : LotManager.GetLotAtPoint(point);
                if (goal != null && goal.IsWorldLot) goal = null;
                bool chosen = SlfrPlayers(trip.Owner) && own != null && !own.Autonomous;
                foreach (KeyValuePair<Sim, FollowerMeetUpAtPoint> p in trip.FollowerInteractions)
                {
                    Sim s = p.Key;
                    if (p.Value == null || p.Value.Exiting || SlfrGone(s) || chosen && SlfrPlayers(s) || !SlfrRuns(s, p.Value) && !s.InteractionQueue.HasInteraction(p.Value)) continue;
                    SlfrWalk w = new SlfrWalk();
                    w.Friend = s; w.Leader = trip.Leader; w.Owner = trip.Owner;
                    w.Order = p.Value; w.LeadOrder = trip.LeaderInteraction; w.OwnOrder = own;
                    w.Goal = goal; w.Point = point; w.Ended = SimClock.CurrentTime();
                    sSlfrWalks.Add(w);
                }
                SlfrArm();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlfrLonely + 2]++; }
        }

        // True: nothing more to look at.
        static bool SlfrWalkDone(SlfrWalk w)
        {
            Sim s = w.Friend;
            if (SlfrGone(s) || !SlfrRuns(s, w.Order) && !s.InteractionQueue.HasInteraction(w.Order)) return true;
            if (SimClock.ElapsedTime(TimeUnit.Minutes, w.Ended) < kSlfrGrace || SlfrFollows(s)) return false;       // a new trip has him: its own meet-up takes over
            if (!SlfrRuns(s, w.Order) || !s.IsRouting || s.Posture is SittingInVehicle) return false;
            if (SlfrRuns(w.Leader, w.LeadOrder) || SlfrRuns(w.Owner, w.OwnOrder)) return false;                     // still on the way there, or trying again
            if (SlfrAt(w.Leader, w.Goal, w.Point) || SlfrAt(w.Owner, w.Goal, w.Point)) return false;                // somebody is there to meet
            if (!ShortcutOn("lonelywalk")) { PatchCounters()[kSlfrLonely]++; return true; }
            s.InteractionQueue.RemoveInteractionByRef(w.Order);
            SlfrMark(sSlfrFreed, s);
            PatchCounters()[kSlfrLonely + 1]++;
            return true;
        }

        // ---- putdowntoddler ----

        public class SlfrWaitHook : FollowerWaitForPickUpPutDown
        {
            public bool WaitHook() { SlfrWaitBegins(this, Actor, Target); return WaitOrig(); }
            public bool WaitOrig() { return false; } // receives FollowerWaitForPickUpPutDown.Run's body
        }

        static void SlfrWaitBegins(InteractionInstance order, Sim who, Sim with)
        {
            try
            {
                if (order == null || !SlfrReady()) return;
                for (int i = 0; i < sSlfrWaits.Count; i++) if (ReferenceEquals(sSlfrWaits[i].Order, order)) return;
                SlfrWait w = new SlfrWait();
                w.Order = order; w.Who = who; w.With = with;
                sSlfrWaits.Add(w);
                SlfrArm();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlfrPut + 2]++; }
        }

        // Before EA empties any trip: waits of its companions, and of whom they hold or are held by, that began before the game was saved and loaded.
        static void SlfrTripWaits(GoHereWithSituation trip)
        {
            try
            {
                for (int i = 0; i < trip.Followers.Count; i++)
                {
                    Sim s = trip.Followers[i];
                    if (SlfrGone(s)) continue;
                    SlfrNoteWait(s);
                    SlfrNoteWait(SlfrHeld(s));
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlfrPut + 2]++; }
        }

        static void SlfrNoteWait(Sim s)
        {
            FollowerWaitForPickUpPutDown order = SlfrGone(s) ? null : s.CurrentInteraction as FollowerWaitForPickUpPutDown;
            if (order != null) SlfrWaitBegins(order, s, order.Target);
        }

        // Whoever holds this Sim or is held by him.
        static Sim SlfrHeld(Sim s)
        {
            Sim holder = s.Posture != null ? s.Posture.Container as Sim : null;
            if (holder != null && holder != s) return holder;
            return s.CarryingChildPosture != null ? s.CarryingChildPosture.Child : null;
        }

        // The other of the two: the order's target, or whoever holds or is held by a Sim who waits for himself.
        static Sim SlfrPartner(SlfrWait w)
        {
            return w.With != null && w.With != w.Who ? w.With : SlfrHeld(w.Who);
        }

        static bool SlfrWaitDone(SlfrWait w)
        {
            if (!SlfrRuns(w.Who, w.Order)) return true;
            // EA adds every companion to the trip, and one of the two is always a companion while it lasts.
            if (SlfrFollows(w.Who) || SlfrFollows(SlfrPartner(w))) return false;
            if (!ShortcutOn("putdowntoddler")) { PatchCounters()[kSlfrPut]++; return true; }
            w.Who.AddExitReason(ExitReason.Finished);
            SlfrMark(sSlfrPutDown, w.Who);
            PatchCounters()[kSlfrPut + 1]++;
            return true;
        }

        // ---- nolatefriend ----

        public class SlfrAgainHook : SimRoutingComponent
        {
            public bool AgainHook(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation)
            {
                bool there = AgainOrig(r, SlfrWho(OwnerSim, followers), failBehavior, teleportLocation);
                SlfrTried(OwnerSim, r, there);
                return there;
            }
            public bool AgainOrig(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation) { return false; } // receives SimRoutingComponent.DoRouteWithFollowers' body
        }

        // After each try of a visit: a failed one is remembered by its order, so that every later one of the same visit is known.
        // VisitLot can try a third time after a second try that went well.
        static void SlfrTried(Sim leader, Route r, bool there)
        {
            try
            {
                if (!SlfrReady()) return;
                for (int i = sSlfrTries.Count - 1; i >= 0; i--) if (!SlfrRuns(sSlfrTries[i].Leader, sSlfrTries[i].Order)) sSlfrTries.RemoveAt(i);  // that visit is over
                InteractionInstance order = there || SlfrGone(leader) ? null : leader.CurrentInteraction;
                if (!SlfrIsVisit(order) || SlfrTryOf(order) != null) return;
                SlfrTry t = new SlfrTry();
                t.Order = order; t.Leader = leader; t.Point = r == null ? Vector3.Invalid : r.GetDestPoint();
                sSlfrTries.Add(t);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlfrLate + 2]++; }
        }

        static SlfrTry SlfrTryOf(InteractionInstance order)
        {
            for (int i = 0; i < sSlfrTries.Count; i++) if (ReferenceEquals(sSlfrTries[i].Order, order)) return sSlfrTries[i];
            return null;
        }

        // Still walking to the last meeting point, and will walk on. When the leader's own way failed, EA's RemoveFollower has cancelled that order of everybody.
        // The next try begins in the same moment, before they have stopped: the order is still their current one, but it ends now, so the next try must call them.
        // Who is carried or rides has the order too, but only the carrier or the horse walks. So both of a pair get the same answer.
        static bool SlfrStillComes(Sim s, Sim leader)
        {
            Sim walker = SlfrWalker(s);
            if (SlfrGone(walker)) return false;
            FollowerMeetUpAtPoint order = walker.CurrentInteraction as FollowerMeetUpAtPoint;
            if (order == null || !order.Exiting) return false;
            if (!walker.HasExitReason(ExitReason.CanceledByScript | ExitReason.UserCanceled)) return walker.IsRouting;
            SlfrMark(sSlfrCalled, leader);
            return false;
        }

        // Who really walks. Container alone does not tell: the carrier's posture and the ridden horse's name the other one of the pair there.
        static Sim SlfrWalker(Sim s)
        {
            Posture p = s.Posture;
            Sim holder = p is BeingCarriedPosture || p is BeingCarriedPetPosture || p is RidingPosture ? p.Container as Sim : null;
            return holder != null ? holder : s;
        }

        // The companions for this try: the same list, or on a later try with the leader at the goal a copy without those who are not there.
        static List<Sim> SlfrWho(Sim leader, List<Sim> followers)
        {
            try
            {
                if (followers == null || followers.Count == 0 || sSlfrTries.Count == 0 || SlfrGone(leader)) return followers;
                InteractionInstance order = leader.CurrentInteraction;
                if (!SlfrIsVisit(order) || SlfrPlayers(leader) && !order.Autonomous) return followers;
                SlfrTry first = SlfrTryOf(order);
                Lot goal = order.Target as Lot;
                if (first == null || goal == null || goal.IsWorldLot || !SlfrAt(leader, goal, first.Point))  // there: on the lot, or where the failed try led (the mailbox)
                    return followers;
                List<Sim> here = new List<Sim>();
                for (int i = 0; i < followers.Count; i++)
                    if (followers[i] == null || SlfrAt(followers[i], goal, first.Point) || !SlfrStillComes(followers[i], leader)) here.Add(followers[i]);
                if (here.Count == followers.Count) return followers;
                if (!ShortcutOn("nolatefriend")) { PatchCounters()[kSlfrLate]++; return followers; }
                SlfrMark(sSlfrWent, leader);
                PatchCounters()[kSlfrLate + 1]++;
                return here;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlfrLate + 2]++; return followers; }
        }
    }
}
