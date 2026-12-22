using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Door locks and rope lists the player set (docs/6003), each behind its own switch, both ON by default:
    //
    // doorlocknoopen (kDoorLockNoOpen) [verified]: doorlockowner (docs/582 B4 1, on) handles locks whose owner left. It
    //   re-points "Lock for household" to a resident and prunes "Lock for everyone but...", but it also opens some doors to
    //   everyone: a "Lock for this Sim" door whose Sim died or moved out, a household lock when nobody is left, and a list this
    //   removal emptied. EA keeps those closed, and the player never allowed the others in. Fix: while the lot has not gone to
    //   another household, what doorlockowner would open stays closed: one-Sim and household locks are kept as they are, a list
    //   is pruned and stays a list (an empty one admits nobody, as in EA). A household lock whose owner reference is null
    //   becomes "Nobody", because EA's test throws on it. When a household moves in (Lot.MoveIn), doorlockowner's rule stands:
    //   the old family's locks do not bind the new one. The player can change any lock as before.
    //   Counters [49660] would (opened, switch off), [49661] fixed (kept closed), [49662] errors.
    // vipropedup (kVipRopeDup) [verified, decompiled]: VelvetRopes.AddVIPToRope adds an id without a Contains test, so each
    //   repeated grant lists the Sim again under Show VIPs and grows the saved list. Fix: an id already listed is not added.
    //   Who may enter does not change. Counters [49663] would, [49664] fixed, [49665] errors.
    //
    // Checks: AccessListsChecks.cs.
    public static partial class Fixes
    {
        const int kDlnWould = 49660, kDlnFixed = 49661, kDlnErrors = 49662;
        const int kVrdWould = 49663, kVrdFixed = 49664, kVrdErrors = 49665;
        static readonly FieldInfo sVrdIds = typeof(VelvetRopes).GetField("mAllowedSimDescriptionIDs", kInstAll);

        static void ApplyAccessLists()
        {
            // doorlocknoopen has no swap of its own: doorlockowner asks DlnFilter
            if (!ShortcutOn("vipropedup")) return;
            if (sVrdIds == null) { AppliedLog().Add("vipropedup: not found: VelvetRopes.mAllowedSimDescriptionIDs"); return; }
            Patch(typeof(VelvetRopes), "AddVIPToRope", new Type[] { typeof(ulong) }, typeof(VrdHook), "AddHook", "AddOrig");
        }

        // Pure: doorlockowner's decision with "open to everyone" replaced, unless a new family just moved in.
        internal static int DlnKeep(CommonDoor.tLock type, int what, bool ownerKnown, bool newFamily)
        {
            if (what != kDlAnybody || newFamily) return what;
            if (type == CommonDoor.tLock.OwnerList) return kDlPrune;
            return type == CommonDoor.tLock.SelectedHousehold && !ownerKnown ? kDlNobody : kDlKeep;
        }

        static int DlnFilter(CommonDoor.tLock type, int what, bool ownerKnown, bool newFamily)
        {
            int[] c = PatchCounters();
            try
            {
                int keep = DlnKeep(type, what, ownerKnown, newFamily);
                if (keep == what) return what;
                if (!ShortcutOn("doorlocknoopen")) { c[kDlnWould]++; return what; }
                c[kDlnFixed]++;
                return keep;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDlnErrors]++; return kDlKeep; }
        }

        // Pure: is the id listed already?
        internal static bool VrdRepeat(List<ulong> ids, ulong id) { return ids != null && ids.Contains(id); }

        public class VrdHook
        {
            public void AddHook(ulong simDescriptionID)
            {
                int[] c = PatchCounters();
                try
                {
                    if (VrdRepeat(sVrdIds.GetValue(this) as List<ulong>, simDescriptionID))
                    {
                        if (ShortcutOn("vipropedup")) { c[kVrdFixed]++; return; }
                        c[kVrdWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVrdErrors]++; }
                AddOrig(simDescriptionID);
            }
            public void AddOrig(ulong simDescriptionID) { }
        }
    }
}
