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
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12191 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The TV and the trough are bought by the repro; states of Sims and objects that exist already are put back.
    public static partial class Handlers
    {
        static void RegisterForceHomeRepairs()
        {
            Dispatcher.Register("electricianshock_force", delegate (Args a) { return FhrqRun(a, 0); });
            Dispatcher.Register("bonerepair_force", delegate (Args a) { return FhrqRun(a, 1); });
            Dispatcher.Register("troughleak_force", delegate (Args a) { return FhrqRun(a, 2); });
            Dispatcher.Register("botrepaironce_force", delegate (Args a) { return FhrqRun(a, 3); });
            Dispatcher.Register("handyself_force", delegate (Args a) { return FhrqRun(a, 4); });
        }

        static readonly string[] kFhrqSwitch = { "electricianshock", "bonerepair", "troughleak", "botrepaironce", "handyself" };
        static readonly int[] kFhrqWould = { 112900, 112903, 112906, 112909, 112912 };
        const BindingFlags kFhrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhrqBase;
        static bool sFhrqSet;
        // An idle adult human NPC on a lot who passes the test; his actions are cancelled.
        static Sim FhrqPick(Predicate<Sim> ok)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && ok(s))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate void FhrqVoidFn();
        static object FhrqGet(object o, Type t, string f) { return t.GetField(f, kFhrqAll).GetValue(o); }
        static void FhrqSet(object o, Type t, string f, object v) { t.GetField(f, kFhrqAll).SetValue(o, v); }
        static Delegate FhrqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhrqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhrqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FhrqActorFn(IActor a);
        delegate bool FhrqTest<T>(Sim a, T target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        static Sim sFhrqSim;
        static TV sFhrqTv;
        static Sink sFhrqSink;
        static WaterTrough sFhrqTrough;
        static Handiness sFhrqSkill;
        static List<LotLocation> sFhrqTiles, sFhrqMopped;
        static int sFhrqOldDone, sFhrqOldBreaks = -1;
        static bool sFhrqHadSkill, sFhrqHadBuff, sFhrqBug;
        static Sim sFhrqTraitSim;
        static TraitNames sFhrqTrait;
        static readonly List<TraitNames> sFhrqOut = new List<TraitNames>();  // traits taken out for Handy, put back by undo
        static string sFhrqWhat;

        // An NPC without the Handy trait and without a moodlet that lets him repair; the trait is given to him when asked for.
        static Sim FhrqAlone(TraitNames? trait)
        {
            Sim s = FhrqPick(delegate (Sim x) { return !x.HasTrait(TraitNames.Handy) && !x.SimDescription.IsBonehilda && !x.BuffManager.HasElement(BuffNames.InstantHandiness) && !x.BuffManager.HasElement(BuffNames.Servitude); });
            if (trait.HasValue) FhrqTrait(s, trait.Value);
            return s;
        }

        static void FhrqTrait(Sim s, TraitNames t)
        {
            sFhrqTraitSim = s;
            sFhrqTrait = t;
            FhrqRoom(s, t);
            if (!s.TraitManager.AddElement(t) || !s.HasTrait(t)) throw new McpException("setup: the trait was refused: " + t + ": " + FhrqWhy(s, t));
        }

        // Makes room for this trait: traits that exclude it go, then one more when all places are taken. Undo puts them back.
        static void FhrqRoom(Sim s, TraitNames n)
        {
            TraitManager t = s.TraitManager;
            if (t.HasElement(n)) return;
            Trait x;
            while (t.IsConflictingTrait(n, out x) && FhrqOut(t, x)) { }
            while (t.TraitsMaxed())
            {
                x = null;
                foreach (Trait y in t.List) if (y.IsVisible && !y.IsReward) x = y;
                if (x == null || !FhrqOut(t, x)) break;
            }
        }

        static bool FhrqOut(TraitManager t, Trait x)
        {
            if (!x.IsVisible || x.IsReward) return false;  // the game's own, not to be given back like the others
            TraitNames n = x.Guid;
            t.RemoveElement(n);
            if (t.HasElement(n)) return false;
            sFhrqOut.Add(n);
            return true;
        }

        static string FhrqWhy(Sim s, TraitNames n)
        {
            Trait x;
            return "has it " + s.TraitManager.HasElement(n) + ", excluded by another trait " + s.TraitManager.IsConflictingTrait(n, out x) + ", all places taken " + s.TraitManager.TraitsMaxed() + ", taken out " + sFhrqOut.Count;
        }

        // A whole TV that nobody uses (the step before buys one).
        static TV FhrqTv()
        {
            foreach (TV t in Sims3.Gameplay.Queries.GetObjects<TV>())
                if (t != null && !t.HasBeenDestroyed && t.InWorld && !t.InUse && t.Repairable != null && !t.Repairable.Broken && (float)FhrqGet(t.Repairable, typeof(RepairableComponent), "mRepairTime") == -1f) return t;
            throw new McpException("no whole TV that is free (the step before buys one)");
        }

        static Type FhrqAction(Type obj, string action) { return obj.GetNestedType(action, kFhrqAll); }

        // EA's own test of a repair action, met by the hook.
        static FhrqTest<T> FhrqTestOf<T>(string action)
        {
            object d = FhrqAction(typeof(T), action).GetField("Singleton", kFhrqAll | BindingFlags.DeclaredOnly).GetValue(null);
            MethodInfo m = d.GetType().GetMethod("Test", kFhrqAll | BindingFlags.DeclaredOnly);
            return (FhrqTest<T>)Delegate.CreateDelegate(typeof(FhrqTest<T>), d, m);  // bind-ok: EA's concrete method
        }

        static bool FhrqLeaks(GameObject o)
        {
            return ((Dictionary<GameObject, AlarmHandle>)FhrqGet(o.LotCurrent.PuddleManager, typeof(PuddleManager), "mFlowingPuddleAlarms")).ContainsKey(o);
        }

        static object FhrqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhrqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhrqUndo(); sFhrqSet = true; FhrqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhrqSet; FhrqUndo(); return r; }
            if (!sFhrqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112914) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhrqBase = (int[])c.Clone(); FhrqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhrqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhrqWould[part];
            int would = c[ws] - sFhrqBase[ws], fixd = c[ws + 1] - sFhrqBase[ws + 1], err = c[ws + 2] - sFhrqBase[ws + 2];
            bool bug;
            string detail = FhrqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhrqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhrqSwitch[part];
            switch (sw)
            {
                case "electricianshock":
                {
                    sFhrqSim = FhrqAlone(null);
                    sFhrqTv = FhrqTv();
                    if (sFhrqTv.Repairable == null || sFhrqTv.Repairable.ObjectRepairableType != RepairableComponent.RepairableType.Electrical) throw new McpException("the TV is not an electrical object");
                    sFhrqHadSkill = sFhrqSim.SkillManager.HasElement(SkillNames.Handiness);
                    sFhrqSkill = sFhrqSim.SkillManager.AddElement(SkillNames.Handiness) as Handiness;
                    if (sFhrqSkill == null) throw new McpException("no Handiness skill");
                    sFhrqOldDone = (int)FhrqGet(sFhrqSkill, typeof(Handiness), "mElectricalObjectsRepaired");
                    sFhrqHadBuff = sFhrqSim.BuffManager.HasElement(BuffNames.SingedElectricity);
                    if (!sFhrqHadBuff) sFhrqSim.BuffManager.AddElement(BuffNames.SingedElectricity, Origin.None);
                    if (!sFhrqSim.BuffManager.HasElement(BuffNames.SingedElectricity)) throw new McpException("the Singed moodlet was refused");
                    break;
                }
                case "bonerepair":
                {
                    sFhrqSim = FhrqAlone(null);
                    sFhrqTv = FhrqTv();
                    if (sFhrqTv.Repairable == null) throw new McpException("the TV cannot break");
                    break;
                }
                case "troughleak":
                {
                    foreach (WaterTrough t in Sims3.Gameplay.Queries.GetObjects<WaterTrough>())
                        if (t != null && !t.HasBeenDestroyed && t.InWorld && !t.InUse && t.LotCurrent != null && !t.LotCurrent.IsWorldLot && t.Upgradable != null && !t.Upgradable.AutoFillWater && !FhrqLeaks(t)) { sFhrqTrough = t; break; }
                    if (sFhrqTrough == null) throw new McpException("no water trough on a lot (the step before buys one; Pets must be installed)");
                    PuddleManager.AddFlowingPuddle(sFhrqTrough, sFhrqTrough.PuddleTuning);
                    if (!FhrqLeaks(sFhrqTrough)) throw new McpException("the leak did not start");
                    break;
                }
                case "botrepaironce":
                {
                    sFhrqSim = FhrqAlone(TraitNames.Handy);
                    sFhrqTv = FhrqTv();
                    if (sFhrqTv.Repairable == null) throw new McpException("the TV cannot break");
                    sFhrqOldBreaks = (int)FhrqGet(sFhrqTv.Repairable, typeof(RepairableComponent), "mNumberOfBreaks");
                    break;
                }
                case "handyself":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsBonehilda || s.Service != null || s.LotHome == null || s.LotCurrent != s.LotHome
                            || s.HasTrait(TraitNames.Handy) || s.BuffManager.HasElement(BuffNames.Servitude)) continue;
                        foreach (Sink k in s.LotHome.GetObjects<Sink>()) if (k != null && k.Repairable != null && !k.Repairable.Broken && !k.InUse) { sFhrqSink = k; break; }
                        if (sFhrqSink == null) continue;
                        sFhrqSim = s;
                        break;
                    }
                    if (sFhrqSim == null) throw new McpException("no Sim without the Handy trait who is at home and has a sink");
                    sFhrqTraitSim = sFhrqSim;
                    sFhrqTrait = TraitNames.Handy;
                    FhrqRoom(sFhrqSim, TraitNames.Handy);  // before the control, so that only Handy differs
                    r["sims_at_home"] = 1;
                    break;
                }
            }
        }

        static void FhrqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhrqSwitch[part];
            switch (sw)
            {
                case "electricianshock":
                {
                    int need = (int)FhrqGet(null, typeof(Handiness), "kElectricalObjectsForLifetimeOpp");
                    InteractionInstance i = FhrqMake(FhrqAction(typeof(TV), "RepairTV"), sFhrqTv, sFhrqSim);
                    FhrqSet(sFhrqSkill, typeof(Handiness), "mElectricalObjectsRepaired", 0);
                    bool plain = sFhrqTv.Repairable.StartRepair(i);
                    FhrqSet(sFhrqSkill, typeof(Handiness), "mElectricalObjectsRepaired", need);
                    bool electrician = sFhrqTv.Repairable.StartRepair(i);
                    if (plain) throw new McpException("control: a singed Sim without the reward was not shocked");
                    sFhrqBug = !electrician;
                    sFhrqWhat = "a singed Sim starts to repair a TV: shock without the Electrician reward " + !plain + ", with it " + !electrician;
                    break;
                }
                case "bonerepair":
                {
                    FhrqTest<TV> test = FhrqTestOf<TV>("RepairTV");
                    bool own, bone, ordered, was = sFhrqTv.Repairable.Broken;
                    GreyedOutTooltipCallback tip = null;
                    FhrqSet(sFhrqTv.Repairable, typeof(RepairableComponent), "mBroken", true);
                    try
                    {
                        ordered = test(sFhrqSim, sFhrqTv, false, ref tip);
                        own = test(sFhrqSim, sFhrqTv, true, ref tip);
                        sFhrqSim.SimDescription.IsBonehilda = true;
                        bone = test(sFhrqSim, sFhrqTv, true, ref tip);
                    }
                    finally
                    {
                        sFhrqSim.SimDescription.IsBonehilda = false;
                        FhrqSet(sFhrqTv.Repairable, typeof(RepairableComponent), "mBroken", was);
                    }
                    if (!ordered || own) throw new McpException("control: ordered repair allowed " + ordered + " (True expected), own choice of another Sim " + own + " (False expected)");
                    sFhrqBug = !bone;
                    sFhrqWhat = "own choice to repair a broken TV: another Sim " + own + ", Bonehilda " + bone;
                    break;
                }
                case "troughleak":
                {
                    Type cb = typeof(PuddleManager).GetNestedType("FlowingPuddleCallback", kFhrqAll);
                    int max = sFhrqTrough.PuddleTuning.MaxNumPuddles;
                    object leak = Activator.CreateInstance(cb, new object[] { sFhrqTrough, max, null });
                    FhrqVoidFn step = (FhrqVoidFn)FhrqFn(typeof(FhrqVoidFn), leak, cb, "SpreadPuddle");
                    sFhrqTiles = (List<LotLocation>)FhrqGet(leak, cb, "mPuddleTiles");
                    for (int n = 0; n < max; n++) step();
                    int full = sFhrqTiles.Count;
                    bool early = !FhrqLeaks(sFhrqTrough);
                    sFhrqMopped = new List<LotLocation>(sFhrqTiles);
                    foreach (LotLocation l in sFhrqMopped) PuddleManager.RemovePuddle(sFhrqTrough.LotCurrent.LotId, l);
                    step();
                    if (early || full != max) throw new McpException("control: the leak ended before EA's maximum (" + full + " of " + max + ")");
                    sFhrqBug = FhrqLeaks(sFhrqTrough);
                    sFhrqWhat = "all " + max + " puddles of a failed upgrade are made and mopped: the trough still leaks " + sFhrqBug;
                    break;
                }
                case "botrepaironce":
                {
                    RepairableComponent rep = sFhrqTv.Repairable;
                    FhrqActorFn done = (FhrqActorFn)FhrqFn(typeof(FhrqActorFn), rep, typeof(RepairableComponent), "ObjectRepaired");
                    InteractionQueue q = sFhrqSim.InteractionQueue;
                    List<InteractionInstance> list = (List<InteractionInstance>)FhrqGet(q, typeof(InteractionQueue), "mInteractionList");
                    bool active = (bool)FhrqGet(q, typeof(InteractionQueue), "mIsHeadInteractionActive");
                    InteractionInstance i = FhrqMake(typeof(RepairableComponent.ServoBotRepair), sFhrqTv, sFhrqSim);
                    FhrqSet(rep, typeof(RepairableComponent), "mNumberOfBreaks", 5);
                    FhrqSet(rep, typeof(RepairableComponent), "mBroken", true);
                    list.Insert(0, i);
                    FhrqSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                    try { rep.ForceRepaired(sFhrqSim); done(sFhrqSim); }
                    finally
                    {
                        list.Remove(i);
                        FhrqSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", active);
                    }
                    int left = (int)FhrqGet(rep, typeof(RepairableComponent), "mNumberOfBreaks");
                    if (rep.Broken || (left != 3 && left != 4)) throw new McpException("control: still broken " + rep.Broken + ", breaks 5 -> " + left);
                    sFhrqBug = left == 3;
                    sFhrqWhat = "one HandiBot repair by a bot with the Handy trait: breaks on record 5 -> " + left;
                    break;
                }
                case "handyself":
                {
                    FhrqTest<Sink> test = FhrqTestOf<Sink>("RepairSink");
                    bool plain, handy, was = sFhrqSink.Repairable.Broken;
                    GreyedOutTooltipCallback tip = null;
                    if (sFhrqSim.LotCurrent != sFhrqSim.LotHome) throw new McpException("the Sim has left home, run it again");
                    FhrqSet(sFhrqSink.Repairable, typeof(RepairableComponent), "mBroken", true);
                    try
                    {
                        plain = test(sFhrqSim, sFhrqSink, true, ref tip);
                        FhrqTrait(sFhrqSim, TraitNames.Handy);
                        handy = test(sFhrqSim, sFhrqSink, true, ref tip);
                    }
                    finally { FhrqSet(sFhrqSink.Repairable, typeof(RepairableComponent), "mBroken", was); }
                    if (plain) throw new McpException("control: a Sim without the Handy trait may repair by himself");
                    sFhrqBug = !handy;
                    sFhrqWhat = "own choice to repair the broken sink at home: without the Handy trait " + plain + ", with it " + handy;
                    break;
                }
            }
        }

        static string FhrqRead(int part, out bool bug)
        {
            bug = sFhrqBug;
            return sFhrqWhat;
        }

        static void FhrqUndo()
        {
            if (sFhrqSkill != null)
            {
                FhrqSet(sFhrqSkill, typeof(Handiness), "mElectricalObjectsRepaired", sFhrqOldDone);
                if (!sFhrqHadBuff) sFhrqSim.BuffManager.RemoveElement(BuffNames.SingedElectricity);
                if (!sFhrqHadSkill) sFhrqSim.SkillManager.RemoveElement(SkillNames.Handiness);
            }
            if (sFhrqTv != null) FhrqSet(sFhrqTv.Repairable, typeof(RepairableComponent), "mRepairTime", -1f);
            if (sFhrqTraitSim != null)
            {
                sFhrqTraitSim.TraitManager.RemoveElement(sFhrqTrait);
                foreach (TraitNames n in sFhrqOut) sFhrqTraitSim.TraitManager.AddElement(n);
            }
            sFhrqOut.Clear();
            if (sFhrqOldBreaks >= 0) FhrqSet(sFhrqTv.Repairable, typeof(RepairableComponent), "mNumberOfBreaks", sFhrqOldBreaks);
            if (sFhrqTrough != null)
            {
                PuddleManager.RemoveFlowingPuddle(sFhrqTrough);
                if (sFhrqTiles != null) foreach (LotLocation l in sFhrqTiles) PuddleManager.RemovePuddle(sFhrqTrough.LotCurrent.LotId, l);
            }
            sFhrqSim = null; sFhrqTv = null; sFhrqSink = null; sFhrqTrough = null; sFhrqSkill = null; sFhrqTiles = null; sFhrqMopped = null; sFhrqTraitSim = null;
            sFhrqOldBreaks = -1; sFhrqHadSkill = false; sFhrqHadBuff = false; sFhrqBug = false; sFhrqWhat = null;
            sFhrqSet = false; sFhrqBase = null;
        }
    }
}
