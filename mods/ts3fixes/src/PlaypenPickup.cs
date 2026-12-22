using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // playpenpickup / playpenpickuphh (tunings kPlaypenPickup / kPlaypenPickupHousehold, ON by default; docs/4102). EA bug fix in
    // the store playpen, the same pattern as staleflagclear (docs/2326, walker and sprinkler) and decided by its SfcDecide.
    //
    // [verified, decompiled PlaypenClassic] PlaypenClassic+TakeOut.Run (actor = the adult, target = the toddler in the pen) sets
    // the saved mToddlerBeingPickedUp1 or 2 to the toddler's SimDescriptionId after StandardEntry and clears it only at its normal
    // end; there is no Cleanup. A reset of the adult (or an exception) between the two keeps it: the adult is Standing with no
    // container, so the playpen itself is not reset. The kept id makes PlaypenClassic.IsBeingPickedUp(toddler) true, so the
    // toddler's queued BeingPickedUp (not cancellable by the player) loops "while (IsBeingPickedUp) Sleep(1)" forever, the
    // toddler's in-pen interactions refuse, and the pen cannot be dragged or take a second toddler, until the pen is reset.
    // Fix: when the TakeOut Run that set the slot (it did not hold this toddler's id at Run start) ends by any path with the slot
    // still holding the toddler's id, EA's release runs (slot = 0). Saved object data and the adult may be a household Sim:
    // household, selected and unknown-scope Sims need playpenpickuphh (docs/1024).
    // Not fixed: TakeOut's own waits (CurrentInteraction loop, CancelAllInteractions loop) have no exit checks; that needs a
    // rewrite of EA's Run (docs/4102 section 4).
    //
    // Counters: [38220] slot cleared (non-household), [38221] slot cleared (household), [38222] household left to EA
    // (playpenpickuphh off), [38223] would (both off), [38224] errors. Check: PlaypenPickupChecks.cs.
    public static partial class Fixes
    {
        const int kPpkFreed = 38220, kPpkFreedHh = 38221, kPpkHhLeft = 38222, kPpkWould = 38223, kPpkErrors = 38224;
        static readonly FieldInfo sPpkSlot1 = typeof(PlaypenClassic).GetField("mToddlerBeingPickedUp1", kSfcAll);
        static readonly FieldInfo sPpkSlot2 = typeof(PlaypenClassic).GetField("mToddlerBeingPickedUp2", kSfcAll);

        static void ApplyPlaypenPickup()
        {
            if (!ShortcutOn("playpenpickup") && !ShortcutOn("playpenpickuphh")) return;
            if (sPpkSlot1 == null || sPpkSlot2 == null) { AppliedLog().Add("playpenpickup: PlaypenClassic.mToddlerBeingPickedUp1/2 not found, not patched"); return; }
            Patch(typeof(PlaypenClassic).GetNestedType("TakeOut", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(PpkHook), "RunHook", "RunOrig");
        }

        static PlaypenClassic PpkPen(Sim toddler)
        {
            PlaypenClassic.InPlaypenPosture p = toddler != null ? toddler.Posture as PlaypenClassic.InPlaypenPosture : null;
            return p != null ? p.mPlaypen : null;
        }

        // Bit 1 = slot 1 holds id, bit 2 = slot 2 holds id. Unknown (error) = 3, so the flags are left to EA.
        static int PpkSlots(PlaypenClassic pp, ulong id)
        {
            try
            {
                if (pp == null || id == 0) return 3;
                return ((ulong)sPpkSlot1.GetValue(pp) == id ? 1 : 0) | ((ulong)sPpkSlot2.GetValue(pp) == id ? 2 : 0);
            }
            catch (ResetException) { throw; }
            catch (Exception) { return 3; }
        }

        // After the Run (any path). Public: the forced repro replays EA's write and calls this (docs/4102 section 3).
        public static int PlaypenPickupAfter(PlaypenClassic pp, Sim actor, ulong id, int slotsAtStart)
        {
            int[] c = PatchCounters();
            int cleared = 0;
            try
            {
                if (pp == null || pp.HasBeenDestroyed || actor == null || id == 0) return 0;
                int now = PpkSlots(pp, id);
                if (now == 3) return 0;
                bool hh = IsPlayerSim(actor), on = ShortcutOn("playpenpickup"), onHh = ShortcutOn("playpenpickuphh");
                for (int bit = 1; bit <= 2; bit++)
                {
                    bool clearAtStart = (slotsAtStart & bit) == 0, setAtEnd = (now & bit) != 0;
                    if (!on && !onHh) { if (clearAtStart && setAtEnd) c[kPpkWould]++; continue; }
                    int d = SfcDecide(on, onHh, hh, clearAtStart, setAtEnd);
                    if (d == 2) { c[kPpkHhLeft]++; continue; }
                    if (d != 1) continue;
                    (bit == 1 ? sPpkSlot1 : sPpkSlot2).SetValue(pp, 0UL);  // EA's release at TakeOut's normal end
                    c[hh ? kPpkFreedHh : kPpkFreed]++;
                    cleared++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPpkErrors]++; }
            return cleared;
        }

        public class PpkHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Sim toddler = ii.Target as Sim;
                PlaypenClassic pp = null;
                ulong id = 0;
                int start = 3;
                try
                {
                    pp = PpkPen(toddler);
                    id = toddler != null && toddler.SimDescription != null ? toddler.SimDescription.SimDescriptionId : 0;
                    start = PpkSlots(pp, id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPpkErrors]++; }
                try { return RunOrig(); }
                finally { if (start != 3) PlaypenPickupAfter(pp, ii.InstanceActor as Sim, id, start); }
            }
            public bool RunOrig() { return false; } // receives PlaypenClassic+TakeOut.Run's original body
        }
    }
}
