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
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Agent
{
    // Forced repros for docs/10102 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // An NPC at home stands for a Sim of the household. Actions go through the queue by EA's own last step without running;
    // undo clears the queue and puts the needs back.
    public static partial class Handlers
    {
        static void RegisterForceSkillReturn()
        {
            Dispatcher.Register("skillreturn_force", delegate (Args a) { return FsrqRun(a, 0); });
        }

        static readonly string[] kFsrqSwitch = { "skillreturn" };
        static readonly int[] kFsrqWould = { 88040 };
        const BindingFlags kFsrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsrqBase;
        static bool sFsrqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsrqPick(params Sim[] not)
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
        static T FsrqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsrqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsrqMade = new List<GameObject>();
        delegate void FsrqVoidFn();
        static object FsrqGet(object o, Type t, string f) { return t.GetField(f, kFsrqAll).GetValue(o); }
        static void FsrqSet(object o, Type t, string f, object v) { t.GetField(f, kFsrqAll).SetValue(o, v); }
        static Delegate FsrqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsrqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsrqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly CommodityKind[] kFsrqNeeds = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Social, CommodityKind.Hygiene };
        static readonly float[] sFsrqWas = new float[6];
        static Sim sFsrqSim;
        static Computer sFsrqPc;
        static bool sFsrqBug;
        static string sFsrqWhat;

        // An idle NPC with a free computer at home who does not write yet gets the skill for the test.
        static void FsrqWriter()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.LotHome == null || s.LotCurrent != s.LotHome || s.IsSleeping || s.Parent != null
                    || s.CurrentInteraction != null || s.InteractionQueue.TransitionInteraction != null || s.SimDescription.IsVampire || s.SimDescription.IsRobot || s.SkillManager.HasElement(SkillNames.Writing) || s.MoodManager.IsInStrongNegativeMood) continue;
                foreach (Computer c in s.LotHome.GetObjects<Computer>()) if (c.InWorld && c.IsComputerUsable(s, true, false, true)) { sFsrqPc = c; break; }
                if (sFsrqPc == null) continue;
                sFsrqSim = s;
                for (int i = 0; i < kFsrqNeeds.Length; i++) sFsrqWas[i] = s.Motives.GetValue(kFsrqNeeds[i]);
                s.SkillManager.AddElement(SkillNames.Writing);
                return;
            }
            throw new McpException("no idle NPC with a free computer at home");
        }

        // Puts an action at the head of the queue and ends it by EA's own step, as if it had run.
        static void FsrqGone(InteractionDefinition d, InteractionFlags flags, InteractionPriorityLevel rank, ExitReason why, bool ea)
        {
            InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(d, sFsrqPc), sFsrqSim, new InteractionPriority(rank), AutonomySearchType.None, flags);
            InteractionInstance i = d.CreateInstanceFromParameters(ref q);
            ((List<InteractionInstance>)FsrqGet(sFsrqSim.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Insert(0, i);
            sFsrqSim.ClearExitReasons();
            if (ea)
            {
                // the order runs, and EA cancels it as for an answered call: the queue marks the order and the Sim
                FsrqSet(sFsrqSim.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionLocked", true);
                try { sFsrqSim.InteractionQueue.CancelNthInteraction(0); }
                finally { FsrqSet(sFsrqSim.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionLocked", false); }
                if (!i.Cancelled || !sFsrqSim.HasExitReason(ExitReason.UserCanceled)) throw new McpException("setup: EA's cancel left no mark");
            }
            else sFsrqSim.AddExitReason(why);
            sFsrqSim.InteractionQueue.DeQueue(false);
            sFsrqSim.ClearExitReasons();
        }

        static bool FsrqWrites(InteractionQueue q)
        {
            foreach (InteractionInstance i in q.InteractionList) if (i is Computer.WriteNovel) return true;
            return false;
        }

        static void FsrqPretend(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("SkrPretend", BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, new object[] { s }); return; }
            }
            throw new McpException("ts3fixes has no SkrPretend");
        }

        static object FsrqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsrqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsrqUndo(); sFsrqSet = true; FsrqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsrqSet; FsrqUndo(); return r; }
            if (!sFsrqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 88042) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger" && (sFsrqSim == null || sFsrqSim.HasBeenDestroyed || sFsrqSim.CurrentInteraction != null || sFsrqSim.InteractionQueue.Count > 0))
            {
                // he found something to do since setup: take somebody who is idle in this very step
                FsrqUndo(); sFsrqSet = true; FsrqSetup(part, r);
            }
            if (op == "trigger") { sFsrqBase = (int[])c.Clone(); FsrqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsrqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsrqWould[part];
            int would = c[ws] - sFsrqBase[ws], fixd = c[ws + 1] - sFsrqBase[ws + 1], err = c[ws + 2] - sFsrqBase[ws + 2];
            bool bug;
            string detail = FsrqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsrqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsrqSwitch[part];
            switch (sw)
            {
                case "skillreturn":
                {
                    FsrqWriter();
                    Writing w = (Writing)sFsrqSim.SkillManager.GetElement(SkillNames.Writing);
                    WrittenBookData b = new WrittenBookData();
                    b.Title = "ts3fixes test"; b.NumPages = 80; b.Genre = BookData.BookGenres.Fiction; b.PercentComplete = 10f; b.Value = 100;
                    w.CurrentWriting = b;
                    break;
                }
            }
        }

        static void FsrqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsrqSwitch[part];
            switch (sw)
            {
                case "skillreturn":
                {
                    InteractionQueue q = sFsrqSim.InteractionQueue;
                    q.CancelAllInteractions();
                    List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
                    new InteractionObjectPair(Computer.WriteNovel.Singleton, sFsrqPc).AddInteractions(sFsrqSim, menu);
                    bool lost = true;
                    FsrqPretend(sFsrqSim);
                    try
                    {
                        // an order of the player ends because the Sim is hungry
                        foreach (CommodityKind k in kFsrqNeeds) sFsrqSim.Motives.SetValue(k, k == CommodityKind.Hunger ? -70f : 80f);
                        FsrqGone(menu[0].InteractionDefinition, InteractionFlags.UserDirected, InteractionPriorityLevel.UserDirected, ExitReason.MoodFailure, false);
                        if (FsrqWrites(q)) throw new McpException("skillreturn_force: the order came back while the Sim is hungry");
                        if (q.Count > 0) throw new McpException("setup: the Sim got something else to do: " + q.GetHeadInteraction().GetType().Name);
                        // he eats: some action of autonomy ends, and nothing else is in the queue
                        sFsrqSim.Motives.SetValue(CommodityKind.Hunger, 80f);
                        FsrqGone(Computer.PracticeWriting.Singleton, InteractionFlags.Autonomous, InteractionPriorityLevel.Autonomous, ExitReason.Finished, false);
                        sFsrqBug = !FsrqWrites(q);
                        // EA cancels the running order (an answered call), then something else ends
                        q.CancelAllInteractions();
                        FsrqGone(menu[0].InteractionDefinition, InteractionFlags.UserDirected, InteractionPriorityLevel.UserDirected, ExitReason.None, true);
                        FsrqGone(Computer.PracticeWriting.Singleton, InteractionFlags.Autonomous, InteractionPriorityLevel.Autonomous, ExitReason.Finished, false);
                        lost = !FsrqWrites(q);
                        // control: the work gave up by itself, as when the player closes a dialog of it. It must stay away.
                        q.CancelAllInteractions();
                        FsrqGone(menu[0].InteractionDefinition, InteractionFlags.UserDirected, InteractionPriorityLevel.UserDirected, ExitReason.UserCanceled, false);
                        FsrqGone(Computer.PracticeWriting.Singleton, InteractionFlags.Autonomous, InteractionPriorityLevel.Autonomous, ExitReason.Finished, false);
                        if (FsrqWrites(q)) throw new McpException("skillreturn_force: work the player gave up in a dialog came back");
                    }
                    finally { FsrqPretend(null); }
                    sFsrqWhat = "the ordered writing is dropped after the meal " + sFsrqBug + ", after EA cancelled it " + lost;
                    sFsrqBug |= lost;
                    break;
                }
            }
        }

        static string FsrqRead(int part, out bool bug)
        {
            bug = sFsrqBug;
            return sFsrqWhat;
        }

        static void FsrqUndo()
        {
            foreach (GameObject g in sFsrqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsrqMade.Clear();
            if (sFsrqSim != null && !sFsrqSim.HasBeenDestroyed)
            {
                sFsrqSim.InteractionQueue.CancelAllInteractions();
                Writing w = sFsrqSim.SkillManager.GetElement(SkillNames.Writing) as Writing;
                if (w != null) { w.CurrentWriting = null; sFsrqSim.SkillManager.RemoveElement(SkillNames.Writing); }  // setup takes only Sims without it
                for (int i = 0; i < kFsrqNeeds.Length; i++) sFsrqSim.Motives.SetValue(kFsrqNeeds[i], sFsrqWas[i]);
            }
            sFsrqSim = null; sFsrqPc = null; sFsrqWhat = null; sFsrqBug = false;
            sFsrqSet = false; sFsrqBase = null;
        }
    }
}
