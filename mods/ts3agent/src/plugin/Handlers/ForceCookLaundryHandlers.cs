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
        delegate bool CklfCond();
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

        static IEnumerable<string> CklfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object CklfGet(object o, Type t, string f) { return t.GetField(f, kCklfAll).GetValue(o); }

        static void CklfSet(object o, Type t, string f, object v) { t.GetField(f, kCklfAll).SetValue(o, v); }

        // EA's order, also of its internal and private classes.
        static InteractionDefinition CklfDef(Type t) { return (InteractionDefinition)t.GetField("Singleton", kCklfAll).GetValue(null); }
        static Type CklfCookType(string name) { return typeof(Pot).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects." + name, true); }

        static IEnumerable<string> CklfUntil(string what, float minutes, CklfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance CklfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order" + (i == null ? "" : FrspWhy(i, s)));
            return i;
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

        // EA's own menu test, as a click or as the Sim's own idea.
        static bool CklfAllowed(InteractionDefinition def, GameObject target, Sim s, bool autonomous)
        {
            InteractionInstanceParameters ps = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), autonomous, true).GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return def.Test(ref ps, ref tip) == InteractionTestResult.Pass;
        }

        static bool CklfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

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

        // Ends what the Sim does and empties his hand.
        static IEnumerable<string> CklfFree(Sim s, string what)
        {
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in CklfRest(what, 4)) yield return w;
            if (s.GetObjectInRightHand() == null && s.InteractionQueue.Count == 0) yield break;
            s.SetObjectToReset();
            foreach (string w in CklfRest(what, 4)) yield return w;
        }

        static void CklfSkill(Sim s, int level)
        {
            Skill k = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            if (k == null) k = s.SkillManager.AddElement(SkillNames.Cooking);
            if (k.SkillLevel < level) k.ForceSkillLevelUp(level);
            if (k.SkillLevel < level) throw new McpException("setup: the cooking skill stays at " + k.SkillLevel);
        }

        static void CklfTrait(Sim s, TraitNames t)
        {
            if (s.HasTrait(t)) return;
            s.TraitManager.AddHiddenElement(t);
            sCklfBack.Add(delegate { if (!s.HasBeenDestroyed) s.TraitManager.RemoveElement(t); });
            if (!s.HasTrait(t)) throw new McpException("setup: the trait " + t + " did not stick");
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

        // The finished dish: of this recipe, made since the list was taken. It may be in the Sim's hand or put down.
        static ServingContainer CklfDish(Recipe r, List<ServingContainer> before)
        {
            foreach (ServingContainer d in Sims3.Gameplay.Queries.GetObjects<ServingContainer>())
                if (!d.HasBeenDestroyed && !before.Contains(d) && d.CookingProcess != null && d.CookingProcess.Recipe == r) return CklfOwn(d, "dish");
            throw new McpException("the order ended without a dish");
        }

        // ---- wetpileowner --------------------------------------------------------------------------------------------------

        // A public lot without a dryer of its own gets a washer and a dryer. Control: somebody else tosses the clothes on the floor, where EA
        // notes the owner itself. Case: EA's order "dry clothes"; while the Sim empties the washer the dryer is taken, so that he puts the
        // wet pile on the floor (EA's own way). Then the dryer is free again and he is asked to go on.
        static IEnumerable<string> CklfPileRun()
        {
            foreach (string w in CklfRest("setup: the last run's things go", 2)) yield return w;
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
            FrspStand(other, washer.Position + washer.ForwardVector * 2f);
            foreach (string w in CklfRest("setup: washer and dryer stand", 3)) yield return w;

            CklfMark();
            CklfWash(washer, me);
            InteractionInstance i = CklfOrder(CklfDef(typeof(WashingMachine).GetNestedType("TossClothesOnFloor", kCklfAll)), washer, other);
            foreach (string w in CklfUntil("control: another Sim tosses the clothes on the floor", 60, delegate { return CklfPileOf(i) != null || !CklfQueued(other, i); })) yield return w;
            ClothingPileWet pile = CklfPileOf(i);
            if (pile == null) throw new McpException("the order ended before the washer was emptied");
            CklfOwn(pile, "pile");
            foreach (string w in CklfUntil("control: the clothes land on the floor", 60, delegate { return !CklfQueued(other, i); })) yield return w;
            CklfControl("tossed clothes belong to the washer's owner", !pile.HasBeenDestroyed && pile.LaundryOwnerId == me);
            foreach (string w in CklfFree(other, "control: done")) yield return w;
            CklfDestroy(pile);
            FrspStand(s, washer.Position + washer.ForwardVector * 2f);
            foreach (string w in CklfRest("control: done", 3)) yield return w;

            CklfMark();
            for (int k = 0; k < (kin == null ? 1 : 2); k++)
            {
                string whose = k == 0 ? "his own wash" : "his family's wash";
                CklfWash(washer, k == 0 ? me : kin.SimDescription.SimDescriptionId);
                CklfDryer(dryer, Dryer.DryerState.Empty);
                i = CklfOrder(WashingMachine.DryClothesInDryer.Singleton, washer, s);
                InteractionInstance now = i;
                foreach (string w in CklfUntil(whose + ": to the washer", 60, delegate { return CklfPileOf(now) != null || !CklfQueued(s, now); })) yield return w;
                ClothingPileWet p = CklfPileOf(now);
                if (p == null) throw new McpException("the order ended before the washer was emptied");
                CklfOwn(p, "pile");
                CklfDryer(dryer, Dryer.DryerState.Running);
                foreach (string w in CklfUntil(whose + ": the dryer is taken, down with the clothes", 60, delegate { return !CklfQueued(s, now); })) yield return w;
                if (p.HasBeenDestroyed || p.Parent != null || s.GetObjectInRightHand() != null) throw new McpException("setup: the wet clothes are not on the floor");
                CklfDryer(dryer, Dryer.DryerState.Empty);
                bool may = CklfAllowed(ClothingPileWet.DryClothesInDryer.Singleton, p, s, false);
                sCklfWhat += (k == 0 ? "" : "; ") + whose + " on the floor: the pile is " + (p.LaundryOwnerId == me ? "his" : p.LaundryOwnerId == 0 ? "nobody's" : "another Sim's") + ", he " + (may ? "may go on" : "can't go on");
                if (may && p.LaundryOwnerId == me) sCklfGood = true; else sCklfBug = true;
                if (CklfAllowed(ClothingPileWet.DryClothesInDryer.Singleton, p, other, false)) throw new McpException("control failed: a stranger may take the pile");
                if (may && (k == 1 || kin == null))
                {
                    CklfOrder(ClothingPileWet.DryClothesInDryer.Singleton, p, s);
                    foreach (string w in CklfUntil(whose + ": into the dryer", 90, delegate { return dryer.CurDryerState != Dryer.DryerState.Empty; })) yield return w;
                    sCklfWhat += " and dries it";
                }
                foreach (string w in CklfFree(s, whose + ": done")) yield return w;
                CklfDestroy(p);
                foreach (string w in CklfRest(whose + ": done", 2)) yield return w;
            }
            CklfTake();
        }

        static Sim CklfRelative(Sim s)
        {
            foreach (Sim x in s.Household.Sims) if (x != s && x.IsHuman) return x;
            return null;
        }

        static ClothingPileWet CklfPileOf(InteractionInstance i)
        {
            for (Type t = i.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField("mClothingPile", kCklfAll | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(i) as ClothingPileWet;
            }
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

        // A cheese plate with nothing left to cut: EA's order at the cutting board makes the dish at once. Control: the same Sim without the trait.
        static IEnumerable<string> CklfBoardRun()
        {
            foreach (string w in CklfRest("setup: the last run's things go", 2)) yield return w;
            Recipe r;
            if (!Recipe.NameToRecipeHash.TryGetValue("CheesePlate", out r)) throw new McpException("setup: no recipe CheesePlate");
            Sim s = CklfPick(delegate (Sim x) { return !x.HasTrait(TraitNames.BornToCook) && !x.HasTrait(TraitNames.NaturalCook) && !x.HasTrait(TraitNames.Perfectionist); });
            CklfSkill(s, r.CookingSkillLevelRequired);
            GameCounter counter = CklfMake<GameCounter>(0u, 0x5F3, 0x1128, 0x112F);
            FrspPlace(counter, s.Position, true);
            counter.AddToWorld();
            BuyModePlaced(counter);
            FrspStand(s, counter.Position + counter.ForwardVector * 2f);
            foreach (string w in CklfRest("setup: the counter stands", 3)) yield return w;
            int[] points = new int[2];
            for (int k = 0; k < 2; k++)
            {
                string what = k == 0 ? "control: a cook without the trait" : "a cook with Born To Cook";
                if (k == 1) CklfTrait(s, TraitNames.BornToCook);
                CuttingBoard board = CklfOwn(GlobalFunctions.CreateObjectOutOfWorld("CuttingBoard") as CuttingBoard, "cutting board");
                board.CookingProcess = CklfProcess(r, board, s, counter.LotCurrent);
                board.CookingProcess.RemainingCookingProcess = null;
                board.PrepStepIndex = r.CuttingBoardPrepSteps.Count;
                board.Counter = counter;
                board.ParentToSlot(counter, Cabinetry.kContainmentSlotFoodPrepBase);  // a straight counter: EA maps this slot to itself
                yield return what + ": the board is on the counter";
                if (board.Parent != counter) throw new McpException("setup: the board is not on the counter");
                List<ServingContainer> before = new List<ServingContainer>(Sims3.Gameplay.Queries.GetObjects<ServingContainer>());
                CklfMark();
                InteractionInstance i = CklfOrder(CklfDef(CklfCookType("CuttingBoard_Prepare")), board, s);
                foreach (string w in CklfUntil(what + ": at the board", 60, delegate { return board.HasBeenDestroyed || !CklfQueued(s, i); })) yield return w;
                ServingContainer dish = CklfDish(r, before);
                bool mark = dish.CookingProcess.BornToCookEnhanced;
                points[k] = dish.CookingProcess.FoodPoints;
                if (k == 0) CklfControl("no trait, no mark", !mark);
                else
                {
                    CklfTake();
                    if (mark && points[1] > points[0]) sCklfGood = true; else sCklfBug = true;
                    sCklfWhat = "cheese plate of a Sim with Born To Cook " + (mark ? "has" : "lacks") + " the mark, food points " + points[1] + ", without the trait " + points[0];
                }
                foreach (string w in CklfFree(s, what + ": done")) yield return w;
                CklfDestroy(dish);
                foreach (string w in CklfRest(what + ": done", 2)) yield return w;
            }
        }

        // ---- stovetakeoff --------------------------------------------------------------------------------------------------

        // Done food in a pot on a stove, cooked by a Sim who can, and one who lacks the skill. First pot: the cook is noted by the way the food
        // went into the pot. Second pot: nobody knows the cook.
        static IEnumerable<string> CklfStoveRun()
        {
            foreach (string w in CklfRest("setup: the last run's things go", 2)) yield return w;
            Recipe r = null;
            foreach (Recipe x in Recipe.Recipes)
                if (x != null && !x.IsSnack && !x.IsPetFood && x.CanMakeGroupServing && x.CookingSkillLevelRequired >= 3 && x.ModelsAndMaterials != null && x.ModelsAndMaterials.PotMaterials != null
                    && x.ModelsAndMaterials.PotMaterials.Count >= 3 && !string.IsNullOrEmpty(x.ModelsAndMaterials.PotMaterial_Uncooked) && !string.IsNullOrEmpty(x.ModelsAndMaterials.PotMaterial_Cooked)
                    && (r == null || x.CookingSkillLevelRequired < r.CookingSkillLevelRequired)) r = x;
            if (r == null) throw new McpException("setup: no recipe for the pot that needs skill 3 or more");
            Sim taker = CklfPick(delegate (Sim x) { return x.SkillManager.GetSkillLevel(SkillNames.Cooking) < r.CookingSkillLevelRequired; });
            Sim cook = CklfPick(null);
            CklfSkill(cook, r.CookingSkillLevelRequired);
            CklfTrait(cook, TraitNames.NaturalCook);  // EA rolls no burning and no fire for such a cook
            Stove stove = CklfMake<Stove>(0u, 0x919);
            FrspPlace(stove, taker.Position, true);
            stove.AddToWorld();
            BuyModePlaced(stove);
            FrspStand(taker, stove.Position + stove.ForwardVector * 2f);
            FrspStand(cook, stove.Position + stove.ForwardVector * 4f);
            foreach (string w in CklfRest("setup: the stove stands", 3)) yield return w;
            InteractionDefinition def = CklfDef(CklfCookType("Pot_CookOnStove"));
            ulong cookId = cook.SimDescription.SimDescriptionId;

            Pot pot = CklfPot(stove, r, cook, true);
            CookingProcess p = pot.CookingProcess;
            ulong noted = p.PreparerId;
            yield return "controls: the pot is on the stove";
            if (pot.Parent != stove) throw new McpException("setup: the pot is not on the stove");
            CklfMark();
            p.CookTimeLeftMinutes = 5f;
            CklfControl("food still cooking is refused", !CklfAllowed(def, pot, taker, false));
            p.CookTimeLeftMinutes = 0f;
            CklfControl("never of a Sim's own accord", !CklfAllowed(def, pot, taker, true));
            CklfSet(p, typeof(CookingProcess), "mPreparerId", taker.SimDescription.SimDescriptionId);
            CklfControl("the Sim's own dish keeps EA's test", !CklfAllowed(def, pot, taker, false));
            CklfSet(p, typeof(CookingProcess), "mPreparerId", noted);
            CklfControl("the cook may take it off", CklfAllowed(def, pot, cook, false));
            if (noted == cookId)  // the fix knows the cook: his order on the pot comes first
            {
                CklfOrder(def, pot, cook);
                bool refused = !CklfAllowed(def, pot, taker, false);
                cook.InteractionQueue.CancelAllInteractions();
                CklfControl("the cook's own order comes first", refused);
                foreach (string w in CklfFree(cook, "controls: done")) yield return w;
                if (pot.HasBeenDestroyed || pot.Parent != stove || stove.InUse) throw new McpException("setup: the pot is gone after the cook's cancelled order");
            }

            CklfMark();
            for (int k = 0; k < 2; k++)
            {
                string what = k == 0 ? "food of a known cook" : "food of an unknown cook";
                if (k == 1)
                {
                    CklfDestroy(pot);
                    foreach (string w in CklfRest(what, 2)) yield return w;
                    pot = CklfPot(stove, r, cook, false);
                    yield return what + ": the pot is on the stove";
                }
                bool may = CklfAllowed(def, pot, taker, false);
                sCklfWhat += (k == 0 ? "recipe for skill " + r.CookingSkillLevelRequired + "; " : "; ") + what + ": " + (may ? "taken off" : "refused");
                if (!may) { sCklfBug = true; continue; }
                int c0 = CklfCooked(cook, r), t0 = CklfCooked(taker, r);
                List<ServingContainer> before = new List<ServingContainer>(Sims3.Gameplay.Queries.GetObjects<ServingContainer>());
                Pot on = pot;
                InteractionInstance i = CklfOrder(def, pot, taker);
                foreach (string w in CklfUntil(what + ": to the stove", 90, delegate { return on.HasBeenDestroyed || !CklfQueued(taker, i); })) yield return w;
                ServingContainer dish = CklfDish(r, before);
                int c = CklfCooked(cook, r) - c0, t = CklfCooked(taker, r) - t0;
                ulong by = dish.CookingProcess.PreparerId;
                bool ok = k == 0 ? noted == cookId && by == cookId && c == 1 && t == 0 : by == 0 && c == 0 && t == 0;
                sCklfWhat += ", dish of " + (by == cookId ? "the cook" : by == 0 ? "nobody" : "somebody else") + ", points " + dish.CookingProcess.FoodPoints + ", recipe count cook +" + c + " taker +" + t;
                if (ok) sCklfGood = true; else sCklfBug = true;
                foreach (string w in CklfFree(taker, what + ": done")) yield return w;
                CklfDestroy(dish);
                foreach (string w in CklfRest(what + ": done", 2)) yield return w;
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
