using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.ChildrenObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // objfailmemo (tuning kObjFailMemo; docs/650). poolfailmemo (docs/645 §2) for any object: autonomy
    // keeps scoring an object a Sim cannot route to, so the same Sim re-picks it all day (OFF logs, phase-20261111..19:
    // Isla Paradiso ServingContainerGroup_GrabAServing on a Plate 1459 NoPath plans, Bridgeport GetInPool).
    // Record: RouteFailLog.RflPlan calls OfmPlan for each failed plan of a Sim follower (after the routefailprobe filter).
    // When the result is NoPath (16), NoDestinationSpecified (10) or DestinationPortalLocked (18) and the Sim's current
    // interaction targets a plain object, the (Sim, object) pair counts one failure per interaction instance (replans of
    // the same attempt count once). kObjFailMemoFails failures within kObjFailMemoWindowHours start a block of
    // kObjFailMemoHours sim-hours. A plan of the same Sim that succeeds towards the object (Route.DestObj)
    // clears the pair; so does a world load. Refuse: the autonomy candidate hook (AutRoomMemo.cs ArmPairHook on
    // Autonomy.CalculateScoreAndAddToCandidates, always patched) drops the pair from the scoring only while the search type
    // is Autonomy; pie menus, posture transitions, buff solves, social searches and pushed interactions never pass here,
    // so user-directed and pushed actions run EA's code. This is a per-Sim memo, unlike EA's per-object UpdateBlockTime
    // that autonomyinuseblock uses (that one blocks every Sim at once).
    // Left to others (counted [4125], never recorded): Sim targets (social routing), Terrain (MopPuddle is mopunreachable's;
    // GoHere, puddles), Lot (GoHome / visits; the trip shortcuts own them), GetInPool (poolfailmemo's, unchanged),
    // DisposeOutside / EmptyTrash (trashoutsidefallback's, docs/646 §2).
    // No household exemption (docs/1024): household and selected Sims are recorded and refused like any other (OfmExempt is
    // false), so the objfailmemohh motive-object filter below is never reached.
    // Rule: ObjFailMemoCore. Counters [4120] failures counted, [4121] pairs blocked, [4122] autonomous candidates refused,
    // [4123] exempt, [4124] errors, [4125] failures left to other switches. Log at each block, capped at 10 a minute.
    public static partial class Fixes
    {
        static readonly ObjFailMemoCore sOfm = new ObjFailMemoCore();

        // PR #3 comment 7666799662 item 4: called when a clouded lot paged in (CbPageIn). Both fail memos key by object id, and the
        // lot's objects come back under their old ids: pairs recorded before the lot left would refuse the new objects for up to
        // an hour. Forgetting only gives EA's own answer back (vanilla); household Sims are never in either memo.
        static void FailMemoPageIn(ulong lot)
        {
            if (sOfm.Count == 0 && sPfm.Count == 0) return;
            Dictionary<ulong, bool> objs = new Dictionary<ulong, bool>();
            int n = CloudedIc.LotCount(Lo(lot), Hi(lot));
            for (int i = 0; i < n; i++) objs[CloudedIc.LotObject(Lo(lot), Hi(lot), i)] = true;
            int a = sOfm.ForgetObjects(objs), b = sPfm.ForgetPools(objs);
            if (a + b > 0) DiagLine("failmemo: page-in lot=0x" + lot.ToString("X16") + " forgot objfailmemo " + a + " poolfailmemo " + b);
        }
        static readonly IdentitySerialCore sOfmInst = new IdentitySerialCore();  // the attempt key: a serial per instance, not its hash code
        static int sOfmMinute = -1, sOfmLogged;

        static void OfmLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sOfmMinute) { sOfmMinute = minute; sOfmLogged = 0; }
            if (sOfmLogged++ < 10) DiagLine("objfailmemo: " + s);
        }

        static bool OfmExempt(Sim s) { return false; }  // docs/1024: a memo applies to every Sim

        // objects another switch owns, or that hold far more than one interaction (Terrain, Lot)
        static bool OfmOwnedElsewhere(InteractionInstance ia, IGameObject t)
        {
            if (t is Sim || t is Terrain || t is Lot || ia is GetInPool) return true;
            // failed plans only, not a hot path; a mod's subclass is left to that switch too (docs/948 §2.1)
            return IaNamedOrSub(ia, "DisposeOutside", 5826) || IaNamedOrSub(ia, "EmptyTrash", 5826);  // trashoutsidefallback's (docs/646 §2)
        }

        // Motive objects a household Sim would never be blocked from if OfmExempt answered true. It answers false
        // (docs/1024), so this guard does not run now.
        static bool OfmHhMotiveObject(IGameObject t)
        {
            return t is Toilet || t is IShowerable || t is Bathtub || t is Sink || t is Fridge || t is Bed || t is Crib
                || t is HighChairBase || t is PottyChair;
        }

        static float OfmHours(float v, float dflt) { return v > 0f && v <= 1000f ? v : dflt; }

        // world load (Instantiator): the blocks name Sims and objects of the old world
        public static void ObjFailMemoWorldLoad() { sOfm.Clear(); }

        // from RflPlan (RouteFailLog.cs), a successful plan of a Sim follower
        static void OfmSuccess(ScriptCore.Route r, Sim sim, int kind)
        {
            if (sOfm.Count == 0) return;
            try
            {
                Vector3 spot;
                if (RfpSpot(sim, kind, out spot)) return;  // a probe says nothing about this Sim's route
                IGameObject t = r.DestObj as IGameObject;  // where this plan led, not the interaction's Target: it may be a second object
                if (t != null) sOfm.Forget(sim.ObjectId.Value, t.ObjectId.Value);
            }
            catch (Exception ex) { PatchCounters()[4124]++; OfmLog("error " + ex.GetType().Name); }
        }

        // from RflPlan (RouteFailLog.cs), failed plans of a Sim follower only
        static void OfmPlan(Sim sim, RoutePlanResult res)
        {
            if (!ObjFailMemoCore.Fails((int)res.mType)) return;
            bool on = ShortcutOn("objfailmemo"), hh = ShortcutOn("objfailmemohh");
            if (!on && !hh) { if (sOfm.Count != 0) sOfm.Clear(); return; }
            int[] c = PatchCounters();
            try
            {
                InteractionInstance ia = sim.CurrentInteraction;
                IGameObject t = ia != null ? ia.Target : null;
                if (t == null || t.ObjectId.Value == 0) return;
                if (OfmOwnedElsewhere(ia, t)) { c[4125]++; return; }
                bool player = OfmExempt(sim);
                bool exempt = HhSharedCore.Scope(true, true, player, on, hh) != HhSharedCore.kGo;
                if (player && !exempt)
                {
                    // objfailmemohh: a household Sim's failure counts only when it is structural and the object no motive needs
                    if (OfmHhMotiveObject(t)) { c[6862]++; return; }
                    if (!ObjFailMemoCore.HhCounts((int)res.mType, res.mBlockerType == RouteBlockerType.None)) { c[6861]++; return; }
                    c[6860]++;
                }
                float hours = OfmHours(Instantiator.kObjFailMemoHours, 1f);
                long window = SimClock.ConvertToTicks(OfmHours(Instantiator.kObjFailMemoWindowHours, 2f), TimeUnit.Hours);
                long block = SimClock.ConvertToTicks(hours, TimeUnit.Hours);
                int k = Instantiator.kObjFailMemoFails >= 1 && Instantiator.kObjFailMemoFails <= 100 ? Instantiator.kObjFailMemoFails : 2;
                int fails;
                int r = sOfm.Record(sim.ObjectId.Value, t.ObjectId.Value, exempt, (int)res.mType, sOfmInst.Of(ia),
                    SimClock.CurrentTicks, window, block, k, out fails);
                if (r == ObjFailMemoCore.kExempt) { c[4123]++; return; }
                if (r == ObjFailMemoCore.kCounted) { c[4120]++; return; }
                if (r != ObjFailMemoCore.kBlocked) return;
                c[4120]++;
                c[4121]++;
                if (player) c[6864]++;
                OfmLog(sim.FullName + " " + ia.GetType().Name + " on " + t.GetType().Name + " failed " + fails + " times (" + res.mType
                    + "), skipped for " + hours + " sim-h");
            }
            catch (Exception ex) { c[4124]++; OfmLog("error " + ex.GetType().Name); }
        }

        // from ArmPairHook (AutRoomMemo.cs) before EA scores the pair; true = leave the pair out of this autonomy search.
        // Cheap when nothing is blocked (one int read).
        static bool OfmRefuse(Autonomy a, InteractionObjectPair iop)
        {
            if (sOfm.BlockedCount == 0) return false;
            int[] c = PatchCounters();
            try
            {
                if (a == null || iop == null || a.CurrentSearchType != AutonomySearchType.Autonomy) return false;
                Sim sim = a.Actor;
                IGameObject t = iop.Target;
                if (sim == null || t == null) return false;
                long now = SimClock.CurrentTicks;
                ulong sid = sim.ObjectId.Value, oid = t.ObjectId.Value;
                // first ask without the exempt check (dictionary only); the Sim's scope is read for a blocked pair only
                if (sOfm.Test(sid, oid, true, false, now) != ObjFailMemoCore.kRefuse) return false;
                bool on = ShortcutOn("objfailmemo"), hh = ShortcutOn("objfailmemohh");
                if (!on && !hh) { sOfm.Clear(); return false; }
                bool player = OfmExempt(sim);
                if (HhSharedCore.Scope(true, true, player, on, hh) != HhSharedCore.kGo) { c[4123]++; return false; }
                c[4122]++;
                if (player) c[6863]++;
                return true;
            }
            catch (Exception ex) { c[4124]++; OfmLog("error " + ex.GetType().Name); return false; }
        }
    }
}
