using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // farsimt3, FS-7 of docs/340 §6.3 (2026-12-04, default off): go-far at the park point and go-live, docs/355 §3-4.
    // Rules and the undo order: FarSimParkCore.cs. This file adds the game side:
    //   - the park point (docs/355 §8 P1): the end of LoopIdleHook.IdleHook, i.e. after EA's idle call and before EA's
    //     autonomy test, on the Sim's own task. Every other Sim returns after one record lookup. A GoFarPending Sim tests
    //     GF1-GF3 (scope, safe point on its own task, unseen), takes the snapshot (GF4), then the park (GF5, hold first).
    //   - the T4 gate (docs/345 §6.5: no T4 without farhold): FarHoldSim (FS-8, FarHoldSims.cs) refuses while farhold is off
    //     or in shadow and for player Sims; then the go-far stops there: nothing is written, one capped "would park" line,
    //     counter [5172], and the record stays GoFarPending until its T3 timeout (GF7: never forced). No switch parks a Sim
    //     without the hold (owner review, issue #841).
    //   - FS-8 wakes (FpWakeNow, FpPushed): an alarm of the Sim (or its description) about to fire, a career level change,
    //     an EA push. The first two restore at once from the calling task, before EA's code runs; a push wakes the task.
    //   - parked (farhold on): the Sim's task sleeps forever (mechanism c). GF6 is asserted at the sleep call. Our wake: T18,
    //     or T19 when the restore fell back; a foreign wake restores inline (eaPush, foreignWake); a reset or destroy of the
    //     sleeping task undoes everything in the finally (T15 / T24).
    //   - restore on the shadow task (FpFrame): checks of lines 1-6 (line 1 through FS-5's FarSimBuild), the fallback of
    //     line 8, unpark (unhide, SimUpdate back, hold released), wake; T19 after WakeTimeoutTicks 30 without a resume.
    //     4 restores per frame for near / ring / trigger / due / visit in id order; with farsimring (FS-11, FarSimRing.cs) in
    //     TTV order, GoLiveOpsPerFrame a frame, and parks GoFarOpsPerFrame a frame (line 7); forced reasons at once.
    //   - save flush (docs/355 §3.4, P2): EA saves task stacks (docs/242), so every parked Sim is unparked and woken before
    //     EA's save; the .sims3 holds a plain live EA Sim whose woken task resumes into EA's loop. No sidecar line: model v1
    //     keeps nothing a load needs (docs/345 §9.1, after a load every Sim is Live). Never far state in the .sims3.
    //   - switch off, stand-down to empty, quit: every parked Sim unparked and woken in id order, no budget (FsReset).
    //   - FS-9 (FarSimLive.cs): observation requests restore through this queue (reason observed, forced); the motive phase
    //     at the park; relationship drift before each restore's checks and at the flush (line 5 counts player-pair writes).
    // Household, selected, unknown scope: GF1 (FsExcl, IsPlayerSim) and the ownership claim both refuse; HouseholdToo is
    // not read. Leaks: one park record + one Sim ref per parked Sim, one tried entry per pending episode; all dropped at
    // T18 / T19 / T24 and on FsReset.
    // Counters [5170-5179]: parked now / parks (T4 at the park point) / would park: hold refused (T4 gate) / park-point waits
    // (GF2 or GF3 not met) / goFarAborted (GF5 undo) / go-lives at the resume (T18) / goLiveFallback (line 8) / must stay 0:
    // goLiveReset, GF6 failures, wake timeouts / restore check failures (lines 1-6) / foreign wakes.
    public static partial class Fixes
    {
        const int kFpC = 5170, kFpWakeTicks = 30, kFpPerFrame = 4, kFpLogCap = 20;
        const int kGf1 = 1, kGf2 = 2, kGf3 = 4;
        static FarSimParkCore sFpCore;
        static FarSimParkCore Fp { get { return sFpCore ?? (sFpCore = new FarSimParkCore(sFso)); } }  // lazy: sFso lives in another file
        static readonly Dictionary<ulong, Sim> sFpSims = new Dictionary<ulong, Sim>();
        static readonly Dictionary<ulong, long> sFpTried = new Dictionary<ulong, long>();  // id -> EnteredAt of the pending episode the hold refused
        static int sFpLines, sFpWait, sFpFallback, sFpMust0;
        // [5177] by site, for the check lines: GF6 / Unpark refused / abandon error / fallback error (EA reset) / wake timeout /
        // unpark-all error. One counter cannot say which rule broke, and a rerun costs a game session.
        static readonly int[] sFpMust0By = new int[6];
        static void FpMust0(int site) { sFpMust0++; sFpMust0By[site]++; }
        static string FpMust0Why()
        {
            int[] b = sFpMust0By;
            return sFpMust0 == 0 ? "" : " (gf6 " + b[0] + ", unpark " + b[1] + ", abandon " + b[2] + ", fallback " + b[3] + ", timeout " + b[4] + ", flush " + b[5] + ")";
        }
        static FieldInfo sFpUpd;

        static FieldInfo FpUpdField() { return sFpUpd ?? (sFpUpd = typeof(Sim).GetField("mSimUpdateId", BindingFlags.Instance | BindingFlags.NonPublic)); }
        static ObjectGuid FpUpdateId(Sim s) { FieldInfo f = FpUpdField(); return f != null ? (ObjectGuid)f.GetValue(s) : ObjectGuid.InvalidObjectGuid; }

        sealed class FpOps : FarSimParkCore.IOps
        {
            public Sim S; public long Now; public bool FakeHold, Inline;  // FakeHold: FarSimParkCheck only, always with a FailStep
            bool Gone { get { return S == null || S.HasBeenDestroyed; } }
            public bool Hold(ulong id) { return FakeHold || (!Gone && FarHoldSim(S.ObjectId.Value, FarHoldCore.OwnerFS)); }
            public void Unhold(ulong id) { if (!FakeHold && S != null) FarReleaseSim(S.ObjectId.Value); }
            public bool Unqueue(ulong id) { AutonomyManager.RemoveActor(S); return true; }
            public bool DropUpdate(ulong id)
            {
                FieldInfo f = FpUpdField();
                ObjectGuid g = FpUpdateId(S);
                if (f == null || g == ObjectGuid.InvalidObjectGuid) return false;
                Simulator.DestroyObject(g);
                f.SetValue(S, ObjectGuid.InvalidObjectGuid);  // as Sim.Dispose
                return true;
            }
            public bool AddUpdate(ulong id)
            {
                if (Gone || FpUpdateId(S) != ObjectGuid.InvalidObjectGuid) return true;
                FpUpdField().SetValue(S, Simulator.AddObject(new SimUpdate(S)));  // as Sim.OnStartup
                return true;
            }
            public bool Hide(ulong id, bool on)
            {
                if (Gone) return true;
                S.SetOpacity(on ? 0f : 1f, on ? 0f : 0.2f);  // EA's low-LOD hide / unhide (SimUpdate.Simulate)
                S.WasHiddenForLowAutonomy = on;
                return true;
            }
            public bool T4(ulong id)
            {
                FM.Rec r = sFs != null ? sFs.Find(id) : null;
                if (r == null || r.State != FM.GoFarPending) return false;
                Lot lc = S.LotCurrent, home = S.SimDescription.LotHome;
                bool parked = S.SimInRabbitHolePosture || (lc != null && !lc.IsWorldLot && !sFsHhLots.Contains(lc));
                sFs.Boundary(id, Now, FM.XNone, FsDistCm(S.Position), parked, false, true, home != null ? home.LotId : 0);
                return r.State >= FM.FarHome && r.State <= FM.VisitProposed;
            }
            public bool Wake(ulong id) { if (!Inline && !Gone) Simulator.Wake(S.ObjectId, false); return true; }
        }

        static FpOps FpOpsFor(Sim s) { FpOps o = new FpOps(); o.S = s; o.Now = SimClock.CurrentTicks; return o; }

        // An FpOps never lives in a frame that can wait (the sleep, the fallback's safe-spot test, the visit push): it is ours,
        // and on a saved stack it drops the Sim's task. Each use outside the park is one of these calls.
        static int FpResumed(Sim s, ulong id, out bool fb) { return Fp.Resumed(id, FpOpsFor(s), out fb); }
        static void FpDrop(Sim s, ulong id) { Fp.Drop(id, FpOpsFor(s)); }
        // inline: the Sim's own task, so no wake. false: the unpark was refused and the record dropped.
        static bool FpUnpark(Sim s, ulong id, long now, bool fallback, bool inline)
        {
            FpOps ops = FpOpsFor(s);
            ops.Inline = inline;
            if (Fp.Unpark(id, ops, now, fallback)) return true;
            FpMust0(1);
            Fp.Drop(id, ops);
            return false;
        }

        // GF1-GF3 (docs/355 §3.1), every line read: bit kGf1 scope / eligibility, kGf2 safe point on the Sim's own task,
        // kGf3 seen (on screen, inside R_far of the pass's viewer points, on a household or viewer lot, a near trigger).
        static int FpGate(Sim s, out int excl)
        {
            excl = FsExcl(s);
            int bad = excl != FM.XNone || sSaveBarrier || SaveInProgress() ? kGf1 : 0;   // docs/412 §3.2.1: no Sim parks inside a save window; an async save is only queued, the barrier thawed (audit 1222 F5)
            if (Simulator.CurrentTask != s.ObjectId || !FsSafe(s)) bad |= kGf2;
            Lot lc = s.LotCurrent;
            if (lc == null || sFs == null || sFsViewers.Count == 0 || World.IsObjectOnScreen(s.ObjectId) || FsDistCm(s.Position) <= sFs.C.FarRadiusCm
                || sFsHhLots.Contains(lc) || FsTrigger(s, lc)) bad |= kGf3;
            return bad;
        }

        // The park point, end of LoopIdleHook.IdleHook. One record lookup for every Sim that is not GoFarPending.
        // This frame sleeps (in FpSleep): it holds me, d and id only. Everything with a record of ours is in FpTryPark, which returns
        // before the sleep (an FM.Rec local here gets the Sim's whole task refused at a save, docs/handoff/sleepers-triage-1225.md).
        static void FpIdle(Sim me)
        {
            if (sFs == null || me == null) return;
            SimDescription d = me.SimDescription;
            if (d == null) return;
            ulong id = d.SimDescriptionId;
            if (FpTryPark(me, d, id)) FpSleep(me, id);  // yields; a ResetException passes through after the undo
        }

        // true = parked now, the caller sleeps
        static bool FpTryPark(Sim me, SimDescription d, ulong id)
        {
            FM.Rec r = sFs.Find(id);
            if (r == null || r.State != FM.GoFarPending || !FsoLive() || (SimFrozenOrNotLive() && !sFsvLoadOpen)) return false;  // FS-12: a load window may park
            long tried;
            if (sFpTried.TryGetValue(id, out tried) && tried == r.EnteredAt) return false;  // the hold refused this episode: T3 at the timeout
            long now = SimClock.CurrentTicks;
            int res;
            try
            {
                // nothing here yields; an error must never reach EA's loop (it would reset the Sim)
                int excl, bad = FpGate(me, out excl);
                if ((bad & kGf1) != 0) { sFs.Boundary(id, now, excl, 0, false, false, false, 0); return false; }  // T2; a scope reason counts farsimHhBlockedAtGoFar
                if (bad != 0) { sFpWait++; return false; }  // wait for the next idle pass (GF7)
                if (!FrGoFarOk()) { sFpWait++; return false; }  // FS-11 spread queue: this frame's parks are used up
                if (!sFsSnap.ContainsKey(id)) FsSnapTake(me, d, id, now);  // GF4: the snapshot before the first write
                res = Fp.Park(id, IsPlayerSim(me), FpOpsFor(me));
                if (res == FarSimParkCore.kAborted) sFs.Forced(id, now, FM.WNoSafePoint);  // GF5: undone, then T2
                else if (res != FarSimParkCore.kOk)
                {
                    sFpTried[id] = r.EnteredAt;
                    if (res == FarSimParkCore.kHoldRefused && sFpLines++ < kFpLogCap)
                        ShortcutLog("farsimt3: would park " + me.FullName + " (T4 gate: FarHoldSim refused; no T4 without the hold, docs/345 §6.5, FS-8)");
                }
                if (res != FarSimParkCore.kOk) FpkCounters();
            }
            catch (Exception) { PatchCounters()[kFsErrors]++; return false; }
            if (res != FarSimParkCore.kOk) return false;
            sFpSims[id] = me;
            if (sFsvLoadOpen) PatchCounters()[kFsv + 6]++;  // FS-12: parked inside a load window
            FpkCounters();
            try { FslPhase(me, id); } catch (Exception) { PatchCounters()[kFsl + 8]++; }  // FS-9: the model's motive phase (FarSimLive.cs)
            return true;
        }

        // Mechanism c (docs/355 §3.2 step 6): the Sim's own task sleeps with EA's forever value until a wake.
        static void FpSleep(Sim me, ulong id)
        {
            if (FpUpdateId(me) != ObjectGuid.InvalidObjectGuid) { FpMust0(0); FpInline(me, id); return; }  // GF6
            bool done = false;
            try
            {
                Simulator.Sleep(uint.MaxValue);  // clamped to 0xFFFFFC17, never counted down (docs/341 §9.1)
                bool fb;
                long now = SimClock.CurrentTicks;
                int w = FpResumed(me, id, out fb);
                if (w == FarSimParkCore.WForeign) FpInline(me, id);
                else if (w == FarSimParkCore.WOurs) FpDone(id, now, !fb);
                done = true;
            }
            finally { if (!done) FpAbandon(me, id); }
            FpkCounters();
        }

        static void FpDone(ulong id, long now, bool ok)
        {
            Sim s;
            sFpSims.TryGetValue(id, out s);
            sFpSims.Remove(id);
            long at = FpGoLiveDone(id, now, ok);
            if (at >= 0) FsvGoneLive(s, id, ok, at);  // FS-12 farsimvisitlive: EA's visit push after T18 (FarSimVisit.cs)
        }

        // Its own frame: no FM.Rec under the visit push. Returns a visit's EnteredAt, else -1.
        static long FpGoLiveDone(ulong id, long now, bool ok)
        {
            FM.Rec r = sFs != null ? sFs.Find(id) : null;
            if (r == null || r.State != FM.PendingLive) return -1;
            long at = r.Why == FM.WVisit ? r.EnteredAt : -1;
            sFs.GoLiveDone(id, now, ok);  // T18 / T19 when EA runs the Sim (docs/355 §3.3)
            return at;
        }

        // Foreign wake or GF6: the Sim's own task is running, so the restore runs here, without a wake.
        static void FpInline(Sim me, ulong id)
        {
            long now = SimClock.CurrentTicks;
            if (sFs != null) sFs.Forced(id, now, FM.WEaPush);  // T15
            int bad = FpChecks(me, id, true, FslDrift(me, id, now));  // FS-9: drift before the checks (line 5)
            if (bad != 0) FpFallback(me);
            FpUnpark(me, id, now, bad != 0, true);
            bool fb;
            if (FpResumed(me, id, out fb) != FarSimParkCore.WOurs) fb = true;
            FpDone(id, now, !fb);
        }

        // The sleeping task was torn down (EA's reset, destroy): every mark undone, then T15 + T19, or T24 for a gone Sim.
        static void FpAbandon(Sim me, ulong id)
        {
            try
            {
                FpDrop(me, id);
                sFpSims.Remove(id);
                if (sFs == null) return;
                if (me.HasBeenDestroyed) { sFs.Gone(id); return; }
                long now = SimClock.CurrentTicks;
                sFs.Forced(id, now, FM.WEaPush);
                FpDone(id, now, false);
            }
            catch (Exception) { FpMust0(2); }
        }

        // FpChecks helpers (docs/1016): they never wait, so no FM.Rec or motive enumerator lives in a frame that can be saved.
        static int FpRecWhy(ulong id)
        {
            FM.Rec r = sFs != null ? sFs.Find(id) : null;
            return r != null ? r.Why : -1;
        }

        static bool FpMotivesInRange(Sim s)
        {
            bool ok = true;
            if (s.Autonomy != null && s.Autonomy.Motives != null)
                foreach (Motive m in s.Autonomy.Motives.AllMotives) if (m != null && (m.Value < -100.5f || m.Value > 100.5f)) ok = false;
            return ok;
        }

        // Restore checks of lines 1-6 (docs/355 §4); bits = 1 << line. inline: the Sim's own task (foreign wake).
        static int FpChecks(Sim s, ulong id, bool inline, int driftBad)
        {
            FarSimParkCore.Facts f = new FarSimParkCore.Facts();
            SimDescription d = s.SimDescription;
            int why = FpRecWhy(id);
            try
            {
                f.OneInstance = d != null && d.CreatedSim == s && FarSimBuild(d, null) == s;  // FS-5: returns the live Sim, never a second
                f.Owned = Fp.Own.Owned(id);
                f.SpotFromEa = s.InWorld && s.LotCurrent != null;  // stage 2a: the object never moved since EA put it there
                f.OnScreen = World.IsObjectOnScreen(s.ObjectId);
                f.ViewReason = why == FM.WObserved;
                f.MotivesInRange = FpMotivesInRange(s);
                f.QueueEmpty = s.InteractionQueue != null && s.InteractionQueue.Count == 0;
                f.EaPush = inline || why == FM.WEaPush;
                f.OutfitOk = s.CurrentOutfitCategory != OutfitCategories.None;
                f.AgeOk = d != null && (d.AgingState == null || !d.AgingState.IsAgingInProgress());
                f.AtWork = s.IsAtWork;
                f.Standing = s.Posture is Sim.StandingPosture;
                f.NoCarry = s.Parent == null;
                f.DriftWrites = driftBad;  // FS-9: drift writes that reached a player pair (FarSimLive.FslDrift)
            }
            catch (Exception) { f.OneInstance = false; }
            int bad = Fp.Check(f);
            if (bad != 0 && sFpLines++ < kFpLogCap) ShortcutLog("farsimt3: restore check failed for " + s.FullName + ": lines 0x" + bad.ToString("x") + " (bit = 1 << line, docs/355 §4); fallback");
            return bad;
        }

        // Line 8: home through EA, logged once; if that fails, EA's reset. Never half built: the caller unparks after it.
        static bool FpFallback(Sim s)
        {
            sFpFallback++;
            bool ok = false;
            // Kept synchronous (sNoYield, RouteBackoff.cs): EA's safe-spot test plans routes, and a yield there lets a second
            // restore of the same Sim start inside this one (the next frame, Hook A, the Sim's own loop). The loser's Unpark
            // is then refused: [5177] and EA's reset on a Sim that has just gone live. Inferred cause of [5177] 2 in
            // farstack4-1204 (farsim-fs10-force): route yields in a non-Sim task beside each count; FpMust0Why names the site.
            sNoYield++;
            try { ok = s.AttemptToPutInSafeLocation(true); } catch (Exception) { } finally { sNoYield--; }
            if (!ok) { FpMust0(3); try { s.SetObjectToReset(); } catch (Exception) { } }
            if (sFpLines++ < kFpLogCap) ShortcutLog("farsimt3: go-live fallback for " + s.FullName + (ok ? ": sent home through EA" : ": EA reset"));
            return ok;
        }

        // The restore queue, one sim frame on the shadow task (after the drain).
        static void FpFrame(long now)
        {
            if (Fp.Count == 0) return;
            int budget = kFpPerFrame;
            List<KeyValuePair<long, ulong>> q = FrOn() ? new List<KeyValuePair<long, ulong>>() : null;  // FS-11: TTV order, GoLiveOpsPerFrame
            foreach (ulong id in Fp.Ids())
            {
                FM.Rec r = sFs.Find(id);
                Sim s;
                if (!sFpSims.TryGetValue(id, out s)) continue;
                if (s == null || s.HasBeenDestroyed) { Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id); continue; }  // T24 came first (FsGonePoll)
                if (r == null || r.State != FM.PendingLive || Fp.Woken(id)) continue;
                bool forced = r.Why != FM.WNear && r.Why != FM.WRing && r.Why != FM.WTrigger && r.Why != FM.WDue && r.Why != FM.WVisit;
                if (!forced && q != null) { q.Add(new KeyValuePair<long, ulong>(FrTtv(s), id)); continue; }
                if (!forced && budget-- <= 0) continue;
                FpRestore(s, id, now);
            }
            if (q != null && q.Count > 0) FrRestoreQueue(q, now);
            List<ulong> late = Fp.TimedOut(now, kFpWakeTicks);
            if (late != null) foreach (ulong id in late)
            {
                Sim s;
                sFpSims.TryGetValue(id, out s);
                FpMust0(4);
                Fp.Drop(id, FpOpsFor(s));
                if (s != null && !s.HasBeenDestroyed) { FpFallback(s); try { s.SetObjectToReset(); } catch (Exception) { } }
                FpDone(id, now, false);  // T19
            }
            FpkCounters();
        }

        // One restore (docs/355 §3.3): checks of lines 1-6, the line-8 fallback, unpark (row released), wake.
        static void FpRestore(Sim s, ulong id, long now)
        {
            UhRestoreCheck(s);   // docs/385 §4: a parked Sim on a clouded lot pages it in first (must be 0, unloaddesimfar)
            int bad = FpChecks(s, id, false, FslDrift(s, id, now));  // FS-9: drift before the checks (line 5)
            if (bad != 0) FpFallback(s);
            else FrPlaceMove(s, id);  // FS-11 farsimplace (default off): to the lot of F(t) while hidden
            if (!FpUnpark(s, id, now, bad != 0, false)) { try { s.SetObjectToReset(); } catch (Exception) { } }
        }

        // Parked and not yet woken: its task still sleeps in our park loop.
        static bool FpAsleep(Sim s)
        {
            SimDescription d = s == null || sFpCore == null ? null : s.SimDescription;
            return d != null && Fp.Parked(d.SimDescriptionId) && !Fp.Woken(d.SimDescriptionId);
        }

        // FS-8 (docs/355 §8.2): the Sim leaves the park now, from another task, before EA's code reaches it: one of its alarms
        // is about to fire (Hook A), or a career level change. EA's event is the forced reason (T15 eaPush), outside the budget.
        static bool FpWakeNow(Sim s)
        {
            if (!FpAsleep(s)) return false;
            ulong id = s.SimDescription.SimDescriptionId;
            long now = SimClock.CurrentTicks;
            if (sFs != null) sFs.Forced(id, now, FM.WEaPush);
            FpRestore(s, id, now);
            FpkCounters();
            return true;
        }

        // FS-8 eaPush (docs/355 §3.2: EA never wakes a parked Sim): an interaction added to a parked Sim's queue wakes its task;
        // the park loop finds a foreign wake and restores inline on the Sim's own task (step 6), then the Sim runs it.
        static void FpPushed(Sims3.Gameplay.Interactions.InteractionInstance ii)
        {
            try
            {
                Sim s = ii.InstanceActor, t = ii.Target as Sim;
                if (t != null && t != s && sFs != null && FpAsleep(t) && IsPlayerSim(s)) FslSeen(t);  // FS-9: a household Sim starts an interaction with a parked Sim (observed)
                if (!FpAsleep(s)) return;
                PatchCounters()[kFhs + 6]++;
                Simulator.Wake(s.ObjectId, false);
            }
            catch (Exception) { PatchCounters()[kFhs + 8]++; }
        }

        // Before EA's save (DisposeSaveHook.SaveHook). EA saves every script task's stack (TaskStateCollection, docs/242), so a
        // parked Sim would be saved inside our sleep: every parked Sim is unparked and woken first (T15 flush, T18), and the
        // save holds a woken task that resumes into EA's loop after the save or the next load (P2). Re-park by the normal rules.
        static int sFpFlushes, sFpAfterFlush;  // FS-8: parked Sims left when EA saves (must be 0), read by the save check
        static void FpSaveFlush() { try { ScnSaveFlush(); } catch (Exception) { } /* farscene first (FarScene.cs): kept out of DisposeSaveHook.SaveHook, whose body must not change */ try { FsbSaveFlush(); } catch (Exception) { } /* farschoolbus: our bus never reaches the save (FarSchoolBus.cs) */ Ft4Flush(true); if (sFpCore != null && Fp.Count != 0) FpUnparkAll(true); sFpFlushes++; sFpAfterFlush = sFpCore != null ? Fp.Count : 0; }

        // FsReset (switch off, quit) and the save flush: every parked Sim unparked and woken, id order, no budget (docs/355 §3.4).
        static void FpUnparkAll(bool flush)
        {
            Ft4Flush(false, flush);  // FS-16: placeholders rebuilt first (FarSimT4.cs); world quit drops them; flush = save / travel: clouding takes stay held (docs/410 S2)
            if (sFpCore != null)
                foreach (ulong id in Fp.Ids())
                {
                    Sim s;
                    sFpSims.TryGetValue(id, out s);
                    FpOps ops = FpOpsFor(s);
                    if (flush) FslDrift(s, id, ops.Now);  // FS-9: drift at the save or travel flush (docs/345 §6.4)
                    try { Fp.Clear(id, ops); if (!Fp.Woken(id)) ops.Wake(id); } catch (Exception) { FpMust0(5); }
                    Fp.Drop(id, ops);  // the Sim's loop then finds no record and returns into EA's loop
                    if (flush) { sFpSims.Remove(id); if (sFs != null) { sFs.Forced(id, ops.Now, FM.WFlush); FpDone(id, ops.Now, true); } }
                }
            if (flush) { FpkCounters(); return; }
            sFpSims.Clear(); sFpTried.Clear();
            if (sFpCore != null) { Fp.Reset(); FpkCounters(); }
        }

        // T24 by polling (FsGonePoll): a parked Sim whose object is gone.
        static void FpGone(ulong id)
        {
            if (sFpCore == null || !Fp.Parked(id)) return;
            Sim s;
            sFpSims.TryGetValue(id, out s);
            Fp.Drop(id, FpOpsFor(s));
            sFpSims.Remove(id);
        }

        static void FpkCounters()
        {
            int[] k = PatchCounters();
            FarSimParkCore p = Fp;
            k[kFpC] = p.Count; k[kFpC + 1] = p.Parks; k[kFpC + 2] = p.WouldPark; k[kFpC + 3] = sFpWait; k[kFpC + 4] = p.Aborted;
            k[kFpC + 5] = p.Resumes; k[kFpC + 6] = sFpFallback; k[kFpC + 7] = sFpMust0;
            int lines = 0;
            for (int i = 1; i <= FarSimParkCore.LOutfit; i++) lines += p.LineFail[i];
            k[kFpC + 8] = lines; k[kFpC + 9] = p.Foreign;
        }

        static Sim FpPickNpc(bool nearCamera)
        {
            Vector3 cam = CameraController.GetTarget();
            Sim best = null;
            float bd = 0f;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || s.SimDescription.LotHome == null || IsPlayerSim(s) || !s.InWorld || Fp.Parked(s.SimDescription.SimDescriptionId)) continue;  // a home: the fallback sends it there
                float dx = s.Position.x - cam.x, dz = s.Position.z - cam.z, dd = dx * dx + dz * dz;
                if (best == null || (nearCamera ? dd < bd : dd > bd)) { best = s; bd = dd; }
            }
            return best;
        }

        // Harness check (repros farsim-gf1-scope, farsim-gf2-own-task, farsim-gf3-seen, farsim-t4-gate, farsim-gf5-abort,
        // farsim-golive-checks, farsim-park-save: reflect_call Ts3Fixes.Fixes.FarSimParkCheck "<mode> expect broken|fixed").
        // Off arm (farsimt3 off): no live driver, nothing parked, no would-park. On arm: the mode's line refuses as the
        // contract says, the Sim stays whole (SimUpdate present, no row, no mark), [5177] stays 0 unless the mode forces it.
        public static string FarSimParkCheck(string what)
        {
            string r;
            try { r = FpCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsimt3 park check: " + r);
            if (!r.StartsWith("as expected")) throw new InvalidOperationException("farsimt3 park check: " + r);
            return r;
        }

        static string FpCheck(string what)
        {
            bool on = what.EndsWith("expect fixed");
            string mode = what.Split(' ')[0];
            if (!on)
                return !FsoLive() && Fp.Count == 0 && (sFs == null || ShortcutOn("farsimshadow"))
                    ? "as expected: farsimt3 off, no live driver, nothing parked" : "WRONG: farsimt3 " + ShortcutOn("farsimt3") + ", parked " + Fp.Count;
            if (sFs == null || !FsoLive()) return "WRONG: live driver not running (farsim + farsimt3 on, farsimshadow off, FarSimShadow start)";
            int half0 = sFso.HalfBuilt, must0 = sFpMust0, excl;
            Sim a = Sim.ActiveActor, n = FpPickNpc(mode == "gf3" || mode == "restore");
            if (mode == "gf1")
            {
                if (a == null) return "no active Sim";
                ulong id = a.SimDescription.SimDescriptionId;
                bool gate = (FpGate(a, out excl) & kGf1) != 0 && FM.ScopeExcl(excl);
                bool claim = Fp.Park(id, IsPlayerSim(a), FpOpsFor(a)) == FarSimParkCore.kRefused && !sFso.Owned(id);
                return (gate && claim ? "as expected: " : "WRONG: ") + "GF1 scope refusal " + gate + " (" + FM.kExclName[excl] + "), claim refused " + claim;
            }
            if (n == null) return "no NPC in the world";
            ulong nid = n.SimDescription.SimDescriptionId;
            ObjectGuid upd0 = FpUpdateId(n);
            string whole = "";
            bool ok;
            if (mode == "gf2" || mode == "gf3")
            {
                int bad = FpGate(n, out excl), bit = mode == "gf2" ? kGf2 : kGf3;
                ok = (bad & bit) != 0;
                whole = "gate 0x" + bad.ToString("x") + " for " + n.FullName;
            }
            else if (mode == "gate")
            {
                int w0 = Fp.WouldPark, a0 = Fp.Aborted;
                bool accept = sFhIn && sFhsRead && ShortcutOn("farhold") && !ShortcutOn("farholdshadow");  // FS-8: FarHoldSim's answer for an NPC
                Fp.FailStep = FarSimParkCore.SUnqueue;  // when the hold accepts, the park still aborts here: this check never parks
                int res = Fp.Park(nid, IsPlayerSim(n), FpOpsFor(n));
                Fp.FailStep = -1;
                ok = accept ? res == FarSimParkCore.kAborted && Fp.Aborted == a0 + 1 && !FarHoldCore.IsSimHeld(n.ObjectId.Value)
                            : res == FarSimParkCore.kHoldRefused && Fp.WouldPark == w0 + 1;
                whole = "park " + res + " (2 = hold refused, 3 = hold accepted then aborted), would park " + Fp.WouldPark;
            }
            else if (mode == "abort")
            {
                int a0 = Fp.Aborted;
                ok = true;
                for (int st = FarSimParkCore.SUnqueue; st <= FarSimParkCore.ST4; st++)
                {
                    FpOps ops = FpOpsFor(n);
                    ops.FakeHold = true;  // local to this call; FailStep makes every park abort (never parks)
                    Fp.FailStep = st;
                    ok &= Fp.Park(nid, IsPlayerSim(n), ops) == FarSimParkCore.kAborted;
                    Fp.FailStep = -1;
                }
                ok &= Fp.Aborted == a0 + 4 && !n.WasHiddenForLowAutonomy;
                whole = "aborted " + (Fp.Aborted - a0) + " of 4 (steps 1-4)";
            }
            else if (mode == "restore")
            {
                int f0 = sFpFallback, bad = FpChecks(n, nid, false, 0);
                ok = (bad & (1 << FarSimParkCore.LOne)) != 0 && FpFallback(n) && sFpFallback == f0 + 1;
                whole = "lines 0x" + bad.ToString("x") + " (1 not owned, 2 on screen), fallback home " + ok;
            }
            else if (mode == "save") { ok = sFpFlushes > 0 && sFpAfterFlush == 0; whole = "flushes " + sFpFlushes + ", parked when EA saved " + sFpAfterFlush + ", parked now " + Fp.Count + " (re-parked by the normal rules)"; }
            else return "WRONG: unknown mode " + mode;
            bool intact = FpUpdateId(n) != ObjectGuid.InvalidObjectGuid && !sFso.Owned(nid) && !Fp.Parked(nid) && sFso.HalfBuilt == half0 && sFpMust0 == must0;  // FS-8: other Sims may park meanwhile
            FpkCounters();
            return (ok && intact ? "as expected: " : "WRONG: ") + whole + "; Sim whole " + intact + " (SimUpdate " + (upd0 != ObjectGuid.InvalidObjectGuid) + "->"
                + (FpUpdateId(n) != ObjectGuid.InvalidObjectGuid) + "), would park " + Fp.WouldPark + ", aborted " + Fp.Aborted + ", must-0 " + sFpMust0 + FpMust0Why();
        }
    }
}
