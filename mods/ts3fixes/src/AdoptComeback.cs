using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // adoptcomeback (docs/12630), ON by default (EA bug). No tuning change, nothing new in a save (EA's own steps, callbacks and alarm).
    // RouteToLot.OnRoute of both adoption situations: with a fire on the lot (child: also with no adult at home) the worker is sent to drive away
    // with OnRouteAway (-> WaitToRoute, she comes back later) as callback, and the step calls Exit() at once. Exit clears the callback: the
    // adoption is gone without a word.
    // Here: the same notice and drive, without Exit. OnRouteAway then puts her where Service.CreateSim puts a new worker, gives her a new car (the
    // drive destroys the old one) and starts EA's WaitToRoute. A full or no longer played household and every other case stay EA's.
    public static partial class Fixes
    {
        const int kAcWould = 121110;  // visits EA drops (off) / worker waits to come back (on) / errors
        static readonly BindingFlags sAcAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static void ApplyAdoptComeback()
        {
            Type[] a = new Type[] { typeof(Sim), typeof(float) };
            Patch(typeof(SocialWorkerAdoptionSituation.RouteToLot), "OnRoute", a, typeof(AcChildHook), "OnRouteHook", "OnRouteOrig");
            Patch(typeof(SocialWorkerAdoptionSituation.RouteToLot), "OnRouteAway", a, typeof(AcChildHook), "OnRouteAwayHook", "OnRouteAwayOrig");
            Patch(typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "OnRoute", a, typeof(AcPetHook), "OnRouteHook", "OnRouteOrig");
            Patch(typeof(SocialWorkerPetAdoptionSituation.RouteToLot), "OnRouteAway", a, typeof(AcPetHook), "OnRouteAwayHook", "OnRouteAwayOrig");
        }

        // SocialWorkerSituation.IsAdultSimOnLot (protected).
        static bool AcAdultHome(Lot lot)
        {
            foreach (Sim s in lot.GetObjects<Sim>())
            {
                SimDescription d = s.SimDescription;
                if (s.Household != null && d != null && s.HouseholdOwnsResidentialLot(lot) && d.TeenOrAbove && d.IsHuman
                    && (d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost) && s.LotCurrent == lot) return true;
            }
            return false;
        }

        // true: the visit ends here and she comes back; EA's body must not run.
        static bool AcSendAway(Situation step, SocialWorkerSituation parent, Sim actor, CASAgeGenderFlags species, bool needsAdult)
        {
            try
            {
                Lot lot = parent != null ? parent.Lot : null;
                Household home = lot != null ? lot.EffectiveHousehold : null;
                if (actor == null || home == null || !home.IsActive || step.SituationExited || !home.CanAddSpeciesToHousehold(species)) return false;
                bool fire = lot.IsFireOnLot();
                if (!fire && !(needsAdult && !AcAdultHome(lot))) return false;
                if (!ShortcutOn("adoptcomeback")) { PatchCounters()[kAcWould]++; return false; }
                Callback away = Bind(typeof(Callback), step, step.GetType().GetMethod("OnRouteAway", sAcAny)) as Callback;
                if (away == null) { PatchCounters()[kAcWould + 2]++; return false; }
                string key = "Gameplay/Services/SocialWorkerAdoptionSituation/RouteToLot:";
                StyledNotification.Show(fire
                    ? new StyledNotification.Format(Localization.LocalizeString(key + "FireOnLot"), actor.ObjectId, StyledNotification.NotificationStyle.kSimTalking)
                    : new StyledNotification.Format(Localization.LocalizeString(key + "NoAdultOnLot"), ObjectGuid.InvalidObjectGuid, actor.ObjectId, StyledNotification.NotificationStyle.kGameMessageNegative));
                step.ForceSituationSpecificInteraction(lot, actor, new DriveAwayInServiceCar.Definition(parent.SocialWorkerCar), null, away, away);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAcWould + 2]++; return false; }
        }

        // After the drive, done or failed. true: she is off the lot with a new car and the wait can start. false: the visit is over (EA's Exit).
        static bool AcPark(Situation step, SocialWorkerSituation parent, bool horse)
        {
            Sim w = parent.Worker;
            Lot lot = parent.Lot;
            if (w == null || w.HasBeenDestroyed || lot == null || lot.EffectiveHousehold == null || !lot.EffectiveHousehold.IsActive) return false;
            // A worker with a virtual home was sent there by the drive; arriving would delete her and end the adoption.
            Lot home = w.SimDescription.VirtualLotHome;
            if (home != null) w.InteractionQueue.CancelInteractionByType((InteractionDefinition)Sim.GoToVirtualHome.Singleton);
            // As Service.CreateSim: unseen on a footpath, no autonomy or socials; OnServiceStarting undoes it on the next visit.
            w.FadeOut(false, false, 0f);
            w.SetPosition(Service.GetPositionInRandomLot(home ?? lot));
            if (!w.InWorld) w.AddToWorld();
            w.SetHiddenFlags(HiddenFlags.Everything);
            w.DisableSocialsOnSim();
            w.Autonomy.IncrementAutonomyDisabled();
            // Still on the lot, WaitToRoute would go on to the child picker at once.
            for (int i = 0; i < 30 && w.LotCurrent == lot && Simulator.CheckYieldingContext(false); i++) Simulator.Sleep(1u);
            if (step.SituationExited || w.HasBeenDestroyed || w.LotCurrent == lot) return false;
            CarService old = parent.SocialWorkerCar;
            CarService car = horse ? Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("carBusHorse", ProductVersion.EP5, null, null) as CarService
                                   : CarNpcManager.Singleton.CreateServiceCar(parent.Service.ServiceType);
            if (car == null) return false;
            if (old != null && !old.HasBeenDestroyed) old.Destroy();
            parent.SocialWorkerCar = car;
            parent.Car = car;  // ServiceSituation.CleanUp destroys this one
            return true;
        }

        static void AcWait(Situation step, SocialWorkerSituation parent, bool horse, Situation wait)
        {
            try
            {
                if (step.SituationExited) return;
                if (AcPark(step, parent, horse)) { parent.SetState(wait); PatchCounters()[kAcWould + 1]++; }
                else if (!parent.SituationExited) parent.Exit();
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                PatchCounters()[kAcWould + 2]++;
                if (!parent.SituationExited) parent.Exit();
            }
        }

        // Swapped onto SocialWorkerAdoptionSituation+RouteToLot: `this` is EA's step.
        public class AcChildHook
        {
            public void OnRouteHook(Sim actor, float x)
            {
                SocialWorkerAdoptionSituation.RouteToLot step = (SocialWorkerAdoptionSituation.RouteToLot)(object)this;
                if (!AcSendAway(step, step.Parent, actor, CASAgeGenderFlags.Human, true)) OnRouteOrig(actor, x);
            }
            public void OnRouteOrig(Sim actor, float x) { } // receives SocialWorkerAdoptionSituation+RouteToLot.OnRoute
            public void OnRouteAwayHook(Sim actor, float x)
            {
                SocialWorkerAdoptionSituation.RouteToLot step = (SocialWorkerAdoptionSituation.RouteToLot)(object)this;
                if (!ShortcutOn("adoptcomeback") || step.Parent == null) { OnRouteAwayOrig(actor, x); return; }
                AcWait(step, step.Parent, false, new SocialWorkerAdoptionSituation.WaitToRoute(step.Parent));
            }
            public void OnRouteAwayOrig(Sim actor, float x) { } // receives SocialWorkerAdoptionSituation+RouteToLot.OnRouteAway
        }

        static SimDescription AcPet(SocialWorkerPetAdoptionSituation p)
        {
            return p == null ? null : typeof(SocialWorkerPetAdoptionSituation).GetField("mPetToAdopt", sAcAny).GetValue(p) as SimDescription;
        }

        // Swapped onto SocialWorkerPetAdoptionSituation+RouteToLot: `this` is EA's step.
        public class AcPetHook
        {
            public void OnRouteHook(Sim actor, float x)
            {
                SocialWorkerPetAdoptionSituation.RouteToLot step = (SocialWorkerPetAdoptionSituation.RouteToLot)(object)this;
                SocialWorkerPetAdoptionSituation p = step.Parent;
                SimDescription pet = AcPet(p);
                // Parked off the lot (no street parking): EA first walks her in and calls this step again.
                bool walksIn = p == null || p.Lot == null || actor == null || (p.Lot != actor.LotCurrent && !p.Lot.HasValidStreetParking());
                if (walksIn || pet == null || !AcSendAway(step, p, actor, pet.Species, false)) OnRouteOrig(actor, x);
            }
            public void OnRouteOrig(Sim actor, float x) { } // receives SocialWorkerPetAdoptionSituation+RouteToLot.OnRoute
            public void OnRouteAwayHook(Sim actor, float x)
            {
                SocialWorkerPetAdoptionSituation.RouteToLot step = (SocialWorkerPetAdoptionSituation.RouteToLot)(object)this;
                SocialWorkerPetAdoptionSituation p = step.Parent;
                SimDescription pet = AcPet(p);
                if (!ShortcutOn("adoptcomeback") || pet == null) { OnRouteAwayOrig(actor, x); return; }
                // The next visit starts with a car again.
                typeof(SocialWorkerPetAdoptionSituation).GetField("mUsedCarToRoute", sAcAny).SetValue(p, true);
                typeof(SocialWorkerPetAdoptionSituation).GetField("mParkedOffLot", sAcAny).SetValue(p, false);
                AcWait(step, p, pet.IsHorse, new SocialWorkerPetAdoptionSituation.WaitToRoute(p));
            }
            public void OnRouteAwayOrig(Sim actor, float x) { } // receives SocialWorkerPetAdoptionSituation+RouteToLot.OnRouteAway
        }
    }
}
