namespace Ts3Fixes
{
    // Game-independent rule of sitpartrepair (SitPartRepair.cs, docs/2120). Self-check: tools/selftest/sitpartrepair.
    public static class SitPartRepairCore
    {
        // EA's own condition in Bathtub.OnLoad / FountainSittable.OnLoad: a sittable component whose part list is there and empty.
        public static bool NeedsRepair(bool hasComponent, bool hasList, int count)
        {
            return hasComponent && hasList && count == 0;
        }

        // Parts in the stored list after EA's repair as shipped: PartComponent<T>.PartDataList builds a new dictionary on
        // every read, so EA's Add calls fill a copy and the stored list keeps its count.
        public static int EaCountAfter(int stored, int parts) { return stored; }

        // Parts in the stored list after the repair EA wrote, applied to the stored list (only an empty list is repaired).
        public static int CountAfter(int stored, int parts) { return stored == 0 && parts > 0 ? parts : stored; }
    }
}
