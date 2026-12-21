using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // moneytreejournal (docs/2223, EA bug, default off). The Gardening skill journal's plants tab shows, for the Money Tree,
    // the largest money bag harvested instead of a quality.
    //
    // [verified, decompiled] Gardening.SecondaryTabs picks the Money Tree row with `plantDefinition.Name == "Money Tree"`,
    // but PlantDefinition.Name is Localization.LocalizeString(LocalizationKeyPlantName), the translated name. EA's own test
    // in PlantDefinition compares the internal PlantName with "Money Tree". In any game language other than English the
    // test fails: the Money Tree row shows "None harvested" or a quality, sorted as a quality, and the largest money bag
    // (Gardening.mMoneyBagLargestValue) is never shown there.
    //
    // Fix: get_SecondaryTabs swapped (installed only when moneytreejournal is on at load, ApplyTuned). EA's getter runs
    // unchanged; then its Money Tree row (found by EA's row order over mHarvestCounts, see MoneyTreeJournalCore.Row) gets
    // EA's money column: EAText.GetMoneyString(mMoneyBagLargestValue), sorted by that value, with the plant's tooltip.
    // A row whose translated name is the English literal is left as EA built it. Display only: no Sim, household or saved
    // data changes. Fields missing (another game version) or an unexpected row count: EA's list is returned as built.
    // Counters 12150-12152: rows fixed / rows EA already got right / errors; 16252 would (switch off: the same row found
    // wrong and left as EA built it).
    public static partial class Fixes
    {
        const int kMtjFixed = 12150, kMtjAlready = 12151, kMtjErrors = 12152, kMtjWould = 16252;
        static FieldInfo sMtjCounts, sMtjLargest;
        static bool sMtjPatched;

        static void ApplyMoneyTreeJournal()
        {
            if (!Instantiator.kMoneyTreeJournal) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sMtjCounts = typeof(Gardening).GetField("mHarvestCounts", f);
            sMtjLargest = typeof(Gardening).GetField("mMoneyBagLargestValue", f);
            if (sMtjCounts == null || sMtjLargest == null || sMtjLargest.FieldType != typeof(int))
            {
                TunedLog("kMoneyTreeJournal", false, "moneytreejournal: Gardening.mHarvestCounts / mMoneyBagLargestValue not found");
                return;
            }
            sMtjPatched = Patch(typeof(Gardening), "get_SecondaryTabs", Type.EmptyTypes, typeof(MtjHook), "TabsHook", "TabsOrig");
        }

        static void MtjFix(Gardening g, List<ObjectPicker.TabInfo> tabs, bool apply)
        {
            if (tabs == null || tabs.Count == 0 || tabs[0] == null || tabs[0].RowInfo == null) return;
            System.Collections.IDictionary counts = sMtjCounts.GetValue(g) as System.Collections.IDictionary;
            if (counts == null) return;
            List<string> keys = new List<string>();
            List<bool> hasDef = new List<bool>();
            foreach (System.Collections.DictionaryEntry e in counts)  // the same order EA's foreach used a moment ago
            {
                string k = e.Key as string;
                keys.Add(k);
                hasDef.Add(k != null && PlantDefinition.GetPlantDefinition(k) != null);
            }
            int row = MoneyTreeJournalCore.Row(keys, hasDef);
            List<ObjectPicker.RowInfo> rows = tabs[0].RowInfo;
            if (row < 0) return;
            if (rows.Count != MoneyTreeJournalCore.Rows(hasDef)) { PatchCounters()[kMtjErrors]++; return; }
            PlantDefinition def = PlantDefinition.GetPlantDefinition(MoneyTreeJournalCore.kMoneyTree);
            ObjectPicker.RowInfo r = rows[row];
            if (def == null || r == null || r.ColumnInfo == null || r.ColumnInfo.Count < 3) { PatchCounters()[kMtjErrors]++; return; }
            if (!MoneyTreeJournalCore.Needed(def.Name)) { PatchCounters()[kMtjAlready]++; return; }
            if (!apply) { PatchCounters()[kMtjWould]++; return; }  // switch off: EA's row kept, counted only
            int value = (int)sMtjLargest.GetValue(g);
            ObjectPicker.TextColumn c = new ObjectPicker.TextColumn(EAText.GetMoneyString(value));
            c.SortValue = value;
            c.TooltipText = def.PlantDescription;
            r.ColumnInfo[2] = c;
            PatchCounters()[kMtjFixed]++;
        }

        public class MtjHook
        {
            public List<ObjectPicker.TabInfo> TabsHook()
            {
                List<ObjectPicker.TabInfo> tabs = TabsOrig();
                try { MtjFix((Gardening)(object)this, tabs, ShortcutOn("moneytreejournal")); }
                catch (Exception) { PatchCounters()[kMtjErrors]++; }
                return tabs;
            }

            public List<ObjectPicker.TabInfo> TabsOrig() { return null; }  // receives Gardening.get_SecondaryTabs
        }
    }
}
