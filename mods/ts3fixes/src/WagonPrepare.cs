using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wagonprepare (tuning kWagonPrepare, ON by default: restores EA's intended behavior; docs/2502). EA bug fix for the Welcome Wagon neighbours (NPCs:
    // Prepare only picks Sims of non-active, non-player households).
    //
    // [verified, decompiled WelcomeWagonSituation] Prepare.Init sets AllowedToRunMetaAutonomy = false on each wagoner and
    // forces WelcomeWagonVisitLot with OnSimRoutedToLot (-> Wait) and OnRouteFailure callbacks. OnRouteFailure is empty and
    // Prepare has no alarm; the flag comes back only in the root's CleanUp. The queue calls the failure callback when the
    // visit fails its test, is cancelled (a job, an emergency) or its Run ends off the lot. When every wagoner's visit
    // fails, the situation stays in Prepare for good (also in the save) and the 2 or 3 neighbours never run meta-autonomy
    // again (they never go to community lots) until the next move-in replaces the situation.
    // Fix: a poll (one NeverPersisted alarm every 5 sim-minutes, armed at world load only when the switch is on) looks at
    // each WelcomeWagonSituation in Prepare. When no wagoner still has a WelcomeWagonVisitLot queued or running and none is
    // on the lot, every visit failed: EA's root Exit() runs, whose CleanUp gives every wagoner AllowedToRunMetaAutonomy back.
    // When Prepare has lasted EA's own kMaximumWaitTime (the Welcome Wagon's give-up time, read at use) the visits still
    // pending are cancelled with EA's RemoveAllInteractionsFromThisSituation and the root exits the same way. Saves already
    // stuck are covered from the first poll after load. EA's OnRouteFailure is empty, so it cannot be swapped (docs/293:
    // the game inlines it); the poll needs no hook. No EA tuning value changes; no player order is touched.
    //
    // Counters: [13200] exited, every visit failed, [13201] exited, Prepare timed out, [13202] Prepare situations found at
    // the first poll after a world load, [13203] polls, [13204] errors; would (runtime switch off, once per situation):
    // [14030] every visit failed, [14031] Prepare timed out. Check: WagonPrepareChecks.cs.
    public static partial class Fixes
    {
        const int kWwpAllFailed = 13200, kWwpTimeout = 13201, kWwpFromSave = 13202, kWwpPolls = 13203, kWwpErrors = 13204, kWwpWouldFailed = 14030, kWwpWouldTimeout = 14031;
        const float kWwpPollMin = 5f;  // our poll interval, not an EA value
        static readonly Type sWwpPrepare = typeof(WelcomeWagonSituation).GetNestedType("Prepare", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sWwpMaxWait = typeof(WelcomeWagonSituation).GetField("kMaximumWaitTime", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Dictionary<WelcomeWagonSituation, float> sWwpSince = new Dictionary<WelcomeWagonSituation, float>();
        static readonly List<WelcomeWagonSituation> sWwpWould = new List<WelcomeWagonSituation>();  // counted once each as "would" (switch off)
        static AlarmHandle sWwpAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sWwpAlarmOwner;
        static bool sWwpFirstPass;

        internal static void WagonPrepareWorldLoad()
        {
            if (!ShortcutOn("wagonprepare") || sWwpPrepare == null) return;
            AlarmManager g = AlarmManager.Global;
            if (g == null || (sWwpAlarm != AlarmHandle.kInvalidHandle && ReferenceEquals(sWwpAlarmOwner, g))) return;
            sWwpSince.Clear();  // a new world's alarm manager: the old world's situations are gone
            sWwpAlarmOwner = g;
            sWwpFirstPass = true;
            sWwpAlarm = g.AddAlarmRepeating(kWwpPollMin, TimeUnit.Minutes, delegate { WwpPass(); }, kWwpPollMin, TimeUnit.Minutes, "Ts3Fixes.WagonPrepare", AlarmType.NeverPersisted, null);
        }

        // EA's Welcome Wagon give-up time in hours (kMaximumWaitTime, private tunable); 3 h (the shipped value) when unreadable.
        static float WwpMaxWait()
        {
            try { if (sWwpMaxWait != null) return (float)sWwpMaxWait.GetValue(null); } catch (Exception) { }
            return 3f;
        }

        // Pure (also used by the check): 0 = leave Prepare to EA, 1 = every visit failed, 2 = Prepare timed out.
        internal static int WwpExit(bool inPrepare, int pending, float hoursInPrepare, float maxWait, bool on)
        {
            if (!on || !inPrepare) return 0;
            if (pending == 0) return 1;
            return hoursInPrepare >= maxWait ? 2 : 0;
        }

        // Wagoners whose visit can still end Prepare: a WelcomeWagonVisitLot queued or running, or already on the lot.
        internal static int WwpPending(WelcomeWagonSituation w)
        {
            int n = 0;
            foreach (Sim s in w.Wagon)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                if (s.LotCurrent == w.Lot || (s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(typeof(WelcomeWagonSituation.WelcomeWagonVisitLot)))) n++;
            }
            return n;
        }

        static void WwpPass()
        {
            int[] c = PatchCounters();
            try
            {
                // The detection is read-only (situation state, the wagoners' lot and queue; every 5 sim-minutes), so it runs the
                // same with the runtime switch off and counts "would" once per situation; only the exit needs the switch.
                bool on = ShortcutOn("wagonprepare");
                c[kWwpPolls]++;
                bool first = sWwpFirstPass;
                sWwpFirstPass = false;
                float now = SimClock.ElapsedTime(TimeUnit.Hours), max = WwpMaxWait();
                List<WelcomeWagonSituation> seen = new List<WelcomeWagonSituation>();
                foreach (Situation x in Situation.sAllSituations.ToArray())
                {
                    WelcomeWagonSituation w = x as WelcomeWagonSituation;
                    if (w == null || w.SituationExited || w.Child == null || w.Child.GetType() != sWwpPrepare) continue;
                    try
                    {
                        seen.Add(w);
                        float since;
                        if (!sWwpSince.TryGetValue(w, out since))
                        {
                            sWwpSince[w] = since = now;
                            if (first) c[kWwpFromSave]++;
                        }
                        int k = WwpExit(true, WwpPending(w), now - since, max, true);
                        if (k == 0) continue;
                        if (!on) { if (!sWwpWould.Contains(w)) { sWwpWould.Add(w); c[k == 1 ? kWwpWouldFailed : kWwpWouldTimeout]++; } continue; }
                        c[k == 1 ? kWwpAllFailed : kWwpTimeout]++;
                        if (k == 2)
                        {
                            try { w.Child.RemoveAllInteractionsFromThisSituation(); }  // EA's own cancel of the forced visits
                            catch (ResetException) { throw; }
                            catch (Exception) { c[kWwpErrors]++; }  // a deleted wagoner: still exit
                        }
                        w.Wagon.RemoveAll(delegate(Sim s) { return s == null || s.HasBeenDestroyed || s.Autonomy == null; });  // CleanUp touches each one's Autonomy
                        w.Exit();  // EA's root exit: CleanUp sets AllowedToRunMetaAutonomy back on every wagoner
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kWwpErrors]++; }
                }
                if (sWwpSince.Count > seen.Count)
                {
                    List<WelcomeWagonSituation> gone = new List<WelcomeWagonSituation>();
                    foreach (WelcomeWagonSituation w in sWwpSince.Keys) if (!seen.Contains(w)) gone.Add(w);
                    foreach (WelcomeWagonSituation w in gone) sWwpSince.Remove(w);
                }
                sWwpWould.RemoveAll(delegate(WelcomeWagonSituation w) { return !seen.Contains(w); });
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWwpErrors]++; }
        }
    }
}
