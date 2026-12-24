using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Quality = Sims3.Gameplay.Objects.Quality;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12342, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceFoodStore()
        {
            Dispatcher.Register("plasmadishtrip_force", FskfDish);
            Dispatcher.Register("storegrillinuse_force", FskfInUse);
            Dispatcher.Register("storeplatterleak_force", FskfPlatter);
            Dispatcher.Register("dryerreset_force", FskfDryer);
        }

        const BindingFlags kFskfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FskfCond();
        delegate bool FskfWant(Sim s);
        delegate void FskfBack();

        static IEnumerator<string> sFskfRun;
        static string sFskfSwitch, sFskfState, sFskfError, sFskfWhat;
        static bool sFskfDone, sFskfBug, sFskfGood;
        static int[] sFskfBase;
        static int sFskfWould, sFskfFixed;
        static readonly List<FskfBack> sFskfBack = new List<FskfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sFskfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object FskfDish(Args a)
        {
            RequireLive();
            return FskfOp(a, "plasmadishtrip");
        }

        static object FskfInUse(Args a)
        {
            RequireLive();
            return FskfOp(a, "storegrillinuse");
        }

        static object FskfPlatter(Args a)
        {
            RequireLive();
            return FskfOp(a, "storeplatterleak");
        }

        static object FskfDryer(Args a)
        {
            RequireLive();
            return FskfOp(a, "dryerreset");
        }

        static object FskfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = FskfUndo(); return r; }
            if (op == "start")
            {
                FskfUndo();
                sFskfSwitch = sw;
                sFskfRun = FskfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sFskfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sFskfRun != null)
                {
                    try
                    {
                        if (sFskfRun.MoveNext()) sFskfState = sFskfRun.Current;
                        else { sFskfRun = null; sFskfDone = true; sFskfState = "done"; }
                    }
                    catch (Exception e) { sFskfRun = null; sFskfError = sFskfState + ": " + e.Message; }
                }
                r["done"] = sFskfDone; r["state"] = sFskfState;
                if (sFskfError != null) r["error"] = sFskfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sFskfDone) throw new McpException(sw + "_force: the run is not finished: " + (sFskfError ?? sFskfState));
            string verdict = sFskfBug && !sFskfGood && sFskfWould > 0 && sFskfFixed == 0 ? "BROKEN" : sFskfGood && !sFskfBug && sFskfFixed > 0 && sFskfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFskfWhat + "; controls ok; would " + sFskfWould + ", fixed " + sFskfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> FskfRunOf(string sw)
        {
            switch (sw)
            {
                case "plasmadishtrip": return FskfDishRun();
                case "storegrillinuse": return FskfInUseRun();
                case "storeplatterleak": return FskfPlatterRun();
                default: return FskfDryerRun();
            }
        }

        static int FskfUndo()
        {
            int n = sFskfBack.Count;
            sFskfRun = null; sFskfSwitch = null; sFskfState = null; sFskfError = null; sFskfWhat = null; sFskfBase = null;
            sFskfDone = sFskfBug = sFskfGood = false; sFskfWould = sFskfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sFskfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("food store undo: " + e.Message); }
            sFskfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] FskfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117722) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void FskfMark() { sFskfBase = (int[])FskfCounters().Clone(); }

        static int FskfMoved(int which)
        {
            string sw = sFskfSwitch;
            int slot = (sw == "plasmadishtrip" ? 117711 : sw == "storegrillinuse" ? 117714 : sw == "storeplatterleak" ? 117717 : 117720) + which;
            return FskfCounters()[slot] - sFskfBase[slot];
        }

        // The end of a part of the case under test: its counters are added up, and no errors.
        static void FskfTake()
        {
            sFskfWould += FskfMoved(0); sFskfFixed += FskfMoved(1);
            if (FskfMoved(2) != 0) throw new McpException("errors counted: " + FskfMoved(2));
        }

        static void FskfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (FskfMoved(0) != 0 || FskfMoved(1) != 0 || FskfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> FskfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object FskfGet(object o, Type t, string f) { return t.GetField(f, kFskfAll).GetValue(o); }

        static IEnumerable<string> FskfUntil(string what, float minutes, FskfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance FskfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim FskfPick(FskfWant want)
        {
            if (sFskfPicked.Count == 0) sFskfBack.Add(delegate { sFskfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sFskfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sFskfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sFskfBack.Add(delegate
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
        static void FskfStand(Sim s, GameObject by, float dist)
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

        static void FskfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static void FskfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sFskfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        static bool FskfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Puts a new thing out of doors on this lot, trying places all around its fridge; undo takes it away.
        static GameObject FskfPut(IGameObject made, Lot lot)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack missing?)");
            sFskfBack.Add(delegate { FskfDestroy(o); });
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

        static bool FskfKitchen(Sim s) { return !s.LotHome.IsApartmentLot && s.LotHome.GetObjects<Fridge>().Length > 0; }

        // The grill and the oven are Store content, no pack holds them: EA's class on the body of the base game's xylophone (its key in the pack).
        static GameObject FskfBody(Type t, Lot lot)
        {
            GameObject o = FskfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), t.FullName, null), lot);
            if (!t.IsInstanceOfType(o)) throw new McpException("setup: the game makes no object with the class " + t.Name);
            return o;
        }

        static string FskfFix(string what)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return (string)t.GetMethod("FoodStoreCheck", kFskfAll).Invoke(null, new object[] { what });
            }
            throw new McpException("ts3fixes not loaded");
        }

        // ---- plasmadishtrip: a dish written and read with the streams of EA's household export

        static ServingContainer FskfDish(Recipe r)
        {
            ServingContainer p = r.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainer;
            if (p == null) throw new McpException("setup: no platter of " + r.Key);
            sFskfBack.Add(delegate { FskfDestroy(p); });
            return p;
        }

        static bool FskfTrip(Recipe r, out bool before)
        {
            CookingProcess from = FskfDish(r).CookingProcess, to = FskfDish(r).CookingProcess;
            before = from.IsVampireFood;
            to.IsVampireFood = false;
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            MemoryStream m = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            PropertyStreamReader rd = new PropertyStreamReader();
            if (!w.Open(new BinaryWriter(m)) || !from.ExportContent(keys, ids, w) || !w.Close()) throw new McpException("setup: EA's export of the dish failed");
            if (!rd.Open(new BinaryReader(new MemoryStream(m.ToArray()))) || !to.ImportContent(keys, ids, rd)) throw new McpException("setup: EA's import of the dish failed");
            if (to.Recipe != r) throw new McpException("setup: the dish came back with another recipe");
            return to.IsVampireFood;
        }

        static IEnumerable<string> FskfDishRun()
        {
            Recipe plasma, other = null;
            if (!Recipe.NameToRecipeHash.TryGetValue("BloodFruitChowder", out plasma)) throw new McpException("setup: no plasma fruit chowder (Late Night missing?)");
            foreach (Recipe r in Recipe.Recipes) if (other == null && r.CanMakeGroupServing && r.CookingSkillLevelRequired == 0 && r.Ingredient1 != null && r.Ingredient1.Key != "VampireFruit") other = r;
            if (other == null) throw new McpException("setup: no other recipe");
            yield return "another dish";
            bool before;
            FskfMark();
            bool after = FskfTrip(other, out before);
            FskfControl(other.Key + " is marked for vampires: before " + before + ", after " + after, !before && !after);
            FskfMark();
            after = FskfTrip(plasma, out before);
            if (!before) throw new McpException("setup: EA's new chowder has no mark");
            FskfTake();
            sFskfBug = !after;
            sFskfGood = after;
            sFskfWhat = "the chowder feeds vampires: before " + before + ", after the way out and in " + after;
        }

        // ---- storegrillinuse, storeplatterleak

        static Type FskfOrderType(GameObject o) { return o is TeppanyakiGrill ? typeof(TeppanyakiGrill).GetNestedType("TGCook", kFskfAll) : typeof(WoodFireOven).GetNestedType("WOBake", kFskfAll); }

        static InteractionInstance FskfCook(GameObject o, Sim s, Recipe r)
        {
            Type def = FskfOrderType(o).GetNestedType("Definition", kFskfAll);
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, new object[] { r.GenericName, r, new string[0], o, Recipe.MealDestination.SurfaceAndCallToMeal, Recipe.MealQuantity.Group, Recipe.MealRepetition.MakeOne, false, 0 });
            return d.CreateInstance(o, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static bool FskfMay(GameObject o, Sim s, Recipe r) { return FskfCook(o, s, r).Test(); }

        // A recipe of the base game that EA's own test lets both Sims cook here now; its name goes into EA's public list for this appliance.
        static Recipe FskfRecipe(GameObject o, Sim a, Sim b)
        {
            foreach (Recipe r in Recipe.Recipes)
            {
                if (r.CookingSkillLevelRequired != 0 || !r.CanMakeGroupServing || r.SpecificNameKey == null) continue;
                string name = r.SpecificNameKey.Substring(r.SpecificNameKey.IndexOf(":") + 1);
                FskfHolder undo = new FskfHolder();
                if (o is TeppanyakiGrill)
                {
                    TeppanyakiGrill.TGFoodInfo t = new TeppanyakiGrill.TGFoodInfo((TeppanyakiGrill.TGFoodType)0, name, "Default");
                    TeppanyakiGrill.TGFoodInfos.Add(t);
                    undo.Do = delegate { TeppanyakiGrill.TGFoodInfos.Remove(t); };
                }
                else
                {
                    WoodFireOven.WOFoodInfo t = new WoodFireOven.WOFoodInfo((WoodFireOven.WOBaseFoodType)0, (WoodFireOven.WOFoodType)0, name, "Default", 0);
                    WoodFireOven.WOFoodInfos.Add(t);
                    undo.Do = delegate { WoodFireOven.WOFoodInfos.Remove(t); };
                }
                if (FskfMay(o, a, r) && FskfMay(o, b, r)) { sFskfBack.Add(undo.Do); return r; }
                undo.Do();
            }
            throw new McpException("setup: EA's test allows no recipe of the base game here");
        }

        class FskfHolder { public FskfBack Do; }

        static int sFskfWatch;       // the number of the watch that may still act; undo and the next watch end the older ones
        static string sFskfWatched;  // null: still watching; "done", or what went wrong

        // Queues the order and acts in the tick in which it runs. EA's order is then told that it has no dish, so that it ends by itself after the
        // way to the fridge, before the Store's animation, which this machine does not have.
        static IEnumerable<string> FskfDuring(string what, GameObject o, Sim cook, InteractionInstance order, FskfBack act)
        {
            int me = ++sFskfWatch;
            sFskfWatched = null;
            FieldInfo info = order.InteractionDefinition.GetType().GetField("mWOFoodInfo", kFskfAll);
            if (!cook.InteractionQueue.Add(order)) throw new McpException("setup: the queue refused EA's cook order");
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try
                {
                    DateAndTime from = SimClock.CurrentTime();
                    while (me == sFskfWatch && sFskfWatched == null)
                    {
                        if (cook.CurrentInteraction == order && o.ActorsUsingMe.Contains(cook)) { info.SetValue(order.InteractionDefinition, null); act(); sFskfWatched = "done"; return; }
                        if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > 60f) { sFskfWatched = "setup: the cook order never ran"; return; }
                        Simulator.Sleep(0u);
                    }
                }
                catch (Exception e) { sFskfWatched = e.Message; }
            }));
            foreach (string w in FskfUntil(what, 70f, delegate { return sFskfWatched != null; })) yield return w;
            if (sFskfWatched != "done") throw new McpException(sFskfWatched);
            foreach (string w in FskfUntil(what + ", the order ends", 120f, delegate { return !FskfQueued(cook, order) && !o.ActorsUsingMe.Contains(cook); })) yield return w;
        }

        // The Store's tray and animations are missing here. So for this one call, in which no time passes, it stands at the head of the
        // Sim's queue as a running order does.
        static void FskfAsCook(Sim s, GameObject o, InteractionInstance order, FskfBack act)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)FskfGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
            FieldInfo active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFskfAll);
            object was = active.GetValue(s.InteractionQueue);
            list.Insert(0, order);
            o.ActorsUsingMe.Add(s);
            active.SetValue(s.InteractionQueue, true);
            try { act(); }
            finally { list.Remove(order); o.ActorsUsingMe.Remove(s); active.SetValue(s.InteractionQueue, was); }
        }

        static bool FskfMayClean(GameObject grill, Sim s)
        {
            Type t = typeof(TeppanyakiGrill).GetNestedType("CleanUpGrill", kFskfAll);
            return ((InteractionDefinition)FskfGet(null, t, "Singleton")).CreateInstance(grill, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
        }

        // SIMULATED: nobody cooks for real. The cook's order stands at the head of his queue only while EA's own tests are asked, so no time passes.
        static IEnumerable<string> FskfInUseRun()
        {
            // A Neat Sim does not cook at a dirty grill (EA's common test), and the grill has to be dirty for the question about the cleaning.
            Sim a = FskfPick(delegate (Sim s) { return FskfKitchen(s) && !s.Autonomy.IsNeat; }), b = FskfPick(delegate (Sim s) { return !s.Autonomy.IsNeat; });
            FskfFunds(a, 5000); FskfFunds(b, 5000);
            GameObject oven = FskfBody(typeof(WoodFireOven), a.LotHome), grill = FskfBody(typeof(TeppanyakiGrill), a.LotHome);
            FskfStand(a, oven, 4f); FskfStand(b, oven, 6f);
            yield return "the Sims stand at the oven";
            Recipe ro = FskfRecipe(oven, a, b), rg = FskfRecipe(grill, a, b);
            grill.Cleanable.ForceDirty();
            FskfMark();
            if (!FskfMayClean(grill, a) || !FskfMayClean(grill, b)) throw new McpException("setup: nobody cooks, but the grill can't be cleaned");
            if (!FskfMay(grill, a, rg) || !FskfMay(grill, b, rg)) throw new McpException("setup: nobody cooks, but EA's test allows no cooking at the dirty grill");
            FskfControl("nobody cooks, but the grill or the oven is in use", !grill.InUse && !oven.InUse);

            bool cookOven = false, cookGrill = false, clean = false, useOven = false, useGrill = false;
            FskfAsCook(a, oven, FskfCook(oven, a, ro), delegate
            {
                FskfMark();
                FskfControl("the cook himself can't line up his next meal at the oven", FskfMay(oven, a, ro));
                cookOven = FskfMay(oven, b, ro); useOven = oven.InUse;
                FskfTake();
            });
            FskfMark();
            FskfControl("after the cook's end the oven stays locked", FskfMay(oven, b, ro) && !oven.InUse);

            FskfAsCook(a, grill, FskfCook(grill, a, rg), delegate
            {
                FskfMark();
                FskfControl("the cook himself can't line up the cleaning", FskfMayClean(grill, a));
                FskfControl("the cook himself can't line up his next meal at the grill", FskfMay(grill, a, rg));
                cookGrill = FskfMay(grill, b, rg); clean = FskfMayClean(grill, b); useGrill = grill.InUse;
                FskfTake();
            });
            FskfMark();
            FskfControl("after the cook's end the grill is in use", !grill.InUse);
            FskfControl("after the cook's end the other Sim can't clean the grill", FskfMayClean(grill, b));
            FskfControl("after the cook's end the other Sim can't cook at the grill", FskfMay(grill, b, rg));
            sFskfBug = cookOven && cookGrill && clean && !useOven && !useGrill;
            sFskfGood = !cookOven && !cookGrill && !clean && useOven && useGrill;
            sFskfWhat = "SIMULATED: while one Sim cooks another may: cook at the oven " + cookOven + ", cook at the grill " + cookGrill + ", clean the grill " + clean + "; in use: oven " + useOven + ", grill " + useGrill;
        }

        // The two lines of EA that put the platters into the grill or oven, done by hand: they stand behind the Store's animation.
        static void FskfFood(GameObject o, ServingContainer picture, ServingContainer served)
        {
            if (picture.GetContainedFood() == null) throw new McpException("setup: the platter has no food picture");
            Type t = o is TeppanyakiGrill ? typeof(TeppanyakiGrill) : typeof(WoodFireOven);
            t.GetField("mCookedFood", kFskfAll).SetValue(o, picture.GetContainedFood());
            t.GetField("mFoodContainer", kFskfAll).SetValue(o, served);
        }

        static IEnumerable<string> FskfPlatterRun()
        {
            Sim a = FskfPick(FskfKitchen), b = FskfPick(null);
            FskfFunds(a, 5000); FskfFunds(b, 5000);
            sFskfBack.Add(delegate { sFskfWatch++; });
            GameObject oven = FskfBody(typeof(WoodFireOven), a.LotHome), grill = FskfBody(typeof(TeppanyakiGrill), a.LotHome);
            FskfStand(a, oven, 4f); FskfStand(b, oven, 6f);
            yield return "the cook stands at the oven";
            Recipe r = FskfRecipe(oven, a, b);
            ServingContainer served = FskfDish(r), p1 = FskfDish(r), p2 = FskfDish(r);
            FskfPut(served, a.LotHome);
            yield return "the platters are there";

            // control: the platter EA keeps in the grill is one that stands in the world
            FskfFood(grill, served, null);
            FskfMark();
            FskfCook(grill, a, r).Cleanup();
            FskfControl("a platter that stands in the world was taken away", !served.HasBeenDestroyed);

            FskfMark();
            foreach (string w in FskfDuring("a meal at the oven", oven, a, FskfCook(oven, a, r), delegate { FskfFood(oven, p1, served); })) yield return w;
            foreach (string w in FskfRest("after the meal", 2)) yield return w;
            FskfFood(grill, p2, served);
            FskfCook(grill, a, r).Cleanup();
            FskfTake();
            foreach (string w in FskfRest("the platters go", 2)) yield return w;
            if (served.HasBeenDestroyed) throw new McpException("control failed: the served platter was taken away");
            sFskfBug = !p1.HasBeenDestroyed && !p2.HasBeenDestroyed;
            sFskfGood = p1.HasBeenDestroyed && p2.HasBeenDestroyed;
            sFskfWhat = "the unseen platter is left: oven " + !p1.HasBeenDestroyed + ", grill " + !p2.HasBeenDestroyed + "; the served one is still there";
        }

        // ---- dryerreset

        // EA's start of a drying (Dryer.DryClothing) without the Sim and the clothes.
        static void FskfDry(Dryer d)
        {
            StateMachineClient smc = StateMachineClient.Acquire(d, "dryer");
            typeof(Dryer).GetField("mDryerStateMachine", kFskfAll).SetValue(d, smc);
            smc.SetActor("dryer", d);
            smc.EnterState("dryer", "Enter");
            smc.RequestState(false, "dryer", "Start Dryer");
            typeof(Dryer).GetMethod("StartDryer", kFskfAll).Invoke(d, null);
            smc.RequestState(false, "dryer", "Loop Operate");
        }

        static void FskfNoAlarm(Dryer d)
        {
            FieldInfo f = typeof(Dryer).GetField("mRunCycleHandler", kFskfAll);
            d.RemoveAlarm((AlarmHandle)f.GetValue(d));
            f.SetValue(d, AlarmHandle.kInvalidHandle);
        }

        static IEnumerable<string> FskfMinutes(string what, float minutes)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (SimClock.ElapsedTime(TimeUnit.Minutes, from) < minutes) yield return what;
        }

        static IEnumerable<string> FskfDryerRun()
        {
            Sim a = FskfPick(FskfKitchen);
            Dryer d = FskfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A014UL, 0x319E4F1Du, 0x18000000u), null, null), a.LotHome) as Dryer;
            if (d == null) throw new McpException("setup: this is not a dryer (Ambitions missing?)");
            FieldInfo state = typeof(Dryer).GetField("mCurDryerState", kFskfAll);
            yield return "the dryer stands";

            FskfMark();
            d.SetObjectToReset();
            foreach (string w in FskfRest("an empty dryer is reset", 3)) yield return w;
            FskfDry(d);
            foreach (string w in FskfRest("it runs", 3)) yield return w;
            if (d.CurDryerState != Dryer.DryerState.Running) throw new McpException("setup: the dryer does not run");
            FskfNoAlarm(d);
            d.DryerFinishedCallback();
            foreach (string w in FskfMinutes("a drying without a reset", 40f)) yield return w;
            FskfControl("a drying without a reset ends as " + d.CurDryerState, d.CurDryerState == Dryer.DryerState.Done);

            // the case: a reset while the end is played
            FskfMark();
            state.SetValue(d, Dryer.DryerState.Empty);
            FskfDry(d);
            foreach (string w in FskfRest("the second drying", 3)) yield return w;
            FskfNoAlarm(d);
            d.DryerFinishedCallback();
            d.SetObjectToReset();
            foreach (string w in FskfMinutes("a reset at the end of the drying", 40f)) yield return w;
            Dryer.DryerState end = d.CurDryerState;

            // an old save: it runs and has no alarm; the look after a load
            state.SetValue(d, Dryer.DryerState.Empty);
            FskfDry(d);
            foreach (string w in FskfRest("the third drying", 2)) yield return w;
            FskfNoAlarm(d);
            FskfFix("heal");
            foreach (string w in FskfMinutes("a stuck dryer after a load", 40f)) yield return w;
            Dryer.DryerState old = d.CurDryerState;
            FskfTake();

            // no part of the verdict: a reset in the middle of the drying, which the code read alone did not settle
            state.SetValue(d, Dryer.DryerState.Empty);
            FskfDry(d);
            d.SetObjectToReset();
            foreach (string w in FskfMinutes("a reset in the middle", d.TuningDryer.DryTime + 40f)) yield return w;
            sFskfBug = end == Dryer.DryerState.Running && old == Dryer.DryerState.Running;
            sFskfGood = end == Dryer.DryerState.Done && old == Dryer.DryerState.Done;
            sFskfWhat = "the dryer: reset at its end " + end + ", stuck in an old save " + old + " (for information: reset in the middle " + d.CurDryerState + ")";
        }
    }
}
