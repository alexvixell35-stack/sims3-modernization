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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12170 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // evictwait uses a real shower at home and two Sims; the cooks get a pan made for the test, the stoves are held by an NPC.
    public static partial class Handlers
    {
        static void RegisterForceWaitTurn()
        {
            Dispatcher.Register("evictwait_force", delegate (Args a) { return FwtqRun(a, 0); });
            Dispatcher.Register("cookwait_force", delegate (Args a) { return FwtqRun(a, 1); });
            Dispatcher.Register("cookotherstove_force", delegate (Args a) { return FwtqRun(a, 2); });
        }

        static readonly string[] kFwtqSwitch = { "evictwait", "cookwait", "cookotherstove" };
        static readonly int[] kFwtqWould = { 112000, 112003, 112006 };
        const BindingFlags kFwtqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwtqBase;
        static bool sFwtqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwtqPick(params Sim[] not)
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

        static Sim sFwtqSim, sFwtqHolder;
        static Lot sFwtqLot;
        static GameObject sFwtqObj;
        static Stove sFwtqFree;
        static FryingPan sFwtqPan;
        static InteractionInstance sFwtqOrder, sFwtqFirst;
        static readonly List<GameObject> sFwtqHeld = new List<GameObject>();
        static bool sFwtqBug, sFwtqDone, sFwtqReleased;
        static string sFwtqWhat;
        static long sFwtqSince, sFwtqBegan;

        static InteractionInstance FwtqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwtqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Vector3 FwtqSpot(Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(sFwtqSim, new World.FindGoodLocationParams(near), out pos, out fwd)) throw new McpException("no room near the object");
            return pos;
        }

        static void FwtqNear(Sim s, GameObject o)
        {
            s.InteractionQueue.CancelAllInteractions();
            if (s.LotCurrent != o.LotCurrent || (s.Position - o.Position).Length() > 6f) s.SetPosition(FwtqSpot(o.PositionOnFloor));
        }

        // A pan with an easy dish in the state in which a cook who was stopped leaves it, beside the Sim.
        static FryingPan FwtqPan(Sim s, GameObject stove)
        {
            foreach (Recipe rc in Recipe.Recipes)
            {
                if (rc == null || rc.IsSnack || rc.CookingSkillLevelRequired > 0 || rc.CookingProcessData == null || !rc.CookingProcessData.UsesAStove) continue;
                foreach (CookingStepsAndTargetPair pair in rc.CookingProcessData.OrderOfStepsList)
                {
                    int i = pair.Steps.IndexOf(CookingStep.PutInFryingPan);
                    if (i < 0 || i + 2 >= pair.Steps.Count || pair.Steps[i + 1] != CookingStep.CookOnStove) continue;
                    FryingPan pan = GlobalFunctions.CreateObjectOutOfWorld("FryingPan") as FryingPan;
                    if (pan == null) throw new McpException("no frying pan");
                    pan.CookingProcess = new CookingProcess(rc, null, stove, s.LotHome, Recipe.MealDestination.SurfaceOrEat, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, "", new string[0], pan, s);
                    pan.CookingProcess.CurrentStep = pair.Steps[i + 2];
                    pan.CookingProcess.RemainingCookingProcess = i + 3 < pair.Steps.Count ? pair.Steps.GetRange(i + 3, pair.Steps.Count - i - 3) : null;
                    pan.InitFoodProp();
                    pan.SetPosition(FwtqSpot(s.PositionOnFloor));
                    pan.AddToWorld();
                    return pan;
                }
            }
            throw new McpException("no easy recipe for the frying pan");
        }

        // A second stove like the first one, for the test only.
        static Stove FwtqSecond(Stove like)
        {
            Stove o = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as Stove;
            if (o == null) throw new McpException("no second stove");
            sFwtqFree = o;  // removed by undo, also when the next line fails
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(like.PositionOnFloor), out pos, out fwd)) throw new McpException("no room for a second stove");
            o.SetPosition(pos);
            o.SetForward(fwd);
            o.AddToWorld();
            return o;
        }

        static void FwtqRelease()
        {
            sFwtqReleased = true;
            foreach (GameObject o in sFwtqHeld) if (o != null && !o.HasBeenDestroyed) o.RemoveFromUseList(sFwtqHolder);
            sFwtqHeld.Clear();
            if (sFwtqFirst != null) sFwtqHolder.AddExitReason(ExitReason.UserCanceled);
        }

        // Asked once a second: "ready" when the first Sim is in the shower (first), or when the order has come to its end (end).
        // Three game minutes after the order began the busy object is let go; for cookotherstove it stays busy.
        static object FwtqDo(string what, Dictionary<string, object> r)
        {
            if (what == "first") { r["ready"] = sFwtqFirst == null || object.ReferenceEquals(sFwtqObj.SimLine.FirstSim, sFwtqHolder) && sFwtqObj.InUse; return r; }
            bool cook = sFwtqPan != null, there;
            long minute = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
            if (cook) there = !sFwtqPan.HasBeenDestroyed && sFwtqPan.Parent is Stove;
            else there = object.ReferenceEquals(sFwtqObj.SimLine.FirstSim, sFwtqSim);
            bool gone = !sFwtqSim.InteractionQueue.HasInteraction(sFwtqOrder);
            if (sFwtqBegan == 0 && sFwtqSim.CurrentInteraction == sFwtqOrder && (sFwtqSim.Position - sFwtqObj.Position).Length() < 5f) sFwtqBegan = SimClock.CurrentTicks;
            if (sFwtqFree == null && !sFwtqReleased && sFwtqBegan != 0 && SimClock.CurrentTicks - sFwtqBegan > 5 * minute) FwtqRelease();
            if (!sFwtqDone && (there || gone))
            {
                sFwtqDone = true;
                sFwtqBug = !there;
                float min = (SimClock.CurrentTicks - sFwtqSince) / (float)minute;
                sFwtqWhat = cook ? "a cook with a pan is sent to a busy stove" + (sFwtqFree != null ? ", another one is free" : "") + ": pan on a stove " + there + ", on the other one " + (sFwtqFree != null && object.ReferenceEquals(sFwtqPan.Parent, sFwtqFree)) + ", after " + (int)min + " minutes"
                    : "a second Sim is ordered to a busy shower: got his turn " + there + ", after " + (int)min + " minutes";
            }
            r["ready"] = sFwtqDone; r["released"] = sFwtqReleased; r["there"] = there; r["gone"] = gone;
            return r;
        }

        static object FwtqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwtqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwtqUndo(); sFwtqSet = true; FwtqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwtqSet; FwtqUndo(); return r; }
            if (!sFwtqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwtqBase = (int[])c.Clone(); FwtqTrigger(part, r); return r; }
            if (op == "do") return FwtqDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFwtqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwtqWould[part];
            int would = c[ws] - sFwtqBase[ws], fixd = c[ws + 1] - sFwtqBase[ws + 1], err = c[ws + 2] - sFwtqBase[ws + 2];
            bool bug;
            string detail = FwtqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwtqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwtqSwitch[part];
            switch (sw)
            {
                case "evictwait":
                {
                    sFwtqSim = Sim.ActiveActor;
                    if (sFwtqSim == null || sFwtqSim.LotHome == null || !sFwtqSim.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
                    sFwtqLot = sFwtqSim.LotHome;
                    foreach (Shower o in sFwtqLot.GetObjects<Shower>()) if (!o.InUse && (o.Repairable == null || !o.Repairable.Broken)) { sFwtqObj = o; break; }
                    if (sFwtqObj == null) throw new McpException("no free shower at home");
                    foreach (Sim s in sFwtqSim.Household.Sims) if (s != sFwtqSim && s.IsHuman && s.SimDescription.TeenOrAbove && s.LotCurrent == sFwtqLot && !s.IsSleeping) { sFwtqHolder = s; break; }
                    if (sFwtqHolder == null) sFwtqHolder = FwtqPick(sFwtqSim);
                    sFwtqHolder.InteractionQueue.CancelAllInteractions();
                    FwtqNear(sFwtqHolder, sFwtqObj);
                    sFwtqFirst = FwtqMake(typeof(Shower.TakeShower), sFwtqObj, sFwtqHolder);
                    if (!sFwtqHolder.InteractionQueue.Add(sFwtqFirst)) throw new McpException("the first Sim refused the shower");
                    FwtqNear(sFwtqSim, sFwtqObj);
                    break;
                }
                case "cookwait":
                {
                    sFwtqSim = Sim.ActiveActor;
                    if (sFwtqSim == null || sFwtqSim.LotHome == null || !sFwtqSim.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
                    sFwtqLot = sFwtqSim.LotHome;
                    List<Stove> all = new List<Stove>(sFwtqLot.GetObjects<Stove>());
                    if (all.Count == 0) throw new McpException("no stove at home");
                    sFwtqObj = all[0];

                    sFwtqHolder = FwtqPick(sFwtqSim);
                    FwtqNear(sFwtqSim, sFwtqObj);
                    sFwtqPan = FwtqPan(sFwtqSim, sFwtqObj);
                    foreach (Stove o in all) if (!object.ReferenceEquals(o, sFwtqFree) && !o.InUse) { o.AddToUseList(sFwtqHolder); sFwtqHeld.Add(o); }
                    r["stoves"] = all.Count; r["held"] = sFwtqHeld.Count;
                    break;
                }
                case "cookotherstove":
                {
                    sFwtqSim = Sim.ActiveActor;
                    if (sFwtqSim == null || sFwtqSim.LotHome == null || !sFwtqSim.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
                    sFwtqLot = sFwtqSim.LotHome;
                    List<Stove> all = new List<Stove>(sFwtqLot.GetObjects<Stove>());
                    if (all.Count == 0) throw new McpException("no stove at home");
                    sFwtqObj = all[0];
                    sFwtqFree = FwtqSecond(all[0]);
                    all = new List<Stove>(sFwtqLot.GetObjects<Stove>());
                    sFwtqHolder = FwtqPick(sFwtqSim);
                    FwtqNear(sFwtqSim, sFwtqObj);
                    sFwtqPan = FwtqPan(sFwtqSim, sFwtqObj);
                    foreach (Stove o in all) if (!object.ReferenceEquals(o, sFwtqFree) && !o.InUse) { o.AddToUseList(sFwtqHolder); sFwtqHeld.Add(o); }
                    r["stoves"] = all.Count; r["held"] = sFwtqHeld.Count;
                    break;
                }
            }
        }

        static void FwtqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwtqSwitch[part];
            switch (sw)
            {
                case "evictwait":
                {
                    if (!object.ReferenceEquals(sFwtqObj.SimLine.FirstSim, sFwtqHolder)) throw new McpException("the first Sim is not in the shower");
                    sFwtqOrder = FwtqMake(typeof(Shower.TakeShower), sFwtqObj, sFwtqSim);
                    if (!sFwtqSim.InteractionQueue.Add(sFwtqOrder)) throw new McpException("the order was refused");
                    break;
                }
                case "cookwait":
                {
                    sFwtqOrder = FwtqMake(typeof(FryingPan).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.FryingPan_Prepare", true), sFwtqPan, sFwtqSim);
                    if (!sFwtqSim.InteractionQueue.Add(sFwtqOrder)) throw new McpException("the order was refused");
                    break;
                }
                case "cookotherstove":
                {
                    sFwtqOrder = FwtqMake(typeof(FryingPan).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.FryingPan_Prepare", true), sFwtqPan, sFwtqSim);
                    if (!sFwtqSim.InteractionQueue.Add(sFwtqOrder)) throw new McpException("the order was refused");
                    break;
                }
            }
            sFwtqSince = SimClock.CurrentTicks;
        }

        static string FwtqRead(int part, out bool bug)
        {
            if (!sFwtqDone) throw new McpException("the order has not ended yet");
            bug = sFwtqBug;
            return sFwtqWhat;
        }

        static void FwtqUndo()
        {
            if (sFwtqHolder != null) FwtqRelease();
            if (sFwtqSim != null && sFwtqOrder != null) sFwtqSim.InteractionQueue.CancelAllInteractions();
            if (sFwtqPan != null && !sFwtqPan.HasBeenDestroyed) sFwtqPan.Destroy();
            if (sFwtqFree != null && !sFwtqFree.HasBeenDestroyed) sFwtqFree.Destroy();
            sFwtqSim = null; sFwtqHolder = null; sFwtqLot = null; sFwtqObj = null; sFwtqFree = null; sFwtqPan = null; sFwtqOrder = null; sFwtqFirst = null;
            sFwtqBug = false; sFwtqDone = false; sFwtqReleased = false; sFwtqWhat = null; sFwtqSince = 0; sFwtqBegan = 0;
            sFwtqSet = false; sFwtqBase = null;
        }
    }
}
