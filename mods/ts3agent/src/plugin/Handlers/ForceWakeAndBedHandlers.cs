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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using AlarmClock = Sims3.Gameplay.Objects.Electronics.AlarmClock;

namespace Ts3Agent
{
    // Forced repros for docs/9900 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Uses one idle NPC at home; op undo puts back his job, his clocks and his traits. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceWakeAndBed()
        {
            Dispatcher.Register("selfemployedbedtime_force", delegate (Args a) { return FwbRun(a, 0); });
            Dispatcher.Register("alarmmodernwake_force", delegate (Args a) { return FwbRun(a, 1); });
            Dispatcher.Register("makebedafter_force", delegate (Args a) { return FwbRun(a, 2); });
        }

        static readonly string[] kFwbSwitch = { "selfemployedbedtime", "alarmmodernwake", "makebedafter" };
        static readonly int[] kFwbWould = { 86000, 86003, 86006 };
        const BindingFlags kFwbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwbBase;
        static bool sFwbSet;
        // An idle adult human NPC at home, not in the list; his actions are cancelled.
        static Sim FwbPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsVampire && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && s.LotCurrent == s.LotHome && s.LotCurrent.IsResidentialLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC at home");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FwbObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwbMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            foreach (Type c in typeof(T).Assembly.GetTypes())  // by its class, on the model of a book: any model will do
            {
                if (c.IsAbstract || !typeof(T).IsAssignableFrom(c)) continue;
                T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, c.FullName, null) as T;
                if (t != null) { sFwbMade.Add(t); return t; }
            }
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwbMade = new List<GameObject>();
        delegate void FwbVoidFn();
        static object FwbGet(object o, Type t, string f) { return t.GetField(f, kFwbAll).GetValue(o); }
        static void FwbSet(object o, Type t, string f, object v) { t.GetField(f, kFwbAll).SetValue(o, v); }
        static Delegate FwbFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwbAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFwbSim;
        static Bed sFwbBed;
        static AlarmClock sFwbClock;
        static List<IAlarmClock> sFwbOld;
        static AlarmHandle sFwbAlarm;
        static bool sFwbBug, sFwbNeat;
        static string sFwbWhat;
        static Occupation sFwbJob;
        static bool sFwbJobSet;

        static void FwbKeepClocks()
        {
            sFwbOld = new List<IAlarmClock>(sFwbSim.WakeupAlarmClocks);
            sFwbSim.WakeupAlarmClocks.Clear();
            sFwbAlarm = sFwbSim.WakeupAlarm;
        }

        // the Sim counts as self-employed for one question; undo gives the old job back
        static void FwbSkillCareer(Sim s)
        {
            Occupation job = null;
            foreach (Occupation o in CareerManager.OccupationList) if (o is SkillBasedCareer) { job = o; break; }
            if (job == null) throw new McpException("selfemployedbedtime_force: no self-employed career in this game (Ambitions missing)");
            sFwbJob = (Occupation)FwbGet(s.CareerManager, typeof(CareerManager), "mJob"); sFwbJobSet = true;
            FwbSet(s.CareerManager, typeof(CareerManager), "mJob", job);
        }

        static object FwbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwbUndo(); sFwbSet = true; FwbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwbSet; FwbUndo(); return r; }
            if (!sFwbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 86008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwbBase = (int[])c.Clone(); FwbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwbWould[part];
            int would = c[ws] - sFwbBase[ws], fixd = c[ws + 1] - sFwbBase[ws + 1], err = c[ws + 2] - sFwbBase[ws + 2];
            bool bug;
            string detail = FwbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwbSwitch[part];
            switch (sw)
            {
                case "selfemployedbedtime":
                {
                    sFwbSim = FwbPick();
                    FwbSkillCareer(sFwbSim);
                    break;
                }
                case "alarmmodernwake":
                {
                    sFwbSim = FwbPick();
                    sFwbClock = FwbObj<AlarmClockModern>("AlarmClockModern");
                    sFwbClock.SetPosition(sFwbSim.Position);
                    sFwbClock.AddToWorld();
                    FwbKeepClocks();
                    sFwbSim.WakeupAlarmClocks.Add(sFwbClock);
                    ((List<Sim>)FwbGet(sFwbClock, typeof(AlarmClock), "SimsWithAlarms")).Add(sFwbSim);
                    break;
                }
                case "makebedafter":
                {
                    sFwbSim = FwbPick();
                    sFwbBed = null;
                    foreach (Bed b in Sims3.Gameplay.Queries.GetObjects<Bed>()) if (b is BedDouble && b.LotCurrent == sFwbSim.LotCurrent && !b.InUse) { sFwbBed = b; break; }
                    if (sFwbBed == null) throw new McpException("makebedafter_force: no free double bed at the Sim's home");
                    sFwbNeat = !sFwbSim.TraitManager.HasElement(TraitNames.Neat);
                    if (sFwbNeat) sFwbSim.TraitManager.AddHiddenElement(TraitNames.Neat);
                    break;
                }
            }
        }

        static void FwbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwbSwitch[part];
            switch (sw)
            {
                case "selfemployedbedtime":
                {
                    float h = sFwbSim.HoursUntilWakeupTime, want = SimClock.HoursUntil(Sim.DefaultWakeupTime);
                    sFwbBug = h == float.MaxValue;
                    bool late = SimClock.HoursUntil(sFwbSim.WakeupTime) <= 8f;
                    sFwbWhat = "a self-employed Sim gets up in " + (sFwbBug ? "no" : h.ToString("F1")) + " hours (a Sim without a job in " + want.ToString("F1") + "), bed time " + sFwbSim.IsTimeForBed + " when it should be " + late + ", never " + sFwbBug;
                    break;
                }
                case "alarmmodernwake":
                {
                    if (sFwbSim.Household.LotHome != sFwbClock.LotCurrent || sFwbClock.RoomId != sFwbSim.RoomId) throw new McpException("alarmmodernwake_force: the clock is not in the Sim's room at home");
                    Type up = typeof(AlarmClock).GetNestedType("SetAlarmClock", kFwbAll).GetNestedType("AlarmWakeUp", kFwbAll);
                    object alarm = up.GetConstructor(new Type[] { typeof(Sim) }).Invoke(new object[] { sFwbSim });
                    sFwbSim.ClearExitReasons();
                    sFwbSim.SetIsSleeping(true);
                    try { ((FwbVoidFn)FwbFn(typeof(FwbVoidFn), alarm, up, "AlarmWakeUpCallback"))(); }  // what the alarm does at the hour set
                    finally { sFwbSim.SetIsSleeping(false); }
                    sFwbBug = !sFwbSim.HasExitReason(ExitReason.Canceled);
                    sFwbSim.ClearExitReasons();
                    sFwbWhat = "the modern clock rings beside a sleeper: he sleeps on " + sFwbBug;
                    break;
                }
                case "makebedafter":
                {
                    BedData side = (BedData)sFwbBed.PartComponent.GetParts()[0];
                    bool made = side.BedMade;
                    sFwbSim.InteractionQueue.CancelAllInteractions();
                    ((List<InteractionInstance>)FwbGet(sFwbSim.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Add(Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, sFwbSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));  // it only has to wait there
                    side.BedMade = false;
                    try { sFwbBug = sFwbBed.ShouldMakeBed(side, sFwbSim); }  // what GetOutOfBed asks; true = make it at once
                    finally { side.BedMade = made; sFwbSim.InteractionQueue.CancelAllInteractions(); }
                    sFwbWhat = "a Neat Sim gets up with an order waiting: makes the bed first " + sFwbBug;
                    break;
                }
            }
        }

        static string FwbRead(int part, out bool bug)
        {
            bug = sFwbBug;
            return sFwbWhat;
        }

        static void FwbUndo()
        {
            if (sFwbSim != null && !sFwbSim.HasBeenDestroyed)
            {
                if (sFwbJobSet) FwbSet(sFwbSim.CareerManager, typeof(CareerManager), "mJob", sFwbJob);
                if (sFwbNeat) sFwbSim.TraitManager.RemoveElement(TraitNames.Neat);
                if (sFwbOld != null)
                {
                    sFwbSim.WakeupAlarmClocks.Clear();
                    foreach (IAlarmClock c in sFwbOld) sFwbSim.WakeupAlarmClocks.Add(c);
                    if (sFwbSim.WakeupAlarm != sFwbAlarm) { sFwbSim.RemoveAlarm(sFwbSim.WakeupAlarm); sFwbSim.WakeupAlarm = sFwbAlarm; }
                }
            }
            if (sFwbClock != null) ((List<Sim>)FwbGet(sFwbClock, typeof(AlarmClock), "SimsWithAlarms")).Clear();
            foreach (GameObject g in sFwbMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFwbMade.Clear();
            sFwbSim = null; sFwbBed = null; sFwbClock = null; sFwbOld = null; sFwbJob = null; sFwbJobSet = false; sFwbNeat = false; sFwbBug = false; sFwbWhat = null;
            sFwbSet = false; sFwbBase = null;
        }
    }
}
