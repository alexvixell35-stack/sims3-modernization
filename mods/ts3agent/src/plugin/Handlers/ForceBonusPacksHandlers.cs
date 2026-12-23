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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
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
    // Forced repros for docs/12353, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceBonusPacks()
        {
            Dispatcher.Register("wellfishing_force", BnpfWell);
            Dispatcher.Register("climbfitnessnut_force", BnpfWall);
            Dispatcher.Register("hagglerpedestal_force", BnpfPrice);
            Dispatcher.Register("laptopwhiz_force", BnpfWhiz);
            Dispatcher.Register("laptopwebstate_force", BnpfWeb);
        }

        const BindingFlags kBnpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool BnpfCond();
        delegate bool BnpfWant(Sim s);
        delegate void BnpfBack();

        static IEnumerator<string> sBnpfRun;
        static string sBnpfSwitch, sBnpfState, sBnpfError, sBnpfWhat;
        static bool sBnpfDone, sBnpfBug, sBnpfGood;
        static int[] sBnpfBase;
        static int sBnpfWould, sBnpfFixed;
        static readonly List<BnpfBack> sBnpfBack = new List<BnpfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sBnpfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object BnpfWell(Args a)
        {
            RequireLive();
            return BnpfOp(a, "wellfishing");
        }

        static object BnpfWall(Args a)
        {
            RequireLive();
            return BnpfOp(a, "climbfitnessnut");
        }

        static object BnpfPrice(Args a)
        {
            RequireLive();
            return BnpfOp(a, "hagglerpedestal");
        }

        static object BnpfWhiz(Args a)
        {
            RequireLive();
            return BnpfOp(a, "laptopwhiz");
        }

        static object BnpfWeb(Args a)
        {
            RequireLive();
            return BnpfOp(a, "laptopwebstate");
        }

        static object BnpfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = BnpfUndo(); return r; }
            if (op == "start")
            {
                BnpfUndo();
                sBnpfSwitch = sw;
                sBnpfRun = BnpfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sBnpfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sBnpfRun != null)
                {
                    try
                    {
                        if (sBnpfRun.MoveNext()) sBnpfState = sBnpfRun.Current;
                        else { sBnpfRun = null; sBnpfDone = true; sBnpfState = "done"; }
                    }
                    catch (Exception e) { sBnpfRun = null; sBnpfError = sBnpfState + ": " + e.Message; }
                }
                r["done"] = sBnpfDone; r["state"] = sBnpfState;
                if (sBnpfError != null) r["error"] = sBnpfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sBnpfDone) throw new McpException(sw + "_force: the run is not finished: " + (sBnpfError ?? sBnpfState));
            string verdict = sBnpfBug && !sBnpfGood && sBnpfWould > 0 && sBnpfFixed == 0 ? "BROKEN" : sBnpfGood && !sBnpfBug && sBnpfFixed > 0 && sBnpfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sBnpfWhat + "; controls ok; would " + sBnpfWould + ", fixed " + sBnpfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> BnpfRunOf(string sw)
        {
            switch (sw)
            {
                case "wellfishing": return BnpfWellRun();
                case "climbfitnessnut": return BnpfWallRun();
                case "hagglerpedestal": return BnpfPriceRun();
                case "laptopwhiz": return BnpfWhizRun();
                default: return BnpfWebRun();
            }
        }

        static int BnpfUndo()
        {
            int n = sBnpfBack.Count;
            sBnpfRun = null; sBnpfSwitch = null; sBnpfState = null; sBnpfError = null; sBnpfWhat = null; sBnpfBase = null;
            sBnpfDone = sBnpfBug = sBnpfGood = false; sBnpfWould = sBnpfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sBnpfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("bonus packs undo: " + e.Message); }
            sBnpfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] BnpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118095) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void BnpfMark() { sBnpfBase = (int[])BnpfCounters().Clone(); }

        static int BnpfMoved(int which)
        {
            string sw = sBnpfSwitch;
            int slot = (sw == "wellfishing" ? 118081 : sw == "climbfitnessnut" ? 118084 : sw == "hagglerpedestal" ? 118087 : sw == "laptopwhiz" ? 118090 : 118093) + which;
            return BnpfCounters()[slot] - sBnpfBase[slot];
        }

        // The end of a part of the case under test: its counters are added up, and no errors.
        static void BnpfTake()
        {
            sBnpfWould += BnpfMoved(0); sBnpfFixed += BnpfMoved(1);
            if (BnpfMoved(2) != 0) throw new McpException("errors counted: " + BnpfMoved(2));
        }

        static void BnpfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (BnpfMoved(0) != 0 || BnpfMoved(1) != 0 || BnpfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static object BnpfGet(object o, Type t, string f) { return BnpfField(t, f).GetValue(o); }

        static IEnumerable<string> BnpfUntil(string what, float minutes, BnpfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance BnpfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim BnpfPick(BnpfWant want)
        {
            if (sBnpfPicked.Count == 0) sBnpfBack.Add(delegate { sBnpfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sBnpfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sBnpfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sBnpfBack.Add(delegate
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

        static void BnpfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static void BnpfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sBnpfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        // Puts a new thing out of doors on this lot, trying places all around its fridge; undo takes it away.
        static GameObject BnpfPut(IGameObject made, Lot lot)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack missing?)");
            sBnpfBack.Add(delegate { BnpfDestroy(o); });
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

        static bool BnpfKitchen(Sim s) { return !s.LotHome.IsApartmentLot && s.LotHome.GetObjects<Fridge>().Length > 0; }

        // The well is Store content, no pack holds it: EA's class on the body of the base game's xylophone (its key in the pack).
        static GameObject BnpfBody(Type t, Lot lot)
        {
            GameObject o = BnpfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), t.FullName, null), lot);
            if (!t.IsInstanceOfType(o)) throw new McpException("setup: the game makes no object with the class " + t.Name);
            return o;
        }

        // ---- a piece of EA's code run by the Sim himself: it may wait (walk, carry)

        class BnpfDo : Interaction<Sim, GameObject>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, GameObject, BnpfDo>
            {
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "bonus packs test"; }
            }

            public BnpfBack What;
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

        static IEnumerable<string> BnpfAs(string what, Sim s, GameObject at, BnpfBack act)
        {
            BnpfDo i = (BnpfDo)BnpfOrder(new BnpfDo.Definition(), at, s);
            i.What = act;
            foreach (string w in BnpfUntil(what, 120f, delegate { return i.Done; })) yield return w;
            if (i.Error != null) throw new McpException(i.Error);
        }

        static void BnpfSet(object o, Type t, string f, object v) { BnpfField(t, f).SetValue(o, v); }

        static FieldInfo BnpfField(Type t, string f)
        {
            for (Type b = t; b != null; b = b.BaseType)
            {
                FieldInfo x = b.GetField(f, kBnpfAll | BindingFlags.DeclaredOnly);
                if (x != null) return x;
            }
            throw new McpException("no field " + t.Name + "." + f);
        }

        static Type BnpfInner(Type t, string name) { return t.GetNestedType(name, kBnpfAll); }

        static bool BnpfNear(float a, float b) { return Math.Abs(a - b) < 0.01f; }

        // Hidden or not, as EA's own group of the trait asks (AddElement refuses the other way). When it does not fit beside his own, one of his
        // own makes room until undo.
        static void BnpfGive(Sim s, TraitNames t)
        {
            TraitManager m = s.TraitManager;
            if (m.AddHiddenElement(t) || m.AddElement(t)) return;
            Trait other;
            if (!m.IsConflictingTrait(t, out other) || other == null)
            {
                other = null;
                foreach (Trait x in m.List) if (!x.IsReward && x.CasGroup != Sims3.UI.CAS.TraitGroup.None) other = x;
            }
            if (other == null) return;
            TraitNames own = other.Guid;
            m.RemoveElement(own);
            sBnpfBack.Add(delegate { if (!s.HasBeenDestroyed && !s.TraitManager.HasElement(own) && !s.TraitManager.AddElement(own)) s.TraitManager.AddHiddenElement(own); });
            if (!m.AddHiddenElement(t)) m.AddElement(t);
        }

        // A trait this Sim does not have, until undo.
        static void BnpfTrait(Sim s, TraitNames t)
        {
            BnpfGive(s, t);
            sBnpfBack.Add(delegate { if (!s.HasBeenDestroyed) s.TraitManager.RemoveElement(t); });
            if (!s.TraitManager.HasElement(t)) throw new McpException("setup: the trait " + t + " was refused");
        }

        // A number in one of his skills, until undo; a skill he did not have goes again.
        static void BnpfSkill(Sim s, SkillNames name, string field, object v)
        {
            bool had = s.SkillManager.HasElement(name);
            Skill k = s.SkillManager.AddElement(name) as Skill;
            if (k == null) throw new McpException("setup: the skill " + name + " was refused");
            object was = BnpfGet(k, k.GetType(), field);
            BnpfSet(k, k.GetType(), field, v);
            sBnpfBack.Add(delegate { BnpfSet(k, k.GetType(), field, was); if (!had && !s.HasBeenDestroyed) s.SkillManager.RemoveElement(name); });
        }

        delegate void BnpfLook(StateMachineClient smc, InteractionInstance.LoopData ld);

        // ---- wellfishing: EA's fishing loop at the well, called with a time; no fish is drawn, so no animation is needed

        static void BnpfFish(GameObject well, Sim s, out float first, out float next)
        {
            Type t = BnpfInner(typeof(WishingWell), "FishHere");
            InteractionInstance order = ((InteractionDefinition)BnpfGet(null, t, "Singleton")).CreateInstance(well, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            BnpfLook look = (BnpfLook)Delegate.CreateDelegate(typeof(BnpfLook), order, t.GetMethod("LoopFunc", kBnpfAll));  // bind-ok
            string[] names = { "kFishDevTimeBetweenFish", "kFishStockedInPondWeights", "kChanceOfPlayingLostFishAnim" };
            object[] was = new object[3];
            for (int i = 0; i < 3; i++) was[i] = BnpfGet(null, t, names[i]);
            float[] none = new float[((float[])was[1]).Length];
            none[0] = 1f;
            try  // nothing here waits: EA's numbers are back before anybody else runs
            {
                BnpfSet(null, t, names[0], 0f); BnpfSet(null, t, names[1], none); BnpfSet(null, t, names[2], 0f);
                BnpfSet(order, t, "mLoopLengthForNextFish", 40f);
                InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
                ld.mLifeTime = 1f; ld.mDeltaTime = 1f;
                look(null, ld);
                ld.mLifeTime = 2f;
                look(null, ld);  // a second look changes nothing
                first = (float)BnpfGet(order, t, "mLoopLengthForNextFish");
                ld.mLifeTime = 41f;
                look(null, ld);
                next = (float)BnpfGet(order, t, "mLoopLengthForNextFish") - first;
            }
            finally { for (int i = 0; i < 3; i++) BnpfSet(null, t, names[i], was[i]); }
        }

        static IEnumerable<string> BnpfWellRun()
        {
            Sim a = BnpfPick(delegate (Sim s) { return BnpfKitchen(s) && !s.TraitManager.HasElement(TraitNames.Angler); });
            GameObject well = BnpfBody(typeof(WishingWell), a.LotHome);
            float first, next, avg = (float)BnpfGet(null, BnpfInner(typeof(WishingWell), "FishHere"), "kFishAvgTimeBetweenFish"), share = (float)BnpfGet(null, typeof(FishingData), "kPercentTimeReductionFishermanCatchFish");
            BnpfSkill(a, SkillNames.Fishing, "mNumberFishCaught", 0);
            yield return "the well stands";
            BnpfMark();
            BnpfFish(well, a, out first, out next);
            BnpfControl("a Sim without the title waits as before", first == 40f && BnpfNear(next, avg));
            BnpfSkill(a, SkillNames.Fishing, "mNumberFishCaught", 100000);
            BnpfMark();
            BnpfFish(well, a, out first, out next);
            BnpfTake();
            sBnpfWhat = "a Commercial Fisherman at the well: first wait " + first + " of 40, next wait " + next + " of " + avg + " (pond's share " + share + ")";
            sBnpfBug = first == 40f && BnpfNear(next, avg);
            sBnpfGood = BnpfNear(first, 40f * share) && BnpfNear(next, avg * share);
        }

        // ---- climbfitnessnut: EA's Fatigued at the end of a training, given while the wall's order is the Sim's current one; no climb is run

        static bool BnpfTired(Sim s, InteractionInstance wall)
        {
            List<InteractionInstance> q = (List<InteractionInstance>)BnpfGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
            InteractionInstance mine = q[0];
            if (wall != null) q[0] = wall;
            try  // nothing here waits
            {
                s.BuffManager.AddElement(BuffNames.Fatigued, Origin.FromExercise);
                return s.BuffManager.HasElement(BuffNames.Fatigued);
            }
            finally
            {
                q[0] = mine;
                s.BuffManager.RemoveElement(BuffNames.Fatigued);
            }
        }

        static IEnumerable<string> BnpfWallRun()
        {
            Sim a = BnpfPick(delegate (Sim s) { return BnpfKitchen(s) && !s.BuffManager.HasElement(BuffNames.Fatigued) && !s.BuffManager.HasElement(BuffNames.AdrenalineRush); });
            GameObject wall = BnpfBody(typeof(RockClimbingWall), a.LotHome);
            float was = a.Motives.GetValue(CommodityKind.Fatigue);
            sBnpfBack.Add(delegate { if (!a.HasBeenDestroyed) a.Motives.SetValue(CommodityKind.Fatigue, was); });
            InteractionInstance train = ((InteractionDefinition)BnpfGet(null, BnpfInner(typeof(RockClimbingWall), "TrainOnWall"), "Singleton")).CreateInstance(wall, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool plain = false, other = false, nut = false;
            BnpfSkill(a, SkillNames.Athletic, "mHoursCardio", 0f);
            BnpfMark();
            foreach (string w in BnpfAs("control: no title, at the wall", a, wall, delegate { plain = BnpfTired(a, train); })) yield return w;
            BnpfControl("a Sim without the title is fatigued by the wall", plain);
            BnpfSkill(a, SkillNames.Athletic, "mHoursCardio", 100000f);
            foreach (string w in BnpfAs("control: a Fitness Nut in another order", a, wall, delegate { other = BnpfTired(a, null); })) yield return w;
            BnpfControl("Fatigued from another order stays", other);
            BnpfMark();
            foreach (string w in BnpfAs("a Fitness Nut at the wall", a, wall, delegate { nut = BnpfTired(a, train); })) yield return w;
            BnpfTake();
            sBnpfWhat = "a Fitness Nut at the end of a training on the wall: Fatigued " + nut;
            sBnpfBug = nut;
            sBnpfGood = !nut;
        }

        // ---- hagglerpedestal: EA's pedestal classes on the body of a table; the payment runs in an order of EA's own kind without walk and animation

        class BnpfBuy : ShoppingPedestal.Purchase
        {
            [DoesntRequireTuning]
            public class Definition2 : InteractionDefinition<Sim, ShoppingPedestal, BnpfBuy>
            {
                protected override bool Test(Sim a, ShoppingPedestal target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, ShoppingPedestal target, InteractionObjectPair iop) { return "bonus packs test"; }
            }

            public bool Done, Bought;

            protected override bool Run()
            {
                try { Bought = Target.PurchaseCurrentObjectOnPedestal(Actor); }
                finally { Done = true; }
                return Bought;
            }
        }

        delegate int BnpfCost(Sim s);

        static int BnpfAsked(ShoppingPedestal shop, Sim s)
        {
            return ((BnpfCost)Delegate.CreateDelegate(typeof(BnpfCost), shop, typeof(ShoppingPedestal).GetMethod("GetObjectCostForSim", kBnpfAll)))(s);  // bind-ok
        }

        static bool BnpfMay(ShoppingPedestal shop, Sim s, int money)
        {
            int was = s.FamilyFunds;
            s.Household.SetFamilyFunds(money);
            GreyedOutTooltipCallback tip = null;
            try { return shop.CustomPurchaseTest(s, false, ref tip); }
            finally { s.Household.SetFamilyFunds(was); }
        }

        static GameObject BnpfTable(Type t, Lot lot)
        {
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Tables.TableEnd>())
            {
                GameObject made = BnpfPut(GlobalFunctions.CreateObjectOutOfWorld(o.GetResourceKey(), t.FullName, null), lot);
                if (!t.IsInstanceOfType(made)) throw new McpException("setup: the game makes no object with the class " + t.Name);
                return made;
            }
            throw new McpException("setup: no end table in the world");
        }

        static List<GameObject> BnpfOwned(Sim s)
        {
            List<GameObject> l = new List<GameObject>(s.Inventory.FindAll<GameObject>(false));
            if (s.Household.SharedFamilyInventory != null) l.AddRange(s.Household.SharedFamilyInventory.Inventory.FindAll<GameObject>(false));
            return l;
        }

        static IEnumerable<string> BnpfPriceRun()
        {
            Sim npc = BnpfPick(BnpfKitchen), a = null;
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s.IsHuman && s.InWorld && s.SimDescription.YoungAdultOrAbove && !s.TraitManager.HasElement(TraitNames.Haggler) && s.Parent == null && !s.IsSleeping) { a = s; break; }
            if (a == null) throw new McpException("setup: no free grown-up without the trait in the played household");
            a.InteractionQueue.CancelAllInteractions();
            a.Autonomy.IncrementAutonomyDisabled();
            sBnpfBack.Add(delegate { a.InteractionQueue.CancelAllInteractions(); a.Autonomy.DecrementAutonomyDisabled(); });
            BnpfFunds(a, 50000);
            ShoppingPedestal shop = (ShoppingPedestal)BnpfTable(typeof(ShoppingPedestalTall1x1), npc.LotHome);
            for (int i = 0; i < 20 && shop.CurrentObject() == null; i++) yield return "the pedestal gets its goods";
            if (shop.CurrentObject() == null || shop.ObjectCost <= 20) throw new McpException("setup: nothing worth buying on the pedestal (price " + shop.ObjectCost + ")");
            if (!npc.TraitManager.HasElement(TraitNames.Haggler)) BnpfTrait(npc, TraitNames.Haggler);
            int full = shop.ObjectCost, low = (int)(full * (100f - TraitTuning.HagglerSalePercentAdd) / 100f);
            List<GameObject> had = BnpfOwned(a);
            sBnpfBack.Add(delegate { foreach (GameObject o in BnpfOwned(a)) if (!had.Contains(o)) o.Destroy(); });

            ServoBotPedestal bots = (ServoBotPedestal)BnpfBody(typeof(ServoBotPedestal), npc.LotHome);
            if (BnpfGet(bots, typeof(ServoBotPedestal), "mCurrentRobotForSale") == null) BnpfSet(bots, typeof(ServoBotPedestal), "mCurrentRobotForSale", new ServoBotPedestal.RobotSaleData());
            int botFull = bots.ObjectCost, botAsked = 0, worth = 0;
            double back = Math.Round(botFull / (float)BnpfGet(null, typeof(ServoBotPedestal), "kBotShopMarkup")) * TraitTuning.SuaveSellerSellMultiplierConsignment * TraitTuning.BornSalesmanSellMultiplierConsignment;
            int[] paid = new int[2];
            int asked = 0;
            bool may = false;
            for (int arm = 0; arm < 2; arm++)
            {
                if (arm == 1) BnpfTrait(a, TraitNames.Haggler);
                BnpfMark();
                asked = BnpfAsked(shop, a);
                may = BnpfMay(shop, a, low);
                botAsked = BnpfAsked(bots, a);
                List<GameObject> mine = BnpfOwned(a);
                int before = a.FamilyFunds;
                BnpfBuy buy = (BnpfBuy)BnpfOrder(new BnpfBuy.Definition2(), shop, a);
                foreach (string w in BnpfUntil(arm == 0 ? "control: a buyer without the trait" : "a Haggler buys", 120f, delegate { return buy.Done; })) yield return w;
                if (!buy.Bought) throw new McpException("setup: EA's purchase was refused");
                paid[arm] = before - a.FamilyFunds;
                worth = -1;
                foreach (GameObject o in BnpfOwned(a)) if (!mine.Contains(o)) worth = o.Value;
                if (arm == 0) BnpfControl("without the trait: the full price in the menu, the check and the payment; a Haggler nobody plays too", asked == full && !may && paid[0] == full && botAsked == botFull && BnpfAsked(shop, npc) == full);
            }
            BnpfTake();
            sBnpfWhat = "a Haggler at a pedestal: full price " + full + ", menu " + asked + ", may buy with " + low + " " + may + ", paid " + paid[1] + ", the thing sells for " + worth + "; a bot of " + botFull + " for " + botAsked + " (sells for at most " + (int)back + ")";
            sBnpfBug = asked == full && !may && paid[1] == full && botAsked == botFull;
            sBnpfGood = asked == low && low < full && may && paid[1] == low && worth >= 0 && worth <= low && botAsked >= (int)back && botAsked <= botFull;
        }

        // ---- laptopwhiz: one step of EA's order with games chosen, then one with the web chosen; nothing is played

        static InteractionInstance BnpfLaptopOrder(Sim s, GameObject laptop, out BnpfLook look)
        {
            Type t = typeof(Sim.UseLaptopHere);
            InteractionInstance order = Sim.UseLaptopHere.Singleton.CreateInstance(laptop, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            BnpfSet(order, t, "mLaptop", laptop);
            look = (BnpfLook)Delegate.CreateDelegate(typeof(BnpfLook), order, t.GetMethod("LoopFunction", kBnpfAll));  // bind-ok
            return order;
        }

        static void BnpfChoose(InteractionInstance order, string tone, int state)  // state: 1 web, 2 games, 3 study
        {
            Type t = typeof(Sim.UseLaptopHere);
            BnpfSet(order, t, "mCurrentTone", tone == null ? null : Activator.CreateInstance(BnpfInner(t, tone), true));
            BnpfSet(order, t, "mState", Enum.ToObject(BnpfField(t, "mState").FieldType, state));
        }

        static void BnpfPlay(Sim s, GameObject laptop, out float games, out float web)
        {
            BnpfLook look;
            InteractionInstance order = BnpfLaptopOrder(s, laptop, out look);
            MotiveDelta fun = order.AddMotiveDelta(CommodityKind.Fun, 15f);
            if (fun == null) throw new McpException("setup: no fun entry");
            try
            {
                InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
                ld.mLifeTime = 1f; ld.mDeltaTime = 1f;
                BnpfChoose(order, "PlayGamesTone", 2);
                look(null, ld);
                games = fun.Multiplier;
                BnpfChoose(order, null, 1);
                look(null, ld);
                web = fun.Multiplier;
            }
            finally { order.RemoveMotiveDelta(fun); }
        }

        static GameObject BnpfLaptop(Sim a) { return BnpfPut(GlobalFunctions.CreateObjectOutOfWorld("ComputerLaptop"), a.LotHome); }

        static IEnumerable<string> BnpfWhizRun()
        {
            Sim a = BnpfPick(delegate (Sim s) { return BnpfKitchen(s) && !s.TraitManager.HasElement(TraitNames.ComputerWhiz) && !s.TraitManager.HasElement(TraitNames.NightOwlTrait); });
            GameObject laptop = BnpfLaptop(a);
            float games, web;
            yield return "the laptop is there";
            BnpfMark();
            BnpfPlay(a, laptop, out games, out web);
            BnpfControl("a Sim without the traits has the usual fun", games == 1f && web == 1f);
            BnpfTrait(a, TraitNames.ComputerWhiz);
            BnpfMark();
            BnpfPlay(a, laptop, out games, out web);
            BnpfTake();
            sBnpfWhat = "a Computer Whiz on the laptop: fun factor in games " + games + ", on the web " + web + " (desk computer " + TraitTuning.ComputerWhizTraitGamesFunMultiplier + ")";
            sBnpfBug = games == 1f && web == 1f;
            sBnpfGood = games == TraitTuning.ComputerWhizTraitGamesFunMultiplier && web == 1f;
        }

        // ---- laptopwebstate: one step of EA's order after study with the web chosen, with EA's animation

        static IEnumerable<string> BnpfWebRun()
        {
            Sim a = BnpfPick(BnpfKitchen);
            GameObject laptop = BnpfLaptop(a);
            int after = 0, kept = 0;
            BnpfMark();
            foreach (string w in BnpfAs("the laptop's web", a, laptop, delegate
            {
                BnpfLook look;
                InteractionInstance order = BnpfLaptopOrder(a, laptop, out look);
                StateMachineClient smc = StateMachineClient.Acquire(a, "SitStandWithLaptop");
                if (smc == null) throw new McpException("setup: no animation of the laptop (University Life missing?)");
                smc.SetActor("x", a);
                smc.EnterState("x", "Enter");
                smc.SetActor("computer", laptop);
                BnpfSet(order, order.GetType(), "mCurrentStateMachine", smc);
                InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
                ld.mLifeTime = 1f; ld.mDeltaTime = 1f;
                BnpfChoose(order, null, 1);
                look(smc, ld);
                kept = Convert.ToInt32(BnpfGet(order, order.GetType(), "mState"));
                BnpfControl("web chosen and web shown: nothing to do", kept == 1);
                BnpfChoose(order, null, 3);
                look(smc, ld);
                after = Convert.ToInt32(BnpfGet(order, order.GetType(), "mState"));
                smc.RequestState("x", "TurnOff");
                smc.RequestState("x", "Exit");
                smc.Dispose();
            })) yield return w;
            BnpfTake();
            sBnpfWhat = "back to the web on the laptop: marked as " + (after == 1 ? "web" : after == 2 ? "games" : "state " + after);
            sBnpfBug = after == 2;
            sBnpfGood = after == 1;
        }
    }
}
