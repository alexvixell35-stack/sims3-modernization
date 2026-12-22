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
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10801 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // An NPC without a job becomes a vampire for the test and is cured by undo.
    public static partial class Handlers
    {
        static void RegisterForceVampDay()
        {
            Dispatcher.Register("vampbedtime_force", delegate (Args a) { return FvdRun(a, 0); });
            Dispatcher.Register("vampbedtimehh_force", delegate (Args a) { return FvdRun(a, 1); });
            Dispatcher.Register("vampgoinsidehh_force", delegate (Args a) { return FvdRun(a, 2); });
            Dispatcher.Register("vampthirststop_force", delegate (Args a) { return FvdRun(a, 3); });
        }

        static readonly string[] kFvdSwitch = { "vampbedtime", "vampbedtimehh", "vampgoinsidehh", "vampthirststop" };
        static readonly int[] kFvdWould = { 95030, 95033, 95036, 95039 };
        const BindingFlags kFvdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFvdBase;
        static bool sFvdSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FvdPick(params Sim[] not)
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
        static T FvdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFvdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFvdMade = new List<GameObject>();
        delegate void FvdVoidFn();
        static object FvdGet(object o, Type t, string f) { return t.GetField(f, kFvdAll).GetValue(o); }
        static void FvdSet(object o, Type t, string f, object v) { t.GetField(f, kFvdAll).SetValue(o, v); }
        static Delegate FvdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFvdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FvdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFvdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFvdSim;
        static bool sFvdBug;
        static string sFvdWhat;

        // An idle NPC without an occult, a role, a job or school becomes a vampire.
        static Sim FvdVampire(bool withHouse)
        {
            List<Sim> not = new List<Sim>();
            for (int i = 0; i < 60; i++)
            {
                Sim s = FvdPick(not.ToArray());
                not.Add(s);
                if (s.OccultManager.HasAnyOccultType() || s.SimDescription.IsAlien || s.SimDescription.HasActiveRole || s.BuffManager.HasTransformBuff() || s.GetNextWakeupCareer() != null) continue;
                if (withHouse && (s.LotHome == null || s.LotHome.FindFrontDoor() == null)) continue;
                s.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
                if (!s.SimDescription.IsVampire || !s.Motives.HasMotive(CommodityKind.VampireThirst)) throw new McpException("the NPC did not become a vampire");
                return s;
            }
            throw new McpException("no idle NPC without an occult and a job");
        }

        // From here on ts3fixes treats this NPC as a Sim of the player (null ends it).
        static void FvdPretend(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sVdyTest", kFvdAll) : null;
                if (f != null) { f.SetValue(null, s); return; }
            }
        }

        static object FvdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFvdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FvdUndo(); sFvdSet = true; FvdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFvdSet; FvdUndo(); return r; }
            if (!sFvdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 95041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFvdBase = (int[])c.Clone(); FvdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFvdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFvdWould[part];
            int would = c[ws] - sFvdBase[ws], fixd = c[ws + 1] - sFvdBase[ws + 1], err = c[ws + 2] - sFvdBase[ws + 2];
            bool bug;
            string detail = FvdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FvdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFvdSwitch[part];
            switch (sw)
            {
                case "vampbedtime":
                {
                    sFvdSim = FvdVampire(false);
                    break;
                }
                case "vampbedtimehh":
                {
                    sFvdSim = FvdVampire(false);
                    FvdPretend(sFvdSim);
                    break;
                }
                case "vampgoinsidehh":
                {
                    sFvdSim = FvdVampire(true);
                    Lot l = sFvdSim.LotHome;
                    GlobalFunctions.PlaceAtGoodLocation(sFvdSim, new World.FindGoodLocationParams(l.GetEntraceTargetPoint()), false);
                    if (sFvdSim.LotCurrent != l || !sFvdSim.IsOutside || l.FindFrontDoor() == null) throw new McpException("vampgoinsidehh_force: he does not stand in front of his house");
                    FvdPretend(sFvdSim);
                    break;
                }
                case "vampthirststop":
                {
                    sFvdSim = FvdVampire(false);
                    break;
                }
            }
        }

        static void FvdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFvdSwitch[part];
            switch (sw)
            {
                case "vampbedtime":
                {
                    Sim s = sFvdSim;
                    s.InteractionQueue.CancelAllInteractions();
                    float h = s.HoursUntilWakeupTime, human = SimClock.HoursUntil(Sim.DefaultWakeupTime), sunset = SimClock.HoursUntil(World.GetSunsetTime());
                    sFvdBug = Math.Abs(h - human) < 0.1f;
                    if (!sFvdBug && Math.Abs(h - sunset) > 0.1f) throw new McpException("neither 6:00 nor sunset: " + h);
                    sFvdWhat = "he gets up with everybody at 6:00 " + sFvdBug + " (in " + h.ToString("F1") + " hours, sunset in " + sunset.ToString("F1") + "), wake-up time " + s.WakeupTime.ToString("F1") + ", bed time now " + s.IsTimeForBed;
                    break;
                }
                case "vampbedtimehh":
                {
                    Sim s = sFvdSim;
                    s.InteractionQueue.CancelAllInteractions();
                    float h = s.HoursUntilWakeupTime, human = SimClock.HoursUntil(Sim.DefaultWakeupTime), sunset = SimClock.HoursUntil(World.GetSunsetTime());
                    sFvdBug = Math.Abs(h - human) < 0.1f;
                    if (!sFvdBug && Math.Abs(h - sunset) > 0.1f) throw new McpException("neither 6:00 nor sunset: " + h);
                    sFvdWhat = "he gets up with everybody at 6:00 " + sFvdBug + " (in " + h.ToString("F1") + " hours, sunset in " + sunset.ToString("F1") + "), wake-up time " + s.WakeupTime.ToString("F1") + ", bed time now " + s.IsTimeForBed;
                    break;
                }
                case "vampgoinsidehh":
                {
                    Sim s = sFvdSim;
                    s.InteractionQueue.CancelAllInteractions();
                    BuffInstance bi = BuffManager.BuffDictionary[(ulong)BuffNames.HeatingUp].Clone();

                    InteractionDefinition inside = (InteractionDefinition)typeof(Sim).GetNestedType("GoInside", kFvdAll).GetField("FixTemperatureSingleton", kFvdAll).GetValue(null);
                    try { bi.mBuff.OnAddition(s.BuffManager, bi, false); }  // EA adds it an hour after he came out
                    finally { bi.Dispose(s.BuffManager); }
                    sFvdBug = !s.InteractionQueue.HasInteractionOfType(inside);
                    sFvdWhat = "he stays in the sun " + sFvdBug;
                    s.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "vampthirststop":
                {
                    Sim s = sFvdSim;
                    s.InteractionQueue.CancelAllInteractions();
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Social, CommodityKind.Hygiene }) s.Motives.SetMax(k);
                    if (s.MoodManager.IsInStrongNegativeMood) throw new McpException("vampthirststop_force: his mood is too bad for the test");
                    s.Motives.SetValue(CommodityKind.VampireThirst, -70f);
                    InteractionInstance own = Sim.LunacyFreakOut.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);  // any action of his own choice
                    FieldInfo active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFvdAll);
                    bool was = (bool)active.GetValue(s.InteractionQueue);
                    if (!s.InteractionQueue.Add(own)) throw new McpException("vampthirststop_force: the action was refused");
                    try
                    {
                        active.SetValue(s.InteractionQueue, true);
                        if (s.CurrentInteraction != own) throw new McpException("vampthirststop_force: he does something else");
                        sFvdBug = !s.Motives.StressExitCheck();
                    }
                    finally { active.SetValue(s.InteractionQueue, was); s.InteractionQueue.CancelAllInteractions(); s.Motives.SetMax(CommodityKind.VampireThirst); }
                    sFvdWhat = "he goes on " + sFvdBug + " with thirst at -70";
                    break;
                }
            }
        }

        static string FvdRead(int part, out bool bug)
        {
            bug = sFvdBug;
            return sFvdWhat;
        }

        static void FvdUndo()
        {
            FvdPretend(null);
            Sim s = sFvdSim;
            sFvdSim = null; sFvdWhat = null; sFvdBug = false;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                if (s.OccultManager.HasOccultType(OccultTypes.Vampire)) s.OccultManager.RemoveOccultType(OccultTypes.Vampire);
            }
            sFvdSet = false; sFvdBase = null;
        }
    }
}
