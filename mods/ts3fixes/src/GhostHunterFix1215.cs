using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // docs/2069, one EA ghost hunter bug. ghosthunterscan + ghosthunterscanhh (default on, EA bug: household too). Rule in GhostHunterFix1215Core.cs.
    //  ghosthunterscan  GhostHunterJob.SetupTasks of a GhostlyPresence job raises the static ScanForGhosts.NumberOfInstances and adds the Scan for
    //                   Ghosts interaction to the terrain, then returns base.SetupTasks(); when that fails (no task made, the caller runs Cleanup)
    //                   ShutDown does not lower the count (it needs HasBeenSetup) and nothing removes the interaction: the count stays raised and
    //                   Scan for Ghosts stays on every terrain click. Hook on SetupTasks: read the count before; when the call raised it and returned
    //                   false, lower it, and remove the interaction when it reaches 0. The count is a plain static (not saved): after a load
    //                   OnLoadFixup raises it once per live job, so there is nothing stale to repair at load.
    // The private nested ScanForGhosts is reached by reflection (its static is not swapped).
    // Counters (block 24520-24559): [24520] would (a failed setup left the count raised, runtime switch off: EA's state kept;
    // the count read is the same on and off), [24521] undone (NPC career), [24522] undone (household career), [24523] errors,
    // [24524] Scan for Ghosts removed from the terrain (count back at 0). GhostHunterFix1215Check "result" logs them.
    public static partial class Fixes
    {
        static FieldInfo sGhhCount, sGhhSingleton;
        static int sGhhLogFrom = -1, sGhhLogTo = -1;
        const int kGhhWould = 24520, kGhhNpc = 24521, kGhhHh = 24522, kGhhErrors = 24523, kGhhRemoved = 24524;

        static void ApplyGhostHunterFix1215()
        {
            sGhhLogFrom = AppliedLog().Count;
            Type scan = typeof(GhostHunter).GetNestedType("ScanForGhosts", BindingFlags.NonPublic | BindingFlags.Public);
            if (scan != null)
            {
                sGhhCount = scan.GetField("NumberOfInstances", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                sGhhSingleton = scan.GetField("Singleton", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            }
            if (sGhhCount == null || sGhhSingleton == null) AppliedLog().Add("ghosthunterscan: ScanForGhosts.NumberOfInstances / Singleton not found, not patched");
            else Patch(typeof(GhostHunter.GhostHunterJob), "SetupTasks", Type.EmptyTypes, typeof(Ghh15Hook), "SetupHook", "SetupOrig");
            sGhhLogTo = AppliedLog().Count;
        }

        public class Ghh15Hook
        {
            public bool SetupHook()
            {
                int[] c = PatchCounters();
                int before = -1;
                bool seen = false, player = false;
                try
                {
                    GhostHunter.GhostHunterJob j = (GhostHunter.GhostHunterJob)(object)this;
                    if (j.Id == JobId.GhostlyPresence)
                    {
                        // read-only and cheap (one static read), so it runs with the switch off too (the would count)
                        player = j.Occupation != null && IsPlayerDesc(j.Occupation.OwnerDescription);
                        before = (int)sGhhCount.GetValue(null);
                        seen = true;
                    }
                }
                catch (Exception) { c[kGhhErrors]++; seen = false; before = -1; }
                bool ok = SetupOrig();
                if (!seen || ok) return ok;
                try
                {
                    int now = (int)sGhhCount.GetValue(null);
                    bool remove;
                    int want = GhostHunterFix1215Core.CountAfterSetup(true, false, before, now, out remove);
                    if (want == now) return ok;
                    if (!ShortcutOn("ghosthunterscan")) { c[kGhhWould]++; return ok; }  // switch off: EA's raised count kept
                    if (player && !ShortcutOn("ghosthunterscanhh")) return ok;
                    sGhhCount.SetValue(null, want);
                    c[player ? kGhhHh : kGhhNpc]++;
                    if (remove)
                    {
                        Terrain.Singleton.RemoveInteractionByType((InteractionDefinition)sGhhSingleton.GetValue(null));
                        c[kGhhRemoved]++;
                    }
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { c[kGhhErrors]++; }
                return ok;
            }
            public bool SetupOrig() { return false; } // GhostHunterJob.SetupTasks
        }

        static string Ghh15Missed()
        {
            if (sGhhLogFrom < 0 || sGhhLogTo < sGhhLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sGhhLogFrom; i < sGhhLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swap in place (1 on a full install), the live count, how often a failed setup was undone
        // 'result': one line "ghosthunterscan result (switch on|off): would 24520=, fixed 24521=, fixed hh 24522=, errors 24523=,
        //   removed 24524=" (also to ts3native.log for the queue's logRequire)
        public static string GhostHunterFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "ghosthunterscan result (switch " + (ShortcutOn("ghosthunterscan") ? "on" : "off") + "): would 24520=" + c[kGhhWould]
                    + ", fixed 24521=" + c[kGhhNpc] + ", fixed hh 24522=" + c[kGhhHh] + ", errors 24523=" + c[kGhhErrors] + ", removed 24524=" + c[kGhhRemoved];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "ghosthunterfix1215 <status|result>";
            int count = -1;
            try { if (sGhhCount != null) count = (int)sGhhCount.GetValue(null); } catch (Exception) { }
            return "ghosthunterfix1215: status hooks=" + EpSwapCount(typeof(Ghh15Hook)) + "/1 missed=" + Ghh15Missed()
                + " numberOfInstances=" + count + " undone=" + (c[kGhhNpc] + c[kGhhHh]) + " interactionRemoved=" + c[kGhhRemoved] + " errors=" + c[kGhhErrors]
                + " switches=" + (ShortcutOn("ghosthunterscan") ? "1" : "0");
        }
    }
}
