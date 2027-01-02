using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of CopCarRider.cs (docs/12624).
    // Real: two police cars from the game's own maker, the seats (Vehicle.PutInPassenger, the last step of GetInCarPassenger), the wait in the car
    // (PoliceSituation.Wait), and the end: Situation.NotifyParticipantDeleted(officer), what the game calls when the officer is removed, which runs
    // Exit, CleanUp and Dispose. Made by hand: the five Sims, and the two situations: made empty, only officer, car and passenger filled in. No drive.
    // First car: a teen, and a grown Sim who is not in PoliceSituation.Teens (as a burglar). Second car: an arrested Sim.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sCcrRideMade = new List<SimDescription>();
        static Household sCcrRideFamily;
        static CarService sCcrRideTeenCar, sCcrRideArrestCar;
        static Sim sCcrRideTeen, sCcrRideBurglar, sCcrRideHeld, sCcrRideCop1, sCcrRideCop2;
        static Vector3 sCcrRideAt, sCcrRideGoal;
        static bool sCcrRideBusy;
        static string sCcrRideSaid = "", sCcrRideAsked = "";

        static Sim CcrRideSim(string first, CASAgeGenderFlags age, Vector3 at)
        {
            if (sCcrRideFamily == null) { sCcrRideFamily = Household.Create(); sCcrRideFamily.Name = "Ccrride"; }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Ccrride";
            sCcrRideFamily.Add(d);
            sCcrRideMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static bool CcrRideLives(Sim s) { return s != null && !s.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(s.ObjectId); }
        static bool CcrRideSits(Sim s, CarService car) { return CcrRideLives(s) && car != null && s.Posture is SittingInVehicle && s.Parent == car; }
        static bool CcrRideWaits(Sim s) { return CcrRideLives(s) && s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(PoliceSituation.Wait.Singleton); }
        static bool CcrRideStands(Sim s) { return CcrRideLives(s) && !(s.Posture is SittingInVehicle) && s.Parent == null && s.InWorld; }

        // Two places at the roadside by a community lot with few people, never by the played family's lot.
        static string CcrRidePlace(Vector3[] at, Vector3[] fwd)
        {
            Lot best = null;
            int few = int.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || l.LotType == LotType.Tutorial || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot) continue;
                int n = 0;
                foreach (Sim s in l.GetSims()) n++;
                if (n >= few) continue;
                Vector3[] pos; Quaternion[] turn;
                if (!World.FindPlacesOnRoad(null, null, l.Position, FindPlaceOnRoadOption.RoadSide, 2u, 14f, out pos, out turn) || pos == null || turn == null || pos.Length < 2 || turn.Length < 2) continue;
                if ((pos[0] - pos[1]).Length() < 8f) continue;
                best = l; few = n;
                for (int i = 0; i < 2; i++) { at[i] = pos[i]; fwd[i] = turn[i].ToMatrix().at.V3; }
            }
            return best == null ? "no roadside place for two cars" : "";
        }

        static CarService CcrRideCar(Vector3 at, Vector3 fwd)
        {
            CarService car = CarNpcManager.Singleton.CreateServiceCar(ServiceType.Police);
            if (car != null) car.PlaceAt(at, fwd, null);
            return car;
        }

        static void CcrRideSeat(Sim s, CarService car)
        {
            car.PutInPassenger(s);
            s.InteractionQueue.AddNext(PoliceSituation.Wait.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false));
        }

        static string CcrRideMake()
        {
            Vector3[] at = new Vector3[2], fwd = new Vector3[2];
            string no = CcrRidePlace(at, fwd);
            if (no.Length > 0) return no;
            sCcrRideTeen = CcrRideSim("Teen", CASAgeGenderFlags.Teen, at[0]);
            sCcrRideBurglar = CcrRideSim("Burglar", CASAgeGenderFlags.Adult, at[0]);
            sCcrRideCop1 = CcrRideSim("Officer", CASAgeGenderFlags.Adult, at[0]);
            sCcrRideHeld = CcrRideSim("Arrested", CASAgeGenderFlags.Adult, at[1]);
            sCcrRideCop2 = CcrRideSim("Detective", CASAgeGenderFlags.Adult, at[1]);
            if (sCcrRideTeen == null || sCcrRideBurglar == null || sCcrRideHeld == null || sCcrRideCop1 == null || sCcrRideCop2 == null) return "a test Sim was not made";
            sCcrRideTeenCar = CcrRideCar(at[0], fwd[0]);
            sCcrRideArrestCar = CcrRideCar(at[1], fwd[1]);
            return sCcrRideTeenCar == null || sCcrRideArrestCar == null ? "no police car" : "";
        }

        static void CcrRideSeatAll()
        {
            CcrRideSeat(sCcrRideTeen, sCcrRideTeenCar);
            CcrRideSeat(sCcrRideBurglar, sCcrRideTeenCar);
            CcrRideSeat(sCcrRideHeld, sCcrRideArrestCar);
        }

        static string CcrRidePremise()
        {
            string no = "";
            if (!CcrRideSits(sCcrRideTeen, sCcrRideTeenCar)) no += " teen not seated";
            if (!CcrRideSits(sCcrRideBurglar, sCcrRideTeenCar)) no += " burglar not seated";
            if (!CcrRideSits(sCcrRideHeld, sCcrRideArrestCar)) no += " arrested Sim not seated";
            if (!CcrRideWaits(sCcrRideTeen)) no += " teen does not wait";
            if (!CcrRideWaits(sCcrRideBurglar)) no += " burglar does not wait";
            if (!CcrRideWaits(sCcrRideHeld)) no += " arrested Sim does not wait";
            if (!CcrRideLives(sCcrRideCop1) || !CcrRideLives(sCcrRideCop2)) no += " officer gone";
            return no;
        }

        // The officer of the teens is removed: ServiceSituation.OnParticipantDeleted > Exit > PoliceSituation.CleanUp.
        static void CcrRideEndTeens()
        {
            PoliceSituation p = new PoliceSituation();
            typeof(ServiceSituation).GetField("Worker", kInstAll).SetValue(p, sCcrRideCop1);
            p.PoliceCar = sCcrRideTeenCar;
            p.AddTeen(sCcrRideTeen);
            p.NotifyParticipantDeleted(sCcrRideCop1);
        }

        // The officer of the arrest is removed: SimArrestSituation.OnParticipantDeleted > Exit > Dispose.
        static void CcrRideEndArrest()
        {
            SimArrestSituation a = (SimArrestSituation)Activator.CreateInstance(typeof(SimArrestSituation), true);
            a.SimToArrest = sCcrRideHeld;
            a.Cop = sCcrRideCop2;
            a.CopCar = sCcrRideArrestCar;
            a.NotifyParticipantDeleted(sCcrRideCop2);
        }

        // GoHere stops up to 2 m before its goal: only a goal more than 4.5 m away makes the Sim walk the 2 m asked for.
        static void CcrRideOrder(Sim s)
        {
            sCcrRideAt = s.Position;
            sCcrRideGoal = Vector3.Invalid;
            for (int i = 0; i < 8 && sCcrRideGoal == Vector3.Invalid; i++)
            {
                float far = i < 4 ? 7f : 11f;
                int way = i % 4;
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(s.Position + new Vector3(way == 0 ? far : way == 1 ? -far : 0f, 0f, way == 2 ? far : way == 3 ? -far : 0f));
                f.BooleanConstraints |= FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.AllowOnStreets | FindGoodLocationBooleans.AllowOnSideWalks | FindGoodLocationBooleans.AllowOnBridges;
                Vector3 pos, fwd;
                if (GlobalFunctions.FindGoodLocation(s, f, out pos, out fwd) && (pos - s.Position).Length() > 4.5f) sCcrRideGoal = pos;
            }
            if (sCcrRideGoal == Vector3.Invalid) return;
            s.Autonomy.IncrementAutonomyDisabled();
            Terrain.GoHere go = Terrain.GoHere.GetSingleton(s, sCcrRideGoal).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Terrain.GoHere;
            if (go == null) { sCcrRideGoal = Vector3.Invalid; return; }
            go.SetDestination(sCcrRideGoal, false);
            s.InteractionQueue.Add(go);
        }

        static float CcrRideWalked(Sim s) { return CcrRideLives(s) ? (s.Position - sCcrRideAt).Length() : 0f; }
        static void CcrRideSleep(float minutes) { Simulator.Sleep((uint)SimClock.ConvertToTicks(minutes, TimeUnit.Minutes)); }

        static string CcrRideRun()
        {
            CcrRideClean();
            string no = CcrRideMake();
            if (no.Length > 0) return no + "; verdict: SETUP";
            CcrRideSleep(1f);
            CcrRideSeatAll();
            for (int i = 0; i < 10 && CcrRidePremise().Length > 0; i++) CcrRideSleep(1f);
            CcrRideSleep(1f);
            no = CcrRidePremise();
            if (no.Length > 0) return "before the end:" + no + "; verdict: SETUP";
            int[] c = PatchCounters();
            for (int i = 0; i < 3; i++) c[kCcrWould + i] = 0;
            CcrRideEndTeens();
            CcrRideEndArrest();
            for (int i = 0; i < 6 && (CcrRideLives(sCcrRideTeenCar) || CcrRideLives(sCcrRideArrestCar) || CcrRideWaits(sCcrRideTeen) || CcrRideWaits(sCcrRideHeld)); i++) CcrRideSleep(1f);
            string found = CcrRideFound();
            if (CcrRideStands(sCcrRideTeen)) CcrRideOrder(sCcrRideTeen);
            for (int i = 0; i < 20 && sCcrRideGoal != Vector3.Invalid && CcrRideStands(sCcrRideTeen) && CcrRideWalked(sCcrRideTeen) < 2f; i++) CcrRideSleep(1f);
            return CcrRideVerdict(found);
        }

        static bool CcrRideLives(CarService car) { return car != null && !car.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(car.ObjectId); }

        static string CcrRideFound()
        {
            return "all three sat and waited: True, cars removed: " + (!CcrRideLives(sCcrRideTeenCar) && !CcrRideLives(sCcrRideArrestCar)) + ", teen in town: " + CcrRideLives(sCcrRideTeen)
                + ", arrested Sim in town: " + CcrRideLives(sCcrRideHeld) + ", burglar gone with the car: " + !CcrRideLives(sCcrRideBurglar)
                + ", a wait left: " + (CcrRideWaits(sCcrRideTeen) || CcrRideWaits(sCcrRideHeld))
                + ", situation left: " + (CcrRideLives(sCcrRideTeen) && PoliceSituation.IsTeenBeingCaught(sCcrRideTeen));
        }

        static string CcrRideVerdict(string found)
        {
            bool cars = !CcrRideLives(sCcrRideTeenCar) && !CcrRideLives(sCcrRideArrestCar);
            bool teen = CcrRideStands(sCcrRideTeen), held = CcrRideStands(sCcrRideHeld), burglar = !CcrRideLives(sCcrRideBurglar);
            bool left = found.IndexOf("left: True", StringComparison.Ordinal) >= 0;
            float walked = CcrRideWalked(sCcrRideTeen);
            bool freed = teen && held && burglar && !left, good = freed && walked >= 2f;
            // BROKEN only when both are deleted with their cars; one survivor, or one who is left hanging, is not EA's fault as described.
            bool lost = !CcrRideLives(sCcrRideTeen) && !CcrRideLives(sCcrRideHeld) && burglar;
            string v = !cars ? "SETUP the cars are still there" : lost ? "BROKEN" : freed && sCcrRideGoal == Vector3.Invalid ? "SETUP no place to walk to"
                : !good ? "WRONG" : ShortcutOn("copcarrider") ? "FIXED" : "NOBUG";
            return found + ", teen stands outside: " + teen + ", arrested Sim stands outside: " + held + ", teen walked on an order: " + walked.ToString("0.0") + " m; verdict: " + v;
        }

        static string CcrRideClean()
        {
            string bad = "";
            int n = 0;
            foreach (SimDescription d in sCcrRideMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (d.Household != null) d.Household.Remove(d);
                    if (CcrRideLives(s)) s.Destroy();
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            foreach (CarService car in new CarService[] { sCcrRideTeenCar, sCcrRideArrestCar })
                try { if (CcrRideLives(car)) { car.Destroy(); n++; } }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " car " + e.GetType().Name; }
            sCcrRideMade.Clear();
            sCcrRideFamily = null; sCcrRideTeenCar = null; sCcrRideArrestCar = null;
            sCcrRideTeen = null; sCcrRideBurglar = null; sCcrRideHeld = null; sCcrRideCop1 = null; sCcrRideCop2 = null;
            sCcrRideGoal = Vector3.Invalid; sCcrRideAt = Vector3.Zero;
            return "cleaned " + n + " test Sims and cars" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static void CcrRideTask()
        {
            try { sCcrRideSaid = CcrRideRun(); }
            catch (ResetException) { sCcrRideSaid = "the check itself was reset; verdict: SETUP"; throw; }
            catch (Exception ex) { sCcrRideSaid = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sCcrRideBusy = false; }
        }

        // "ride" runs in a task of its own and is asked until the answer is there; then the same answer until "clean" or the other switch arm.
        public static object CopCarRiderCheck(string what)
        {
            bool on = ShortcutOn("copcarrider");
            string line = "copcarrider " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kCcrWould + "=" + c[kCcrWould] + ", done " + (kCcrWould + 1) + "=" + c[kCcrWould + 1] + ", errors " + (kCcrWould + 2) + "=" + c[kCcrWould + 2];
                else if (sCcrRideBusy) return line + "running";
                else if (what == "clean") { line += CcrRideClean(); sCcrRideSaid = ""; sCcrRideAsked = ""; }
                else if (what == "ride")
                {
                    string key = on.ToString();
                    if (sCcrRideAsked != key)
                    {
                        sCcrRideBusy = true; sCcrRideAsked = key; sCcrRideSaid = "";
                        Simulator.AddObject(new LoopTask(CcrRideTask));
                        return line + "running";
                    }
                    line += sCcrRideSaid;
                }
                else line += "unknown word";
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
