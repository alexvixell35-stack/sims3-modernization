using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Who says no has done nothing (docs/11301). Two switches, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   cuddlecheatorder  [100010-100012] refusing a cuddle, a kiss or making out is not cheating
    //   makeoutwish       [100013-100015] a refused "make out" in the hot tub does not fulfil the wish
    public static partial class Fixes
    {
        const int kRfcCheat = 100010, kRfcWish = 100013;
        const BindingFlags kRfcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RfcDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RfcTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RfcDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RfcHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type[] kRfcSelect = { typeof(Sim), typeof(Sim), typeof(bool), typeof(string), typeof(ActiveTopic), typeof(SocialRule), typeof(Dictionary<Sim, SocialRule>) };

        // From Apply, not ApplyTuned: at app startup EA builds its delegates for the wishes, and Patch refuses a method that is
        // compiled by then (seen in game). The hook is always in and reads its switch per call.
        static void ApplyRefusedCuddleWish()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HotTubSocialFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) }, typeof(RfcWishHook), "WishHook", "WishOrig");
        }

        static void ApplyRefusedCuddle()
        {
            if (ShortcutOn("cuddlecheatorder") && Patch(typeof(Conversation), "UpdateOnSelectingInteraction", kRfcSelect, typeof(RfcAnswerHook), "AnswerHook", "AnswerOrig"))
                Patch(typeof(SocialComponent), "SendCheatingEvents", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(RfcCheatHook), "CheatHook", "CheatOrig");
        }

        // ---- cuddlecheatorder ----------------------------------------------------------------------------------------------

        // One question ("may I cuddle with you?") from the moment EA reports the cheating until the other Sim has answered.
        class RfcAsk
        {
            internal InteractionInstance By;          // the action of the Sim who asks
            internal int Answer;                      // 0: none yet, 1: yes, 2: no
            internal bool Told;                       // EA's report about the other Sim went out before the answer (switch off)
            internal readonly List<Sim[]> Held = new List<Sim[]>();  // reports kept back: { who is asked, who asks, not null: with a report about the asking Sim }
        }

        static readonly List<RfcAsk> sRfcAsks = new List<RfcAsk>();  // the questions of this moment; in memory only

        // The action of the asking Sim, when this is one of the six that report before they ask; null: another action.
        // half: this is the action of the Sim who is asked (kiss, make out and vibrate run for both).
        static InteractionInstance RfcAsking(InteractionInstance i, out bool half)
        {
            half = false;
            if (i is StartSeatedCuddleA || i is StartBedCuddleA) return i;
            if (i is CuddleRelaxingKiss || i is CuddleRelaxingMakeOut || i is CuddleRelaxingVibrate)
            {
                half = !((NestedRelaxingInteraction)i).IsMaster;
                return half ? i.LinkedInteractionInstance : i;
            }
            return i != null && i.GetType().Name == "StartSaunaSeatedCuddleA" ? i : null;  // Store sauna: no hard link to the Store assembly
        }

        static RfcAsk RfcFind(InteractionInstance by)
        {
            for (int n = sRfcAsks.Count - 1; n >= 0; n--)
            {
                InteractionInstance i = sRfcAsks[n].By;
                if (i == by) return sRfcAsks[n];
                if (i.InstanceActor == null || i.InstanceActor.HasBeenDestroyed || i.InstanceActor.CurrentInteraction != i) sRfcAsks.RemoveAt(n);  // over
            }
            RfcAsk a = new RfcAsk();
            a.By = by;
            sRfcAsks.Add(a);
            return a;
        }

        // What to do with EA's report before the answer is known. Also used by the check.
        // Returns 0: as EA does; 1: keep back the part about the Sim who is asked; 2: keep back all; 3: drop it, he has refused.
        internal static int RfcRule(bool half, bool wouldBlame, int answer)
        {
            if (!wouldBlame || answer == 1) return 0;
            if (answer == 2) return half ? 3 : 0;  // EA's own "accepted" is right by then
            return half ? 2 : 1;
        }

        internal static bool RfcRows()
        {
            return RfcRule(false, true, 0) == 1 && RfcRule(true, true, 0) == 2 && RfcRule(true, true, 2) == 3 && RfcRule(true, true, 1) == 0 && RfcRule(false, false, 0) == 0 && RfcRule(true, false, 2) == 0;
        }

        public class RfcCheatHook
        {
            public static void CheatHook(Sim actor, Sim target, bool wasAccepted)
            {
                try
                {
                    bool half;
                    InteractionInstance by = actor != null && target != null ? RfcAsking(actor.CurrentInteraction, out half) : RfcAsking(null, out half);
                    if (by != null)
                    {
                        Sim asked = half ? actor : target, asks = half ? target : actor;
                        RfcAsk a = RfcFind(by);
                        int rule = RfcRule(half, asked.Partner != null && asked.Partner != asks.SimDescription, a.Answer);
                        if (rule != 0)
                        {
                            if (!ShortcutOn("cuddlecheatorder"))
                            {
                                if (rule == 3) PatchCounters()[kRfcCheat]++;
                                else a.Told = true;
                            }
                            else if (rule == 3) return;
                            else
                            {
                                a.Held.Add(new Sim[] { asked, asks, rule == 2 ? asks : null });
                                if (rule == 1) CheatOrig(actor, target, false);  // the asking Sim's own report stays
                                return;
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRfcCheat + 2]++; }
                CheatOrig(actor, target, wasAccepted);
            }
            public static void CheatOrig(Sim actor, Sim target, bool wasAccepted) { }
        }

        static void RfcAnswered(Sim s, SocialRule rule)
        {
            try
            {
                bool half;
                InteractionInstance by = s != null ? RfcAsking(s.CurrentInteraction, out half) : RfcAsking(null, out half);
                if (by == null || half) return;
                RfcAsk a = RfcFind(by);
                if (a.Answer != 0) return;
                a.Answer = rule != null && rule.LHS.IsSocialAccepted() ? 1 : 2;
                if (a.Answer == 2)
                {
                    if (a.Told) PatchCounters()[kRfcCheat]++;
                    if (a.Held.Count > 0) PatchCounters()[kRfcCheat + 1]++;
                }
                else foreach (Sim[] h in a.Held) RfcCheatHook.CheatOrig(h[0], h[1], h[2] != null);  // he said yes: the reports EA sends
                a.Held.Clear();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRfcCheat + 2]++; }
        }

        public class RfcAnswerHook
        {
            public SocialRule AnswerHook(Sim s, Sim targetSim, bool isAutonomous, string mActionType, ActiveTopic mTopic, SocialRule targetEffect, Dictionary<Sim, SocialRule> effects)
            {
                SocialRule r = AnswerOrig(s, targetSim, isAutonomous, mActionType, mTopic, targetEffect, effects);
                RfcAnswered(s, r);
                return r;
            }
            public SocialRule AnswerOrig(Sim s, Sim targetSim, bool isAutonomous, string mActionType, ActiveTopic mTopic, SocialRule targetEffect, Dictionary<Sim, SocialRule> effects) { return null; }
        }

        // ---- makeoutwish ---------------------------------------------------------------------------------------------------

        public class RfcWishHook
        {
            public static FeedbackResult WishHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult r = WishOrig(e, node);
                try
                {
                    if (e == null || e.Id != EventTypeId.kMadeOut || r == null || !r.Result) return r;  // WooHoo uses the same function
                    Sim s = e.Actor as Sim;
                    CuddleSeatedMakeOut m = s != null ? s.CurrentInteraction as CuddleSeatedMakeOut : null;
                    if (m == null || !m.IsRejected || !RfcTry("makeoutwish", kRfcWish)) return r;
                    r = new FeedbackResult(false);
                    RfcDone(!r.Result, kRfcWish);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRfcWish + 2]++; }
                return r;
            }
            public static FeedbackResult WishOrig(Event e, ActiveDreamNode node) { return null; }
        }
    }
}
