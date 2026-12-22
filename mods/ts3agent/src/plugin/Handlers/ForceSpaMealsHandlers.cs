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
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/9704 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC; nothing is bought or eaten.
    public static partial class Handlers
    {
        static void RegisterForceSpaMeals()
        {
            Dispatcher.Register("eatoutsideevents_force", delegate (Args a) { return FsmRun(a, 0); });
            Dispatcher.Register("spacoupontravel_force", delegate (Args a) { return FsmRun(a, 1); });
            Dispatcher.Register("spacouponfree_force", delegate (Args a) { return FsmRun(a, 2); });
            Dispatcher.Register("donatecancel_force", delegate (Args a) { return FsmRun(a, 3); });
        }

        static readonly string[] kFsmSwitch = { "eatoutsideevents", "spacoupontravel", "spacouponfree", "donatecancel" };
        static readonly int[] kFsmWould = { 84120, 84123, 84126, 84129 };
        const BindingFlags kFsmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsmBase;
        static bool sFsmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsmPick(params Sim[] not)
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
        static T FsmObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsmMade = new List<GameObject>();
        delegate void FsmVoidFn();
        static object FsmGet(object o, Type t, string f) { return t.GetField(f, kFsmAll).GetValue(o); }
        static void FsmSet(object o, Type t, string f, object v) { t.GetField(f, kFsmAll).SetValue(o, v); }
        static Delegate FsmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsmAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsmMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsmAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Counts an event of one Sim while the test runs.
        static Sims3.Gameplay.EventSystem.EventListener sFsmEar;
        static int sFsmHeard;
        static void FsmHear(Sims3.Gameplay.EventSystem.EventTypeId id, Sim who)
        {
            sFsmHeard = 0;
            sFsmEar = Sims3.Gameplay.EventSystem.EventTracker.AddListener(id, delegate (Sims3.Gameplay.EventSystem.Event e) { if (e.Actor == who) sFsmHeard++; return Sims3.Gameplay.EventSystem.ListenerAction.Keep; });
        }

        static void FsmDeaf()
        {
            if (sFsmEar != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(sFsmEar);
            sFsmEar = null; sFsmHeard = 0;
        }
        delegate bool FsmPartyFn(List<Sim> party);
        static RabbitHole sFsmHole;
        static Sim sFsmSim;
        static bool sFsmBug;
        static string sFsmWhat;

        static object FsmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsmUndo(); sFsmSet = true; FsmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsmSet; FsmUndo(); return r; }
            if (!sFsmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84131) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsmBase = (int[])c.Clone(); FsmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsmWould[part];
            int would = c[ws] - sFsmBase[ws], fixd = c[ws + 1] - sFsmBase[ws + 1], err = c[ws + 2] - sFsmBase[ws + 2];
            bool bug;
            string detail = FsmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsmSwitch[part];
            switch (sw)
            {
                case "eatoutsideevents":
                {
                    foreach (Bistro b in Sims3.Gameplay.Queries.GetObjects<Bistro>()) if (b.RabbitHoleProxy.LotCurrent != null && b.RabbitHoleProxy.LotCurrent.CountObjects<TableDining>() > 0) { sFsmHole = b; break; }
                    if (sFsmHole == null) throw new McpException("eatoutsideevents_force: no bistro with dining tables in this town");
                    sFsmSim = FsmPick();
                    FsmHear(EventTypeId.kAteAtRestaurantWithOthers, sFsmSim);
                    break;
                }
                case "spacoupontravel":
                {
                    foreach (DaySpa d in Sims3.Gameplay.Queries.GetObjects<DaySpa>()) { sFsmHole = d; break; }
                    if (sFsmHole == null) throw new McpException("spacoupontravel_force: no day spa in this town");
                    break;
                }
            }
        }

        static void FsmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsmSwitch[part];
            switch (sw)
            {
                case "eatoutsideevents":
                {
                    Type t = typeof(Bistro).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatOutside");
                    InteractionInstance meal = ((InteractionDefinition)t.GetField("EatOutsideSingleton", kFsmAll).GetValue(null)).CreateInstance(sFsmHole, sFsmSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<Sim> party = new List<Sim>();
                    party.Add(sFsmSim);  // alone, and with empty hands: nobody walks or pays
                    ((FsmPartyFn)FsmFn(typeof(FsmPartyFn), meal, t, "SitAndEatAtTables"))(party);
                    sFsmBug = sFsmHeard > 0;
                    sFsmWhat = "a meal alone counts as a meal with others " + sFsmBug;
                    break;
                }
                case "spacoupontravel":
                {
                    int index, level;
                    ((DaySpa)sFsmHole).GetExportData(((DaySpa)sFsmHole).GetRandomInteraction(), out index, out level);  // what a trip writes about the coupon
                    sFsmBug = index < 0;
                    sFsmWhat = "the treatment of the coupon is lost on a trip " + sFsmBug;
                    break;
                }
                case "spacouponfree":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "donatecancel":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FsmRead(int part, out bool bug)
        {
            bug = sFsmBug;
            return sFsmWhat;
        }

        static void FsmUndo()
        {
            FsmDeaf();
            if (sFsmSim != null && !sFsmSim.HasBeenDestroyed) sFsmSim.InteractionQueue.CancelAllInteractions();
            sFsmHole = null; sFsmSim = null; sFsmWhat = null; sFsmBug = false;
            sFsmSet = false; sFsmBase = null;
        }
    }
}
