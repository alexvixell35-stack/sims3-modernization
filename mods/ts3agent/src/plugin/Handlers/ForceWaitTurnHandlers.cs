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
        static string sFwtqWhat, sFwtqWhy = "";
        static Sim sFwtqKeepSim, sFwtqKeepHolder;
        static GameObject sFwtqKeepObj;
        static Vector3 sFwtqFrom, sFwtqFromSim;
        static bool sFwtqMoved;
        static float? sFwtqHygiene;
        static int sFwtqTries, sFwtqPolls;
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

        // The cook gets the skill of the test dish: only the level, without EA's level-up, so no wish, moodlet or recipe comes of it.
        // Undo puts level, points and known recipes back, or takes the skill away again when he had none.
        static Sim sFwtqCook;
        static bool sFwtqSkillNew;
        static int sFwtqLevel;
        static float sFwtqPoints;
        static List<string> sFwtqKnown;

        static void FwtqSkill(Sim s, int level)
        {
            Sims3.Gameplay.Skills.Cooking k = s.SkillManager.GetSkill<Sims3.Gameplay.Skills.Cooking>(Sims3.Gameplay.Skills.SkillNames.Cooking);
            if (k != null && k.SkillLevel >= level) return;
            sFwtqSkillNew = k == null;
            sFwtqCook = s;
            if (k == null) k = s.SkillManager.AddElement(Sims3.Gameplay.Skills.SkillNames.Cooking) as Sims3.Gameplay.Skills.Cooking;
            if (k == null) throw new McpException("setup: the cook could not get the cooking skill");
            sFwtqLevel = k.SkillLevel; sFwtqPoints = k.SkillPoints; sFwtqKnown = k.KnownRecipes == null ? null : new List<string>(k.KnownRecipes);
            if (k.SkillLevel < level) k.SkillLevel = level;
        }

        static void FwtqSkillBack()
        {
            if (sFwtqCook != null && !sFwtqCook.HasBeenDestroyed)
            {
                Sims3.Gameplay.Skills.Cooking k = sFwtqCook.SkillManager.GetSkill<Sims3.Gameplay.Skills.Cooking>(Sims3.Gameplay.Skills.SkillNames.Cooking);
                if (sFwtqSkillNew) sFwtqCook.SkillManager.RemoveElement(Sims3.Gameplay.Skills.SkillNames.Cooking);
                else if (k != null) { k.SkillLevel = sFwtqLevel; k.SkillPoints = sFwtqPoints; k.KnownRecipes = sFwtqKnown; }
            }
            sFwtqCook = null; sFwtqSkillNew = false; sFwtqKnown = null;
        }

        // A frying pan dish: "put in the pan" and then "on the stove", as every one of them ends in EA's list ("Fry", "Mix, Fry", both also with "/Broil").
        static bool FwtqFries(Recipe rc)
        {
            if (rc == null || rc.IsSnack || rc.IsPetFood || rc.CookingProcessData == null || !rc.CookingProcessData.UsesAStove) return false;
            foreach (CookingStepsAndTargetPair pair in rc.CookingProcessData.OrderOfStepsList)
            {
                int i = pair.Steps.IndexOf(CookingStep.PutInFryingPan);
                if (i >= 0 && i + 1 < pair.Steps.Count && (pair.Steps[i + 1] == CookingStep.CookOnStove || pair.Steps[i + 1] == CookingStep.CookOnStoveWithChanceOfOven)) return true;
            }
            return false;
        }

        // A pan with the easiest frying pan dish in the state in which a cook who was stopped leaves it, beside the Sim.
        static FryingPan FwtqPan(Sim s, GameObject stove, Dictionary<string, object> r)
        {
            Recipe rc = null;
            foreach (Recipe x in Recipe.Recipes) if (FwtqFries(x) && (rc == null || x.CookingSkillLevelRequired < rc.CookingSkillLevelRequired)) rc = x;
            if (rc == null) throw new McpException("setup: no recipe for the frying pan among " + Recipe.Recipes.Count);
            Sims3.Gameplay.Skills.Cooking had = s.SkillManager.GetSkill<Sims3.Gameplay.Skills.Cooking>(Sims3.Gameplay.Skills.SkillNames.Cooking);
            r["recipe"] = rc.Key; r["level"] = rc.CookingSkillLevelRequired; r["cookHad"] = had == null ? -1 : had.SkillLevel;
            FwtqSkill(s, rc.CookingSkillLevelRequired);
            FryingPan pan = GlobalFunctions.CreateObjectOutOfWorld("FryingPan") as FryingPan;
            if (pan == null) throw new McpException("no frying pan");
            sFwtqPan = pan;  // removed by undo, also when a later line fails
            pan.CookingProcess = new CookingProcess(rc, null, stove, s.LotHome, Recipe.MealDestination.SurfaceOrEat, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, "", new string[0], pan, s);
            pan.CookingProcess.CurrentStep = CookingStep.Done;  // as MoveToNextStep leaves it before the pan goes to the stove
            pan.CookingProcess.RemainingCookingProcess = null;
            pan.InitFoodProp();
            pan.SetPosition(FwtqSpot(s.PositionOnFloor));
            pan.AddToWorld();
            return pan;
        }

        // Two stoves like the one at home, in the open on the lot, for the test only: the busy one and the free one. In the kitchen a second
        // stove blocked the way, and the cook was taken off to work from there. sFwtqObj is the clicked one.
        static readonly List<GameObject> sFwtqMade = new List<GameObject>();

        static Stove FwtqStove(Stove like)
        {
            Stove o = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as Stove;
            if (o == null) throw new McpException("setup: no stove for the test");
            sFwtqMade.Add(o);  // removed by undo, also when the next line fails
            if (sFwtqMade.Count == 1) TstgPlace(o, sFwtqLot);
            else
            {
                Vector3 at = sFwtqMade[0].Position;
                bool placed = false;
                for (int k = 0; k < 8 && !placed; k++) placed = TstgTry(o, at + new Vector3(3f * (float)Math.Cos(k * Math.PI / 4), 0f, 3f * (float)Math.Sin(k * Math.PI / 4)), sFwtqLot, 6f);
                if (!placed) TstgPlace(o, sFwtqLot);
            }
            o.AddToWorld();
            return o;
        }

        static int sFwtqAgain;  // how often the busy stove had to be taken again

        static void FwtqRelease()
        {
            sFwtqReleased = true;
            foreach (GameObject o in sFwtqHeld) if (o != null && !o.HasBeenDestroyed) o.RemoveFromUseList(sFwtqHolder);
            sFwtqHeld.Clear();
            if (sFwtqFirst != null) sFwtqHolder.AddExitReason(ExitReason.UserCanceled);
        }

        // The shower test's first Sim: he has to stand still, then he is put in front of the shower and ordered in. An order that
        // ends before he is in is given again, four times at most; then the step says what ended it.
        static void FwtqFirst(Dictionary<string, object> r)
        {
            Sim h = sFwtqHolder;
            bool queued = sFwtqFirst != null && h.InteractionQueue.HasInteraction(sFwtqFirst);
            string state = h.FullName + (h.IsSelectable ? " (family)" : " (townsperson)") + ": order " + (sFwtqFirst == null ? "not given yet" : queued ? "in the queue" : "gone") + ", does " + (h.CurrentInteraction == null ? "nothing" : h.CurrentInteraction.GetType().Name)
                + ", posture " + (h.Posture == null ? "none" : h.Posture.GetType().Name) + ", exit reason " + h.ExitReason + ", in the line " + sFwtqObj.SimLine.MemberCount() + ", shower in use " + sFwtqObj.InUse + ", orders given " + sFwtqTries;
            r["why"] = state;
            if (queued) return;
            if (sFwtqTries >= 4) throw new McpException("setup: the first Sim never got into the shower: " + state);
            sFwtqFirst = null;
            if (h.CurrentInteraction != null || h.Posture != h.Standing)
            {
                h.InteractionQueue.CancelAllInteractions();
                if (++sFwtqPolls == 25) h.SetObjectToReset();
                return;
            }
            h.ClearExitReasons();
            h.SetPosition(sFwtqObj.GetPositionOfSlot(Slot.RoutingSlot_0));
            sFwtqFirst = FwtqMake(typeof(Shower.TakeShower), sFwtqObj, h);
            sFwtqTries++;
            if (!h.InteractionQueue.Add(sFwtqFirst)) sFwtqFirst = null;
        }

        // Out of the bathroom: he would stand in the way there, and in the first Sim's privacy.
        static void FwtqOutside(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            if (s.LotCurrent == sFwtqLot && s.RoomId != sFwtqObj.RoomId) return;
            Vector3 pos, fwd;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(sFwtqLot.EntryPoint());
            if (!GlobalFunctions.FindGoodLocation(s, p, out pos, out fwd)) throw new McpException("setup: no room for the second Sim at the lot's entry");
            s.SetPosition(pos);
        }

        // Asked once a second: "ready" when the first Sim is in the shower (first), or when the order has come to its end (end).
        // Three game minutes after the order began the busy object is let go; for cookotherstove it stays busy.
        static object FwtqDo(string what, Dictionary<string, object> r)
        {
            if (what == "first")
            {
                bool inside = object.ReferenceEquals(sFwtqObj.SimLine.FirstSim, sFwtqHolder) && sFwtqObj.InUse;
                if (!inside) FwtqFirst(r);
                r["ready"] = inside;
                return r;
            }
            bool cook = sFwtqPan != null, there;
            // The clicked stove has to stay busy to the end, or the case is not there.
            if (cook && sFwtqFree != null && !sFwtqDone && !sFwtqReleased)
                foreach (GameObject o in sFwtqHeld)
                {
                    if (o.ActorsUsingMe.Contains(sFwtqHolder)) continue;
                    if (sFwtqHolder.HasBeenDestroyed) throw new McpException("setup: the Sim who holds the busy stove is gone");
                    o.AddToUseList(sFwtqHolder);  // EA let go of it; a pan put on it in between is no BROKEN
                    sFwtqAgain++;
                }
            long minute = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
            if (cook) there = !sFwtqPan.HasBeenDestroyed && sFwtqPan.Parent is Stove;
            else there = object.ReferenceEquals(sFwtqObj.SimLine.FirstSim, sFwtqSim);
            bool gone = !sFwtqSim.InteractionQueue.HasInteraction(sFwtqOrder);
            // the shower: he stands in the line and has stopped walking, wherever EA lets him wait
            if (!cook) { if (sFwtqSim.IsRouting || sFwtqObj.SimLine.MemberCount() < 2) sFwtqBegan = 0; else if (sFwtqBegan == 0) sFwtqBegan = SimClock.CurrentTicks; }
            else if (sFwtqBegan == 0 && sFwtqSim.CurrentInteraction == sFwtqOrder && (sFwtqSim.Position - sFwtqObj.Position).Length() < 5f) sFwtqBegan = SimClock.CurrentTicks;
            if (sFwtqFree == null && !sFwtqReleased && sFwtqBegan != 0 && SimClock.CurrentTicks - sFwtqBegan > 5 * minute) FwtqRelease();
            if (!sFwtqDone && (there || gone))
            {
                sFwtqDone = true;
                sFwtqBug = !there;
                float min = (SimClock.CurrentTicks - sFwtqSince) / (float)minute;
                sFwtqWhat = cook ? "a cook with a pan is sent to a busy stove" + (sFwtqFree != null ? ", another one is free" : "") + ": pan on a stove " + there + ", on the other one " + (sFwtqFree != null && object.ReferenceEquals(sFwtqPan.Parent, sFwtqFree)) + ", after " + (int)min + " minutes" + (sFwtqAgain > 0 ? ", busy stove taken again " + sFwtqAgain + " times" : "")
                    : "a second Sim is ordered to a busy shower: got his turn " + there + ", after " + (int)min + " minutes";
                sFwtqWhat += " (busy one let go " + sFwtqReleased + ", exit reason " + sFwtqSim.ExitReason + ", before: " + sFwtqWhy + ")";
            }
            if (!sFwtqDone) r["why"] = "the second Sim does " + (sFwtqSim.CurrentInteraction == null ? "nothing" : sFwtqSim.CurrentInteraction.GetType().Name) + ", walks " + sFwtqSim.IsRouting + ", " + (int)(sFwtqSim.Position - sFwtqObj.Position).Length() + " m away";
            if (!sFwtqDone) sFwtqWhy = (string)r["why"];
            // the switch counts a turn when the wait returns, a moment after the Sim has become the first in the line
            int[] now = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool counted = cook || !there || now == null || sFwtqBase == null || now[112001] != sFwtqBase[112001] || SimClock.CurrentTicks - sFwtqSince > 30 * minute;
            r["ready"] = sFwtqDone && counted; r["released"] = sFwtqReleased; r["there"] = there; r["gone"] = gone;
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
                    if (sFwtqKeepSim != sFwtqSim || sFwtqKeepHolder == null || sFwtqKeepHolder.HasBeenDestroyed || sFwtqKeepObj == null || sFwtqKeepObj.HasBeenDestroyed) { sFwtqKeepHolder = null; sFwtqKeepObj = null; }
                    int showers = 0, inUse = 0, broken = 0, shut = 0;
                    foreach (Shower o in sFwtqLot.GetObjects<Shower>())
                    {
                        showers++;
                        if (o.InUse || o.SimLine.HasMembers()) inUse++;
                        else if (o.Repairable != null && o.Repairable.Broken) broken++;
                        else if (!sFwtqSim.IsAllowedInRoom(sFwtqLot.LotId, o.RoomId) || sFwtqLot.GetRoomPrivacySituations(o.RoomId).Count > 0) shut++;
                        else if (sFwtqObj == null || object.ReferenceEquals(o, sFwtqKeepObj)) sFwtqObj = o;
                    }
                    if (sFwtqObj == null) throw new McpException("setup: no free shower at home: " + showers + " there, in use " + inUse + ", broken " + broken + ", room closed " + shut);
                    sFwtqHolder = sFwtqKeepHolder;  // the same two Sims in both arms
                    if (sFwtqHolder == null) foreach (Sim s in sFwtqSim.Household.Sims) if (s != sFwtqSim && s.IsHuman && s.SimDescription.TeenOrAbove && s.LotCurrent == sFwtqLot && !s.IsSleeping) { sFwtqHolder = s; break; }
                    if (sFwtqHolder == null) sFwtqHolder = FwtqPick(sFwtqSim);
                    sFwtqKeepSim = sFwtqSim; sFwtqKeepHolder = sFwtqHolder; sFwtqKeepObj = sFwtqObj;
                    sFwtqFrom = sFwtqHolder.Position; sFwtqFromSim = sFwtqSim.Position; sFwtqMoved = true;
                    // dirty enough that he is still in there when the second one comes; put back by undo
                    if (sFwtqHolder.Motives.HasMotive(CommodityKind.Hygiene)) { sFwtqHygiene = sFwtqHolder.Motives.GetValue(CommodityKind.Hygiene); sFwtqHolder.Motives.SetValue(CommodityKind.Hygiene, -50f); }
                    sFwtqHolder.InteractionQueue.CancelAllInteractions();
                    FwtqOutside(sFwtqSim);
                    r["showers"] = showers; r["first"] = sFwtqHolder.FullName; r["family"] = sFwtqHolder.IsSelectable;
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
                    sFwtqPan = FwtqPan(sFwtqSim, sFwtqObj, r);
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
                    int own = all.Count;
                    if (own == 0) all.AddRange(Sims3.Gameplay.Queries.GetObjects<Stove>());  // only the pattern for the two test stoves: any stove in town will do
                    if (all.Count == 0) throw new McpException("setup: no stove in town to copy for the test");
                    // SIMULATED: both stoves stand in the open, the busy one is only marked as in use. The cook stands beside them.
                    sFwtqObj = FwtqStove(all[0]);
                    sFwtqFree = FwtqStove(all[0]);
                    sFwtqHolder = FwtqPick(sFwtqSim);
                    TstgHold(sFwtqHolder, true);
                    TstgHold(sFwtqSim, true);  // also out of a building where he works; the reset comes a moment later, so the rest is done in the trigger
                    r["stoves"] = own + 2;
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
                    if (sFwtqSim.CurrentInteraction != null || sFwtqSim.RabbitHoleCurrent != null)
                    {
                        string now = sFwtqSim.CurrentInteraction == null ? "in a building" : sFwtqSim.CurrentInteraction.GetType().Name;
                        TstgHold(sFwtqSim, true);
                        throw new McpException("setup: the cook is still busy (" + now + ")");
                    }
                    foreach (GameObject o in sFwtqMade)
                        if (Array.IndexOf(sFwtqLot.GetObjects<Stove>(), o as Stove) < 0) throw new McpException("setup: a test stove does not count as one of the lot");
                    TstgBeside(sFwtqSim, sFwtqObj, 5f);
                    if (sFwtqPan == null) sFwtqPan = FwtqPan(sFwtqSim, sFwtqObj, r);
                    if (!sFwtqHeld.Contains(sFwtqObj)) { sFwtqObj.AddToUseList(sFwtqHolder); sFwtqHeld.Add(sFwtqObj); }
                    if (sFwtqFree.InUse || !sFwtqObj.InUse) throw new McpException("setup: the stoves are not one busy and one free (" + sFwtqObj.InUse + ", " + sFwtqFree.InUse + ")");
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
            TstgBack();
            foreach (GameObject o in sFwtqMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFwtqMade.Clear(); sFwtqAgain = 0;
            FwtqSkillBack();
            if (sFwtqHygiene != null && sFwtqHolder != null && !sFwtqHolder.HasBeenDestroyed) sFwtqHolder.Motives.SetValue(CommodityKind.Hygiene, sFwtqHygiene.Value);
            if (sFwtqMoved)
            {
                if (sFwtqHolder != null && !sFwtqHolder.HasBeenDestroyed) { sFwtqHolder.SetObjectToReset(); sFwtqHolder.SetPosition(sFwtqFrom); }
                if (sFwtqSim != null && !sFwtqSim.HasBeenDestroyed) { sFwtqSim.SetObjectToReset(); sFwtqSim.SetPosition(sFwtqFromSim); }
            }
            sFwtqMoved = false; sFwtqHygiene = null; sFwtqTries = 0; sFwtqPolls = 0;
            sFwtqSim = null; sFwtqHolder = null; sFwtqLot = null; sFwtqObj = null; sFwtqFree = null; sFwtqPan = null; sFwtqOrder = null; sFwtqFirst = null;
            sFwtqBug = false; sFwtqDone = false; sFwtqReleased = false; sFwtqWhat = null; sFwtqWhy = ""; sFwtqSince = 0; sFwtqBegan = 0;
            sFwtqSet = false; sFwtqBase = null;
        }
    }
}
