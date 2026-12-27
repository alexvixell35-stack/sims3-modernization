using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repro for docs/2223 (repro moneytreejournal-force; op run prints "moneytreejournal force (switch off|on): ...;
    // verdict: BROKEN|FIXED|NOBUG" with the counter deltas). A Gardening skill that belongs to nobody gets a Money Tree with
    // a bag of 1234 and the harvest of another plant, and EA's journal builds its plants tab from it. For that one call the Money Tree
    // takes the other plant's text key, so its name is not "Money Tree": what every game language but English gives.
    public static partial class Handlers
    {
        static void RegisterForceMoneyTree() { Dispatcher.Register("moneytreejournal_force", MoneyTreeForce); }

        static object MoneyTreeForce(Args a)
        {
            RequireLive();
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 16252) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            PlantDefinition tree = PlantDefinition.GetPlantDefinition("Money Tree"), apple = null;
            foreach (PlantDefinition d in PlantDefinition.mDictionary.Values) if (apple == null && d != tree && d.Name != "Money Tree") apple = d;
            if (tree == null || apple == null) throw new McpException("no Money Tree or no other plant among the " + PlantDefinition.mDictionary.Count + " of the plant list");
            Gardening g = new Gardening(SkillNames.Gardening);
            Dictionary<string, Gardening.PlantInfo> harvest = new Dictionary<string, Gardening.PlantInfo>();
            harvest[apple.PlantName] = new Gardening.PlantInfo { HarvestablesCount = 3, BestQuality = Quality.Nice };
            harvest["Money Tree"] = new Gardening.PlantInfo { HarvestablesCount = 2 };
            typeof(Gardening).GetField("mHarvestCounts", f).SetValue(g, harvest);
            typeof(Gardening).GetField("mMoneyBagLargestValue", f).SetValue(g, 1234);
            FieldInfo key = typeof(PlantDefinition).GetField("LocalizationKeyPlantName", f);
            object english = key.GetValue(tree);
            int fixedWas = c[12150], alreadyWas = c[12151], errWas = c[12152], wouldWas = c[16252];
            List<ObjectPicker.TabInfo> tabs;
            string name;
            key.SetValue(tree, key.GetValue(apple));
            try { name = tree.Name; tabs = g.SecondaryTabs; }
            finally { key.SetValue(tree, english); }
            ObjectPicker.TextColumn shown = tabs[0].RowInfo[1].ColumnInfo[2] as ObjectPicker.TextColumn, other = tabs[0].RowInfo[0].ColumnInfo[2] as ObjectPicker.TextColumn;
            string want = EAText.GetMoneyString(1234);
            int fixd = c[12150] - fixedWas, err = c[12152] - errWas, would = c[16252] - wouldWas;
            bool right = shown.BodyText == want;
            string verdict = err > 0 || other.BodyText == want ? "NOBUG" : would > 0 && fixd == 0 && !right ? "BROKEN" : fixd > 0 && would == 0 && right ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "moneytreejournal force (switch " + (ModOn("moneytreejournal") == true ? "on" : "off") + "): the Money Tree is called '" + name + "', largest bag " + want
                + ", its row shows '" + shown.BodyText + "' (sorted as " + shown.SortValue + "), the other plant's row '" + other.BodyText + "'; would " + would + ", fixed " + fixd
                + ", right already " + (c[12151] - alreadyWas) + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }
    }
}
