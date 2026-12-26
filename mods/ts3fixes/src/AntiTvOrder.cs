using System;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // antitvorder (tuning kAntiTvOrder, ON by default, same answer with less work; docs/3112).
    //
    // [verified, decompiled TraitListener.AddListenersForAntiTV / OnObjectDeletedForAntiTV] A Sim with the Technophobe
    // trait (TraitNames.AntiTV) registers a global listener on kEventObjectDisposed (no Sim key, no target), so the
    // callback runs for every object GameObject.Dispose destroys anywhere in the world. Its test is
    //   e.TargetObject.LotCurrent == mSim.LotCurrent && e.TargetObject is ITelevision && mSim.IsAtHome
    // [verified, GameObject.LotCurrent] each LotCurrent walks the parent chain: Slots.GetParentId (native) and
    // GameObject.GetObject per step, cast to GameObject. So every disposal pays two parent walks, one of them on the
    // object that is being disposed, per Technophobe Sim, before the one test that is false for nearly every object.
    // Fix: a swap of the callback (installed only when the switch is on at load) that tests the type first. An object that
    // is not an ITelevision answers Keep at once: EA's `&&` chain is false for it whatever the two lots are, so the answer
    // is the same, and EA's body no longer runs on a half-disposed object that is not a TV (a throw there makes
    // EventTracker drop the listener until the trait is added again). A TV runs EA's body unchanged.
    // Siblings read (no change needed): OnTVBrokeForCouchPotato / OnTVBrokeForAntiTV / OnComputerBroke /
    // OnComputerImproved are only reached from RepairableComponent / UpgradableComponent sends that pass the live
    // script object as target, so their e.TargetObject is never null and the object is not being disposed.
    //
    // Counters: [32296] would (a non-TV disposal, runtime switch off: EA's body runs), [32297] non-TV disposals answered
    // without EA's two LotCurrent reads, [32298] errors. 32299-32303 spare. Check: AntiTvOrderChecks.cs.
    public static partial class Fixes
    {
        const int kAtvWould = 32296, kAtvSkipped = 32297, kAtvErrors = 32298;

        static void ApplyAntiTvOrder()
        {
            if (!ShortcutOn("antitvorder")) return;
            Patch(typeof(TraitListener), "OnObjectDeletedForAntiTV", new Type[] { typeof(Event) }, typeof(AtvHook), "DeletedHook", "DeletedOrig");
        }

        // Pure (also used by the check): EA's middle test, the only one that depends on the disposed object's type.
        internal static bool AtvIsTv(object target) { return target is ITelevision; }

        // True: the event's object is not a TV and the switch is on, so the answer is Keep without EA's body.
        static bool AtvSkip(Event e)
        {
            try
            {
                if (e == null || AtvIsTv(e.TargetObject)) return false; // a TV (or no event): EA's body
                int[] c = PatchCounters();
                if (!ShortcutOn("antitvorder")) { c[kAtvWould]++; return false; } // switch flipped off after load
                c[kAtvSkipped]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAtvErrors]++; return false; }
        }

        public class AtvHook
        {
            public ListenerAction DeletedHook(Event e)
            {
                if (AtvSkip(e)) return ListenerAction.Keep;
                return DeletedOrig(e);
            }
            public ListenerAction DeletedOrig(Event e) { return ListenerAction.Keep; } // receives TraitListener.OnObjectDeletedForAntiTV's body
        }
    }
}
