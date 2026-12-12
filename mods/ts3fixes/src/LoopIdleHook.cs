using System;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // One swap of Sim.LoopIdle for every switch that hooks it (loopidlebridge, nextplan, queuewake, readwalk, laneidlenudge, doorstopstep, badspotstep).
    // [verified, s980 2026-12-02] Four stacked swaps (one hook class per switch, each stub receiving the one before) put
    // five frames between LoopIdle's caller and EA's body. LoopIdle runs deep (Bicycle.GetOut inside a rabbit-hole route,
    // then posture idle, balloon pick and a topic sort), and that path hit the interpreter's 64-frame limit (issue #92,
    // docs/130 §11): StackOverflowException, the Sim reset. One hook with each switch's step inline leaves two frames.
    // The steps run in the stacked chain's order, with the same conditions, so each switch acts as before, on or off:
    //   readwalk (ReadWalk.cs) before, nextplan (NextPlan.cs) before and may skip the idle, loopidlebridge
    //   (LoopIdleBridge.cs) around the idle, queuewake (QueueWake.cs) after. An exception the idle rethrows skips the
    //   queuewake step, as the chain did.
    public static partial class Fixes
    {
        static bool sLoopIdleSwapped;  // ApplyEaFixes; the switches' Apply calls report "Sim.LoopIdle" missing when false

        public class LoopIdleHook
        {
            public void IdleHook()
            {
                Sim me = (Sim)(object)this;
                LinIdleBefore(me);  // laneidlenudge (LaneIdle.cs, docs/686 §7f): a marked Sim on a door lane end steps off it first
                DssBefore(me, false);  // doorstopstep (DoorStopStep.cs, docs/704 §9): a Sim whose walk stopped in a door's portal steps out of it
                BssIdleBefore(me);  // badspotstep (BadSpotStep.cs, docs/2003): a Sim idling with no interaction on a bad spot steps off it
                RwIdleBefore(me);
                if (!NpIdleBefore(me))
                {
                    if (me.BridgeOrigin != null) BgLoopIdle(me, ShortcutOn("bridgeguard"));  // BridgeGuard.cs, before the bridge is read
                    BridgeOrigin bo = me.BridgeOrigin;  // read after the steps above, as the bridge hook did
                    if (bo == null) IdleOrig();
                    else
                    {
                        try { IdleOrig(); }
                        catch (SacsErrorException e) { if (!LiDropped(me, bo, e)) throw; }
                    }
                }
                QwIdleAfter(me);
            }

            public void IdleOrig() { }  // receives Sim.LoopIdle's original body
        }
    }
}
