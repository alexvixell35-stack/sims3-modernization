using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.UI;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/10501 (one agent step per switch; ops setup|trigger|do|live|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // sellallkeep saves under a name of its own (SellAllKeep-Repro) and loads that save; the save of the test is not touched.
    public static partial class Handlers
    {
        static void RegisterForceBuildBuyShop()
        {
            Dispatcher.Register("sellallkeep_force", delegate (Args a) { return FbsRun(a, 0); });
            Dispatcher.Register("sellcountonce_force", delegate (Args a) { return FbsRun(a, 1); });
            Dispatcher.Register("sandjigfoot_force", delegate (Args a) { return FbsRun(a, 2); });
            Dispatcher.Register("fundslistenonce_force", delegate (Args a) { return FbsRun(a, 3); });
            Dispatcher.Register("shiftstack_force", delegate (Args a) { return FbsRun(a, 4); });
        }

        static readonly string[] kFbsSwitch = { "sellallkeep", "sellcountonce", "sandjigfoot", "fundslistenonce", "shiftstack" };
        static readonly int[] kFbsWould = { 92030, 92033, 92036, 92039, 92042 };
        const BindingFlags kFbsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbsBase;
        static bool sFbsSet;
        static readonly List<GameObject> sFbsMade = new List<GameObject>();
        static object FbsGet(object o, Type t, string f) { return t.GetField(f, kFbsAll).GetValue(o); }
        static Delegate FbsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbsAll)); }  // bind-ok: EA's concrete methods
        delegate void FbsClickFn(WindowBase sender, UIButtonClickEventArgs args);
        delegate void FbsGridFn(WindowBase sender, UIGridMouseEventArgs args);
        static bool sFbsBug;
        static string sFbsWhat;
        static GameObject sFbsSold;
        static EventListener sFbsListen;
        static int sFbsSales, sFbsFunds, sFbsPhones;
        static bool sFbsSelling, sFbsSellDone, sFbsFoodSold;
        static string sFbsSellError;
        static GameObject sFbsFood;
        static int[] sFbsHad;        // urns, their dead Sims, unsellable things in the family inventory before "Sell All"
        static bool sFbsOpening;     // the task that opens buy mode runs
        static bool sFbsStop;        // op live: that task gives up
        static string sFbsFail;      // what was missing when it gave up
        static readonly List<string> sFbsModes = new List<string>();  // every change of the game mode since the setup
        static int sFbsWatchTick;
        static Household sFbsHouse;  // the household object of that world: a loaded save has another one

        static Inventory FbsFamily()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null) throw new McpException("no family inventory");
            return h.SharedFamilyInventory.Inventory;
        }

        static Ingredient FbsFood()
        {
            foreach (IngredientData d in IngredientData.IngredientDataList) if (!d.IsAbstract) { Ingredient i = Ingredient.Create(d); if (i != null) return i; }
            throw new McpException("no food");
        }

        static ShoppingController FbsShop()
        {
            ShoppingController c = typeof(ShoppingController).GetField("sController", kFbsAll).GetValue(null) as ShoppingController;
            if (c == null) throw new McpException("the shop window is not open");
            return c;
        }

        static ListenerAction FbsSale(Event e)
        {
            if (sFbsSold != null && e.TargetObject == sFbsSold) sFbsSales++;
            return ListenerAction.Keep;
        }

        // The urn of the test in the family inventory, with its dead Sim still valid; else null.
        static Urnstone FbsUrn()
        {
            foreach (Urnstone u in FbsFamily().FindAll<Urnstone>(false)) if (u.DeadSimsDescription != null && u.DeadSimsDescription.LastName == "Repro" && u.DeadSimsDescription.FirstName == "Sellall") return u;
            return null;
        }

        // What must survive "Sell All", counted in the family inventory: urns, dead Sims still valid in them, things EA does not sell.
        static int[] FbsCount()
        {
            int[] n = new int[3];
            foreach (GameObject o in FbsFamily().FindAll<GameObject>(false))
            {
                Urnstone u = o as Urnstone;
                if (u != null) { n[0]++; if (u.DeadSimsDescription != null && u.DeadSimsDescription.IsValidDescription) n[1]++; }
                else if (!o.CanBeSold()) n[2]++;
            }
            return n;
        }

        static int FbsPhones()
        {
            int n = 0;
            foreach (GameObject o in FbsFamily().FindAll<GameObject>(false)) if (o is Sims3.Gameplay.Objects.Electronics.PhoneCell) n++;
            return n;
        }

        static void FbsMode(params string[] ok)
        {
            string now = SubState();
            if (Array.IndexOf(ok, now) < 0) throw new McpException("not available: " + now + " (" + string.Join(" or ", ok) + " only)" + FbsModes());
        }

        static string FbsModes() { lock (sFbsModes) return sFbsModes.Count == 0 ? "" : "; modes: " + string.Join(", ", sFbsModes.ToArray()); }

        // Notes every change of the game mode, with the window on top and the last job of the agent: shows who left buy mode.
        static void FbsWatch()
        {
            if (sFbsWatchTick != 0 && System.Environment.TickCount - sFbsWatchTick < 5000) return;
            sFbsWatchTick = System.Environment.TickCount;
            Simulator.AddObject(new FbsWatchTask());
        }

        class FbsWatchTask : Task  // a class of its own as AutopilotTask: it runs while the repro saves
        {
            public override void Simulate()
            {
                string last = null;
                while (sFbsSet)
                {
                    sFbsWatchTick = System.Environment.TickCount;
                    string now = SubState();
                    if (now != last)
                    {
                        string job = null;
                        lock (sAsyncLog) if (sAsyncLog.Count > 0) job = Convert.ToString(sAsyncLog[sAsyncLog.Count - 1]);
                        string line = System.DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + (now ?? "none") + " (window " + FbsWindow() + ", last agent job " + (job ?? "none") + ")";
                        lock (sFbsModes) { if (sFbsModes.Count >= 12) sFbsModes.RemoveAt(0); sFbsModes.Add(line); }
                        last = now;
                    }
                    Simulator.Sleep(0);
                }
                sFbsWatchTick = 0;
                Simulator.DestroyObject(ObjectId);
            }
        }

        static string FbsWindow()
        {
            WindowBase w = UIManager.GetModalWindow();
            if (w == null) return "none";
            List<string> texts = new List<string>();
            try { CollectTexts(w, texts, 0); } catch (Exception) { }  // a window that is closing; its type is enough
            return texts.Count > 0 ? "'" + texts[0] + "'" : w.GetType().Name;
        }

        // What buy mode still lacks for a sale; null = ready. The catalogue is not asked for: it is empty until a category is chosen.
        static string FbsMissing()
        {
            string now = SubState();
            if (now != "BuyModeState")
            {
                string why = null;
                bool ok = InWorldSubState.IsBuildBuyValid(HomeLot(), ref why, false);
                return "buy mode is not on (" + now + ", allowed on the home lot " + ok + (why != null ? ", " + why : "") + ", window " + FbsWindow() + ", " + BuyBlock() + ")";
            }
            object c = BuyCtl();
            if (c == null || !BuyController.Active) return "buy mode is on, its window is not there";
            return FbsGet(c, typeof(BuyController), "mFamilyInventory") == null ? "the buy window has no family inventory" : null;
        }

        // Opens buy mode in a task of its own and runs then() in the same tick it is ready. Safe to repeat.
        static void FbsOpen(string label, Work then)
        {
            if (sFbsOpening) return;
            FbsMode("LiveModeState", "BuyModeState");
            sFbsOpening = true; sFbsStop = false; sFbsFail = null;
            FbsWatch();
            RunAsync(label, delegate
            {
                try
                {
                    int t0 = System.Environment.TickCount, asked = t0 - 3000;
                    string miss;
                    while ((miss = FbsMissing()) != null)
                    {
                        if (sFbsStop) return;
                        int now = System.Environment.TickCount;
                        if (now - t0 > 90000) { sFbsFail = "after 90 s " + miss; return; }
                        if (SubState() == "LiveModeState" && now - asked >= 3000) { asked = now; GameStates.TransitionToBuyMode(HomeLot(), null); }
                        Simulator.Sleep(0);
                    }
                    if (then != null && !sFbsStop) then();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFbsFail = DescribeError(e); }
                finally { sFbsOpening = false; }
            });
        }

        // EA's own question is on screen, not some other window.
        static bool FbsAsked()
        {
            WindowBase w = sFbsSelling ? UIManager.GetModalWindow() : null;
            if (w == null) return false;
            List<string> texts = new List<string>();
            CollectTexts(w, texts, 0);
            return texts.Contains(Sims3.UI.Responder.Instance.LocalizationModel.LocalizeString("Ui/Caption/Buy/FamilyInventory:SellAllPrompt"));
        }

        static void FbsStartSale()
        {
            object c = BuyCtl();
            Sims3.UI.Function sell = (Sims3.UI.Function)FbsFn(typeof(Sims3.UI.Function), c, typeof(BuyController), "SellAllTask");
            sFbsSelling = true; sFbsSellDone = false; sFbsSellError = null;
            sFbsFunds = Household.ActiveHousehold.FamilyFunds;
            OwnDialogs(true);  // the autopilot would answer the question itself
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(delegate { FbsSellAll(sell); }));
        }

        // EA's own button task, with a real end signal. An error in it leaves its progress window open, so that is closed here.
        static void FbsSellAll(Sims3.UI.Function sell)
        {
            try { sell(); }
            catch (ResetException) { throw; }
            catch (Exception e) { sFbsSellError = DescribeError(e); ProgressDialog.Close(); }
            finally { sFbsSelling = false; sFbsSellDone = true; OwnDialogs(false); }
        }

        // op live: one step on the way back to live mode; repeat it until live is true. A sale that is running is not interrupted.
        static object FbsLive(Dictionary<string, object> r)
        {
            string now = SubState();
            r["state"] = now;
            sFbsStop = true;
            r["live"] = now == "LiveModeState" && !sFbsOpening;
            if (now == "LiveModeState" || !GameStates.IsInWorld()) return r;
            WindowBase modal = UIManager.GetModalWindow();
            ShoppingController shop = modal as ShoppingController;
            if (shop != null)
            {
                RunAsync("close shop", delegate { ((FbsClickFn)FbsFn(typeof(FbsClickFn), shop, typeof(ShoppingController), "OnClose"))(shop, new UIButtonClickEventArgs()); });
                return r;
            }
            if (modal != null)
            {
                Dictionary<string, object> no = Util.Obj();
                no["button"] = "#3";
                try { RespondDialog(new Args(no)); r["dialog"] = "cancelled"; return r; }
                catch (McpException e) { r["dialog"] = e.Message; }
            }
            if (sFbsSelling || sFbsOpening) return r;
            if (World.HandToolGetObjectHeld().IsValid) World.HandToolDetach();
            RunAsync("back to live mode", delegate { GameStates.TransitionToLiveMode(); });
            return r;
        }

        // op do: the steps inside buy, build or shop mode; each checks its own mode. open opens buy mode. sellall opens it too and
        // starts the button's own task in the same tick; asked = its question is on screen (answer it with respond_dialog #2). pick and handsell are the hand tool sale, build / buy switch the mode, funds counts
        // the listeners, shift is Shift + double click on the first row of the sell tab. To be polled, safe to repeat: open, sellall,
        // sold, loaded, pick, handsold, build, buy, shop.
        static object FbsDo(string what, Dictionary<string, object> r)
        {
            switch (what)
            {
                case "open":
                    r["there"] = FbsMissing() == null;
                    if (sFbsFail != null) { r["failed"] = sFbsFail + FbsModes(); return r; }
                    if (!(bool)r["there"]) FbsOpen("buy mode", null);
                    break;
                case "sellall":
                    r["asked"] = FbsAsked();
                    if (sFbsFail != null || sFbsSellError != null) { r["failed"] = (sFbsFail ?? "Sell All failed: " + sFbsSellError) + FbsModes(); return r; }
                    if (sFbsSellDone) { r["failed"] = "Sell All ended without an answer to its question" + FbsModes(); return r; }
                    if (!sFbsSelling) FbsOpen("sell all", FbsStartSale);
                    else if (!(bool)r["asked"]) r["waits_for"] = "the question of Sell All; window " + FbsWindow();
                    break;
                case "sold":
                {
                    if (sFbsSellError != null) { r["failed"] = "Sell All failed: " + sFbsSellError; return r; }
                    FbsMode("BuyModeState");
                    sFbsFoodSold = sFbsSellDone && sFbsFood != null && sFbsFood.HasBeenDestroyed && Household.ActiveHousehold.FamilyFunds > sFbsFunds;
                    int[] n = FbsCount();
                    r["asked"] = FbsAsked();
                    r["finished"] = sFbsSellDone;
                    r["sold"] = sFbsFoodSold;
                    r["urns"] = n[0]; r["dead"] = n[1]; r["unsellable"] = n[2];
                    break;
                }
                case "loaded":
                    r["loaded"] = SubState() == "LiveModeState" && Household.ActiveHousehold != null && Household.ActiveHousehold != sFbsHouse;
                    break;
                case "pick":
                    FbsMode("BuyModeState");
                    if (World.HandToolGetObjectHeld() != sFbsSold.ObjectId && !World.HandToolAttach(sFbsSold.ObjectId, false)) throw new McpException("the hand tool did not take the laptop");
                    r["held"] = World.HandToolGetObjectHeld() == sFbsSold.ObjectId;
                    break;
                case "handsell":
                    FbsMode("BuyModeState");
                    if (World.HandToolGetObjectHeld() != sFbsSold.ObjectId) throw new McpException("the hand tool does not hold the laptop");
                    sFbsFunds = Household.ActiveHousehold.FamilyFunds;
                    UserToolUtils.ToolInputGeneric(UserToolUtils.ToolInputID.DeleteHandToolObject, 0f, 0f, 0, 0);
                    break;
                case "handsold":  // by the money, so a sale that is not reported to the seller shows too
                    FbsMode("BuyModeState");
                    r["reports"] = sFbsSales;
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                        if (a.GetType("Ts3Fixes.Fixes") != null) r["told"] = ((System.Collections.ICollection)a.GetType("Ts3Fixes.Fixes").GetField("sUbbTold", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count;
                    r["sold"] = World.HandToolGetObjectHeld() != sFbsSold.ObjectId && Household.ActiveHousehold.FamilyFunds > sFbsFunds;
                    break;
                case "build":
                    FbsMode("BuyModeState", "BuildModeState");
                    r["there"] = BuildUp();
                    if (SubState() != "BuildModeState") RunAsync("build mode", delegate { GameStates.TransitionToBuildMode(Household.ActiveHousehold.LotHome, null); });
                    break;
                case "buy":
                    FbsMode("BuyModeState", "BuildModeState");
                    r["there"] = BuyUp();
                    if (SubState() != "BuyModeState") RunAsync("buy mode", delegate { GameStates.TransitionToBuyMode(Household.ActiveHousehold.LotHome, null); });
                    break;
                case "shop":
                    r["rows"] = ((TableContainer)FbsGet(FbsShop(), typeof(ShoppingController), "mStoreTable")).NumberRows;
                    r["selling"] = Convert.ToInt32(FbsGet(FbsShop(), typeof(ShoppingController), "mBuyType")) == 2;
                    break;
                case "funds":
                {
                    FbsMode("BuyModeState");
                    Delegate d = FbsGet(Sim.ActiveActor.Household, typeof(Household), "FamilyFundsChanged") as Delegate;
                    object m = Sims3.Gameplay.UI.Responder.Instance.BuildBuyModel;
                    int n = 0;
                    if (d != null) foreach (Delegate one in d.GetInvocationList()) if (one.Target == m) n++;
                    r["listeners"] = n;
                    sFbsBug = n > 1;
                    sFbsWhat = "the catalogue listens to the funds more than once after buy, build, buy " + sFbsBug + ", listeners " + n;
                    break;
                }
                case "shift":
                {
                    Type st = typeof(ShoppingController);
                    ShoppingController shop = FbsShop();
                    TableContainer t = (TableContainer)FbsGet(shop, st, "mStoreTable");
                    t.SelectedItem = 0;  // the first of the two clicks
                    UIGridMouseEventArgs a = new UIGridMouseEventArgs();
                    a.Init(0u, t.InternalGrid, t.InternalGrid, 0, 0, (int)Grid.CursorHitTestResult.CellArea, (float)(int)MouseKeys.kMouseLeft, (float)(int)Modifiers.kModifierMaskShift, 0f, 0f, false, null);
                    ((FbsGridFn)FbsFn(typeof(FbsGridFn), t, typeof(TableContainer), "OnGridDoubleClick"))(t.InternalGrid, a);
                    TableRow row = ((TableContainer)FbsGet(shop, st, "mShoppingCartTable")).GetRow(0);
                    int n = row != null ? ((ShoppingRowController)row.RowController).Quantity : 0;
                    sFbsBug = n == 1;
                    sFbsWhat = "Shift and a double click on a stack of three put one on the list " + sFbsBug + ", on the list " + n;
                    break;
                }
                default: throw new McpException("op do: unknown what");
            }
            return r;
        }

        static object FbsRun(Args a, int part)
        {
            string sw = kFbsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "live") return FbsLive(r);
            if (op == "undo" && (SubState() != "LiveModeState" || sFbsOpening)) { FbsLive(r); r["pending"] = true; return r; }
            // the shop is a mode of its own: its trigger and read run while the window is open
            if (sw == "shiftstack" && (op == "trigger" || op == "read")) FbsShop();
            else if (op != "do") RequireLive();
            if (op == "setup") { FbsUndo(); sFbsSet = true; FbsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbsSet; FbsUndo(); return r; }
            if (!sFbsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 92044) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbsBase = (int[])c.Clone(); FbsTrigger(part, r); return r; }
            if (op == "do") return FbsDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|live|read|undo");
            if (sFbsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbsWould[part];
            int would = c[ws] - sFbsBase[ws], fixd = c[ws + 1] - sFbsBase[ws + 1], err = c[ws + 2] - sFbsBase[ws + 2];
            bool bug;
            string detail = FbsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbsSwitch[part];
            switch (sw)
            {
                case "sellallkeep":
                {
                    Inventory fam = FbsFamily();
                    sFbsPhones = FbsPhones();
                    SimDescription dead = Genetics.MakeSim(CASAgeGenderFlags.Elder, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    dead.FirstName = "Sellall"; dead.LastName = "Repro";
                    dead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    Urnstone urn = Urnstone.CreateGrave(SimDescription.DeathType.OldAge);
                    if (urn == null) throw new McpException("no urn");
                    urn.SetDeadSimDescription(dead);
                    GameObject phone = GlobalFunctions.CreateObjectOutOfWorld("PhoneCell") as GameObject;
                    if (!fam.TryToAdd(urn) || phone == null || !fam.TryToAdd(phone)) throw new McpException("the family inventory refused the urn or the phone");
                    sFbsFood = FbsFood();
                    if (!sFbsFood.CanBeSold() || !fam.TryToAdd(sFbsFood)) throw new McpException("no food to sell in the family inventory");
                    sFbsHad = FbsCount();
                    sFbsHouse = Household.ActiveHousehold;
                    r["urns"] = sFbsHad[0]; r["dead"] = sFbsHad[1]; r["unsellable"] = sFbsHad[2];
                    if (sFbsHad[0] < 1 || sFbsHad[1] < 1 || sFbsHad[2] < 1) throw new McpException("setup incomplete: urns " + sFbsHad[0] + ", dead Sims " + sFbsHad[1] + ", unsellable " + sFbsHad[2]);
                    break;
                }
                case "sellcountonce":
                {
                    sFbsSold = GlobalFunctions.CreateObjectOutOfWorld("ComputerLaptop") as GameObject;
                    if (sFbsSold == null || !GlobalFunctions.PlaceAtGoodLocation(sFbsSold, new World.FindGoodLocationParams(Household.ActiveHousehold.LotHome.EntryPoint()), false)) throw new McpException("no place for the laptop at home");
                    break;
                }
                case "shiftstack":
                {
                    Sim me = Sim.ActiveActor;
                    for (int i = 0; i < 3; i++) { Ingredient f = FbsFood(); sFbsMade.Add(f); }
                    Dictionary<string, List<StoreItem>> goods = null;
                    foreach (ShoppingRabbitHole s in Sims3.Gameplay.Queries.GetObjects<ShoppingRabbitHole>()) if (s.ItemDictionary != null && s.ItemDictionary.Count > 0) { goods = s.ItemDictionary; break; }
                    if (goods == null) throw new McpException("no shop in town");
                    List<GameObject> mine = new List<GameObject>(sFbsMade);
                    Inventory pocket = me.Inventory;
                    OwnDialogs(true);  // the autopilot would close the shop
                    RunAsync("open the shop", delegate { ShoppingRabbitHole.StartShopping(me, goods, 0f, 0f, 0, null, pocket, null, delegate { }, delegate (Sim who)
                    {
                        List<ISellableUIItem> all = new List<ISellableUIItem>();
                        foreach (GameObject g in mine) all.Add(new SellableUIItem(g, "ts3shift", 5));
                        return all;
                    }, true); });
                    break;
                }
            }
        }

        static void FbsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbsSwitch[part];
            switch (sw)
            {
                case "sellallkeep":
                {
                    sFbsWhat = "not sold yet";
                    break;
                }
                case "sellcountonce":
                {
                    sFbsSales = 0;
                    sFbsListen = EventTracker.AddListener(EventTypeId.kSoldObject, new ProcessEventDelegate(FbsSale), Sim.ActiveActor);
                    sFbsWhat = "not sold yet";
                    break;
                }
                case "sandjigfoot":
                {
                    PlayInSandJig j = GlobalFunctions.CreateObjectOutOfWorld("playInSand_jig", ProductVersion.BaseGame) as PlayInSandJig;  // the game's own model: another one has no such footprint
                    if (j == null) throw new McpException("no sand-play spot");
                    sFbsMade.Add(j);
                    if (!GlobalFunctions.PlaceAtGoodLocation(j, new World.FindGoodLocationParams(Household.ActiveHousehold.LotHome.EntryPoint()), false)) throw new McpException("no place for the spot at home");
                    uint shape = ResourceUtils.HashString32("socialArea_ftpShape");
                    j.DisableFootprint("socialArea_ftpShape");  // nobody builds a castle: Sims may walk through
                    bool before = j.IsFootprintEnabled(shape);
                    j.OnEnterBuildBuyMode();  // buy
                    j.OnEnterBuildBuyMode();  // build: the game sends no exit in between
                    j.OnExitBuildBuyMode();
                    sFbsBug = !before && j.IsFootprintEnabled(shape);
                    sFbsWhat = "the spot blocks the way after buy, build and back " + sFbsBug;
                    break;
                }
                case "fundslistenonce":
                {
                    sFbsWhat = "modes not used yet";
                    break;
                }
                case "shiftstack":
                {
                    ShoppingController shop = FbsShop();
                    Type st = typeof(ShoppingController);
                    ((FbsClickFn)FbsFn(typeof(FbsClickFn), shop, st, "OnShopTypeClick"))((WindowBase)FbsGet(shop, st, "mBySellButton"), new UIButtonClickEventArgs());
                    sFbsWhat = "the sell tab is filling";
                    break;
                }
            }
        }

        static string FbsRead(int part, out bool bug)
        {
            if (kFbsSwitch[part] == "sellallkeep")
            {
                if (!sFbsFoodSold) throw new McpException("Sell All did not sell the food");
                if (Household.ActiveHousehold == sFbsHouse) throw new McpException("the save is not loaded yet");
                int[] n = FbsCount();
                sFbsBug = FbsUrn() == null || n[0] < sFbsHad[0] || n[1] < sFbsHad[1] || n[2] < sFbsHad[2];
                sFbsWhat = "after Sell All, save and load something is lost " + sFbsBug + ", urns " + sFbsHad[0] + " to " + n[0] + ", dead Sims " + sFbsHad[1] + " to " + n[1] + ", unsellable things " + sFbsHad[2] + " to " + n[2];
            }
            if (kFbsSwitch[part] == "sellcountonce")
            {
                sFbsBug = sFbsSales > 1;
                sFbsWhat = "one sale was reported to the seller more than once " + sFbsBug + ", reports " + sFbsSales;
            }
            bug = sFbsBug;
            return sFbsWhat;
        }

        static void FbsUndo()
        {
            if (sFbsListen != null) { EventTracker.RemoveListener(sFbsListen); sFbsListen = null; }
            if (Household.ActiveHousehold != null)
            {
                Urnstone urn = FbsUrn();
                if (urn != null) { FbsFamily().RemoveByForce(urn); urn.Destroy(); }
                if (sFbsHad != null)
                {
                    int extra = FbsPhones() - sFbsPhones;
                    foreach (GameObject o in new List<GameObject>(FbsFamily().FindAll<GameObject>(false))) if (extra > 0 && o is Sims3.Gameplay.Objects.Electronics.PhoneCell) { extra--; FbsFamily().RemoveByForce(o); o.Destroy(); }
                }
            }
            if (sFbsSold != null && !sFbsSold.HasBeenDestroyed) sFbsSold.Destroy();
            foreach (GameObject g in sFbsMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFbsMade.Clear();
            OwnDialogs(false);
            sFbsSold = null; sFbsWhat = null; sFbsBug = false; sFbsSales = 0;
            sFbsSet = false; sFbsBase = null;
            sFbsFail = null; lock (sFbsModes) sFbsModes.Clear();
            sFbsSelling = sFbsSellDone = sFbsFoodSold = false; sFbsSellError = null; sFbsHad = null; sFbsHouse = null;
            if (sFbsFood != null && !sFbsFood.HasBeenDestroyed) sFbsFood.Destroy();
            sFbsFood = null;
        }
    }
}
