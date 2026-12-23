using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12332, one agent step per switch: ops start, step, read, undo. "start" prepares a run; every "step" carries it on until
    // it has to wait (done = true at the end); "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". The controls run
    // first and no counter may move in them: one that goes wrong ends the run with "error". undo takes back money, roles, traits, objects and
    // places. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForcePriceCheck()
        {
            Dispatcher.Register("venuerentprice_force", PrcfVenue);
            Dispatcher.Register("roundfunds_force", PrcfRound);
            Dispatcher.Register("toyovenfunds_force", PrcfToy);
            Dispatcher.Register("bribeexact_force", PrcfBribe);
            Dispatcher.Register("boardingfunds_force", PrcfBoard);
        }

        const BindingFlags kPrcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool PrcfCond();
        delegate void PrcfBack();

        static IEnumerator<string> sPrcfRun;
        static string sPrcfSwitch, sPrcfState, sPrcfError, sPrcfWhat;
        static bool sPrcfDone, sPrcfBug, sPrcfGood;
        static int[] sPrcfBase;
        static int sPrcfWould, sPrcfFixed;
        static readonly List<PrcfBack> sPrcfBack = new List<PrcfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sPrcfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object PrcfVenue(Args a)
        {
            RequireLive();
            return PrcfOp(a, "venuerentprice");
        }

        static object PrcfRound(Args a)
        {
            RequireLive();
            return PrcfOp(a, "roundfunds");
        }

        static object PrcfToy(Args a)
        {
            RequireLive();
            return PrcfOp(a, "toyovenfunds");
        }

        static object PrcfBribe(Args a)
        {
            RequireLive();
            return PrcfOp(a, "bribeexact");
        }

        static object PrcfBoard(Args a)
        {
            RequireLive();
            return PrcfOp(a, "boardingfunds");
        }

        static object PrcfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = PrcfUndo(); return r; }
            if (op == "start")
            {
                PrcfUndo();
                sPrcfSwitch = sw;
                sPrcfRun = (sw == "venuerentprice" ? PrcfVenues() : sw == "roundfunds" ? PrcfRounds() : sw == "toyovenfunds" ? PrcfBakes() : sw == "bribeexact" ? PrcfBribes() : PrcfCalls()).GetEnumerator();
                op = "step";
            }
            if (sPrcfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sPrcfRun != null)
                {
                    try
                    {
                        if (sPrcfRun.MoveNext()) sPrcfState = sPrcfRun.Current;
                        else { sPrcfRun = null; sPrcfDone = true; sPrcfState = "done"; }
                    }
                    catch (Exception e) { sPrcfRun = null; sPrcfError = sPrcfState + ": " + e.Message; }
                }
                r["done"] = sPrcfDone; r["state"] = sPrcfState;
                if (sPrcfError != null) r["error"] = sPrcfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sPrcfDone) throw new McpException(sw + "_force: the run is not finished: " + (sPrcfError ?? sPrcfState));
            string verdict = sPrcfBug && !sPrcfGood && sPrcfWould > 0 && sPrcfFixed == 0 ? "BROKEN" : sPrcfGood && !sPrcfBug && sPrcfFixed > 0 && sPrcfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sPrcfWhat + "; controls ok; would " + sPrcfWould + ", fixed " + sPrcfFixed + "; verdict: " + verdict;
            return r;
        }

        static int PrcfUndo()
        {
            int n = sPrcfBack.Count;
            sPrcfRun = null; sPrcfSwitch = null; sPrcfState = null; sPrcfError = null; sPrcfWhat = null; sPrcfBase = null;
            sPrcfDone = sPrcfBug = sPrcfGood = false; sPrcfWould = sPrcfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sPrcfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("price check undo: " + e.Message); }
            sPrcfBack.Clear();
            sPrcfPicked.Clear();
            return n;
        }

        // ---- counters: would (two of them), fixed (two), errors
        static int[] PrcfSlots()
        {
            // a switch without a second pair looks at a spare slot
            return sPrcfSwitch == "venuerentprice" ? new int[] { 117304, 117307, 117305, 117308, 117306 } : sPrcfSwitch == "roundfunds" ? new int[] { 117309, 117340, 117310, 117340, 117311 }
                : sPrcfSwitch == "toyovenfunds" ? new int[] { 117313, 117340, 117314, 117340, 117315 } : sPrcfSwitch == "bribeexact" ? new int[] { 117316, 117340, 117317, 117340, 117318 } : new int[] { 117319, 117340, 117320, 117340, 117321 };
        }

        static int[] PrcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117340) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void PrcfMark() { sPrcfBase = (int[])PrcfCounters().Clone(); }

        static int PrcfMoved(int which) { int s = PrcfSlots()[which]; return PrcfCounters()[s] - sPrcfBase[s]; }

        static void PrcfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            for (int i = 0; i < 5; i++) if (PrcfMoved(i) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        static void PrcfTake()
        {
            sPrcfWould += PrcfMoved(0) + PrcfMoved(1);
            sPrcfFixed += PrcfMoved(2) + PrcfMoved(3);
            if (PrcfMoved(4) != 0) throw new McpException("errors counted: " + PrcfMoved(4));
        }

        // ---- waiting, orders, Sims
        static IEnumerable<string> PrcfUntil(string what, float minutes, PrcfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static void PrcfAdd(Sim s, InteractionInstance i) { if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order"); }

        static bool PrcfQueued(Sim s, InteractionInstance i) { return s.InteractionQueue.IsRunning(i, true) || new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        static void PrcfSet(Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kPrcfAll);
            if (fi == null) throw new McpException("no field " + t.Name + "." + f);
            object was = fi.GetValue(null);
            fi.SetValue(null, v);
            sPrcfBack.Add(delegate { fi.SetValue(null, was); });
        }

        static void PrcfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sPrcfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        static void PrcfHold(Sim me)
        {
            Vector3 was = me.Position;
            sPrcfPicked.Add(me);
            me.InteractionQueue.CancelAllInteractions();
            me.Autonomy.IncrementAutonomyDisabled();
            sPrcfBack.Add(delegate
            {
                if (me.HasBeenDestroyed) return;
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.DecrementAutonomyDisabled();
                me.SetPosition(was);
            });
        }

        // An idle resident nobody plays, grown-up or a child, from another family than those picked before. Undo puts him back.
        static Sim PrcfPick(bool child)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || (child ? !s.SimDescription.Child : !s.SimDescription.YoungAdultOrAbove) || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                if (sPrcfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                PrcfHold(s);
                return s;
            }
            throw new McpException("no idle resident of the needed age left");
        }

        // EA's row as the menu tests it
        static bool PrcfRow(InteractionDefinition def, GameObject target, Sim s, out string why)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, target), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult r = def.Test(ref p, ref tip);
            why = tip == null ? "" : tip();
            return r == InteractionTestResult.Pass || r == InteractionTestResult.PassWithoutCustomTest;
        }

        static Sim PrcfMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || !me.IsHuman || !me.SimDescription.YoungAdultOrAbove || me.Household == null) throw new McpException("the selected Sim must be a grown-up human");
            return me;
        }

        // ---- venuerentprice: EA's map dialog, clicked through its own handlers, then EA's renting
        delegate void PrcfPickLot(IMapTagPickerInfo i);
        delegate void PrcfClick(WindowBase w, UIButtonClickEventArgs e);
        delegate void PrcfEnd(uint id);

        static T PrcfPart<T>(MapTagPickerDialog d, string f) where T : class
        {
            FieldInfo fi = typeof(MapTagPickerDialog).GetField(f, kPrcfAll);
            T v = fi == null ? null : fi.GetValue(d) as T;
            if (v == null) throw new McpException("no " + f + " in the map dialog");
            return v;
        }

        static Delegate PrcfBind(Type t, MapTagPickerDialog d, string name)
        {
            return Delegate.CreateDelegate(t, d, typeof(MapTagPickerDialog).GetMethod(name, kPrcfAll));  // bind-ok: closed over the dialog
        }

        static void PrcfClose()
        {
            if (MapTagPickerDialog.Instance != null) ((PrcfEnd)PrcfBind(typeof(PrcfEnd), MapTagPickerDialog.Instance, "EndDialog"))(717313u);
        }

        // What EA takes for the venue, paid from plenty of money and given back
        static int PrcfRent(Lot lot, Sim me, bool exclusive)
        {
            int was = me.FamilyFunds;
            me.Household.SetFamilyFunds(100000);
            if (!RentScheduler.Instance.RentLot(lot, me, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, 7f), new List<SimDescription>(), exclusive)) throw new McpException("the venue is rented already");
            int paid = 100000 - me.FamilyFunds;
            RentScheduler.Instance.FreeLot(lot.LotId);
            me.Household.SetFamilyFunds(was);
            return paid;
        }

        static IEnumerable<string> PrcfVenues()
        {
            Sim me = PrcfMe();
            Lot first = null, second = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || !l.IsCommunityLot || RentScheduler.GetRentalFee(l) <= 0) continue;
                if (first == null) first = l;
                else if (second == null) second = l;
            }
            if (second == null) throw new McpException("no two venues with a fee in this world");
            float factor = RentScheduler.kRentalExclusivityMultiplier;
            int fee = RentScheduler.GetRentalFee(second), dear = (int)(fee * factor);
            if (dear <= fee) throw new McpException("no surcharge for exclusive in this game");
            PrcfFunds(me, fee + 1);  // our own number: enough for the plain fee, not for the exclusive one
            IMapTagPickerInfo a = new MapTagPickerLotInfo(first, MapTagType.Venue, true), b = new MapTagPickerLotInfo(second, MapTagType.Venue, true), c = null;
            List<IMapTagPickerInfo> list = new List<IMapTagPickerInfo>();
            list.Add(a); list.Add(b);
            if (me.LotHome != null && RentScheduler.GetRentalFee(me.LotHome) == 0) { c = new MapTagPickerLotInfo(me.LotHome, MapTagType.PrivateLot, true); list.Add(c); }
            sPrcfBack.Add(PrcfClose);
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                bool x;
                MapTagPickerDialog.Show(list, "docs/12332", "docs/12332", null, true, factor, true, out x);
            }));
            for (int i = 0; MapTagPickerDialog.Instance == null; i++)
            {
                if (i > 60) throw new McpException("EA's map did not open");
                yield return "EA's map opens";
            }
            yield return "EA's map is open";
            MapTagPickerDialog d = MapTagPickerDialog.Instance;
            PrcfPickLot pick = (PrcfPickLot)PrcfBind(typeof(PrcfPickLot), d, "OnMapTagSelect");
            Button box = PrcfPart<Button>(d, "mExclusiveAccessButton"), ok = PrcfPart<Button>(d, "mConfirmButton");
            Text price = PrcfPart<Text>(d, "mPriceText");
            PrcfMark();
            pick(a);
            pick(b);
            int plain = PrcfRent(second, me, false);
            PrcfControl("without the tick: price " + price.Caption + ", confirm " + ok.Enabled + ", taken " + plain, price.Caption.EndsWith(UIUtils.FormatMoney(plain)) && ok.Enabled);
            pick(a);
            box.Selected = true;
            ((PrcfClick)PrcfBind(typeof(PrcfClick), d, "OnExclusiveAccessClick"))(null, null);
            PrcfMark();
            pick(b);
            string shown = price.Caption;
            bool can = ok.Enabled, free = true;
            int paid = PrcfRent(second, me, true);
            if (c != null)
            {
                ok.Enabled = false;  // as a venue too dear leaves it
                pick(c);
                free = ok.Enabled;
            }
            PrcfTake();
            PrcfClose();
            bool same = shown.EndsWith(UIUtils.FormatMoney(paid));
            sPrcfBug = !same && can && paid == dear && (c == null || !free);
            sPrcfGood = same && !can && paid == dear && free;
            sPrcfWhat = "exclusive ticked, then another venue: shown '" + shown + "', confirm offered with " + (fee + 1) + " " + can + ", taken " + paid + "; then a free lot: " + (c == null ? "none here" : "confirm offered " + free);
        }

        // ---- roundfunds: a resident is made keeper of a community lot; only EA's row is asked, nothing is served
        static void PrcfGo(Sim s, Lot lot)
        {
            Vector3 at = lot.GetCenterPosition(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref fwd) || LotManager.GetLotAtPoint(at) != lot) throw new McpException("no free place on the lot");
            s.SetPosition(at);
        }

        static IEnumerable<string> PrcfRounds()
        {
            Sim me = PrcfMe();
            PrcfHold(me);
            Sim keeper = PrcfPick(false), guest = PrcfPick(false);
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && l.IsCommunityLot && l.IsOpenVenue() && (lot == null || l.GetSimsCount() < lot.GetSimsCount())) lot = l;
            if (lot == null) throw new McpException("no open venue in this world");
            Proprietor role = new Proprietor();
            FieldInfo who = typeof(Role).GetField("mSim", kPrcfAll);
            who.SetValue(role, keeper.SimDescription);
            sPrcfBack.Add(delegate { keeper.SimDescription.AssignedRole = null; });
            keeper.SimDescription.AssignedRole = role;
            PrcfGo(me, lot); PrcfGo(keeper, lot); PrcfGo(guest, lot);
            foreach (string w in PrcfUntil("everybody is on the lot", 60f, delegate { return me.LotCurrent == lot && keeper.LotCurrent == lot && guest.LotCurrent == lot; })) yield return w;
            InteractionDefinition def = (InteractionDefinition)typeof(ShowStage).GetNestedType("BuyARoundInteraction", kPrcfAll).GetField("Singleton", kPrcfAll).GetValue(null);
            // EA's own list of those who get a glass on the buyer's bill, as the running order makes it; its delivery leaves out Sims on stage and visitors
            role.SetDefaultCustomerList(true, me);
            int n = 0, others = 0;
            foreach (Proprietor.CustomerList c in role.Customers)
            {
                if (c.mDrinkBoughtForBy != me) others++;
                else if (!c.mCustomer.SimDescription.ToddlerOrBelow && !Sims3.Gameplay.Passport.Passport.IsPassportSim(c.mCustomer) && (c.mCustomer.OccupationAsPerformanceCareer == null || !c.mCustomer.OccupationAsPerformanceCareer.IsPerformingAShow)) n++;
            }
            role.Customers.Clear();
            if (others != 0 || n < 2) throw new McpException("EA's list has " + n + " guests on the buyer's bill and " + others + " on another");
            int bill = n * ShowStage.kCostPerDrink;
            string why;
            PrcfFunds(me, bill);
            PrcfMark();
            bool ok = PrcfRow(def, keeper, me, out why);
            PrcfControl("the row with exactly the money: " + ok + " " + why, ok);
            me.Household.SetFamilyFunds(bill - 1);
            bool offered = PrcfRow(def, keeper, me, out why);
            PrcfTake();
            bool text = why == Localization.LocalizeString("Gameplay/Actors/Sim/TipServerGenerous:CantPayForTip", me);
            sPrcfBug = offered;
            sPrcfGood = !offered && text;
            sPrcfWhat = "a round for " + n + " Sims costs " + bill + ", with " + (bill - 1) + ": row offered " + offered + ", EA's text " + text;
        }

        // ---- toyovenfunds: a child bakes a plate in EA's own order
        static ToyOven PrcfOven(Lot home)
        {
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in SortedCatalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("oven") < 0) continue;
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                ToyOven oven = o as ToyOven;
                if (oven == null) { if (o != null) o.Destroy(); continue; }
                sPrcfBack.Add(delegate { if (!oven.HasBeenDestroyed) oven.Destroy(); });
                for (int i = 0; i < 5; i++)
                {
                    Vector3 mid = home.GetCenterPosition(), fwd = Vector3.UnitZ;
                    Vector3 at = i == 4 ? mid : home.Corners[i] + (mid - home.Corners[i]) * 0.3f;  // our own number: well inside the lot
                    if (!GlobalFunctions.FindGoodLocationNearby(oven, ref at, ref fwd) || LotManager.GetLotAtPoint(at) != home) continue;
                    oven.SetPosition(at);
                    oven.SetForward(fwd);
                    oven.AddToWorld();
                    if (oven.LotCurrent == home) return oven;
                    oven.RemoveFromWorld();
                }
                throw new McpException("no room for a toy oven on the child's lot");
            }
            throw new McpException("no toy oven in the catalogue");
        }

        static IEnumerable<string> PrcfBake(string name, InteractionDefinition def, ToyOven oven, Sim child)
        {
            InteractionInstance order = def.CreateInstance(oven, child, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            PrcfAdd(child, order);
            foreach (string w in PrcfUntil(name + ": the baking", 300f, delegate { return !PrcfQueued(child, order); })) yield return w;
        }

        static IEnumerable<string> PrcfBakes()
        {
            Sim child = PrcfPick(true);
            Vector3 at = child.LotHome.GetCenterPosition(), fwd = Vector3.UnitZ;
            ToyOven oven = PrcfOven(child.LotHome);
            at = oven.Position;
            if (!GlobalFunctions.FindGoodLocationNearby(child, ref at, ref fwd)) throw new McpException("no free place beside the toy oven");
            child.SetPosition(at);
            foreach (string w in PrcfUntil("the child is there and idle", 60f, delegate { return child.CurrentInteraction == null && child.LotCurrent == oven.LotCurrent; })) yield return w;
            Recipe muffin = null;
            foreach (Recipe r in ToyOven.Bake.GetKnownRecipes(child)) if (muffin == null && ToyOven.Bake.GetGroupServingCost(r) > 0) muffin = r;
            if (muffin == null) throw new McpException("the child knows no recipe with a price");
            int cost = ToyOven.Bake.GetGroupServingCost(muffin);
            // the row as EA's menu makes it: "Bake Plate Of... / <recipe> (<price>)"
            InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(typeof(ToyOven.Bake).GetNestedType("Definition", kPrcfAll), kPrcfAll, null, new object[] { muffin, Recipe.MealQuantity.Group, "docs/12332", new string[] { "docs/12332" } }, null);
            string why;
            PrcfFunds(child, cost);
            PrcfMark();
            bool ok = PrcfRow(def, oven, child, out why);
            foreach (string w in PrcfBake("exactly the money", def, oven, child)) yield return w;
            PrcfControl("a plate with exactly the money: row " + ok + " " + why + ", left " + child.FamilyFunds, ok && child.FamilyFunds == 0);
            child.Household.SetFamilyFunds(cost - 1);
            PrcfMark();
            bool offered = PrcfRow(def, oven, child, out why);
            bool text = why == Localization.LocalizeString("Gameplay/Objects/CookingObjects/Food:NotEnoughMoney");
            if (offered) foreach (string w in PrcfBake("one less than the price", def, oven, child)) yield return w;
            PrcfTake();
            int left = child.FamilyFunds;
            sPrcfBug = offered && left == 0;
            sPrcfGood = !offered && text && left == cost - 1;
            sPrcfWhat = "a plate for " + cost + " with " + (cost - 1) + ": row offered " + offered + ", EA's text " + text + ", left " + left;
        }

        // ---- bribeexact: EA's row, with an opportunity of the game that can be delivered to a neighbour
        static IEnumerable<string> PrcfBribes()
        {
            Sim me = PrcfMe();
            PrcfHold(me);
            Sim other = PrcfPick(false);
            Vector3 at = me.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(other, ref at, ref fwd)) throw new McpException("no free place beside the selected Sim");
            other.SetPosition(at);
            foreach (string w in PrcfUntil("both are idle", 60f, delegate { return me.CurrentInteraction == null && other.CurrentInteraction == null; })) yield return w;
            if (!me.TraitManager.HasElement(TraitNames.PrivateEye))
            {
                me.TraitManager.AddHiddenElement(TraitNames.PrivateEye);
                sPrcfBack.Add(delegate { me.TraitManager.RemoveElement(TraitNames.PrivateEye); });
            }
            Type t = typeof(Opportunity).Assembly.GetType("Sims3.Gameplay.Opportunities.BribeSimForInformation");
            float amount = ((float[])t.GetField("kBribeAmounts", kPrcfAll).GetValue(null))[0];
            string why = "";
            PrcfFunds(me, (int)amount + 1);
            PrcfMark();
            InteractionDefinition def = null;
            foreach (FieldInfo f in typeof(OpportunityManager).GetFields(kPrcfAll))
            {
                if (def != null || !f.IsStatic || f.FieldType != typeof(Dictionary<OpportunityNames, Opportunity>)) continue;
                Dictionary<OpportunityNames, Opportunity> all = f.GetValue(null) as Dictionary<OpportunityNames, Opportunity>;
                if (all == null) continue;
                foreach (Opportunity o in all.Values)
                {
                    if (o == null || o.TargetInteractionIgnoreTarget || o.TargetInteractionLikingToAccept <= -100f || string.IsNullOrEmpty(o.TargetInteractionName)) continue;
                    InteractionDefinition one = (InteractionDefinition)Activator.CreateInstance(t.GetNestedType("Definition", kPrcfAll), new object[] { o.Clone(), false, amount });
                    bool pass;
                    try { pass = PrcfRow(one, other, me, out why); }
                    catch (ResetException) { throw; }
                    catch (Exception) { continue; }  // an opportunity that needs more than a copy has
                    if (pass) { def = one; break; }
                }
            }
            PrcfControl("the bribe with one more than its amount is offered: " + (def != null) + " " + why, def != null);
            me.Household.SetFamilyFunds((int)amount);
            bool offered = PrcfRow(def, other, me, out why);
            FieldInfo sum = def.GetType().GetField("mBribeAmount", kPrcfAll);
            bool kept = (float)sum.GetValue(def) == amount;
            me.Household.SetFamilyFunds((int)amount - 1);
            bool poor = PrcfRow(def, other, me, out why);
            // every size of the menu, usual and frugal: with exactly the whole number that is shown and taken, and with one less
            int sizes = 0, exact = 0, less = 0;
            float frugal = (float)t.GetField("kFrugalBribeAmountMultiplier", kPrcfAll).GetValue(null);
            object op = def.GetType().GetField("Opportunity", kPrcfAll).GetValue(def);
            foreach (float full in (float[])t.GetField("kBribeAmounts", kPrcfAll).GetValue(null))
                foreach (float size in new float[] { full, full * frugal })
                {
                    InteractionDefinition one = (InteractionDefinition)Activator.CreateInstance(def.GetType(), new object[] { op, false, size });
                    sizes++;
                    me.Household.SetFamilyFunds((int)size);
                    if (PrcfRow(one, other, me, out why)) exact++;
                    me.Household.SetFamilyFunds((int)size - 1);
                    if (PrcfRow(one, other, me, out why)) less++;
                }
            PrcfTake();
            sPrcfBug = !offered && !poor && kept && exact == 0 && less == 0;
            sPrcfGood = offered && !poor && kept && exact == sizes && less == 0;
            sPrcfWhat = sizes + " sizes: offered with exactly the money " + exact + ", with one less " + less + "; a bribe of " + (int)amount + ": offered with " + (int)amount + " " + offered + ", with " + ((int)amount - 1) + " " + poor + ", amount unchanged " + kept;
        }

        // ---- boardingfunds: the call itself, picked up and answered; the runner's autopilot is kept off the question
        static int PrcfTexts(string text)
        {
            int n = 0;
            NotificationManager nm = NotificationManager.Instance;
            if (nm == null) throw new McpException("no notifications in this game");
            FieldInfo list = typeof(NotificationManager).GetField("mNotifications", kPrcfAll), format = typeof(StyledNotification).GetField("mFormat", kPrcfAll);
            foreach (List<Notification> l in ((Dictionary<NotificationManager.TNSCategory, List<Notification>>)list.GetValue(nm)).Values)
                foreach (Notification x in l)
                    if (x is StyledNotification && ((StyledNotification.Format)format.GetValue(x)).mText == text) n++;
            return n;
        }

        // Answers the call with button 2 (yes) or 3 (no) of EA's question. Three results: money taken, change of the relationship, EA's texts shown
        static IEnumerable<string> PrcfCall(string name, Sim me, SimDescription student, bool yes, int[] result)
        {
            string text = Localization.LocalizeString(me.IsFemale, "Gameplay/Interactions/InteractionInstance:CantAfford");
            LongTermRelationship ltr = Relationship.Get(me.SimDescription, student, true).LTR;
            int money = me.FamilyFunds, texts = PrcfTexts(text);
            float liking = ltr.Liking;
            bool over = false, clicked = false;
            string fault = null;
            if (UIManager.GetModalWindow() != null) throw new McpException("another dialog is open");
            BoardingSchool.PhoneCallBoardingSchoolNeedMoney call = new BoardingSchool.PhoneCallBoardingSchoolNeedMoney(me, student);
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { if (!call.Pickup() || !call.Answer()) fault = "the call was not answered"; }
                catch (ResetException) { throw; }
                catch (Exception e) { fault = e.Message; }
                over = true;
            }));
            for (int i = 0; !over; i++)
            {
                if (i > 60) throw new McpException(name + ": the call did not end");
                WindowBase modal = UIManager.GetModalWindow();
                if (modal != null && !clicked)
                {
                    clicked = true;
                    Dictionary<string, object> button = Util.Obj();
                    button["button"] = yes ? "#2" : "#3";
                    RespondDialog(new Args(button));
                }
                yield return name;
            }
            if (fault != null) throw new McpException(name + ": " + fault);
            if (!clicked) throw new McpException(name + ": EA's question did not appear, or something else answered it");
            result[0] = money - me.FamilyFunds;
            result[1] = (int)Math.Round(ltr.Liking - liking);
            result[2] = PrcfTexts(text) - texts;
        }

        static IEnumerable<string> PrcfCalls()
        {
            Sim me = PrcfMe();
            PrcfHold(me);
            Sim other = PrcfPick(false);
            SimDescription student = other.SimDescription;
            if (BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList == null || BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Count == 0) throw new McpException("no boarding schools in this game (Generations missing)");
            BoardingSchool.BoardingSchoolData school = null;
            foreach (BoardingSchool.BoardingSchoolData x in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Values) if (school == null) school = x;
            // enrolled on paper only: no car, no alarm
            BoardingSchool.BoardingSchoolInfo was = student.BoardingSchool, paper = new BoardingSchool.BoardingSchoolInfo(student, school.SchoolType);
            paper.CurrentSchoolType = school.SchoolType;
            student.BoardingSchool = paper;
            sPrcfBack.Add(delegate { student.BoardingSchool = was; });
            LongTermRelationship ltr = Relationship.Get(me.SimDescription, student, true).LTR;
            float liking = ltr.Liking;
            sPrcfBack.Add(delegate { ltr.UpdateLiking(liking - ltr.Liking); });
            OwnDialogs(true);
            sPrcfBack.Add(delegate { OwnDialogs(false); });
            int most = Math.Max(school.PhoneCallNeedMoneyMin, school.PhoneCallNeedMoneyMax);
            int[] r = new int[3];
            PrcfFunds(me, most);
            PrcfMark();
            foreach (string w in PrcfCall("yes with the money", me, student, true, r)) yield return w;
            PrcfControl("yes with the money: paid " + r[0] + " of at most " + most + ", relationship " + r[1] + ", texts " + r[2], r[0] > 0 && r[0] <= most && r[1] > 0 && r[2] == 0);
            me.Household.SetFamilyFunds(0);
            foreach (string w in PrcfCall("no without the money", me, student, false, r)) yield return w;
            int loss = r[1];  // EA changes it by the traits of both, so "yes without the money" is held against this "no"
            if (r[0] != 0 || loss >= 0 || r[2] != 0 || PrcfMoved(2) != 0) throw new McpException("control failed: no without the money: paid " + r[0] + ", relationship " + r[1] + ", texts " + r[2] + ", counted " + PrcfMoved(2));
            foreach (string w in PrcfCall("yes without the money", me, student, true, r)) yield return w;
            PrcfTake();
            sPrcfBug = r[0] == 0 && Math.Abs(r[1] - loss) <= 1 && r[2] == 0;
            sPrcfGood = r[0] == 0 && Math.Abs(r[1] - loss) <= 1 && r[2] == 1;
            sPrcfWhat = "yes without the money: paid " + r[0] + ", relationship " + r[1] + ", EA's text shown " + r[2] + " times";
        }
    }
}
