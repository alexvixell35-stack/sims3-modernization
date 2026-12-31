using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/416: in-play re-cloud trigger, kCloudedRecloudAuto (default on in the clouding line, needs kCloudedRecloud). Every
    // RecloudTriggerCore.kScanS one scan of the loaded lots; the idle, far, unseen lot farthest from the household is handed to the
    // re-cloud job as "recloud:<id>" (CloudedRecloud.cs RcStep), the same op the harness and the save-complete path use: the frozen
    // sliced page-out (docs/399, docs/370 §114) with every never-re-cloud rule (RecloudDecide, object refusals, ClearArea de-sim of
    // non-household Sims). Household lots, the active lot, the selected Sim's lot, a lot with a household-scope Sim on it and unknown
    // scope (FarLotExempt) are never candidates; household-scope Sims and their route ends are the distance anchors.
    // Counters 6265-6270: scans, starts, outs, refused, cooldown waits, starts under memory pressure. 6279-6283 (docs/416 §5): max us of
    // one step of a trigger round, max us of one step of a job the trigger queued, pre-check refusals, starts only the memory-tight idle
    // made ready, scans while memory was tight; 6284: a triggered job's sliced walk found stale at a check (no page-out, retry).
    // Stutter (docs/416 §5): a round is sliced, RecloudTriggerCore.kSliceUs of sim-thread time per step: the lot scan, then the household
    // reference walk and each household-scope routing Sim's walk (RcReacher, the page-out's own walks), then one ready lot per step is
    // pre-checked with the page-out's refusal rules, read-only (RtPreRefusal). Only a lot that passes is queued; the job re-checks all.
    // NPC homes (kCloudedRecloudHomes, default on since 1224, docs/416 sec. 6): only a home with no Sim on it and none heading there (RtNpcHold);
    // the trigger de-sims nobody. The page-out's home gate (Cb2HomeGate) and the live scan's own rule are asked before the job starts.
    public static partial class Fixes
    {
        const int kRt = 6265, kRt2 = 6279;
        static bool sRtHarnessOff, sRtNow;
        static long sRtNextScan, sRtFirst, sRtHarnessAt = long.MinValue;
        static ulong sRtPending, sRtProbeLot;   // sRtProbeLot: test only (stale-probe)
        static string sRtLast = "none";
        static readonly Dictionary<ulong, long> sRtBusyAt = new Dictionary<ulong, long>();     // lot -> last scan it was busy / skipped (us)
        static readonly Dictionary<ulong, long> sRtCoolUntil = new Dictionary<ulong, long>();  // lot -> not asked again before (us)
        static readonly Dictionary<ulong, int> sRtPhTries = new Dictionary<ulong, int>();   // lot -> placeholder retries in a row

        // one trigger round (scan -> walks -> facts -> one pre-check per step); null between rounds
        // per lot, this world: triggered outs (Outs: the last kMaxOutsHour, us), page-ins after them, time of the last page-in of any cause
        sealed class RtLot { public List<long> Outs = new List<long>(); public int N, In; public long InAt = long.MinValue, OutAt; public bool Out, Home; }
        static readonly Dictionary<ulong, RtLot> sRtLots = new Dictionary<ulong, RtLot>();
        static int sRtHomeOuts, sRtIns, sRtLiveWait, sRtCapped;
        static RtLot RtOf(ulong id) { RtLot l; if (!sRtLots.TryGetValue(id, out l)) sRtLots[id] = l = new RtLot(); return l; }

        // CbPageIn, success: any cause (arrival, preload ring, scan, harness)
        static void RtIn(ulong id, string why)
        {
            RtLot l = RtOf(id); long now = CbNowUs();
            l.InAt = now;
            if (!l.Out) return;
            l.Out = false; l.In++; sRtIns++;
            DiagLine("recloud-auto: in lot=0x" + id.ToString("X16") + " home=" + (l.Home ? 1 : 0) + " n-out=" + l.N + " n-in=" + l.In + " out-s=" + (now - l.OutAt) / 1000000 + " why=" + why);
        }

        sealed class RtRound
        {
            public bool Force, Tight; public ulong UnitHb;   // a unit's houseboat lot once it passed the pre-check
            public List<Lot> Lots; public int At;
            public List<Vector3> Anchors; public Vector3 Cam, Eye;
            public List<ulong> Ids = new List<ulong>(); public List<int> Vs = new List<int>(); public List<float> Ds = new List<float>(); public List<double> Idles = new List<double>();
            public List<int> Order;   // ready lots, farthest first; set when the scan ends
            public List<RcReacher> Walks; public int W; public bool Complete = true;
            public Dictionary<object, bool> House, Route;
            public Sim[] Sims; public Dictionary<ulong, bool> Refs, ScriptRefs; public bool RefsKnown, ScriptKnown;
            public int Next;
            public RtMovers Movers;
            public bool Cancelled;   // this round sent an NPC cancel: no second lot gets one
            public List<Sim> Census; public bool NoScript;   // docs/12387 visitor counter: these holders left out, no cancel, no NPC pass
        }
        static RtRound sRtRound;

        // switch cloudedrecloudauto (tuning kCloudedRecloudAuto; the harness sets it off for every job that does not test the trigger)
        static bool RtOn() { return ShortcutOn("cloudedrecloudauto") && !sRtHarnessOff && RecloudOn(); }

        // NPC homes: own switch cloudedrecloudhomes; unloaddesim is the rule that lifts a home at the page-out and keeps it out
        static bool RtCrossOn() { return RtOn() && ShortcutOn("cloudedrecloudroutecross"); }
        // cloudedrecloudroutesample (docs/416 sec. 9): the real line of a Sim's route (household too since 2026-12-25), read only where the length rule would hold it
        static readonly Dictionary<object, RecloudTriggerCore.Sampled> sRtSamples = new Dictionary<object, RecloudTriggerCore.Sampled>(new RcByRef());   // RtScan and RtReset clear
        static FieldInfo sRtActions;   // RoutingComponent.mRouteActions (private List<RouteAction>); not there = fallback
        static System.Collections.IList RtActions(RoutingComponent rc)
        {
            if (sRtActions == null) sRtActions = typeof(RoutingComponent).GetField("mRouteActions", BindingFlags.Instance | BindingFlags.NonPublic);
            return sRtActions == null ? null : sRtActions.GetValue(rc) as System.Collections.IList;
        }
        static string RtSampled(RtMover x, RecloudTriggerCore.RoutePath path, float[] box)
        {
            long t0 = CbNowUs();
            Route r = (Route)path.Route;
            RecloudTriggerCore.Sampled s;
            if (!sRtSamples.TryGetValue(r, out s))
            {
                RtMover m = x; RecloudTriggerCore.RoutePath p = path;   // block locals: capturing a parameter would allocate the closure on a hit too
                s = RecloudTriggerCore.SampleOnce(sRtSamples, r, delegate { return RtFacts(m, p); });
            }
            int how; string why = RecloudTriggerCore.SampledHolds(s, box, out how);
            if (!sRtNoCount) PatchCounters()[CloudedLimits.kCtrRtSample + how]++;
            if (why == null && MgLogOn()) DiagLine("recloud-auto: rt-sample released sim=" + x.S.ObjectId.Value + " len=" + (int)path.Len + " samples=" + s.Pts.Length / 2 + RtIds(x.S));
            long us = CbNowUs() - t0;
            sRtWalkUs += us;
            if (!sRtNoCount) { sRtSmpUs += us; if (why != null) sRtSmpHolds++; }
            return why;
        }
        // what sampling cost in the scan that just ended (docs/416): a new maximum, else at most once a minute
        static long sRtSmpUs, sRtSmpMax, sRtSmpAt;
        static int sRtSmpHolds;
        static void RtSmpFlush(long now)
        {
            if (sRtSamples.Count > 0 && (sRtSmpUs > sRtSmpMax || now - sRtSmpAt >= 60000000L))
            {
                sRtSmpMax = Math.Max(sRtSmpMax, sRtSmpUs); sRtSmpAt = now;
                DiagLine("recloud-auto: rt-sample cost us=" + sRtSmpUs + " routes=" + sRtSamples.Count + " holds=" + sRtSmpHolds + " max-us=" + sRtSmpMax);
            }
            sRtSmpUs = 0; sRtSmpHolds = 0;
        }
        static RecloudTriggerCore.SampleFacts RtFacts(RtMover x, RecloudTriggerCore.RoutePath path)
        {
            Route r = (Route)path.Route;
            RecloudTriggerCore.SampleFacts f = new RecloudTriggerCore.SampleFacts();
            RoutingComponent rc = x.S.SimRoutingComponent;
            if ((rc == null || !rc.IsRouting || rc.GetCurrentRoute() != r) && x.V != null) rc = x.V.RoutingComponent;
            System.Collections.IList acts = rc == null ? null : RtActions(rc);
            FollowRouteAction walk = acts == null || acts.Count == 0 ? null : acts[0] as FollowRouteAction;
            f.FirstAction = walk != null && RecloudTriggerCore.OnlyAction(acts.Count, walk.RouteToBeFollowed, r);
            f.Drive = RtDriveOwn(x, rc, acts, r);
            if (f.Drive != null || !f.FirstAction) return f;
            f.Planned = r.PlanResult.Succeeded();
            f.NotLoop = !r.IsLoop();
            uint n = r.GetNumPaths();
            f.Paths = (int)n;
            // a spiral stair's line is not proven to follow its samples: any sign of one, or a portal object that cannot be resolved, falls back
            InteractionInstance ia = x.S.InteractionQueue == null ? null : x.S.InteractionQueue.GetCurrentInteraction();
            f.NoSpiral = !(x.S.Posture != null && x.S.Posture.Container is StaircaseSpiral) && !(ia != null && ia.Target is StaircaseSpiral);
            f.LegsReadable = true;
            for (uint i = 0; i < n; i++)
            {
                uint type = (uint)r.GetPathData(i).PathType;
                object o = GameObject.GetObject(r.GetPathData(i).ObjectId);
                if (o is StaircaseSpiral) f.NoSpiral = false;
                else if (o == null && (type == 0x50660D52u || type == 0x443F45CEu)) f.LegsReadable = false;   // PortalPath, PortalTraversalPath
            }
            f.Len = r.GetRouteLength();
            f.Left = r.GetDistanceRemaining();
            Vector3 d;
            if (r.GetDestPoint(out d) && d != Vector3.Invalid) { f.DestX = d.x; f.DestZ = d.z; }
            List<float> ends = new List<float>(path.Seg);
            foreach (Vector3 e in x.Dests) { ends.Add(e.x); ends.Add(e.z); }
            f.Ends = ends.ToArray();
            f.At = delegate(float dist, out float px, out float pz, ref int node)
            {
                Vector3 up = Vector3.Invalid;
                Vector3 p = r.GetPointAtDistanceOnRoute(dist, ref up, ref node);
                px = p.x; pz = p.z;
                return p != Vector3.Invalid;
            };
            return f;
        }

        static bool RtSampleOn() { return RtCrossOn() && ShortcutOn("cloudedrecloudroutesample"); }
        static bool RtHomesOn() { return RtOn() && ShortcutOn("cloudedrecloudhomes") && UdOn() && OhOn() && sUdInstOk && sCaGuardOk; }

        // the distances in use, read live at every use: the player can change the Lot LOD distance (the camera ring) in mid-game.
        // sRtDist = last value logged per world ([0] household, [1] camera): one line when a setting is raised or replaced, again when the value changes
        static readonly float[] sRtDist = new float[2];
        static float RtOutM() { return RtDistM(0, Instantiator.kCloudedRecloudDistance, RecloudTriggerCore.kOutM, RecloudTriggerCore.RingM(kCldFarM)); }
        static float RtCamM() { return RtDistM(1, Instantiator.kCloudedRecloudCamDistance, RecloudTriggerCore.kCamOutM, RecloudTriggerCore.CamRingM(kCldFarM, CldCamNearM())); }
        static float RtDistM(int i, float set, float def, float ring)
        {
            float m = RecloudTriggerCore.DistM(set, def, ring);
            if (sRvQuiet) return m;   // docs/12387: the visitor counter notes and logs no distance
            if (m != set && m != sRtDist[i]) DiagLine("recloud-auto: distance " + (i == 0 ? "household" : "camera") + " set=" + set + " used=" + (int)m + " page-in ring=" + (int)ring);
            sRtDist[i] = m;
            return m;
        }
        static string RtDistText() { return " out-m=" + (int)RtOutM() + " cam-m=" + (int)RtCamM(); }

        // RcWorldLoaded: a new world forgets every clock (a re-entered lot starts idle from its first scan)
        static void RtReset() { sRtSum.Clear(); sRtSkip.Clear(); sRtSumAt = 0; sRtBusyAt.Clear(); sRtCoolUntil.Clear(); sRtPhTries.Clear(); sRtLots.Clear(); sRtSamples.Clear(); sRtSmpUs = sRtSmpMax = sRtSmpAt = 0; sRtSmpHolds = 0; sRtDist[0] = sRtDist[1] = 0; sRtPending = 0; sRtFresh = null; sRtNextScan = 0; sRtNow = false; sRtLast = "none"; sRtRound = null; RvReset(); }

        static void RtMax(int slot, long us)
        {
            int[] c = PatchCounters(); int v = us > int.MaxValue ? int.MaxValue : (int)us;
            if (v > c[slot])
            {
                c[slot] = v;
                // names the step behind a new maximum over the 2 ms target
                if (v >= 2 * RecloudTriggerCore.kSliceUs) DiagLine("recloud-auto: step max us=" + v + " at=" + (slot == kRt2 ? sRtPhase : sRcSlice != null ? "job-drop" : "job") + " route-walk-us=" + sRtWalkUs + " scan-us=" + sRtScanUs);
            }
            sRtWalkUs = 0; sRtScanUs = 0;
        }
        static string sRtPhase = "";   // the part of the round this step runs
        static long sRtWalkUs;         // of this step: the unsliced walks of routes without a readable end (RtRouteTo)
        static long sRtScanUs;         // of this step: RtScan, one unsliced step (measured only, not sliced yet)
        static string RtPhase()
        {
            RtRound p = sRtRound;
            return sRtPending != 0 ? "after" : p == null ? "begin" : p.Order == null ? "scan" : p.W < p.Walks.Count ? "walk" : p.Sims == null ? "refs" : p.Movers == null ? "groups" : "check";
        }

        // docs/416 §5: a job the trigger queued (sRtPending) runs its F steps, its sliced walk and its drop slices at kSliceUs per sim step
        static ulong sRtPendingHb;   // the houseboat lot of a queued unit op (sRtPending is its port lot)
        static bool RtOurs(ulong id) { return id != 0 && (sRtPending == id || sRtPendingHb == id); }
        static string RtOp(ulong id, bool unit) { return (unit ? "recloud-unit:0x" : "recloud:0x") + id.ToString("X16"); }
        static long RtBudget(ulong id, long us) { return RtOurs(id) ? RecloudTriggerCore.kSliceUs : us; }

        // CbStep around RcStep while a job of ours is pending: the job's own sim-thread cost per step (counter 6280)
        static void RtJobCost(long us) { RtMax(kRt2 + 1, us); }

        static bool RtGate(long now, bool force)
        {
            bool live = GameStates.IsLiveState && !GameStates.IsCasState && !GameStates.IsBuildBuyLikeState && !GameStates.IsEditTownState;
            bool busy = sRcJob != null || sRcSlice != null || sFpoIt != null || sFpoId != 0;
            double ago = force || sRtHarnessAt == long.MinValue ? double.MaxValue : (now - sRtHarnessAt) / 1e6;
            bool known = Household.ActiveHousehold != null && Sim.ActiveActor != null;
            return RecloudTriggerCore.Runs(true, live, RcPaused(), sSaveBarrier || SaveInProgress(), busy, sRcDamaged, known, ago);
        }

        // CbStep, right after RcStep (so a job of ours that ended this step is read before anything else can start one)
        static void RtStep()
        {
            TkpTick();   // docs/370 §242: one capped token / seen-set prune step (cloudedtokenprune; off: one bool)
            long t0 = CbNowUs();
            sRtPhase = RtPhase();
            try { RtStepBody(t0); }
            catch (Exception x) { sRtRound = null; sRtLast = "round threw " + x.GetType().Name; DiagLine("recloud-auto: " + sRtLast); }
            finally { RtMax(kRt2, CbNowUs() - t0); }
        }

        static void RtStepBody(long now)
        {
            if (sRtPending != 0) { if (sRcJob != null) return; RtAfter(); }
            if (!RtOn()) { sRtRound = null; return; }
            RtSumStep(now);
            int[] c = PatchCounters();
            RtRound p = sRtRound;
            if (p == null)
            {
                if (now < sRtNextScan && !sRtNow) return;
                sRtNextScan = now + (long)(RecloudTriggerCore.kScanS * 1e6);
                bool force = sRtNow; sRtNow = false;
                if (!RtGate(now, force)) return;
                c[kRt]++;
                List<Vector3> anchors = RtAnchors();
                if (anchors == null) return;   // a household-scope Sim without a readable position: unknown, nothing re-clouds
                p = new RtRound(); p.Force = force; p.Tight = HpTight(); p.Anchors = anchors;
                if (p.Tight) c[kRt2 + 4]++;
                p.Cam = CameraController.GetTarget(); p.Eye = CameraController.GetPosition();
                p.Lots = new List<Lot>(); foreach (Lot l in LotManager.AllLots) p.Lots.Add(l);
                sRtRound = p;
                return;   // the scan runs from the next step
            }
            if (!RtGate(now, p.Force)) { sRtRound = null; return; }   // a save, pause, job or harness op came in: the round is dropped
            long until = now + RecloudTriggerCore.kSliceUs;
            if (p.Order == null) { RtScanSlice(p, now, until); return; }
            if (p.W < p.Walks.Count)
            {
                int st;
                try { st = p.Walks[p.W].Step(until); } catch (Exception) { st = 0; }
                if (st < 0) return;
                if (st == 0) p.Complete = false;   // past the cap or unreadable: unknown
                p.W++;
                return;
            }
            if (!p.Complete) { c[kRt2 + 2]++; RtEnd("pre-check: a household walk hit its cap (unknown scope), no lot this round"); return; }
            if (p.Sims == null)
            {
                p.Sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                RkScanBegin();   // docs/1003: as CbScan
                try { p.Refs = CldSimRefs(p.Sims, out p.RefsKnown); } finally { sRkScan = null; }
                p.ScriptRefs = CldScriptRefs(out p.ScriptKnown);
                return;
            }
            if (p.Movers == null) { p.Movers = RtScan(p.Sims); return; }
            if (p.Next >= p.Order.Count) { RtEnd("pre-check: every ready lot refused"); return; }
            int i = p.Order[p.Next];
            ulong id = p.Ids[i];
            string why;
            try { why = RtPreRefusal(p, id); }
            catch (Exception x) { why = "check threw " + x.GetType().Name + " (unknown scope)"; }
            if (why == kRtMore) return;   // the same lot goes on in the next step
            p.Next++;
            if (why != null)
            {
                why = RecloudCore.PlaceholderCap(why, sRtPhTries, id);
                c[kRt2 + 2]++;
                sRtCoolUntil[id] = now + (long)(RecloudTriggerCore.CooldownS(why.EndsWith("(retry)") ? 2 : 1) * 1e6);
                sRtLast = "pre-refused lot=0x" + id.ToString("X16") + " " + why;
                DiagLine("recloud-auto: " + sRtLast);
                RtSumAdd(why, id);
                UhRefused(id, "refused: " + why, false);   // takes kept by an earlier "(retry)" answer
                return;
            }
            sRtRound = null;
            sRtPending = id; sRtFirst = now; sRtPendingHb = p.UnitHb;
            c[kRt + 1]++; if (p.Tight) c[kRt + 5]++;
            if (RecloudTriggerCore.TightEarly(p.Tight, p.Force, p.Idles[i])) c[kRt2 + 3]++;
            // the harness begin's own state (RcHarnessOp "recloud:"), without the harness answer: RcStep runs it from the next step
            RcBegin(RtOp(id, p.UnitHb != 0));
            sRtLast = "start lot=0x" + id.ToString("X16") + " d-m=" + (p.Ds[i] == float.MaxValue ? -1 : (int)p.Ds[i]) + " idle-s=" + (p.Force ? "now" : ((int)p.Idles[i]).ToString()) + " tight=" + (p.Tight ? 1 : 0) + RtDistText();
            DiagLine("recloud-auto: " + sRtLast);
        }

        static void RtEnd(string why) { sRtRound = null; sRtLast = why; DiagLine("recloud-auto: " + why); }

        // the lot scan, kSliceUs per step; at its end the ready lots are ranked and the household walks are set up
        static void RtScanSlice(RtRound p, long now, long until)
        {
            int[] c = PatchCounters();
            Household ah = Household.ActiveHousehold;
            bool homes = RtHomesOn(), gated = false;
            float outM = RtOutM(), camM = RtCamM();
            while (p.At < p.Lots.Count)
            {
                if ((gated || (p.At & 3) == 0) && p.At > 0 && CbNowUs() >= until) return;
                Lot lot = p.Lots[p.At++];
                if (lot == null) continue;
                int v; float dA = float.MaxValue; double idle = 0; ulong id = 0;
                try
                {
                    if (lot.HasBeenDestroyed || lot.IsWorldLot) continue;
                    id = lot.LotId;
                    bool clouded = CbIndex(id) >= 0 || RcIsOut(id);
                    bool exempt = FarLotExempt(lot);
                    bool home = lot.Household != null, npcHome = home && !homes;   // the active home is exempt
                    foreach (Vector3 a in p.Anchors) dA = Math.Min(dA, CldDist(a, lot));
                    bool occupied = false;
                    bool held = PlHeld(id) || sCbChecks.Exists(ck => ck.Id == id) || CbEnsureHeld(id);
                    bool far = RecloudTriggerCore.Far(dA, CldDist(p.Cam, lot), CldDist(p.Eye, lot), outM, camM);
                    bool seen = far && !exempt && !npcHome && !clouded && !held && RtSeen(lot);   // the camera is asked only for the rest
                    long at; if (!sRtBusyAt.TryGetValue(id, out at)) { at = now; sRtBusyAt[id] = now; }
                    long cool; sRtCoolUntil.TryGetValue(id, out cool);
                    idle = p.Force ? double.MaxValue : (now - at) / 1e6;
                    RtLot rl; double live = 0, cap = 0;
                    if (sRtLots.TryGetValue(id, out rl))
                    {
                        if (rl.InAt != long.MinValue) live = RecloudTriggerCore.LiveLeftS((now - rl.InAt) / 1e6, p.Force);
                        cap = RecloudTriggerCore.CapLeftS(rl.Outs, now);
                    }
                    v = RecloudTriggerCore.Verdict(exempt, npcHome, clouded, held, seen, far, idle, p.Tight, Math.Max((cool - now) / 1e6, Math.Max(live, cap)));
                    if (v == RecloudTriggerCore.kWait && live > 0) sRtLiveWait++;
                    if (v == RecloudTriggerCore.kWait && cap > 0) sRtCapped++;
                    if (v == RecloudTriggerCore.kWait && cool > now) c[kRt + 4]++;
                    if (v == RecloudTriggerCore.kReady && lot.GetSimsCount() != 0)   // an occupied lot costs no household walk
                    {
                        gated = true;   // reads the Sims inside rabbit holes
                        if (RtOccupied(lot)) { v = RecloudTriggerCore.kWait; occupied = true; }
                    }
                    if (v == RecloudTriggerCore.kReady && home)
                    {
                        gated = true;   // the gate walks the lot's objects: the clock is read before the next lot
                        if (ah == null || Cb2HomeGate(lot, CloudedCore.kCloudable, ah) != CloudedCore.kCloudable) v = RecloudTriggerCore.kSkip;
                    }
                    if (homes && RtSkipAdd(RecloudTriggerCore.SkipCause(v, exempt, npcHome, clouded, held, seen, far, occupied), id, lot)) gated = true;
                }
                catch (Exception) { v = RecloudTriggerCore.kSkip; }   // an unreadable lot is never a candidate
                if (id == 0) continue;
                if (v == RecloudTriggerCore.kBusy || v == RecloudTriggerCore.kSkip) sRtBusyAt[id] = now;
                p.Ids.Add(id); p.Vs.Add(v); p.Ds.Add(dA); p.Idles.Add(idle);
            }
            p.Order = RecloudTriggerCore.Rank(p.Vs, p.Ds);
            Household hh = Household.ActiveHousehold;
            if (p.Order.Count == 0 || hh == null) { sRtRound = null; return; }
            RtWalks(p, hh);
        }

        static void RtWalks(RtRound p, Household hh)
        {
            // the page-out's own walks (RcHouseLots, RcRouteLots), household side only: NPC routes never refuse (the job cancels them)
            p.House = new Dictionary<object, bool>(new RcByRef()); p.Route = new Dictionary<object, bool>(new RcByRef());
            p.Walks = new List<RcReacher>();
            List<object> roots = new List<object>();
            roots.Add(hh);
            foreach (Sim sim in hh.AllActors) if (sim != null) roots.Add(sim);
            foreach (SimDescription d in hh.AllSimDescriptions) if (d != null) roots.Add(d);
            p.Walks.Add(new RcReacher(roots, 6, 60000, false, p.House));
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !UdPlayer(s)) continue;
                SimRoutingComponent rc = s.SimRoutingComponent;
                if (rc == null) { p.Complete = false; continue; }   // unknown scope
                if (!rc.IsRouting) continue;
                List<object> r = new List<object>();
                r.Add(rc); if (s.InteractionQueue != null) r.Add(s.InteractionQueue);
                p.Walks.Add(new RcReacher(r, 5, 5000, true, p.Route));
            }
        }

        // the page-out's refusal rules on one lot, read-only (RcOutIter gates + RcFacts + RecloudDecide + the §167 held check), with
        // the walks of this round. null = queue it. Left to the job: per-object refusals of the census (RcObjectsRefusal past the
        // festival rule) and objects in use (the frozen op cancels users first).
        static string RtPreRefusal(RtRound p, ulong id)
        {
            ulong was = p.UnitHb; p.UnitHb = 0;
            Lot port = LotManager.GetLot(id);
            Gangway g = null; Houseboat hull = null; Lot hb = null; string gate = null;
            if (port != null && RcUnitsOn() && port.IsPortLot()) gate = RcUnitGate(port, out g, out hull, out hb);
            if (hull == null) return RtLotRefusal(p, id);   // no boat here (a houseboat lot itself is refused by the houseboat rule)
            if (gate != null) return "unit: " + gate;
            if (hb == null) return "unit: no houseboat lot";
            if (CbIndex(hb.LotId) >= 0 || RcIsOut(hb.LotId)) return "unit: houseboat lot clouded already";
            float dA = float.MaxValue;
            foreach (Vector3 a in p.Anchors) dA = Math.Min(dA, CldDist(a, hb));
            if (!RecloudTriggerCore.Far(dA, CldDist(p.Cam, hb), CldDist(p.Eye, hb), RtOutM(), RtCamM()) || RtSeen(hb)) return "unit: houseboat near or in view";
            sRcUnitHb = hb.LotId; sRcUnitPort = id; sHbObj[g.ObjectId] = true; sHbObj[hull.ObjectId] = true;
            try
            {
                // one member per step (RtNpcHold keeps its slice per lot): the houseboat lot, then the port lot
                if (was != hb.LotId)
                {
                    string h = RtLotRefusal(p, hb.LotId);
                    if (h == null) { p.UnitHb = hb.LotId; return kRtMore; }
                    return h == kRtMore ? h : "unit houseboat: " + h;
                }
                string why = RtLotRefusal(p, id);
                if (why == null || why == kRtMore) p.UnitHb = was;
                return why;
            }
            finally { sRcUnitHb = sRcUnitPort = 0; sHbObj.Remove(g.ObjectId); sHbObj.Remove(hull.ObjectId); }
        }

        static string RtLotRefusal(RtRound p, ulong id)
        {
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return "lot gone";
            if (CbIndex(id) >= 0 || RcIsOut(id)) return "clouded already";
            if (CloudedIc.Carry(22, Lo(id), Hi(id)) == 1) return "marked: its older page is the last good copy";   // before any de-sim or route cancel
            if (sCbChecks.Exists(ck => ck.Id == id)) return "page-in check in flight";
            if (CbEnsureHeld(id)) return "objects not started (ensure held)";   // docs/370 sec. 233: stays loaded
            string spi = SpiRecloudRefusal(id); if (spi != null) return spi;
            if (PlHeld(id)) return "held by the preload ring";
            if (FarLotExempt(lot)) return "exempt (household scope)";
            string fest = RcFestivalRefusal(lot); if (fest != null) return fest;
            Household hh = Household.ActiveHousehold; Sim selected = Sim.ActiveActor;
            if (hh == null || selected == null) return "unknown scope";
            bool home = lot.Household != null;
            if (home)
            {
                if (!RtHomesOn() && sRcUnitHb != id) return "home: switch off";   // an NPC houseboat goes with its unit (cloudedrecloudunits)
                int hg = Cb2HomeGate(lot, CloudedCore.kCloudable, hh);
                if (hg != CloudedCore.kCloudable) return "home: " + CloudedCore.Name(hg);
                if (RkExemptSimOn(lot)) return "home: a household-scope Sim lives there (unknown counts)";
            }
            CloudedCore.LotFacts f = new CloudedCore.LotFacts();
            RkScanBegin();   // docs/1003: as CbScan
            try { CldFacts(f, lot, hh, LotManager.ActiveLot, CameraController.GetTarget(), p.Sims, p.Refs, p.RefsKnown, GameUtils.IsFutureWorld()); }
            finally { sRkScan = null; }
            if (p.Census != null) f.SimsOn = CloudedCore.kNo;   // docs/12387: every Sim on the lot is a holder the counter leaves out
            if (f.WorldLot != CloudedCore.kNo) return "world lot";
            if (sRcUnitHb == id) f.Houseboat = CloudedCore.kNo;   // as the unit op (docs/370 §78.2)
            if (p.NoScript) f.ScriptRefers = CloudedCore.kNo;
            CldScriptFact(f, lot, p.ScriptRefs, p.ScriptKnown);
            f.SelectedNear = CldB(CldNear(selected.Position, lot));
            p.Movers.Cancel = RtNcOn() && !p.Cancelled;
            if (p.Census == null) { string hold = RtNpcHold(lot, p.Movers, CbNowUs() + (long)(CloudedSlicedCore.kMinMs * 1000), kRtMore); if (hold != null) return hold; }
            bool hhRoute = false;
            foreach (Sim s in p.Sims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimRoutingComponent rc = s.SimRoutingComponent;
                if (rc == null) { hhRoute = true; continue; }   // unknown scope
                if (rc.IsRouting && UdPlayer(s) && CldNear(s.Position, lot)) hhRoute = true;
            }
            f.OpenInteractions = CloudedCore.kNo;   // RtNpcHold read them
            f.PendingRoutes = CldB(hhRoute || p.Route.ContainsKey(lot));
            bool house = p.House.ContainsKey(lot);
            if (p.Movers.Nc.Count > 0 || p.Census != null)
            {   // the queued targets of the Sims about to be cancelled must not count as SimRefers, or a community lot is never asked
                List<Sim> cancel = p.Census ?? new List<Sim>(); foreach (RtNc c in p.Movers.Nc) cancel.Add(c.S);
                bool known;
                RkScanBegin();
                try { f.SimRefers = CloudedCensusCore.SimRefers(p.RefsKnown, CldSimRefs(p.Sims, out known, cancel).ContainsKey(lot.LotId)); if (!known) f.SimRefers = CloudedCore.kUnknown; }
                finally { sRkScan = null; }
            }
            if (f.SimRefers == CloudedCore.kNo) f.SimRefers = CldB(house);
            f.DesimClear = CldB(home && p.RefsKnown && !house);   // as RcFacts: lifts the home rules only; RtNpcHold above found no Sim to clear
            f.ObjectsInUse = CloudedCore.kNo;
            f.Objects = 1; f.ObjectsScanned = CloudedCore.kYes;   // shortcut: the census is the job's; it can still answer kNoObjects
            int r = CloudedCore.RecloudDecide(f);
            if (r == CloudedCore.kCloudable) r = CloudedCore.HeldGate(r, CldHeld(lot, hh, false));
            if (r == CloudedCore.kCloudable && home)
            {
                f.UntaggedVenue = CloudedCore.kNo;
                r = CloudedCore.Decide(f, false, VnOn());   // CbScan's rule for a lot that is out: what it refuses would page straight back in
                if (r != CloudedCore.kCloudable) return "home: would page back in: " + CloudedCore.Name(r);
            }
            if (r == CloudedCore.kCloudable)
            {
                string warp = CbWarpRefusal(lot, false) ?? RcTaskPre(id);   // docs/370 §234, before the job clears Sims and routes
                return warp != null || p.Movers.Nc.Count == 0 ? warp : RtNcCancelNow(lot, p);   // cancel only when nothing else holds the lot
            }
            return (home ? "home: " : "") + CloudedCore.Name(r);
        }

        // docs/416 sec. 1: the trigger never de-sims, cancels or fades anyone: a lot with a Sim on it or heading there (queued target, exit
        // slot, posture container, planned route) is given up for this round. Read in the pre-check, before the facts act and at the commit.
        // docs/1003: an NPC hidden inside a rabbit hole that stays live is none of them (household, selected, unknown scope: RkHidden is false).
        // Order per Sim and lot (docs/416 sec. 8): on the lot or mid-use; a plain NPC group past the limit holds nothing and its route is not
        // read; the box around the route; the segments. No step waits here for a Sim: the answer is a reason, and the lot is asked again later.
        const string kRtMore = "more";
        static RtMovers sRtFresh;   // the scan of the last check before a take-out; RcRouteClear asks it in the same step

        // the job's checks: fresh positions, whole, at most kMaxMs (over it: refused, asked again). Ask only: RtMovers.Cancel stays false
        static string RtNpcHold(Lot lot)
        {
            long t0 = CbNowUs();
            sRtFresh = null;
            if (VstHold(lot.LotId) != null) return VstHold(lot.LotId);   // cloudedvisit: the home paged in for a refused visit stays in
            try { sRtFresh = RtScan(Sims3.Gameplay.Queries.GetObjects<Sim>()); }
            catch (Exception x) { return "Sim check threw " + x.GetType().Name + " (unknown scope)"; }
            // the pre-check's home rules again at the commit: the household may have bought or moved in while the job ran
            if (lot.Household != null)
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || Cb2HomeGate(lot, CloudedCore.kCloudable, hh) != CloudedCore.kCloudable || RkExemptSimOn(lot)) return "home: household-scope or unknown at the commit";
            }
            return RtNpcHold(lot, sRtFresh, t0 + (long)(CloudedSlicedCore.kMaxMs * 1000), "the Sim check ran out of time (retry)");
        }

        // over = the answer when the time is up; the next call for the same lot goes on behind the last Sim asked
        static string RtNpcHold(Lot lot, RtMovers m, long until, string over)
        {
            try
            {
                RkScanBegin();   // read again at each call: an NPC that walked out since counts
                if (m.LotId != lot.LotId)
                {
                    float[] b = new float[4];
                    m.Box = HpBox(lot, out b[0], out b[1], out b[2], out b[3]) ? b : null;
                    m.LotId = lot.LotId; m.At = 0; m.Nc.Clear();   // Nc: collected only, RtNcCancelNow sends
                }
                for (bool first = true; m.At < m.L.Count; first = false)
                {
                    if (!first && CbNowUs() >= until) return over;
                    RtMover x = m.L[m.At++]; Sim s = x.S;
                    if (s.HasBeenDestroyed) continue;
                    if (CloudedRhCloudCore.StaysInside(RkHiddenOn(s, lot), RtOurs(lot.LotId) && RkOn(lot.LotId), RkStays(lot.LotId, s))) continue;
                    string r = s.LotCurrent == lot ? "on the lot" : RcSimUses(s, lot);
                    bool far = r == null && RtFar(x, m.Box);
                    if (r == null && !far && RtRouteTo(x, lot, until)) r = "route";
                    sRtLot = lot.LotId;
                    bool crosses = r == null && !far && (RtCrossOn() || x.Hh) && RtCrosses(x, m.Box); RtPfCross(x, r == null && !far && !crosses);   // docs/416 sec. 8
                    if (r == null && !crosses) { RtNcFree(s, lot.LotId); continue; }
                    if (!x.Hh && r != "on the lot" && m.Cancel)
                    {
                        RtNc c = RtNcAsk(s, r, lot.LotId);
                        if (c != null) { m.Nc.Add(c); continue; }
                    }
                    if (crosses) return "a planned route crosses the lot: " + RcSimName(s) + " held=" + sRtHeld + RtIds(s) + " (retry)";
                    return "a Sim is on the lot or heads there: " + RcSimName(s) + " " + r + " (retry)";
                }
                return null;   // no Sim holds it but the ones in m.Nc; the other lot gates are the caller's
            }
            catch (Exception x) { return "Sim check threw " + x.GetType().Name + " (unknown scope)"; }
            finally { sRkScan = null; }
        }
        // EA counts a Sim on the lot: is it one that counts? (docs/1003: workers hidden inside a rabbit hole do not)
        static bool RtOccupied(Lot lot)
        {
            RkScanBegin();
            try { return sRkScan == null || RkSimsOn(lot, Sims3.Gameplay.Queries.GetObjects<Sim>()); } finally { sRkScan = null; }   // null: switch off or unreadable
        }

        // docs/416 sec. 8: lots taken and refused per reason, one line per 10 minutes at most, none when nothing was asked
        static readonly Dictionary<string, List<ulong>> sRtSum = new Dictionary<string, List<ulong>>();
        static long sRtSumAt;
        static void RtSumAdd(string answer, ulong id)
        {
            string k = RecloudTriggerCore.Reason(answer);
            List<ulong> l; if (!sRtSum.TryGetValue(k, out l)) sRtSum[k] = l = new List<ulong>();
            l.Add(id);
        }
        // lots the scan passed over since the last summary; true = counted this lot's objects now (a walk: the step reads the clock next)
        static readonly Dictionary<string, Dictionary<ulong, int>> sRtSkip = new Dictionary<string, Dictionary<ulong, int>>();
        static bool RtSkipAdd(string cause, ulong id, Lot lot)
        {
            if (cause == null) return false;
            Dictionary<ulong, int> lots; if (!sRtSkip.TryGetValue(cause, out lots)) sRtSkip[cause] = lots = new Dictionary<ulong, int>();
            if (lots.ContainsKey(id)) return false;
            lots[id] = lot.GetObjects<GameObject>().Length;
            return true;
        }
        static void RtSumStep(long now)
        {
            if (sRtSumAt == 0) sRtSumAt = now;
            if ((sRtSum.Count == 0 && sRtSkip.Count == 0) || now - sRtSumAt < (long)(RecloudTriggerCore.kSumS * 1e6)) return;
            RtSumFlush(now);
        }
        static void RtSumFlush(long now)
        {
            DiagLine("recloud-auto: " + RecloudTriggerCore.SumLine(sRtSum, sRtSumAt == 0 ? 0 : (now - sRtSumAt) / 60000000) + RecloudTriggerCore.SkipLine(sRtSkip));
            sRtSum.Clear(); sRtSkip.Clear(); sRtSumAt = now;
        }

        // the planned route (the Sim's own, or its vehicle's) touches the lot's box; anything unreadable = yes; carried and riding Sims go by group (RtScan)
        static string sRtHeld = "";   // the branch behind the last yes; it goes out with the refusal line, so it adds no line
        static bool RtHeld(string why) { sRtHeld = why; return true; }

        // one Sim of a scan. Hh: its group's scope, not only its own (RtScan). Anywhere: a route longer than its segments holds every lot. At: its vehicle's position when it sits in one.
        sealed class RtMover
        {
            public Sim S; public int Node; public bool Hh, Anywhere, Routing, Read; public Vehicle V; public Vector3 At; public string Blind;
            public List<RecloudTriggerCore.RoutePath> Paths = new List<RecloudTriggerCore.RoutePath>(); public bool HasEnd; public Vector3 End;
            public List<Vector3> Dests = new List<Vector3>();   // household groups only: where the Sim's and its vehicle's route end
            public RtMover Driver; public int Drivers;   // a non-routing Sim in a vehicle: the routing movers with the same one (RtPair)
        }
        sealed class RtMovers { public List<RtMover> L = new List<RtMover>(); public List<RtNc> Nc = new List<RtNc>(); public int At; public ulong LotId; public float[] Box; public bool Cancel; }

        // every Sim with its position and its group, once per scan; routes are read later and only where a lot needs them (RtRead)
        static RtMovers RtScan(Sim[] sims)
        {
            long t0 = CbNowUs();
            RtSmpFlush(t0);
            sRtSamples.Clear();
            RtMovers m = new RtMovers();
            RecloudTriggerCore.SimGroups g = new RecloudTriggerCore.SimGroups();
            Dictionary<object, int> nodes = new Dictionary<object, int>(new RcByRef());
            foreach (Sim s in sims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                RtMover x = new RtMover(); x.S = s; x.Node = RtNode(g, nodes, s);
                x.At = new Vector3(float.NaN, float.NaN, float.NaN);   // unreadable: never far
                try
                {
                    SimRoutingComponent rc = s.SimRoutingComponent;
                    x.Routing = rc == null || rc.IsRouting;
                    GameObject rp = rc == null ? null : rc.RoutingParent as GameObject;   // EA sets it before Parent when a Sim gets in
                    x.V = RtLinkUp(g, nodes, s) ?? rp as Vehicle;
                    if (rp != null) { g.Link(x.Node, RtNode(g, nodes, rp)); RtLinkUp(g, nodes, rp); }
                    GameObject on = s.Posture == null ? null : s.Posture.Container as GameObject;   // a rider's horse
                    if (on != null && on != s) { g.Link(x.Node, RtNode(g, nodes, on)); RtLinkUp(g, nodes, on); }
                    x.At = x.V != null ? x.V.Position : s.Position;
                }
                catch (Exception) { g.Unreadable(x.Node); x.Routing = true; }
                m.L.Add(x);
            }
            foreach (RtMover x in m.L) { x.Hh = g.Household(x.Node); x.Anywhere = g.Unknown(x.Node) || x.Hh && RtDriven(x.V); }
            RtPair(m.L);
            sRtScanUs += CbNowUs() - t0;
            return m;
        }
        static int RtNode(RecloudTriggerCore.SimGroups g, Dictionary<object, int> nodes, GameObject o)
        {
            int n; if (nodes.TryGetValue(o, out n)) return n;
            Sim s = o as Sim;
            bool hh = s != null && UdPlayer(s);
            return nodes[o] = g.Add(hh, hh && !RtKnownHh(s));
        }
        // UdPlayer also says yes when it cannot tell (gone, no description or household, no selected Sim, a throw): only a read that proves the household counts here
        static bool RtKnownHh(Sim s)
        {
            try
            {
                if (s.HasBeenDestroyed || s.SimDescription == null) return false;
                Household act = Household.ActiveHousehold;
                return act != null && (s.SimDescription.Household == act || s == PlumbBob.SelectedActor || s.IsSelectable);
            }
            catch (Exception) { return false; }
        }
        // carpool and service vehicles (the classes of CarTrip.cs): their stops are not the rider's destination
        // the only vehicles whose drive is in the Sim's own route (docs/416 sec. 10); every other one keeps the blind hold
        static bool RtSelfRouted(Vehicle v) { return v is CarOwnable || v is Taxi || v is HoverTaxi; }
        // docs/416 sec. 9a: the cars whose drive is followed by the Sim's own route and may be sampled or shared with a rider
        static bool RtRideCar(Vehicle v) { return RtSelfRouted(v) && !(v is CarUFO) && !(v is CarMovingVan); }
        static bool RtDriven(Vehicle v) { return v is CarpoolWithDriver || v is CarService || v is CarNpcWithNoDriver || v is CarMovingVanWithDriver; }
        // links o to everything it hangs on, all levels up; the answer is the nearest vehicle on the way. A level that cannot be read, or more than 8 = household
        static Vehicle RtLinkUp(RecloudTriggerCore.SimGroups g, Dictionary<object, int> nodes, GameObject o)
        {
            Vehicle v = null; int n = RtNode(g, nodes, o);
            for (int i = 0; i < 8; i++)
            {
                IGameObject up = o.Parent;
                Stroller st = o as Stroller; if (up == null && st != null) up = st.Parent;   // EA hides GameObject.Parent there: the Sim who pushes it
                if (up == null) return v;
                o = up as GameObject;
                if (o == null || o.HasBeenDestroyed) { g.Unreadable(n); return v; }
                g.Link(n, RtNode(g, nodes, o));
                if (v == null) v = o as Vehicle;
            }
            g.Unreadable(n);
            return v;
        }

        // a plain NPC group farther than kCldFarM (250 m) from the lot: it holds no lot and its route is not read (a cost rule: no distance
        // keeps a promise, a car covers 4 km in the take-out limit). The safety is the last check (fresh positions, a car that came within
        // 250 m is read there) and the page-in on arrival (CaArrive). Household groups are never far.
        static bool RtFar(RtMover x, float[] box)
        {
            if (box == null || !x.Routing && x.V == null || RecloudTriggerCore.BlindHolds(x.At.x, x.At.z, box, x.Hh, kCldFarM)) return false;
            PatchCounters()[CloudedLimits.kCtrRtDist]++;
            return true;
        }

        // the Sim's own route and its vehicle's, once per scan
        static void RtRead(RtMover x)
        {
            if (x.Read) return;
            x.Read = true; x.Blind = "route threw";   // stays when a read below throws: the next lot of this scan must not see a free Sim
            SimRoutingComponent rc = x.S.SimRoutingComponent;
            if (rc == null) { x.Blind = "no-routing-component"; return; }
            Route sr = rc.IsRouting ? rc.GetCurrentRoute() : null, vr = null;
            bool vehRouting = x.V != null && x.V.RoutingComponent != null && x.V.RoutingComponent.IsRouting;
            if (vehRouting) vr = x.V.RoutingComponent.GetCurrentRoute();
            int plan = CloudedHouseholdCore.RoutePlan(x.Routing, HpSegCount(sr), x.V != null, vehRouting, HpSegCount(vr), !RtRideCar(x.V));
            string blind = (plan & CloudedHouseholdCore.kBlind) == 0 ? null : x.V != null ? "blind-vehicle" : "blind";
            if ((plan & CloudedHouseholdCore.kReadSim) != 0) { if (!RtReadPath(x, sr, x.S.Position)) blind = "segment-unreadable"; x.HasEnd = RouteEnd(sr, out x.End); }
            if ((plan & CloudedHouseholdCore.kReadVehicle) != 0 && !RtReadPath(x, vr, x.V.Position)) blind = "segment-unreadable";
            if (x.Hh && !(RtReadDest(x, sr, "sim") & RtReadDest(x, vr, "vehicle")) && blind == null) blind = "dest-unreadable";
            x.Blind = blind;
        }
        // where the whole route ends (docs/51): the segment calls see one leg only, so a car, boat or portal route needs the path calls.
        // false = unknown: GetDestPoint names an earlier leg's end when a later leg has no nodes, so the last leg must be readable too
        static bool RouteEnd(Route r, out Vector3 d)
        {
            d = Vector3.Invalid;
            uint n = r == null ? 0 : r.GetNumPaths();
            Vector3 last;
            return n > 0 && RouteLegEnd(r, n - 1, out last) && r.GetDestPoint(out d) && d != Vector3.Invalid;
        }
        // EA answers (0,0,0) for a leg it cannot read
        static bool RouteLegEnd(Route r, uint i, out Vector3 p)
        {
            p = Vector3.Invalid;
            r.GetPathEndPoint(i, ref p);
            return p != Vector3.Invalid && p != new Vector3();
        }
        // the end of every leg of a route with several legs (the segments cover a single one); false = one could not be read
        static bool RouteLegEnds(Route r, List<Vector3> ends)
        {
            uint n = r.GetNumPaths();
            for (uint i = 0; n > 1 && i < n; i++)
            {
                Vector3 p;
                if (!RouteLegEnd(r, i, out p)) return false;
                ends.Add(p);
            }
            return true;
        }
        static int sRtDestLines;
        // false = there is a route and its destination cannot be read
        static bool RtReadDest(RtMover x, Route r, string of)
        {
            if (r == null) return true;
            Vector3 d;
            bool ok = RouteEnd(r, out d);
            if (ok) x.Dests.Add(d);
            if (MgLogOn() && sRtDestLines < 60) { sRtDestLines++; RtDestLine(x, r, of, ok, d); }
            return ok;
        }
        // log only: does the last segment end (segend) reach the last path end (pend) and the destination, and which path types does the route have
        static void RtDestLine(RtMover x, Route r, string of, bool ok, Vector3 d)
        {
            try
            {
                Vector3 se = Vector3.Invalid, pe = Vector3.Invalid;
                uint segs = r.GetNumSegments(), n = r.GetNumPaths(); string types = "";
                if (segs > 0) r.GetSegmentEndPoint(segs - 1, out se);
                if (n > 0) r.GetPathEndPoint(n - 1, ref pe);
                for (uint i = 0; i < n && i < 12; i++) types += (i > 0 ? "," : "") + (uint)r.GetPathData(i).PathType;
                DiagLine("recloud-auto: rt-dest of=" + of + " anywhere=" + (x.Anywhere ? 1 : 0) + " vehicle=" + (x.V == null ? "none" : x.V.GetType().Name) + " dest=" + (ok ? RtXz(d) : "unreadable")
                    + " segend=" + RtXz(se) + " pend=" + RtXz(pe) + " segs=" + segs + " len=" + (int)r.GetRouteLength() + " left=" + (int)r.GetDistanceRemaining() + " paths=" + n + " types=" + types);
            }
            catch (Exception) { }
        }
        static string RtXz(Vector3 v) { return v == Vector3.Invalid ? "none" : (int)v.x + "/" + (int)v.z; }
        static bool RtReadPath(RtMover x, Route r, Vector3 at)
        {
            uint n = r.GetNumSegments();
            float[] seg = new float[n * 4];
            for (uint i = 0; i < n; i++)
            {
                Vector3 a, b;
                if (!r.GetSegmentStartPoint(i, out a) || !r.GetSegmentEndPoint(i, out b)) return false;
                seg[i * 4] = a.x; seg[i * 4 + 1] = a.z; seg[i * 4 + 2] = b.x; seg[i * 4 + 3] = b.z;
            }
            RecloudTriggerCore.RoutePath path = new RecloudTriggerCore.RoutePath(seg, at.x, at.z, Math.Max(r.GetRouteLength(), r.GetDistanceRemaining()));
            path.Route = r;
            x.Paths.Add(path);
            return RouteLegEnds(r, x.Dests);   // the length rule misses a portal's jump
        }

        // the stand-in for the last check for every op but the trigger's (§187 feed, agent recloud:; they run no RtNpcHold): fresh positions and the lot box for RtCrosses; unreadable = null, every router holds
        static void RtFeedScan(Lot lot)
        {
            sRtFresh = null;
            try
            {
                RtMovers m = RtScan(Sims3.Gameplay.Queries.GetObjects<Sim>());
                float[] b = new float[4];
                m.Box = HpBox(lot, out b[0], out b[1], out b[2], out b[3]) ? b : null;
                m.LotId = lot.LotId; sRtFresh = m;
            }
            catch (Exception) { }
        }

        // RcRouteClear for an op that is not the trigger's (born second pass, agent recloud:): its own scan of every Sim, bound to the
        // op's lot, once per call. Before, such an op cancelled every NPC routing within 250 m (gap2-far-away rerun13 12-21: 13 NPCs on
        // one Sunset Valley lot, 66 s, lot-limit queued-take-out) and a situation-kept one refused every home. Unreadable: holds.
        static bool RtCrossesOp(Sim s, Lot lot, ref RtMovers scan)
        {
            if (RtOurs(lot.LotId)) return RtCrosses(s, lot);
            if (scan == null)
            {
                try { scan = RtScan(Sims3.Gameplay.Queries.GetObjects<Sim>()); float[] b = new float[4]; scan.Box = HpBox(lot, out b[0], out b[1], out b[2], out b[3]) ? b : null; scan.LotId = lot.LotId; }
                catch (Exception) { return true; }
            }
            RtMover x = scan.L.Find(y => y.S == s);
            sRtLot = lot.LotId;
            return x == null ? RtHeld("not in the op scan") : !RtFar(x, scan.Box) && RtCrosses(x, scan.Box);
        }
        // RcRouteClear, in the step of the last check: a Sim that check did not see holds
        static bool RtCrosses(Sim s, Lot lot)
        {
            RtMover x = sRtFresh == null || sRtFresh.LotId != lot.LotId ? null : sRtFresh.L.Find(y => y.S == s);
            sRtLot = lot.LotId;
            return x == null ? RtHeld("not in the last check") : !RtFar(x, sRtFresh.Box) && RtCrosses(x, sRtFresh.Box);
        }
        // docs/416 sec. 9a: each rider's driver, taken from the whole list so the scan order cannot matter; none or several = none
        static void RtPair(List<RtMover> l)
        {
            foreach (RtMover x in l)
            {
                if (x.V == null || x.Routing) continue;
                foreach (RtMover y in l) if (y.V == x.V && y.Routing) { x.Drivers++; x.Driver = y; }
                if (x.Drivers != 1) x.Driver = null;
            }
        }
        // null = the Sim in x.V drives it with this route and nothing else queued; else why not
        static string RtDriveWhy(RtMover x, System.Collections.IList acts, Route r)
        {
            int n = acts == null ? 0 : acts.Count;
            FollowRouteAction a = n == 0 ? null : acts[0] as FollowRouteAction;
            return RecloudTriggerCore.DriveRefusal(RtRideCar(x.V), n, a != null && a.GetType() == typeof(VehicleFollowSubPathRouteAction),
                a != null && a.RoutingObject == x.V, a != null && r != null && a.RouteToBeFollowed == r);
        }
        // only a drive in the Sim's own route is checked: a car that routes itself (carpool, service) is sampled by the single-action rule
        static string RtDriveOwn(RtMover x, object rc, System.Collections.IList acts, Route r) { return x.V != null && rc == (object)x.S.SimRoutingComponent ? RtDriveWhy(x, acts, r) : null; }
        // a passenger who does not route himself takes the driver's answer, of this scan only; anything else keeps the blind hold
        static bool sRtNoCount;
        // log only (kCloudedRecloudRouteLog): which lot the answer is for and who was asked; no string is built with the log off
        static ulong sRtLot;
        static string RtDesc(Sim s) { return s.SimDescription == null ? "0" : s.SimDescription.SimDescriptionId.ToString(); }
        static string RtIds(Sim s) { return MgLogOn() ? " lot=0x" + sRtLot.ToString("X16") + " desc=" + RtDesc(s) : ""; }
        static string RtDriverIds(RtMover d) { return d == null || !MgLogOn() ? "" : " driver=" + d.S.ObjectId.Value + " driver-desc=" + RtDesc(d.S); }
        static bool RtRider(RtMover x, float[] box)
        {
            RtMover d = x.Driver;
            string no = d == null ? x.Drivers == 0 ? "no-driver" : "several-drivers" : null;
            if (no == null)
            {
                SimRoutingComponent rc = d.S.SimRoutingComponent;
                no = rc == null ? "no-routing-component" : RtDriveWhy(d, RtActions(rc), rc.GetCurrentRoute());
            }
            if (no != null) return RtHeld(x.Blind + " rider-" + no + RtDriverIds(d));
            sRtNoCount = true;   // the driver's own line in this scan counts him
            try { if (RtCrosses(d, box)) return RtHeld("rider " + sRtHeld + RtDriverIds(d)); }
            finally { sRtNoCount = false; }
            if (MgLogOn()) DiagLine("recloud-auto: rt-rider released sim=" + x.S.ObjectId.Value + " driver=" + d.S.ObjectId.Value + RtIds(x.S) + " driver-desc=" + RtDesc(d.S));
            return false;
        }
        // only for a Sim that is not far (RtFar): a route that cannot be read then holds, for a household group on every lot
        static bool RtCrosses(RtMover x, float[] box)
        {
            if (!x.Routing && x.V == null) return false;
            if (box == null) return RtHeld("no-lot-box");
            RtRead(x);
            if (x.Blind == "blind-vehicle" && !x.Routing && !x.Anywhere && RtRideCar(x.V) && (x.V.RoutingComponent == null || !x.V.RoutingComponent.IsRouting)) return RtRider(x, box);
            if (x.Blind != null) return RtHeld(x.Blind);
            int stage = RecloudTriggerCore.kByBox; string why = null;
            foreach (Vector3 d in x.Dests) if (RecloudTriggerCore.DestHolds(d.x, d.z, box)) why = "dest-lot";
            if (why == null) foreach (RecloudTriggerCore.RoutePath r in x.Paths)
            {
                int st; why = RecloudTriggerCore.RouteHolds(r, box, x.Anywhere || x.Hh && !RtSampleOn(), out st);   // no sampling: the old household rule
                if (RtSampleOn() && RecloudTriggerCore.Samples(why, x.Anywhere)) why = RtSampled(x, r, box);
                stage = Math.Max(stage, st);
                if (why != null) { why += " segs=" + r.Seg.Length / 4 + " len=" + (int)r.Len; break; }
            }
            if (!sRvQuiet && !sRtNoCount) PatchCounters()[CloudedLimits.kCtrRtDist + stage]++;
            return why != null && RtHeld(why);
        }

        // the planned route ends on the lot (5 m: mailbox, front path). No readable end: RtCrosses holds it; with that switch off the page-out's
        // own route walk decides, and past its cap or its time = yes
        static bool RtRouteTo(RtMover x, Lot lot, long until)
        {
            SimRoutingComponent rc = x.S.SimRoutingComponent;
            if (!rc.IsRouting) return false;
            RtRead(x);
            if (x.HasEnd && CldDist(x.End, lot) < 5f) return true;
            // cloudedrecloudfarroute: the stamp no longer sees a household far route start, so what it refers to is read here
            if (x.HasEnd ? !(x.Hh && ShortcutOn("cloudedrecloudfarroute")) : RtCrossOn()) return false;
            List<object> roots = new List<object>(); roots.Add(rc); if (x.S.InteractionQueue != null) roots.Add(x.S.InteractionQueue);
            Dictionary<object, bool> lots = new Dictionary<object, bool>(new RcByRef());
            long t0 = CbNowUs();
            bool read = new RcReacher(roots, 5, 5000, true, lots).Step(Math.Max(until, t0 + 1000)) == 1;
            sRtWalkUs += CbNowUs() - t0;
            return !read || lots.ContainsKey(lot);
        }

        // our job ended: out = forget the lot; anything else waits RecloudTriggerCore.CooldownS before it is asked again
        static void RtAfter()
        {
            ulong id = sRtPending; bool unit = sRtPendingHb != 0; sRtPending = sRtPendingHb = 0; sRtFresh = null;
            long now = CbNowUs();
            string own = RcAnswerOf(RtOp(id, unit));
            if (own != null) own = RecloudCore.PlaceholderCap(own, sRtPhTries, id);
            int a = SaveAllCore.After(own, sRtFirst, now);
            int[] c = PatchCounters();
            string outs = "";
            if (a == 0)
            {
                c[kRt + 2]++; sRtBusyAt.Remove(id); sRtCoolUntil.Remove(id);
                RtLot l = RtOf(id); Lot lot = LotManager.GetLot(id);
                l.Home = lot != null && lot.Household != null; if (l.Home) sRtHomeOuts++;
                l.N++; l.Out = true; l.OutAt = now; l.Outs.Add(now);
                if (l.Outs.Count > RecloudTriggerCore.kMaxOutsHour) l.Outs.RemoveAt(0);
                RtNcLotOut(id);
                outs = " home=" + (l.Home ? 1 : 0) + " n=" + l.N + " hour=" + RecloudTriggerCore.InHour(l.Outs, now);
            }
            else { c[kRt + 3]++; sRtCoolUntil[id] = now + (long)(RecloudTriggerCore.CooldownS(a) * 1e6); }
            string ans = own ?? "none";
            RtSumAdd(a == 0 ? null : ans, id);
            sRtLast = "lot=0x" + id.ToString("X16") + " " + (a == 0 ? "out" : a == 2 ? "retry" : "stays") + outs + " answer=" + (ans.Length > 160 ? ans.Substring(0, 160) : ans) + (a == 0 ? RtDistText() : "");
            DiagLine("recloud-auto: " + sRtLast);
        }

        // household-scope Sims (IsPlayerSim: household, selectable or unknown scope) and their planned route ends; null = one unreadable
        static List<Vector3> RtAnchors()
        {
            List<Vector3> l = new List<Vector3>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !IsPlayerSim(s)) continue;
                try
                {
                    l.Add(s.Position);
                    SimRoutingComponent rc = s.SimRoutingComponent;
                    if (rc == null || !rc.IsRouting) continue;
                    Route r = rc.GetCurrentRoute();
                    Vector3 end;
                    if (!RouteEnd(r, out end)) return null;   // routing, end unreadable: unknown
                    l.Add(end);
                }
                catch (Exception) { return null; }
            }
            return l.Count > 0 ? l : null;
        }

        static bool RtSeen(Lot lot) { try { return UfLotSeen(lot); } catch (Exception) { return true; } }

        // harness (test only): household-scope lots (FarLotExempt: home, active lot, selected Sim's lot, a household-scope Sim on it,
        // unknown) that are re-clouded out now; the correctness queues require 0. -1 = unreadable
        static int RtHhOut()
        {
            try { int n = 0; foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && RcIsOut(l.LotId) && FarLotExempt(l)) n++; return n; }
            catch (Exception) { return -1; }
        }

        // harness (CloudedBornCheck "recloud-auto:<op>", test only): off / on (this process), now (one scan on the next step with the
        // idle time and the harness quiet time waived; every other rule stays), status
        // test only: one lot's object classes and every SimDescription of the world's households, snapped and compared later
        static List<string> sRtSnapObjs; static Dictionary<ulong, bool> sRtSnapSims; static Dictionary<ulong, ulong> sRtSnapRes; static ulong sRtSnapLot;
        static string RtCounts(bool snap, string lot)
        {
            ulong id;
            try { id = lot.StartsWith("0x") ? Convert.ToUInt64(lot.Substring(2), 16) : ulong.Parse(lot); }
            catch (Exception) { return "recloud-auto: REFUSED counts lot " + lot; }
            Lot l = LotManager.GetLot(id);
            if (l == null || CbIndex(id) >= 0 || RcIsOut(id)) return "recloud-auto: REFUSED counts, lot not loaded " + lot;
            List<string> objs = RcCensus(id, null);   // id:class lines: ids are kept by a page-in and by EA's lot load (docs/370 D1)
            Dictionary<ulong, bool> sims = new Dictionary<ulong, bool>();
            Dictionary<ulong, ulong> res = new Dictionary<ulong, ulong>();   // resident of this lot -> household
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    if (d == null) continue;
                    sims[d.SimDescriptionId] = true;
                    if (h.LotHome != null && h.LotHome.LotId == id) res[d.SimDescriptionId] = h.HouseholdId;
                }
            if (snap)
            {
                sRtSnapLot = id; sRtSnapObjs = objs; sRtSnapSims = sims; sRtSnapRes = res;
                return "recloud-auto: counts snap objects=" + objs.Count + " sims=" + sims.Count + " residents=" + res.Count;
            }
            if (sRtSnapSims == null || sRtSnapLot != id) return "recloud-auto: REFUSED counts, no snapshot " + lot;
            int gone = 0, added = 0;
            foreach (ulong k in sRtSnapSims.Keys) if (!sims.ContainsKey(k)) gone++;
            foreach (ulong k in sims.Keys) if (!sRtSnapSims.ContainsKey(k)) added++;
            int moved = 0; ulong now;   // homeless, moved, or in another household
            foreach (KeyValuePair<ulong, ulong> e in sRtSnapRes) if (!res.TryGetValue(e.Key, out now) || now != e.Value) moved++;
            return "recloud-auto: counts objects=" + objs.Count + "/" + sRtSnapObjs.Count + " classes=" + (RecloudCore.SameLines(RecloudCore.Classes(sRtSnapObjs), RecloudCore.Classes(objs)) ? "same" : "differ")
                + " lost=" + RecloudCore.Missing(sRtSnapObjs, objs).Count + " sims=" + sims.Count + "/" + sRtSnapSims.Count + " gone=" + gone + " new=" + added + " moved=" + moved;
        }

        // docs/384 §17 (test only, read-only): the lot of the last counts-snap, object by object by id; every difference goes to the log
        static string RtIdDiff(string lot)
        {
            ulong id;
            if (!lot.StartsWith("0x") || !ulong.TryParse(lot.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out id)) return "recloud-auto: ids REFUSED bad lot " + lot;
            string head = "recloud-auto: ids lot=0x" + id.ToString("X16") + " ";
            if (sRtSnapObjs != null && sRtSnapLot != id) return head + "HOLLOW snapshot is of lot 0x" + sRtSnapLot.ToString("X16");
            if (LotManager.GetLot(id) == null || CbIndex(id) >= 0 || RcIsOut(id) || SpiPipeline(id)) return head + "HOLLOW lot not loaded";
            List<string> detail = new List<string>();
            string r = RecloudCore.IdDiff(sRtSnapObjs, RcCensus(id, null), detail);
            for (int i = 0; i < detail.Count && i < 200; i++) DiagLine(head + detail[i]);
            DiagLine(head + r);
            return head + r;
        }

        static string RtHarness(string op)
        {
            if (op == "off" || op == "on") { sRtHarnessOff = op == "off"; return "recloud-auto: " + op; }
            if (op == "now") { sRtNow = true; return "recloud-auto: now asked"; }
            if (op == "sum") { RtSumFlush(CbNowUs()); return "recloud-auto: sum written"; }
            if (op.StartsWith("ids-diff:")) return RtIdDiff(op.Substring(9));
            if (op.StartsWith("counts-snap:") || op.StartsWith("counts-diff:")) return RtCounts(op.StartsWith("counts-snap:"), op.Substring(12));
            // stale-probe (test only, docs/416 §4 C3): no job = ask a scan; a job = move the camera onto its lot once (the camera band
            // flips while the walk runs: the job must answer "walk stale ... (retry)"); then the status. cam-home: back to the selected Sim
            if (op == "stale-probe")
            {
                if (sRtPending == 0) sRtNow = true;
                else if (sRtProbeLot != sRtPending) { sRtProbeLot = sRtPending; CameraController.FocusOnLot(sRtPending, 20f, 45f, 0f); }
                return RtHarness("status");
            }
            // docs/1003: the lots this trigger took out that still hold hidden NPC workers; player = household, selected or unknown-scope Sims in any of them (must be 0)
            if (op == "rh")
            {
                int lots = 0, inside = 0, player = 0;
                foreach (KeyValuePair<ulong, RtLot> e in sRtLots)
                {
                    Lot lot = e.Value.Out && RcIsOut(e.Key) ? LotManager.GetLot(e.Key) : null;
                    if (lot == null) continue;
                    int n = 0;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.LotCurrent == lot) { if (UdPlayer(s)) player++; else n++; }
                    if (n > 0) lots++;
                    inside += n;
                }
                return "recloud-auto: rh lots=" + lots + " inside=" + inside + " player=" + player;
            }
            if (op == "cam-home") { Sim a = Sim.ActiveActor; if (a == null) return "recloud-auto: cam-home no selected Sim"; Camera.FocusOnSim(a); return "recloud-auto: cam-home"; }
            if (op == "status")
            {
                int[] c = PatchCounters();
                return "recloud-auto: on=" + (RtOn() ? 1 : 0) + " scans=" + c[kRt] + " starts=" + c[kRt + 1] + " outs=" + c[kRt + 2] + " refused=" + c[kRt + 3]
                    + " cool=" + c[kRt + 4] + " tight=" + c[kRt + 5] + " pre-refused=" + c[kRt2 + 2] + " tight-early=" + c[kRt2 + 3] + " tight-scans=" + c[kRt2 + 4]
                    + " max-step-us=" + c[kRt2] + " job-max-step-us=" + c[kRt2 + 1] + " stale=" + c[kRt2 + 5]
                    + " homes=" + (RtHomesOn() ? 1 : 0) + " home-outs=" + sRtHomeOuts + " ins=" + sRtIns + " live-wait=" + sRtLiveWait + " capped=" + sRtCapped + RtDistText() + " round=" + (sRtRound == null ? "none" : sRtRound.Order == null ? "scan" : sRtRound.W < sRtRound.Walks.Count ? "walk" : "check")
                    + " pending=0x" + sRtPending.ToString("X16") + " unit-outs=" + c[kRcUnitOuts] + " hh-out=" + RtHhOut() + " last " + sRtLast
                    + " rt-sample-released=" + c[CloudedLimits.kCtrRtSample] + " rt-sample-held=" + c[CloudedLimits.kCtrRtSample + 1] + " rt-sample-fallback=" + c[CloudedLimits.kCtrRtSample + 2];
            }
            return "recloud-auto: REFUSED unknown op " + op;
        }
    }
}
