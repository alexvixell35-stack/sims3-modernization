using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // giftrejectevent (tuning kGiftRejectEvent, ON by default; docs/5102). A rejected Give Gift reports a rejected pillow fight.
    //
    // [verified, decompiled Sim.GiveGift.DoAcceptReject] in the not-spoiled branch, when liking plus the trait scores of the
    // gift stays below GiveGiftTuning.kLTRToAcceptGift, EA sends SocialEvent(kSocialInteraction, actor, target, "PillowFight",
    // wasAccepted: false). The accept path (TransferGiftFromActorToTarget) sends "Give Gift", wasAccepted: true. Every
    // listener keyed on the social name sees a rejected pillow fight that never happened and never sees the rejected gift:
    // [verified] wish feedback (DreamsAndPromisesDelegateFunctions.BaseSocialFunction / AnySimSocialFeedbackCommon) matches
    // SocialName and, through SuccessRequirementFlags, WasAccepted; the wish primitives "PillowFight" and
    // "Give Gift" both use it. [inferred] a copy-paste slip.
    // Fix: for that one outcome, our copy of EA's not-spoiled branch (trait learning, the same notice) sends "Give Gift" with
    // wasAccepted false. Every other outcome runs EA's method unchanged. Event data only: all Sims.
    //
    // Counters: [44220] rejections reported as "Give Gift" (NPC giver and target), [44221] would (switch off: EA sent
    // "PillowFight"), [44222] errors, [44223] the same as 44220 with a household or selected Sim involved.
    // Check: GiftRejectEventCheck (run | result | force).
    public static partial class Fixes
    {
        const int kGreFixed = 44220, kGreWould = 44221, kGreErrors = 44222, kGreFixedHh = 44223;

        static void ApplyGiftRejectEvent()
        {
            if (!ShortcutOn("giftrejectevent")) return;
            Patch(typeof(Sim.GiveGift), "DoAcceptReject", null, typeof(GreHook), "DoHook", "DoOrig");
        }

        // Pure: the social name EA's reject outcome should report. EA (off) used "PillowFight".
        internal static string GreName(bool on) { return on ? "Give Gift" : "PillowFight"; }

        // Pure: EA's accept rule (num2 >= kLTRToAcceptGift accepts).
        internal static bool GreRejects(float liking, float traitScore, float need) { return liking + traitScore < need; }

        // EA's decision for the not-spoiled branch, read-only. False when EA would throw (no relationship): EA then runs.
        static bool GreWillReject(Sim actor, Sim target, GameObject gift)
        {
            if (actor == null || target == null || gift == null || target.TraitManager == null) return false;
            Relationship rel = actor.GetRelationship(target, false);
            if (rel == null || rel.LTR == null) return false;
            float score = 0f;
            Sim.GiveGift.GiveGiftTraitData d;
            foreach (Trait t in target.TraitManager.List)
                if (t != null && Sim.GiveGift.sTraitToTraitDataMap.TryGetValue(t.Guid, out d) && d.DoesTraitCareAboutObject(gift)) score += d.Score;
            return GreRejects(rel.LTR.Liking, score, Sim.GiveGiftTuning.kLTRToAcceptGift);
        }

        public class GreHook
        {
            public static void DoHook(Sim actor, Sim target, Sim.GiveGift inst)
            {
                int[] c = PatchCounters();
                bool reject = false;
                try { reject = inst != null && !inst.RejectFromSpoiled && GreWillReject(actor, target, inst.Gift); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGreErrors]++; }
                if (!reject) { DoOrig(actor, target, inst); return; }
                if (!ShortcutOn("giftrejectevent")) { c[kGreWould]++; DoOrig(actor, target, inst); return; }
                // EA's not-spoiled branch, reject outcome; only the event name differs
                GameObject gift = inst.Gift;
                Relationship rel = actor.GetRelationship(target, false);
                float liking = rel.LTR.Liking;
                string message = "";
                List<TraitNames> caring = new List<TraitNames>();
                TraitNames unknown = TraitNames.Unknown;
                Sim.GiveGift.GiveGiftTraitData d = null;
                InformationLearnedAboutSim info = rel.InformationAbout(target);
                foreach (Trait t in target.TraitManager.List)
                {
                    if (Sim.GiveGift.sTraitToTraitDataMap.TryGetValue(t.Guid, out d) && d.DoesTraitCareAboutObject(gift))
                    {
                        caring.Add(t.Guid);
                        if (unknown == TraitNames.Unknown && !info.KnowsTrait(t.Guid)) unknown = t.Guid;
                    }
                }
                if (caring.Count > 0)
                {
                    if (unknown == TraitNames.Unknown) unknown = RandomUtil.GetRandomObjectFromList(caring);
                    else info.LearnTrait(unknown, actor.SimDescription, target.SimDescription);
                    message = Sim.GiveGift.sTraitToTraitDataMap[unknown].GetTNS(target);
                }
                if (liking < Sim.GiveGiftTuning.kLTRToAcceptGift) message = Sim.GiveGift.GiveGiftLocalizeString(target.IsFemale, "RejectGiftTNS");
                EventTracker.SendEvent(new SocialEvent(EventTypeId.kSocialInteraction, actor, target, GreName(true), false, false, false, CommodityTypes.Undefined));
                c[IsPlayerSim(actor) || IsPlayerSim(target) ? kGreFixedHh : kGreFixed]++;
                actor.ShowTNSIfSelectable(message, StyledNotification.NotificationStyle.kSimTalking, target.ObjectId, gift.ObjectId);
            }
            public static void DoOrig(Sim actor, Sim target, Sim.GiveGift inst) { } // Sim.GiveGift.DoAcceptReject
        }

        // A listener for the force: the social names one DoAcceptReject call sends from the actor.
        static List<string> sGreSeen;
        static ListenerAction GreListen(Event e)
        {
            SocialEvent s = e as SocialEvent;
            if (sGreSeen != null && s != null) sGreSeen.Add(s.SocialName + (s.WasAccepted ? " accepted" : " rejected"));
            return ListenerAction.Keep;
        }

        // GiftRejectEventCheck run     pure rows
        //                      force   two NPC Sims (not selectable, so no notice shows); a relationship is made if missing
        //                              (liking starts below kLTRToAcceptGift); a non-selectable object in the world stands in
        //                              as the gift (nothing moves on a reject). Calls EA's DoAcceptReject and lists the social
        //                              events it sent. "giftrejectevent force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                      result  "giftrejectevent result (switch on|off): would 44221=<n>, fixed 44220=<n>, ..., errors 44222=<n>"
        public static object GiftRejectEventCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("giftrejectevent");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "giftrejectevent result " + sw + ": would 44221=" + c[kGreWould] + ", fixed 44220=" + c[kGreFixed] + ", fixed hh 44223=" + c[kGreFixedHh]
                    + ", errors 44222=" + c[kGreErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = GreName(true) == "Give Gift" && GreName(false) == "PillowFight" && GreRejects(10f, 0f, 70f) && !GreRejects(70f, 0f, 70f) && !GreRejects(50f, 30f, 70f);
                return "giftrejectevent check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "giftrejectevent <run|result|force>";
            Sim actor = null, target = null;
            GameObject gift = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                    || !s.SimDescription.ChildOrAbove || s.TraitManager == null || IsPlayerSim(s)) continue;
                if (actor == null) { actor = s; continue; }
                Relationship r = actor.GetRelationship(s, true);
                if (r == null) continue;
                target = s;
                if (s.LotCurrent != null)
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(s.LotCurrent))
                    if (g != null && !(g is Sim) && !g.HasBeenDestroyed && !g.InUse && GreWillReject(actor, s, g)) { gift = g; break; }
                if (gift != null) break;
                target = null;
            }
            if (actor == null || target == null || gift == null) return "giftrejectevent force " + sw + ": no two NPC Sims and an object for a rejected gift; verdict: NOBUG";
            Sim.GiveGift inst = new Sim.GiveGift();
            inst.Gift = gift;
            int f0 = c[kGreFixed] + c[kGreFixedHh], w0 = c[kGreWould], e0 = c[kGreErrors];
            sGreSeen = new List<string>();
            EventListener l = null;
            string seen;
            try
            {
                l = EventTracker.AddListener(EventTypeId.kSocialInteraction, GreListen, actor);
                Sim.GiveGift.DoAcceptReject(actor, target, inst);
                seen = sGreSeen.Count == 0 ? "none" : string.Join(", ", sGreSeen.ToArray());
            }
            catch (ResetException) { throw; }
            catch (Exception e) { seen = "threw " + e.GetType().Name; c[kGreErrors]++; }
            finally { if (l != null) EventTracker.RemoveListener(l); sGreSeen = null; }
            int fixd = c[kGreFixed] + c[kGreFixedHh] - f0, would = c[kGreWould] - w0, err = c[kGreErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 && seen.IndexOf("Give Gift rejected") >= 0 ? "FIXED" : "NOBUG")
                : (would > 0 && fixd == 0 && seen.IndexOf("PillowFight rejected") >= 0 ? "BROKEN" : "NOBUG");
            string line2 = "giftrejectevent force " + sw + ": " + actor.FullName + " gives " + gift.GetType().Name + " to " + target.FullName + ", events sent: " + seen
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
