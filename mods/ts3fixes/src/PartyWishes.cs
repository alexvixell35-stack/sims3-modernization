using System;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.SimIFace.Enums;
using CheckResult = Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.CheckResult;

namespace Ts3Fixes
{
    // Wishes that ask the wrong question (docs/12687), all ON by default (EA bugs). No tuning change, nothing new in a save.
    public static partial class Fixes
    {
        const int kGtp = 122510;  // greatparty: answers that differ, left as they are (off) / corrected (on) / errors
        const int kDgw = 122520;  // degreewish: the same three
        const int kPdf = 122530;  // pondfish
        const int kTsw = 122540;  // trickshotwish
        const int kTpn = 122550;  // tenthpartner

        static void ApplyPartyWishes()
        {
            Type[] check = { typeof(ActiveDreamNode) }, judge = { typeof(Event), typeof(ActiveDreamNode) };
            // greatparty. Both are virtual and called as such, so the game cannot have inlined them. NpcParty needs nothing: its outcome is always kGoodParty.
            Patch(typeof(HouseParty), "AddBonusPointsToPartyScore", new Type[] { typeof(float) }, typeof(GtpHook), "BonusHook", "BonusOrig");
            Patch(typeof(HouseParty), "get_IsGreatParty", Type.EmptyTypes, typeof(GtpHook), "GreatHook", "GreatOrig");
            World.OnWorldQuitEventHandler -= GtpForget;
            World.OnWorldQuitEventHandler += GtpForget;
            World.OnWorldLoadFinishedEventHandler -= GtpForget;
            World.OnWorldLoadFinishedEventHandler += GtpForget;
            // degreewish. All twelve checks end here; the small overload without a number, which the game may inline, passes 0.
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "IsEnrolledInDegreeHelper", new Type[] { typeof(Sim), typeof(AcademicDegreeNames), typeof(int) }, typeof(DgwHook), "EnrolledHook", "EnrolledOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "AnalyzeFishFeedbackFunction", judge, typeof(PdfHook), "FishHook", "FishOrig");
            // trickshotwish. Each hook asks the other one's original, so one that is missing leaves both answers as they are.
            if (!Patch(typeof(DreamsAndPromisesDelegateFunctions), "GnomeTrickShotCheck", check, typeof(TswHook), "GnomeHook", "GnomeOrig")) sTswMissing++;
            if (!Patch(typeof(DreamsAndPromisesDelegateFunctions), "FoodProcessorTrickShotCheck", check, typeof(TswHook), "FrappeHook", "FrappeOrig")) sTswMissing++;
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "BoyfriendOrGirlfriendNDifferentSimsMajorDreamFeedbackFunction", judge, typeof(TpnHook), "TenthHook", "TenthOrig");
        }

        // ---- greatparty. With University Life a party above Great is Amazing, Killer or Raging, and EA's IsGreatParty says no to those. When a party ends
        // EA gives the moodlet, then adds a bonus for the guests, then asks IsGreatParty for the wishes: the bonus can lift a great party over the line, and
        // a middling one into Great. simler90's core has the first part (Amazing and better count), not the second.
        static readonly FieldInfo sGtpFinished = typeof(HouseParty).GetField("mbPartyFinishedCalled", kInstAll);
        static HouseParty sGtpParty;   // the last party that ended; its event follows at once, and it is let go with the town
        static bool sGtpGreat;         // its answer before the bonus
        static bool sGtpRaw;           // for the check: ask the loaded game's own getter

        static void GtpForget(object sender, EventArgs e) { sGtpParty = null; }

        internal static bool GtpGreat(Party.PartyOutcomes o)
        {
            return o == Party.PartyOutcomes.kGoodParty || o == Party.PartyOutcomes.kAmazingParty || o == Party.PartyOutcomes.kKillerParty || o == Party.PartyOutcomes.kRagingParty;
        }

        // The first bonus after the end began: the score is still the one the moodlet was given for.
        static void GtpBonus(HouseParty p)
        {
            try
            {
                if (object.ReferenceEquals(sGtpParty, p) || !(bool)sGtpFinished.GetValue(p)) return;
                sGtpGreat = GtpGreat(p.GetPartyOutcome());
                sGtpParty = p;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGtp + 2]++; }
        }

        static bool GtpAnswer(HouseParty p)
        {
            bool over = (bool)sGtpFinished.GetValue(p);
            // a birthday party without a birthday and a wedding party without a wedding give the lame moodlet; these two tests only read
            if (over && (p is BirthdayParty || p is WeddingParty) && p.GetSpecialPartyOutcome() == Party.SpecialPartyOutcome.kSpecialConditionsFailed) return false;
            return over && object.ReferenceEquals(sGtpParty, p) ? sGtpGreat : GtpGreat(p.GetPartyOutcome());
        }

        public class GtpHook
        {
            // live-handle: sGtpFinished
            public void BonusHook(float bonusPoints)
            {
                GtpBonus((HouseParty)(object)this);
                BonusOrig(bonusPoints);
            }
            public void BonusOrig(float bonusPoints) { }  // receives HouseParty.AddBonusPointsToPartyScore
            public bool GreatHook()
            {
                bool ea = GreatOrig();
                if (sGtpRaw) return ea;
                try
                {
                    bool r = GtpAnswer((HouseParty)(object)this);
                    if (r == ea) return ea;
                    bool on = ShortcutOn("greatparty");
                    PatchCounters()[kGtp + (on ? 1 : 0)]++;
                    return on ? r : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGtp + 2]++; return ea; }
            }
            public bool GreatOrig() { return false; }  // receives HouseParty.get_IsGreatParty
        }

        // ---- degreewish. "Complete the ... degree" is tested as "not more than 0 credits", and comes below "Earn 32 credits": never offered. "Earn N credits"
        // is thrown away with all that follows it when one term brought more than N.
        internal static CheckResult DgwAnswer(bool enrolled, bool done, int have, int credits)
        {
            if (!enrolled) return CheckResult.kThrowAway;
            if (credits <= 0) return done ? CheckResult.kThrowAway : CheckResult.kBecomeActive;
            return have >= credits ? CheckResult.kAutoSatisfy : CheckResult.kBecomeActive;
        }

        public class DgwHook
        {
            public static CheckResult EnrolledHook(Sim actor, AcademicDegreeNames major, int credits)
            {
                CheckResult ea = EnrolledOrig(actor, major, credits);
                try
                {
                    if (actor == null || actor.DegreeManager == null) return ea;
                    AcademicDegree d = actor.DegreeManager.GetElement(major);
                    CheckResult r = d == null ? ea : DgwAnswer(true, d.IsDegreeCompleted, d.NumberOfCreditsTowardDegree * 6, credits);
                    if (r == ea) return ea;
                    bool on = ShortcutOn("degreewish");
                    PatchCounters()[kDgw + (on ? 1 : 0)]++;
                    return on ? r : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDgw + 2]++; return ea; }
            }
            public static CheckResult EnrolledOrig(Sim actor, AcademicDegreeNames major, int credits) { return CheckResult.kThrowAway; }  // receives IsEnrolledInDegreeHelper
        }

        // ---- pondfish. Analyze on a pond or the sea counts as a fish analysis for the skill and sends the event with the terrain as its target; no other
        // action does that. The wish knows only the fish bowl.
        public class PdfHook
        {
            public static FeedbackResult FishHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult ea = FishOrig(e, node);
                try
                {
                    if (ea == null || ea.Result || e == null || !(e.TargetObject is Terrain)) return ea;
                    bool on = ShortcutOn("pondfish");
                    PatchCounters()[kPdf + (on ? 1 : 0)]++;
                    return on ? new FeedbackResult(true) : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdf + 2]++; return ea; }
            }
            public static FeedbackResult FishOrig(Event e, ActiveDreamNode node) { return null; }  // receives AnalyzeFishFeedbackFunction
        }

        // ---- trickshotwish. Text and event of both wishes agree ("Putt-Putt Gnome" waits for the gnome trick), only the two tests "knows it already" are
        // swapped in EA's table. The test follows the event of the wish, so a corrected table stays right too.
        static int sTswMissing;  // hooks that were refused

        public class TswHook
        {
            public static CheckResult Answer(ActiveDreamNode node, CheckResult ea, bool gnomeAsked)
            {
                try
                {
                    if (sTswMissing != 0 || node == null || node.NodeInstance == null) return ea;
                    EventTypeId t = node.NodeInstance.TriggerEvent;
                    if (t != (gnomeAsked ? EventTypeId.kLearnTrickShotEP6Trick2 : EventTypeId.kLearnTrickShotEP6Trick1)) return ea;
                    CheckResult r = gnomeAsked ? FrappeOrig(node) : GnomeOrig(node);
                    if (r == ea) return ea;
                    bool on = ShortcutOn("trickshotwish");
                    PatchCounters()[kTsw + (on ? 1 : 0)]++;
                    return on ? r : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTsw + 2]++; return ea; }
            }
            public static CheckResult GnomeHook(ActiveDreamNode node) { return Answer(node, GnomeOrig(node), true); }
            public static CheckResult GnomeOrig(ActiveDreamNode node) { return CheckResult.kBecomeActive; }  // receives GnomeTrickShotCheck
            public static CheckResult FrappeHook(ActiveDreamNode node) { return Answer(node, FrappeOrig(node), false); }
            public static CheckResult FrappeOrig(ActiveDreamNode node) { return CheckResult.kBecomeActive; }  // receives FoodProcessorTrickShotCheck
        }

        // ---- tenthpartner. AddInteractionBit sends its events before it stores the bit, and other wishes need that order. So the Sim the event is about is
        // counted on top, unless that pair has the bit already.
        const LongTermRelationship.InteractionBits kTpnBit = LongTermRelationship.InteractionBits.HaveBeenPartners;

        static int TpnCount(SimDescription me)
        {
            int n = 0;
            foreach (IMiniRelationship r in Relationship.GetAllInAndOutOfWorld(me)) if (r.HasInteractionBitSet((ulong)kTpnBit)) n++;
            return n;
        }

        public class TpnHook
        {
            public static FeedbackResult TenthHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult ea = TenthOrig(e, node);
                try
                {
                    InteractionBitAddedEvent b = e as InteractionBitAddedEvent;
                    if (ea == null || ea.Result || b == null || (b.Bits & kTpnBit) == 0 || node == null || node.Owner == null) return ea;
                    Sim other = e.TargetObject as Sim;
                    if (other == null || other == node.Owner || !object.ReferenceEquals(e.Actor, node.Owner)) return ea;
                    Relationship pair = Relationship.Get(node.Owner, other, false);
                    if (pair == null || pair.LTR.HasInteractionBit(kTpnBit) || TpnCount(node.Owner.SimDescription) + 1 < node.NodeInstance.InputNumber) return ea;
                    bool on = ShortcutOn("tenthpartner");
                    PatchCounters()[kTpn + (on ? 1 : 0)]++;
                    return on ? new FeedbackResult(true) : ea;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpn + 2]++; return ea; }
            }
            public static FeedbackResult TenthOrig(Event e, ActiveDreamNode node) { return null; }  // receives the judge of the Heartbreaker wish
        }
    }
}
