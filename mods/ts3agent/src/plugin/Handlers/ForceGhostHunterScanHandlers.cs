using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // ghosthunterscan_force (repro ghosthunterscan-force, docs/2069): GhostHunterJob.SetupTasks of a GhostlyPresence job raises
    // ScanForGhosts.NumberOfInstances and adds Scan for Ghosts to the terrain, then returns base.SetupTasks(); when that makes no
    // task it returns false and nothing lowers the count again.
    //   {op: "setup"}   picks an NPC Sim (not in the active household) with a career and a residential lot with no household.
    //   {op: "trigger"} a GhostHunterJob made without its constructor, its Specification = (the Sim's career, GhostlyPresence,
    //                   that lot); EA's SetupTasks on it. The career has no GhostlyPresence task data (not a Ghost Hunter), so
    //                   Job.SetupTasks makes no task and returns false: the failed-setup case. Counters are taken right around
    //                   this synchronous call. Afterwards the job's alarms and created objects go, the Sim's BeAGhostHunter
    //                   motive goes if setup added it, and the count and terrain interaction are put back as they were.
    //   {op: "read"}    line "ghosthunterscan force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = false returned and the count stayed raised (would up); FIXED = false returned and the count
    //                   is back (fixed up).
    public static partial class Handlers
    {
        static void RegisterForceGhostHunterScan() { Dispatcher.Register("ghosthunterscan_force", ForceGhostHunterScan); }

        static Sim sGhfSim;
        static Lot sGhfLot;
        static int[] sGhfBase, sGhfAfter;
        static int sGhfBefore, sGhfAfterCount;
        static bool sGhfRet, sGhfDone;
        const int kGhfWould = 24520, kGhfNpc = 24521, kGhfHh = 24522, kGhfErr = 24523;
        const BindingFlags kGhfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] GhfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGhfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceGhostHunterScan(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type scan = typeof(GhostHunter).GetNestedType("ScanForGhosts", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo count = scan == null ? null : scan.GetField("NumberOfInstances", kGhfAll);
            FieldInfo single = scan == null ? null : scan.GetField("Singleton", kGhfAll);
            if (count == null || single == null) throw new McpException("ghosthunterscan_force: GhostHunter.ScanForGhosts.NumberOfInstances / Singleton not found");
            if (op == "setup")
            {
                sGhfSim = null; sGhfLot = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || s.Occupation == null || s.Motives == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.Occupation is GhostHunter || s.Occupation.OwnerDescription != s.SimDescription) continue;
                    sGhfSim = s; break;
                }
                foreach (object o in LotManager.AllLots)
                {
                    Lot l = o as Lot;
                    if (l == null || l.IsWorldLot || l.Household != null || !l.IsResidentialLot || l == LotManager.ActiveLot) continue;
                    sGhfLot = l; break;
                }
                if (sGhfSim == null) throw new McpException("ghosthunterscan_force: no NPC Sim in the world with a career (not Ghost Hunter)");
                if (sGhfLot == null) throw new McpException("ghosthunterscan_force: no residential lot without a household");
                sGhfBase = null; sGhfAfter = null; sGhfDone = false;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sGhfSim.FullName; r["career"] = sGhfSim.Occupation.GetType().Name; r["lot"] = sGhfLot.Name + " " + sGhfLot.LotId;
                return r;
            }
            if (sGhfSim == null || sGhfLot == null) throw new McpException("ghosthunterscan_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo spec = typeof(Job).GetField("Specification", kGhfAll);
                if (spec == null) throw new McpException("ghosthunterscan_force: Job.Specification not found");
                JobCreationSpec js = new JobCreationSpec(sGhfSim.Occupation, JobId.GhostlyPresence);
                js.mLot = sGhfLot;
                GhostHunter.GhostHunterJob job = (GhostHunter.GhostHunterJob)FormatterServices.GetUninitializedObject(typeof(GhostHunter.GhostHunterJob));
                spec.SetValue(job, js);
                bool hadMotive = sGhfSim.Motives.HasMotive(CommodityKind.BeAGhostHunter);
                InteractionDefinition def = (InteractionDefinition)single.GetValue(null);
                sGhfBefore = (int)count.GetValue(null);
                sGhfBase = (int[])GhfCounters().Clone();
                try { sGhfRet = job.SetupTasks(); }
                finally
                {
                    sGhfAfter = (int[])GhfCounters().Clone();
                    sGhfAfterCount = (int)count.GetValue(null);
                    // undo the job's traces: alarms, created objects (fog emitters), the motive, the count and the terrain entry
                    try { AlarmManager.Global.OnDispose(job); } catch (Exception) { }
                    try { MethodInfo nuke = typeof(Job).GetMethod("NukeAllCreatedObjects", kGhfAll); if (nuke != null) nuke.Invoke(job, null); } catch (Exception) { }
                    try { if (!hadMotive) sGhfSim.Motives.RemoveMotive(CommodityKind.BeAGhostHunter); } catch (Exception) { }
                    count.SetValue(null, sGhfBefore);
                    if (sGhfBefore == 0) Terrain.Singleton.RemoveInteractionByType(def);
                    sGhfDone = true;
                }
                Dictionary<string, object> t = Util.Obj();
                t["returned"] = sGhfRet; t["count_before"] = sGhfBefore; t["count_after"] = sGhfAfterCount;
                return t;
            }
            if (op != "read") throw new McpException("ghosthunterscan_force: op setup|trigger|read");
            if (!sGhfDone || sGhfAfter == null) throw new McpException("ghosthunterscan_force: run op trigger before read");
            int would = sGhfAfter[kGhfWould] - sGhfBase[kGhfWould], fixd = sGhfAfter[kGhfNpc] - sGhfBase[kGhfNpc] + sGhfAfter[kGhfHh] - sGhfBase[kGhfHh];
            int err = sGhfAfter[kGhfErr] - sGhfBase[kGhfErr];
            bool? on = ModOn("ghosthunterscan");
            string verdict = err > 0 || sGhfRet ? "NOBUG"
                : sGhfAfterCount == sGhfBefore + 1 && would > 0 && fixd == 0 ? "BROKEN"
                : sGhfAfterCount == sGhfBefore && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "ghosthunterscan force (switch " + (on == true ? "on" : "off") + "): " + sGhfSim.FullName + " career job GhostlyPresence on "
                + sGhfLot.Name + ", SetupTasks returned " + sGhfRet + ", NumberOfInstances " + sGhfBefore + " -> " + sGhfAfterCount
                + "; would " + would + ", undone " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_24520"] = would; res["fixed_24521_24522"] = fixd; res["errors_24523"] = err;
            return res;
        }
    }
}
