namespace Ts3Fixes
{
    // Pure rules of GhostLife.cs (docs/5801); no game types, checked offline by tools/selftest/ghostlife.
    public static class GhostLifeCore
    {
        // 0 = EA's answer stays, 1 = would (switch off), 2 = fix.
        public const int kKeep = 0, kWould = 1, kFix = 2;

        // ghostspawnresurrect: EA's NPC-ghost cap inside one of the three resurrect callers. count >= cap makes EA's GhostSpawn
        // refuse; the caller then dereferences the ghost that was never made.
        public static int CapRule(bool on, bool inResurrect, int count, int cap)
        {
            if (!inResurrect || count < cap) return kKeep;
            return on ? kFix : kWould;
        }

        // The count EA's GhostSpawn compares against the cap: one below the cap when the fix lets a resurrection through.
        public static int CapCount(int act, int count, int cap)
        {
            return act == kFix ? cap - 1 : count;
        }

        // ghostageupgrave: a ghost toddler that ages up into a child calls FindGhostsGrave(Actor).GhostSetup without a null test.
        public static int AgeUpRule(bool on, bool isGhost, bool toddler, bool hasGrave)
        {
            if (!isGhost || !toddler || hasGrave) return kKeep;
            return on ? kFix : kWould;
        }

        // resurrectevent: EA sends kResurrectedSim whether or not the Sim stopped being a ghost.
        public static int EventRule(bool on, bool eaWouldSend, bool stillGhost)
        {
            if (!eaWouldSend || !stillGhost) return kKeep;
            return on ? kFix : kWould;
        }
    }
}
