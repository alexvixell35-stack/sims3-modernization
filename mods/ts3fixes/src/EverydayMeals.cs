using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // After the meal and at the dishes (docs/12375). Two switches, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   mealchatorder      [118761-118763] after a meal the Sim chose for himself, a waiting order of the player ends the
    //                      sitting-on for company
    //   dishwasherabsolve  [118764-118766] a finished wash in the dishwasher or the food synthesizer counts for a child or teen
    //                      in trouble, with the call EA makes at the sink
    //
    // PostureCastGuard.cs hooks EatHeldFood.Run, Batch589Logic.cs its Cleanup; no method has two hooks.
    public static partial class Fixes
    {
        const int kEvdMeal = 118761, kEvdWash = 118764;
        const BindingFlags kEvdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sEvdWait = typeof(EatHeldFood).GetMethod("WaitForOthersLoopCallback", kEvdAll);

        static void ApplyEverydayMeals()
        {
            if (sEvdWait != null)
            {
                ParameterInfo[] p = sEvdWait.GetParameters();
                Type[] t = new Type[p.Length];
                for (int i = 0; i < t.Length; i++) t[i] = p[i].ParameterType;
                Patch(typeof(EatHeldFood), "WaitForOthersLoopCallback", t, typeof(EvdMealHook), "WaitHook", "WaitOrig");
            }
            else AppliedLog().Add("mealchatorder: EA member not found");
            Patch(typeof(Dishwasher.UseDishwasher), "Run", Type.EmptyTypes, typeof(EvdWashHook), "DishHook", "DishOrig");
            Patch(typeof(FutureFoodSynthesizer.WashDishes), "Run", Type.EmptyTypes, typeof(EvdSynthHook), "SynHook", "SynOrig");
        }

        static bool EvdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        // Pure: an order of the player. EA sets the flag for everything picked in a menu and for a click on a moodlet, and copies it
        // to what such an order pushes. Orders that EA's code pushes with UserDirected priority don't have it.
        internal static bool EvdByPlayer(bool userFlag, bool autonomous, bool cancelled, bool sameGroup) { return userFlag && !autonomous && !cancelled && !sameGroup; }

        // Does an order of the player wait behind the meal?
        static bool EvdWaits(EatHeldFood meal)
        {
            Sim s = meal.InstanceActor;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i != meal && EvdByPlayer(i.GetInteractionParameters().UserDirected, i.Autonomous, i.Cancelled, i.GroupId == meal.GroupId)) return true;
            return false;
        }

        public class EvdMealHook
        {
            // EA asks here every 5 sim-minutes whether the others are gone or its 20 minutes are over, and ends the sitting-on with
            // Finished. The same end for a waiting order: what follows (plate, moodlets) is EA's normal end of the meal.
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool end = false;
                try { end = EvdWaits((EatHeldFood)(object)this) && EvdTry("mealchatorder", kEvdMeal); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvdMeal + 2]++; }
                if (!end) { WaitOrig(smc, ld); return; }
                ((EatHeldFood)(object)this).InstanceActor.AddExitReason(ExitReason.Finished);
                PatchCounters()[kEvdMeal + 1]++;
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // Pure: a wash that counts. The plate was in the hand, EA's order went to its end (it answers true only after it destroyed the plate)
        // and nobody cancelled (at the sink a cancel gives no credit either). Don't ask the plate: right after Destroy() it still says it exists.
        internal static bool EvdCounts(bool ran, bool held, bool cancelled) { return ran && held && !cancelled; }

        static GameObject EvdHeld(object order)
        {
            try
            {
                Sim s = ((InteractionInstance)order).InstanceActor;
                return s == null ? null : s.GetObjectInRightHand();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvdWash + 2]++; return null; }
        }

        static void EvdWashed(object order, GameObject held, bool ran)
        {
            try
            {
                Sim s = ((InteractionInstance)order).InstanceActor;
                if (s == null || s.HasBeenDestroyed || !EvdCounts(ran, held != null, s.HasExitReason(ExitReason.Canceled))) return;
                // no record = never in trouble; EA would only make an empty one
                if (!s.CanBePunished || s.Punishment == null || Punishment.GetTroublePointsForSim(s) <= 0f && !s.Punishment.IsBeingPunished()) return;
                if (!EvdTry("dishwasherabsolve", kEvdWash)) return;
                Punishment.ApplyAbsolvingActionToSim(s, Punishment.AbsolvingActionType.DoingDishes);
                PatchCounters()[kEvdWash + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEvdWash + 2]++; }
        }

        public class EvdWashHook
        {
            public bool DishHook()
            {
                GameObject held = EvdHeld(this);
                bool ok = DishOrig();
                EvdWashed(this, held, ok);
                return ok;
            }
            public bool DishOrig() { return false; }
        }

        public class EvdSynthHook
        {
            public bool SynHook()
            {
                GameObject held = EvdHeld(this);
                bool ok = SynOrig();
                EvdWashed(this, held, ok);
                return ok;
            }
            public bool SynOrig() { return false; }
        }

        // Harness checks: "run" the pure rows and the hooks, "result" the counters (also to ts3native.log).
        public static object MealchatorderCheck(string what)
        {
            return EvdCheck("mealchatorder", what, kEvdMeal, sEvdWait != null && EvdByPlayer(true, false, false, false) && !EvdByPlayer(false, false, false, false)
                && !EvdByPlayer(true, true, false, false) && !EvdByPlayer(true, false, true, false) && !EvdByPlayer(true, false, false, true));
        }
        public static object DishwasherabsolveCheck(string what)
        {
            return EvdCheck("dishwasherabsolve", what, kEvdWash, EvdCounts(true, true, false) && !EvdCounts(false, true, false) && !EvdCounts(true, false, false)
                && !EvdCounts(true, true, true));
        }

        static object EvdCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
