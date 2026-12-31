using System;
using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // The frame of the three checks of docs/12648. force: everything in one step, counters set to 0 first. result: the counters.
    public static partial class Fixes
    {
        delegate string WklForce(Sim me);

        static object WklCheck(string sw, string what, int slot, WklForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
