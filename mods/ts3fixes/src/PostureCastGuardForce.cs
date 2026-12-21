using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ---- repro helper (tools/harness/repros.json posturecastguard-force, docs/719 §2) ----
    // Test only, never called by gameplay. EA's wedding guest interaction WatchAndReactFromSeat is queued on an ordinary
    // townie (target the selected Sim, a Sim as WeddingCeremony uses the ring receiver), then EA's ring signal
    // (AddExitReason(ExitReason.Finished)); after it EA's Run reads (Actor.Posture as SittingPosture).Part.
    // pcgforce1211: EA's posture transition seated the standing townie before Run, so the not-seated case did not
    // happen on its own. Two modes:
    //   go probe: EA as is; the watch hook only notes the posture at Run entry (does EA reach Run not seated?).
    //   go forced: at Run entry the hook drops the test Sim's posture to Standing (Sim.Posture = null, EA's setter: no
    //     animation, the seat is left as is; test only) so Run meets the case the guard covers; the townie is removed after.
    //   setup | go probe | go forced | poll (dictionary: ran, ended) | rings | verdict off|on|probe | restore | result
    public static partial class Fixes
    {
        static Sim sPcgfSim, sPcgfTown;
        static bool sPcgfBorrowed;
        static string sPcgfThrown, sPcgfRunPosture;
        static bool sPcgfForce, sPcgfForced;
        static InteractionInstance sPcgfIa;
        static readonly int[] sPcgfBase = new int[8];

        static string PcgfCounters()
        {
            int[] c = PatchCounters();
            return "posturecastguard: wedding guests standing 8619=" + c[8619] + ", exempt 8617=" + c[8617] + ", errors 8618=" + c[8618]
                + "; patched " + sPcgPatched + ", switch " + ShortcutOn("posturecastguard") + ", hh " + ShortcutOn("posturecastguardhh");
        }

        static int PcgfDelta(int slot) { return PatchCounters()[slot] - sPcgfBase[slot - kPcg]; }

        public static object PostureCastGuardForce(string what)
        {
            try
            {
                Sim sel = PlumbBob.SelectedActor;
                switch (what)
                {
                    case "result": return PcgfCounters();
                    case "setup": return PcgfSetup(sel) + "; " + PcgfCounters();
                    case "go probe":
                    case "go forced":
                        {
                            if (sPcgfTown == null || sPcgfTown.HasBeenDestroyed || sel == null) return "error: no test townie or no selected Sim (setup first)";
                            for (int i = 0; i < 8; i++) sPcgfBase[i] = PatchCounters()[kPcg + i];
                            sPcgfThrown = null; sPcgfRunPosture = null; sPcgfForced = false;
                            sPcgfForce = what == "go forced";
                            sPcgfSim = sPcgfTown;
                            sPcgfIa = WatchAndReactFromSeat.Singleton.CreateInstance(sel, sPcgfSim, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                            bool queued = sPcgfSim.InteractionQueue.AddNext(sPcgfIa);
                            return "go: queued=" + queued + " " + sPcgfSim.FullName + " (npc=" + !IsPlayerSim(sPcgfSim) + ", posture " + (sPcgfSim.Posture != null ? sPcgfSim.Posture.GetType().Name : "none")
                                + ", " + (sPcgfForce ? "forced" : "probe") + ") watching " + sel.FullName + "; " + PcgfCounters();
                        }
                    case "poll":
                        {
                            System.Collections.Generic.Dictionary<string, object> r = new System.Collections.Generic.Dictionary<string, object>();
                            r["ran"] = sPcgfRunPosture != null;
                            r["ended"] = !PcgfRunning();
                            r["posture_at_run"] = sPcgfRunPosture ?? "";
                            r["thrown"] = sPcgfThrown ?? "";
                            return r;
                        }
                    case "rings":
                        {
                            if (sPcgfSim == null || sPcgfSim.HasBeenDestroyed) return "error: no test actor";
                            bool running = sPcgfSim.CurrentInteraction == sPcgfIa;
                            sPcgfSim.AddExitReason(ExitReason.Finished);
                            return "rings: running=" + running + ", posture at Run " + (sPcgfRunPosture ?? "none") + ", forced=" + sPcgfForced + ", seated now=" + (sPcgfSim.Posture is SittingPosture) + "; " + PcgfCounters();
                        }
                    case "verdict off":
                    case "verdict on":
                    case "verdict probe":
                        {
                            bool off = what != "verdict on", probe = what == "verdict probe";
                            bool running = PcgfRunning();
                            int stood = PcgfDelta(kPcg + 7), exempt = PcgfDelta(kPcg + 5), err = PcgfDelta(kPcg + 6);
                            bool sw = ShortcutOn("posturecastguard") == !off && !ShortcutOn("posturecastguardhh");
                            bool controls = sPcgPatched && sw && err == 0 && (probe || !running) && exempt == 0 && sPcgfRunPosture != null && (!probe || !sPcgfForced);
                            bool broken = sPcgfThrown != null && stood == 0;
                            bool fixedOk = sPcgfThrown == null && stood == 1;
                            string v = !controls ? "UNEXPECTED" : probe ? (sPcgfRunPosture == "SittingPosture" && sPcgfThrown == null ? "SEATED, NOT REACHED" : broken ? "BROKEN" : "UNEXPECTED")
                                : off ? (broken ? "BROKEN" : "UNEXPECTED") : (fixedOk ? "FIXED" : broken ? "BROKEN" : "UNEXPECTED");
                            return "posturecastguard-force (" + (probe ? "probe, EA's transition, switch off" : off ? "forced, switch off" : "forced, switch on") + "): posture at Run "
                                + (sPcgfRunPosture ?? "none") + ", forced=" + sPcgfForced + ", thrown=" + (sPcgfThrown ?? "none") + ", watched standing +" + stood + ", exempt +" + exempt
                                + ", errors +" + err + ", still running=" + running + "; controls ok=" + controls + "; verdict: " + v;
                        }
                    case "restore":
                        {
                            if (sPcgfSim != null && !sPcgfSim.HasBeenDestroyed && sPcgfIa != null && sPcgfSim.InteractionQueue != null && sPcgfSim.InteractionQueue.HasInteraction(sPcgfIa))
                                sPcgfSim.InteractionQueue.CancelInteraction(sPcgfIa, false);
                            if (sPcgfTown != null && !sPcgfTown.HasBeenDestroyed && !sPcgfBorrowed) sPcgfTown.Destroy();
                            sPcgfSim = null; sPcgfTown = null; sPcgfIa = null; sPcgfBorrowed = false; sPcgfForce = false;
                            return "restored; " + PcgfCounters();
                        }
                }
                return "PostureCastGuardForce <setup|go probe|go forced|poll|rings|verdict off|verdict on|verdict probe|restore|result>";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PatchCounters()[kPcg + 6]++; return "error: " + e.GetType().Name + " " + e.Message; }
        }

        static bool PcgfRunning()
        {
            return sPcgfSim != null && !sPcgfSim.HasBeenDestroyed && sPcgfIa != null && sPcgfSim.InteractionQueue != null && sPcgfSim.InteractionQueue.HasInteraction(sPcgfIa);
        }

        // From the watch hook, test Sim only: note the posture EA's transition left at Run entry; forced arms drop it to Standing.
        static void PcgfAtRun(Sim s)
        {
            sPcgfRunPosture = s.Posture != null ? s.Posture.GetType().Name : "none";
            if (sPcgfForce && s.Posture is SittingPosture) { s.Posture = null; sPcgfForced = true; }
        }

        static bool PcgfTownie(SimDescription d, Sim sel)
        {
            return d != null && d.Household != null && d.Household != Household.ActiveHousehold && !d.Household.IsSpecialHousehold && d.AssignedRole == null
                && !d.IsDead && !d.IsGhost && d.IsHuman && d.YoungAdultOrAdult;
        }

        static string PcgfSetup(Sim sel)
        {
            if (sel == null) return "error: no selected Sim";
            if (sPcgfTown != null && !sPcgfTown.HasBeenDestroyed) return "setup: " + sPcgfTown.FullName + " already placed, " + (sPcgfTown.Position - sel.Position).Length().ToString("0.0") + " m from " + sel.FullName;
            Vector3 at = sel.Position + sel.ForwardVector * 3f;
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
            {
                if (d.CreatedSim != null || !PcgfTownie(d, sel)) continue;
                Sim s = d.Instantiate(at);
                if (s == null) continue;
                sPcgfTown = s; sPcgfBorrowed = false;
                return "setup: " + s.FullName + " placed " + (s.Position - sel.Position).Length().ToString("0.0") + " m from " + sel.FullName + ", npc=" + !IsPlayerSim(s);
            }
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == sel || s.HasBeenDestroyed || s.IsSelectable || IsPlayerSim(s) || !PcgfTownie(s.SimDescription, sel)) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(at);
                sPcgfTown = s; sPcgfBorrowed = true;
                return "setup: " + s.FullName + " (in the world, borrowed) " + (s.Position - sel.Position).Length().ToString("0.0") + " m from " + sel.FullName + ", npc=" + !IsPlayerSim(s);
            }
            return "error: no townie to place";
        }
    }
}
