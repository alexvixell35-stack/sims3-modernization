using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of MoneyTreeJournalCore (mods/ts3fixes/src/MoneyTreeJournalCore.cs, docs/2223). EA's Gardening.SecondaryTabs
// adds one row per harvest-count key with a plant definition, in dictionary order, and picks the Money Tree row by its
// translated name against "Money Tree".
static class MoneyTreeJournalTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        List<string> keys = new List<string> { "Apple", "Gone Plant", "Money Tree", "Tomato" };
        List<bool> defs = new List<bool> { true, false, true, true };
        Check(MoneyTreeJournalCore.Row(keys, defs) == 1, "a key without a definition adds no row: Money Tree is row 1");
        Check(MoneyTreeJournalCore.Rows(defs) == 3, "three rows for three definitions");
        Check(MoneyTreeJournalCore.Row(new List<string> { "Money Tree" }, new List<bool> { true }) == 0, "first row");
        Check(MoneyTreeJournalCore.Row(new List<string> { "Apple", "Tomato" }, new List<bool> { true, true }) == -1, "no Money Tree harvested: no row");
        Check(MoneyTreeJournalCore.Row(new List<string> { "Money Tree" }, new List<bool> { false }) == -1, "no definition: no row");
        Check(MoneyTreeJournalCore.Row(keys, new List<bool> { true }) == -1, "mismatched lists: no row");
        Check(MoneyTreeJournalCore.Row(null, null) == -1 && MoneyTreeJournalCore.Rows(null) == 0, "null lists");
        Check(MoneyTreeJournalCore.Row(new List<string> { "money tree" }, new List<bool> { true }) == -1, "the internal name is matched exactly");
        // EA's test holds only for an English translation; every other language needs the fix
        Check(!MoneyTreeJournalCore.Needed("Money Tree"), "English: EA's row is already right");
        Check(MoneyTreeJournalCore.Needed("Arbre à argent"), "French: fixed");
        Check(MoneyTreeJournalCore.Needed("Geldbaum"), "German: fixed");
        Check(MoneyTreeJournalCore.Needed(""), "missing translation: fixed");
        Console.WriteLine(sFail == 0 ? "moneytreejournal selftest OK (" + sRun + " checks)" : "moneytreejournal selftest FAILED " + sFail + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
