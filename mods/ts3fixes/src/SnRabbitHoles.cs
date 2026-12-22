using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three rabbit hole fixes (docs/6800), each behind its own switch, all ON by default. No tuning value changes. Counters:
    // would / fixed / errors. [verified, decompiled] each.
    //   vaulttriviarank [57000-57002] VaultOfAntiquity.Contestant sorts by score, lowest first, and the place in the trivia
    //     competition is the position in that list: the worst score wins. The same class in Arboretum sorts highest first. The place is
    //     now 1 + the number of higher scores.
    //   rhcancelpay [57003-57005] Take History Lesson (Vault) and the two Defense Grid actions (Stellar Observatory) pay out unless
    //     Actor.ExitReason == CancelExternal. That value is a mask of ten reasons, so the test never refuses. A cancelled action no
    //     longer pays.
    //   caravantns [57006-57008] the Gypsy Caravan rolls the time to the next flavour line and then arms the alarm with the time of the
    //     item event. A donation prompt whose topic list is empty (two Sims share it) throws in its alarm: EA's list is filled again.
    public static partial class Fixes
    {
        const int kSnrRank = 57000, kSnrPay = 57003, kSnrTns = 57006;
        const BindingFlags kSnrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSnrList = typeof(VaultOfAntiquity).GetField("mTriviaContestants", kSnrAll);
        static readonly Type sSnrContestant = typeof(VaultOfAntiquity).GetNestedType("Contestant", kSnrAll);
        static readonly FieldInfo sSnrSim = sSnrContestant == null ? null : sSnrContestant.GetField("mSim", kSnrAll);
        static readonly FieldInfo sSnrScore = sSnrContestant == null ? null : sSnrContestant.GetField("mScore", kSnrAll);
        static readonly Type sSnrLesson = typeof(VaultOfAntiquity).GetNestedType("TakeHistoryLesson", kSnrAll);
        static readonly MethodInfo sSnrLessonLoop = sSnrLesson == null ? null : sSnrLesson.GetMethod("ProcessLoop", kSnrAll);
        static readonly FieldInfo sSnrLessonTime = sSnrLesson == null ? null : sSnrLesson.GetField("mTimeThatLastEventTriggered", kSnrAll);
        static readonly Type sSnrCaravan = typeof(GypsyCaravan).GetNestedType("HaveFortuneTold", kSnrAll);
        static readonly FieldInfo sSnrUntilItem = sSnrCaravan == null ? null : sSnrCaravan.GetField("TimeUntilItem", kSnrAll);
        static readonly FieldInfo sSnrUntilTns = sSnrCaravan == null ? null : sSnrCaravan.GetField("TimeUntilTNS", kSnrAll);
        static readonly FieldInfo sSnrTnsMin = SnrTuning("kMinTimeBetweenTNS"), sSnrTnsMax = SnrTuning("kMaxTimeBetweenTNS"), sSnrTopics = SnrTuning("kFortuneToldMaxNumberFortuneTellingTypes");
        static readonly FieldInfo sSnrUsed = typeof(GypsyCaravan).GetField("mTnsUsed", kSnrAll);

        // EA's caravan tunables are statics of the interaction or of the building
        static FieldInfo SnrTuning(string name)
        {
            FieldInfo f = SnrCaravanType().GetField(name, kSnrAll);
            return f ?? typeof(GypsyCaravan).GetField(name, kSnrAll);
        }
        static Type SnrCaravanType() { return typeof(GypsyCaravan).GetNestedType("HaveFortuneTold", kSnrAll) ?? typeof(GypsyCaravan); }

        // One would / fixed count; true when the switch is on.
        static bool SnrOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplySnRabbitHoles()
        {
            if (ShortcutOn("vaulttriviarank"))
            {
                if (sSnrList == null || sSnrSim == null || sSnrScore == null) AppliedLog().Add("vaulttriviarank: not found: VaultOfAntiquity.mTriviaContestants / Contestant");
                else Patch(typeof(VaultOfAntiquity), "GetCompetitionWinningPlacement", new Type[] { typeof(Sim) }, typeof(SnrRankHook), "RankHook", "RankOrig");
            }
            if (ShortcutOn("rhcancelpay"))
            {
                if (sSnrLessonLoop == null || sSnrLessonTime == null) AppliedLog().Add("rhcancelpay: not found: VaultOfAntiquity.TakeHistoryLesson");
                else Patch(sSnrLesson, "InRabbitHole", Type.EmptyTypes, typeof(SnrLessonHook), "InHook", "InOrig");
                foreach (string n in new string[] { "RecalibrateDefenseGrid", "RaiseDefenseGrid" })
                {
                    Type t = typeof(StellarObservatory).GetNestedType(n, kSnrAll);
                    if (t == null) AppliedLog().Add("rhcancelpay: not found: StellarObservatory." + n);
                    else if (n == "RaiseDefenseGrid") Patch(t, "InRabbitHole", Type.EmptyTypes, typeof(SnrRaiseHook), "InHook", "InOrig");
                    else Patch(t, "InRabbitHole", Type.EmptyTypes, typeof(SnrGridHook), "InHook", "InOrig");
                }
            }
            if (ShortcutOn("caravantns"))
            {
                if (sSnrCaravan == null || sSnrUntilItem == null || sSnrUntilTns == null || sSnrTnsMin == null || sSnrTnsMax == null || sSnrTopics == null || sSnrUsed == null)
                    AppliedLog().Add("caravantns: not found: GypsyCaravan.HaveFortuneTold");
                else
                {
                    Patch(sSnrCaravan, "HaveFortuneToldTNSAlarmCallback", Type.EmptyTypes, typeof(SnrTnsHook), "TnsHook", "TnsOrig");
                    Patch(sSnrCaravan, "TriggerHaveFortuneToldDonationEvent", Type.EmptyTypes, typeof(SnrTnsHook), "DonateHook", "DonateOrig");
                }
            }
        }

        // ---- vaulttriviarank ----
        // Pure: 1 + the number of scores above mine.
        internal static int SnrPlace(float mine, IList<float> scores)
        {
            int place = 1;
            foreach (float s in scores) if (s > mine) place++;
            return place;
        }

        public class SnrRankHook
        {
            public int RankHook(Sim actor)
            {
                int ea = RankOrig(actor);
                if (ea < 1) return ea;  // not a contestant
                try
                {
                    float mine = 0f;
                    List<float> scores = new List<float>();
                    foreach (object c in (IEnumerable)sSnrList.GetValue(this))
                    {
                        float s = (float)sSnrScore.GetValue(c);
                        scores.Add(s);
                        if (scores.Count == ea) mine = s;
                    }
                    int place = SnrPlace(mine, scores);
                    if (place != ea && SnrOn("vaulttriviarank", kSnrRank)) return place;
                }
                catch (Exception) { PatchCounters()[kSnrRank + 2]++; }
                return ea;
            }
            public int RankOrig(Sim actor) { return -1; } // VaultOfAntiquity.GetCompetitionWinningPlacement
        }

        // ---- rhcancelpay ----
        // Pure: was the action cut short? before: the exit reasons at its start. One that reached its end during the action still pays;
        // a Finished or StageComplete left from an earlier action is no end of this one.
        internal static bool SnrCut(ExitReason before, ExitReason after)
        {
            return (after & ExitReason.CancelExternal) != ExitReason.None && (after & ~before & (ExitReason.Finished | ExitReason.StageComplete)) == ExitReason.None;
        }

        static ExitReason SnrReasons(InteractionInstance i) { return i.InstanceActor == null ? ExitReason.None : i.InstanceActor.ExitReason; }

        // EA's own wait, done before EA's body. True = cut short: the body, which would pay, is not run. Otherwise EA's body follows:
        // its BeginCommodityUpdates and StartStages do nothing twice, and its DoLoop ends at once on the exit reason that is still set.
        static bool SnrWaitedAndCut(Interaction<Sim, VaultOfAntiquity> v, Interaction<Sim, StellarObservatory> o, InteractionInstance.InsideLoopFunction loop, ExitReason before)
        {
            InteractionInstance i = v != null ? (InteractionInstance)v : o;
            if (!ShortcutOn("rhcancelpay")) return false;
            i.BeginCommodityUpdates();
            i.StartStages();
            if (v != null) v.DoLoop(ExitReason.Default, loop, null); else o.DoLoop(ExitReason.Default, loop, null);
            if (i.InstanceActor == null || !SnrCut(before, SnrReasons(i))) return false;
            PatchCounters()[kSnrPay + 1]++;
            i.EndCommodityUpdates(true);  // as EA's body does
            return true;
        }

        static bool SnrCount(InteractionInstance i, bool result, ExitReason before)
        {
            if (!ShortcutOn("rhcancelpay") && SnrCut(before, SnrReasons(i))) PatchCounters()[kSnrPay]++;  // EA paid
            return result;
        }

        public class SnrLessonHook
        {
            public bool InHook()
            {
                InteractionInstance.InsideLoopFunction loop = null;
                try
                {
                    loop = (InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), this, sSnrLessonLoop);
                    sSnrLessonTime.SetValue(this, SimClock.CurrentTime());
                }
                catch (Exception) { PatchCounters()[kSnrPay + 2]++; return InOrig(); }
                object me = this;
                ExitReason before = SnrReasons((InteractionInstance)me);
                if (SnrWaitedAndCut((Interaction<Sim, VaultOfAntiquity>)me, null, loop, before)) return true;
                return SnrCount((InteractionInstance)me, InOrig(), before);
            }
            public bool InOrig() { return true; } // VaultOfAntiquity.TakeHistoryLesson.InRabbitHole
        }

        public class SnrGridHook
        {
            public bool InHook()
            {
                object me = this;
                ExitReason before = SnrReasons((InteractionInstance)me);
                if (SnrWaitedAndCut(null, (Interaction<Sim, StellarObservatory>)me, null, before)) return true;
                return SnrCount((InteractionInstance)me, InOrig(), before);
            }
            public bool InOrig() { return true; } // StellarObservatory.RecalibrateDefenseGrid.InRabbitHole
        }

        public class SnrRaiseHook
        {
            public bool InHook()
            {
                object me = this;
                ExitReason before = SnrReasons((InteractionInstance)me);
                if (SnrWaitedAndCut(null, (Interaction<Sim, StellarObservatory>)me, null, before)) return true;
                return SnrCount((InteractionInstance)me, InOrig(), before);
            }
            public bool InOrig() { return true; } // StellarObservatory.RaiseDefenseGrid.InRabbitHole
        }

        // ---- caravantns ----
        public class SnrTnsHook
        {
            public void TnsHook()
            {
                object item = null;
                try
                {
                    if (SnrOn("caravantns", kSnrTns))
                    {
                        // EA arms the alarm with TimeUntilItem, which nothing else reads after the item alarm was armed
                        item = sSnrUntilItem.GetValue(this);
                        sSnrUntilItem.SetValue(this, RandomUtil.GetFloat((float)sSnrTnsMin.GetValue(null), (float)sSnrTnsMax.GetValue(null)));
                    }
                }
                catch (Exception) { PatchCounters()[kSnrTns + 2]++; }
                try { TnsOrig(); }
                finally { if (item != null) sSnrUntilItem.SetValue(this, item); }
            }
            public void TnsOrig() { } // GypsyCaravan.HaveFortuneTold.HaveFortuneToldTNSAlarmCallback

            public void DonateHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    GypsyCaravan g = i.Target as GypsyCaravan;
                    List<int> used = g == null || i.InstanceActor == null || !i.InstanceActor.IsSelectable ? null : sSnrUsed.GetValue(g) as List<int>;
                    if (used != null && used.Count == 0 && SnrOn("caravantns", kSnrTns))
                        for (int k = 0; k < (int)sSnrTopics.GetValue(null); k++) used.Add(k);  // as InRabbitHole fills it
                }
                catch (Exception) { PatchCounters()[kSnrTns + 2]++; }
                DonateOrig();
            }
            public void DonateOrig() { } // GypsyCaravan.HaveFortuneTold.TriggerHaveFortuneToldDonationEvent
        }
    }
}
