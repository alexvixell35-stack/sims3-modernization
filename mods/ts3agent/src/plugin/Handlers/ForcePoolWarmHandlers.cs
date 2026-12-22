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
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/11204 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // EA's own test and score for one Sim and one pool; the umbrella test a hundred times under this sky.
    public static partial class Handlers
    {
        static void RegisterForcePoolWarm()
        {
            Dispatcher.Register("poolwarm_force", delegate (Args a) { return FpwRun(a, 0); });
            Dispatcher.Register("umbrellasky_force", delegate (Args a) { return FpwRun(a, 1); });
        }

        static readonly string[] kFpwSwitch = { "poolwarm", "umbrellasky" };
        static readonly int[] kFpwWould = { 99070, 99073 };
        const BindingFlags kFpwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpwBase;
        static bool sFpwSet;
        static Sims3.Gameplay.Pools.Pool sFpwPool;
        static Sim sFpwSim;
        static float sFpwScore, sFpwWinter;
        static int sFpwUp;

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpwPick(params Sim[] not)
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
        static T FpwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpwMade = new List<GameObject>();
        delegate void FpwVoidFn();
        static object FpwGet(object o, Type t, string f) { return t.GetField(f, kFpwAll).GetValue(o); }
        static void FpwSet(object o, Type t, string f, object v) { t.GetField(f, kFpwAll).SetValue(o, v); }
        static Delegate FpwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FpwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object FpwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpwUndo(); sFpwSet = true; FpwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpwSet; FpwUndo(); return r; }
            if (!sFpwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 99075) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpwBase = (int[])c.Clone(); FpwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpwWould[part];
            int would = c[ws] - sFpwBase[ws], fixd = c[ws + 1] - sFpwBase[ws + 1], err = c[ws + 2] - sFpwBase[ws + 2];
            bool bug;
            string detail = FpwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpwSwitch[part];
            switch (sw)
            {
                case "poolwarm":
                {
                    foreach (Sims3.Gameplay.Pools.Pool p in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Pools.Pool>()) if (p != null && !p.HasBeenDestroyed && !p.IsOutside && p.LotCurrent != null) { sFpwPool = p; break; }
                    if (sFpwPool == null) throw new McpException("poolwarm_force: no pool inside a building in this town (a gym has one in most towns)");
                    if (!Sims3.Gameplay.Seasons.SeasonsManager.Enabled || Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason != Season.Winter) throw new McpException("poolwarm_force: it is not winter (take a winter save, or change the season in the options)");
                    sFpwSim = FpwPick();
                    break;
                }
                case "umbrellasky":
                {
                    sFpwSim = FpwPick();
                    if (sFpwSim.SimDescription.IsVampire) throw new McpException("umbrellasky_force: picked a vampire; run setup again");
                    break;
                }
            }
        }

        static void FpwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpwSwitch[part];
            switch (sw)
            {
                case "poolwarm":
                {
                    InteractionDefinition d = (InteractionDefinition)Sims3.Gameplay.Pools.GetInPool.Singleton;
                    sFpwScore = new InteractionObjectPair(d, sFpwPool).TestAndCalculateScore(sFpwSim.Autonomy, AutonomySearchType.Generic, InteractionFlags.Autonomous);
                    CommodityChange winter = null;
                    foreach (CommodityChange c in AutonomyTuning.GetTuning(d.GetType().FullName, sFpwPool.GetType()).mTradeoff.mOutputs) if (c.Commodity == CommodityKind.WinterAppropriateness) winter = c;
                    sFpwWinter = winter == null ? 0f : winter.ConstantChange;
                    break;
                }
                case "umbrellasky":
                {
                    for (int i = 0; i < 100; i++) if (Umbrella.ShouldStartUsingUmbrella(sFpwSim, Sim.WalkStyle.Walk)) sFpwUp++;
                    break;
                }
            }
        }

        static string FpwRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = sFpwWinter != 0f;
                return "a pool inside, in winter: winter counts " + (int)sFpwWinter + ", the score is " + sFpwScore.ToString("0.00");
            }
            bug = ModOn("umbrellasky") != true;
            return "a sky without rain or sun, 100 tests: umbrella up " + sFpwUp;
        }

        static void FpwUndo()
        {
            sFpwPool = null; sFpwSim = null; sFpwScore = sFpwWinter = 0f; sFpwUp = 0;
            sFpwSet = false; sFpwBase = null;
        }
    }
}
