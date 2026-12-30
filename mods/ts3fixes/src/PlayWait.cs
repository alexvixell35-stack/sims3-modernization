using System;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.UI.GameEntry;
namespace Ts3Fixes
{
    // docs/1016: the "Loading..." screen after Play that never closes. EA's MiniLoad.WaitForLotsTask waits in
    // ScriptCore.World.WaitForLot until no object or Sim on the chosen lot is still loading; that wait has no time limit.
    //   "play: wait" lines (always on, logging only): what the flow waits for at 10, 30, 60 s and then each minute, 8 at most.
    //   playwaitguard (tuning kPlayWaitGuard, default off until its forced repro passed): inside a MiniLoad the native wait runs
    //     on a helper task. EA's flow goes on without the answer only after 120 s in the wait, 60 s without any movement and
    //     with none of our page-ins in flight (PlayWaitCore). The helper is then destroyed, so no task stays in the native wait.
    // Household rule: the chosen lot is the household's own. Before that point the result is EA's; at that point EA would wait
    // on. HouseholdToo does not apply: no exemption is lifted.
    // Counters: [9374] lines, [9375] longest Play wait in ms, [9376] waits the guard ended.
    // The chosen lot's wait (PwLotIn, 15 s) is modelled in tools/selftest/playwait/PlayLotWaitTest.cs; run.ts pins the lines it mirrors.
    // mutant: ["play wait: no limit", "PlayWaitCore.InStep(PwOut(id), failed, ms, CloudedLimits.kLoadMs)", "PlayWaitCore.InStep(PwOut(id), failed, ms, int.MaxValue)"]
    // mutant: ["play wait: the clock is not fed", "ms += PlayWaitCore.StepMs(unchecked(now - last)); last = now;", "last = now;"]
    // mutant: ["play wait: asked once only", "if (ms - asked >= 50) { asked = ms; PwAsk(id, \"play wait\"); }", ""]
    // mutant: ["play wait: a running drop is not ended", "if (RcSlicing(id)) RcSliceFlushLot(lot, why);", ""]
    // mutant: ["play wait: a lot still out is not queued for later", "if (CbIndex(id) >= 0) sCbAfterFlush.Defer(id, why);", ""]
    // mutant: ["play wait: a failed page-in is waited for", "failed = !HpClouded(id) || CbBackedOff(id) || SgHold(id);", "failed = false;"]
    // mutant: ["play wait: no failure message", "if (!PwLotIn(lotID) && !GameStates.IsWorldShuttingDown) PwInFailed(lotID);", "PwLotIn(lotID);"]
    // mutant: ["play wait: also outside a loading screen", "if (!load) return WaitForLotOrig(", "if (false) return WaitForLotOrig("]
    // mutant: ["play wait: a half loaded lot counts as in", "return HpClouded(id) || sSgPartial.ContainsKey(id) || sSgNoScript.ContainsKey(id);", "return HpClouded(id);"]
    public static partial class Fixes
    {
        static ulong sPwLot;                   // the lot of the running WaitForLot
        static bool sPwIn, sPwDone, sPwHooked;
        static bool sPwOff;                    // a helper task outlived its removal: no more guarding this session
        static int sPwWatch;

        static void PwApply()
        {
            sPwHooked = Patch(typeof(ScriptCore.World), "WaitForLot", new Type[] { typeof(ulong), typeof(bool), typeof(bool) }, typeof(PlayWaitHooks), "WaitForLotHook", "WaitForLotOrig");
            if (!sPwHooked) DiagLine("play: wait hook refused: " + AppliedLog()[AppliedLog().Count - 1]);
        }

        // not sPwAnswers: a wait may be live (second Play, watch end). PwGuarded's finally removes its entry; the entry of a task
        // killed in its sleep stays until world quit (one per Play; a new helper has a new id, so it is never read again).
        static void PwReset() { sPwIn = false; sPwDone = false; }
        internal static void PwWorldQuit() { sPwAnswers.Clear(); }

        // before EA places or activates the family: a chosen lot that is still clouded is whole before the flow waits for it
        static void PwLotWhole(ulong lotId)
        {
            PwReset();
            PwAsk(lotId, "play");
            // not a task here: what is left is waited for in WaitForLotHook, before EA's own wait
            if (PwOut(lotId)) DiagLine("play: lot 0x" + lotId.ToString("X16") + " is not in yet at Play, the loading screen waits for it");
        }

        // not in: clouded, half dropped, loading, or only half there. Not readable = not in.
        static bool PwOut(ulong id)
        {
            try { return HpClouded(id) || sSgPartial.ContainsKey(id) || sSgNoScript.ContainsKey(id); }
            catch (Exception) { return true; }
        }

        // one try: a drop of this lot ends first, then the page-in. Still out = it also waits in the page-in queue.
        static void PwAsk(ulong id, string why)
        {
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null) return;
                if (RcSlicing(id)) RcSliceFlushLot(lot, why);
                CbFirst(lot, why);
                if (CbIndex(id) >= 0) sCbAfterFlush.Defer(id, why);
            }
            catch (Exception e) { DiagLine("play: page-in of the chosen lot threw " + e.GetType().Name + ": " + e.Message); }
        }

        // in a task only: the chosen lot is in before the flow goes on. false = its page-in failed or the limit is over.
        static bool PwLotIn(ulong id)
        {
            PwAsk(id, "play wait");
            int last = System.Environment.TickCount, ms = 0, asked = 0;
            for (bool first = true; ; first = false)
            {
                bool failed = true;
                try { failed = !HpClouded(id) || CbBackedOff(id) || SgHold(id); } catch (Exception) { }
                PlayInStep st = PlayWaitCore.InStep(PwOut(id), failed, ms, CloudedLimits.kLoadMs);
                if (st == PlayInStep.Wait && first) PatchCounters()[CloudedLimits.kCtrPlayWait]++;
                if (st != PlayInStep.Wait)
                {
                    if (st == PlayInStep.Limit) LimitHit("play-load", id, ms, CloudedLimits.kLoadMs, "refused");
                    if (!first || st != PlayInStep.In) DiagLine("play: lot 0x" + id.ToString("X16") + (st == PlayInStep.In ? " is in after " : " is NOT in after ") + ms + " ms" + (st == PlayInStep.Failed ? ", its page-in failed" : ""));
                    return st == PlayInStep.In;
                }
                Simulator.Sleep(0);
                if (GameStates.IsWorldShuttingDown) return false;
                int now = System.Environment.TickCount;
                ms += PlayWaitCore.StepMs(unchecked(now - last)); last = now;
                if (ms - asked >= 50) { asked = ms; PwAsk(id, "play wait"); }
            }
        }

        // PLAYWAIT-1214 CALL PLACE: the only one. The second page-in and the message of bugfix/playwait-1214 (PwFlow.Retry, then
        // PwFlow.Tell) go here when that branch is merged. Until then the line is all that happens and EA's own wait goes on.
        static void PwInFailed(ulong id)
        {
            DiagLine("play: ERROR the chosen lot 0x" + id.ToString("X16") + " is not whole, the game goes on without it");
        }

        public class PlayWaitHooks
        {
            public bool WaitForLotHook(ulong lotID, bool waitForSims, bool waitForObjects)
            {
                bool load = false;
                try { load = MiniLoad.Loading; } catch (Exception) { }
                if (!load) return WaitForLotOrig(lotID, waitForSims, waitForObjects);
                sPwLot = lotID; sPwIn = true; sPwDone = false;
                try
                {
                    if (!PwLotIn(lotID) && !GameStates.IsWorldShuttingDown) PwInFailed(lotID);
                    if (sPwOff || !ShortcutOn("playwaitguard")) return WaitForLotOrig(lotID, waitForSims, waitForObjects);
                    return PwGuarded(this, lotID, waitForSims, waitForObjects);
                }
                finally { sPwIn = false; sPwDone = true; }
            }
            public bool WaitForLotOrig(ulong lotID, bool waitForSims, bool waitForObjects) { return false; } // receives ScriptCore.World.WaitForLot
        }

        sealed class PwAnswer { public bool Done, Failed, Result; public PlayWaitClock Clock; }
        // by helper id: PwGuarded's frame sleeps, so it holds ids and ints only (waitinglocals); the helpers below hold our objects.
        // No entry (a frame resumed after a load) = failed: EA's own wait runs.
        static readonly System.Collections.Generic.Dictionary<ulong, PwAnswer> sPwAnswers = new System.Collections.Generic.Dictionary<ulong, PwAnswer>();

        static ObjectGuid PwStart(PlayWaitHooks world, ulong lot, bool sims, bool objects)
        {
            PwAnswer a = new PwAnswer();
            ObjectGuid helper = Simulator.AddObject(new LoopTask(delegate
            {
                try { bool r = world.WaitForLotOrig(lot, sims, objects); a.Result = r; }   // nothing of ours on the stack while it waits
                catch (Exception) { a.Failed = true; }
                if (Instantiator.kPlayWaitTestStall && !a.Failed) Simulator.Sleep(uint.MaxValue);   // forced repro: the answer never arrives
                a.Done = true;
            }));
            a.Clock = new PlayWaitClock(System.Environment.TickCount, PwFacts(null, lot));
            sPwAnswers[helper.Value] = a;
            return helper;
        }

        static bool PwDone(ObjectGuid helper) { PwAnswer a; return !sPwAnswers.TryGetValue(helper.Value, out a) || a.Done; }

        static bool PwResult(ObjectGuid helper, out bool result)
        {
            PwAnswer a;
            result = false;
            if (!sPwAnswers.TryGetValue(helper.Value, out a) || a.Failed) return false;
            result = a.Result;
            return true;
        }

        // once a second while the helper waits. true = the guard ends the wait
        static bool PwStep(ObjectGuid helper, ulong lot, int now, int min, int still)
        {
            PwAnswer a;
            if (!sPwAnswers.TryGetValue(helper.Value, out a)) return false;
            if (Simulator.GetTask(helper) == null) { a.Failed = a.Done = true; return false; }   // the helper is gone without an answer (GetTask: a LoopTask has no proxy, GetProxy is always null for it)
            if (!a.Clock.Feed(now, PwFacts(null, lot), ShortcutOn("playwaitguard"), min, still)) return false;
            PatchCounters()[9376]++;
            DiagLine("play: wait ENDED by guard after " + a.Clock.WaitMs / 1000 + " s: lot 0x" + lot.ToString("X16") + ", still for " + a.Clock.StillMs / 1000
                + " s, pending ?, first pending ?" + (Instantiator.kPlayWaitTestStall ? " (forced repro)" : ""));
            return true;
        }

        static bool PwGuarded(PlayWaitHooks world, ulong lot, bool sims, bool objects)
        {
            ObjectGuid helper = PwStart(world, lot, sims, objects);
            try
            {
                int min = PlayWaitCore.Limit(Instantiator.kPlayWaitGuardMinMs, PlayWaitCore.kMinMs, Instantiator.kPlayWaitTestStall);
                int still = PlayWaitCore.Limit(Instantiator.kPlayWaitGuardStillMs, PlayWaitCore.kStillMs, Instantiator.kPlayWaitTestStall);
                int next = unchecked(System.Environment.TickCount + 1000);
                while (!PwDone(helper))
                {
                    Simulator.Sleep(0);
                    if (PwDone(helper)) break;
                    int now = System.Environment.TickCount;
                    if (unchecked(now - next) < 0) continue;
                    next = unchecked(now + 1000);
                    if (!PwStep(helper, lot, now, min, still)) continue;
                    PwDrop(helper);
                    return true;
                }
                bool result;
                if (PwResult(helper, out result)) return result;
            }
            finally { sPwAnswers.Remove(helper.Value); }
            DiagLine("play: wait helper ended without an answer, EA's own wait runs");
            return world.WaitForLotOrig(lot, sims, objects);
        }

        // no task of ours stays in the native wait: an answer that comes later finds no task id and is dropped by the game
        static void PwDrop(ObjectGuid helper)
        {
            Simulator.DestroyObject(helper);
            for (int i = 0; i < 10 && Simulator.GetTask(helper) != null; i++) Simulator.Sleep(0);   // ids leave the host maps at the next tick
            sPwOff = Simulator.GetTask(helper) != null;
            DiagLine(sPwOff ? "play: wait helper task STILL THERE after its removal, playwaitguard is off for this session" : "play: wait helper task removed, saving is free");
        }

        static PlayWaitFacts PwFlags(Household hh)
        {
            PlayWaitFacts f = new PlayWaitFacts();
            try { f.MiniLoad = MiniLoad.Loading; } catch (Exception) { }
            try { f.HouseholdActive = Household.ActiveHousehold != null && (hh == null || Household.ActiveHousehold == hh); } catch (Exception) { }
            try { f.MapView = CameraController.IsMapViewModeEnabled(); } catch (Exception) { }
            f.InLotWait = sPwIn; f.LotWaitDone = sPwDone;
            return f;
        }

        static PlayWaitFacts PwFacts(Household hh, ulong lotId)
        {
            PlayWaitFacts f = PwFlags(hh);
            f.Pending = f.LotObjects = f.LotSims = f.OursLeft = -1;
            f.OursBusy = true;   // not readable = busy
            try
            {
                Lot lot = LotManager.GetLot(lotId);
                if (lot != null) { f.LotObjects = lot.GetObjects<GameObject>().Length; f.LotSims = lot.GetAllActors().Count; }
            }
            catch (Exception) { }
            try { f.OursLeft = Math.Max(CbCount(), 0) + sSpiQueue.Count + sCbChecks.Count; } catch (Exception) { }
            // not SpiAny(): that is true whenever the sliced page-in is switched on
            try { f.OursBusy = sSpiFlight != 0 || sRcSlice != null && (sRcSlice.Id == lotId || !RcPaused()) || SpiLoading(lotId); } catch (Exception) { }   // a paused drop of another lot does not move
            return f;
        }

        // from the active family (or the 60 s limit of PlayWatch) to the end of the loading screen
        static void PwWatch(Household hh, ulong lotId, int t0)
        {
            int gen = sActionGen, my = ++sPwWatch, last = 0, ms = 0;
            if (!MiniLoad.Loading) return;
            while (MiniLoad.Loading)
            {
                ms = unchecked(System.Environment.TickCount - t0);
                if (PlayWaitCore.LogDue(ms, last)) { last = ms; PatchCounters()[9374]++; DiagLine(PwLine(hh, sPwIn ? sPwLot : lotId, ms)); }
                Simulator.Sleep(0);
                if (gen != sActionGen || my != sPwWatch) return;   // a new world or a newer Play
            }
            PlayWaitFacts f = PwFlags(hh);
            f.MiniLoad = true;   // the step it stood in when the loading screen closed
            if (ms > PatchCounters()[9375]) PatchCounters()[9375] = ms;
            DiagLine("play: wait ended after " + ms + " ms, step " + PlayWaitCore.StepText(f, sPwHooked));
            PwReset();
        }

        static string PwLine(Household hh, ulong lotId, int ms)
        {
            PlayWaitFacts f = PwFacts(hh, lotId);
            StringBuilder b = new StringBuilder("play: wait ");
            b.Append(PlayWaitCore.StepText(f, sPwHooked)).Append(' ').Append(ms / 1000).Append(" s, lot 0x").Append(lotId.ToString("X16"));
            try { Lot lot = LotManager.GetLot(lotId); b.Append(lot == null ? " not loaded" : " \"" + lot.Name + "\" loaded"); } catch (Exception) { b.Append(" ?"); }
            try { b.Append(", row ").Append(RcSlicing(lotId) ? "slicing" : SpiLoading(lotId) ? "loading" : RcIsOut(lotId) ? "out" : CbIndex(lotId) >= 0 ? "born" : "none"); } catch (Exception) { b.Append(", row ?"); }
            b.Append(", objects ").Append(PwNum(f.LotObjects)).Append(", sims ").Append(PwNum(f.LotSims));
            // light: the objects of the lot that are not in the world yet (what EA's wait can still be counting), 3 at most
            try
            {
                Lot lo = LotManager.GetLot(lotId); int k = 0, m = 0;
                if (lo != null)
                    foreach (GameObject o in lo.GetObjects<GameObject>())
                        if (o != null && !o.InWorld) { if (k++ < 3) b.Append(k == 1 ? ", not in world: " : ", ").Append(o.GetType().Name).Append(" 0x").Append(o.ObjectId.Value.ToString("X")); else m++; }
                if (m > 0) b.Append(" +").Append(m);
            }
            catch (Exception) { }
            try
            {
                int n = 0;
                if (hh != null)
                    foreach (Sim s in hh.AllActors)
                        if (s != null && (s.LotCurrent == null || s.LotCurrent.LotId != lotId)) b.Append(n++ == 0 ? " (not on the lot: " : ", ").Append(s.FullName);
                if (n > 0) b.Append(')');
            }
            catch (Exception) { }
            b.Append(", pending ").Append(PwNum(f.Pending));
            // EA has no way to ask for the camera's tether: the distance from its target to the lot stands in for it
            try
            {
                Lot lot = LotManager.GetLot(lotId);
                b.Append(", camera ").Append(f.MapView ? "map" : "lot").Append(" view");
                if (lot != null) b.Append(' ').Append((int)(CameraController.GetTarget() - lot.Position).Length()).Append(" m from the lot");
            }
            catch (Exception) { b.Append(", camera ?"); }
            try { b.Append(", lot locked ").Append(LotManager.ActiveLotLocked).Append(", substate ").Append(GameStates.GetCurrentSubState()); } catch (Exception) { }
            try { b.Append(", speed ").Append(Sims3.Gameplay.Gameflow.CurrentGameSpeed).Append(", ui tasks ").Append(Sims3.UI.UIManager.TaskCount); } catch (Exception) { }
            b.Append(", ours busy ").Append(f.OursBusy).Append(", ours left ").Append(PwNum(f.OursLeft)).Append(", helpers ").Append(sPwAnswers.Count);
            return b.ToString();
        }

        static string PwNum(int n) { return n < 0 ? "?" : n.ToString(); }
    }
}
