using System;
using ScriptCore;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12389: log only, one "recloud-write-probe" line per lot page-out. Switch kRecloudWriteProbe (default off: not patched).
    // Counts only; both hooks call EA's body with the same arguments, so nothing written changes.
    public static partial class Fixes
    {
        static bool sRwpTried, sRwpArmed, sRwpInEnd;
        static long sRwpT0, sRwpEndAt, sRwpEndDone, sRwpEndUs, sRwpSampleUs;
        static int sRwpEnds, sRwpBefore, sRwpDuring, sRwpSamples;
        static string sRwpWriters = "";

        static void ApplyWriteProbe()
        {
            if (sRwpTried) return;
            sRwpTried = true;
            bool end = Patch(typeof(ScriptCore.PersistWriter), "End", new Type[] { typeof(FastStreamWriter) }, typeof(RwpEndHook), "EndHook", "EndOrig");
            bool nw = Patch(typeof(ScriptCore.NativePersistWriter), "Write", new Type[] { typeof(uint) }, typeof(RwpNativeHook), "WriteHook", "WriteOrig");
            DiagLine("recloud-write-probe: hooks end=" + (end ? 1 : 0) + " native-write=" + (nw ? 1 : 0));
        }

        static void RwpArm()
        {
            if (!Instantiator.kRecloudWriteProbe) return;
            sRwpArmed = true; sRwpInEnd = false; sRwpVisited = null; sRwpCounting = false;
            sRwpEndAt = sRwpEndDone = sRwpEndUs = sRwpSampleUs = 0;
            sRwpEnds = sRwpBefore = sRwpDuring = sRwpSamples = 0;
            sRwpWriters = "";
            sRwpT0 = CbNowUs();
        }

        // tw0..tw1 = the native lot save (OutWrite). after-end holds the stream close with its compression (not separable from
        // managed code) and the rest of EA's native pass.
        static void RwpReport(ulong id, long tw0, long tw1, long[] seedTm)
        {
            if (!sRwpArmed) return;
            sRwpArmed = false;
            const double ms = 0.001;
            DiagLine("recloud-write-probe: lot=0x" + id.ToString("X16") + " save-ms=" + ((tw1 - tw0) * ms).ToString("F1")
                + " end-ms=" + (sRwpEndUs * ms).ToString("F1") + " rest-ms=" + ((tw1 - tw0 - sRwpEndUs) * ms).ToString("F1")
                + " before-end-ms=" + (sRwpEnds == 0 ? "-" : ((sRwpEndAt - tw0) * ms).ToString("F1"))
                + " after-end-ms=" + (sRwpEnds == 0 ? "-" : ((tw1 - sRwpEndDone) * ms).ToString("F1"))
                + " end-calls=" + sRwpEnds + " begin-to-save-ms=" + ((tw0 - sRwpT0) * ms).ToString("F1")
                + " seed-ms=" + (seedTm[0] * ms).ToString("F1") + " statics-ms=" + (sRcStaticsUs * ms).ToString("F1") + " scan-ms=" + (sRcScanUs * ms).ToString("F1")
                + " addobject-ms=" + (seedTm[1] * ms).ToString("F1") + " walk-ms=" + ((seedTm[0] - sRcStaticsUs - seedTm[1]) * ms).ToString("F1")
                + " nw-before-end=" + sRwpBefore + " nw-in-end=" + sRwpDuring + " nw-bytes=n/a sample-ms=" + (sRwpSampleUs * ms).ToString("F1")
                + " tokens-added=" + seedTm[2] + " tokens-used=" + RwpTokensUsed()
                + " writers=" + (sRwpWriters.Length == 0 ? "-" : sRwpWriters));
        }

        // Tokens used = distinct token indexes the writer looks up after the seed. The seed's own Adds give the index range;
        // a lookup of a token object itself (its own record) does not count. -1: not seen (fast-table hooks not in).
        static object sRwpVisited;
        static bool sRwpCounting;
        static int sRwpLo, sRwpHi, sRwpUsed;
        static byte[] sRwpSeen;

        static void RwpSeedBegin(object visited)
        {
            if (!sRwpArmed) return;
            sRwpVisited = visited; sRwpCounting = false; sRwpLo = int.MaxValue; sRwpHi = 0;
        }

        static void RwpAdded(int index) { if (index < sRwpLo) sRwpLo = index; if (index > sRwpHi) sRwpHi = index; }

        static void RwpCountBegin()
        {
            sRwpUsed = 0;
            if (sRwpVisited == null || sRwpHi < sRwpLo) return;
            sRwpSeen = new byte[sRwpHi - sRwpLo + 1];
            sRwpCounting = true;
        }

        static void RwpSeen(object key, int index)
        {
            int i = index - sRwpLo;
            if (i < 0 || i >= sRwpSeen.Length || sRwpSeen[i] != 0 || key is RcToken) return;
            sRwpSeen[i] = 1; sRwpUsed++;
        }

        static int RwpTokensUsed()
        {
            int n = sRwpCounting && sRwpUsed > 0 ? sRwpUsed : -1;
            sRwpVisited = null; sRwpCounting = false; sRwpSeen = null;
            return n;
        }

        public class RwpEndHook
        {
            public void EndHook(FastStreamWriter writer)
            {
                if (!sRwpArmed || sRwpInEnd) { EndOrig(writer); return; }
                sRwpInEnd = true;
                long t = CbNowUs();
                if (sRwpEnds++ == 0) sRwpEndAt = t;
                try { EndOrig(writer); }
                finally { sRwpEndDone = CbNowUs(); sRwpEndUs += sRwpEndDone - t; sRwpInEnd = false; }
            }
            public void EndOrig(FastStreamWriter writer) { }   // receives PersistWriter.End's body
        }

        public class RwpNativeHook
        {
            public int WriteHook(uint handle)
            {
                int r = WriteOrig(handle);
                if (!sRwpArmed) return r;
                if (sRwpInEnd) sRwpDuring++; else sRwpBefore++;
                if (sRwpSamples < 10)
                {
                    sRwpSamples++;
                    long t = CbNowUs();
                    sRwpWriters += (sRwpWriters.Length == 0 ? "" : ",") + RwpCaller();
                    sRwpSampleUs += CbNowUs() - t;
                }
                return r;
            }
            public int WriteOrig(uint handle) { return 0; }   // receives NativePersistWriter.Write's body
        }

        // the type that wrote the native handle: frame 0 = this, 1 = WriteHook's body, 2 = its caller. "?" where EA's Mono cannot walk.
        static string RwpCaller()
        {
            try
            {
                System.Reflection.MethodBase m = new System.Diagnostics.StackTrace().GetFrame(2).GetMethod();
                return m.DeclaringType.Name + "." + m.Name;
            }
            catch (Exception) { return "?"; }
        }
    }
}
