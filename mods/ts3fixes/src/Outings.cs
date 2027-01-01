using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Outings and meetings that went wrong (docs/12735). Four switches, all ON by default (EA bugs). No tuning change, nothing new in a save. [verified, decompiled]
    //
    //   horseshowvisit  Pets: EquestrianCenter has a row in the venue table (2 visitors, 6 when the player is there, only while IsShowing), but OnStartupRabbitHole
    //                   never makes the offer that Theatre makes (AutonomouslyAttendShow in MetaAds), so nobody ever comes. The list is not saved: EA fills it
    //                   at every start of the object. IsOpenAt stays true for two hours after the doors have closed; EA's own IsShowHappening asks both.
    //   dogwalkfar      Pets: VisitCommunityLot.Run turns one in four trips with a dog into GoForWalkWithDog, which never takes a car, however far the lot is.
    //                   The normal trip may not take a car either in half of the cases (ChanceOfGoingToCommunityLotByCar); so far, with a dog, it always may.
    //   wolfjig         Supernatural: OccultWerewolf.PracticeFight.Run looks for a better spot for its jig and forgets to put the jig there. MagicWand does.
    //   horsereach      Pets: horses may use no stairs (Stairs.IsAllowedThrough), but no test asks before a horse chooses a person up there, again and again.
    //                   objfailmemo leaves persons out, so this is a small memory of its own, fed and asked at the same two places (ObjFailMemo.cs).
    public static partial class Fixes
    {
        const int kOtgShow = 124280;   // buildings that start without the offer (off) / offers made (on) / errors
        const int kOtgDog = 124290;    // far trips turned into a dog walk (off) / left as a trip (on) / errors / ways planned with a car again (on). The first two per dog asked about
        const int kOtgWolf = 124300;   // jigs left on the bad spot (off) / put on the free one (on) / errors
        const int kOtgHorse = 124310;  // choices of a person the horse has just failed to reach: let through (off) / left out (on) / errors

        const float kOtgWalkFar = 300f;     // metres in a straight line; a dog walk of 235 m took five hours
        const float kOtgLeaveMinutes = 30f; // how long a horse leaves the person alone
        const int kOtgNotes = 64;

        static void ApplyOutings()
        {
            Patch(typeof(EquestrianCenter), "OnStartupRabbitHole", Type.EmptyTypes, typeof(OtgStartHook), "StartHook", "StartOrig");
            Patch(typeof(EquestrianCenter), "IsOpenAt", new Type[] { typeof(float) }, typeof(OtgOpenHook), "OpenHook", "OpenOrig");
            World.OnWorldLoadFinishedEventHandler -= OtgLoaded;
            World.OnWorldLoadFinishedEventHandler += OtgLoaded;

            Patch(typeof(Sim.GoForWalkWithDog), "ActorCanWalkTarget", new Type[] { typeof(Sim), typeof(Sim) }, typeof(OtgDogHook), "WalkHook", "WalkOrig");
            Patch(typeof(Lot), "PlanToLotEx", new Type[] { typeof(Route) }, typeof(OtgWayHook), "WayHook", "WayOrig");

            Patch(typeof(GlobalFunctions), "FindGoodLocationNearby", new Type[] { typeof(IGameObject), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() },
                typeof(OtgSpotHook), "SpotHook", "SpotOrig");
        }

        // Buildings that started before the hooks went in, and the memory of the world before.
        static void OtgLoaded(object sender, EventArgs e)
        {
            try
            {
                sOtgFar.Clear();
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return;
                foreach (EquestrianCenter b in Sims3.Gameplay.Queries.GetObjects<EquestrianCenter>()) OtgOffer(b);
            }
            catch (Exception) { PatchCounters()[kOtgShow + 2]++; }
        }

        // ---- horseshowvisit ------------------------------------------------------------------------------------------------

        static int OtgOffers(EquestrianCenter b)
        {
            int n = 0;
            foreach (object o in b.MetaAds)
            {
                InteractionObjectPair p = o as InteractionObjectPair;
                if (p != null && p.InteractionDefinition == ShowVenue.AutonomouslyAttendShow.Singleton) n++;
            }
            return n;
        }

        static void OtgOffer(EquestrianCenter b)
        {
            try
            {
                if (b == null || b.HasBeenDestroyed || OtgOffers(b) > 0) return;
                if (!ShortcutOn("horseshowvisit")) { PatchCounters()[kOtgShow]++; return; }
                b.MetaAds.Add(new InteractionObjectPair(ShowVenue.AutonomouslyAttendShow.Singleton, b));
                PatchCounters()[kOtgShow + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgShow + 2]++; }
        }

        public class OtgStartHook
        {
            public void StartHook()
            {
                StartOrig();
                OtgOffer((EquestrianCenter)(object)this);
            }
            public void StartOrig() { } // receives EquestrianCenter.OnStartupRabbitHole
        }

        // Only IsShowing asks this, for the venue table: how many visitors are wanted now. IsShowing itself stays as it is: EA calls it by reflection.
        public class OtgOpenHook
        {
            public bool OpenHook(float hours24)
            {
                bool r = OpenOrig(hours24);
                return r && ShortcutOn("horseshowvisit") ? ((EquestrianCenter)(object)this).IsShowHappening() : r;
            }
            public bool OpenOrig(float hours24) { return false; } // receives EquestrianCenter.IsOpenAt
        }

        // ---- dogwalkfar ----------------------------------------------------------------------------------------------------

        static readonly FieldInfo sOtgCompany = typeof(VisitCommunityLot).GetField("mFollowers", kInstAll);

        // The unplayed Sim's own trip that is running, when its lot is too far for a walk; else null.
        static VisitCommunityLot OtgFarTrip(Sim a)
        {
            VisitCommunityLot v = a == null ? null : a.CurrentInteraction as VisitCommunityLot;
            if (v == null || !v.Autonomous || v.Target == null || a.IsSelectable || a.IsInActiveHousehold) return null;
            Vector3 way = v.Target.EntryPoint() - a.Position;
            way.y = 0f;
            return way.Length() > kOtgWalkFar ? v : null;
        }

        static bool OtgTooFar(Sim a)
        {
            try
            {
                if (OtgFarTrip(a) == null) return false;
                bool on = ShortcutOn("dogwalkfar");
                PatchCounters()[on ? kOtgDog + 1 : kOtgDog]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgDog + 2]++; return false; }
        }

        public class OtgDogHook
        {
            public static bool WalkHook(Sim a, Sim target) { return WalkOrig(a, target) && !OtgTooFar(a); }
            public static bool WalkOrig(Sim a, Sim target) { return false; } // receives Sim.GoForWalkWithDog.ActorCanWalkTarget
        }

        // EA draws whether such a trip may take a car. Far away with a dog it may, if this Sim may at all (CreateRoute knows).
        static void OtgByCar(Lot lot, Route r)
        {
            try
            {
                if (r == null || r.GetOption(Route.RouteOption.EnablePlanningAsCar)) return;
                Sim a = FibTaskSim();
                VisitCommunityLot v = OtgFarTrip(a);
                if (v == null || v.Target != lot || !a.CanDriveOrCallTaxi() || !ShortcutOn("dogwalkfar")) return;
                List<Sim> with = sOtgCompany.GetValue(v) as List<Sim>;
                bool dog = false;
                if (with != null) foreach (Sim s in with) if (s != null && s.IsADogSpecies) dog = true;
                if (!dog || !a.CreateRoute().GetOption(Route.RouteOption.EnablePlanningAsCar)) return;
                r.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
                PatchCounters()[kOtgDog + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgDog + 2]++; }
        }

        public class OtgWayHook
        {
            public RoutePlanResult WayHook(Route route)
            {
                OtgByCar((Lot)(object)this, route);
                return WayOrig(route);
            }
            public RoutePlanResult WayOrig(Route route) { return default(RoutePlanResult); } // receives Lot.PlanToLotEx
        }

        // ---- wolfjig -------------------------------------------------------------------------------------------------------

        static Vector3 sOtgSpot;  // the last answer, for the check

        static void OtgMeet(SocialJigTwoPerson jig, Vector3 position, Vector3 forward)
        {
            try
            {
                Sim s = FibTaskSim();
                OccultWerewolf.PracticeFight f = s == null ? null : s.CurrentInteraction as OccultWerewolf.PracticeFight;
                if (f == null || !f.PrimarySim || f.Jig != jig) return;  // the partner's helper for the change of shape is moved by EA
                sOtgSpot = position;
                if (!ShortcutOn("wolfjig")) { PatchCounters()[kOtgWolf]++; return; }
                jig.SetPosition(position);
                jig.SetForward(forward);
                PatchCounters()[kOtgWolf + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgWolf + 2]++; }
        }

        public class OtgSpotHook
        {
            public static bool SpotHook(IGameObject obj, ref Vector3 position, ref Vector3 forward)
            {
                bool r = SpotOrig(obj, ref position, ref forward);
                if (r && obj is SocialJigTwoPerson) OtgMeet((SocialJigTwoPerson)obj, position, forward);
                return r;
            }
            public static bool SpotOrig(IGameObject obj, ref Vector3 position, ref Vector3 forward) { return false; } // receives GlobalFunctions.FindGoodLocationNearby (3 arguments)
        }

        // ---- horsereach ----------------------------------------------------------------------------------------------------

        // Numbers only: where the person was when the horse failed. Gone after half an hour, when the person is elsewhere, or after a way that worked.
        sealed class OtgNote { public long From, Until; public ulong Lot; public int Room, Level; public Vector3 At; }
        static readonly Dictionary<ulong, OtgNote> sOtgFar = new Dictionary<ulong, OtgNote>();

        static ulong OtgKey(Sim horse, Sim person) { return unchecked(horse.ObjectId.Value * 0x9E3779B97F4A7C15UL ^ person.ObjectId.Value); }

        static bool OtgBeside(Vector3 a, Vector3 b)
        {
            Vector3 d = a - b;
            bool floor = Math.Abs(d.y) < 0.5f;
            d.y = 0f;
            return floor && d.Length() < 2.5f;
        }

        static Sim OtgGoal(Sim horse)
        {
            InteractionInstance i = horse.CurrentInteraction;
            Sim p = i == null ? null : i.Target as Sim;
            return p == null || p == horse || p.HasBeenDestroyed || !p.IsHuman || horse.IsInBeingRiddenPosture ? null : p;
        }

        // from OfmPlan: a horse's way has failed (no path, no goal, or a stair or door it may not use)
        static void OtgNoWay(Sim horse)
        {
            try
            {
                Sim p = OtgGoal(horse);
                if (p == null || OtgBeside(p.Position, horse.Position)) return;
                long now = SimClock.CurrentTicks;
                if (sOtgFar.Count >= kOtgNotes)
                {
                    List<ulong> old = new List<ulong>();
                    foreach (KeyValuePair<ulong, OtgNote> k in sOtgFar) if (now >= k.Value.Until || now < k.Value.From) old.Add(k.Key);
                    foreach (ulong k in old) sOtgFar.Remove(k);
                    if (sOtgFar.Count >= kOtgNotes) sOtgFar.Clear();
                }
                OtgNote n = new OtgNote();
                n.From = now;
                n.Until = now + SimClock.ConvertToTicks(kOtgLeaveMinutes, TimeUnit.Minutes);
                n.Lot = p.LotCurrent == null ? 0UL : p.LotCurrent.LotId;
                n.Room = p.RoomId;
                n.Level = p.Level;
                n.At = p.Position;
                sOtgFar[OtgKey(horse, p)] = n;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgHorse + 2]++; }
        }

        // from OfmSuccess: a way right to the person. The nearest closed door, which pets go to after a failure, is not one.
        static void OtgReached(ScriptCore.Route r, Sim horse)
        {
            try
            {
                Sim p = OtgGoal(horse);
                if (p != null && OtgBeside(p.Position, r.GetApproximateOriginalDestination())) sOtgFar.Remove(OtgKey(horse, p));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgHorse + 2]++; }
        }

        // from OfmRefuse, before EA scores a choice; true = leave it out. Free will only, never an order.
        static bool OtgLeaves(Autonomy a, InteractionObjectPair iop)
        {
            try
            {
                if (a == null || iop == null || a.CurrentSearchType != AutonomySearchType.Autonomy) return false;
                Sim horse = a.Actor, p = iop.Target as Sim;
                if (horse == null || p == null || !horse.IsHorse) return false;
                ulong key = OtgKey(horse, p);
                OtgNote n;
                if (!sOtgFar.TryGetValue(key, out n)) return false;
                long now = SimClock.CurrentTicks;
                if (now < n.From || now >= n.Until || p.Level != n.Level || p.RoomId != n.Room || (p.LotCurrent == null ? 0UL : p.LotCurrent.LotId) != n.Lot || (p.Position - n.At).Length() > 10f)
                {
                    sOtgFar.Remove(key);
                    return false;
                }
                bool on = ShortcutOn("horsereach");
                PatchCounters()[on ? kOtgHorse + 1 : kOtgHorse]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOtgHorse + 2]++; return false; }
        }
    }
}
