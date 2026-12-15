using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline model of Play's wait for the chosen lot (docs/handoff/lot-race-1214.md point 1, AW22): WaitForLotHook -> PwLotIn -> PwAsk
// (PlayWait.cs) over a fake lot whose page-in can stall. Real code used: PlayWaitCore.InStep / StepMs, CloudedLimits.kLoadMs,
// RecloudCore.AfterFlush (the queue a live retry reads), RecloudCore.PageInAfterFlush and Classify (what a drop flush leaves).
// The loop below mirrors PwLotIn line for line; run.ts pins those lines in PlayWait.cs, so a change there fails until this is checked.
static class PlayLotWait
{
    const ulong kLot = 0x10, kHhSim = 0x20, kHhBag = 0x21, kPage0 = 0x100; const int kPage = 40;
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL lot wait: " + what); } }

    sealed class World
    {
        public int Tick = int.MaxValue - 3000, FrameMs = 16, Frames, Asks, Limits, InFailed, EaWaits; // TickCount wraps 3 s in
        public long NowUs, FlushedAtUs = -1;
        public bool Row = true, Slicing, DropPending, BackedOff, ShutAtFrame, Loading = true; public int ShutFrame = -1;
        public readonly Dictionary<ulong, RecloudCore.PageNode> Nodes = new Dictionary<ulong, RecloudCore.PageNode>();
        public readonly RecloudCore.AfterFlush Queue = new RecloudCore.AfterFlush();
        public int PageObjects() { int n = 0; foreach (ulong k in Nodes.Keys) if (k >= kPage0) n++; return n; }
        public bool HalfLoaded() { int n = PageObjects(); return n != 0 && n != kPage; }
        public long SinceFlushUs() { return DropPending ? 0 : FlushedAtUs < 0 ? long.MaxValue : NowUs - FlushedAtUs; }   // RcSinceFlushUs
        public void Sleep0() { Frames++; NowUs += FrameMs * 1000L; Tick = unchecked(Tick + FrameMs); if (Frames == ShutFrame) ShutAtFrame = true; Check(!HalfLoaded(), "half loaded at frame " + Frames); }
        // a running drop ends: what Classify calls paged goes, the household Sim and its bag stay
        public void Flush()
        {
            List<ulong> gone = new List<ulong>();
            foreach (ulong k in Nodes.Keys) if (RecloudCore.Classify(k, Nodes) == RecloudCore.kPaged) gone.Add(k);
            foreach (ulong k in gone) Nodes.Remove(k);
            Slicing = false; FlushedAtUs = NowUs;
        }
        // CbPageIn, the parts this wait meets: a drop it flushes, the settle gate (defer, nothing made), else the whole page at once
        public bool PageIn(string why)
        {
            bool flushed = false;
            if (Slicing) { Flush(); flushed = true; }
            if (!RecloudCore.PageInAfterFlush(flushed, SinceFlushUs())) { Queue.Defer(kLot, why); return false; }
            if (!Row) { Queue.Done(kLot); return true; }
            if (BackedOff) return false;
            for (int i = 0; i < kPage; i++) { RecloudCore.PageNode n = new RecloudCore.PageNode(); n.InVector = true; Nodes[kPage0 + (ulong)i] = n; }
            Row = false; Queue.Done(kLot);
            return true;
        }
        public bool Out() { return Row || Slicing || HalfLoaded(); }   // PwOut
        public void Ask() { Asks++; if (Slicing) Flush(); if (Row) PageIn("play wait"); if (Row) Queue.Defer(kLot, "play wait"); }   // PwAsk: drop first, CbFirst, queued
        public bool LotIn()   // PwLotIn
        {
            Ask();
            int last = Tick, ms = 0, asked = 0;
            for (; ; )
            {
                bool failed = !(Row || Slicing) || BackedOff;   // !HpClouded || CbBackedOff (SgHold: no half lot here)
                PlayInStep st = PlayWaitCore.InStep(Out(), failed, ms, CloudedLimits.kLoadMs);
                if (st != PlayInStep.Wait)
                {
                    if (st == PlayInStep.Limit) Limits++;
                    return st == PlayInStep.In;
                }
                Sleep0();
                if (ShutAtFrame) return false;
                if (Frames > 100000) { Check(false, "no end after 100000 frames"); return false; }   // the model's own cap: a wait without a limit fails, never hangs
                int now = Tick;
                ms += PlayWaitCore.StepMs(unchecked(now - last)); last = now;
                if (ms - asked >= 50) { asked = ms; Ask(); }
            }
        }
        public bool Hook()   // WaitForLotHook with playwaitguard off: EA's own wait follows in every case
        {
            if (!Loading) { EaWaits++; return true; }
            if (!LotIn() && !ShutAtFrame) InFailed++;
            EaWaits++;
            return true;
        }
        // live, once a frame: CbAfterFlushStep
        public bool LiveStep()
        {
            ulong id; string why;
            if (!Queue.Next(k => Row, k => SinceFlushUs(), k => BackedOff, out id, out why)) return false;
            return PageIn(why + " (after flush)");
        }
    }

    static World Setup()
    {
        World w = new World();
        RecloudCore.PageNode sim = new RecloudCore.PageNode(); sim.IsSim = true; w.Nodes[kHhSim] = sim;
        RecloudCore.PageNode bag = new RecloudCore.PageNode(); bag.InvOwner = kHhSim; w.Nodes[kHhBag] = bag;   // in the household Sim's inventory
        return w;
    }
    static void Untouched(World w, string what) { Check(w.Nodes.ContainsKey(kHhSim) && w.Nodes.ContainsKey(kHhBag) && w.Nodes[kHhSim].IsSim, what + ": household Sim and its bag untouched"); }

    public static int Run()
    {
        World w = Setup();   // the lot comes in at the first ask
        Check(w.Hook() && w.PageObjects() == kPage && w.Frames == 0 && w.Limits == 0 && w.InFailed == 0 && w.EaWaits == 1 && w.Queue.Count == 0, "a clouded lot comes in before EA's wait");
        w = Setup(); w.Loading = false;
        Check(w.Hook() && w.Asks == 0 && w.Frames == 0 && w.EaWaits == 1 && w.Row, "outside a loading screen: EA's wait only");

        w = Setup(); w.Slicing = true;   // a drop of the lot runs at Play: it ends, the page-in waits out the settle window
        for (int i = 0; i < 10; i++) w.Nodes[kPage0 + (ulong)i] = new RecloudCore.PageNode();   // half dropped: 10 of 40 still there
        w.Nodes[kPage0].InVector = true; for (int i = 1; i < 10; i++) w.Nodes[kPage0 + (ulong)i].InVector = true;
        Check(w.Hook() && w.PageObjects() == kPage && w.Limits == 0 && w.InFailed == 0, "a running drop ends, then the page-in");
        Check(w.Frames * w.FrameMs >= RecloudCore.kFlushSettleUs / 1000 && w.Frames * w.FrameMs < RecloudCore.kFlushSettleUs / 1000 + 100, "in after the settle window, not " + w.Frames * w.FrameMs + " ms");
        Untouched(w, "drop at Play");

        foreach (int frame in new int[] { 16, 33, 250, 1999 })
        {
            w = Setup(); w.Slicing = true; w.DropPending = true; w.FrameMs = frame;   // the game never lets the dropped scripts go
            Check(w.Hook() && w.Limits == 1 && w.InFailed == 1 && w.EaWaits == 1, frame + " ms frames: stalled wait gives up once, EA's flow goes on");
            int waited = w.Frames * frame;
            Check(waited >= CloudedLimits.kLoadMs && waited < CloudedLimits.kLoadMs + frame, frame + " ms frames: gave up after " + waited + " ms, not at the 15 s limit");
            Check(w.PageObjects() == 0 && w.Row && w.Queue.Has(kLot), frame + " ms frames: the lot is whole out and stays queued");
            Untouched(w, frame + " ms frames");
            w.DropPending = false; w.Loading = false;   // live: the game let go, the queued page-in runs
            int steps = 0; while (w.Row && steps < 1000) { w.LiveStep(); w.Sleep0(); steps++; }
            Check(!w.Row && w.PageObjects() == kPage && w.Queue.Count == 0, frame + " ms frames: a later page-in brings the lot in whole, once");
            Untouched(w, frame + " ms frames, later page-in");
        }

        w = Setup(); w.DropPending = true; w.FrameMs = 1000; w.Tick = int.MaxValue - 500;   // seconds-long frames around the TickCount wrap
        Check(w.Hook() && w.Limits == 1 && w.Frames == 15, "1 s frames over the wrap: 15 frames, not " + w.Frames);
        w = Setup(); w.DropPending = true; w.FrameMs = 3600000;   // the process stood still for an hour per frame: 2 s count
        Check(w.Hook() && w.Limits == 1 && w.Frames == CloudedLimits.kLoadMs / PlayWaitCore.kStepMaxMs + 1, "an hour a frame counts 2 s: " + w.Frames + " frames");
        w = Setup(); w.BackedOff = true;
        Check(w.Hook() && w.Frames == 0 && w.Limits == 0 && w.InFailed == 1 && w.PageObjects() == 0, "a page-in that failed is not waited for");
        Check(w.Queue.Has(kLot), "a failed page-in stays queued for later");
        w.BackedOff = false; w.Loading = false; w.LiveStep();
        Check(!w.Row && w.PageObjects() == kPage && w.Queue.Count == 0, "after its backoff the queued page-in brings the lot in");
        w = Setup(); w.Row = false; for (int i = 0; i < 10; i++) { RecloudCore.PageNode n = new RecloudCore.PageNode(); n.InVector = true; w.Nodes[kPage0 + (ulong)i] = n; }
        Check(w.Hook() && w.Frames == 0 && w.InFailed == 1 && w.EaWaits == 1, "a half loaded lot never counts as in");
        w = Setup(); w.DropPending = true; w.ShutFrame = 30;
        Check(w.Hook() && w.Frames == 30 && w.Limits == 0 && w.InFailed == 0, "world shut down in the wait: no limit, no failure message");
        return sFail;
    }
}
