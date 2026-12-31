using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of ReapFair.cs (docs/12655). unluckydive, rantgrace: "force" makes one extra Sim in the active household and kills her with EA's Kill; the real
    // reaper is called by EA's death and sent to her by EA's own state (Reaping), without the wait for his arrival; EA's reaping runs in full. "after" reads what
    // became of her, "clean" takes away the Sim or her grave and the reaper. Forced: the diving posture on land (the reaping asks only for the posture), and for
    // rantgrace an exit reason on the reaper when his scene with the Sim is due. BROKEN and FIXED need the switch's own counter: a Sim whom EA itself sent back, or
    // a reaping that took another way, is SETUP. deathreactionend: one step, EA's KillSim and its Cleanup, nobody dies.
    // Test game only, never saved.
    public static partial class Fixes
    {
        static Sim sRpfSim;
        static SimDescription sRpfDesc;
        static bool sRpfDive, sRpfBusy;
        static string sRpfSeen = "not started", sRpfStep = "", sRpfWay = "";

        static GrimReaperSituation RpfSituation(Lot lot)
        {
            foreach (Situation s in Situation.sAllSituations)
            {
                GrimReaperSituation g = s as GrimReaperSituation;
                if (g != null && g.Worker != null && !g.Worker.HasBeenDestroyed && g.Lot == lot) return g;
            }
            return null;
        }

        static string RpfForce(Sim me, bool dive)
        {
            if (sRpfBusy || sRpfSim != null) return "the last test is not cleaned up; verdict: SETUP";
            if (!GameUtils.IsInstalled(dive ? ProductVersion.EP10 : ProductVersion.EP9)) return (dive ? "Island Paradise" : "University Life") + " is not installed; verdict: SETUP";
            if (dive && Ocean.Singleton == null) return "no sea in this world; verdict: SETUP";
            if (me.LotCurrent != me.LotHome || RpfSituation(me.LotHome) != null) return "the selected Sim is not at home, or a reaper is there already; verdict: SETUP";
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Tess"; d.LastName = "Test";
            if (dive) d.TraitManager.AddElement(TraitNames.Unlucky);
            me.Household.Add(d);
            Sim s = d.Instantiate(me.LotHome.Position);
            if (s == null) { me.Household.Remove(d); return "no test Sim; verdict: SETUP"; }
            sRpfSim = s; sRpfDesc = d; sRpfDive = dive; sRpfSeen = "nobody"; sRpfWay = ""; sRpfBusy = true;
            Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Normal, Sims3.Gameplay.Gameflow.SetGameSpeedContext.Gameplay);
            Simulator.AddObject(new OneShotFunctionTask(RpfStage));
            return "test Sim made, unlucky " + d.TraitManager.HasElement(TraitNames.Unlucky) + ", first rant " + !d.TraitManager.HasElement(TraitNames.ThereAndBackAgain);
        }

        // Waits (at most four Sim hours in all) until EA's service has made the reaper, sends him to the Sim, and for rantgrace lets the scene fail.
        static void RpfStage()
        {
            try
            {
                Sim s = sRpfSim;
                Lot lot = s.LotHome;
                Vector3 pos, fwd;
                sRpfStep = "place";
                if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(Sim.ActiveActor.Position), out pos, out fwd)) s.SetPosition(pos);
                Simulator.Sleep(30u);
                if (sRpfDive)
                {
                    sRpfStep = "posture";
                    StateMachineClient smc = StateMachineClient.Acquire(s, "ScubaPosture");
                    smc.SetActor("x", s);
                    smc.SetParameter("isMermaid", false);
                    smc.EnterState("x", "InScuba");
                    s.Posture = new ScubaDiving(smc, Ocean.Singleton, s);
                }
                sRpfStep = "kill";
                if (!s.Kill(sRpfDive ? SimDescription.DeathType.Shark : SimDescription.DeathType.Ranting, null, false)) { sRpfStep = "EA refuses to kill the test Sim"; return; }
                DateAndTime from = SimClock.CurrentTime();
                GrimReaperSituation g = null;
                sRpfStep = "wait for the reaper";
                while (SimClock.ElapsedTime(TimeUnit.Hours, from) < 3f)
                {
                    Simulator.Sleep(0u);
                    if (s.HasBeenDestroyed) return;
                    g = RpfSituation(lot);
                    if (g != null && s.SimDescription.DeathStyle != SimDescription.DeathType.None && s.CurrentInteraction is Urnstone.KillSim) break;
                    g = null;
                }
                if (g == null) return;
                sRpfStep = "send the reaper";
                Sim w = g.Worker;
                if (GlobalFunctions.FindGoodLocation(w, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) w.SetPosition(pos);
                w.FadeIn();
                g.SMCDeath = StateMachineClient.Acquire(w, sRpfDive ? "DeathSequenceScuba" : "DeathSequence");
                g.SMCDeath.SetActor("x", w);
                g.SMCDeath.EnterState("x", "Enter");
                typeof(GrimReaperSituation).GetField("mIsFirstSim", kInstAll).SetValue(g, false);  // then EA's diving code makes its own place for the scene
                g.SetState(new GrimReaperSituation.Reaping(g));
                sRpfStep = "reaping";
                from = SimClock.CurrentTime();
                string last = null;
                while (SimClock.ElapsedTime(TimeUnit.Hours, from) < 2f)
                {
                    GrimReaperSituation.ReapSoul r = w.HasBeenDestroyed ? null : w.CurrentInteraction as GrimReaperSituation.ReapSoul;
                    if (r != null && r.Target == s)
                    {
                        sRpfSeen = r.GetType().Name;
                        string at = RprState(r);
                        if (at != last) { sRpfWay += (last == null ? "" : ">") + at; last = at; }
                        if (!sRpfDive && at == "GravePlaced") w.AddExitReason(ExitReason.CanceledByScript);
                    }
                    else if (last != null) break;  // the reaping is over
                    Simulator.Sleep(0u);
                }
                sRpfStep = "reaping over";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sRpfStep += " failed: " + ex.GetType().Name + " " + ex.Message; }
            finally { sRpfBusy = false; }
        }

        static string RpfAfter(string sw, int slot)
        {
            int[] c = PatchCounters();
            if (sRpfDesc == null) return "no test Sim; verdict: SETUP";
            bool dive = sRpfDive, gone = sRpfSim.HasBeenDestroyed, alive = RprAlive(sRpfSim), hooked = sRpfSeen == (dive ? "ReapSoulDiving" : "ReapSoul");
            Urnstone grave = Urnstone.FindGhostsGrave(sRpfDesc);
            bool stays = gone && grave != null && sRpfDesc.DeathStyle != SimDescription.DeathType.None;
            string line = "reaped by " + sRpfSeen + "; alive " + alive + ", dead for good " + stays;
            if (alive)
            {
                line += dive ? ", under water " + (sRpfSim.Posture is ScubaDiving) : ", warned " + sRpfSim.TraitManager.HasElement(TraitNames.ThereAndBackAgain);
                line += ", flower left " + (sRpfSim.Inventory.Find<DeathFlower>() != null);
            }
            int errors = c[slot + 2] + (dive ? 0 : c[kUld + 2]);  // the helpers both ways share count under unluckydive
            string rest = "; way " + sRpfWay + ", at: " + sRpfStep + ", would " + c[slot] + ", done " + c[slot + 1] + ", errors " + errors + ", still lent " + sRprLent.Count;
            if (dive) rest += ", brought up " + c[kUld + 3];
            if (!hooked || alive == stays || sRpfBusy) return line + rest + "; the reaping did not run or is not over; verdict: SETUP";
            if (!dive && sRpfWay.IndexOf("UnluckyStarted", StringComparison.Ordinal) >= 0) return line + rest + "; the scene did not fail, the game's own warning came; verdict: SETUP";
            if (errors > 0) return line + rest + "; verdict: WRONG";
            if (stays) return line + rest + (c[slot] == 1 ? "; verdict: BROKEN" : c[slot + 1] > 0 || ShortcutOn(sw) ? "; verdict: WRONG" : "; not the way under test; verdict: SETUP");
            if (c[slot + 1] != 1) return line + rest + "; the game sent her back by itself, not the switch; verdict: SETUP";
            if (dive && sRpfSim.Posture is ScubaDiving && sRpfSim.InteractionQueue.Count > 0) return line + rest + "; still on her way up; verdict: SETUP";
            bool well = sRprLent.Count == 0 && sRpfSim.Inventory.Find<DeathFlower>() == null && (dive ? !(sRpfSim.Posture is ScubaDiving) : sRpfSim.TraitManager.HasElement(TraitNames.ThereAndBackAgain));
            return line + rest + "; verdict: " + (well ? "FIXED" : "WRONG");
        }

        static string RpfClean(Sim me)
        {
            GrimReaperSituation g = RpfSituation(me.LotHome);
            if (g != null) g.Exit();
            if (sRpfDesc != null)
            {
                Urnstone grave = Urnstone.FindGhostsGrave(sRpfDesc);
                if (sRpfSim != null && !sRpfSim.HasBeenDestroyed) sRpfSim.Destroy();
                if (sRpfDesc.Household != null) sRpfDesc.Household.Remove(sRpfDesc);
                if (grave != null) grave.Destroy();
            }
            sRpfSim = null; sRpfDesc = null;
            return "test Sim and reaper taken away";
        }

        static object RpfCheck(string sw, string what, int slot, bool dive)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "force")
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    if (slot == kRgr) c[kUld + 2] = 0;
                    line += slot == kDre ? DreForce(me) : RpfForce(me, dive);
                }
                else if (what == "after") line += RpfAfter(sw, slot);
                else if (what == "clean") line += RpfClean(me);
                else line += "unknown word; verdict: SETUP";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // The game's answer to "may this Sim react to the dying one now", in its own words. Only printed: it depends on where and who the other Sim is.
        static string DreAnswer(Sim dying, Sim other)
        {
            InteractionInstance i = Sim.DeathReaction.Singleton.CreateInstance(dying, other, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return i.InteractionDefinition.Test(ref p, ref tip).ToString();
        }

        // EA's order in KillSim.Run up to the reaction, then what a reset does with a running KillSim: its Cleanup.
        static string DreForce(Sim me)
        {
            Sim s = null;
            foreach (Sim o in me.Household.AllActors)
                if (o != me && o.IsHuman && RprAlive(o) && !o.SimDescription.IsGhost && o.LotCurrent == me.LotCurrent && o.DeathReactionBroadcast == null) { s = o; break; }
            if (s == null) return "nobody of the family is here; verdict: SETUP";
            SimDescription d = s.SimDescription;
            bool aging = d.AgingEnabled, before = s.DeathReactionBroadcast != null;
            try
            {
                Urnstone.KillSim kill = (Urnstone.KillSim)Urnstone.KillSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.MaxDeath, 0f), false, false);
                d.SetDeathStyle(SimDescription.DeathType.Electrocution, true);
                s.Autonomy.IncrementAutonomyDisabled();
                d.IsNeverSelectable = true;
                Urnstone.CreateDeathReactionBroadcaster(s);
                bool dying = s.DeathReactionBroadcast != null, cancel = kill.CancelDeath;
                string says = DreAnswer(s, me);
                kill.Cleanup();
                bool alive = RprAlive(s), after = s.DeathReactionBroadcast != null;
                int[] c = PatchCounters();
                return "mourning round him before " + before + ", while he dies " + dying + " (another Sim may react: " + says + "); after the reset alive " + alive + ", mourning " + after + "; verdict: "
                    + (before || !dying || !cancel || !alive ? "SETUP" : after ? (c[kDre] == 1 ? "BROKEN" : "WRONG") : c[kDre + 1] == 1 ? "FIXED" : "SETUP, not ended by the switch");
            }
            finally
            {
                if (s.DeathReactionBroadcast != null) { s.DeathReactionBroadcast.Dispose(); s.DeathReactionBroadcast = null; }
                d.AgingEnabled = aging;
            }
        }

        public static object UnluckyDiveCheck(string what) { return RpfCheck("unluckydive", what, kUld, true); }
        public static object RantGraceCheck(string what) { return RpfCheck("rantgrace", what, kRgr, false); }
        public static object DeathReactionEndCheck(string what) { return RpfCheck("deathreactionend", what, kDre, false); }
    }
}
