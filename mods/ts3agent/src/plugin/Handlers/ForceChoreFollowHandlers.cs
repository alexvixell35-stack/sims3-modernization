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
            Dispatcher.Register("cleanround_force", delegate (Args a) { return FchRun(a, 0); });
            Dispatcher.Register("laundryfollow_force", delegate (Args a) { return FchRun(a, 1); });
            Dispatcher.Register("leftoversaway_force", delegate (Args a) { return FchRun(a, 2); });
            Dispatcher.Register("emptypotty_force", delegate (Args a) { return FchRun(a, 3); });
            Dispatcher.Register("emptybin_force", delegate (Args a) { return FchRun(a, 4); });
        }

        static readonly string[] kFchSwitch = { "cleanround", "laundryfollow", "leftoversaway", "emptypotty", "emptybin" };
        static readonly int[] kFchWould = { 83100, 83103, 83106, 83109, 83112 };
        const BindingFlags kFchAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFchBase;
        static bool sFchSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FchPick(params Sim[] not)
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
        static T FchObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFchMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFchMade = new List<GameObject>();
        delegate void FchVoidFn();
        static object FchGet(object o, Type t, string f) { return t.GetField(f, kFchAll).GetValue(o); }
        static void FchSet(object o, Type t, string f, object v) { t.GetField(f, kFchAll).SetValue(o, v); }
        static Delegate FchFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFchAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FchMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFchAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFchKids = new List<Sim>();
        static Sim FchKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFchKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FchKidsAway()
        {
            foreach (Sim s in sFchKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFchKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFchHeld = new List<Sim>();
        static Sim FchGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFchSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FchTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFchHeld.Add(s); }
                return s;
            }
            Sim n = FchPick(sFchSims);
            FchTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFchHeld.Add(n); }
            return n;
        }

        static void FchTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FchLetGo()
        {
            foreach (Sim s in sFchHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFchHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FchHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFchSims = new Sim[2];
        static GameObject sFchA, sFchB;
        static object sFchState;
        static int sFchUnits;
        static bool sFchBug;
        static string sFchWhat;

        static bool FchFit(GameObject o) { return (o is Toilet || o is Sink || o is Shower || o is Bathtub) && !o.InUse && o.IsCleanable && (o.Repairable == null || !o.Repairable.Broken); }

        // A grown Sim of the household without needs, not a Slob or Couch Potato, next to this place; his own choices are off.
        static void FchReady(Vector3 near)
        {
            foreach (Sim s in Household.ActiveHousehold.LotHome.GetSims())
                foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            sFchSims[0] = FchGrown(near, false);
            if (!sFchSims[0].IsSelectable || sFchSims[0].HasTrait(TraitNames.Slob) || sFchSims[0].HasTrait(TraitNames.CouchPotato)) throw new McpException("the household has no grown Sim for this test (not a Slob or Couch Potato)");
        }

        static InteractionInstance FchWalk() { return Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, sFchSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true); }

        // The end of an action as EA's queue runs it, without the action: into the queue, and out of it with success.
        static void FchEndOf(InteractionInstance i)
        {
            Sim s = sFchSims[0];
            InteractionQueue q = s.InteractionQueue;
            if (q.Count != 0) throw new McpException("the Sim is busy");
            s.ClearExitReasons();
            ((List<InteractionInstance>)FchGet(q, typeof(InteractionQueue), "mInteractionList")).Add(i);
            s.Autonomy.DecrementAutonomyDisabled();
            try { q.DeQueue(true); }
            finally { s.Autonomy.IncrementAutonomyDisabled(); }
        }

        static object FchRun(Args a, int part)
        {
            RequireLive();
            string sw = kFchSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FchUndo(); sFchSet = true; FchSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFchSet; FchUndo(); return r; }
            if (!sFchSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 83114) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFchBase = (int[])c.Clone(); FchTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFchBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFchWould[part];
            int would = c[ws] - sFchBase[ws], fixd = c[ws + 1] - sFchBase[ws + 1], err = c[ws + 2] - sFchBase[ws + 2];
            bool bug;
            string detail = FchRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FchSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFchSwitch[part];
            switch (sw)
            {
                case "cleanround":
                {
                    // two things to clean in one room of the home lot
                    foreach (GameObject a in Household.ActiveHousehold.LotHome.GetObjects<GameObject>())
                    {
                        if (sFchB != null) break;
                        if (a.RoomId == 0 || !FchFit(a)) continue;
                        foreach (GameObject b in Household.ActiveHousehold.LotHome.GetObjects<GameObject>())
                            if (b != a && b.RoomId == a.RoomId && FchFit(b)) { sFchA = a; sFchB = b; break; }
                    }
                    if (sFchB == null) throw new McpException("cleanround_force: no room with two things to clean on the home lot");
                    sFchA.Cleanable.ForceDirty(); sFchB.Cleanable.ForceDirty();
                    FchReady(sFchA.Position);
                    break;
                }
                case "laundryfollow":
                {
                    WashingMachine w = FchHome<WashingMachine>();
                    Dryer d = FchHome<Dryer>();
                    if (d.CurDryerState != Dryer.DryerState.Empty) throw new McpException("laundryfollow_force: the dryer is not empty");
                    sFchA = w;
                    FchReady(w.Position);
                    sFchState = FchGet(w, typeof(WashingMachine), "mWashState");
                    FchSet(w, typeof(WashingMachine), "mWashState", Enum.Parse(sFchState.GetType(), "HasCleanLaundry"));  // the wash is done
                    FchSet(w, typeof(WashingMachine), "mWashCycleOwnerId", sFchSims[0].SimDescription.SimDescriptionId);  // he had started it
                    break;
                }
                case "leftoversaway":
                {
                    Fridge f = FchHome<Fridge>();
                    Recipe dish = null;
                    foreach (Recipe d in Recipe.Recipes) if (d.CanMakeSingleServing && d.CanMakeGroupServing && !d.IsSnack && !d.IsPetFood) { dish = d; break; }
                    sFchA = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Neutral) as GameObject;
                    sFchB = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Neutral) as GameObject;
                    if (sFchA == null || sFchB == null) throw new McpException("leftoversaway_force: no dishes");
                    sFchMade.Add(sFchA); sFchMade.Add(sFchB);
                    FchTo(sFchA, f.Position); sFchA.AddToWorld();
                    FchTo(sFchB, f.Position); sFchB.AddToWorld();
                    if (sFchA.RoomId != sFchB.RoomId) throw new McpException("leftoversaway_force: the plate and the platter are in two rooms");
                    FchSet(sFchB, typeof(ServingContainerSingle), "FoodUnitsLeft", 0);  // his own plate is empty
                    FchReady(f.Position);
                    break;
                }
                case "emptypotty":
                {
                    PottyChair c = FchHome<PottyChair>();
                    sFchA = c;
                    FchReady(c.Position);
                    FchKid(CASAgeGenderFlags.Toddler, c.Position);
                    FchSet(c, typeof(PottyChair), "mVolume", 1);
                    break;
                }
                case "emptybin":
                {
                    TrashcanIndoor b = FchHome<TrashcanIndoor>();
                    sFchA = b;
                    sFchUnits = b.TrashUnitsUsed;
                    b.TrashUnitsUsed = b.TrashUnitCapacity;
                    if (!b.IsCanFull()) throw new McpException("emptybin_force: the bin cannot be full");
                    FchReady(b.Position);
                    break;
                }
            }
        }

        static void FchTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFchSwitch[part];
            switch (sw)
            {
                case "cleanround":
                {
                    Type t = sFchA is Toilet ? typeof(Toilet.Clean) : sFchA is Sink ? typeof(Sink.CleanSink) : sFchA is Shower ? typeof(Shower.CleanShower) : typeof(Bathtub.CleanBathtub);
                    InteractionInstance order = FchMake(t, sFchA, sFchSims[0]);
                    sFchA.Cleanable.ForceClean();

                    int before = sFchSims[0].InteractionQueue.Count;
                    FchEndOf(order);  // the order has just ended well
                    InteractionInstance next = sFchSims[0].InteractionQueue.GetHeadInteraction();
                    sFchBug = next == null || !(next.InteractionDefinition is Sims3.Gameplay.ObjectComponents.CleanableComponent.INeatUsableWhileObjectIsDirty && next.Target is GameObject && ((GameObject)next.Target).RoomId == sFchA.RoomId || next.Target == Terrain.Singleton);
                    sFchWhat = "after one order to clean the Sim leaves the rest of the room dirty " + sFchBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "laundryfollow":
                {
                    int before = sFchSims[0].InteractionQueue.Count;
                    FchEndOf(FchWalk());  // the order has just ended well
                    InteractionInstance next = sFchSims[0].InteractionQueue.GetHeadInteraction();
                    sFchBug = next == null || !(next is WashingMachine.DryClothesInDryer || next is WashingMachine.DryClothesOnClothesline);
                    sFchWhat = "the wash that the Sim started stays wet in the washer " + sFchBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "leftoversaway":
                {
                    int before = sFchSims[0].InteractionQueue.Count;
                    FchEndOf(FchMake(typeof(ServingContainer.ServingContainer_CleanUp), sFchB, sFchSims[0]));  // the order has just ended well
                    InteractionInstance next = sFchSims[0].InteractionQueue.GetHeadInteraction();
                    sFchBug = next == null || !(next is ServingContainer.PutAwayLeftovers);
                    sFchWhat = "the platter with good food is left to spoil " + sFchBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "emptypotty":
                {
                    Type train = typeof(PottyChair).GetNestedType("PottyTrain", kFchAll), def = train.GetNestedType("Definition", kFchAll);
                    InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(def, new object[] { sFchA, "Ts3Agent", new string[0] });
                    InteractionInstance order = d.CreateInstance(sFchKids[0], sFchSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);

                    int before = sFchSims[0].InteractionQueue.Count;
                    FchEndOf(order);  // the order has just ended well
                    InteractionInstance next = sFchSims[0].InteractionQueue.GetHeadInteraction();
                    sFchBug = next == null || !(next.Target == sFchA);
                    sFchWhat = "after potty training the chair stays full " + sFchBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "emptybin":
                {
                    Trashcan.FindBestTrashCan(sFchSims[0], new List<Trashcan>());  // the walk with the rubbish passes the full bin
                    int before = sFchSims[0].InteractionQueue.Count;
                    FchEndOf(FchWalk());  // the order has just ended well
                    InteractionInstance next = sFchSims[0].InteractionQueue.GetHeadInteraction();
                    sFchBug = next == null || !(next is TrashcanIndoor.EmptyTrash);
                    sFchWhat = "the full bin stays full " + sFchBug;
                    r["next"] = next == null ? "nothing" : next.GetType().FullName;
                    sFchSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static string FchRead(int part, out bool bug)
        {
            bug = sFchBug;
            return sFchWhat;
        }

        static void FchUndo()
        {
            FchLetGo();
            FchKidsAway();
            if (sFchState != null && sFchA is WashingMachine) { FchSet(sFchA, typeof(WashingMachine), "mWashState", sFchState); FchSet(sFchA, typeof(WashingMachine), "mWashCycleOwnerId", 0uL); }
            else if (sFchA is TrashcanIndoor && !sFchA.HasBeenDestroyed) ((TrashcanIndoor)sFchA).TrashUnitsUsed = sFchUnits;
            else if (sFchA is PottyChair) FchSet(sFchA, typeof(PottyChair), "mVolume", 0);
            else foreach (GameObject o in new GameObject[] { sFchA, sFchB }) if (o != null && !o.HasBeenDestroyed && FchFit(o)) o.Cleanable.ForceClean();
            foreach (GameObject o in sFchMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFchMade.Clear();
            sFchSims[0] = null; sFchA = sFchB = null; sFchState = null; sFchWhat = null; sFchBug = false;
            sFchSet = false; sFchBase = null;
        }
    }
}
