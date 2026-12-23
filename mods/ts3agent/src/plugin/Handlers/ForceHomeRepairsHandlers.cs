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
            Dispatcher.Register("electricianshock_force", delegate (Args a) { return FhrRun(a, 0); });
            Dispatcher.Register("bonerepair_force", delegate (Args a) { return FhrRun(a, 1); });
            Dispatcher.Register("troughleak_force", delegate (Args a) { return FhrRun(a, 2); });
            Dispatcher.Register("botrepaironce_force", delegate (Args a) { return FhrRun(a, 3); });
            Dispatcher.Register("handyself_force", delegate (Args a) { return FhrRun(a, 4); });
        }

        static readonly string[] kFhrSwitch = { "electricianshock", "bonerepair", "troughleak", "botrepaironce", "handyself" };
        static readonly int[] kFhrWould = { 112900, 112903, 112906, 112909, 112912 };
        const BindingFlags kFhrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhrBase;
        static bool sFhrSet;
        // An idle adult human NPC on a lot who passes the test; his actions are cancelled.
        static Sim FhrPick(Predicate<Sim> ok)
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

        delegate void FhrVoidFn();
        static object FhrGet(object o, Type t, string f) { return t.GetField(f, kFhrAll).GetValue(o); }
        static void FhrSet(object o, Type t, string f, object v) { t.GetField(f, kFhrAll).SetValue(o, v); }
        static Delegate FhrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FhrActorFn(IActor a);
        delegate bool FhrTest<T>(Sim a, T target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        static Sim sFhrSim;
        static TV sFhrTv;
        static Sink sFhrSink;
        static WaterTrough sFhrTrough;
        static Handiness sFhrSkill;
        static List<LotLocation> sFhrTiles, sFhrMopped;
        static int sFhrOldDone, sFhrOldBreaks = -1;
        static bool sFhrHadSkill, sFhrHadBuff, sFhrBug;
        static Sim sFhrTraitSim;
        static TraitNames sFhrTrait;
        static string sFhrWhat;

        // An NPC without the Handy trait and without a moodlet that lets him repair; the trait is given to him when asked for.
        static Sim FhrAlone(TraitNames? trait)
        {
            Sim s = FhrPick(delegate (Sim x) { return !x.HasTrait(TraitNames.Handy) && !x.SimDescription.IsBonehilda && !x.BuffManager.HasElement(BuffNames.InstantHandiness) && !x.BuffManager.HasElement(BuffNames.Servitude); });
            if (trait.HasValue) FhrTrait(s, trait.Value);
            return s;
        }

        static void FhrTrait(Sim s, TraitNames t)
        {
            sFhrTraitSim = s;
            sFhrTrait = t;
            if (!s.TraitManager.AddElement(t) || !s.HasTrait(t)) throw new McpException("the trait was refused: " + t);
        }

        // A whole TV that nobody uses (the step before buys one).
        static TV FhrTv()
        {
            foreach (TV t in Sims3.Gameplay.Queries.GetObjects<TV>())
                if (t != null && !t.HasBeenDestroyed && t.InWorld && !t.InUse && t.Repairable != null && !t.Repairable.Broken && (float)FhrGet(t.Repairable, typeof(RepairableComponent), "mRepairTime") == -1f) return t;
            throw new McpException("no whole TV that is free (the step before buys one)");
        }

        static Type FhrAction(Type obj, string action) { return obj.GetNestedType(action, kFhrAll); }

        // EA's own test of a repair action, met by the hook.
        static FhrTest<T> FhrTestOf<T>(string action)
        {
            object d = FhrAction(typeof(T), action).GetField("Singleton", kFhrAll | BindingFlags.DeclaredOnly).GetValue(null);
            MethodInfo m = d.GetType().GetMethod("Test", kFhrAll | BindingFlags.DeclaredOnly);
            return (FhrTest<T>)Delegate.CreateDelegate(typeof(FhrTest<T>), d, m);  // bind-ok: EA's concrete method
        }

        static bool FhrLeaks(GameObject o)
        {
            return ((Dictionary<GameObject, AlarmHandle>)FhrGet(o.LotCurrent.PuddleManager, typeof(PuddleManager), "mFlowingPuddleAlarms")).ContainsKey(o);
        }

        static object FhrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhrUndo(); sFhrSet = true; FhrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhrSet; FhrUndo(); return r; }
            if (!sFhrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112914) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhrBase = (int[])c.Clone(); FhrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhrWould[part];
            int would = c[ws] - sFhrBase[ws], fixd = c[ws + 1] - sFhrBase[ws + 1], err = c[ws + 2] - sFhrBase[ws + 2];
            bool bug;
            string detail = FhrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhrSwitch[part];
            switch (sw)
            {
                case "electricianshock":
                {
                    sFhrSim = FhrAlone(null);
                    sFhrTv = FhrTv();
                    if (sFhrTv.Repairable == null || sFhrTv.Repairable.ObjectRepairableType != RepairableComponent.RepairableType.Electrical) throw new McpException("the TV is not an electrical object");
                    sFhrHadSkill = sFhrSim.SkillManager.HasElement(SkillNames.Handiness);
                    sFhrSkill = sFhrSim.SkillManager.AddElement(SkillNames.Handiness) as Handiness;
                    if (sFhrSkill == null) throw new McpException("no Handiness skill");
                    sFhrOldDone = (int)FhrGet(sFhrSkill, typeof(Handiness), "mElectricalObjectsRepaired");
                    sFhrHadBuff = sFhrSim.BuffManager.HasElement(BuffNames.SingedElectricity);
                    if (!sFhrHadBuff) sFhrSim.BuffManager.AddElement(BuffNames.SingedElectricity, Origin.None);
                    if (!sFhrSim.BuffManager.HasElement(BuffNames.SingedElectricity)) throw new McpException("the Singed moodlet was refused");
                    break;
                }
                case "bonerepair":
                {
                    sFhrSim = FhrAlone(null);
                    sFhrTv = FhrTv();
                    if (sFhrTv.Repairable == null) throw new McpException("the TV cannot break");
                    break;
                }
                case "troughleak":
                {
                    foreach (WaterTrough t in Sims3.Gameplay.Queries.GetObjects<WaterTrough>())
                        if (t != null && !t.HasBeenDestroyed && t.InWorld && !t.InUse && t.LotCurrent != null && !t.LotCurrent.IsWorldLot && t.Upgradable != null && !t.Upgradable.AutoFillWater && !FhrLeaks(t)) { sFhrTrough = t; break; }
                    if (sFhrTrough == null) throw new McpException("no water trough on a lot (the step before buys one; Pets must be installed)");
                    PuddleManager.AddFlowingPuddle(sFhrTrough, sFhrTrough.PuddleTuning);
                    if (!FhrLeaks(sFhrTrough)) throw new McpException("the leak did not start");
                    break;
                }
                case "botrepaironce":
                {
                    sFhrSim = FhrAlone(TraitNames.Handy);
                    sFhrTv = FhrTv();
                    if (sFhrTv.Repairable == null) throw new McpException("the TV cannot break");
                    sFhrOldBreaks = (int)FhrGet(sFhrTv.Repairable, typeof(RepairableComponent), "mNumberOfBreaks");
                    break;
                }
                case "handyself":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsBonehilda || s.Service != null || s.LotHome == null || s.LotCurrent != s.LotHome
                            || s.HasTrait(TraitNames.Handy) || s.BuffManager.HasElement(BuffNames.Servitude)) continue;
                        foreach (Sink k in s.LotHome.GetObjects<Sink>()) if (k != null && k.Repairable != null && !k.Repairable.Broken && !k.InUse) { sFhrSink = k; break; }
                        if (sFhrSink == null) continue;
                        sFhrSim = s;
                        break;
                    }
                    if (sFhrSim == null) throw new McpException("no Sim without the Handy trait who is at home and has a sink");
                    r["sims_at_home"] = 1;
                    break;
                }
            }
        }

        static void FhrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhrSwitch[part];
            switch (sw)
            {
                case "electricianshock":
                {
                    int need = (int)FhrGet(null, typeof(Handiness), "kElectricalObjectsForLifetimeOpp");
                    InteractionInstance i = FhrMake(FhrAction(typeof(TV), "RepairTV"), sFhrTv, sFhrSim);
                    FhrSet(sFhrSkill, typeof(Handiness), "mElectricalObjectsRepaired", 0);
                    bool plain = sFhrTv.Repairable.StartRepair(i);
                    FhrSet(sFhrSkill, typeof(Handiness), "mElectricalObjectsRepaired", need);
                    bool electrician = sFhrTv.Repairable.StartRepair(i);
                    if (plain) throw new McpException("control: a singed Sim without the reward was not shocked");
                    sFhrBug = !electrician;
                    sFhrWhat = "a singed Sim starts to repair a TV: shock without the Electrician reward " + !plain + ", with it " + !electrician;
                    break;
                }
                case "bonerepair":
                {
                    FhrTest<TV> test = FhrTestOf<TV>("RepairTV");
                    bool own, bone, ordered, was = sFhrTv.Repairable.Broken;
                    GreyedOutTooltipCallback tip = null;
                    FhrSet(sFhrTv.Repairable, typeof(RepairableComponent), "mBroken", true);
                    try
                    {
                        ordered = test(sFhrSim, sFhrTv, false, ref tip);
                        own = test(sFhrSim, sFhrTv, true, ref tip);
                        sFhrSim.SimDescription.IsBonehilda = true;
                        bone = test(sFhrSim, sFhrTv, true, ref tip);
                    }
                    finally
                    {
                        sFhrSim.SimDescription.IsBonehilda = false;
                        FhrSet(sFhrTv.Repairable, typeof(RepairableComponent), "mBroken", was);
                    }
                    if (!ordered || own) throw new McpException("control: ordered repair allowed " + ordered + " (True expected), own choice of another Sim " + own + " (False expected)");
                    sFhrBug = !bone;
                    sFhrWhat = "own choice to repair a broken TV: another Sim " + own + ", Bonehilda " + bone;
                    break;
                }
                case "troughleak":
                {
                    Type cb = typeof(PuddleManager).GetNestedType("FlowingPuddleCallback", kFhrAll);
                    int max = sFhrTrough.PuddleTuning.MaxNumPuddles;
                    object leak = Activator.CreateInstance(cb, new object[] { sFhrTrough, max, null });
                    FhrVoidFn step = (FhrVoidFn)FhrFn(typeof(FhrVoidFn), leak, cb, "SpreadPuddle");
                    sFhrTiles = (List<LotLocation>)FhrGet(leak, cb, "mPuddleTiles");
                    for (int n = 0; n < max; n++) step();
                    int full = sFhrTiles.Count;
                    bool early = !FhrLeaks(sFhrTrough);
                    sFhrMopped = new List<LotLocation>(sFhrTiles);
                    foreach (LotLocation l in sFhrMopped) PuddleManager.RemovePuddle(sFhrTrough.LotCurrent.LotId, l);
                    step();
                    if (early || full != max) throw new McpException("control: the leak ended before EA's maximum (" + full + " of " + max + ")");
                    sFhrBug = FhrLeaks(sFhrTrough);
                    sFhrWhat = "all " + max + " puddles of a failed upgrade are made and mopped: the trough still leaks " + sFhrBug;
                    break;
                }
                case "botrepaironce":
                {
                    RepairableComponent rep = sFhrTv.Repairable;
                    FhrActorFn done = (FhrActorFn)FhrFn(typeof(FhrActorFn), rep, typeof(RepairableComponent), "ObjectRepaired");
                    InteractionQueue q = sFhrSim.InteractionQueue;
                    List<InteractionInstance> list = (List<InteractionInstance>)FhrGet(q, typeof(InteractionQueue), "mInteractionList");
                    bool active = (bool)FhrGet(q, typeof(InteractionQueue), "mIsHeadInteractionActive");
                    InteractionInstance i = FhrMake(typeof(RepairableComponent.ServoBotRepair), sFhrTv, sFhrSim);
                    FhrSet(rep, typeof(RepairableComponent), "mNumberOfBreaks", 5);
                    FhrSet(rep, typeof(RepairableComponent), "mBroken", true);
                    list.Insert(0, i);
                    FhrSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                    try { rep.ForceRepaired(sFhrSim); done(sFhrSim); }
                    finally
                    {
                        list.Remove(i);
                        FhrSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", active);
                    }
                    int left = (int)FhrGet(rep, typeof(RepairableComponent), "mNumberOfBreaks");
                    if (rep.Broken || (left != 3 && left != 4)) throw new McpException("control: still broken " + rep.Broken + ", breaks 5 -> " + left);
                    sFhrBug = left == 3;
                    sFhrWhat = "one HandiBot repair by a bot with the Handy trait: breaks on record 5 -> " + left;
                    break;
                }
                case "handyself":
                {
                    FhrTest<Sink> test = FhrTestOf<Sink>("RepairSink");
                    bool plain, handy, was = sFhrSink.Repairable.Broken;
                    GreyedOutTooltipCallback tip = null;
                    if (sFhrSim.LotCurrent != sFhrSim.LotHome) throw new McpException("the Sim has left home, run it again");
                    FhrSet(sFhrSink.Repairable, typeof(RepairableComponent), "mBroken", true);
                    try
                    {
                        plain = test(sFhrSim, sFhrSink, true, ref tip);
                        FhrTrait(sFhrSim, TraitNames.Handy);
                        handy = test(sFhrSim, sFhrSink, true, ref tip);
                    }
                    finally { FhrSet(sFhrSink.Repairable, typeof(RepairableComponent), "mBroken", was); }
                    if (plain) throw new McpException("control: a Sim without the Handy trait may repair by himself");
                    sFhrBug = !handy;
                    sFhrWhat = "own choice to repair the broken sink at home: without the Handy trait " + plain + ", with it " + handy;
                    break;
                }
            }
        }

        static string FhrRead(int part, out bool bug)
        {
            bug = sFhrBug;
            return sFhrWhat;
        }

        static void FhrUndo()
        {
            if (sFhrSkill != null)
            {
                FhrSet(sFhrSkill, typeof(Handiness), "mElectricalObjectsRepaired", sFhrOldDone);
                if (!sFhrHadBuff) sFhrSim.BuffManager.RemoveElement(BuffNames.SingedElectricity);
                if (!sFhrHadSkill) sFhrSim.SkillManager.RemoveElement(SkillNames.Handiness);
            }
            if (sFhrTv != null) FhrSet(sFhrTv.Repairable, typeof(RepairableComponent), "mRepairTime", -1f);
            if (sFhrTraitSim != null) sFhrTraitSim.TraitManager.RemoveElement(sFhrTrait);
            if (sFhrOldBreaks >= 0) FhrSet(sFhrTv.Repairable, typeof(RepairableComponent), "mNumberOfBreaks", sFhrOldBreaks);
            if (sFhrTrough != null)
            {
                PuddleManager.RemoveFlowingPuddle(sFhrTrough);
                if (sFhrTiles != null) foreach (LotLocation l in sFhrTiles) PuddleManager.RemovePuddle(sFhrTrough.LotCurrent.LotId, l);
            }
            sFhrSim = null; sFhrTv = null; sFhrSink = null; sFhrTrough = null; sFhrSkill = null; sFhrTiles = null; sFhrMopped = null; sFhrTraitSim = null;
            sFhrOldBreaks = -1; sFhrHadSkill = false; sFhrHadBuff = false; sFhrBug = false; sFhrWhat = null;
            sFhrSet = false; sFhrBase = null;
        }
    }
}
