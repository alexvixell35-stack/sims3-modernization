using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Fixes
{
    // rhjobnext harness check (docs/4810). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RhJobNextCheck run: the scan on fixed rows (EA gives up at a worked first entry, the fix takes the next one).
        //   probe   pure check on the world's rabbit holes (repro rhjobnext-force): every rabbit hole that can hold a job is
        //           valid, the household "works" the first one; EA's scan and the fixed scan run on that list; counts would
        //           (switch off) or fixed (switch on) when EA gives no job and the fix finds one.
        //   result  counters 42500 would, 42501 fixed, 42502 errors, 42503 piece; also written to ts3native.log
        public static object RhJobNextCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rhjobnext");
            if (what == "result")
            {
                string line = "rhjobnext result (switch " + (on ? "on" : "off") + "): would " + kRjnWould + "=" + c[kRjnWould]
                    + ", fixed " + kRjnFixed + "=" + c[kRjnFixed] + ", errors " + kRjnErrors + "=" + c[kRjnErrors] + ", piece " + kRjnPiece + "=" + c[kRjnPiece];
                DiagLine(line);
                return line;
            }
            if (what == "probe")
            {
                List<RabbitHole> list = new List<RabbitHole>();
                List<Lot> seen = new List<Lot>();
                foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                {
                    if (!RjnCanHaveJobs(rh)) continue;
                    Lot l = rh.RabbitHoleProxy.LotCurrent;
                    if (seen.Contains(l)) continue;
                    seen.Add(l);
                    list.Add(rh);
                }
                if (list.Count < 2) return "rhjobnext probe (switch " + (on ? "on" : "off") + "): " + list.Count + " rabbit-hole lots, two needed; verdict: UNEXPECTED";
                Lot worked = list[0].RabbitHoleProxy.LotCurrent;
                Predicate<RabbitHole> valid = delegate (RabbitHole rh) { return true; };
                Predicate<RabbitHole> taken = delegate (RabbitHole rh) { return rh.RabbitHoleProxy.LotCurrent == worked; };
                RabbitHole ea = RjnScan(list, valid, taken, false);
                RabbitHole fx = RjnScan(list, valid, taken, true);
                bool bug = ea == null && fx != null;
                if (bug) c[on ? kRjnFixed : kRjnWould]++;
                return "rhjobnext probe (switch " + (on ? "on" : "off") + "): " + list.Count + " rabbit-hole lots, the household works the first; EA pick "
                    + (ea == null ? "none (no job)" : ea.CatalogName) + ", fixed pick " + (fx == null ? "none" : fx.CatalogName)
                    + "; verdict: " + (!bug ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
            }
            if (what != "run") return "rhjobnext <run|probe|result>";
            List<string> rows = new List<string>(new string[] { "a", "b", "c" });
            Predicate<string> all = delegate (string s) { return true; };
            Predicate<string> notB = delegate (string s) { return s != "b"; };
            Predicate<string> aTaken = delegate (string s) { return s == "a"; };
            Predicate<string> none = delegate (string s) { return false; };
            bool ok = RjnScan(rows, all, aTaken, false) == null && RjnScan(rows, all, aTaken, true) == "b"
                && RjnScan(rows, all, none, false) == "a" && RjnScan(rows, all, none, true) == "a"
                && RjnScan(rows, notB, aTaken, true) == "c" && RjnScan(rows, all, all, true) == null;
            bool handles = sRhJobValid != null && sRhJobDestType != null && sRhHouseholdJobOnLot != null;
            return "rhjobnext check (switch " + (on ? "on" : "off") + "): rows=" + ok + ", handles=" + handles + "; verdict: " + (!ok || !handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kRjnWould] + ", fixed=" + c[kRjnFixed] + ", errors=" + c[kRjnErrors];
        }
    }
}
