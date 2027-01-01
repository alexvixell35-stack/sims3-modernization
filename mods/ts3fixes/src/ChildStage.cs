using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Three orders the game takes and then drops without a word, because a later step refuses this Sim (docs/12686). All ON by default, for every Sim.
    // Nothing new in a save. Counters: would / done / errors.
    //   childorderseat  [122480-122482] a child who ordered from the waiter of a food synthesizer waits for the meal and eats it
    //   pregnantstage   [122490-122492] a visibly pregnant Sim is told at "Set Up Stage" that it cannot be, not after the work
    //   childtiehorse   [122500-122502] a child is not offered a horse without a bridle at the hitching post
    public static partial class Fixes
    {
        const int kCso = 122480, kPgs = 122490, kCth = 122500;
        const BindingFlags kCdoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sPgsShow = typeof(ShowStage).GetNestedType("PerformTheShow", kCdoAll), sPgsShowDj = typeof(ShowStage).GetNestedType("PerformTheShowAsDJ", kCdoAll),
            sCthTieUp = typeof(HitchingPost).GetNestedType("TieUp", kCdoAll), sCthTieUpDef = sCthTieUp == null ? null : sCthTieUp.GetNestedType("Definition", kCdoAll);
        static readonly FieldInfo sPgsFlags = typeof(Availability).GetField("mFlags", kCdoAll);

        static void ApplyChildStage()
        {
            Patch(typeof(FutureFoodSynthesizer), "SetupWaiterInteraction", new Type[] { typeof(Sim), typeof(TableDining), typeof(string), typeof(Recipe), typeof(string[]), typeof(Recipe.MealDestination),
                typeof(Recipe.MealQuantity), typeof(Recipe.MealRepetition), typeof(ChairDining) }, typeof(CsoOrderHook), "OrderHook", "OrderOrig");
            Patch(typeof(FutureFoodSynthesizer.WaitForFood), "Run", Type.EmptyTypes, typeof(CsoWaitHook), "RunHook", "RunOrig");

            if (sPgsShow == null || sPgsShowDj == null || sPgsFlags == null) AppliedLog().Add("pregnantstage: not found: ShowStage.PerformTheShow, PerformTheShowAsDJ or Availability.mFlags");
            else Patch(typeof(ShowStage.SetupStage.Definition), "Test", new Type[] { typeof(Sim), typeof(ShowStage), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PgsHook), "TestHook", "TestOrig");

            if (sCthTieUpDef == null) AppliedLog().Add("childtiehorse: not found: HitchingPost.TieUp.Definition");
            else
            {
                Patch(typeof(HitchingPost), "GetHitchableHorses", new Type[] { typeof(Sim), typeof(HitchingPost), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() }, typeof(CthListHook), "ListHook", "ListOrig");
                Patch(sCthTieUpDef, "Test", new Type[] { typeof(Sim), typeof(HitchingPost), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(CthTestHook), "TestHook", "TestOrig");
            }
        }

        // The game's (or a tuning mod's) rules for this action; null = none, everybody may.
        static Availability CdoRules(InteractionDefinition d, IGameObject target)
        {
            InteractionTuning t = new InteractionObjectPair(d, target).Tuning;
            return t == null ? null : t.Availability;
        }

        // ---- childorderseat ------------------------------------------------------------------------------------------------
        // The four orders are open to children, the wait that follows them (and that alone leads to eating) is not. So the meal comes, is paid for, and the child
        // has no order to eat it. The wait's rules are opened for children in memory, for this one action, at a child's order; only these four orders use it.
        // Its picture for an ordinary chair (a_seated_idle_breathe_x) has no child's form in the game's files, so a child waits in the game's own sitting pose,
        // also when a tuning mod has opened the wait for children.

        static Availability sCsoOpened;  // the rules opened by us; closed again when the switch is off

        static void CsoOpen(Sim s, TableDining table)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || table == null || !s.SimDescription.Child) return;
                bool on = ShortcutOn("childorderseat");
                if (!on && sCsoOpened != null) { sCsoOpened.Children = false; sCsoOpened = null; }
                Availability a = CdoRules(FutureFoodSynthesizer.WaitForFood.Singleton, table);
                if (a == null || a.Children) return;
                if (!on) { c[kCso]++; return; }
                a.Children = true;
                sCsoOpened = a;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCso + 2]++; }
        }

        public class CsoOrderHook
        {
            public static bool OrderHook(Sim actor, TableDining target, string menuText, Recipe recipe, string[] menuPath, Recipe.MealDestination destination, Recipe.MealQuantity quantity, Recipe.MealRepetition repetition, ChairDining chair)
            {
                CsoOpen(actor, target);
                return OrderOrig(actor, target, menuText, recipe, menuPath, destination, quantity, repetition, chair);
            }
            public static bool OrderOrig(Sim actor, TableDining target, string menuText, Recipe recipe, string[] menuPath, Recipe.MealDestination destination, Recipe.MealQuantity quantity, Recipe.MealRepetition repetition, ChairDining chair) { return false; } // receives FutureFoodSynthesizer.SetupWaiterInteraction
        }

        public class CsoWaitHook : FutureFoodSynthesizer.WaitForFood
        {
            public bool RunHook()
            {
                if (!ShortcutOn("childorderseat") || !Actor.SimDescription.Child) return RunOrig();
                PatchCounters()[kCso + 1]++;
                FutureFoodSynthesizer.WaitForFood.Definition order = (FutureFoodSynthesizer.WaitForFood.Definition)InteractionDefinition;
                StandardEntry();
                Actor.LoopIdle();
                bool done = DoLoop(ExitReason.Default, WaitForFoodLoopCallback, null);
                StandardExit();
                if (order.mFoodArrived)
                {
                    IGameObject meal = Target.GetContainedObject(order.mFoodSlotForOrder);
                    if (meal is PreparedFood) Actor.InteractionQueue.PushAsContinuation(Sims3.Gameplay.Objects.CookingObjects.Eat.Singleton, meal, false);
                }
                return done;
            }
            public bool RunOrig() { return false; } // receives FutureFoodSynthesizer.WaitForFood.Run
        }

        // ---- pregnantstage -------------------------------------------------------------------------------------------------
        // The show itself is closed to a visibly pregnant Sim, setting up the stage for it is not: she builds the stage, the show is refused, and everything is
        // cleared away without a message. The same rule is asked before, with the text the game has for it.

        static bool PgsRefused(Sim s, ShowStage stage)
        {
            if (s == null || stage == null || !s.SimDescription.IsVisuallyPregnant) return false;
            // EA's StartTheShow: a performer with a gig here plays the gig, also with a DJ booth in the pocket
            bool gig = s.OccupationAsPerformanceCareer != null && s.OccupationAsPerformanceCareer.DoesClientHaveGigAtLot(stage.LotCurrent);
            Type show = !gig && stage.SimHasDJTurntable(s) != null ? sPgsShowDj : sPgsShow;
            Availability a = CdoRules((InteractionDefinition)show.GetField("Singleton", kCdoAll).GetValue(null), stage);
            if (a == null) return false;
            int shut = Convert.ToInt32(Enum.Parse(sPgsFlags.FieldType, "DisallowedIfPregnant"));
            return (Convert.ToInt32(sPgsFlags.GetValue(a)) & shut) != 0;
        }

        public class PgsHook
        {
            public bool TestHook(Sim a, ShowStage target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!TestOrig(a, target, isAutonomous, ref tip)) return false;
                int[] c = PatchCounters();
                try
                {
                    if (!PgsRefused(a, target)) return true;
                    if (!ShortcutOn("pregnantstage")) { c[kPgs]++; return true; }
                    c[kPgs + 1]++;
                    tip = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(a.IsFemale, "Gameplay/Actors/Sim:PregnantFailure"));
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPgs + 2]++; return true; }
            }
            public bool TestOrig(Sim a, ShowStage target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives ShowStage.SetupStage.Definition.Test
        }

        // ---- childtiehorse -------------------------------------------------------------------------------------------------
        // A horse without a bridle gets one first, and that is closed to children: the order ends at once. Such horses are left out of the list a child gets (the
        // menu's question and the choice both read it). When none is left, the order is greyed out with the game's "{Sim} is not old enough to use this yet."

        const string kCthText = "Gameplay/Objects/Miscellaneous/Cane:AgeRestriction";
        static int sCthLeftOut;  // horses left out at the last look

        static void CthFilter(Sim s, List<Sim> horses)
        {
            sCthLeftOut = 0;
            if (s == null || horses == null || horses.Count == 0 || !s.SimDescription.Child) return;
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("childtiehorse");
                for (int i = horses.Count - 1; i >= 0; i--)
                {
                    if (horses[i].CurrentOutfitCategory == OutfitCategories.Bridle) continue;
                    Availability a = CdoRules(Saddle.SaddleHorse.Singleton, horses[i]);
                    if (a == null || a.Children) continue;
                    if (!on) { c[kCth]++; return; }
                    horses.RemoveAt(i);
                    sCthLeftOut++;
                }
                if (sCthLeftOut > 0) c[kCth + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCth + 2]++; }
        }

        public class CthListHook
        {
            public static List<Sim> ListHook(Sim actor, HitchingPost hitchingPost, out bool horseInUse, out bool postFull)
            {
                List<Sim> horses = ListOrig(actor, hitchingPost, out horseInUse, out postFull);
                CthFilter(actor, horses);
                return horses;
            }
            public static List<Sim> ListOrig(Sim actor, HitchingPost hitchingPost, out bool horseInUse, out bool postFull) { horseInUse = false; postFull = false; return null; } // receives HitchingPost.GetHitchableHorses
        }

        public class CthTestHook
        {
            public bool TestHook(Sim a, HitchingPost target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                sCthLeftOut = 0;
                bool ok = TestOrig(a, target, isAutonomous, ref tip);
                if (!ok && sCthLeftOut > 0) tip = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(a.IsFemale, kCthText, a));
                return ok;
            }
            public bool TestOrig(Sim a, HitchingPost target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives HitchingPost.TieUp.Definition.Test
        }
    }
}
