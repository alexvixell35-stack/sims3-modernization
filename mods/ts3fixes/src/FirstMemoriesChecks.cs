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
        delegate string FmdpdForce(Sim me);
        delegate void FmdpdPair(Sim actor, Sim target);
        static readonly List<Sim> sFmdpdSims = new List<Sim>();
        static readonly List<Sim> sFmdpdFirst = new List<Sim>();

        static Sim FmdpdPerson(Sim near, CASAgeGenderFlags gender)
        {
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, gender);
            Sim s = d == null ? null : PizzaDelivery.Instance.CreateNpcSim(d, near.Position);
            if (s != null) sFmdpdSims.Add(s);
            return s;
        }

        static Sim FmdpdPet(Sim near, CASAgeGenderFlags gender, CASAgeGenderFlags species)
        {
            Household home = Household.PetHousehold ?? Household.NpcHousehold;
            SimDescription d = home == null ? null : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, gender, species);
            if (d == null) return null;
            home.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s != null)
            {
                sFmdpdSims.Add(s);
                Relationship r = Relationship.Get(near, s, true);  // a neighbour's pet counts when it is known
                if (r != null) r.MakeAcquaintances();
            }
            return s;
        }

        static IList FmdpdBook(Sim s, uint id)
        {
            IDictionary all = (IDictionary)sFmdpdPages.GetValue(s.SimDescription.LifeEventManager);
            return all.Contains(id) ? (IList)all[id] : null;
        }

        static int FmdpdPages(Sim s, uint id) { IList l = FmdpdBook(s, id); return l == null ? 0 : l.Count; }

        static int FmdpdSeen(Sim s, uint id)
        {
            int n = 0;
            IList l = FmdpdBook(s, id);
            if (l != null) foreach (object p in l) if ((bool)sFmdpdVisible.GetValue(p)) n++;
            return n;
        }

        static object FmdpdStatic(string name) { return typeof(LifeEventManager).GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null); }

        // the grown, human family Sim the pages about pets are counted for
        static Sim FmdpdOwner(Sim me)
        {
            if (me.IsHuman && me.SimDescription.TeenOrAbove) return me;
            foreach (Sim s in me.Household.Sims) if (s.IsHuman && s.SimDescription.TeenOrAbove) return s;
            return null;
        }

        static object FmdpdCheck(string sw, string what, int slot, FmdpdForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += FmdpdClean();
                else if (what == "look" && sw == "firstmemories") line += FmdpdLook();
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else if (me == null || me.Household == null || me.Household != Household.ActiveHousehold) line += "no selected Sim of a played family; verdict: SETUP";
                else if (PizzaDelivery.Instance == null) line += "no pizza service to make test Sims; verdict: SETUP";
                else if (!(bool)FmdpdStatic("sIsLifeEventManagerEnabled")) line += "memories are switched off in the options; verdict: SETUP";
                else if (EpSwapCount(typeof(FmdpdHook)) < 1 || sw == "firstmemories" && EpSwapCount(typeof(FmdpdQueueHook)) < 1) line += "a hook is not in; verdict: SETUP";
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

        static string FmdpdClean()
        {
            int n = 0, bad = 0;
            foreach (Sim s in sFmdpdSims)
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
            sFmdpdSims.Clear();
            sFmdpdFirst.Clear();
            return "taken away " + n + ", failed " + bad;
        }

        // ---- firstmemories -------------------------------------------------------------------------------------------
        // A cook who lacks the last two recipes of those the game asks for (EA's 28, or every one of this install with menumaven on), or none of them.
        // last: these two, and one more that is asked for by nobody yet.
        static Cooking FmdpdCook(Sim s, bool knowsAll, List<Recipe> last)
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

        static void FmdpdTripEnd(Sim s, int days)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = WorldName.China;  // EA sends it while still there
            try { LifeEventManager.SendLifeEvent(new Sims3.Gameplay.Visa.TravelUtil.TravelEvent(EventTypeId.kReturnedFromVacation, s, null, WorldName.China, days)); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
        }

        static void FmdpdAge(Sim s, uint id, float hours)
        {
            IList l = FmdpdBook(s, id);
            if (l != null) foreach (object p in l) sFmdpdStamp.SetValue(p, SimClock.Add((DateAndTime)sFmdpdStamp.GetValue(p), TimeUnit.Hours, -hours));
        }

        static string FmdpdFirstForce(Sim me)
        {
            Sim a = FmdpdPerson(me, CASAgeGenderFlags.Male), b = FmdpdPerson(me, CASAgeGenderFlags.Female), other = FmdpdPerson(me, CASAgeGenderFlags.Male), had = FmdpdPerson(me, CASAgeGenderFlags.Male);
            if (a == null || b == null || other == null || had == null) return "no test Sims; verdict: SETUP";
            if (a.SimDescription.HadFirstWooHoo || b.SimDescription.HadFirstWooHoo || a.SimDescription.HadFirstKiss || b.SimDescription.HadFirstKiss) return "a test Sim has a past already; verdict: SETUP";
            MethodInfo after = typeof(SocialCallback).GetMethod("RunPostWhoohooInternal", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (after == null) return "SocialCallback.RunPostWhoohooInternal not found; verdict: SETUP";
            FmdpdPair woohoo = (FmdpdPair)Bind(typeof(FmdpdPair), null, after);

            a.SimDescription.SetFirstKiss(b.SimDescription);
            b.SimDescription.SetFirstKiss(a.SimDescription);
            int kiss = FmdpdPages(a, 1593921900) + FmdpdPages(b, 1593921900);
            had.SimDescription.SetFirstWooHoo();
            woohoo(a, b);
            int w1 = FmdpdPages(a, kFmdpdWooHoo), w2 = FmdpdPages(b, kFmdpdWooHoo);
            woohoo(a, b);
            woohoo(had, b);
            int again = FmdpdPages(a, kFmdpdWooHoo) + FmdpdPages(b, kFmdpdWooHoo), before = FmdpdPages(had, kFmdpdWooHoo);

            b.SimDescription.Pregnancy = new Pregnancy(b, a.SimDescription);
            int his, not;
            try
            {
                Relationship.Get(a, b, true).InformationAbout(b).IsPregnancyKnown = true;
                Relationship.Get(other, b, true).InformationAbout(b).IsPregnancyKnown = true;
                his = FmdpdPages(a, kFmdpdPregnant);
                not = FmdpdPages(other, kFmdpdPregnant);
            }
            finally { b.SimDescription.Pregnancy = null; }

            List<Recipe> last = new List<Recipe>(), lastOld = new List<Recipe>();
            Cooking k = FmdpdCook(a, false, last), old = FmdpdCook(had, true, lastOld);
            if (k == null || old == null) return "no cooking skill or too few recipes; verdict: SETUP";
            int known = k.KnownRecipes.Count;
            k.AddRecipe(last[0]);
            int shortOf = FmdpdPages(a, kFmdpdRecipes);
            k.AddRecipe(last[1]);
            int full = FmdpdPages(a, kFmdpdRecipes);
            k.AddRecipe(last[2]);
            int more = FmdpdPages(a, kFmdpdRecipes), count = k.KnownRecipes.Count - known;
            old.AddRecipe(lastOld[2]);
            int long0 = FmdpdPages(had, kFmdpdRecipes);

            FmdpdTripEnd(a, 3);
            int t3 = FmdpdPages(a, kFmdpdTrip);
            FmdpdTripEnd(a, 5);
            int t5 = FmdpdPages(a, kFmdpdTrip);
            FmdpdAge(a, kFmdpdTrip, 1f);
            FmdpdTripEnd(a, 5);
            int twice = FmdpdPages(a, kFmdpdTrip);
            FmdpdAge(a, kFmdpdTrip, 30f);
            FmdpdTripEnd(a, 6);
            int next = FmdpdPages(a, kFmdpdTrip), seen = FmdpdSeen(a, kFmdpdTrip);  // EA's queue has not run yet: this is what a copy of the household made now would hold

            sFmdpdFirst.Clear();
            sFmdpdFirst.Add(a);
            sFmdpdFirst.Add(b);
            bool well = kiss == 2 && before == 0 && not == 0 && shortOf == 0 && long0 == 0 && t3 == 0 && count == 3;
            bool none = w1 + w2 + again + his + full + more + t5 + twice + next + seen == 0;
            bool right = w1 == 1 && w2 == 1 && again == 2 && his == 1 && full == 1 && more == 1 && t5 == 1 && twice == 1 && next == 2 && seen == 2;
            return "first kiss " + kiss + "; WooHoo " + w1 + "+" + w2 + ", again " + again + ", had it before " + before + "; pregnant by him " + his + ", by another " + not + "; recipes one short " + shortOf + ", all " + full
                + ", one more " + more + ", long known " + long0 + "; trip 3 days " + t3 + ", 5 days " + t5 + ", sent twice " + twice + ", next trip " + next + ", visible at once " + seen + "; verdict: " + (!well ? "WRONG" : none ? "BROKEN" : right ? "FIXED" : "WRONG");
        }

        // a moment later: EA has taken the pages from its queue and shows them in the book
        static string FmdpdLook()
        {
            if (sFmdpdFirst.Count < 2) return "force did not run; verdict: SETUP";
            Sim a = sFmdpdFirst[0], b = sFmdpdFirst[1];
            if (a.HasBeenDestroyed || b.HasBeenDestroyed) return "a test Sim is gone; verdict: SETUP";
            return "visible in the book: WooHoo " + FmdpdSeen(a, kFmdpdWooHoo) + "+" + FmdpdSeen(b, kFmdpdWooHoo) + ", pregnant by him " + FmdpdSeen(a, kFmdpdPregnant) + ", all recipes " + FmdpdSeen(a, kFmdpdRecipes) + ", long trips " + FmdpdSeen(a, kFmdpdTrip);
        }

        public static object FirstMemoriesCheck(string what) { return FmdpdCheck("firstmemories", what, kFms, FmdpdFirstForce); }

        // ---- foalmemory, littermother ----------------------------------------------------------------------------------
        // EA's two events of a birth (PetPregnancy.PregnancyComplete). p0, p1: the owner's pages more after the mother's and after the father's event.
        // ours: the mother counts as a pet of the owner's household while the events are sent; otherwise both are known pets of another one.
        static int sFmdpdCloned;   // the owner's pages more after the event the science lab sends for a cloned pet of the family

        static string FmdpdBirth(Sim owner, CASAgeGenderFlags species, bool ours, uint family, uint own, out int p0, out int p1, out int parents)
        {
            p0 = p1 = parents = 0;
            Sim mother = FmdpdPet(owner, CASAgeGenderFlags.Female, species), father = FmdpdPet(owner, CASAgeGenderFlags.Male, species);
            if (mother == null || father == null) return "no test pets (Pets, EP5, is needed)";
            if (Relationship.AreStrangers(mother, owner) || Relationship.AreStrangers(father, owner)) return "the family does not know the test pets";
            FieldInfo home = typeof(SimDescription).GetField("mHousehold", kInstAll), queue = typeof(LifeEventManager).GetField("sEventQueue", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (home == null || queue == null) return "SimDescription.mHousehold or LifeEventManager.sEventQueue not found";
            PetPregnancy p = new PetPregnancy(mother, father.SimDescription);
            object was = queue.GetValue(null), lived = mother.Household;
            List<Sim> family0 = new List<Sim>(owner.Household.AllActors);
            List<int> had = new List<int>();
            foreach (Sim s in family0) had.Add(FmdpdPages(s, family));
            int before = FmdpdPages(owner, family);
            queue.SetValue(null, null);  // EA then writes the page but shows no window and takes no picture
            try
            {
                if (ours) home.SetValue(mother.SimDescription, owner.Household);
                if ((mother.Household == owner.Household) != ours) return "the mother is in the wrong household";
                LifeEventManager.SendLifeEvent(new PregnancyEvent(EventTypeId.kPetHadOffspring, mother, father, p, new List<Sim>()));
                p0 = FmdpdPages(owner, family) - before;
                LifeEventManager.SendLifeEvent(new PregnancyEvent(EventTypeId.kPetHadOffspring, father, mother, p, new List<Sim>()));
                p1 = FmdpdPages(owner, family) - before;
                parents = FmdpdPages(mother, own) + FmdpdPages(father, own);
                if (ours)
                {
                    LifeEventManager.SendLifeEvent(new Event(EventTypeId.kPetHadOffspring, mother, father));
                    sFmdpdCloned = FmdpdPages(owner, family) - before - p1;
                }
            }
            finally
            {
                home.SetValue(mother.SimDescription, lived);
                queue.SetValue(null, was);
                for (int i = 0; i < family0.Count; i++)
                {
                    IList pages = FmdpdBook(family0[i], family);
                    if (pages != null) while (pages.Count > had[i]) pages.RemoveAt(pages.Count - 1);
                }
            }
            return null;
        }

        static string FmdpdFoalForce(Sim me)
        {
            Sim owner = FmdpdOwner(me);
            if (owner == null) return "no teen or older human in the family; verdict: SETUP";
            HorseJump jump = null;
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>()) { jump = j; break; }
            if (jump == null) return "no horse jump in this world; verdict: SETUP";
            int mare, both, parents, far = 0, far1, farOwn = 0;
            string why = FmdpdBirth(owner, CASAgeGenderFlags.Horse, true, kFmdpdFoal, 191068928, out mare, out both, out parents);
            if (why == null) why = FmdpdBirth(owner, CASAgeGenderFlags.Horse, false, kFmdpdFoal, 191068928, out far, out far1, out farOwn); else far1 = 0;
            if (why != null) return why + "; verdict: SETUP";
            Sim rider = FmdpdPerson(owner, CASAgeGenderFlags.Female), horse = sFmdpdSims[sFmdpdSims.Count - 3];  // the mare
            if (rider == null || !horse.IsHorse) return "no test rider or mare; verdict: SETUP";
            LifeEventManager.SendLifeEvent(new Event(EventTypeId.kJumpedObject, horse, jump));
            LifeEventManager.SendLifeEvent(new Event(EventTypeId.kJumpedObject, rider, jump));
            int j1 = FmdpdPages(rider, kFmdpdJump), t1 = FmdpdPages(rider, kFmdpdTrain), h = FmdpdPages(horse, kFmdpdJump) + FmdpdPages(horse, kFmdpdTrain);
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>()) for (int i = 0; i < 3; i++) LifeEventManager.SendLifeEvent(new Event(EventTypeId.kJumpedObject, rider, j));
            int later = FmdpdPages(rider, kFmdpdJump) + FmdpdPages(rider, kFmdpdTrain);
            bool well = parents == 2 && farOwn == 2 && h == 2;
            bool none = mare + both + sFmdpdCloned + far1 + j1 + t1 + later == 0, right = mare == 1 && both == 1 && sFmdpdCloned == 0 && far + far1 == 0 && j1 == 1 && t1 == 1 && later == 2;
            return "the family's page after the mare's event " + mare + ", after the father's " + both + ", after a clone's " + sFmdpdCloned + ", a neighbour's mare " + far1 + ", the parents' own " + (parents + farOwn) + "; first jump: rider " + j1 + "+" + t1 + ", horse " + h + ", rider after more jumps " + later
                + "; verdict: " + (!well ? "WRONG" : none ? "BROKEN" : right ? "FIXED" : "WRONG");
        }

        static string FmdpdLitterForce(Sim me)
        {
            Sim owner = FmdpdOwner(me);
            if (owner == null) return "no teen or older human in the family; verdict: SETUP";
            int cat, both, parents, dog, dogs, own;
            string why = FmdpdBirth(owner, CASAgeGenderFlags.Cat, false, kFmdpdLitter, 191068927, out cat, out both, out parents);
            if (why == null) why = FmdpdBirth(owner, CASAgeGenderFlags.Dog, false, kFmdpdLitter, 191068927, out dog, out dogs, out own); else dog = dogs = own = 0;
            if (why != null) return why + "; verdict: SETUP";
            bool well = parents == 2 && own == 2 && cat == 1 && dog == 1;
            return "the family's pages, cats: after the mother's event " + cat + ", after the father's " + both + "; dogs: " + dog + ", " + dogs + "; the parents' own " + (parents + own)
                + "; verdict: " + (!well ? "WRONG" : both == 2 && dogs == 2 ? "BROKEN" : both == 1 && dogs == 1 ? "FIXED" : "WRONG");
        }

        public static object FoalMemoryCheck(string what) { return FmdpdCheck("foalmemory", what, kFoa, FmdpdFoalForce); }

        public static object LitterMotherCheck(string what) { return FmdpdCheck("littermother", what, kLit, FmdpdLitterForce); }
    }
}
