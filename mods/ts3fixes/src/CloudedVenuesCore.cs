namespace Ts3Fixes
{
    // CloudedVenues.cs VnDestPass, pure (test audit 12-08 gap 7; tools/selftest/cloudinggates area VEN). A destination on a born
    // (clouded) lot pages in: with the venue lever for everyone; without it only for a household / selected / unknown-scope actor
    // (docs/391 MP-2 cloudedhhdest, IsPlayerSim: unknown scope counts as household). A lot the sliced page-in already owns with its
    // ETA (docs/384 P3) or that backed off is left to that path.
    public static class CloudedVenuesCore
    {
        public const int kSkip = 0, kPageIn = 1, kHhPageIn = 2;
        // bornHere = listed in the clouded index (CbIndex >= 0); player = IsPlayerSim(actor), read only without the lever
        public static int Dest(bool leverOn, bool hasActor, bool cloudedBorn, bool bornHere, bool backedOff, bool sliceOwns, bool player)
        {
            if (!leverOn && (!hasActor || !cloudedBorn)) return kSkip;
            if (!bornHere || backedOff || sliceOwns) return kSkip;
            if (leverOn) return kPageIn;
            return player ? kHhPageIn : kSkip;
        }

        // docs/370 §203: H8 (Sim.InternalOnSetLotCurrent) runs inside EA's native lot-membership event, so its page-ins move to the
        // next CbStep when the switch is on; a harness arm (venuetele / arrive) reads the result in the same call and keeps the old order
        public static bool ArrivalDefers(bool switchOn, bool harnessArm) { return switchOn && !harnessArm; }
        // a queued arrival runs cloudedarrive only for a live Sim still standing on that lot (else nothing arrived any more)
        public static bool ArrivalHolds(bool simLive, bool onLot) { return simLive && onLot; }

        // docs/405 sec. 3 kCloudedNativeEventDefer: any heavy lot work (CbPageIn, sliced flush) asked while EA's LotManager.OnWorldEvent is
        // on the stack (depth > 0) moves to the next CbStep; harness arms and the switch off keep the in-place order
        public static bool NativeEventDefers(bool switchOn, bool harnessArm, int depth) { return switchOn && !harnessArm && depth > 0; }

        // depth of nested native-event handlers; Run lowers it in finally, so a handler that throws cannot leave the gate stuck on
        public delegate void Body();   // mscorlib 2.0 has no non-generic Action
        public sealed class NativeEvDepth
        {
            int mD;
            string mSrc = "";
            public int Depth { get { return mD; } }
            public string Src { get { return mSrc; } }   // innermost dispatcher on the stack (docs/405 §7), "" outside
            public void Enter() { mD++; }
            public void Leave() { if (mD > 0) mD--; }
            // a hook names its dispatcher and gets the outer one back for its finally (nesting restores it)
            public string Enter(string src) { string p = mSrc; mSrc = src; mD++; return p; }
            public void Leave(string prev) { Leave(); mSrc = mD > 0 ? prev : ""; }
            public void Run(Body body) { Enter(); try { body(); } finally { Leave(); } }
            public void Run(string src, Body body) { string p = Enter(src); try { body(); } finally { Leave(p); } }
        }

        // counter [6206]: the ask came from a dispatcher the §5 swap did not cover (0x13 PlumbBob / PaperBoy, video, route, SACS ...)
        public static bool ExtendedSrc(string src) { return src != null && src != "" && src != "world11" && src != "lmworld"; }
    }
}
