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

        // After EA's request returned. partnerIdle: the partner's "became idle in the outcome state" event was seen, so the
        // event signal works for this state machine; without it we know nothing and do not wait. proposerIdle: the
        // proposer's half has ended already.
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

        // Probe verdict: with a working signal (partner idle in the outcome state seen) and the state machine disposed, the
        // proposer's half was cut when the proposer never became idle in the outcome state before that.
        public static int Cut(bool partnerIdle, bool proposerIdle, bool disposeSeen)
        {
            if (!partnerIdle || !disposeSeen) return kCutUnknown;
            return proposerIdle ? kCutNo : kCutYes;
        }
    }

    // SACS "became idle" events of one state machine, in arrival order. StateMachineClient.RequestState(yield) reads them
    // as a pair: event subtype 11 with the actor's hash as id, then the next event, whose id is the state the actor became
    // idle in. Feed gets every event the client delivers (its EventFired), so the same pairing applies here.
    public sealed class PbhIdleLog
    {
        public const uint kBecameIdle = 11u;           // Sims3.SimIFace.SacsEventSubTypes.BecameIdle
        public const uint kAnyActor = 1109422689u;      // the wildcard actor hash RequestState also accepts
        const int kMax = 32;
        readonly uint[] mActor = new uint[kMax], mState = new uint[kMax];
        readonly long[] mTick = new long[kMax];
        int mCount;
        bool mPending;
        uint mPendingActor;
        long mPendingTick;

        public int Count { get { return mCount; } }
        public uint ActorAt(int i) { return mActor[i]; }
        public uint StateAt(int i) { return mState[i]; }
        public long TickAt(int i) { return mTick[i]; }

        public void Feed(uint subtype, uint id, long tick)
        {
            if (mPending)
            {
                mPending = false;
                if (mCount < kMax) { mActor[mCount] = mPendingActor; mState[mCount] = id; mTick[mCount] = mPendingTick; mCount++; }
                return;
            }
            if (subtype == kBecameIdle) { mPending = true; mPendingActor = id; mPendingTick = tick; }
        }

        // First tick the actor (or the wildcard actor) became idle in that state, -1 if never.
        public long IdleAt(uint actor, uint state)
        {
            for (int i = 0; i < mCount; i++)
                if ((mActor[i] == actor || mActor[i] == kAnyActor) && mState[i] == state) return mTick[i];
            return -1;
        }
    }
}
