using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three small ones out of EA's own code (docs/12265). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   upgradecancel  [115583-115585] ON: an upgrade that ends before its failure was due never shocks the Sim (called from UfaHook, UpgradeFailAlarm.cs)
    //   rilecrowd      [115586-115588] ON: "Rile the Crowd" gets EA's own reaction, which nothing calls
    //   urinalprefer   [115589-115591] OFF: EA's scoring function for urinals is used; the shipped tuning leaves its name empty, perhaps on purpose
    public static partial class Fixes
    {
        const int kUpcnShock = 115583, kUpcnRile = 115586, kUpcnUrinal = 115589;
        const BindingFlags kUpcnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sUpcnTime = typeof(UpgradableComponent).GetField("mUpgradeTime", kUpcnAll), sUpcnStart = typeof(UpgradableComponent).GetField("mUpgradeStartTime", kUpcnAll),
            sUpcnRest = typeof(UpgradableComponent).GetField("mUpgradePercentageRemaining", kUpcnAll);
        static readonly ScoringFunctionDelegate sUpcnScore = Urinal.GetUrinalScore;

        static void ApplyUpgradeCancel()
        {
            if (sUpcnTime == null || sUpcnStart == null || sUpcnRest == null) AppliedLog().Add("upgradecancel: a field of UpgradableComponent was not found, does nothing");
            Patch(typeof(Podium), "ReactLoopingToPodiumInteractions", typeof(UpcnRileHook), "LoopingHook", "LoopingOrig");
        }

        // ---- pure rules (also used by the check) ----
        // Is this shock only the roll of the start, on an attempt that ended before the failure was due? A shock from a puddle is decided in
        // StartUpgrade, which sets the time to 1 minute times the share still to do: that one stays.
        internal static bool UpcnEarly(bool shocked, float time, float rest, float gone) { return shocked && time != 1f * rest && gone < time; }

        // May this Sim be given the reaction? Never when a played Sim has an order of the player.
        internal static bool UpcnMayReact(bool playerOrder) { return !playerOrder; }

        // Before EA's GetUpgradeResult: back to BadFailure, and EA's own body makes "Cancelled" of it and keeps the progress.
        static void UpcnResult(UpgradableComponent comp)
        {
            if (comp.UpgradeResult != UpgradeResult.Shocked || sUpcnTime == null || sUpcnStart == null || sUpcnRest == null) return;
            try
            {
                float gone = SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sUpcnStart.GetValue(comp));
                if (!UpcnEarly(true, (float)sUpcnTime.GetValue(comp), (float)sUpcnRest.GetValue(comp), gone)) return;
                if (!ShortcutOn("upgradecancel")) { PatchCounters()[kUpcnShock]++; return; }
                comp.UpgradeResult = UpgradeResult.BadFailure;
                PatchCounters()[kUpcnShock + 1]++;
            }
            catch (Exception) { PatchCounters()[kUpcnShock + 2]++; }
        }

        public class UpcnRileHook
        {
            public void LoopingHook(Sim s, ReactionBroadcaster broadcaster)
            {
                LoopingOrig(s, broadcaster);
                try
                {
                    object st = this;
                    Podium p = (Podium)st;
                    if (s == null || s.InteractionQueue == null || s.InteractionQueue.HasInteractionOfType(Podium.BeRiledUp.Singleton)) return;
                    bool riling = false;
                    foreach (Sim x in p.ActorsUsingMe)
                        if (x != null && x != s && x.InteractionQueue != null && x.InteractionQueue.HasInteractionOfType(Podium.RileTheCrowd.Singleton)) riling = true;
                    if (!riling || !UpcnMayReact(ShpHasPlayerOrders(s))) return;
                    if (!ShortcutOn("rilecrowd")) { PatchCounters()[kUpcnRile]++; return; }
                    p.ReactToPodiumBeRiledUp(s, broadcaster);  // EA's method: its own chance decides
                    if (s.InteractionQueue.HasInteractionOfType(Podium.BeRiledUp.Singleton)) PatchCounters()[kUpcnRile + 1]++;
                }
                catch (Exception) { PatchCounters()[kUpcnRile + 2]++; }
            }
            public void LoopingOrig(Sim s, ReactionBroadcaster broadcaster) { } // receives Podium.ReactLoopingToPodiumInteractions's original body
        }

        // Brings the urinal's tuning in line with the switch (world load and every switch change). Only an empty place is filled.
        public static void UpcnUrinalSync()
        {
            try
            {
                string u = typeof(Urinal).FullName;
                InteractionTuning t = AutonomyTuning.GetTuning(u + "+UseUrinal+Definition", u);
                if (t == null) return;
                bool on = ShortcutOn("urinalprefer");
                if (!on)
                {
                    if (t.ScoringFunction == sUpcnScore) t.ScoringFunction = null;
                    if (t.ScoringFunction == null) PatchCounters()[kUpcnUrinal]++;
                    return;
                }
                if (t.ScoringFunction == null) t.ScoringFunction = sUpcnScore;
                if (t.ScoringFunction == sUpcnScore) PatchCounters()[kUpcnUrinal + 1]++;
            }
            catch (Exception) { PatchCounters()[kUpcnUrinal + 2]++; }
        }
    }
}
