using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // computerteardown / bubblebarstop / digsitecleanup (tunings kComputerTeardown, kBubbleBarStop, kDigSiteCleanup, all ON by
    // default, EA bug fixes; docs/5501). One bug shape in three Cleanups: the shared-object teardown is gated on "nobody uses
    // the object" (UseCount == 0 / ActorsUsingMe.Count == 0 / !InUse) and tested BEFORE base.Cleanup(), which is where
    // InteractionInstance.Cleanup calls StandardExit for an instance still in the StandardEntry state. So whenever the
    // interaction ends without its own StandardExit (an early `return false` after StandardEntry, a reset, an exception), the
    // actor is still on the use list at the test and the teardown is skipped for good.
    //
    // [verified, decompiled] Computer.ComputerInteraction.Cleanup: LoopSound.Dispose, StopVideo, TurnOffLightEffect and the
    //   laptop back to the inventory are skipped. Hit by CreateDatingProfile / BrowseDatingProfiles / CheckDatingMessages
    //   (`if (!UIUtils.IsOkayToStartModalDialog()) return false;` right after StartComputing(turnOn: true), no StandardExit:
    //   saving, build/buy, CAS, a video or screen grab, travel, a pending game state) and by any reset between StartComputing
    //   and StopComputing: the computer hums (looping ObjectSound) with its light on, and a laptop stays on the desk.
    // [verified] BubbleBar+BlowBubbles.Cleanup: StopBroadcaster skipped on a reset mid-use, the bubble broadcaster keeps
    //   giving its buffs with nobody at the bar.
    // [verified] DigSite+ExcavateBase.Cleanup: an emptied dig site (NumTreasuresRemaining <= 0) is not destroyed when the
    //   digger is reset.
    // Fix: the same "no other actor" test with the actor's own use removed from the count: the teardown runs when this
    // instance is still in StandardEntry and the actor is the only user (EA's own base.Cleanup test for its StandardExit,
    // InteractionState.StandardEntry && Target.IsActorUsingMe(actor)). A queued instance that never ran, or one whose Sim
    // shares the object with others, keeps EA's behavior. The teardown is EA's own calls, in EA's order. Computer: the
    // instance's own LoopSound is always disposed (it is created per instance by StartComputing). DigSite: EA's test is run
    // again after base.Cleanup has done the StandardExit. No tuning value changes; no player order is touched (the teardown
    // runs after the interaction has ended). Applies to all Sims (cleanup, not a teleport, a fake or a save-format change).
    //
    // Counters: computerteardown [46610] would, [46611] teardown run, [46612] loop sound disposed only (others still use it),
    // [46613] errors; bubblebarstop [46614] would, [46615] broadcaster stopped, [46616] errors; digsitecleanup [46617] would,
    // [46618] empty dig site destroyed, [46619] errors. Check: ComputerTeardownChecks.cs.
    public static partial class Fixes
    {
        const int kCtdWould = 46610, kCtdFixed = 46611, kCtdSound = 46612, kCtdErrors = 46613;
        const int kBbsWould = 46614, kBbsFixed = 46615, kBbsErrors = 46616;
        const int kDscWould = 46617, kDscFixed = 46618, kDscErrors = 46619;
        static readonly FieldInfo sCtdState = typeof(InteractionInstance).GetField("mInteractionState", kInstAll);
        static readonly MethodInfo sCtdLightOff = typeof(Computer).GetMethod("TurnOffLightEffect", kInstAll, null, new Type[] { typeof(VisualEffect.TransitionType) }, null);
        static readonly MethodInfo sBbsStop = typeof(BubbleBar).GetMethod("StopBroadcaster", kInstAll, null, Type.EmptyTypes, null);  // swapinvoke-ok: BubbleBar, the hooked one is FuturisticWall (VideoWallOnce.cs)
        static Type sBbsBlow, sDscExcavate;

        static void ApplyComputerTeardown()
        {
            bool ct = ShortcutOn("computerteardown"), bb = ShortcutOn("bubblebarstop"), ds = ShortcutOn("digsitecleanup");
            if (!ct && !bb && !ds) return;
            BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
            sBbsBlow = typeof(BubbleBar).GetNestedType("BlowBubbles", nb);
            sDscExcavate = typeof(DigSite).GetNestedType("ExcavateBase", nb);
            string miss = SpNames("InteractionInstance.mInteractionState", sCtdState, "Computer.TurnOffLightEffect", sCtdLightOff,
                "BubbleBar.StopBroadcaster", sBbsStop, "BubbleBar+BlowBubbles", sBbsBlow, "DigSite+ExcavateBase", sDscExcavate);
            if (sCtdState == null) { AppliedLog().Add("computerteardown: not found: " + miss); return; }
            if (miss.Length > 0) AppliedLog().Add("computerteardown: not found (that part left to EA): " + miss);
            if (ct && sCtdLightOff != null) Patch(typeof(Computer.ComputerInteraction), "Cleanup", Type.EmptyTypes, typeof(CtdHook), "CleanupHook", "CleanupOrig");
            if (bb && sBbsBlow != null && sBbsStop != null) Patch(sBbsBlow, "Cleanup", Type.EmptyTypes, typeof(BbsHook), "CleanupHook", "CleanupOrig");
            if (ds && sDscExcavate != null) Patch(sDscExcavate, "Cleanup", Type.EmptyTypes, typeof(DscHook), "CleanupHook", "CleanupOrig");
        }

        // Pure (also used by the check): is this instance the object's last user, so its exit should run the shared teardown
        // EA's "nobody uses it" test skipped? inEntry = still in StandardEntry; usesIt = the actor is on the use list.
        internal static bool CtdLastUser(bool inEntry, bool usesIt, int useCount)
        {
            return inEntry && usesIt && useCount == 1;
        }

        static bool CtdInEntry(InteractionInstance ii)
        {
            object st = sCtdState.GetValue(ii);  // private enum InteractionState { None, StandardEntry, ... }
            return st != null && Convert.ToInt32(st) == 1 && st.ToString() == "StandardEntry";
        }

        public class CtdHook
        {
            public void CleanupHook()
            {
                int[] c = PatchCounters();
                try
                {
                    Computer.ComputerInteraction ci = (Computer.ComputerInteraction)(object)this;
                    Computer pc = ci.Target;
                    Sim a = ci.Actor;
                    if (pc != null && a != null && pc.UseCount != 0)
                    {
                        bool last = CtdLastUser(CtdInEntry(ci), pc.IsActorUsingMe(a), pc.UseCount);
                        if (!ShortcutOn("computerteardown")) { if (last) c[kCtdWould]++; }
                        else if (last)
                        {
                            // EA's own teardown from this Cleanup, in its order; EA's then skips it (UseCount is still 1)
                            ActiveTopic.AddToSim(a, "Recently Used Computer");
                            if (ci.LoopSound != null) { ci.LoopSound.Dispose(); ci.LoopSound = null; }
                            pc.StopVideo();
                            sCtdLightOff.Invoke(pc, new object[] { VisualEffect.TransitionType.SoftTransition });
                            if (ci.ComputerInteractionOrigin == Computer.InteractionOrigin.Inventory && ci.DoLaptopCleanup && a.Inventory != null && !a.Inventory.Contains(pc))
                            {
                                a.Inventory.TryToAdd(pc);
                                pc.UnParent();
                                pc.RemoveFromWorld();
                                pc.ResetBindPose();
                            }
                            c[kCtdFixed]++;
                        }
                        else if (ci.LoopSound != null) { ci.LoopSound.Dispose(); ci.LoopSound = null; c[kCtdSound]++; }  // this instance's own sound
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCtdErrors]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        public class BbsHook
        {
            public void CleanupHook()
            {
                int[] c = PatchCounters();
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    BubbleBar bar = ii.Target as BubbleBar;
                    Sim a = ii.InstanceActor;
                    if (bar != null && a != null && bar.ActorsUsingMe.Count == 1 && CtdLastUser(CtdInEntry(ii), bar.IsActorUsingMe(a), bar.ActorsUsingMe.Count))
                    {
                        if (ShortcutOn("bubblebarstop")) { sBbsStop.Invoke(bar, null); c[kBbsFixed]++; }
                        else c[kBbsWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBbsErrors]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        public class DscHook
        {
            public void CleanupHook()
            {
                int[] c = PatchCounters();
                DigSite site = null;
                bool last = false;
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    site = ii.Target as DigSite;
                    Sim a = ii.InstanceActor;
                    last = site != null && a != null && site.NumTreasuresRemaining <= 0 && site.InUse
                        && CtdLastUser(CtdInEntry(ii), site.IsActorUsingMe(a), site.UseCount);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDscErrors]++; }
                CleanupOrig();
                if (!last) return;
                try
                {
                    // EA's own test, again after base.Cleanup's StandardExit
                    if (site.HasBeenDestroyed || site.NumTreasuresRemaining > 0 || site.InUse) return;
                    if (ShortcutOn("digsitecleanup")) { site.Destroy(); c[kDscFixed]++; }
                    else c[kDscWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDscErrors]++; }
            }
            public void CleanupOrig() { }
        }
    }
}
