using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12361: a caged bird a cat catches and eats. Read per call; the hook always goes in.
    // [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   birdeatennotice   [118341-118343] ON  a caged bird a cat catches and eats gets EA's death message, a large one EA's event
    public static partial class Fixes
    {
        const int kPlfbBird = 118341;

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
    }
}
