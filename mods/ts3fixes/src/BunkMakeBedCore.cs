namespace Ts3Fixes
{
    // Game-independent rules of BunkMakeBed.cs (bunkmakebed / bunkmakebedhh, docs/723), checked offline by
    // tools/selftest/bunkmakebed.
    //
    // EA's BedMakeBed.Route walks to the routing slots of the bed's unmade free parts on the bed itself (Target). A part
    // whose RouteTarget is another object (the upper bunk: its parts route on the BunkBedContainer, whose RoutingSlot_0/1
    // are on the floor) never gets a route that way. The rules say when the walk goes to the RouteTarget's slots instead.
    public static class BunkMakeBedCore
    {
        public const int kNone = 0, kMixed = 1, kGo = 2;

        // freeUnmade: parts that are unmade with no Sim in them (EA's slot list). elsewhere: of those, the parts whose
        // RouteTarget is not the bed. sameTarget: those parts share one RouteTarget. targetLive: it is in the world.
        //   kNone   nothing to make (EA ends with FailedToStart) or every part routes on the bed (EA's walk is right)
        //   kMixed  parts route through different objects, or the target is gone: EA's walk
        //   kGo     the walk goes to the RouteTarget's slots
        public static int Decide(int freeUnmade, int elsewhere, bool sameTarget, bool targetLive)
        {
            if (freeUnmade <= 0 || elsewhere <= 0) return kNone;
            if (elsewhere != freeUnmade || !sameTarget || !targetLive) return kMixed;
            return kGo;
        }

        // The hook goes in only when a switch is on at load (the package's tuning).
        public static bool Install(bool on, bool hhOn) { return on || hhOn; }

        // After the walk: EA's own rule, plus a part that is not found (EA would throw on it) ends the run the same way.
        public static bool Take(bool partFound, bool inUse) { return partFound && !inUse; }

        // The make clip on the upper bunk: the Sim is lifted off the slot it walked to (the clip's frame is the bed's).
        public const float kLift = 0.5f;
        public static bool Lifted(float simY, float slotY) { float d = simY - slotY; return d > kLift || d < -kLift; }
    }
}
// mutant: ["plain bed walks elsewhere","if (freeUnmade <= 0 || elsewhere <= 0) return kNone;","if (freeUnmade <= 0) return kNone;"]
// mutant: ["mixed parts walk to one target","if (elsewhere != freeUnmade || !sameTarget || !targetLive) return kMixed;","if (!sameTarget || !targetLive) return kMixed;"]
// mutant: ["dead target walked to","|| !targetLive) return kMixed;",") return kMixed;"]
// mutant: ["hook needs the base switch","return on || hhOn;","return on;"]
// mutant: ["part in use taken","return partFound && !inUse;","return partFound;"]
