using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // One fact kept in two places, or one record for everybody (docs/12755). Three switches, all ON by default. No tuning value changes. [verified, decompiled]
    //
    //   roommatestays [125040-125042] RoommateManager.AddRoommate puts a roommate on its list and marks him "never selectable". The ways back from death
    //                 (ReapSoul.EventCallbackResurrectSim, Urnstone.KillSim.Cleanup) take the mark off and leave the list, so he counts as a played Sim. After EA's
    //                 code the mark is set again; RoommateManager.FixUp (world load) does it for everybody on the list.
    //   ownsnack      [125050-125052] MiniFridge.HaveSnack.ConfigureInteraction writes the drawn snack into the one definition of all orders a Sim makes himself;
    //                 Run reads it after the line and the walk. The order gets its own copy before the draw.
    //   ownbowl       [125060-125062] PetBowl.FeedPet.FeedOwnerDefinition.Test writes the pet into the one definition of all bowls; FeedPet.Run reads it after the
    //                 bowl is full. The order gets its own copy, with the owner of its bowl, when Run starts.
    //
    // Counters are would (switch off) / done / errors. The copies are EA's own classes, so a save keeps them as it keeps a menu order.
    public static partial class Fixes
    {
        const int kObwMate = 125040, kObwSnack = 125050, kObwBowl = 125060;
        const BindingFlags kObwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sObwSnackDef = typeof(MiniFridge.HaveSnack).GetNestedType("Definition", kObwAll), sObwFeedDef = typeof(PetBowl.FeedPet).GetNestedType("FeedOwnerDefinition", kObwAll);
        static readonly FieldInfo sObwPet = sObwFeedDef == null ? null : sObwFeedDef.GetField("PetToFeed", kObwAll), sObwPairDef = typeof(InteractionObjectPair).GetField("mInteraction", kObwAll);
        static readonly MethodInfo sObwClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyOwnBowl()
        {
            Patch(typeof(GrimReaperSituation.ReapSoul), "EventCallbackResurrectSim", Type.EmptyTypes, typeof(ObwReapHook), "BackHook", "BackOrig");
            Patch(typeof(Urnstone.KillSim), "Cleanup", Type.EmptyTypes, typeof(ObwKillHook), "EndHook", "EndOrig");
            Patch(typeof(RoommateManager), "FixUp", Type.EmptyTypes, typeof(ObwLoadHook), "LoadHook", "LoadOrig");
            if (sObwClone == null || sObwPairDef == null) { AppliedLog().Add("ownsnack, ownbowl: not found: Object.MemberwiseClone or InteractionObjectPair.mInteraction"); return; }
            if (sObwSnackDef == null) AppliedLog().Add("ownsnack: not found: MiniFridge.HaveSnack.Definition");
            else Patch(typeof(MiniFridge.HaveSnack), "ConfigureInteraction", Type.EmptyTypes, typeof(ObwSnackHook), "DrawHook", "DrawOrig");
            if (sObwPet == null) AppliedLog().Add("ownbowl: not found: PetBowl.FeedPet.FeedOwnerDefinition.PetToFeed");
            else Patch(typeof(PetBowl.FeedPet), "Run", Type.EmptyTypes, typeof(ObwFeedHook), "FeedHook", "FeedOrig");
        }

        static bool ObwTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        // ---- roommatestays -----------------------------------------------------------------------------------------------

        // Pure (also used by the check): a roommate of the played family who is alive and has lost the mark.
        static bool ObwLost(bool onList, bool inFamily, bool alive, bool mark, bool played) { return onList && inFamily && alive && !mark && !played; }

        static void ObwMark(SimDescription d)
        {
            try
            {
                RoommateManager r = Household.RoommateManager;
                if (d == null || r == null || d.IsNeverSelectable) return;
                // the Sim the player controls right now is left alone
                bool played = d.CreatedSim != null && d.CreatedSim == Sim.ActiveActor;
                if (!ObwLost(r.IsNPCRoommate(d), d.Household != null && d.Household == Household.ActiveHousehold, !d.IsDead && !d.IsGhost, d.IsNeverSelectable, played)) return;
                if (!ObwTry("roommatestays", kObwMate)) return;
                d.IsNeverSelectable = true;
                PatchCounters()[kObwMate + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kObwMate + 2]++; }
        }

        static void ObwMarkAll()
        {
            try
            {
                if (Household.ActiveHousehold == null || Household.RoommateManager == null) return;
                foreach (SimDescription d in new List<SimDescription>(Household.ActiveHousehold.SimDescriptions)) ObwMark(d);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kObwMate + 2]++; }
        }

        static void ObwBackAlive(object self)
        {
            GrimReaperSituation.ReapSoul r = self as GrimReaperSituation.ReapSoul;
            if (r != null && r.Target != null) ObwMark(r.Target.SimDescription);
        }

        public class ObwReapHook
        {
            public void BackHook()
            {
                BackOrig();
                ObwBackAlive(this);
            }
            public void BackOrig() { } // receives GrimReaperSituation.ReapSoul.EventCallbackResurrectSim
        }

        public class ObwKillHook
        {
            public void EndHook()
            {
                EndOrig();
                ObwKilled(this);
            }
            public void EndOrig() { } // receives Urnstone.KillSim.Cleanup
        }

        static void ObwKilled(object self)
        {
            Urnstone.KillSim k = self as Urnstone.KillSim;
            if (k != null && k.CancelDeath && k.InstanceActor != null) ObwMark(k.InstanceActor.SimDescription);
        }

        public class ObwLoadHook
        {
            public void LoadHook()
            {
                LoadOrig();
                ObwMarkAll();  // without University Life EA has just taken everybody off the list
            }
            public void LoadOrig() { } // receives RoommateManager.FixUp
        }

        // ---- ownsnack, ownbowl ---------------------------------------------------------------------------------------------

        // Gives this order a copy of the definition it shares with all others. Callbacks and tuning of the order stay (EA's own Clone of the pair).
        static InteractionDefinition ObwOwn(InteractionInstance i)
        {
            InteractionObjectPair pair = (InteractionObjectPair)i.InteractionObjectPair.Clone();
            InteractionDefinition own = (InteractionDefinition)sObwClone.Invoke(pair.InteractionDefinition, null);
            sObwPairDef.SetValue(pair, own);
            i.InteractionObjectPair = pair;
            return own;
        }

        static void ObwSnackOwn(object self)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)self;
                if (!i.Autonomous && !i.AutoSolve || i.InteractionDefinition == null || i.InteractionDefinition.GetType() != sObwSnackDef || !ObwTry("ownsnack", kObwSnack)) return;
                ObwOwn(i);
                PatchCounters()[kObwSnack + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kObwSnack + 2]++; }
        }

        public class ObwSnackHook
        {
            public void DrawHook()
            {
                ObwSnackOwn(this);
                DrawOrig();
            }
            public void DrawOrig() { } // receives MiniFridge.HaveSnack.ConfigureInteraction
        }

        static void ObwBowlOwn(object self)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)self;
                if (i.Autonomous || i.InteractionDefinition == null || i.InteractionDefinition.GetType() != sObwFeedDef) return;  // on his own EA asks the bowl
                PetBowl bowl = i.Target as PetBowl;
                if (bowl == null || bowl.Owner == null || !ObwTry("ownbowl", kObwBowl)) return;
                sObwPet.SetValue(ObwOwn(i), bowl.Owner);
                PatchCounters()[kObwBowl + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kObwBowl + 2]++; }
        }

        public class ObwFeedHook
        {
            public bool FeedHook()
            {
                ObwBowlOwn(this);
                return FeedOrig();
            }
            public bool FeedOrig() { return false; } // receives PetBowl.FeedPet.Run
        }
    }
}
