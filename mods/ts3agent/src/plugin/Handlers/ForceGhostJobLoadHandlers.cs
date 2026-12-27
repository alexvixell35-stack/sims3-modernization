using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // ghostjobload_force (repro ghostjobload-force, docs/4801): test set-up only.
    //   {op: "setup"}: an instantiated NPC adult with no job (not the active household, not a service Sim) joins EA's Ghost Hunter
    //     career by name; EA's CreateRandomJobForCustomer makes a job at another NPC's home, and EA's SetupTasks sets it up
    //     (ghosts, fog, interactions). The career has no current job location, so the set-up job is not the current job, the
    //     state a hunter is in after leaving a set-up job for another one. The counters are noted.
    //   {op: "trigger"}: the unsaved Scan count a load loses is taken back, then EA's ActiveCareer.OnLoadFixup(false) on the career (the load path; the fix's hook when on at load), then
    //     the extra task listener that call added is removed again and the NPC quits the career (EA's LeaveJob shuts the job down).
    //   {op: "read"}: the line: set-up jobs other than the current one, counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceGhostJobLoad() { Dispatcher.Register("ghostjobload_force", ForceGhostJobLoad); }

        static SimDescription sGjfSim;
        static int[] sGjfBase;
        static int sGjfStray;
        static bool sGjfRan;
        static readonly int[] kGjfSlots = { 42410, 42411, 42412 };
        static readonly string[] kGjfNames = { "would", "fixed", "errors" };
        const BindingFlags kGjfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static object ForceGhostJobLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                GjfUndo();
                List<Sim> npcs = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Household == Household.ActiveHousehold || s.IsPet) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.Household == null || s.Household.IsServiceNpcHousehold) continue;
                    npcs.Add(s);
                }
                foreach (Sim s in npcs)
                {
                    if (s.SimDescription.Occupation != null) continue;
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.GhostHunter, false, true);
                    p.CharacterImportRequest = false;
                    if (!s.AcquireOccupation(p)) continue;
                    sGjfSim = s.SimDescription;
                    break;
                }
                GhostHunter gh = sGjfSim == null ? null : sGjfSim.Occupation as GhostHunter;
                if (gh == null) { GjfUndo(); throw new McpException("ghostjobload_force setup: no NPC adult could join the Ghost Hunter career (Supernatural not installed?)"); }
                Job job = null;
                foreach (Sim customer in npcs)
                {
                    if (customer.SimDescription == sGjfSim || customer.LotHome == null) continue;
                    if (!gh.CreateRandomJobForCustomer(customer)) continue;
                    foreach (Job j in gh.Jobs) if (j != null && !j.HasBeenSetup) { job = j; break; }
                    if (job != null) break;
                }
                if (job == null) { GjfUndo(); throw new McpException("ghostjobload_force setup: EA made no customer job"); }
                if (!job.SetupTasks() || !job.HasBeenSetup) { GjfUndo(); throw new McpException("ghostjobload_force setup: EA's SetupTasks failed"); }
                if (gh.CurrentJob == job) { GjfUndo(); throw new McpException("ghostjobload_force setup: the job became the current job"); }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 42413) throw new McpException("ghostjobload_force setup: ts3fixes counters missing or too short");
                sGjfBase = new int[kGjfSlots.Length];
                for (int i = 0; i < kGjfSlots.Length; i++) sGjfBase[i] = c[kGjfSlots[i]];
                sGjfRan = false;
                r["sim"] = sGjfSim.FullName;
                r["job"] = job.Id.ToString();
                return r;
            }
            if (op == "trigger")
            {
                GhostHunter gh = sGjfSim == null ? null : sGjfSim.Occupation as GhostHunter;
                if (gh == null) throw new McpException("ghostjobload_force trigger: no setup");
                sGjfStray = 0;
                Job current = gh.CurrentJob;
                int presence = 0;
                foreach (Job j in gh.Jobs)
                {
                    if (j == null || j == current || !j.HasBeenSetup) continue;
                    sGjfStray++;
                    if (j.Id == JobId.GhostlyPresence) presence++;
                }
                // a load starts with the static Scan count at 0 (unsaved): take back what SetupTasks added, as a load would lose it
                Type sfg = typeof(GhostHunter).GetNestedType("ScanForGhosts", BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo nf = sfg == null ? null : sfg.GetField("NumberOfInstances", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (nf != null && presence > 0) nf.SetValue(null, (int)nf.GetValue(null) - presence);
                try { gh.OnLoadFixup(false); }
                finally
                {
                    try
                    {
                        FieldInfo lf = typeof(Occupation).GetField("mTaskEventListener", kGjfAll);
                        EventListener l = lf == null ? null : lf.GetValue(gh) as EventListener;
                        if (l != null) EventTracker.RemoveListener(l);  // the second copy OnLoadFixup added
                    }
                    catch (Exception) { }
                    GjfUndo();
                }
                sGjfRan = true;
                r["stray"] = sGjfStray;
                return r;
            }
            if (op != "read") throw new McpException("ghostjobload_force: op must be setup, trigger or read");
            if (!sGjfRan || sGjfBase == null) throw new McpException("ghostjobload_force read: no trigger since setup");
            bool? on = ModOn("ghostjobload");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            int[] d = new int[kGjfSlots.Length];
            for (int i = 0; i < kGjfSlots.Length; i++)
            {
                d[i] = cc[kGjfSlots[i]] - sGjfBase[i];
                r[kGjfNames[i]] = d[i];
                deltas += ", " + kGjfNames[i] + " +" + d[i];
            }
            string verdict = sGjfStray == 0 ? "NOCASE" : d[0] > 0 ? "BROKEN" : on == true && d[1] >= sGjfStray && d[2] == 0 ? "FIXED" : "NOBUG";
            r["line"] = "ghostjobload force (switch " + (on == true ? "on" : "off") + "): load fixup with " + sGjfStray + " set-up jobs not current" + deltas + "; verdict: " + verdict;
            return r;
        }

        // Undo of setup: the NPC quits the Ghost Hunter career (EA's LeaveJob shuts its jobs down: ghosts, fog, interactions).
        static void GjfUndo()
        {
            if (sGjfSim != null && sGjfSim.Occupation != null)
            {
                try { sGjfSim.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit); } catch (Exception) { }
            }
            sGjfSim = null;
        }
    }
}
