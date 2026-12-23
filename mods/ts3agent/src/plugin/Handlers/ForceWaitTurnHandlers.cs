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
            Dispatcher.Register("evictwait_force", delegate (Args a) { return FwtRun(a, 0); });
            Dispatcher.Register("cookwait_force", delegate (Args a) { return FwtRun(a, 1); });
            Dispatcher.Register("cookotherstove_force", delegate (Args a) { return FwtRun(a, 2); });
        }

        static readonly string[] kFwtSwitch = { "evictwait", "cookwait", "cookotherstove" };
        static readonly int[] kFwtWould = { 112000, 112003, 112006 };
        const BindingFlags kFwtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwtBase;
        static bool sFwtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwtPick(params Sim[] not)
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

        static Sim sFwtSim, sFwtHolder;
        static Lot sFwtLot;
        static GameObject sFwtObj;
        static Stove sFwtFree;
        static FryingPan sFwtPan;
        static InteractionInstance sFwtOrder, sFwtFirst;
        static readonly List<GameObject> sFwtHeld = new List<GameObject>();
        static bool sFwtBug, sFwtDone, sFwtReleased;
        static string sFwtWhat;
        static long sFwtSince, sFwtBegan;

        static InteractionInstance FwtMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwtAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Vector3 FwtSpot(Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(sFwtSim, new World.FindGoodLocationParams(near), out pos, out fwd)) throw new McpException("no room near the object");
            return pos;
        }

        static void FwtNear(Sim s, GameObject o)
        {
            s.InteractionQueue.CancelAllInteractions();
            if (s.LotCurrent != o.LotCurrent || (s.Position - o.Position).Length() > 6f) s.SetPosition(FwtSpot(o.PositionOnFloor));
        }

        // A pan with an easy dish in the state in which a cook who was stopped leaves it, beside the Sim.
        static FryingPan FwtPan(Sim s, GameObject stove)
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
                    pan.SetPosition(FwtSpot(s.PositionOnFloor));
                    pan.AddToWorld();
                    return pan;
                }
            }
            throw new McpException("no easy recipe for the frying pan");
        }

        // A second stove like the first one, for the test only.
        static Stove FwtSecond(Stove like)
        {
            Stove o = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as Stove;
            if (o == null) throw new McpException("no second stove");
            sFwtFree = o;  // removed by undo, also when the next line fails
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(like.PositionOnFloor), out pos, out fwd)) throw new McpException("no room for a second stove");
            o.SetPosition(pos);
            o.SetForward(fwd);
            o.AddToWorld();
            return o;
        }

        static void FwtRelease()
        {
            sFwtReleased = true;
            foreach (GameObject o in sFwtHeld) if (o != null && !o.HasBeenDestroyed) o.RemoveFromUseList(sFwtHolder);
            sFwtHeld.Clear();
            if (sFwtFirst != null) sFwtHolder.AddExitReason(ExitReason.UserCanceled);
        }

        // Asked once a second: "ready" when the first Sim is in the shower (first), or when the order has come to its end (end).
        // Three game minutes after the order began the busy object is let go; for cookotherstove it stays busy.
        static object FwtDo(string what, Dictionary<string, object> r)
        {
            if (what == "first") { r["ready"] = sFwtFirst == null || object.ReferenceEquals(sFwtObj.SimLine.FirstSim, sFwtHolder) && sFwtObj.InUse; return r; }
            bool cook = sFwtPan != null, there;
            long minute = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
            if (cook) there = !sFwtPan.HasBeenDestroyed && sFwtPan.Parent is Stove;
            else there = object.ReferenceEquals(sFwtObj.SimLine.FirstSim, sFwtSim);
            bool gone = !sFwtSim.InteractionQueue.HasInteraction(sFwtOrder);
            if (sFwtBegan == 0 && sFwtSim.CurrentInteraction == sFwtOrder && (sFwtSim.Position - sFwtObj.Position).Length() < 5f) sFwtBegan = SimClock.CurrentTicks;
            if (sFwtFree == null && !sFwtReleased && sFwtBegan != 0 && SimClock.CurrentTicks - sFwtBegan > 5 * minute) FwtRelease();
            if (!sFwtDone && (there || gone))
            {
                sFwtDone = true;
                sFwtBug = !there;
                float min = (SimClock.CurrentTicks - sFwtSince) / (float)minute;
                sFwtWhat = cook ? "a cook with a pan is sent to a busy stove" + (sFwtFree != null ? ", another one is free" : "") + ": pan on a stove " + there + ", on the other one " + (sFwtFree != null && object.ReferenceEquals(sFwtPan.Parent, sFwtFree)) + ", after " + (int)min + " minutes"
                    : "a second Sim is ordered to a busy shower: got his turn " + there + ", after " + (int)min + " minutes";
            }
            r["ready"] = sFwtDone; r["released"] = sFwtReleased; r["there"] = there; r["gone"] = gone;
            return r;
        }

        static object FwtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwtUndo(); sFwtSet = true; FwtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwtSet; FwtUndo(); return r; }
            if (!sFwtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwtBase = (int[])c.Clone(); FwtTrigger(part, r); return r; }
            if (op == "do") return FwtDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFwtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwtWould[part];
            int would = c[ws] - sFwtBase[ws], fixd = c[ws + 1] - sFwtBase[ws + 1], err = c[ws + 2] - sFwtBase[ws + 2];
            bool bug;
            string detail = FwtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwtSwitch[part];
            switch (sw)
            {
                case "evictwait":
                {
                    sFwtSim = Sim.ActiveActor;
                    if (sFwtSim == null || sFwtSim.LotHome == null || !sFwtSim.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
                    sFwtLot = sFwtSim.LotHome;
                    foreach (Shower o in sFwtLot.GetObjects<Shower>()) if (!o.InUse && (o.Repairable == null || !o.Repairable.Broken)) { sFwtObj = o; break; }
                    if (sFwtObj == null) throw new McpException("no free shower at home");
                    foreach (Sim s in sFwtSim.Household.Sims) if (s != sFwtSim && s.IsHuman && s.SimDescription.TeenOrAbove && s.LotCurrent == sFwtLot && !s.IsSleeping) { sFwtHolder = s; break; }
                    if (sFwtHolder == null) sFwtHolder = FwtPick(sFwtSim);
                    sFwtHolder.InteractionQueue.CancelAllInteractions();
                    FwtNear(sFwtHolder, sFwtObj);
                    sFwtFirst = FwtMake(typeof(Shower.TakeShower), sFwtObj, sFwtHolder);
                    if (!sFwtHolder.InteractionQueue.Add(sFwtFirst)) throw new McpException("the first Sim refused the shower");
                    FwtNear(sFwtSim, sFwtObj);
                    break;
                }
                case "cookwait":
                {
                    sFwtSim = Sim.ActiveActor;
                    if (sFwtSim == null || sFwtSim.LotHome == null || !sFwtSim.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
                    sFwtLot = sFwtSim.LotHome;
                    List<Stove> all = new List<Stove>(sFwtLot.GetObjects<Stove>());
                    if (all.Count == 0) throw new McpException("no stove at home");
                    sFwtObj = all[0];

                    sFwtHolder = FwtPick(sFwtSim);
                    FwtNear(sFwtSim, sFwtObj);
                    sFwtPan = FwtPan(sFwtSim, sFwtObj);
                    foreach (Stove o in all) if (!object.ReferenceEquals(o, sFwtFree) && !o.InUse) { o.AddToUseList(sFwtHolder); sFwtHeld.Add(o); }
                    r["stoves"] = all.Count; r["held"] = sFwtHeld.Count;
                    break;
                }
                case "cookotherstove":
                {
                    sFwtSim = Sim.ActiveActor;
                    if (sFwtSim == null || sFwtSim.LotHome == null || !sFwtSim.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
                    sFwtLot = sFwtSim.LotHome;
                    List<Stove> all = new List<Stove>(sFwtLot.GetObjects<Stove>());
                    if (all.Count == 0) throw new McpException("no stove at home");
                    sFwtObj = all[0];
                    sFwtFree = FwtSecond(all[0]);
                    all = new List<Stove>(sFwtLot.GetObjects<Stove>());
                    sFwtHolder = FwtPick(sFwtSim);
                    FwtNear(sFwtSim, sFwtObj);
                    sFwtPan = FwtPan(sFwtSim, sFwtObj);
                    foreach (Stove o in all) if (!object.ReferenceEquals(o, sFwtFree) && !o.InUse) { o.AddToUseList(sFwtHolder); sFwtHeld.Add(o); }
                    r["stoves"] = all.Count; r["held"] = sFwtHeld.Count;
                    break;
                }
            }
        }

        static void FwtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwtSwitch[part];
            switch (sw)
            {
                case "evictwait":
                {
                    if (!object.ReferenceEquals(sFwtObj.SimLine.FirstSim, sFwtHolder)) throw new McpException("the first Sim is not in the shower");
                    sFwtOrder = FwtMake(typeof(Shower.TakeShower), sFwtObj, sFwtSim);
                    if (!sFwtSim.InteractionQueue.Add(sFwtOrder)) throw new McpException("the order was refused");
                    break;
                }
                case "cookwait":
                {
                    sFwtOrder = FwtMake(typeof(FryingPan).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.FryingPan_Prepare", true), sFwtPan, sFwtSim);
                    if (!sFwtSim.InteractionQueue.Add(sFwtOrder)) throw new McpException("the order was refused");
                    break;
                }
                case "cookotherstove":
                {
                    sFwtOrder = FwtMake(typeof(FryingPan).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.FryingPan_Prepare", true), sFwtPan, sFwtSim);
                    if (!sFwtSim.InteractionQueue.Add(sFwtOrder)) throw new McpException("the order was refused");
                    break;
                }
            }
            sFwtSince = SimClock.CurrentTicks;
        }

        static string FwtRead(int part, out bool bug)
        {
            if (!sFwtDone) throw new McpException("the order has not ended yet");
            bug = sFwtBug;
            return sFwtWhat;
        }

        static void FwtUndo()
        {
            if (sFwtHolder != null) FwtRelease();
            if (sFwtSim != null && sFwtOrder != null) sFwtSim.InteractionQueue.CancelAllInteractions();
            if (sFwtPan != null && !sFwtPan.HasBeenDestroyed) sFwtPan.Destroy();
            if (sFwtFree != null && !sFwtFree.HasBeenDestroyed) sFwtFree.Destroy();
            sFwtSim = null; sFwtHolder = null; sFwtLot = null; sFwtObj = null; sFwtFree = null; sFwtPan = null; sFwtOrder = null; sFwtFirst = null;
            sFwtBug = false; sFwtDone = false; sFwtReleased = false; sFwtWhat = null; sFwtSince = 0; sFwtBegan = 0;
            sFwtSet = false; sFwtBase = null;
        }
    }
}
