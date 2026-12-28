using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // deadrefreuse (docs/12578, on): the dead reference sweep (DeadRefs.cs, once per game hour) asks for every object in town. It put them into a new list
    // that grew from empty and then copied that list once more: some twenty large blocks of script memory per pass, each of which can start a full clean-up
    // of the script memory. Now one list is kept for all passes and walked without the second copy. Same objects, same order. It is emptied after each pass.
    // Counters [120649-120654]: would (off) / fixed (on) / errors / objects in the last list / times the kept list had to grow / walks without the copy.
    public static partial class Fixes
    {
        const int kDruSlot = 120649;
        static readonly int kSwDru = SwSlot("deadrefreuse");
        static readonly List<object> sDruKeep = new List<object>();

        static void ApplyDeadRefReuse()
        {
            World.OnWorldQuitEventHandler += delegate { sDruKeep.Clear(); };
        }

        static List<object> DruObjects()
        {
            int[] c = PatchCounters();
            if (!SwOn(kSwDru)) { c[kDruSlot]++; return Objects<GameObject>(); }
            GameObject[] all = Sims3.Gameplay.Queries.GetObjects<GameObject>();
            DruFill(all);
            c[kDruSlot + 1]++;
            c[kDruSlot + 3] = all.Length;
            return sDruKeep;
        }

        static void DruFill(GameObject[] all)
        {
            sDruKeep.Clear();
            if (sDruKeep.Capacity < all.Length) { sDruKeep.Capacity = all.Length + all.Length / 8 + 64; PatchCounters()[kDruSlot + 4]++; }
            for (int i = 0; i < all.Length; i++) sDruKeep.Add(all[i]);
        }

        // the kept list is the pass's own and does not change while it is walked: no copy
        static SlicedPass<object> DruPass(List<object> items)
        {
            if (!ReferenceEquals(items, sDruKeep)) return new SlicedPass<object>(items);
            PatchCounters()[kDruSlot + 5]++;
            return SlicedPass<object>.Over(items);
        }

        static void DruDone() { sDruKeep.Clear(); }
    }
}
