using System;

namespace Ts3Fixes
{
    // Game-independent rules of NearPortalClip.cs (nearportalclip / nearportalcliphh, docs/2012), checked offline by
    // tools/selftest/nearportalclip.
    //
    // A player's rule (2026-12-12, "probably our biggest issue atm"): Sims close to a door or a stair end pass or clip past
    // each other and minor obstacles at once, not only once they are inside the portal. The zone is simpass's near-portal
    // test (ShareLanesCore.NearLane, kClipPortalNear = 1.5 m from a door, gate, stair, ladder or elevator lane, on the stairs
    // included). The rules here only widen the existing near-portal answers; away from a portal nothing changes (simpass,
    // clipwait, npcclipgrace keep the grace).
    public static class NearPortalClipCore
    {
        // Pass: a walking Sim met obstacles (the game's obstacle event, the obstacle stand-and-wait's begin or one of its cycles).
        public const int kNone = 0, kGo = 1, kWould = 2, kExempt = 3, kKeptFar = 4, kKeptObject = 5, kKeptDest = 6, kKeptScope = 7, kKeptWalker = 8;
        public static readonly string[] kNames = { "not a case", "pass", "off: would pass", "household without nearportalcliphh",
            "not near a portal", "an object that is not minor (or a crib) in the way", "a Sim or object at the route's end",
            "a Sim in the way out of scope", "walker not a human child or older" };

        // Minor object (clipped through near a portal like a Sim): its box is at most this wide on both floor axes and this high.
        // A chair, a stool, a laundry basket, a toy, a plant, an end table; not a table, a sofa, a bed, a counter run.
        public const float kMinorWidth = 1.05f;
        public const float kMinorHeight = 1.3f;

        public static bool Minor(float dx, float dy, float dz, bool isPortal, bool isCrib, bool isSim)
        {
            if (isPortal || isCrib || isSim) return false;
            if (!(dx >= 0f) || !(dy >= 0f) || !(dz >= 0f)) return false;  // NaN or an inverted box: not known small
            return dx <= kMinorWidth && dz <= kMinorWidth && dy <= kMinorHeight;
        }

        // on: nearportalclip now; walkerHh: household, selected or unknown scope; hhOn: nearportalcliphh; walkerOk: a human child
        // or older (toddlers stay EA's: the stair queue's own subject, docs/2012 §5); near: the walker or one in its way within
        // the zone; sims: Sims toddler or older in the way (not the walker's followers); simsOutOfScope: of those, household
        // Sims while hhOn is off; minor / other: objects in the way that are minor / not minor (a crib counts as other);
        // atDest: one of them within the game's 0.6 m of the route's end (the walk would end on it).
        public static int Pass(bool on, bool walkerHh, bool hhOn, bool walkerOk, bool near, int sims, int simsOutOfScope, int minor, int other, bool atDest)
        {
            if (sims + minor + other <= 0) return kNone;
            if (sims <= 0 && minor <= 0) return kNone;  // objects only that are not minor: the game's replan around them
            if (!walkerOk) return kKeptWalker;
            if (!near) return kKeptFar;
            if (other > 0) return kKeptObject;
            if (atDest) return kKeptDest;
            if (!on) return kWould;
            if (walkerHh && !hhOn) return kExempt;
            if (simsOutOfScope > 0) return kKeptScope;
            return kGo;
        }

        // The game's ignore-obstacles timer for a pass (sim-min): long enough to walk the zone, short enough that the walker
        // does not go on ignoring obstacles far from the portal. Clamped to 0.5-5 (5 = the game's own value after a portal).
        public static float TimerMinutes(float tunable)
        {
            if (!(tunable > 0f)) return 1.5f;
            return Math.Min(5f, Math.Max(0.5f, tunable));
        }

        // standwaitlaneclip's clip through a door whose lane end a Sim holds (docs/686 §7d): at the 3rd held cycle as built;
        // in nearportalclip's scope at the 1st (portals clip at once; the 1st cycle has made EA's push already).
        public static int LaneClipAfter(bool inScope, int built)
        {
            return inScope ? 1 : built;
        }

        // sharelanes at a door or gate for a household Sim (sharelaneshh off): nearportalcliphh shares door and gate lanes only.
        // Stairs, spiral stairs, ladders and pool ladders keep their own switches: the stair queue is not changed here.
        public static bool DoorShareScope(int kind, bool npzOn, bool npzHh, int kDoor, int kGate)
        {
            return npzOn && npzHh && (kind == kDoor || kind == kGate);
        }

        // laneplanclip's holder scan (a plan that failed "destination portal locked"): stairs are read too with nearportalclip on.
        public static bool ReadStairs(bool npzOnAtLoad, bool npzOn) { return npzOnAtLoad && npzOn; }

        // laneplanclip's switches seen by its rule: on = either switch; household = either switch's household half.
        public static bool LpcOn(bool lpc, bool npz) { return lpc || npz; }
        public static bool LpcHh(bool lpc, bool lpcHh, bool npz, bool npzHh) { return (lpc && lpcHh) || (npz && npzHh); }
    }
}
