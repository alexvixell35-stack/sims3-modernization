using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // posturecastguard / posturecastguardhh (tunings kPostureCastGuard / kPostureCastGuardHousehold, default off; docs/719).
    // EA bug fix: unchecked posture casts that throw a NullReferenceException out of an interaction (the Sim's task then
    // resets the Sim). [verified, decompiled] Rule in NpcLoopExitCore.SeatCase / BrainCase / Scope.
    //   EatHeldFood.Run, Newspaper.StartUsingNewspaper and AlienUtils.RestoreBrainPower.Run take a sitting-only branch on
    //   Posture.Satisfies(CommodityKind.Sitting) and then read `(Posture as SittingPosture).Part`. PoolBarPosture,
    //   InBalloonPosture, CatCondo's and PetSurfacePosture's Satisfaction also answer 1 for Sitting and are not a
    //   SittingPosture: the cast is null. (EA's own EatHeldFood.GetPostureParam handles that case: SittingPosture or else the
    //   container's sittable part.) The two pet postures cannot reach these human interactions; the pool bar is the likely
    //   one (EA's bar code has its own PoolBarPosture branch, BarAdvanced).
    //   HotTubBase.ChangeSeat.Run sets `(Actor.Posture as HotTubPosture).Seat` and HotTubBase.Relax.DoFunExit (every
    //   UpdateLoop pass) reads `(Actor.Posture as HotTubPosture).InvitedBy` with no check.
    // A guard inside EA's bodies would copy them (the casts are mid-body), so each site takes EA's nearest branch at its
    // entry, only in the exact case that would throw, and runs EA's body unchanged otherwise:
    //   EatHeldFood.Run: EA's own "cannot eat" branch of the same method (held plate put down as a continuation, false).
    //   Newspaper.StartUsingNewspaper: false before anything is taken from the inventory (EA's own failure return; every
    //     caller ends its interaction on it).
    //   RestoreBrainPower.Run: false before the state machine is entered (the alien restores elsewhere; EA has no sitting
    //     animation data for these seats).
    //   ChangeSeat.Run: false when the Sim is not in the hot tub posture (EA's Definition.Test refuses that case; a pushed
    //     continuation skips the test).
    //   Relax.DoFunExit: not in the hot tub posture = InteractionInstance.DoFunExit, the base EA's override ends with.
    //   WatchAndReactFromSeat.Run (wedding guests): after the rings it reads `(Actor.Posture as SittingPosture).Part`. Its
    //     ITUN precondition is Sitting + IsTarget with the ring receiver (a Sim) as target, which no seat satisfies, so the
    //     posture transition stands the seated guest up before Run [verified, decompiled + GameplayData ITUN]. Not seated
    //     at Run: EA's own steps up to its wait (entry, commodity updates, DoLoop until the rings), then EA's exit with no
    //     seated reaction (it needs the seat). The guest watches standing instead of throwing after the rings.
    // Scope: posturecastguard = NPCs; posturecastguardhh = household and selected Sims too (needs posturecastguard).
    // Counters [8612] eat refused, [8613] newspaper refused, [8614] brain power refused, [8615] seat change refused,
    // [8616] hot tub fun exit by EA's base, [8617] exempt (household, hh off), [8618] errors, [8619] wedding guests not
    // seated at WatchAndReactFromSeat.Run (watched standing, no cast).
    public static partial class Fixes
    {
        const int kPcg = 8612;
        static bool sPcgPatched;  // all six hooks in (repro gate)

        static void ApplyPostureCastGuard()
        {
            if (!Instantiator.kPostureCastGuard) return;
            bool ok = Patch(typeof(EatHeldFood), "Run", Type.EmptyTypes, typeof(PcgHook), "EatHook", "EatOrig");
            ok &= Patch(typeof(Newspaper), "StartUsingNewspaper", new Type[] { typeof(bool), typeof(bool), typeof(Sim), typeof(StateMachineClient) },
                typeof(PcgPaperHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(AlienUtils.RestoreBrainPower), "Run", Type.EmptyTypes, typeof(PcgHook), "BrainHook", "BrainOrig");
            ok &= Patch(typeof(HotTubBase.ChangeSeat), "Run", Type.EmptyTypes, typeof(PcgHook), "SeatHook", "SeatOrig");
            ok &= Patch(typeof(HotTubBase.Relax), "DoFunExit", Type.EmptyTypes, typeof(PcgHook), "FunHook", "FunOrig");
            ok &= Patch(typeof(WatchAndReactFromSeat), "Run", Type.EmptyTypes, typeof(PcgWatchHook), "WatchHook", "WatchOrig");
            sPcgPatched = ok;
            TunedLog("kPostureCastGuard", ok, "posturecastguard hooks (EatHeldFood, Newspaper, RestoreBrainPower, hot tub ChangeSeat / Relax, WatchAndReactFromSeat)");
        }

        // True when the site takes EA's nearest branch (counts it in `slot`); false = EA's body.
        static bool PcgGo(Sim s, bool caseSeen, int slot)
        {
            if (!caseSeen) return false;
            try
            {
                int v = NpcLoopExitCore.Scope(true, s == null || IsPlayerSim(s), ShortcutOn("posturecastguard"), ShortcutOn("posturecastguardhh"));
                if (v == NpcLoopExitCore.kExempt) { PatchCounters()[kPcg + 5]++; return false; }
                if (v != NpcLoopExitCore.kGuard) return false;
                PatchCounters()[slot]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPcg + 6]++; return false; }
        }

        static bool PcgSeat(Sim s, IGameObject target)
        {
            Posture p = s != null ? s.Posture : null;
            return p != null && NpcLoopExitCore.SeatCase(p.Satisfies(CommodityKind.Sitting, target), p is SittingPosture);
        }

        public abstract class PcgHook : InteractionInstance
        {
            public bool EatHook()
            {
                Sim s = InstanceActor;
                if (!PcgGo(s, PcgSeat(s, Target), kPcg)) return EatOrig();
                if (Target != null && Target.Parent == s)  // EA's branch for food it cannot eat now (EatHeldFood.Run)
                    s.InteractionQueue.PushAsContinuation(CarrySystem.PutDownHeldObject.Singleton, Target, false, s.InheritedPriority(), true);
                return false;
            }
            public bool EatOrig() { return false; }  // receives EatHeldFood.Run

            public bool BrainHook()
            {
                Sim s = InstanceActor;
                Posture p = s != null ? s.Posture : null;
                bool seen = p != null && NpcLoopExitCore.BrainCase(p.Satisfies(CommodityKind.Relaxing, null), p.Satisfies(CommodityKind.Lounging, null),
                    p.Satisfies(CommodityKind.Sitting, null), p is SittingPosture);
                if (PcgGo(s, seen, kPcg + 2)) return false;
                return BrainOrig();
            }
            public bool BrainOrig() { return false; }  // receives AlienUtils.RestoreBrainPower.Run

            public bool SeatHook()
            {
                Sim s = InstanceActor;
                if (PcgGo(s, s != null && !(s.Posture is HotTubPosture), kPcg + 3)) return false;
                return SeatOrig();
            }
            public bool SeatOrig() { return false; }  // receives HotTubBase.ChangeSeat.Run

            public bool FunHook()
            {
                Sim s = InstanceActor;
                if (PcgGo(s, s != null && !(s.Posture is HotTubPosture), kPcg + 4)) return base.DoFunExit();
                return FunOrig();
            }
            public bool FunOrig() { return false; }  // receives HotTubBase.Relax.DoFunExit
        }

        public abstract class PcgWatchHook : WatchAndReactFromSeat
        {
            public bool WatchHook()
            {
                Sim s = Actor;
                if (s != null && s == sPcgfSim) PcgfAtRun(s);  // posturecastguard-force only: posture at Run noted (and, forced arms, broken)
                if (!PcgGo(s, s != null && !(s.Posture is SittingPosture), kPcg + 7))
                {
                    if (s == null || s != sPcgfSim) return WatchOrig();
                    // posturecastguard-force only (PostureCastGuardForce.cs): note what EA's body throws for the test Sim, rethrown as is
                    try { return WatchOrig(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sPcgfThrown = e.GetType().Name; throw; }
                }
                // EA's steps up to its wait, then EA's exit; the seated reaction is skipped (no seat to animate from)
                StandardEntry(false);
                BeginCommodityUpdates();
                DoLoop(ExitReason.Default);
                bool done = Actor.HasExitReason(ExitReason.Finished);
                if (done) Actor.RemoveExitReason(ExitReason.Finished);
                EndCommodityUpdates(done);
                StandardExit(false, false);
                return done;
            }
            public bool WatchOrig() { return false; }  // receives WatchAndReactFromSeat.Run
        }

        public class PcgPaperHook
        {
            public bool StartHook(bool inInventory, bool trySitting, Sim actor, StateMachineClient smc)
            {
                if (PcgGo(actor, PcgSeat(actor, (IGameObject)(object)this), kPcg + 1)) return false;
                return StartOrig(inInventory, trySitting, actor, smc);
            }
            public bool StartOrig(bool inInventory, bool trySitting, Sim actor, StateMachineClient smc) { return false; }  // receives Newspaper.StartUsingNewspaper
        }
    }
}
