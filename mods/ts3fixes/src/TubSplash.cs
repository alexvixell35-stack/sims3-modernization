using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Hot tub (docs/12263). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   splashreact      [115538-115540] ON   the others in the tub react to a splash the player ordered
    //   splashreactauto  [115541-115543] OFF  the same for a splash a Sim does on his own
    //   tubteenlot       [115544-115546] ON   skinny dippers in a hot tub leave when a teen comes to the lot, as in the pool
    //   tubaskfull       [115547-115549] ON   "Ask to Join" is greyed out while every seat of the tub is taken
    //
    // EA wrote the reaction (HotTubBase.SplashReact) and tuned it, but Splash.PushReactions, the only place that hands it out, has no
    // caller. Our own rules: a splash back is answered by the first splasher only and ends there, and only a Sim who is just
    // relaxing with nothing queued reacts.
    public static partial class Fixes
    {
        const int kHtsSplash = 115538, kHtsAuto = 115541, kHtsTeen = 115544, kHtsAsk = 115547;
        const BindingFlags kHtsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sHtsSplash = typeof(HotTubBase).GetNestedType("Splash", kHtsAll), sHtsReact = typeof(HotTubBase).GetNestedType("SplashReact", kHtsAll);
        static readonly Type sHtsAskDef = typeof(HotTubBase.AskToJoinHotTub).GetNestedType("Definition", kHtsAll);
        static readonly FieldInfo sHtsReactDef = sHtsReact != null ? sHtsReact.GetField("Singleton", kHtsAll) : null, sHtsSplasher = sHtsReact != null ? sHtsReact.GetField("Splasher", kHtsAll) : null;

        static bool HtsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyTubSplash()
        {
            if ((ShortcutOn("splashreact") || ShortcutOn("splashreactauto")) && HtsHave("splashreact", sHtsSplash, "HotTubBase+Splash")
                && HtsHave("splashreact", sHtsReactDef, "HotTubBase+SplashReact.Singleton") && HtsHave("splashreact", sHtsSplasher, "HotTubBase+SplashReact.Splasher")
                && Patch(sHtsReact, "Run", Type.EmptyTypes, typeof(HtsReactHook), "RunHook", "RunOrig"))  // first the one that ends the chain
                Patch(sHtsSplash, "Run", Type.EmptyTypes, typeof(HtsSplashHook), "RunHook", "RunOrig");
            if (ShortcutOn("tubteenlot"))
                Patch(typeof(HotTubBase), "OnChildLotChanged", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(HtsLotHook), "LotHook", "LotOrig");
            if (ShortcutOn("tubaskfull") && HtsHave("tubaskfull", sHtsAskDef, "AskToJoinHotTub+Definition"))
                Patch(sHtsAskDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HtsAskHook), "AskHook", "AskOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this one react? Never the splasher himself; a splash back is for the first splasher only.
        internal static bool HtsReacts(bool isSplasher, bool isSplashBack, bool isFirstSplasher, bool idleInTub) { return !isSplasher && idleInTub && (!isSplashBack || isFirstSplasher); }

        // Is the next thing in the queue the splash back EA's reaction has just added? A splash the player chose from the tub's menu while the
        // reaction ran is his order and stays as it is.
        internal static bool HtsAdded(bool splash, bool wasWaiting, bool fromMenu) { return splash && !wasWaiting && !fromMenu; }
        // The switch for this splash.
        internal static string HtsSwitch(bool autonomous) { return autonomous ? "splashreactauto" : "splashreact"; }

        // A teen: EA's test for the hot tub's lot has children only, the pool's and the hot tub's other tests have both.
        internal static bool HtsMissed(bool thisLot, bool teenOrBelow, bool childOrBelow) { return thisLot && teenOrBelow && !childOrBelow; }

        // ---- splashreact and splashreactauto -----------------------------------------------------------------------------

        // Splash backs that wait in a queue, and reactions to one: with the Sim they are for.
        static readonly List<KeyValuePair<InteractionInstance, Sim>> sHtsBack = new List<KeyValuePair<InteractionInstance, Sim>>();

        static void HtsNote(InteractionInstance i, Sim to)
        {
            for (int k = sHtsBack.Count - 1; k >= 0; k--)
            {
                Sim s = sHtsBack[k].Key.InstanceActor;
                if (s == null || s.HasBeenDestroyed || !s.InteractionQueue.HasInteraction(sHtsBack[k].Key)) sHtsBack.RemoveAt(k);  // cancelled before it began
            }
            sHtsBack.Add(new KeyValuePair<InteractionInstance, Sim>(i, to));
        }

        // The Sim this splash back (or this reaction to one) is for; null for any other. The note is used up.
        static Sim HtsTake(object i)
        {
            for (int k = 0; k < sHtsBack.Count; k++)
                if (ReferenceEquals(sHtsBack[k].Key, i)) { Sim s = sHtsBack[k].Value; sHtsBack.RemoveAt(k); return s; }
            return null;
        }

        // Sitting in this tub, awake, doing nothing but relax, and staying: nothing in the queue that a reaction could push aside.
        static bool HtsIdle(Sim s, HotTubBase tub)
        {
            if (s == null || s.HasBeenDestroyed || s.IsSleeping || s.InteractionQueue == null) return false;
            HotTubPosture p = s.Posture as HotTubPosture;
            return p != null && p.Container == tub && !p.HasBeenCanceled && p.Satisfies(CommodityKind.InHotTub, tub) && tub.PartComponent.GetPartSimIsIn(s) is HotTubSeat
                && s.CurrentInteraction is HotTubBase.Relax && s.InteractionQueue.GetNextInteraction() == null && !s.HasExitReason(ExitReason.Default);
        }

        // EA's PushReactions with the rules above.
        static void HtsPush(InteractionInstance splash, Sim answerTo)
        {
            HotTubBase tub = splash.Target as HotTubBase;
            Sim splasher = splash.InstanceActor;
            if (tub == null || splasher == null) return;
            bool auto = splash.Autonomous;
            string sw = HtsSwitch(auto);
            int would = auto ? kHtsAuto : kHtsSplash;
            foreach (Sim s in new List<Sim>(tub.ActorsUsingMe))
            {
                if (!HtsReacts(s == splasher, answerTo != null, s == answerTo, HtsIdle(s, tub))) continue;
                if (!ShortcutOn(sw)) { PatchCounters()[would]++; continue; }
                InteractionInstance r = ((InteractionDefinition)sHtsReactDef.GetValue(null)).CreateInstance(tub, s, splash.GetPriority(), auto, splash.CancellableByPlayer);
                sHtsSplasher.SetValue(r, splasher);
                if (!s.InteractionQueue.AddNextIfPossible(r)) continue;  // EA's own test said no
                if (answerTo != null) HtsNote(r, splasher);
                if (s.CurrentInteraction is HotTubBase.Relax) s.AddExitReason(ExitReason.Finished);  // how EA's Relax makes room for the next thing
                PatchCounters()[would + 1]++;
            }
        }

        public class HtsSplashHook
        {
            public bool RunHook()
            {
                Sim answerTo = HtsTake(this);
                bool r = RunOrig();
                try { if (r) HtsPush((InteractionInstance)(object)this, answerTo); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(((InteractionInstance)(object)this).Autonomous ? kHtsAuto : kHtsSplash) + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // EA's reaction may end with a splash back. It is noted as one; in answer to a splash back it is taken out again and the Sim relaxes.
        // The menu (and free will) hands an order the tub's own entry; EA's reaction makes a new entry for its splash back.
        static bool HtsFromMenu(HotTubBase tub, InteractionInstance i)
        {
            foreach (Sims3.Gameplay.Autonomy.InteractionObjectPair p in tub.Interactions) if (ReferenceEquals(p, i.InteractionObjectPair)) return true;
            return false;
        }
        public class HtsReactHook
        {
            public bool RunHook()
            {
                bool last = HtsTake(this) != null;
                InteractionInstance me = (InteractionInstance)(object)this;
                InteractionInstance before = me.InstanceActor.InteractionQueue.GetNextInteraction();
                bool r = RunOrig();
                try
                {
                    Sim s = me.InstanceActor;
                    InteractionInstance next = s != null && !s.HasBeenDestroyed ? s.InteractionQueue.GetNextInteraction() : null;
                    if (r && next != null && HtsAdded(next.GetType() == sHtsSplash, next == before, HtsFromMenu((HotTubBase)me.Target, next)))
                    {
                        if (!last) HtsNote(next, (Sim)sHtsSplasher.GetValue(this));
                        else
                        {
                            s.InteractionQueue.RemoveInteractionByRef(next);
                            ((HotTubBase)me.Target).PushRelaxInteraction(s, me.Autonomous);  // what EA does without a splash back
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(me.Autonomous ? kHtsAuto : kHtsSplash) + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- tubteenlot ----------------------------------------------------------------------------------------------------

        public class HtsLotHook
        {
            public void LotHook(Sim s, Lot oldLot, Lot newLot)
            {
                LotOrig(s, oldLot, newLot);
                try
                {
                    HotTubBase tub = (HotTubBase)(object)this;
                    if (s == null || s.SimDescription == null || !HtsMissed(newLot != null && newLot == tub.LotCurrent, s.SimDescription.TeenOrBelow, s.SimDescription.ChildOrBelow)) return;
                    List<ulong> dippers = new List<ulong>();  // EA's GetSkinnyDippers
                    foreach (Sim d in tub.ActorsUsingMe) if (d.IsSkinnyDipping() && !d.Posture.HasBeenCanceled) dippers.Add(d.SimDescription.SimDescriptionId);
                    if (dippers.Count == 0) return;
                    if (!ShortcutOn("tubteenlot")) { PatchCounters()[kHtsTeen]++; return; }
                    Pool.SkinnyDippersReactToTeenOrBelow(dippers);
                    PatchCounters()[kHtsTeen + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtsTeen + 2]++; }
            }
            public void LotOrig(Sim s, Lot oldLot, Lot newLot) { }
        }

        // ---- tubaskfull ----------------------------------------------------------------------------------------------------

        public class HtsAskHook
        {
            public bool AskHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = AskOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try
                {
                    HotTubBase tub = r ? a.Posture.Container as HotTubBase : null;
                    if (tub == null || tub.SeatingGroup == null || tub.SeatingGroup.Count != tub.UseCount) return r;  // EA's own test in GetIn
                    if (!ShortcutOn("tubaskfull")) { PatchCounters()[kHtsAsk]++; return r; }
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(HotTubBase.LocalizeString(target.IsFemale, "AllSeatsTaken"));
                    PatchCounters()[kHtsAsk + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHtsAsk + 2]++; }
                return r;
            }
            public bool AskOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}
