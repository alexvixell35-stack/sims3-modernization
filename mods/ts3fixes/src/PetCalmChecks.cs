using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PetCalm.cs (docs/12781). "make" makes a woman, a dog and a cat and, for the time of the test, puts them into the played family (the reactions and the
    // tub are allowed on the own lot only). "force" does everything in one go, no time passes: own plates of spoiled food, the game's own callbacks and order code, and it counts
    // the orders that reach the queue. SIMULATED: the sleep (the flag), the meal (an order set at the head of the queue) and the second pulse (the mark of the ring).
    // Each part has a plate of its own, so that petcalm and petcalmfood do not answer for each other.
    public static partial class Fixes
    {
        delegate void PcmSmell(Sim s, ReactionBroadcaster rb);
        delegate bool PcmBathe();
        delegate string PcmStep();

        static readonly List<SimDescription> sPcmMade = new List<SimDescription>();
        static readonly List<GameObject> sPcmPlates = new List<GameObject>();
        static string sPcmSaid = "", sPcmAsked = "";
        static bool sPcmBusy;

        static readonly FieldInfo sPcmSleep = typeof(Sim).GetField("mIsSleeping", kInstAll), sPcmList = typeof(InteractionQueue).GetField("mInteractionList", kInstAll),
            sPcmHead = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kInstAll), sPcmRing = typeof(PreparedFood).GetField("mDisgustedBroadcaster", kInstAll),
            sPcmMarks = typeof(ReactionBroadcaster).GetField("SimsAlreadyConsidered", kInstAll);

        public static object PetCalmFoodCheck(string what) { return PcmCheck("petcalmfood", what, kPcmFood, PcmFoodForce); }
        public static object PetCalmCheck(string what) { return PcmCheck("petcalm", what, kPcmAll, PcmAllForce); }
        public static object BathPickCheck(string what) { return PcmCheck("bathpick", what, kPcmBath, PcmBathForce); }

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        static object PcmCheck(string sw, string what, int slot, PcmStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPcmBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sPcmSaid.Length > 0 && sPcmAsked == key) return head + sPcmSaid;
            sPcmBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { PcmDo(head, key, what, slot, step); }
                finally { sPcmBusy = false; }
            }));
            return head + "running";
        }

        static void PcmDo(string head, string key, string what, int slot, PcmStep step)
        {
            string r;
            try
            {
                if (what == "force") for (int i = 0; i < 5; i++) PatchCounters()[slot + i] = 0;
                r = what == "make" ? PcmMake() : what == "clean" ? PcmClean() : step();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            sPcmSaid = r; sPcmAsked = key;
            DiagLine(head + r);
        }

        static Sim PcmSim(int i) { return i < sPcmMade.Count ? sPcmMade[i].CreatedSim : null; }

        static string PcmJoin(SimDescription d, string name)
        {
            if (d == null) return name + " was not made";
            d.FirstName = name;
            d.LastName = "Pcmcalm";
            Sim.ActiveActor.Household.Add(d);
            sPcmMade.Add(d);
            Sim s = d.Instantiate(Sim.ActiveActor.Household.LotHome.EntryPoint());
            if (s == null) return name + " was not placed";
            s.Autonomy.IncrementAutonomyDisabled();
            PcmOntoLot(s);
            return "";
        }

        // From the entry to a free place on the lot itself, between the entry and the middle.
        static void PcmOntoLot(Sim s)
        {
            Vector3 from = s.LotHome.EntryPoint(), to = s.LotHome.GetCenterPosition(), at, facing;
            for (int i = 1; i < 8; i++)
            {
                Vector3 near = from + (to - from) * (0.1f * i);
                near.y = World.GetTerrainHeight(near.x, near.z);
                if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) || !World.IsPositionOutside(at) || LotManager.GetLotAtPoint(at) != s.LotHome) continue;
                s.SetPosition(at);
                return;
            }
        }

        static string PcmMake()
        {
            string old = PcmClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; ready False";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; ready False";
            if (sPcmSleep == null || sPcmList == null || sPcmHead == null || sPcmRing == null || sPcmMarks == null) return "a field of the game was not found; ready False";
            if (Sim.ActiveActor == null || Sim.ActiveActor.Household.LotHome == null) return "no played family with a home; ready False";
            string bad = PcmJoin(Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Pam");
            if (bad == "") bad = PcmJoin(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.LittleDog), "Dot");
            if (bad == "") bad = PcmJoin(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat), "Kit");
            return bad == "" ? "a woman, a small dog and a cat in the played family; ready True" : bad + "; ready False";
        }

        static string PcmClean()
        {
            string bad = "";
            int n = sPcmMade.Count;
            PcmPlatesGone();
            foreach (SimDescription d in sPcmMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (d.Household != null) d.Household.Remove(d);
                    MovedSims().Remove(d.FullName);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sPcmMade.Clear();
            return "cleaned " + n + " test Sims" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        // Destroys it and forgets who reacted to it: the next object could get the same number.
        static void PcmGone(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return;
            for (int i = 1; i <= 2; i++) if (PcmSim(i) != null) sPcmSeen.Remove(PcmKey(PcmSim(i), o));
            o.Destroy();
        }

        static void PcmPlatesGone()
        {
            foreach (GameObject o in sPcmPlates) PcmGone(o);
            sPcmPlates.Clear();
        }

        // A plate of spoiled food beside the pet, with the game's own ring around it; null when it could not be made.
        static ReactionBroadcaster PcmPlate(Sim pet)
        {
            int tries = 0;
            foreach (Recipe r in Recipe.NameToRecipeHash.Values)
            {
                if (r == null || ++tries > 8) continue;
                GameObject o = r.CreateFinishedFood(Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Nice) as GameObject;
                if (o == null) continue;
                sPcmPlates.Add(o);
                PreparedFood food = o as PreparedFood;
                if (food == null) continue;
                Vector3 at = pet.Position + pet.ForwardVector * 1.5f;
                food.SetPosition(at);
                food.AddToWorld();
                for (int i = 0; i < 6 && !food.IsSpoiled; i++) food.ForceSpoil();
                ReactionBroadcaster rb = sPcmRing.GetValue(food) as ReactionBroadcaster;
                if (food.IsSpoiled && rb != null) return rb;
            }
            return null;
        }

        static void PcmMark(ReactionBroadcaster rb, Sim pet)
        {
            IDictionary marks = (IDictionary)sPcmMarks.GetValue(rb);
            if (!marks.Contains(pet.ObjectId)) marks.Add(pet.ObjectId, Activator.CreateInstance(sPcmMarks.FieldType.GetGenericArguments()[1], true));
        }

        // How many of the reactions to this object wait in the pet's queue. They are taken out again.
        static int PcmTake(Sim pet, IGameObject source)
        {
            List<InteractionInstance> found = new List<InteractionInstance>();
            foreach (InteractionInstance i in (List<InteractionInstance>)sPcmList.GetValue(pet.InteractionQueue)) if (PcmReaction(i) && i.Target == source) found.Add(i);
            foreach (InteractionInstance i in found) pet.InteractionQueue.CancelInteraction(i, false);
            return found.Count;
        }

        // One part: the pet awake (0), asleep (1) or at its meal (2), and the game's callback for this ring. Answers the number of orders. The need is set for it and put back.
        static int PcmPart(Sim pet, ReactionBroadcaster rb, PcmSmell callback, int state, float need)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)sPcmList.GetValue(pet.InteractionQueue);
            bool head = (bool)sPcmHead.GetValue(pet.InteractionQueue), slept = pet.IsSleeping;
            InteractionInstance meal = null;
            float energy = pet.Motives.GetValue(CommodityKind.Energy), hunger = pet.Motives.GetValue(CommodityKind.Hunger);
            try
            {
                if (state == 1) { pet.Motives.SetValue(CommodityKind.Energy, need); sPcmSleep.SetValue(pet, true); }
                if (state == 2)
                {
                    PetBowl[] bowls = pet.LotHome.GetObjects<PetBowl>();
                    bool eats = bowls.Length > 0;
                    InteractionPriority own = new InteractionPriority(InteractionPriorityLevel.UserDirected);  // not thrown out by the reaction behind it
                    meal = eats ? PetBowl.EatFood.Singleton.CreateInstance(bowls[0], pet, own, false, true)
                        : SleepAndNapOnObject.NapSingleton.CreateInstance((GameObject)rb.BroadcastingObject, pet, own, false, true);
                    sPcmMeal = eats ? "the bowl" : "the place to sleep";
                    pet.Motives.SetValue(eats ? CommodityKind.Hunger : CommodityKind.Energy, need);
                    list.Insert(0, meal);
                    sPcmHead.SetValue(pet.InteractionQueue, true);
                }
                callback(pet, rb);
                return PcmTake(pet, rb.BroadcastingObject);
            }
            finally
            {
                if (meal != null) { list.Remove(meal); sPcmHead.SetValue(pet.InteractionQueue, head); }
                sPcmSleep.SetValue(pet, slept);
                pet.Motives.SetValue(CommodityKind.Energy, energy);
                pet.Motives.SetValue(CommodityKind.Hunger, hunger);
            }
        }

        static string sPcmMeal = "";

        // "" or why the pet is not ready for the parts.
        static string PcmReady(Sim pet)
        {
            if (pet == null) return "no test pet (make first)";
            if (pet.LotHome == null || pet.LotCurrent != pet.LotHome) return "the pet is not on the home lot";
            pet.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 200 && pet.InteractionQueue.Count > 0; i++) Simulator.Sleep(0u);
            return pet.InteractionQueue.Count > 0 ? "the pet has orders of its own, queue " + pet.InteractionQueue.Count : "";
        }

        static MethodInfo PcmFoodCall() { return typeof(PreparedFood).GetMethod("AddDisgustedBuff", kInstAll); } // bind-ok
        static PcmSmell PcmFoodOf(ReactionBroadcaster rb) { return (PcmSmell)Bind(typeof(PcmSmell), rb.BroadcastingObject, PcmFoodCall()); }

        static string PcmFoodForce()
        {
            Sim dog = PcmSim(1);
            string not = PcmReady(dog);
            if (not != "") return not + "; verdict: SETUP";
            try
            {
                ReactionBroadcaster a = PcmPlate(dog), b = PcmPlate(dog), c = PcmPlate(dog), d = PcmPlate(dog);
                if (a == null || b == null || c == null || d == null) return "no spoiled plate made; verdict: SETUP";
                int first = PcmPart(dog, a, PcmFoodOf(a), 0, 0f);
                PcmMark(b, dog);
                int again = PcmPart(dog, b, PcmFoodOf(b), 0, 0f), asleep = PcmPart(dog, c, PcmFoodOf(c), 1, 90f), meal = PcmPart(dog, d, PcmFoodOf(d), 2, 70f);
                return "orders to look at the plate: awake on arrival " + first + ", 19 minutes later " + again + ", asleep " + asleep + ", at " + sPcmMeal + " " + meal + "; verdict: "
                    + (first != 1 ? "SETUP" : again + asleep + meal == 3 ? "BROKEN" : again + asleep + meal == 0 ? (ShortcutOn("petcalmfood") ? "FIXED" : "NOBUG") : "WRONG");
            }
            finally { PcmPlatesGone(); }
        }

        // A reaction to this source while the animal sleeps and is very tired. Answers the number of orders.
        static int PcmAsleep(Sim pet, IGameObject source, InteractionDefinition reaction)
        {
            float was = pet.Motives.GetValue(CommodityKind.Energy);
            sPcmSleep.SetValue(pet, true);
            pet.Motives.SetValue(CommodityKind.Energy, -50f);
            try { pet.InteractionQueue.Add(reaction.CreateInstance(source, pet, new InteractionPriority(InteractionPriorityLevel.High), true, false)); }
            finally { sPcmSleep.SetValue(pet, false); pet.Motives.SetValue(CommodityKind.Energy, was); }
            return PcmTake(pet, source);
        }

        // The cat is in a fight (the game's order at the head of its queue, not run) and the dog hears it in its sleep.
        static int PcmFight(Sim dog, Sim cat)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)sPcmList.GetValue(cat.InteractionQueue);
            bool head = (bool)sPcmHead.GetValue(cat.InteractionQueue);
            InteractionInstance fight = Sim.FightPet.Singleton.CreateInstance(dog, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            list.Insert(0, fight);
            sPcmHead.SetValue(cat.InteractionQueue, true);
            try { return PcmAsleep(dog, cat, PetReactions.ReactNegativePet.Singleton); }
            finally
            {
                list.Remove(fight);
                sPcmHead.SetValue(cat.InteractionQueue, head);
                sPcmSeen.Remove(PcmKey(dog, cat));
            }
        }

        // The dog lies down because it is lazy. That order fills only its trait, which stands at -100: no need, so the smell still counts. Answers the number of orders or why not tried.
        static string PcmLazy(Sim dog, ReactionBroadcaster rb, PcmSmell callback)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)sPcmList.GetValue(dog.InteractionQueue);
            bool head = (bool)sPcmHead.GetValue(dog.InteractionQueue), had = dog.Motives.HasMotive(CommodityKind.TraitLazyPet);
            float was = dog.Motives.GetValue(CommodityKind.TraitLazyPet);
            InteractionInstance rest = PetSurfacePosture.LayDownHere.Singleton.CreateInstance((GameObject)rb.BroadcastingObject, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionTuning t = rest.InteractionObjectPair.Tuning;
            bool fills = false;
            if (t != null && t.mTradeoff != null && t.mTradeoff.mOutputs != null) foreach (CommodityChange o in t.mTradeoff.mOutputs) fills |= o.Commodity == CommodityKind.TraitLazyPet && o.Value > 0f;
            if (!fills) return "not tried, lying down does not fill the trait";
            try
            {
                if (!had) dog.Motives.CreateMotive(CommodityKind.TraitLazyPet);
                dog.Motives.SetValue(CommodityKind.TraitLazyPet, -100f);
                if (!dog.Motives.HasMotive(CommodityKind.TraitLazyPet) || dog.Motives.GetValue(CommodityKind.TraitLazyPet) >= kPcmLow) return "not tried, the trait has no low value";
                list.Insert(0, rest);
                sPcmHead.SetValue(dog.InteractionQueue, true);
                callback(dog, rb);
                return PcmTake(dog, rb.BroadcastingObject).ToString();
            }
            finally
            {
                list.Remove(rest);
                sPcmHead.SetValue(dog.InteractionQueue, head);
                if (had) dog.Motives.SetValue(CommodityKind.TraitLazyPet, was);
                else dog.Motives.RemoveMotive(CommodityKind.TraitLazyPet);
            }
        }

        static string PcmAllForce()
        {
            Sim dog = PcmSim(1), cat = PcmSim(2);
            string not = PcmReady(dog);
            if (not == "") not = PcmReady(cat);
            if (not != "") return not + "; verdict: SETUP";
            GameObject fire = null;
            try
            {
                ReactionBroadcaster a = PcmPlate(dog), b = PcmPlate(dog), c = PcmPlate(dog), d = PcmPlate(dog), e = PcmPlate(dog);
                if (a == null || b == null || c == null || d == null || e == null) return "no spoiled plate made; verdict: SETUP";
                PcmSmell smell = BuffSmelly.OnEnterBroadcastCallback;  // the game's reaction to somebody who smells; only the object in the middle is a plate
                int first = PcmPart(dog, a, smell, 0, 0f), other = PcmPart(cat, a, smell, 0, 0f), again = PcmPart(dog, a, smell, 0, 0f);
                int tired = PcmPart(dog, b, smell, 1, -50f), meal = PcmPart(dog, c, smell, 2, -80f), rested = PcmPart(dog, d, smell, 1, 90f);
                fire = GlobalFunctions.CreateObjectOutOfWorld("flamingBag", ProductVersion.EP4) as Sims3.Gameplay.Objects.FlamingBag;
                string burns = "not tried";
                if (fire != null)
                {
                    fire.SetPosition(dog.Position + dog.ForwardVector * 1.5f);
                    fire.AddToWorld();
                    burns = PcmAsleep(dog, fire, PetReactions.ReactNeutralPet.Singleton).ToString();
                }
                string lazy = PcmLazy(dog, e, smell);
                int fight = PcmFight(dog, cat);
                string line = "orders: dog first time " + first + ", cat first time " + other + ", dog again at once " + again + ", asleep and tired " + tired + ", at " + sPcmMeal + " with the need at -80 " + meal
                    + ", asleep but rested " + rested + ", asleep and something burns " + burns + ", asleep and the cat fights " + fight + ", lying down out of laziness " + lazy;
                bool well = first == 1 && other == 1 && rested == 1;
                if (!well) return line + "; verdict: SETUP";
                if (burns == "0" || lazy == "0" || fight != 1) return line + "; verdict: WRONG";
                int bad = again + tired + meal;
                return line + "; verdict: " + (bad == 3 ? "BROKEN" : bad == 0 ? (ShortcutOn("petcalm") ? "FIXED" : "NOBUG") : "WRONG");
            }
            finally
            {
                PcmGone(fire);
                PcmPlatesGone();
            }
        }

        // The game's own question "may this be done?", with the tuning.
        static bool PcmMay(InteractionDefinition def, IGameObject target, Sim who, bool alone)
        {
            InteractionObjectPair iop = new InteractionObjectPair(def, target);
            InteractionInstanceParameters p = new InteractionInstanceParameters(iop, who, new InteractionPriority(alone ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), alone, true);
            GreyedOutTooltipCallback grey = null;
            return IUtil.IsPass(def.Test(ref p, ref grey));
        }

        // The woman's own idea at the tub, run as the game runs it: for whom is the bath ordered? The order is taken back.
        static string PcmBathFor(Sim pam, Bathtub tub, Sim dog, Sim cat)
        {
            InteractionInstance idea = Bathtub.BathePet.Singleton.CreateInstance(tub, pam, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            ((PcmBathe)Bind(typeof(PcmBathe), idea, typeof(Bathtub.BathePet).GetMethod("Run", kInstAll)))();  // bind-ok
            string bath = "nobody";
            foreach (InteractionInstance i in (List<InteractionInstance>)sPcmList.GetValue(pam.InteractionQueue)) if (i.Target == cat || i.Target == dog) bath = i.Target == cat ? "the cat" : "the dog";
            pam.InteractionQueue.CancelAllInteractions();
            return bath;
        }

        static string PcmBathForce()
        {
            Sim pam = PcmSim(0), dog = PcmSim(1), cat = PcmSim(2);
            string not = PcmReady(pam);
            if (not == "") not = PcmReady(dog);
            if (not == "") not = PcmReady(cat);
            if (not != "") return not + "; verdict: SETUP";
            Bathtub tub = null;
            foreach (Bathtub t in pam.LotHome.GetObjects<Bathtub>()) if (!t.InUse && (t.Repairable == null || !t.Repairable.Broken)) { tub = t; break; }
            if (tub == null) return "no free bathtub on the home lot; verdict: SETUP";
            Dictionary<Sim, float> was = new Dictionary<Sim, float>();
            foreach (Sim p in pam.LotHome.GetAnimals()) if (p.Motives != null && p.Motives.HasMotive(CommodityKind.Hygiene)) was[p] = p.Motives.GetValue(CommodityKind.Hygiene);
            if (!was.ContainsKey(dog) || !was.ContainsKey(cat)) return "the test pets are not among the animals of the lot; verdict: SETUP";
            try
            {
                foreach (Sim p in was.Keys) p.Motives.SetValue(CommodityKind.Hygiene, 90f);
                bool byPlayer = PcmMay(Bathtub.BathePet.Singleton, tub, pam, false), idle = PcmMay(Bathtub.BathePet.Singleton, tub, pam, true), cleanCat = PcmMay(Sim.PushBathOnSmallPet.Singleton, cat, pam, true);
                cat.Motives.SetValue(CommodityKind.Hygiene, -80f);
                dog.Motives.SetValue(CommodityKind.Hygiene, -50f);
                bool dirty = PcmMay(Bathtub.BathePet.Singleton, tub, pam, true), dirtyCat = PcmMay(Sim.PushBathOnSmallPet.Singleton, cat, pam, true);
                string bath = PcmBathFor(pam, tub, dog, cat);
                sPcmSleep.SetValue(cat, true);
                string awake = PcmBathFor(pam, tub, dog, cat);
                dog.Motives.SetValue(CommodityKind.Hygiene, 90f);
                bool sleeper = PcmMay(Bathtub.BathePet.Singleton, tub, pam, true);
                string line = "both clean: offered to the player " + byPlayer + ", own idea " + idle + ", own idea to bathe the clean cat " + cleanCat + "; cat at -80 and dog at -50: own idea " + dirty + ", dirty cat " + dirtyCat
                    + ", bath ordered for " + bath + ", with the cat asleep for " + awake + "; only the sleeping cat dirty: own idea " + sleeper;
                if (!byPlayer || !dirty || !dirtyCat) return line + "; verdict: SETUP";
                return line + "; verdict: " + (idle && cleanCat && sleeper && bath == "nobody" && awake == "nobody" ? "BROKEN" : !idle && !cleanCat && !sleeper && bath == "the cat" && awake == "the dog" ? (ShortcutOn("bathpick") ? "FIXED" : "NOBUG") : "WRONG");
            }
            finally { sPcmSleep.SetValue(cat, false); foreach (KeyValuePair<Sim, float> p in was) p.Key.Motives.SetValue(CommodityKind.Hygiene, p.Value); }
        }
    }
}
