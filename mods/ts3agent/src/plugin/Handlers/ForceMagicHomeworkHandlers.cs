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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/10402 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // An NPC teen from town; undo takes the magic back.
    public static partial class Handlers
    {
        static void RegisterForceMagicHomework()
        {
            Dispatcher.Register("magichomework_force", delegate (Args a) { return FmgRun(a, 0); });
            Dispatcher.Register("magichomeworkreset_force", delegate (Args a) { return FmgRun(a, 1); });
        }

        static readonly string[] kFmgSwitch = { "magichomework", "magichomeworkreset" };
        static readonly int[] kFmgWould = { 91120, 115490 };
        const BindingFlags kFmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmgBase;
        static bool sFmgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmgPick(params Sim[] not)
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
        static T FmgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFmgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFmgMade = new List<GameObject>();
        delegate void FmgVoidFn();
        static object FmgGet(object o, Type t, string f) { return t.GetField(f, kFmgAll).GetValue(o); }
        static void FmgSet(object o, Type t, string f, object v) { t.GetField(f, kFmgAll).SetValue(o, v); }
        static Delegate FmgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFmgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FmgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFmgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFmgPupil;
        static float sFmgOld;  // progress of his homework before the setup
        static EventListener sFmgListen;
        static int sFmgCount;
        static bool sFmgBug;
        static string sFmgWhat;

        static object FmgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmgUndo(); sFmgSet = true; FmgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmgSet; FmgUndo(); return r; }
            if (!sFmgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFmgWould[part] + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmgBase = (int[])c.Clone(); FmgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmgWould[part];
            int would = c[ws] - sFmgBase[ws], fixd = c[ws + 1] - sFmgBase[ws + 1], err = c[ws + 2] - sFmgBase[ws + 2];
            bool bug;
            string detail = FmgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmgSwitch[part];
            switch (sw)
            {
                case "magichomework":
                case "magichomeworkreset":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.Teen && s.School != null && !s.School.IsAtWork && s.RabbitHoleCurrent == null) { sFmgPupil = s; break; }
                    if (sFmgPupil == null) throw new McpException("no NPC teen outside of school (try another hour)");
                    sFmgPupil.InteractionQueue.CancelAllInteractions();
                    sFmgPupil.School.AddHomeworkToStudent(false);
                    Homework h = sFmgPupil.School.OwnersHomework;
                    sFmgOld = h.PercentComplete;
                    h.PercentComplete = 60f;
                    FmgSet(h, typeof(Homework), "MagicallyComplete", true);  // what EA sets when the magic works
                    sFmgListen = EventTracker.AddListener(EventTypeId.kFinishedHomework, delegate (Event e) { if (e.Actor == sFmgPupil) sFmgCount++; return ListenerAction.Keep; });
                    break;
                }
            }
        }

        static void FmgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmgSwitch[part];
            switch (sw)
            {
                case "magichomework":
                {
                    Homework h = sFmgPupil.School.OwnersHomework;
                    h.UpdateProgress(sFmgPupil, 1f, 0.01f);  // EA's call at the end of the magic
                    if (!h.IsComplete()) throw new McpException("magichomework_force: the homework is not finished");
                    if (sFmgCount > 1) throw new McpException("magichomework_force: reported " + sFmgCount + " times");
                    FmgSet(h, typeof(Homework), "MagicallyComplete", true);  // magichomeworkreset may have taken it off
                    h.UpdateProgress(sFmgPupil, 1f, 0.01f);
                    if (sFmgCount > 1) throw new McpException("magichomework_force: reported again");
                    sFmgBug = sFmgCount == 0;
                    sFmgWhat = "homework finished by magic was not reported as finished " + sFmgBug;
                    break;
                }
                case "magichomeworkreset":
                {
                    Homework h = sFmgPupil.School.OwnersHomework;
                    h.UpdateProgress(sFmgPupil, 1f, 0.01f);  // EA's call at the end of the magic
                    if (!h.IsComplete()) throw new McpException("magichomeworkreset_force: control: the magic did not finish the homework it was cast on");
                    h.PercentComplete = 0f;  // what EA does at the bell
                    h.UpdateProgress(sFmgPupil, 1f, 1f);
                    float next = h.PercentComplete;
                    h.PercentComplete = 0f;
                    FmgSet(h, typeof(Homework), "MagicallyComplete", true);  // a save from before the fix
                    h.UpdateProgress(sFmgPupil, 1f, 1f);
                    float old = h.PercentComplete;
                    bool a = next >= 100f, b = old >= 100f;
                    if (a != b) throw new McpException("magichomeworkreset_force: only one of two was finished at once: next homework " + next + ", homework with an old mark " + old);
                    sFmgBug = a;
                    sFmgWhat = "progress after one minute: next homework " + next + ", homework with an old mark " + old;
                    break;
                }
            }
        }

        static string FmgRead(int part, out bool bug)
        {
            bug = sFmgBug;
            return sFmgWhat;
        }

        static void FmgUndo()
        {
            if (sFmgListen != null) EventTracker.RemoveListener(sFmgListen);
            if (sFmgPupil != null && !sFmgPupil.HasBeenDestroyed && sFmgPupil.School != null && sFmgPupil.School.OwnersHomework != null)
            {
                FmgSet(sFmgPupil.School.OwnersHomework, typeof(Homework), "MagicallyComplete", false);
                sFmgPupil.School.OwnersHomework.PercentComplete = sFmgOld;
            }
            sFmgPupil = null; sFmgListen = null; sFmgCount = 0; sFmgWhat = null; sFmgBug = false;
            sFmgSet = false; sFmgBase = null;
        }
    }
}
