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
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/11704 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The ball is made for the test; the search is told to find nothing for this Sim, in both arms.
    public static partial class Handlers
    {
        static void RegisterForceNoSpotWord()
        {
            Dispatcher.Register("nospotword_force", delegate (Args a) { return FnwRun(a, 0); });
        }

        static readonly string[] kFnwSwitch = { "nospotword" };
        static readonly int[] kFnwWould = { 104240 };
        const BindingFlags kFnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFnwBase;
        static bool sFnwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FnwPick(params Sim[] not)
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
        static T FnwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFnwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFnwMade = new List<GameObject>();
        delegate void FnwVoidFn();
        static object FnwGet(object o, Type t, string f) { return t.GetField(f, kFnwAll).GetValue(o); }
        static void FnwSet(object o, Type t, string f, object v) { t.GetField(f, kFnwAll).SetValue(o, v); }
        static Delegate FnwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFnwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FnwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFnwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFnwSim, sFnwOther;
        static bool sFnwBug, sFnwDone;
        static string sFnwWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FnwWork();
        static void FnwTask(FnwWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFnwWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFnwDone = true;
            }));
        }

        static void FnwWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FnwCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFnwMade.Add(t);
            return t;
        }

        static GameObject sFnwBag;

        // This Sim finds no place for anything until it is taken back (the same in both arms).
        static void FnwNoPlace(Sim s)
        {
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (t == null) t = a.GetType("Ts3Fixes.Fixes");
            FieldInfo f = t == null ? null : t.GetField("sNspTest");
            if (f == null) throw new McpException("Ts3Fixes.Fixes.sNspTest not found (ts3fixes not loaded, or an older package)");
            f.SetValue(null, s);
        }

        static object FnwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFnwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FnwUndo(); sFnwSet = true; FnwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFnwSet; FnwUndo(); return r; }
            if (!sFnwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104242) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFnwBase = (int[])c.Clone(); FnwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFnwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFnwWould[part];
            int would = c[ws] - sFnwBase[ws], fixd = c[ws + 1] - sFnwBase[ws + 1], err = c[ws + 2] - sFnwBase[ws + 2];
            bool bug;
            string detail = FnwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FnwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFnwSwitch[part];
            switch (sw)
            {
                case "nospotword":
                {
                    Household h = Household.ActiveHousehold;
                    if (h != null) foreach (Sim s in h.Sims) if (sFnwSim == null && s.IsHuman && s.InWorld && s.SimDescription.TeenOrAbove && !s.IsSleeping && s.Parent == null) sFnwSim = s;
                    if (sFnwSim == null) throw new McpException("nospotword_force: no Sim of the player who is free");
                    sFnwSim.InteractionQueue.CancelAllInteractions();
                    sFnwBag = FnwCls<HackySackObject>();
                    if (!sFnwSim.Inventory.TryToAdd(sFnwBag)) throw new McpException("the Sim cannot take the ball");
                    break;
                }
            }
        }

        static void FnwTrigger(int part, Dictionary<string, object> r)
        {
            sFnwDone = false; sFnwBug = false; sFnwWhat = "the action has not ended";
            string sw = kFnwSwitch[part];
            switch (sw)
            {
                case "nospotword":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[104241];
                    Sim s = sFnwSim;
                    FnwNoPlace(s);
                    InteractionInstance i = FnwMake(typeof(HackySack.PlayHacky), sFnwBag, s), next = FnwMake(typeof(HackySack.PlayHacky), sFnwBag, s);
                    if (!s.InteractionQueue.Add(i) || !s.InteractionQueue.Add(next)) throw new McpException("nospotword_force: the order was refused");
                    FnwTask(delegate
                    {
                        FnwWaitEnd(s, i, 1200);
                        int said = c[104241] - was;
                        FnwWaitEnd(s, next, 1200);
                        HackySack.PlayHacky p = i as HackySack.PlayHacky;
                        sFnwBug = said == 0;
                        sFnwWhat = "an order without a place has ended " + !s.InteractionQueue.HasInteraction(i) + ", the helper object is gone " + (p == null || p.mJig == null) + ", the Sim showed it " + said + " times, the next order had its turn " + !s.InteractionQueue.HasInteraction(next);
                    });
                    break;
                }
            }
        }

        static string FnwRead(int part, out bool bug)
        {
            bug = sFnwBug;
            return sFnwWhat;
        }

        static void FnwUndo()
        {
            FnwNoPlace(null);
            if (sFnwBag != null && !sFnwBag.HasBeenDestroyed && sFnwSim != null && sFnwSim.Inventory.Contains(sFnwBag)) sFnwSim.Inventory.RemoveByForce(sFnwBag);
            sFnwBag = null;
            if (sFnwSim != null && !sFnwSim.HasBeenDestroyed) sFnwSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFnwMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFnwMade.Clear();
            sFnwSim = null; sFnwOther = null; sFnwWhat = null; sFnwBug = false; sFnwDone = false;
            sFnwSet = false; sFnwBase = null;
        }
    }
}
