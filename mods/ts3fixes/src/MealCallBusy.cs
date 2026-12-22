using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // mealcallbusy (tuning kMealCallBusy, default ON: improvement beyond EA's code, closer to EA's intent and no Sim is stranded; docs/2810).
    //
    // [verified, decompiled ResortManager.SendNPCsToFeed / ResortBuffetTable.PushSimToEat] Three times a day (breakfast,
    // lunch, dinner alarms) every resort lot with a buffet table hands each hungry Sim on the lot that is not selectable and
    // not resort staff to ResortBuffetTable.PushSimToEat, which queues DineHere at UserDirected priority with AddNext. AddNext
    // inserts at the head of the queue and InteractionQueue.RemoveLowerPriorityInteractions then drops the Sim's autonomous
    // head: a sleeping guest gets up, a Sim chatting with the player's Sim walks off mid-sentence, a wedding or party guest
    // leaves the event for the buffet. EA's only test is the hunger motive.
    // Fix (switch on): an NPC (IsPlayerSim false) that is asleep, talks with a selectable Sim, or is in a situation other
    // than the resort's own FakeMetaAutonomySituation (the one meta autonomy puts every resort guest in) is not pushed;
    // it eats on its own later. Every other Sim, EA's priority and EA's household pick stay as they are. Only acts when the
    // table is served (EA's DineHere test fails on an empty table anyway, so nothing is skipped there).
    //
    // Counters: [30200] would (busy NPC pushed, runtime switch off), [30201] skipped (situation), [30202] skipped (asleep),
    // [30203] skipped (social with a selectable Sim), [30204] errors. Check: MealCallBusyChecks.cs.
    public static partial class Fixes
    {
        const int kMcbWould = 30200, kMcbSituation = 30201, kMcbAsleep = 30202, kMcbSocial = 30203, kMcbErrors = 30204;

        static void ApplyMealCallBusy()
        {
            if (!ShortcutOn("mealcallbusy")) return;
            Patch(typeof(ResortBuffetTable), "PushSimToEat", null, typeof(McbHook), "PushHook", "PushOrig");
        }

        // Pure (also used by the check): busy reason, 0 = not busy (EA's push goes on), 1 situation, 2 asleep, 3 social.
        internal static int McbReason(bool otherSituation, bool asleep, bool socialWithPlayer)
        {
            return asleep ? 2 : socialWithPlayer ? 3 : otherSituation ? 1 : 0;
        }

        // Is the Sim in a situation other than the resort's meta-autonomy one?
        static bool McbOtherSituation(Sim s)
        {
            if (s.Autonomy == null || s.Autonomy.SituationComponent == null) return false;
            foreach (Situation x in s.Autonomy.SituationComponent.Situations)
                if (x != null && !(x is FakeMetaAutonomySituation)) return true;
            return false;
        }

        // Is the Sim in a conversation, or a social, with a selectable Sim?
        static bool McbSocialWithPlayer(Sim s)
        {
            Conversation c = s.Conversation;
            if (c != null && c.Members != null)
                foreach (Sim m in c.Members)
                    if (m != null && m != s && m.IsSelectable) return true;
            SocialInteraction si = s.CurrentInteraction as SocialInteraction;
            if (si != null)
            {
                Sim t = si.Target as Sim;
                if (si.Actor != null && si.Actor != s && si.Actor.IsSelectable) return true;
                if (t != null && t != s && t.IsSelectable) return true;
            }
            return false;
        }

        internal static int McbBusy(Sim s)
        {
            return McbReason(McbOtherSituation(s), s.IsSleeping, McbSocialWithPlayer(s));
        }

        public class McbHook
        {
            public void PushHook(Sim sim)
            {
                try
                {
                    ResortBuffetTable t = (object)this as ResortBuffetTable;
                    if (t != null && t.IsServed && sim != null && !IsPlayerSim(sim))
                    {
                        int why = McbBusy(sim);
                        if (why != 0)
                        {
                            int[] c = PatchCounters();
                            if (!ShortcutOn("mealcallbusy")) c[kMcbWould]++;
                            else
                            {
                                c[why == 1 ? kMcbSituation : why == 2 ? kMcbAsleep : kMcbSocial]++;
                                return;
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMcbErrors]++; }
                PushOrig(sim);
            }
            public void PushOrig(Sim sim) { } // receives ResortBuffetTable.PushSimToEat's original body
        }
    }
}
