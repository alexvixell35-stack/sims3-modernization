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
    // Test only, never called by gameplay. Forces the reachable sibling of the SittingPosture cast: EA's wedding guest
    // interaction WatchAndReactFromSeat run by a Sim who is not seated, then the rings (EA's own signal,
    // WeddingCeremony: AddExitReason(ExitReason.Finished)). EA's Run then reads (Actor.Posture as SittingPosture).Part.
    //   setup: an ordinary townie (no special household, no role, adult human) put 3 m in front of the selected Sim (EA's
    //     SimDescription.Instantiate), or borrowed from the world.
    //   go npc | go hh: EA's WatchAndReactFromSeat queued on the townie (target the selected Sim) or on the selected Sim
    //     (target the townie), as WeddingCeremony pushes it (ring receiver = a Sim as target).
    //   rings: EA's ExitReason.Finished on that actor.  verdict off|on|hh: the arm's line.  restore: test Sim removed.
    public static partial class Fixes
    {
        static Sim sPcgfSim, sPcgfTown;
        static bool sPcgfBorrowed;
        static string sPcgfThrown;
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
                    case "go npc":
                    case "go hh":
                        {
                            bool hh = what == "go hh";
                            if (sPcgfTown == null || sPcgfTown.HasBeenDestroyed || sel == null) return "error: no test townie or no selected Sim (setup first)";
                            Sim actor = hh ? sel : sPcgfTown, target = hh ? sPcgfTown : sel;
                            for (int i = 0; i < 8; i++) sPcgfBase[i] = PatchCounters()[kPcg + i];
                            sPcgfThrown = null;
                            sPcgfSim = actor;
                            sPcgfIa = WatchAndReactFromSeat.Singleton.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                            bool queued = actor.InteractionQueue.AddNext(sPcgfIa);
                            return "go: queued=" + queued + " " + actor.FullName + " (" + (hh ? "household" : "npc") + ", posture " + (actor.Posture != null ? actor.Posture.GetType().Name : "none")
                                + ", seated=" + (actor.Posture is SittingPosture) + ") watching " + target.FullName + "; " + PcgfCounters();
                        }
                    case "rings":
                        {
                            if (sPcgfSim == null || sPcgfSim.HasBeenDestroyed) return "error: no test actor";
                            bool running = sPcgfSim.CurrentInteraction == sPcgfIa;
                            sPcgfSim.AddExitReason(ExitReason.Finished);
                            return "rings: running=" + running + ", seated=" + (sPcgfSim.Posture is SittingPosture) + "; " + PcgfCounters();
                        }
                    case "verdict off":
                    case "verdict on":
                    case "verdict hh":
                        {
                            bool off = what == "verdict off", hh = what == "verdict hh";
                            bool running = sPcgfSim != null && !sPcgfSim.HasBeenDestroyed && sPcgfSim.InteractionQueue != null && sPcgfSim.InteractionQueue.HasInteraction(sPcgfIa);
                            int stood = PcgfDelta(kPcg + 7), exempt = PcgfDelta(kPcg + 5), err = PcgfDelta(kPcg + 6);
                            bool sw = ShortcutOn("posturecastguard") == !off && ShortcutOn("posturecastguardhh") == hh;
                            bool controls = sPcgPatched && sw && err == 0 && !running && exempt == 0;
                            bool broken = sPcgfThrown != null && stood == 0;
                            bool fixedOk = sPcgfThrown == null && stood == 1;
                            string v = !controls ? "UNEXPECTED" : off ? (broken ? "BROKEN" : "UNEXPECTED") : (fixedOk ? "FIXED" : broken ? "BROKEN" : "UNEXPECTED");
                            return "posturecastguard-force (" + (off ? "switch off" : hh ? "switch on, household on, selected Sim" : "switch on, npc") + "): thrown="
                                + (sPcgfThrown ?? "none") + ", watched standing +" + stood + ", exempt +" + exempt + ", errors +" + err + ", still running=" + running
                                + "; controls ok=" + controls + "; verdict: " + v;
                        }
                    case "restore":
                        {
                            if (sPcgfSim != null && !sPcgfSim.HasBeenDestroyed && sPcgfIa != null && sPcgfSim.InteractionQueue != null && sPcgfSim.InteractionQueue.HasInteraction(sPcgfIa))
                                sPcgfSim.InteractionQueue.CancelInteraction(sPcgfIa, false);
                            if (sPcgfTown != null && !sPcgfTown.HasBeenDestroyed && !sPcgfBorrowed) sPcgfTown.Destroy();
                            sPcgfSim = null; sPcgfTown = null; sPcgfIa = null; sPcgfBorrowed = false;
                            return "restored; " + PcgfCounters();
                        }
                }
                return "PostureCastGuardForce <setup|go npc|go hh|rings|verdict off|verdict on|verdict hh|restore|result>";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PatchCounters()[kPcg + 6]++; return "error: " + e.GetType().Name + " " + e.Message; }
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
