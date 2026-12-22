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
    //   H1 every run, queued or not (covers VisitCommunityLot / GoToLot), on two small methods that InteractionInstance
    //      .RunInteractionWithoutCleanup calls before Run and that cannot yield, so no frame of ours is on a saved stack
    //      (docs/1016): InteractionQueue.PushRunningInteraction (its one caller; not called for immediate interactions) and
    //      InteractionInstance.get_StandardEntryCalled (its first call; used for immediate interactions only). Not on
    //      StartInteraction: LeaveConversation in it can yield. Installed only with kCloudedVenues on (ApplyVnInst, from ApplyTuned)
    //   H2 InteractionQueue.InsertInteraction (the one private insert every Add / AddNext / PushAsContinuation /
    //      ForceSituationSpecificInteraction (H7) ends in: early page-in while the Sim is still on its way)
    //   H5 Service.CreateSituation, H6 ServiceSituation.DoRouteToLot (service Sims, may teleport onto the lot)
    //   H8 Sim.InternalOnSetLotCurrent: backstop; a hit = a path the others missed (logged "venue-missed")
    //   H9 RealEstateModel.GetPropertiesForSale (prices read the contents), H10 Gig.PrepareVenueForShow (show floor objects)
    // Household / selected / unknown Sims: nothing here changes a Sim; a page-in only brings the vanilla objects back.
    public static partial class Fixes
    {
        // the other hooks are always swapped (as ApplyCloudedBorn); the static tunable first keeps H1/H2 at one field read when off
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
            // docs/1016: saves by v0.3.4 and older hold a stub frame with this method's checksum; savedstacks resumes it here
            MethodBase ran = typeof(InteractionInstance).GetMethod("RunInteractionWithoutCleanup", Type.EmptyTypes);
            if (ran != null) sStubs.Add(ran); else AppliedLog().Add("savedstacks: InteractionInstance.RunInteractionWithoutCleanup not found, old frames reset");
            VnOldFrame(typeof(InteractionQueue), "InsertInteraction");
            VnOldFrame(typeof(Service), "CreateSituation");
            VnOldFrame(typeof(ServiceSituation), "DoRouteToLot");
            VnOldFrame(typeof(Sim), "InternalOnSetLotCurrent");
            VnOldFrame(typeof(Sims3.Gameplay.UI.RealEstateModel), "GetPropertiesForSale");
            VnOldFrame(typeof(Gig), "PrepareVenueForShow");
        }

        // Releases up to v0.3.4 always had H2-H9 in, and these game methods can sleep: a save can hold our hook's frame and EA's
        // below it. Not installed, the hook's frame is found by its checksum (SsRemap reads our whole assembly); EA's needs this.
        // The class names, method names and bodies of these hooks stay, or those frames are lost.
        // shortcut: a frame that slept inside the hook's own page-in (kCloudedVenues on at the save, off now) goes on in the empty
        // stub, so that one game call is skipped; give the stubs a forwarding body if a build ever ships the switch on
        static void VnOldFrame(Type owner, string method)
        {
            int n = 0;
            foreach (MethodInfo m in owner.GetMethods(kSsAll)) if (m.Name == method) { sStubs.Add(m); n++; }
            if (n != 1) AppliedLog().Add("savedstacks: " + owner.Name + "." + method + ": " + n + " methods, want 1");
        }

        // All venue hooks; from ApplyTuned, so the package tuning is read: switch off = not installed, so no save names them
        static void ApplyVnInst()
        {
            if (!Instantiator.kCloudedVenues) return;
            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "PushRunningInteraction", new Type[] { typeof(InteractionInstance) }, typeof(VnRun), "RunningHook", "RunningOrig"), "InteractionQueue.PushRunningInteraction");
            TunedLog("kCloudedVenues", Patch(typeof(InteractionInstance), "get_StandardEntryCalled", Type.EmptyTypes, typeof(VnImmediate), "EnteredHook", "EnteredOrig"), "InteractionInstance.get_StandardEntryCalled");
            sVnGigLot = typeof(Gig).GetProperty("Lot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "InsertInteraction", new Type[] { typeof(InteractionInstance), typeof(int) }, typeof(VnQueue), "InsertHook", "InsertOrig"), "InteractionQueue.InsertInteraction");
            TunedLog("kCloudedVenues", Patch(typeof(Service), "CreateSituation", new Type[] { typeof(Lot), typeof(Sim), typeof(int), typeof(ObjectGuid) }, typeof(VnService), "CreateHook", "CreateOrig"), "Service.CreateSituation");
            TunedLog("kCloudedVenues", Patch(typeof(ServiceSituation), "DoRouteToLot", null, typeof(VnServiceSit), "RouteHook", "RouteOrig"), "ServiceSituation.DoRouteToLot");
            TunedLog("kCloudedVenues", Patch(typeof(Sim), "InternalOnSetLotCurrent", new Type[] { typeof(Lot) }, typeof(VnSim), "SetLotHook", "SetLotOrig"), "Sim.InternalOnSetLotCurrent");
            TunedLog("kCloudedVenues", Patch(typeof(Sims3.Gameplay.UI.RealEstateModel), "GetPropertiesForSale", null, typeof(VnRealEstate), "ForSaleHook", "ForSaleOrig"), "RealEstateModel.GetPropertiesForSale");
            TunedLog("kCloudedVenues", Patch(typeof(Gig), "PrepareVenueForShow", null, typeof(VnGig), "ShowHook", "ShowOrig"), "Gig.PrepareVenueForShow");
        }

        public class VnRun
        {
            public void RunningHook(InteractionInstance ii)
            {
                try { if (ii != null) VnDest(VnLotOf(ii.Target), "run " + ii.GetType().Name); } catch (Exception) { }
                RunningOrig(ii);
            }
            public void RunningOrig(InteractionInstance ii) { } // receives InteractionQueue.PushRunningInteraction(ii)
        }

        // shortcut: the getter is also read by Cleanup, so an immediate interaction dropped before it ran pages its lot in too
        // (harmless, the lot is only born again later); upgrade if "venue run" lines show up for interactions that never ran
        public class VnImmediate
        {
            public bool EnteredHook()
            {
                bool entered = EnteredOrig();
                try { InteractionInstance ii = (InteractionInstance)(object)this; if (!entered && ii is IImmediateInteraction && !OnWorker()) VnDest(VnLotOf(ii.Target), "run " + ii.GetType().Name); } catch (Exception) { }
                return entered;
            }
            public bool EnteredOrig() { return false; } // receives InteractionInstance.get_StandardEntryCalled()
        }

        // docs/1016: landing place for saves by v0.3.4 and older, never installed. Their hook frame is named VnInst +
        // RunInteractionWithoutCleanup and checked by IL opcodes: class name, method name and body must never change.
        // RunHook and RunOrig: the old source names, kept for saves that name them; RunHook only forwards, because savedstacks
        // refuses a checksum two methods share.
        public class VnInst
        {
            public bool RunInteractionWithoutCleanup()
            {
                try { InteractionInstance ii = (InteractionInstance)(object)this; VnDest(VnLotOf(ii.Target), "run " + ii.GetType().Name); } catch (Exception) { }
                return RunOrig();
            }
            public bool RunHook() { return RunInteractionWithoutCleanup(); }
            public bool RunOrig() { return ((InteractionInstance)(object)this).RunInteractionWithoutCleanup(); }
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
