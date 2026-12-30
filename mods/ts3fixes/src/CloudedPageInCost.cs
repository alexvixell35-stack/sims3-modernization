using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/384 §7 M0 kCloudedPageInCost (default off, diagnostics only, needs cloudedborn): the cost of one lot page-in per step,
    // so the sliced page-in (docs/384) can be sized against the 5 s edge wait. One line per finished page-in check:
    //   pagein-cost lot= objects= path=born|recloud open= script-read= create= drain= init-frames= init-ms= checks= finish= census=
    //   catchup= tail= frame-max= over16= total= f0= init-work= names-scene= ea-script= checks-max= passes= act= act-n=
    // ms everywhere. open / script-read / create / drain / names-scene / ea-script come from native ([Clouded] PageInCost=1,
    // CloudedIc.PageInCost, CL_IC_VERSION 4; 3 on pc1207 only); without it they read -1. init = PageIn's return until no script proxy of the lot
    // waits for init (CbRunChecks' CheckReady); init-work = what those frames took over f0. checks = our CbRunChecks time for
    // this lot (sum, checks-max = longest pass). finish = EA's post-load step and ours (CbFinish up to the census), census = the
    // census and its compare (re-cloud: RcFinish, reattach included; no catch-up on that path), catchup = the replays after it.
    // tail = SgPagedIn + MtSweep of the finishing frame. frame-max / over16 = the 10 frames after the finish (CbStep's tickMs,
    // the finishing frame first). total = PageIn + checks + finish + census + catchup + tail (our sim-thread work, init excluded).
    // f0 = median of the last 30 frames before the page-in. act = the activation proxy: one ObjectGetHiddenFlags +
    // ObjectSetHiddenFlags(same value) round trip per object of the lot after the 10 frames (net zero: the flags are written
    // back unchanged); never on a household lot, the active lot or a Sim.
    public class PcRec
    {
        public ulong Id; public string Path; public int Objects, InitFrames = -1, Passes, Frames, Over16;
        public double PageInMs, Open = -1, ScriptRead = -1, Create = -1, Drain = -1, NamesScene = -1, EaScript = -1, EaMode;
        public double InitMs = -1, InitWork, Checks, ChecksMax, Finish, Census, Catchup, Sg, Mt = -1, FrameMax, F0;
        public long T0; public bool Finished;
    }

    public static partial class Fixes
    {
        static bool PcOn() { return Instantiator.kCloudedPageInCost && ShortcutOn("cloudedborn") && CbLive(); }

        const int kPcWindow = 30, kPcTailFrames = 10;
        static readonly double[] sPcWin = new double[kPcWindow];
        static int sPcWinN, sPcWinAt, sPcLines;
        static readonly Dictionary<string, int> sPcLotLines = new Dictionary<string, int>();   // "born:0x<id>" / "recloud:0x<id>"
        static readonly List<PcRec> sPcLive = new List<PcRec>();   // page-ins between PageIn's return and their line

        // harness: lines written this session for one path and lot ("recloud:0x<16 hex>", "born:0x<16 hex>", upper-case hex),
        // or all of them ("" / "all")
        public static int PageInCostCount(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "all") return sPcLines;
            int n; return sPcLotLines.TryGetValue(key, out n) ? n : 0;
        }

        static double PcMedian()
        {
            if (sPcWinN == 0) return 0;
            double[] a = new double[sPcWinN];
            Array.Copy(sPcWin, a, sPcWinN);
            Array.Sort(a);
            return a[sPcWinN / 2];
        }

        static double PcNative(int what) { return CloudedIc.PageInCost(what) / 1000.0; }

        // right after native PageIn returned with the lot in: native timers of this page-in, the start of the init clock
        static PcRec PcBegin(ulong id, double pageInMs)
        {
            if (!PcOn()) return null;
            PcRec p = new PcRec();
            p.Id = id; p.PageInMs = pageInMs; p.T0 = CbNowUs(); p.F0 = PcMedian();
            p.Path = RcIsOut(id) ? "recloud" : "born";
            p.Objects = CloudedIc.LotCount(Lo(id), Hi(id));
            try
            {
                if (CloudedIc.Version() >= 4)
                {
                    p.Open = PcNative(0); p.ScriptRead = PcNative(2); p.Drain = PcNative(3); p.Create = PcNative(4); p.NamesScene = PcNative(5);
                    p.EaMode = CloudedIc.PageInCost(7);
                    p.EaScript = p.EaMode == 1 ? CloudedIc.PageInCost(6) : PcNative(6);   // mode 1: raw rdtsc ticks
                }
            }
            catch (Exception) { }
            sPcLive.Add(p);
            return p;
        }

        static void PcChecks(CbCheck k, long t0)
        {
            if (k == null || k.Pc == null) return;
            double ms = (CbNowUs() - t0) / 1000.0;
            k.Pc.Checks += ms; k.Pc.Passes++;
            if (ms > k.Pc.ChecksMax) k.Pc.ChecksMax = ms;
        }

        static void PcInitDone(CbCheck k)
        {
            if (k.Pc == null || k.Pc.InitFrames >= 0) return;
            k.Pc.InitFrames = k.Passes; k.Pc.InitMs = (CbNowUs() - k.Pc.T0) / 1000.0;
        }

        static void PcFinish(CbCheck k, long f0, long f1, long f2, long f3)
        {
            if (k.Pc == null) return;
            k.Pc.Finish = (f1 - f0) / 1000.0; k.Pc.Census = (f2 - f1) / 1000.0; k.Pc.Catchup = (f3 - f2) / 1000.0;
            k.Pc.Finished = true;
            if (k.Pc.InitFrames < 0) { k.Pc.InitFrames = k.Passes; k.Pc.InitMs = (CbNowUs() - k.Pc.T0) / 1000.0; }   // finished at the ceiling
        }

        static void PcMt(long t0)
        {
            if (sPcLive.Count == 0) return;
            double ms = (CbNowUs() - t0) / 1000.0;
            foreach (PcRec p in sPcLive) if (p.Finished && p.Mt < 0) p.Mt = ms;   // the sweep of the finishing frame
        }

        // once per CbStep with the time since the last one (the frame just ended)
        static void PcFrame(double tickMs)
        {
            if (sPcLive.Count == 0 && !PcOn()) return;
            for (int i = sPcLive.Count - 1; i >= 0; i--)
            {
                PcRec p = sPcLive[i];
                if (!p.Finished) { if (p.InitFrames < 0 && tickMs > p.F0) p.InitWork += tickMs - p.F0; continue; }
                p.Frames++;
                if (tickMs > p.FrameMax) p.FrameMax = tickMs;
                if (tickMs > 16.0) p.Over16++;
                if (p.Frames < kPcTailFrames) continue;
                sPcLive.RemoveAt(i);
                PcLine(p);
            }
            if (sPcLive.Count > 0) return;   // f0 = frames with no page-in in flight
            sPcWin[sPcWinAt] = tickMs; sPcWinAt = (sPcWinAt + 1) % kPcWindow;
            if (sPcWinN < kPcWindow) sPcWinN++;
        }

        static void PcLine(PcRec p)
        {
            int n = 0;
            double act = -1;
            try
            {
                Lot lot = LotManager.GetLot(p.Id);
                // household exemption: never on a household's lot or the active lot (unknown scope = household: no lot, no proxy)
                if (lot != null && lot.Household == null && lot != LotManager.ActiveLot)
                {
                    long t = CbNowUs();
                    foreach (GameObject g in lot.GetObjects<GameObject>())
                    {
                        if (g == null || g is Sim || g.HasBeenDestroyed) continue;
                        uint f = World.ObjectGetHiddenFlags(g.ObjectId);
                        World.ObjectSetHiddenFlags(g.ObjectId, f);   // the same value back: net zero
                        n++;
                    }
                    act = (CbNowUs() - t) / 1000.0;
                }
            }
            catch (Exception x) { DiagLine("pagein-cost: act lot=0x" + p.Id.ToString("X16") + " threw " + x.GetType().Name); }
            double tail = p.Sg + Math.Max(0, p.Mt);
            double total = p.PageInMs + p.Checks + p.Finish + p.Census + p.Catchup + tail;
            sPcLines++;
            string key = p.Path + ":0x" + p.Id.ToString("X16");
            int ln; sPcLotLines.TryGetValue(key, out ln); sPcLotLines[key] = ln + 1;
            // the path spelled in the format (not a value), so the harness preflight finds "path=recloud open=" in one build string
            string head = p.Path == "recloud" ? "pagein-cost lot=0x{0} objects={1} path=recloud open={2}" : "pagein-cost lot=0x{0} objects={1} path=born open={2}";
            DiagLine(string.Format(head + " script-read={3} create={4} drain={5} init-frames={6} init-ms={7} checks={8} finish={9} census={10} catchup={11} tail={12} frame-max={13} over16={14} total={15} f0={16} init-work={17} names-scene={18} ea-script={19} checks-max={20} passes={21} pagein={22} act={23} act-n={24}",
                p.Id.ToString("X16"), p.Objects, PcF(p.Open), PcF(p.ScriptRead), PcF(p.Create), PcF(p.Drain), p.InitFrames, PcF(p.InitMs), PcF(p.Checks),
                PcF(p.Finish), PcF(p.Census), PcF(p.Catchup), PcF(tail), PcF(p.FrameMax), p.Over16, PcF(total), PcF(p.F0), PcF(p.InitWork), PcF(p.NamesScene),
                p.EaMode == 1 ? p.EaScript.ToString("F0") + "tsc" : PcF(p.EaScript), PcF(p.ChecksMax), p.Passes, PcF(p.PageInMs), PcF(act), n));
        }

        static string PcF(double v) { return v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture); }
    }
}
