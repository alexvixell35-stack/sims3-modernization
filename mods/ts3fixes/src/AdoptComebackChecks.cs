using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of AdoptComeback.cs (docs/12630), child adoption. Real: the request to the service, the worker, her drive, what the game does on
    // arrival and the drive away. Forced: the start of the drive, and that nobody of the household is at home (they stand on a community lot).
    public static partial class Fixes
    {
        static bool sAcQuiet;  // the family's autonomy is held
        static SocialWorkerAdoptionSituation sAcSeen;  // the visit under test, also after it is over

        // Did the game show its "Adopt a Child" window in that visit? Its answer is kept there: a child picked, or the window cancelled.
        static bool AcAsked()
        {
            FieldInfo f = typeof(SocialWorkerAdoptionSituation).GetField("mAdoptResult", BindingFlags.Instance | BindingFlags.NonPublic);
            object r = sAcSeen == null || f == null ? null : f.GetValue(sAcSeen);
            if (r == null) return false;
            FieldInfo cancelled = r.GetType().GetField("mCancelled"), age = r.GetType().GetField("mAge");
            return cancelled != null && (bool)cancelled.GetValue(r) || age != null && Convert.ToUInt32(age.GetValue(r)) != 0;
        }

        static SocialWorkerAdoptionSituation AcFind(Lot home)
        {
            foreach (Situation s in Situation.sAllSituations)
            {
                SocialWorkerAdoptionSituation a = s as SocialWorkerAdoptionSituation;
                if (a != null && a.Lot == home && !a.SituationExited) return a;
            }
            return null;
        }
        static string AcStage(SocialWorkerAdoptionSituation a) { return a == null ? "none" : a.Child == null ? "no step" : a.Child.GetType().Name; }

        static string AcRequest(Sim me)
        {
            Household h = me.Household;
            // the game ends the visit at once for a teen, a full house, or a Sim who may not adopt: the selected Sim can be a teen
            foreach (Sim s in h.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.SocialComponent.CanAdoptKids) { me = s; break; }
            DiagLine("adoptcomeback numbers: adopter grown up " + me.SimDescription.YoungAdultOrAbove + ", may adopt " + me.SocialComponent.CanAdoptKids + ", room for a child " + h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)
                + ", family of " + h.Sims.Count + ", played " + h.IsActive);
            foreach (Sim s in h.Sims)
            {
                if (sAcQuiet) s.Autonomy.DecrementAutonomyDisabled();
                s.InteractionQueue.CancelAllInteractions(); s.Posture = s.Standing;
                s.SetPosition(h.LotHome.EntryPoint());
            }
            sAcQuiet = false;
            SocialWorkerAdoptionSituation old = AcFind(h.LotHome);
            if (old != null) old.Exit();
            object service = typeof(SocialWorkerAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerAdoption").GetProperty("Instance").GetValue(null, null);
            if (service == null) return "no adoption service";
            ((Service)service).MakeServiceRequest(h.LotHome, true, me.ObjectId, true);
            // the game hands out waiting calls only every so often; this is that step, called at once
            MethodInfo give = typeof(Service).GetMethod("CheckForAssignment", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (give == null) return "CheckForAssignment not found";
            ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), service, give))();
            DiagLine("adoptcomeback numbers: worker sent at once " + (AcFind(h.LotHome) != null));
            return "adoption asked for: True";
        }
        static string AcStart(Sim me)
        {
            Household h = me.Household;
            SocialWorkerAdoptionSituation a = AcFind(h.LotHome);
            if (a == null || a.Worker == null) return "no worker yet";
            Lot away = null;
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsCommunityLot && l != h.LotHome) { away = l; break; }
            if (away == null) return "no other lot";
            foreach (Sim s in h.Sims) { s.InteractionQueue.CancelAllInteractions(); s.SetPosition(away.EntryPoint()); s.Autonomy.IncrementAutonomyDisabled(); }
            sAcQuiet = true;
            sAcSeen = a;
            string was = AcStage(a);
            if (was == "WaitToRoute") a.SetState(new SocialWorkerAdoptionSituation.RouteToLot(a));
            DiagLine("adoptcomeback numbers: step before " + was + ", now " + AcStage(a) + ", worker on the lot " + (a.Worker.LotCurrent == h.LotHome));
            return "the worker drives to an empty house: " + (AcStage(a) == "RouteToLot");
        }
        static string AcForce(Sim me)
        {
            Lot home = me.Household.LotHome;
            int[] c = PatchCounters();
            SocialWorkerAdoptionSituation a = AcFind(home);
            string stage = AcStage(a);
            bool car = a != null && a.SocialWorkerCar != null && !a.SocialWorkerCar.HasBeenDestroyed, worker = a != null && a.Worker != null && !a.Worker.HasBeenDestroyed;
            int adults = 0;
            foreach (Sim s in me.Household.Sims) if (s.LotCurrent == home) adults++;
            DiagLine("adoptcomeback numbers: visits given up " + c[kAcWould] + ", waits for the next one " + c[kAcWould + 1] + ", step " + stage + ", family at home " + adults + ", worker " + worker + ", car " + car
                + ", worker on the lot " + (worker && a.Worker.LotCurrent == home));
            // the family may be home again by now: then she came back, and the visit ended with the game's own window
            bool asked = AcAsked();
            string v = c[kAcWould] + c[kAcWould + 1] == 0 ? "SETUP" : asked ? (c[kAcWould + 1] > 0 ? "FIXED" : "SETUP") : a == null ? "BROKEN" : c[kAcWould + 1] > 0 && worker && car && stage == "WaitToRoute" ? "FIXED" : "SETUP";
            return "she met an empty house: " + (c[kAcWould] + c[kAcWould + 1] > 0) + ", the adoption goes on: " + (a != null) + ", she came back and the child window opened: " + asked + "; verdict: " + v;
        }

        public static object AdoptComebackCheck(string what)
        {
            string line = "adoptcomeback " + what + " (switch " + (ShortcutOn("adoptcomeback") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kAcWould + "=" + (c[kAcWould] > 0 ? 1 : 0) + ", done " + (kAcWould + 1) + "=" + (c[kAcWould + 1] > 0 ? 1 : 0) + ", errors " + (kAcWould + 2) + "=" + c[kAcWould + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home";
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kAcWould + i] = 0;
                    line += AcRequest(me);
                }
                else if (what == "start") line += AcStart(me);
                else line += AcForce(me);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
