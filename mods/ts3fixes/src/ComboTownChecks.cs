namespace Ts3Fixes
{
    // Harness checks of ComboTown.cs (docs/12571).
    public static partial class Fixes
    {
        public static object CombovisitorsCheck(string what) { return CtResult("combovisitors", kCtVisit, what); }
        public static object CombotopicsCheck(string what) { return CtResult("combotopics", kCtTopic, what); }
        public static object ComborecitalCheck(string what) { return CtResult("comborecital", kCtRecital, what); }
        public static object ComboplaceCheck(string what) { return CtResult("comboplace", kCtPlace, what); }

        static object CtResult(string sw, int slot, string what)
        {
            if (what != "result") return sw + " <result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        // The next look of the last watch, without its "is this still the current interaction" test (the check never runs the recital).
        public static bool ComborecitalPass()
        {
            CtWatch w = sCtWatch;
            sCtWatch = null;
            if (w == null) return false;
            Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm(w.Alarm);
            return CtStart(w.Recital);
        }

        // The visitors' lot list as the game uses it (FmsEaLot): lots with a combined building, and how many of them are on the list.
        public static object CombovisitorsLots()
        {
            int all = 0, listed = 0;
            foreach (Sims3.Gameplay.Core.Lot lot in Sims3.Gameplay.Core.LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.GetObjects<Sims3.Gameplay.Abstracts.ComboRabbitHole>().Length == 0) continue;
                all++;
                if (FmsEaLot(lot)) listed++;
            }
            return listed + " of " + all;
        }
    }
}
