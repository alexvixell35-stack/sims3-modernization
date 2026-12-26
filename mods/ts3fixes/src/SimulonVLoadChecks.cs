using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Fixes
{
    // simulonvload harness check (docs/2181). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SimulonVLoadCheck run: the rule rows (a missing interaction is added, a present one is not, no item component
        //   means no inventory interaction) and, live, how many collectables in the world miss an interaction now.
        //   result  one line "simulonvload result (switch on|off): would 29391=, fixed 29390=, errors 29392="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SimulonVLoadCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("simulonvload");
            if (what == "result")
            {
                string line = "simulonvload result (switch " + (on ? "on" : "off") + "): would 29391=" + c[kSvlWould] + ", fixed 29390=" + c[kSvlFixed]
                    + ", errors 29392=" + c[kSvlErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "simulonvload <run|result>";
            bool rows = SvlMissing(false, true, false) == 3 && SvlMissing(true, true, true) == 0 && SvlMissing(true, true, false) == 2
                && SvlMissing(false, true, true) == 1 && SvlMissing(false, false, false) == 1 && SvlMissing(true, false, false) == 0;
            int objs = 0, bad = 0;
            foreach (SimulonVCollectable o in Sims3.Gameplay.Queries.GetObjects<SimulonVCollectable>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                objs++;
                if (SvlMissing(o) != 0) bad++;
            }
            string verdict = !rows ? "UNEXPECTED" : bad > 0 ? "BROKEN" : on ? "FIXED" : "NOBUG";
            return "simulonvload check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + objs
                + " SimulonV collectables, " + bad + " missing an interaction; verdict: " + verdict
                + "; added again 29390=" + c[kSvlFixed] + ", would 29391=" + c[kSvlWould] + ", errors 29392=" + c[kSvlErrors];
        }
    }
}
