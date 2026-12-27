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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repros for docs/11602 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceRabbitErrands()
        {
            Dispatcher.Register("combouselist_force", delegate (Args a) { return FreRun(a, 0); });
            Dispatcher.Register("sellscienceguard_force", delegate (Args a) { return FreRun(a, 1); });
            Dispatcher.Register("divingworknone_force", delegate (Args a) { return FreRun(a, 2); });
        }

        static readonly string[] kFreSwitch = { "combouselist", "sellscienceguard", "divingworknone" };
        static readonly int[] kFreWould = { 103060, 103063, 103066 };
        const BindingFlags kFreAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFreBase;
        static bool sFreSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FrePick(params Sim[] not)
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
        static T FreObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFreMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFreMade = new List<GameObject>();
        delegate void FreVoidFn();
        static object FreGet(object o, Type t, string f) { return t.GetField(f, kFreAll).GetValue(o); }
        static void FreSet(object o, Type t, string f, object v) { t.GetField(f, kFreAll).SetValue(o, v); }
        static Delegate FreFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFreAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FreMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFreAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFreSim;
        static bool sFreBug;
        static string sFreWhat;
        delegate bool FreBoolFn();

        static void FreIdle(Sim s) { s.InteractionQueue.CancelAllInteractions(); }

        static RabbitHole FreHole()
        {
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.RabbitHoles.ScienceLab>()) return h;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) return h;
            throw new McpException("no rabbit hole in town");
        }

        static int FreNotes()
        {
            int n = 0;
            foreach (List<Sims3.UI.Notification> l in ((Dictionary<Sims3.UI.NotificationManager.TNSCategory, List<Sims3.UI.Notification>>)typeof(Sims3.UI.NotificationManager).GetField("mNotifications", kFreAll).GetValue(Sims3.UI.NotificationManager.Instance)).Values) n += l.Count;
            return n;
        }

        static object FreRun(Args a, int part)
        {
            RequireLive();
            string sw = kFreSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FreUndo(); sFreSet = true; FreSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFreSet; FreUndo(); return r; }
            if (!sFreSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 103068) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFreBase = (int[])c.Clone(); FreTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFreBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFreWould[part];
            int would = c[ws] - sFreBase[ws], fixd = c[ws + 1] - sFreBase[ws + 1], err = c[ws + 2] - sFreBase[ws + 2];
            bool bug;
            string detail = FreRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FreSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFreSwitch[part];
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            switch (sw)
            {
                case "combouselist":
                {
                    FreIdle(sFreSim = FrePick());
                    break;
                }
                case "sellscienceguard":
                {
                    sFreSim = me;
                    break;
                }
                case "divingworknone":
                {
                    sFreSim = me;
                    break;
                }
            }
        }

        static void FreTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFreSwitch[part];
            Sim me = Sim.ActiveActor;
            switch (sw)
            {
                case "combouselist":
                {
                    ShowVenue venue = null;
                    foreach (Sims3.Gameplay.Objects.RabbitHoles.Stadium s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.RabbitHoles.Stadium>()) if (venue == null && s.ActorsUsingMe.Count == 0) venue = s;
                    foreach (Sims3.Gameplay.Objects.RabbitHoles.Theatre s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.RabbitHoles.Theatre>()) if (venue == null && s.ActorsUsingMe.Count == 0) venue = s;
                    RabbitHole house = null;
                    foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h != venue && h.RabbitHoleProxy == h && house == null) house = h;
                    if (venue == null || house == null) throw new McpException("the town has no free stadium or theatre and a second rabbit hole");
                    InteractionQueue q = sFreSim.InteractionQueue;
                    InteractionInstance show = ShowVenue.AttendShow.Singleton.CreateInstance(venue, sFreSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<InteractionInstance> l = (List<InteractionInstance>)FreGet(q, typeof(InteractionQueue), "mInteractionList");
                    object active = FreGet(q, typeof(InteractionQueue), "mIsHeadInteractionActive");
                    RabbitHole was = venue.RabbitHoleProxy;
                    try  // for this moment the venue is a part of another building, and the Sim is inside for the show
                    {
                        venue.RabbitHoleProxy = house;
                        house.ActorsUsingMe.Add(sFreSim);
                        l.Insert(0, show);
                        FreSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                        sFreSim.ClearExitReasons();
                        ((FreVoidFn)FreFn(typeof(FreVoidFn), venue, venue.GetType(), "EndPlayerConcert"))();
                        sFreBug = !sFreSim.HasExitReason(ExitReason.Finished);
                    }
                    finally
                    {
                        l.Remove(show);
                        FreSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", active);
                        house.ActorsUsingMe.Remove(sFreSim);
                        venue.RabbitHoleProxy = was;
                        sFreSim.ClearExitReasons();
                    }
                    if (venue.ActorsUsingMe.Contains(sFreSim)) throw new McpException("the Sim was left on the list of the part");
                    break;
                }
                case "sellscienceguard":
                {
                    RabbitHole lab = FreHole();
                    List<Sims3.Gameplay.Objects.Insect.Terrarium> jars = new List<Sims3.Gameplay.Objects.Insect.Terrarium>();
                    for (int i = 0; i < 3; i++) jars.Add(Sims3.Gameplay.Objects.Insect.Terrarium.Create(Sims3.Gameplay.Objects.Insect.InsectType.ButterflyMonarch));
                    foreach (Sims3.Gameplay.Objects.Insect.Terrarium t in jars) sFreMade.Add(t);
                    foreach (Sims3.Gameplay.Objects.Insect.Terrarium t in jars) if (!me.Inventory.TryToAdd(t)) throw new McpException("the jars did not fit");
                    if (!me.Inventory.TryToRemove(jars[1]) || jars[1].ItemComp == null || jars[1].ItemComp.InventoryParent != null) throw new McpException("the second jar did not leave the pocket");
                    Type sell = typeof(Sims3.Gameplay.Objects.RabbitHoles.ScienceLab).GetNestedType("SellInsect", kFreAll);
                    InteractionInstance i2 = FreMake(sell, lab, me);
                    FreSet(i2, sell, "TerrariumsToSell", jars);
                    int money = me.FamilyFunds;
                    bool broke = false;
                    try { ((FreBoolFn)FreFn(typeof(FreBoolFn), i2, sell, "InRabbitHole"))(); }
                    catch (NullReferenceException) { broke = true; }
                    int paid = me.FamilyFunds - money;
                    if (paid > 0) me.ModifyFunds(-paid);
                    bool left = me.Inventory.Contains(jars[0]) || me.Inventory.Contains(jars[2]);
                    sFreBug = broke && paid == 0 && !me.Inventory.Contains(jars[0]);
                    sFreWhat = "script error " + broke + ", paid " + paid + ", a jar is still in the pocket " + left;
                    break;
                }
                case "divingworknone":
                {
                    RabbitHole hole = FreHole();
                    RabbitHole.CheckForDivingWorkTuningClass none = new RabbitHole.CheckForDivingWorkTuningClass();
                    none.AvailableOpportunities = new Sims3.Gameplay.Opportunities.OpportunityNames[0];
                    InteractionInstance look = new RabbitHole.CheckForDivingWork.Definition(none).CreateInstance(hole, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    int before = FreNotes();
                    ((FreBoolFn)FreFn(typeof(FreBoolFn), look, typeof(RabbitHole.CheckForDivingWork), "InRabbitHole"))();
                    sFreBug = FreNotes() == before;
                    break;
                }
            }
        }

        static string FreRead(int part, out bool bug)
        {
            string sw = kFreSwitch[part];
            bug = sFreBug;
            if (sw == "combouselist") return "the concert in a combined building is over; the visitor was not sent home " + bug;
            if (sw == "sellscienceguard") return "three jars chosen, one is no longer in the pocket; " + sFreWhat + "; jars gone without money " + bug;
            return "no diving work; no word about it " + bug;
        }

        static void FreUndo()
        {
            foreach (GameObject g in sFreMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFreMade.Clear();
            sFreSim = null; sFreWhat = null; sFreBug = false;
            sFreSet = false; sFreBase = null;
        }
    }
}
