namespace Ts3Fixes
{
    // Game-independent rules of proposebothhalves (ProposeBothHalves.cs, docs/2000), checked offline by
    // tools/selftest/proposebothhalves.
    public static class ProposeBothHalvesCore
    {
        public const string kProposeKey = "Propose Marriage";
        public const int kAPNormal = 10000, kAPFacialIdle = 17500;  // Sims3.SimIFace.AnimationPriority
        // Our wait never runs longer than this many sim ticks (~10 s at speed 1; the partner's half has ended already).
        public const int kCapTicks = 375;

        // Decisions after the partner's half ended
        public const int kNoClip = 0, kWould = 1, kWait = 2;
        // Why a wait ended
        public const int kGoOn = 0, kEnded = 1, kCap = 2, kExit = 3;

        // The propose path only: SocialInteractionA's own state request for the outcome (Accept / Reject / HarshReject
        // jazz state), not its "init" request or another social.
        public static bool IsCase(string actionKey, string stateName)
        {
            return actionKey == kProposeKey && !string.IsNullOrEmpty(stateName) && stateName != "init";
        }

        // A clip on the proposer that can be the proposer's half: the state machine's own priority, or the body band
        // [kAPNormal, kAPFacialIdle) jazz socials play at. Facial idles, look-ats and carry layers do not count.
        public static bool BodyClip(int priority, int smcPriority)
        {
            return priority == smcPriority || (priority >= kAPNormal && priority < kAPFacialIdle);
        }

        // Clips on the proposer now that were not there before the state request: the proposer's half still playing.
        public static int NewClips(string[] before, string[] now, int[] nowPri, int smcPriority, string[] outNames)
        {
            int n = 0;
            if (now == null || nowPri == null) return 0;
            for (int i = 0; i < now.Length && i < nowPri.Length; i++)
            {
                if (now[i] == null || !BodyClip(nowPri[i], smcPriority)) continue;
                if (Contains(before, now[i])) continue;
                if (outNames != null && n < outNames.Length) outNames[n] = now[i];
                n++;
            }
            return n;
        }

        static bool Contains(string[] a, string s)
        {
            if (a == null) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] == s) return true;
            return false;
        }

        // After the partner's half ended (the original request returned).
        public static int Decide(bool on, int newClips)
        {
            if (newClips <= 0) return kNoClip;
            return on ? kWait : kWould;
        }

        // One step of the wait: still live = one of the proposer's new clips is still playing.
        public static int Step(bool stillLive, bool exiting, bool gone, int waitedTicks)
        {
            if (gone || exiting) return kExit;
            if (!stillLive) return kEnded;
            if (waitedTicks >= kCapTicks) return kCap;
            return kGoOn;
        }

        // Probe verdict for one propose: the proposer's half was cut when one of its clips was still playing on the last
        // sample before EA's Cleanup disposed the state machine.
        public static bool Cut(bool liveAtLastSampleBeforeDispose, bool disposeSeen)
        {
            return disposeSeen && liveAtLastSampleBeforeDispose;
        }
    }
}
