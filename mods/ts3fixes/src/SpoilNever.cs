using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spoilnever (tuning kSpoilNever, ON by default; docs/5107). Food in a "never spoils" fridge spoils all the way to
    // Horrifying once something forces one spoil stage.
    //
    // [verified, tuning] the Fridge of Infinite Freshness (FridgeReward) has SpoilageMultiplier -1; [verified, decompiled
    // SharedFridgeInventory.UpdateFridgeSpoilageMultiplier] -1 wins over every other fridge on the lot.
    // [verified, decompiled PreparedFood.UpdateSpoilageTime / UpdateSpoilageTimeFromFridge] EA's handling of a negative
    // multiplier: the spoil alarm is removed and the time left kept in mSpoilageTimeLeft, restored when the plate leaves.
    // [verified, decompiled PreparedFood.ForceSpoil] ForceSpoil (the spoil alarm, and MagicWand restoration's epic failure,
    // which force-spoils every unspoiled plate in the fridge inventory) advances one stage and then re-arms the alarm at
    // BaseTimeToNextSpoilageStage * GetFridgeSpoilageMultiplier() hours with no sign check: -8 h. AlarmManager adds that to
    // the current time, so the alarm is already due and fires on its next pass, which spoils one more stage and re-arms again:
    // the plate runs to Horrifying within a few ticks, in a fridge that should keep it as it is.
    // Fix: after EA's ForceSpoil (EA's stage change, VFX and fridge bookkeeping unchanged), a plate in a fridge inventory with
    // a negative multiplier gets EA's own negative-multiplier handling: alarm removed, time to the next stage kept in
    // mSpoilageTimeLeft (EA restores it when the plate is taken out). Object state only: all households.
    // Chains with spoilbroadcast (docs/615), which swaps the same method.
    //
    // Counters: [44270] re-armed alarms parked (plate kept as it is), [44271] would (switch off: a negative re-arm left
    // running), [44272] errors.
    // Check: SpoilNeverCheck (run | result | force).
    public static partial class Fixes
    {
        const int kSnvFixed = 44270, kSnvWould = 44271, kSnvErrors = 44272;
        static readonly FieldInfo sSnvAlarm = typeof(PreparedFood).GetField("mSpoilageAlarm", kInstAll);
        static readonly FieldInfo sSnvLeft = typeof(PreparedFood).GetField("mSpoilageTimeLeft", kInstAll);
        static readonly FieldInfo sSnvMult = typeof(SharedFridgeInventory).GetField("mFridgeSpoilageMultiplier", kInstAll);

        static void ApplySpoilNever()
        {
            if (!ShortcutOn("spoilnever")) return;
            if (sSnvAlarm == null || sSnvLeft == null) { AppliedLog().Add("spoilnever: not found: PreparedFood spoilage fields"); return; }
            Patch(typeof(PreparedFood), "ForceSpoil", Type.EmptyTypes, typeof(SnvHook), "SpoilHook", "SpoilOrig");
        }

        // Pure: the re-arm time EA's ForceSpoil uses, and whether it is a "never spoils" case.
        internal static float SnvRearm(bool inFridge, float baseHours, float mult) { return inFridge ? baseHours * mult : baseHours; }
        internal static bool SnvPark(bool on, bool inFridge, float mult) { return on && inFridge && mult < 0f; }

        // After EA's ForceSpoil: park a running alarm of a plate in a negative-multiplier fridge. Returns true when one was found.
        static bool SnvAfter(PreparedFood f, bool on, int[] c)
        {
            if (!f.IsInFridge() || f.CookingProcess == null) return false;
            float mult = f.GetFridgeSpoilageMultiplier();
            if (mult >= 0f) return false;
            AlarmHandle h = (AlarmHandle)sSnvAlarm.GetValue(f);
            if (h == AlarmHandle.kInvalidHandle) return false;  // Horrifying: EA set no alarm
            if (!SnvPark(on, true, mult)) { c[kSnvWould]++; return true; }
            f.RemoveSpoilageAlarm();
            sSnvLeft.SetValue(f, f.BaseTimeToNextSpoilageStage);
            c[kSnvFixed]++;
            return true;
        }

        public class SnvHook
        {
            public void SpoilHook()
            {
                SpoilOrig();
                int[] c = PatchCounters();
                try { SnvAfter((PreparedFood)(object)this, ShortcutOn("spoilnever"), c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSnvErrors]++; }
            }
            public void SpoilOrig() { } // PreparedFood.ForceSpoil
        }


        // A finished single serving made as the game makes one (Recipe.CreateFinishedFood); not in the world.
        static Sims3.Gameplay.Objects.CookingObjects.PreparedFood SnvMakePlate()
        {
            foreach (Sims3.Gameplay.Objects.FoodObjects.Recipe r in Sims3.Gameplay.Objects.FoodObjects.Recipe.Recipes)
            {
                if (r == null || string.IsNullOrEmpty(r.SingleServingContainer) || Sims3.Gameplay.Objects.FoodObjects.Recipe.Snacks.Contains(r)) continue;
                Sims3.Gameplay.Objects.CookingObjects.PreparedFood f = r.CreateFinishedFood(Sims3.Gameplay.Objects.FoodObjects.Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Nice) as Sims3.Gameplay.Objects.CookingObjects.PreparedFood;
                if (f != null) return f;
            }
            return null;
        }

        // SpoilNeverCheck run     pure rows
        //                 force   a single serving made for the check is put in the fridge inventory of a household with a
        //                         home lot (an NPC household first); that inventory's multiplier is set to -1 (the Fridge of
        //                         Infinite Freshness value) for the call. Calls EA's ForceSpoil once (as the wand's epic
        //                         failure does) and reads the plate's alarm; then the plate is removed and destroyed and the
        //                         multiplier put back.
        //                         "spoilnever force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                 result  "spoilnever result (switch on|off): would 44271=<n>, fixed 44270=<n>, errors 44272=<n>"
        public static object SpoilNeverCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("spoilnever");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "spoilnever result " + sw + ": would 44271=" + c[kSnvWould] + ", fixed 44270=" + c[kSnvFixed] + ", errors 44272=" + c[kSnvErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = SnvRearm(true, 8f, -1f) < 0f && SnvRearm(false, 8f, -1f) == 8f && SnvRearm(true, 8f, 12f) == 96f
                    && SnvPark(true, true, -1f) && !SnvPark(false, true, -1f) && !SnvPark(true, true, 12f) && !SnvPark(true, false, -1f);
                return "spoilnever check " + sw + ": rows=" + rows + ", fields " + (sSnvAlarm != null && sSnvLeft != null) + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "spoilnever <run|result|force>";
            if (sSnvMult == null || sSnvAlarm == null) return "spoilnever force " + sw + ": fields not found; verdict: NOBUG";
            SharedFridgeInventory inv = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h.LotHome != null && h.SharedFridgeInventory != null && h.SharedFridgeInventory.Inventory != null && (inv == null || !h.IsActive))
                { inv = h.SharedFridgeInventory; if (!h.IsActive) break; }
            if (inv == null) return "spoilnever force " + sw + ": no household with a home lot; verdict: NOBUG";
            PreparedFood food = SnvMakePlate();
            if (food == null) return "spoilnever force " + sw + ": no recipe made a serving; verdict: NOBUG";
            int f0 = c[kSnvFixed], w0 = c[kSnvWould], e0 = c[kSnvErrors];
            object oldMult = sSnvMult.GetValue(inv);
            string state;
            try
            {
                if (!inv.Inventory.TryToAdd(food)) throw new InvalidOperationException("fridge inventory refused the plate");
                sSnvMult.SetValue(inv, -1f);
                food.ForceSpoil();
                AlarmHandle h = (AlarmHandle)sSnvAlarm.GetValue(food);
                state = "quality " + food.CookingProcess.Quality + ", alarm " + (h == AlarmHandle.kInvalidHandle ? "parked" : "running (" + food.GetTimeToNextSpoilageState() + " h)")
                    + ", time kept " + sSnvLeft.GetValue(food);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kSnvErrors]++; state = "threw " + e.GetType().Name; }
            finally
            {
                sSnvMult.SetValue(inv, oldMult);
                try { if (inv.Inventory.Contains(food)) inv.Inventory.RemoveByForce(food); food.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception) { }
            }
            int fixd = c[kSnvFixed] - f0, would = c[kSnvWould] - w0, err = c[kSnvErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            string line2 = "spoilnever force " + sw + ": " + food.GetType().Name + " in a fridge inventory at multiplier -1, one forced spoil: " + state
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
