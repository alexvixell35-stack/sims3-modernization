using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // petcalmfood, petcalm, bathpick (docs/12781), ON by default (EA bugs). No tuning change, nothing new in a save, nobody is moved.
    // petcalmfood: PreparedFood.AddDisgustedBuff is held back by the moodlet Disgusted, which is for people only. An animal near spoiled food gets the order to look at it
    //   every 19 minutes, also out of its sleep. Here: once per stay near the plate, and not while it sleeps, eats, drinks or relieves itself.
    // petcalm: all the other places give the same three orders (ReactNeutralPet, ReactNegativePet, ReactPositivePet) without asking what the animal does. All of them come
    //   through InteractionQueue.AddInteraction. Here: not while the animal rests or fills a low need, and the same source once in 3 hours. Danger and the noise of a pet fight always count.
    // bathpick: a Sim's own idea to bathe a pet at the tub asks neither which pet nor whether one is dirty. Here: EA's own limit for large dogs, and the dirtiest pet that is not
    //   asleep or busy with a need.
    public static partial class Fixes
    {
        const int kPcmFood = 125760;  // reactions again and again (off) / left out (on) / errors
        const int kPcmAll = 125770;   // reactions in the way (off) / left out (on) / errors / asleep or filling a need / the same source again
        const int kPcmBath = 125780;  // baths nobody needs or that come to nothing (off) / left out or given the dirtiest pet (on) / errors
        const float kPcmTired = 50f;  // energy below which an animal is left asleep
        const float kPcmHungry = 20f; // hunger below which an animal is left at its food
        const float kPcmLow = -60f;   // any other need it is just filling
        const float kPcmHours = 3f;   // the same source again

        delegate List<Sim> PcmPets(Sim actor);

        static readonly Type sPcmBathDef = typeof(Bathtub.BathePet).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPcmBathPet = sPcmBathDef == null ? null : sPcmBathDef.GetField("PetToBathe", kInstAll);
        static readonly MethodInfo sPcmBathList = sPcmBathDef == null ? null : sPcmBathDef.GetMethod("GetPossibleTargets", kStaticAll);

        static readonly Dictionary<string, DateAndTime> sPcmSeen = new Dictionary<string, DateAndTime>();  // animal and source: the last reaction

        static void ApplyPetCalm()
        {
            Patch(typeof(PreparedFood), "AddDisgustedBuff", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(PcmFoodHook), "SmellHook", "SmellOrig");
            if (sPcmBathPet == null || sPcmBathList == null) { AppliedLog().Add("bathpick: not found: Bathtub.BathePet.Definition members"); return; }
            Patch(sPcmBathDef, "Test", new Type[] { typeof(Sim), typeof(Bathtub), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PcmTubHook), "TestHook", "TestOrig");
            Patch(typeof(Bathtub.BathePet), "Run", Type.EmptyTypes, typeof(PcmBathHook), "RunHook", "RunOrig");
            Patch(typeof(Sim.PushBathOnSmallPet.Definition), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(PcmSmallHook), "TestHook", "TestOrig");
        }

        // Separate and last: ordersfirst (QueueOrders.cs) swaps the same method later than ApplyPetCalm runs and puts some orders into the queue without calling the hook before it.
        // This hook has to be the outer one, so that it is asked first.
        static void ApplyPetCalmQueue()
        {
            Patch(typeof(InteractionQueue), "AddInteraction", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(PcmQueueHook), "AddHook", "AddOrig");
        }

        // ---- the shared rule ----------------------------------------------------------------------------------------------------

        // The needs of an animal. Its traits are motives too (TraitPlayfulPet, TraitLazyPet) and start at -100: they do not count.
        static bool PcmNeed(CommodityKind k)
        {
            switch (k)
            {
                case CommodityKind.Hunger: case CommodityKind.Energy: case CommodityKind.Bladder: case CommodityKind.HorseThirst: case CommodityKind.Hygiene: case CommodityKind.Social:
                case CommodityKind.Fun: case CommodityKind.CatScratch: case CommodityKind.DogDestruction: case CommodityKind.HorseExercise: return true;
            }
            return false;
        }

        // Is this animal asleep, or does its order fill a need? always: also when the need is not low.
        static bool PcmKeeps(Sim pet, bool always)
        {
            if (pet.Motives == null) return false;
            if (pet.IsSleeping && (always || pet.Motives.GetValue(CommodityKind.Energy) < kPcmTired)) return true;
            InteractionInstance now = pet.CurrentInteraction;
            InteractionTuning t = now == null || now.InteractionObjectPair == null ? null : now.InteractionObjectPair.Tuning;
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return false;
            foreach (CommodityChange o in t.mTradeoff.mOutputs)
            {
                if (o.Value <= 0f) continue;
                CommodityKind k = o.Commodity;
                if (always)
                {
                    if (k == CommodityKind.Hunger || k == CommodityKind.Energy || k == CommodityKind.Bladder || k == CommodityKind.HorseThirst) return true;
                }
                else if (PcmNeed(k) && pet.Motives.HasMotive(k) && pet.Motives.GetValue(k) < (k == CommodityKind.Hunger ? kPcmHungry : kPcmLow)) return true;
            }
            return false;
        }

        // Something an animal must notice whatever it does.
        static bool PcmDanger(IGameObject source)
        {
            if (source is Fire || source is FlamingBag || source is BurglarAlarm) return true;
            Sim s = source as Sim;
            if (s == null) return false;
            if (s.CurrentInteraction is Sim.FightPet) return true;  // the noise of a pet fight
            if (s.Service != null && s.Service.ServiceType == ServiceType.Burglar) return true;
            return s.BuffManager != null && s.BuffManager.HasAnyElement(BuffNames.OnFire, BuffNames.Zombie, BuffNames.PermaZombie);
        }

        // ---- petcalmfood ---------------------------------------------------------------------------------------------------------

        static bool PcmFoodStops(Sim s, ReactionBroadcaster rb)
        {
            try
            {
                if (s == null || !s.IsPet || rb == null) return false;
                PreparedFood food = rb.BroadcastingObject as PreparedFood;
                if (food == null || food.IsInFridge() || !food.IsSpoiled) return false;  // the game does nothing then
                if (rb.IsFirstTime(s) && !PcmKeeps(s, true)) return false;
                bool on = ShortcutOn("petcalmfood");
                PatchCounters()[on ? kPcmFood + 1 : kPcmFood]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcmFood + 2]++; return false; }
        }

        public class PcmFoodHook
        {
            public void SmellHook(Sim s, ReactionBroadcaster rb) { if (!PcmFoodStops(s, rb)) SmellOrig(s, rb); }  // the moodlet after it is refused for animals anyway
            public void SmellOrig(Sim s, ReactionBroadcaster rb) { } // receives PreparedFood.AddDisgustedBuff
        }

        // ---- petcalm -------------------------------------------------------------------------------------------------------------

        static bool PcmReaction(InteractionInstance i) { return i is PetReactions.ReactNeutralPet || i is PetReactions.ReactNegativePet || i is PetReactions.ReactPositivePet; }

        static string PcmKey(Sim pet, IGameObject source) { return pet.ObjectId.Value + "/" + source.ObjectId.Value; }

        static bool PcmStops(InteractionInstance i)
        {
            try
            {
                Sim pet = i.InstanceActor;
                IGameObject source = i.Target;
                if (pet == null || !pet.IsPet || source == null || PcmDanger(source)) return false;
                int why = PcmKeeps(pet, false) ? 3 : 0;
                DateAndTime last;
                if (why == 0 && sPcmSeen.TryGetValue(PcmKey(pet, source), out last))
                {
                    float hours = SimClock.ElapsedTime(TimeUnit.Hours, last, SimClock.CurrentTime());
                    if (hours >= 0f && hours < kPcmHours) why = 4;  // below 0: another save was loaded
                }
                if (why == 0) return false;
                int[] c = PatchCounters();
                bool on = ShortcutOn("petcalm");
                c[on ? kPcmAll + 1 : kPcmAll]++;
                c[kPcmAll + why]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcmAll + 2]++; return false; }
        }

        static void PcmNote(InteractionInstance i)
        {
            try
            {
                if (i.InstanceActor == null || !i.InstanceActor.IsPet || i.Target == null) return;
                if (sPcmSeen.Count > 500) sPcmSeen.Clear();
                sPcmSeen[PcmKey(i.InstanceActor, i.Target)] = SimClock.CurrentTime();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcmAll + 2]++; }
        }

        // `this` is the game's InteractionQueue. Every order that is added comes through here, so the type is asked first.
        public class PcmQueueHook
        {
            public bool AddHook(InteractionInstance entry, bool ForceNext)
            {
                if (!PcmReaction(entry)) return AddOrig(entry, ForceNext);
                if (PcmStops(entry)) return false;
                bool added = AddOrig(entry, ForceNext);
                if (added) PcmNote(entry);
                return added;
            }
            public bool AddOrig(InteractionInstance entry, bool ForceNext) { return false; } // receives InteractionQueue.AddInteraction
        }

        // ---- bathpick ------------------------------------------------------------------------------------------------------------

        static bool PcmDirty(Sim pet) { return pet.Motives != null && pet.Motives.GetValue(CommodityKind.Hygiene) <= Sim.PushBathOnLargeDog.kHygieneLevelToAllowAutonomousWash; }

        // Dirty, and free for a bath: the bath of a small pet itself asks neither for sleep nor for anything else.
        static bool PcmWash(Sim pet) { return PcmDirty(pet) && !(pet.CurrentInteraction is IPreventSocialization) && !PcmKeeps(pet, true); }

        static Sim PcmDirtiest(Sim actor)
        {
            Sim worst = null;
            foreach (Sim p in ((PcmPets)Bind(typeof(PcmPets), null, sPcmBathList))(actor))
                if (PcmWash(p) && (worst == null || p.Motives.GetValue(CommodityKind.Hygiene) < worst.Motives.GetValue(CommodityKind.Hygiene))) worst = p;
            return worst;
        }

        // By free will: is the bath refused because no pet needs one now? def: the game's BathePet.Definition.
        static bool PcmNoBath(Sim actor, object def)
        {
            try
            {
                Sim only = sPcmBathPet.GetValue(def) as Sim;
                if (only != null ? PcmWash(only) : PcmDirtiest(actor) != null) return false;
                return PcmBathCount();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcmBath + 2]++; return false; }
        }

        static bool PcmBathCount()
        {
            bool on = ShortcutOn("bathpick");
            PatchCounters()[on ? kPcmBath + 1 : kPcmBath]++;
            return on;
        }

        static void PcmPick(Bathtub.BathePet order)
        {
            try
            {
                if (!order.Autonomous || order.GetSelectedObject() != null || sPcmBathPet.GetValue(order.InteractionDefinition) != null) return;
                Sim pet = PcmDirtiest(order.Actor);
                if (pet == null || !PcmBathCount()) return;
                List<object> picked = new List<object>();
                picked.Add(pet);
                order.SelectedObjects = picked;  // as if it had been picked in the menu
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcmBath + 2]++; }
        }

        // The order on the small pet itself, by free will: a clean cat, or a pet that is asleep or busy with a need.
        static bool PcmNotNow(Sim pet)
        {
            try { return pet != null && !PcmWash(pet) && PcmBathCount(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcmBath + 2]++; return false; }
        }

        public class PcmTubHook
        {
            public bool TestHook(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !(isAutonomous && PcmNoBath(a, this));
            }
            public bool TestOrig(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Bathtub.BathePet.Definition.Test
        }

        public class PcmBathHook
        {
            public bool RunHook()
            {
                PcmPick((object)this as Bathtub.BathePet);
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Bathtub.BathePet.Run
        }

        public class PcmSmallHook
        {
            public bool TestHook(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback) && !(isAutonomous && PcmNotNow(target));
            }
            public bool TestOrig(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives PushBathOnSmallPet.Definition.Test
        }
    }
}
