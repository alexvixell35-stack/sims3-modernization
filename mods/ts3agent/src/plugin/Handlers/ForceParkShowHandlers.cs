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
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/9402 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The performer is put in a park and taken back by op undo. Nothing of the
    // player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceParkShow()
        {
            Dispatcher.Register("parkshow_force", delegate (Args a) { return FsvRun(a, 0); });
        }

        static readonly string[] kFsvSwitch = { "parkshow" };
        static readonly int[] kFsvWould = { 81060 };
        const BindingFlags kFsvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsvBase;
        static bool sFsvSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsvPick(params Sim[] not)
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
        static T FsvObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsvMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsvMade = new List<GameObject>();
        delegate void FsvVoidFn();
        static object FsvGet(object o, Type t, string f) { return t.GetField(f, kFsvAll).GetValue(o); }
        static void FsvSet(object o, Type t, string f, object v) { t.GetField(f, kFsvAll).SetValue(o, v); }
        static Delegate FsvFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsvAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsvMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsvAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A lived-in lot of another household, for a call that has nothing to do with the player.
        static Lot FsvLot()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive && l.FireManager.NoFire && !l.HasVirtualResidentialSlots && l.GetSimsCount() == 0) return l;
            throw new McpException("no empty lot of another household");
        }

        delegate SimDescription FsvFindFn(Lot lot);
        delegate ServiceSituation FsvMakeFn(Lot lot, Sim worker, int cost, ObjectGuid asked);
        delegate void FsvAddFn(Sim worker, Lot lot, ServiceSituation job);
        static readonly List<Sim> sFsvSent = new List<Sim>();
        static readonly List<Service> sFsvFrom = new List<Service>();

        // Sends a worker of this service to the lot by EA's own steps, without waiting for the hour or the round.
        static Sim FsvSend(Service v, Lot lot, params Sim[] asked)
        {
            if (v == null) throw new McpException("this service does not exist in this world");
            Type t = v.GetType();
            SimDescription d = ((FsvFindFn)Delegate.CreateDelegate(typeof(FsvFindFn), v, t.GetMethod("FindSimForAssignment", kFsvAll)))(lot);  // bind-ok: EA's concrete methods
            if (d == null) throw new McpException("no worker for " + v.ServiceType);
            Sim s = v.CreateSim(lot, d);
            sFsvSent.Add(s);
            sFsvFrom.Add(v);
            ServiceSituation job = ((FsvMakeFn)Delegate.CreateDelegate(typeof(FsvMakeFn), v, t.GetMethod("InternalCreateSituation", kFsvAll)))(lot, s, 0, asked.Length > 0 ? asked[0].ObjectId : ObjectGuid.InvalidObjectGuid);  // bind-ok
            ((FsvAddFn)Delegate.CreateDelegate(typeof(FsvAddFn), v, typeof(Service).GetMethod("AddAssignment", kFsvAll)))(s, lot, job);  // bind-ok
            return s;
        }

        static Service FsvOf(ServiceType type)  // for the services that are internal to the game
        {
            foreach (Service s in Services.AllServices) if (s != null && s.ServiceType == type) return s;
            return null;
        }

        static void FsvBack()
        {
            for (int i = 0; i < sFsvSent.Count; i++)
            {
                Sim s = sFsvSent[i];
                if (s == null || s.HasBeenDestroyed) continue;
                sFsvFrom[i].RemoveAssignment(s);
                if (!s.HasBeenDestroyed) s.Destroy();
            }
            sFsvSent.Clear();
            sFsvFrom.Clear();
        }
        static Lot sFsvLot;
        static Sim sFsvMan;
        static PerformerSituation sFsvShow;
        static bool sFsvBug;
        static string sFsvWhat;

        static object FsvRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsvSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsvUndo(); sFsvSet = true; FsvSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsvSet; FsvUndo(); return r; }
            if (!sFsvSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 81062) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsvBase = (int[])c.Clone(); FsvTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsvBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsvWould[part];
            int would = c[ws] - sFsvBase[ws], fixd = c[ws + 1] - sFsvBase[ws + 1], err = c[ws + 2] - sFsvBase[ws + 2];
            bool bug;
            string detail = FsvRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsvSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsvSwitch[part];
            switch (sw)
            {
                case "parkshow":
                {
                    PerformerBase v = FsvOf(ServiceType.Magician) as PerformerBase;
                    if (v == null) throw new McpException("parkshow_force: no magician here (Showtime not installed)");
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l.IsParkVenueType) { sFsvLot = l; break; }
                    if (sFsvLot == null) throw new McpException("parkshow_force: no park");
                    sFsvMan = FsvSend(v, sFsvLot);
                    v.RemoveAssignment(sFsvMan);  // not hired: he is only in town
                    sFsvMan = v.CreateSim(sFsvLot, ((FsvFindFn)FsvFn(typeof(FsvFindFn), v, v.GetType(), "FindSimForAssignment"))(sFsvLot));
                    sFsvSent.Add(sFsvMan);
                    sFsvFrom.Add(v);
                    sFsvMan.SetPosition(sFsvLot.EntryPoint());
                    sFsvMan.SetHiddenFlags(HiddenFlags.Nothing);
                    break;
                }
            }
        }

        static void FsvTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsvSwitch[part];
            switch (sw)
            {
                case "parkshow":
                {
                    PerformerBase v = (PerformerBase)FsvOf(ServiceType.Magician);
                    if (sFsvMan.LotCurrent != sFsvLot) throw new McpException("parkshow_force: he is not in the park");
                    sFsvShow = new PerformerSituation(v, sFsvLot, sFsvMan, 0, v.JigName, v.TargetRoutingSlot);  // what "decide to start a show" does
                    sFsvShow.SetState(new ServiceSituation.RouteToLot<PerformerSituation, PerformerSituation.ShowSituation>(sFsvShow));  // the next step after the wait
                    sFsvBug = sFsvShow.Child is ServiceSituation.RouteToLot<PerformerSituation, PerformerSituation.ShowSituation>;
                    sFsvWhat = "a magician who stands in the park wants to give a show: he is sent for a car " + sFsvBug;
                    break;
                }
            }
        }

        static string FsvRead(int part, out bool bug)
        {
            bug = sFsvBug;
            return sFsvWhat;
        }

        static void FsvUndo()
        {
            if (sFsvShow != null) sFsvShow.Exit();
            FsvBack();
            sFsvLot = null; sFsvMan = null; sFsvShow = null; sFsvBug = false; sFsvWhat = null;
            sFsvSet = false; sFsvBase = null;
        }
    }
}
