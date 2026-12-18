namespace Ts3Fixes
{
    // Game-independent decisions of mummyjarcount / plumbotlistenerdup (OccultGuards2.cs, docs/2098), kept free of game
    // types so the offline self-test (tools/selftest/occultguards2) compiles it alone.
    public static class Og2Core
    {
        public const int Ea = 0, Act = 1, Would = 2;
        public const int kJars = 5;  // Sarcophagus.SummonPlayableMummy needs exactly five canopic jars (EA's own literal)

        // Sarcophagus.GetMummyIngredients collects every canopic jar in the inventory and never stops at five, while the summon
        // runs only with exactly five (and releases its in-use marks only then). A Sim with more than five jars never summons.
        public static int Jars(bool on, int found)
        {
            if (found <= kJars) return Ea;
            return on ? Act : Would;
        }

        // How many jars the list keeps, and whether they are marked in use (EA marks them when the fifth is found).
        public static int Keep(int found) { return found > kJars ? kJars : found; }
        public static bool MarkInUse(bool setInUse, int kept) { return setInUse && kept == kJars; }

        // One extra kLeftConversation listener or RobotMoodChanged handler of this robot, found after
        // OccultRobot.SetupInstantiatedSim. isCurrent: the listener the robot keeps in mLeaveConversationListener (never
        // removed); currentOk: that listener is registered, so the robot keeps exactly one.
        public static int Extra(bool on, bool ownedByThisRobot, bool isCurrent, bool currentOk)
        {
            if (!ownedByThisRobot || isCurrent || !currentOk) return Ea;
            return on ? Act : Would;
        }
    }
}
