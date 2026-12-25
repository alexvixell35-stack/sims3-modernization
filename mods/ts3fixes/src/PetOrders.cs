using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12316: four pet orders that ended without a word. All ON by default, read per call. [verified, decompiled]
    //
    // borrowhorse: "Ask Permission to Ride" was offered on a pregnant horse of another family, which nobody may mount. The follow-up order
    //   was refused in silence, or, with a second horse there, the borrow began and mounting was refused. EA's Mount hides itself on a pregnant
    //   horse without a text, so this order does too, and no borrow starts for one. The nearest family member is asked; one who swims in
    //   a pool can't be (EA's test of the follow-up order): the nearest other one is taken. Only swimmers there: EA's own "nobody to ask" text.
    // guardasleep: "Guard" on an object listed sleeping pets; EA's order to the pet itself is hidden for a sleeper. Not listed any more.
    // guardhouseroute: a walk to the front door that breaks off leaves RouteFailed standing and the guard loop ends before its first round.
    //   Cleared before the loop, as in EA's "Guard object". Every other reason to stop (a cancel) stays; the loop ends by EA's own guard time.
    // lureempty: a cat in its bag was offered "Lure..." with nobody else of the family on the lot. EA's list is not empty then: its age test is
    //   true for a grown pet too, so the one it offers to lure is the cat itself. Offered now only with somebody else to lure: on the lot,
    //   a child or older, in the bag's and the cat's household.
    // Counters: borrowhorse [116783] pregnant horse offered (off), [116784] not offered, [116785] errors, [116786] swimmer would be asked (off),
    //   [116787] another one asked, [116788] only swimmers there, [116789] borrow not started; guardasleep [116790] sleepers listed (off), [116791] left out,
    //   [116792] errors; guardhouseroute [116795] mark left (off), [116796] cleared, [116797] errors, [116798] cleared with another reason to stop
    //   standing; lureempty [116800] offered (off), [116801] not offered, [116802] errors.
    public static partial class Fixes
    {
        const int kPorHorseWould = 116783, kPorHorseFixed = 116784, kPorHorseErr = 116785, kPorSwimWould = 116786, kPorSwimFixed = 116787, kPorSwimOnly = 116788, kPorNoBorrow = 116789;
        const int kPorSleepWould = 116790, kPorSleepFixed = 116791, kPorSleepErr = 116792;
        const int kPorDoorWould = 116795, kPorDoorFixed = 116796, kPorDoorErr = 116797, kPorDoorOther = 116798;
        const int kPorLureWould = 116800, kPorLureFixed = 116801, kPorLureErr = 116802;

        // Nothing may leave this step: an exception here would keep every later fix out
        static void ApplyPetOrders()
        {
            try { ApplyPetOrderHooks(); }
            catch (Exception e) { AppliedLog().Add("petorders: " + e.Message); }
        }

        static void ApplyPetOrderHooks()
        {
            const BindingFlags nested = BindingFlags.NonPublic | BindingFlags.Public;
            Type ask = typeof(BorrowHorseSituation.AskForPermissionToRideHorse), askDef = ask.GetNestedType("Definition", nested);
            if (askDef == null) AppliedLog().Add("borrowhorse: EA class not found, not patched");
            else
            {
                Patch(askDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PorAskHook), "Hook", "Orig");
                Patch(ask, "GetClosestSimInHorseHousehold", new Type[] { typeof(Sim), typeof(Sim) }, typeof(PorClosestHook), "Hook", "Orig");
                Patch(typeof(BorrowHorseSituation), "Create", new Type[] { typeof(Sim), typeof(Sim) }, typeof(PorBorrowHook), "Hook", "Orig");
            }
            Type guard = typeof(PetGuardSitutation.CommandToGuardObject).GetNestedType("Definition", nested);
            if (guard == null) AppliedLog().Add("guardasleep: EA class not found, not patched");
            else Patch(guard, "GetPetsThatCanGuard", new Type[] { typeof(Sim), typeof(GameObject) }, typeof(PorGuardHook), "Hook", "Orig");
            Patch(typeof(PetGuardSitutation.GuardTheHouse), "RouteToFrontDoor", Type.EmptyTypes, typeof(PorDoorHook), "Hook", "Orig");
            Type lure = typeof(KittyBag.LureMultiSimsToBag).GetNestedType("Definition", nested);
            if (lure == null) AppliedLog().Add("lureempty: EA class not found, not patched");
            else Patch(lure, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(KittyBag), typeof(List<InteractionObjectPair>) }, typeof(PorLureHook), "Hook", "Orig");
        }

        // ---- borrowhorse
        static bool PorPregnant(Sim horse) { return horse != null && horse.SimDescription != null && horse.SimDescription.IsPregnant; }

        public class PorAskHook
        {
            public bool Hook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool offered = Orig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try
                {
                    // also when EA greys it out: the reason shown would be another one than the horse's
                    if ((!offered && greyedOutTooltipCallback == null) || !PorPregnant(target)) return offered;
                    if (!ShortcutOn("borrowhorse")) { if (offered) PatchCounters()[kPorHorseWould]++; return offered; }
                    greyedOutTooltipCallback = null;
                    PatchCounters()[kPorHorseFixed]++;
                    return false;
                }
                catch (Exception) { PatchCounters()[kPorHorseErr]++; }
                return offered;
            }
            public bool Orig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // AskForPermissionToRideHorse+Definition.Test
        }

        public class PorClosestHook
        {
            public static Sim Hook(Sim rider, Sim horse)
            {
                Sim nearest = Orig(rider, horse);
                try
                {
                    if (nearest == null || !(nearest.Posture is SwimmingInPool)) return nearest;
                    if (!ShortcutOn("borrowhorse")) { PatchCounters()[kPorSwimWould]++; return nearest; }
                    Sim other = null;
                    float best = float.MaxValue;
                    foreach (Sim s in horse.Household.Sims)
                    {
                        if (s.LotCurrent != horse.LotCurrent || !s.SimDescription.TeenOrAbove || s.Posture is SwimmingInPool) continue;
                        float d = rider.GetDistanceToObjectSquared(s);
                        if (d < best) { best = d; other = s; }
                    }
                    PatchCounters()[other != null ? kPorSwimFixed : kPorSwimOnly]++;
                    return other;
                }
                catch (Exception) { PatchCounters()[kPorHorseErr]++; }
                return nearest;
            }
            public static Sim Orig(Sim rider, Sim horse) { return null; } // AskForPermissionToRideHorse.GetClosestSimInHorseHousehold
        }

        // The last gate: a horse that became pregnant while the order waited. EA's three callers don't use the result.
        public class PorBorrowHook
        {
            public static BorrowHorseSituation Hook(Sim rider, Sim horse)
            {
                try { if (PorPregnant(horse) && ShortcutOn("borrowhorse")) { PatchCounters()[kPorNoBorrow]++; return null; } }
                catch (Exception) { PatchCounters()[kPorHorseErr]++; }
                return Orig(rider, horse);
            }
            public static BorrowHorseSituation Orig(Sim rider, Sim horse) { return null; } // BorrowHorseSituation.Create
        }

        // ---- guardasleep
        public class PorGuardHook
        {
            public static List<Sim> Hook(Sim actor, GameObject target)
            {
                List<Sim> pets = Orig(actor, target);
                try
                {
                    bool on = ShortcutOn("guardasleep");
                    for (int i = pets.Count - 1; i >= 0; i--)
                    {
                        if (!pets[i].IsSleeping) continue;
                        if (on) pets.RemoveAt(i);  // EA makes the list anew for each call
                        PatchCounters()[on ? kPorSleepFixed : kPorSleepWould]++;
                    }
                }
                catch (Exception) { PatchCounters()[kPorSleepErr]++; }
                return pets;
            }
            public static List<Sim> Orig(Sim actor, GameObject target) { return null; } // CommandToGuardObject+Definition.GetPetsThatCanGuard
        }

        // ---- guardhouseroute
        // Apart from the hook so that the forced repro can ask it without a walk
        public class PorDoor
        {
            internal static void Step(PetGuardSitutation.GuardTheHouse g, bool there)
            {
                try
                {
                    // before the loop only: inside it EA clears the mark itself at the end of each round
                    if (there || g.StandardEntryCalled || !g.Actor.HasExitReason(ExitReason.RouteFailed)) return;
                    if (!ShortcutOn("guardhouseroute")) { PatchCounters()[kPorDoorWould]++; return; }
                    g.Actor.RemoveExitReason(ExitReason.RouteFailed);
                    PatchCounters()[g.Actor.HasExitReason(ExitReason.Default) ? kPorDoorOther : kPorDoorFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPorDoorErr]++; }
            }
        }

        public class PorDoorHook
        {
            public bool Hook()
            {
                bool there = Orig();
                PorDoor.Step((PetGuardSitutation.GuardTheHouse)(object)this, there);
                return there;
            }
            public bool Orig() { return false; } // GuardTheHouse.RouteToFrontDoor
        }

        // ---- lureempty
        // not the cat itself: EA's age test is true for a grown pet too, so EA offers to lure the cat into its own bag
        static bool PorCanLure(Sim cat, KittyBag bag)
        {
            foreach (Sim s in bag.LotCurrent.GetSims())
                if (s != cat && s.SimDescription.ChildOrAbove && s.Household == cat.Household && bag.SimIsInOwnerHousehold(s)) return true;
            return false;
        }

        public class PorLureHook
        {
            public void Hook(InteractionObjectPair iop, Sim actor, KittyBag target, List<InteractionObjectPair> results)
            {
                try
                {
                    // out of the bag EA's test hides the entry anyway
                    if (actor != null && target != null && actor.Posture is CatInBagPosture && !PorCanLure(actor, target))
                    {
                        if (ShortcutOn("lureempty")) { PatchCounters()[kPorLureFixed]++; return; }
                        PatchCounters()[kPorLureWould]++;
                    }
                }
                catch (Exception) { PatchCounters()[kPorLureErr]++; }
                Orig(iop, actor, target, results);
            }
            public void Orig(InteractionObjectPair iop, Sim actor, KittyBag target, List<InteractionObjectPair> results) { } // LureMultiSimsToBag+Definition.AddInteractions
        }
    }
}
