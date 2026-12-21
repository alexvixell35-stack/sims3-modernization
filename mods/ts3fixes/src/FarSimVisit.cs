using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // FS-12 of docs/340 §6.3 (2026-12-04): prebuild, loading-screen batching, visits live. Three switches, all default off,
    // each on top of the live driver (farsim + farsimt3 + farhold); prebuild and visits also need farsimring (FS-11's budget
    // and lead segments). Decisions docs/355 §8.8; rules without game types: FarSimVisitCore.cs. NOT RUN.
    //   - farsimprebuild: on near-scan frames, parked Sims whose time-to-view (FS-11) is under PrebuildLeadMs get their body
    //     and their waiting outfit built while still parked: FS-5's FarSimBuild only (stage 2a returns the parked Sim itself,
    //     never a second body; stage 2b would build here), then UnseenOutfitDefer's own apply of a deferred outfit. Each build
    //     takes one unit of the frame's GoLiveOpsPerFrame left after the restores; once per park episode. Budgeted restores
    //     count a hit (prebuilt) or a miss.
    //   - farsimloadbatch: at world load and travel return the far machine starts in World.OnWorldLoadFinished, which runs under
    //     the loading screen: EA's own handler (ToInWorldState) only queues a task that waits for the scene and then enters
    //     live mode [verified, decompiled]. There the first boundary pass runs whole (no slices into the first frames) and
    //     every eligible NPC farther than R_far + LoadMarginM from every load viewer gets FS-10's dwell credit (it cannot
    //     have been seen since the load), so it is GoFarPending before play starts. Until the first running live frame the
    //     park point may park (docs/345 §11 has no go-far on a loading screen; this switch overrides that) and parks take no
    //     GoFarOpsPerFrame budget. Whether EA runs Sim idle loops before the scene is ready is [inferred]: [5456] counts parks
    //     inside the window; parks after it keep the budget.
    //   - farsimvisitlive: on near-scan frames a parked Sim whose model state is FarVenue on a community lot near a viewer
    //     (FS-11's lead segments) goes live with reason visit (T15, budgeted, TTV order), picked in draw order under
    //     VisitLotMax per lot and VisitsPerHour per sim hour (both need ME-10). After T18 it gets EA's VisitCommunityLot at
    //     autonomous priority, so EA routes it there from where it went live (farsimplace refuses a lot inside the ring).
    //     A T16 household visit (model switch farsimvisit) gets EA's VisitLot to the active household's home at the visit hour
    //     (T16 + PrebuildMin), only where EA's own visit logic would send it: the lot's last-visit gate (kMinTimeSinceLastVisit
    //     ForActiveLot / ForNPCLot), no relationship below zero with a member, and VisitLot's Test (Lot.CommonVisitTest,
    //     autonomous) run by InteractionQueue.Add. Never a lot a household owns otherwise; nothing pushed during a save or travel.
    // Household, selected, unknown scope: never parked (GF1), so never prebuilt, armed or sent; every push re-checks
    // IsPlayerSim ([5461] must be 0). HouseholdToo is not read.
    // Leaks: prebuilt set (dropped at the restore, pruned to the parked set on scan frames), visit history (one sim hour),
    // venue table (dropped at T18 or when the record is no longer PendingLive), due table (taken once); all cleared on FsReset.
    // Counters [5450-5461]: prebuilds / outfits built ahead / budgeted restores found prebuilt / not prebuilt / load windows /
    // Sims armed at a load / parks inside a load window / visit go-lives requested / held back (cap or owned lot) / visit
    // pushes EA queued / pushes refused / player Sims reached at a push (must be 0).
    // Counters [26770-26771] (#977, 2026-12-21): errors of farsimprebuild (a prebuild threw) / farsimvisitlive (EA's Add threw,
    // also counted as refused). FarStackCheck "result" logs both (FarObjChecks.cs).
    public static partial class Fixes
    {
        const int kFsv = 5450, kFsvLogCap = 20;
        const int kFsvErr = 26770;  // [26770] farsimprebuild errors (a prebuild threw), [26771] farsimvisitlive errors (EA's visit Add threw)
        static readonly FarSimVisitCore sFsv = new FarSimVisitCore();
        static readonly Dictionary<ulong, ulong> sFsvVenue = new Dictionary<ulong, ulong>();  // id -> lot of a requested venue visit
        static readonly int[] sFsvBase = new int[12];
        static bool sFsvLoadOpen;
        static int sFsvScan = -1, sFsvLines;
        static ulong sFsvTestId, sFsvTestLot;  // repro only: this parked Sim is taken as FarVenue on this lot ("visit-arm")
        static Sim sFsvSim;

        static void FsvReset() { sFsv.Clear(); sFsvVenue.Clear(); sFsvLoadOpen = false; sFsvScan = -1; sFsvTestId = sFsvTestLot = 0; }

        // One far frame, after the restores (FsFrame). Near-scan frames only, except the due pushes.
        // shortcut: the venue and prebuild walks cover the whole parked set per near scan; put venue places and TTV into
        // FS-11's grid when parked counts reach the thousands (docs/355 §9).
        static void FsvFrame(long now)
        {
            int[] k = PatchCounters();
            FsvDuePushes(now);
            bool scan = k[kFr] != sFsvScan;
            sFsvScan = k[kFr];
            if (!scan || !FrOn()) return;
            List<ulong> stale = null;
            foreach (KeyValuePair<ulong, ulong> e in sFsvVenue) { FM.Rec r = sFs.Find(e.Key); if (r == null || r.State != FM.PendingLive) (stale ?? (stale = new List<ulong>())).Add(e.Key); }
            if (stale != null) foreach (ulong id in stale) sFsvVenue.Remove(id);
            if (ShortcutOn("farsimvisitlive")) FsvVenues(now);
            sFsv.Keep(delegate(ulong id) { return Fp.Parked(id) && !Fp.Woken(id); });
            if (ShortcutOn("farsimprebuild")) FsvLead();
        }

        static void FsvVenues(long now)
        {
            FM.Cfg cf = sFs.C;
            uint day = (uint)(now / cf.TicksPerDay);
            List<FarSimVisitCore.Cand> c = new List<FarSimVisitCore.Cand>();
            int[] k = PatchCounters();
            foreach (ulong id in Fp.Ids())
            {
                FM.Rec r = sFs.Find(id);
                if (r == null || Fp.Woken(id) || r.State < FM.FarHome || r.State > FM.VisitProposed) continue;
                ulong place = id == sFsvTestId ? sFsvTestLot : r.State == FM.FarVenue ? r.Place : 0;
                Lot lot = place != 0 ? LotManager.GetLot(place) : null;
                if (lot == null) continue;
                Vector3 at = lot.GetCenterPosition();
                if (!sFr.Near(FrCm(at.x), FrCm(at.z), cf.LiveRadiusCm)) continue;
                if (!lot.IsCommunityLot || lot.IsWorldLot || lot.Household != null) { k[kFsv + 8]++; continue; }  // owned lots: only EA's own visit logic
                c.Add(new FarSimVisitCore.Cand(id, place, FM.Draw(FM.Seed(cf.WorldSeed, id, FM.kModelVersion), r.Ep, day, r.Rev, FarSimVisitCore.SlotVisitLive)));
            }
            if (c.Count == 0) return;
            int capped;
            foreach (FarSimVisitCore.Cand x in sFsv.Pick(c, now, cf.Ticks(60), out capped))
            {
                sFsvVenue[x.Id] = x.Lot;
                sFs.Forced(x.Id, now, FM.WVisit);  // T15 reason visit: budgeted, TTV order (FpFrame)
                k[kFsv + 7]++;
            }
            k[kFsv + 8] += capped;
        }

        // farsimprebuild: parked Sims whose time-to-view is under PrebuildLeadMs, smallest first, with the budget left.
        static void FsvLead()
        {
            List<KeyValuePair<long, ulong>> q = new List<KeyValuePair<long, ulong>>();
            foreach (ulong id in Fp.Ids())
            {
                Sim s;
                if (Fp.Woken(id) || sFsv.IsBuilt(id) || !sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed) continue;
                long t = FrTtv(s);
                if (t <= sFsv.PrebuildLeadMs) q.Add(new KeyValuePair<long, ulong>(t, id));
            }
            q.Sort(delegate(KeyValuePair<long, ulong> a, KeyValuePair<long, ulong> b) { int t = a.Key.CompareTo(b.Key); return t != 0 ? t : a.Value.CompareTo(b.Value); });
            int[] k = PatchCounters();
            foreach (KeyValuePair<long, ulong> e in q)
            {
                Sim s = sFpSims[e.Value];
                if (IsPlayerSim(s)) continue;
                if (!sFr.TakeGoLive()) return;  // FS-11's per-frame budget, after this frame's restores
                sFsv.Mark(e.Value);
                k[kFsv]++;
                SimDescription d = s.SimDescription;
                try
                {
                    if (d == null || FarSimBuild(d, d.LotHome) != s) continue;  // FS-5: stage 2a answers with the parked Sim, never a second body
                    if (OdPrebuild(s.ObjectId.Value)) k[kFsv + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { k[kFsvErr]++; }
            }
        }

        // FS-11's restore queue, before each budgeted restore: a prebuild hit or miss.
        static void FsvRestored(ulong id)
        {
            bool hit = sFsv.Take(id);
            if (ShortcutOn("farsimprebuild")) PatchCounters()[hit ? kFsv + 2 : kFsv + 3]++;
        }

        // T18 / T19 of a restore with reason visit (FpDone). enteredAt: the PendingLive tick (T16: visit hour - PrebuildMin).
        static void FsvGoneLive(Sim s, ulong id, bool ok, long enteredAt)
        {
            ulong venue;
            bool isVenue = sFsvVenue.TryGetValue(id, out venue);
            sFsvVenue.Remove(id);
            if (id == sFsvTestId) sFsvTestId = 0;
            // only a resume on the Sim's own task (T18 in FpSleep / FpInline); the save and travel flushes run on another task
            if (!ok || sFs == null || s == null || s.HasBeenDestroyed || Simulator.CurrentTask != s.ObjectId || !ShortcutOn("farsimvisitlive")) return;
            if (isVenue) FsvPush(s, LotManager.GetLot(venue));
            else sFsv.Due(id, enteredAt + sFs.C.Ticks(sFs.C.PrebuildMin));  // T16: EA's VisitLot at the visit hour (docs/324 §3.9)
        }

        static void FsvDuePushes(long now)
        {
            List<ulong> due = sFsv.TakeDue(now);
            if (due == null) return;
            Household act = Household.ActiveHousehold;
            foreach (ulong id in due)
            {
                Sim s;
                sFsSims.TryGetValue(id, out s);
                if (ShortcutOn("farsimvisitlive")) FsvPush(s, act != null ? act.LotHome : null);
            }
        }

        // EA's own visit interaction at autonomous priority; InteractionQueue.Add runs its Test (EA refuses what EA would not do).
        static void FsvPush(Sim s, Lot lot)
        {
            int[] k = PatchCounters();
            string no = s == null || s.HasBeenDestroyed || s.SimDescription == null ? "Sim gone" : lot == null ? "no lot" : null;
            if (no == null && IsPlayerSim(s)) { k[kFsv + 11]++; no = "household, selected or unknown scope"; }
            if (no == null && lot.IsCommunityLot && lot.Household != null) no = "a household owns the lot";
            if (no == null && !lot.IsCommunityLot) no = FsvHhGate(s, lot);
            bool ok = false;
            if (no == null)
            {
                InteractionDefinition def = lot.IsCommunityLot ? VisitCommunityLot.Singleton : VisitLot.Singleton;
                try { ok = s.InteractionQueue.Add(def.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true)); }
                catch (ResetException) { throw; }
                catch (Exception) { k[kFsvErr + 1]++; }
                if (!ok) no = "EA's test refused";
            }
            k[ok ? kFsv + 9 : kFsv + 10]++;
            if (sFsvLines++ < kFsvLogCap)
                ShortcutLog("farsimvisitlive: " + (s != null && !s.HasBeenDestroyed ? s.FullName : "?") + (ok ? " visits " : " does not visit ") + (lot != null ? lot.Name : "-") + (no != null ? " (" + no + ")" : ""));
        }

        // A residential lot: the gates of EA's score that VisitLot's Test does not run (docs/347 §2.3 steps 4 and 6).
        static string FsvHhGate(Sim s, Lot lot)
        {
            Household h = lot.Household;
            if (h == null) return "no household on the lot";
            float need = h == Household.ActiveHousehold ? FsvTunable("kMinTimeSinceLastVisitForActiveLot", 24f) : FsvTunable("kMinTimeSinceLastVisitForNPCLot", 3f);
            if (SimClock.ElapsedTime(TimeUnit.Hours, lot.TimeOfLastVisit, SimClock.CurrentTime()) < need) return "lot visited within " + need + " h";
            foreach (SimDescription m in h.SimDescriptions)
            {
                Relationship rel = m != null ? Relationship.Get(s.SimDescription, m, false) : null;
                if (rel != null && rel.LTR != null && rel.LTR.Liking < 0f) return "relationship below zero with " + m.FullName;
            }
            return null;
        }

        // EA's tuning value of a Lot static (not public); the fallback is EA's default (docs/347 §2.3 step 4).
        static float FsvTunable(string name, float dflt)
        {
            try { FieldInfo f = typeof(Lot).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); if (f != null) return (float)f.GetValue(null); }
            catch (Exception) { }
            return dflt;
        }

        // farsimloadbatch, World.OnWorldLoadFinished after FsStart (under the loading screen).
        static void FsvLoad()
        {
            if (!ShortcutOn("farsimloadbatch") || sFs == null || !FsoLive()) return;
            int[] k = PatchCounters();
            long now = SimClock.CurrentTicks;
            sFsvLoadOpen = true;
            k[kFsv + 4]++;
            FsPassBegin(now);
            int armed = 0, edge = sFs.C.FarRadiusCm + sFsv.LoadMarginCm;
            try
            {
                for (int i = 0; i < sFsPass.Count; i++)
                {
                    Sim s = sFsPass[i];
                    FsOne(s, now, true);
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || !s.InWorld || IsPlayerSim(s)
                        || s.SimInRabbitHolePosture || Fp.Parked(s.SimDescription.SimDescriptionId) || FsDistCm(s.Position) <= edge) continue;
                    if (FscForce(s, now) == null) armed++;  // FS-10's dwell credit, then the machine's own T1
                }
                FsPassEnd(now);
            }
            finally { sFsPassAt = -1; sFsNextPass = now + sFs.C.Ticks(sFs.C.BoundaryPassMin); }
            k[kFsv + 5] += armed;
            DiagLine("farsimloadbatch: load window open: " + sFsPass.Count + " Sims passed, " + armed + " armed (beyond R_far + " + sFsv.LoadMarginCm / 100 + " m of every load viewer)");
        }

        // The first running live frame closes the window (FsFrame).
        static void FsvLoadEnd()
        {
            sFsvLoadOpen = false;
            DiagLine("farsimloadbatch: load window closed: parked inside it " + PatchCounters()[kFsv + 6] + " (session total), GoFarPending now " + FsvPending());
        }

        static int FsvPending() { int n = 0; if (sFs != null) for (int i = 0; i < sFs.Count; i++) if (sFs.At(i).State == FM.GoFarPending) n++; return n; }

        // FarSimShadow "set <key> <n>" keys of FS-12.
        static bool FsvSet(string key, int v)
        {
            switch (key)
            {
                case "VisitLotMax": sFsv.VisitLotMax = Math.Max(0, v); return true;
                case "VisitsPerHour": sFsv.VisitsPerHour = Math.Max(0, v); return true;
                case "PrebuildLeadMs": sFsv.PrebuildLeadMs = Math.Max(0, v); return true;
                case "LoadMarginM": sFsv.LoadMarginCm = Math.Max(0, v) * 100; return true;
            }
            return false;
        }

        // Harness checks (repros farsim-fs12-prebuild, farsim-fs12-visit: reflect_call Ts3Fixes.Fixes.FarSimVisitCheck "<mode>").
        // "expect broken": the three switches off, nothing prebuilt or requested, no window. "arm": base counters.
        // "prebuild expect fixed": prebuilds and prebuilt restores > 0, budget over 0, nothing half built. "load expect fixed"
        // (after a reload with farsimloadbatch on): a window opened and closed. "visit-arm": the lowest parked Sim is taken as
        // FarVenue on the community lot nearest the camera that lies 300 m or more from its parked spot (test override of the
        // model state only), camera to that lot. "visit expect fixed": requested, EA queued the push, the Sim is live, no player
        // Sim reached; then Camera.FollowSim on it (never a selection: docs/355 §8.4). "unfollow": Camera.UnlockFromSim.
        public static string FarSimVisitCheck(string what)
        {
            string r;
            try { r = FsvCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsimvisit check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("farsimvisit check: " + r);
            return r;
        }

        static int FsvD(int i) { return PatchCounters()[kFsv + i] - sFsvBase[i]; }

        static string FsvCheck(string what)
        {
            int[] k = PatchCounters();
            string why;
            if (what == "expect broken")
                return !ShortcutOn("farsimprebuild") && !ShortcutOn("farsimvisitlive") && !ShortcutOn("farsimloadbatch") && sFsv.Built == 0 && sFsvVenue.Count == 0 && !sFsvLoadOpen
                    ? "as expected: FS-12 switches off, nothing prebuilt, no visit requested, no load window"
                    : "WRONG: prebuilt " + sFsv.Built + ", visits requested " + sFsvVenue.Count + ", load window " + sFsvLoadOpen;
            if (what == "arm") { Array.Copy(k, kFsv, sFsvBase, 0, sFsvBase.Length); return "armed: base counters taken"; }
            if (what == "unfollow") { Camera.UnlockFromSim(); return "armed: camera unlocked"; }
            if (what == "load expect fixed")
            {
                bool whole = FscWhole(out why);
                // the window stays open while the game is frozen after the load (paused); it must be closed once it runs
                return (FsvD(4) > 0 && (!sFsvLoadOpen || SimFrozenOrNotLive()) && k[kFsv + 11] == 0 && whole ? "as expected: " : "WRONG: ") + "load windows " + FsvD(4) + ", armed " + FsvD(5)
                    + ", parked inside a window " + FsvD(6) + ", window open " + sFsvLoadOpen + ", GoFarPending " + FsvPending() + "; " + why;
            }
            if (sFs == null || !FrOn()) return "WRONG: ring not running (farsim + farsimt3 + farhold + farsimring on, farsimshadow off, FarSimShadow start)";
            if (what == "prebuild expect fixed")
            {
                bool whole = FscWhole(out why);
                return (FsvD(0) > 0 && FsvD(2) > 0 && k[kFr + 4] == 0 && whole ? "as expected: " : "WRONG: ") + "prebuilds " + FsvD(0) + ", outfits " + FsvD(1)
                    + ", restores prebuilt " + FsvD(2) + ", not prebuilt " + FsvD(3) + ", budget over " + k[kFr + 4] + ", prebuilt set " + sFsv.Built + "; " + why;
            }
            if (what == "visit-arm")
            {
                Sim pick = null;
                foreach (ulong id in Fp.Ids()) { Sim s; if (sFpSims.TryGetValue(id, out s) && s != null && !s.HasBeenDestroyed && FpAsleep(s)) { pick = s; break; } }
                if (pick == null) return "WRONG: nothing parked (force-arm first)";
                Vector3 cam = CameraController.GetTarget();
                Lot best = null;
                float bd = 0f;
                foreach (object o in LotManager.AllLots)
                {
                    Lot l = o as Lot;
                    if (l == null || !l.IsCommunityLot || l.IsWorldLot || l.Household != null) continue;
                    Vector3 c = l.GetCenterPosition();
                    float px = c.x - pick.Position.x, pz = c.z - pick.Position.z, cx = c.x - cam.x, cz = c.z - cam.z;
                    if (px * px + pz * pz < 300f * 300f) continue;  // the ring must not restore it by its parked spot
                    if (best == null || cx * cx + cz * cz < bd) { best = l; bd = cx * cx + cz * cz; }
                }
                if (best == null) return "WRONG: no community lot 300 m or more from the parked Sim";
                sFsvSim = pick; sFsvTestId = pick.SimDescription.SimDescriptionId; sFsvTestLot = best.LotId;
                Array.Copy(k, kFsv, sFsvBase, 0, sFsvBase.Length);
                CameraController.RequestLerpToTarget(best.GetCenterPosition(), 1f, false);
                return "armed: " + pick.FullName + " taken as FarVenue on " + best.Name + ", camera there";
            }
            if (what == "visit expect fixed")
            {
                bool whole = FscWhole(out why);
                Sim s = sFsvSim;
                bool live = s != null && !s.HasBeenDestroyed && !FpAsleep(s);
                bool ok = FsvD(7) > 0 && FsvD(9) > 0 && k[kFsv + 11] == 0 && live && whole;
                if (ok) Camera.FollowSim(s, false);  // watch it route in; never a selection (docs/355 §8.4)
                return (ok ? "as expected: " : "WRONG: ") + "visits requested " + FsvD(7) + ", held back " + FsvD(8) + ", pushes queued " + FsvD(9) + ", refused " + FsvD(10)
                    + ", player Sims at a push " + k[kFsv + 11] + ", Sim live " + live + "; " + why;
            }
            return "WRONG: unknown mode " + what;
        }
    }
}
