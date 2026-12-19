using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;

namespace Ts3Fixes
{
    // treehouseslot / treehouseslothh (docs/2150), default off. EA bug, verified in the decompile and with ilspycmd.
    //  A Sim climbing into a treehouse takes a slot (TreehousePosture's constructor: container.RequestSlot(), which reads
    //  mAvailableSlots[0] and removes it) and gives it back only in TreehousePosture.OnExitPosture. A Sim reset while inside runs
    //  Posture.OnReset instead (no UnRequestSlot), and Treehouse.DoReset clears mPartsInUse but never refills mAvailableSlots. The
    //  capacity test (UseCount < kNumberOfOccupants) drops with the Sim, the slot list does not, and the list is saved with the
    //  treehouse: after enough resets RequestSlot reads [0] of an empty list (ArgumentOutOfRangeException inside Get In) and the
    //  treehouse can never be entered again.
    //  Fix: before EA's RequestSlot, when the free list and the slots held by live TreehousePostures of this treehouse are not
    //  exactly 0..kNumberOfOccupants-1, the free list is rebuilt from the held slots (EA's own refill shape: ElevatorInterior
    //  refills its slot list when it runs empty). A consistent list is left as EA's. Anything unexpected: EA's RequestSlot as is.
    //  hh: a treehouse on the active household's lot needs treehouseslothh too.
    // Counters (fixes-10850): [10860] free lists rebuilt, [10861] inconsistent lists seen with the switch off, [10862] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sThsFree = typeof(Treehouse).GetField("mAvailableSlots", kInstAll);
        static readonly FieldInfo sThsCount = typeof(Treehouse).GetField("kNumberOfOccupants", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sThsPosture = typeof(Treehouse).GetNestedType("TreehousePosture", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sThsPostOwner = sThsPosture == null ? null : sThsPosture.GetField("mContainer", kInstAll);
        static readonly FieldInfo sThsPostSlot = sThsPosture == null ? null : sThsPosture.GetField("mRequestedSlot", kInstAll);

        static void ApplyTreehouseSlot()
        {
            if (sThsFree == null || sThsCount == null || sThsPostOwner == null || sThsPostSlot == null) { AppliedLog().Add("Treehouse slot fields: not found, treehouseslot skipped"); return; }
            Patch(typeof(Treehouse), "RequestSlot", typeof(TreehouseSlotHook), "SlotHook", "SlotOrig");
        }

        public class TreehouseSlotHook
        {
            public int SlotHook()
            {
                Treehouse self = (Treehouse)(object)this;
                try { ThsRepair(self); }
                catch (Exception) { PatchCounters()[10862]++; }
                return SlotOrig();  // EA's body, outside the try
            }
            public int SlotOrig() { return 0; } // receives Treehouse.RequestSlot's original body
        }

        static void ThsRepair(Treehouse t)
        {
            List<int> free = sThsFree.GetValue(t) as List<int>;
            int n = (int)sThsCount.GetValue(null);
            List<int> held = new List<int>();
            foreach (Sim s in t.ActorsUsingMe)
            {
                for (Posture p = s == null ? null : s.Posture; p != null; p = p.PreviousPosture)
                {
                    if (p.GetType() != sThsPosture || !object.ReferenceEquals(sThsPostOwner.GetValue(p), t)) continue;
                    held.Add((int)sThsPostSlot.GetValue(p));
                    break;
                }
            }
            if (TreehouseSlotCore.Consistent(free, held, n)) return;
            Lot lot = t.LotCurrent;
            bool hhLot = lot != null && lot.Household != null && lot.Household == Household.ActiveHousehold;
            if (!ShortcutOn("treehouseslot") || (hhLot && !ShortcutOn("treehouseslothh"))) { PatchCounters()[10861]++; return; }
            sThsFree.SetValue(t, TreehouseSlotCore.Rebuild(held, n));
            PatchCounters()[10860]++;
        }
    }
}
