using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // seateatstand (tuning kSeatEatStand, default off; docs/2077). EA bug [verified, decompiled; player report 12-17: "ate a
    // life fruit sitting and after that his animation did a weird slide back on the couch"]: eating a raw ingredient from
    // the inventory while seated runs Ingredient.GetEatIngredientSMC (and PlantableNonIngredient.GetEatNonIngredientSMC,
    // PoisonedApple's copy). Those set the jazz parameters standing / diningChair / barStool only: a sofa, loveseat or living
    // chair (SitStyle.Living) gets diningChair=true, so the Sim plays the upright dining-chair eat and slides back into the
    // sofa pose at the end. EA has no living-seat eat animation.
    // Fix: in the seated inventory branch, on a seat that is neither a dining chair nor a stool (SeatEatStandCore.Seat), the
    // interaction takes EA's own non-inventory branch of the same method: ChildUtils.SetPosturePrecondition(Standing) and
    // InteractionQueue.PushAsContinuation(this). The Sim stands up through EA's posture transition and the continuation runs
    // EA's standing inventory eat. No new animation data. Three hooks, same shape: Ingredient's Eat.RunInternal(bool),
    // PlantableNonIngredient+Eat.RunInternal(bool), PoisonedApple+PoisonedAppleEat.RunBodyForEat(bool).
    // Every Sim (EA bug fix; no teleport, fake or save change). Counters [9900] stood up, [9901] would stand (switch off),
    // [9902] errors (EA's code ran), [9903] spare.
    public static partial class Fixes
    {
        static void ApplySeatEatStand()
        {
            Type ing = typeof(Ingredient).Assembly.GetType("Sims3.Gameplay.Objects.FoodObjects.Eat");
            Type pni = typeof(PlantableNonIngredient).GetNestedType("Eat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Type apple = typeof(PoisonedApple.PoisonedAppleEat);
            if (ing == null) AppliedLog().Add("seateatstand: Sims3.Gameplay.Objects.FoodObjects.Eat not found");
            else Patch(ing, "RunInternal", new Type[] { typeof(bool) }, typeof(SesIngredientHook), "RunHook", "RunOrig");
            if (pni == null) AppliedLog().Add("seateatstand: PlantableNonIngredient+Eat not found");
            else Patch(pni, "RunInternal", new Type[] { typeof(bool) }, typeof(SesPlantableHook), "RunHook", "RunOrig");
            Patch(apple, "RunBodyForEat", new Type[] { typeof(bool) }, typeof(SesAppleHook), "RunHook", "RunOrig");
        }

        // true = the stand-up continuation was pushed (the caller returns true, as EA's own branch does)
        static bool SesStand(InteractionInstance ii, bool fromInventory)
        {
            try
            {
                Sim a = ii != null ? ii.InstanceActor : null;
                if (!fromInventory || a == null || a.Posture == null) return false;
                bool sitting = a.Posture.Satisfies(CommodityKind.Sitting, a);  // EA's IsSitting
                if (!sitting) return false;
                SittingPosture sp = a.Posture as SittingPosture;
                SitData sd = sp != null ? sp.Part.Target : null;
                int style = sd != null ? (int)sd.SitStyle : -1;
                int seat = SeatEatStandCore.Seat(true, style, a.Posture.Container is IChairBarStool);
                int v = SeatEatStandCore.Decide(true, seat, a.GetObjectInRightHand() != null, ShortcutOn("seateatstand"));
                if (v == SeatEatStandCore.kWould) { PatchCounters()[9901]++; return false; }
                if (v != SeatEatStandCore.kStand) return false;
                ChildUtils.SetPosturePrecondition(ii, CommodityKind.Standing);  // EA's non-inventory branch, same method
                a.InteractionQueue.PushAsContinuation(ii, false);
                PatchCounters()[9900]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[9902]++; return false; }
        }

        // Agent check (repro seateatstand-check): hooks in place, switch and counters. The stand-up itself needs a Sim seated
        // on a sofa with a fruit in its inventory (docs/2077 §3; forced by the agent step seateatstand_force).
        // "result": one line "seateatstand result (switch on|off): would 9901=, fixed 9900=, errors 9902=" (also to ts3native.log).
        public static string SeatEatStandCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "seateatstand result (switch " + (ShortcutOn("seateatstand") ? "on" : "off") + "): would 9901=" + c[9901]
                    + ", fixed 9900=" + c[9900] + ", errors 9902=" + c[9902];
                DiagLine(line);
                return line;
            }
            int hooks = EpSwapCount(typeof(SesIngredientHook)) + EpSwapCount(typeof(SesPlantableHook)) + EpSwapCount(typeof(SesAppleHook));
            return "seateatstand " + what + ": hooks=" + hooks + "/3 switch=" + (ShortcutOn("seateatstand") ? 1 : 0)
                + " stood=" + c[9900] + " would=" + c[9901] + " errors=" + c[9902];
        }

        public class SesIngredientHook
        {
            public bool RunHook(bool bFromInventory)
            {
                if (SesStand((InteractionInstance)(object)this, bFromInventory)) return true;
                return RunOrig(bFromInventory);
            }
            public bool RunOrig(bool bFromInventory) { return false; } // receives Sims3.Gameplay.Objects.FoodObjects.Eat.RunInternal
        }

        public class SesPlantableHook
        {
            public bool RunHook(bool bFromInventory)
            {
                if (SesStand((InteractionInstance)(object)this, bFromInventory)) return true;
                return RunOrig(bFromInventory);
            }
            public bool RunOrig(bool bFromInventory) { return false; } // receives PlantableNonIngredient+Eat.RunInternal
        }

        public class SesAppleHook
        {
            public bool RunHook(bool bFromInventory)
            {
                if (SesStand((InteractionInstance)(object)this, bFromInventory)) return true;
                return RunOrig(bFromInventory);
            }
            public bool RunOrig(bool bFromInventory) { return false; } // receives PoisonedApple+PoisonedAppleEat.RunBodyForEat
        }
    }
}
