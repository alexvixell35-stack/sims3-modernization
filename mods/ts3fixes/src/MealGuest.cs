using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12378. mealguestcancel [118861-118863, would / fixed / errors], ON: everybody who eats out with somebody gets an order that cannot be called
    // off, from its first minute on. EA locks these orders itself at 75 % of the meal (RestaurantInteraction.DisallowCancel), so they were meant to be open
    // until then; cinema and stadium push the same kind of order open. [verified, decompiled and IL]
    //
    // Second part: the host's meal is over and a guest is still on his way in. EA lets him walk in, turn round and come out. His order is called off.
    // #1977 hooks Cleanup of the guest's order, another method.
    public static partial class Fixes
    {
        const int kMgc = 118861;
        const BindingFlags kMgcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sMgcGuest = typeof(Restaurant).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatInRestaurantWith");  // internal
        static readonly Type sMgcDrinks = typeof(Restaurant).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.GetDrinks");  // internal
        static readonly FieldInfo sMgcMeal = sMgcGuest == null ? null : sMgcGuest.GetField("RestaurantInteraction", kMgcAll);

        static void ApplyMealGuest()
        {
            if (sMgcMeal == null || sMgcDrinks == null) { AppliedLog().Add("mealguestcancel: not found: EatInRestaurantWith.RestaurantInteraction or GetDrinks"); return; }
            Patch(sMgcGuest, "Init", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType() }, typeof(MgcGuestHook), "InitHook", "InitOrig");
            Patch(typeof(EatHere), "Cleanup", Type.EmptyTypes, typeof(MgcMealHook), "EndHook", "EndOrig");
            Patch(sMgcDrinks, "InRabbitHole", Type.EmptyTypes, typeof(MgcDrinksHook), "InsideHook", "InsideOrig");
        }

        static void MgcError(Exception e) { if (PatchCounters()[kMgc + 2]++ < 5) DiagLine("mealguestcancel: error " + e.GetType().Name + ": " + e.Message); }

        // Guests of a meal that is over who are not inside yet (StandardEntry comes right after the door).
        static void MgcSendBack()
        {
            try
            {
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                    foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                    {
                        if (i == null || !sMgcGuest.IsInstanceOfType(i) || i.StandardEntryCalled) continue;
                        IRestaurantInteraction meal = sMgcMeal.GetValue(i) as IRestaurantInteraction;
                        if (meal == null || !meal.DoneEating) continue;
                        if (!ShortcutOn("mealguestcancel")) { PatchCounters()[kMgc]++; continue; }
                        if (s.InteractionQueue.CancelInteraction(i.Id, ExitReason.CanceledByScript)) PatchCounters()[kMgc + 1]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MgcError(e); }
        }

        public class MgcGuestHook
        {
            public void InitHook(ref InteractionInstanceParameters parameters)
            {
                InitOrig(ref parameters);
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (i.CancellableByPlayer) return;
                    if (!ShortcutOn("mealguestcancel")) { PatchCounters()[kMgc]++; return; }
                    i.CancellableByPlayer = true;
                    PatchCounters()[kMgc + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MgcError(e); }
            }
            public void InitOrig(ref InteractionInstanceParameters parameters) { }
        }

        public class MgcMealHook
        {
            public void EndHook() { EndOrig(); MgcSendBack(); }
            public void EndOrig() { }
        }

        // Drinks have no Cleanup of their own; EA marks the end of the round at the end of this method.
        public class MgcDrinksHook
        {
            public bool InsideHook() { bool r = InsideOrig(); MgcSendBack(); return r; }
            public bool InsideOrig() { return false; }
        }

        static string MgcLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string s = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(s);
            return s;
        }

        // MealGuestCheck run: the hooks are in. result: the counters (also to ts3native.log).
        public static object MealGuestCheck(string what)
        {
            if (what == "result") return MgcLine("mealguestcancel", kMgc);
            int n = EpSwapCount(typeof(MgcGuestHook)) + EpSwapCount(typeof(MgcMealHook)) + EpSwapCount(typeof(MgcDrinksHook));
            return "mealguestcancel check: hooks " + n + " of 3; verdict: " + (n == 3 ? "OK" : "UNEXPECTED");
        }
    }
}
