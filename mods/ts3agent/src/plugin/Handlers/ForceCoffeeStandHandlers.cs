using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Seasons;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/12267 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A line that starts with "setup:" is no verdict. The funds, the menu of the stand and the machine's recipe are put back.
    public static partial class Handlers
    {
        static void RegisterForceCoffeeStand()
        {
            Dispatcher.Register("baristapays_force", delegate (Args a) { return FcsRun(a, 0); });
            Dispatcher.Register("standemptytype_force", delegate (Args a) { return FcsRun(a, 1); });
            Dispatcher.Register("baristacancel_force", delegate (Args a) { return FcsRun(a, 2); });
            Dispatcher.Register("coffeenorecipe_force", delegate (Args a) { return FcsRun(a, 3); });
        }

        static readonly string[] kFcsSwitch = { "baristapays", "standemptytype", "baristacancel", "coffeenorecipe" };
        const int kFcsWould = 115643;
        const BindingFlags kFcsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate BaseFoodStand.FoodType FcsKind(Sim s);
        static int[] sFcsBase;
        static bool sFcsSet, sFcsBug, sFcsServed, sFcsStop;
        static string sFcsWhat;
        static Sim sFcsSim;
        static BaristaBar sFcsBar;
        static int sFcsFunds = -1, sFcsPrice;
        static float sFcsHunger;
        static ConcessionsStand sFcsStand;
        static readonly Dictionary<object, object> sFcsSeasons = new Dictionary<object, object>();
        static FieldInfo sFcsSeason;
        static SimDescription sFcsMaker;
        static HotBeverageMachine sFcsMachine;
        static object sFcsPlain, sFcsOldDrink;
        static FieldInfo sFcsDrink;
        static HotBeverageMachine.Cup sFcsCup;
        static readonly List<GameObject> sFcsMade = new List<GameObject>();

        static object FcsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcsUndo(); sFcsSet = true; FcsSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFcsSet; FcsUndo(); return r; }
            if (!sFcsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115654) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcsBase = (int[])c.Clone(); FcsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part != 1) FcsRead(part);
            int ws = kFcsWould + 3 * part;
            int would = c[ws] - sFcsBase[ws], fixd = c[ws + 1] - sFcsBase[ws + 1], err = c[ws + 2] - sFcsBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFcsBug ? "BROKEN" : fixd > 0 && would == 0 && !sFcsBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFcsWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static GameObject FcsReal(Type t, Vector3 near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().Replace(" ", "").IndexOf(t == typeof(Counter) ? "counter" : "coffee") < 0
                    && ((p.ObjectInstanceName ?? "").IndexOf(t.Name) < 0)) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFcsMade.Add(o);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue");
        }

        static void FcsSetup(int part)
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null) throw new McpException("setup: no active Sim with a home");
            if (part == 1)
            {
                sFcsStand = new ConcessionsStand();
                if (ConcessionsStand.SeasonalFoodData.sSeasonalFoodData.Count == 0) throw new McpException("setup: no food for the stand (Seasons is not installed)");
                // Winter's menu without changing the season: ice cream is sold in no season.
                sFcsSeason = typeof(ConcessionsStand.SeasonalFoodData).GetField("mAvailableSeasons", kFcsAll);
                foreach (BaseFoodStand.BaseFoodData d in ConcessionsStand.SeasonalFoodData.sSeasonalFoodData.Values)
                    if (d.FoodType == BaseFoodStand.FoodType.IceCream) { sFcsSeasons[d] = sFcsSeason.GetValue(d); sFcsSeason.SetValue(d, Enum.ToObject(typeof(Season), 0)); }
                if (sFcsSeasons.Count == 0) throw new McpException("setup: no ice cream in the table");
                sFcsSim = a;
                sFcsHunger = a.Motives.GetMotiveValue(CommodityKind.Hunger);
                a.Motives.SetValue(CommodityKind.Hunger, 50f);
                return;
            }
            if (part == 3)
            {
                Type make = typeof(HotBeverageMachine).GetNestedType("MakeHotBeverage", kFcsAll);
                sFcsPlain = make.GetField("NormalSingleton", kFcsAll).GetValue(null);
                sFcsDrink = make.GetNestedType("Definition", kFcsAll).GetField("Drink", kFcsAll);
                sFcsMaker = Sims3.Gameplay.CAS.Genetics.MakeSim(CASAgeGenderFlags.Adult);
                Household.NpcHousehold.Add(sFcsMaker);
                Sim n = sFcsMaker.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome));
                if (n == null) throw new McpException("setup: the test Sim has no body");
                foreach (HotBeverageMachine m in Sims3.Gameplay.Queries.GetObjects<HotBeverageMachine>())
                    if (sFcsMachine == null && m.LotCurrent == a.LotHome && m.Parent is Counter && !m.InUse) sFcsMachine = m;
                if (sFcsMachine == null)
                {
                    GameObject counter = FcsReal(typeof(Counter), n.Position);
                    World.FindGoodLocationParams at = new World.FindGoodLocationParams(n.Position);
                    if (!GlobalFunctions.PlaceAtGoodLocation(counter, at, false)) throw new McpException("setup: no room for a counter");
                    sFcsMachine = (HotBeverageMachine)FcsReal(typeof(HotBeverageMachine), n.Position);
                    if (!sFcsMachine.ParentToSlot(counter, Slot.ContainmentSlot_0)) throw new McpException("setup: the machine does not go on the counter");
                }
                sFcsOldDrink = sFcsDrink.GetValue(sFcsPlain);
                sFcsDrink.SetValue(sFcsPlain, null);  // as after the start of the game, before any row was named
                return;
            }
            foreach (BaristaBar b in Sims3.Gameplay.Queries.GetObjects<BaristaBar>())
                if (sFcsBar == null && b.InteractionTestAvailability() && !b.CurrentRole.SimInRole.IsSelectable) sFcsBar = b;
            if (sFcsBar == null) throw new McpException("setup: no coffee bar with a barista at work in this town (try another hour)");
            sFcsSim = a;
            a.InteractionQueue.CancelAllInteractions();
            World.FindGoodLocationParams near = new World.FindGoodLocationParams(sFcsBar.Position);
            if (!GlobalFunctions.PlaceAtGoodLocation(a, near, false)) throw new McpException("setup: no room for the customer at the bar");
            sFcsFunds = a.FamilyFunds;
            if (sFcsFunds < 1000) a.ModifyFunds(1000);
        }

        static void FcsTrigger(int part, Dictionary<string, object> r)
        {
            sFcsServed = false; sFcsStop = false; sFcsPrice = 0; sFcsCup = null;
            if (part == 1)
            {
                // bind-ok: EA's own draw, private, called through a delegate so that the hook in it runs
                FcsKind draw = (FcsKind)Delegate.CreateDelegate(typeof(FcsKind), sFcsStand, typeof(BaseFoodStand).GetMethod("GetAutonomousFoodType", kFcsAll, null, new Type[] { typeof(Sim) }, null));
                int none = 0;
                for (int i = 0; i < 100; i++) if (sFcsStand.GetAvailibleFoodGuids(draw(sFcsSim), sFcsSim).Count == 0) none++;
                sFcsBug = none > 0;
                sFcsWhat = "100 own choices at a stand without ice cream: " + none + " end with nothing";
                return;
            }
            if (part == 3)
            {
                Sim n = sFcsMaker.CreatedSim;
                InteractionInstance make = ((InteractionDefinition)sFcsPlain).CreateInstance(sFcsMachine, n, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!n.InteractionQueue.Add(make)) throw new McpException("setup: the order for coffee was not taken");
                FcsWatch(delegate
                {
                    if (sFcsCup == null) sFcsCup = n.GetObjectInRightHand() as HotBeverageMachine.Cup;
                    if (sFcsCup == null || n.InteractionQueue.RunningInteraction is EatHeldFood == false) return false;
                    sFcsServed = true;
                    return true;
                });
                return;
            }
            Sim a = sFcsSim;
            InteractionInstance order;
            if (part == 0)
            {
                InteractionDefinition any = (InteractionDefinition)typeof(BaristaBar).GetNestedType("BuyDrink", kFcsAll).GetField("Singleton", kFcsAll).GetValue(null);
                List<InteractionObjectPair> rows = new List<InteractionObjectPair>();
                any.AddInteractions(new InteractionObjectPair(any, sFcsBar), a, rows);
                InteractionDefinition pick = null;
                string shown = null;
                foreach (InteractionObjectPair row in rows)
                {
                    InteractionInstanceParameters q = new InteractionInstanceParameters(row, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback why = null;
                    if (pick != null || !IUtil.IsPass(row.InteractionDefinition.Test(ref q, ref why))) continue;
                    int cost = ((BaristaBar.DrinkInfo)row.InteractionDefinition.GetType().GetField("mDrink", kFcsAll).GetValue(row.InteractionDefinition)).mDrinkCost;
                    if (cost <= 0) continue;
                    pick = row.InteractionDefinition; sFcsPrice = cost; shown = pick.GetInteractionName(ref q);
                }
                if (pick == null) throw new McpException("setup: no drink with a price (University Life is not installed?)");
                r["row"] = shown;
                if (shown == null || shown.IndexOf(sFcsPrice.ToString()) < 0) throw new McpException("control: the row does not show the price " + sFcsPrice + ": " + shown);
                order = pick.CreateInstance(sFcsBar, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                FcsWatch(delegate
                {
                    if (!(a.GetObjectInRightHand() is BaristaBarGlass)) return false;
                    sFcsServed = true;
                    return true;
                });
            }
            else
            {
                List<Recipe> snacks = sFcsBar.CreateSnackList();
                if (snacks.Count == 0) throw new McpException("setup: the bar has no snack");
                sFcsPrice = (int)typeof(BaristaBar).GetField("kCostOfSnack", kFcsAll).GetValue(null);
                order = new BaristaBar.BuySnackFromBar.Definition(snacks[0]).CreateInstance(sFcsBar.CurrentRole.SimInRole, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                FcsWatch(delegate
                {
                    BaristaBar.BuySnackFromBar s = a.InteractionQueue.RunningInteraction as BaristaBar.BuySnackFromBar;
                    if (s == null || !s.IsMaster || !s.StandardEntryCalled) return false;
                    a.AddExitReason(ExitReason.CancelExternal);  // what a click on the queue's picture does
                    sFcsServed = true;
                    return true;
                });
            }
            sFcsFunds = a.FamilyFunds;
            if (!a.InteractionQueue.Add(order)) throw new McpException("setup: the order was not taken");
        }

        delegate bool FcsStep();

        // Looks every tick until the step says it is done (at most three sim-hours).
        static void FcsWatch(FcsStep step)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                DateAndTime from = Sims3.Gameplay.Utilities.SimClock.CurrentTime();
                while (!sFcsStop && sFcsSet && Sims3.Gameplay.Utilities.SimClock.ElapsedTime(TimeUnit.Hours, from) < 3f && !step()) Simulator.Sleep(0u);
            }));
        }

        static void FcsRead(int part)
        {
            if (!sFcsServed) throw new McpException("setup: the order was not served yet (barista busy, no way to the bar, or too short a wait)");
            if (part == 3)
            {
                sFcsBug = sFcsCup.Contents == null;
                sFcsWhat = "a townie makes coffee before any row was named: cup without a recipe " + sFcsBug + ", sips left " + sFcsCup.FoodUnits + ", cup gone " + sFcsCup.HasBeenDestroyed;
                return;
            }
            int gone = sFcsFunds - sFcsSim.FamilyFunds;
            if (gone != 0 && gone != sFcsPrice) throw new McpException("control: price " + sFcsPrice + ", but " + gone + " is missing");
            sFcsBug = part == 0 ? gone == 0 : gone != 0;
            GameObject held = sFcsSim.GetObjectInRightHand();
            sFcsWhat = part == 0 ? "a drink shown for " + sFcsPrice + ", ordered at the bar: money gone " + gone
                : "a snack for " + sFcsPrice + " cancelled while it is served: money gone " + gone + ", still in the hand " + (held is IRemovableFromFridgeAsInitialRecipeStep);
        }

        static void FcsUndo()
        {
            sFcsStop = true;
            foreach (KeyValuePair<object, object> kv in sFcsSeasons) sFcsSeason.SetValue(kv.Key, kv.Value);
            sFcsSeasons.Clear();
            if (sFcsStand != null && sFcsSim != null) sFcsSim.Motives.SetValue(CommodityKind.Hunger, sFcsHunger);
            if (sFcsBar != null && sFcsSim != null)
            {
                sFcsSim.InteractionQueue.CancelAllInteractions();
                if (sFcsFunds >= 0) sFcsSim.ModifyFunds(sFcsFunds - sFcsSim.FamilyFunds);
            }
            if (sFcsDrink != null && sFcsPlain != null && sFcsDrink.GetValue(sFcsPlain) == null) sFcsDrink.SetValue(sFcsPlain, sFcsOldDrink);
            if (sFcsMaker != null && sFcsMaker.IsValidDescription)
            {
                if (sFcsMaker.CreatedSim != null) sFcsMaker.CreatedSim.Destroy();
                if (sFcsMaker.Household != null) sFcsMaker.Household.Remove(sFcsMaker);
                sFcsMaker.Dispose(true, false, false);
            }
            if (sFcsCup != null && !sFcsCup.HasBeenDestroyed) sFcsCup.Destroy();
            for (int i = sFcsMade.Count - 1; i >= 0; i--) if (!sFcsMade[i].HasBeenDestroyed) sFcsMade[i].Destroy();
            sFcsMade.Clear();
            sFcsMaker = null; sFcsMachine = null; sFcsPlain = null; sFcsOldDrink = null; sFcsDrink = null; sFcsCup = null; sFcsStand = null; sFcsBar = null; sFcsSim = null;
            sFcsFunds = -1; sFcsWhat = null; sFcsBug = false; sFcsSet = false; sFcsBase = null;
        }
    }
}
