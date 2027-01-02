using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent part of coolfree (CoolFree.cs, docs/12806): when is the reason for a block of autonomyfailcooldown
    // gone. Self-test: tools/selftest/autonomyfailcooldown.
    // What a block was about, taken at the failed walk that started it.
    public sealed class CfrNote
    {
        public const int kStays = 0, kBlocker = 1, kDoors = 2, kRoom = 3;
        public const float kMoved = 0.5f;  // metres: our own number, less than one tile

        public ulong Blocker;     // object id of what stood in the way, 0 = not known (a wall, no spot)
        public float X, Y, Z;     // where it stood
        public ulong TargetLot;
        public long Doors;        // sum of Door over the doors of the target's lot
        public long Seen;         // version of the lot's door list when Doors was last compared
        public ulong Lot;         // where the Sim stood
        public int Room;
        public bool RoomUsed;     // the one try for another room is spent

        public bool Moved(float x, float y, float z)
        {
            float dx = x - X, dy = y - Y, dz = z - Z;
            return dx * dx + dy * dy + dz * dz > kMoved * kMoved;
        }

        // One door in Doors: place, lock, who may pass, the one way. Added up, so their order does not count.
        public static long Door(ulong id, float x, float y, float z, int lockType, ulong owner, int oneWay, IList<ulong> owners)
        {
            long h = unchecked((long)id);
            h = Mix(h, (long)(x * 100f)); h = Mix(h, (long)(y * 100f)); h = Mix(h, (long)(z * 100f));
            h = Mix(h, lockType); h = Mix(h, unchecked((long)owner)); h = Mix(h, oneWay);
            for (int i = 0; owners != null && i < owners.Count; i++) h = Mix(h, unchecked((long)owners[i]));
            return h;
        }
        static long Mix(long h, long v) { return unchecked((h ^ v) * 1099511628211L + 7); }

        // blockerGone: it no longer exists or has Moved. The room comes last, so that its one try is spent only when nothing else speaks for a new one.
        public int Why(bool blockerGone, long doors, ulong lot, int room)
        {
            if (Blocker != 0 && blockerGone) return kBlocker;
            if (doors != Doors) return kDoors;
            return !RoomUsed && (lot != Lot || room != Room) ? kRoom : kStays;
        }

        public static string Text(int why) { return why == kBlocker ? "what stood in the way is gone" : why == kDoors ? "a door of the lot changed" : why == kRoom ? "the Sim is in another room" : "nothing changed"; }
    }
}
