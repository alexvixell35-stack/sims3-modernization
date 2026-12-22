using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // lifeguardrelist_force (repro lifeguardrelist-force, docs/2257): EA's Lifeguard.BeachSurvey keeps every Sim it pushed a
    // PanicAttack / FakeInjury on in mSimsPushed unless the event failed, so the candidate list runs dry during a shift.
    //   {op: "setup"}   builds a detached BeachSurvey with EA's own persistence constructor (no alarm, no tasks, nothing
    //                   registered with any career) whose JobCreationSpec names an existing occupation (the job's Actor) and a
    //                   lot where at least one Sim passes EA's IsValidSim. Nothing is pushed on any Sim.
    //   {op: "trigger"} 1) one valid Sim's id in mSimsPushed, a PanicAttack instance made with EA's Singleton for that Sim
    //                   (mSurveyJob = the job, never queued), and EA's PanicAttack.Cleanup called on it, the way the queue
    //                   cleans up an event that ended; 2) every valid Sim's id in mSimsPushed and EA's
    //                   GetLifeguardEventCandidates called. Counters taken right before and after these synchronous calls.
    //   {op: "read"}    line "lifeguardrelist force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = the id stayed listed and EA found nobody (would counters up); FIXED = the id left the list and
    //                   the search found Sims again (dropped and pruned counters up).
    //   {op: "undo"}    forgets the detached job.
    public static partial class Handlers
    {
        static void RegisterForceLifeguardRelist() { Dispatcher.Register("lifeguardrelist_force", ForceLifeguardRelist); }

        const int kLgfDropped = 29160, kLgfPruned = 29161, kLgfWouldDrop = 29162, kLgfWouldPrune = 29163, kLgfErr = 29164;
        const BindingFlags kLgfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate List<Sim> LgfCandFn();
        static object sLgfJob;
        static List<Sim> sLgfValid;
        static int[] sLgfBase, sLgfAfter;
        static bool sLgfListed;
        static int sLgfFound = -1;
        static string sLgfDesc;

        static int[] LgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLgfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Type LgfType() { return typeof(Lifeguard).GetNestedType("BeachSurvey", BindingFlags.Public | BindingFlags.NonPublic); }

        static object ForceLifeguardRelist(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type t = LgfType();
            if (t == null) throw new McpException("lifeguardrelist_force: Lifeguard.BeachSurvey not found (no Island Paradise?)");
            FieldInfo pushedF = t.GetField("mSimsPushed", kLgfAll), helpF = t.GetField("mSimsToHelp", kLgfAll);
            FieldInfo specF = typeof(Job).GetField("Specification", kLgfAll);
            MethodInfo validM = t.GetMethod("IsValidSim", kLgfAll), candM = t.GetMethod("GetLifeguardEventCandidates", kLgfAll);
            if (pushedF == null || helpF == null || specF == null || validM == null || candM == null) throw new McpException("lifeguardrelist_force: EA members not found");
            if (op == "setup")
            {
                sLgfJob = null; sLgfValid = null; sLgfAfter = null; sLgfFound = -1;
                Occupation occ = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.Occupation != null
                        && s.SimDescription.Occupation.OwnerDescription == s.SimDescription) { occ = s.SimDescription.Occupation; break; }
                if (occ == null) throw new McpException("lifeguardrelist_force: no instantiated Sim with an occupation (needed as the job's owner)");
                ConstructorInfo ctor = t.GetConstructor(kLgfAll, null, Type.EmptyTypes, null);
                if (ctor == null) throw new McpException("lifeguardrelist_force: BeachSurvey() not found");
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot) continue;
                    object job = ctor.Invoke(null);
                    JobCreationSpec spec = new JobCreationSpec(occ, default(JobId));
                    spec.mLot = lot;
                    specF.SetValue(job, spec);
                    List<Sim> valid = new List<Sim>();
                    foreach (Sim s in lot.GetSims()) if ((bool)validM.Invoke(job, new object[] { s })) valid.Add(s);
                    if (valid.Count == 0) continue;
                    sLgfJob = job; sLgfValid = valid;
                    sLgfDesc = lot.Name + " (" + valid.Count + " valid Sims), owner " + occ.OwnerDescription.FullName;
                    break;
                }
                if (sLgfJob == null) throw new McpException("lifeguardrelist_force: no lot with a Sim that passes BeachSurvey.IsValidSim (an adult or teen NPC human)");
                Dictionary<string, object> r = Util.Obj();
                r["job"] = sLgfDesc;
                return r;
            }
            if (op == "undo") { sLgfJob = null; sLgfValid = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sLgfJob == null) throw new McpException("lifeguardrelist_force: run op setup first");
            if (op == "trigger")
            {
                Sim v = sLgfValid[0];
                if (v == null || v.HasBeenDestroyed) throw new McpException("lifeguardrelist_force: the picked Sim is gone, run setup again");
                ulong id = v.SimDescription.SimDescriptionId;
                List<ulong> pushed = new List<ulong>(); pushed.Add(id);
                pushedF.SetValue(sLgfJob, pushed);
                helpF.SetValue(sLgfJob, null);
                Lifeguard.PanicAttack pa = Lifeguard.PanicAttack.Singleton.CreateInstance(v, v, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false) as Lifeguard.PanicAttack;
                if (pa == null) throw new McpException("lifeguardrelist_force: PanicAttack instance not made");
                pa.mSurveyJob = (Lifeguard.BeachSurvey)sLgfJob;
                sLgfBase = (int[])LgfCounters().Clone();
                pa.Cleanup();
                sLgfListed = pushed.Contains(id);
                List<ulong> all = new List<ulong>();
                foreach (Sim s in sLgfValid) if (s != null && !s.HasBeenDestroyed) all.Add(s.SimDescription.SimDescriptionId);
                pushedF.SetValue(sLgfJob, all);
                List<Sim> found = ((LgfCandFn)Delegate.CreateDelegate(typeof(LgfCandFn), sLgfJob, candM))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sLgfFound = found != null ? found.Count : 0;
                sLgfAfter = (int[])LgfCounters().Clone();
                pushedF.SetValue(sLgfJob, null);
                Dictionary<string, object> tr = Util.Obj();
                tr["still_listed"] = sLgfListed; tr["candidates"] = sLgfFound;
                return tr;
            }
            if (op != "read") throw new McpException("lifeguardrelist_force: op setup|trigger|read|undo");
            if (sLgfAfter == null) throw new McpException("lifeguardrelist_force: run op trigger before read");
            int[] c = sLgfAfter, b = sLgfBase;
            int wd = c[kLgfWouldDrop] - b[kLgfWouldDrop], wp = c[kLgfWouldPrune] - b[kLgfWouldPrune], dr = c[kLgfDropped] - b[kLgfDropped],
                pr = c[kLgfPruned] - b[kLgfPruned], err = c[kLgfErr] - b[kLgfErr];
            bool? on = ModOn("lifeguardrelist");
            string verdict = err > 0 ? "NOBUG"
                : wd > 0 && wp > 0 && dr + pr == 0 && sLgfListed && sLgfFound == 0 ? "BROKEN"
                : dr > 0 && pr > 0 && wd + wp == 0 && !sLgfListed && sLgfFound > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "lifeguardrelist force (switch " + (on == true ? "on" : "off") + "): " + sLgfDesc + "; after PanicAttack.Cleanup still listed "
                + sLgfListed + ", candidates with every valid Sim listed " + sLgfFound + "; would drop " + wd + ", would prune " + wp
                + ", dropped " + dr + ", pruned " + pr + ", errors " + err + "; verdict: " + verdict;
            res["would_drop_29162"] = wd; res["would_prune_29163"] = wp; res["dropped_29160"] = dr; res["pruned_29161"] = pr; res["errors_29164"] = err;
            return res;
        }
    }
}
