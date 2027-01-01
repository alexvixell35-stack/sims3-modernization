using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness checks of ParentsAway.cs (docs/12715). Real: EA's vacation, taxi pick-up, return, work call, party, roommate list and list of future families. Forced: the Sims (made
    // here), the taxi has no time to come (its own "too late" path takes the adults away), the yes to the offer and the hour of the work call. Test game only, never saved.
    public static partial class Fixes
    {
        delegate void PawVoid();
        delegate string PawStep(string what, Household home);

        static readonly List<SimDescription> sPawMade = new List<SimDescription>();
        static readonly List<Household> sPawHomes = new List<Household>();
        static SimDescription sPawOne, sPawTwo;
        static ParentsLeavingTownSituation sPawTrip;
        static GameObject sPawThing;
        static string sPawText = "";
        static int sPawRoomMax = -1;

        static SimDescription PawMake(CASAgeGenderFlags age, string first, Household h)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Away";
            h.Add(d);
            sPawMade.Add(d);
            d.Instantiate(Household.ActiveHousehold.LotHome);
            return d;
        }

        // Really leaves this family, for the town's own.
        static void PawToTown(Household h, SimDescription d)
        {
            h.Remove(d);
            Household.NpcHousehold.Add(d);
        }

        static Household PawHome()
        {
            Household h = Household.Create();
            h.Name = "Away";
            sPawHomes.Add(h);
            return h;
        }

        static string PawClean()
        {
            string bad = "";
            if (sPawTrip != null && !sPawTrip.SituationExited) try { sPawTrip.Exit(); } catch (Exception e) { bad += " trip " + e.GetType().Name; }
            if (sPawRoomMax >= 0 && Household.RoommateManager != null)
            {
                foreach (SimDescription d in sPawMade)
                    if (Household.RoommateManager.IsNPCRoommate(d)) ((List<ulong>)typeof(RoommateManager).GetField("mRoommates", kInstAll).GetValue(Household.RoommateManager)).Remove(d.SimDescriptionId);
                Household.RoommateManager.SetMaxRoommateNumber(sPawRoomMax);
            }
            foreach (SimDescription d in sPawMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null && s.IsActiveSim) foreach (Sim o in Household.ActiveHousehold.Sims) if (!sPawMade.Contains(o.SimDescription)) { PlumbBob.SelectActor(o); break; }
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPawMade.Count;
            sPawMade.Clear(); sPawHomes.Clear();
            sPawOne = null; sPawTwo = null; sPawTrip = null; sPawThing = null; sPawText = ""; sPawRoomMax = -1;
            return "cleaned " + n + (bad.Length == 0 ? "" : ", failed:" + bad);
        }

        static object PawCheck(string sw, string what, int slot, PawStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Household home = Household.ActiveHousehold;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += PawClean();
                else if (home == null || home.LotHome == null) line += "no played family with a home; verdict: SETUP";
                else if (GameUtils.IsOnVacation() || GameUtils.IsFutureWorld()) line += "not the home town; verdict: SETUP";
                else
                {
                    if (what == "make" || what == "force") { PawClean(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }
                    line += step(what, home);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        // ---- heirsstay: make, look. One Sim loses only the body (as at boarding school), the other leaves the family. ----

        static string PawHeirsStep(string what, Household home)
        {
            FutureDescendantService f = FutureDescendantService.GetInstance();
            if (!GameUtils.IsInstalled(ProductVersion.EP11) || f == null) return "no Into the Future or no descendant service; verdict: SETUP";
            if (what == "make")
            {
                sPawOne = PawMake(CASAgeGenderFlags.Child, "Body", home);
                sPawTwo = PawMake(CASAgeGenderFlags.YoungAdult, "Leaves", home);
                f.BuildDescendantHouseholdSpecs();  // as the trip to the future and the almanac do
                int a = PawFamilies(sPawOne), b = PawFamilies(sPawTwo);
                bool ready = a == 1 && b == 1 && sPawOne.CreatedSim != null && sPawTwo.CreatedSim != null;
                if (!ready) return "future families: of the child " + a + ", of the one who leaves " + b + ", bodies " + (sPawOne.CreatedSim != null) + " " + (sPawTwo.CreatedSim != null) + "; ready False; verdict: SETUP";
                PawToTown(home, sPawTwo);
                sPawOne.CreatedSim.Destroy();
                return "future families before: of the child 1, of the one who leaves 1; ready True";
            }
            if (sPawOne == null || sPawTwo == null) return "run make first; verdict: SETUP";
            bool gone = sPawOne.CreatedSim == null && home.Contains(sPawOne), left = !home.Contains(sPawTwo);
            int one = PawFamilies(sPawOne), two = PawFamilies(sPawTwo);
            return "the child has no body but is in the family " + gone + ": future families " + one + "; the other has left the family " + left + ": future families " + two
                + "; verdict: " + (!gone || !left ? "SETUP" : two != 0 ? "WRONG" : one == 0 ? "BROKEN" : one == 1 ? "FIXED" : "WRONG");
        }

        public static object HeirsStayCheck(string what) { return PawCheck("heirsstay", what, kPawHeirs, PawHeirsStep); }

        // ---- firevacation: make, start, work, back; then again, start, busy (the new phone is in use) and again, start, empty (nothing was in the pockets) ----

        static int PawPhones(Sim s) { return s == null ? -1 : (int)s.Inventory.AmountIn<IPhoneCell>(); }

        static IPhoneCell PawStoredPhone(ulong id)
        {
            foreach (InventoryItem i in PawStored(id)) if (i.Object is IPhoneCell) return (IPhoneCell)i.Object;
            return null;
        }

        // The parent is in town for another reason, by hand, and the vacation ends by EA's call.
        static string PawFireInTown(string what, Household home)
        {
            ulong id = sPawOne.SimDescriptionId;
            bool gone = sPawOne.CreatedSim == null, phone = PawStoredPhone(id) != null;
            if (gone) sPawOne.Instantiate(home.LotHome);
            Sim s = sPawOne.CreatedSim;
            IPhoneCell held = s == null ? null : s.Inventory.Find<IPhoneCell>();
            if (!gone || !phone || held == null) return "had no body " + gone + ", phone stored " + phone + ", new body with a phone " + (held != null) + "; verdict: SETUP";
            ParentsLeavingTownSituation trip = sPawTrip;
            if (what == "empty")
            {
                foreach (InventoryItem i in PawStored(id)) i.Object.Destroy();
                ParentsLeavingTownSituation.sAdultsInventories[id] = null;  // as the taxi leaves it for empty pockets
                bool none = PawStored(id).Count == 0;
                trip.BringParentsBack();
                return "in town already and nothing stored " + none + ": vacation over " + trip.SituationExited + "; verdict: " + (!none ? "SETUP" : trip.SituationExited ? "FIXED" : "BROKEN");
            }
            held.AddToUseList(s);  // as a call does
            bool busy = held.InUse, back, still;
            int phones;
            try
            {
                trip.BringParentsBack();
                back = s.Inventory.Contains(sPawThing);
                still = s.Inventory.Contains(held);
                phones = PawPhones(s);
            }
            finally { held.RemoveFromUseList(s); }
            return "the new phone is in use " + busy + ": still there " + still + ", phones " + phones + ", apple back " + back + ", vacation over " + trip.SituationExited
                + "; verdict: " + (!busy ? "SETUP" : !still || phones != 1 ? "WRONG" : back && trip.SituationExited ? "FIXED" : back ? "WRONG" : "BROKEN");
        }

        static string PawFireStep(string what, Household home)
        {
            if (what == "again") PawClean();
            if (what == "make" || what == "again")
            {
                if (VacTrip() != null || ParentsLeavingTownSituation.sAdultsInventories != null) return "a vacation is running already; verdict: SETUP";
                sPawOne = PawMake(CASAgeGenderFlags.Adult, "Parent", home);
                sPawTwo = PawMake(CASAgeGenderFlags.Teen, "Teen", home);
                sPawThing = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
                bool has = sPawOne.CreatedSim != null && sPawOne.CreatedSim.Inventory.TryToAdd(sPawThing);
                bool teen = sPawTwo.CreatedSim != null;
                return "apple in the pocket " + has + ", teen there " + teen + "; " + (has && teen ? "ready True" : "ready False; verdict: SETUP");
            }
            if (sPawOne == null || sPawTwo == null) return "run make first; verdict: SETUP";
            if (what == "start")
            {
                sPawTrip = ParentsLeavingTownSituation.Create(new List<Sim>(new Sim[] { sPawOne.CreatedSim }), new List<Sim>(new Sim[] { sPawTwo.CreatedSim }), home.LotHome); // the dialog's yes
                FreeVacationPickupSituation taxi = sPawOne.CreatedSim.GetSituationOfType<FreeVacationPickupSituation>();
                bool car = taxi != null && taxi.Car != null;
                if (car) taxi.Exit();  // OnMaxPickupTimeCallback: the hour for the pick-up is over, the adults are gone
                bool away = sPawTrip.AreParentsOutOfTown();
                return "taxi ordered " + car + ", on vacation " + away + "; " + (car && away ? "ready True" : "ready False; verdict: SETUP");
            }
            ulong id = sPawOne.SimDescriptionId;
            if (sPawTrip == null || sPawTrip.SituationExited || !sPawTrip.AreParentsOutOfTown()) return "no vacation is running; verdict: SETUP";
            if (what == "work")
            {
                bool stored = PawStored(id).Count > 0, gone = sPawOne.CreatedSim == null;
                if (!stored || !gone) return "pockets stored " + stored + ", no body " + gone + "; ready False; verdict: SETUP";
                ActiveFireFighter job = (ActiveFireFighter)FormatterServices.GetUninitializedObject(typeof(ActiveFireFighter));  // a stand-in job: no fire station needed
                job.OwnerDescription = sPawOne;
                string err = "";
                try { ((PawVoid)Bind(typeof(PawVoid), job, typeof(ActiveFireFighter).GetMethod("RegularWorkDayGoToWorkHandle", kInstAll)))(); } // bind-ok
                catch (ResetException) { throw; }
                catch (Exception e) { err = e.GetType().Name; }  // the stand-in has no work clothes; the body is made before that
                sPawText = (sPawOne.CreatedSim != null).ToString();
                return "pockets stored True, no body True; the work call put the parent in town " + sPawText + (err.Length > 0 ? " (then " + err + ")" : "") + "; ready True";
            }
            if (what == "busy" || what == "empty") return PawFireInTown(what, home);
            if (sPawText.Length == 0) return "run work first; verdict: SETUP";
            bool made = sPawText == "True";
            if (sPawOne.CreatedSim == null) sPawOne.Instantiate(home.LotHome);  // something else put the parent in town: the second half of the fix
            Sim s = sPawOne.CreatedSim;
            if (s == null) return "no body could be made; verdict: SETUP";
            bool empty = !s.Inventory.Contains(sPawThing);
            IPhoneCell kept = PawStoredPhone(id);
            if (kept != null) s.GivePhoneOfType(kept.GetType() == typeof(PhoneCell) ? PhoneType.SmartPhone : PhoneType.CellPhone);
            IPhoneCell fresh = s.Inventory.Find<IPhoneCell>();
            bool other = kept != null && fresh != null && kept.GetType() != fresh.GetType();
            ParentsLeavingTownSituation trip = sPawTrip;
            trip.BringParentsBack();
            bool back = s.Inventory.Contains(sPawThing), over = trip.SituationExited, lost = ParentsLeavingTownSituation.sAdultsInventories == null;
            int apples = (int)s.Inventory.AmountIn<Ingredient>(), phones = PawPhones(s);
            bool once = phones == 1 && apples == (back ? 1 : 0);
            return "the work call put the parent in town " + made + "; in town already when the vacation ends, pocket empty " + empty + ", phone of another kind " + other + "; then apple back " + back + ", phones " + phones + ", nothing twice " + once + ", vacation over " + over
                + "; verdict: " + (!empty || !other || !lost ? "SETUP" : made && !back ? "BROKEN" : !made && back && once && over ? "FIXED" : "WRONG");
        }

        public static object FireVacationCheck(string what) { return PawCheck("firevacation", what, kPawFire, PawFireStep); }

        // ---- roommatevacation: force, look ----

        static string PawRoomStep(string what, Household home)
        {
            RoommateManager m = Household.RoommateManager;
            if (m == null) return "no roommate manager; verdict: SETUP";
            if (what == "force")
            {
                List<ulong> ids = (List<ulong>)typeof(RoommateManager).GetField("mRoommates", kInstAll).GetValue(m);
                sPawRoomMax = m.MaxNumRoommates;
                m.SetMaxRoommateNumber(ids.Count + 1);
                Household h = PawHome();
                SimDescription parent = PawMake(CASAgeGenderFlags.Adult, "Parent", h);
                PawMake(CASAgeGenderFlags.Teen, "Teen", h);
                sPawOne = PawMake(CASAgeGenderFlags.YoungAdult, "Roommate", h);
                bool before = ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h);
                bool roommate = m.AddRoommate(sPawOne, h) && m.IsNPCRoommate(sPawOne) && sPawOne.IsNeverSelectable;
                List<Sim> teens = null, adults = null;
                bool both = ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h) && ParentsLeavingTownSituation.TryGetAdultsAndTeens(h, out teens, out adults);
                if (!both) adults = null;
                bool takesParent = adults != null && adults.Contains(parent.CreatedSim), takes = adults != null && adults.Contains(sPawOne.CreatedSim);
                PawToTown(h, parent);
                bool alone = ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h);
                sPawText = "offer with a parent " + takesParent + ", roommate taken along " + takes + ", offer with only a roommate " + alone;
                if (takes) sPawOne.CreatedSim.Destroy();  // what the taxi does with everybody on the list
                return "offer before the roommate moved in " + before + ", is a roommate " + roommate + "; " + (before && roommate && takesParent ? "ready True" : "ready False, " + sPawText + "; verdict: SETUP");
            }
            if (sPawOne == null || sPawText.Length == 0) return "run force first; verdict: SETUP";
            bool still = m.IsNPCRoommate(sPawOne) && sPawOne.IsNeverSelectable;
            string t = sPawText + ", still a roommate afterwards " + still;
            return t + "; verdict: " + (t == PawRoomLine(true) ? "BROKEN" : t == PawRoomLine(false) ? "FIXED" : "WRONG");
        }

        static string PawRoomLine(bool ea)
        {
            return "offer with a parent True, roommate taken along " + ea + ", offer with only a roommate " + ea + ", still a roommate afterwards " + !ea;
        }

        public static object RoommateVacationCheck(string what) { return PawCheck("roommatevacation", what, kPawRoom, PawRoomStep); }

        // ---- partyvacation: force, all in one step ----

        static string PawPartyStep(string what, Household home)
        {
            Household h = PawHome();
            Sim parent = PawMake(CASAgeGenderFlags.Adult, "Parent", h).CreatedSim, teen = PawMake(CASAgeGenderFlags.Teen, "Teen", h).CreatedSim;
            bool before = ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h);
            HouseParty p = new HouseParty(home.LotHome, parent, new List<SimDescription>(), OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 24f), false);
            bool planned = PawHosts(parent);
            bool during = ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h);
            p.Exit();
            bool after = ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h);
            HouseParty young = new HouseParty(home.LotHome, teen, new List<SimDescription>(), OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 24f), false);
            bool teenHost = PawHosts(teen) && ParentsLeavingTownSituation.HouseholdContainsValidTeenAndAdults(h);
            young.Exit();
            return "offer without a party " + before + "; parent has planned one " + planned + ": offer " + during + "; party over: offer " + after + "; a teen has planned one: offer " + teenHost
                + "; verdict: " + (!before || !planned ? "SETUP" : !after || !teenHost ? "WRONG" : during ? "BROKEN" : "FIXED");
        }

        public static object PartyVacationCheck(string what) { return PawCheck("partyvacation", what, kPawParty, PawPartyStep); }
    }
}
