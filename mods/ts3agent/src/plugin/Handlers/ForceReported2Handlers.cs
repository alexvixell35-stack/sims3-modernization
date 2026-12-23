using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12212 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // towniepoolid moves an NPC without a body and moves him back.
    public static partial class Handlers
    {
        static void RegisterForceReported2()
        {
            Dispatcher.Register("towniepoolid_force", delegate (Args a) { return FrpqRun(a, 0); });
            Dispatcher.Register("ambrosiabowl_force", delegate (Args a) { return FrpqRun(a, 1); });
        }

        static readonly string[] kFrpqSwitch = { "towniepoolid", "ambrosiabowl" };
        static readonly int[] kFrpqWould = { 112300, 112303 };
        const BindingFlags kFrpqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrpqBase;
        static bool sFrpqSet;
        delegate void FrpqPool(SimDescription d);
        static SimDescription sFrpqWho;
        static bool sFrpqIdSet, sFrpqBowlYes;
        static Household sFrpqHome, sFrpqFamily;
        static ulong sFrpqOldId;
        static ServingContainer sFrpqBowl, sFrpqPlate;

        static object FrpqGet(object o, Type t, string f) { return t.GetField(f, kFrpqAll).GetValue(o); }
        static void FrpqSet(object o, Type t, string f, object v) { t.GetField(f, kFrpqAll).SetValue(o, v); }

        static ServingContainer FrpqDish(string name, Recipe recipe)
        {
            ServingContainer c = GlobalFunctions.CreateObjectOutOfWorld(name) as ServingContainer;
            if (c == null) throw new McpException("no " + name);
            c.CookingProcess = new CookingProcess(recipe, null, null, null, Recipe.MealDestination.Inventory, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, null, null, c, null);
            return c;
        }

        static object FrpqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrpqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrpqUndo(); sFrpqSet = true; FrpqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrpqSet; FrpqUndo(); return r; }
            if (!sFrpqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112305) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrpqBase = (int[])c.Clone(); FrpqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrpqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrpqWould[part];
            int would = c[ws] - sFrpqBase[ws], fixd = c[ws + 1] - sFrpqBase[ws + 1], err = c[ws + 2] - sFrpqBase[ws + 2];
            bool bug;
            string detail = FrpqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrpqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrpqSwitch[part];
            switch (sw)
            {
                case "towniepoolid":
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsSpecialHousehold || h.IsActive || h.IsTravelHousehold) continue;
                        if (sFrpqWho == null && h.SimDescriptions.Count > 1)
                            foreach (SimDescription d in h.SimDescriptions)
                                if (d.IsHuman && d.YoungAdultOrAbove && !d.IsPregnant && d.AssignedRole == null && d.CreatedSim == null) { sFrpqWho = d; sFrpqHome = h; break; }
                    }
                    if (sFrpqWho == null) throw new McpException("no Sim without a body in a household of two or more");
                    foreach (Household h in Household.sHouseholdList)
                        if (h != null && h != sFrpqHome && h.LotHome != null && !h.IsSpecialHousehold && !h.IsActive && !h.IsTravelHousehold && h.CanAddSimDescriptionToHousehold(sFrpqWho)) { sFrpqFamily = h; break; }
                    if (sFrpqFamily == null) throw new McpException("no family with a home and room for one more");
                    sFrpqOldId = (ulong)FrpqGet(null, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mLastHouseholdId");
                    sFrpqIdSet = true;
                    r["family"] = sFrpqFamily.HouseholdId;
                    break;
                }
                case "ambrosiabowl":
                {
                    Recipe recipe;
                    if (!Recipe.NameToRecipeHash.TryGetValue("Ambrosia", out recipe) || recipe == null) throw new McpException("no recipe Ambrosia");
                    sFrpqBowl = FrpqDish("BowlLarge", recipe);
                    sFrpqPlate = FrpqDish("PlateServing", recipe);
                    break;
                }
            }
        }

        static void FrpqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrpqSwitch[part];
            switch (sw)
            {
                case "towniepoolid":
                {
                    FrpqSet(null, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mLastHouseholdId", sFrpqFamily.HouseholdId);
                    sFrpqHome.Remove(sFrpqWho);
                    ((FrpqPool)Delegate.CreateDelegate(typeof(FrpqPool), typeof(Sims3.Gameplay.ActorSystems.RoommateManager).GetMethod("PutRoommateInTowniePool", kFrpqAll)))(sFrpqWho);  // bind-ok: static
                    break;
                }
                case "ambrosiabowl":
                {
                    sFrpqBowlYes = sFrpqBowl.Replicatable;
                    break;
                }
            }
        }

        static string FrpqRead(int part, out bool bug)
        {
            switch (kFrpqSwitch[part])
            {
                case "towniepoolid":
                    bug = sFrpqWho.Household == sFrpqFamily;
                    return "the saved household id is that of a family with a home: the leaving roommate joined the family " + bug + ", has a household " + (sFrpqWho.Household != null);
                default:
                    bug = sFrpqBowlYes;
                    return "Ambrosia in the mixing bowl: may be stored in the replicator " + sFrpqBowlYes;
            }
        }

        static void FrpqUndo()
        {
            if (sFrpqIdSet)
            {
                sFrpqIdSet = false;
                FrpqSet(null, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mLastHouseholdId", sFrpqOldId);
                if (sFrpqWho.Household != sFrpqHome)
                {
                    if (sFrpqWho.Household != null) sFrpqWho.Household.Remove(sFrpqWho);  // the last one of a household takes it along
                    sFrpqHome.Add(sFrpqWho);
                }
            }
            if (sFrpqBowl != null) sFrpqBowl.Destroy();
            if (sFrpqPlate != null) sFrpqPlate.Destroy();
            sFrpqWho = null; sFrpqHome = null; sFrpqFamily = null; sFrpqBowl = null; sFrpqPlate = null; sFrpqBowlYes = false;
            sFrpqSet = false; sFrpqBase = null;
        }
    }
}
