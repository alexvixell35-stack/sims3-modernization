using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_moonzombie {phase: "make" | "rise" | "end"} (repro-1221; forced repro moonzombie-forced; Supernatural EP7).
    //   Builds "the full-moon spawner picks and raises a townie that is already a zombie" with EA's own calls:
    //   make: Sim.MakeRandomSim (adult NPC, not in the household) 6 m from the active Sim gets EA's Zombie buff
    //     (BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon), what TriggerLunarEvents gives; BuffZombie.OnAddition
    //     sets SimDescription.IsZombie). Answer {"phase":"make","buff":true,"is_zombie":true}.
    //   rise: what LunarCycleManager.PossiblySpawnZombie does for its pick: EA's private static IsZombifiable(desc) is called
    //     (reflection Invoke, so ts3fixes' hook judges it), then Sim.BeReanimatedSolo.Singleton is pushed at
    //     CriticalNPCBehavior (AddNext), whatever IsZombifiable said, so the Run hook is reached too.
    //     Answer {"phase":"rise","has_buff":true,"zombifiable":<bool>,"queued":true}.
    //   end: {"phase":"end","stuck":<the Sim's CurrentInteraction is still BeReanimatedSolo>, and what tells why not}; then
    //     the Sim's queue is cancelled and the Sim destroyed (test cleanup).
    //   For outfitwaitcap-forced: capped: {"capped":<outfitwaitcap has counted the wait since rise>}. verdict: one line with the
    //     counter deltas since rise. end with keep: the Sim loses the buff and stays, and the next make takes it again on the same spot.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproMoonZombie() { Dispatcher.Register("repro_moonzombie", ReproMoonZombie); }

        static Sim sRmzSim;
        static Vector3 sRmzAt, sRmzHome;
        static int[] sRmzBase;
        const int kRmzCut = 9991;  // outfitwaitcap: cut, would, made visible, errors

        static object ReproMoonZombie(Args a)
        {
            RequireLive();
            string phase = a.Str("phase", "make");
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = phase;
            if (phase == "make")
            {
                Sim me = Util.ActiveSim();
                if (me == null) throw new McpException("repro_moonzombie: no active Sim");
                bool again = sRmzSim != null && !sRmzSim.HasBeenDestroyed && sRmzSim.InWorld;
                Sim z = again ? sRmzSim : Sim.MakeRandomSim(me.Position + new Vector3(6f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male);
                if (z == null) throw new McpException("repro_moonzombie: the game made no Sim");
                sRmzSim = z; sRmzBase = null;
                if (again) { z.InteractionQueue.CancelAllInteractions(); z.SetPosition(sRmzHome); }
                else sRmzHome = z.Position;
                r["same_sim"] = again;
                r["buff"] = z.BuffManager != null && z.BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon);
                r["is_zombie"] = z.SimDescription.IsZombie;
                return r;
            }
            if (phase == "end" && sRmzSim == null) { r["stuck"] = false; r["doing"] = "no test Sim"; return r; }
            if (sRmzSim == null || sRmzSim.HasBeenDestroyed) throw new McpException("repro_moonzombie: run phase make first");
            if (phase == "rise")
            {
                MethodInfo ok = typeof(Sims3.Gameplay.Controllers.LunarCycleManager).GetMethod("IsZombifiable", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                if (ok == null) throw new McpException("repro_moonzombie: LunarCycleManager.IsZombifiable not found");
                r["has_buff"] = sRmzSim.BuffManager.HasElement(BuffNames.Zombie);
                r["zombifiable"] = (bool)ok.Invoke(null, new object[] { sRmzSim.SimDescription });
                InteractionInstance ii = Sim.BeReanimatedSolo.Singleton.CreateInstance(sRmzSim, sRmzSim,
                    new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
                sRmzAt = sRmzSim.Position;
                int[] now = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sRmzBase = now != null && now.Length > kRmzCut + 3 ? (int[])now.Clone() : null;
                r["queued"] = ii != null && sRmzSim.InteractionQueue.AddNext(ii);
                return r;
            }
            InteractionInstance cur = sRmzSim.CurrentInteraction;
            if (phase == "capped" || phase == "verdict")
            {
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (sRmzBase == null || c == null) throw new McpException("repro_moonzombie: no counters since phase rise (ts3fixes not loaded, an older package, or rise was not run)");
                int cut = c[kRmzCut] - sRmzBase[kRmzCut], would = c[kRmzCut + 1] - sRmzBase[kRmzCut + 1], seen = c[kRmzCut + 2] - sRmzBase[kRmzCut + 2], err = c[kRmzCut + 3] - sRmzBase[kRmzCut + 3];
                bool waits = cur is Sim.BeReanimatedSolo;
                if (phase == "capped") { r["capped"] = would > 0 || err > 0 || (cut > 0 && !waits); r["waits"] = waits; return r; }
                string verdict = err > 0 ? "NOBUG" : would > 0 && cut == 0 && waits ? "BROKEN" : cut > 0 && would == 0 && !waits ? "FIXED" : "NOBUG";
                r["line"] = "outfitwaitcap force (switch " + (ModOn("outfitwaitcap") == true ? "on" : "off") + "): zombie still waits for its outfit " + waits + "; outfitwaitcap_would " + would + ", outfitwaitcap_cut " + cut
                    + ", made visible " + seen + ", errors " + err + "; verdict: " + verdict;
                return r;
            }
            if (phase != "end") throw new McpException("repro_moonzombie: phase make|rise|capped|verdict|end");
            r["stuck"] = cur is Sim.BeReanimatedSolo;
            // why it is not: EA's Run moves the Sim to its spot before it adds the buff; moonzombie skips the whole Run
            r["doing"] = cur != null ? cur.GetType().Name : "nothing";
            r["moved_to_spot"] = (sRmzSim.Position - sRmzAt).Length() > 0.1f;
            r["exit_reason"] = sRmzSim.ExitReason.ToString();
            r["moonzombie_on"] = ModOn("moonzombie") == true;
            if (a.Bool("keep", false))
            {
                if (cur is Sim.BeReanimatedSolo) sRmzSim.AddExitReason(ExitReason.Canceled);  // the reason EA's Run ends on without the climb
                sRmzSim.InteractionQueue.CancelAllInteractions();
                sRmzSim.BuffManager.RemoveElement(BuffNames.Zombie);
                sRmzSim.SetOpacity(1f, 0f);
                r["kept"] = true;
                return r;
            }
            try { sRmzSim.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            try { sRmzSim.Destroy(); } catch (Exception) { }
            sRmzSim = null; sRmzBase = null;
            return r;
        }
    }
}
