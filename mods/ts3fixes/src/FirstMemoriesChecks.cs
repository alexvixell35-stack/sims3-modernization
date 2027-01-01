using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of FirstMemories.cs (docs/12704). Real: EA's own callers for the kiss, the WooHoo, the news of a pregnancy and a learned recipe; for a trip, a birth
    // and a jump the event EA sends, handed to LifeEventManager.SendLifeEvent. Forced: test Sims and pets, a list of recipes filled up, the world read as China for
    // the trip, the age of a page, and for the family's foal the mare's household (a field, for the length of the two events). The pages are counted in the Sim's own
    // book; those of the family about the test pets are taken out again in the same step.
    public static partial class Fixes
    {
        delegate string FmForce(Sim me);
        delegate void FmPair(Sim actor, Sim target);
        static readonly List<Sim> sFmSims = new List<Sim>();
        static readonly List<Sim> sFmFirst = new List<Sim>();

        static Sim FmPerson(Sim near, CASAgeGenderFlags gender)
        {
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, gender);
            Sim s = d == null ? null : PizzaDelivery.Instance.CreateNpcSim(d, near.Position);
            if (s != null) sFmSims.Add(s);
            return s;
        }

        static Sim FmPet(Sim near, CASAgeGenderFlags gender, CASAgeGenderFlags species)
        {
            Household home = Household.PetHousehold ?? Household.NpcHousehold;
            SimDescription d = home == null ? null : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, gender, species);
            if (d == null) return null;
            home.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s != null)
            {
                sFmSims.Add(s);
                Relationship r = Relationship.Get(near, s, true);  // a neighbour's pet counts when it is known
                if (r != null) r.MakeAcquaintances();
            }
            return s;
        }

        static IList FmBook(Sim s, uint id)
        {
            IDictionary all = (IDictionary)sFmPages.GetValue(s.SimDescription.LifeEventManager);
            return all.Contains(id) ? (IList)all[id] : null;
        }

        static int FmPages(Sim s, uint id) { IList l = FmBook(s, id); return l == null ? 0 : l.Count; }

        static int FmSeen(Sim s, uint id)
        {
            int n = 0;
            IList l = FmBook(s, id);
            if (l != null) foreach (object p in l) if ((bool)sFmVisible.GetValue(p)) n++;
            return n;
        }

        static object FmStatic(string name) { return typeof(LifeEventManager).GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null); }

        // the grown, human family Sim the pages about pets are counted for
        static Sim FmOwner(Sim me)
        {
            if (me.IsHuman && me.SimDescription.TeenOrAbove) return me;
            foreach (Sim s in me.Household.Sims) if (s.IsHuman && s.SimDescription.TeenOrAbove) return s;
            return null;
        }

        static object FmCheck(string sw, string what, int slot, FmForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += FmClean();
                else if (what == "look" && sw == "firstmemories") line += FmLook();
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else if (me == null || me.Household == null || me.Household != Household.ActiveHousehold) line += "no selected Sim of a played family; verdict: SETUP";
                else if (PizzaDelivery.Instance == null) line += "no pizza service to make test Sims; verdict: SETUP";
                else if (!(bool)FmStatic("sIsLifeEventManagerEnabled")) line += "memories are switched off in the options; verdict: SETUP";
                else if (EpSwapCount(typeof(FmHook)) < 1 || sw == "firstmemories" && EpSwapCount(typeof(FmQueueHook)) < 1) line += "a hook is not in; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string FmClean()
        {
            int n = 0, bad = 0;
            foreach (Sim s in sFmSims)
                try
                {
                    SimDescription d = s.SimDescription;
                    if (d != null) d.Pregnancy = null;
                    if (!s.HasBeenDestroyed) s.Destroy();
                    if (d != null && d.IsValidDescription) d.Dispose();
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sFmSims.Clear();
            sFmFirst.Clear();
            return "taken away " + n + ", failed " + bad;
        }

        // ---- firstmemories -------------------------------------------------------------------------------------------
        // A cook who lacks the last two recipes of those the game asks for (EA's 28, or every one of this install with menumaven on), or none of them.
        // last: these two, and one more that is asked for by nobody yet.
        static Cooking FmCook(Sim s, bool knowsAll, List<Recipe> last)
        {
            s.SkillManager.AddAutomaticSkill(SkillNames.Cooking);
            Cooking k = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            if (k == null) return null;
            if (k.KnownRecipes == null) k.KnownRecipes = new List<string>();
            k.KnownRecipes.Clear();
            List<Recipe> learned = new List<Recipe>();
            last.Clear();
            foreach (Recipe r in Recipe.Recipes)
            {
                if (r == null || r.Key == null || k.KnownRecipes.Contains(r.Key)) continue;
                if (k.IsMenuMaven()) { last.Add(r); break; }
                k.KnownRecipes.Add(r.Key);
                learned.Add(r);
            }
            if (!k.IsMenuMaven() || learned.Count < 3 || last.Count != 1) return null;
            last.Insert(0, learned[learned.Count - 1]);
            last.Insert(0, learned[learned.Count - 2]);
            if (!knowsAll) for (int i = 0; i < 2; i++) k.KnownRecipes.Remove(last[i].Key);
            return k;
        }

        static void FmTripEnd(Sim s, int days)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = WorldName.China;  // EA sends it while still there
            try { LifeEventManager.SendLifeEvent(new Sims3.Gameplay.Visa.TravelUtil.TravelEvent(EventTypeId.kReturnedFromVacation, s, null, WorldName.China, days)); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
        }

        static void FmAge(Sim s, uint id, float hours)
        {
            IList l = FmBook(s, id);
            if (l != null) foreach (object p in l) sFmStamp.SetValue(p, SimClock.Add((DateAndTime)sFmStamp.GetValue(p), TimeUnit.Hours, -hours));
        }

        static string FmFirstForce(Sim me)
        {
            Sim a = FmPerson(me, CASAgeGenderFlags.Male), b = FmPerson(me, CASAgeGenderFlags.Female), other = FmPerson(me, CASAgeGenderFlags.Male), had = FmPerson(me, CASAgeGenderFlags.Male);
            if (a == null || b == null || other == null || had == null) return "no test Sims; verdict: SETUP";
            if (a.SimDescription.HadFirstWooHoo || b.SimDescription.HadFirstWooHoo || a.SimDescription.HadFirstKiss || b.SimDescription.HadFirstKiss) return "a test Sim has a past already; verdict: SETUP";
            MethodInfo after = typeof(SocialCallback).GetMethod("RunPostWhoohooInternal", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (after == null) return "SocialCallback.RunPostWhoohooInternal not found; verdict: SETUP";
            FmPair woohoo = (FmPair)Bind(typeof(FmPair), null, after);

            a.SimDescription.SetFirstKiss(b.SimDescription);
            b.SimDescription.SetFirstKiss(a.SimDescription);
            int kiss = FmPages(a, 1593921900) + FmPages(b, 1593921900);
            had.SimDescription.SetFirstWooHoo();
            woohoo(a, b);
            int w1 = FmPages(a, kFmWooHoo), w2 = FmPages(b, kFmWooHoo);
            woohoo(a, b);
            woohoo(had, b);
            int again = FmPages(a, kFmWooHoo) + FmPages(b, kFmWooHoo), before = FmPages(had, kFmWooHoo);

            b.SimDescription.Pregnancy = new Pregnancy(b, a.SimDescription);
            int his, not;
            try
            {
                Relationship.Get(a, b, true).InformationAbout(b).IsPregnancyKnown = true;
                Relationship.Get(other, b, true).InformationAbout(b).IsPregnancyKnown = true;
                his = FmPages(a, kFmPregnant);
                not = FmPages(other, kFmPregnant);
            }
            finally { b.SimDescription.Pregnancy = null; }

            List<Recipe> last = new List<Recipe>(), lastOld = new List<Recipe>();
            Cooking k = FmCook(a, false, last), old = FmCook(had, true, lastOld);
            if (k == null || old == null) return "no cooking skill or too few recipes; verdict: SETUP";
            int known = k.KnownRecipes.Count;
            k.AddRecipe(last[0]);
            int shortOf = FmPages(a, kFmRecipes);
            k.AddRecipe(last[1]);
            int full = FmPages(a, kFmRecipes);
            k.AddRecipe(last[2]);
            int more = FmPages(a, kFmRecipes), count = k.KnownRecipes.Count - known;
            old.AddRecipe(lastOld[2]);
            int long0 = FmPages(had, kFmRecipes);

            FmTripEnd(a, 3);
            int t3 = FmPages(a, kFmTrip);
            FmTripEnd(a, 5);
            int t5 = FmPages(a, kFmTrip);
            FmAge(a, kFmTrip, 1f);
            FmTripEnd(a, 5);
            int twice = FmPages(a, kFmTrip);
            FmAge(a, kFmTrip, 30f);
            FmTripEnd(a, 6);
            int next = FmPages(a, kFmTrip), seen = FmSeen(a, kFmTrip);  // EA's queue has not run yet: this is what a copy of the household made now would hold

            sFmFirst.Clear();
            sFmFirst.Add(a);
            sFmFirst.Add(b);
            bool well = kiss == 2 && before == 0 && not == 0 && shortOf == 0 && long0 == 0 && t3 == 0 && count == 3;
            bool none = w1 + w2 + again + his + full + more + t5 + twice + next + seen == 0;
            bool right = w1 == 1 && w2 == 1 && again == 2 && his == 1 && full == 1 && more == 1 && t5 == 1 && twice == 1 && next == 2 && seen == 2;
            return "first kiss " + kiss + "; WooHoo " + w1 + "+" + w2 + ", again " + again + ", had it before " + before + "; pregnant by him " + his + ", by another " + not + "; recipes one short " + shortOf + ", all " + full
                + ", one more " + more + ", long known " + long0 + "; trip 3 days " + t3 + ", 5 days " + t5 + ", sent twice " + twice + ", next trip " + next + ", visible at once " + seen + "; verdict: " + (!well ? "WRONG" : none ? "BROKEN" : right ? "FIXED" : "WRONG");
        }

        // a moment later: EA has taken the pages from its queue and shows them in the book
        static string FmLook()
        {
            if (sFmFirst.Count < 2) return "force did not run; verdict: SETUP";
            Sim a = sFmFirst[0], b = sFmFirst[1];
            if (a.HasBeenDestroyed || b.HasBeenDestroyed) return "a test Sim is gone; verdict: SETUP";
            return "visible in the book: WooHoo " + FmSeen(a, kFmWooHoo) + "+" + FmSeen(b, kFmWooHoo) + ", pregnant by him " + FmSeen(a, kFmPregnant) + ", all recipes " + FmSeen(a, kFmRecipes) + ", long trips " + FmSeen(a, kFmTrip);
        }

        public static object FirstMemoriesCheck(string what) { return FmCheck("firstmemories", what, kFms, FmFirstForce); }

        // ---- foalmemory, littermother ----------------------------------------------------------------------------------
        // EA's two events of a birth (PetPregnancy.PregnancyComplete). p0, p1: the owner's pages more after the mother's and after the father's event.
        // ours: the mother counts as a pet of the owner's household while the events are sent; otherwise both are known pets of another one.
        static int sFmCloned;   // the owner's pages more after the event the science lab sends for a cloned pet of the family

        static string FmBirth(Sim owner, CASAgeGenderFlags species, bool ours, uint family, uint own, out int p0, out int p1, out int parents)
        {
            p0 = p1 = parents = 0;
            Sim mother = FmPet(owner, CASAgeGenderFlags.Female, species), father = FmPet(owner, CASAgeGenderFlags.Male, species);
            if (mother == null || father == null) return "no test pets (Pets, EP5, is needed)";
            if (Relationship.AreStrangers(mother, owner) || Relationship.AreStrangers(father, owner)) return "the family does not know the test pets";
            FieldInfo home = typeof(SimDescription).GetField("mHousehold", kInstAll), queue = typeof(LifeEventManager).GetField("sEventQueue", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (home == null || queue == null) return "SimDescription.mHousehold or LifeEventManager.sEventQueue not found";
            PetPregnancy p = new PetPregnancy(mother, father.SimDescription);
            object was = queue.GetValue(null), lived = mother.Household;
            List<Sim> family0 = new List<Sim>(owner.Household.AllActors);
            List<int> had = new List<int>();
            foreach (Sim s in family0) had.Add(FmPages(s, family));
            int before = FmPages(owner, family);
            queue.SetValue(null, null);  // EA then writes the page but shows no window and takes no picture
            try
            {
                if (ours) home.SetValue(mother.SimDescription, owner.Household);
                if ((mother.Household == owner.Household) != ours) return "the mother is in the wrong household";
                LifeEventManager.SendLifeEvent(new PregnancyEvent(EventTypeId.kPetHadOffspring, mother, father, p, new List<Sim>()));
                p0 = FmPages(owner, family) - before;
                LifeEventManager.SendLifeEvent(new PregnancyEvent(EventTypeId.kPetHadOffspring, father, mother, p, new List<Sim>()));
                p1 = FmPages(owner, family) - before;
                parents = FmPages(mother, own) + FmPages(father, own);
                if (ours)
                {
                    LifeEventManager.SendLifeEvent(new Event(EventTypeId.kPetHadOffspring, mother, father));
                    sFmCloned = FmPages(owner, family) - before - p1;
                }
            }
            finally
            {
                home.SetValue(mother.SimDescription, lived);
                queue.SetValue(null, was);
                for (int i = 0; i < family0.Count; i++)
                {
                    IList pages = FmBook(family0[i], family);
                    if (pages != null) while (pages.Count > had[i]) pages.RemoveAt(pages.Count - 1);
                }
            }
            return null;
        }

        static string FmFoalForce(Sim me)
        {
            Sim owner = FmOwner(me);
            if (owner == null) return "no teen or older human in the family; verdict: SETUP";
            HorseJump jump = null;
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>()) { jump = j; break; }
            if (jump == null) return "no horse jump in this world; verdict: SETUP";
            int mare, both, parents, far = 0, far1, farOwn = 0;
            string why = FmBirth(owner, CASAgeGenderFlags.Horse, true, kFmFoal, 191068928, out mare, out both, out parents);
            if (why == null) why = FmBirth(owner, CASAgeGenderFlags.Horse, false, kFmFoal, 191068928, out far, out far1, out farOwn); else far1 = 0;
            if (why != null) return why + "; verdict: SETUP";
            Sim rider = FmPerson(owner, CASAgeGenderFlags.Female), horse = sFmSims[sFmSims.Count - 3];  // the mare
            if (rider == null || !horse.IsHorse) return "no test rider or mare; verdict: SETUP";
            LifeEventManager.SendLifeEvent(new Event(EventTypeId.kJumpedObject, horse, jump));
            LifeEventManager.SendLifeEvent(new Event(EventTypeId.kJumpedObject, rider, jump));
            int j1 = FmPages(rider, kFmJump), t1 = FmPages(rider, kFmTrain), h = FmPages(horse, kFmJump) + FmPages(horse, kFmTrain);
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>()) for (int i = 0; i < 3; i++) LifeEventManager.SendLifeEvent(new Event(EventTypeId.kJumpedObject, rider, j));
            int later = FmPages(rider, kFmJump) + FmPages(rider, kFmTrain);
            bool well = parents == 2 && farOwn == 2 && h == 2;
            bool none = mare + both + sFmCloned + far1 + j1 + t1 + later == 0, right = mare == 1 && both == 1 && sFmCloned == 0 && far + far1 == 0 && j1 == 1 && t1 == 1 && later == 2;
            return "the family's page after the mare's event " + mare + ", after the father's " + both + ", after a clone's " + sFmCloned + ", a neighbour's mare " + far1 + ", the parents' own " + (parents + farOwn) + "; first jump: rider " + j1 + "+" + t1 + ", horse " + h + ", rider after more jumps " + later
                + "; verdict: " + (!well ? "WRONG" : none ? "BROKEN" : right ? "FIXED" : "WRONG");
        }

        static string FmLitterForce(Sim me)
        {
            Sim owner = FmOwner(me);
            if (owner == null) return "no teen or older human in the family; verdict: SETUP";
            int cat, both, parents, dog, dogs, own;
            string why = FmBirth(owner, CASAgeGenderFlags.Cat, false, kFmLitter, 191068927, out cat, out both, out parents);
            if (why == null) why = FmBirth(owner, CASAgeGenderFlags.Dog, false, kFmLitter, 191068927, out dog, out dogs, out own); else dog = dogs = own = 0;
            if (why != null) return why + "; verdict: SETUP";
            bool well = parents == 2 && own == 2 && cat == 1 && dog == 1;
            return "the family's pages, cats: after the mother's event " + cat + ", after the father's " + both + "; dogs: " + dog + ", " + dogs + "; the parents' own " + (parents + own)
                + "; verdict: " + (!well ? "WRONG" : both == 2 && dogs == 2 ? "BROKEN" : both == 1 && dogs == 1 ? "FIXED" : "WRONG");
        }

        public static object FoalMemoryCheck(string what) { return FmCheck("foalmemory", what, kFoa, FmFoalForce); }

        public static object LitterMotherCheck(string what) { return FmCheck("littermother", what, kLit, FmLitterForce); }
    }
}
