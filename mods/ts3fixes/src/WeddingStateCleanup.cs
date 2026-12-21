using System;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // weddingstatecleanup (tuning kWeddingStateCleanup, off by default; docs/2544). EA bug fix, every Sim; nothing is moved,
    // skipped or faked.
    //
    // [verified, decompiled WeddingCeremony] WeddingCeremony.RouteToWeddingArch.CleanUp and WeddingCeremony.GatherRound.CleanUp
    // override Situation.CleanUp without calling base.CleanUp(). Of EA's 'protected override void CleanUp()' bodies only these
    // two, BonehildaSituation.Working and PerformerSituation.ShowSituation skip both base.CleanUp() and Exit(), so it is an
    // oversight. What the base would have done and these two states never do:
    //   - ClearSituationSpecificInteractions(): ClearCallbacks() on every interaction the state forced. RouteToWeddingArch forces
    //     RouteToWeddingArchSlot on both partners with OnRouteFailed as the failure callback, so after the ceremony has moved on
    //     (ExchangeRings, or CallOut through weddingarchkeep) a late failure of a partner's arch walk or idle (Run returns false
    //     on UserCanceled after its loop) still runs the dead state's OnRouteFailed, whose Parent.Exit() ends the wedding in the
    //     middle: no rings, the couple stays engaged. GatherRound forces GatherRoundInteraction on the audience with the
    //     receiver as target, and its situation-specific interaction entries on the receiver stay behind.
    //   - LoadSaveManager.ObjectGroupsPostLoad -= PostLoad: each wedding leaves both states on the static event until the next
    //     load.
    // Fix: after EA's CleanUp of these two states, the two missing base steps, EA's own methods. The rest of the base (mParent
    // and mChild reset, desires, checks, alarms by owner) is not called: SetState still runs on the parent after CleanUp and
    // the states own none of the rest (their alarms are owned by the ring Sims or removed in EA's body).
    // Interaction with weddingarchkeep (WeddingArchKeep.cs): its switch to CallOut runs RouteToWeddingArch.CleanUp, so with this
    // fix on the replaced state's callbacks are cleared at that point and its sWaReplaced list is no longer reached; both
    // switches stay independent and either order is safe.
    //
    // Counters: [13440] state cleanups completed (fixed), [13441] errors, [14210] would: a state ended with forced interactions
    // still listed while the switch was off (EA's skipped clear left them, read-only check). Check: WeddingStateCleanupChecks.cs.
    public static partial class Fixes
    {
        const int kWscDone = 13440, kWscErrors = 13441, kWscWould = 14210;
        static readonly FieldInfo sWscList = typeof(Situation).GetField("mInteractions", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sWscClear = typeof(Situation).GetMethod("ClearSituationSpecificInteractions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyWeddingStateCleanup()
        {
            if (!ShortcutOn("weddingstatecleanup")) return;
            if (sWscClear == null) { AppliedLog().Add("weddingstatecleanup: Situation.ClearSituationSpecificInteractions not found, not patched"); return; }
            Patch(typeof(WeddingCeremony.RouteToWeddingArch), "CleanUp", typeof(WscRouteHook), "CleanUpHook", "CleanUpOrig");
            Patch(typeof(WeddingCeremony.GatherRound), "CleanUp", typeof(WscGatherHook), "CleanUpHook", "CleanUpOrig");
        }

        // After EA's CleanUp of one of the two states: switch on, the two base steps EA's override skipped (see the header);
        // switch off, EA's result is kept and [14210] counts a state that ended with forced interactions still listed
        // (read-only: the count of Situation.mInteractions, the list the base clear would have emptied).
        static void WscAfterCleanUp(Situation s)
        {
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("weddingstatecleanup"))
                {
                    if (WscForcedLeft(s) > 0) c[kWscWould]++;
                    return;
                }
                sWscClear.Invoke(s, null);
                LoadSaveManager.ObjectGroupsPostLoad -= s.PostLoad;
                c[kWscDone]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWscErrors]++; }
        }

        // Situation.mInteractions count of s (0 if the field is missing); read-only.
        static int WscForcedLeft(Situation s)
        {
            if (sWscList == null || s == null) return 0;
            System.Collections.ICollection l = sWscList.GetValue(s) as System.Collections.ICollection;
            return l == null ? 0 : l.Count;
        }

        public class WscRouteHook
        {
            public void CleanUpHook()
            {
                CleanUpOrig();
                WscAfterCleanUp((Situation)(object)this);
            }
            public void CleanUpOrig() { } // receives WeddingCeremony.RouteToWeddingArch.CleanUp's original body
        }

        public class WscGatherHook
        {
            public void CleanUpHook()
            {
                CleanUpOrig();
                WscAfterCleanUp((Situation)(object)this);
            }
            public void CleanUpOrig() { } // receives WeddingCeremony.GatherRound.CleanUp's original body
        }
    }
}
