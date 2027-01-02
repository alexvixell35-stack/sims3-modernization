using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Conversations and what the player ordered (docs/10000). Four switches, all ON. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    public static partial class Fixes
    {
        const int kTkoOrders = 87000, kTkoPet = 87003, kTkoHug = 87006, kTkoDrink = 125330;

        const BindingFlags kTkoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TkoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TkoTry(string sw, int would)
        {
            return TkoTry(ShortcutOn(sw), would);
        }

        static bool TkoTry(bool on, int would)
        {
            if (!on) PatchCounters()[would]++;
            return on;
        }

        static void TkoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TkoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        public static Sim sTkoTest;  // forced repro: this NPC counts as a Sim of the player

        static readonly FieldInfo sTkoLocked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kTkoAll);
        static readonly FieldInfo sTkoPaired = typeof(SocialInteraction).GetField("mbPairedSocial", kTkoAll);

        static void ApplyTalkOrders()
        {
            if (ShortcutOn("socialorders"))
                Patch(typeof(SocialInteraction), "CancelNonBSocialInteractionsFromQueue", new Type[] { typeof(Sim) }, typeof(TkoQueueHook), "ClearHook", "ClearOrig");
            if (ShortcutOn("hugkeepsgroup") && TkoHave("hugkeepsgroup", sTkoPaired, "SocialInteraction.mbPairedSocial"))
                Patch(typeof(SocialInteractionA), "CallProceduralEffectAfterUpdate", Type.EmptyTypes, typeof(TkoHugHook), "EffectHook", "EffectOrig");
        }

        // petjoinstalk and drinkinpeace: always installed, the hook asks for each switch when it runs
        static void ApplyTalkWaits()
        {
            if (TkoHave("petjoinstalk", sTkoHungry, "Sim.PetBegForFood.kHungerLevelUnderWhichPetIsConsideredHungry"))
                Patch(typeof(SocialInteractionA.Definition), "CanSocializeWith", new Type[] { typeof(string), typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType(), typeof(bool), typeof(bool), typeof(bool) }, typeof(TkoPetHook), "CanHook", "CanOrig");
        }

        // ---- socialorders --------------------------------------------------------------------------------------------------

        // Does the queued action stay? EA cancels every social the Sim was going to start himself.
        internal static bool TkoKeep(bool social, bool current, bool order) { return social && !current && order; }

        // Where the other Sim's social goes: in front of the first order that EA would have cancelled, never before the running
        // action (head = 1). -1: it stays at the end (it is there already, it is nobody's order, or an order is more urgent).
        internal static int TkoPlace(int firstOrder, int at, int head, bool byItself, bool ordersMoreUrgent)
        {
            int to = Math.Max(firstOrder, head);
            return firstOrder < 0 || byItself || ordersMoreUrgent || at <= to ? -1 : to;
        }

        static bool TkoPlayer(Sim s) { return s != null && !s.HasBeenDestroyed && (s.IsSelectable || s == sTkoTest); }

        static bool TkoOrder(InteractionInstance i, Sim s)
        {
            return i != null && !i.Cancelled && TkoKeep(i is SocialInteractionA, i == s.CurrentInteraction, i.GetInteractionParameters().UserDirected);
        }

        static List<InteractionInstance> TkoOrders(Sim s)
        {
            List<InteractionInstance> keep = new List<InteractionInstance>();
            if (TkoPlayer(s) && s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (TkoOrder(i, s)) keep.Add(i);
            return keep;
        }

        // Does an order that would run before the answer go to the very Sim who comes? Then both would wait for each other: his action
        // still runs when the order starts, and EA's SafeToSync ends the order at once.
        static bool TkoForHim(SocialInteraction a, List<InteractionInstance> keep)
        {
            foreach (InteractionInstance i in keep) if (i.Target == a.Actor && TkoRefuse(a.Autonomous, i.GetPriority().CompareTo(a.GetPriority()) > 0)) return true;
            return false;
        }
        internal static bool TkoRefuse(bool byItself, bool orderMoreUrgent) { return byItself || orderMoreUrgent; }

        // EA's loop, without the orders of the player.
        static bool TkoClear(SocialInteraction a, Sim s, List<InteractionInstance> keep)
        {
            List<InteractionInstance> go = new List<InteractionInstance>();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (keep.Contains(i)) continue;
                if (i is SocialInteractionA && i != s.CurrentInteraction) go.Add(i);
                else if (!(i is SocialInteractionB) && i.LinkedInteractionInstance != null)
                {
                    if (a.GetPriority().CompareTo(i.GetPriority()) < 0) return false;
                    go.Add(i);
                }
            }
            foreach (InteractionInstance i in go) s.InteractionQueue.CancelInteraction(i, false);
            return true;
        }

        // Has the first action begun? One that only waits at the head of the queue has not: the social goes in front of it, or the
        // two Sims could set off to each other and each wait for the other one.
        static bool TkoBegun(InteractionQueue q)
        {
            return sTkoLocked == null || (bool)sTkoLocked.GetValue(q) || q.TransitionInteraction != null;
        }

        // The answering part of this social goes in front of the orders that stay: both Sims are free for the orders afterwards.
        static void TkoFront(SocialInteraction a, Sim s, List<InteractionInstance> keep)
        {
            InteractionQueue q = s.InteractionQueue;
            List<InteractionInstance> l = q.InteractionList as List<InteractionInstance>;
            if (l == null || l.Count == 0) return;
            int first = -1, at = -1;
            bool urgent = false;
            for (int i = 0; i < l.Count; i++)
            {
                SocialInteractionB b = l[i] as SocialInteractionB;
                if (first < 0 && keep.Contains(l[i])) first = i;
                if (b != null && !b.Cancelled && (b == a || b.Target == a.Actor)) at = i;  // the last one is the one just added
            }
            if (at < 0) return;
            InteractionInstance answer = l[at];
            foreach (InteractionInstance i in keep) urgent |= i.GetPriority().CompareTo(answer.GetPriority()) > 0;  // EA would cancel the answer in front of them
            int to = TkoPlace(first, at, TkoBegun(q) ? 1 : 0, a.Autonomous, urgent);
            if (to < 0) return;
            l.RemoveAt(at);
            l.Insert(to, answer);
            q.FireQueueChanged();
        }

        public class TkoQueueHook
        {
            public bool ClearHook(Sim sim)
            {
                List<InteractionInstance> keep = null;
                try { keep = TkoOrders(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkoOrders + 2]++; }
                if (keep == null || keep.Count == 0 || !TkoTry("socialorders", kTkoOrders)) return ClearOrig(sim);
                SocialInteraction a = (SocialInteraction)(object)this;
                if (TkoForHim(a, keep)) { TkoDone(true, kTkoOrders); return false; }  // EA's "not now": his social ends and he is free for the order
                if (!TkoClear(a, sim, keep)) return false;
                try
                {
                    TkoFront(a, sim, keep);
                    bool there = true;
                    foreach (InteractionInstance i in keep) there &= !i.Cancelled && sim.InteractionQueue.HasInteraction(i);
                    TkoDone(there, kTkoOrders);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkoOrders + 2]++; }
                return true;
            }
            public bool ClearOrig(Sim sim) { return false; }
        }

        // ---- petjoinstalk --------------------------------------------------------------------------------------------------

        // May an animal start with this Sim by its own choice? others = people or animals he is talking to, besides the animal.
        internal static bool TkoWait(bool pass, bool byItself, bool started, bool animal, bool inTheTalk, int others)
        {
            return pass && byItself && !started && animal && !inTheTalk && others > 0;
        }

        // A hungry animal may ask for food also in the middle of a talk (nobody would notice an empty bowl otherwise). line = EA's
        // own value for "is considered hungry" in the test of Beg for Food.
        internal static bool TkoHungryBeg(string social, float hunger, float line)
        {
            return hunger <= line && (social == "Pet Beg For Food" || social == "Beg For Harvestable");
        }

        static readonly FieldInfo sTkoHungry = typeof(Sim.PetBegForFood).GetField("kHungerLevelUnderWhichPetIsConsideredHungry", kTkoAll);

        static bool TkoBegs(string social, Sim actor)
        {
            return social != null && sTkoHungry != null && actor.Motives != null && TkoHungryBeg(social, actor.Motives.GetValue(CommodityKind.Hunger), (float)sTkoHungry.GetValue(null));
        }

        static bool TkoPetWaits(InteractionTestResult r, string social, Sim actor, Sim target, bool byItself, bool started)
        {
            if (r != InteractionTestResult.Pass || !byItself || started || actor == null || !actor.IsPet || target == null) return false;
            Conversation c = target.Conversation;
            return c != null && TkoWait(true, true, false, true, c.ContainsSim(actor), c.NumMembers - 1) && !TkoBegs(social, actor);
        }

        // ---- drinkinpeace --------------------------------------------------------------------------------------------------

        // EA lets nobody begin a talk by his own choice with somebody who is eating: the other one's half of the talk is more urgent than the meal
        // (SocialInteraction.CreateSocialB) and would end it. Its test names Hunger and Bladder. A drinking horse gets HorseThirst, so that test lets a talk pass.
        internal static bool TkoDrinks(bool pass, bool byItself, bool started, bool horse, bool headIsWater) { return pass && byItself && !started && horse && headIsWater; }

        static bool TkoAtWater(Sim target)
        {
            InteractionInstance head = target.InteractionQueue != null ? target.InteractionQueue.GetHeadInteraction() : null;
            return head != null && head.SatisfiesCommodity(CommodityKind.HorseThirst);
        }

        static bool TkoDrinkWaits(InteractionTestResult r, Sim target, bool byItself, bool started)
        {
            return byItself && !started && target != null && TkoDrinks(r == InteractionTestResult.Pass, true, false, target.IsHorse, target.IsHorse && TkoAtWater(target));
        }

        public class TkoPetHook
        {
            public static InteractionTestResult CanHook(string social, Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool bAllowOnToddlers, bool interactionHasAlreadyStarted, bool isSyncCheck)
            {
                InteractionTestResult r = CanOrig(social, actor, target, isAutonomous, ref greyedOutTooltipCallback, bAllowOnToddlers, interactionHasAlreadyStarted, isSyncCheck);
                try
                {
                    if (TkoPetWaits(r, social, actor, target, isAutonomous, interactionHasAlreadyStarted) && TkoTry(ShortcutOn("petjoinstalk"), kTkoPet))
                    {
                        PatchCounters()[kTkoPet + 1]++;
                        return InteractionTestResult.Social_AD_PairedInGroup;  // EA's answer when a social would break up a group
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkoPet + 2]++; }
                try
                {
                    if (TkoDrinkWaits(r, target, isAutonomous, interactionHasAlreadyStarted) && TkoTry(ShortcutOn("drinkinpeace"), kTkoDrink))
                    {
                        PatchCounters()[kTkoDrink + 1]++;
                        return InteractionTestResult.Social_TargetIsEatingOrPeeing;  // EA's answer for somebody who eats
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkoDrink + 2]++; }
                return r;
            }
            public static InteractionTestResult CanOrig(string social, Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool bAllowOnToddlers, bool interactionHasAlreadyStarted, bool isSyncCheck) { return InteractionTestResult.Pass; }
        }

        // ---- hugkeepsgroup (ON by the user's decision, not tested in game) --------------------------------------------------------------------------------

        // EA sends everybody else away after a social that needs two Sims in one place. Romantic ones keep that: they are private.
        internal static bool TkoStay(bool paired, bool romantic, int members) { return paired && !romantic && members > 2; }

        static bool TkoHugStays(SocialInteractionA a)
        {
            if (a.Actor == null || a.Actor.HasBeenDestroyed || a.ActionData == null) return false;
            Conversation c = a.Actor.Conversation;
            return c != null && c.ContainsSim(a.Target) && TkoStay((bool)sTkoPaired.GetValue(a), a.ActionData.IsRomantic, c.NumMembers);
        }

        public class TkoHugHook
        {
            // Runs right before EA's "everybody else leaves": with the mark gone they stay, and EA's group placement puts them
            // in a circle again at the next thing somebody says.
            public void EffectHook()
            {
                EffectOrig();
                try
                {
                    SocialInteractionA a = (SocialInteractionA)(object)this;
                    if (!TkoHugStays(a) || !TkoTry("hugkeepsgroup", kTkoHug)) return;
                    sTkoPaired.SetValue(a, false);
                    TkoDone(!(bool)sTkoPaired.GetValue(a), kTkoHug);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkoHug + 2]++; }
            }
            public void EffectOrig() { }
        }
    }
}
