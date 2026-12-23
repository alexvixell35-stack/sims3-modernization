using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wildstuck / wildstucklog (docs/917, tunings kWildStuck / kWildStuckLog, both off).
    // [measured s1110 def arm phase-20261203-1048, Sunset Valley] EA's stuck check (LotManager.RunStuckCheckHelper, 3 AM, then
    // re-armed 20-60 sim-minutes apart; with unseenfbstuck an unseen Sim's check only re-arms, so it runs again whenever the
    // Sim is seen) plans to up to 10 random points of the lot the Sim stands on, any terrain incl. sea, until one succeeds.
    // A wild horse idling with its herd on a lot (Landgraab Industries Science Facility, where the camera follows a working
    // household Sim) does not move for 20-60 minutes, so the check runs; the random points behind doors or stairs refuse a
    // horse (CommonDoor / Stairs.IsAllowedThrough), and a point it cannot reach in the open fails NoPathToDestination only
    // after the planner floods the horse's whole reachable world: 967 door asks, 1.0-1.6 s per plan, holding the route lock,
    // so the sim thread waits (all four ~1 s hitches of that arm; "sim waited 848 ms"). wildlotskip (GoToLot picks) and
    // NoPathMemo (repeats of the same plan; each probe goal is a new random point) do not touch these plans.
    // Fix (wildstuck): for a wild horse or NPC animal (raccoon, deer; not a unicorn, never a household, selected or
    // unknown-scope animal: WlsExempt) standing on a real lot, the check first plans EA's own world-lot probes (2 m in the
    // four directions around its facing, RunStuckCheck's world-lot branch); one success ends the check as EA's success does
    // (no re-arm). Every one failing = EA's full lot check runs unchanged (same points, same reset after round 3). A 2 m probe
    // in the open succeeds in a few ms; in a pocket it fails fast (the flood is the pocket). Verdict difference: an animal in
    // a pocket wider than 2 m is called not stuck where EA's random points might all fail and reset it at round 3; wild
    // animals keep walking off by EA's herd / role picks (and wildlotskip's walk guard), so the check is only skipped.
    // wildstucklog: one line per stuck check of a wild animal (plans, ok, ms, lot, short or EA's), either switch state.
    // Counters [97900] checks of wild animals seen, [97901] ended by a 2 m probe, [97902] EA's full check ran (all 2 m probes
    // failed or switch off), [97903] full-check plans, [97904] errors.
    public static partial class Fixes
    {
        static readonly LineCapCore sWstCap = new LineCapCore(10, 60000, 300);
        static int sWstT0, sWstPlans0, sWstOk0;
        static bool sWstWild, sWstShort;
        static string sWstWho;

        static bool WstWild(Sim sim)
        {
            bool horse;
            return sim != null && sim.SimDescription != null && WlsWild(sim.SimDescription, out horse) && !WlsExempt(sim);
        }

        // StuckCheckRun (FewerPlans.cs), before EA's body: true = the check ended here (a 2 m probe succeeded)
        static bool WstBefore(Sim sim, Vector3 stuckLoc)
        {
            sWstWild = sWstShort = false;
            if (!ShortcutOn("wildstuck") && !ShortcutOn("wildstucklog")) return false;
            try
            {
                if (!WstWild(sim)) return false;
                Lot lot = sim.LotCurrent;
                // EA's own early returns plan nothing: leave them to it
                if (lot == null || lot.IsWorldLot || lot == Household.ActiveHouseholdLot || sim.Position != stuckLoc || sim.SimInRabbitHolePosture) return false;
                int[] c = PatchCounters();
                c[97900]++;
                sWstWild = true;
                sWstWho = sim.FullName + " on " + lot.Name;
                sWstT0 = System.Environment.TickCount; sWstPlans0 = sStuckPlans; sWstOk0 = sStuckOk;
                if (!ShortcutOn("wildstuck")) return false;
                Vector3 pos = sim.Position;
                Quaternion q = Quaternion.MakeFromForwardVector(sim.ForwardVector);
                Vector3[] dirs = { new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, -1f) };
                foreach (Vector3 v in dirs)
                {
                    if (sim.CreateRoute().PlanToPoint(pos + 2f * Quaternion.VRotate(q, v)).Succeeded())
                    {
                        c[97901]++;
                        sWstShort = true;
                        return true;
                    }
                }
                return false;
            }
            catch (Exception) { PatchCounters()[97904]++; return false; }
        }

        // StuckCheckRun's finally
        static void WstAfter()
        {
            if (!sWstWild) return;
            sWstWild = false;
            try
            {
                int[] c = PatchCounters();
                int plans = sStuckPlans - sWstPlans0, ok = sStuckOk - sWstOk0, ms = System.Environment.TickCount - sWstT0;
                if (!sWstShort) { c[97902]++; c[97903] += plans; }
                if (ShortcutOn("wildstucklog") && sWstCap.Take(System.Environment.TickCount))
                    DiagLine("wildstuck: " + sWstWho + ", " + (sWstShort ? "ended by a 2 m probe" : "EA's lot check") + ", plans " + plans + " ok " + ok + ", " + ms + " ms, round " + sStuckRound);
            }
            catch (Exception) { PatchCounters()[97904]++; }
        }

        // Harness: arm EA's stuck check (round `attempt`, due in 1 sim-minute) for every wild horse and NPC animal standing on a
        // real lot, as Fixes.StuckCheckNow does for every actor (HitchTriggers.cs). Returns how many were armed and where.
        public static string WildStuckNow(int attempt)
        {
            Type helper = typeof(LotManager).GetNestedType("RunStuckCheckHelper", BindingFlags.NonPublic);
            ConstructorInfo ctor = helper == null ? null : helper.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                new Type[] { typeof(ulong), typeof(Vector3), typeof(uint) }, null);
            MethodInfo exec = helper == null ? null : helper.GetMethod("Execute", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (ctor == null || exec == null) return "RunStuckCheckHelper(ulong, Vector3, uint) or Execute() not found";
            List<string> at = new List<string>();
            foreach (Sim sim in new List<Sim>(LotManager.Actors))
            {
                if (sim == null || sim.HasBeenDestroyed || !WstWild(sim) || sim.LotCurrent == null || sim.LotCurrent.IsWorldLot) continue;
                object h = ctor.Invoke(new object[] { sim.SimDescription.SimDescriptionId, sim.Position, (uint)Math.Max(1, attempt) });
                AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), h, exec),
                    "Ts3Fixes.WildStuckNow", AlarmType.NeverPersisted, sim);
                at.Add(sim.FullName + " @" + sim.LotCurrent.Name);
            }
            return at.Count + " armed: " + string.Join(", ", at.ToArray());
        }

        // Harness: counters
        public static string WildStuckCheck(string what)
        {
            int[] c = PatchCounters();
            return "wildstuck (" + (ShortcutOn("wildstuck") ? "on" : "off") + ", log " + (ShortcutOn("wildstucklog") ? "on" : "off") + "): wild-animal checks " + c[97900]
                + ", ended by a 2 m probe " + c[97901] + ", EA's full check " + c[97902] + " (plans " + c[97903] + "), errors " + c[97904]
                + "; " + GlMembers(CkLive("wildstuck"));
        }
    }
}
