using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Weddings (docs/9500). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   ringsretry           [82000-82002] a failed ring exchange is no wedding, and the ceremony tries again
    //   weddinggather        [82003-82005] without an arch the couple waits together until the guests stand near them
    //   marryrefused         [82006-82008] a marriage the game refuses tells the player why
    //   weddingguestpartner  [82012-82014] a parent who hosts the wedding invites the partner from outside
    //   weddingcakepick      [82015-82017] the couple cuts a fresh cake, not the one that is eaten already
    public static partial class Fixes
    {
        const int kWdfRings = 82000, kWdfGather = 82003, kWdfRefused = 82006, kWdfPartner = 82012, kWdfCake = 82015;
        const BindingFlags kWdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WdfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WdfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WdfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WdfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly MethodInfo sWdfRingsM = typeof(WeddingCeremony.ExchangeRings).GetMethod("RingsExchanged", kWdfAll);
        static readonly MethodInfo sWdfHourM = typeof(WeddingCeremony.ExchangeRings).GetMethod("ImpatienceAtNoRingsExchanged", kWdfAll);
        static readonly FieldInfo sWdfHourF = typeof(WeddingCeremony.ExchangeRings).GetField("mAlarmHandle", kWdfAll);
        const float kWdfEvery = 5f;  // minutes, the step EA's own check of the guests uses
        public static bool sWdfNoMove;                        // forced repro: the household cannot move now
        public static SimDescription sWdfEngaged, sWdfOutside;  // forced repro: this couple is engaged
        public static string sWdfNotice;                      // last reason shown
        static Sim sWdfRefA, sWdfRefB;                        // the couple of the last refusal, until the ceremony hears of it

        static void ApplyWeddingRules()
        {
            bool rings = ShortcutOn("ringsretry"), told = ShortcutOn("marryrefused");
            if (ShortcutOn("ringsretry") && WdfHave("ringsretry", sWdfRingsM, "WeddingCeremony+ExchangeRings.RingsExchanged"))
            {
                ApplyPlayerClick();
                Patch(typeof(WeddingCeremony.ExchangeRings), "Init", new Type[] { typeof(WeddingCeremony) }, typeof(WdfRingsHook), "InitHook", "InitOrig");
                Patch(typeof(WeddingCeremony.ExchangeRings), "RingsExchanged", new Type[] { typeof(Sim), typeof(float) }, typeof(WdfRingsHook), "RingsHook", "RingsOrig");
            }
            if (rings || told)  // for marryrefused
                Patch(typeof(SocialCallback), "OnMarried", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(WdfMarryHook), "MarriedHook", "MarriedOrig");
            if (ShortcutOn("weddinggather"))
            {
                Patch(typeof(WeddingCeremony.GatherRound), "Init", new Type[] { typeof(WeddingCeremony) }, typeof(WdfGatherHook), "InitHook", "InitOrig");
                Patch(typeof(WeddingCeremony.GatherRound), "CheckIfAudienceIsGatheredRound", Type.EmptyTypes, typeof(WdfGatherHook), "CheckHook", "CheckOrig");
                Patch(typeof(WeddingCeremony.GatherRound), "CleanUp", Type.EmptyTypes, typeof(WdfGatherHook), "CleanUpHook", "CleanUpOrig");
            }
            if (ShortcutOn("weddingguestpartner"))
                Patch(typeof(Phone.CallThrowParty), "EnsureFianceeIsInvitedToWeddingParty", new Type[] { typeof(Sim), typeof(List<SimDescription>) }, typeof(WdfPartnerHook), "EnsureHook", "EnsureOrig");
            if (ShortcutOn("weddingcakepick"))
                Patch(typeof(WeddingCeremony.AfterCeremony), "AfterClap", Type.EmptyTypes, typeof(WdfCakeHook), "ClapHook", "ClapOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May the ceremony ask for the rings again now? Never against the player: not after he cancelled it or took it over, not
        // while one of the two has an order of his.
        internal static bool WdfAgain(bool married, bool playerStopped, bool pending, bool ordered, bool ready) { return !married && !playerStopped && !pending && !ordered && ready; }

        // Is this guest still expected? He is on the lot, awake and on his way, and not near the couple yet.
        internal static bool WdfExpected(bool onLot, bool asleep, bool onHisWay, bool sameRoom, float distance, float near) { return onLot && !asleep && onHisWay && !(sameRoom && distance <= near); }

        // 2: fresh, 1: not cut yet but spoiled, 0: served
        internal static int WdfCakeRank(bool served, bool spoiled) { return served ? 0 : spoiled ? 1 : 2; }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static bool WdfMarried(Sim a, Sim b) { return a != null && b != null && a.IsMarried && a.Partner == b.SimDescription; }

        // Has the player given this Sim an order that is running or waiting? (EA's ring exchange has a higher level and is no order.)
        static bool WdfOrdered(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected && !(i is CallOver)) return true;  // CallOver: the ceremony's own first step
            return false;
        }

        static InteractionInstance WdfRingsOf(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                SocialInteractionA.Definition d = i != null ? i.InteractionDefinition as SocialInteractionA.Definition : null;
                if (d != null && d.ActionKey == "Exchange Rings") return i;
            }
            return null;
        }

        // EA's own two tests of OnMarried: may these two marry now, and if not, EA's text for it (null when EA has none).
        static bool WdfMay(Sim a, Sim b, out string why)
        {
            why = null;
            GreyedOutTooltipCallback tip = null;
            if (!sWdfNoMove && !SocialTest.CanGetMarriedNow(a, b, false, ref tip))
            {
                if (tip != null) why = tip();  // "Too many Sims for one household"
                return false;
            }
            string reason = null;
            Household h = Household.ActiveHousehold;
            if (!sWdfNoMove && (a.Household == b.Household || !MovingSituation.MovingInProgress && (h == null || Sims3.Gameplay.InWorldSubState.IsEditTownValid(h.LotHome, ref reason)))) return true;
            // EA's texts per reason speak of Edit Town; this is the line EA shows when a household may not move now, for the same test
            why = Localization.LocalizeString(a.IsFemale, "Gameplay/Moving:CannotMoveNow");
            return false;
        }

        // ---- ringsretry --------------------------------------------------------------------------------------------------

        class WdfWatch
        {
            public WeddingCeremony Parent;
            public WeddingCeremony.ExchangeRings State;
            public InteractionInstance Auto;     // EA's (or our) automatic exchange
            public bool PlayerStopped;
            public long Since;                   // ticks at the start of this step
            public AlarmHandle Alarm = AlarmHandle.kInvalidHandle;
            public float Left;                   // minutes EA's own hour still had at the last look

            // EA hangs the end of its hour (ImpatienceAtNoRingsExchanged) on the ring giver as DeleteOnReset. A reset of him takes it away, and
            // with it the only end of this step: both partners stay without a will of their own. The rest of the hour is set again.
            void KeepHour()
            {
                float left = AlarmManager.Global.GetTimeLeft((AlarmHandle)sWdfHourF.GetValue(State), TimeUnit.Minutes);
                if (left > 0f) { Left = left; return; }
                if (Left > 0f && Left <= kWdfEvery) { Left = 0f; return; }  // it may be due in this very minute: EA's own end first
                Left = Math.Max(Left - kWdfEvery, kWdfEvery);  // at least one more look at the rings
                AlarmTimerCallback end = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), State, sWdfHourM);
                sWdfHourF.SetValue(State, AlarmManager.Global.AddAlarm(Left, TimeUnit.Minutes, end, "ImpatienceAtNoRingsExchanged", AlarmType.DeleteOnReset, Parent.RingGiver));
                PatchCounters()[kWdfRings + 1]++;
                DiagLine("ringsretry: the ring giver was reset, the end of the ceremony's hour is set again");
            }

            public void Again()
            {
                try
                {
                    Sim a = Parent.RingGiver, b = Parent.RingReceiver;
                    string why;
                    if (Parent.SituationExited || Parent.Child != State || a == null || b == null || a.HasBeenDestroyed || b.HasBeenDestroyed)
                    {
                        AlarmManager.Global.RemoveAlarm(Alarm);
                        sWdfWatches.Remove(this);
                        return;
                    }
                    if (ShortcutOn("ringsretry") && sWdfHourF != null && sWdfHourM != null) KeepHour();
                    if (PlcByPlayer(Auto)) PlayerStopped = true;  // not by the exit reason: EA's own CancelAllInteractions leaves UserCanceled too (PlayerClick.cs)
                    if (!WdfAgain(WdfMarried(a, b), PlayerStopped, WdfRingsOf(a) != null || WdfRingsOf(b) != null, WdfOrdered(a) || WdfOrdered(b),
                        a.LotCurrent == b.LotCurrent && !a.IsSleeping && !b.IsSleeping && WdfMay(a, b, out why))) return;
                    // as at the end of EA's Init
                    Callback done = (Callback)Bind(typeof(Callback), State, sWdfRingsM);
                    Auto = State.ForceSituationSpecificInteraction(b, a, new SituationSocial.Definition("Exchange Rings", new string[0], null, false), null, done, null, InteractionPriorityLevel.High);
                    if (WdfRingsOf(a) != null) PatchCounters()[kWdfRings + 1]++;  // not there: he refused it, looked at again in 5 minutes
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfRings + 2]++; }
            }
        }

        static readonly List<WdfWatch> sWdfWatches = new List<WdfWatch>();

        static WdfWatch WdfWatchOf(object state)
        {
            foreach (WdfWatch w in sWdfWatches) if ((object)w.State == state) return w;
            return null;
        }

        // Did the player click a ring exchange of this couple away since then? EA tells only the Sim, not the order, and the order has left
        // the queue by now. So: in the middle of a click, or a note of one on an order of this kind ("Cancel Wedding" has a definition
        // class of its own, NotAutonomousForSelectableSims, and does not count). Without the click hooks every end counts as his.
        static bool WdfClicked(WeddingCeremony p, long since)
        {
            if (!sPlcIn || sPlcOpen != null) return true;
            foreach (Sim s in new Sim[] { p.RingGiver, p.RingReceiver })
                if (s != null && s.SimDescription != null && PlcByPlayer(s.SimDescription.SimDescriptionId, typeof(SituationSocial.Definition), since)) return true;
            return false;
        }

        public class WdfRingsHook
        {
            public void InitHook(WeddingCeremony parent)
            {
                sWdfRefA = null; sWdfRefB = null;  // a refusal from before this ceremony says nothing about its rings
                InitOrig(parent);
                try
                {
                    if (!ShortcutOn("ringsretry") || parent.SituationExited || parent.Child != (object)this) return;
                    WdfWatch w = new WdfWatch();
                    w.Parent = parent; w.State = (WeddingCeremony.ExchangeRings)(object)this;
                    w.Auto = WdfRingsOf(parent.RingGiver);
                    w.Since = SimClock.CurrentTicks;
                    // EA gives up after its own hour (ImpatienceAtNoRingsExchanged); this ends with the state. Not saved: after a load EA's hour runs on.
                    // No owner: an alarm of the ring giver's own would go with his reset, NeverPersisted ones too.
                    if (sWdfHourF != null) w.Left = AlarmManager.Global.GetTimeLeft((AlarmHandle)sWdfHourF.GetValue(this), TimeUnit.Minutes);
                    w.Alarm = AlarmManager.Global.AddAlarmRepeating(kWdfEvery, TimeUnit.Minutes, w.Again, kWdfEvery, TimeUnit.Minutes, "ts3fixes: rings again", AlarmType.NeverPersisted, null);
                    sWdfWatches.Add(w);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfRings + 2]++; }
            }
            public void InitOrig(WeddingCeremony parent) { }

            // EA calls this for a finished exchange, and also when the one from the menu failed or was cancelled.
            public void RingsHook(Sim actor, float x)
            {
                try
                {
                    WeddingCeremony p = ((WeddingCeremony.ExchangeRings)(object)this).Parent;
                    if (!WdfMarried(p.RingGiver, p.RingReceiver) && WdfTry("ringsretry", kWdfRings))
                    {
                        WdfWatch w = WdfWatchOf(this);
                        // A refusal (house on fire, a move in progress) may pass, and so may a walk that failed or something more important.
                        // Only the player's click ends the ceremony's own tries.
                        bool refused = (sWdfRefA == p.RingGiver && sWdfRefB == p.RingReceiver || sWdfRefA == p.RingReceiver && sWdfRefB == p.RingGiver);
                        sWdfRefA = null; sWdfRefB = null;
                        if (w != null && !refused && WdfClicked(p, w.Since)) w.PlayerStopped = true;
                        WdfDone(p.Child == (object)this, kWdfRings);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfRings + 2]++; }
                RingsOrig(actor, x);
            }
            public void RingsOrig(Sim actor, float x) { }
        }

        // ---- marryrefused ------------------------------------------------------------------------------------------------

        static void WdfRefusal(Sim a, Sim b, string why)
        {
            try
            {
                if (WdfMarried(a, b)) return;
                if (ShortcutOn("ringsretry")) { sWdfRefA = a; sWdfRefB = b; }
                if (why == null || !a.IsSelectable && !b.IsSelectable && !sWdfNoMove || !WdfTry("marryrefused", kWdfRefused)) return;
                Sim s = a.IsSelectable ? a : b;
                sWdfNotice = why;
                s.ShowTNSIfSelectable(why, StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, s.ObjectId);
                WdfDone(true, kWdfRefused);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWdfRefused + 2]++; }
        }

        static string WdfAsk(Sim a, Sim b)
        {
            string why = null;
            try { if (a != null && b != null) WdfMay(a, b, out why); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWdfRefused + 2]++; }
            return why;
        }

        public class WdfMarryHook
        {
            public static void MarriedHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                string why = WdfAsk(actor, target);  // before: afterwards the two may live together
                MarriedOrig(actor, target, interaction, topic, i);
                WdfRefusal(actor, target, why);
            }
            public static void MarriedOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- weddinggather -----------------------------------------------------------------------------------------------

        // EA's own "Wait for ..." of one of the couple for the other: the player can cancel it, and any order of his replaces it.
        static readonly InteractionDefinition sWdfWait = new WaitForSim.Definition(WaitForSim.DefaultGetInteractionName, WaitForSim.DefaultWaitBehavior, WaitForSim.DefaultWaitBehavior);

        static InteractionInstance WdfWaiting(Sim s, Sim other)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is WaitForSim && i.Target == other) return i;
            return null;
        }

        static void WdfHold(Sim s, Sim other)
        {
            if (s == null || other == null || s.InteractionQueue == null || WdfOrdered(s) || WdfWaiting(s, other) != null) return;
            if (!WdfTry("weddinggather", kWdfGather)) return;
            Situation.CancelAutonomousInteractions(s);
            s.InteractionQueue.Add(sWdfWait.CreateInstance(other, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
            WdfDone(WdfWaiting(s, other) != null, kWdfGather);
        }

        static bool WdfOnHisWay(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is GatherRoundInteraction) return true;
            return false;
        }

        static bool WdfStillExpected(WeddingCeremony p)
        {
            FieldInfo f = typeof(WeddingCeremony).GetField("sMaxDistanceBetweenAudienceAndCouple", kWdfAll);
            float near = f != null ? (float)f.GetValue(null) : 5f;
            Sim to = p.RingReceiver;
            foreach (Sim s in p.Audience)
                if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null
                    && WdfExpected(p.IsAudienceMemberValid(s), s.IsSleeping, WdfOnHisWay(s), s.RoomId == to.RoomId, s.GetDistanceToObject(to), near)) return true;
            return false;
        }

        static bool WdfAllInRoom(WeddingCeremony p)  // EA's rule
        {
            foreach (Sim s in p.Audience) if (!p.IsAudienceMemberValid(s) || s.RoomId != p.RingReceiver.RoomId) return false;
            return true;
        }

        public class WdfGatherHook
        {
            public void InitHook(WeddingCeremony parent)
            {
                InitOrig(parent);
                try
                {
                    if (parent.SituationExited || parent.Child != (object)this) return;
                    WdfHold(parent.RingGiver, parent.RingReceiver);
                    WdfHold(parent.RingReceiver, parent.RingGiver);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfGather + 2]++; }
            }
            public void InitOrig(WeddingCeremony parent) { }

            public void CheckHook()
            {
                try
                {
                    WeddingCeremony p = ((WeddingCeremony.GatherRound)(object)this).Parent;
                    bool wait = WdfStillExpected(p);
                    if (wait == WdfAllInRoom(p) && WdfTry("weddinggather", kWdfGather))  // EA would go on without them, or wait for nobody
                    {
                        if (!wait) p.SetState(new WeddingCeremony.ExchangeRings(p));
                        WdfDone(wait == (p.Child == (object)this), kWdfGather);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfGather + 2]++; }
                CheckOrig();
            }
            public void CheckOrig() { }

            public void CleanUpHook()
            {
                CleanUpOrig();
                try
                {
                    WeddingCeremony p = ((WeddingCeremony.GatherRound)(object)this).Parent;
                    WdfRelease(p.RingGiver, p.RingReceiver);
                    WdfRelease(p.RingReceiver, p.RingGiver);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfGather + 2]++; }
            }
            public void CleanUpOrig() { }
        }

        static void WdfRelease(Sim s, Sim other)
        {
            InteractionInstance i = s != null && !s.HasBeenDestroyed && s.InteractionQueue != null ? WdfWaiting(s, other) : null;
            if (i != null) s.InteractionQueue.CancelInteraction(i, true);
        }

        // ---- weddingguestpartner -----------------------------------------------------------------------------------------

        // The outside partner of the one engaged couple of this household. Null with several couples: whose wedding it is, is the player's business.
        static SimDescription WdfOutsidePartner(Household h)
        {
            SimDescription found = null;
            int couples = 0;
            List<SimDescription> seen = new List<SimDescription>();
            foreach (Sim s in h.Sims)
            {
                SimDescription d = s != null ? s.SimDescription : null, p = d == null ? null : d == sWdfEngaged ? sWdfOutside : d.IsEngaged ? d.Partner : null;
                if (p == null || seen.Contains(d)) continue;
                seen.Add(p);
                couples++;
                found = p.Household != h ? p : null;
            }
            return couples == 1 ? found : null;
        }

        public class WdfPartnerHook
        {
            public void EnsureHook(Sim host, List<SimDescription> guests)
            {
                EnsureOrig(host, guests);
                try
                {
                    SimDescription p = host != null && host.Household != null && guests != null ? WdfOutsidePartner(host.Household) : null;
                    if (p == null || guests.Contains(p) || !WdfTry("weddingguestpartner", kWdfPartner)) return;
                    guests.Add(p);
                    WdfDone(guests.Contains(p), kWdfPartner);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfPartner + 2]++; }
            }
            public void EnsureOrig(Sim host, List<SimDescription> guests) { }
        }

        // ---- weddingcakepick ---------------------------------------------------------------------------------------------

        static IWeddingCake WdfPickCake(IWeddingCake[] all)
        {
            IWeddingCake best = null;
            int rank = 0;
            foreach (IWeddingCake c in all)
            {
                WeddingCake w = c as WeddingCake;
                int r = w == null ? 1 : WdfCakeRank(w.CanCallToMeal, w.IsSpoiled);  // EA offers "call to meal" once the cake is cut
                if (r > rank) { rank = r; best = c; }
            }
            return best;
        }

        public class WdfCakeHook
        {
            public void ClapHook()
            {
                try
                {
                    WeddingCeremony p = ((WeddingCeremony.AfterCeremony)(object)this).Parent;
                    IWeddingCake[] all = p.Lot != null ? p.Lot.GetObjects<IWeddingCake>() : null;
                    WeddingCake first = all != null && all.Length > 1 ? all[0] as WeddingCake : null;
                    IWeddingCake best = first != null && WdfCakeRank(first.CanCallToMeal, first.IsSpoiled) < 2 ? WdfPickCake(all) : null;
                    if (best != null && best != first && WdfTry("weddingcakepick", kWdfCake))
                    {
                        p.WeddingCake = best;
                        p.SetState(new WeddingCeremony.HaveWeddingCake(p));
                        WdfDone(p.WeddingCake == best, kWdfCake);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdfCake + 2]++; }
                ClapOrig();
            }
            public void ClapOrig() { }
        }
    }
}
