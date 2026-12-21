using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firereplanmemo (NPCs) / firereplanmemohh (household, selected and unknown-scope Sims); both default off; docs/995.
    //
    // [verified, decompiled] FireSource.ReactToFire.Run creates a route, registers RoomReplan on RouteCallbackConditions.RoomChanged
    // and calls PlanToNearestFire: the nearest Fire on the FireSource's lot (else a Sim on fire), PlanToPointRadialRange 1.5-3 m
    // into the fire's room, and on failure a second PlanToPointRadialRange 0-3 m. When the fire's room is behind a door locked to
    // the Sim, both plans fail (10 NoDestination, then 18 PortalLocked), DoRoute fails at once (route-fail behaviour, exit
    // RouteFailed), Run returns false, and FireManager / FireSource push ReactToFire again.
    // [measured, run logs] 3,833 ReactToFire plans with result 18 / 10, up to 308 plans (164 routes) per Sim in one run; 1,770
    // routes planned exactly twice, 1 route more than twice: the repeats are new Runs, each paying both plans, and the
    // RoomChanged replan adds almost nothing (a failed route does not move the Sim). This hook covers both callers.
    //
    // Fix: a swap of ReactToFire.PlanToNearestFire(Route). After a real plan whose final result is PortalLocked, the Sim's row
    // keeps (FireSource, nearest fire, Sim lot and room, the door / fire generation, the result). The next call reuses that
    // failed result (Route.PlanResult = the saved result, no plan) only while FireReplanMemoCore.Decide says nothing changed;
    // otherwise EA's body plans. The lock is never bypassed and the reaction is never stopped: the route fails as EA's would,
    // DoHumanReactions / the pet branches go on exactly as after a planned failure (an emergency fire's in-place reaction never
    // used the route). Generation: DoorGen.cs's hooks (door locks and owners, privacy handlers, fire register / unregister,
    // household, role, service and IgnoreDoorLocks changes) bump sDgLocalGen whether or not the doorgen switch is on.
    // Counters: [6790] plans reused, [6791] real plans (switch on), [6792] locked rows recorded, [6793] rows dropped (a plan
    // that did not fail locked), [6794] would reuse (switch off), [6795] errors, [6796] real plans forced by the reuse
    // ceiling or age.
    public static partial class Fixes
    {
        static readonly int kSwFireReplanMemo = SwSlot("firereplanmemo"), kSwFireReplanMemoHh = SwSlot("firereplanmemohh");
        const float kFrmMaxAgeMin = 10f;
        static long sDgLocalGen;  // bumped by DoorGen.cs's hooks (door / lock / fire inputs), read here
        static readonly Dictionary<ulong, KeyValuePair<FireReplanMemoCore.Row, RoutePlanResult>> sFrm = new Dictionary<ulong, KeyValuePair<FireReplanMemoCore.Row, RoutePlanResult>>();
        static bool sFrmEvents;

        static void ApplyFireReplanMemo()
        {
            Patch(typeof(FireSource.ReactToFire), "PlanToNearestFire", new Type[] { typeof(Route) }, typeof(FireReplanHook), "PlanHook", "PlanOrig");
            if (sFrmEvents) return;
            sFrmEvents = true;
            World.OnWorldQuitEventHandler += delegate { sFrm.Clear(); };
            LotManager.ExitingBuildBuyMode += delegate { sFrm.Clear(); };
        }

        public class FireReplanHook
        {
            public IGameObject PlanHook(Route r)
            {
                // no switch gate before the detection: rows are recorded with both switches off too, so [6794] counts the reuses EA
                // re-plans (would). The detection is read-only and cheap (one lot query, one dictionary), on a non-hot path (a ReactToFire Run).
                int[] c = PatchCounters();
                Sim a = null;
                ulong src = 0, fireId = 0, lot = 0;
                int room = 0;
                bool on = false;
                try
                {
                    InteractionInstance ia = (InteractionInstance)(object)this;
                    a = ia.InstanceActor;
                    IGameObject t = ia.Target;
                    Lot tl = t != null ? t.LotCurrent : null;
                    if (a != null && t != null && tl != null && r != null)
                    {
                        src = t.ObjectId.Value;
                        Lot al = a.LotCurrent;
                        lot = al != null ? al.LotId : 0;
                        room = a.RoomId;
                        bool household = HouseholdExempt(a) || IsPlayerSim(a);
                        on = household ? SwOn(kSwFireReplanMemoHh) : SwOn(kSwFireReplanMemo);
                        KeyValuePair<FireReplanMemoCore.Row, RoutePlanResult> kv;
                        if (sFrm.TryGetValue(a.ObjectId.Value, out kv))
                        {
                            // EA's own pick of the nearest fire (Fires only; a Sim on fire leaves it to EA's body)
                            Fire f = GlobalFunctions.GetClosestObject(new List<Fire>(tl.GetObjects<Fire>()), a);
                            fireId = f != null ? f.ObjectId.Value : 0;
                            long now = SimClock.CurrentTicks;
                            int d = FireReplanMemoCore.Decide(kv.Key, true, src, fireId, lot, room, sDgLocalGen, now, SimClock.ConvertToTicks(kFrmMaxAgeMin, TimeUnit.Minutes));
                            if (d == FireReplanMemoCore.kReuse)
                            {
                                if (on)
                                {
                                    kv.Key.Skips++;
                                    r.PlanResult = kv.Value;  // EA's failed result: DoRoute fails exactly as after the plan
                                    c[6790]++;
                                    return f;
                                }
                                c[6794]++;
                            }
                            else if (kv.Key.Skips >= FireReplanMemoCore.kMaxSkips || now - kv.Key.At >= SimClock.ConvertToTicks(kFrmMaxAgeMin, TimeUnit.Minutes)) c[6796]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[6795]++; a = null; }
                IGameObject got = PlanOrig(r);
                if (a == null) return got;
                try
                {
                    if (on) c[6791]++;
                    ulong gotId = got != null && got is Fire ? got.ObjectId.Value : 0;
                    FireReplanMemoCore.Row row = FireReplanMemoCore.AfterPlan((int)r.PlanResult.mType, src, gotId, lot, room, sDgLocalGen, SimClock.CurrentTicks);
                    ulong sid = a.ObjectId.Value;
                    if (row != null)
                    {
                        if (sFrm.Count >= 256) sFrm.Clear();
                        sFrm[sid] = new KeyValuePair<FireReplanMemoCore.Row, RoutePlanResult>(row, r.PlanResult);
                        c[6792]++;
                    }
                    else if (sFrm.Remove(sid)) c[6793]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[6795]++; }
                return got;
            }
            public IGameObject PlanOrig(Route r) { return null; } // receives FireSource.ReactToFire.PlanToNearestFire's original body
        }
    }
}
