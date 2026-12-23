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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Quality = Sims3.Gameplay.Objects.Quality;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12346, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceStoreWishes()
        {
            Dispatcher.Register("storecookwish_force", StwfCook);
            Dispatcher.Register("djrequesttip_force", StwfTip);
            Dispatcher.Register("wellangler_force", StwfWell);
        }

        const BindingFlags kStwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool StwfCond();
        delegate bool StwfWant(Sim s);
        delegate void StwfBack();

        static IEnumerator<string> sStwfRun;
        static string sStwfSwitch, sStwfState, sStwfError, sStwfWhat;
        static bool sStwfDone, sStwfBug, sStwfGood;
        static int[] sStwfBase;
        static int sStwfWould, sStwfFixed;
        static readonly List<StwfBack> sStwfBack = new List<StwfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sStwfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object StwfCook(Args a)
        {
            RequireLive();
            return StwfOp(a, "storecookwish");
        }

        static object StwfTip(Args a)
        {
            RequireLive();
            return StwfOp(a, "djrequesttip");
        }

        static object StwfWell(Args a)
        {
            RequireLive();
            return StwfOp(a, "wellangler");
        }

        static object StwfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = StwfUndo(); return r; }
            if (op == "start")
            {
                StwfUndo();
                sStwfSwitch = sw;
                sStwfRun = StwfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sStwfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sStwfRun != null)
                {
                    try
                    {
                        if (sStwfRun.MoveNext()) sStwfState = sStwfRun.Current;
                        else { sStwfRun = null; sStwfDone = true; sStwfState = "done"; }
                    }
                    catch (Exception e) { sStwfRun = null; sStwfError = sStwfState + ": " + e.Message; }
                }
                r["done"] = sStwfDone; r["state"] = sStwfState;
                if (sStwfError != null) r["error"] = sStwfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sStwfDone) throw new McpException(sw + "_force: the run is not finished: " + (sStwfError ?? sStwfState));
            string verdict = sStwfBug && !sStwfGood && sStwfWould > 0 && sStwfFixed == 0 ? "BROKEN" : sStwfGood && !sStwfBug && sStwfFixed > 0 && sStwfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sStwfWhat + "; controls ok; would " + sStwfWould + ", fixed " + sStwfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> StwfRunOf(string sw)
        {
            switch (sw)
            {
                case "storecookwish": return StwfCookRun();
                case "djrequesttip": return StwfTipRun();
                default: return StwfWellRun();
            }
        }

        static int StwfUndo()
        {
            int n = sStwfBack.Count;
            sStwfRun = null; sStwfSwitch = null; sStwfState = null; sStwfError = null; sStwfWhat = null; sStwfBase = null;
            sStwfDone = sStwfBug = sStwfGood = false; sStwfWould = sStwfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sStwfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("store wishes undo: " + e.Message); }
            sStwfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] StwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117869) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void StwfMark() { sStwfBase = (int[])StwfCounters().Clone(); }

        static int StwfMoved(int which)
        {
            string sw = sStwfSwitch;
            int slot = (sw == "storecookwish" ? 117861 : sw == "djrequesttip" ? 117864 : 117867) + which;
            return StwfCounters()[slot] - sStwfBase[slot];
        }

        // The end of a part of the case under test: its counters are added up, and no errors.
        static void StwfTake()
        {
            sStwfWould += StwfMoved(0); sStwfFixed += StwfMoved(1);
            if (StwfMoved(2) != 0) throw new McpException("errors counted: " + StwfMoved(2));
        }

        static void StwfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (StwfMoved(0) != 0 || StwfMoved(1) != 0 || StwfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> StwfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object StwfGet(object o, Type t, string f) { return t.GetField(f, kStwfAll).GetValue(o); }

        static IEnumerable<string> StwfUntil(string what, float minutes, StwfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance StwfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim StwfPick(StwfWant want)
        {
            if (sStwfPicked.Count == 0) sStwfBack.Add(delegate { sStwfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sStwfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sStwfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sStwfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void StwfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void StwfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static void StwfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sStwfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        static bool StwfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Puts a new thing out of doors on this lot, trying places all around its fridge; undo takes it away.
        static GameObject StwfPut(IGameObject made, Lot lot)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack missing?)");
            sStwfBack.Add(delegate { StwfDestroy(o); });
            Vector3 mid = lot.GetObjects<Fridge>()[0].Position;
            for (int i = 0; i < 64; i++)
            {
                double w = Math.PI * i / 8;
                float dist = 6f + 4f * (i / 16);
                Vector3 p = mid + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != lot) continue;
                o.SetPosition(p);
                o.SetForward(fwd);
                if (o.GetRoomId(eRoomDefinition.LightBlocking) != 0) continue;
                o.AddToWorld();
                return o;
            }
            throw new McpException("setup: no free place on the lot");
        }

        static bool StwfKitchen(Sim s) { return !s.LotHome.IsApartmentLot && s.LotHome.GetObjects<Fridge>().Length > 0; }

        // The grill and the oven are Store content, no pack holds them: EA's class on the body of the base game's xylophone (its key in the pack).
        static GameObject StwfBody(Type t, Lot lot)
        {
            GameObject o = StwfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), t.FullName, null), lot);
            if (!t.IsInstanceOfType(o)) throw new McpException("setup: the game makes no object with the class " + t.Name);
            return o;
        }

        static string StwfFix(string what)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return (string)t.GetMethod("FoodStoreCheck", kStwfAll).Invoke(null, new object[] { what });
            }
            throw new McpException("ts3fixes not loaded");
        }

        // ---- a piece of EA's code run by the Sim himself: it may wait (walk, carry)

        class StwfDo : Interaction<Sim, GameObject>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, GameObject, StwfDo>
            {
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "store wishes test"; }
            }

            public StwfBack What;
            public string Error;
            public bool Done;

            protected override bool Run()
            {
                try { What(); }
                catch (ResetException) { Error = "the Sim was reset"; throw; }
                catch (Exception e) { Error = e.GetType().Name + ": " + e.Message; }
                finally { Done = true; }
                return Error == null;
            }
        }

        static IEnumerable<string> StwfAs(string what, Sim s, GameObject at, StwfBack act)
        {
            StwfDo i = (StwfDo)StwfOrder(new StwfDo.Definition(), at, s);
            i.What = act;
            foreach (string w in StwfUntil(what, 120f, delegate { return i.Done; })) yield return w;
            if (i.Error != null) throw new McpException(i.Error);
        }

        // Every event of this kind of this Sim, from now to undo.
        static List<Event> StwfHear(EventTypeId id, Sim s)
        {
            List<Event> heard = new List<Event>();
            EventListener l = EventTracker.AddListener(id, delegate (Event e) { heard.Add(e); return ListenerAction.Keep; }, s);
            sStwfBack.Add(delegate { EventTracker.RemoveListener(l); });
            return heard;
        }

        static void StwfSet(object o, Type t, string f, object v) { t.GetField(f, kStwfAll).SetValue(o, v); }

        // ---- storecookwish: EA's end of a meal at the oven and at the fryer, without the Store's animations

        delegate bool StwfOvenFood(Sim cook, WoodFireOven.WOFoodInfo food);
        delegate void StwfFryerEnd(Sim cook);

        static Recipe StwfMeal()
        {
            foreach (string n in new string[] { "Waffles", "MacAndCheese", "GrilledCheese", "Pancakes", "Spaghetti" })
            {
                Recipe r;
                if (Recipe.NameToRecipeHash.TryGetValue(n, out r) && r != null) return r;
            }
            throw new McpException("setup: none of the base game meals is there");
        }

        // The cook lets go of the dish and drops what EA lined up for it.
        static bool sStwfListLeft;

        static void StwfClear(Sim cook, ServingContainer dish)
        {
            if (dish != null && dish.CookingProcess != null && dish.CookingProcess.ChosenIngredients != null) sStwfListLeft = true;  // read before the dish goes
            if (cook.CarryStateMachine != null) CarrySystem.ExitCarry(cook);
            if (dish != null && !dish.HasBeenDestroyed) { dish.UnParent(); dish.Destroy(); }
        }

        static IEnumerable<string> StwfCookRun()
        {
            Sim a = StwfPick(StwfKitchen);
            Recipe r = StwfMeal();
            WoodFireOven oven = (WoodFireOven)StwfBody(typeof(WoodFireOven), a.LotHome);
            DeepFryerVegas fryer = (DeepFryerVegas)StwfBody(typeof(DeepFryerVegas), a.LotHome);
            StwfStand(a, oven, 3f);
            StwfOvenFood bake = (StwfOvenFood)Delegate.CreateDelegate(typeof(StwfOvenFood), oven, typeof(WoodFireOven).GetMethod("GetRecipeFood", kStwfAll));  // bind-ok
            StwfFryerEnd fried = (StwfFryerEnd)Delegate.CreateDelegate(typeof(StwfFryerEnd), fryer, typeof(DeepFryerVegas).GetMethod("FinishDeepFrying", kStwfAll));  // bind-ok
            WoodFireOven.WOFoodInfo food = new WoodFireOven.WOFoodInfo(WoodFireOven.WOBaseFoodType.WOPizza, WoodFireOven.WOFoodType.WOBreadCountry, r.Key, "Default", 0);
            List<Event> burnt = StwfHear(EventTypeId.kBurntMeal, a);
            List<ServingContainer> dishes = new List<ServingContainer>();
            int listed = 0;
            List<Event> cooked = new List<Event>();
            EventListener l = EventTracker.AddListener(EventTypeId.kCookedMeal, delegate (Event e)
            {
                cooked.Add(e);
                ServingContainer d = e.TargetObject as ServingContainer;
                if (d != null && d.CookingProcess.ChosenIngredients != null) listed++;
                return ListenerAction.Keep;
            }, a);
            sStwfBack.Add(delegate { EventTracker.RemoveListener(l); foreach (ServingContainer d in dishes) StwfDestroy(d); });

            // Control: the way every stove meal ends; it counts today.
            StwfMark();
            foreach (string w in StwfAs("control: a meal as from the stove", a, oven, delegate
            {
                ServingContainer d = (ServingContainer)r.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice, a);
                dishes.Add(d);
                d.PushFollowUpInteractionFinishedPreparation(a, true);
                StwfClear(a, d);
            })) yield return w;
            StwfControl("a stove meal counts once", cooked.Count == 1 && burnt.Count == 0);
            foreach (string w in StwfAs("control: the fryer without a dish", a, fryer, delegate { fryer.mFoodContainer = null; fried(a); })) yield return w;
            StwfControl("no dish, no meal", cooked.Count == 1);
            cooked.Clear(); listed = 0; sStwfListLeft = false;

            StwfMark();
            for (int k = 0; k < 2; k++)
            {
                bool black = k == 1;
                foreach (string w in StwfAs(black ? "a burnt meal from the oven" : "a meal from the oven", a, oven, delegate
                {
                    StwfSet(oven, typeof(WoodFireOven), "mFoodBurned", black);
                    if (!bake(a, food)) throw new McpException("setup: the oven made no food");
                    ServingContainer d = StwfGet(oven, typeof(WoodFireOven), "mFoodContainer") as ServingContainer;
                    dishes.Add(d);
                    StwfClear(a, d);
                })) yield return w;
            }
            foreach (string w in StwfAs("a meal from the fryer", a, fryer, delegate
            {
                ServingContainer d = (ServingContainer)r.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Nice, a);
                dishes.Add(d);
                fryer.mFoodContainer = d;
                fried(a);
                fryer.mFoodContainer = null;
                StwfClear(a, d);
            })) yield return w;
            a.InteractionQueue.CancelAllInteractions();
            StwfTake();
            int right = 0;
            for (int i = 0; i < cooked.Count && i < 3; i++)
            {
                CookedMealEvent e = cooked[i] as CookedMealEvent;
                if (e != null && e.Actor == a && object.ReferenceEquals(e.TargetObject, dishes[i + 1]) && object.ReferenceEquals(e.RecipeUsed, r)) right++;
            }
            sStwfWhat = "2 meals from the oven (1 burnt) and 1 from the fryer: cooked events " + cooked.Count + ", right cook, dish and recipe " + right + ", burnt events " + burnt.Count + ", safe for wishes about ingredients " + listed + ", list left behind " + sStwfListLeft;
            sStwfBug = cooked.Count == 0 && burnt.Count == 0;
            sStwfGood = cooked.Count == 3 && right == 3 && burnt.Count == 1 && listed == 3 && !sStwfListLeft;
        }

        // ---- djrequesttip: EA's own tip after a requested song; the booth is EA's class on the body of a toy

        delegate void StwfWatcherTip();

        static IEnumerable<string> StwfTipRun()
        {
            Sim a = StwfPick(StwfKitchen), dj = StwfPick(null);
            DJTurntable booth = (DJTurntable)StwfBody(typeof(DJTurntable), a.LotHome);
            booth.DJOwnerSim = dj;
            sStwfBack.Add(delegate { booth.DJOwnerSim = null; StwfSet(booth, typeof(DJTurntable), "mTipJar", null); });
            StwfStand(a, booth, 5f);
            StwfFunds(dj, 1000);
            List<Event> tips = StwfHear(EventTypeId.kEarnXTipsWithYourDJBooth, dj);
            InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);

            // Control: a watcher's tip counts today. The booth itself stands for the tip jar.
            DJTurntable.WatchDJForTips watch = (DJTurntable.WatchDJForTips)DJTurntable.WatchDJForTips.Singleton.CreateInstance(booth, a, prio, false, true);
            StwfWatcherTip give = (StwfWatcherTip)Delegate.CreateDelegate(typeof(StwfWatcherTip), watch, typeof(DJTurntable.WatchDJForTips).GetMethod("AttemptToGiveATip", kStwfAll));  // bind-ok
            StwfSet(booth, typeof(DJTurntable), "mTipJar", booth);
            StwfMark();
            foreach (string w in StwfAs("control: a watcher tips", a, booth, delegate { give(); })) yield return w;
            StwfSet(booth, typeof(DJTurntable), "mTipJar", null);
            int paid = dj.FamilyFunds - 1000;
            if (paid <= 0) throw new McpException("setup: the watcher never reached the booth");
            StwfControl("a watcher's tip counts once, with its amount", tips.Count == 1 && ((EarnTipsWithDJBoothEvent)tips[0]).mIncome == paid);
            tips.Clear();

            StwfStand(a, booth, 5f);
            int before = dj.FamilyFunds, own = a.FamilyFunds;
            DJTurntable.WaitForRequest ask = (DJTurntable.WaitForRequest)DJTurntable.WaitForRequest.Singleton.CreateInstance(booth, a, prio, true, true);
            StwfMark();
            foreach (string w in StwfAs("the tip for a requested song", a, booth, delegate { ask.GiveTipWithoutATipJar(a); })) yield return w;
            StwfTake();
            paid = dj.FamilyFunds - before;
            if (paid <= 0) throw new McpException("setup: the Sim never reached the booth");
            int told = tips.Count == 1 ? ((EarnTipsWithDJBoothEvent)tips[0]).mIncome : 0;
            sStwfWhat = "the DJ got " + paid + " for a requested song, tip events " + tips.Count + " over " + told + "; the tipper's money changed by " + (a.FamilyFunds - own);
            sStwfBug = tips.Count == 0;
            sStwfGood = tips.Count == 1 && told == paid;
        }

        // ---- wellangler: EA's fishing loop at the well, called with a time; no fish is drawn, so no animation is needed

        delegate void StwfLook(StateMachineClient smc, InteractionInstance.LoopData ld);

        // The waits after the first look and after a bite, and the extra fun of the order.
        static void StwfFish(GameObject well, Sim s, out float first, out float next, out float fun)
        {
            Type t = typeof(WishingWell).GetNestedType("FishHere", kStwfAll);
            InteractionDefinition def = (InteractionDefinition)t.GetField("Singleton", kStwfAll).GetValue(null);
            InteractionInstance order = def.CreateInstance(well, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            StwfLook look = (StwfLook)Delegate.CreateDelegate(typeof(StwfLook), order, t.GetMethod("LoopFunc", kStwfAll));  // bind-ok
            string[] names = { "kFishDevTimeBetweenFish", "kFishStockedInPondWeights", "kChanceOfPlayingLostFishAnim" };
            object[] was = new object[3];
            for (int i = 0; i < 3; i++) was[i] = StwfGet(null, t, names[i]);
            float[] none = new float[((float[])was[1]).Length];
            none[0] = 1f;
            try  // nothing here waits: EA's numbers are back before anybody else runs
            {
                StwfSet(null, t, names[0], 0f); StwfSet(null, t, names[1], none); StwfSet(null, t, names[2], 0f);
                StwfSet(order, t, "mLoopLengthForNextFish", 40f);
                InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
                ld.mLifeTime = 0f;
                look(null, ld);
                look(null, ld);  // a second look changes nothing
                first = (float)StwfGet(order, t, "mLoopLengthForNextFish");
                ld.mLifeTime = 41f;
                look(null, ld);
                next = (float)StwfGet(order, t, "mLoopLengthForNextFish") - first;
            }
            finally { for (int i = 0; i < 3; i++) StwfSet(null, t, names[i], was[i]); }
            fun = 0f;
            foreach (MotiveDelta d in order.MotiveDeltas) if (d.Motive == CommodityKind.Fun) fun += 1f;
        }

        // A visible trait goes in the open way only (EA's AddHiddenElement refuses it), and one that bars it, or one of a full set, steps aside
        // until the returned undo runs. Null: refused (pack missing), and everything is as before.
        static Sims3.Gameplay.Function StwfTrait(TraitManager m, TraitNames t)
        {
            List<TraitNames> own = new List<TraitNames>();
            Sims3.Gameplay.Function back = delegate
            {
                if (m.HasElement(t)) m.RemoveElement(t);
                foreach (TraitNames o in own) if (!m.HasElement(o) && !m.AddElement(o)) m.AddHiddenElement(o);
            };
            while (!m.AddElement(t))
            {
                Trait other;
                if (!m.IsConflictingTrait(t, out other)) foreach (Trait x in m.List) if (x.IsVisible) other = x;
                if (other == null || own.Count == 3) { back(); return null; }
                own.Add(other.Guid);
                m.RemoveElement(other.Guid);
            }
            return back;
        }

        static IEnumerable<string> StwfWellRun()
        {
            Sim a = StwfPick(delegate (Sim s) { return StwfKitchen(s) && !s.TraitManager.HasElement(TraitNames.Angler); });
            GameObject well = StwfBody(typeof(WishingWell), a.LotHome);
            float first, next, fun, avg = (float)StwfGet(null, typeof(WishingWell).GetNestedType("FishHere", kStwfAll), "kFishAvgTimeBetweenFish");
            float share = (float)StwfGet(null, typeof(FishingData), "kPercentTimeReductionAnglerCatchFish");
            yield return "the well stands";
            StwfMark();
            StwfFish(well, a, out first, out next, out fun);
            StwfControl("a Sim without the trait waits as before", first == 40f && Math.Abs(next - avg) < 0.01f && fun == 0f);
            Sims3.Gameplay.Function lent = StwfTrait(a.TraitManager, TraitNames.Angler);
            if (lent == null) throw new McpException("setup: the trait was refused");
            sStwfBack.Add(delegate { if (!a.HasBeenDestroyed) lent(); });
            StwfMark();
            StwfFish(well, a, out first, out next, out fun);
            StwfTake();
            sStwfWhat = "an Angler at the well: first wait " + first + " of 40, next wait " + next + " of " + avg + " (pond's share " + share + "), extra fun entries " + fun;
            sStwfBug = first == 40f && Math.Abs(next - avg) < 0.01f && fun == 0f;
            sStwfGood = Math.Abs(first - 40f * share) < 0.01f && Math.Abs(next - avg * share) < 0.01f && fun == 1f;
        }
    }
}
