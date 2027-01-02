using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of PromTastes.cs (docs/12752). "make" makes test Sims, "force" runs the game's own draws many times and counts, "clean" takes everything away.
    // What is changed for the draws (the clock, a prom, the members of the played family, the trait and hunger of one Sim) is changed and put back within "force", which never waits.
    public static partial class Fixes
    {
        delegate string PttStep(string what);
        delegate bool PttRunCall();
        delegate bool PttFoodCall(List<object> food);
        delegate bool PttAskCall(float minLtr, out Sim callee, out SimDescription caller, int callType);  // EA's last argument is a private enum, as an int here

        static readonly List<SimDescription> sPttMade = new List<SimDescription>();
        static readonly List<Household> sPttFamilies = new List<Household>();
        static readonly List<ObjectGuid> sPttThings = new List<ObjectGuid>();
        static string sPttSaid = "", sPttKey = "";
        static bool sPttBusy;

        public static object GarlicPickCheck(string what) { return PttCheck("garlicpick", what, kPttGarlic, PttGarlicStep); }
        public static object PromFreeCheck(string what) { return PttCheck("promfree", what, kPttProm, PttPromStep); }
        public static object MoochFoodCheck(string what) { return PttCheck("moochfood", what, kPttMooch, PttMoochStep); }
        public static object ButlerTasteCheck(string what) { return PttCheck("butlertaste", what, kPttButler, PttButlerStep); }

        // make, force and clean run in a task of their own; ask the same step again until the answer is there.
        static object PttCheck(string sw, string what, int slot, PttStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPttBusy) return head + "running";
            if (what != "result" && sPttSaid.Length > 0 && sPttKey == key) return head + sPttSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return PttRun(head, key, what, slot, step);
            sPttBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { PttRun(head, key, what, slot, step); }
                finally { sPttBusy = false; }
            }));
            return head + "running";
        }

        static string PttRun(string head, string key, string what, int slot, PttStep step)
        {
            string r;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") r = "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") r = PttClean();
                else if (what != "make" && what != "force") r = "unknown step";
                else
                {
                    if (what == "make") PttClean();
                    else for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    r = step(what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "stopped: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (what != "result") { sPttSaid = r; sPttKey = key; }
            DiagLine(head + r);
            return head + r;
        }

        static string PttClean()
        {
            string bad = "";
            int n = 0;
            foreach (ObjectGuid id in sPttThings)
                try
                {
                    GameObject o = GameObject.GetObject(id) as GameObject;
                    if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            foreach (SimDescription d in sPttMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    d.Partner = null;
                    Relationship.RemoveSimDescriptionRelationships(d);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sPttThings.Clear();
            sPttMade.Clear();
            sPttFamilies.Clear();
            sPttSaid = ""; sPttKey = "";
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // A test Sim who does nothing by himself. family: 0 or 1.
        static Sim PttSim(string first, CASAgeGenderFlags age, CASAgeGenderFlags gender, int family, Lot lot)
        {
            while (sPttFamilies.Count <= family)
            {
                Household h = Household.Create();
                h.Name = "Pttaste";
                sPttFamilies.Add(h);
            }
            SimDescription d = Genetics.MakeSim(age, gender, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Pttaste";
            sPttFamilies[family].Add(d);
            sPttMade.Add(d);
            Sim s = d.Instantiate(lot.GetCenterPosition());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();
            return s;
        }

        static Sim PttGet(int i) { return i < sPttMade.Count ? sPttMade[i].CreatedSim : null; }

        // Ordinary community lots, the ones with few people first.
        static List<Lot> PttPlaces()
        {
            List<Lot> lots = new List<Lot>();
            List<int> ranks = new List<int>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.LotType == LotType.Tutorial || l.ResortManager != null || l == LotManager.ActiveLot || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot
                    || l.CommercialLotSubType == CommercialLotSubType.kEP1_HiddenTomb || UnchartedIslandMarker.IsUnchartedIsland(l)) continue;
                int n = 0, at = 0;
                foreach (Sim s in l.GetSims()) n++;
                while (at < ranks.Count && ranks[at] <= n) at++;
                lots.Insert(at, l);
                ranks.Insert(at, n);
            }
            return lots;
        }

        static bool PttBite(Sim s) { return s != null && s.SimDescription.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false) && s.SimDescription.IsVampire; }

        static void PttClock(float hour) { SimClock.TicksAdvanced += SimClock.ConvertToTicks(hour - SimClock.HoursPassedOfDay, TimeUnit.Hours); }

        static string PttSays(string sw, bool old, bool good) { return old ? "BROKEN" : !good ? "WRONG" : ShortcutOn(sw) ? "FIXED" : "NOBUG"; }

        // ---- garlicpick: 0 vampire, 1 ordinary Sim, 2 stands for the barista ----

        static BaristaBar PttBar()
        {
            object o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DB7Eul, 0x319E4F1Du, 0x88000000u));
            BaristaBar b = o as BaristaBar;
            if (b != null) sPttThings.Add(b.ObjectId);
            else if (o is GameObject) ((GameObject)o).Destroy();
            return b;
        }

        // How many of these orders at a public fire pit have garlic in their draw? The order has no fire pit: the game draws the food and then stops at once.
        static int PttRoasts(Sim s, int times, out int drawn)
        {
            int n = 0;
            drawn = 0;
            MethodInfo run = sPttPublic.GetMethod("Run", kInstAll);
            for (int k = 0; k < times; k++)
            {
                FirePit.Roast order = (FirePit.Roast)Activator.CreateInstance(sPttPublic, true);
                order.Actor = s;
                try { ((PttRunCall)Bind(typeof(PttRunCall), order, run))(); }
                catch (NullReferenceException) { }
                bool has = false;
                foreach (Ingredient i in (List<Ingredient>)sPttPicks.GetValue(order)) { drawn++; has |= i.Key == "Garlic"; i.Destroy(); }
                if (has) n++;
            }
            return n;
        }

        // The garlic a vampire picked for a fire pit at home is still there.
        static bool PttOwnFood(Sim s)
        {
            Ingredient garlic = Ingredient.Create(IngredientData.NameToDataMap["Garlic"]);
            FirePit.Roast order = (FirePit.Roast)Activator.CreateInstance(typeof(FirePit.Roast), true);
            order.Actor = s;
            List<object> food = new List<object>();
            food.Add(garlic);
            try { ((PttFoodCall)Bind(typeof(PttFoodCall), order, typeof(FirePit.Roast).GetMethod("RunInternal", kInstAll)))(food); }
            catch (NullReferenceException) { }
            bool kept = food.Count == 1 && food[0] == (object)garlic;
            garlic.Destroy();
            return kept;
        }

        static FieldInfo PttDrinkField(InteractionDefinition d) { return d.GetType().GetField("mDrink", kInstAll); }

        // How many of these orders at a coffee bar have the garlic drink? picked: the player chose it by name.
        static int PttDrinks(Type order, IGameObject target, Sim s, int times, bool picked, BaristaBar.DrinkInfo garlic)
        {
            int n = 0;
            for (int k = 0; k < times; k++)
            {
                InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(order.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), true);
                if (picked) PttDrinkField(d).SetValue(d, garlic);
                InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(picked ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.Autonomous), !picked, true);
                if (((BaristaBar.DrinkInfo)PttDrinkField(d).GetValue(i.InteractionDefinition)).mDrinkIngredientName == "Garlic") n++;
            }
            return n;
        }

        static string PttDrawn(InteractionInstance i) { return ((BaristaBar.DrinkInfo)PttDrinkField(i.InteractionDefinition).GetValue(i.InteractionDefinition)).mDrinkIngredientName; }

        // The order as the game gives it out, from the one definition all Sims share: the vampire's first, then others until one of them drew garlic. How often is it the vampire's drink now?
        // cases: how often the vampire had something else before and another Sim drew garlic after him.
        static int PttShared(InteractionDefinition shared, IGameObject target, Sim v, Sim other, ref int cases)
        {
            int n = 0;
            InteractionPriority low = new InteractionPriority(InteractionPriorityLevel.Autonomous);
            object was = PttDrinkField(shared).GetValue(shared);
            try
            {
                for (int k = 0; k < 20; k++)
                {
                    InteractionInstance his = shared.CreateInstance(target, v, low, true, true);
                    if (PttDrawn(his) == "Garlic") continue;
                    for (int j = 0; j < 100; j++)
                        if (PttDrawn(shared.CreateInstance(target, other, low, true, true)) == "Garlic") { cases++; if (PttDrawn(his) == "Garlic") n++; break; }
                }
            }
            finally { PttDrinkField(shared).SetValue(shared, was); }
            return n;
        }

        static string PttGarlicStep(string what)
        {
            if (what == "make")
            {
                if (sPttFoods == null || sPttPicks == null || sPttBuy == null) return "a member of the fire pit or the coffee bar is missing; verdict: SETUP";
                List<Lot> lots = PttPlaces();
                if (lots.Count == 0) return "no community lot; verdict: SETUP";
                bool bar = PttBar() != null;
                bool bitten = PttBite(PttSim("Piav", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, 0, lots[0]));
                Sim other = PttSim("Pimo", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, 0, lots[0]), third = PttSim("Pobb", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, 0, lots[0]);
                return "coffee bar " + bar + ", vampire " + bitten + ", two others " + (other != null && third != null) + "; ready " + (bar && bitten && other != null && third != null);
            }
            Sim v = PttGet(0), a = PttGet(1), b = PttGet(2);
            BaristaBar made = sPttThings.Count > 0 ? GameObject.GetObject(sPttThings[0]) as BaristaBar : null;
            if (v == null || a == null || b == null || made == null || !v.SimDescription.IsVampire) return "a test Sim or the coffee bar is gone; verdict: SETUP";
            bool listed = new List<string>((string[])sPttFoods.GetValue(null)).Contains("Garlic");
            int drawn, drawnOther, roasts = PttRoasts(v, 60, out drawn), roastsOther = PttRoasts(a, 60, out drawnOther);
            bool own = PttOwnFood(v);
            // the bar's own list, cut down to two energy drinks beside the hot ones, so that few draws tell
            made.CreateDrinkLists();
            BaristaBar.DrinkInfo garlic = new BaristaBar.DrinkInfo();
            foreach (BaristaBar.DrinkInfo d in made.CreateDrinkInfoList(a, true)) if (d.mDrinkIngredientName == "Garlic") garlic = d;
            FieldInfo energy = typeof(BaristaBar).GetField("mEnergyDrinkList", kInstAll);
            List<BaristaBar.DrinkList> few = new List<BaristaBar.DrinkList>();
            foreach (BaristaBar.DrinkList d in (List<BaristaBar.DrinkList>)energy.GetValue(made))
                if (d.mIngredient == "Garlic") few.Insert(0, d); else if (few.Count < 2) few.Add(d);
            if (few.Count > 2) few.RemoveRange(2, few.Count - 2);
            energy.SetValue(made, few);
            ((IList)typeof(BaristaBar).GetField("mOrganicDrinkList", kInstAll).GetValue(made)).Clear();
            ((IList)typeof(BaristaBar).GetField("mTeaDrinkList", kInstAll).GetValue(made)).Clear();
            int make, buy, serve, makeOther, pickedOne, took, casesMake = 0, casesServe = 0;
            BaristaBarTender role = (BaristaBarTender)FormatterServices.GetUninitializedObject(typeof(BaristaBarTender));
            typeof(Role).GetField("mRoleGivingObject", kInstAll).SetValue(role, made);
            Role was = b.SimDescription.AssignedRole;
            try
            {
                b.SimDescription.AssignedRole = role;
                make = PttDrinks(typeof(BaristaBar.MakeDrink), made, v, 80, false, garlic);
                buy = PttDrinks(sPttBuy, made, v, 80, false, garlic);
                serve = PttDrinks(typeof(BaristaBar.BuyDrinkFromBar), b, v, 80, false, garlic);
                makeOther = PttDrinks(typeof(BaristaBar.MakeDrink), made, a, 80, false, garlic);
                took = PttShared(BaristaBar.MakeDrink.Singleton, made, v, a, ref casesMake) + PttShared(BaristaBar.BuyDrinkFromBar.Singleton, b, v, a, ref casesServe);
                pickedOne = PttDrinks(typeof(BaristaBar.MakeDrink), made, v, 1, true, garlic);
            }
            finally { b.SimDescription.AssignedRole = was; }
            DiagLine("garlicpick draws: garlic in the list " + listed + "; 60 roasts: vampire " + roasts + " of " + drawn + " foods, other " + roastsOther + " of " + drawnOther + "; 80 drinks: make " + make + ", buy " + buy
                + ", at the barista " + serve + ", other makes " + makeOther + "; picked " + pickedOne + "; another Sim drew garlic after the vampire ordered: " + casesMake + " making, " + casesServe + " at the barista, then the vampire's too " + took);
            if (!listed || garlic.mDrinkIngredientName != "Garlic" || drawn < 60 || roastsOther == 0 || makeOther == 0 || casesMake == 0 || casesServe == 0)
                return "garlic for a fire pit " + listed + ", garlic drink " + (garlic.mDrinkIngredientName == "Garlic") + ", foods drawn " + drawn + ", garlic for another Sim: roast " + roastsOther + ", drink " + makeOther + ", drawn after the vampire ordered " + casesMake + " and " + casesServe + "; verdict: SETUP";
            bool kept = own && pickedOne == 1;
            return "garlic for a vampire: at a public fire pit " + (roasts > 0) + ", drink made " + (make > 0) + ", bought " + (buy > 0) + ", served by the barista " + (serve > 0) + ", taken over from the next Sim " + (took > 0) + "; for another Sim True; picked by name stays " + kept
                + "; verdict: " + PttSays("garlicpick", kept && roasts > 0 && make > 0 && buy > 0 && serve > 0 && took > 0, kept && roasts == 0 && make == 0 && buy == 0 && serve == 0 && took == 0);
        }

        // ---- promfree: 0 the girl who is called; callers 1 free, 2 in love with her though he fancies boys, 3 has a partner, 4 in love with another girl, 5 fancies boys only; 6 the partner of 3, 4's love ----

        static SimDescription PttAsk(PttAskCall ask, Sim wanted)
        {
            Sim callee;
            SimDescription caller;
            return ask(-25f, out callee, out caller, kPttAskToProm) && callee == wanted ? caller : null;
        }

        // The list of callers as it is while a caller for the prom is looked for.
        static ArrayList PttPromList(Sim girl)
        {
            bool before = sPttAsking;
            sPttAsking = true;
            try { return Phone.Call.GetAppropriateCallers(girl, -25f, false); }
            finally { sPttAsking = before; }
        }

        static void PttLove(SimDescription a, SimDescription b) { Relationship.Get(a, b, true).LTR.ForceChangeState(LongTermRelationshipTypes.RomanticInterest); }

        static bool PttLoves(int a, int b) { Relationship r = Relationship.Get(sPttMade[a], sPttMade[b], false); return r != null && r.AreRomantic(); }

        static string PttPromStep(string what)
        {
            FieldInfo male = typeof(SimDescription).GetField("mGenderPreferenceMale", kInstAll), female = typeof(SimDescription).GetField("mGenderPreferenceFemale", kInstAll);
            FieldInfo prom = typeof(PromSituation).GetField("sInstance", kStaticAll), dates = typeof(PromSituation).GetField("mDates", kInstAll);
            MethodInfo find = typeof(Phone).GetMethod("FindCallParticipants", kStaticAll);
            if (male == null || female == null || prom == null || dates == null || find == null || sPttCallType == null) return "a member of the prom or the phone is missing; verdict: SETUP";
            if (what == "make")
            {
                List<Lot> lots = PttPlaces();
                if (lots.Count < 2) return "no two community lots; verdict: SETUP";
                string[] names = { "Gila", "Fred", "Swen", "Tabo", "Cruz", "Otto", "Mona" };
                int born = 0;
                for (int i = 0; i < 7; i++)
                    if (PttSim(names[i], CASAgeGenderFlags.Teen, i == 0 || i == 6 ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, i == 0 ? 0 : 1, lots[i == 0 ? 0 : 1]) != null) born++;
                if (born < 7) return "teens made " + born + " of 7; verdict: SETUP";
                for (int i = 1; i < 6; i++) Relationship.Get(sPttMade[0], sPttMade[i], true).LTR.SetLiking(50f);
                PttLove(sPttMade[0], sPttMade[2]);
                sPttMade[3].SetPartner(sPttMade[6]);
                PttLove(sPttMade[4], sPttMade[6]);
                for (int i = 0; i < 7; i++) { bool boys = i == 0 || i == 2 || i == 5 || i == 6; male.SetValue(sPttMade[i], boys ? 100 : -100); female.SetValue(sPttMade[i], boys ? -100 : 100); }
                bool love = PttLoves(0, 2), pair = sPttMade[3].Partner == sPttMade[6], other = PttLoves(4, 6), odd = !sPttMade[2].CheckAutonomousGenderPreference(sPttMade[0]), fits = sPttMade[1].CheckAutonomousGenderPreference(sPttMade[0]), plain = !PttLoves(0, 1) && !PttLoves(0, 3) && !PttLoves(0, 4) && !PttLoves(0, 5);
                return "seven teens, in love with her " + love + " though his taste does not fit " + odd + ", the free one fits " + fits + ", a couple " + pair + ", in love with another " + other + ", the rest only friends " + plain + "; ready " + (love && odd && fits && pair && other && plain);
            }
            Household family = Sim.ActiveActor == null ? null : Sim.ActiveActor.Household;
            Sim girl = PttGet(0);
            if (family == null) return "no selected Sim; verdict: SETUP";
            for (int i = 0; i < 7; i++) if (PttGet(i) == null) return "a test teen is gone; verdict: SETUP";
            if (PttGet(1).LotCurrent == girl.LotCurrent) return "the callers are on her lot; verdict: SETUP";
            object old = prom.GetValue(null);
            long clock = SimClock.TicksAdvanced;
            List<SimDescription> people = family.SimDescriptions, all = family.AllSimDescriptions, peopleWere = new List<SimDescription>(people), allWere = new List<SimDescription>(all);
            int[] n = new int[7];
            bool[] asks = new bool[6];
            int list;
            try
            {
                PttClock(16f);
                object p = FormatterServices.GetUninitializedObject(typeof(PromSituation));
                dates.SetValue(p, Activator.CreateInstance(dates.FieldType));
                prom.SetValue(null, p);
                people.Clear(); all.Clear();  // for these draws the played family is this girl alone
                people.Add(sPttMade[0]); all.Add(sPttMade[0]);
                ArrayList can = Phone.Call.GetAppropriateCallers(girl, -25f, false);
                list = 0;
                for (int i = 1; i < 6; i++) if (can.Contains(sPttMade[i])) list++;
                can = PttPromList(girl);
                for (int i = 1; i < 6; i++) asks[i] = can.Contains(sPttMade[i]);
                PttAskCall ask = (PttAskCall)Bind(typeof(PttAskCall), null, find);
                for (int k = 0; k < 150; k++)
                {
                    SimDescription who = PttAsk(ask, girl);
                    n[who == null ? 0 : Math.Max(0, sPttMade.IndexOf(who))]++;
                }
            }
            finally
            {
                people.Clear(); all.Clear();
                people.AddRange(peopleWere); all.AddRange(allWere);
                prom.SetValue(null, old);
                SimClock.TicksAdvanced = clock;
            }
            DiagLine("promfree draws: on the list " + list + " of 5; 150 calls: nobody " + n[0] + ", free " + n[1] + ", in love with her " + n[2] + ", has a partner " + n[3] + ", in love with another " + n[4] + ", fancies boys " + n[5] + "; on the list for the prom: free " + asks[1] + ", in love with her " + asks[2] + ", has a partner " + asks[3] + ", in love with another " + asks[4] + ", fancies boys " + asks[5]);
            if (list < 5) return "friends who may call her " + list + " of 5; verdict: SETUP";
            bool right = n[1] > 0 && asks[1] && asks[2];  // her love by the list: simler90's core asks for his preference after it and never draws him
            return "asks her to the prom: one with a partner " + (n[3] > 0) + ", one in love with another " + (n[4] > 0) + ", the free one " + (n[1] > 0) + ", her own love of another taste may " + asks[2] + "; for other calls all five are on the list True"
                + "; verdict: " + PttSays("promfree", right && n[3] > 0 && n[4] > 0, right && n[3] == 0 && n[4] == 0 && n[5] == 0 && !asks[3] && !asks[4] && !asks[5]);
        }

        // ---- moochfood: 0 grown Sim, 1 teen, 2 vampire ----

        // n: 0 nothing, 1 plasma, 2 brain freeze, 3 for adults only, 4 the rest
        static int[] PttSnacks(Sim s, int times)
        {
            int[] n = new int[5];
            for (int k = 0; k < times; k++)
            {
                IFoodContainer f = Recipe.CreateRandomSnackAndPutInInventory(s);
                IEdible e = f as IEdible;
                Recipe r = e == null ? null : e.Recipe;
                n[r == null ? 0 : r.Key == "VampireJuice" || r.Key == "VampireJuiceEP7" ? 1 : r.Key == "BrainFreeze" ? 2 : r.AdultOnly ? 3 : 4]++;
                if (f == null || !s.Inventory.Contains(f)) continue;  // the game destroys it at once for a Sim nobody plays
                s.Inventory.RemoveByForce(f);
                f.Destroy();
            }
            return n;
        }

        static string PttCount(int[] n) { return n[0] + "/" + n[1] + "/" + n[2] + "/" + n[3] + "/" + n[4]; }

        static string PttMoochStep(string what)
        {
            if (what == "make")
            {
                List<Lot> lots = PttPlaces();
                if (lots.Count == 0) return "no community lot; verdict: SETUP";
                Sim a = PttSim("Mara", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, 0, lots[0]), t = PttSim("Tess", CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, 0, lots[0]);
                bool bitten = PttBite(PttSim("Vera", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, 0, lots[0]));
                return "grown Sim " + (a != null) + ", teen " + (t != null) + ", vampire " + bitten + "; ready " + (a != null && t != null && bitten);
            }
            Sim grown = PttGet(0), teen = PttGet(1), vampire = PttGet(2);
            if (grown == null || teen == null || vampire == null || !vampire.SimDescription.IsVampire) return "a test Sim is gone; verdict: SETUP";
            int plasma = 0, brains = 0, adult = 0;
            foreach (Recipe r in Recipe.Snacks) { if (r.Key == "VampireJuice" || r.Key == "VampireJuiceEP7") plasma++; else if (r.Key == "BrainFreeze") brains++; else if (r.AdultOnly) adult++; }
            if (plasma == 0) return "no plasma among the snacks, is Late Night or Supernatural installed? verdict: SETUP";
            int[] g = PttSnacks(grown, 100), y = PttSnacks(teen, 100), v = PttSnacks(vampire, 100), b;
            Pregnancy was = grown.SimDescription.Pregnancy;
            try
            {
                grown.SimDescription.Pregnancy = (Pregnancy)FormatterServices.GetUninitializedObject(typeof(Pregnancy));
                b = PttSnacks(grown, 100);
            }
            finally { grown.SimDescription.Pregnancy = was; }
            DiagLine("moochfood draws (none/plasma/brain freeze/adults only/rest): in the list " + plasma + "/" + brains + "/" + adult + "; grown " + PttCount(g) + ", teen " + PttCount(y) + ", pregnant " + PttCount(b) + ", vampire " + PttCount(v));
            if (g[0] + y[0] + b[0] + v[0] > 0) return "draws without a readable snack " + (g[0] + y[0] + b[0] + v[0]) + "; verdict: SETUP";
            bool bg = g[1] + g[2] > 0, by = y[1] + y[2] + y[3] > 0, bb = b[1] + b[2] + b[3] > 0, blood = v[1] > 0;
            return "gets something she cannot eat: a grown Sim " + bg + ", a teen " + by + ", a pregnant Sim " + bb + "; a vampire still gets plasma " + blood
                + "; verdict: " + PttSays("moochfood", blood && bg && by && bb, blood && !bg && !by && !bb && v[2] == 0);
        }

        // ---- butlertaste: 0 the cook ----

        // n: 0 nothing, 1 without meat, 2 with meat
        static int[] PttMeals(Fridge f, Sim cook, Recipe.MealQuantity q, int times)
        {
            int[] n = new int[3];
            for (int k = 0; k < times; k++)
            {
                InteractionInstance i = f.CreatePrepareFoodInteraction(cook, cook, null, true, q, q == Recipe.MealQuantity.Group ? Recipe.MealDestination.SurfaceAndCallToMeal : Recipe.MealDestination.SurfaceOnly);
                Fridge_Have.Definition d = i == null ? null : i.InteractionDefinition as Fridge_Have.Definition;
                n[d == null || d.ChosenRecipe == null ? 0 : PttNoMeat(d.ChosenRecipe, cook) ? 1 : 2]++;
            }
            return n;
        }

        // A lot with a family member at home and a fridge: the played home first.
        static Fridge PttKitchen(out Sim eater)
        {
            eater = null;
            List<Lot> lots = new List<Lot>();
            if (Sim.ActiveActor != null && Sim.ActiveActor.LotHome != null) lots.Add(Sim.ActiveActor.LotHome);
            foreach (Lot l in LotManager.AllLots) if (l.IsResidentialLot && l.Household != null && !lots.Contains(l)) lots.Add(l);
            foreach (Lot l in lots)
            {
                Fridge[] all = l.GetObjects<Fridge>();
                if (all.Length == 0 || l.Household == null || !Food.LotHasUsableCounter(l) || !Food.LotHasUsableStove(l)) continue;
                foreach (Sim s in l.Household.Sims)
                    if (s.LotCurrent == l && !s.SimDescription.ToddlerOrBelow && !s.SimDescription.IsVampire && s.Motives.GetMotive(CommodityKind.Hunger) != null) { eater = s; return all[0]; }
            }
            return null;
        }

        static string PttButlerStep(string what)
        {
            Sim eater;
            Fridge fridge = PttKitchen(out eater);
            if (fridge == null) return "no home with a fridge, a counter, a stove and somebody in; verdict: SETUP";
            Lot lot = fridge.LotCurrent;
            if (what == "make")
            {
                Sim made = PttSim("Bert", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, 0, lot);
                if (made == null) return "no test Sim; verdict: SETUP";
                Cooking skill = made.SkillManager.AddElement(SkillNames.Cooking) as Cooking;
                if (skill == null) return "no cooking skill; verdict: SETUP";
                skill.ForceSkillLevelUp(10);
                foreach (Recipe r in Recipe.Recipes) if (r.Learnable && !r.IsPetFood && !skill.KnownRecipes.Contains(r.Key)) skill.KnownRecipes.Add(r.Key);
                return "a cook of level " + skill.SkillLevel + " with " + skill.KnownRecipes.Count + " recipes; ready " + (skill.SkillLevel >= 1);
            }
            Sim cook = PttGet(0);
            if (cook == null) return "the cook is gone; verdict: SETUP";
            if (cook.LotCurrent != lot) cook.SetPosition(fridge.Position);
            if (cook.LotCurrent != lot) return "the cook is not on the lot of the fridge; verdict: SETUP";
            FieldInfo values = typeof(TraitManager).GetField("mValues", kInstAll);
            Dictionary<ulong, Trait> traits = values == null ? null : values.GetValue(eater.TraitManager) as Dictionary<ulong, Trait>;
            if (traits == null) return "the list of traits is not readable; verdict: SETUP";
            Service butler = Butler.Instance, sitter = Babysitter.Instance;
            if (butler == null) butler = sitter;
            if (sitter == null) sitter = butler;
            if (butler == null) return "neither butler nor babysitter service; verdict: SETUP";
            Motive hunger = eater.Motives.GetMotive(CommodityKind.Hunger);
            float fed = hunger.Value;
            long clock = SimClock.TicksAdvanced;
            bool had = traits.ContainsKey((ulong)TraitNames.Vegetarian), hungry, real;
            int green, dishes;
            int[] group, single, full, alone;
            try
            {
                PttClock(18.5f);
                if (!had) traits[(ulong)TraitNames.Vegetarian] = TraitManager.GetTraitFromDictionary(TraitNames.Vegetarian);
                hunger.Value = 90f;
                real = PttEater(lot, cook) != null;  // somebody else here is a hungry vegetarian
                green = PttGreens(lot, cook, Recipe.MealQuantity.Single).Count;
                dishes = Food.GetAvailableRecipes(lot, cook, true, false, true, Recipe.MealQuantity.Single, Food.LotHasUsableCounter(lot), Food.LotHasUsableStove(lot), Food.LotHasUsableMicrowave(lot), Food.LotHasUsableGrill(lot), true).Count;
                cook.SimDescription.Service = sitter;
                full = PttMeals(fridge, cook, Recipe.MealQuantity.Single, 30);
                for (float v = -10f; v >= -100f && !eater.Motives.IsHungry(); v -= 5f) hunger.Value = v;
                hungry = eater.Motives.IsHungry() && eater.HasTrait(TraitNames.Vegetarian);
                single = PttMeals(fridge, cook, Recipe.MealQuantity.Single, 30);
                cook.SimDescription.Service = butler;
                group = PttMeals(fridge, cook, Recipe.MealQuantity.Group, 30);
                cook.SimDescription.Service = null;
                alone = PttMeals(fridge, cook, Recipe.MealQuantity.Single, 30);
            }
            finally
            {
                cook.SimDescription.Service = null;
                hunger.Value = fed;
                if (!had) traits.Remove((ulong)TraitNames.Vegetarian);
                SimClock.TicksAdvanced = clock;
            }
            DiagLine("butlertaste draws (none/without/with meat): " + dishes + " dishes, " + green + " without meat; not hungry " + full[0] + "/" + full[1] + "/" + full[2] + ", babysitter " + single[0] + "/" + single[1] + "/" + single[2]
                + ", butler for all " + group[0] + "/" + group[1] + "/" + group[2] + ", another cook " + alone[0] + "/" + alone[1] + "/" + alone[2] + "; butler service " + (Butler.Instance != null) + ", at home " + (Sim.ActiveActor != null && lot == Sim.ActiveActor.LotHome));
            if (real || !hungry || green == 0 || dishes <= green || single[0] + group[0] > 0)
                return "another hungry vegetarian here " + real + ", test vegetarian hungry " + hungry + ", dishes " + dishes + ", without meat " + green + ", no dish chosen " + (single[0] + group[0]) + "; verdict: SETUP";
            bool rest = full[2] > 0 && alone[2] > 0;
            return "meat while a vegetarian is hungry: from the babysitter " + (single[2] > 0) + ", from the butler for all " + (group[2] > 0) + "; as before when nobody is hungry and for another cook " + rest
                + "; verdict: " + PttSays("butlertaste", rest && single[2] > 0 && group[2] > 0, rest && single[2] == 0 && group[2] == 0);
        }
    }
}
