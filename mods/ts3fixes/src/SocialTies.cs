using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Socials that mix up the Sims they are about (docs/10202). Six switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   romanceingroup   [89060-89062] the first kiss a love charm promises also comes true in a group
    //   burglarfreecop   [89063-89065] setting a burglar free angers the officer by what he and the Sim think of each other
    //   divorcewitness   [89066-89068] a divorce with one spouse in town has its witnesses, by their real liking
    //   askbreakupabroad [89069-89071] asking somebody to leave a partner in another world works without a travel record
    //   dramaticpartner  [89072-89074] who cries of joy or laughs turns to the other Sim and not to himself
    //   almamaternone    [89075-89077] two Sims without a school did not go to the same school
    public static partial class Fixes
    {
        const int kStxGroup = 89060, kStxCop = 89063, kStxWitness = 89066, kStxAbroad = 89069, kStxTurn = 89072, kStxSchool = 89075;

        const BindingFlags kStxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). StxDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool StxTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void StxDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool StxHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sStxProgress = typeof(ShortTermContext).GetField("mAsymmetricStcProgress", kStxAll), sStxLeast = typeof(SocialCallback).GetField("kWitnessDivorceThreshold", kStxAll),
            sStxDrop = typeof(SocialCallback).GetField("kBreakUpLTRFromBeingAsked", kStxAll), sStxLearner = typeof(InformationLearnedAboutSim).GetField("mLearner", kStxAll), sStxParent = typeof(InformationLearnedAboutSim).GetField("mParent", kStxAll);

        static void ApplySocialTies()
        {
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            if (ShortcutOn("romanceingroup"))
            {
                Patch(typeof(SocialTest), "HasImminentRomance", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(StxCharmHook), "TestHook", "TestOrig");
                Patch(typeof(Conversation), "UpdateOnSelectingInteraction", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(string), typeof(ActiveTopic), typeof(SocialRule), typeof(Dictionary<Sim, SocialRule>) }, typeof(StxSelectHook), "SelectHook", "SelectOrig");
            }
            if (ShortcutOn("burglarfreecop") && StxHave("burglarfreecop", sStxProgress, "ShortTermContext.mAsymmetricStcProgress"))
                Patch(typeof(SocialCallback), "OnSetBurglarFree", cb, typeof(StxCopHook), "FreeHook", "FreeOrig");
            if (ShortcutOn("divorcewitness") && StxHave("divorcewitness", sStxLeast, "SocialCallback.kWitnessDivorceThreshold"))
                Patch(typeof(SocialCallback), "ReactToDivorce", new Type[] { typeof(List<Sim>) }, typeof(StxDivorceHook), "ReactHook", "ReactOrig");
            if (ShortcutOn("askbreakupabroad") && StxHave("askbreakupabroad", sStxDrop, "SocialCallback.kBreakUpLTRFromBeingAsked"))
            {
                Patch(typeof(SocialCallback), "BreakUpRequestSucceded", cb, typeof(StxAskYesHook), "AskHook", "AskOrig");
                Patch(typeof(SocialCallback), "BreakUpRequestFailed", cb, typeof(StxAskNoHook), "AskHook", "AskOrig");
            }
            if (ShortcutOn("dramaticpartner"))
            {
                Patch(typeof(SocialCallback), "OnKiss", cb, typeof(StxKissHook), "KissHook", "KissOrig");
                Patch(typeof(Sim), "PlayReaction", new Type[] { typeof(ReactionTypes), typeof(InteractionPriority), typeof(GameObject), typeof(ReactionSpeed) }, typeof(StxJoyHook), "PlayHook", "PlayOrig");
                Patch(typeof(Sim), "PlayReaction", new Type[] { typeof(ReactionTypes), typeof(InteractionPriority), typeof(GameObject), typeof(ThoughtBalloonAxis), typeof(ReactionSpeed) }, typeof(StxDewHook), "PlayHook", "PlayOrig");
            }
            if (ShortcutOn("almamaternone") && StxHave("almamaternone", sStxLearner, "InformationLearnedAboutSim.mLearner") && StxHave("almamaternone", sStxParent, "InformationLearnedAboutSim.mParent"))
            {
                Patch(typeof(SocialCallback), "LearnTargetAlmaMater", cb, typeof(StxSchoolHook), "LearnHook", "LearnOrig");
                Patch(typeof(InformationLearnedAboutSim), "set_AlmaMaterKnown", new Type[] { typeof(bool) }, typeof(StxKnownHook), "SetHook", "SetOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does a Sim nearby feel for the divorce? Family always, others when they like one of the two enough (EA's threshold).
        internal static bool StxFeels(bool blood, float liking, float least) { return blood || liking > least; }

        internal static bool StxNoSchool(string a, string b) { return string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b); }

        // ---- romanceingroup ----------------------------------------------------------------------------------------------

        // EA asks the rules once for each member of the talk, always about the same two Sims, and the test takes the moodlet away
        // the first time. Here it stays until everybody has been asked.
        static bool sStxAsking, sStxSpent;
        static Sim sStxCharmA, sStxCharmB;

        static bool StxCharmed(Sim s) { return s.BuffManager != null && s.BuffManager.HasElement(BuffNames.ImminentRomance); }

        public class StxCharmHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!sStxAsking || !ShortcutOn("romanceingroup"))
                {
                    bool r = TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                    if (sStxAsking && r) sStxSpent = true;
                    else if (sStxAsking && sStxSpent) { sStxSpent = false; PatchCounters()[kStxGroup]++; }  // the next member is asked in vain
                    return r;
                }
                if (!StxCharmed(actor) && !StxCharmed(target)) return false;
                if (sStxCharmA == actor && sStxCharmB == target && !sStxSpent) { sStxSpent = true; PatchCounters()[kStxGroup + 1]++; }
                sStxCharmA = actor; sStxCharmB = target;
                return true;
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class StxSelectHook
        {
            public SocialRule SelectHook(Sim s, Sim targetSim, bool isAutonomous, string mActionType, ActiveTopic mTopic, SocialRule targetEffect, Dictionary<Sim, SocialRule> effects)
            {
                sStxAsking = true; sStxSpent = false; sStxCharmA = null; sStxCharmB = null;
                try { return SelectOrig(s, targetSim, isAutonomous, mActionType, mTopic, targetEffect, effects); }
                finally
                {
                    Sim a = sStxCharmA, b = sStxCharmB;
                    sStxAsking = false; sStxCharmA = null; sStxCharmB = null;
                    if (a != null) { a.BuffManager.RemoveElement(BuffNames.ImminentRomance); b.BuffManager.RemoveElement(BuffNames.ImminentRomance); }  // as EA's test does
                }
            }
            public SocialRule SelectOrig(Sim s, Sim targetSim, bool isAutonomous, string mActionType, ActiveTopic mTopic, SocialRule targetEffect, Dictionary<Sim, SocialRule> effects) { return null; }
        }

        // ---- burglarfreecop ----------------------------------------------------------------------------------------------

        public class StxCopHook
        {
            public static void FreeHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                ShortTermContext c = null;
                CommodityTypes kind = CommodityTypes.Undefined;
                Sim cop = null;
                float want = 0f;
                try
                {
                    Police p = Police.Instance;
                    cop = p != null && actor.LotHome != null ? p.GetSimActiveOnLot(actor.LotHome) : null;
                    c = cop != null && cop != target ? Relationship.GetSTC(actor, cop) : null;
                    if (c != null)
                    {
                        float more = c.GetDeltaForDesiredSTC(cop.SimDescription, ShortTermContextTypes.Steamed, out kind);
                        want = c.GetNewValue(actor.SimDescription, kind, more);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStxCop + 2]++; }
                FreeOrig(actor, target, interaction, topic, i);
                try
                {
                    if (c == null || !StxTry("burglarfreecop", kStxCop)) return;
                    // EA wrote the burglar into what these two think of each other: he is taken out, and the officer is the one who gets angry
                    foreach (Dictionary<SimDescription, float> d in ((Dictionary<CommodityTypes, Dictionary<SimDescription, float>>)sStxProgress.GetValue(c)).Values) d.Remove(target.SimDescription);
                    c.Set(actor, cop, kind, want);
                    // read back in the table itself: for a feeling the two share, GetSTC gives the shared value whoever is asked about
                    bool left = false;
                    foreach (Dictionary<SimDescription, float> d in ((Dictionary<CommodityTypes, Dictionary<SimDescription, float>>)sStxProgress.GetValue(c)).Values) left |= d.ContainsKey(target.SimDescription);
                    StxDone(!left, kStxCop);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStxCop + 2]++; }
            }
            public static void FreeOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- divorcewitness ----------------------------------------------------------------------------------------------

        static float StxLiking(Sim s, Sim spouse, bool usual)
        {
            Relationship r = Relationship.Get(s, spouse, false);
            return r == null ? float.MinValue : usual ? LTRData.Get(r.LTR.CurrentLTR).Liking : r.LTR.Liking;
        }

        static bool StxWitness(Sim s, Sim[] couple, float least, bool usual)
        {
            foreach (Sim c in couple) if (StxFeels(s.Genealogy.IsBloodRelated(c.Genealogy), StxLiking(s, c, usual), least)) return true;
            return false;
        }

        public class StxDivorceHook
        {
            public static void ReactHook(List<Sim> ignoredSims)
            {
                Sim[] couple = null, near = null;
                float least = 0f;
                bool differs = false;
                try
                {
                    couple = ignoredSims.ToArray();
                    near = Sims3.Gameplay.Queries.GetObjects<Sim>(couple[0].Position, 10f);  // EA's radius
                    least = (float)sStxLeast.GetValue(null);
                    foreach (Sim s in near) if (Array.IndexOf(couple, s) < 0) differs |= couple.Length < 2 || StxWitness(s, couple, least, true) != StxWitness(s, couple, least, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { differs = false; PatchCounters()[kStxWitness + 2]++; }
                if (!differs || !StxTry("divorcewitness", kStxWitness)) { ReactOrig(ignoredSims); return; }
                foreach (Sim s in near)
                {
                    if (Array.IndexOf(couple, s) >= 0 || !StxWitness(s, couple, least, false)) continue;
                    s.BuffManager.AddElement(BuffNames.WitnessedDivorce, Origin.FromDivorce);
                    ignoredSims.Add(s);
                }
                ReactionInteraction.OneShotReaction(couple[0], 10f, ReactionTypes.Shocked, ReactionSpeed.Immediate, true, ignoredSims);  // EA's: the others are shocked
                StxDone(true, kStxWitness);
            }
            public static void ReactOrig(List<Sim> ignoredSims) { }
        }

        // ---- askbreakupabroad --------------------------------------------------------------------------------------------

        // The partner who lives in another world, when only the travel records know him.
        static MiniSimDescription StxAbroad(Sim s, out MiniSimDescription own)
        {
            own = s != null && s.Partner == null ? MiniSimDescription.Find(s.SimDescription.SimDescriptionId) : null;
            return own != null ? MiniSimDescription.Find(own.PartnerId) : null;
        }

        static string StxText(bool female, string key, object who) { return Localization.LocalizeString(female, "Gameplay/Socializing/SocialCallback:" + key, who); }

        public class StxAskYesHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                MiniSimDescription own = null, partner = null;
                bool lost = false;
                try
                {
                    partner = StxAbroad(target, out own);
                    lost = partner != null && MiniSimDescription.Find(actor.SimDescription.SimDescriptionId) == null;  // EA stops with an error here
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStxAbroad + 2]++; }
                if (!lost || !StxTry("askbreakupabroad", kStxAbroad)) { AskOrig(actor, target, interaction, topic, i); return; }
                try
                {
                    SocialCallback.BreakUpUpdateTargetPartner(partner.GetMiniRelationship(own) as MiniRelationship, partner);
                    SocialCallback.BreakUpUpdateTargetPartner(own.GetMiniRelationship(partner) as MiniRelationship, own);
                    partner.PartnerSimDescriptionId = 0uL;
                    own.PartnerSimDescriptionId = 0uL;
                    // what the partner thinks of the one who asked; the other half has no record to stand in
                    MiniRelationship r = partner.GetMiniRelationship(actor.SimDescription) as MiniRelationship;
                    if (r != null)
                    {
                        r.AddInteractionBit(LongTermRelationship.InteractionBits.MakeEnemy);
                        r.Value = -100f;
                        r.UpdateLTR(partner);
                    }
                    actor.SocialComponent.UpdateSocializingUI();
                    actor.ShowTNSIfSelectable(StxText(partner.IsFemale, "AskBreakUpSuccess", partner), StyledNotification.NotificationStyle.kSimTalking, target.ObjectId);
                    StxDone(own.PartnerId == 0uL && partner.PartnerId == 0uL, kStxAbroad);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStxAbroad + 2]++; }
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class StxAskNoHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                MiniSimDescription own, partner = null;
                try { partner = StxAbroad(target, out own); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStxAbroad + 2]++; }
                if (partner == null || !StxTry("askbreakupabroad", kStxAbroad)) { AskOrig(actor, target, interaction, topic, i); return; }
                actor.ShowTNSIfSelectable(StxText(target.IsFemale, "AskBreakUpFail", partner), StyledNotification.NotificationStyle.kSimTalking, target.ObjectId);
                StxDone(true, kStxAbroad);
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- dramaticpartner ---------------------------------------------------------------------------------------------

        static Sim sStxKisser, sStxKissed;

        public class StxKissHook
        {
            public static void KissHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                sStxKisser = actor; sStxKissed = target;
                try { KissOrig(actor, target, interaction, topic, i); }
                finally { sStxKisser = null; sStxKissed = null; }
            }
            public static void KissOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        static GameObject StxOther(Sim other)
        {
            if (!StxTry("dramaticpartner", kStxTurn)) return null;
            PatchCounters()[kStxTurn + 1]++;
            return other;
        }

        public class StxJoyHook
        {
            public bool PlayHook(ReactionTypes reactionType, InteractionPriority priority, GameObject target, ReactionSpeed reactionSpeed)
            {
                if (sStxKissed != null && reactionType == ReactionTypes.JoyousCrying && ReferenceEquals(this, sStxKissed) && target == sStxKissed && sStxKisser != null) target = StxOther(sStxKisser) ?? target;
                return PlayOrig(reactionType, priority, target, reactionSpeed);
            }
            public bool PlayOrig(ReactionTypes reactionType, InteractionPriority priority, GameObject target, ReactionSpeed reactionSpeed) { return false; }
        }

        // The one who has just thrown a potion at him for fun.
        static Sim StxThrower(Sim s)
        {
            if (s.LotCurrent != null)
                foreach (Sim o in s.LotCurrent.GetSims())
                {
                    AlchemyPotion.ThrowRandomDew t = o.CurrentInteraction as AlchemyPotion.ThrowRandomDew;
                    if (t != null && t.Target == s) return o;
                }
            return null;
        }

        public class StxDewHook
        {
            public bool PlayHook(ReactionTypes reactionType, InteractionPriority priority, GameObject target, ThoughtBalloonAxis axis, ReactionSpeed reactionSpeed)
            {
                if (reactionType == ReactionTypes.LaughAt && ReferenceEquals(this, target))
                {
                    Sim by = StxThrower((Sim)target);
                    if (by != null) target = StxOther(by) ?? target;
                }
                return PlayOrig(reactionType, priority, target, axis, reactionSpeed);
            }
            public bool PlayOrig(ReactionTypes reactionType, InteractionPriority priority, GameObject target, ThoughtBalloonAxis axis, ReactionSpeed reactionSpeed) { return false; }
        }

        // ---- almamaternone -----------------------------------------------------------------------------------------------

        public class StxSchoolHook
        {
            public static void LearnHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (!StxNoSchool(actor.SimDescription.AlmaMaterName, target.SimDescription.AlmaMaterName) || !StxTry("almamaternone", kStxSchool)) { LearnOrig(actor, target, interaction, topic, i); return; }
                Relationship r = Relationship.Get(actor, target, true);
                if (r != null) r.InformationAbout(target).AlmaMaterKnown = true;  // EA's, without the bonus for the same school
                StxDone(r != null, kStxSchool);
            }
            public static void LearnOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // The degrees of a Sim who has no school to name; null when EA's own notice is right.
        static string StxDegrees(InformationLearnedAboutSim known, out SimDescription learner, out SimDescription other)
        {
            learner = (SimDescription)sStxLearner.GetValue(known);
            Relationship r = (Relationship)sStxParent.GetValue(known);
            other = learner != null && r != null ? r.GetOtherSimDescription(learner) : null;
            if (other == null || !string.IsNullOrEmpty(other.AlmaMaterName) || learner.CreatedSim == null || !learner.CreatedSim.IsActiveSim || !GameUtils.IsInstalled(ProductVersion.EP4) || !GameUtils.IsInstalled(ProductVersion.EP9)
                || other.CareerManager == null || other.CareerManager.DegreeManager == null) return null;
            List<string> l = new List<string>();
            foreach (IDegreeEntry d in other.CareerManager.DegreeManager.GetDegreeEntries()) l.Add(d.DegreeName);
            return l.Count > 0 ? string.Join(Localization.Comma, l.ToArray()) : null;
        }

        public class StxKnownHook
        {
            public void SetHook(bool value)
            {
                InformationLearnedAboutSim me = (InformationLearnedAboutSim)(object)this;
                SimDescription learner = null, other = null;
                string degrees = null;
                try { if (value && !me.AlmaMaterKnown && !InformationLearnedAboutSim.sSuppressTNS) degrees = StxDegrees(me, out learner, out other); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStxSchool + 2]++; }
                if (degrees == null || !StxTry("almamaternone", kStxSchool)) { SetOrig(value); return; }
                InformationLearnedAboutSim.sSuppressTNS = true;
                try { SetOrig(value); }
                finally { InformationLearnedAboutSim.sSuppressTNS = false; }
                // EA's notice for a Sim who has only been to university
                NotificationSystem.Show(TNSNames.LearnedUniversityAlmaMater, learner.CreatedSim, other.GetThumbnailKey(ThumbnailSize.Medium, 0), null, null, new bool[] { learner.IsFemale, other.IsFemale }, other.IsFemale, null, learner.CreatedSim, other, degrees);
                StxDone(me.AlmaMaterKnown, kStxSchool);
            }
            public void SetOrig(bool value) { }
        }
    }
}
