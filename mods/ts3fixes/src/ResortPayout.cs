using System;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // resortpayout (docs/12659), ON by default (EA bug). No tuning change, nothing new in a save.
    // Properties pay on Monday at 9:00, in Oasis Landing too. The level of a resort is read from its lot, without asking whether the lot is in this world
    // (the resort's name and data do ask). The error ends the payout: every property behind the resort, and every household behind this one, gets nothing.
    // Here a resort whose lot is not in this world counts as closed. A resort has no weekly income in any case.
    public static partial class Fixes
    {
        const int kRpo = 121404;  // reads that end in the error (off) / answered "closed" (on) / errors

        static void ApplyResortPayout()
        {
            Patch(typeof(PropertyData.Venue), "get_VenueLevel", Type.EmptyTypes, typeof(RpoHook), "LevelHook", "LevelOrig");
        }

        static bool RpoLotAway(PropertyData p) { return p.PropertyType == RealEstatePropertyType.Resort && LotManager.GetLot(p.LotId) == null; }

        static bool RpoClosed(PropertyData p)
        {
            int[] c = PatchCounters();
            try
            {
                if (!RpoLotAway(p)) return false;
                bool on = ShortcutOn("resortpayout");
                c[on ? kRpo + 1 : kRpo]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRpo + 2]++; return false; }
        }

        public class RpoHook
        {
            public RealEstateVenueLevels LevelHook()
            {
                return RpoClosed((PropertyData)(object)this) ? RealEstateVenueLevels.Offline : LevelOrig();
            }
            public RealEstateVenueLevels LevelOrig() { return RealEstateVenueLevels.Offline; } // receives PropertyData.Venue.get_VenueLevel
        }
    }
}
