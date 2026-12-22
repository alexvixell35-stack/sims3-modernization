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
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Opportunities;

namespace Ts3Agent
{
    // Forced repros for docs/8305 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The desk clerk is an NPC. refugechain needs a Sim the player can select: it marks
    // one step of the chain as done for the selected Sim and takes that back in undo.
    public static partial class Handlers
    {
        static void RegisterForceIslandRest()
        {
            Dispatcher.Register("refugechain_force", delegate (Args a) { return FirRun(a, 0); });
            Dispatcher.Register("resortnopool_force", delegate (Args a) { return FirRun(a, 1); });
        }

        static readonly string[] kFirSwitch = { "refugechain", "resortnopool" };
        static readonly int[] kFirWould = { 70150, 70153 };
        const BindingFlags kFirAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFirBase;
        static bool sFirSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FirPick(params Sim[] not)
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
        static T FirObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFirMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFirMade = new List<GameObject>();
        delegate void FirVoidFn();
        static object FirGet(object o, Type t, string f) { return t.GetField(f, kFirAll).GetValue(o); }
        static void FirSet(object o, Type t, string f, object v) { t.GetField(f, kFirAll).SetValue(o, v); }
        static Delegate FirFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFirAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FirMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFirAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFirSims = new Sim[1];
        static Sim sFirMe;
        static ResortManager sFirResort;
        static bool sFirBug;
        static string sFirWhat;
        delegate void FirLineFn(string text, uint count, Dictionary<string, List<uint>> lines);

        static object FirRun(Args a, int part)
        {
            RequireLive();
            string sw = kFirSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FirUndo(); sFirSet = true; FirSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFirSet; FirUndo(); return r; }
            if (!sFirSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 70155) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFirBase = (int[])c.Clone(); FirTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFirBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFirWould[part];
            int would = c[ws] - sFirBase[ws], fixd = c[ws + 1] - sFirBase[ws + 1], err = c[ws + 2] - sFirBase[ws + 2];
            bool bug;
            string detail = FirRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FirSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFirSwitch[part];
            switch (sw)
            {
                case "refugechain":
                {
                    sFirSims[0] = FirPick();
                    sFirMe = PlumbBob.SelectedActor;
                    if (sFirMe == null) throw new McpException("refugechain_force: no selected Sim");
                    if (sFirMe.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Special) != null || sFirMe.OpportunityManager.HasCompletedOpportunity(OpportunityNames.EP10_HiddenIsland_Op1)) throw new McpException("refugechain_force: the selected Sim has a special opportunity");
                    break;
                }
                case "resortnopool":
                {
                    foreach (Lot l in LotManager.AllLots) if (l.ResortManager != null) { sFirResort = l.ResortManager; break; }
                    if (sFirResort == null) throw new McpException("resortnopool_force: no resort (Island Paradise world needed)");
                    break;
                }
            }
        }

        static void FirTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFirSwitch[part];
            switch (sw)
            {
                case "refugechain":
                {
                    OpportunityHistory h = sFirMe.SimDescription.OpportunityHistory;
                    h.AddCompletedOpportunity(sFirMe, Repeatability.Never, OpportunityNames.EP10_HiddenIsland_Op1, true);  // step 1 done, step 2 dropped
                    ResortFrontDesk.AskAboutAdventure i = (ResortFrontDesk.AskAboutAdventure)ResortFrontDesk.AskAboutAdventure.Singleton.CreateInstance(sFirSims[0], sFirMe, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    Simulator.AddObject(new OneShotFunctionTask(delegate { i.OnPostAnimate(); }));  // the offer opens a dialog
                    break;
                }
                case "resortnopool":
                {
                    Type t = typeof(ResortManager);
                    object was = FirGet(sFirResort, t, "mAmenityScoreData");
                    ResortManager.AmenityScoreData now = (ResortManager.AmenityScoreData)was;
                    now.NumPoolLanes = 0; now.NumPoolObjects = 0f;
                    FirSet(sFirResort, t, "mAmenityScoreData", now);  // a resort without a pool
                    Dictionary<string, List<uint>> lines = new Dictionary<string, List<uint>>();
                    try { ((FirLineFn)FirFn(typeof(FirLineFn), sFirResort, t, "AddBulletPoint"))((string)FirGet(null, t, "kLandscapingString"), 1u, lines); }
                    finally { FirSet(sFirResort, t, "mAmenityScoreData", was); }
                    sFirBug = !lines.ContainsKey((string)FirGet(null, t, "kNoPoolString"));
                    sFirWhat = "a review of a resort without a pool can say so " + !sFirBug;
                    break;
                }
            }
        }

        static string FirRead(int part, out bool bug)
        {
            if (kFirSwitch[part] == "refugechain")
            {
                OpportunityNames last = sFirMe.SimDescription.OpportunityHistory.GetLastOpportunity(OpportunityCategory.Special);
                sFirBug = last != OpportunityNames.EP10_HiddenIsland_Op2;
                sFirWhat = "asked again after step one, offered " + last;
            }
            bug = sFirBug;
            return sFirWhat;
        }

        static void FirUndo()
        {
            if (sFirMe != null && !sFirMe.HasBeenDestroyed)
            {
                sFirMe.SimDescription.OpportunityHistory.RemoveCompletedOpportunity(OpportunityNames.EP10_HiddenIsland_Op1);
                if (sFirMe.OpportunityManager.HasOpportunity(OpportunityNames.EP10_HiddenIsland_Op2)) sFirMe.OpportunityManager.RemoveElement((ulong)OpportunityCategory.Special);
                sFirMe.OpportunityManager.ClearLastOpportunity(OpportunityCategory.Special);
            }
            foreach (GameObject g in sFirMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFirMade.Clear();
            sFirSims[0] = null; sFirMe = null; sFirResort = null; sFirWhat = null; sFirBug = false;
            sFirSet = false; sFirBase = null;
        }
    }
}
