using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §47 B3 (generalises the §43.4 pin): EA gives an untagged venue lot (non-residential, sub type kCommercialUndefined)
    // its MetaAutonomyType by counting its objects in Lot.UpdateCommercialMetaAutonomyType; a born lot counts 0. With venues on
    // (VnOn) the mark stores the type in the row (flag bits 24-31, docs/370 §55) only when CloudedCore.CountedVenueType over EA's own counters and
    // tunables equals EA's own world-load result on the same world-file objects; otherwise the lot keeps the kUntaggedVenue pin.
    // On a born load the hook sets the stored type instead of the 0-object count, so EA's own switch (public meta object add,
    // active topics, OnLotUpdateType) runs with the vanilla type. The page-in recounts with the hook bypassed and logs equality.
    public static partial class Fixes
    {
        static bool sCbVenueBypass;
        static int sCbVenueSet, sCbVenueMismatch;
        static int sCbVenueMarkYes, sCbVenueMarkNo, sCbVenuePageYes;   // session counts for the harness check "venuetype"
        static FieldInfo sCbVenueField;

        static void ApplyCloudedVenueType()
        {
            Patch(typeof(Lot), "UpdateCommercialMetaAutonomyType", typeof(CbVenueTypeHook), "UpdateHook", "UpdateOrig");
        }

        static long CbThr(string name)
        {
            FieldInfo fi = typeof(Lot).GetField(name, kCbAny);
            object v = fi == null ? null : fi.GetValue(null);
            if (v is int) return (int)v;
            if (v is uint) return (uint)v;
            throw new InvalidOperationException("tunable " + name + " not found");
        }

        // the type to store for an untagged venue lot, or -1 (keep the pin): our rule must give EA's world-load answer
        static int CbCountedVenueType(Lot lot)
        {
            try
            {
                if (lot.LotType == LotType.Residential || lot.CommercialLotSubType != CommercialLotSubType.kCommercialUndefined) return -1;
                if ((int)Lot.MetaAutonomyType.BigPark != CloudedCore.kMtBigPark || (int)Lot.MetaAutonomyType.MiscellaneousEmpty != CloudedCore.kMtMiscEmpty
                    || (int)Lot.MetaAutonomyType.Graveyard != CloudedCore.kMtGraveyard || (int)Lot.MetaAutonomyType.FishingVenue != CloudedCore.kMtFishing) return -1;
                long[] c = new long[CloudedCore.kCCount];
                c[CloudedCore.kCPark] = lot.CountObjects<IParkObject>();
                c[CloudedCore.kCGraveyard] = lot.CountObjects<IGraveyardObject>();
                c[CloudedCore.kCMausoleum] = lot.CountObjects<IMausoleum>();
                c[CloudedCore.kCGym] = lot.CountObjects<IGymObject>();
                c[CloudedCore.kCBookshelf] = lot.CountObjects<Bookshelf>();
                c[CloudedCore.kCArt] = (long)lot.CountObjects<IPainting>() + lot.CountObjects<ISculpture>();
                c[CloudedCore.kCPools] = lot.GetSwimmingPoolCount();
                c[CloudedCore.kCBeach] = lot.CountObjects<IBeachObject>();
                c[CloudedCore.kCFishing] = lot.CountObjects<FishingSpot>();
                c[CloudedCore.kCRabbitHole] = lot.CountObjects<RabbitHole>();
                c[CloudedCore.kCJobRabbitHole] = (long)lot.CountObjects<ISchoolRabbitHole>() + lot.CountObjects<IPoliceStation>() + lot.CountObjects<IBusinessRabbitHole>()
                    + lot.CountObjects<ICriminalRabbitHole>() + lot.CountObjects<IScienceLab>() + lot.CountObjects<IMilitaryBase>();
                long[] t = new long[CloudedCore.kTCount];
                t[CloudedCore.kTGraveyard] = CbThr("kNumGraveyardObjectsToConstituteAGraveyard");
                t[CloudedCore.kTMausoleum] = CbThr("kNumMausoleumsToConstituteAGraveyard");
                t[CloudedCore.kTGym] = CbThr("kNumGymObjectsToConstituteAGym");
                t[CloudedCore.kTLibrary] = CbThr("kNumBookshelfsToConstituteALibrary");
                t[CloudedCore.kTArt] = CbThr("kNumArtObjectsToConstituteAnArtGallery");
                t[CloudedCore.kTPool] = CbThr("kNumPoolsToConstituteASwimmingPool");
                t[CloudedCore.kTBeach] = CbThr("kNumBeachObjectsToConstituteABeach");
                t[CloudedCore.kTPark] = CbThr("kNumParkObjectsToConstituteAPark");
                t[CloudedCore.kTFishing] = CbThr("kNumFishingSpotsToConstituteAFishingVenue");
                t[CloudedCore.kTBigPark] = CbThr("kNumParkObjectsForBigPark");
                int ours = CloudedCore.CountedVenueType(c, t), ea = (int)lot.GetMetaAutonomyType;
                if (ours == ea) sCbVenueMarkYes++; else sCbVenueMarkNo++;
                CbDiag("cloudedborn: venue-type mark lot=0x" + lot.LotId.ToString("X16") + " ea=" + lot.GetMetaAutonomyType + " ours=" + ours + " equal=" + (ours == ea ? "yes" : "no"));
                return ours == ea && ours > 0 && ours <= 0xFF ? ours : -1;
            }
            catch (Exception x) { DiagLine("cloudedborn: venue-type mark lot=0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + " (pin kept)"); return -1; }
        }

        // the stored type of a born untagged lot this load (0 = none: EA counts)
        static int CbStoredVenue(Lot lot)
        {
            if (sCbVenueBypass || lot == null || !CbLive()) return 0;
            if (lot.LotType == LotType.Residential || lot.CommercialLotSubType != CommercialLotSubType.kCommercialUndefined) return 0;
            uint lo = Lo(lot.LotId), hi = Hi(lot.LotId);
            if (CloudedIc.Expect(lo, hi, 0) == 0) return 0;   // not born
            return CloudedCore.StoredVenue(CloudedIc.Expect(lo, hi, 3));
        }

        // an owed list opened: EA typed these lots empty; its own update asks the hook again
        static void CbVenueLate()
        {
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                Lot lot = LotManager.GetLot(CloudedIc.Id(i));
                int t = lot == null ? 0 : CbStoredVenue(lot);
                if (t > 0) CbVenuePut(lot, t);   // EA's update is private and swapped: not invoked, the hook's own step is used
            }
        }

        static void CbVenuePut(Lot lot, int t)
        {
            if (sCbVenueField == null) sCbVenueField = typeof(Lot).GetField("mMetaAutonomyType", kCbAny);
            Lot.MetaAutonomyType old = lot.GetMetaAutonomyType;
            sCbVenueField.SetValue(lot, (Lot.MetaAutonomyType)t);
            sCbVenueSet++;
            if (old != (Lot.MetaAutonomyType)t) RealEstateManager.OnLotUpdateType(lot);   // EA's own tail when the type changes
        }

        // page-in: EA's count on the real objects (hook bypassed) against the stored type; the queue's B3 equality line
        static void CbVenueRecount(Lot lot, uint flags)
        {
            int stored = CloudedCore.StoredVenue(flags);
            sCbVenueBypass = true;
            try { lot.CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects(); } finally { sCbVenueBypass = false; }
            int now = (int)lot.GetMetaAutonomyType;
            if (stored > 0 && stored != now) sCbVenueMismatch++;
            if (stored > 0 && stored == now) sCbVenuePageYes++;
            CbDiag("cloudedborn: venue-type page-in lot=0x" + lot.LotId.ToString("X16") + " stored=" + stored + " counted=" + now + " (" + lot.GetMetaAutonomyType + ") equal="
                + (stored == 0 ? "none" : stored == now ? "yes" : "no") + " mismatches " + sCbVenueMismatch);
        }

        public class CbVenueTypeHook
        {
            public void UpdateHook()
            {
                Lot lot = (Lot)(object)this;
                int t = 0;
                try { t = CbStoredVenue(lot); } catch (Exception) { t = 0; }
                if (t <= 0) { UpdateOrig(); return; }
                CbVenuePut(lot, t);
            }
            // Released v0.3.5 to v0.3.7 body, kept for saved frames (docs/1021). Do not change.
            public void UpdateHook_v037()
            {
                Lot lot = (Lot)(object)this;
                int t = 0;
                try { t = CbStoredVenue(lot); } catch (Exception) { t = 0; }
                if (t <= 0) { UpdateOrig(); return; }
                if (sCbVenueField == null) sCbVenueField = typeof(Lot).GetField("mMetaAutonomyType", kCbAny);
                Lot.MetaAutonomyType old = lot.GetMetaAutonomyType;
                sCbVenueField.SetValue(lot, (Lot.MetaAutonomyType)t);
                sCbVenueSet++;
                if (old != (Lot.MetaAutonomyType)t) RealEstateManager.OnLotUpdateType(lot);   // EA's own tail when the type changes
            }
            public void UpdateOrig() { } // receives Lot.UpdateCommercialMetaAutonomyType's original body
        }
    }
}
