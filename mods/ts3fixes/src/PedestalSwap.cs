using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pedestalswap (docs/12640), ON by default (EA bug). No tuning change, nothing new in a save.
    // A shop pedestal changes its item every few hours (UpdateDisplayedObject). When the pedestal is in use EA only sets the next alarm and then changes
    // the item anyway (the return is missing). Purchase reads item and price after the animation, so the Sim gets and pays for another item.
    // Here: in use, or a Sim of the played household is on the way to buy from it = set the next alarm and leave. After kPdsMax waits in a row EA's code
    // runs, so a pedestal that stays "in use" by mistake still changes.
    public static partial class Fixes
    {
        const int kPdsWould = 121156;  // changes in use (off) / waited (on) / errors / let through after kPdsMax waits
        const int kPdsMax = 6;
        static readonly Dictionary<ObjectGuid, int> sPdsWaits = new Dictionary<ObjectGuid, int>();  // pedestal -> waits in a row
        static readonly FieldInfo sPdsAlarm = typeof(ObjectPedestal).GetField("mUpdateDisplayObjectAlarm", kInstAll);

        static void ApplyPedestalSwap()
        {
            if (sPdsAlarm == null) { AppliedLog().Add("pedestalswap: not found: ObjectPedestal.mUpdateDisplayObjectAlarm"); return; }
            Patch(typeof(ObjectPedestal), "UpdateDisplayedObject", Type.EmptyTypes, typeof(PdsHook), "UpdateHook", "UpdateOrig");
        }

        // A Sim of the played household is carrying out a purchase here (the walk included; the pedestal is not in use yet). Others buy nothing.
        static bool PdsOrdered(ObjectPedestal p)
        {
            Household h = Household.ActiveHousehold;
            if (h == null) return false;
            foreach (Sim s in h.Sims)
            {
                ShoppingPedestal.Purchase buy = s.CurrentInteraction as ShoppingPedestal.Purchase;
                if (buy != null && ReferenceEquals(buy.Target, p)) return true;
            }
            return false;
        }

        // true: the item stays, and the alarm handle is free for the next alarm.
        static bool PdsWait(ObjectPedestal p)
        {
            int[] c = PatchCounters();
            try
            {
                ObjectGuid id = p.ObjectId;
                if (p.IsSafeToDelete() && !PdsOrdered(p)) { sPdsWaits.Remove(id); return false; }
                if (!ShortcutOn("pedestalswap")) { c[kPdsWould]++; return false; }
                int n;
                sPdsWaits.TryGetValue(id, out n);
                if (n >= kPdsMax) { sPdsWaits.Remove(id); c[kPdsWould + 3]++; return false; }
                sPdsAlarm.SetValue(p, AlarmHandle.kInvalidHandle);  // this alarm has just rung
                sPdsWaits[id] = n + 1;
                c[kPdsWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPdsWould + 2]++; return false; }
        }

        public abstract class PdsHook : ObjectPedestal
        {
            public void UpdateHook()
            {
                if (PdsWait(this)) ResetUpdateDisplayObjectAlarms();
                else UpdateOrig();
            }
            public void UpdateOrig() { } // receives ObjectPedestal.UpdateDisplayedObject
        }
    }
}
