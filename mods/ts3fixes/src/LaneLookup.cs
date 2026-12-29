using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lanelookup (tuning kLaneLookup, docs/2997) [verified, decompiled]. A platform has one lane for every tile of its edge, a pool too. A lane is two
    // slots, "RoutingSlot_Platform_Outside<n>" and "..._Inside<n>". To find the lane of a slot EA goes through the lanes from 0 on, and builds and
    // hashes both names of each. A Sim who steps onto a platform asks that for every lane, so the names grow with the square of the edge: 50 ms and
    // more in one step on a big platform, in which every other Sim stands still [measured, Icopolis].
    // The names depend on the number only: the lane of a slot is kept in a table, one for platforms and one for pools.
    public static partial class Fixes
    {
        static readonly int kSl_lanelookup = SwSlot("lanelookup");
        static readonly Dictionary<uint, uint> sLnPlatform = new Dictionary<uint, uint>(), sLnPool = new Dictionary<uint, uint>();
        static uint sLnPlatformLanes, sLnPoolLanes;  // the lanes from 0 on that are in the table

        static void ApplyLaneLookup()
        {
            Patch(typeof(PortalComponent), "GetLaneIndexFromSlot", typeof(LaneLookupHook), "LaneHook", "LaneOrig");
        }

        static uint LaneOf(PortalComponent pc, Slot slot, Dictionary<uint, uint> table, ref uint known)
        {
            uint lanes = pc.GetNumLanes(), lane;
            for (; known < lanes; known++)
                foreach (Slot s in pc.GetSlotsForLaneIndex(known))
                    if (!table.ContainsKey((uint)s)) table.Add((uint)s, known);  // EA takes the first lane that has the slot
            return table.TryGetValue((uint)slot, out lane) && lane < lanes ? lane : uint.MaxValue;
        }

        public class LaneLookupHook
        {
            public uint LaneHook(Slot slot)
            {
                PortalComponent pc = (PortalComponent)(object)this;
                if (SwOn(kSl_lanelookup))
                {
                    if (pc is PlatformPortalComponent) return LaneOf(pc, slot, sLnPlatform, ref sLnPlatformLanes);
                    if (pc is PoolPortalComponent) return LaneOf(pc, slot, sLnPool, ref sLnPoolLanes);
                }
                return LaneOrig(slot);
            }
            public uint LaneOrig(Slot slot) { return uint.MaxValue; }  // receives PortalComponent.GetLaneIndexFromSlot
        }
    }
}
