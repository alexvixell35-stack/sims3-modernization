using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spoilwarncache (tuning kSpoilWarnCache, ON by default; docs/5106). The one-time "food spoils in your inventory" hint
    // asks the native options store again on every plate added to a selectable Sim's inventory.
    //
    // [verified, decompiled Sim.InventoryEventCallback] for each kStackAddedTo / kStackCreated event of an ISpoilable on a
    // selectable Sim it calls DeviceConfig.GetProperty("spoilwarning", 0) (a native options lookup); when that is 0 it shows
    // the hint, sets the property to 1 and saves the options. [verified, script-wide grep] nothing else in the scripts reads,
    // writes or clears "spoilwarning", so once it reads non-zero it stays non-zero for the session.
    // Fix: remember a non-zero read (or EA's own write) and skip the lookup afterwards. The hint still shows exactly once, from
    // EA's code. All Sims (only selectable ones reach the lookup).
    //
    // Counters: [44260] lookups skipped (property known set), [44261] would (switch off: a lookup that returned non-zero
    // again), [44262] errors.
    // Check: SpoilWarnCacheCheck (run | result | force).
    public static partial class Fixes
    {
        const int kSwcFixed = 44260, kSwcWould = 44261, kSwcErrors = 44262;
        static bool sSwcSet;

        static void ApplySpoilWarnCache()
        {
            if (!ShortcutOn("spoilwarncache")) return;
            Patch(typeof(Sim), "InventoryEventCallback", null, typeof(SwcHook), "CbHook", "CbOrig");
        }

        // Pure: does the call reach the native lookup? EA (off): every time it gets that far; fix: only until seen set.
        internal static bool SwcLookup(bool on, bool knownSet) { return !on || !knownSet; }

        public class SwcHook
        {
            public void CbHook(uint stackNumber, InventoryEvent inventoryEvent, IGameObject obj)
            {
                Sim s = (Sim)(object)this;
                if ((inventoryEvent != InventoryEvent.kStackAddedTo && inventoryEvent != InventoryEvent.kStackCreated) || !(obj is ISpoilable) || !s.IsSelectable)
                    return;  // EA's method does nothing here either
                int[] c = PatchCounters();
                if (!SwcLookup(ShortcutOn("spoilwarncache"), sSwcSet)) { c[kSwcFixed]++; return; }
                bool wasSet = false;
                try { wasSet = DeviceConfig.GetProperty("spoilwarning", 0) != 0; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSwcErrors]++; }
                if (wasSet && !ShortcutOn("spoilwarncache")) c[kSwcWould]++;
                CbOrig(stackNumber, inventoryEvent, obj);  // EA: shows the hint and sets the property when it was 0
                if (wasSet) sSwcSet = true;
                else
                {
                    try { sSwcSet = DeviceConfig.GetProperty("spoilwarning", 0) != 0; }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kSwcErrors]++; }
                }
            }
            public void CbOrig(uint stackNumber, InventoryEvent inventoryEvent, IGameObject obj) { } // Sim.InventoryEventCallback
        }


        // A finished single serving made as the game makes one (Recipe.CreateFinishedFood); not in the world.
        static Sims3.Gameplay.Objects.CookingObjects.PreparedFood SwcMakePlate()
        {
            foreach (Sims3.Gameplay.Objects.FoodObjects.Recipe r in Sims3.Gameplay.Objects.FoodObjects.Recipe.Recipes)
            {
                if (r == null || string.IsNullOrEmpty(r.SingleServingContainer) || Sims3.Gameplay.Objects.FoodObjects.Recipe.Snacks.Contains(r)) continue;
                Sims3.Gameplay.Objects.CookingObjects.PreparedFood f = r.CreateFinishedFood(Sims3.Gameplay.Objects.FoodObjects.Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Nice) as Sims3.Gameplay.Objects.CookingObjects.PreparedFood;
                if (f != null) return f;
            }
            return null;
        }

        // SpoilWarnCacheCheck run     pure rows
        //                     force   only when the hint was already shown (property non-zero, so EA shows nothing): calls
        //                             EA's callback twice on the active Sim with a single serving made for the check (never put
        //                             in an inventory; destroyed after). Off: both calls look the property up; on: the cached flag answers.
        //                             "spoilwarncache force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                     result  "spoilwarncache result (switch on|off): would 44261=<n>, fixed 44260=<n>, errors 44262=<n>"
        public static object SpoilWarnCacheCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("spoilwarncache");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "spoilwarncache result " + sw + ": would 44261=" + c[kSwcWould] + ", fixed 44260=" + c[kSwcFixed] + ", errors 44262=" + c[kSwcErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = SwcLookup(false, true) && SwcLookup(true, false) && !SwcLookup(true, true);
                return "spoilwarncache check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "spoilwarncache <run|result|force>";
            Sim a = Sim.ActiveActor;
            if (a == null || !a.IsSelectable) return "spoilwarncache force " + sw + ": no active Sim; verdict: NOBUG";
            if (DeviceConfig.GetProperty("spoilwarning", 0) == 0) return "spoilwarncache force " + sw + ": hint not shown yet on this install (left alone); verdict: NOBUG";
            Sims3.Gameplay.Objects.CookingObjects.PreparedFood food = SwcMakePlate();
            if (food == null) return "spoilwarncache force " + sw + ": no recipe made a serving; verdict: NOBUG";
            int f0 = c[kSwcFixed], w0 = c[kSwcWould], e0 = c[kSwcErrors];
            try { for (int i = 0; i < 2; i++) a.InventoryEventCallback(0u, InventoryEvent.kStackAddedTo, food); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSwcErrors]++; }
            finally { try { food.Destroy(); } catch (ResetException) { throw; } catch (Exception) { } }
            int fixd = c[kSwcFixed] - f0, would = c[kSwcWould] - w0, err = c[kSwcErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            string line2 = "spoilwarncache force " + sw + ": " + a.FullName + ", 2 spoilable add events (" + food.GetType().Name + "): lookups skipped +" + fixd
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
