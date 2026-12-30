using System;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // One swap of Sim.LoopIdle for every switch that hooks it (loopidlebridge, nextplan, queuewake, readwalk, petidlerearm).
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
                RwIdleBefore(me);
                if (!NpIdleBefore(me))
                {
                    if (me.BridgeOrigin != null) BgLoopIdle(me, ShortcutOn("bridgeguard"));  // BridgeGuard.cs, before the bridge is read
                    PiIdleBefore(me);  // petidlerearm (PetIdle.cs): a pet's standing machine fixed before the idle asks for its clip
                    BridgeOrigin bo = me.BridgeOrigin;  // read after the steps above, as the bridge hook did
                    if (bo == null) IdleOrig();
                    else
                    {
                        try { IdleOrig(); }
                        catch (SacsErrorException e) { if (!LiDropped(me, bo, e)) throw; }
                    }
                }
                QwIdleAfter(me);
                FpIdle(me);  // farsimt3 park point (FarSimPark.cs, FS-7, docs/355 §3.1): after EA's idle call, before its autonomy test; merge 401741db5 put it into the frozen IdleHook_v034 instead (docs/1027)
            }

            // LoopIdleHook.IdleHook as released in v0.3.5 (no FpIdle: the far stack and FarSimPark.cs reached master only with the clouding merge 401741db5, after v0.3.5), kept unused: a Sim saved asleep in it
            // lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies).
            public void IdleHook_v035()
            {
                Sim me = (Sim)(object)this;
                RwIdleBefore(me);
                if (!NpIdleBefore(me))
                {
                    if (me.BridgeOrigin != null) BgLoopIdle(me, ShortcutOn("bridgeguard"));  // BridgeGuard.cs, before the bridge is read
                    PiIdleBefore(me);  // petidlerearm (PetIdle.cs): a pet's standing machine fixed before the idle asks for its clip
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

            // LoopIdleHook.IdleHook as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public void IdleHook_v034()
            {
                Sim me = (Sim)(object)this;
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
