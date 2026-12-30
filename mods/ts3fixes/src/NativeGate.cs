using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Rodney 2026-12-25: without a matching ts3native.asi the whole mod stays off for the session, so no save hook can
    // refuse a save that can never get its safety copy (docs/handoff/asi-missing-mod-off-1225.md).
    // Pure rules (selftest tools/selftest/nativegate).
    public static class NativeGateCore
    {
        // bumped on every release, together with TS3N_PAIR in native/ts3native/unseen.cpp
        public const uint kPair = 2;
        public const string kPairMark = "ts3n-pair=2";  // read out of the package by tools/harness/preflight.ts
        public const int kReady = 0, kNotReady = 1, kMissing = 2, kWrongVersion = 3;
        public const string kNotice = "ts3native.asi is missing or does not match this mod. The mod is turned off for this session. Reinstall both files (ts3native.asi and the ts3fixes package).";

        // ask(0) = "is ts3native there", ask(kPair) = "is it the matching one". A probe that throws is not an answer:
        // the mod stays on (no false alarm on a healthy install).
        public static int Decide(Predicate<uint> ask)
        {
            try { return !ask(0) ? kMissing : ask(kPair) ? kReady : kWrongVersion; }
            catch (Exception) { return kNotReady; }
        }

        public static bool Off(int state) { return state == kMissing || state == kWrongVersion; }

        // Moves the constructor's waiting lines into the applied list, creating it when there is none. Returns the list
        // to store. Only call once Apply has run or will never run: Apply returns at once when the list exists.
        public static List<object> Flush(object applied, List<string> pending)
        {
            List<object> log = applied as List<object> ?? new List<object>();
            foreach (string line in pending) log.Add(line);
            pending.Clear();
            return log;
        }
    }

    public static partial class Fixes
    {
        static bool sNgTold;
        static int sNgTries;
        internal static bool sNgOff; // set before anything below can throw: the constructor returns on it
        static readonly List<string> sNgPending = new List<string>();

        // A line from the constructor of Instantiator: there is no applied list before Apply, so it waits for the flush.
        internal static void CctorNote(string line) { sNgPending.Add(line); }

        internal static void CctorNotesFlush()
        {
            AppDomain d = AppDomain.CurrentDomain;
            d.SetData("ts3fixes.applied", NativeGateCore.Flush(d.GetData("ts3fixes.applied"), sNgPending));
        }

        // Asked once, before the first patch. ts3native installs in DllMain, before the exe's entry point, so by the time
        // any script runs it is either there or it never will be.
        internal static bool NativeGateOff()
        {
            int s = NativeGateCore.Decide(delegate(uint v) { return ViewerSend(40, v); });
            if (s == NativeGateCore.kReady) return false;
            sNgOff = NativeGateCore.Off(s);
            CctorNote("native gate: " + (s == NativeGateCore.kNotReady ? "ts3native could not be asked, mod left on"
                : (s == NativeGateCore.kMissing ? "ts3native gave no answer (missing, not loaded or older)" : "ts3native does not match package " + NativeGateCore.kPairMark)
                    + ", MOD OFF for this session"));
            if (!sNgOff) return false;
            CctorNotesFlush();  // Apply never runs
            return true;
        }

        // the first moment a notification can be shown: the first world of the session
        internal static void NativeGateNotice()
        {
            // a throw must not lose the notice: retried on the next world load, 3 tries in all
            if (sNgTold || sNgTries >= 3) return;
            sNgTries++;
            Sims3.UI.StyledNotification.Show(new Sims3.UI.StyledNotification.Format(NativeGateCore.kNotice, Sims3.UI.StyledNotification.NotificationStyle.kSystemMessage));
            sNgTold = true;
            CctorNote("native gate: notice shown");
            CctorNotesFlush();
        }
    }
}
