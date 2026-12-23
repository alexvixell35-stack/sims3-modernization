using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Scenarios;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // scenariohelpcap_force (repro scenariohelpcap-force, docs/2501): EA's Flooding move-in worker has no "Max Time to Help"
    // alarm (Rodents, InsectSwarms, FireDamage have one, kTimeToHelp, shipped 2 to 2.5 h); he leaves Fixing only when Lot.FindBrokenObject()
    // is null, so one broken object he may not fix keeps him on the lot for good.
    //   {op: "setup"}   on the active household's home lot (no broken object yet): breaks one ScratchableRepairable object
    //                   (CanBeRepairedByHandyman false) with EA's BreakObject; makes an NPC the Flooding worker with EA's
    //                   FloodingSituation(Repairman, lot, npc, new Flooding(lot)); stands in for EA's DelayedScenarioStartCallback
    //                   (removes the one start alarm the constructor added, decrements autonomy-disabled as the callback does)
    //                   and puts it in EA's Fixing state (InitFixing arms EA's CheckIfEverythingRepaired alarm); then marks the
    //                   fix's own poll clock (Ts3Fixes.Fixes.sShcSince) as if he entered Fixing Repairman.MaxFixingTime + 0.5 h ago.
    //   {op: "trigger"} one pass of the fix's poll (Ts3Fixes.Fixes.ShcPass, the NeverPersisted CheckTime alarm's body), then EA's
    //                   own private FloodingSituation.CheckIfEverythingRepaired (so EA's exit had its chance too).
    //   {op: "read"}    line "scenariohelpcap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas since setup.
    //                   BROKEN = past the cap, object still broken, still in Fixing; FIXED = HangAroundBeforeLeaving.
    //   {op: "undo"}    EA's EndService on the situation, repairs the object.
    public static partial class Handlers
    {
        static void RegisterForceScenarioHelpCap() { Dispatcher.Register("scenariohelpcap_force", ForceScenarioHelpCap); }

        static ScenarioSituation sShfSit;
        static GameObject sShfObj;
        static int[] sShfBase;
        const int kShfFlood = 13190, kShfErr = 13194, kShfWould = 14020;
        const BindingFlags kShfAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void ShfRepairedFn(Sims3.Gameplay.Interfaces.IActor actor);

        static int[] ShfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kShfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Type ShfFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return t;
            }
            throw new McpException("scenariohelpcap_force: Ts3Fixes.Fixes not loaded");
        }

        static List<AlarmHandle> ShfAlarms(IAlarmOwner o)
        {
            FieldInfo f = typeof(AlarmManager).GetField("mGameObjectIndex", kShfAny);
            if (f == null) throw new McpException("scenariohelpcap_force: AlarmManager.mGameObjectIndex not found");
            Dictionary<IAlarmOwner, List<AlarmHandle>> idx = f.GetValue(AlarmManager.Global) as Dictionary<IAlarmOwner, List<AlarmHandle>>;
            List<AlarmHandle> l;
            return idx != null && idx.TryGetValue(o, out l) ? new List<AlarmHandle>(l) : new List<AlarmHandle>();
        }

        static object ForceScenarioHelpCap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                ShfUndo();
                Household hh = Household.ActiveHousehold;
                Lot lot = hh != null ? hh.LotHome : null;
                if (lot == null) throw new McpException("scenariohelpcap_force: the active household has no home lot");
                GameObject broken = lot.FindBrokenObject();
                if (broken != null) throw new McpException("scenariohelpcap_force: the home lot already has a broken object (" + broken.GetType().Name + ")");
                GameObject pick = null;
                foreach (GameObject o in lot.GetObjects<GameObject>())
                {
                    if (o == null || o is Sim || !o.InWorld || !o.IsRepairable || o.IsInPublicResidentialRoom || o.IsInHiddenResidentialRoom) continue;
                    RepairableComponent rc = o.Repairable;
                    if (rc is ScratchableRepairable && !rc.Broken && !rc.CanBeRepairedByHandyman()) { pick = o; break; }
                }
                if (pick == null) throw new McpException("scenariohelpcap_force: no object with ScratchableRepairable (rug, desk, art, bar stool) on the home lot " + lot.Name);
                Sim worker = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Autonomy == null || s.SimDescription == null
                        || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                    if (s.Household != null && s.Household == hh) continue;
                    worker = s; break;
                }
                if (worker == null) throw new McpException("scenariohelpcap_force: no free NPC Sim (not selectable, no service, no role) in the world");
                pick.Repairable.BreakObject(null, false);
                sShfObj = pick;
                if (lot.FindBrokenObject() == null) { ShfUndo(); throw new McpException("scenariohelpcap_force: EA's FindBrokenObject does not see the broken " + pick.GetType().Name); }
                List<AlarmHandle> before = ShfAlarms(worker);
                sShfSit = new FloodingSituation(Repairman.Instance, lot, worker, new Flooding(lot));
                int removed = 0;
                foreach (AlarmHandle h in ShfAlarms(worker))
                    if (!before.Contains(h)) { AlarmManager.Global.RemoveAlarm(h); removed++; }  // EA's "Delay Scenario NPC" start alarm
                worker.Autonomy.DecrementAutonomyDisabled();  // what DelayedScenarioStartCallback does first
                sShfSit.SetState(new ScenarioSituation.Fixing(sShfSit));
                FieldInfo since = ShfFixes().GetField("sShcSince", kShfAny);
                IDictionary d = since != null ? since.GetValue(null) as IDictionary : null;
                if (d == null) throw new McpException("scenariohelpcap_force: Ts3Fixes.Fixes.sShcSince not found");
                d[sShfSit] = SimClock.ElapsedTime(TimeUnit.Hours) - (Repairman.MaxFixingTime + 0.5f);
                sShfBase = (int[])ShfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["object"] = pick.GetType().Name; r["worker"] = worker.FullName; r["lot"] = lot.Name; r["start_alarms_removed"] = removed;
                r["state"] = sShfSit.Child != null ? sShfSit.Child.GetType().Name : "none";
                return r;
            }
            if (op == "undo") { bool had = sShfSit != null || sShfObj != null; ShfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sShfSit == null || sShfBase == null) throw new McpException("scenariohelpcap_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo pass = ShfFixes().GetMethod("ShcPass", kShfAny);
                if (pass == null) throw new McpException("scenariohelpcap_force: Ts3Fixes.Fixes.ShcPass not found");
                pass.Invoke(null, null);
                if (sShfSit.Child is ScenarioSituation.Fixing)
                {
                    MethodInfo ea = typeof(FloodingSituation).GetMethod("CheckIfEverythingRepaired", kShfAny);
                    if (ea == null) throw new McpException("scenariohelpcap_force: FloodingSituation.CheckIfEverythingRepaired not found");
                    ea.Invoke(sShfSit, null);
                }
                Dictionary<string, object> t = Util.Obj();
                t["state"] = sShfSit.Child != null ? sShfSit.Child.GetType().Name : "none";
                return t;
            }
            if (op != "read") throw new McpException("scenariohelpcap_force: op setup|trigger|read|undo");
            int[] c = ShfCounters();
            int would = c[kShfWould] - sShfBase[kShfWould], fixedN = c[kShfFlood] - sShfBase[kShfFlood], err = c[kShfErr] - sShfBase[kShfErr];
            string state = sShfSit.Child != null ? sShfSit.Child.GetType().Name : "none";
            bool stillBroken = sShfObj != null && sShfObj.Repairable != null && sShfObj.Repairable.Broken;
            bool? on = ModOn("scenariohelpcap");
            string verdict = err > 0 || !stillBroken ? "NOBUG"
                : state == "Fixing" && would > 0 && fixedN == 0 ? "BROKEN"
                : state == "HangAroundBeforeLeaving" && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "scenariohelpcap force (switch " + (on == true ? "on" : "off") + "): Flooding worker " + (Repairman.MaxFixingTime + 0.5f)
                + " h in Fixing, scratched " + (sShfObj != null ? sShfObj.GetType().Name : "?") + " still broken " + stillBroken + ", state " + state
                + "; past the cap but kept " + would + ", capped " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_14020"] = would; res["fixed_13190"] = fixedN; res["errors_13194"] = err;
            return res;
        }

        static void ShfUndo()
        {
            try { if (sShfSit != null && !sShfSit.SituationExited) sShfSit.EndService(); }
            finally
            {
                sShfSit = null;
                if (sShfObj != null && sShfObj.Repairable != null && sShfObj.Repairable.Broken)
                {
                    MethodInfo m = typeof(RepairableComponent).GetMethod("ObjectRepaired", kShfAny);
                    if (m != null) ((ShfRepairedFn)Delegate.CreateDelegate(typeof(ShfRepairedFn), sShfObj.Repairable, m))(null);  // bind-ok: a plain method with a body; #1899 hooks it, Invoke would refuse the target
                }
                sShfObj = null;
            }
        }
    }
}
