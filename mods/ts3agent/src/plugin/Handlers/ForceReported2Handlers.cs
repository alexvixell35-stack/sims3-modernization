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
            Dispatcher.Register("towniepoolid_force", delegate (Args a) { return FrpRun(a, 0); });
            Dispatcher.Register("ambrosiabowl_force", delegate (Args a) { return FrpRun(a, 1); });
        }

        static readonly string[] kFrpSwitch = { "towniepoolid", "ambrosiabowl" };
        static readonly int[] kFrpWould = { 112300, 112303 };
        const BindingFlags kFrpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrpBase;
        static bool sFrpSet;
        delegate void FrpPool(SimDescription d);
        static SimDescription sFrpWho;
        static bool sFrpIdSet, sFrpBowlYes;
        static Household sFrpHome, sFrpFamily;
        static ulong sFrpOldId;
        static ServingContainer sFrpBowl, sFrpPlate;

        static object FrpGet(object o, Type t, string f) { return t.GetField(f, kFrpAll).GetValue(o); }
        static void FrpSet(object o, Type t, string f, object v) { t.GetField(f, kFrpAll).SetValue(o, v); }

        static ServingContainer FrpDish(string name, Recipe recipe)
        {
            ServingContainer c = GlobalFunctions.CreateObjectOutOfWorld(name) as ServingContainer;
            if (c == null) throw new McpException("no " + name);
            c.CookingProcess = new CookingProcess(recipe, null, null, null, Recipe.MealDestination.Inventory, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, null, null, c, null);
            return c;
        }

        static object FrpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FrpUndo(); sFrpSet = true; FrpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFrpSet; FrpUndo(); return r; }
            if (!sFrpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112305) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrpBase = (int[])c.Clone(); FrpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrpWould[part];
            int would = c[ws] - sFrpBase[ws], fixd = c[ws + 1] - sFrpBase[ws + 1], err = c[ws + 2] - sFrpBase[ws + 2];
            bool bug;
            string detail = FrpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FrpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFrpSwitch[part];
            switch (sw)
            {
                case "towniepoolid":
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsSpecialHousehold || h.IsActive || h.IsTravelHousehold) continue;
                        if (sFrpWho == null && h.SimDescriptions.Count > 1)
                            foreach (SimDescription d in h.SimDescriptions)
                                if (d.IsHuman && d.YoungAdultOrAbove && !d.IsPregnant && d.AssignedRole == null && d.CreatedSim == null) { sFrpWho = d; sFrpHome = h; break; }
                    }
                    if (sFrpWho == null) throw new McpException("no Sim without a body in a household of two or more");
                    foreach (Household h in Household.sHouseholdList)
                        if (h != null && h != sFrpHome && h.LotHome != null && !h.IsSpecialHousehold && !h.IsActive && !h.IsTravelHousehold && h.CanAddSimDescriptionToHousehold(sFrpWho)) { sFrpFamily = h; break; }
                    if (sFrpFamily == null) throw new McpException("no family with a home and room for one more");
                    sFrpOldId = (ulong)FrpGet(null, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mLastHouseholdId");
                    sFrpIdSet = true;
                    r["family"] = sFrpFamily.HouseholdId;
                    break;
                }
                case "ambrosiabowl":
                {
                    Recipe recipe;
                    if (!Recipe.NameToRecipeHash.TryGetValue("Ambrosia", out recipe) || recipe == null) throw new McpException("no recipe Ambrosia");
                    sFrpBowl = FrpDish("BowlLarge", recipe);
                    sFrpPlate = FrpDish("PlateServing", recipe);
                    break;
                }
            }
        }

        static void FrpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFrpSwitch[part];
            switch (sw)
            {
                case "towniepoolid":
                {
                    FrpSet(null, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mLastHouseholdId", sFrpFamily.HouseholdId);
                    sFrpHome.Remove(sFrpWho);
                    ((FrpPool)Delegate.CreateDelegate(typeof(FrpPool), typeof(Sims3.Gameplay.ActorSystems.RoommateManager).GetMethod("PutRoommateInTowniePool", kFrpAll)))(sFrpWho);  // bind-ok: static
                    break;
                }
                case "ambrosiabowl":
                {
                    sFrpBowlYes = sFrpBowl.Replicatable;
                    break;
                }
            }
        }

        static string FrpRead(int part, out bool bug)
        {
            switch (kFrpSwitch[part])
            {
                case "towniepoolid":
                    bug = sFrpWho.Household == sFrpFamily;
                    return "the saved household id is that of a family with a home: the leaving roommate joined the family " + bug + ", has a household " + (sFrpWho.Household != null);
                default:
                    bug = sFrpBowlYes;
                    return "Ambrosia in the mixing bowl: may be stored in the replicator " + sFrpBowlYes;
            }
        }

        static void FrpUndo()
        {
            if (sFrpIdSet)
            {
                sFrpIdSet = false;
                FrpSet(null, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mLastHouseholdId", sFrpOldId);
                if (sFrpWho.Household != sFrpHome)
                {
                    if (sFrpWho.Household != null) sFrpWho.Household.Remove(sFrpWho);  // the last one of a household takes it along
                    sFrpHome.Add(sFrpWho);
                }
            }
            if (sFrpBowl != null) sFrpBowl.Destroy();
            if (sFrpPlate != null) sFrpPlate.Destroy();
            sFrpWho = null; sFrpHome = null; sFrpFamily = null; sFrpBowl = null; sFrpPlate = null; sFrpBowlYes = false;
            sFrpSet = false; sFrpBase = null;
        }
    }
}
