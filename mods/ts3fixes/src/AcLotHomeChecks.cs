using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // aclothome harness check (docs/4815). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // AcLotHomeCheck run     the empty-list and no-home rows
        //   probe   pure check (repro aclothome-force): the world's community lots as the lots of one type; EA's rule measures
        //           from the active household's home, the fixed rule from an NPC household's home; the first NPC home whose
        //           nearest lot differs is used; the no-home case is logged too
        //   result  counters 42550 would, 42551 fixed, 42552 errors; also written to ts3native.log
        public static object AcLotHomeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("aclothome");
            if (what == "result")
            {
                string line = "aclothome result (switch " + (on ? "on" : "off") + "): would " + kAlhWould + "=" + c[kAlhWould]
                    + ", fixed " + kAlhFixed + "=" + c[kAlhFixed] + ", errors " + kAlhErrors + "=" + c[kAlhErrors];
                DiagLine(line);
                return line;
            }
            if (what == "probe")
            {
                Household act = Household.ActiveHousehold;
                Lot a = act == null ? null : act.LotHome;
                List<Lot> lots = new List<Lot>();
                foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot) lots.Add(l);
                if (a == null || lots.Count < 2) return "aclothome probe (switch " + (on ? "on" : "off") + "): active home " + (a != null) + ", " + lots.Count + " community lots; verdict: UNEXPECTED";
                Lot ea = AlhNearest(lots, a), fx = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == act || h.LotHome == null || h.LotHome == a) continue;
                    Lot n = AlhNearest(lots, h.LotHome);
                    if (n != ea) { fx = n; break; }
                }
                Lot none = AlhNearest(lots, null);
                bool bug = fx != null && fx != ea;
                if (bug) c[on ? kAlhFixed : kAlhWould]++;
                return "aclothome probe (switch " + (on ? "on" : "off") + "): " + lots.Count + " lots; EA (active home) picks " + (ea == null ? "none" : ea.Name)
                    + ", fixed (NPC owner home) picks " + (fx == null ? "same" : fx.Name) + "; no home: EA throws, fixed picks " + (none == null ? "none" : none.Name)
                    + "; verdict: " + (!bug ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
            }
            if (what != "run") return "aclothome <run|probe|result>";
            bool rows = AlhNearest(null, null) == null && AlhNearest(new List<Lot>(), null) == null;
            return "aclothome check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kAlhWould] + ", fixed=" + c[kAlhFixed] + ", errors=" + c[kAlhErrors];
        }
    }
}
