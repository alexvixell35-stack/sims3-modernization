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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Decorations;

namespace Ts3Agent
{
    // Forced repros for docs/9705 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs; things they find are destroyed again.
    public static partial class Handlers
    {
        static void RegisterForceLateFinds()
        {
            Dispatcher.Register("diveluck_force", delegate (Args a) { return FlfRun(a, 0); });
            Dispatcher.Register("agentearned_force", delegate (Args a) { return FlfRun(a, 1); });
            Dispatcher.Register("advicewhy_force", delegate (Args a) { return FlfRun(a, 2); });
        }

        static readonly string[] kFlfSwitch = { "diveluck", "agentearned", "advicewhy" };
        static readonly int[] kFlfWould = { 84140, 84143, 84146 };
        const BindingFlags kFlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFlfBase;
        static bool sFlfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FlfPick(params Sim[] not)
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
        static T FlfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFlfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFlfMade = new List<GameObject>();
        delegate void FlfVoidFn();
        static object FlfGet(object o, Type t, string f) { return t.GetField(f, kFlfAll).GetValue(o); }
        static void FlfSet(object o, Type t, string f, object v) { t.GetField(f, kFlfAll).SetValue(o, v); }
        static Delegate FlfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFlfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FlfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFlfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // Idle adult NPCs without a job who take an ordinary career for the test; undo ends the jobs.
        static readonly List<Sim> sFlfTook = new List<Sim>();
        static Sim FlfTake(Sims3.Gameplay.Careers.OccupationNames career, bool inHousehold)
        {
            Sims3.Gameplay.Careers.Career k = Sims3.Gameplay.Careers.CareerManager.GetStaticCareer(career);
            if (k == null || k.Locations.Count == 0) throw new McpException("this town has no workplace for " + career);
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.Occupation != null || s.CareerManager == null || s.CareerManager.School != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Household == null || s.Household.IsActive || inHousehold && s.LotHome == null || sFlfTook.Contains(s)) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(k.Locations[0], false, false)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
                sFlfTook.Add(s);
                return s;
            }
            throw new McpException("no idle NPC without a job on a lot");
        }

        static void FlfLeave()
        {
            foreach (Sim s in sFlfTook) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); if (s.Occupation != null) s.Occupation.LeaveJob(false, Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug); }
            sFlfTook.Clear();
        }
        delegate void FlfLoopFn(StateMachineClient smc, InteractionInstance.LoopData d);
        static Dumpster sFlfBin;
        static Sim sFlfSim;
        static readonly List<GameObject> sFlfHad = new List<GameObject>();
        static EventListener sFlfEar;
        static float sFlfMost;
        static bool sFlfBug;
        static string sFlfWhat;

        static object FlfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFlfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FlfUndo(); sFlfSet = true; FlfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFlfSet; FlfUndo(); return r; }
            if (!sFlfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 84148) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFlfBase = (int[])c.Clone(); FlfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFlfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFlfWould[part];
            int would = c[ws] - sFlfBase[ws], fixd = c[ws + 1] - sFlfBase[ws + 1], err = c[ws + 2] - sFlfBase[ws + 2];
            bool bug;
            string detail = FlfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FlfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFlfSwitch[part];
            switch (sw)
            {
                case "diveluck":
                {
                    sFlfBin = FlfObj<Dumpster>("Dumpster");
                    sFlfSim = FlfPick();
                    if (sFlfSim.Household.SharedFamilyInventory == null) throw new McpException("diveluck_force: the household has no family inventory");
                    foreach (GameObject o in sFlfSim.Household.SharedFamilyInventory.Inventory.FindAll<GameObject>(false)) sFlfHad.Add(o);
                    break;
                }
                case "agentearned":
                {
                    Sim s = FlfTake(OccupationNames.SportsAgent, false);
                    FlfSet(s.Occupation, typeof(Career), "mTotalCashEarned", 50000);  // earned on earlier days
                    FlfSet(s.Occupation, typeof(Career), "mTimeStartedWork", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, 1f));
                    sFlfMost = 0f;
                    sFlfEar = EventTracker.AddListener(EventTypeId.kEarnedMoneyAsSportsAgent, delegate (Event e) { IncrementalEvent i = e as IncrementalEvent; if (i != null && e.Actor == s) sFlfMost = i.Increment; return ListenerAction.Keep; });
                    break;
                }
            }
        }

        static void FlfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFlfSwitch[part];
            switch (sw)
            {
                case "diveluck":
                {
                    Type t = typeof(Dumpster).GetNestedType("DumpsterDive", kFlfAll);
                    InteractionInstance dive = FlfMake(t, sFlfBin, sFlfSim);
                    FlfSet(dive, t, "mChanceForMediumOrBetter", 100f);  // as a Sim with the best traits and skills
                    FlfSet(dive, t, "mChanceForHighQuality", 100f);
                    FlfSet(dive, t, "mNextTryToGetItem", 0f);
                    int[] k = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int would = k[84140];
                    ((FlfLoopFn)FlfFn(typeof(FlfLoopFn), dive, t, "DiveLoop"))(null, new InteractionInstance.LoopData());  // one find
                    sFlfBug = k[84140] > would;  // the quality of a thing cannot be read back
                    sFlfWhat = "the bonus of traits and skills is not used " + sFlfBug;
                    break;
                }
                case "agentearned":
                {
                    sFlfTook[0].Occupation.FinishWorking();  // the end of a day of one hour
                    sFlfBug = sFlfMost >= 50000f;
                    sFlfWhat = "one day counts as the pay of the whole career " + sFlfBug;
                    break;
                }
                case "advicewhy":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FlfRead(int part, out bool bug)
        {
            bug = sFlfBug;
            return sFlfWhat;
        }

        static void FlfUndo()
        {
            if (sFlfEar != null) EventTracker.RemoveListener(sFlfEar);
            FlfLeave();
            if (sFlfSim != null && !sFlfSim.HasBeenDestroyed && sFlfSim.Household.SharedFamilyInventory != null)
                foreach (GameObject o in new List<GameObject>(sFlfSim.Household.SharedFamilyInventory.Inventory.FindAll<GameObject>(false))) if (!sFlfHad.Contains(o)) o.Destroy();
            sFlfHad.Clear();
            foreach (GameObject o in sFlfMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFlfMade.Clear();
            sFlfBin = null; sFlfSim = null; sFlfEar = null; sFlfMost = 0f; sFlfWhat = null; sFlfBug = false;
            sFlfSet = false; sFlfBase = null;
        }
    }
}
