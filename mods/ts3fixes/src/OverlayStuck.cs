using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // overlaystuck and talkheadstuck (docs/12672), both ON by default (EA bugs). No tuning change, nothing new in a save.
    // A reaction of a Sim that is played over its present animation (an "overlay") marks body parts as in use and gives them back when it ends.
    // overlaystuck: when the reaction has no version for the Sim's posture or age (Terrified, ReactRain and others exist for standing Sims only, Amazed not for
    //   children), EA returns from the middle of PlayOverlayCallback: the parts stay in use and the overlay stays in the list. Here EA's own end follows, as for a
    //   stopped overlay. The same end follows when a reset or an error breaks the callback off. A reset gives the parts back but leaves the overlay in the list,
    //   where a walk with a gesture waits for it: such a leftover is taken off the list when the next reaction with the whole body starts.
    // talkheadstuck: talking in a group while the arms are busy marks the head, plays on the face and gives back the face; the head stays in use. Here the face
    //   is marked instead, which is what EA gives back.
    // Everything here is bookkeeping of the script; no animation is stopped or started by it.
    public static partial class Fixes
    {
        const int kOvs = 121750;  // reactions that were never ended (off; a leftover counts again at each later full reaction) / ended or taken off the list (on) / errors
        const int kOvsArms = 0x60, kOvsHead = 0x80, kOvsFace = 0x100;  // OverlayComponent.OverlayLevels
        static readonly FieldInfo sOvsLevel = typeof(OverlayInstance).GetField("mLevel", kInstAll), sOvsActive = typeof(OverlayComponent).GetField("mActiveOverlayInstances", kInstAll),
            sOvsStop = typeof(OverlayInstance).GetField("mOverlayStopRequested", kInstAll);

        static void ApplyOverlayStuck()
        {
            if (sOvsLevel == null || sOvsActive == null || sOvsStop == null || sRovPartsAw == null) { AppliedLog().Add("overlaystuck: not found: a field of OverlayInstance or the lists of OverlayComponent"); return; }
            Patch(typeof(OverlayInstance), "PlayOverlayCallback", Type.EmptyTypes, typeof(OvsHook), "CallbackHook", "CallbackOrig");
        }

        static AwarenessLevel OvsLevel(OverlayInstance oi) { return (AwarenessLevel)sOvsLevel.GetValue(oi); }

        static bool OvsUsesArms(OverlayInstance oi) { AwarenessLevel l = OvsLevel(oi); return l == AwarenessLevel.OverlayUpperbody || l == AwarenessLevel.OverlayBothArms; }

        // No version of this reaction for the Sim's posture or age. Used by reactoverlay too, which must not play such a reaction.
        static bool OvsNoVersion(ReactionTypes type, Sim s) { return OverlayComponent.GetOverlayData(type, s) == null; }

        // EA's callback sets the level to "none" on every way out but the one without a version.
        static bool OvsLeft(OverlayInstance oi, bool on)
        {
            int[] c = PatchCounters();
            try
            {
                if (OvsLevel(oi) == AwarenessLevel.OverlayNone) return false;
                c[on ? kOvs + 1 : kOvs]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kOvs + 2]++; return false; }
        }

        // Called while no overlay but "but" has a part of the body: whatever else claims the arms, or was told to stop, was cut off by a reset. Only the list is
        // changed: should such an overlay still end by itself, EA's callback finds nothing to remove. Returns how many there are.
        static int OvsLeftovers(OverlayComponent oc, OverlayInstance but, bool remove)
        {
            List<OverlayInstance> all = sOvsActive.GetValue(oc) as List<OverlayInstance>;
            int n = 0;
            for (int i = all == null ? -1 : all.Count - 1; i >= 0; i--)
            {
                OverlayInstance oi = all[i];
                if (oi == null || oi == but || OvsLevel(oi) == AwarenessLevel.OverlayNone || !(OvsUsesArms(oi) || (bool)sOvsStop.GetValue(oi))) continue;
                n++;
                if (remove) all.RemoveAt(i);
            }
            return n;
        }

        // EA gives the whole body only when no part is in use. A reaction told to stop before it began may have lost the body to a reset.
        static void OvsSweep(OverlayInstance oi, bool on)
        {
            int[] c = PatchCounters();
            try
            {
                if (OvsLevel(oi) != AwarenessLevel.OverlayUpperbody || oi.Actor == null || (bool)sOvsStop.GetValue(oi)) return;
                OverlayComponent oc = oi.Actor.OverlayComponent;
                int whole = kOvsArms | kOvsHead | kOvsFace;
                if (oc == null || (Convert.ToInt32(sRovPartsAw.GetValue(oc)) & whole) != whole) return;
                c[on ? kOvs + 1 : kOvs] += OvsLeftovers(oc, oi, on);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kOvs + 2]++; }
        }

        // A reset or an error went through EA's callback, which has no "finally": the same end by EA's own complete callback (frees, removes, tells the walk).
        static void OvsCut(OverlayInstance oi, bool on)
        {
            if (!OvsLeft(oi, on)) return;
            try
            {
                Sim s = oi.Actor;
                if (s != null && !s.HasBeenDestroyed && s.OverlayComponent != null) s.OverlayComponent.OnOverlayCompleteCallback(oi);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOvs + 2]++; }
        }

        public class OvsHook
        {
            public void CallbackHook()
            {
                OverlayInstance me = (OverlayInstance)(object)this;
                ThsBefore(me, ShortcutOn("talkheadstuck"));
                OvsSweep(me, ShortcutOn("overlaystuck"));
                bool back = false;
                try { CallbackOrig(); back = true; }
                finally { if (!back) OvsCut(me, ShortcutOn("overlaystuck")); }
                if (!OvsLeft(me, ShortcutOn("overlaystuck"))) return;
                me.StopOverlay();  // "stop requested": the second call plays nothing, frees the parts and tells the listeners
                CallbackOrig();
            }
            public void CallbackOrig() { } // receives OverlayInstance.PlayOverlayCallback
        }
    }
}
