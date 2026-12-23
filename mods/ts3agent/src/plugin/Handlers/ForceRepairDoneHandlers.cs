using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // repairdone_force (repro repairdone-force, docs/2500): EA's RepairmanSituation.Fixing.CheckIfEverythingRepaired leaves
    // Fixing only when Lot.FindBrokenObject() is null, and that counts objects the repairman may not fix (a pet-scratched
    // object: ScratchableRepairable.CanBeRepairedByHandyman is false), so he stays until TimeUp (4 h).
    //   {op: "setup"}   on the active household's home lot: no broken object may be there yet; breaks one object that carries
    //                   ScratchableRepairable (rug, desk, art, bar stool...) with EA's RepairableComponent.BreakObject, then
    //                   makes an NPC (not selectable, no service, no role) the repairman with EA's RepairmanSituation(Repairman,
    //                   lot, npc, 0) and puts it in EA's Fixing state. Remembers the counters.
    //   {op: "trigger"} EA's own (private) Fixing.CheckIfEverythingRepaired, the alarm Fixing.Init sets every CheckTime minutes.
    //   {op: "read"}    line "repairdone force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas since setup.
    //                   BROKEN = EA still sees the scratched object and keeps him in Fixing; FIXED = he moved to
    //                   HangAroundBeforeLeaving with the scratched object still broken.
    //   {op: "undo"}    ends the situation (EA's EndService) and repairs the object (EA's RepairableComponent.ObjectRepaired).
    public static partial class Handlers
    {
        static void RegisterForceRepairDone() { Dispatcher.Register("repairdone_force", ForceRepairDone); }

        static RepairmanSituation sRdfSit;
        static GameObject sRdfObj;
        static int[] sRdfBase;
        const int kRdfDone = 13180, kRdfNotHandy = 13181, kRdfErr = 13184, kRdfWould = 14010;
        const BindingFlags kRdfAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void RdfRepairedFn(Sims3.Gameplay.Interfaces.IActor actor);

        static int[] RdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRdfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        delegate void RdfVoidFn();
        static object ForceRepairDone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                RdfUndo();
                Household hh = Household.ActiveHousehold;
                Lot lot = hh != null ? hh.LotHome : null;
                if (lot == null) throw new McpException("repairdone_force: the active household has no home lot");
                GameObject broken = lot.FindBrokenObject();
                if (broken != null) throw new McpException("repairdone_force: the home lot already has a broken object (" + broken.GetType().Name + "); the on arm needs only the scratched one");
                GameObject pick = null;
                foreach (GameObject o in lot.GetObjects<GameObject>())
                {
                    if (o == null || o is Sim || !o.InWorld || !o.IsRepairable || o.IsInPublicResidentialRoom || o.IsInHiddenResidentialRoom) continue;
                    RepairableComponent rc = o.Repairable;
                    if (rc is ScratchableRepairable && !rc.Broken && !rc.CanBeRepairedByHandyman()) { pick = o; break; }
                }
                if (pick == null) throw new McpException("repairdone_force: no object with ScratchableRepairable (rug, desk, art, bar stool) on the home lot " + lot.Name);
                Sim worker = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Autonomy == null || s.SimDescription == null
                        || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                    if (s.Household != null && s.Household == hh) continue;
                    worker = s; break;
                }
                if (worker == null) throw new McpException("repairdone_force: no free NPC Sim (not selectable, no service, no role) in the world");
                pick.Repairable.BreakObject(null, false);
                sRdfObj = pick;
                if (lot.FindBrokenObject() == null) { RdfUndo(); throw new McpException("repairdone_force: EA's FindBrokenObject does not see the broken " + pick.GetType().Name); }
                sRdfBase = (int[])RdfCounters().Clone();
                sRdfSit = new RepairmanSituation(Repairman.Instance, lot, worker, 0);
                sRdfSit.SetState(new RepairmanSituation.Fixing(sRdfSit));
                Dictionary<string, object> r = Util.Obj();
                r["object"] = pick.GetType().Name; r["worker"] = worker.FullName; r["lot"] = lot.Name;
                r["state"] = sRdfSit.Child != null ? sRdfSit.Child.GetType().Name : "none";
                return r;
            }
            if (op == "undo") { bool had = sRdfSit != null || sRdfObj != null; RdfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sRdfSit == null || sRdfBase == null) throw new McpException("repairdone_force: run op setup first");
            if (op == "trigger")
            {
                RepairmanSituation.Fixing f = sRdfSit.Child as RepairmanSituation.Fixing;
                if (f == null) throw new McpException("repairdone_force: the situation left Fixing before the trigger (" + (sRdfSit.Child != null ? sRdfSit.Child.GetType().Name : "none") + ")");
                MethodInfo m = typeof(RepairmanSituation.Fixing).GetMethod("CheckIfEverythingRepaired", kRdfAny);
                if (m == null) throw new McpException("repairdone_force: Fixing.CheckIfEverythingRepaired not found");
                ((RdfVoidFn)Delegate.CreateDelegate(typeof(RdfVoidFn), f, m))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                Dictionary<string, object> t = Util.Obj();
                t["state"] = sRdfSit.Child != null ? sRdfSit.Child.GetType().Name : "none";
                return t;
            }
            if (op != "read") throw new McpException("repairdone_force: op setup|trigger|read|undo");
            int[] c = RdfCounters();
            int would = c[kRdfWould] - sRdfBase[kRdfWould], done = c[kRdfDone] - sRdfBase[kRdfDone], nothandy = c[kRdfNotHandy] - sRdfBase[kRdfNotHandy], err = c[kRdfErr] - sRdfBase[kRdfErr];
            string state = sRdfSit.Child != null ? sRdfSit.Child.GetType().Name : "none";
            bool stillBroken = sRdfObj != null && sRdfObj.Repairable != null && sRdfObj.Repairable.Broken;
            bool? on = ModOn("repairdone");
            string verdict = err > 0 || !stillBroken ? "NOBUG"
                : state == "Fixing" && would > 0 && done == 0 ? "BROKEN"
                : state == "HangAroundBeforeLeaving" && done > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "repairdone force (switch " + (on == true ? "on" : "off") + "): scratched " + (sRdfObj != null ? sRdfObj.GetType().Name : "?")
                + " still broken " + stillBroken + ", repairman state " + state + "; nothing he can fix but EA kept him " + would + ", ended early "
                + done + " (not handyman " + nothandy + "), errors " + err + "; verdict: " + verdict;
            res["would_14010"] = would; res["fixed_13180"] = done; res["nothandy_13181"] = nothandy; res["errors_13184"] = err;
            return res;
        }

        static void RdfUndo()
        {
            try { if (sRdfSit != null && !sRdfSit.SituationExited) sRdfSit.EndService(); }
            finally
            {
                sRdfSit = null;
                if (sRdfObj != null && sRdfObj.Repairable != null && sRdfObj.Repairable.Broken)
                {
                    MethodInfo m = typeof(RepairableComponent).GetMethod("ObjectRepaired", kRdfAny);
                    if (m != null) ((RdfRepairedFn)Delegate.CreateDelegate(typeof(RdfRepairedFn), sRdfObj.Repairable, m))(null);  // bind-ok: a plain method with a body; #1899 hooks it, Invoke would refuse the target
                }
                sRdfObj = null;
            }
        }
    }
}
