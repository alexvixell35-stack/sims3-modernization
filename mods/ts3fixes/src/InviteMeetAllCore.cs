namespace Ts3Fixes
{
    // Game-independent rule of invitemeetall (InviteMeetAll.cs, docs/2128). Self-check: tools/selftest/invitemeetall.
    public static class InviteMeetAllCore
    {
        // kNone = not a stuck sibling (EA's path is right), kAdvance = move it to MeetUp (EA's own step),
        // kWould = the same case with the switch (or the household switch) off.
        public const int kNone = 0, kAdvance = 1, kWould = 2;

        // A sibling "Meet at" situation of the caller who just arrived: same caller, same lot, still waiting in BothGoToLot,
        // and both Sims on the lot. household = the caller or the invitee is a player Sim.
        // mutant: ["state test","if (!waiting) return kNone;","if (false) return kNone;"]
        // mutant: ["both on lot","if (!callerOnLot || !inviteeOnLot) return kNone;","if (!callerOnLot) return kNone;"]
        // mutant: ["household gate","if (household && !hhOn) return kWould;","if (false) return kWould;"]
        public static int Decide(bool on, bool hhOn, bool household, bool sameCaller, bool sameLot, bool exited, bool waiting,
                                 bool callerOnLot, bool inviteeOnLot)
        {
            if (!sameCaller || !sameLot || exited) return kNone;
            if (!waiting) return kNone;
            if (!callerOnLot || !inviteeOnLot) return kNone;
            if (!on) return kWould;
            if (household && !hhOn) return kWould;
            return kAdvance;
        }
    }
}
