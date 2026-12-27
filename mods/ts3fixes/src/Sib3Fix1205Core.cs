namespace Ts3Fixes
{
    // relicregalarm, crowdendalarm, bowlcosmicalarm (Sib3Fix1205.cs, docs/926): the game-independent rules,
    // checked offline by tools/selftest/sib3fix1205.
    public static class Sib3Fix1205Core
    {
        // The three alarm fixes: should the hook remove the held handle through the right alarm manager?
        // EA removes it through the wrong one (a no-op), so this only ever removes an alarm EA meant to remove.
        public static bool RemoveRight(bool on, bool handleValid) { return on && handleValid; }
    }
}
