using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of moneytreejournal (MoneyTreeJournal.cs, docs/2223). Self-check: tools/selftest/moneytreejournal.
    public static class MoneyTreeJournalCore
    {
        // PlantDefinition.PlantName of the Money Tree: the internal (not translated) name EA's own test in PlantDefinition uses.
        public const string kMoneyTree = "Money Tree";

        // Gardening.SecondaryTabs adds one row per harvest-count key whose plant definition exists, in the dictionary's order.
        // The Money Tree's row index in that list; -1 when it has none.
        public static int Row(IList<string> keys, IList<bool> hasDef)
        {
            if (keys == null || hasDef == null || keys.Count != hasDef.Count) return -1;
            int row = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                if (!hasDef[i]) continue;
                if (keys[i] == kMoneyTree) return row;
                row++;
            }
            return -1;
        }

        // Rows EA built for these keys (the fix touches the list only when it has exactly that many).
        public static int Rows(IList<bool> hasDef)
        {
            int n = 0;
            if (hasDef != null) foreach (bool b in hasDef) if (b) n++;
            return n;
        }

        // EA picks the row by the translated name (PlantDefinition.Name) against the English literal, so its money-bag column
        // is right only where the translation is that literal; anywhere else the row needs the fix.
        public static bool Needed(string shownName)
        {
            return shownName != kMoneyTree;
        }
    }
}
