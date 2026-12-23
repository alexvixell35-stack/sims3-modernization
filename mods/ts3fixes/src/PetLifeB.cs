using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12361: everyday life of pets, second part. Read per call; the hooks always go in.
    // [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   birdeatennotice   [118341-118343] ON  a caged bird a cat catches and eats gets EA's death message, a large one EA's event
    //   petwatchpriority  [118344-118346] ON  "watch and laugh" at a pet doesn't break off a Sim who eats, uses the toilet, washes or sleeps by itself
    public static partial class Fixes
    {
        const int kPlfbBird = 118341, kPlfbWatch = 118344;

        static bool PlfbCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void PlfbError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyPetLifeB()
        {
            Patch(typeof(BirdCage.Attack), "CatSwipesAtBirdCallback", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(PlfbBirdHook), "Hook", "Orig");
            Type[] enter = { typeof(Sim), typeof(ReactionBroadcaster) };
            Type toy = typeof(CatToy).GetNestedType("PlayAndHuntToy", BindingFlags.Public | BindingFlags.NonPublic);  // private
            if (toy == null) AppliedLog().Add("petwatchpriority: CatToy.PlayAndHuntToy not found, not patched");
            else Patch(toy, "OnEnterWatchPetBroadcaster", enter, typeof(PlfbToyHook), "Hook", "Orig");
            Patch(typeof(CatJungleGym), "OnEnterWatchPetBroadcaster", enter, typeof(PlfbGymHook), "Hook", "Orig");
            Patch(typeof(PetSingAlong), "OnEnterLaughAtPetBroadcaster", enter, typeof(PlfbSingHook), "Hook", "Orig");
            Patch(typeof(Sim), "OnEnterPlayHaveFunWatchBroadcaster", enter, typeof(PlfbFunHook), "Hook", "Orig");
        }

        // ---- birdeatennotice: Bird.FinalizeDeath without its state change (the cat's animation holds the bird) and without the mourning
        // (Mourn.Run asks for the dead bird in the cage, and this one is gone half a second later).

        public class PlfbBirdHook  // `this` is the Attack
        {
            public void Hook(StateMachineClient smc, IEvent evt)
            {
                BirdCage cage = null;
                Bird bird = null;
                try
                {
                    cage = ((BirdCage.Attack)(object)this).Target;
                    bird = cage != null ? cage.Pet as Bird : null;
                    if (bird != null && bird.IsDead) bird = null;
                }
                catch (Exception e) { bird = null; PlfbError("birdeatennotice", kPlfbBird, e); }
                Orig(smc, evt);
                try { if (bird != null && bird.IsDead && PlfbCase("birdeatennotice", kPlfbBird)) PlfbTell(bird, cage); }
                catch (Exception e) { PlfbError("birdeatennotice", kPlfbBird, e); }
            }
            public void Orig(StateMachineClient smc, IEvent evt) { }  // receives BirdCage.Attack.CatSwipesAtBirdCallback
        }

        static void PlfbTell(Bird bird, BirdCage cage)
        {
            Sim player = PlumbBob.SelectedActor;
            bool named = bird.NameComponent != null && !string.IsNullOrEmpty(bird.NameComponent.Name);
            if (player != null)
                player.ShowTNSAndPlayStingIfSelectable(Localization.LocalizeString(named ? "Gameplay/Objects/MinorPetTerrarium:DeathTNS" : "Gameplay/Objects/MinorPetTerrarium:DeathTNSNoName",
                    bird.GetLocalizedSpecies(false), bird.GetLocalizedName()), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, bird.ObjectId, "sting_minor_pet_death");
            if (bird.Data.MinorPetType != MinorPetTypes.BirdLarge) return;
            Lot home = bird.GetOwnerLot() ?? cage.GetOwnerLot() ?? cage.LotCurrent;
            if (home == null || home.Household == null) return;
            foreach (Sim s in new List<Sim>(home.Household.Sims))
                EventTracker.SendEvent(new MinorPetEvent(EventTypeId.kLargeBirdDied, s, bird, MinorPetTypes.BirdLarge));
        }

        // ---- petwatchpriority: EA pushes the reaction at a player order's level, which breaks off every action below it

        // Pure: does this action look after the body? The output says which need, the class name leaves out cooking, shopping and play.
        internal static bool PlfbBody(string name, bool sleeps, bool bladder, bool hygiene, bool hunger)
        {
            return sleeps || bladder && PlfbHas(name, "Toilet", "Urinal", "Potty", "Thone", "Bathroom")
                || hygiene && PlfbHas(name, "Shower", "Bath", "Wash", "BrushTeeth", "Cleanse") || hunger && PlfbHas(name, "Eat");
        }

        static bool PlfbHas(string name, params string[] parts)
        {
            foreach (string p in parts) if (name.IndexOf(p, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // Pure: would EA's push break it off? A player's order has the same level and stays; MustRun stays too.
        internal static bool PlfbBreaks(bool autonomous, bool mustRun, int level) { return autonomous && !mustRun && level < (int)InteractionPriorityLevel.UserDirected; }

        // True: leave this Sim alone. Counted per Sim met, before EA's own chance is drawn.
        static bool PlfbLeave(Sim s)
        {
            try
            {
                InteractionInstance i = s != null ? s.CurrentInteraction : null;
                if (i == null || !PlfbBreaks(i.Autonomous, i.MustRun, (int)i.GetPriority().Level)) return false;
                bool body = s.IsSleeping || i is ISleeping;
                for (Type t = i.GetType(); !body && t != null && t != typeof(InteractionInstance); t = t.BaseType)  // a mod's subclass counts as EA's
                    body = PlfbBody(t.Name, false, i.HasCommodityUpdate(CommodityKind.Bladder), i.HasCommodityUpdate(CommodityKind.Hygiene), i.HasCommodityUpdate(CommodityKind.Hunger));
                return body && PlfbCase("petwatchpriority", kPlfbWatch);
            }
            catch (Exception e) { PlfbError("petwatchpriority", kPlfbWatch, e); return false; }
        }

        public class PlfbToyHook
        {
            public void Hook(Sim s, ReactionBroadcaster b) { if (!PlfbLeave(s)) Orig(s, b); }
            public void Orig(Sim s, ReactionBroadcaster b) { }  // receives CatToy.PlayAndHuntToy.OnEnterWatchPetBroadcaster
        }

        public class PlfbGymHook
        {
            public void Hook(Sim s, ReactionBroadcaster b) { if (!PlfbLeave(s)) Orig(s, b); }
            public void Orig(Sim s, ReactionBroadcaster b) { }  // receives CatJungleGym.OnEnterWatchPetBroadcaster
        }

        public class PlfbSingHook
        {
            public void Hook(Sim s, ReactionBroadcaster b) { if (!PlfbLeave(s)) Orig(s, b); }
            public void Orig(Sim s, ReactionBroadcaster b) { }  // receives PetSingAlong.OnEnterLaughAtPetBroadcaster
        }

        public class PlfbFunHook
        {
            public void Hook(Sim s, ReactionBroadcaster b) { if (!PlfbLeave(s)) Orig(s, b); }
            public void Orig(Sim s, ReactionBroadcaster b) { }  // receives Sim.OnEnterPlayHaveFunWatchBroadcaster
        }
    }
}
