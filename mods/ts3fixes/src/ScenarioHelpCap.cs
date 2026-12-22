using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Scenarios;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // scenariohelpcap (tuning kScenarioHelpCap, ON by default: restores EA's intended behavior; docs/2501). EA bug fix for the move-in scenario workers
    // (service NPCs only: a ScenarioSituation's own Worker).
    //
    // [verified, decompiled Sims3.Gameplay.Scenarios] The move-in scenarios (PlayFlowModel -> Scenario.TriggerScenario) send a
    // worker who stays in Fixing until his job is done. Rodents, InsectSwarms and FireDamage also arm a "Max Time to Help"
    // alarm in InitFixing (their kTimeToHelp, shipped 2 to 2.5 h) that calls TimeToLeave -> HangAroundBeforeLeaving. Flooding and
    // BurialGround do not: Flooding leaves only when Lot.FindBrokenObject() is null (any broken object, also one the worker
    // cannot fix or reach), BurialGround only when no Urnstone on the lot has a ghost out (the family's own graves put
    // ghosts out every night). Their worker can stay on the new home for good.
    // Fix: a Flooding worker in Fixing for Repairman.MaxFixingTime hours (EA's limit for a repairman's ordinary call, shipped
    // 4 h) or a BurialGround worker for Rodents.kTimeToHelp hours (EA's sibling value, shipped 2.5 h), both read at use, goes
    // to EA's HangAroundBeforeLeaving with the scenario's own "AllClean" / "Leaving" strings, as the siblings' TimeToLeave
    // does. A poll (one NeverPersisted alarm, every Repairman.CheckTime minutes, armed at world load only when the switch
    // is on) does it, so situations already in a save are covered too (their time counts from the first poll after load).
    // Also (misc lead 3): ScenarioSituation.HangAroundBeforeLeaving arms its leave alarm only at the end of RouteToSim.Run.
    // When RouteToSim never runs (cancelled in the queue, or the queue was not saved), the worker waits for good. The poll
    // calls EA's own AddRouteAwayAlarm when that state has no live alarm and no RouteToSim queued or running.
    // No EA tuning value changes; no player order is touched.
    //
    // Counters: [13190] Flooding worker capped, [13191] BurialGround worker capped, [13192] leave alarm armed for a
    // HangAroundBeforeLeaving with none, [13193] polls, [13194] errors; would (runtime switch off, once per situation):
    // [14020] a worker past the cap kept in Fixing, [14021] a HangAroundBeforeLeaving with no leave alarm. Check: ScenarioHelpCapChecks.cs.
    public static partial class Fixes
    {
        const int kShcFlood = 13190, kShcBurial = 13191, kShcLeave = 13192, kShcPolls = 13193, kShcErrors = 13194, kShcWouldCap = 14020, kShcWouldLeave = 14021;
        static readonly FieldInfo sShcHangAlarm = typeof(ScenarioSituation.HangAroundBeforeLeaving).GetField("mAlarmHandle", kInstAll);
        static readonly Type sShcRouteToSim = typeof(ScenarioSituation).GetNestedType("RouteToSim", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Dictionary<ScenarioSituation, float> sShcSince = new Dictionary<ScenarioSituation, float>();
        static readonly List<ScenarioSituation> sShcWould = new List<ScenarioSituation>();  // counted once each as "would" (switch off)
        static AlarmHandle sShcAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sShcAlarmOwner;

        internal static void ScenarioHelpCapWorldLoad()
        {
            if (!ShortcutOn("scenariohelpcap")) return;
            AlarmManager g = AlarmManager.Global;
            if (g == null || (sShcAlarm != AlarmHandle.kInvalidHandle && ReferenceEquals(sShcAlarmOwner, g))) return;
            sShcSince.Clear();  // a new world's alarm manager: the old world's situations are gone
            sShcAlarmOwner = g;
            float m = Repairman.CheckTime > 1f ? Repairman.CheckTime : 1f;
            sShcAlarm = g.AddAlarmRepeating(m, TimeUnit.Minutes, delegate { ShcPass(); }, m, TimeUnit.Minutes, "Ts3Fixes.ScenarioHelpCap", AlarmType.NeverPersisted, null);
        }

        // Pure (also used by the check): send a capped scenario worker on? Only in Fixing, only Flooding or BurialGround,
        // only once EA's sibling time to help has passed.
        internal static bool ShcCap(bool cappedKind, bool inFixing, float hoursInFixing, float timeToHelp, bool on)
        {
            return on && cappedKind && inFixing && hoursInFixing >= timeToHelp;
        }

        // Pure: arm EA's leave alarm? Only in HangAroundBeforeLeaving, with no live alarm and no RouteToSim left to arm it.
        internal static bool ShcArmLeave(bool inHang, bool alarmLive, bool routeToSimPending, bool on)
        {
            return on && inHang && !alarmLive && !routeToSimPending;
        }

        // EA's own limit for this worker, in hours. A flood is a repairman's job, longer than the pest scenarios.
        internal static float ShcLimit(bool flooding) { return flooding ? Repairman.MaxFixingTime : Rodents.kTimeToHelp; }

        static string ShcKey(ScenarioSituation s)
        {
            return s is FloodingSituation ? "Gameplay/Scenarios/Flooding:" : s is BurialGroundSituation ? "Gameplay/Scenarios/BurialGround:" : null;
        }

        static void ShcPass()
        {
            int[] c = PatchCounters();
            try
            {
                // The detection is read-only (situation state, one alarm, the worker's queue; every CheckTime minutes), so it runs
                // the same with the runtime switch off and counts "would" once per situation; only the acting needs the switch.
                bool on = ShortcutOn("scenariohelpcap");
                c[kShcPolls]++;
                float now = SimClock.ElapsedTime(TimeUnit.Hours);
                List<ScenarioSituation> seen = new List<ScenarioSituation>(), hangSeen = new List<ScenarioSituation>();
                foreach (Situation x in Situation.sAllSituations.ToArray())
                {
                    ScenarioSituation s = x as ScenarioSituation;
                    if (s == null || s.SituationExited || s.Worker == null) continue;
                    try
                    {
                        string key = ShcKey(s);
                        if (key != null && s.Child is ScenarioSituation.Fixing)
                        {
                            seen.Add(s);
                            float since;
                            if (!sShcSince.TryGetValue(s, out since)) sShcSince[s] = since = now;
                            if (!ShcCap(true, true, now - since, ShcLimit(s is FloodingSituation), true)) continue;
                            if (!on) { if (!sShcWould.Contains(s)) { sShcWould.Add(s); c[kShcWouldCap]++; } continue; }
                            c[s is FloodingSituation ? kShcFlood : kShcBurial]++;
                            s.SetState(new ScenarioSituation.HangAroundBeforeLeaving(s, Localization.LocalizeString(key + "AllClean"), Localization.LocalizeString(key + "Leaving")));
                            continue;
                        }
                        ScenarioSituation.HangAroundBeforeLeaving h = s.Child as ScenarioSituation.HangAroundBeforeLeaving;
                        if (h == null || sShcHangAlarm == null || sShcRouteToSim == null) continue;
                        AlarmHandle a = (AlarmHandle)sShcHangAlarm.GetValue(h);
                        bool live = a != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(a, TimeUnit.Minutes) > 0f;
                        bool pending = s.Worker.InteractionQueue != null && s.Worker.InteractionQueue.HasInteractionOfType(sShcRouteToSim);
                        if (!ShcArmLeave(true, live, pending, true)) continue;
                        hangSeen.Add(s);
                        if (!on) { if (!sShcWould.Contains(s)) { sShcWould.Add(s); c[kShcWouldLeave]++; } continue; }
                        c[kShcLeave]++;
                        h.AddRouteAwayAlarm();
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kShcErrors]++; }
                }
                if (sShcSince.Count > seen.Count)
                {
                    List<ScenarioSituation> gone = new List<ScenarioSituation>();
                    foreach (ScenarioSituation s in sShcSince.Keys) if (!seen.Contains(s)) gone.Add(s);
                    foreach (ScenarioSituation s in gone) sShcSince.Remove(s);
                }
                sShcWould.RemoveAll(delegate(ScenarioSituation s) { return !seen.Contains(s) && !hangSeen.Contains(s); });
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kShcErrors]++; }
        }
    }
}
