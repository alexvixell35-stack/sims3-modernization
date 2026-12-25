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
    // Forced repros for docs/10101 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Works and a skill of an NPC made for the test; undo removes them.
    public static partial class Handlers
    {
        static void RegisterForceWriterWork()
        {
            Dispatcher.Register("novelkeepcurrent_force", delegate (Args a) { return FwwRun(a, 0); });
            Dispatcher.Register("genrecount_force", delegate (Args a) { return FwwRun(a, 1); });
            Dispatcher.Register("novelgoeson_force", delegate (Args a) { return FwwRun(a, 2); });
        }

        static readonly string[] kFwwSwitch = { "novelkeepcurrent", "genrecount", "novelgoeson" };
        static readonly int[] kFwwWould = { 88020, 88026, 88029 };
        const BindingFlags kFwwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwwBase;
        static bool sFwwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwwPick(params Sim[] not)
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
        static T FwwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwwMade = new List<GameObject>();
        delegate bool FwwBoolFn();
        static object FwwGet(object o, Type t, string f) { return t.GetField(f, kFwwAll).GetValue(o); }
        static void FwwSet(object o, Type t, string f, object v) { t.GetField(f, kFwwAll).SetValue(o, v); }
        static Delegate FwwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FwwRateFn(WrittenBookData b);
        static Sim sFwwSim;
        static Computer sFwwPc;
        static bool sFwwBug, sFwwAdded;
        static string sFwwWhat;

        // An idle NPC who does not write yet gets the skill for the test; atHome: one with a free computer at home.
        static void FwwWriter(bool atHome)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.LotHome == null || s.IsSleeping || s.Parent != null || s.SkillManager.HasElement(SkillNames.Writing)
                    || atHome && s.LotCurrent != s.LotHome) continue;
                if (atHome)
                {
                    sFwwPc = null;
                    foreach (Computer c in s.LotHome.GetObjects<Computer>()) if (c.InWorld && c.IsComputerUsable(s, true, false, true)) { sFwwPc = c; break; }
                    if (sFwwPc == null) continue;
                }
                s.InteractionQueue.CancelAllInteractions();
                s.SkillManager.AddElement(SkillNames.Writing);
                sFwwSim = s;
                sFwwAdded = true;
                return;
            }
            throw new McpException("no NPC for the test" + (atHome ? " with a free computer at home" : ""));
        }

        static int FwwNovelOrders()
        {
            int n = 0;
            foreach (InteractionInstance i in sFwwSim.InteractionQueue.InteractionList) if (i is Computer.WriteNovel) n++;
            return n;
        }

        static WrittenBookData FwwWork(float done)
        {
            WrittenBookData b = new WrittenBookData();
            b.Title = "ts3fixes test"; b.NumPages = 80; b.Genre = BookData.BookGenres.Fiction; b.PercentComplete = done; b.Value = 100;
            return b;
        }

        static object FwwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwwUndo(); sFwwSet = true; FwwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwwSet; FwwUndo(); return r; }
            if (!sFwwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 88031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwwBase = (int[])c.Clone(); FwwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwwWould[part];
            int would = c[ws] - sFwwBase[ws], fixd = c[ws + 1] - sFwwBase[ws + 1], err = c[ws + 2] - sFwwBase[ws + 2];
            bool bug;
            string detail = FwwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwwSwitch[part];
            switch (sw)
            {
                case "novelkeepcurrent":
                {
                    FwwWriter(false);
                    sFwwPc = FwwObj<Computer>("computerCheap", "ComputerCheap");
                    break;
                }
                case "genrecount":
                {
                    FwwWriter(false);
                    sFwwSim.SkillManager.GetElement(SkillNames.Writing).ForceSkillLevelUp(10);
                    break;
                }
                case "novelgoeson":
                {
                    FwwWriter(true);
                    ((Writing)sFwwSim.SkillManager.GetElement(SkillNames.Writing)).CurrentWriting = FwwWork(10f);
                    break;
                }
            }
        }

        static void FwwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwwSwitch[part];
            switch (sw)
            {
                case "novelkeepcurrent":
                {
                    Writing w = (Writing)sFwwSim.SkillManager.GetElement(SkillNames.Writing);
                    w.CurrentWriting = FwwWork(60f);
                    List<string> titles = BookData.WrittenBookTitles[BookData.BookGenres.Fiction];
                    BookData.WrittenBookTitles[BookData.BookGenres.Fiction] = new List<string>();  // EA stops before it asks for a title: no window in the test
                    bool goesOn;
                    try { goesOn = sFwwPc.StartNewWriting(w, BookData.BookGenres.Fiction, null); }
                    finally { BookData.WrittenBookTitles[BookData.BookGenres.Fiction] = titles; }
                    if (!goesOn) w.AddWritingToDataList("ts3fixes second", 80, BookData.BookGenres.Fiction, true, null);  // what EA does with the title
                    sFwwBug = w.CurrentWriting == null || w.CurrentWriting.PercentComplete < 60f;
                    sFwwWhat = "the novel at 60 percent is gone " + sFwwBug;
                    break;
                }
                case "genrecount":
                {
                    Writing w = (Writing)sFwwSim.SkillManager.GetElement(SkillNames.Writing);
                    FieldInfo step = typeof(Writing).GetField("kQualityPercentChangePerHiddenSkillPoint", kFwwAll);
                    object was = step.GetValue(null);
                    FwwRateFn rate = (FwwRateFn)FwwFn(typeof(FwwRateFn), w, typeof(Writing), "SetWritingQuality");
                    int flops = 0;
                    step.SetValue(null, 1000f);  // makes the sign of the step visible in every roll
                    try { for (int i = 0; i < 20; i++) { WrittenBookData b = FwwWork(100f); rate(b); if (b.Quality == Writing.WrittenBookQuality.Flop) flops++; } }
                    finally { step.SetValue(null, was); }
                    sFwwBug = flops == 20;
                    sFwwWhat = "first books of a genre that lose a step of quality " + flops + " of 20";
                    break;
                }
                case "novelgoeson":
                {
                    // SIMULATED: EA's own start of the practice, called in this step on a writer who is not at the desk. EA's Run then
                    // ends at its first test (CurrentlyComputing) without a walk; the fix answers before that. Looked at at once:
                    // did the start put "Continue Writing" into the queue?
                    sFwwSim.InteractionQueue.CancelAllInteractions();
                    if (sFwwPc.CurrentlyComputing(sFwwSim)) throw new McpException("novelgoeson_force: the writer sits at the computer already");
                    InteractionInstance p = Computer.PracticeWriting.Singleton.CreateInstance(sFwwPc, sFwwSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    int novels;
                    try
                    {
                        ((FwwBoolFn)FwwFn(typeof(FwwBoolFn), p, typeof(Computer.PracticeWriting), "Run"))();
                        novels = FwwNovelOrders();
                    }
                    finally { sFwwSim.InteractionQueue.CancelAllInteractions(); }
                    sFwwBug = novels == 0;
                    sFwwWhat = "simulated start of the practice with a novel open: orders to go on with the novel " + novels;
                    break;
                }
            }
        }

        static string FwwRead(int part, out bool bug)
        {
            bug = sFwwBug;
            return sFwwWhat;
        }

        static void FwwUndo()
        {
            foreach (GameObject g in sFwwMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFwwMade.Clear();
            if (sFwwAdded && sFwwSim != null && sFwwSim.SkillManager != null) { Writing w = sFwwSim.SkillManager.GetElement(SkillNames.Writing) as Writing; if (w != null) w.CurrentWriting = null; sFwwSim.SkillManager.RemoveElement(SkillNames.Writing); }
            sFwwSim = null; sFwwPc = null; sFwwWhat = null; sFwwBug = false; sFwwAdded = false;
            sFwwSet = false; sFwwBase = null;
        }
    }
}
