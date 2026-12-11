using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §43 lever 1: tagged purchasable venues (not resorts) may be born; they page in before EA reads their objects.
    // Switch kCloudedVenues (default off) on top of cloudedborn. The mark lifts rule 14 through CloudedCore.Decide(f, vacant,
    // venues); rabbit holes, role givers, untagged lots (§43.4), resorts keep their pins and rules.
    // Destination page-in, synchronous, before the original body (a born lot not listed = no-op):
    //   H1 InteractionInstance.RunInteractionWithoutCleanup (every run, queued or not; covers VisitCommunityLot / GoToLot)
    //   H2 InteractionQueue.InsertInteraction (the one private insert every Add / AddNext / PushAsContinuation /
    //      ForceSituationSpecificInteraction (H7) ends in: early page-in while the Sim is still on its way)
    //   H5 Service.CreateSituation, H6 ServiceSituation.DoRouteToLot (service Sims, may teleport onto the lot)
    //   H8 Sim.InternalOnSetLotCurrent: backstop; a hit = a path the others missed (logged "venue-missed")
    //   H9 RealEstateModel.GetPropertiesForSale (prices read the contents), H10 Gig.PrepareVenueForShow (show floor objects)
    // Household / selected / unknown Sims: nothing here changes a Sim; a page-in only brings the vanilla objects back.
    public static partial class Fixes
    {
        // hooks are always swapped (as ApplyCloudedBorn); the static tunable first keeps H1/H2 at one field read when off
        static bool VnOn() { return Instantiator.kCloudedVenues && ShortcutOn("cloudedborn"); }
        static int sVnMissed;

        // the lot an interaction target stands for: the lot itself, or the lot an object sits on
        static Lot VnLotOf(IGameObject t)
        {
            Lot l = t as Lot;
            if (l != null) return l;
            GameObject g = t as GameObject;
            return g != null ? g.LotCurrent : null;
        }

        // page a born lot in before EA reads it; one CbIndex lookup, early out with no born lots
        static void VnDest(Lot lot, string why)
        {
            if (lot == null || !VnOn() || CbCount() <= 0 || CbIndex(lot.LotId) < 0 || CbBackedOff(lot.LotId)) return;
            CbFirst(lot, "venue " + why);
        }

        static PropertyInfo sVnGigLot;

        // harness "cloudedborn venuenpc|venuehh": a non-household NPC (or the selected Sim, the player's own click) gets EA's
        // VisitCommunityLot to a born community lot; the queue insert (H2) must page it in before Add returns
        static string VnVisitCheck(bool household)
        {
            if (!VnOn() || CbCount() <= 0) return "cloudedborn: venuevisit off";
            Lot lot = null;
            for (int i = 0; i < CloudedNative.Count() && lot == null; i++)
            {
                Lot l = LotManager.GetLot(CloudedNative.Id(i));
                if (l != null && l.IsCommunityLot && CbIndex(l.LotId) >= 0) lot = l;
            }
            if (lot == null) return "cloudedborn: venuevisit no born venue";
            Sim who = null;
            if (household) who = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            else
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && !UdPlayer(s) && s.SimDescription.TeenOrAbove && s.LotCurrent != lot) { who = s; break; }
            if (who == null) return "cloudedborn: venuevisit no sim";
            InteractionInstance ii = VisitCommunityLot.Singleton.CreateInstance(lot, who, new InteractionPriority(household ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.High), !household, true);
            bool queued = who.InteractionQueue.Add(ii);
            return "cloudedborn: venuevisit who=" + (household ? "household" : "npc") + " lot=0x" + lot.LotId.ToString("X16") + " queued=" + queued + " listed-after=" + (CbIndex(lot.LotId) >= 0);
        }

        static void ApplyCloudedVenues()
        {
            Patch(typeof(InteractionInstance), "RunInteractionWithoutCleanup", typeof(VnInst), "RunHook", "RunOrig");
            Patch(typeof(InteractionQueue), "InsertInteraction", new Type[] { typeof(InteractionInstance), typeof(int) }, typeof(VnQueue), "InsertHook", "InsertOrig");
            Patch(typeof(Service), "CreateSituation", new Type[] { typeof(Lot), typeof(Sim), typeof(int), typeof(ObjectGuid) }, typeof(VnService), "CreateHook", "CreateOrig");
            Patch(typeof(ServiceSituation), "DoRouteToLot", typeof(VnServiceSit), "RouteHook", "RouteOrig");
            Patch(typeof(Sim), "InternalOnSetLotCurrent", new Type[] { typeof(Lot) }, typeof(VnSim), "SetLotHook", "SetLotOrig");
            Patch(typeof(Sims3.Gameplay.UI.RealEstateModel), "GetPropertiesForSale", typeof(VnRealEstate), "ForSaleHook", "ForSaleOrig");
            sVnGigLot = typeof(Gig).GetProperty("Lot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Patch(typeof(Gig), "PrepareVenueForShow", typeof(VnGig), "ShowHook", "ShowOrig");
        }

        public class VnInst
        {
            public bool RunHook()
            {
                try { InteractionInstance ii = (InteractionInstance)(object)this; VnDest(VnLotOf(ii.Target), "run " + ii.GetType().Name); } catch (Exception) { }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives InteractionInstance.RunInteractionWithoutCleanup()
        }

        public class VnQueue
        {
            public bool InsertHook(InteractionInstance entry, int index)
            {
                try { if (entry != null) VnDest(VnLotOf(entry.Target), "queue " + entry.GetType().Name); } catch (Exception) { }
                return InsertOrig(entry, index);
            }
            public bool InsertOrig(InteractionInstance entry, int index) { return false; } // receives InteractionQueue.InsertInteraction
        }

        public class VnService
        {
            public ServiceSituation CreateHook(Lot assignedLot, Sim createdSim, int cost, ObjectGuid requestingSim)
            {
                try { VnDest(assignedLot, "service " + GetType().Name); } catch (Exception) { }
                return CreateOrig(assignedLot, createdSim, cost, requestingSim);
            }
            public ServiceSituation CreateOrig(Lot assignedLot, Sim createdSim, int cost, ObjectGuid requestingSim) { return null; } // receives Service.CreateSituation
        }

        public class VnServiceSit
        {
            public void RouteHook(Callback a, Callback b, Callback c, float routeTime)
            {
                try { VnDest(((Situation)(object)this).Lot, "service route"); } catch (Exception) { }
                RouteOrig(a, b, c, routeTime);
            }
            public void RouteOrig(Callback a, Callback b, Callback c, float routeTime) { } // receives ServiceSituation.DoRouteToLot
        }

        public class VnSim
        {
            public void SetLotHook(Lot lot)
            {
                try
                {
                    if (lot != null && VnOn() && CbCount() > 0 && CbIndex(lot.LotId) >= 0)
                    {
                        if (sVnMissed++ < 50) CbDiag("cloudedborn: venue-missed lot=0x" + lot.LotId.ToString("X16") + " sim=" + ((Sim)(object)this).FullName);
                        VnDest(lot, "arrival");
                    }
                }
                catch (Exception) { }
                SetLotOrig(lot);
            }
            public void SetLotOrig(Lot lot) { } // receives Sim.InternalOnSetLotCurrent(Lot)
        }

        public class VnRealEstate
        {
            public System.Collections.Generic.List<Sims3.UI.IForSalePropertyData> ForSaleHook()
            {
                try { if (VnOn()) CbPageAll("venue for sale", false, null); } catch (Exception) { }
                return ForSaleOrig();
            }
            public System.Collections.Generic.List<Sims3.UI.IForSalePropertyData> ForSaleOrig() { return null; } // receives RealEstateModel.GetPropertiesForSale
        }

        public class VnGig
        {
            public void ShowHook()
            {
                try { if (sVnGigLot != null) VnDest(sVnGigLot.GetValue(this, null) as Lot, "gig show"); } catch (Exception) { }
                ShowOrig();
            }
            public void ShowOrig() { } // receives Gig.PrepareVenueForShow
        }
    }
}
