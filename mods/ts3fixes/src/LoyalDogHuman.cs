using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // loyaldoghuman (tuning kLoyalDogHuman, ON by default, restores EA intent; docs/2563).
    //
    // [verified, decompiled FireSource+ReactToFire] TryLoyalDogSaving: a Loyal dog reacting to an indoor fire that is not a
    // burning Sim picks a random Sim from lot.GetObjectsInRoom<Sim>(fire room) with item != Actor && ChildOrAbove, barks at
    // it (Sim.DogBark) and, with chance kHumanFollowChance (0.9), sets it as PetRunAwayFromFire.SimToBeSaved, which pushes
    // Terrain.GoHere on that Sim and gives it the SavedByDogFromFire motive. GetObjectsInRoom<Sim> holds pets too and
    // ChildOrAbove passes puppies, kittens and adult pets, so with a cat or another dog in the room the Loyal dog can "save"
    // the pet and never alert the human. The tunable is named kHumanFollowChance and the motive is the human "saved by dog"
    // memory: EA meant a human.
    // Fix: the hook runs EA's steps with the room candidates limited to humans (IsHuman added to EA's filter). A burning Sim
    // as the fire object keeps EA's path. With no human in the room it returns false, as EA does for an empty list, and the
    // dog falls through to EA's ordinary fire reaction. EA's interactions, priority and chance are used as is.
    // All Sims (the dog's autonomous pick; the human gets the same queued GoHere EA gives it; not a teleport, a fake or a
    // save change; CLAUDE.md, docs/1024).
    //
    // Counters: [13530] rescue aimed at a human (the room had pets), [13531] no human in the room (EA would have picked a pet),
    // [13532] errors (EA's body runs).
    // Check: LoyalDogHumanChecks.cs.
    public static partial class Fixes
    {
        const int kLdhHuman = 13530, kLdhNoHuman = 13531, kLdhErrors = 13532;
        static readonly FieldInfo sLdhChance = typeof(FireSource.ReactToFire).GetField("kHumanFollowChance", BindingFlags.NonPublic | BindingFlags.Static);

        static void ApplyLoyalDogHuman()
        {
            if (!ShortcutOn("loyaldoghuman")) return;
            if (sLdhChance == null) { AppliedLog().Add("loyaldoghuman: ReactToFire.kHumanFollowChance not found, not patched"); return; }
            Patch(typeof(FireSource.ReactToFire), "TryLoyalDogSaving", typeof(LdhHook), "TryLoyalDogSavingHook", "TryLoyalDogSavingOrig");
        }

        // Pure (also used by the check): EA's candidate test plus the human test.
        internal static bool LdhCandidate(bool isActor, bool childOrAbove, bool human)
        {
            return !isActor && childOrAbove && human;
        }

        public class LdhHook
        {
            public bool TryLoyalDogSavingHook(GameObject fire)
            {
                if (!ShortcutOn("loyaldoghuman")) return TryLoyalDogSavingOrig(fire);
                int[] c = PatchCounters();
                Sim actor, sim = null;
                try
                {
                    object self = this;
                    actor = ((FireSource.ReactToFire)self).Actor;
                    if (actor == null || fire == null || fire is Sim) return TryLoyalDogSavingOrig(fire);  // EA's own path for a burning Sim
                    if (!actor.TraitManager.HasElement(TraitNames.LoyalPet) || fire.IsOutside) return false;
                    Lot lot = fire.LotCurrent;
                    if (lot == null) return false;
                    List<Sim> room = lot.GetObjectsInRoom<Sim>(fire.RoomId);
                    if (room == null) return false;
                    List<Sim> list = new List<Sim>();
                    bool pets = false;
                    foreach (Sim s in room)
                    {
                        if (s == null || s.SimDescription == null) continue;
                        if (LdhCandidate(s == actor, s.SimDescription.ChildOrAbove, s.IsHuman)) list.Add(s);
                        else if (s != actor && s.SimDescription.ChildOrAbove) pets = true;
                    }
                    if (list.Count == 0) { if (pets) c[kLdhNoHuman]++; return false; }
                    if (pets) c[kLdhHuman]++;
                    sim = RandomUtil.GetRandomObjectFromList(list);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLdhErrors]++; return TryLoyalDogSavingOrig(fire); }
                // EA's tail, unchanged
                InteractionInstance bark = Sim.DogBark.Singleton.CreateInstance(sim, actor, Fire.PetFireReactionPriority, true, false);
                bool ok = actor.InteractionQueue.PushAsContinuation(bark, true);
                if (ok)
                {
                    Fire.PetRunAwayFromFire run = Fire.PetRunAwayFromFire.Singleton.CreateInstance(fire, actor, Fire.PetFireReactionPriority, false, true) as Fire.PetRunAwayFromFire;
                    if (RandomUtil.RandomChance01((float)sLdhChance.GetValue(null))) run.SimToBeSaved = sim;
                    actor.InteractionQueue.PushAsContinuation(run, true);
                }
                return ok;
            }
            public bool TryLoyalDogSavingOrig(GameObject fire) { return false; } // receives FireSource+ReactToFire.TryLoyalDogSaving's original body
        }
    }
}
