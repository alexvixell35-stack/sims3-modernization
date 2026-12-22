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
            Dispatcher.Register("faithfulliking_force", delegate (Args a) { return FtfRun(a, 0); });
        }

        static readonly string[] kFtfSwitch = { "faithfulliking" };
        static readonly int[] kFtfWould = { 74150 };
        const BindingFlags kFtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtfBase;
        static bool sFtfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtfPick(params Sim[] not)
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
        static T FtfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // An object with the class T on a model of the base game (EA's own overload; the test needs the class, not the looks).
        static T FtfNew<T>(string model) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, typeof(T)) as T;
            if (t == null) throw new McpException("could not make a " + typeof(T).Name);
            sFtfMade.Add(t);
            return t;
        }

        static readonly List<GameObject> sFtfMade = new List<GameObject>();
        delegate void FtfVoidFn();
        static object FtfGet(object o, Type t, string f) { return t.GetField(f, kFtfAll).GetValue(o); }
        static void FtfSet(object o, Type t, string f, object v) { t.GetField(f, kFtfAll).SetValue(o, v); }
        static Delegate FtfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFtfSims = new Sim[2];
        static object sFtfWas;
        static bool sFtfGave, sFtfBug;
        static float sFtfLiked;
        static string sFtfWhat;

        static object FtfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtfUndo(); sFtfSet = true; FtfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtfSet; FtfUndo(); return r; }
            if (!sFtfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 74152) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtfBase = (int[])c.Clone(); FtfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtfWould[part];
            int would = c[ws] - sFtfBase[ws], fixd = c[ws + 1] - sFtfBase[ws + 1], err = c[ws + 2] - sFtfBase[ws + 2];
            bool bug;
            string detail = FtfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtfSwitch[part];
            switch (sw)
            {
                case "faithfulliking":
                {
                    sFtfSims[0] = FtfPick(); sFtfSims[1] = FtfPick(sFtfSims);
                    SimDescription a = sFtfSims[0].SimDescription, b = sFtfSims[1].SimDescription;
                    sFtfWas = FtfGet(a, typeof(SimDescription), "mReputation");
                    sFtfGave = !b.TraitManager.HasElement(TraitNames.Good) && b.TraitManager.AddElement(TraitNames.Good);
                    if (!b.TraitManager.HasElement(TraitNames.Good)) throw new McpException("faithfulliking_force: the trait was refused");
                    sFtfLiked = Relationship.Get(a, b, true).LTR.Liking;
                    break;
                }
            }
        }

        static void FtfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtfSwitch[part];
            switch (sw)
            {
                case "faithfulliking":
                {
                    SimDescription a = sFtfSims[0].SimDescription, b = sFtfSims[1].SimDescription;
                    LongTermRelationship l = Relationship.Get(a, b, true).LTR;
                    ReputationStatistics none = new ReputationStatistics(), faithful = new ReputationStatistics();
                    FtfSet(faithful, typeof(ReputationStatistics), "mReputation", Reputation.EternallyFaithful);
                    FtfSet(a, typeof(SimDescription), "mReputation", none);
                    l.SetLiking(10f);
                    l.UpdateLikingFromSTC(ShortTermContextTypes.Friendly, 1f);
                    float plain = l.Liking - 10f;
                    FtfSet(a, typeof(SimDescription), "mReputation", faithful);
                    l.SetLiking(10f);
                    l.UpdateLikingFromSTC(ShortTermContextTypes.Friendly, 1f);
                    float more = l.Liking - 10f;
                    if (plain <= 0f) throw new McpException("faithfulliking_force: a friendly talk brings nothing between these two");
                    sFtfBug = more <= plain * 1.01f;
                    sFtfWhat = "a good Sim likes a friendly talk by " + plain.ToString("0.00") + ", with an eternally faithful Sim by " + more.ToString("0.00");
                    break;
                }
            }
        }

        static string FtfRead(int part, out bool bug)
        {
            bug = sFtfBug;
            return sFtfWhat;
        }

        static void FtfUndo()
        {
            if (sFtfSims[0] != null && sFtfSims[1] != null)
            {
                FtfSet(sFtfSims[0].SimDescription, typeof(SimDescription), "mReputation", sFtfWas);
                if (sFtfGave) sFtfSims[1].SimDescription.TraitManager.RemoveElement(TraitNames.Good);
                Relationship.Get(sFtfSims[0].SimDescription, sFtfSims[1].SimDescription, true).LTR.SetLiking(sFtfLiked);
            }
            sFtfWas = null; sFtfGave = false; sFtfSims[0] = null; sFtfSims[1] = null; sFtfWhat = null; sFtfBug = false;
            sFtfSet = false; sFtfBase = null;
        }
    }
}
