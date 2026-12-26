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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;

namespace Ts3Agent
{
    // Forced repros for docs/8901 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs, the objects are made for the test.
    public static partial class Handlers
    {
        static void RegisterForceWinterGames()
        {
            Dispatcher.Register("onlinedatekept_force", delegate (Args a) { return FwgRun(a, 0); });
            Dispatcher.Register("snowtargetwait_force", delegate (Args a) { return FwgRun(a, 1); });
            Dispatcher.Register("snowangelorder_force", delegate (Args a) { return FwgRun(a, 2); });
            Dispatcher.Register("couplespinboth_force", delegate (Args a) { return FwgRun(a, 3); });
        }

        static readonly string[] kFwgSwitch = { "onlinedatekept", "snowtargetwait", "snowangelorder", "couplespinboth" };
        static readonly int[] kFwgWould = { 76060, 76063, 76066, 76069 };
        const BindingFlags kFwgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwgBase;
        static bool sFwgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwgPick(params Sim[] not)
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
        static T FwgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwgMade = new List<GameObject>();
        delegate void FwgVoidFn();
        static object FwgGet(object o, Type t, string f) { return t.GetField(f, kFwgAll).GetValue(o); }
        static void FwgSet(object o, Type t, string f, object v) { t.GetField(f, kFwgAll).SetValue(o, v); }
        static Delegate FwgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FwgCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFwgMade.Add(t);
            return t;
        }

        // This Sim is in this action, for the length of the call: his queue is put aside and comes back with FwgHeadBack.
        static void FwgHead(int n, InteractionInstance i)
        {
            InteractionQueue q = sFwgSims[n].InteractionQueue;
            sFwgQueues[n] = FwgGet(q, typeof(InteractionQueue), "mInteractionList");
            sFwgActive[n] = FwgGet(q, typeof(InteractionQueue), "mIsHeadInteractionActive");
            List<InteractionInstance> one = new List<InteractionInstance>();
            one.Add(i);
            FwgSet(q, typeof(InteractionQueue), "mInteractionList", one);
            FwgSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
        }

        static void FwgHeadBack()
        {
            for (int n = 0; n < sFwgQueues.Length; n++)
                if (sFwgQueues[n] != null)
                {
                    FwgSet(sFwgSims[n].InteractionQueue, typeof(InteractionQueue), "mInteractionList", sFwgQueues[n]);
                    FwgSet(sFwgSims[n].InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", sFwgActive[n]);
                    sFwgQueues[n] = null;
                }
        }

        static readonly object[] sFwgQueues = new object[2], sFwgActive = new object[2];
        static readonly Sim[] sFwgSims = new Sim[3];
        static SnowWaterFight sFwgFight;
        static SnowAngel sFwgAngel;
        static SkatingRink sFwgRink;
        static bool sFwgBug;
        static string sFwgWhat;
        delegate void FwgDateFn(ulong id);
        delegate void FwgFixFn(SimDescription sim);
        delegate void FwgSpinFn(StateMachineClient smc, InteractionInstance.LoopData data);

        static object FwgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwgUndo(); sFwgSet = true; FwgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwgSet; FwgUndo(); return r; }
            if (!sFwgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 76071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwgBase = (int[])c.Clone(); FwgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwgWould[part];
            int would = c[ws] - sFwgBase[ws], fixd = c[ws + 1] - sFwgBase[ws + 1], err = c[ws + 2] - sFwgBase[ws + 2];
            bool bug;
            string detail = FwgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwgSwitch[part];
            switch (sw)
            {
                case "onlinedatekept":
                {
                    sFwgSims[0] = FwgPick(); sFwgSims[1] = FwgPick(sFwgSims[0]);
                    break;
                }
                case "snowtargetwait":
                {
                    sFwgSims[0] = FwgPick(); sFwgSims[1] = FwgPick(sFwgSims[0]); sFwgSims[2] = FwgPick(sFwgSims[0], sFwgSims[1]);
                    sFwgFight = FwgCls<SnowWaterFight>();
                    break;
                }
                case "snowangelorder":
                {
                    sFwgSims[0] = FwgPick();
                    sFwgAngel = GlobalFunctions.CreateObjectOutOfWorld("snowAngelAdult", ProductVersion.EP8) as SnowAngel;
                    if (sFwgAngel == null) throw new McpException("no snow angel (Seasons is not installed)");
                    sFwgMade.Add(sFwgAngel);
                    Vector3 at = sFwgSims[0].Position, to = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFwgAngel, ref at, ref to)) throw new McpException("no room for a snow angel next to the NPC");
                    sFwgAngel.SetPosition(at); sFwgAngel.AddToWorld();
                    break;
                }
                case "couplespinboth":
                {
                    sFwgSims[0] = FwgPick(); sFwgSims[1] = FwgPick(sFwgSims[0]);
                    sFwgRink = FwgCls<SkatingRinkIceSmall>();  // SkatingRink is abstract: the game makes no script for it
                    break;
                }
            }
        }

        static void FwgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwgSwitch[part];
            switch (sw)
            {
                case "onlinedatekept":
                {
                    Type t = typeof(OnlineDatingManager).GetNestedType("OnlineDatingRecord", kFwgAll);
                    object rec = Activator.CreateInstance(t, new object[] { sFwgSims[0].SimDescription.SimDescriptionId });
                    FwgDateFn accept = (FwgDateFn)FwgFn(typeof(FwgDateFn), rec, t, "AcceptedDate");
                    FwgFixFn load = (FwgFixFn)FwgFn(typeof(FwgFixFn), rec, t, "FixUp");
                    accept(sFwgSims[1].SimDescription.SimDescriptionId);
                    if (FwgGet(rec, t, "mAcceptedDates") == null) throw new McpException("onlinedatekept_force: the date was not accepted");
                    EventTracker.RemoveListener((EventListener)FwgGet(rec, t, "mSimChangedLotEvent"));
                    FwgSet(rec, t, "mSimChangedLotEvent", null);  // the listener is not saved
                    FieldInfo box = t.GetField("mActiveMessages", kFwgAll);
                    box.SetValue(rec, Activator.CreateInstance(box.FieldType));  // an inbox that was read and is empty
                    load(sFwgSims[0].SimDescription);  // what every load does
                    bool dates = FwgGet(rec, t, "mAcceptedDates") != null, hears = FwgGet(rec, t, "mSimChangedLotEvent") != null;
                    if (hears) EventTracker.RemoveListener((EventListener)FwgGet(rec, t, "mSimChangedLotEvent"));
                    sFwgBug = !dates || !hears;
                    sFwgWhat = "after a load the accepted date is known " + dates + ", and the first meeting is waited for " + hears;
                    break;
                }
                case "snowtargetwait":
                {
                    SnowWaterFight f = sFwgFight;
                    Sim[] slots = (Sim[])FwgGet(f, typeof(SnowWaterFight), "PlayerSlots");
                    for (int n = 0; n < 2; n++)
                    {
                        Sim s = sFwgSims[n];
                        FwgHead(n, FwgMake(typeof(SnowWaterFight.SnowWaterFightWait), f, s));
                        slots[n] = s;
                    }
                    f.TargetedPlayer = sFwgSims[2];  // the player targets a Sim who has no place in the ring
                    FwgVoidFn tick = (FwgVoidFn)FwgFn(typeof(FwgVoidFn), f, typeof(SnowWaterFight), "ControllerCallback");
                    string error = "";
                    try { tick(); }
                    catch (Exception e) { error = e.GetType().Name; }
                    FwgHeadBack();
                    f.TargetedPlayer = null;
                    slots[0] = null; slots[1] = null;
                    sFwgBug = error.Length > 0;
                    sFwgWhat = "the minute of the fight ended with " + (sFwgBug ? "the error " + error + ", which stops the fight" : "no error");
                    break;
                }
                case "snowangelorder":
                {
                    SnowAngel g = sFwgAngel;
                    InteractionInstance i = FwgMake(typeof(SnowAngel.DestroySnowAngel), g, sFwgSims[0]);
                    object fade = FwgGet(g, typeof(SnowAngel), "mFadeAlarmHandle");
                    i.Cleanup();  // the order is cancelled while it waits in the queue
                    sFwgWhat = "the angel has not been looked at";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        Simulator.Sleep(300u);
                        bool melts = !g.HasBeenDestroyed && !fade.Equals(FwgGet(g, typeof(SnowAngel), "mFadeAlarmHandle"));  // deep snow: EA sets the alarm that melts it (every angel has the listener from its start)
                        sFwgBug = g.HasBeenDestroyed || melts;
                        sFwgWhat = "after a cancelled order to destroy it the angel is gone " + g.HasBeenDestroyed + ", begins to melt " + melts;
                    }));
                    break;
                }
                case "couplespinboth":
                {
                    Type t = typeof(SkatingRink.Skate);
                    InteractionInstance[] i = new InteractionInstance[2];
                    Skill[] k = new Skill[2];
                    for (int n = 0; n < 2; n++)
                    {
                        Sim s = sFwgSims[n];
                        i[n] = FwgMake(t, sFwgRink, s);
                        k[n] = s.SkillManager.AddElement(SkillNames.Skating);
                        FwgSet(i[n], t, "mSkatingSkill", k[n]);
                        FwgSet(i[n], t, "mSpinWithPartner", sFwgSims[1 - n]);
                    }
                    FwgSpinFn spin = (FwgSpinFn)FwgFn(typeof(FwgSpinFn), i[0], t, "CouplesSpinCallback");
                    float fall = (float)FwgGet(null, t, "kChanceForCouplesSpinToFall");
                    float a0 = k[0].SkillPoints + 100000f * k[0].SkillLevel, b0 = k[1].SkillPoints + 100000f * k[1].SkillLevel;
                    try
                    {
                        FwgSet(null, t, "kChanceForCouplesSpinToFall", 0f);  // no fall, for the length of this call
                        FwgHead(0, i[0]); FwgHead(1, i[1]);  // both are on the ice
                        spin(null, default(InteractionInstance.LoopData));
                    }
                    finally
                    {
                        FwgSet(null, t, "kChanceForCouplesSpinToFall", fall);
                        FwgHeadBack();
                    }
                    bool one = k[0].SkillPoints + 100000f * k[0].SkillLevel > a0, two = k[1].SkillPoints + 100000f * k[1].SkillLevel > b0;
                    sFwgBug = one && !two;
                    sFwgWhat = "from the couple spin the one who asked got skill " + one + ", the partner " + two;
                    break;
                }
            }
        }

        static string FwgRead(int part, out bool bug)
        {
            bug = sFwgBug;
            return sFwgWhat;
        }

        static void FwgUndo()
        {
            FwgHeadBack();
            foreach (Sim s in sFwgSims)
                if (s != null && !s.HasBeenDestroyed)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    s.ClearExitReasons();
                }
            foreach (GameObject o in sFwgMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFwgMade.Clear();
            for (int n = 0; n < sFwgSims.Length; n++) sFwgSims[n] = null;
            sFwgFight = null; sFwgAngel = null; sFwgRink = null; sFwgWhat = null; sFwgBug = false;
            sFwgSet = false; sFwgBase = null;
        }
    }
}
