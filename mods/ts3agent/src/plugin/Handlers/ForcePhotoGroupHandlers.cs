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

namespace Ts3Agent
{
    // Forced repros for docs/11201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // photogroup: a session for two Sims, one counts as inside, the other never took the order; then EA's own look is run once.
    public static partial class Handlers
    {
        static void RegisterForcePhotoGroup()
        {
            Dispatcher.Register("photogroup_force", delegate (Args a) { return FpgRun(a, 0); });
            Dispatcher.Register("photopets_force", delegate (Args a) { return FpgRun(a, 1); });
        }

        static readonly string[] kFpgSwitch = { "photogroup", "photopets" };
        static readonly int[] kFpgWould = { 99020, 99023 };
        const BindingFlags kFpgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpgBase;
        static bool sFpgSet;
        delegate bool FpgAskFn(Sim a, Sim b);
        static Sims3.Gameplay.Objects.RabbitHoles.GreetingCardRabbitHole sFpgHole;
        static Sims3.Gameplay.Utilities.GreetingCardTakePhotoHelper sFpgSession;
        static Sim sFpgA, sFpgB;
        static bool sFpgOffered;

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpgPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FpgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpgMade = new List<GameObject>();
        delegate void FpgVoidFn();
        static object FpgGet(object o, Type t, string f) { return t.GetField(f, kFpgAll).GetValue(o); }
        static void FpgSet(object o, Type t, string f, object v) { t.GetField(f, kFpgAll).SetValue(o, v); }
        static Delegate FpgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FpgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object FpgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpgUndo(); sFpgSet = true; FpgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpgSet; FpgUndo(); return r; }
            if (!sFpgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 99025) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpgBase = (int[])c.Clone(); FpgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpgWould[part];
            int would = c[ws] - sFpgBase[ws], fixd = c[ws + 1] - sFpgBase[ws + 1], err = c[ws + 2] - sFpgBase[ws + 2];
            bool bug;
            string detail = FpgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpgSwitch[part];
            switch (sw)
            {
                case "photogroup":
                {
                    foreach (Sims3.Gameplay.Objects.RabbitHoles.GreetingCardRabbitHole h in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.RabbitHoles.GreetingCardRabbitHole>())
                        if (h != null && !h.HasBeenDestroyed && h.PhotoSession == null && h.RabbitHoleProxy != null && h.RabbitHoleProxy.ActorsUsingMe.Count == 0) { sFpgHole = h; break; }
                    if (sFpgHole == null) throw new McpException("photogroup_force: no empty city hall, school or science lab in this town");
                    sFpgA = FpgPick();
                    sFpgB = FpgPick(sFpgA);
                    sFpgA.Autonomy.IncrementAutonomyDisabled();  // else he takes a new order before the trigger
                    sFpgB.Autonomy.IncrementAutonomyDisabled();
                    sFpgHeld = true;
                    break;
                }
                case "photopets":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.IsPet && s.SimDescription != null) { sFpgB = s; break; }
                    if (sFpgB == null) throw new McpException("photopets_force: no pet in this town (Pets, and a save with one)");
                    sFpgA = FpgPick(sFpgB);
                    Sims3.Gameplay.Socializing.Relationship.Get(sFpgA, sFpgB, true);
                    break;
                }
            }
        }

        static void FpgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpgSwitch[part];
            switch (sw)
            {
                case "photogroup":
                {
                    if (sFpgA.InteractionQueue.Count > 0) { string was = FpgHead(sFpgA); sFpgA.InteractionQueue.CancelAllInteractions(); throw new McpException("photogroup_force: the first Sim is still busy with " + was); }
                    // All in one go: a reset of the building clears the session, and then the order ends at once.
                    sFpgSession = sFpgHole.PhotoSession = new Sims3.Gameplay.Utilities.GreetingCardTakePhotoHelper(sFpgHole, new List<SimDescription>(new SimDescription[] { sFpgA.SimDescription, sFpgB.SimDescription }), null);
                    if (!sFpgA.InteractionQueue.AddNext(sFpgHole.TakePhotoInteraction.CreateInstance(sFpgHole, sFpgA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("photogroup_force: the first Sim does not take the order");
                    sFpgHole.RabbitHoleProxy.AddToUseList(sFpgA);  // he counts as inside; the second Sim never took the order
                    FpgVoidFn look = (FpgVoidFn)FpgFn(typeof(FpgVoidFn), sFpgSession, typeof(Sims3.Gameplay.Utilities.GreetingCardTakePhotoHelper), "TryToTakePhoto");
                    sFpgSaid = "the look has not run";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        List<Sim> inside = sFpgHole.SimsForPhoto();
                        sFpgSaid = "at the look: inside " + (inside == null ? "none" : inside.Count.ToString()) + ", first Sim does " + FpgHead(sFpgA) + ", second Sim does " + FpgHead(sFpgB);
                        try { look(); }
                        catch (Exception e) { sFpgSaid += ", " + DescribeError(e); }
                    }));
                    break;
                }
                case "photopets":
                {
                    InteractionDefinition d = Sims3.Gameplay.Utilities.GreetingCardTakePhotoHelper.GetPhotoTakenWith.Singleton;
                    sFpgOffered = ((FpgAskFn)FpgFn(typeof(FpgAskFn), d, d.GetType(), "IsValidSim"))(sFpgA, sFpgB);
                    break;
                }
            }
        }

        static string sFpgSaid;
        static bool sFpgHeld;
        static string FpgHead(Sim s)
        {
            InteractionInstance i = s == null || s.HasBeenDestroyed || s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
            return i == null ? "nothing" : i.GetType().Name + (i.Target == sFpgHole ? " here" : "");
        }

        static string FpgRead(int part, out bool bug)
        {
            if (part == 0)
            {
                int state = Convert.ToInt32(FpgGet(sFpgSession, typeof(Sims3.Gameplay.Utilities.GreetingCardTakePhotoHelper), "mCurrentState"));
                bool over = FpgGet(sFpgSession, typeof(Sims3.Gameplay.Utilities.GreetingCardTakePhotoHelper), "mSimsExpected") == null;  // EA empties the session when the last Sim leaves it, and the step is the first one again
                bug = state == 0 && !over;
                return "two Sims were chosen, one is there and one never comes: the session is " + (over ? "over, everybody has left it" : state == 0 ? "still waiting" : state == 3 ? "done, photo taken" : "at step " + state) + " (" + sFpgSaid + ")";
            }
            bug = sFpgOffered;
            return "a pet the Sim knows is offered for the photo " + sFpgOffered;
        }

        static void FpgUndo()
        {
            if (sFpgHole != null)
            {
                if (sFpgA != null) sFpgHole.RabbitHoleProxy.RemoveFromUseList(sFpgA);
                sFpgHole.PhotoSession = null;
                sFpgHole = null;
            }
            if (sFpgA != null && !sFpgA.HasBeenDestroyed) sFpgA.InteractionQueue.CancelAllInteractions();
            if (sFpgHeld) foreach (Sim s in new Sim[] { sFpgA, sFpgB }) if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            sFpgHeld = false;
            sFpgA = sFpgB = null; sFpgSession = null; sFpgOffered = false;
            sFpgSet = false; sFpgBase = null;
        }
    }
}
