using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Scenarios;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12244 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // roachunreachable makes a Sim and a roach and takes both away again; the others put funds and fame back.
    public static partial class Handlers
    {
        static void RegisterForceComplaints4()
        {
            Dispatcher.Register("roachunreachable_force", delegate (Args a) { return FcfRun(a, 0); });
            Dispatcher.Register("snackpaid_force", delegate (Args a) { return FcfRun(a, 1); });
            Dispatcher.Register("famekeep_force", delegate (Args a) { return FcfRun(a, 2); });
        }

        static readonly string[] kFcfSwitch = { "roachunreachable", "snackpaid", "famekeep" };
        static readonly int[] kFcfWould = { 115020, 115023, 115026 };
        const BindingFlags kFcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcfBase;
        static bool sFcfSet, sFcfBug;
        static string sFcfWhat;
        static SimDescription sFcfWorker, sFcfStar;
        static ScenarioRoach sFcfRoach;
        static Sim sFcfSim;
        static BaseFoodStand sFcfStand;
        static GameObject sFcfHeld;
        static int sFcfFunds = -1;
        static uint sFcfLevel, sFcfPoints;
        static bool sFcfMarked;

        static object FcfFixes(string field)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField(field, kFcfAll);
                if (f != null) return f.GetValue(null);
            }
            throw new McpException("ts3fixes is not loaded, or an older package");
        }

        static object FcfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcfUndo(); sFcfSet = true; FcfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcfSet; FcfUndo(); return r; }
            if (!sFcfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115028) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcfBase = (int[])c.Clone(); FcfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcfWould[part];
            int would = c[ws] - sFcfBase[ws], fixd = c[ws + 1] - sFcfBase[ws + 1], err = c[ws + 2] - sFcfBase[ws + 2];
            if (part == 0)
            {
                sFcfBug = !sFcfRoach.HasBeenDestroyed;
                sFcfWhat = "five orders to stomp a roach outside the world: roach still there " + sFcfBug;
            }
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFcfBug ? "BROKEN" : fixd > 0 && would == 0 && !sFcfBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFcfWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcfSetup(int part, Dictionary<string, object> r)
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null) throw new McpException("no active Sim with a home");
            if (part == 0)
            {
                sFcfWorker = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                Household.NpcHousehold.Add(sFcfWorker);
                if (sFcfWorker.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome)) == null) throw new McpException("the test Sim has no body");
                // Made as ResortManager makes one, but never put into the world: no plan can end there.
                sFcfRoach = GlobalFunctions.CreateObject("InsectJig", Vector3.OutOfWorld, 0, Vector3.UnitZ, "Sims3.Gameplay.Scenarios.ScenarioRoach", new InsectInitParameters(InsectType.BeetleCockroach)) as ScenarioRoach;
                if (sFcfRoach == null) throw new McpException("no roach could be made");
            }
            else if (part == 1)
            {
                ConcessionsStand[] all = Sims3.Gameplay.Queries.GetObjects<ConcessionsStand>();
                sFcfStand = all.Length > 0 ? all[0] : new ConcessionsStand();
                if (sFcfStand.FoodStandData == null || sFcfStand.FoodStandData.Count == 0) throw new McpException("no food for the stand (Seasons is not installed)");
                if (a.GetObjectInRightHand() != null) throw new McpException("the active Sim holds something already");
                sFcfSim = a;
                sFcfFunds = a.FamilyFunds;
                sFcfHeld = sFcfStand.CreateBeverage(true);
                if (sFcfHeld == null || !a.ParentToRightHand(sFcfHeld)) throw new McpException("nothing could be put into the hand");
                GameObject second = sFcfStand.CreateBeverage(true);
                bool both = second != null && a.ParentToRightHand(second);
                if (second != null) second.Destroy();
                if (both) throw new McpException("the hand takes a second thing, so this way to fail does not exist");
            }
            else
            {
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h.IsActive || h.LotHome == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                        if (sFcfStar == null && d.CelebrityManager != null && d.CanBeCelebrity && d.IsHuman && d.YoungAdultOrAbove) sFcfStar = d;
                }
                if (sFcfStar == null) throw new McpException("no Sim who can be a celebrity in an unplayed household (Late Night is not installed)");
                sFcfLevel = sFcfStar.CelebrityManager.Level;
                sFcfPoints = sFcfStar.CelebrityManager.Points;
                sFcfStar.CelebrityManager.ForceSetLevel(3);
                IDictionary played = (IDictionary)FcfFixes("sPlayed");  // this session's list only, the store of the save is not told
                if (!played.Contains(sFcfStar.Household.HouseholdId)) { played.Add(sFcfStar.Household.HouseholdId, true); sFcfMarked = true; }
            }
        }

        static void FcfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                InteractionDefinition stomp = (InteractionDefinition)typeof(ScenarioRoach).GetNestedType("StompInsect", kFcfAll).GetField("Singleton", kFcfAll).GetValue(null);
                Sim w = sFcfWorker.CreatedSim;
                int n = 0;
                for (int i = 0; i < 5; i++)
                    if (w.InteractionQueue.Add(stomp.CreateInstance(sFcfRoach, w, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) n++;
                r["orders"] = n;
                if (n != 5) throw new McpException("only " + n + " of 5 orders were taken");
            }
            else if (part == 1)
            {
                ushort guid = 0;
                int price = 0;
                foreach (KeyValuePair<ushort, BaseFoodStand.BaseFoodData> kv in sFcfStand.FoodStandData)
                    if (guid == 0 && kv.Value.FoodType == BaseFoodStand.FoodType.HotBeverage && (price = sFcfStand.GetPriceOfFoodForSim(kv.Value, sFcfSim)) > 0) guid = kv.Key;
                if (guid == 0) throw new McpException("no hot drink with a price");
                if (sFcfSim.FamilyFunds < price) throw new McpException("the household cannot pay");
                // EA's shopping dialog needs a player: its two effects (the funds noted before it, the price paid) are done here.
                IDictionary funds = (IDictionary)FcfFixes("sCmfFunds");
                int before = sFcfSim.FamilyFunds;
                funds[sFcfSim] = before;
                bool got;
                try
                {
                    sFcfSim.ModifyFunds(-price);
                    got = sFcfStand.CreateFoodAndPushConsumeOnSim(guid, sFcfSim);
                }
                finally { funds.Remove(sFcfSim); }
                if (got) throw new McpException("the snack was handed over");
                int lost = before - sFcfSim.FamilyFunds;
                if (lost != 0 && lost != price) throw new McpException("price " + price + ", but " + lost + " is missing");
                sFcfBug = lost == price;
                sFcfWhat = "a snack for " + price + " with the hand full: not handed over, money gone " + lost;
            }
            else
            {
                // EA's factory itself: it works also where story progression is switched off.
                Type maker = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.CelebrityLevelModification", true).GetNestedType("Factory", kFcfAll);
                StoryAction act = ((StoryActionFactory)Activator.CreateInstance(maker, true)).CreateAction(
                    new StoryProgressionService.StoryActionCreationParams("CelebrityLevelDown"), new ActionTuning("CelebrityLevelDown", 1f, 13));
                Type t = act.GetType();
                SimUtils.SimCreationSpec spec = SimUtils.SimCreationSpec.MakeFromSimDescription(sFcfStar);
                spec.CelebrityLevel--;  // as EA's constructor does for the Sim it draws
                t.GetField("mSimDescriptionId", kFcfAll).SetValue(act, sFcfStar.SimDescriptionId);
                t.GetField("mNewSim", kFcfAll).SetValue(act, spec);
                if (act.IsValid()) act.Execute();
                uint level = sFcfStar.CelebrityManager.Level;
                if (level != 2 && level != 3) throw new McpException("the level is " + level);
                sFcfBug = level == 2;
                sFcfWhat = "a star of level 3 in a household that was played, story progression wants to lower it: level " + level;
            }
        }

        static void FcfUndo()
        {
            if (sFcfRoach != null && !sFcfRoach.HasBeenDestroyed) sFcfRoach.Destroy();
            if (sFcfWorker != null && sFcfWorker.IsValidDescription)
            {
                if (sFcfWorker.CreatedSim != null) sFcfWorker.CreatedSim.Destroy();
                if (sFcfWorker.Household != null) sFcfWorker.Household.Remove(sFcfWorker);
                sFcfWorker.Dispose(true, false, false);
            }
            if (sFcfHeld != null && !sFcfHeld.HasBeenDestroyed) { sFcfHeld.UnParent(); sFcfHeld.Destroy(); }
            if (sFcfSim != null && sFcfFunds >= 0) sFcfSim.ModifyFunds(sFcfFunds - sFcfSim.FamilyFunds);
            if (sFcfStar != null)
            {
                sFcfStar.CelebrityManager.ForceSetLevel(sFcfLevel);
                typeof(CelebrityManager).GetField("mPoints", kFcfAll).SetValue(sFcfStar.CelebrityManager, sFcfPoints);
                if (sFcfMarked) ((IDictionary)FcfFixes("sPlayed")).Remove(sFcfStar.Household.HouseholdId);
            }
            sFcfRoach = null; sFcfWorker = null; sFcfHeld = null; sFcfSim = null; sFcfFunds = -1; sFcfStand = null; sFcfStar = null; sFcfMarked = false;
            sFcfWhat = null; sFcfBug = false; sFcfSet = false; sFcfBase = null;
        }
    }
}
