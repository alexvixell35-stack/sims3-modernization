namespace Ts3Fixes
{
    // Game-independent rules of rhentryrelaxseen / rhentryrelaxseenhh (RhEntry627.cs, docs/705 §3), checked offline by
    // tools/selftest/rhentryseen. A Sim whose rabbit hole entry route failed (EA: RouteNearEntranceAndEnterRabbitHole returns
    // false, the interaction ends and the Sim stands outside) is clipped onto the building's nearest enter slot and enters by
    // EA's route-less entry (AnimateEnterRabbitHole doRoute:false, as Subway / HoverTrainStation arrive), faded when seen.
    // The rabbit hole's door is the portal: only a Sim standing within kDoorM of an enter slot is taken (a clip at a portal),
    // after the grace (an NPC 1 sim-min, about 1 s; a household or selected Sim the shared 2.5 sim-min). Farther away it is
    // an ordinary walk that failed: kept (no walk teleports). The unseen tiers (rhentryrelax / rhentryrelaxnear) come first.
    public static class RhEntrySeenCore
    {
        public const float kDoorM = 2f;   // the Sim stands at most this far from an enter slot (RclNearestPortal's 2 m)

        public const int kGo = 0, kNotCase = 1, kFar = 2, kExempt = 3, kWould = 4;
        public static readonly string[] kNames = { "clip in", "not this case", "not at the door", "household (rhentryrelaxseenhh off)", "off: would clip" };

        // routeFailed: EA's entry ended on RouteFailed (no other exit reason); acted: beforeEntering already ran; alone: no
        // followers, standing, not riding or carried; unseenTier: an unseen tier (rhentryrelax / near) takes this Sim;
        // household: player-controlled (unknown scope counts); doorDist: metres to the nearest enter slot.
        public static int Decide(bool on, bool hhOn, bool routeFailed, bool acted, bool alone, bool unseenTier, bool household, float doorDist)
        {
            if (!routeFailed || acted || !alone || unseenTier) return kNotCase;
            if (!(doorDist >= 0f) || doorDist > kDoorM) return kFar;
            if (household) return hhOn ? (on ? kGo : kWould) : kExempt;
            return on ? kGo : kWould;
        }
    }
}
