namespace Ts3Fixes
{
    // routefailowner (RouteFailOwner.cs): which blocker key EA's route-fail behaviour should read. Offline model:
    // tools/selftest/routefailowner.
    public static class RouteFailOwnerCore
    {
        // key: the plan's blocker key; found: BlockerOwner named an object; complemented: it was found under ~key;
        // ownerId: that object's id. The owner's id only when the raw key names nothing and its complement does.
        public static ulong Rewrite(ulong key, bool found, bool complemented, ulong ownerId)
        {
            if (key == 0 || !found || !complemented || ownerId != ~key) return key;
            return ownerId;
        }
    }
}
