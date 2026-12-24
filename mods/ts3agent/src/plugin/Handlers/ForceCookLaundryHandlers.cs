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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using GameCounter = Sims3.Gameplay.Objects.Counters.Counter;

namespace Ts3Agent
{
    // Forced repros for docs/12340, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceCookLaundry()
        {
            Dispatcher.Register("wetpileowner_force", CklfWetPile);
            Dispatcher.Register("borntocookboard_force", CklfBoard);
            Dispatcher.Register("stovetakeoff_force", CklfStove);
        }

        const BindingFlags kCklfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool CklfWant(Sim s);
        delegate void CklfBack();

        static IEnumerator<string> sCklfRun;
        static string sCklfSwitch, sCklfState, sCklfError, sCklfWhat;
        static bool sCklfDone, sCklfBug, sCklfGood;
        static int[] sCklfBase;
        static int sCklfWould, sCklfFixed;
        static readonly List<CklfBack> sCklfBack = new List<CklfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sCklfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object CklfWetPile(Args a)
        {
            RequireLive();
            return CklfOp(a, "wetpileowner");
        }

        static object CklfBoard(Args a)
        {
            RequireLive();
            return CklfOp(a, "borntocookboard");
        }

        static object CklfStove(Args a)
        {
            RequireLive();
            return CklfOp(a, "stovetakeoff");
        }

        static object CklfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = CklfUndo(); return r; }
            if (op == "start")
            {
                CklfUndo();
                sCklfSwitch = sw;
                sCklfRun = CklfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sCklfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sCklfRun != null)
                {
                    try
                    {
                        if (sCklfRun.MoveNext()) sCklfState = sCklfRun.Current;
                        else { sCklfRun = null; sCklfDone = true; sCklfState = "done"; }
                    }
                    catch (Exception e) { sCklfRun = null; sCklfError = sCklfState + ": " + e.Message; }
                }
                r["done"] = sCklfDone; r["state"] = sCklfState;
                if (sCklfError != null) r["error"] = sCklfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sCklfDone) throw new McpException(sw + "_force: the run is not finished: " + (sCklfError ?? sCklfState));
            string verdict = sCklfBug && !sCklfGood && sCklfWould > 0 && sCklfFixed == 0 ? "BROKEN" : sCklfGood && !sCklfBug && sCklfFixed > 0 && sCklfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sCklfWhat + "; controls ok; would " + sCklfWould + ", fixed " + sCklfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> CklfRunOf(string sw)
        {
            switch (sw)
            {
                case "wetpileowner": return CklfPileRun();
                case "borntocookboard": return CklfBoardRun();
                default: return CklfStoveRun();
            }
        }

        static int CklfUndo()
        {
            int n = sCklfBack.Count;
            sCklfRun = null; sCklfSwitch = null; sCklfState = null; sCklfError = null; sCklfWhat = null; sCklfBase = null;
            sCklfDone = sCklfBug = sCklfGood = false; sCklfWould = sCklfFixed = 0;
            try { FrspBack(); }  // the Sims first: nobody may use or hold what goes next
            catch (Exception e) { sAsyncLog.Add("cook laundry undo: " + e.Message); }
            for (int i = n - 1; i >= 0; i--)
                try { sCklfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("cook laundry undo: " + e.Message); }
            sCklfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] CklfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117639) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void CklfMark() { sCklfBase = (int[])CklfCounters().Clone(); }

        static int CklfMoved(int which)
        {
            string sw = sCklfSwitch;
            int slot = (sw == "wetpileowner" ? 117631 : sw == "borntocookboard" ? 117634 : 117637) + which;
            return CklfCounters()[slot] - sCklfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void CklfTake()
        {
            sCklfWould = CklfMoved(0); sCklfFixed = CklfMoved(1);
            if (CklfMoved(2) != 0) throw new McpException("errors counted: " + CklfMoved(2));
        }

        static void CklfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (CklfMoved(0) != 0 || CklfMoved(1) != 0 || CklfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static object CklfGet(object o, Type t, string f) { return t.GetField(f, kCklfAll).GetValue(o); }

        static void CklfSet(object o, Type t, string f, object v) { t.GetField(f, kCklfAll).SetValue(o, v); }

        // EA's order, also of its internal and private classes.
        static InteractionDefinition CklfDef(Type t) { return (InteractionDefinition)t.GetField("Singleton", kCklfAll).GetValue(null); }
        static Type CklfCookType(string name) { return typeof(Pot).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects." + name, true); }

        // For this one call, in which no time passes, the order stands at the head of the Sim's queue as a running order does (target: he uses it).
        static void CklfAsHead(Sim s, GameObject target, InteractionInstance order, CklfBack act)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)CklfGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
            object was = CklfGet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive");
            list.Insert(0, order);
            if (target != null) target.ActorsUsingMe.Add(s);
            CklfSet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
            try { act(); }
            finally
            {
                list.Remove(order);
                if (target != null) target.ActorsUsingMe.Remove(s);
                CklfSet(s.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", was);
                s.InteractionQueue.CancelAllInteractions();  // what EA's code has lined up for him
            }
        }

        static InteractionInstance CklfMakeOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("setup: EA made no order");
            return i;
        }

        delegate bool CklfPileTest(Sim a, ClothingPileWet target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate bool CklfPotTest(Sim a, Pot target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate bool CklfDone();

        // EA's private or protected method of this object.
        static Delegate CklfBind(Type t, object o, string method, params Type[] args)
        {
            MethodInfo m = o.GetType().GetMethod(method, kCklfAll, null, args, null);
            if (m == null) throw new McpException("setup: EA's " + method + " not found");
            return Delegate.CreateDelegate(t, o, m);  // bind-ok: looked up on the object's own class, so concrete
        }

        static readonly Type kCklfTip = typeof(GreyedOutTooltipCallback).MakeByRefType();

        // EA's own test of the order, without the tuning in front of it (room, traits, lot).
        static bool CklfPileMay(ClothingPileWet pile, Sim s)
        {
            GreyedOutTooltipCallback tip = null;
            return ((CklfPileTest)CklfBind(typeof(CklfPileTest), ClothingPileWet.DryClothesInDryer.Singleton, "Test", typeof(Sim), typeof(ClothingPileWet), typeof(bool), kCklfTip))(s, pile, false, ref tip);
        }

        static bool CklfPotMay(Pot pot, Sim s, bool autonomous)
        {
            GreyedOutTooltipCallback tip = null;
            return ((CklfPotTest)CklfBind(typeof(CklfPotTest), CklfDef(CklfCookType("Pot_CookOnStove")), "Test", typeof(Sim), typeof(Pot), typeof(bool), kCklfTip))(s, pot, autonomous, ref tip);
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo lets him go; FrspBack puts him back.
        static Sim CklfPick(CklfWant want)
        {
            if (sCklfPicked.Count == 0) sCklfBack.Add(delegate { sCklfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sCklfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                sCklfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sCklfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    if (me.GetObjectInRightHand() != null) me.SetObjectToReset();
                });
                return me;
            }
            throw new McpException("setup: no idle grown-up resident left");
        }

        static void CklfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static T CklfOwn<T>(T o, string name) where T : GameObject
        {
            if (o == null) throw new McpException("setup: the game made no " + name);
            sCklfBack.Add(delegate { CklfDestroy(o); });
            return o;
        }

        // The first of these catalogue objects that the installed packs have.
        static T CklfMake<T>(uint group, params ulong[] objd) where T : GameObject
        {
            foreach (ulong k in objd)
            {
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(k, 0x319E4F1Du, group)) as GameObject; }
                catch (Exception) { }
                if (g is T) return CklfOwn((T)g, typeof(T).Name);
                CklfDestroy(g);
            }
            throw new McpException("setup: no " + typeof(T).Name + " (pack missing?)");
        }

        static void CklfSkill(Sim s, int level)
        {
            Skill k = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            if (k == null) k = s.SkillManager.AddElement(SkillNames.Cooking);
            if (k.SkillLevel < level) k.ForceSkillLevelUp(level);
            if (k.SkillLevel < level) throw new McpException("setup: the cooking skill stays at " + k.SkillLevel);
        }

        // The trait only while act runs: written into the Sim's trait list, as EA's own way refuses a full list and the traits that can't be hidden.
        static void CklfWithTrait(Sim s, TraitNames t, CklfBack act)
        {
            FieldInfo f = null;
            for (Type x = s.TraitManager.GetType(); x != null && f == null; x = x.BaseType) f = x.GetField("mValues", kCklfAll | BindingFlags.DeclaredOnly);
            Trait trait = TraitManager.GetTraitFromDictionary(t);
            if (f == null || trait == null) throw new McpException("setup: no trait " + t);
            System.Collections.IDictionary list = (System.Collections.IDictionary)f.GetValue(s.TraitManager);
            list[(ulong)t] = trait;
            try
            {
                if (!s.HasTrait(t)) throw new McpException("setup: the trait " + t + " did not stick");
                act();
            }
            finally { list.Remove((ulong)t); }
        }

        static int CklfCooked(Sim s, Recipe r)
        {
            Cooking k = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            Dictionary<string, int> d = k == null ? null : CklfGet(k, typeof(Cooking), "mTimesCookedEachRecipe") as Dictionary<string, int>;
            int n;
            return d != null && d.TryGetValue(r.Key, out n) ? n : 0;
        }

        static CookingProcess CklfProcess(Recipe r, IPartOfCookingProcess owner, Sim cook, Lot lot)
        {
            return new CookingProcess(r, null, null, lot, Recipe.MealDestination.SurfaceOnly, r.CanMakeGroupServing ? Recipe.MealQuantity.Group : Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, "", new string[0], owner, cook);
        }

        // ---- wetpileowner --------------------------------------------------------------------------------------------------

        // SIMULATED: nobody walks or carries. A public lot without a dryer of its own gets a washer and a dryer. EA's order "dry clothes" stands at
        // the head of the Sim's queue with a new wet pile, and EA's line that empties the washer is called (WashingMachine.RemoveClothes). Then
        // EA's own test says who may dry the pile. The way to the dryer and the drop on the floor are left out.
        static IEnumerable<string> CklfPileRun()
        {
            Sim other = CklfPick(null), s;
            try { s = CklfPick(delegate (Sim x) { return CklfRelative(x) != null; }); }
            catch (McpException) { s = CklfPick(null); }
            Sim kin = CklfRelative(s);
            ulong me = s.SimDescription.SimDescriptionId;
            WashingMachine washer = CklfMake<WashingMachine>(0x18000000u, 0x98A013, 0x98A017);
            Dryer dryer = CklfMake<Dryer>(0x18000000u, 0x989E14, 0x989F27, 0x98A014, 0x98A015);
            Lot lot = null;
            int tried = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.GetObjects<Dryer>().Length != 0) continue;
                if (++tried > 8) break;  // our number
                if (!FrspOnLot(washer, l, true) || !FrspTry(dryer, washer.Position + washer.ForwardVector * 3f, l, true)) continue;
                lot = l;
                break;
            }
            if (lot == null) throw new McpException("setup: no public lot without a dryer has room for washer and dryer");
            washer.AddToWorld(); dryer.AddToWorld();
            FrspStand(s, washer.Position + washer.ForwardVector * 2f);
            yield return "washer and dryer stand";

            CklfDryer(dryer, Dryer.DryerState.Empty);
            CklfMark();
            ClothingPileWet pile = CklfPile(washer, lot);
            pile.LaundryOwnerId = me;
            CklfControl("his own pile is his to dry, a stranger is refused", CklfPileMay(pile, s) && !CklfPileMay(pile, other));
            pile.LaundryOwnerId = other.SimDescription.SimDescriptionId;
            CklfWash(washer, me);
            CklfEmpty(washer, s, pile);
            CklfControl("a pile that has an owner keeps him", pile.LaundryOwnerId == other.SimDescription.SimDescriptionId);
            CklfWash(washer, me);
            CklfEmpty(washer, null, null);
            CklfControl("nobody dries clothes at the washer", washer.LaundryOwnerId == 0);

            sCklfWhat = "SIMULATED: ";
            CklfMark();
            for (int k = 0; k < (kin == null ? 1 : 2); k++)
            {
                string whose = k == 0 ? "his own wash" : "his family's wash";
                CklfWash(washer, k == 0 ? me : kin.SimDescription.SimDescriptionId);
                ClothingPileWet p = CklfPile(washer, lot);
                CklfEmpty(washer, s, p);
                bool may = CklfPileMay(p, s);
                sCklfWhat += (k == 0 ? "" : "; ") + whose + ": the pile is " + (p.LaundryOwnerId == me ? "his" : p.LaundryOwnerId == 0 ? "nobody's" : "another Sim's") + ", he " + (may ? "may dry it" : "can't dry it");
                if (may && p.LaundryOwnerId == me) sCklfGood = true; else sCklfBug = true;
                if (CklfPileMay(p, other)) throw new McpException("control failed: a stranger may take the pile");
            }
            CklfTake();
        }

        static ClothingPileWet CklfPile(WashingMachine washer, Lot lot)
        {
            ClothingPileWet p = CklfOwn(GlobalFunctions.CreateObjectOutOfWorld("clothingPileWet") as ClothingPileWet, "wet pile");
            if (!FrspTry(p, washer.Position + washer.ForwardVector * 2f, lot, false)) p.SetPosition(washer.Position + washer.ForwardVector * 1f);
            p.AddToWorld();
            if (p.LotCurrent != lot) throw new McpException("setup: the pile is not on the washer's lot");
            return p;
        }

        // EA's line in the order: the washer is emptied, by this Sim with this pile, or by nobody.
        static void CklfEmpty(WashingMachine washer, Sim s, ClothingPileWet pile)
        {
            CklfBack empty = (CklfBack)CklfBind(typeof(CklfBack), washer, "RemoveClothes");
            if (s == null) { empty(); return; }
            InteractionInstance i = CklfMakeOrder(WashingMachine.DryClothesInDryer.Singleton, washer, s);
            CklfSet(i, typeof(WashingMachine.DryClothesBase), "mClothingPile", pile);
            CklfAsHead(s, washer, i, empty);
        }

        static Sim CklfRelative(Sim s)
        {
            foreach (Sim x in s.Household.Sims) if (x != s && x.IsHuman) return x;
            return null;
        }

        // Clean clothes of this Sim in the washer.
        static void CklfWash(WashingMachine w, ulong owner)
        {
            CklfSet(w, typeof(WashingMachine), "mWashCycleOwnerId", owner);
            CklfSet(w, typeof(WashingMachine), "mWashState", Enum.Parse(typeof(WashingMachine).GetNestedType("WashState", kCklfAll), "HasCleanLaundry"));
        }

        static void CklfDryer(Dryer d, Dryer.DryerState state) { CklfSet(d, typeof(Dryer), "mCurDryerState", state); }

        // ---- borntocookboard -----------------------------------------------------------------------------------------------

        // SIMULATED: nobody walks or cuts. A cheese plate with nothing left to cut on a board: EA's order is made, and its last step, which makes
        // the dish, is called (CuttingBoard_Prepare.Process_Done). The mark is read on the board's cooking process, which EA's dish copies.
        // Control: the same Sim without the trait.
        static IEnumerable<string> CklfBoardRun()
        {
            Recipe r;
            if (!Recipe.NameToRecipeHash.TryGetValue("CheesePlate", out r)) throw new McpException("setup: no recipe CheesePlate");
            Sim s = CklfPick(delegate (Sim x) { return !x.HasTrait(TraitNames.BornToCook) && !x.HasTrait(TraitNames.NaturalCook) && !x.HasTrait(TraitNames.Perfectionist); });
            CklfSkill(s, r.CookingSkillLevelRequired);
            GameCounter counter = CklfMake<GameCounter>(0u, 0x5F3, 0x1128, 0x112F);
            FrspPlace(counter, s.Position, true);
            counter.AddToWorld();
            BuyModePlaced(counter);
            FrspStand(s, counter.Position + counter.ForwardVector * 2f);
            yield return "the counter stands";
            int plain = CklfPoints(CklfPlate(r, s, counter), s);
            CklfWithTrait(s, TraitNames.BornToCook, delegate
            {
                CookingProcess p = CklfPlate(r, s, counter);
                CklfTake();
                if (p.BornToCookEnhanced) sCklfGood = true; else sCklfBug = true;
                sCklfWhat = "SIMULATED: cheese plate of a Sim with Born To Cook " + (p.BornToCookEnhanced ? "has" : "lacks") + " the mark, food points " + CklfPoints(p, s) + ", without the trait " + plain + (sCklfDishSeen ? ", the dish on the counter agrees" : ", the dish was not found on the counter");
            });
        }

        static bool sCklfDishSeen;  // the last dish stood on the counter and has the board's mark, or the board's lack of it

        // EA's line after the dish is made (its follow-up calls it): the points, with the mark counted in.
        static int CklfPoints(CookingProcess p, Sim s) { p.CompletedMakingARecipe(s, null); return p.FoodPoints; }

        // One dish by EA's last step at the board. Without the trait it is the control. The process is held here, as EA's step destroys the board.
        static CookingProcess CklfPlate(Recipe r, Sim s, GameCounter counter)
        {
            CuttingBoard board = CklfOwn(GlobalFunctions.CreateObjectOutOfWorld("CuttingBoard") as CuttingBoard, "cutting board");
            CookingProcess p = CklfProcess(r, board, s, counter.LotCurrent);
            p.RemainingCookingProcess = null;
            board.CookingProcess = p;
            board.PrepStepIndex = r.CuttingBoardPrepSteps.Count;
            board.Counter = counter;
            board.ParentToSlot(counter, Cabinetry.kContainmentSlotFoodPrepBase);  // a straight counter: EA maps this slot to itself
            InteractionInstance i = CklfMakeOrder(CklfDef(CklfCookType("CuttingBoard_Prepare")), board, s);
            CklfDone last = (CklfDone)CklfBind(typeof(CklfDone), i, "Process_Done");
            CklfMark();
            ServingContainer dish = null;
            CklfAsHead(s, null, i, delegate
            {
                last();
                dish = counter.GetContainedObject(Cabinetry.kContainmentSlotFoodPrepBase) as ServingContainer;  // where EA puts it
                sCklfDishSeen = dish != null && dish.CookingProcess != null;
                if (sCklfDishSeen && dish.CookingProcess.BornToCookEnhanced != p.BornToCookEnhanced) throw new McpException("the dish does not copy the board's mark");
            });
            if (!s.HasTrait(TraitNames.BornToCook)) CklfControl("no trait, no mark", !p.BornToCookEnhanced);
            CklfDestroy(dish);  // the counter is free for the next one
            return p;
        }

        // ---- stovetakeoff --------------------------------------------------------------------------------------------------

        // SIMULATED: nobody walks or cooks. Done food in a pot on a stove, cooked by a Sim who can, and one who lacks the skill. EA's own test of the
        // order is asked; when it lets him, EA's last two steps are called: the dish is made, and the follow-up gives the credit. First pot: the cook
        // is noted by the way the food went into the pot. Second pot: nobody knows the cook. The roll for burning is left out: it is random.
        static IEnumerable<string> CklfStoveRun()
        {
            Recipe r = null;
            foreach (Recipe x in Recipe.Recipes)
                if (x != null && !x.IsSnack && !x.IsPetFood && x.CanMakeGroupServing && x.CookingSkillLevelRequired >= 3 && x.ModelsAndMaterials != null && x.ModelsAndMaterials.PotMaterials != null
                    && x.ModelsAndMaterials.PotMaterials.Count >= 3 && !string.IsNullOrEmpty(x.ModelsAndMaterials.PotMaterial_Uncooked) && !string.IsNullOrEmpty(x.ModelsAndMaterials.PotMaterial_Cooked)
                    && (r == null || x.CookingSkillLevelRequired < r.CookingSkillLevelRequired)) r = x;
            if (r == null) throw new McpException("setup: no recipe for the pot that needs skill 3 or more");
            Sim taker = CklfPick(delegate (Sim x) { return x.SkillManager.GetSkillLevel(SkillNames.Cooking) < r.CookingSkillLevelRequired; });
            Sim cook = CklfPick(null);
            CklfSkill(cook, r.CookingSkillLevelRequired);
            Stove stove = CklfMake<Stove>(0u, 0x919);
            FrspPlace(stove, taker.Position, true);
            stove.AddToWorld();
            BuyModePlaced(stove);
            FrspStand(taker, stove.Position + stove.ForwardVector * 2f);
            yield return "the stove stands";
            ulong cookId = cook.SimDescription.SimDescriptionId;
            Pot pot = CklfPot(stove, r, cook, true);
            CookingProcess p = pot.CookingProcess;
            ulong noted = p.PreparerId;
            if (pot.Parent != stove) throw new McpException("setup: the pot is not on the stove");
            CklfMark();
            p.CookTimeLeftMinutes = 5f;
            CklfControl("food still cooking is refused", !CklfPotMay(pot, taker, false));
            p.CookTimeLeftMinutes = 0f;
            CklfControl("never of a Sim's own accord", !CklfPotMay(pot, taker, true));
            CklfSet(p, typeof(CookingProcess), "mPreparerId", taker.SimDescription.SimDescriptionId);
            CklfControl("the Sim's own dish keeps EA's test", !CklfPotMay(pot, taker, false));
            CklfSet(p, typeof(CookingProcess), "mPreparerId", noted);
            CklfControl("the cook may take it off", CklfPotMay(pot, cook, false));
            if (noted == cookId)  // the fix knows the cook: his order on the pot comes first
            {
                bool refused = false;
                CklfAsHead(cook, null, CklfMakeOrder(CklfDef(CklfCookType("Pot_CookOnStove")), pot, cook), delegate { refused = !CklfPotMay(pot, taker, false); });
                CklfControl("the cook's own order comes first", refused);
            }

            sCklfWhat = "SIMULATED: recipe for skill " + r.CookingSkillLevelRequired;
            CklfMark();
            for (int k = 0; k < 2; k++)
            {
                if (k == 1)
                {
                    CklfDestroy(pot);
                    pot = CklfPot(stove, r, cook, false);
                    if (pot.Parent != stove) throw new McpException("setup: the second pot is not on the stove");
                }
                bool may = CklfPotMay(pot, taker, false);
                sCklfWhat += "; food of " + (k == 0 ? "a known" : "an unknown") + " cook: " + (may ? "may be taken off" : "refused");
                if (!may) { sCklfBug = true; continue; }
                int c0 = CklfCooked(cook, r), t0 = CklfCooked(taker, r);
                ServingContainer dish = CklfOwn(pot.CookingProcess.CreateFinishedFood(pot, true), "dish");
                CklfAsHead(taker, null, CklfMakeOrder(CklfDef(CklfCookType("Pot_CookOnStove")), pot, taker), delegate { dish.PushFollowUpInteractionFinishedPreparation(taker, true, stove); });
                int c = CklfCooked(cook, r) - c0, t = CklfCooked(taker, r) - t0;
                ulong by = dish.CookingProcess.PreparerId;
                bool ok = k == 0 ? noted == cookId && by == cookId && c == 1 && t == 0 : by == 0 && c == 0 && t == 0;
                sCklfWhat += ", dish of " + (by == cookId ? "the cook" : by == 0 ? "nobody" : "somebody else") + ", points " + dish.CookingProcess.FoodPoints + ", recipe count cook +" + c + " taker +" + t;
                if (ok) sCklfGood = true; else sCklfBug = true;
                CklfDestroy(dish);
            }
            CklfTake();
        }

        // Done food in a pot on the burner. "step": the food goes into the pot by EA's call, as when a Sim cooks (the fix notes the cook there).
        static Pot CklfPot(Stove stove, Recipe r, Sim cook, bool step)
        {
            Pot pot = CklfOwn(GlobalFunctions.CreateObjectOutOfWorld("Pot") as Pot, "pot");
            pot.CookingProcess = CklfProcess(r, pot, cook, stove.LotCurrent);
            FoodProp food = FoodProp.Create(r.ModelsAndMaterials.PotMaterial_Uncooked);
            food.ParentToSlot(pot, Pot.kContainmentSlot);
            if (step) CookingProcess.MoveToNextStep(pot, cook);
            pot.ParentToSlot(stove, Stove.kContainmentSlot_Burner);
            pot.CookingProcess.CookTimeLeftMinutes = 0f;
            pot.CookingProcess.FoodState = FoodCookState.Cooked;
            pot.FoodCookStateChanged(FoodCookState.Cooked);
            return pot;
        }
    }
}
