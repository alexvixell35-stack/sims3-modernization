using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // resortstaffpass harness check (docs/2800). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ResortStaffPassCheck run: the rule rows (map only for removeOld false, outside edit-in-game and a vacation
        //   start, from kRspMinObjects objects) and, live, the exactness check: for every description id in every
        //   household (and id 0) the map's answer, else EA's Find, against EA's SimDescription.Find; mismatches must be 0.
        //   result  one line "resortstaffpass result (switch on|off): saved 30100=, would 30101=, errors 30102=, passes 30103="
        //           (also to ts3native.log for the queue's logRequire)
        public static object ResortStaffPassCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortstaffpass");
            string counters = "saved 30100=" + c[kRspSaved] + ", would 30101=" + c[kRspWould] + ", errors 30102=" + c[kRspErrors] + ", passes 30103=" + c[kRspPasses];
            if (what == "result")
            {
                string line = "resortstaffpass result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortstaffpass <run|result>";
            bool rows = RspUseMap(false, false, false, kRspMinObjects) && !RspUseMap(true, false, false, 9) && !RspUseMap(false, true, false, 9)
                && !RspUseMap(false, false, true, 9) && !RspUseMap(false, false, false, kRspMinObjects - 1);
            int ids = 0, mismatches = 0;
            if (!GameStates.IsStartingVacation)
            {
                Dictionary<ulong, SimDescription> map = RspIndex();
                List<ulong> all = new List<ulong>(map.Keys);
                all.Add(0);
                foreach (Household h in Household.sHouseholdList)
                    if (h.IsPreviousTravelerHousehold) foreach (SimDescription sd in h.AllSimDescriptions) all.Add(sd.SimDescriptionId);
                foreach (ulong id in all)
                {
                    SimDescription mine;
                    if (!map.TryGetValue(id, out mine)) mine = SimDescription.Find(id);
                    ids++;
                    if (!ReferenceEquals(mine, SimDescription.Find(id))) mismatches++;
                }
            }
            string verdict = !rows || mismatches > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "resortstaffpass check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + ids + " ids looked up, map vs EA Find mismatches "
                + mismatches + "; verdict: " + verdict + "; " + counters;
        }
    }
}
