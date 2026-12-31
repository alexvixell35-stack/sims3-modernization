namespace Ts3Fixes
{
    // houseboathelmend (docs/711 §7, default off): the rule, game-free so the self-check compiles it alone.
    // An unseen NPC's Helm.ReturnToPort that stayed at the head of its queue, still, for the limit, is cancelled the game's
    // way and the boat goes back to port on EA's own autopilot return (Houseboat.RequestAutopilotReturnToPort, which EA
    // itself uses in Helm.OnRentalEnded). Never for a player's Sim, a Sim on screen, or a boat a player's Sim is on.
    public static class HouseboatHelmEndCore
    {
        public const int kWait = 0, kEnd = 1, kSkipNotHelm = 2, kSkipPlayer = 3, kSkipSeen = 4, kSkipBoat = 5, kSkipPlayerAboard = 6;

        public static double LimitMinutes(float tuned) { return tuned > 0f ? tuned : 60.0; }

        // boatOk: the boat exists, is not docked, has a port gangway, its helm is not broken, it is not on autopilot already
        // and nobody else drives it.
        public static int Decide(bool returnToPort, double stillMinutes, double limitMinutes, bool playerSim, bool unseen,
            bool boatOk, bool playerAboard)
        {
            if (!returnToPort) return kSkipNotHelm;
            if (playerSim) return kSkipPlayer;
            if (stillMinutes < limitMinutes) return kWait;
            if (!unseen) return kSkipSeen;
            if (!boatOk) return kSkipBoat;
            if (playerAboard) return kSkipPlayerAboard;
            return kEnd;
        }

        public static bool BoatOk(bool exists, bool docked, bool gangway, bool helmBroken, bool autopiloting, bool otherDriver)
        {
            return exists && !docked && gangway && !helmBroken && !autopiloting && !otherDriver;
        }
    }
}
// mutant: ["player Sim ended","if (playerSim) return kSkipPlayer;",""]
// mutant: ["seen Sim ended","if (!unseen) return kSkipSeen;",""]
// mutant: ["player aboard ignored","if (playerAboard) return kSkipPlayerAboard;",""]
// mutant: ["limit off by one","if (stillMinutes < limitMinutes) return kWait;","if (stillMinutes <= limitMinutes) return kWait;"]
// mutant: ["untuned limit is zero","return tuned > 0f ? tuned : 60.0;","return tuned;"]
// mutant: ["docked boat sent back","return exists && !docked && gangway","return exists && gangway"]
