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
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/8705 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two NPCs; trait, reputation and liking are put back in undo.
    public static partial class Handlers
    {
        static void RegisterForceFaithfulLiking()
        {
            Dispatcher.Register("faithfulliking_force", delegate (Args a) { return FtfwRun(a, 0); });
        }

        static readonly string[] kFtfwSwitch = { "faithfulliking" };
        static readonly int[] kFtfwWould = { 74150 };
        const BindingFlags kFtfwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtfwBase;
        static bool sFtfwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtfwPick(params Sim[] not)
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
        static T FtfwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtfwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T FtfwNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sFtfwMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sFtfwMade = new List<GameObject>();
        delegate void FtfwVoidFn();
        static object FtfwGet(object o, Type t, string f) { return t.GetField(f, kFtfwAll).GetValue(o); }
        static void FtfwSet(object o, Type t, string f, object v) { t.GetField(f, kFtfwAll).SetValue(o, v); }
        static Delegate FtfwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtfwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtfwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtfwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFtfwSims = new Sim[2];
        static object sFtfwWas;
        static bool sFtfwGave, sFtfwBug;
        static float sFtfwLiked;
        static string sFtfwWhat;

        static object FtfwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtfwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtfwUndo(); sFtfwSet = true; FtfwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtfwSet; FtfwUndo(); return r; }
            if (!sFtfwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74152) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtfwBase = (int[])c.Clone(); FtfwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtfwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtfwWould[part];
            int would = c[ws] - sFtfwBase[ws], fixd = c[ws + 1] - sFtfwBase[ws + 1], err = c[ws + 2] - sFtfwBase[ws + 2];
            bool bug;
            string detail = FtfwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtfwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtfwSwitch[part];
            switch (sw)
            {
                case "faithfulliking":
                {
                    sFtfwSims[0] = FtfwPick(); sFtfwSims[1] = FtfwPick(sFtfwSims);
                    SimDescription a = sFtfwSims[0].SimDescription, b = sFtfwSims[1].SimDescription;
                    sFtfwWas = FtfwGet(a, typeof(SimDescription), "mReputation");
                    TraitManager tm = b.TraitManager;
                    sFtfwGave = !tm.HasElement(TraitNames.Good);
                    bool fits = !sFtfwGave || tm.AddElement(TraitNames.Good);
                    foreach (Trait x in new List<Trait>(tm.List))  // in the place of one that he can do without: EA refuses a sixth one and one that does not fit the others
                    {
                        if (fits) break;
                        if (!x.IsVisible || x.IsReward) continue;
                        tm.RemoveElement(x.Guid);
                        sFtfwTaken.Add(x.Guid);
                        fits = tm.AddElement(TraitNames.Good);
                    }
                    if (!b.TraitManager.HasElement(TraitNames.Good)) throw new McpException("faithfulliking_force: the trait was refused");
                    sFtfwLiked = Relationship.Get(a, b, true).LTR.Liking;
                    break;
                }
            }
        }

        static readonly List<TraitNames> sFtfwTaken = new List<TraitNames>();

        static void FtfwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtfwSwitch[part];
            switch (sw)
            {
                case "faithfulliking":
                {
                    SimDescription a = sFtfwSims[0].SimDescription, b = sFtfwSims[1].SimDescription;
                    LongTermRelationship l = Relationship.Get(a, b, true).LTR;
                    ReputationStatistics none = new ReputationStatistics(), faithful = new ReputationStatistics();
                    FtfwSet(faithful, typeof(ReputationStatistics), "mReputation", Reputation.EternallyFaithful);
                    FtfwSet(a, typeof(SimDescription), "mReputation", none);
                    l.SetLiking(10f);
                    l.UpdateLikingFromSTC(ShortTermContextTypes.Friendly, 1f);
                    float plain = l.Liking - 10f;
                    FtfwSet(a, typeof(SimDescription), "mReputation", faithful);
                    l.SetLiking(10f);
                    l.UpdateLikingFromSTC(ShortTermContextTypes.Friendly, 1f);
                    float more = l.Liking - 10f;
                    if (plain <= 0f) throw new McpException("faithfulliking_force: a friendly talk brings nothing between these two");
                    sFtfwBug = more <= plain * 1.01f;
                    sFtfwWhat = "a good Sim likes a friendly talk by " + plain.ToString("0.00") + ", with an eternally faithful Sim by " + more.ToString("0.00");
                    break;
                }
            }
        }

        static string FtfwRead(int part, out bool bug)
        {
            bug = sFtfwBug;
            return sFtfwWhat;
        }

        static void FtfwUndo()
        {
            if (sFtfwSims[0] != null && sFtfwSims[1] != null)
            {
                FtfwSet(sFtfwSims[0].SimDescription, typeof(SimDescription), "mReputation", sFtfwWas);
                if (sFtfwGave) sFtfwSims[1].SimDescription.TraitManager.RemoveElement(TraitNames.Good);
                foreach (TraitNames x in sFtfwTaken) sFtfwSims[1].SimDescription.TraitManager.AddElement(x);
                Relationship.Get(sFtfwSims[0].SimDescription, sFtfwSims[1].SimDescription, true).LTR.SetLiking(sFtfwLiked);
            }
            sFtfwTaken.Clear();
            sFtfwWas = null; sFtfwGave = false; sFtfwSims[0] = null; sFtfwSims[1] = null; sFtfwWhat = null; sFtfwBug = false;
            sFtfwSet = false; sFtfwBase = null;
        }
    }
}
