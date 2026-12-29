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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.ChildrenObjects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9602 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot with a grown Sim of the household. The end of an action is run through EA's own queue without the action
    // itself, so each step takes seconds; undo puts everything back.
    public static partial class Handlers
    {
        static void RegisterForceChoreFollow()
        {
            Dispatcher.Register("cleanround_force", delegate (Args a) { return FchwRun(a, 0); });
            Dispatcher.Register("laundryfollow_force", delegate (Args a) { return FchwRun(a, 1); });
            Dispatcher.Register("leftoversaway_force", delegate (Args a) { return FchwRun(a, 2); });
            Dispatcher.Register("emptypotty_force", delegate (Args a) { return FchwRun(a, 3); });
            Dispatcher.Register("emptybin_force", delegate (Args a) { return FchwRun(a, 4); });
        }

        static readonly string[] kFchwSwitch = { "cleanround", "laundryfollow", "leftoversaway", "emptypotty", "emptybin" };
        static readonly int[] kFchwWould = { 83100, 83103, 83106, 83109, 83112 };
        const BindingFlags kFchwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFchwBase;
        static bool sFchwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FchwPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FchwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFchwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFchwMade = new List<GameObject>();
        delegate void FchwVoidFn();
        static object FchwGet(object o, Type t, string f) { return t.GetField(f, kFchwAll).GetValue(o); }
        static void FchwSet(object o, Type t, string f, object v) { t.GetField(f, kFchwAll).SetValue(o, v); }
        static Delegate FchwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFchwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FchwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFchwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFchwKids = new List<Sim>();
        static Sim FchwKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFchwKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FchwKidsAway()
        {
            foreach (Sim s in sFchwKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFchwKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFchwHeld = new List<Sim>();
        static Sim FchwGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFchwSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FchwTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFchwHeld.Add(s); }
                return s;
            }
            Sim n = FchwPick(sFchwSims);
            FchwTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFchwHeld.Add(n); }
            return n;
        }

        static void FchwTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FchwLetGo()
        {
            foreach (Sim s in sFchwHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFchwHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FchwHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFchwSims = new Sim[2];
        static GameObject sFchwA, sFchwB;
        static object sFchwState;
        static int sFchwUnits;
        static bool sFchwBug;
        static string sFchwWhat;

        static bool FchwFit(GameObject o) { return (o is Toilet || o is Sink || o is Shower || o is Bathtub) && !o.InUse && o.IsCleanable && (o.Repairable == null || !o.Repairable.Broken); }

        // A grown Sim of the household without needs, not a Slob or Couch Potato, next to this place; his own choices are off.
        static void FchwReady(Vector3 near)
        {
            foreach (Sim s in Household.ActiveHousehold.LotHome.GetSims())
                foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            sFchwSims[0] = FchwGrown(near, false);
            foreach (Sim s in Household.ActiveHousehold.LotHome.GetSims())  // nobody else cleans, eats or uses the potty meanwhile
            {
                if (s == sFchwSims[0] || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.BuffManager.RemoveElement(BuffNames.Hungry); s.BuffManager.RemoveElement(BuffNames.VeryHungry); s.BuffManager.RemoveElement(BuffNames.Starving);
                s.Autonomy.IncrementAutonomyDisabled(); sFchwHeld.Add(s);
            }
            sFchwSims[0].BuffManager.RemoveAllElements();  // he may come from outside, cold or hungry
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (sFchwSims[0].Motives.HasMotive(k)) sFchwSims[0].Motives.SetMax(k);
            if (sFchwSims[0].Motives.HasMotive(CommodityKind.Temperature)) sFchwSims[0].Motives.SetValue(CommodityKind.Temperature, 0f);
            if (!sFchwSims[0].IsSelectable || sFchwSims[0].HasTrait(TraitNames.Slob) || sFchwSims[0].HasTrait(TraitNames.CouchPotato)) throw new McpException("the household has no grown Sim for this test (not a Slob or Couch Potato)");
        }

        static InteractionInstance FchwWalk() { return Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, sFchwSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true); }

        // The end of an action as EA's queue runs it, without the action: into the queue, and out of it with success.
        static void FchwEndOf(InteractionInstance i)
        {
            Sim s = sFchwSims[0];
            InteractionQueue q = s.InteractionQueue;
            if (q.Count != 0) { q.CancelAllInteractions(); throw new McpException("the Sim is still busy"); }
            s.ClearExitReasons();
            ((List<InteractionInstance>)FchwGet(q, typeof(InteractionQueue), "mInteractionList")).Add(i);
            s.Autonomy.DecrementAutonomyDisabled();
            sFchwWhy = FchwWhy(s);
            try { q.DeQueue(true); }
            finally { s.Autonomy.IncrementAutonomyDisabled(); }
        }

        // What the mod asks before it adds a chore, at the moment the action ends: goes into the answer of the trigger.
        static string sFchwWhy;
        static object FchwMod(string name, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFchwAll) : null;
                if (m != null) return m.Invoke(null, args);  // the mod's own rules, never hooked
            }
            return "no " + name;
        }
        static string FchwWhy(Sim s)
        {
            string w = s.FullName + ": at home " + (s.LotCurrent != null && s.LotCurrent == s.LotHome) + ", own choices " + AutonomyRestrictions.IsAnyAutonomyEnabled(s) + ", need " + FchwMod("UrgentNeed", s) + ", exit reason " + s.ExitReason + ", moodlets";
            foreach (BuffInstance b in s.BuffManager.List) w += " " + b.Guid;
            foreach (GameObject o in new GameObject[] { sFchwA, sFchwB }) if (o != null) w += "; " + o.GetType().Name + " in use " + o.InUse + ", blocked " + o.IsBlocked + ", room " + o.RoomId;
            ServingContainerGroup g = sFchwA as ServingContainerGroup;
            if (g != null) w += ", can be put away " + ServingContainer.PutAwayLeftovers.CanContainerBePutAway(g) + " (food left " + g.HasFoodLeft() + ", step " + (g.CookingProcess == null ? "-" : g.CookingProcess.CurrentStep.ToString()) + ", spoiled " + g.IsSpoiled + "), wanted " + FchwMod("ChfWanted", g.LotCurrent, s.Household, false);
            if (g != null) w += ", put away as his own choice: " + FchwTest(ServingContainer.PutAwayLeftovers.Singleton.CreateInstance(g, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
            return w;
        }

        // Each step of the mod's own way, for a result nobody expected.
        static string FchwParts(InteractionInstance wash, int[] before)
        {
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            string w = wash.GetType().FullName + ", counters";
            for (int k = 83100; k <= 83114; k++) if (c[k] != before[k]) w += " " + k + "+" + (c[k] - before[k]);
            Sim s = sFchwSims[0];
            FchwMod("ChfNotePlate", s, s.ObjectId.Value, wash, true, false);
            object plates = null, plate = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) plates = t.GetField("sChfPlates", kFchwAll).GetValue(null); }
            System.Collections.IDictionary d = (System.Collections.IDictionary)plates;
            if (d.Contains(s.ObjectId.Value)) { plate = d[s.ObjectId.Value]; d.Remove(s.ObjectId.Value); }
            if (plate == null) return w + "; the plate is not noted";
            w += "; plate room " + plate.GetType().GetField("Room").GetValue(plate) + ", same lot " + (plate.GetType().GetField("Lot").GetValue(plate) == s.LotCurrent) + ", groups there";
            foreach (ServingContainerGroup g in s.LotCurrent.GetObjects<ServingContainerGroup>()) w += " " + g.GetType().Name + "/" + g.RoomId + "/" + (g.Parent == null ? "-" : g.Parent.GetType().Name);
            return w + "; next by itself " + FchwMod("ChfFoodNext", s, plate);
        }

        static string FchwTest(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback c = null;
            return i.InteractionDefinition.Test(ref p, ref c).ToString();
        }

        static object FchwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFchwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FchwUndo(); sFchwSet = true; FchwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFchwSet; FchwUndo(); return r; }
            if (!sFchwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 83114) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFchwBase = (int[])c.Clone(); sFchwWhy = null; FchwTrigger(part, r); r["why"] = sFchwWhy; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFchwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFchwWould[part];
            int would = c[ws] - sFchwBase[ws], fixd = c[ws + 1] - sFchwBase[ws + 1], err = c[ws + 2] - sFchwBase[ws + 2];
            bool bug;
            string detail = FchwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FchwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFchwSwitch[part];
            switch (sw)
            {
                case "cleanround":
                {
                    // two things to clean in one room of the home lot
                    foreach (GameObject a in Household.ActiveHousehold.LotHome.GetObjects<GameObject>())
                    {
                        if (sFchwB != null) break;
                        if (a.RoomId == 0 || !FchwFit(a)) continue;
                        foreach (GameObject b in Household.ActiveHousehold.LotHome.GetObjects<GameObject>())
                            if (b != a && b.RoomId == a.RoomId && FchwFit(b)) { sFchwA = a; sFchwB = b; break; }
                    }
                    if (sFchwB == null) throw new McpException("cleanround_force: no room with two things to clean on the home lot");
                    sFchwA.Cleanable.ForceDirty(); sFchwB.Cleanable.ForceDirty();
                    FchwReady(sFchwA.Position);
                    break;
                }
                case "laundryfollow":
                {
                    WashingMachine w = FchwHome<WashingMachine>();
                    Dryer d = FchwHome<Dryer>();
                    if (d.CurDryerState != Dryer.DryerState.Empty) throw new McpException("laundryfollow_force: the dryer is not empty");
                    sFchwA = w;
                    FchwReady(w.Position);
                    sFchwState = FchwGet(w, typeof(WashingMachine), "mWashState");
                    sFchwB = d;
                    break;
                }
                case "leftoversaway":
                {
                    Fridge f = FchwHome<Fridge>();
                    Recipe dish = null;
                    foreach (Recipe d in Recipe.Recipes) if (d.CanMakeSingleServing && d.CanMakeGroupServing && !d.IsSnack && !d.IsPetFood) { dish = d; break; }
                    sFchwA = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Neutral) as GameObject;
                    sFchwB = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Neutral) as GameObject;
                    if (sFchwA == null || sFchwB == null) throw new McpException("leftoversaway_force: no dishes");
                    sFchwMade.Add(sFchwA); sFchwMade.Add(sFchwB);
                    FchwTo(sFchwA, f.Position); sFchwA.AddToWorld();
                    FchwTo(sFchwB, f.Position); sFchwB.AddToWorld();
                    if (sFchwA.RoomId != sFchwB.RoomId) throw new McpException("leftoversaway_force: the plate and the platter are in two rooms");
                    FchwSet(sFchwB, typeof(ServingContainerSingle), "FoodUnitsLeft", 0);  // his own plate is empty
                    FchwReady(f.Position);
                    break;
                }
                case "emptypotty":
                {
                    PottyChair c = FchwHome<PottyChair>();
                    sFchwA = c;
                    FchwReady(c.Position);
                    FchwKid(CASAgeGenderFlags.Toddler, c.Position);
                    FchwSet(c, typeof(PottyChair), "mVolume", 1);
                    break;
                }
                case "emptybin":
                {
                    TrashcanIndoor b = FchwHome<TrashcanIndoor>();
                    sFchwA = b;
                    sFchwUnits = b.TrashUnitsUsed;
                    b.TrashUnitsUsed = b.TrashUnitCapacity;
                    if (!b.IsCanFull()) throw new McpException("emptybin_force: the bin cannot be full");
                    FchwReady(b.Position);
                    break;
                }
            }
        }

        static void FchwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFchwSwitch[part];
            switch (sw)
            {
                case "cleanround":
                {
                    Type t = sFchwA is Toilet ? typeof(Toilet.Clean) : sFchwA is Sink ? typeof(Sink.CleanSink) : sFchwA is Shower ? typeof(Shower.CleanShower) : typeof(Bathtub.CleanBathtub);
                    InteractionInstance order = FchwMake(t, sFchwA, sFchwSims[0]);
                    sFchwA.Cleanable.ForceClean();
                    sFchwB.Cleanable.ForceDirty();  // still, a few seconds after the setup

                    int before = sFchwSims[0].InteractionQueue.Count;
                    FchwEndOf(order);  // the order has just ended well
                    InteractionInstance next = sFchwSims[0].InteractionQueue.GetHeadInteraction();
                    sFchwBug = next == null || !(next.InteractionDefinition is Sims3.Gameplay.ObjectComponents.CleanableComponent.INeatUsableWhileObjectIsDirty && next.Target is GameObject && ((GameObject)next.Target).RoomId == sFchwA.RoomId || next.Target == Terrain.Singleton);
                    sFchwWhat = "after one order to clean the Sim leaves the rest of the room dirty " + sFchwBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchwSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "laundryfollow":
                {
                    // in one step with the end of the order: another Sim of the house may take the wash out by himself
                    if (((Dryer)sFchwB).CurDryerState != Dryer.DryerState.Empty) throw new McpException("laundryfollow_force: the dryer is not empty");
                    FchwSet(sFchwA, typeof(WashingMachine), "mWashState", Enum.Parse(sFchwState.GetType(), "HasCleanLaundry"));  // the wash is done
                    FchwSet(sFchwA, typeof(WashingMachine), "mWashCycleOwnerId", sFchwSims[0].SimDescription.SimDescriptionId);  // he had started it
                    FchwEndOf(FchwWalk());  // the order has just ended well
                    InteractionInstance next = sFchwSims[0].InteractionQueue.GetHeadInteraction();
                    sFchwBug = next == null || !(next is WashingMachine.DryClothesInDryer || next is WashingMachine.DryClothesOnClothesline);
                    sFchwWhat = "the wash that the Sim started stays wet in the washer " + sFchwBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchwSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "leftoversaway":
                {
                    int before = sFchwSims[0].InteractionQueue.Count;
                    // EA's own definition: a mod may have put its own class behind the Singleton
                    InteractionDefinition eaWash = (InteractionDefinition)Activator.CreateInstance(typeof(ServingContainer.ServingContainer_CleanUp).GetNestedType("Definition", kFchwAll), true);
                    InteractionInstance wash = eaWash.CreateInstance(sFchwB, sFchwSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    int[] c0 = (int[])((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters")).Clone();
                    FchwEndOf(wash);  // the order has just ended well
                    r["parts"] = FchwParts(wash, c0);
                    InteractionInstance next = sFchwSims[0].InteractionQueue.GetHeadInteraction();
                    sFchwBug = next == null || !(next is ServingContainer.PutAwayLeftovers);
                    sFchwWhat = "the platter with good food is left to spoil " + sFchwBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchwSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "emptypotty":
                {
                    Type train = typeof(PottyChair).GetNestedType("PottyTrain", kFchwAll), def = train.GetNestedType("Definition", kFchwAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, new object[] { sFchwA, "Ts3Agent", new string[0] });
                    InteractionInstance order = d.CreateInstance(sFchwKids[0], sFchwSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);

                    int before = sFchwSims[0].InteractionQueue.Count;
                    sFchwSims[0].SetPosition(sFchwA.Position);  // next to it there may be another room or the street
                    FchwEndOf(order);  // the order has just ended well
                    InteractionInstance next = sFchwSims[0].InteractionQueue.GetHeadInteraction();
                    sFchwBug = next == null || !(next.Target == sFchwA);
                    sFchwWhat = "after potty training the chair stays full " + sFchwBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchwSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "emptybin":
                {
                    Trashcan.FindBestTrashCan(sFchwSims[0], new List<Trashcan>());  // the walk with the rubbish passes the full bin
                    int before = sFchwSims[0].InteractionQueue.Count;
                    FchwEndOf(FchwWalk());  // the order has just ended well
                    InteractionInstance next = sFchwSims[0].InteractionQueue.GetHeadInteraction();
                    sFchwBug = next == null || !(next is TrashcanIndoor.EmptyTrash);
                    sFchwWhat = "the full bin stays full " + sFchwBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchwSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static string FchwRead(int part, out bool bug)
        {
            bug = sFchwBug;
            return sFchwWhat;
        }

        static void FchwUndo()
        {
            FchwLetGo();
            FchwKidsAway();
            if (sFchwState != null && sFchwA is WashingMachine) { ((Dryer)sFchwB).TakeClothes(false, 0uL); FchwSet(sFchwA, typeof(WashingMachine), "mWashState", sFchwState); FchwSet(sFchwA, typeof(WashingMachine), "mWashCycleOwnerId", 0uL); }
            else if (sFchwA is TrashcanIndoor && !sFchwA.HasBeenDestroyed) ((TrashcanIndoor)sFchwA).TrashUnitsUsed = sFchwUnits;
            else if (sFchwA is PottyChair) FchwSet(sFchwA, typeof(PottyChair), "mVolume", 0);
            else foreach (GameObject o in new GameObject[] { sFchwA, sFchwB }) if (o != null && !o.HasBeenDestroyed && FchwFit(o)) o.Cleanable.ForceClean();
            foreach (GameObject o in sFchwMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFchwMade.Clear();
            sFchwSims[0] = null; sFchwA = sFchwB = null; sFchwState = null; sFchwWhat = null; sFchwBug = false;
            sFchwSet = false; sFchwBase = null;
        }
    }
}
