using Sims3.Gameplay.CAS;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // sproommatecap harness check (docs/4002). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpRoommateCapCheck run: rows for each refusal reason, plus a live count of NPC households on dorm or apartment lots
        //   and how many of them are at EA's cap for one more human.
        //   result  one line "sproommatecap result (switch on|off): would 37620=, fixed 37621=, fixed cap 37622=, fixed lot 37623=, errors 37624="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SpRoommateCapCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37620=" + c[kRcpWould] + ", fixed 37621=" + c[kRcpPlayed] + ", fixed cap 37622=" + c[kRcpCap] + ", fixed lot 37623=" + c[kRcpLot]
                + ", errors 37624=" + c[kRcpErrors];
            if (what == "result")
            {
                string line = "sproommatecap result (switch " + (ShortcutOn("sproommatecap") ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "sproommatecap <run|result>";
            bool on = ShortcutOn("sproommatecap");
            bool rows = RcpRefuse(true, false, true, true, false) == 0 && RcpRefuse(true, true, true, true, false) == 1
                && RcpRefuse(true, false, false, true, false) == 2 && RcpRefuse(true, false, true, false, false) == 3
                && RcpRefuse(false, false, true, true, false) == 0 && RcpRefuse(false, false, true, true, true) == 3
                && RcpRefuse(true, true, false, false, false) == 1;
            int hhs = 0, full = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsActive || h.LotHome == null || !(h.LotHome.IsApartmentLot || h.LotHome.IsDormitoryLot)) continue;
                hhs++;
                if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) full++;
            }
            bool members = sRcpHh != null && sRcpLot != null;
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "sproommatecap check (switch " + (on ? "on" : "off") + "): rows=" + rows + (members ? "" : ", AddRoommate fields missing") + "; live: " + hhs
                + " NPC households on dorm or apartment lots, " + full + " at EA's cap; verdict: " + verdict + "; " + counters;
        }
    }
}
