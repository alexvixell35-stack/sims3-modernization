using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Somebody called off stays on a followers list that is used later (docs/12285). Both ON by default. No tuning value and no price changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   babymachineleft [116163-116165] the partner who no longer takes part in the baby machine is not taken home, and nobody waits for him
    //   mealguestleft   [116166-116168] a guest whose order at the restaurant has ended before the meal is not fed from afar
    //
    // Who still walks there, or has something else to do first, keeps his order in his queue: he takes part, as for EA.
    public static partial class Fixes
    {
        const int kCloBaby = 116163, kCloMeal = 116166;
        const BindingFlags kCloAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sCloPartner = typeof(Hospital.CreateBabyWith).GetField("mTargetDescription", kCloAll);
        static readonly FieldInfo sCloMade = typeof(Hospital.CreateBabyWith).GetField("mBabyIsMade", kCloAll);
        static readonly FieldInfo sCloGuests = typeof(RabbitHole.RabbitHoleInteraction<Sim, Restaurant>).GetField("mSimFollowers", kCloAll);
        // internal in EA's assembly
        static readonly Type sCloEat = typeof(Restaurant).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatInRestaurantWith");
        static readonly FieldInfo sCloMealOf = sCloEat == null ? null : sCloEat.GetField("RestaurantInteraction", kCloAll);

        static void ApplyCalledOff()
        {
            if (ShortcutOn("babymachineleft"))
            {
                if (sCloPartner == null || sCloMade == null) AppliedLog().Add("babymachineleft: not found: Hospital.CreateBabyWith.mTargetDescription or mBabyIsMade");
                else Patch(typeof(Hospital.CreateBabyWith), "InRabbitHole", Type.EmptyTypes, typeof(CloMachineHook), "InsideHook", "InsideOrig");
            }
            if (ShortcutOn("mealguestleft"))
            {
                if (sCloGuests == null || sCloMealOf == null) AppliedLog().Add("mealguestleft: not found: RabbitHoleInteraction.mSimFollowers or EatInRestaurantWith.RestaurantInteraction");
                else Patch(sCloEat, "Cleanup", Type.EmptyTypes, typeof(CloGuestHook), "EndHook", "EndOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A made baby has two parents, whatever happened since: EA's way home. Without one the partner comes along only if his order still stands.
        internal static bool CloLeft(bool babyMade, bool order, bool calledOff) { return !babyMade && (!order || calledOff); }

        // The guest's order has ended for good while the host still eats. EA puts an order it only interrupted back into the queue.
        internal static bool CloGone(bool mealOver, bool comesBack) { return !mealOver && !comesBack; }

        static void CloError(int slot, string sw, Exception e)
        {
            int[] c = PatchCounters();
            if (c[slot]++ < 5) DiagLine(sw + ": " + e.GetType().Name + ": " + e.Message);
        }

        // ---- babymachineleft --------------------------------------------------------------------------------------------------

        static void CloMachineEnd(Hospital.CreateBabyWith order)
        {
            try
            {
                List<Sim> list = order.SimFollowers;
                SimDescription d = SimDescription.Find((ulong)sCloPartner.GetValue(order));
                Sim s = d == null ? null : d.CreatedSim;
                if (list == null || s == null || s.InteractionQueue == null || !list.Contains(s)) return;
                bool has = false, off = false;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    if (i is Hospital.BeForcedToMakeBabyWith) { has = true; off = i.Cancelled; break; }
                if (!CloLeft((bool)sCloMade.GetValue(order), has, off)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("babymachineleft")) { c[kCloBaby]++; return; }
                list.Remove(s);
                // AfterExitingRabbitHole first waits until this Sim is in no building; the partner may be at work until the evening.
                // With no baby made it needs him for nothing else, nor does Cleanup when his order is gone.
                if (!has) sCloPartner.SetValue(order, order.Actor.SimDescription.SimDescriptionId);
                c[kCloBaby + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CloError(kCloBaby + 2, "babymachineleft", e); }
        }

        public class CloMachineHook
        {
            public bool InsideHook()
            {
                bool made = InsideOrig();
                CloMachineEnd((Hospital.CreateBabyWith)(object)this);
                return made;
            }
            public bool InsideOrig() { return false; }
        }

        // ---- mealguestleft ----------------------------------------------------------------------------------------------------

        static void CloGuestEnd(InteractionInstance order)
        {
            try
            {
                IRestaurantInteraction meal = sCloMealOf.GetValue(order) as IRestaurantInteraction;
                Sim s = order.InstanceActor;
                if (meal == null || s == null || !CloGone(meal.DoneEating, order.ShouldReenque && !order.Cancelled)) return;
                List<Sim> list = sCloGuests.GetValue(meal) as List<Sim>;
                if (list == null || !list.Contains(s)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("mealguestleft")) { c[kCloMeal]++; return; }
                // a new list: EA may be walking through the old one (it gives out the orders in such a loop)
                List<Sim> rest = new List<Sim>(list);
                rest.Remove(s);
                // the child in his arms is on the list in its own name
                if (s.CarryingChildPosture != null) rest.Remove(s.CarryingChildPosture.Child);
                sCloGuests.SetValue(meal, rest);
                c[kCloMeal + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CloError(kCloMeal + 2, "mealguestleft", e); }
        }

        public class CloGuestHook
        {
            public void EndHook() { CloGuestEnd((InteractionInstance)(object)this); EndOrig(); }
            public void EndOrig() { }
        }
    }
}
