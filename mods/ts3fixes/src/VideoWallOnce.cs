using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // videowallonce (docs/12640), ON by default (EA bug). No tuning change, nothing new in a save.
    // "Turn On > This Room / This House" also reaches video walls that are already on. FuturisticWall.StartBroadcaster then makes a second broadcaster and
    // forgets the first one, which stays on the lot (and in the save) and goes on giving "Soothing Scenery" after the wall is turned off.
    // Here: the old one ends first. Forgotten ones from a save end at load, and when the wall is turned on or off.
    public static partial class Fixes
    {
        const int kVwoWould = 121160;  // second broadcasters started (off) / old one ended first (on) / errors / forgotten ones ended
        static readonly FieldInfo sVwoField = typeof(FuturisticWall).GetField("mSceneryReactionBroadcast", kInstAll);
        static readonly FieldInfo sVwoSaved = typeof(Lot).GetField("mSavedData", kInstAll);
        static readonly FieldInfo sVwoList = sVwoSaved == null ? null : sVwoSaved.FieldType.GetField("mReactions", kInstAll);

        static void ApplyVideoWallOnce()
        {
            if (sVwoField == null || sVwoList == null) { AppliedLog().Add("videowallonce: not found: FuturisticWall.mSceneryReactionBroadcast or Lot.mSavedData.mReactions"); return; }
            Patch(typeof(FuturisticWall), "StartBroadcaster", Type.EmptyTypes, typeof(VwoHook), "StartHook", "StartOrig");
            Patch(typeof(FuturisticWall), "StopBroadcaster", Type.EmptyTypes, typeof(VwoHook), "StopHook", "StopOrig");
            World.OnWorldLoadFinishedEventHandler -= VwoLoaded;
            World.OnWorldLoadFinishedEventHandler += VwoLoaded;
        }

        // The scenery broadcasters of this wall on its lot, without `keep`. Other kinds of broadcasters on the same object are not touched.
        static List<ReactionBroadcaster> VwoOf(FuturisticWall w, ReactionBroadcaster keep)
        {
            List<ReactionBroadcaster> found = new List<ReactionBroadcaster>();
            Lot lot = w.LotCurrent;
            object saved = lot == null ? null : sVwoSaved.GetValue(lot);
            List<ReactionBroadcaster> all = saved == null ? null : sVwoList.GetValue(saved) as List<ReactionBroadcaster>;
            if (all == null) return found;
            foreach (ReactionBroadcaster rb in all)
                if (rb != null && !ReferenceEquals(rb, keep) && ReferenceEquals(rb.BroadcastingObject, w) && rb.OnEnterCallback != null
                    && rb.OnEnterCallback.Method.Name == "SceneryReactionEnterCallback") found.Add(rb);
            return found;
        }

        static void VwoForgotten(FuturisticWall w, ReactionBroadcaster keep)
        {
            foreach (ReactionBroadcaster rb in VwoOf(w, keep))
            {
                if (keep != null) rb.OnExitCallback = VwoNothing;  // the wall is on: its moodlet stays
                rb.Dispose();
                PatchCounters()[kVwoWould + 3]++;
            }
        }
        static void VwoNothing(Sims3.Gameplay.Actors.Sim s, ReactionBroadcaster rb) { }

        static void VwoStart(FuturisticWall w)
        {
            try
            {
                if (sVwoField.GetValue(w) == null) return;
                if (!ShortcutOn("videowallonce")) { PatchCounters()[kVwoWould]++; return; }
                w.StopBroadcaster();  // the hook below also ends forgotten ones
                PatchCounters()[kVwoWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVwoWould + 2]++; }
        }

        static void VwoStopped(FuturisticWall w)
        {
            if (!ShortcutOn("videowallonce")) return;
            try { VwoForgotten(w, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVwoWould + 2]++; }
        }

        static void VwoLoaded(object sender, EventArgs e)
        {
            try
            {
                if (!ShortcutOn("videowallonce")) return;
                foreach (FuturisticWall w in Sims3.Gameplay.Queries.GetObjects<FuturisticWall>())
                {
                    ReactionBroadcaster own = sVwoField.GetValue(w) as ReactionBroadcaster;
                    if (w.IsWallOn() == (own != null)) VwoForgotten(w, own);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVwoWould + 2]++; }
        }

        public abstract class VwoHook : FuturisticWall
        {
            public void StartHook() { VwoStart(this); StartOrig(); }
            public void StartOrig() { } // receives FuturisticWall.StartBroadcaster
            public void StopHook() { StopOrig(); VwoStopped(this); }
            public void StopOrig() { } // receives FuturisticWall.StopBroadcaster
        }
    }
}
