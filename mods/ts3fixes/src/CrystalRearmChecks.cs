using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // crystalrearm harness check (docs/2114). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CrystalRearmCheck run: rows of CprAction (charged with no alarm -> start again when on, would when off; neutral,
        //   level 0, a live alarm or a destroyed plant -> left alone);
        //   live: crystal plants in the world, how many are charged, how many of those have no alarm right now.
        //   result  one line "crystalrearm result (switch on|off): would 27408=, fixed reset 27409=, fixed load 27410=, errors 27411="
        //           (also to ts3native.log for the queue's logRequire)
        public static object CrystalRearmCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("crystalrearm");
            string counters = "would 27408=" + c[kCprWould] + ", fixed reset 27409=" + c[kCprReset] + ", fixed load 27410=" + c[kCprLoad]
                + ", errors 27411=" + c[kCprErrors];
            if (what == "result")
            {
                string line = "crystalrearm result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "crystalrearm <run|result>";
            bool rows = CprAction(true, false, false, 5f, false) == 2 && CprAction(false, false, false, 5f, false) == 1
                && CprAction(true, false, true, 5f, false) == 0 && CprAction(true, false, false, 0f, false) == 0
                && CprAction(true, false, false, 5f, true) == 0 && CprAction(true, true, false, 5f, false) == 0;
            int plants = 0, charged = 0, noAlarm = 0;
            bool members = CprMembers();
            if (members)
                foreach (CrystalPlant p in Sims3.Gameplay.Queries.GetObjects<CrystalPlant>())
                {
                    if (p == null || p.HasBeenDestroyed) continue;
                    plants++;
                    if ((CrystalPlant.ChargeTypes)sCprType.GetValue(p) == CrystalPlant.ChargeTypes.Neutral || !((float)sCprLevel.GetValue(p) > 0f)) continue;
                    charged++;
                    if ((AlarmHandle)sCprHandle.GetValue(p) == AlarmHandle.kInvalidHandle) noAlarm++;
                }
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "crystalrearm check (switch " + (on ? "on" : "off") + ", kLostChargeTime " + CrystalPlant.kLostChargeTime + "): rows=" + rows
                + ", members=" + members + "; live: " + plants + " crystal plants, " + charged + " charged, " + noAlarm
                + " charged with no alarm; verdict: " + verdict + "; crystalrearm: " + counters;
        }
    }
}
