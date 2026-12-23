using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12375 (ops setup | trigger | [break | stop | calm] | read | undo; read prints "<switch> force
    // (switch off|on): ...; control ...; would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG").
    public static partial class Handlers
    {
        const BindingFlags kFevAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFevTrouble = 30f;  // ours: far enough from 0 and from EA's 40 lost points that bring "Forgive"
        delegate void FevStep(StateMachineClient smc, InteractionInstance.LoopData ld);
        static int[] sFevBase;
        static Sim sFevSim;
        static GameObject sFevFood;
        static Dishwasher sFevWasher;
        static readonly List<GameObject> sFevPlates = new List<GameObject>();
        static float sFevWas, sFevRow, sFevMark, sFevFull, sFevBroken;
        static string sFevWhat;
        static SimDescription sFevChild;  // made here when the household has nobody who can be in trouble
        static InteractionInstance sFevOrder;  // the wash that was ordered last
        static Vector3 sFevAt;
        static bool sFevHeld;
        static bool sFevBug, sFevCtl, sFevGone1, sFevStopped;

        static void RegisterForceEverydayMeals()
        {
            Dispatcher.Register("mealchatorder_force", delegate (Args a) { return FevRun(a, "mealchatorder", 118761); });
            Dispatcher.Register("dishwasherabsolve_force", delegate (Args a) { return FevRun(a, "dishwasherabsolve", 118764); });
        }

        static object FevRun(Args a, string sw, int w)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool meal = sw == "mealchatorder";
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FevUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup") { FevUndo(); if (meal) FevMealSetup(); else FevWashSetup(); r["ready"] = true; return r; }
            if (sFevSim == null) throw new McpException("setup: run op setup first");
            if (op == "trigger") { sFevBase = (int[])c.Clone(); if (meal) FevMealTrigger(); else FevWashHere(); r["done"] = true; return r; }
            if (sFevBase == null) throw new McpException("setup: run op trigger first");
            if (!meal && op != "read") { FevWashStep(op); r["done"] = true; return r; }
            if (!meal) FevWashRead();
            int would = c[w] - sFevBase[w], fix = c[w + 1] - sFevBase[w + 1], err = c[w + 2] - sFevBase[w + 2];
            string v = err > 0 || !sFevCtl ? "NOBUG" : would == 1 && fix == 0 && sFevBug ? "BROKEN" : fix == 1 && would == 0 && !sFevBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFevWhat + "; control " + (sFevCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        // ---- mealchatorder: EA's own step of the sitting-on, asked with different orders in the queue ----------------------
        static void FevMealSetup()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && !s.IsSleeping) { sFevSim = s; break; }
            if (sFevSim == null) throw new McpException("setup: no awake teen or adult in the played household");
            sFevSim.InteractionQueue.CancelAllInteractions();
            sFevFood = GlobalFunctions.CreateObjectOutOfWorld("Plate") as GameObject;
            if (!(sFevFood is IEdible)) throw new McpException("setup: no plate to eat from");
        }

        static bool FevAsk(int order, bool late)
        {
            Sim s = sFevSim;
            EatHeldFood meal = EatHeldFood.Singleton.CreateInstance(sFevFood, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, true) as EatHeldFood;
            typeof(EatHeldFood).GetField("mTimeWaitForOtherStarted", kFevAll).SetValue(meal, late ? SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Minutes, 60f) : SimClock.CurrentTime());
            InteractionInstance wait = null;
            if (order > 0)
            {
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Sim.TurnToFace.Singleton, s), s,
                    new InteractionPriority(order == 1 ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                    order == 1 ? InteractionFlags.Autonomous : order == 3 ? InteractionFlags.UserDirected : InteractionFlags.None, new GameObjectHit(GameObjectHitType.None), null, false);
                wait = Sim.TurnToFace.Singleton.CreateInstanceFromParameters(ref p);
                if (!s.InteractionQueue.Add(wait)) throw new McpException("setup: the order " + order + " did not go into the queue");
            }
            bool had = s.HasExitReason(ExitReason.Finished);
            s.RemoveExitReason(ExitReason.Finished);
            try
            {
                FevStep step = (FevStep)Delegate.CreateDelegate(typeof(FevStep), meal, typeof(EatHeldFood).GetMethod("WaitForOthersLoopCallback", kFevAll));  // bind-ok: private concrete method of a concrete class
                step(null, new InteractionInstance.LoopData());
                return s.HasExitReason(ExitReason.Finished);
            }
            finally
            {
                if (!had) s.RemoveExitReason(ExitReason.Finished);
                if (wait != null) s.InteractionQueue.RemoveInteractionByRef(wait);
            }
        }

        static void FevMealTrigger()
        {
            if (sFevSim.Posture != null && sFevSim.Posture.Container != null && sFevSim.Posture.Container.Parent != null) throw new McpException("setup: the Sim still sits at a table; run setup again");
            bool none = FevAsk(0, false), own = FevAsk(1, false), game = FevAsk(2, false), late = FevAsk(0, true), player = FevAsk(3, false);
            sFevBug = !player;
            sFevCtl = !none && !own && !game && late;
            sFevWhat = "the sitting-on ends with an order of the player " + player + ", with none " + none + ", with an own idea " + own + ", with an order of the game " + game + ", after EA's time " + late;
        }

        // ---- dishwasherabsolve: three real washes ---------------------------------------------------------------------------
        static void FevWashSetup()
        {
            FevWashFind();
            if (sFevSim == null) { FevChild(); FevWashFind(); }
            if (sFevSim == null) throw new McpException("setup: no awake child or teen of the played household on a lot with a working dishwasher" + (sFevChild == null ? "" : ", a test child was made") + " (Generations; buy_object type Dishwasher first)");
            FevWashReady();
        }

        // A child of the played household beside one of its Sims on a lot with a dishwasher; undo takes it away again.
        static void FevChild()
        {
            Household h = Household.ActiveHousehold;
            Sim near = null;
            foreach (Sim s in h.Sims)
                if (near == null && s != null && !s.HasBeenDestroyed && s.InWorld && s.LotCurrent != null && s.LotCurrent.GetObjects<Dishwasher>().Length > 0) near = s;
            if (near == null) throw new McpException("setup: nobody of the played household is on a lot with a dishwasher");
            SimDescription d = Sims3.Gameplay.CAS.Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: no test child was made");
            d.FirstName = "Test"; d.LastName = "Child";
            sFevChild = d;
            h.Add(d);
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(near.Position);
            f.RequiredRoomID = near.RoomId;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(near, f, out pos, out fwd)) pos = near.Position;
            if (d.Instantiate(pos) == null) throw new McpException("setup: the test child did not come into the world");
        }

        static void FevWashFind()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.CanBePunished && !s.IsSleeping && s.LotCurrent != null)
                    foreach (Dishwasher d in s.LotCurrent.GetObjects<Dishwasher>())
                        if (sFevSim == null && d.InWorld && !d.Repairable.Broken) { sFevSim = s; sFevWasher = d; }
        }

        static void FevWashReady()
        {
            object[] row = { Punishment.AbsolvingActionType.DoingDishes, 0f };
            typeof(Punishment).GetMethod("TryGetTroublePointsForAbsolvingAction", kFevAll).Invoke(null, row);
            sFevRow = (float)row[1];
            if (sFevRow <= 1f) throw new McpException("setup: EA's table gives no points for the dishes (" + sFevRow + ")");
            sFevSim.InteractionQueue.CancelAllInteractions();
            sFevWas = Punishment.GetTroublePointsForSim(sFevSim);
            Punishment.ApplyTroublePointsToSim(sFevSim, kFevTrouble - sFevWas);
            // beside the dishwasher and without own ideas until undo: only our orders run, and the way is short
            sFevAt = sFevSim.Position;
            sFevSim.Autonomy.IncrementAutonomyDisabled();
            sFevHeld = true;
            sFevSim.Motives.MaxEverything();  // no need sends him away between the washes
        }

        // EA puts away what a Sim holds when the order before ends (InteractionQueue, after each order). So he gets a plate only when he has
        // no order at all, and the wash is the next thing he does. "yet": repro.ts asks again.
        static void FevIdle()
        {
            InteractionInstance now = sFevSim.CurrentInteraction;
            if (now != null || sFevSim.InteractionQueue.Count > 0 || sFevSim.Posture != sFevSim.Standing)
                throw new McpException("setup: the Sim is not free yet (current order " + (now == null ? "none" : now.GetType().Name) + ", orders " + sFevSim.InteractionQueue.Count + ", standing " + (sFevSim.Posture == sFevSim.Standing) + ")");
        }

        // Every wash starts from a free place beside the dishwasher: the one before leaves him in its footprint, and then the next route can fail at once.
        static void FevWashHere()
        {
            FevIdle();
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(sFevWasher.Position);
            f.RequiredRoomID = sFevWasher.RoomId;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(sFevSim, f, out pos, out fwd)) throw new McpException("setup: no room for the Sim beside the dishwasher");
            sFevSim.SetPosition(pos);
            sFevSim.SetForward(fwd);
            sFevMark = Punishment.GetTroublePointsForSim(sFevSim);
            FevWash();
        }

        static bool FevWaiting() { return sFevOrder != null && new List<InteractionInstance>(sFevSim.InteractionQueue.InteractionList).Contains(sFevOrder); }

        static void FevWash()
        {
            Sim s = sFevSim;
            if (sFevWasher.Repairable.Broken) sFevWasher.Repairable.ForceRepaired(s);  // a wash can break it, and a broken one takes no order
            if (s.CarryStateMachine != null) CarrySystem.ExitCarry(s);
            GameObject plate = GlobalFunctions.CreateObjectOutOfWorld("Plate") as GameObject;
            if (!(plate is ICarryable)) throw new McpException("setup: no plate to carry");
            sFevPlates.Add(plate);
            plate.SetPosition(s.Position);
            plate.AddToWorld();
            CarrySystem.EnterWhileHolding(s, (ICarryable)plate);
            if (s.GetObjectInRightHand() != plate) throw new McpException("setup: the Sim does not hold the plate");
            sFevOrder = Dishwasher.UseDishwasher.Singleton.CreateInstance(sFevWasher, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!s.InteractionQueue.Add(sFevOrder))
                throw new McpException("setup: the wash did not go into the queue");
        }

        static void FevWashStep(string op)
        {
            // "yet": repro.ts asks again
            if (op == "stop" && sFevSim.CurrentInteraction != sFevOrder && !FevWaiting())
            {
                ExitReason why = sFevSim.ExitReason;
                FevWashHere();
                throw new McpException("setup: the wash to be broken off was over before it could be stopped (exit reason " + why + "), ordered again, not begun yet");
            }
            if (op == "stop" ? sFevSim.CurrentInteraction != sFevOrder : FevWaiting())
                throw new McpException("setup: the wash " + (op == "stop" ? "has not begun yet" : "is not over yet") + " (current order " + (sFevSim.CurrentInteraction == null ? "none" : sFevSim.CurrentInteraction.GetType().Name) + ")");
            if (op == "stop" && sFevSim.GetObjectInRightHand() != sFevPlates[sFevPlates.Count - 1]) throw new McpException("setup: the Sim washes without the plate");
            if (op != "stop")
            {
                FevIdle();
                if (!sFevPlates[sFevPlates.Count - 1].HasBeenDestroyed)
                    throw new McpException("setup: the wash is over but its plate is still there (in the hand " + (sFevSim.GetObjectInRightHand() == sFevPlates[sFevPlates.Count - 1]) + ", " + (sFevSim.Position - sFevWasher.Position).Length().ToString("0.0") + " m from the dishwasher, in use " + sFevWasher.InUse + ", broken " + sFevWasher.Repairable.Broken + ")");
            }
            float now = Punishment.GetTroublePointsForSim(sFevSim);
            if (op == "break") { sFevFull = sFevMark - now; sFevGone1 = sFevPlates[0].HasBeenDestroyed; FevWashHere(); }
            else if (op == "stop") { sFevStopped = true; sFevSim.AddExitReason(ExitReason.UserCanceled); }
            else if (op == "calm")
            {
                sFevBroken = sFevMark - now;
                typeof(Punishment).GetMethod("ClearPunishment", kFevAll).Invoke(sFevSim.Punishment, null);
                Punishment.ApplyTroublePointsToSim(sFevSim, -100f);
                FevWashHere();
            }
            else throw new McpException("unknown op " + op);
        }

        // Half of EA's points is the line between "counted" and the small loss by time.
        static void FevWashRead()
        {
            bool third = sFevPlates.Count == 3 && sFevPlates[2].HasBeenDestroyed;
            sFevBug = sFevFull < sFevRow / 2f;
            sFevCtl = sFevGone1 && sFevStopped && sFevBroken < sFevRow / 2f && third && Punishment.GetTroublePointsForSim(sFevSim) == 0f;
            sFevWhat = "a finished wash takes " + sFevFull.ToString("0.0") + " of EA's " + sFevRow.ToString("0.0") + " points, a broken off one " + sFevBroken.ToString("0.0") + " (running when stopped " + sFevStopped + "), washed first " + sFevGone1 + ", washed without trouble " + third;
        }

        static void FevUndo()
        {
            Sim s = sFevSim;
            if (s != null && !s.HasBeenDestroyed && sFevWasher != null)
            {
                s.InteractionQueue.CancelAllInteractions();
                if (s.CarryStateMachine != null) CarrySystem.ExitCarry(s);
                if (sFevWas <= 0f && s.Punishment != null) typeof(Punishment).GetMethod("ClearPunishment", kFevAll).Invoke(s.Punishment, null);
                Punishment.ApplyTroublePointsToSim(s, sFevWas - Punishment.GetTroublePointsForSim(s));
                if (sFevHeld) { s.Autonomy.DecrementAutonomyDisabled(); s.SetPosition(sFevAt); }
            }
            foreach (GameObject g in sFevPlates) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFevPlates.Clear();
            if (sFevFood != null && !sFevFood.HasBeenDestroyed) sFevFood.Destroy();
            if (sFevChild != null)
            {
                if (sFevChild.CreatedSim != null && !sFevChild.CreatedSim.HasBeenDestroyed) sFevChild.CreatedSim.Destroy();
                if (sFevChild.Household != null) sFevChild.Household.Remove(sFevChild);
                sFevChild.Dispose();
                sFevChild = null;
            }
            sFevHeld = false; sFevOrder = null;
            sFevSim = null; sFevFood = null; sFevWasher = null; sFevBase = null; sFevWhat = null;
            sFevWas = sFevRow = sFevMark = sFevFull = sFevBroken = 0f; sFevBug = sFevCtl = sFevGone1 = sFevStopped = false;
        }
    }
}
