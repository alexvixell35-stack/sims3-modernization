using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12341, ops start, step, read, undo as in docs/12336; walkerwalk_save: setup, loaded, undo. "read" prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". An error that begins with "setup:" says nothing about the fix.
    // Never save afterwards (walkerwalk-saveload makes and deletes its own scratch save).
    public static partial class Handlers
    {
        static void RegisterForcePairsReturn()
        {
            Dispatcher.Register("candyrun_force", PrsfCandy);
            Dispatcher.Register("walkerwalk_force", PrsfWalker);
            Dispatcher.Register("stagedeathautonomy_force", PrsfStage);
            Dispatcher.Register("gnomegrabwalk_force", PrsfGnome);
            Dispatcher.Register("snoopleak_force", PrsfSnoop);
            Dispatcher.Register("walkerwalk_save", PrsfSave);
        }

        const BindingFlags kPrsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static object PrsfCandy(Args a) { RequireLive(); return PrsfOp(a, "candyrun"); }
        static object PrsfWalker(Args a) { RequireLive(); return PrsfOp(a, "walkerwalk"); }
        static object PrsfStage(Args a) { RequireLive(); return PrsfOp(a, "stagedeathautonomy"); }
        static object PrsfGnome(Args a) { RequireLive(); return PrsfOp(a, "gnomegrabwalk"); }
        static object PrsfSnoop(Args a) { RequireLive(); return PrsfOp(a, "snoopleak"); }

        static IEnumerable<string> PrsfRunOf(string sw)
        {
            return sw == "candyrun" ? PrsfCandyRun() : sw == "walkerwalk" ? PrsfWalkerRun() : sw == "gnomegrabwalk" ? PrsfGnomeRun() : sw == "snoopleak" ? PrsfSnoopRun() : PrsfStageRun();
        }

        delegate bool PrsfCond();
        delegate bool PrsfWant(Sim s);
        delegate void PrsfBack();

        static IEnumerator<string> sPrsfRun;
        static string sPrsfSwitch, sPrsfState, sPrsfError, sPrsfWhat;
        static bool sPrsfDone, sPrsfBug, sPrsfGood;
        static int[] sPrsfBase;
        static int sPrsfWould, sPrsfFixed;
        static readonly List<PrsfBack> sPrsfBack = new List<PrsfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sPrsfPicked = new List<Sim>();


        static object PrsfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = PrsfUndo(); return r; }
            if (op == "start")
            {
                PrsfUndo();
                sPrsfSwitch = sw;
                sPrsfRun = PrsfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sPrsfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sPrsfRun != null)
                {
                    try
                    {
                        if (sPrsfRun.MoveNext()) sPrsfState = sPrsfRun.Current;
                        else { sPrsfRun = null; sPrsfDone = true; sPrsfState = "done"; }
                    }
                    catch (Exception e) { sPrsfRun = null; sPrsfError = sPrsfState + ": " + e.Message; }
                }
                r["done"] = sPrsfDone; r["state"] = sPrsfState;
                if (sPrsfError != null) r["error"] = sPrsfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sPrsfDone) throw new McpException(sw + "_force: the run is not finished: " + (sPrsfError ?? sPrsfState));
            string verdict = sPrsfBug && !sPrsfGood && sPrsfWould > 0 && sPrsfFixed == 0 ? "BROKEN" : sPrsfGood && !sPrsfBug && sPrsfFixed > 0 && sPrsfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sPrsfWhat + "; controls ok; would " + sPrsfWould + ", fixed " + sPrsfFixed + "; verdict: " + verdict;
            return r;
        }


        static int PrsfUndo()
        {
            int n = sPrsfBack.Count;
            sPrsfRun = null; sPrsfSwitch = null; sPrsfState = null; sPrsfError = null; sPrsfWhat = null; sPrsfBase = null;
            sPrsfDone = sPrsfBug = sPrsfGood = false; sPrsfWould = sPrsfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sPrsfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("pairs return undo: " + e.Message); }
            sPrsfBack.Clear();
            return n;
        }


        static int[] PrsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117679) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void PrsfMark() { sPrsfBase = (int[])PrsfCounters().Clone(); }

        static int PrsfMoved(int which)
        {
            string sw = sPrsfSwitch;
            if (sw == "gnomegrabwalk") { int g = which == 0 ? 7441 : which == 1 ? 7440 : 7442; return PrsfCounters()[g] - sPrsfBase[g]; }  // docs/986 counts in this order
            if (sw == "snoopleak")  // docs/986: 7443 walk styles given back, 7444 alarms removed, 7445 would, 7446 errors
            {
                int[] c = PrsfCounters();
                return which == 0 ? c[7445] - sPrsfBase[7445] : which == 1 ? c[7443] + c[7444] - sPrsfBase[7443] - sPrsfBase[7444] : c[7446] - sPrsfBase[7446];
            }
            int slot = (sw == "candyrun" ? 117671 : sw == "walkerwalk" ? 117674 : 117677) + which;
            return PrsfCounters()[slot] - sPrsfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void PrsfTake()
        {
            sPrsfWould = PrsfMoved(0); sPrsfFixed = PrsfMoved(1);
            if (PrsfMoved(2) != 0) throw new McpException("errors counted: " + PrsfMoved(2));
        }

        static void PrsfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (PrsfMoved(0) != 0 || PrsfMoved(1) != 0 || PrsfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }


        static IEnumerable<string> PrsfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static IEnumerable<string> PrsfUntil(string what, float minutes, PrsfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance PrsfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }


        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim PrsfPick(PrsfWant want)
        {
            if (sPrsfPicked.Count == 0) sPrsfBack.Add(delegate { sPrsfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sPrsfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sPrsfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sPrsfBack.Add(delegate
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


        static void PrsfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // Puts a new thing on free ground near the Sim; undo takes it away.
        static GameObject PrsfPut(IGameObject made, Sim near)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack or Store content missing?)");
            sPrsfBack.Add(delegate { PrsfDestroy(o); });
            Vector3 p = near.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd)) throw new McpException("setup: no free place near the Sim");
            o.SetPosition(p);
            o.SetForward(fwd);
            o.AddToWorld();
            return o;
        }


        static int PrsfAsks(Sim s, Sim.WalkStyle style)
        {
            return ((IDictionary<Sim.WalkStyle, int>)typeof(SimRoutingComponent).GetField("mWalkStyleRequests", kPrsfAll).GetValue(s.SimRoutingComponent))[style];
        }

        // Undo: the Sim gets back the number of requests he had.
        static void PrsfKeep(Sim s, Sim.WalkStyle style)
        {
            int was = PrsfAsks(s, style);
            sPrsfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                while (PrsfAsks(s, style) > was) s.UnrequestWalkStyle(style);
                while (PrsfAsks(s, style) < was) s.RequestWalkStyle(style);
            });
        }

        // ---- candyrun

        // Pieces of candy by EA's own call, then the end of the moodlet. Returns the "run" requests afterwards.
        static int PrsfEat(Sim s, int pieces)
        {
            for (int i = 0; i < pieces; i++) s.BuffManager.AddElement(BuffNames.SugarHigh, Origin.FromCandy);
            BuffSugarHigh.BuffInstanceSugarHigh b = s.BuffManager.GetElement(BuffNames.SugarHigh) as BuffSugarHigh.BuffInstanceSugarHigh;
            if (b == null || b.PiecesConsumed != pieces) throw new McpException("setup: the moodlet counts " + (b == null ? "nothing" : b.PiecesConsumed + " pieces") + ", not " + pieces);
            s.BuffManager.RemoveElement(BuffNames.SugarHigh);
            return PrsfAsks(s, Sim.WalkStyle.Run);
        }

        static IEnumerable<string> PrsfCandyRun()
        {
            int from = BuffSugarHigh.kNumPiecesForSugarHigh, most = BuffSugarHigh.kNumPiecesForToothAche;
            Sim s = PrsfPick(delegate (Sim x) { return !x.BuffManager.HasElement(BuffNames.SugarHigh) && !x.BuffManager.HasElement(BuffNames.ToothAche); });
            PrsfKeep(s, Sim.WalkStyle.Run);
            float fat = s.SimDescription.Weight, fit = s.SimDescription.Fitness;
            sPrsfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.BuffManager.RemoveElement(BuffNames.SugarHigh); s.SimDescription.SetBodyShape(fat, fit); } });
            yield return "resident ready";
            int was = PrsfAsks(s, Sim.WalkStyle.Run);
            PrsfMark();
            PrsfControl("exactly " + from + " pieces", PrsfEat(s, from) == was);
            yield return "control done";
            s.RequestWalkStyle(Sim.WalkStyle.Run);  // somebody else's
            PrsfControl("exactly " + from + " pieces beside somebody else's request", PrsfEat(s, from) == was + 1);
            yield return "second control done";
            PrsfMark();
            int few = PrsfEat(s, from - 1) - was - 1;
            while (PrsfAsks(s, Sim.WalkStyle.Run) < was + 1) s.RequestWalkStyle(Sim.WalkStyle.Run);
            int many = PrsfEat(s, most) - was - 1;
            PrsfTake();
            sPrsfWhat = most + " pieces, Sugar High over: " + many + " run requests left; " + (from - 1) + " pieces: somebody else's request " + (few == 0 ? "stays" : "gone");
            sPrsfBug = many == most - from && few == -1; sPrsfGood = many == 0 && few == 0;
        }

        // ---- walkerwalk

        // EA's posture and its request (the line of the order "put in the walker"); the Store's walker and animations are in no pack.
        static void PrsfIntoWalker(Sim s, WalkerClassic w)
        {
            typeof(WalkerClassic).GetField("mChildSimId", kPrsfAll).SetValue(w, s.SimDescription.SimDescriptionId);
            s.Posture = new WalkerClassic.InWalkerPosture(s, w);
            s.SimRoutingComponent.RequestWalkStyle(Sim.WalkStyle.Walk);
        }

        static Type PrsfFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return t;
            }
            throw new McpException("setup: ts3fixes not loaded");
        }

        static string PrsfHeal() { return (string)PrsfFixes().GetMethod("PairsReturnCheck", kPrsfAll).Invoke(null, new object[] { "heal" }); }

        static IEnumerable<string> PrsfWalkerRun()
        {
            Sim s = PrsfPick(delegate (Sim x) { return PrsfAsks(x, Sim.WalkStyle.Walk) == 0; }), other = PrsfPick(null);
            PrsfKeep(s, Sim.WalkStyle.Walk);
            WalkerClassic w = PrsfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(WalkerClassic).FullName, null), s) as WalkerClassic;
            if (w == null) throw new McpException("setup: the game makes no object with the class WalkerClassic");
            sPrsfBack.Add(delegate { if (!s.HasBeenDestroyed) s.Posture = s.Standing; });
            foreach (string x in PrsfUntil("the Sims become idle", 60f, delegate { return s.InteractionQueue.Count == 0 && object.ReferenceEquals(s.Posture, s.Standing); })) yield return x;

            // control: a request another Sim's order holds is nobody's leftover
            PrsfMark();
            // SIMULATED: EA's order is put into the queue without EA's test and taken out in the same step, so it never runs
            InteractionInstance holder = Sim.DeathReaction.Singleton.CreateInstance(other, other, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<InteractionInstance> queue = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kPrsfAll).GetValue(other.InteractionQueue);
            queue.Add(holder);
            sPrsfBack.Add(delegate { queue.Remove(holder); });
            typeof(InteractionInstance).GetMethod("RequestWalkStyle", kPrsfAll, null, new Type[] { typeof(Sim), typeof(Sim.WalkStyle) }, null).Invoke(holder, new object[] { s, Sim.WalkStyle.Walk });
            PrsfHeal();
            PrsfControl("a request held by an order", PrsfAsks(s, Sim.WalkStyle.Walk) == 1);
            typeof(InteractionInstance).GetMethod("ClearRequestedWalkStyles", kPrsfAll, null, new Type[] { typeof(Sim) }, null).Invoke(holder, new object[] { s });
            if (PrsfAsks(s, Sim.WalkStyle.Walk) != 0) throw new McpException("setup: the order did not take its request back");
            queue.Remove(holder);
            yield return "control done";

            PrsfMark();
            PrsfIntoWalker(s, w);
            s.Posture = s.Standing;                    // as "take out" does
            int taken = PrsfAsks(s, Sim.WalkStyle.Walk);
            PrsfIntoWalker(s, w);
            w.SetObjectToReset();                      // EA's reset and sale
            foreach (string x in PrsfUntil("the walker is reset", 30f, delegate { return object.ReferenceEquals(s.Posture, s.Standing) && s.InteractionQueue.Count == 0; })) yield return x;
            int reset = PrsfAsks(s, Sim.WalkStyle.Walk) - taken;
            s.SimRoutingComponent.RequestWalkStyle(Sim.WalkStyle.Walk);  // a leftover of an old save
            PrsfHeal();
            int old = PrsfAsks(s, Sim.WalkStyle.Walk);
            PrsfTake();
            sPrsfWhat = "walk requests left after take out " + taken + ", after a reset of the walker " + reset + ", after the look at old saves " + old;
            sPrsfBug = taken == 1 && reset == 1 && old == 3; sPrsfGood = taken == 0 && reset == 0 && old == 0;
        }

        static ulong sPrsfSaved;

        static object PrsfSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "loaded");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                PrsfUndo();
                Sim s = PrsfPick(delegate (Sim x) { return PrsfAsks(x, Sim.WalkStyle.Walk) == 0 && object.ReferenceEquals(x.Posture, x.Standing); });  // autonomy off: he is idle after the load
                sPrsfSaved = s.SimDescription.SimDescriptionId;
                s.SimRoutingComponent.RequestWalkStyle(Sim.WalkStyle.Walk);
                r["line"] = "walkerwalk before the save: walk requests " + PrsfAsks(s, Sim.WalkStyle.Walk) + "; verdict: BROKEN";
                return r;
            }
            Sim now = SimDescription.GetCreatedSim(sPrsfSaved);
            if (op == "undo")
            {
                sPrsfBack.Clear(); PrsfUndo();  // the delegates belong to the world before the load
                if (now != null && sPrsfSaved != 0) { now.Autonomy.DecrementAutonomyDisabled(); while (PrsfAsks(now, Sim.WalkStyle.Walk) > 0) now.UnrequestWalkStyle(Sim.WalkStyle.Walk); }
                sPrsfSaved = 0;
                return r;
            }
            if (now == null) throw new McpException("setup: the Sim is not in the loaded world");
            int n = PrsfAsks(now, Sim.WalkStyle.Walk);
            int[] c = PrsfCounters();
            r["line"] = "walkerwalk after the load: walk requests " + n + ", orders " + now.InteractionQueue.Count + ", fixed " + c[117675] + ", errors " + c[117676] + "; verdict: " + (n > 0 ? "LOST" : c[117675] > 0 && c[117676] == 0 ? "HEALED" : "NOBUG");
            return r;
        }

        // ---- stagedeathautonomy

        static int PrsfOff(Sim s) { return (int)typeof(Autonomy).GetField("mAutonomyDisabledCount", kPrsfAll).GetValue(s.Autonomy); }

        // Kill for real; the death order is taken out of the queue at once. What its Run and the Reaper's rescue do to the count follows by hand.
        static int PrsfDie(Sim s, SimDescription.DeathType death)
        {
            int was = PrsfOff(s);
            if (!s.Kill(death)) throw new McpException("setup: EA refuses the death (a played Sim must be on the lot)");
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) 
            {
                Urnstone.KillSim kill = i as Urnstone.KillSim;
                if (kill == null) continue;
                kill.CancelDeath = false;  // else EA's Cleanup gives the autonomy back here already, before anything has taken it
                s.InteractionQueue.RemoveInteractionByRef(kill);
            }
            if (s.InteractionQueue.HasInteractionOfType(Urnstone.KillSim.Singleton)) throw new McpException("setup: the death order is still there");
            s.Autonomy.IncrementAutonomyDisabled();
            s.Autonomy.DecrementAutonomyDisabled();
            return PrsfOff(s) - was;
        }

        static IEnumerable<string> PrsfStageRun()
        {
            Sim played = Sim.ActiveActor;
            if (played == null || played.LotCurrent == null || played.LotCurrent.IsWorldLot) throw new McpException("setup: the played Sim is on no lot");
            Sim s = PrsfPick(null);  // the pick itself holds one "autonomy off": somebody else's
            Vector3 p = played.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) throw new McpException("setup: no free place near the played Sim");
            s.SetPosition(p);
            bool socials = s.SimDescription.ShowSocialsOnSim;
            int own = PrsfOff(s);
            sPrsfBack.Add(delegate
            {
                if (s.HasBeenDestroyed) return;
                s.SimDescription.SetDeathStyle(SimDescription.DeathType.None, false);
                s.SimDescription.ShowSocialsOnSim = socials;
                while (PrsfOff(s) > own) s.Autonomy.DecrementAutonomyDisabled();
                while (PrsfOff(s) < own) s.Autonomy.IncrementAutonomyDisabled();
            });
            foreach (string x in PrsfRest("the resident is brought to the lot", 2)) yield return x;
            PrsfMark();
            int plain = PrsfDie(s, SimDescription.DeathType.WateryGrave);
            PrsfControl("an ordinary death (autonomy locks " + plain + " more than before)", plain == 0);
            yield return "control done";
            PrsfMark();
            s.SimDescription.SetDeathStyle(SimDescription.DeathType.WateryGrave, false);  // what the failed trick does on stage
            s.SimDescription.ShowSocialsOnSim = false;
            s.Autonomy.IncrementAutonomyDisabled();
            PrsfDie(s, SimDescription.DeathType.WateryGrave);
            int left = PrsfOff(s) - own;
            PrsfTake();
            sPrsfWhat = "died on stage and rescued: autonomy still switched off " + left + " times, somebody else's lock kept " + (PrsfOff(s) >= own);
            sPrsfBug = left == 1; sPrsfGood = left == 0;
        }

        // ---- gnomegrabwalk (docs/986)

        // SIMULATED, nobody walks: the fix's own first step of the order, EA's StartSneaking (what the route calls near the gnome), then
        // EA's Cleanup, which is all that a reset still runs. The control gives the request back first, as EA's Run does after the route.
        static IEnumerable<string> PrsfGnomeRun()
        {
            Sim s = PrsfPick(null);
            PrsfKeep(s, Sim.WalkStyle.Sneak); PrsfKeep(s, Sim.WalkStyle.Run);
            Type order = typeof(MagicGnomeBase).GetNestedType("GrabAngryGnome", kPrsfAll), fixes = PrsfFixes();
            MagicGnomeBase g = PrsfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(MagicGnome).FullName, null), s) as MagicGnomeBase;
            if (g == null) throw new McpException("setup: the game makes no gnome");
            // by its parameters: another file of the fixes may have a method of this name too
            MethodInfo begin = fixes.GetMethod("OsBegin", kPrsfAll, null, new Type[] { typeof(InteractionInstance), typeof(Sim.WalkStyle[]), typeof(int) }, null);
            if (begin == null) throw new McpException("setup: the fix has no first step for this order");
            g.IsAngry = true;
            sPrsfBack.Add(delegate { if (!g.HasBeenDestroyed) g.IsAngry = false; });
            foreach (string x in PrsfRest("the gnome is angry", 2)) yield return x;
            int was = PrsfAsks(s, Sim.WalkStyle.Sneak);
            for (int turn = 0; turn < 2; turn++)  // 0: the control, he got there; 1: reset while he sneaks
            {
                PrsfMark();
                InteractionInstance i = ((InteractionDefinition)order.GetField("Singleton", kPrsfAll).GetValue(null)).CreateInstance(g, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                begin.Invoke(null, new object[] { i, fixes.GetField("kOsGrabStyles", kPrsfAll).GetValue(null), 7442 });
                order.GetMethod("StartSneaking", kPrsfAll).Invoke(i, new object[] { null, null });
                if (PrsfAsks(s, Sim.WalkStyle.Sneak) != was + 1) throw new McpException("setup: EA's step asked for no sneaking");
                if (turn == 0) s.UnrequestWalkStyle(Sim.WalkStyle.Sneak);
                i.Cleanup();
                if (turn == 0) PrsfControl("he reaches the gnome", PrsfAsks(s, Sim.WalkStyle.Sneak) == was);
            }
            int left = PrsfAsks(s, Sim.WalkStyle.Sneak) - was;
            PrsfTake();
            sPrsfWhat = "order broken off while sneaking up to an angry gnome (SIMULATED): " + left + " sneak requests left";
            sPrsfBug = left == 1; sPrsfGood = left == 0;
        }

        // ---- snoopleak (docs/986)

        // EA's order without EA's test, which wants an open opportunity for this lot and a magnifying glass.
        class PrsfSnoopDef : InteractionDefinition<Sim, Lot, PrivateEyeInteractions.SnoopForClues>
        {
            protected override bool Test(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return true; }
            protected override string GetInteractionName(Sim a, Lot target, InteractionObjectPair iop) { return "Snoop for Clues (test)"; }
        }

        // The Sim's alarms that call this order back. off: undo, take them away.
        static int PrsfSnoopAlarms(Sim s, InteractionInstance order, bool off)
        {
            AlarmManager g = AlarmManager.Global;
            System.Collections.IDictionary index = (System.Collections.IDictionary)typeof(AlarmManager).GetField("mGameObjectIndex", kPrsfAll).GetValue(g);
            System.Collections.IDictionary timers = (System.Collections.IDictionary)typeof(AlarmManager).GetField("mTimers", kPrsfAll).GetValue(g);
            int n = 0;
            if (!index.Contains(s)) return 0;
            foreach (object h in new System.Collections.ArrayList((System.Collections.ICollection)index[s]))
            {
                if (!timers.Contains(h)) continue;
                bool mine = false;
                foreach (object t in (System.Collections.IEnumerable)timers[h])
                {
                    Delegate d = t.GetType().GetField("CallBack", kPrsfAll).GetValue(t) as Delegate;
                    if (d != null && object.ReferenceEquals(d.Target, order)) mine = true;
                }
                if (!mine) continue;
                n++;
                if (off) g.RemoveAlarm((AlarmHandle)h);
            }
            return n;
        }

        static IEnumerable<string> PrsfSnoopRun()
        {
            Sim s = PrsfPick(delegate (Sim x) { return x.LotCurrent != null && !x.LotCurrent.IsWorldLot && x.LotCurrent == x.LotHome; });
            PrsfKeep(s, Sim.WalkStyle.Sneak);
            FieldInfo time = typeof(PrivateEyeInteractions.SnoopForClues).GetField("kTimeToSnoop", kPrsfAll);
            object shipped = time.GetValue(null);
            sPrsfBack.Add(delegate { time.SetValue(null, shipped); });
            s.RequestWalkStyle(Sim.WalkStyle.Sneak);  // somebody else's: must stay in both turns
            int was = PrsfAsks(s, Sim.WalkStyle.Sneak), alarms = 0;
            for (int turn = 0; turn < 2; turn++)  // 0: the control, a short snoop ends by itself; 1: reset in the middle of a long one
            {
                time.SetValue(null, turn == 0 ? 10f : 120f);
                PrsfMark();
                InteractionInstance i = PrsfOrder(new PrsfSnoopDef(), s.LotCurrent, s);
                sPrsfBack.Add(delegate { PrsfSnoopAlarms(s, i, true); });
                bool snooped = false;
                foreach (string x in PrsfUntil("he begins to snoop", 60f, delegate { snooped = PrsfSnoopAlarms(s, i, false) == 1 && PrsfAsks(s, Sim.WalkStyle.Sneak) == was + 1; return snooped || s.InteractionQueue.Count == 0; })) yield return x;
                if (!snooped) throw new McpException("setup: he never snooped");
                if (turn == 1) s.SetObjectToReset();
                foreach (string x in PrsfUntil("the order ends", 240f, delegate { return !new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); })) yield return x;
                foreach (string x in PrsfRest("the order has ended", 2)) yield return x;
                alarms = PrsfSnoopAlarms(s, i, false);
                if (turn == 0) PrsfControl("the snoop ends by itself", PrsfAsks(s, Sim.WalkStyle.Sneak) == was && alarms == 0);
            }
            int left = PrsfAsks(s, Sim.WalkStyle.Sneak) - was;
            PrsfTake();
            sPrsfWhat = "reset while snooping for clues: " + left + " sneak requests and " + alarms + " snoop alarms left";
            sPrsfBug = left == 1 && alarms == 1; sPrsfGood = left == 0 && alarms == 0;
        }
    }
}
