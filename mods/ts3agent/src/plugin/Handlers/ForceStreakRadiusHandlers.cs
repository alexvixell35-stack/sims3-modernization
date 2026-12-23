using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // streakradius_arm / streakradius_force (repro streakradius-force, docs/2121): EA's own Streak on the active Sim, with
    // its dance roll forced.
    //   streakradius_arm: needs no teen or younger Sim and no police on the active Sim's lot (EA's Streak ends at once
    //   there). Turns on a stereo on the lot (none there: makes EA's StereoCheapContemporary 3 m in front of the Sim),
    //   sets Sim+Streak.kChanceToTryToDance to 1 (a code constant with no tuning entry here; restored by the force step),
    //   notes the counters and queues Sim.Streak on the active Sim. The repro then waits for the loop to reach the route.
    //   streakradius_force: reads the counter deltas since the arm step, then undoes it all: the chance back, the Streak
    //   cancelled, the stereo off again or destroyed.
    //   answer: line "streakradius force (switch on|off): <sim>, stereo <name>; would <n>, fixed <n>, errors <n>;
    //   verdict: BROKEN|FIXED|NOBUG" and the deltas. BROKEN = would (28512) up and fixed not; FIXED = fixed (28513) up
    //   and would not.
    public static partial class Handlers
    {
        const int kSrfWould = 28512, kSrfFixed = 28513, kSrfErr = 28514;
        static readonly FieldInfo sSrfChance = typeof(Sim.Streak).GetField("kChanceToTryToDance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static bool sSrfArmed, sSrfMadeStereo, sSrfTurnedOn;
        static float sSrfOldChance;
        static IStereo sSrfStereo;
        static Sim sSrfSim;
        static int sSrfW0, sSrfF0, sSrfE0;

        static void RegisterForceStreakRadius()
        {
            Dispatcher.Register("streakradius_arm", StreakRadiusArm);
            Dispatcher.Register("streakradius_force", ForceStreakRadius);
        }

        static int[] SrfCounters1412()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without StreakRadius.cs counters)");
            return c;
        }

        static void SrfUndo()
        {
            if (!sSrfArmed) return;
            sSrfArmed = false;
            try { sSrfChance.SetValue(null, sSrfOldChance); } catch (Exception) { }
            try { if (sSrfSim != null && !sSrfSim.HasBeenDestroyed && sSrfSim.InteractionQueue != null) sSrfSim.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            try
            {
                if (sSrfStereo != null && !sSrfStereo.HasBeenDestroyed)
                {
                    if (sSrfMadeStereo) sSrfStereo.Destroy();
                    else if (sSrfTurnedOn) sSrfStereo.TurnOff();
                }
            }
            catch (Exception) { }
            sSrfStereo = null; sSrfSim = null; sSrfMadeStereo = false; sSrfTurnedOn = false;
        }

        static object StreakRadiusArm(Args a)
        {
            RequireLive();
            SrfUndo();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || sim.LotCurrent == null || sim.InteractionQueue == null) throw new McpException("streakradius_arm: no active Sim on a lot");
            if (sSrfChance == null) throw new McpException("streakradius_arm: Sim+Streak.kChanceToTryToDance not found");
            int[] c = SrfCounters1412();
            if (sim.LotCurrent.IsTeenOrYoungerOnLot() || sim.LotCurrent.IsPoliceOnLot()) throw new McpException("streakradius_arm: a teen or younger Sim, or police, is on the lot: EA's Streak ends at once here");
            IStereo stereo = null;
            foreach (IStereo s in sim.LotCurrent.GetObjects<IStereo>()) { if (s != null && !s.HasBeenDestroyed) { stereo = s; break; } }
            bool made = false, turned = false;
            if (stereo == null)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld("StereoCheapContemporary", ProductVersion.BaseGame) as GameObject;
                stereo = g as IStereo;
                if (stereo == null) { if (g != null) g.Destroy(); throw new McpException("streakradius_arm: no stereo on the lot and the game could not create one"); }
                g.SetPosition(sim.Position + sim.ForwardVector * 3f);
                g.AddToWorld();
                made = true;
            }
            if (!stereo.IsTurnedOn()) { stereo.TurnOn(); turned = true; }
            sSrfStereo = stereo; sSrfMadeStereo = made; sSrfTurnedOn = turned; sSrfSim = sim;
            sSrfOldChance = (float)sSrfChance.GetValue(null);
            sSrfArmed = true;
            sSrfChance.SetValue(null, 1f);
            sSrfW0 = c[kSrfWould]; sSrfF0 = c[kSrfFixed]; sSrfE0 = c[kSrfErr];
            InteractionInstance ii = Sim.Streak.Singleton.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool queued = ii != null && sim.InteractionQueue.Add(ii);
            if (!queued) { SrfUndo(); throw new McpException("streakradius_arm: the Streak interaction was not queued"); }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "streakradius arm: " + sim.FullName + " streaks, stereo " + Util.ObjectName(stereo as GameObject) + (made ? " (made)" : "") + " on, dance chance 1 (was " + sSrfOldChance + ")";
            r["armed"] = true;
            return r;
        }

        static object ForceStreakRadius(Args a)
        {
            RequireLive();
            if (!sSrfArmed) throw new McpException("streakradius_force: run streakradius_arm first");
            int[] c = SrfCounters1412();
            int would = c[kSrfWould] - sSrfW0, fixd = c[kSrfFixed] - sSrfF0, err = c[kSrfErr] - sSrfE0;
            string who = sSrfSim == null ? "?" : sSrfSim.FullName, what = Util.ObjectName(sSrfStereo as GameObject);
            SrfUndo();
            bool? on = ModOn("streakradius");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "streakradius force (switch " + (on == true ? "on" : "off") + "): " + who + ", stereo " + what + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_" + kSrfWould] = would; r["fixed_" + kSrfFixed] = fixd; r["errors_" + kSrfErr] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
