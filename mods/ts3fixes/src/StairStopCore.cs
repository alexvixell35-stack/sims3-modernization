using System;

namespace Ts3Fixes
{
    // Game-independent rules of stairstop (StairStop.cs, docs/697). Offline selftest: tools/selftest/stairstop.
    public static class StairStopCore
    {
        public const int kNone = 0, kGo = 1, kWould = 2, kExempt = 3, kKeptObject = 4, kKeptFar = 5;

        // An obstacle event on the walk to a stair, spiral stair or ladder lane start (the portal's own animation not begun):
        // walk on (the game's ignore-obstacles timer) when only Sims are in the way and the walker or one of them is near a
        // portal lane. An object in the way keeps EA's wait; so does a walk that is not near the lane yet (clipping is for
        // portals; elsewhere simpass / clipwait keep their grace).
        public static int Decide(bool on, bool inScope, bool approach, bool near, int sims, int others)
        {
            if (!approach || sims <= 0) return kNone;
            if (others > 0) return kKeptObject;
            if (!near) return kKeptFar;
            if (!on) return kWould;
            if (!inScope) return kExempt;
            return kGo;
        }

        public const int kKillObstacle = 0, kKillChangeDest = 1, kKillReplan = 2, kKillOther = 3, kKillNone = 4, kKills = 5;
        static readonly string[] kKillNames = { "obstacle wait", "change destination", "replan", "other interrupt", "no interrupt found" };

        // What stopped the walk to the lane start when DoPortal answered Continue: the route action the game put right after
        // the portal action (its type name). EA sources of Continue there (decompiled): ObstacleEncounteredRouteInterruptAction
        // (SimSteeringAdaptor obstacle event), ChangeDestinationRouteInterruptAction (a moving target), ReplanRouteInterruptAction
        // (PortalAction.ForceReplan, DoPortal's mbReplan answer), RouteInterruptAction (RequestRouteInterruptAction callbacks).
        public static int Killer(string nextTypeName)
        {
            if (nextTypeName == null) return kKillNone;
            if (nextTypeName == "ObstacleEncounteredRouteInterruptAction") return kKillObstacle;
            if (nextTypeName == "ChangeDestinationRouteInterruptAction") return kKillChangeDest;
            if (nextTypeName == "ReplanRouteInterruptAction") return kKillReplan;
            return kKillOther;
        }

        public static string KillerName(int k) { return k >= 0 && k < kKills ? kKillNames[k] : "?"; }
    }
}
