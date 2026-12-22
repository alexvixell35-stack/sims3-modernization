using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // buffloadlisten (tuning kBuffLoadListen, ON by default: it restores EA's intended behavior; docs/2171).
    //
    // [verified, decompiled BuffImminentRomance / BuffImminentNemesis / InnerBeauty / BuffInstance / EventTracker]
    // Three Supernatural moodlets work through an event listener that is dead after any save and load:
    //  - Imminent Romance (love charm) and Imminent Nemesis (failed charm): OnAddition registers the instance's
    //    kSocialInteraction listener (mListener). Neither class has an OnLoadFixup; the base BuffInstance.OnLoadFixup only
    //    re-links the buff data and the mood effect. After a load the next social does nothing and the moodlet times out.
    //  - Inner Beauty (fairy gift): ApplyEffects registers the kDidMeanSocial listener only "if (mMeanSocialListener ==
    //    null)". The field is saved, so it is set after a load and nothing registers it: a mean social no longer resets
    //    the moodlet's timer and shows no notice.
    // The listener objects are saved with the buff instance; EventTracker starts empty at every world load.
    // Fix: a swap of the base BuffInstance.OnLoadFixup (the three classes do not override it; Inner Beauty's
    // BuffTransformationInstance.OnLoadFixup calls it first). After EA's body, an instance of one of the three types that
    // the load keeps and whose saved listener this session's tracker does not hold gets it registered again with EA's own
    // EventTracker.AddListener(EventListener), as EA's Punishment.OnStartup does (LoadRelisten.cs, the permazombiemoon
    // rule). The swap goes in only when the switch is on at load. All Sims, household included: this is EA's own moodlet
    // logic, not a teleport, a fake or a save change.
    // Counters: [29360] listeners registered again, [29361] would (dead listener seen with the switch off, left dead),
    // [29362] errors. Check: BuffLoadListenChecks.cs.
    public static partial class Fixes
    {
        const int kBllFixed = 29360, kBllWould = 29361, kBllErrors = 29362;

        // The saved listener of an instance of one of the three buffs; null for every other buff.
        static EventListener BllSaved(BuffInstance bi)
        {
            BuffImminentRomance.BuffInstanceImminentRomance romance = bi as BuffImminentRomance.BuffInstanceImminentRomance;
            if (romance != null) return romance.mListener;
            BuffImminentNemesis.BuffInstanceImminentNemesis nemesis = bi as BuffImminentNemesis.BuffInstanceImminentNemesis;
            if (nemesis != null) return nemesis.mListener;
            InnerBeauty.BuffInstanceInnerBeauty beauty = bi as InnerBeauty.BuffInstanceInnerBeauty;
            return beauty != null ? beauty.mMeanSocialListener : null;
        }

        static void ApplyBuffLoadListen()
        {
            if (!ShortcutOn("buffloadlisten")) return;
            Patch(typeof(BuffInstance), "OnLoadFixup", new Type[] { typeof(Sim) }, typeof(BllHook), "LoadHook", "LoadOrig");
        }

        // After EA's fixup kept the instance. The detection is read-only and runs the same way on and off.
        static void BllAfterLoad(BuffInstance bi)
        {
            EventListener saved = BllSaved(bi);
            if (saved == null) return;
            int[] c = PatchCounters();
            try
            {
                int r = LrReadd(saved, ShortcutOn("buffloadlisten"));
                if (r == kLrReadded) c[kBllFixed]++;
                else if (r == kLrWould) c[kBllWould]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBllErrors]++; }
        }

        public class BllHook
        {
            public bool LoadHook(Sim actor)
            {
                bool kept = LoadOrig(actor);
                if (kept) BllAfterLoad((BuffInstance)(object)this);
                return kept;
            }
            public bool LoadOrig(Sim actor) { return false; } // the original
        }
    }
}
