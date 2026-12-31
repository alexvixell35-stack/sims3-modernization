// docs/12392: ordinary ghosts on a far unseen lot (pure; game side in CloudedGhostReturn.cs).
namespace Ts3Fixes
{
    public static class GhostReturnCore
    {
        public const string kTypeName = "ghost";   // the type and hold name in the "othersims" lines

        // a playable ghost lives like any Sim: the return would make it unselectable for good (Urnstone.ReturnToGrave.Run)
        public static bool IsGhost(bool dead, bool deathStyle, bool playable) { return (dead || deathStyle) && !playable; }

        public const int kGo = 0, kOff = 1, kNotGhost = 2, kOwn = 3, kNoGrave = 4, kGraveGone = 5, kGraveCarried = 6,
                         kGraveOut = 7, kNotItsGhost = 8, kAngry = 9, kNoQueue = 10;
        static readonly string[] sNames = { "return", "ghost-off", "not-a-ghost", "player-grave", "no-grave", "grave-gone", "grave-carried",
                                            "grave-not-loaded", "grave-has-other-ghost", "angry-ghost", "no-queue" };
        public static string Name(int code) { return code < 0 || code >= sNames.Length ? "unknown" : sNames[code]; }

        // first hit decides; only kGo leaves
        public static int Decide(bool on, bool ghost, bool own, bool graveFound, bool graveGone, bool graveCarried,
                                 bool graveLotLoaded, bool itsGhost, bool angry, bool queue)
        {
            if (!on) return kOff;
            if (!ghost) return kNotGhost;
            if (!graveFound) return kNoGrave;
            if (own) return kOwn;
            if (graveGone) return kGraveGone;
            if (graveCarried) return kGraveCarried;   // the return would put it down on the lot, and destroys it when there is no room
            if (!graveLotLoaded) return kGraveOut;
            if (!itsGhost) return kNotItsGhost;       // EA's callback works on the urn's MyGhost, not on our Sim
            if (angry) return kAngry;                 // EA's callback does nothing for BeAngryGhost
            if (!queue) return kNoQueue;
            return kGo;
        }
    }
}
