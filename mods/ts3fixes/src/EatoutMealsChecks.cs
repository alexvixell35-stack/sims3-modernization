using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Harness checks of EatoutMeals.cs (docs/12259). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BistrochefloopCheck(string what) { return DnrCheck("bistrochefloop", what, kDnrLoop); }
        public static object EatoutsidenotableCheck(string what) { return DnrCheck("eatoutsidenotable", what, kDnrStand); }
        public static object ReviewgroupmealCheck(string what) { return DnrCheck("reviewgroupmeal", what, kDnrReview); }
        public static object DinerfreefundsCheck(string what) { return DnrCheck("dinerfreefunds", what, kDnrPrice); }
        public static object BistrolastorderCheck(string what) { return DnrCheck("bistrolastorder", what, kDnrLast); }

        // would / fixed / errors are three slots in a row
        static object DnrCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            const Restaurant.EatType alone = Restaurant.EatType.Alone, others = Restaurant.EatType.WithOthers, review = Restaurant.EatType.Review;
            bool rows = DnrWaits(true, IndustrialOven.Menu.OrderingState.WaitingForFood) && !DnrWaits(true, IndustrialOven.Menu.OrderingState.Deciding) && !DnrWaits(false, IndustrialOven.Menu.OrderingState.WaitingForFood)
                && DnrMeal(review, others, true) == others && DnrMeal(review, others, false) == alone && DnrMeal(review, review, false) == review && DnrMeal(alone, others, true) == alone && DnrMeal(others, others, true) == others
                && DnrAffords(0, 40, 0) && !DnrAffords(10, 40, 20) && !DnrAffords(50, 40, 0)
                && DnrServes(true, true, true, false) && !DnrServes(false, true, true, false) && !DnrServes(true, false, true, false) && !DnrServes(true, true, false, false) && !DnrServes(true, true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
