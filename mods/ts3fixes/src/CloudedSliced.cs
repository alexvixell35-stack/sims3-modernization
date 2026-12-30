using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/384 sliced lot page-in, stages P1 (freeze) and P3 (ETA pacing + household edge wait, option B). P4 (preload ring) is another
    // lane: it calls SpiRequest / SpiCancel (docs/384 §12.2).
    // Tunings (all default off, all need cloudedborn live):
    //   kCloudedSlicedPageIn  P1: live page-ins go through one queue (earliest deadline first, one lot in flight). The native part runs
    //                         in slices when ts3native has P2 (CloudedNative.PageInSlice, ic version >= 5, docs/384 §12), else in
    //                         today's single call (logged once: "p2 missing"). From the page-in until its check finishes the lot is
    //                         Loading: its new objects hidden (Model | Footprint, native flags only, never the saved script field),
    //                         HpClouded answers yes (spawn gate shut, NPCs route around), NPC interactions on it are refused. One
    //                         activation (flags back) right before CbFinish. Save / travel, CAS, Buy / Build: finished at once.
    //   kCloudedPageInEta     P3: a queued interaction or a household route to a clouded lot queues it with a deadline from the ETA;
    //                         a household Sim whose lot is still Loading waits (game running, budget 35 ms) at most 5 s, then keeps
    //                         waiting only for the native part at 50 ms and goes on; the narrow household exception (Rodney 12-07).
    //   kCloudedSliceBudgetMs test knob (0 = formula): fixed per-frame budget for deadline and preload slices.
    // Household rule: refusals only for non-player Sims (IsPlayerSim: household, selected, unknown scope = player, never lifted by
    // HouseholdToo because a refusal is a skip). Household Sims only wait; never refused, moved or teleported.
    public static partial class Fixes
    {
        static bool SpiOn() { return Instantiator.kCloudedSlicedPageIn && ShortcutOn("cloudedborn") && CbLive(); }
        static bool SpiEtaOn() { return Instantiator.kCloudedPageInEta && SpiOn(); }

        class SpiWant { public long AskedUs; public bool LateTold, Lagged; public ulong Id; public int Prio; public long DeadlineUs; public float Dist; public bool Preload; public string Why, Floor; }   // Floor: "fill" / "preload" = a floor start (docs/370 §154), null = not
        class SpiFrozen { public ulong Id; public List<ObjectGuid> Ids = new List<ObjectGuid>(); public List<uint> Flags = new List<uint>(); public long StartUs; public int Ticks, Prio = CloudedSlicedCore.kPrioFill; public double MaxTickMs, NativeMs, LiveMs; public bool Preload, PausedLoad; public string Path; }

        static readonly List<SpiWant> sSpiQueue = new List<SpiWant>();
        static readonly Dictionary<ulong, SpiFrozen> sSpiLoading = new Dictionary<ulong, SpiFrozen>();
        static readonly Dictionary<ulong, long> sSpiLoadedAt = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, KeyValuePair<int, double>> sSpiDone = new Dictionary<ulong, KeyValuePair<int, double>>();
        static readonly Dictionary<ulong, int> sSpiWaiters = new Dictionary<ulong, int>();   // lot -> wait state (1 edge, 2 ceiling)
        static ulong sCbNow;   // the lot whose CbPageIn is between its native load and Done (native g_clReq), 0 = none
        static ulong sCbLagId;   // AW34: the lot whose last CbPageIn ended in a settle wait (docs/370 §58 lag), 0 = none; read by SpiRequeueLag
        static ulong sSpiFlight; static SpiWant sSpiFlightWant; static SpiFrozen sSpiFlightRec; static Dictionary<ulong, bool> sSpiPre;
        static bool sSpiFallbackLogged;
        static long sSpiPausedNextUs;   // paused single-call page-ins: next start (duty cycle, §13.2)
        static ulong sSpiLast;   // harness hhvisit
        static long sSpiFloorLastUs, sSpiFloorWholeLogUs;   // docs/370 §154: floor clock of the sliced queue's preloads (kCloudedSlicedPageIn on); last floor-whole line
        static int sSpiFloorWholeN;

        // docs/370 §154 floor-sliced fill. Native slicing live ([Clouded] SlicedPageIn=1, no fault this session): PageInSliced(4),
        // 0 on an older asi. Independent of kCloudedSlicedPageIn: with it off only floor starts enter the sliced pipeline.
        static bool SpiFloorLive() { return ShortcutOn("cloudedborn") && CbLive() && CloudedIc.PageInSliced(4) == 1; }
        static bool SpiAny() { return SpiOn() || sSpiFlight != 0 || sSpiQueue.Count != 0; }   // the pipeline runs: P1 on, or a floor lot in it

        // a floor start (CloudedCore.SlackGo floor=true, fill or the P4 seam): sliced, one slice a frame at any tick time; a lot that
        // cannot slice pages in whole as before (floor-whole line). step: the cost line ("fill" / "preload")
        static void SpiFloorStart(ulong id, string why, string step, double tickMs, float dist)
        {
            string no = sSpiFlight != 0 ? "busy" : SpiFloorNo(id);
            if (no != null) { SpiFloorWhole(id, step, no); CbPageIn(id, why); return; }
            SpiWant w = new SpiWant(); w.Id = id; w.Prio = step == "fill" ? CloudedSlicedCore.kPrioFill : CloudedSlicedCore.kPrioRing; w.DeadlineUs = long.MaxValue; w.Dist = dist; w.Preload = true; w.Why = why; w.Floor = step;
            SpiStart(w, tickMs, false);   // false = waits for a re-cloud flush to settle: queued, SpiStep starts it
        }

        // why a floor lot cannot slice (null = it can): native slicing off / older asi, a unit (docs/370 §44 whole, port lot first),
        // a save-load deferred row (docs/370 §10.2 one-call bind)
        static string SpiFloorNo(ulong id)
        {
            if (!SpiFloorLive()) return "native-off";
            if (HbUnitBorn(id) > 0) return "unit";
            if (CslDeferred(id)) return "save-load-deferred";
            return null;
        }

        static void SpiFloorWhole(ulong id, string step, string why)
        {
            Cx(step).FloorWhole++; sSpiFloorWholeN++;
            long now = CbNowUs();
            if (sSpiFloorWholeLogUs != 0 && now - sSpiFloorWholeLogUs < 60000000) return;   // at most once a minute
            sSpiFloorWholeLogUs = now;
            DiagLine(CloudedCore.FloorWholeLine(id, (int)CloudedIc.Expect(Lo(id), Hi(id), 0), why, sSpiFloorWholeN));
        }

        // kCloudedSlicedPageIn on: a queued / in-flight preload the slack cannot pay for becomes a floor lot when the floor is due
        static bool SpiFloorDue(long now) { return SlackFloorLive() && CloudedCore.SlackFloor(sSpiFloorLastUs, now); }

        static bool SpiP2() { int v = CloudedIc.Version(); if (v >= 5) return true; if (!sSpiFallbackLogged) { sSpiFallbackLogged = true; PatchCounters()[6028]++; DiagLine(CloudedSlicedCore.FallbackLine(v)); } return false; }
        static readonly SpiIdOf<SpiWant> sSpiWantId = w => w.Id;
        static readonly SpiPred sSpiCloudedNow = id => CbIndex(id) >= 0;
        static readonly SpiPred sSpiQueuedLive = id => CbIndex(id) >= 0 && LotManager.GetLot(id) != null;
        // a queued entry whose row left the clouded set is stale and does not count (every reader: recloud refusal, SpiOwnsDest, SpiRunHook, edge wait, arm checks)
        static bool SpiPipeline(ulong id) { return CloudedSlicedCore.Pipeline(sSpiLoading.ContainsKey(id), sSpiFlight == id, sSpiQueue, sSpiWantId, id, sSpiCloudedNow); }
        // drops queued entries whose lot is no longer clouded; CbStep runs it before its early return (no clouded row left)
        static void SpiPurgeStale() { if (sSpiQueue.Count != 0) CloudedSlicedCore.Purge(sSpiQueue, sSpiWantId, sSpiQueuedLive); }
        static bool SpiLoading(ulong id) { return sSpiLoading.ContainsKey(id) || sSpiFlight == id; }   // HpClouded term

        static void SpiReset()
        {
            sSpiQueue.Clear(); sSpiLoading.Clear(); sSpiLoadedAt.Clear(); sSpiDone.Clear(); sSpiWaiters.Clear();
            sSpiFlight = 0; sSpiFlightWant = null; sSpiFlightRec = null; sSpiPre = null; sSpiPausedNextUs = 0;
            sSpiQuitHold = false; sCbNow = 0; sCbLagId = 0;
            sSpiFloorLastUs = 0; sSpiFloorWholeLogUs = 0; sSpiFloorWholeN = 0;
            RsReset();   // docs/370 §155
            RcFillReset();
        }

        // ---- docs/384 §13.2 paused page-in (Rodney 12-07: load during a pause, show at unpause) ----
        static bool SpiPaused() { return Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause; }
        // a player pause: speed Pause with no speed lock. Build / Buy (LotManager.EnterBuildBuyMode), CAS (CASModeState), a pausing
        // modal dialog (ModalDialog PauseSimulator) and the save menu (OptionsModel) lock it [verified, decompiled callers of
        // LockGameSpeed]; live mode only, never travelling or saving
        static bool SpiPlayerPaused()
        {
            return SpiPaused() && !Sims3.Gameplay.Gameflow.GameSpeedLocked && GameStates.IsLiveState && !GameStates.IsTravelling && !sSaveBarrier;
        }

        // CbRunChecks, a passed check of a Loading lot during any pause (not a save drain): the lot stays Loading (hidden, no footprint,
        // NPCs refused, HpClouded yes) and its CbFinish waits for the first unpaused frame. true = parked
        static bool SpiPark(CbCheck k)
        {
            SpiFrozen f;
            if (sSaveBarrier || !SpiPaused() || !sSpiLoading.TryGetValue(k.Id, out f)) return false;
            k.Parked = true; f.PausedLoad = true;
            PatchCounters()[6064]++;
            DiagLine(CloudedSlicedCore.PausedLoadLine(k.Id, (CbNowUs() - f.StartUs) / 1000.0));
            return true;
        }

        // CbStep, before the checks: the first unpaused frame hands every parked check back, household-needed first (a waiting
        // household Sim, then the request class). CbRunChecks takes them from the end (turn 0) and stops at its frame budget, so the reveals spread over
        // frames; each lot still comes back whole in its own CbFinish (SpiActivate path=unpause).
        static void SpiRevealAtUnpause()
        {
            if (SpiPaused()) return;
            List<CbCheck> parked = sCbChecks.FindAll(c => c.Parked);
            if (parked.Count == 0) return;
            int[] keys = new int[parked.Count];
            for (int i = 0; i < keys.Length; i++)
            {
                SpiFrozen f; sSpiLoading.TryGetValue(parked[i].Id, out f);
                keys[i] = CloudedSlicedCore.RevealKey(SpiWaitState(parked[i].Id) > 0, f == null ? CloudedSlicedCore.kPrioFill : f.Prio);
            }
            sCbChecks.RemoveAll(c => c.Parked);
            foreach (int i in CloudedSlicedCore.RevealAppendOrder(keys)) { parked[i].Parked = false; parked[i].Turn = 0; sCbChecks.Add(parked[i]); }
            PatchCounters()[6065] += parked.Count;
            DiagLine(CloudedSlicedCore.RevealLine(parked.Count));
        }

        // queue a lot (no-op when it is not clouded or already ahead); a better priority / earlier deadline wins
        static void SpiWantLot(ulong id, int prio, long deadlineUs, float dist, bool preload, string why)
        {
            if (id == 0 || CbIndex(id) < 0 || sSpiLoading.ContainsKey(id) || SpiWantNo(id) != null) return;   // docs/370 §10.2: a save-load deferred row binds against the held reader in the one-call page-in
            if (sSpiFlight == id) { if (prio < sSpiFlightWant.Prio) { sSpiFlightWant.Prio = prio; sSpiFlightWant.Preload = false; } sSpiFlightWant.DeadlineUs = Math.Min(sSpiFlightWant.DeadlineUs, deadlineUs); return; }
            SpiWant w = sSpiQueue.Find(x => x.Id == id);
            if (w == null) { w = new SpiWant(); w.Id = id; w.Prio = prio; w.DeadlineUs = deadlineUs; w.Dist = dist; w.Preload = preload; w.Why = why; sSpiQueue.Add(w); return; }
            if (prio < w.Prio) { w.Prio = prio; w.Preload = preload; w.Why = why; }
            w.DeadlineUs = Math.Min(w.DeadlineUs, deadlineUs); w.Dist = Math.Min(w.Dist, dist);
        }

        // AW34: why SpiWantLot leaves this clouded lot out (null = queued, loading or in flight); the harness recloud-in names it
        static string SpiWantNo(ulong id) { return CloudedSlicedCore.WantNo(SgHold(id), SgWait(id), RcDropStuck(id), CslDeferred(id)); }

        // AW34 harness (recloud-instate:<hex>, read only): where a lot's page-in stands, for a sweep stall ("no pagein line in 120 s")
        static string SpiStateLine(ulong id)
        {
            SpiWant w = sSpiQueue.Find(x => x.Id == id);
            CbCheck k = sCbChecks.Find(c => c.Id == id);
            long now = CbNowUs(), bo; int f; int[] st;
            sCbBackoff.TryGetValue(id, out bo); sCbFails.TryGetValue(id, out f); sCbSettle.TryGetValue(id, out st);
            string no = CbIndex(id) >= 0 ? SpiWantNo(id) : null;
            return "recloud: instate lot=0x" + id.ToString("X16") + " clouded=" + (CbIndex(id) >= 0 ? 1 : 0) + " sliced=" + (SpiOn() ? 1 : 0)
                + " queued=" + (w == null ? "0" : "1 prio=" + w.Prio + " preload=" + (w.Preload ? 1 : 0) + " asked-ms=" + (w.AskedUs == 0 ? -1 : (now - w.AskedUs) / 1000) + " late=" + (w.LateTold ? 1 : 0) + " why=" + w.Why)
                + " flight=" + (sSpiFlight == id ? 1 : 0) + (sSpiFlight != 0 && sSpiFlight != id ? " other-flight=0x" + sSpiFlight.ToString("X16") : "")
                + " queue=" + sSpiQueue.Count + " loading=" + (sSpiLoading.ContainsKey(id) ? 1 : 0)
                + " check=" + (k == null ? "none" : "passes=" + k.Passes + " replayed=" + (k.Replayed ? 1 : 0) + " held=" + k.Held + " parked=" + (k.Parked ? 1 : 0) + " wbd-left=" + k.WbdLeft)
                + " checks=" + sCbChecks.Count + " frozen-checks=" + (sCbFreezeChecks ? 1 : 0)
                + " backoff-s=" + (bo > now ? Math.Min(999999, (bo - now) / 1000000) : 0) + " fails=" + f + " settle=" + (st == null ? "none" : st[0] + "/" + CloudedCore.LagName(st[1]))
                + " after-flush=" + (sCbAfterFlush.Has(id) ? 1 : 0) + " not-queued=" + (no ?? "-") + " hold=" + (sCbHold ? 1 : 0) + " barrier=" + (sSaveBarrier ? 1 : 0)
                + " speed=" + Sims3.Gameplay.Gameflow.CurrentGameSpeed + " locked=" + (Sims3.Gameplay.Gameflow.GameSpeedLocked ? 1 : 0) + " must=" + (sCbMust.Exists(m => m.Key == id) ? 1 : 0);
        }

        // ids in the lot's native vector now (the page-in hides only the ones it adds: Sims and kept spawns stay as they are)
        static Dictionary<ulong, bool> SpiVector(ulong id)
        {
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++) d[CloudedIc.LotObject(Lo(id), Hi(id), i)] = true;
            return d;
        }

        // P1 freeze: the page-in's new objects hidden with no footprint (native flags only), lot marked Loading
        static void SpiFreeze(ulong id, Dictionary<ulong, bool> pre, SpiFrozen f)
        {
            int n = CloudedIc.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < n; i++)
            {
                ulong v = CloudedIc.LotObject(Lo(id), Hi(id), i);
                if (v == 0 || (pre != null && pre.ContainsKey(v))) continue;
                ObjectGuid g = new ObjectGuid(v);
                try
                {
                    if (!Sims3.SimIFace.Objects.IsValid(g) || GameObject.GetObject<Sim>(g) != null) continue;   // never a Sim
                    uint was = World.ObjectGetHiddenFlags(g);
                    World.ObjectSetHiddenFlags(g, was | (uint)(HiddenFlags.Model | HiddenFlags.Footprint));
                    f.Ids.Add(g); f.Flags.Add(was);
                }
                catch (Exception) { }
            }
            sSpiLoading[id] = f;
        }

        // activation: each object's flags back, unless something set them while frozen (its own OnStartup): that value stays
        static int SpiRestore(SpiFrozen f)
        {
            int r = 0;
            uint hide = (uint)(HiddenFlags.Model | HiddenFlags.Footprint);
            for (int i = 0; i < f.Ids.Count; i++)
            {
                try
                {
                    ObjectGuid g = f.Ids[i];
                    if (!Sims3.SimIFace.Objects.IsValid(g)) continue;
                    if (World.ObjectGetHiddenFlags(g) == (f.Flags[i] | hide)) { World.ObjectSetHiddenFlags(g, f.Flags[i]); r++; }
                }
                catch (Exception) { }
            }
            return r;
        }

        // CbRunChecks, right before CbFinish (and every early end): the lot leaves Loading in one tick
        static void SpiActivate(ulong id, string path)
        {
            SpiFrozen f;
            if (!sSpiLoading.TryGetValue(id, out f)) return;
            sSpiLoading.Remove(id);
            CbCheck pk = sCbChecks.Find(c => c.Id == id && c.Parked);
            if (pk != null) pk.Parked = false;   // §13.2: a flush, sync reader or wait cap ends the park; the check finishes as usual
            if (path == "check") path = f.PausedLoad ? "unpause" : (f.Path ?? "check");   // docs/384 §10.3: the normal end names the native path (single / sliced)
            int r = SpiRestore(f);
            long now = CbNowUs();
            sSpiLoadedAt[id] = now;
            PatchCounters()[6023]++;
            DiagLine(CloudedSlicedCore.ActivatedLine(id, f.Ticks, f.MaxTickMs, f.Ids.Count, r, (now - f.StartUs) / 1000.0, path));
        }

        // save, travel, a mode change, a sync reader: the native part now, every lot visible (its check goes on as before)
        static void SpiFlushAll(string why)
        {
            if (sSpiFlight != 0) SpiSliceRest(why);
            foreach (ulong id in new List<ulong>(sSpiLoading.Keys)) SpiActivate(id, why);
        }

        // native slice of the lot in flight; budgetUs < 0 = the rest now. On done: CbPageIn takes the rc (no second native call)
        static bool SpiSlice(int budgetUs, string why)
        {
            ulong id = sSpiFlight;
            long t0 = CbNowUs();
            int rc = 1;
            SpiFrozen f = sSpiFlightRec;
            // harness "quitwant" only (docs/384 §16, §17): held until the quit, after n slices or (":drain") by the native part after the drain
            if (sSpiQuitHold && sSpiQuitTicks > 0 && budgetUs >= 0 && f != null && f.Ticks >= sSpiQuitTicks) return false;
            if (RsPending())   // docs/370 §155: a deferred stream read takes this frame's slice; the native part waits for it
            {
                RsStep(budgetUs, "sliced");
                double rms = (CbNowUs() - t0) / 1000.0;
                f.Ticks++; f.NativeMs += rms; if (rms > f.MaxTickMs) f.MaxTickMs = rms;
                return false;
            }
            bool armed = sSpiFlightWant.Preload && sRsHooked;   // §155: no Sim reason (fill / ring / floor): the begin may defer its read
            if (armed) sRsArm = id;
            sCdOwn++;
            try { rc = CloudedIc.PageInSlice(Lo(id), Hi(id), sSpiQuitHold && sSpiQuitTicks == 0 && budgetUs > 0 ? budgetUs | 0x40000000 : budgetUs); }
            finally { sCdOwn--; sRsArm = 0; }
            if (armed && sRsLot == id && RsPending()) { SpiWant w = sSpiFlightWant; Cx(w.Floor ?? (w.Prio == CloudedSlicedCore.kPrioRing ? "preload" : "fill")).FloorReadSliced++; }
            double ms = (CbNowUs() - t0) / 1000.0;
            f.Ticks++; f.NativeMs += ms; if (ms > f.MaxTickMs) f.MaxTickMs = ms;
            if (rc > 0) return false;
            if (armed && sRsSeen != id && sRsLot != id) RsWhole(id, "not-reached");   // diagnostics: its ReadObjects never ran while armed
            RsFinish("native-end");   // the drain finished it already; a fault (-99) left it: EA's one-call order read it all before the creates
            SpiFinishFlight(rc, why);
            return true;
        }

        // the native part is done (rc <= 0): CbPageIn runs its post steps with this rc; why == null = sliced end (freeze until the
        // check), else a flush (save, mode, sync reader): the lot stays visible
        static void SpiFinishFlight(int rc, string why)
        {
            ulong id = sSpiFlight;
            SpiFrozen f = sSpiFlightRec; SpiWant w = sSpiFlightWant; Dictionary<ulong, bool> pre = sSpiPre;
            sSpiFlight = 0; sSpiFlightRec = null; sSpiFlightWant = null; sSpiPre = null;
            sSpiDone[id] = new KeyValuePair<int, double>(rc, f.NativeMs);
            sCbLagId = 0;
            if (!CbPageIn(id, w.Why)) { SpiRequeueLag(w); return; }
            if (!sCbChecks.Exists(c => c.Id == id)) return;
            // docs/370 §154: with P1 off a floor lot is never frozen (as a whole page-in, visible once in); its line names path=floor
            if (why == null && SpiOn()) SpiFreeze(id, pre, f); else SpiLogUnfrozen(id, f, why ?? "floor");
        }
        // AW34: CbPageIn ended this flight in a settle wait (sCbLagId, docs/370 §58): back in the queue with its own ask, so the next
        // SpiStep tries it again as the one-call callers do next frame. A real refusal (counted, backoff, its line) is not requeued here.
        static void SpiRequeueLag(SpiWant w)
        {
            bool settling = sCbLagId == w.Id;
            sCbLagId = 0;
            if (!CloudedSlicedCore.RequeueLag(settling, CbIndex(w.Id) >= 0, sSpiQueue.Find(x => x.Id == w.Id) != null)) return;   // raw dedupe, as SpiWantLot
            w.Lagged = true;   // its retries are no new preload request (counter 6027, preload line)
            sSpiQueue.Add(w);
            int[] st; sCbSettle.TryGetValue(w.Id, out st);
            PatchCounters()[9577]++;   // [9577] sliced flights requeued after a settle wait; the line is once per settle run
            if (st != null && st[0] == 1) DiagLine(CloudedSlicedCore.RequeueLine(w.Id, CloudedCore.LagName(st[1]), st[0]));
        }

        // the rest of the native part at once (sync reader, save, mode, hard cap)
        // false = refused: we stand inside one of its slices (a script its object create runs). The flight stays as it is, on both sides.
        static bool SpiSliceRest(string why)
        {
            if (sSpiFlight == 0) return true;
            int rc; sCdOwn++;
            try { rc = CloudedIc.PageInSlice(Lo(sSpiFlight), Hi(sSpiFlight), -1); } finally { sCdOwn--; }
            if (rc > 0) return false;
            SpiFinishFlight(rc, why);
            return true;
        }
        static void SpiLogUnfrozen(ulong id, SpiFrozen f, string why)
        {
            sSpiLoadedAt[id] = CbNowUs(); PatchCounters()[6023]++;
            DiagLine(CloudedSlicedCore.ActivatedLine(id, f.Ticks, f.MaxTickMs, 0, 0, (CbNowUs() - f.StartUs) / 1000.0, why));
        }

        // CbPageIn: a lot whose native part ran in slices hands its rc over (true = take it, no native call)
        static bool SpiTakeDone(ulong id, out int rc, out double ms)
        {
            KeyValuePair<int, double> d;
            if (sSpiDone.TryGetValue(id, out d)) { sSpiDone.Remove(id); rc = d.Key; ms = d.Value; return true; }
            rc = 0; ms = 0; return false;
        }

        // CbPageIn from any other path (a sync reader: move-in, venue, real estate, save-complete): the slice in flight finishes first
        // false = a load runs around this call (a slice, or a one-call page-in up to its Done): the asked lot has to wait for the next step
        static bool SpiBeforeSync(ulong id)
        {
            if (sCbNow != 0) return false;
            if (sSpiFlight == 0 || sSpiDone.ContainsKey(id)) return true;
            if (sSpiFlight == id) { int rc; sCdOwn++; try { rc = CloudedIc.PageInSlice(Lo(id), Hi(id), -1); } finally { sCdOwn--; } if (rc > 0) return false;
                sSpiDone[id] = new KeyValuePair<int, double>(rc, sSpiFlightRec.NativeMs); sSpiFlight = 0; sSpiFlightRec = null; sSpiFlightWant = null; sSpiPre = null; return true; }
            return SpiSliceRest("sync");
        }

        static double SpiWorkMs(ulong id) { return CloudedCore.EstimateMs((int)CloudedIc.Expect(Lo(id), Hi(id), 0)); }
        static int SpiWaitState(ulong id) { int s; return sSpiWaiters.TryGetValue(id, out s) ? s : 0; }

        // once a frame from CbStep (live; unpaused, or a player pause: §13.2): the lot in flight gets its slice, else the next lot
        // starts. True = worked. paused: the idle-frame budget (25 ms a frame), no slack rule; a unit (never frozen) waits for unpause.
        static bool SpiStep(double tickMs, bool paused)
        {
            if (!SpiAny() || sSaveBarrier) return false;   // docs/412 §3.2.1: frozen; the barrier's settle flushes a flight in progress
            if (paused && !SpiOn()) return false;   // docs/370 §154: with P1 off a floor lot waits out a pause (the floor never starts in one)
            if (sSpiFlight != 0)
            {
                SpiWant w = sSpiFlightWant;
                if (!paused)
                {
                    sSpiFlightRec.LiveMs += Math.Min(tickMs, 2000);   // a pause or a standstill does not count
                    long live = (long)sSpiFlightRec.LiveMs;
                    if (CloudedLimits.Over(live, CloudedLimits.kLoadMs))
                    {
                        ulong lid = w.Id;
                        if (!SpiSliceRest("limit")) return true;
                        LimitHit("load", lid, live, CloudedLimits.kLoadMs, CbIndex(lid) < 0 ? "finished" : "refused");
                        return true;
                    }
                    // a preload that takes long or stands before a late load is no background work any more
                    if (w.Preload && (CloudedLimits.Hurry(live, CloudedLimits.kLoadMs) || SpiLateQueued())) { w.Preload = false; w.DeadlineUs = CbNowUs(); }
                }
                double left = Math.Max(0, SpiWorkMs(w.Id) - sSpiFlightRec.NativeMs);
                double b = paused ? CloudedSlicedCore.PausedBudgetMs(Instantiator.kCloudedSliceBudgetMs)
                    : CloudedSlicedCore.BudgetMs(left, (w.DeadlineUs - CbNowUs()) / 1000.0, tickMs, w.Preload, 33 - tickMs, SpiWaitState(w.Id), Instantiator.kCloudedSliceBudgetMs);
                long fnow = CbNowUs();
                if (!paused && b <= 0 && w.Preload && w.Floor == null && SpiFloorDue(fnow)) { w.Floor = w.Prio == CloudedSlicedCore.kPrioRing ? "preload" : "fill"; sSpiFloorLastUs = fnow; Cx(w.Floor).Floors++; SlackFloorNote(w.Floor, fnow); }
                if (!paused && w.Floor != null && w.Preload) b = CloudedCore.FloorSliceMs(b);   // docs/370 §154: a floor lot slices at any tick time
                if (b <= 0) return false;
                SpiSlice((int)(b * 1000), null);
                return true;
            }
            if (paused && CbNowUs() < sSpiPausedNextUs) return false;
            SpiPurgeStale();
            if (sSpiQueue.Count == 0) return false;
            int[] pr = new int[sSpiQueue.Count]; long[] dl = new long[pr.Length]; float[] ds = new float[pr.Length];
            for (int i = 0; i < pr.Length; i++)
            {
                SpiWant q = sSpiQueue[i];
                if (q.AskedUs == 0) q.AskedUs = CbNowUs();
                bool late = !paused && SpiLate(q);
                if (late) SpiLateNote(q);
                pr[i] = CbBackedOff(q.Id) || (paused && HbUnitBorn(q.Id) > 0) ? int.MaxValue : late ? -1 : q.Prio; dl[i] = q.DeadlineUs; ds[i] = q.Dist;
            }
            int k = CloudedSlicedCore.Pick(pr, dl, ds);
            if (k < 0 || pr[k] == int.MaxValue) return false;
            SpiWant n = sSpiQueue[k];
            long snow = CbNowUs();
            if (!paused && n.Preload && n.Floor == null && 33 - tickMs <= 0 && Instantiator.kCloudedSliceBudgetMs <= 0)   // preload only from a light tick's slack
            {
                if (!SpiFloorDue(snow)) return false;
                n.Floor = n.Prio == CloudedSlicedCore.kPrioRing ? "preload" : "fill";   // docs/370 §154: or when the floor is due
                CxStart(n.Floor, true); SlackFloorNote(n.Floor, snow);
            }
            if (n.Preload) sSpiFloorLastUs = snow;   // any preload start restarts the floor clock (as CloudedCore.SlackGo)
            sSpiQueue.RemoveAt(k);
            return SpiStart(n, tickMs, paused);
        }

        static bool SpiLateQueued() { foreach (SpiWant q in sSpiQueue) if (SpiLate(q) && SpiPipeline(q.Id)) return true; return false; }   // stale entries (lot whole again) never count
        static bool SpiLate(SpiWant q) { return q.AskedUs != 0 && CloudedLimits.Late(q.Preload, q.AskedUs, q.DeadlineUs, CbNowUs()); }
        // once per request: the line, and its backoff ends now (never that of a lot the save guard gave up on)
        static void SpiLateNote(SpiWant q)
        {
            if (q.LateTold) return;
            q.LateTold = true;
            if (!sSgPartial.ContainsKey(q.Id)) sCbBackoff.Remove(q.Id);
            LimitHit("needed-load", q.Id, (CbNowUs() - Math.Max(q.AskedUs, q.DeadlineUs)) / 1000, CloudedLimits.kNeededMs, "goes first, not dropped");
        }

        static bool SpiStart(SpiWant w, double tickMs, bool paused)
        {
            ulong id = w.Id;
            string floorNo = w.Floor == null ? null : SpiFloorNo(id);
            if (floorNo != null) SpiFloorWhole(id, w.Floor, floorNo);   // docs/370 §154: kept whole (P1 on: below, unit or no native slicing)
            if (floorNo != null && !SpiOn()) { CbPageIn(id, w.Why); return true; }   // P1 off: today's whole page-in
            if (HbUnitBorn(id) > 0) { CbPageIn(id, w.Why); return true; }   // docs/370 §44 units page in whole (port lot first): not sliced
            if (!RecloudCore.PageInAfterFlush(RcSliceFlush(id, "pagein " + w.Why), RcSinceFlushUs(id))) { if (!RcDropStuck(id)) sSpiQueue.Add(w); else DiagLine(CloudedSlicedCore.DroppedLine(id, "recloud-drop-stuck", w.Why)); return false; }   // AW34: the drop was silent
            SpiFrozen f = new SpiFrozen(); f.Id = id; f.StartUs = CbNowUs(); f.Preload = w.Preload; f.Prio = w.Prio;
            Dictionary<ulong, bool> pre = SpiVector(id);
            if (w.Prio == CloudedSlicedCore.kPrioRing && !w.Lagged) { PatchCounters()[6027]++; DiagLine(CloudedSlicedCore.PreloadLine(id, w.Dist)); }
            if (SpiP2())
            {
                f.Path = "sliced";
                if (w.Floor != null && floorNo == null) Cx(w.Floor).FloorSliced++;   // docs/370 §154: the cost line's floor-sliced=
                if (sCbChecks.TrueForAll(c => c.Replayed)) CbWbdNote(sCbWbdForeign, sCbWbdOurs);
                try { sCbWbdPreAt[id] = CbWbdIds(); } catch (Exception) { sCbWbdPreAt.Remove(id); }   // docs/370 §168: origin record
                Dictionary<ulong, bool> sitPre = CbSitOwned(LotManager.GetLot(id)); if (sitPre != null) sCbSitPreAt[id] = sitPre; else sCbSitPreAt.Remove(id);   // gapa2 protest props at check start
                RcBeforePageIn(id);
                sSpiFlight = id; sSpiFlightWant = w; sSpiFlightRec = f; sSpiPre = pre;
                double b = paused ? CloudedSlicedCore.PausedBudgetMs(Instantiator.kCloudedSliceBudgetMs)
                    : CloudedSlicedCore.BudgetMs(SpiWorkMs(id), (w.DeadlineUs - CbNowUs()) / 1000.0, tickMs, w.Preload, Math.Max(2, 33 - tickMs), SpiWaitState(id), Instantiator.kCloudedSliceBudgetMs);
                SpiSlice((int)(b * 1000), null);
                return true;
            }
            f.Path = "single";
            long t0 = CbNowUs();
            sCbLagId = 0;
            bool inNow = CbPageIn(id, w.Why);
            if (!inNow) SpiRequeueLag(w);   // AW34: a settle wait goes back in the queue (single-call path too)
            double ms = (CbNowUs() - t0) / 1000.0;
            f.Ticks = 1; f.MaxTickMs = ms; f.NativeMs = ms;
            // shortcut: without P2 a paused page-in is one uncapped call; the next waits 3x its time (UI keeps >= 75 % of the frames). P2 caps it.
            if (paused) sSpiPausedNextUs = CbNowUs() + (long)(ms * 3000);
            if (inNow && SpiOn() && sCbChecks.Exists(c => c.Id == id)) SpiFreeze(id, pre, f);   // §154: a floor lot with P1 off is not frozen
            return true;
        }

        // CbStep, every frame before the live block: modes that read the whole lot finish it first (docs/384 §6)
        static void SpiModeGate()
        {
            if (sSpiFlight == 0 && sSpiLoading.Count == 0) return;
            if (CloudedSlicedCore.QuitCancels(GameStates.IsWorldShuttingDown, GameStates.IsGameShuttingDown))   // docs/384 §16: never a flush at quit
            {
                DiagLine(CloudedSlicedCore.QuitCancelLine(sSpiFlight, sSpiLoading.Count, sSpiQueue.Count));
                SpiReset();   // as CbWorldQuit: records only, no SpiSliceRest / SpiActivate
                return;
            }
            if (!(SpiOn() || SpiFloorLive()) || !GameStates.IsLiveState || GameStates.IsTravelling) SpiFlushAll("mode");   // §154: floor lots slice with P1 off
        }

        // re-cloud (RcOut): never a lot in the sliced pipeline (P4 adds its ring and dwell refusals here)
        static string SpiRecloudRefusal(ulong id) { return SpiPipeline(id) ? "sliced-loading" : null; }   // §154: a floor lot with P1 off too

        // ---- docs/384 §12.2: the page-in request interface (P3 hooks and the P4 ring call these; sim thread only) ----
        // request: queue a clouded lot (no-op if not clouded or already Loading); prio CloudedSlicedCore.kPrio*, etaMs < 0 = no deadline
        // (preload: budget from slack only); a better prio / earlier deadline replaces the queued one. cancel: drop a lot still queued
        // (never one in flight or Loading: those finish). SpiState: 0 none, 1 queued, 2 in flight, 3 Loading (frozen), 4 Loaded.
        public static void SpiRequest(ulong id, int prio, double etaMs, float distM, string why)
        {
            if (!SpiOn()) return;
            SpiWantLot(id, prio, etaMs < 0 ? long.MaxValue : CbNowUs() + (long)(etaMs * 1000), distM, etaMs < 0, why);
        }
        public static bool SpiCancel(ulong id) { return CloudedSlicedCore.Cancel(sSpiQueue, sSpiWantId, id) > 0; }
        public static int SpiState(ulong id)
        {
            if (sSpiLoading.ContainsKey(id)) return 3;
            if (sSpiFlight == id) return 2;
            if (CloudedSlicedCore.Queued(sSpiQueue, sSpiWantId, id, sSpiCloudedNow)) return 1;
            return sSpiLoadedAt.ContainsKey(id) ? 4 : 0;
        }
        public static long SpiLoadedAtUs(ulong id) { long t; return sSpiLoadedAt.TryGetValue(id, out t) ? t : -1; }

        // ---- P3: ETA + edge wait ----
        static double SpiEtaMs(float distM)
        {
            int sp = 1;
            try { Sims3.SimIFace.Gameflow.GameSpeed g = Sims3.Gameplay.Gameflow.CurrentGameSpeed; sp = g == Sims3.SimIFace.Gameflow.GameSpeed.Double ? 2 : g == Sims3.SimIFace.Gameflow.GameSpeed.Triple ? 3 : g == Sims3.SimIFace.Gameflow.GameSpeed.Skip ? 4 : 1; } catch (Exception) { }
            return CloudedSlicedCore.EtaMs(distM, sp);
        }

        // VnQueue.InsertHook, after the venue gate: a household / selected / unknown Sim queues the lot with its ETA. R12: the refusal
        // of an NPC onto a Loading lot moved to the gate (VgInsert, CloudedVenueGate.cs: same rule, plus the loop cap), so an NPC the
        // gate let through is never refused here (kActRefuse is ignored)
        static void SpiQueueWant(InteractionInstance entry, Lot lot)
        {
            if (lot == null || !SpiOn()) return;
            ulong id = lot.LotId;
            Sim a = entry.InstanceActor as Sim;
            bool p = IsPlayerSim(a);
            int act = CloudedSlicedCore.QueueAct(p, SpiLoading(id), SpiEtaOn(), p && CbIndex(id) >= 0);   // CbIndex only for a player Sim
            if (act == CloudedSlicedCore.kActWait)
            {
                float d = a == null ? 0 : CldDist(a.Position, lot);
                SpiWantLot(id, CloudedSlicedCore.kPrioHousehold, CbNowUs() + (long)(SpiEtaMs(d) * 1000), d, false, "queue " + entry.GetType().Name);
            }
        }
        // true = the lot is the sliced path's now (VnDest's sync page-in is skipped)
        static bool SpiOwnsDest(Lot lot) { return lot != null && SpiEtaOn() && SpiPipeline(lot.LotId); }

        // VnInst.RunHook: false = refuse (an NPC on a Loading lot); a household Sim waits for the lot (edge wait)
        static bool SpiRunHook(InteractionInstance ii, Lot lot)
        {
            if (lot == null || !SpiOn() || !SpiPipeline(lot.LotId)) return true;
            Sim a = ii.InstanceActor as Sim;
            int act = CloudedSlicedCore.RunAct(IsPlayerSim(a), SpiLoading(lot.LotId), SpiEtaOn());
            if (act == CloudedSlicedCore.kActRefuse) { PatchCounters()[6024]++; DiagLine(CloudedSlicedCore.RefuseLine(lot.LotId, "run")); return false; }
            if (act == CloudedSlicedCore.kActWait) SpiWaitLoaded(a, lot.LotId, "run", -1);
            return true;
        }

        // BuRouteHook.RouteHook (a successful plan, before the walk): a household Sim's route that ends on a clouded / loading lot
        // queues it with its ETA and waits only while the work left is longer than the trip (at most 5 s)
        static void SpiRouteHook(Sim s, Route r)
        {
            if (!Instantiator.kCloudedPageInEta || s == null || r == null || !SpiEtaOn() || !IsPlayerSim(s)) return;
            try
            {
                Lot lot = LotManager.GetLotAtPoint(r.GetDestPoint());
                if (lot == null) return;
                ulong id = lot.LotId;
                if (CbIndex(id) < 0 && !SpiLoading(id)) return;
                float dist = Math.Max(0f, r.GetDistanceRemaining());
                double eta = SpiEtaMs(dist);
                SpiWantLot(id, CloudedSlicedCore.kPrioHousehold, CbNowUs() + (long)(eta * 1000), dist, false, "route");
                // at the edge (under 1 s away): wait until Loaded (hidden objects have no footprint yet); farther: only while work > trip
                SpiWaitLoaded(s, id, eta < CloudedSlicedCore.kDeadlineMarginMs ? "edge" : "route", eta < CloudedSlicedCore.kDeadlineMarginMs ? -1 : eta);
            }
            catch (Exception) { }
        }

        // the edge wait (option B, Rodney 12-07). etaMs < 0: until the lot is Loaded; else while the work left is longer than the trip.
        // Past 5 s: only until the native part is in (budget 50 ms), then the lot is made visible and the Sim goes on (never stranded).
        // 30 s: the rest at once. Time counts only unpaused frames. Never refuses, moves or cancels the Sim.
        static void SpiWaitLoaded(Sim s, ulong id, string why, double etaMs)
        {
            if (!SpiPipeline(id)) return;
            double waited = 0; long last = CbNowUs();
            int prev; sSpiWaiters.TryGetValue(id, out prev);
            bool ceilingLogged = false;
            try
            {
                while (SpiPipeline(id))
                {
                    if (s.HasExitReason(ExitReason.Canceled) || s.HasExitReason(ExitReason.CanceledByScript)) break;
                    if (etaMs >= 0)
                    {
                        double left = CloudedSlicedCore.LeftRealMs(sSpiLoading.ContainsKey(id) ? 0 : Math.Max(0, SpiWorkMs(id) - (sSpiFlight == id ? sSpiFlightRec.NativeMs : 0)), CloudedSlicedCore.kMaxMs, 25);
                        if (!CloudedSlicedCore.RouteWaitMore(left, etaMs, waited)) break;
                    }
                    int st = CloudedSlicedCore.WaitState(waited);
                    sSpiWaiters[id] = st;
                    SpiWantLot(id, CloudedSlicedCore.kPrioHousehold, CbNowUs(), 0, false, "hh " + why);
                    if (st >= 2 && !ceilingLogged) { ceilingLogged = true; PatchCounters()[6026]++; DiagLine(CloudedSlicedCore.CeilingLine(id, Math.Max(0, SpiWorkMs(id) - (sSpiFlight == id ? sSpiFlightRec.NativeMs : 0)))); }
                    if (st >= 2 && sSpiFlight != id && !CloudedSlicedCore.Queued(sSpiQueue, sSpiWantId, id, sSpiCloudedNow)) { SpiActivate(id, "ceiling"); break; }   // native part in: visible, go on
                    if (st == 3) { SpiBeforeSync(id); SpiActivate(id, "hard-cap"); break; }
                    SaveSleep(0);
                    long now = CbNowUs();
                    if (Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Pause) waited += Math.Min(100.0, (now - last) / 1000.0);
                    last = now;
                }
            }
            finally { if (prev > 0) sSpiWaiters[id] = prev; else sSpiWaiters.Remove(id); }
            if (waited > 0) { PatchCounters()[6025]++; DiagLine(CloudedSlicedCore.WaitLine(id, waited, why)); }
        }

        // harness (reflect_call Ts3Fixes.Fixes.SlicedPageInCheck): "status" one line of the state, "want:<hex>" queues a lot as a
        // household destination now
        static long sSpiArmAtUs;
        static int sSpiPauseLoads, sSpiPauseRevealed;
        static bool sSpiQuitHold;   // harness quitwant only, cleared by SpiReset
        static int sSpiQuitTicks = 1; static ulong sSpiQuitLot;   // harness quitwant only: slices before the hold, the lot it asked for
        public static string SlicedPageInCheck(string op)
        {
            if (!SpiOn()) return "sliced-pagein: off";
            if (op != null && op.StartsWith("want:"))
            {
                ulong id; if (!ulong.TryParse(op.Substring(5).Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out id)) return "sliced-pagein: REFUSED bad id";
                if (CbIndex(id) < 0) return "sliced-pagein: REFUSED lot 0x" + id.ToString("X16") + " not clouded";
                SpiWantLot(id, CloudedSlicedCore.kPrioHousehold, CbNowUs(), 0, false, "harness");
                return "sliced-pagein: want lot=0x" + id.ToString("X16");
            }
            // hhvisit-arm (poll until "arm ready"): a clouded venue for hhvisit. Play can page every venue in (must-load radius, the
            // weather stone's draw: p2gc-hhvisit-sv c1207r2d "hhvisit no clouded venue", left 0); then the two nearest loaded
            // community lots outside the must-load radius and the ring of every household Sim are re-clouded (as the preload arm),
            // asked again at most every 10 s while none is out (a refusal retries)
            if (op == "hhvisit-arm")
            {
                Sim who = PlumbBob.SelectedActor;
                if (who == null) return "sliced-pagein: arm no selected sim";
                for (int i = 0; i < CloudedIc.Count(); i++)
                {
                    ulong id = CloudedIc.Id(i); Lot l = LotManager.GetLot(id);
                    if (l != null && l.IsCommunityLot && l != who.LotCurrent && !SpiPipeline(id)) return "sliced-pagein: arm ready lot=0x" + id.ToString("X16");
                }
                long nowUs = CbNowUs();
                if (sSpiArmAtUs != 0 && nowUs - sSpiArmAtUs < 10000000) return "sliced-pagein: arm waiting (re-cloud asked " + ((nowUs - sSpiArmAtUs) / 1000000) + " s ago)";
                List<KeyValuePair<float, ulong>> cand = new List<KeyValuePair<float, ulong>>();
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || l == who.LotCurrent || CbIndex(l.LotId) >= 0) continue;
                    float d = float.MaxValue;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && IsPlayerSim(s)) d = Math.Min(d, CldDist(s.Position, l));
                    if (d >= PreloadCore.InM(kCldFarM, true) + 90f) cand.Add(new KeyValuePair<float, ulong>(d, l.LotId));
                }
                if (cand.Count == 0) return "sliced-pagein: arm no community lot outside the must-load radius";
                cand.Sort((a, b) => a.Key.CompareTo(b.Key));
                string list = "";
                for (int i = 0; i < cand.Count && i < 2; i++) list += (i > 0 ? "," : "") + "0x" + cand[i].Value.ToString("X16");
                sSpiArmAtUs = nowUs;
                string al = "sliced-pagein: arm recloud " + list + "; " + CloudedBornCheck("recloud:" + list);
                DiagLine(al);
                return al;
            }
            // pausecount: paused-load / revealed since the last pausewant (the status line's counters are per session: earlier
            // page-ins at Play already loaded in a pause and were revealed, sliced-paused-sv c1207r2d "paused-load=4 revealed=3")
            if (op == "pausecount")
            {
                int[] pc = PatchCounters();
                string cl = "sliced-pagein: pausecount paused-load=+" + (pc[6064] - sSpiPauseLoads) + " revealed=+" + (pc[6065] - sSpiPauseRevealed) + " parked=" + sCbChecks.FindAll(x => x.Parked).Count;
                DiagLine(cl);
                return cl;
            }
            // hhvisit / hhvisit2: the selected Sim gets EA's VisitCommunityLot to the biggest (second biggest) clouded community lot:
            // the queue insert queues it with its ETA (P3), the run waits for it. "last" = that lot's state (4 = activated).
            if (op == "hhvisit" || op == "hhvisit2")
            {
                Sim who = PlumbBob.SelectedActor;
                if (who == null) return "sliced-pagein: hhvisit no selected sim";
                Lot best = null, second = null; uint bn = 0, sn = 0;
                for (int i = 0; i < CloudedIc.Count(); i++)
                {
                    ulong id = CloudedIc.Id(i); Lot l = LotManager.GetLot(id);
                    if (l == null || !l.IsCommunityLot || l == who.LotCurrent || SpiPipeline(id)) continue;
                    uint n = CloudedIc.Expect(Lo(id), Hi(id), 0);
                    if (n > bn) { second = best; sn = bn; best = l; bn = n; } else if (n > sn) { second = l; sn = n; }
                }
                // hhvisit2 takes the biggest when only one venue is left clouded (Play pages the rest in: sliced-edgecap-sv-1207 c1207r2c, left 1)
                Lot lot = op == "hhvisit" || second == null ? best : second;
                if (lot == null) return "sliced-pagein: hhvisit no clouded venue";
                sSpiLast = lot.LotId;
                InteractionInstance ii = VisitCommunityLot.Singleton.CreateInstance(lot, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool queued = who.InteractionQueue.Add(ii);
                string hv = "sliced-pagein: hhvisit lot=0x" + lot.LotId.ToString("X16") + " objects=" + (lot == best ? bn : sn) + " dist=" + CldDist(who.Position, lot).ToString("F0") + " queued=" + queued + " state=" + SpiState(lot.LotId);
                DiagLine(hv);
                return hv;
            }
            // §13.2 pausewant: in a player pause, the biggest clouded community lot is requested (camera class, deadline now); "hidden":
            // that lot's state, park and how many of its frozen objects still carry Model | Footprint (all = still hidden)
            // docs/384 §16 harness: "quitwant[:n|:drain][@0x<lot>]" requests that lot or the biggest clouded venue and keeps its sliced page-in mid-flight after its
            // first slice (flushes still finish it) so a quit to the main menu meets it in flight; "quitstate" reads that
            if (op == "quitid") return sSpiQuitLot.ToString();
            if (op == "quithex") return sSpiQuitLot.ToString("X16");
            if (op == "quitstate" || (op != null && op.StartsWith("quitwant")))
            {
                if (op == "quitstate")
                    return "sliced-pagein: quitstate lot=0x" + sSpiFlight.ToString("X16") + " ticks=" + (sSpiFlightRec != null ? sSpiFlightRec.Ticks : 0) + " hold=" + (sSpiQuitHold ? 1 : 0);
                ulong qb = 0; uint qn = 0;
                string arg = op.Substring(8).TrimStart(':');   // "quitwant:<n>": hold after n slices; "quitwant:drain": right after the script drain
                int at = arg.IndexOf("@0x");   // "...@0x<lot>": that lot, homes too, instead of the biggest venue
                if (at >= 0)
                {
                    if (!ulong.TryParse(arg.Substring(at + 3), System.Globalization.NumberStyles.HexNumber, null, out qb)) return "sliced-pagein: quitwant REFUSED bad lot";
                    arg = arg.Substring(0, at);
                    string qh = "sliced-pagein: quitwant HOLLOW lot=0x" + qb.ToString("X16") + " ";
                    if (CbIndex(qb) < 0) return qh + "not out";
                    if (FarLotExempt(LotManager.GetLot(qb))) return qh + "household scope or unknown";
                    if (SpiPipeline(qb) || CbBackedOff(qb) || HbUnitBorn(qb) > 0) return qh + "busy or backed off";
                    qn = CloudedIc.Expect(Lo(qb), Hi(qb), 0);
                    if (qn == 0) return qh + "no objects";
                }
                else for (int i = 0; i < CloudedIc.Count(); i++)
                {
                    ulong id = CloudedIc.Id(i); Lot l = LotManager.GetLot(id);
                    if (l == null || !l.IsCommunityLot || SpiPipeline(id) || CbBackedOff(id) || HbUnitBorn(id) > 0) continue;
                    uint n = CloudedIc.Expect(Lo(id), Hi(id), 0);
                    if (n > qn) { qn = n; qb = id; }
                }
                if (qb == 0) return "sliced-pagein: quitwant no clouded venue";
                sSpiQuitHold = true; sSpiLast = sSpiQuitLot = qb;
                if (arg == "drain") sSpiQuitTicks = 0; else if (!int.TryParse(arg, out sSpiQuitTicks) || sSpiQuitTicks < 1) sSpiQuitTicks = 1;
                SpiWantLot(qb, CloudedSlicedCore.kPrioCamera, CbNowUs(), 0, false, "harness quit");
                string qw = "sliced-pagein: quitwant lot=0x" + qb.ToString("X16") + " objects=" + qn;
                DiagLine(qw);
                return qw;
            }
            if (op == "pausewant")
            {
                if (!SpiPlayerPaused()) return "sliced-pagein: pausewant REFUSED not a player pause";
                ulong best = 0; uint bn = 0;
                for (int i = 0; i < CloudedIc.Count(); i++)
                {
                    ulong id = CloudedIc.Id(i); Lot l = LotManager.GetLot(id);
                    if (l == null || !l.IsCommunityLot || SpiPipeline(id) || CbBackedOff(id) || HbUnitBorn(id) > 0) continue;
                    uint n = CloudedIc.Expect(Lo(id), Hi(id), 0);
                    if (n > bn) { bn = n; best = id; }
                }
                if (best == 0) return "sliced-pagein: pausewant no clouded venue";
                sSpiLast = best;
                int[] pw0 = PatchCounters();
                sSpiPauseLoads = pw0[6064]; sSpiPauseRevealed = pw0[6065];
                SpiWantLot(best, CloudedSlicedCore.kPrioCamera, CbNowUs(), 0, false, "harness pause");
                string pw = "sliced-pagein: pausewant lot=0x" + best.ToString("X16") + " objects=" + bn + " state=" + SpiState(best);
                DiagLine(pw);
                return pw;
            }
            if (op == "hidden")
            {
                SpiFrozen f; int still = 0, n = 0;
                uint hide = (uint)(HiddenFlags.Model | HiddenFlags.Footprint);
                if (sSpiLoading.TryGetValue(sSpiLast, out f))
                    foreach (ObjectGuid g in f.Ids) { try { if (!Sims3.SimIFace.Objects.IsValid(g)) continue; n++; if ((World.ObjectGetHiddenFlags(g) & hide) == hide) still++; } catch (Exception) { } }
                CbCheck k = sCbChecks.Find(x => x.Id == sSpiLast);
                string hl = "sliced-pagein: hidden lot=0x" + sSpiLast.ToString("X16") + " state=" + SpiState(sSpiLast) + " parked=" + (k != null && k.Parked ? 1 : 0)
                    + " objects=" + n + " still-hidden=" + still + " paused=" + (SpiPlayerPaused() ? 1 : 0);
                DiagLine(hl);
                return hl;
            }
            if (op == "last") return "sliced-pagein: last lot=0x" + sSpiLast.ToString("X16") + " state=" + SpiState(sSpiLast);
            // freeze / thaw: page-in checks stop (the lot stays Loading) so the edge wait reaches its 5 s cap; thaw lets them run
            if (op == "freeze") { sCbFreezeChecks = true; return "sliced-pagein: checks frozen"; }
            if (op == "thaw") { sCbFreezeChecks = false; return "sliced-pagein: checks thawed"; }
            if (op == "waits")   // test: per loading lot, the check passes so far (-1: no check queued yet) and the seconds since its page-in began
            {
                foreach (SpiFrozen f in new List<SpiFrozen>(sSpiLoading.Values))
                {
                    CbCheck k = sCbChecks.Find(x => x.Id == f.Id);
                    DiagLine("sliced-pagein: wait lot=0x" + f.Id.ToString("X16") + " passes=" + (k == null ? -1 : k.Passes) + " age-s=" + ((CbNowUs() - f.StartUs) / 1000000)
                        + " replayed=" + (k != null && k.Replayed ? 1 : 0) + " parked=" + (k != null && k.Parked ? 1 : 0));
                }
                return "sliced-pagein: waits loading=" + sSpiLoading.Count;
            }
            int[] c = PatchCounters();
            string r = "sliced-pagein: status p2=" + (CloudedIc.Version() >= 5 ? 1 : 0) + " queue=" + sSpiQueue.Count + " flight=" + (sSpiFlight != 0 ? 1 : 0) + " loading=" + sSpiLoading.Count
                + " activated=" + c[6023] + " npc-refused=" + c[6024] + " hh-wait=" + c[6025] + " hh-ceiling=" + c[6026] + " preload=" + c[6027]
                + " paused-load=" + c[6064] + " revealed=" + c[6065] + " parked=" + sCbChecks.FindAll(x => x.Parked).Count;
            DiagLine(r);
            return r;
        }
    }
}
