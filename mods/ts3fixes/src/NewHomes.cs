using System;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // litehome (docs/12753, EA bug fix, ON). A short travel record (MiniSimDescription) of a Sim of this town is made without the home lot.
    // EA's full record takes it from the Sim's household. The short one, made when a Sim is asked for protection (GetMiniSimForProtection) or when a relationship
    // is copied to the other Sim (UpdateOtherMiniRelationship), holds only the number, the family tree and "is in the world". SimDescription.LotHomeId asks the
    // record first, so it answers 0 for a Sim with a house. Nothing fills it later but joining a household: a trip fills every other field and leaves this one.
    // minihomelot (docs/266) puts it right at the next world load and after a move; its rules hold here too: not while changing worlds, only a Sim whose home world
    // is this one, only a real lot. Only an empty home is filled, also in an old record when its Sim is asked for protection again.
    // The other way round: EA never empties the record when a household loses its house (Lot.MoveOut: Household.SetLot(null)), a full record keeps the old lot too.
    // So that a filled record does not name a house the Sim has left, it is emptied there, and an old one when its Sim is asked for protection again.
    public static partial class Fixes
    {
        const int kNhmLite = 124980;  // records with a wrong home left so (off) / filled or emptied (on) / errors

        static void ApplyNewHomes()
        {
            Patch(typeof(SimDescription), "GetMiniSimForProtection", typeof(NhmSimHook), "AskHook", "AskOrig");
            Patch(typeof(MiniSimDescription), "UpdateOtherMiniRelationship", typeof(NhmMiniHook), "OtherHook", "OtherOrig");
            Patch(typeof(Household), "SetLot", new Type[] { typeof(Lot) }, typeof(NhmLotHook), "LotHook", "LotOrig");  // a swap of its own beside minihomelot's
        }

        // An empty home is filled, the home of a Sim whose household has none is emptied. Another house than the household's is minihomelot's work.
        static void NhmFill(SimDescription d, MiniSimDescription m)
        {
            if (d == null || m == null) return;
            try
            {
                Household h = d.Household;
                if (h == null) return;
                Lot lot = h.LotHome;
                ulong right = 0;
                if (lot != null)
                {
                    if (lot.IsWorldLot || m.LotHomeId != 0) return;
                    right = lot.LotId;
                }
                else if (h.LotId != 0) return;  // the house is known by its number only: still loading
                if (right == m.LotHomeId || GameStates.IsTravelling || d.HomeWorld != GameUtils.GetCurrentWorld()) return;
                bool on = ShortcutOn("litehome");
                if (on) m.LotHomeId = right;
                PatchCounters()[on ? kNhmLite + 1 : kNhmLite]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNhmLite + 2]++; }
        }

        // The household has just got another house or lost its own. minihomelot has run before, inside the original.
        static void NhmMoved(Household h)
        {
            try
            {
                if (h.CurrentMembers == null) return;
                foreach (SimDescription d in h.AllSimDescriptions)
                    if (d != null) NhmFill(d, MiniSimDescription.Find(d.SimDescriptionId));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNhmLite + 2]++; }
        }

        public class NhmLotHook
        {
            public void LotHook(Lot lot)
            {
                LotOrig(lot);
                NhmMoved((Household)(object)this);
            }
            public void LotOrig(Lot lot) { }  // receives Household.SetLot, or the hook of minihomelot on it
        }

        public class NhmSimHook
        {
            public MiniSimDescription AskHook()
            {
                MiniSimDescription m = AskOrig();
                NhmFill((SimDescription)(object)this, m);
                return m;
            }
            public MiniSimDescription AskOrig() { return null; }  // receives SimDescription.GetMiniSimForProtection
        }

        public class NhmMiniHook
        {
            public void OtherHook(SimDescription toUpdate, Relationship r)
            {
                OtherOrig(toUpdate, r);
                NhmFill(toUpdate, MiniSimDescription.Find(toUpdate.SimDescriptionId));
            }
            public void OtherOrig(SimDescription toUpdate, Relationship r) { }  // receives MiniSimDescription.UpdateOtherMiniRelationship
        }
    }
}
