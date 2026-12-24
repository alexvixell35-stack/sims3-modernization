using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12372. Life in a second home the played family owns (villa, or a house bought in the home town). Such a lot is nobody's LotHome and has no
    // Household, and the code below asks only those two. Switches are read per call, nothing is kept in a save. [verified, decompiled + shipped tuning]
    // Counters are would (switch off, the case came up) / fixed (switch on, put right) / errors.
    //
    //   secondhomeclean  [118691-118693] ON: Sims tidy up by themselves in their own second home, as at home
    //   secondhomecurfew [118694-118696] ON: a teen in the family's own second home is not out after curfew
    //   secondhomepizza  [118697-118699] ON: somebody of the family opens to the pizza delivery there
    //   secondhomepets   [118700-118702] ON: pet bowls and box stalls are looked after there, the trough only when it is low
    //   secondhomebutler [118703-118705] ON: no butler can be hired for a second home, where he would neither cook nor be paid
    public static partial class Fixes
    {
        const int kSlfClean = 118691, kSlfCurfew = 118694, kSlfPizza = 118697, kSlfPets = 118700, kSlfButler = 118703;
        const BindingFlags kSlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // EA's tuned limits and the numbers they are compared with; private in EA's classes.
        static readonly FieldInfo sSlfAdmonish = typeof(CleanableComponent).GetField("kCleaningScoringMultiplierForAdmonish", kSlfAll);
        static readonly FieldInfo sSlfBowlLow = typeof(PetBowl).GetField("kMinFoodUnitsForAutonomousFill", kSlfAll), sSlfBowlFood = typeof(PetBowl).GetField("mFoodUnits", kSlfAll);
        static readonly FieldInfo sSlfTroughLow = typeof(WaterTrough).GetField("kDrinkCountLevelForAutonomousFill", kSlfAll), sSlfTroughDrinks = typeof(WaterTrough).GetField("mDrinksLeft", kSlfAll);
        static readonly FieldInfo sSlfStallDirt = typeof(BoxStall).GetField("kPointsBeforeAutonomousClean", kSlfAll);

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook was
        // refused as "already compiled" and secondhomeclean did nothing. The switch is read per call.
        static void ApplySecondClean()
        {
            Patch(typeof(CleanableComponent), "CleaningScoringFunction", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(SlfCleanHook), "CleanHook", "CleanOrig");
        }

        static void ApplySecondLife()
        {
            Patch(typeof(Sim), "IsSupervised", Type.EmptyTypes, typeof(SlfCurfewHook), "CurfewHook", "CurfewOrig");
            Patch(typeof(PizzaDeliverySituation.PizzaDelivery_RouteToFrontDoor), "FindSimForPizza", new Type[] { typeof(Sim) }, typeof(SlfPizzaHook), "PizzaHook", "PizzaOrig");
            Type bowl = SlfOrder(typeof(PetBowl), "FillBowl", "FillDefinition");
            if (bowl != null) Patch(bowl, "Test", null, typeof(SlfBowlHook), "BowlHook", "BowlOrig");
            Type trough = SlfOrder(typeof(WaterTrough), "FillWater", "Definition");
            if (trough != null) Patch(trough, "Test", null, typeof(SlfTroughHook), "TroughHook", "TroughOrig");
            Type stall = SlfOrder(typeof(BoxStall), "Clean", "Definition");
            if (stall != null) Patch(stall, "Test", null, typeof(SlfStallHook), "StallHook", "StallOrig");
            Patch(typeof(Butler), "CanRequestServiceFromPhone", new Type[] { typeof(Lot) }, typeof(SlfButlerHook), "ButlerHook", "ButlerOrig");
            World.OnWorldLoadFinishedEventHandler -= SlfWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += SlfWorldLoaded;
        }

        // The definition of an order (both classes are private or protected).
        static Type SlfOrder(Type thing, string order, string definition)
        {
            Type o = thing.GetNestedType(order, kSlfAll), d = o == null ? null : o.GetNestedType(definition, kSlfAll);
            if (d == null) AppliedLog().Add("secondhomepets: " + thing.Name + "." + order + " not found");
            return d;
        }

        static void SlfWorldLoaded(object sender, EventArgs e) { SlfForget(); }

        static void SlfError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- is this the family's own second home?

        // The last answer. Good for one lot, one household and one tick of the game clock: free will asks for many things in one go.
        static ulong sSlfLot;
        static Household sSlfOwner;
        static long sSlfTick = -1;
        static bool sSlfOwned;

        public static void SlfForget() { sSlfLot = 0; sSlfOwner = null; sSlfTick = -1; sSlfOwned = false; }

        static bool SlfOwned(Lot lot, Household family)
        {
            long now = SimClock.CurrentTicks;
            if (sSlfTick == now && sSlfLot == lot.LotId && sSlfOwner == family) return sSlfOwned;
            bool own = family.RealEstateManager != null && family.RealEstateManager.FindProperty(lot) != null;
            sSlfLot = lot.LotId; sSlfOwner = family; sSlfTick = now; sSlfOwned = own;
            return own;
        }

        // A home the played household owns besides the one it lives in. Nobody else may live there.
        static bool SlfSecondHome(Lot lot)
        {
            Household family = Household.ActiveHousehold;
            return lot != null && family != null && lot.Household == null && lot != family.LotHome && lot.IsResidentialLot && SlfOwned(lot, family);
        }

        // Is it that for this Sim? As at home, EA's test is where the Sim lives: the family, and roommates with it.
        static bool SlfOwn(Lot lot, Sim sim)
        {
            Household family = Household.ActiveHousehold;
            return sim != null && family != null && family.LotHome != null && sim.LotHome == family.LotHome && SlfSecondHome(lot);
        }

        // ---- secondhomeclean. EA's score is 0 away from home except for Neat Sims, cleaners and a few more; a score of 0 is no candidate (BestScores.Add).

        public class SlfCleanHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float CleanHook(Sim actor, InteractionObjectPair pair)
            {
                float score = CleanOrig(actor, pair);
                if (score != 0f) return score;
                try
                {
                    if (!SlfOwn(pair.Target.LotCurrent, actor)) return score;
                    if (!ShortcutOn("secondhomeclean")) { PatchCounters()[kSlfClean]++; return score; }
                    PatchCounters()[kSlfClean + 1]++;
                    // EA's own number for a Sim at home
                    return actor.BuffManager.HasElement(BuffNames.Admonished) && sSlfAdmonish != null ? (float)sSlfAdmonish.GetValue(null) : 1f;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomeclean", kSlfClean, e); return score; }
            }
            public static float CleanOrig(Sim actor, InteractionObjectPair pair) { return 0f; }  // CleanableComponent.CleaningScoringFunction
        }

        // ---- secondhomecurfew. Teens only: a child alone there stays as EA has it.

        public class SlfCurfewHook
        {
            public bool CurfewHook()
            {
                if (CurfewOrig()) return true;
                try
                {
                    Sim sim = (object)this as Sim;
                    if (sim == null || sim.SimDescription.Age != CASAgeGenderFlags.Teen || !SlfOwn(sim.LotCurrent, sim)) return false;
                    if (!ShortcutOn("secondhomecurfew")) { PatchCounters()[kSlfCurfew]++; return false; }
                    PatchCounters()[kSlfCurfew + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomecurfew", kSlfCurfew, e); return false; }
            }
            public bool CurfewOrig() { return false; }  // Sim.IsSupervised
        }

        // ---- secondhomepizza

        // EA's choice at home: awake, child or older, the least important order first, then the nearest.
        static Sim SlfOpener(Sim pizzaGuy)
        {
            Lot lot = pizzaGuy.LotCurrent;
            if (!SlfSecondHome(lot)) return null;
            Sim best = null;
            float near = 500000f;
            InteractionPriorityLevel low = InteractionPriorityLevel.ESRB;
            foreach (Sim sim in Household.ActiveHousehold.Sims)
            {
                if (sim.LotCurrent != lot || sim.IsSleeping || !sim.SimDescription.ChildOrAbove) continue;
                InteractionInstance now = sim.InteractionQueue.GetCurrentInteraction();
                InteractionPriorityLevel level = now == null ? InteractionPriorityLevel.Zero : now.GetPriority().Level;
                float d = sim.GetDistanceToObject(pizzaGuy);
                if (level < low || level == low && d < near) { best = sim; low = level; near = d; }
            }
            return best;
        }

        public class SlfPizzaHook
        {
            public Sim PizzaHook(Sim pizzaGuy)
            {
                Sim sim = PizzaOrig(pizzaGuy);
                if (sim != null) return sim;
                try
                {
                    sim = SlfOpener(pizzaGuy);
                    if (sim == null) return null;
                    if (!ShortcutOn("secondhomepizza")) { PatchCounters()[kSlfPizza]++; return null; }
                    PatchCounters()[kSlfPizza + 1]++;
                    return sim;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomepizza", kSlfPizza, e); return null; }
            }
            public Sim PizzaOrig(Sim pizzaGuy) { return null; }  // PizzaDelivery_RouteToFrontDoor.FindSimForPizza
        }

        // ---- secondhomepets. Only the answers free will gets; what the player orders is not touched.

        static bool SlfPets(bool on, bool was, bool now)
        {
            if (was == now) return was;
            if (!on) { PatchCounters()[kSlfPets]++; return was; }
            PatchCounters()[kSlfPets + 1]++;
            return now;
        }

        static int SlfInt(FieldInfo f, object o) { return (int)f.GetValue(o); }

        public class SlfBowlHook
        {
            public bool BowlHook(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool ok = BowlOrig(a, target, isAutonomous, ref tip);
                if (ok || !isAutonomous) return ok;
                try
                {
                    if (sSlfBowlLow == null || sSlfBowlFood == null || !SlfOwn(target.LotCurrent, a)) return ok;
                    // full or too dear: EA refuses the player's order too
                    return SlfPets(ShortcutOn("secondhomepets"), ok, BowlOrig(a, target, false, ref tip) && SlfInt(sSlfBowlFood, target) <= SlfInt(sSlfBowlLow, null));
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomepets", kSlfPets, e); return ok; }
            }
            public bool BowlOrig(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }  // PetBowl.FillBowl.FillDefinition.Test
        }

        public class SlfTroughHook
        {
            public bool TroughHook(Sim a, WaterTrough target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool ok = TroughOrig(a, target, isAutonomous, ref tip);
                if (!ok || !isAutonomous) return ok;
                try
                {
                    if (sSlfTroughLow == null || sSlfTroughDrinks == null || !SlfOwn(target.LotCurrent, a)) return ok;
                    return SlfPets(ShortcutOn("secondhomepets"), ok, SlfInt(sSlfTroughDrinks, target) <= SlfInt(sSlfTroughLow, null));
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomepets", kSlfPets, e); return ok; }
            }
            public bool TroughOrig(Sim a, WaterTrough target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }  // WaterTrough.FillWater.Definition.Test
        }

        public class SlfStallHook
        {
            public bool StallHook(Sim actor, BoxStall target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool ok = StallOrig(actor, target, isAutonomous, ref tip);
                if (ok || !isAutonomous) return ok;
                try
                {
                    if (sSlfStallDirt == null || !SlfOwn(target.LotCurrent, actor)) return ok;
                    // an imaginary friend goes by the look of the stall, at home too
                    OccultImaginaryFriend friend;
                    if (OccultImaginaryFriend.TryGetOccultFromSim(actor, out friend) && !friend.IsReal) return ok;
                    return SlfPets(ShortcutOn("secondhomepets"), ok, StallOrig(actor, target, false, ref tip) && target.DirtyPoints >= SlfInt(sSlfStallDirt, null));
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomepets", kSlfPets, e); return ok; }
            }
            public bool StallOrig(Sim actor, BoxStall target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }  // BoxStall.Clean.Definition.Test
        }

        // ---- secondhomebutler. ServicesModel builds the phone's list with this answer. One who is already hired stays on the list: that is how he is sent away.

        public class SlfButlerHook
        {
            public bool ButlerHook(Lot lot)
            {
                bool ok = ButlerOrig(lot);
                if (!ok) return false;
                try
                {
                    Butler b = Butler.Instance;
                    if (!SlfSecondHome(lot) || b == null || b.IsServiceRequested(lot) || b.IsAnySimAssignedToLot(lot)) return ok;
                    if (!ShortcutOn("secondhomebutler")) { PatchCounters()[kSlfButler]++; return ok; }
                    PatchCounters()[kSlfButler + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SlfError("secondhomebutler", kSlfButler, e); return ok; }
            }
            public bool ButlerOrig(Lot lot) { return false; }  // Butler.CanRequestServiceFromPhone
        }

        // Ts3Fixes.Fixes.SecondLifeCheck run: the hooks are in, the members were found. result: one counter line per switch (also to ts3native.log).
        public static object SecondLifeCheck(string what)
        {
            if (what == "result")
                return SlfLine("secondhomeclean", kSlfClean) + "\n" + SlfLine("secondhomecurfew", kSlfCurfew) + "\n" + SlfLine("secondhomepizza", kSlfPizza) + "\n" + SlfLine("secondhomepets", kSlfPets) + "\n" + SlfLine("secondhomebutler", kSlfButler);
            if (what != "run") return "secondlife <run|result>";
            int hooks = 0;
            foreach (Type h in new Type[] { typeof(SlfCleanHook), typeof(SlfCurfewHook), typeof(SlfPizzaHook), typeof(SlfBowlHook), typeof(SlfTroughHook), typeof(SlfStallHook), typeof(SlfButlerHook) }) hooks += EpSwapCount(h);
            bool members = sSlfAdmonish != null && sSlfBowlLow != null && sSlfBowlFood != null && sSlfTroughLow != null && sSlfTroughDrinks != null && sSlfStallDirt != null;
            return "secondlife check: hooks " + hooks + " of 7; members " + members + "; verdict: " + (hooks == 7 && members ? "OK" : "UNEXPECTED");
        }

        static string SlfLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
