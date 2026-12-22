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
    // An NPC at home stands for a Sim of the household. Two actions go through the queue by EA's own last step without running;
    // undo clears the queue and puts the needs back.
    public static partial class Handlers
    {
        static void RegisterForceSkillReturn()
        {
            Dispatcher.Register("skillreturn_force", delegate (Args a) { return FsrRun(a, 0); });
        }

        static readonly string[] kFsrSwitch = { "skillreturn" };
        static readonly int[] kFsrWould = { 88040 };
        const BindingFlags kFsrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsrBase;
        static bool sFsrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsrPick(params Sim[] not)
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
        static T FsrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsrMade = new List<GameObject>();
        delegate void FsrVoidFn();
        static object FsrGet(object o, Type t, string f) { return t.GetField(f, kFsrAll).GetValue(o); }
        static void FsrSet(object o, Type t, string f, object v) { t.GetField(f, kFsrAll).SetValue(o, v); }
        static Delegate FsrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly CommodityKind[] kFsrNeeds = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Social, CommodityKind.Hygiene };
        static readonly float[] sFsrWas = new float[6];
        static Sim sFsrSim;
        static Computer sFsrPc;
        static bool sFsrBug;
        static string sFsrWhat;

        // An idle NPC with a free computer at home who does not write yet gets the skill for the test.
        static void FsrWriter()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.LotHome == null || s.LotCurrent != s.LotHome || s.IsSleeping || s.Parent != null
                    || s.CurrentInteraction != null || s.InteractionQueue.TransitionInteraction != null || s.SimDescription.IsVampire || s.SimDescription.IsRobot || s.SkillManager.HasElement(SkillNames.Writing) || s.MoodManager.IsInStrongNegativeMood) continue;
                foreach (Computer c in s.LotHome.GetObjects<Computer>()) if (c.InWorld && c.IsComputerUsable(s, true, false, true)) { sFsrPc = c; break; }
                if (sFsrPc == null) continue;
                sFsrSim = s;
                for (int i = 0; i < kFsrNeeds.Length; i++) sFsrWas[i] = s.Motives.GetValue(kFsrNeeds[i]);
                s.SkillManager.AddElement(SkillNames.Writing);
                return;
            }
            throw new McpException("no idle NPC with a free computer at home");
        }

        // Puts an action at the head of the queue and ends it by EA's own step, as if it had run.
        static void FsrGone(InteractionDefinition d, InteractionFlags flags, InteractionPriorityLevel rank, ExitReason why)
        {
            InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(d, sFsrPc), sFsrSim, new InteractionPriority(rank), AutonomySearchType.None, flags);
            InteractionInstance i = d.CreateInstanceFromParameters(ref q);
            ((List<InteractionInstance>)FsrGet(sFsrSim.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Insert(0, i);
            sFsrSim.ClearExitReasons();
            sFsrSim.AddExitReason(why);
            sFsrSim.InteractionQueue.DeQueue(false);
            sFsrSim.ClearExitReasons();
        }

        static void FsrPretend(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("SkrPretend", BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, new object[] { s }); return; }
            }
            throw new McpException("ts3fixes has no SkrPretend");
        }

        static object FsrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsrUndo(); sFsrSet = true; FsrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsrSet; FsrUndo(); return r; }
            if (!sFsrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 88042) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsrBase = (int[])c.Clone(); FsrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsrWould[part];
            int would = c[ws] - sFsrBase[ws], fixd = c[ws + 1] - sFsrBase[ws + 1], err = c[ws + 2] - sFsrBase[ws + 2];
            bool bug;
            string detail = FsrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsrSwitch[part];
            switch (sw)
            {
                case "skillreturn":
                {
                    FsrWriter();
                    Writing w = (Writing)sFsrSim.SkillManager.GetElement(SkillNames.Writing);
                    WrittenBookData b = new WrittenBookData();
                    b.Title = "ts3fixes test"; b.NumPages = 80; b.Genre = BookData.BookGenres.Fiction; b.PercentComplete = 10f; b.Value = 100;
                    w.CurrentWriting = b;
                    break;
                }
            }
        }

        static void FsrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsrSwitch[part];
            switch (sw)
            {
                case "skillreturn":
                {
                    InteractionQueue q = sFsrSim.InteractionQueue;
                    q.CancelAllInteractions();
                    List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
                    new InteractionObjectPair(Computer.WriteNovel.Singleton, sFsrPc).AddInteractions(sFsrSim, menu);
                    FsrPretend(sFsrSim);
                    try
                    {
                        // an order of the player ends because the Sim is hungry
                        foreach (CommodityKind k in kFsrNeeds) sFsrSim.Motives.SetValue(k, k == CommodityKind.Hunger ? -70f : 80f);
                        FsrGone(menu[0].InteractionDefinition, InteractionFlags.UserDirected, InteractionPriorityLevel.UserDirected, ExitReason.MoodFailure);
                        if (q.Count > 0) throw new McpException("skillreturn_force: the order came back while the Sim is hungry");
                        // he eats: some action of autonomy ends, and nothing else is in the queue
                        sFsrSim.Motives.SetValue(CommodityKind.Hunger, 80f);
                        FsrGone(Computer.PracticeWriting.Singleton, InteractionFlags.Autonomous, InteractionPriorityLevel.Autonomous, ExitReason.Finished);
                    }
                    finally { FsrPretend(null); }
                    sFsrBug = true;
                    foreach (InteractionInstance i in q.InteractionList) if (i is Computer.WriteNovel) sFsrBug = false;
                    sFsrWhat = "the ordered writing is dropped after the meal " + sFsrBug;
                    break;
                }
            }
        }

        static string FsrRead(int part, out bool bug)
        {
            bug = sFsrBug;
            return sFsrWhat;
        }

        static void FsrUndo()
        {
            foreach (GameObject g in sFsrMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsrMade.Clear();
            if (sFsrSim != null && !sFsrSim.HasBeenDestroyed)
            {
                sFsrSim.InteractionQueue.CancelAllInteractions();
                Writing w = sFsrSim.SkillManager.GetElement(SkillNames.Writing) as Writing;
                if (w != null) w.CurrentWriting = null;
                for (int i = 0; i < kFsrNeeds.Length; i++) sFsrSim.Motives.SetValue(kFsrNeeds[i], sFsrWas[i]);
            }
            sFsrSim = null; sFsrPc = null; sFsrWhat = null; sFsrBug = false;
            sFsrSet = false; sFsrBase = null;
        }
    }
}
