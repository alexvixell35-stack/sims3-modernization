namespace Ts3Fixes
{
    // Game-independent rules of proposebothhalves (ProposeBothHalves.cs, docs/2000), checked offline by
    // tools/selftest/proposebothhalves.
    public static class ProposeBothHalvesCore
    {
        public const string kProposeKey = "Propose Marriage";
        // Our wait never runs longer than this many sim ticks (~10 s at speed 1; the partner's half has ended already).
        public const int kCapTicks = 375;

        // Decisions after the partner's half ended (EA's request returned)
        public const int kNoSignal = 0, kWould = 1, kWait = 2, kDone = 3;
        // Why a wait ended
        public const int kGoOn = 0, kEnded = 1, kCap = 2, kExit = 3;
        // Probe verdict for one propose
        public const int kCutNo = 0, kCutYes = 1, kCutUnknown = 2;

        // The propose path only: SocialInteractionA's own state request for the outcome (Accept / Reject / HarshReject
        // jazz state), not its "init" request or another social.
        public static bool IsCase(string actionKey, string stateName)
        {
            return actionKey == kProposeKey && !string.IsNullOrEmpty(stateName) && stateName != "init";
        }

        // After EA's request returned. partnerIdle: the end of the partner's half of the outcome state was seen
        // (PbhEventLog.DoneAt), so the event signal works for this state machine; without it we know nothing and do not
        // wait. proposerIdle: the proposer's half has ended already.
        public static int Decide(bool on, bool partnerIdle, bool proposerIdle)
        {
            if (!partnerIdle) return kNoSignal;
            if (proposerIdle) return kDone;
            return on ? kWait : kWould;
        }

        // One step of the wait.
        public static int Step(bool proposerIdle, bool exiting, bool gone, int waitedTicks)
        {
            if (gone || exiting) return kExit;
            if (proposerIdle) return kEnded;
            if (waitedTicks >= kCapTicks) return kCap;
            return kGoOn;
        }

        // Probe verdict: with a working signal (end of the partner's half seen) and the state machine disposed, the
        // proposer's half was cut when its end was never seen before that.
        public static int Cut(bool partnerIdle, bool proposerIdle, bool disposeSeen)
        {
            if (!partnerIdle || !disposeSeen) return kCutUnknown;
            return proposerIdle ? kCutNo : kCutYes;
        }
    }

    // SACS events of one state machine, in arrival order (every event the client delivers passes its EventFired). The end
    // of one actor's half is what StateMachineClient.RequestState(yield) itself waits for: the state's StateEntered
    // (subtype 3, id = state hash), then AnimationDone (subtype 5) with the actor's hash as id (kRequestEmulateEdith, on by
    // default; or kSynchronized for all actors), or a became-idle pair (subtype 11 with the actor hash, then an event whose id is the state hash).
    // Heartbeats (4) and log messages (2) are counted, not stored.
    public sealed class PbhEventLog
    {
        public const uint kMessage = 2u, kEntered = 3u, kHeartbeat = 4u, kAnimDone = 5u, kBecameIdle = 11u;  // SacsEventSubTypes
        // Sims3.SimIFace.SACS.ControlCodes.kCCSynchronized: the id of an AnimationDone for the synchronized animation of all
        // actors; RequestState(yield) accepts it as the end of any actor's half. Run 4 (Accept, both graphs) showed only this
        // one: [inferred from the name, native not read] x's and y's halves of a social state end together as one block.
        public const uint kSynchronized = 1109422689u;
        const int kMax = 128;
        readonly uint[] mSub = new uint[kMax], mId = new uint[kMax];
        readonly long[] mTick = new long[kMax];
        readonly int[] mBySub = new int[16];
        int mCount, mTotal, mDropped;

        public int Count { get { return mCount; } }
        public int Total { get { return mTotal; } }
        public int Dropped { get { return mDropped; } }
        public int SubCount(uint sub) { return sub < 16 ? mBySub[sub] : 0; }
        public uint SubAt(int i) { return mSub[i]; }
        public uint IdAt(int i) { return mId[i]; }
        public long TickAt(int i) { return mTick[i]; }

        public void Feed(uint sub, uint id, long tick)
        {
            mTotal++;
            if (sub < 16) mBySub[sub]++;
            if (sub == kHeartbeat || sub == kMessage) return;
            if (mCount >= kMax) { mDropped++; return; }
            mSub[mCount] = sub; mId[mCount] = id; mTick[mCount] = tick; mCount++;
        }

        // Index of the first StateEntered of the state, -1 if none.
        public int EnteredIndex(uint state)
        {
            for (int i = 0; i < mCount; i++) if (mSub[i] == kEntered && mId[i] == state) return i;
            return -1;
        }

        public long EnteredAt(uint state)
        {
            int e = EnteredIndex(state);
            return e < 0 ? -1 : mTick[e];
        }

        // First tick the actor's half of the state ended: after the state was entered, AnimationDone for the actor (or the
        // synchronized one), or a became-idle pair for it in that state. -1 if not (yet).
        public long DoneAt(uint actor, uint state)
        {
            int e = EnteredIndex(state);
            if (e < 0) return -1;
            for (int i = e + 1; i < mCount; i++)
            {
                bool mine = mId[i] == actor || mId[i] == kSynchronized;
                if (mSub[i] == kAnimDone && mine) return mTick[i];
                if (mSub[i] == kBecameIdle && mine && i + 1 < mCount && mId[i + 1] == state) return mTick[i];
            }
            return -1;
        }
    }
}
