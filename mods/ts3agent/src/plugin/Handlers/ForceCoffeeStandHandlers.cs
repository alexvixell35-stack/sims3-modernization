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
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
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
            Dispatcher.Register("baristapays_force", delegate (Args a) { return FcofRun(a, 0); });
            Dispatcher.Register("standemptytype_force", delegate (Args a) { return FcofRun(a, 1); });
            Dispatcher.Register("baristacancel_force", delegate (Args a) { return FcofRun(a, 2); });
            Dispatcher.Register("coffeenorecipe_force", delegate (Args a) { return FcofRun(a, 3); });
        }

        static readonly string[] kFcofSwitch = { "baristapays", "standemptytype", "baristacancel", "coffeenorecipe" };
        const int kFcofWould = 115643;
        const BindingFlags kFcofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate BaseFoodStand.FoodType FcofKind(Sim s);
        static int[] sFcofBase;
        static bool sFcofSet, sFcofBug, sFcofServed, sFcofStop;
        static string sFcofWhat;
        static Sim sFcofSim;
        static BaristaBar sFcofBar;
        static int sFcofPrice, sFcofLent;  // lent: money given by setup, taken back by undo
        static int sFcofPaid, sFcofBack, sFcofOther;  // changes of the family's funds while the order runs: the price gone, the price back, all else (bills, wages)
        static float sFcofHunger;
        static ConcessionsStand sFcofStand;
        static readonly Dictionary<object, object> sFcofSeasons = new Dictionary<object, object>();
        static FieldInfo sFcofSeason;
        static SimDescription sFcofMaker;
        static HotBeverageMachine sFcofMachine;
        static Role sFcofRole;
        static object sFcofPlain, sFcofOldDrink;
        static FieldInfo sFcofDrink;
        static HotBeverageMachine.Cup sFcofCup;
        static readonly List<GameObject> sFcofMade = new List<GameObject>();

        static object FcofRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcofUndo(); sFcofSet = true; FcofSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFcofSet; FcofUndo(); return r; }
            if (!sFcofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115654) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcofBase = (int[])c.Clone(); FcofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part != 1) FcofRead(part);
            int ws = kFcofWould + 3 * part;
            int would = c[ws] - sFcofBase[ws], fixd = c[ws + 1] - sFcofBase[ws + 1], err = c[ws + 2] - sFcofBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFcofBug ? "BROKEN" : fixd > 0 && would == 0 && !sFcofBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFcofWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The coffee bar, the counter and the machine by their resource keys (not everything is in the buy catalogue), else from the catalogue.
        static GameObject FcofReal(Type t, Vector3 near)
        {
            ResourceKey key = t == typeof(BaristaBar) ? new ResourceKey(0x98DB7E, 0x319E4F1D, 0x88000000) : t == typeof(Counter) ? new ResourceKey(0x1126, 0x319E4F1D, 0) : new ResourceKey(0x561, 0x319E4F1D, 0);
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(key) as GameObject;
            if (g != null && t.IsInstanceOfType(g)) { sFcofMade.Add(g); return g; }
            if (g != null) g.Destroy();
            foreach (BuildBuyProduct p in Catalog())
            {
                if (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().Replace(" ", "").IndexOf(t == typeof(Counter) ? "counter" : t == typeof(BaristaBar) ? "barista" : "coffee") < 0
                    && ((p.ObjectInstanceName ?? "").IndexOf(t.Name) < 0)) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sFcofMade.Add(o);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue");
        }

        // A Sim of the household whom EA lets order here: no robot (they don't eat and get no drinks) and with a Hunger motive.
        static Sim FcofGuest()
        {
            Sim best = null;
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != null && s.InWorld && s.IsHuman && !s.SimDescription.IsRobot && s.SimDescription.TeenOrAbove && s.Motives.HasMotive(CommodityKind.Hunger) && s.InteractionQueue != null && (best == null || s == Sim.ActiveActor)) best = s;
            if (best == null) throw new McpException("setup: no teen or adult in the household who eats (all robots or occults without hunger?)");
            return best;
        }

        static void FcofSetup(int part)
        {
            if (Sim.ActiveActor == null || Sim.ActiveActor.LotHome == null) throw new McpException("setup: no active Sim with a home");
            Sim a = part == 3 ? Sim.ActiveActor : FcofGuest();
            if (part == 1)
            {
                sFcofStand = new ConcessionsStand();
                if (ConcessionsStand.SeasonalFoodData.sSeasonalFoodData.Count == 0) throw new McpException("setup: no food for the stand (Seasons is not installed)");
                // Winter's menu without changing the season: ice cream is sold in no season.
                sFcofSeason = typeof(ConcessionsStand.SeasonalFoodData).GetField("mAvailableSeasons", kFcofAll);
                foreach (BaseFoodStand.BaseFoodData d in ConcessionsStand.SeasonalFoodData.sSeasonalFoodData.Values)
                    if (d.FoodType == BaseFoodStand.FoodType.IceCream) { sFcofSeasons[d] = sFcofSeason.GetValue(d); sFcofSeason.SetValue(d, Enum.ToObject(typeof(Season), 0)); }
                if (sFcofSeasons.Count == 0) throw new McpException("setup: no ice cream in the table");
                sFcofSim = a;
                sFcofHunger = a.Motives.GetMotiveValue(CommodityKind.Hunger);
                a.Motives.SetValue(CommodityKind.Hunger, 50f);
                if (a.Motives.GetMotiveValue(CommodityKind.Hunger) < sFcofStand.HungerToDisallowDrinks) throw new McpException("setup: the Sim counts as very hungry, EA gives him food only");
                return;
            }
            if (part == 3)
            {
                Type make = typeof(HotBeverageMachine).GetNestedType("MakeHotBeverage", kFcofAll);
                sFcofPlain = make.GetField("NormalSingleton", kFcofAll).GetValue(null);
                sFcofDrink = make.GetNestedType("Definition", kFcofAll).GetField("Drink", kFcofAll);
                sFcofMaker = Sims3.Gameplay.CAS.Genetics.MakeSim(CASAgeGenderFlags.Adult);
                Household.NpcHousehold.Add(sFcofMaker);
                Sim n = sFcofMaker.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome));
                if (n == null) throw new McpException("setup: the test Sim has no body");
                foreach (HotBeverageMachine m in Sims3.Gameplay.Queries.GetObjects<HotBeverageMachine>())
                    if (sFcofMachine == null && m.LotCurrent == a.LotHome && m.Parent is Counter && !m.InUse) sFcofMachine = m;
                if (sFcofMachine == null)
                {
                    GameObject counter = FcofReal(typeof(Counter), n.Position);
                    World.FindGoodLocationParams at = new World.FindGoodLocationParams(n.Position);
                    if (!GlobalFunctions.PlaceAtGoodLocation(counter, at, false)) throw new McpException("setup: no room for a counter");
                    sFcofMachine = (HotBeverageMachine)FcofReal(typeof(HotBeverageMachine), n.Position);
                    if (!sFcofMachine.ParentToSlot(counter, Slot.ContainmentSlot_0)) throw new McpException("setup: the machine does not go on the counter");
                }
                sFcofOldDrink = sFcofDrink.GetValue(sFcofPlain);
                sFcofDrink.SetValue(sFcofPlain, null);  // as after the start of the game, before any row was named
                return;
            }
            // simler90's core has its own order: no cancel test behind the payment, the Sim eats on, and baristacancel stands down.
            if (part == 2 && typeof(BaristaBar.BuyDrinkFromBar).GetMethod("Cleanup", kFcofAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) != null)
                throw new McpException("setup: the order at the coffee bar is simler90's, which has no such fault; this test needs a game without his core mod");
            foreach (BaristaBar b in Sims3.Gameplay.Queries.GetObjects<BaristaBar>())
                if (sFcofBar == null && b.InteractionTestAvailability() && !b.CurrentRole.SimInRole.IsSelectable) sFcofBar = b;
            if (sFcofBar == null) FcofOwnBar(a);
            sFcofSim = a;
            a.InteractionQueue.CancelAllInteractions();
            World.FindGoodLocationParams near = new World.FindGoodLocationParams(sFcofBar.Position);
            if (!GlobalFunctions.PlaceAtGoodLocation(a, near, false)) throw new McpException("setup: no room for the customer at the bar");
            if (a.FamilyFunds < 1000) { a.ModifyFunds(1000); sFcofLent = 1000; }
        }

        // No staffed coffee bar in this town: one is placed on an empty community lot (EA allows the order on no other lot), and a test Sim gets the role.
        // Taken away again by undo.
        static void FcofOwnBar(Sim a)
        {
            BaristaBar bar = (BaristaBar)FcofReal(typeof(BaristaBar), a.Position);
            bool placed = false;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || new List<Sim>(l.GetSims()).Count > 0) continue;
                for (int i = 0; i < 5 && !placed; i++)
                    placed = GlobalFunctions.PlaceAtGoodLocation(bar, new World.FindGoodLocationParams(l.GetRandomPosition(true, true)), false) && bar.LotCurrent == l;
                if (placed) break;
            }
            if (!placed) throw new McpException("setup: no room for a coffee bar on an empty community lot");
            sFcofMaker = Sims3.Gameplay.CAS.Genetics.MakeSim(CASAgeGenderFlags.Adult);
            Household.NpcHousehold.Add(sFcofMaker);
            Sim n = sFcofMaker.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome));
            if (n == null) throw new McpException("setup: the test barista has no body");
            sFcofRole = new BaristaBarTender(RoleData.GetData(Role.RoleType.BaristaBarTender, GameUtils.GetCurrentWorld(), true), sFcofMaker, bar);
            bar.CurrentRole = sFcofRole;
            // The working hours are skipped: the role counts as begun.
            typeof(Role).GetField("mIsActive", kFcofAll).SetValue(sFcofRole, true);
            World.FindGoodLocationParams near = new World.FindGoodLocationParams(bar.Position);
            if (!GlobalFunctions.PlaceAtGoodLocation(n, near, false)) throw new McpException("setup: no room for the barista");
            if (!bar.InteractionTestAvailability()) throw new McpException("setup: the coffee bar we placed does not count as staffed");
            sFcofBar = bar;
        }

        static void FcofTrigger(int part, Dictionary<string, object> r)
        {
            sFcofServed = false; sFcofStop = false; sFcofPrice = 0; sFcofCup = null;
            if (part == 1)
            {
                // EA's own draw, private, called through a delegate so that the hook in it runs
                FcofKind draw = (FcofKind)Delegate.CreateDelegate(typeof(FcofKind), sFcofStand, typeof(BaseFoodStand).GetMethod("GetAutonomousFoodType", kFcofAll, null, new Type[] { typeof(Sim) }, null));  // bind-ok
                int none = 0;
                for (int i = 0; i < 100; i++) if (sFcofStand.GetAvailibleFoodGuids(draw(sFcofSim), sFcofSim).Count == 0) none++;
                sFcofBug = none > 0;
                sFcofWhat = "100 own choices at a stand without ice cream: " + none + " end with nothing";
                return;
            }
            if (part == 3)
            {
                Sim n = sFcofMaker.CreatedSim;
                InteractionInstance make = ((InteractionDefinition)sFcofPlain).CreateInstance(sFcofMachine, n, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!n.InteractionQueue.Add(make)) throw new McpException("setup: the order for coffee was not taken");
                FcofWatch(delegate
                {
                    if (sFcofCup == null) sFcofCup = n.GetObjectInRightHand() as HotBeverageMachine.Cup;
                    if (sFcofCup == null || n.InteractionQueue.RunningInteraction is EatHeldFood == false) return false;
                    sFcofServed = true;
                    return true;
                });
                return;
            }
            Sim a = sFcofSim;
            InteractionInstance order;
            if (part == 0)
            {
                InteractionDefinition any = (InteractionDefinition)typeof(BaristaBar).GetNestedType("BuyDrink", kFcofAll).GetField("Singleton", kFcofAll).GetValue(null);
                List<InteractionObjectPair> rows = new List<InteractionObjectPair>();
                any.AddInteractions(new InteractionObjectPair(any, sFcofBar), a, rows);
                InteractionDefinition pick = null;
                int pass = 0;
                string shown = null;
                foreach (InteractionObjectPair row in rows)
                {
                    InteractionInstanceParameters q = new InteractionInstanceParameters(row, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback why = null;
                    if (pick != null || !IUtil.IsPass(row.InteractionDefinition.Test(ref q, ref why))) continue;
                    pass++;
                    int cost = ((BaristaBar.DrinkInfo)row.InteractionDefinition.GetType().GetField("mDrink", kFcofAll).GetValue(row.InteractionDefinition)).mDrinkCost;
                    if (cost <= 0) continue;
                    pick = row.InteractionDefinition; sFcofPrice = cost; shown = pick.GetInteractionName(ref q);
                }
                if (pick == null) throw new McpException("setup: no drink with a price: " + rows.Count + " rows, " + pass + " pass EA's test");
                r["row"] = shown;
                if (shown == null || shown.IndexOf(sFcofPrice.ToString()) < 0) throw new McpException("control: the row does not show the price " + sFcofPrice + ": " + shown);
                order = pick.CreateInstance(sFcofBar, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                FcofWatch(delegate
                {
                    if (!(a.GetObjectInRightHand() is BaristaBarGlass)) return false;
                    sFcofServed = true;
                    return true;
                });
            }
            else
            {
                List<Recipe> snacks = sFcofBar.CreateSnackList();
                if (snacks.Count == 0) throw new McpException("setup: the bar has no snack");
                sFcofPrice = (int)typeof(BaristaBar).GetField("kCostOfSnack", kFcofAll).GetValue(null);
                order = new BaristaBar.BuySnackFromBar.Definition(snacks[0]).CreateInstance(sFcofBar.CurrentRole.SimInRole, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                FcofWatch(delegate
                {
                    BaristaBar.BuySnackFromBar s = a.InteractionQueue.RunningInteraction as BaristaBar.BuySnackFromBar;
                    if (s == null || !s.IsMaster || !s.StandardEntryCalled) return false;
                    a.AddExitReason(ExitReason.CancelExternal);  // what a click on the queue's picture does
                    sFcofServed = true;
                    return true;
                });
            }
            FcofLedger(a, sFcofPrice);
            if (!a.InteractionQueue.Add(order)) throw new McpException("setup: the order was not taken");
        }

        delegate bool FcofStep();

        // Looks every tick until the step says it is done (at most twelve sim-hours).
        static void FcofWatch(FcofStep step)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                DateAndTime from = Sims3.Gameplay.Utilities.SimClock.CurrentTime();
                while (!sFcofStop && sFcofSet && Sims3.Gameplay.Utilities.SimClock.ElapsedTime(TimeUnit.Hours, from) < 12f && !step()) Simulator.Sleep(0u);
            }));
        }

        // Notes every change of the family's funds by itself, tick by tick, until read: other money that moves meanwhile doesn't blur the price.
        static void FcofLedger(Sim a, int price)
        {
            sFcofPaid = 0; sFcofBack = 0; sFcofOther = 0;
            int last = a.FamilyFunds;
            FcofWatch(delegate
            {
                int now = a.FamilyFunds, d = now - last;
                last = now;
                if (d == -price) sFcofPaid += price;
                else if (d == price) sFcofBack += price;
                else sFcofOther += d;
                return false;
            });
        }

        static void FcofRead(int part)
        {
            if (!sFcofServed) throw new McpException("setup: the order was not served yet (barista busy, no way to the bar, or too short a wait)");
            if (part == 3)
            {
                sFcofBug = sFcofCup.Contents == null;
                sFcofWhat = "a townie makes coffee before any row was named: cup without a recipe " + sFcofBug + ", sips left " + sFcofCup.FoodUnits + ", cup gone " + sFcofCup.HasBeenDestroyed;
                return;
            }
            sFcofStop = true;
            int gone = sFcofPaid - sFcofBack;  // paid and given back within one tick: neither is seen
            if (gone != 0 && gone != sFcofPrice) throw new McpException("control: price " + sFcofPrice + ", but paid " + sFcofPaid + " and back " + sFcofBack);
            sFcofBug = part == 0 ? gone == 0 : gone != 0;
            GameObject held = sFcofSim.GetObjectInRightHand();
            sFcofWhat = part == 0 ? "a drink shown for " + sFcofPrice + ", ordered at the bar: money gone " + gone
                : "a snack for " + sFcofPrice + " cancelled while it is served: money gone " + gone + ", still in the hand " + (held is IRemovableFromFridgeAsInitialRecipeStep);
            sFcofWhat += ", other money meanwhile " + sFcofOther;
        }

        static void FcofUndo()
        {
            sFcofStop = true;
            foreach (KeyValuePair<object, object> kv in sFcofSeasons) sFcofSeason.SetValue(kv.Key, kv.Value);
            sFcofSeasons.Clear();
            if (sFcofStand != null && sFcofSim != null) sFcofSim.Motives.SetValue(CommodityKind.Hunger, sFcofHunger);
            if (sFcofBar != null && sFcofSim != null)
            {
                sFcofSim.InteractionQueue.CancelAllInteractions();
                if (sFcofSim.LotHome != null) GlobalFunctions.PlaceAtGoodLocation(sFcofSim, new World.FindGoodLocationParams(sFcofSim.LotHome.EntryPoint()), false);
                sFcofSim.ModifyFunds(sFcofPaid - sFcofBack - sFcofLent);
            }
            if (sFcofDrink != null && sFcofPlain != null && sFcofDrink.GetValue(sFcofPlain) == null) sFcofDrink.SetValue(sFcofPlain, sFcofOldDrink);
            if (sFcofRole != null) sFcofRole.RemoveSimFromRole();
            sFcofRole = null;
            if (sFcofMaker != null && sFcofMaker.IsValidDescription)
            {
                if (sFcofMaker.CreatedSim != null) sFcofMaker.CreatedSim.Destroy();
                if (sFcofMaker.Household != null) sFcofMaker.Household.Remove(sFcofMaker);
                sFcofMaker.Dispose(true, false, false);
            }
            if (sFcofCup != null && !sFcofCup.HasBeenDestroyed) sFcofCup.Destroy();
            for (int i = sFcofMade.Count - 1; i >= 0; i--) if (!sFcofMade[i].HasBeenDestroyed) sFcofMade[i].Destroy();
            sFcofMade.Clear();
            sFcofMaker = null; sFcofMachine = null; sFcofPlain = null; sFcofOldDrink = null; sFcofDrink = null; sFcofCup = null; sFcofStand = null; sFcofBar = null; sFcofSim = null;
            sFcofPaid = 0; sFcofBack = 0; sFcofOther = 0; sFcofLent = 0; sFcofWhat = null; sFcofBug = false; sFcofSet = false; sFcofBase = null;
        }
    }
}
