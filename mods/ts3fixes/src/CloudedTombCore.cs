namespace Ts3Fixes
{
    // Pure rules behind CloudedTomb.cs (I-660-52..56, test audit docs/393 gap 4). No Sim is touched by the tomb replay.
    public static class CloudedTombCore
    {
        // the world-builder load runs when the lot has markers or a saved manager
        public static bool WbRuns(int markers, bool hasManager) { return markers != 0 || hasManager; }
        // keystone panel reset at page-in: only with a travel household's used list, only a named panel that has a key
        public static bool KeyReset(bool travel, bool named, bool hasKey) { return travel && named && hasKey; }
        // new game: treasure at a spawn point that is not the point's own spawn is a duplicate (EA's PostWorldInit dedupe)
        public static bool Duplicate(bool samePosition, bool isOwn) { return samePosition && !isOwn; }
    }
}
