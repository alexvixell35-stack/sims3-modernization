namespace Ts3Fixes
{
    // Pure decisions of UnseenVisitTrip.cs (visitcar / visitwalkfinish; test audit docs/393 part B, gap 9): which visits are
    // looked at, the household rule (a player Sim is never tracked, a seen or player Sim never gets the 100% car chance) and the
    // order of the pass's reasons not to interrupt a walker. No game types: compiled offline by tools/selftest/farsimshells.
    public static class UnseenVisitTripCore
    {
        // a visit Run worth a look: a Sim going to another real lot
        public static bool Considered(bool hasActor, bool hasTarget, bool worldLot, bool onTarget) { return hasActor && hasTarget && !worldLot && !onTarget; }

        // visitcar: -1 = not a car-distance autonomous visit, 1 = the chance reads 100 once (an unseen townie), 0 = counted only
        // (household, selected, unknown scope or seen: EA's flip)
        public static int Car(bool carOn, bool farEnough, bool townieUnseen)
        {
            if (!carOn || !farEnough) return -1;
            return townieUnseen ? 1 : 0;
        }
        // visitwalkfinish tracks the walk of an NPC only (IsPlayerSim: household, selected, unknown scope)
        public static bool Track(bool walkOn, bool player) { return walkOn && !player; }

        // the walker is past the mark (a clock that went back is not due)
        public static bool Due(bool finished, long now, long start, long dueTicks) { return !finished && now >= start && now - start >= dueTicks; }

        // the pass's reasons not to interrupt a due walker, asked in this order (each probe may assume the earlier ones false)
        public const int FNotRouting = 0, FAsked = 1, FLot = 2, FSeen = 3, FNear = 4, kFacts = 5;
        static readonly int[] kCode = { LotGameplayCore.kVwfNotRouting, LotGameplayCore.kVwfAskedStill, -1, LotGameplayCore.kVwfSeen, LotGameplayCore.kVwfNearViewers };
        public delegate bool Probe(int fact);   // no Func<> in the game's .NET 2.0 profile
        // first fact that holds, -1 = interrupt
        public static int Blocker(Probe p)
        {
            for (int f = 0; f < kFacts; f++) if (p(f)) return f;
            return -1;
        }
        // docs/661 reason code of a blocker other than FLot (the lot's own reason comes from LotGameplayCore.VwfLotReason)
        public static int Code(int fact) { return kCode[fact]; }
    }
}
