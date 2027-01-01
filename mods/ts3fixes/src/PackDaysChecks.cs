using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of PackDays.cs (docs/12743). Each makes its own Sims ("make"), runs EA's own code ("force") and takes everything away ("clean").
    // Stand-ins, each for the length of one step in which nothing else runs: a prom of today, a town list that holds the test family only, the teen's job as a
    // babysitter (promsitter); the list of the field trip, the snow day and the date of the holiday (tripsnow). No clock, weather or setting stays changed.
    public static partial class Fixes
    {
        delegate string PkdStep(string what);
        delegate void PkdVoid();
        delegate List<Sim> PkdRide(Lot start, Lot destination, bool checkCurrentLot);

        static readonly List<SimDescription> sPkdMade = new List<SimDescription>();
        static Household sPkdFamily;
        static string sPkdSaid = "";

        static object PkdCheck(string sw, string what, int slot, PkdStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += PkdClean();
                else if (what != "make" && sPkdSaid.Length > 0) line += sPkdSaid;  // asked again: the same answer
                else
                {
                    if (what == "make") PkdClean();
                    else for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    string r = step(what);
                    if (what != "make") sPkdSaid = r;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static Sim PkdMake(CASAgeGenderFlags age, string first, Vector3 at)
        {
            if (sPkdFamily == null) { sPkdFamily = Household.Create(); sPkdFamily.Name = "Pkdays"; }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Pkdays";
            sPkdFamily.Add(d);
            sPkdMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string PkdClean()
        {
            string bad = "";
            foreach (SimDescription d in sPkdMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.CareerManager != null && d.CareerManager.School != null) d.CareerManager.School.LeaveJob(false, Career.LeaveJobReason.kDebug);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPkdMade.Count;
            sPkdMade.Clear();
            sPkdFamily = null; sPkdSaid = "";
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim PkdSim(int i) { return i < sPkdMade.Count ? sPkdMade[i].CreatedSim : null; }

        // Puts a test Sim on this very lot, near one of some points of it.
        static bool PkdPut(Sim s, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int i = -2; i < 8 && s != null; i++)
            {
                Vector3 near = i == -2 ? lot.EntryPoint() : i == -1 ? mid : (mid + lot.Corners[i % 4] * (i < 4 ? 1f : 2f)) * (i < 4 ? 0.5f : 1f / 3f), pos, fwd = Vector3.UnitZ;
                if (i >= 0) near.y = World.GetTerrainHeight(near.x, near.z);
                pos = near;
                if (LotManager.GetLotAtPoint(near) != lot || !GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot) continue;
                s.SetPosition(pos);
                s.SetForward(fwd);
                return LotManager.GetLotAtPoint(s.Position) == lot;
            }
            return false;
        }

        static Lot PkdHome() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }

        static FieldInfo PkdField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kPkdAll);
            if (f == null) throw new InvalidOperationException("no field " + t.Name + "." + name);
            return f;
        }

        // ---- promsitter: EA's two searches for teens, with a teen at work as a babysitter and one without a job, both on the home lot ----

        static int PkdOrders(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.InteractionDefinition == PromSituation.GoToProm.Singleton) n++;
            return n;
        }

        static bool PkdHere(Lot lot, Sim who)
        {
            foreach (Sim s in lot.GetSims()) if (s == who) return true;
            return false;
        }

        // A prom of today at a school, without notice, alarms and limousine.
        static PromSituation PkdProm(RabbitHole school)
        {
            PromSituation p = (PromSituation)FormatterServices.GetUninitializedObject(typeof(PromSituation));
            foreach (string name in new string[] { "mInteractions", "mForcedInteractions" })
            {
                FieldInfo f = PkdField(typeof(Situation), name);
                f.SetValue(p, Activator.CreateInstance(f.FieldType));
            }
            FieldInfo dates = PkdField(typeof(PromSituation), "mDates");
            dates.SetValue(p, Activator.CreateInstance(dates.FieldType));
            PkdField(typeof(PromSituation), "mLocation").SetValue(p, school);
            PkdField(typeof(PromSituation), "mDay").SetValue(p, SimClock.CurrentDayOfWeek);
            return p;
        }

        static string PkdPromStep(string what)
        {
            Lot home = PkdHome();
            if (home == null) return "no played family with a home; " + (what == "make" ? "ready False" : "verdict: SETUP");
            if (what == "make")
            {
                bool one = PkdPut(PkdMake(CASAgeGenderFlags.Teen, "Sitter", home.GetCenterPosition()), home), two = PkdPut(PkdMake(CASAgeGenderFlags.Teen, "Guest", home.GetCenterPosition()), home);
                return "two test teens on the home lot; ready " + (one && two);
            }
            Sim sitter = PkdSim(0), guest = PkdSim(1);
            RabbitHole school = PromSituation.FindValidLocation();
            Service job = Babysitter.Instance;
            bool there = sitter != null && guest != null && PkdHere(home, sitter) && PkdHere(home, guest);
            bool clean = there && !sitter.IsSelectable && !guest.IsSelectable && !PkdOnDuty(sitter) && !PkdOnDuty(guest) && PkdOrders(sitter) + PkdOrders(guest) == 0;
            if (!clean || school == null || job == null) return "test teens on the home lot " + there + ", not played, no job, no such order " + clean + ", a school " + (school != null) + ", babysitter service " + (job != null) + "; verdict: SETUP";
            FieldInfo now = PkdField(typeof(PromSituation), "sInstance"), starts = PkdField(typeof(PromSituation), "kTimeOfEventStart"), batch = PkdField(typeof(PromSituation), "kNpcsPushedPerBatch");
            object prom = now.GetValue(null), hour = starts.GetValue(null), size = batch.GetValue(null);
            List<Household> town = Household.sHouseholdList;
            PromSituation mine = PkdProm(school);
            int sent, came, sentFree;
            bool rides, guestRides;
            try
            {
                Household.sHouseholdList = new List<Household>(new Household[] { sPkdFamily });
                now.SetValue(null, mine);
                starts.SetValue(null, 0f);   // the order is allowed at any hour
                batch.SetValue(null, 100);   // no pause after a group
                PkdVoid loop = (PkdVoid)Bind(typeof(PkdVoid), mine, typeof(PromSituation).GetMethod("PushAllNpcTeensToLocationOneShot", kPkdAll));
                sitter.Service = job;
                loop();
                sent = PkdOrders(sitter); came = PkdOrders(guest);
                List<Sim> riders = ((PkdRide)Delegate.CreateDelegate(typeof(PkdRide), typeof(PromSituation).GetMethod("GetSimsRequiringCarpool", kPkdAll)))(home, school.LotCurrent, false);  // bind-ok: static
                rides = riders.Contains(sitter); guestRides = riders.Contains(guest);
                sitter.InteractionQueue.CancelAllInteractions(); guest.InteractionQueue.CancelAllInteractions();
                sitter.Service = null;  // free now; the game itself does not send the teens again after work, this second call only shows that a free babysitter is not left out
                loop();
                sentFree = PkdOrders(sitter);
            }
            finally
            {
                sitter.Service = null;
                sitter.InteractionQueue.CancelAllInteractions(); guest.InteractionQueue.CancelAllInteractions();
                Household.sHouseholdList = town;
                now.SetValue(null, prom); starts.SetValue(null, hour); batch.SetValue(null, size);
            }
            bool rest = came == 1 && guestRides && sentFree == 1;
            return "babysitter on duty: sent to the prom " + (sent > 0) + ", in the limousine " + rides + "; other teen: sent " + (came == 1) + ", in the limousine " + guestRides + "; the same babysitter when free: sent " + (sentFree == 1)
                + "; verdict: " + (!rest ? "WRONG" : sent == 1 && rides ? "BROKEN" : sent == 0 && !rides ? "FIXED" : "WRONG");
        }

        // ---- tripsnow: the start of four school days, one after the other, for a test pupil with an allowed trip ----

        // One morning. Is the trip's alarm set? It is taken away again at once: EA's own step half an hour later would send a grown Sim of the town to the school.
        static bool PkdMorning(PkdVoid start)
        {
            start();
            if (!PkdArmed()) return false;
            AlarmManager.Global.RemoveAlarm((AlarmHandle)sPkdAlarm.GetValue(null));
            sPkdAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
            return true;
        }

        static string PkdTripStep(string what)
        {
            if (what == "make")
            {
                Lot home = PkdHome();
                if (home == null) return "no played family with a home; ready False";
                Sim kid = PkdMake(CASAgeGenderFlags.Child, "Pupil", home.GetCenterPosition());
                bool put = PkdPut(kid, home);
                if (put && kid.SimDescription.CareerManager.School == null)
                {
                    CareerLocation place = Career.FindClosestCareerLocation(kid.SimDescription, OccupationNames.SchoolElementary);
                    if (place == null) return "no school in town; ready False";
                    AcquireOccupationParameters p = new AcquireOccupationParameters(place, false, false);
                    p.ForceAutomaticChange = true;
                    kid.SimDescription.AcquireOccupation(p);
                }
                return "test child on the home lot; ready " + (put && kid.School != null);
            }
            Sim pupil = PkdSim(0);
            School school = pupil == null ? null : pupil.School;
            RabbitHole goal = null;
            foreach (IFieldTrippable t in Sims3.Gameplay.Queries.GetObjects<IFieldTrippable>()) if (goal == null) goal = t as RabbitHole;
            if (school == null || goal == null || school.IsAtWork || school.IsSimGoingToWork())
                return "test pupil " + (school != null) + ", a place for the trip " + (goal != null) + ", not at school " + (school != null && !school.IsAtWork && !school.IsSimGoingToWork()) + "; verdict: SETUP";
            FieldInfo[] kept = { sPkdList, sPkdAlarm, PkdField(typeof(School), "sFieldTripRabbitHole"), PkdField(typeof(School), "sFieldTripSchool"), PkdField(typeof(School), "sAge"), PkdField(typeof(School), "sHasAskedPermissionForFieldTrip") };
            object[] was = new object[kept.Length];
            for (int i = 0; i < kept.Length; i++) was[i] = kept[i].GetValue(null);
            HolidayManager m = HolidayManager.Instance;
            FieldInfo date = PkdField(typeof(HolidayManager), "mStartDateTimeOfHoliday");
            object day = m == null ? null : date.GetValue(m);
            DateAndTime today = SimClock.CurrentTime();
            List<SimDescription> list = new List<SimDescription>(new SimDescription[] { pupil.SimDescription });
            bool snow, again, off = false, tested = false, open, still, left;
            try
            {
                sPkdList.SetValue(null, list);
                sPkdAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                kept[2].SetValue(null, goal); kept[3].SetValue(null, school); kept[4].SetValue(null, CASAgeGenderFlags.Child);
                PkdVoid start = (PkdVoid)Bind(typeof(PkdVoid), school, typeof(School).GetMethod("RegularWorkDayStartAlarmHandler", kPkdAll | BindingFlags.DeclaredOnly));
                if (m != null) date.SetValue(m, SimClock.Add(today, TimeUnit.Days, 3f));
                school.IsSnowDay = true;
                snow = PkdMorning(start);
                again = PkdMorning(start);
                school.IsSnowDay = false;
                if (m != null)
                {
                    date.SetValue(m, today);
                    tested = m.IsThisDayAHoliday(today);  // false when the season has no holiday
                    if (tested) off = PkdMorning(start);
                    date.SetValue(m, SimClock.Add(today, TimeUnit.Days, 3f));
                }
                open = PkdMorning(start);
                still = sPkdList.GetValue(null) == (object)list && list.Count == 1;
                school.LeaveJob(false, Career.LeaveJobReason.kDebug);  // as on a birthday
                left = list.Count == 0 && sPkdList.GetValue(null) == null;
            }
            finally
            {
                if (m != null) date.SetValue(m, day);
                if (PkdArmed() && !sPkdAlarm.GetValue(null).Equals(was[1])) AlarmManager.Global.RemoveAlarm((AlarmHandle)sPkdAlarm.GetValue(null));
                for (int i = 0; i < kept.Length; i++) kept[i].SetValue(null, was[i]);
            }
            return "trip started and lost with the child at home: snow day " + snow + ", second snow day " + again + ", holiday " + (tested ? off.ToString() : "not tried") + "; next school day: still allowed " + still + ", trip starts " + open
                + "; a pupil who leaves the school is taken off the list " + left + "; verdict: " + (!open || !still || !left ? "WRONG" : snow && again && (off || !tested) ? "BROKEN" : !snow && !again && !off ? "FIXED" : "WRONG");
        }

        // ---- guestfuturefood: EA's list for a guest without the Cooking skill and with level 1, and real dishes drawn from it ----

        static string PkdCounts(List<Recipe> l, out int future, out int others)
        {
            int snacks = 0, travel = 0;
            future = 0;
            foreach (Recipe r in l)
                if (PkdFuture(r)) future++;
                else if (!r.Learnable) snacks++;
                else if (r.RequiredWorld != WorldName.Undefined) travel++;
            others = l.Count - future;
            return future + " of the future, " + snacks + " bar snacks, " + travel + " from abroad, " + l.Count + " in all";
        }

        static string PkdFoodStep(string what)
        {
            Lot home = PkdHome();
            if (what == "make")
            {
                if (home == null) return "no played family with a home; ready False";
                return "test guest on the home lot; ready " + PkdPut(PkdMake(CASAgeGenderFlags.YoungAdult, "Cook", home.GetCenterPosition()), home);
            }
            Sim cook = PkdSim(0);
            List<Recipe> dishes = Recipe.Recipes.FindAll(PkdFuture);
            if (cook == null || dishes.Count == 0 || GameUtils.IsFutureWorld() || cook.SkillManager.GetSkill<Cooking>(SkillNames.Cooking) != null)
                return "test guest " + (cook != null) + ", dishes of the synthesizer (Into the Future) " + dishes.Count + ", in the future " + GameUtils.IsFutureWorld() + ", no Cooking skill yet " + (cook != null && cook.SkillManager.GetSkill<Cooking>(SkillNames.Cooking) == null) + "; verdict: SETUP";
            // what EA's rule gives, worked out here
            int all = 0, easy = 0, allFuture = 0;
            foreach (Recipe r in Recipe.Recipes)
                if (r.CanMakeGroupServing)
                {
                    if (r.CookingSkillLevelRequired <= 10) { if (PkdFuture(r)) allFuture++; else all++; }
                    if (r.CookingSkillLevelRequired <= 1 && !PkdFuture(r)) easy++;
                }
            int f0, o0, f1, o1;
            string none = PkdCounts(Recipe.GetListOfKnownGroupMeals(cook, 10), out f0, out o0);
            Cooking skill = cook.SkillManager.AddElement(SkillNames.Cooking) as Cooking;
            if (skill != null && skill.SkillLevel < 1) skill.ForceSkillLevelUp(1);
            if (skill == null || skill.SkillLevel != 1) return "Cooking level 1 reached False; verdict: SETUP";
            List<Recipe> mine = Recipe.GetListOfKnownGroupMeals(cook, 10);
            string one = PkdCounts(mine, out f1, out o1);
            int made = 0, odd = 0;
            for (int i = 0; i < 40; i++)
            {
                IFoodContainer food = Recipe.CreateRandomFood(cook, mine, true);
                if (food == null) continue;
                made++;
                PreparedFood dish = food as PreparedFood;
                if (dish != null && dish.CookingProcess != null && PkdFuture(dish.CookingProcess.Recipe)) odd++;
                food.Destroy();
            }
            bool keeps = PkdMeals(dishes) == dishes, rest = o0 == all && o1 == easy && allFuture > 0 && made >= 30 && keeps;
            return "no Cooking: " + none + "; level 1: " + one + "; 30 dishes or more made from that list " + (made >= 30) + ", of the future " + (odd > 0 ? "some" : "none") + "; the other dishes all there " + (o0 == all && o1 == easy) + ", a list of these dishes only is left alone " + keeps
                + "; verdict: " + (!rest ? "WRONG" : f0 == allFuture && f1 > 0 && odd > 0 ? "BROKEN" : f0 == 0 && f1 == 0 && odd == 0 ? "FIXED" : "WRONG");
        }

        public static object PromSitterCheck(string what) { return PkdCheck("promsitter", what, kPkdProm, PkdPromStep); }
        public static object TripSnowCheck(string what) { return PkdCheck("tripsnow", what, kPkdTrip, PkdTripStep); }
        public static object GuestFutureFoodCheck(string what) { return PkdCheck("guestfuturefood", what, kPkdFood, PkdFoodStep); }
    }
}
