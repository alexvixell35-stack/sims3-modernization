using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/384 §4 stage P4: predictive preload ring, kCloudedPreload (default off, needs cloudedborn + native [Clouded] Born=1).
    // Once a second (CbStep -> PlStep, before the background fill) clouded lots near the household page in ahead of need:
    //   anchors: every household-scope Sim (IsPlayerSim: household, selected, selectable, unknown scope), the end of its current
    //   route (planned destination), the camera target. NPCs are never anchors.
    //   rules: PreloadCore (ring radii outside kCldFarM, hysteresis, dwell, ETA order, cap, memory gate).
    //   cap: native [Clouded] Level= off|light|normal|aggressive (0 / 45 / 30 / 15) or PreloadCap=, read through UserDiag op 7
    //   lo 0x20100+bit (compaction.cpp); no answer = 30.
    //   requests go through the docs/384 page-in seam (CloudedPageInSeam.cs: PsRequest / PsCancel / PsStep).
    //   re-cloud refuses every ring member (RcOut -> PlHeld), so the two never fight.
    // Gating: nothing while paused, clock still, not live, travelling, CAS, Buy/Build or Edit Town (counter 6044, once per second).
    // Household Sims: never moved, refused or changed; the ring only pages lots in earlier (the state vanilla always has).
    // Counters 6041 requests, 6042 done, 6043 cancels, 6044 gated seconds, 6045 lots capped. Log lines (ts3native.log):
    //   clouded-preload: start lot=0x.. why=hh|dest|cam eta-s= d-m=      clouded-preload: done lot=0x.. ms= arrived=0|1 hh-m= sel-routing=0|1
    //   clouded-preload: cancel lot=0x.. why=turned-away                  clouded-preload: release lot=0x..
    //   clouded-preload: cap members= cap= capped=   (on change)          clouded-preload: memory gate tight, no new joins (on change)
    public static partial class Fixes
    {
        const int kPlReq = 6041, kPlDone = 6042, kPlCancel = 6043, kPlGated = 6044, kPlCapped = 6045;
        static bool PlOn() { return Instantiator.kCloudedPreload && !sPlHarnessOff && ShortcutOn("cloudedborn") && CbLive(); }
        static bool sPlHarnessOff;   // harness "off" / "on" only: a repro that re-clouds a lot next to the household (pagein-cost-sv)
        static bool sPlPrefetchOff;  // docs/395: native answered -1 (offload off or older ts3native), fixed for the process

        sealed class PlLot { public ulong Id; public int State; public long ReqAt, LoadedAt; }
        static readonly Dictionary<ulong, PlLot> sPlLots = new Dictionary<ulong, PlLot>();
        static readonly Dictionary<ulong, bool> sPlCappedSet = new Dictionary<ulong, bool>();
        static long sPlNextScan; static int sPlEpoch = -1, sPlCap = -1, sPlCapLogged = -1; static bool sPlTightLogged;

        static bool PlHeld(ulong id) { return sPlLots.ContainsKey(id) && PlOn(); }

        static int PlCap()
        {
            if (sPlCap >= 0) return sPlCap;
            int bits = 0;
            try { for (int b = 0; b <= 8; b++) if (DiagSend(7, 0x20100u + (uint)b)) bits |= 1 << b; } catch (Exception) { bits = 0; }
            sPlCap = PreloadCore.CapFromBits(bits);
            DiagLine("clouded-preload: cap " + sPlCap + ((bits & 0x100) == 0 ? " (no native answer, default)" : " (ini)"));
            return sPlCap;
        }

        // docs/384 §13.2 (Rodney 12-07): a player pause (speed Pause, no speed lock: Build/Buy, CAS, pausing modal dialogs and the save
        // menu lock it [verified, decompiled LockGameSpeed callers]) is not gated: the ring keeps judging and requesting, the page-in
        // loads hidden and shows at unpause (P1). Every other freeze (locked pause, clock still while running, not live) still gates.
        static bool PlPlayerPaused()
        {
            return Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause && !Sims3.Gameplay.Gameflow.GameSpeedLocked && GameStates.IsLiveState
                && !GameStates.IsTravelling && !GameStates.IsGameShuttingDown && !GameStates.IsWorldShuttingDown;
        }

        static bool PlGated()
        {
            return (!PlPlayerPaused() && SimFrozenOrNotLive()) || GameStates.IsCasState || GameStates.IsBuildBuyLikeState || GameStates.IsEditTownState || sSaveBarrier;
        }

        // CbStep, before the background fill; true = a page-in started this frame
        static bool PlStep(double tickMs)
        {
            if (!PlOn()) return false;
            if (sPlEpoch != sCbEpoch) { sPlEpoch = sCbEpoch; sPlLots.Clear(); sPlCappedSet.Clear(); PsReset(); sPlNextScan = 0; sPlCapLogged = -1; sPlWalkLot = 0; }
            long now = CbNowUs();
            if (PlGated())
            {
                if (now >= sPlNextScan) { sPlNextScan = now + 1000000; PatchCounters()[kPlGated]++; }
                return false;   // queued requests wait; nothing starts or is judged
            }
            PlDone(now);
            if (now >= sPlNextScan) { sPlNextScan = now + 1000000; try { PlScan(now); } catch (Exception x) { DiagLine("clouded-preload: scan threw " + x.GetType().Name); } }
            return PsStep(tickMs);
        }

        // requested lots that are in (no row, no pending check)
        static void PlDone(long now)
        {
            foreach (PlLot p in sPlLots.Values)
            {
                if (p.State != PreloadCore.kRequested || CbNotDone(p.Id)) continue;
                p.State = PreloadCore.kLoaded; p.LoadedAt = now;
                PatchCounters()[kPlDone]++;
                if (p.Id == sPlWalkLot) sPlWalkLotDone++;
                Lot lot = LotManager.GetLot(p.Id);
                bool arrived = false, selRouting = false; float hh = float.MaxValue;
                try
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !IsPlayerSim(s)) continue;
                        if (lot != null && s.LotCurrent == lot) arrived = true;
                        if (lot != null) hh = Math.Min(hh, CldDist(s.Position, lot));
                    }
                    Sim sel = Sim.ActiveActor;
                    selRouting = sel != null && sel.SimRoutingComponent != null && sel.SimRoutingComponent.IsRouting;
                }
                catch (Exception) { }
                DiagLine("clouded-preload: done lot=0x" + p.Id.ToString("X16") + " ms=" + ((now - p.ReqAt) / 1000) + " arrived=" + (arrived ? 1 : 0)
                    + " hh-m=" + (hh == float.MaxValue ? -1 : (int)hh) + " sel-routing=" + (selRouting ? 1 : 0));
            }
        }

        sealed class PlAnchor { public Vector3 P; public double ExtraS; public bool Dest; }

        static void PlScan(long now)
        {
            int cap = PlCap();
            List<PlAnchor> anchors = new List<PlAnchor>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                // NPCs are never anchors; a household-scope Sim without a position (destroyed) cannot anchor a ring
                if (s == null || s.HasBeenDestroyed || !IsPlayerSim(s)) continue;
                try
                {
                    PlAnchor a = new PlAnchor(); a.P = s.Position; anchors.Add(a);
                    SimRoutingComponent rc = s.SimRoutingComponent;
                    if (rc == null || !rc.IsRouting) continue;
                    Route r = rc.GetCurrentRoute();
                    uint n = r == null ? 0 : r.GetNumSegments();
                    Vector3 end;
                    if (n == 0 || !r.GetSegmentEndPoint(n - 1, out end)) continue;   // unreadable: the Sim's own anchor stays
                    PlAnchor d = new PlAnchor(); d.P = end; d.Dest = true; d.ExtraS = (end - s.Position).Length() / PreloadCore.kWalkMps; anchors.Add(d);
                }
                catch (Exception) { }
            }
            Vector3 cam = CameraController.GetTarget();
            bool tight = HpTight();
            if (tight != sPlTightLogged) { sPlTightLogged = tight; DiagLine("clouded-preload: memory gate " + (tight ? "tight, no new joins" : "loose")); }

            // members first: cancel / release
            List<ulong> drop = new List<ulong>();
            foreach (PlLot p in sPlLots.Values)
            {
                Lot lot = LotManager.GetLot(p.Id);
                if (lot == null) { drop.Add(p.Id); continue; }
                double dummy; string why; float dA = PlNearest(anchors, lot, out dummy, out why);
                int v = PreloadCore.Verdict(p.State, dA, CldDist(cam, lot), kCldFarM, (now - p.LoadedAt) / 1e6, tight);
                if (v == PreloadCore.kCancel) { PsCancel(p.Id); PatchCounters()[kPlCancel]++; drop.Add(p.Id); DiagLine("clouded-preload: cancel lot=0x" + p.Id.ToString("X16") + " why=turned-away"); }
                else if (v == PreloadCore.kLeave) { drop.Add(p.Id); DiagLine("clouded-preload: release lot=0x" + p.Id.ToString("X16")); }
            }
            foreach (ulong id in drop) sPlLots.Remove(id);

            // clouded rows that join
            List<ulong> ids = new List<ulong>(); List<double> etas = new List<double>(); List<string> whys = new List<string>(); List<float> dists = new List<float>();
            int rows = CloudedIc.Count();
            for (int i = 0; i < rows; i++)
            {
                ulong id = CloudedIc.Id(i);
                if (sPlLots.ContainsKey(id)) continue;
                Lot lot = LotManager.GetLot(id);
                if (lot == null) continue;
                double extra; string why; float dA = PlNearest(anchors, lot, out extra, out why);
                float dC = CldDist(cam, lot);
                if (PreloadCore.Verdict(PreloadCore.kNone, dA, dC, kCldFarM, 0, tight) != PreloadCore.kJoin) { sPlCappedSet.Remove(id); continue; }
                bool camFirst = dC - PreloadCore.kCamExtraM < dA;
                ids.Add(id); whys.Add(camFirst ? "cam" : why); dists.Add(camFirst ? dC : dA);
                etas.Add(camFirst ? PreloadCore.EtaS(dC - PreloadCore.kCamExtraM, kCldFarM, 0) : PreloadCore.EtaS(dA, kCldFarM, extra));
            }
            // docs/395 [Clouded] Offload prefetch: every lot that joins or waits on the cap gets its page file read and checked on
            // native's file worker before its page-in (paged rows only, once per generation; -1 = native offload off: never asked
            // again). Posted before the requests below, so the read starts before the page-in it serves.
            for (int k = 0; k < ids.Count && !sPlPrefetchOff; k++)
                if (CloudedIc.Prefetch(Lo(ids[k]), Hi(ids[k])) < 0) sPlPrefetchOff = true;
            List<int> admit = PreloadCore.Admit(etas, sPlLots.Count, cap);
            Dictionary<int, bool> took = new Dictionary<int, bool>();
            foreach (int k in admit)
            {
                took[k] = true;
                if (!PsRequest(ids[k], "preload", etas[k])) continue;
                PlLot p = new PlLot(); p.Id = ids[k]; p.State = PreloadCore.kRequested; p.ReqAt = now; sPlLots[p.Id] = p;
                sPlCappedSet.Remove(p.Id);
                PatchCounters()[kPlReq]++;
                DiagLine("clouded-preload: start lot=0x" + p.Id.ToString("X16") + " why=" + whys[k] + " eta-s=" + etas[k].ToString("F1") + " d-m=" + (int)dists[k]);
            }
            int capped = 0;
            for (int k = 0; k < ids.Count; k++)
            {
                if (took.ContainsKey(k)) continue;
                capped++;
                if (!sPlCappedSet.ContainsKey(ids[k])) { sPlCappedSet[ids[k]] = true; PatchCounters()[kPlCapped]++; }
            }
            if (capped != sPlCapLogged) { sPlCapLogged = capped; if (capped > 0 || sPlLots.Count >= cap) DiagLine("clouded-preload: cap members=" + sPlLots.Count + " cap=" + cap + " capped=" + capped); }
        }

        // nearest anchor by distance; extraS / why of that anchor
        static float PlNearest(List<PlAnchor> anchors, Lot lot, out double extraS, out string why)
        {
            float best = float.MaxValue; extraS = 0; why = "hh";
            foreach (PlAnchor a in anchors)
            {
                float d = CldDist(a.P, lot);
                if (d < best) { best = d; extraS = a.ExtraS; why = a.Dest ? "dest" : "hh"; }
            }
            return best;
        }

        // ---- harness (reflect_call Ts3Fixes.Fixes.CloudedPreloadCheck) ----
        //   status: switch, cap, members and counters      mark / flat: counters 6041-6043 unchanged since mark (pause gate)
        //   arm: re-clouds a loaded community lot 400-800 m from every anchor (first of up to 4 candidates RecloudDecide accepts)
        //   walk: the selected Sim goes (Go Here, as a player click) to a point kCldFarM + 30 m short of the armed lot: it crosses the
        //   ring (kCldFarM + 60 m) but never the must-load radius, so only the ring can page the lot in
        //   (rerun-tail 1209) to the first candidate point (PreloadCore.WalkTargets, every armed lot) a route plan reaches; answer
        //   ends planned=True|False tries=N. walk-poll: the walked lot only: lot-done (preload done of that lot since the walk),
        //   done-moved (counter 6042 since the walk), state none|requested|loaded, clouded, s since the walk
        static readonly List<ulong> sPlTest = new List<ulong>();
        static int[] sPlMark;

        public static string CloudedPreloadCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "status")
            {
                int req = 0; foreach (PlLot p in sPlLots.Values) if (p.State == PreloadCore.kRequested) req++;
                return "clouded-preload: status on=" + PlOn() + " cap=" + (PlOn() ? PlCap() : -1) + " members=" + sPlLots.Count + " requested=" + req + " queued=" + sPsQueue.Count
                    + " req=" + c[kPlReq] + " done=" + c[kPlDone] + " cancel=" + c[kPlCancel] + " gated=" + c[kPlGated] + " capped=" + c[kPlCapped];
            }
            if (op == "mark") { sPlMark = new int[] { c[kPlReq], c[kPlDone], c[kPlCancel], c[kPlGated] }; return "clouded-preload: mark ok"; }
            if (op == "flat")
            {
                if (sPlMark == null) return "clouded-preload: flat no mark";
                bool flat = c[kPlReq] == sPlMark[0] && c[kPlDone] == sPlMark[1] && c[kPlCancel] == sPlMark[2];
                return "clouded-preload: flat " + (flat ? "ok" : "changed") + " gated=" + (c[kPlGated] - sPlMark[3]);
            }
            // off / on: the ring stops (no joins, no holds) until "on"; for repros that cycle re-clouds of a lot inside the ring
            // (p2gc-recloud-sv-1207 c1207r2c: Central Park 278 m from the household joined, the 3rd re-cloud was refused)
            if (op == "off" || op == "on") { sPlHarnessOff = op == "off"; return "clouded-preload: harness " + op + " members=" + sPlLots.Count; }
            if (op == "arm") return PlArm();
            if (op == "walk") return PlWalk();
            if (op == "walk-poll") return PlWalkPoll();
            return "clouded-preload: unknown op " + op;
        }

        static string PlArm()
        {
            Sim sel = Sim.ActiveActor;
            if (sel == null) return "clouded-preload: arm no selected Sim";
            Vector3 cam = CameraController.GetTarget();
            List<KeyValuePair<float, ulong>> cand = new List<KeyValuePair<float, ulong>>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || CbIndex(l.LotId) >= 0) continue;
                float d = CldDist(cam, l);
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && IsPlayerSim(s)) d = Math.Min(d, CldDist(s.Position, l));
                if (d >= PreloadCore.InM(kCldFarM, true) + 90f && d <= 800f) cand.Add(new KeyValuePair<float, ulong>(d, l.LotId));
            }
            cand.Sort((a, b) => a.Key.CompareTo(b.Key));
            if (cand.Count == 0) return "clouded-preload: arm no community lot 400-800 m from the household and camera";
            sPlTest.Clear();
            string list = "";
            for (int i = 0; i < cand.Count && i < 4; i++) { sPlTest.Add(cand[i].Value); list += (i > 0 ? "," : "") + "0x" + cand[i].Value.ToString("X16"); }
            return "clouded-preload: arm candidates=" + sPlTest.Count + "; " + CloudedBornCheck("recloud:" + list);
        }

        // walk-poll (rerun-tail 1209): the 00:34 run's `until` met ` done=[1-9]` from an older done at 0 s; the walk marks the done
        // counter and the walked lot, walk-poll answers for that lot only
        static ulong sPlWalkLot; static int sPlWalkDoneMark, sPlWalkLotDone; static long sPlWalkAt;

        static string PlWalk()
        {
            Sim sel = Sim.ActiveActor;
            if (sel == null) return "clouded-preload: walk no armed clouded lot";
            // every armed lot still clouded, candidate points per PreloadCore.WalkTargets; the first a route plan from the selected Sim reaches
            ulong id = 0, firstId = 0; Lot lot = null, firstLot = null; Vector3 pos = Vector3.Invalid, firstPos = Vector3.Invalid;
            int tries = 0; bool planned = false, onLot = false;
            List<float[]> targets = PreloadCore.WalkTargets(kCldFarM);
            foreach (ulong cand in sPlTest)
            {
                if (planned || tries >= PreloadCore.kWalkMaxTries) break;
                Lot l = CbIndex(cand) >= 0 ? LotManager.GetLot(cand) : null;
                if (l == null) continue;
                Vector3 c = l.GetCenterPosition(), dir = sel.Position - c;
                float len = dir.Length();
                if (len < 1f) { onLot = true; continue; }
                dir = dir * (1f / len);
                foreach (float[] tg in targets)
                {
                    if (tries >= PreloadCore.kWalkMaxTries) break;
                    float rx, rz; PreloadCore.Rot(dir.x, dir.z, tg[0], out rx, out rz);
                    Vector3 d = new Vector3(rx, 0f, rz);
                    float t = PreloadCore.RayT(len, tg[1], s => CldDist(c + d * s, l));
                    if (t < 0f) continue;
                    Vector3 p = c + d * t;
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    if (!PreloadCore.WalkInBand(CldDist(p, l), kCldFarM)) continue;
                    if (firstLot == null) { firstId = cand; firstLot = l; firstPos = p; }
                    tries++;
                    bool ok = false;
                    try { Route r = sel.CreateRoute(); ok = r != null && r.PlanToPoint(p).Succeeded(); } catch (Exception) { ok = false; }
                    if (ok) { id = cand; lot = l; pos = p; planned = true; break; }
                }
            }
            if (!planned) { id = firstId; lot = firstLot; pos = firstPos; }   // none reached: the first point, so the answer shows it
            if (lot == null) return onLot ? "clouded-preload: walk Sim on the lot" : "clouded-preload: walk no armed clouded lot";
            InteractionInstance ii = Terrain.GoHere.GetSingleton(sel, pos).CreateInstance(Terrain.Singleton, sel, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(pos, false);
            PlClickHit(ii, pos);
            bool queued = sel.InteractionQueue.Add(ii);
            sPlWalkLot = id; sPlWalkDoneMark = PatchCounters()[kPlDone]; sPlWalkLotDone = 0; sPlWalkAt = CbNowUs();
            return "clouded-preload: walk lot=0x" + id.ToString("X16") + " from-m=" + (int)CldDist(sel.Position, lot) + " to-m=" + (int)CldDist(pos, lot) + " queued=" + queued
                + " planned=" + planned + " tries=" + tries;
        }

        static string PlWalkPoll()
        {
            if (sPlWalkLot == 0) return "clouded-preload: walk-poll no walk";
            PlLot p; string st = sPlLots.TryGetValue(sPlWalkLot, out p) ? (p.State == PreloadCore.kLoaded ? "loaded" : "requested") : "none";
            return "clouded-preload: walk-poll lot=0x" + sPlWalkLot.ToString("X16") + " lot-done=" + sPlWalkLotDone + " done-moved=" + (PatchCounters()[kPlDone] != sPlWalkDoneMark)
                + " state=" + st + " clouded=" + (CbIndex(sPlWalkLot) >= 0) + " s=" + (int)((CbNowUs() - sPlWalkAt) / 1000000);
        }

        // a player's click (ts3agent go_here): GoHere plans from Hit; without it the plan fails with no destination
        static void PlClickHit(InteractionInstance ii, Vector3 pos)
        {
            FieldInfo f = ii.GetType().GetField("Hit", BindingFlags.Public | BindingFlags.Instance);
            if (f == null || f.FieldType != typeof(GameObjectHit)) return;
            Lot at = LotManager.GetLotAtPoint(pos);
            GameObjectHit hit = new GameObjectHit(at != null && !at.IsWorldLot ? GameObjectHitType.LotTerrain : GameObjectHitType.Terrain);
            hit.mPoint = pos;
            hit.mId = at != null ? at.LotId : 0;
            f.SetValue(ii, hit);
        }
    }
}
