using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Fire, repoman and pool leftover leads (docs/2367): three EA bug fixes, each its own switch, off by default and
    // swapped only when the switch is True at load (ApplyTuned).
    //
    // firesvcnull (kFireSvcNull): FireSource+ReactToFire.DoHumanReactions computes "repoman" / "burglar" from Actor.Service
    //   at its start and, after the whole reaction, calls `FindServiceSituationInvolving(Actor) as RepomanSituation`
    //   (or BurglarSituation) and uses the result unguarded. A situation that ended during the reaction (its CleanUp
    //   clears Service) gives a NullReferenceException and a Sim reset. Fix: that throw, for an actor that had a repoman or
    //   burglar service at the start and has no service situation now, ends the reaction (false) instead; any other
    //   throw is rethrown. Counter [12790].
    // reporeschedfire (kRepoReschedFire): RepomanSituation+RepoWithRegularRouting.Init with a fire on the lot pushes a fire
    //   reaction only when the visit was not rescheduled; a rescheduled visit (mbRescheduledVisit) gets nothing and the
    //   repoman has no way out. Fix: that case leaves through EA's own SetStateToLeave. Counters [12791] left, [12792]
    //   would leave (off).
    // poolstraypet (kPoolStrayPet): GetOutOfPool.Run, for a pet in motive distress whose two place searches fail, falls
    //   back to World.LotGetPtInside(Actor.LotHome.LotId); a stray pet has no home and it throws. Fix: that throw, when
    //   every condition of EA's branch holds, finishes EA's rescue (fade, standing posture, teleport, fade in) to a point
    //   inside the current lot and returns false, as EA's run does after the rescue. Counter [12793].
    // Errors [12794]. Would-fix with the switch off (repro-1221): [16351] firesvcnull, [16352] poolstraypet. Check: tools/selftest/firepool.
    public static partial class Fixes
    {
        static readonly FieldInfo sFpRescheduled = typeof(RepomanSituation).GetField("mbRescheduledVisit", kInstAll);
        static readonly MethodInfo sFpLeave = typeof(RepomanSituation.RepoWithRegularRouting).GetMethod("SetStateToLeave", kInstAll);
        static readonly Type sFpPoolType = typeof(Pool).Assembly.GetType("Sims3.Gameplay.Pools.GetOutOfPool");

        static void ApplyFirePool()
        {
            if (Instantiator.kFireSvcNull)
                Patch(typeof(FireSource.ReactToFire), "DoHumanReactions", new Type[] { typeof(GameObject), typeof(Route) }, typeof(FpFireHook), "ReactHook", "ReactOrig");
            if (Instantiator.kRepoReschedFire && sFpRescheduled != null && sFpLeave != null)
                Patch(typeof(RepomanSituation.RepoWithRegularRouting), "Init", new Type[] { typeof(RepomanSituation) }, typeof(FpRepoHook), "InitHook", "InitOrig");
            if (Instantiator.kPoolStrayPet && sFpPoolType != null)
                Patch(sFpPoolType, "Run", Type.EmptyTypes, typeof(FpPoolHook), "RunHook", "RunOrig");
        }

        public class FpFireHook
        {
            public bool ReactHook(GameObject nearestObjectOnFire, Route r)
            {
                object self = this;
                Sim actor = ((InteractionInstance)self).InstanceActor;
                bool had = actor != null && actor.Service != null && (actor.Service.ServiceType == ServiceType.Repoman || actor.Service.ServiceType == ServiceType.Burglar);
                try
                {
                    return ReactOrig(nearestObjectOnFire, r);
                }
                catch (NullReferenceException)
                {
                    bool hasSit = ServiceSituation.FindServiceSituationInvolving(actor) != null;
                    if (!FirePoolCore.SwallowFireThrow(ShortcutOn("firesvcnull"), had, hasSit))
                    {
                        if (FirePoolCore.SwallowFireThrow(true, had, hasSit)) PatchCounters()[16351]++;  // would-fix (switch off): EA's throw kept
                        throw;
                    }
                    PatchCounters()[12790]++;
                    return false;
                }
            }
            public bool ReactOrig(GameObject nearestObjectOnFire, Route r) { return false; } // FireSource+ReactToFire.DoHumanReactions
        }

        public class FpRepoHook
        {
            public void InitHook(RepomanSituation parent)
            {
                int d = 0;
                try
                {
                    d = FirePoolCore.RepoInit(ShortcutOn("reporeschedfire"), parent != null && parent.Lot != null && !parent.Lot.FireManager.NoFire,
                        parent != null && (bool)sFpRescheduled.GetValue(parent));
                }
                catch (Exception) { PatchCounters()[12794]++; }
                if (d == 1)
                {
                    PatchCounters()[12791]++;
                    object self = this;
                    ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), self, sFpLeave))();  // not Invoke: ServiceFix.cs hooks it
                    return;
                }
                if (d == 2) PatchCounters()[12792]++;
                InitOrig(parent);
            }
            public void InitOrig(RepomanSituation parent) { } // RepomanSituation+RepoWithRegularRouting.Init
        }

        public class FpPoolHook
        {
            public bool RunHook()
            {
                object self = this;
                Sim actor = ((InteractionInstance)self).InstanceActor;
                try
                {
                    return RunOrig();
                }
                catch (NullReferenceException)
                {
                    Lot lot = actor == null ? null : actor.LotCurrent;
                    if (actor == null) throw;
                    bool pet = actor.IsPet, stray = actor.LotHome == null, swim = actor.Posture is SwimmingInPool,
                        distress = actor.Motives != null && actor.Motives.InMotiveDistress, onLot = lot != null && !lot.IsWorldLot;
                    if (!FirePoolCore.PoolRescue(ShortcutOn("poolstraypet"), pet, stray, swim, distress, onLot))
                    {
                        if (FirePoolCore.PoolRescue(true, pet, stray, swim, distress, onLot)) PatchCounters()[16352]++;  // would-fix (switch off): EA's throw kept
                        throw;
                    }
                    PatchCounters()[12793]++;
                    Vector3 position = World.LotGetPtInside(lot.LotId);
                    actor.FadeOut();
                    if (actor.BridgeOrigin != null)
                    {
                        actor.BridgeOrigin.MakeRequest();
                        actor.Posture.CurrentStateMachine.RequestState("x", "Exit");
                    }
                    actor.Posture = actor.Standing;
                    Terrain.Teleport(actor, position);
                    actor.FadeIn(true);
                    return false;
                }
            }
            public bool RunOrig() { return false; } // Sims3.Gameplay.Pools.GetOutOfPool.Run
        }
    }
}
