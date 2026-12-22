using System.Collections.Generic;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Fixes
{
    // startupalarmdup harness check (docs/2179). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StartupAlarmDupCheck run: the rule rows (of two alarms with the same startup callback the older goes; other
        //   callbacks and single alarms stay) and, live, how many older copies the world's stadiums and solar panels hold now.
        //   result  one line "startupalarmdup result (switch on|off): would 29371=, fixed 29370=, errors 29372="
        //           (also to ts3native.log for the queue's logRequire)
        public static object StartupAlarmDupCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("startupalarmdup");
            if (what == "result")
            {
                string line = "startupalarmdup result (switch " + (on ? "on" : "off") + "): would 29371=" + c[kSadWould] + ", fixed 29370=" + c[kSadRemoved]
                    + ", errors 29372=" + c[kSadErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "startupalarmdup <run|result>";
            List<int> a = SadOlderCopies(new string[] { "TurnOn", "TurnOff", "Other", "TurnOn", null, "Other", "TurnOff", "TurnOn" }, kSadSolar);
            bool rows = a.Count == 3 && a[0] == 0 && a[1] == 1 && a[2] == 3
                && SadOlderCopies(new string[] { "TurnOn", "TurnOff" }, kSadSolar).Count == 0
                && SadOlderCopies(new string[] { "TurnOn", "TurnOn" }, kSadStadium).Count == 0;
            int objs = 0, older = 0;
            foreach (Stadium s in Sims3.Gameplay.Queries.GetObjects<Stadium>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                objs++; older += SadOlder(s, kSadStadium, false);
            }
            foreach (SolarPanel p in Sims3.Gameplay.Queries.GetObjects<SolarPanel>())
            {
                if (p == null || p.HasBeenDestroyed) continue;
                objs++; older += SadOlder(p, kSadSolar, false);
            }
            string verdict = !rows ? "UNEXPECTED" : older > 0 ? "BROKEN" : on ? "FIXED" : "NOBUG";
            return "startupalarmdup check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + objs
                + " stadiums and solar panels, " + older + " older alarm copies; verdict: " + verdict
                + "; removed 29370=" + c[kSadRemoved] + ", would 29371=" + c[kSadWould] + ", errors 29372=" + c[kSadErrors];
        }
    }
}
