using Sims3.Gameplay.Utilities;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // fvstandalarm harness check (docs/4901). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // FvStandAlarmCheck run: the old daily alarm goes only on the stand's own placement, with a live alarm and the switch
        //   on. live: stands in the world and how many hold a daily alarm.
        // result  one line "fvstandalarm result (switch on|off): would 43010=, fixed 43011=, removed 43013=, errors 43012="
        //         (also to ts3native.log for the queue's logRequire)
        public static object FvStandAlarmCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("fvstandalarm");
            string counters = "would 43010=" + c[kFvaWould] + ", fixed 43011=" + c[kFvaFixed] + ", removed 43013=" + c[kFvaRemoved] + ", errors 43012=" + c[kFvaErrors];
            if (what == "result")
            {
                string line = "fvstandalarm result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "fvstandalarm <run|result>";
            bool rows = FvaRemoveOld(true, true, true) && !FvaRemoveOld(false, true, true) && !FvaRemoveOld(true, false, true) && !FvaRemoveOld(true, true, false);
            int n = 0, alarmed = 0;
            foreach (FruitVeggieStand s in Sims3.Gameplay.Queries.GetObjects<FruitVeggieStand>())
            {
                if (s == null) continue;
                n++;
                if (FvaAlarm(s) != AlarmHandle.kInvalidHandle) alarmed++;
            }
            string verdict = !rows || sFvaAlarm == null || sFvaHandler == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "fvstandalarm check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + n + " stands, " + alarmed
                + " with a daily alarm; verdict: " + verdict + "; " + counters;
        }
    }
}
