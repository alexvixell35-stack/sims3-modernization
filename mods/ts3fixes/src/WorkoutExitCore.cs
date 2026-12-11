using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of workoutexit (WorkoutExit.cs). Self-check: tools/selftest/workoutexit.
    // One record per Sim: the state machine of its workout (weak reference, compared by identity) and the real time of the
    // last animation switch that was requested. A switch asked for the same state machine less than minMs of real time
    // after the last one is a backlog switch: the animation plays in real time, so the driver cannot have finished the last
    // one. minMs <= 0 lets everything through.
    public sealed class WorkoutExitCore
    {
        public const int kRun = 0, kSkip = 1, kWould = 2, kExempt = 3;
        public const int kMax = 256;
        sealed class Rec { public WeakReference Machine; public int Tick; }
        readonly Dictionary<ulong, Rec> mRecs = new Dictionary<ulong, Rec>();

        public int Count { get { return mRecs.Count; } }
        public void Clear() { mRecs.Clear(); }

        // EA's switch interval (sim-minutes; 1 sim-minute = 1 s at normal speed) as the real-time floor, with a tenth of
        // slack so that normal speed never skips. Out-of-range values give EA's 10.
        public static int MinMs(float switchSimMinutes)
        {
            if (!(switchSimMinutes > 0f) || switchSimMinutes > 1440f) switchSimMinutes = 10f;
            return (int)(switchSimMinutes * 900f);
        }

        // scope: HhSharedCore.Scope's verdict for the Sim (kGo acts, kExempt household without the hh switch, else would).
        public int Switch(ulong sim, object machine, int nowMs, int minMs, int scope)
        {
            if (sim == 0 || machine == null || minMs <= 0) return kRun;
            Rec r;
            bool same = mRecs.TryGetValue(sim, out r) && object.ReferenceEquals(r.Machine.Target, machine);
            if (same && unchecked((uint)(nowMs - r.Tick)) < (uint)minMs)
            {
                if (scope == HhSharedCore.kGo) return kSkip;  // the last request's time stays: the floor runs from the last switch made
                r.Tick = nowMs;  // EA's request is made
                return scope == HhSharedCore.kExempt ? kExempt : kWould;
            }
            if (r == null)
            {
                if (mRecs.Count >= kMax) mRecs.Clear();  // forgotten records let one switch through each: EA's behaviour
                r = new Rec();
                mRecs[sim] = r;
            }
            if (!same) r.Machine = new WeakReference(machine);
            r.Tick = nowMs;
            return kRun;
        }
    }
}
