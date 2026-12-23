using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12342 harness check. Changes nothing.
    public static partial class Fixes
    {
        // FoodStoreCheck run: every hook is in, and the pure rule.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        //   count   platters out of the world that nobody holds, by recipe of the grill (TGCook...) and the oven (WOBake...); old saves have them too
        //   heal    the look at the dryers after a load
        public static object FoodStoreCheck(string what)
        {
            if (what == "result") return FskqLine("plasmadishtrip", kFskqDish) + "\n" + FskqLine("storegrillinuse", kFskqUse) + "\n" + FskqLine("storeplatterleak", kFskqPlate) + "\n" + FskqLine("dryerreset", kFskqDryer);
            if (what == "count") return FskqCount();
            if (what == "heal") { FskqDryersAfterLoad(); return "foodstore heal: done"; }
            if (what != "run") return "foodstore <run|result|count|heal>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(FskqImportHook), typeof(FskqGrillUseHook), typeof(FskqOvenUseHook), typeof(FskqGrillTestHook), typeof(FskqOvenTestHook), typeof(FskqGrillCleanHook), typeof(FskqGrillEndHook), typeof(FskqOvenEndHook), typeof(FskqDryerHook) })
                if (EpSwapCount(t) <= 0) gone += " " + t.Name;
            bool rules = FskqPlasma("VampireFruit") && !FskqPlasma("Kelp") && !FskqPlasma(null);
            return "foodstore check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string FskqCount()
        {
            int grill = 0, oven = 0, all = 0;
            foreach (ServingContainer p in Sims3.Gameplay.Queries.GetObjects<ServingContainer>())
            {
                if (p == null || p.HasBeenDestroyed || p.Parent != null || p.InInventory || p.PositionOnFloor != Vector3.OutOfWorld) continue;
                all++;
                string key = p.CookingProcess == null ? null : p.CookingProcess.RecipeKey;
                if (key == null) continue;
                if (key.StartsWith("TGCook")) grill++;
                else if (key.StartsWith("WOBake")) oven++;
            }
            return "foodstore count: platters out of the world " + all + ", of the grill " + grill + ", of the oven " + oven;
        }

        static string FskqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
