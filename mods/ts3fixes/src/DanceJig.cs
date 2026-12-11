using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // dancejigfail / dancejigfailhh (tuning kDanceJigFail / kDanceJigFailHh, off by default; docs/385 §2).
    // [verified, decompiled Stereo.cs / DanceFloorStore.cs / Sim.cs] Stereo.DanceSolo.RouteToAndPlaceDancingJig (BaseRun of
    // every stereo, dance floor, fairy house and violin dance), DanceFloorStore.RouteToAndPlaceDancingJigIgnoringFloor and
    // Sim.RobotDance.RouteToAndPlaceDancingJig look for a free spot in the Sim's room when it cannot dance where it stands,
    // then walk there with `!route.PlanToPoint(spot).Succeeded() || !actor.DoRoute(route)`: a failed plan never reaches
    // DoRoute. What the Sim does after it: the interaction ends false with no exit reason; Cleanup destroys both jigs and
    // takes the Sim off the stereo's listeners, the floor's use list and the speaker's dancers (no stuck jig). But
    // SimRoutingComponent.DoRoute's failure path is skipped: no route-fail reaction and no ExitReason.RouteFailed, so
    // InteractionQueue never calls the stereo's UpdateBlockTime (only an ExitReason.CausesBlocking bit does) and autonomy
    // picks the same dance on the same stereo at once: walk to the stereo, fail the jig plan, end, again (the loop; route
    // logs: Stereo.DanceSolo 285 household jig plan failures, docs/882 §7).
    // Fix (switch on, Sim in scope: NPCs, household with dancejigfailhh, humans): the failed plan goes to actor.DoRoute like
    // every other failed walk: EA's DoRouteFailureBehavior (its rate-limited route-fail reaction) and ExitReason.RouteFailed
    // (EA's block time on the stereo for an autonomous dance), and the DoRoute rules (blockeduse / clipanim / reachuse2) see
    // the plan; a DoRoute that walks (one of those rules resolved it) places the jig as a planned walk would. Nothing else
    // changes: the spot search, the jig, the player's order (a player-ordered dance only gets EA's reaction). Off: counted.
    // Counters [9463] jig plans failed, [9464] handed to DoRoute, [9465] walked after the hand-over, [9466] would (off),
    // [9467] exempt (household without dancejigfailhh, or not human), [9468] errors.
    public static partial class Fixes
    {
        const int kDjFailed = 9463, kDjHandOver = 9464, kDjWalked = 9465, kDjWould = 9466, kDjExempt = 9467, kDjErrors = 9468;
        static string sDjLast = "";

        static void ApplyDanceJigFail()
        {
            if (!ShortcutOn("dancejigfail")) return;
            Type[] four = { typeof(Sim), typeof(IDanceable), typeof(IGameObject), typeof(bool) };
            TunedLog("kDanceJigFail", Patch(typeof(Stereo.DanceSolo), "RouteToAndPlaceDancingJig", four, typeof(DjHook), "SoloHook", "SoloOrig"), "dancejigfail Stereo.DanceSolo.RouteToAndPlaceDancingJig");
            TunedLog("kDanceJigFail", Patch(typeof(DanceFloorStore), "RouteToAndPlaceDancingJigIgnoringFloor", four, typeof(DjHook), "StoreHook", "StoreOrig"), "dancejigfail DanceFloorStore.RouteToAndPlaceDancingJigIgnoringFloor");
            TunedLog("kDanceJigFail", Patch(typeof(Sim.RobotDance), "RouteToAndPlaceDancingJig", new Type[] { typeof(Sim), typeof(IGameObject) }, typeof(DjHook), "RobotHook", "RobotOrig"),
                "dancejigfail Sim.RobotDance.RouteToAndPlaceDancingJig");
        }

        // The walk to the jig spot: EA's plan; a failed one goes to DoRoute when the Sim is in scope, else EA's silent false.
        static bool DjWalk(Sim actor, Vector3 spot, string site)
        {
            Route route = actor.CreateRoute();
            bool planned = route.PlanToPoint(spot).Succeeded();
            int step = DanceJigCore.kWalk;
            if (!planned)
            {
                int[] c = PatchCounters();
                c[kDjFailed]++;
                try { step = DanceJigCore.Decide(false, DanceJigCore.Scope(actor.IsHuman, IsPlayerSim(actor), ShortcutOn("dancejigfail"), ShortcutOn("dancejigfailhh"))); }
                catch (ResetException) { throw; }
                catch (Exception e) { c[kDjErrors]++; sDjLast = "error " + e.GetType().Name; step = DanceJigCore.kEaSilent; }
                if (step == DanceJigCore.kWould) c[kDjWould]++;
                else if (step == DanceJigCore.kExempt) c[kDjExempt]++;
                else if (step == DanceJigCore.kHandOver) c[kDjHandOver]++;
                sDjLast = site + " " + actor.FullName + " plan " + route.PlanResult.mType + ": " + (step == DanceJigCore.kHandOver ? "to DoRoute" : step == DanceJigCore.kWould ? "would hand over (off)" : "EA's silent false");
                if (step != DanceJigCore.kHandOver) return false;
            }
            bool walked = actor.DoRoute(route);
            if (!planned && walked) PatchCounters()[kDjWalked]++;
            return walked;
        }

        internal static string DanceJigLine()
        {
            int[] c = PatchCounters();
            return "dancejigfail (switch " + (ShortcutOn("dancejigfail") ? "on" : "off") + ", household " + (ShortcutOn("dancejigfailhh") ? "on" : "off") + "): jig plans failed " + c[kDjFailed]
                + ", handed to DoRoute " + c[kDjHandOver] + " (walked " + c[kDjWalked] + "), would " + c[kDjWould] + ", exempt " + c[kDjExempt] + ", errors " + c[kDjErrors]
                + (sDjLast.Length > 0 ? "; last: " + sDjLast : "");
        }

        // DanceJigFailCheck: result = the counters and the last case (read-only).
        public static object DanceJigFailCheck(string what)
        {
            if (what == "result" || what == "run") return DanceJigLine();
            return "dancejigfail <result>";
        }

        public class DjHook
        {
            // Stereo.DanceSolo.RouteToAndPlaceDancingJig: EA's steps, the walk through DjWalk
            public static bool SoloHook(Sim actor, IDanceable target, IGameObject jig, bool faceTarget)
            {
                if (actor == null || target == null || jig == null || jig is FailureObject) return false;
                SocialJig sj = jig as SocialJig;
                if (sj != null) sj.RegisterParticipants(actor, null);
                Vector3 position = actor.Position, forward = actor.ForwardVector;
                if (!World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, position))
                {
                    if (!GlobalFunctions.FindGoodLocationInSameRoom(jig, ref position, ref forward, true)) return false;
                    if (!DjWalk(actor, position, "DanceSolo")) return false;
                }
                jig.SetPosition(position);
                jig.SetForward(forward);
                jig.SetHiddenFlags(HiddenFlags.Model);
                if (faceTarget) actor.RouteTurnToFace(target.Position);
                jig.AddToWorld();
                return true;
            }
            public static bool SoloOrig(Sim actor, IDanceable target, IGameObject jig, bool faceTarget) { return false; }

            // DanceFloorStore.RouteToAndPlaceDancingJigIgnoringFloor: EA's steps (the spot search ignores the floor), the walk through DjWalk
            public static bool StoreHook(Sim actor, IDanceable target, IGameObject jig, bool faceTarget)
            {
                if (actor == null || target == null || jig == null || jig is FailureObject) return false;
                SocialJig sj = jig as SocialJig;
                if (sj != null) sj.RegisterParticipants(actor, null);
                Vector3 position = actor.Position, forward = actor.ForwardVector;
                if (!World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, position))
                {
                    FindGoodLocationBooleans fgl = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement | FindGoodLocationBooleans.PreferEmptyTiles;
                    if (!GlobalFunctions.FindGoodLocationNearby(jig, new ObjectGuid[] { target.ObjectId }, ref position, ref forward, 0f,
                        GlobalFunctions.FindGoodLocationStrategies.SamePosition | GlobalFunctions.FindGoodLocationStrategies.SameRoom, fgl)) return false;
                    if (!DjWalk(actor, position, "DanceFloorStore")) return false;
                }
                jig.SetPosition(position);
                jig.SetForward(forward);
                jig.SetHiddenFlags(HiddenFlags.Model);
                jig.AddToWorld();
                if (faceTarget) actor.RouteTurnToFace(target.Position);
                return true;
            }
            public static bool StoreOrig(Sim actor, IDanceable target, IGameObject jig, bool faceTarget) { return false; }

            // Sim.RobotDance.RouteToAndPlaceDancingJig: EA's steps, the walk through DjWalk
            public static bool RobotHook(Sim actor, IGameObject jig)
            {
                if (actor == null || jig == null || jig is FailureObject) return false;
                SocialJig sj = jig as SocialJig;
                if (sj != null) sj.RegisterParticipants(actor, null);
                Vector3 position = actor.Position, forward = actor.ForwardVector;
                if (!World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, position))
                {
                    if (!GlobalFunctions.FindGoodLocationInSameRoom(jig, ref position, ref forward, true)) return false;
                    if (!DjWalk(actor, position, "RobotDance")) return false;
                }
                jig.SetPosition(position);
                jig.SetForward(forward);
                jig.SetHiddenFlags(HiddenFlags.Model);
                jig.AddToWorld();
                return true;
            }
            public static bool RobotOrig(Sim actor, IGameObject jig) { return false; }
        }
    }
}
