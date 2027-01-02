using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of AdoptComeback.cs (docs/12630), child adoption. Real: the request to the service, the worker, her drive, what the game does on
    // arrival and the drive away. Forced: the start of the drive, and that nobody of the household is at home (they stand on a community lot);
    // "startfire" also lights a fire on the lot, the case in which adoptexit (docs/2093, when it is in the build) acts on the same step.
    public static partial class Fixes
    {
        const string kAcOther = "adoptexit";  // the switch of pull request 1185; false where that fix is not in the build
        static bool sAcQuiet;  // the family's autonomy is held
        static bool sAcFire;   // the visit under test has a fire on the lot
        static bool sAcMet;    // ... and the worker was seen sent away (or her visit over) for the first time
        static bool sAcBurned; // ... while the fire still burned: nothing lights it again, so it burned when she came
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

        // No fire, no visit, the family at home.
        static void AcClean(Household h)
        {
            foreach (Fire f in h.LotHome.GetObjects<Fire>()) f.ExtinguishFireNow(true);
            sAcFire = sAcMet = sAcBurned = false;
            foreach (Sim s in h.Sims)
            {
                if (sAcQuiet) s.Autonomy.DecrementAutonomyDisabled();
                s.InteractionQueue.CancelAllInteractions(); s.Posture = s.Standing;
                s.SetPosition(h.LotHome.EntryPoint());
            }
            sAcQuiet = false;
            SocialWorkerAdoptionSituation old = AcFind(h.LotHome);
            if (old != null) old.Exit();
        }

        // A fire in the corner of the lot farthest from where the worker arrives.
        static bool AcLight(Lot lot)
        {
            Vector3 door = lot.EntryPoint(), mid = Vector3.Zero;
            for (int i = 0; i < 4; i++) mid += lot.Corners[(Corner)i] * 0.25f;
            List<Vector3> spots = new List<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = lot.Corners[(Corner)i];
                p += (mid - p).Normalize() * 3f;
                p.y = World.GetTerrainHeight(p.x, p.z);
                spots.Add(p);
            }
            spots.Sort(delegate(Vector3 a, Vector3 b) { return (b - door).LengthSqr().CompareTo((a - door).LengthSqr()); });
            foreach (Vector3 p in spots) if (FireManager.AddFire(p, true) != null && lot.IsFireOnLot()) return true;
            return false;
        }

        // Is adoptexit's hook on the worker's arrival too, and is adoptcomeback asked before it? The hook put on last is asked first.
        static bool AcOtherFix(out bool oursFirst)
        {
            MethodInfo m = typeof(SocialWorkerAdoptionSituation.RouteToLot).GetMethod("OnRoute", sAcAny);
            List<Type> on;
            int other = -1, ours = -1;
            if (m != null && sHooksOn.TryGetValue(m.MethodHandle.Value, out on))
            {
                other = on.FindIndex(delegate(Type t) { return t.Name == "AxAdoptHook"; });
                ours = on.IndexOf(typeof(AcChildHook));
            }
            oursFirst = ours > other;
            return other >= 0;
        }

        static string AcRequest(Sim me)
        {
            Household h = me.Household;
            // the game ends the visit at once for a teen, a full house, or a Sim who may not adopt: the selected Sim can be a teen
            foreach (Sim s in h.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.SocialComponent.CanAdoptKids) { me = s; break; }
            DiagLine("adoptcomeback numbers: adopter grown up " + me.SimDescription.YoungAdultOrAbove + ", may adopt " + me.SocialComponent.CanAdoptKids + ", room for a child " + h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)
                + ", family of " + h.Sims.Count + ", played " + h.IsActive);
            AcClean(h);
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
        static string AcStart(Sim me, bool fire)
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
            sAcFire = fire;
            if (fire && !AcLight(h.LotHome)) return "no fire could be lit";
            string was = AcStage(a);
            if (was == "WaitToRoute") a.SetState(new SocialWorkerAdoptionSituation.RouteToLot(a));
            DiagLine("adoptcomeback numbers: step before " + was + ", now " + AcStage(a) + ", worker on the lot " + (a.Worker.LotCurrent == h.LotHome));
            return (fire ? "the worker drives to a burning lot: " : "the worker drives to an empty house: ") + (AcStage(a) == "RouteToLot");
        }
        // Asked every second while she drives: true once her first visit is dealt with (dropped, or the wait for the next one has started).
        static bool AcLook(Lot home)
        {
            int[] c = PatchCounters();
            SocialWorkerAdoptionSituation a = AcFind(home);
            bool over = a == null || c[kAcWould] + c[kAcWould + 1] > 0;
            if (sAcFire && !sAcMet && (over || a.Worker != null && a.Worker.InteractionQueue.HasInteractionOfType(typeof(DriveAwayInServiceCar.Definition))))
            {
                sAcMet = true;
                sAcBurned = home.IsFireOnLot();
                DiagLine("adoptcomeback numbers: sent away or over, fire on the lot " + sAcBurned + ", step " + AcStage(a));
            }
            return over;
        }
        static string AcForce(Sim me)
        {
            Lot home = me.Household.LotHome;
            int[] c = PatchCounters();
            SocialWorkerAdoptionSituation a = AcFind(home);
            string stage = AcStage(a);
            AcLook(home);
            bool car = a != null && a.SocialWorkerCar != null && !a.SocialWorkerCar.HasBeenDestroyed, worker = a != null && a.Worker != null && !a.Worker.HasBeenDestroyed;
            int adults = 0;
            foreach (Sim s in me.Household.Sims) if (s.LotCurrent == home) adults++;
            DiagLine("adoptcomeback numbers: visits given up " + c[kAcWould] + ", waits for the next one " + c[kAcWould + 1] + ", step " + stage + ", family at home " + adults + ", worker " + worker + ", car " + car
                + ", worker on the lot " + (worker && a.Worker.LotCurrent == home));
            // the family may be home again by now: then she came back, and the visit ended with the game's own window
            bool asked = AcAsked();
            // with a fire she can be on the next visit already; its drive away may have destroyed the car
            bool onWay = sAcFire && (stage == "RouteToLot" || stage == "InstantiateNewKid");
            string v = c[kAcWould] + c[kAcWould + 1] == 0 ? "SETUP" : asked ? (c[kAcWould + 1] > 0 ? "FIXED" : "SETUP") : a == null ? "BROKEN" : c[kAcWould + 1] > 0 && worker && (car && stage == "WaitToRoute" || onWay) ? "FIXED" : "SETUP";
            string end = "";
            if (sAcFire)
            {
                bool first, other = AcOtherFix(out first);
                if (!sAcBurned) v = "SETUP";
                else if (other && !first && a == null) v = "BROKEN";  // adoptexit ended the visit, adoptcomeback was never asked
                end = ", burned when she came: " + sAcBurned + ", burning now: " + home.IsFireOnLot() + ", adoptexit in the build: " + other + (other ? " (switch " + (ShortcutOn(kAcOther) ? "on" : "off") + "), adoptcomeback asked first: " + first : "");
            }
            return (sAcFire ? "she met a burning lot: " : "she met an empty house: ") + (c[kAcWould] + c[kAcWould + 1] > 0) + ", the adoption goes on: " + (a != null) + ", she came back and the child window opened: " + asked + end + "; verdict: " + v;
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
                else if (what == "start" || what == "startfire") line += AcStart(me, what == "startfire");
                else if (what == "look") return line + "first visit over: " + AcLook(me.LotHome);  // polled: no log line each time
                else if (what == "clean") { AcClean(me.Household); line += "cleaned up: True"; }  // the fires are gone one step later
                else line += AcForce(me);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
