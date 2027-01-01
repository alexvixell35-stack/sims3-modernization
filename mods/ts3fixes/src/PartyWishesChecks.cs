using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using CheckResult = Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.CheckResult;

namespace Ts3Fixes
{
    // Harness checks of PartyWishes.cs (docs/12687). Each force step does everything in one call and puts it back (greatparty leaves a few things behind, see the Test section of docs/12687): own parties, own degree entries, own
    // relationships; the wishes are made from the game's own wish trees and never offered to a Sim.
    public static partial class Fixes
    {
        delegate string PwForce(Sim me);
        delegate FeedbackResult PwJudge(Event e, ActiveDreamNode node);
        delegate void PwVoid();

        static object PwCheck(string sw, string what, int slot, PwForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = PwGrown();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no grown Sim in the selected family; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static Sim PwGrown()
        {
            Sim sel = Sim.ActiveActor;
            if (sel == null || sel.Household == null) return null;
            foreach (Sim s in sel.Household.Sims)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.HasTrait(TraitNames.LegendaryHost)) return s;
            return null;
        }

        // A wish of the game's own trees for this Sim, number 0 = any. Not handed to the Sim's wish manager.
        static ActiveDreamNode PwWish(Sim me, uint primitive, int number)
        {
            IDictionary trees = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kAnyAll).GetValue(null) as IDictionary;
            if (trees == null) return null;
            foreach (object v in trees.Values)
            {
                DreamTree t = v as DreamTree;
                if (t == null || t.Nodes == null) continue;
                foreach (DreamNodeInstanceBase b in t.Nodes)
                {
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d != null && d.Primitive != null && d.PrimitiveId == primitive && (number == 0 || d.InputNumber == number)) return ActiveDreamNode.CreateNodeForPotentialStartTesting(me, d);
                }
            }
            return null;
        }

        static string PwName(CheckResult r)
        {
            return r == CheckResult.kBecomeActive ? "offered" : r == CheckResult.kThrowAway ? "thrown away" : r == CheckResult.kAutoSatisfy ? "satisfied" : r.ToString();
        }

        // ---- greatparty
        static void GtpSet(HouseParty p, string field, object v) { typeof(HouseParty).GetField(field, kInstAll).SetValue(p, v); }

        static bool GtpJudge(Event e)
        {
            MethodInfo m = typeof(DreamsAndPromisesDelegateFunctions).GetMethod("ThrowAGreatPartyFeedbackFunction", kAnyAll);
            return ((PwJudge)Bind(typeof(PwJudge), null, m))(e, null).Result;
        }

        // A party with ten guests at this score. raw: what the loaded game's own getter says. end: run EA's end of the party and answer inside its event.
        static bool GtpParty(Sim host, float score, bool end, bool raw, out bool moodlet, out string outcome)
        {
            DateAndTime start = SimClock.CurrentTime() + new DateAndTime(SimClock.ConvertToTicks(24f, TimeUnit.Hours));
            HouseParty p = new HouseParty(host.LotHome, host, new List<SimDescription>(), OutfitCategories.Everyday, start, false);
            bool said = false, heard = false;
            EventListener ear = null;
            try
            {
                GtpSet(p, "mNumberOfGuests", 10);
                GtpSet(p, "mPartyMood", score * 10f);
                outcome = p.GetPartyOutcome().ToString();
                sGtpRaw = raw;
                if (!end) { moodlet = false; return GtpJudge(new PartyEvent(EventTypeId.kPartyOver, host, host.SimDescription, p)); }
                host.BuffManager.RemoveElement(BuffNames.ThrewAGreatParty);
                ear = EventTracker.AddListener(EventTypeId.kPartyOver, delegate (Event e)
                {
                    PartyEvent pe = e as PartyEvent;
                    if (pe != null && object.ReferenceEquals(pe.Party, p)) { heard = true; said = GtpJudge(e); }
                    return ListenerAction.Keep;
                }, host);
                ((PwVoid)Bind(typeof(PwVoid), p, typeof(HouseParty).GetMethod("OnStartedPartyFinishes", kInstAll)))();
                moodlet = host.BuffManager.HasElement(BuffNames.ThrewAGreatParty);
                if (!heard) throw new InvalidOperationException("no kPartyOver event heard");
                return said;
            }
            finally
            {
                sGtpRaw = false;
                if (ear != null) EventTracker.RemoveListener(ear);
                host.BuffManager.RemoveElement(BuffNames.ThrewAGreatParty);
                if (object.ReferenceEquals(sGtpParty, p)) sGtpParty = null;
                p.Exit();
            }
        }

        static string GtpForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "University Life is not installed; verdict: SETUP";
            if (me.LotHome == null) return "the Sim has no home lot; verdict: SETUP";
            if (me.BuffManager.HasElement(BuffNames.ThrewAGreatParty)) return "the Sim has the great party moodlet already; verdict: SETUP";
            float great = PfTuning("kThrewGreatPartyBuffMoodRequirement"), amazing = PfTuning("kThrewAmazingPartyBuffMoodRequirement");
            bool m0, m1, m2;
            string o0, o1, o2, x;
            bool core, a, b, c;
            // what a party leaves behind in a save: the time of the latest party, the topic "Party Over", the cheers of the hosts
            FieldInfo latest = typeof(Party).GetField("sLatestPartyTime", kAnyAll);
            if (latest == null) return "Party.sLatestPartyTime not found; verdict: SETUP";
            object was = latest.GetValue(null);
            bool topic = ActiveTopic.HasTopic(me, "Party Over");
            List<Sim> hosts = new List<Sim>(me.Household.Sims);
            List<List<Sim>> cheers = new List<List<Sim>>();
            foreach (Sim h in hosts) cheers.Add(new List<Sim>(h.PartyAnimalWooList));
            try
            {
                core = GtpParty(me, amazing + 5f, false, true, out m0, out x);
                a = GtpParty(me, amazing + 5f, false, false, out m0, out o0);
                b = GtpParty(me, amazing - 10f, true, false, out m1, out o1);
                c = GtpParty(me, great - 10f, true, false, out m2, out o2);
            }
            finally
            {
                latest.SetValue(null, was);
                if (!topic) ActiveTopic.RemoveTopicFromSim(me, "Party Over");
                for (int i = 0; i < hosts.Count; i++)
                {
                    hosts[i].PartyAnimalWooList.Clear();
                    hosts[i].PartyAnimalWooList.AddRange(cheers[i]);
                }
            }
            string s = "better than great is known to " + (core ? "a core mod" : "nobody") + " [" + o0 + " " + o1 + " " + o2 + "]; ";
            if (o0 != "kAmazingParty" || o1 != "kGoodParty" || o2 != "kNeutralParty" || !m1 || m2) return s + "moodlets " + m1 + " " + m2 + ", not the parties wanted; verdict: SETUP";
            s += "an amazing party counts as great: " + a + "; ten guests and the great party moodlet: counts " + b + "; ten guests and no moodlet: counts " + c;
            return s + "; verdict: " + (a && b && !c ? "FIXED" : c ? "BROKEN" : "WRONG");
        }

        public static object GreatPartyCheck(string what) { return PwCheck("greatparty", what, kGtp, GtpForce); }

        // ---- degreewish
        static string DgwForce(Sim me)
        {
            AcademicDegreeNames[] majors = { AcademicDegreeNames.PhysEd, AcademicDegreeNames.Communications, AcademicDegreeNames.Business, AcademicDegreeNames.Technology, AcademicDegreeNames.FineArts, AcademicDegreeNames.Science };
            AcademicDegreeManager dm = me.DegreeManager;
            if (dm == null) return "the Sim has no degree manager (University Life missing?); verdict: SETUP";
            IDictionary all = typeof(AcademicDegreeManager).GetField("mValues", kInstAll).GetValue(dm) as IDictionary;
            if (all == null) return "the list of degrees was not found; verdict: SETUP";
            foreach (AcademicDegreeNames m in majors) if (dm.GetElement(m) != null) return "the Sim has a degree in " + m + " already; verdict: SETUP";
            int half = 0, full = 0, start = 0, past = 0, lost = 0;
            string odd = "";
            for (int i = 0; i < majors.Length; i++)
            {
                ActiveDreamNode whole = PwWish(me, 203587158u + (uint)i, 0), part = PwWish(me, 203587164u + (uint)i, 16);
                if (whole == null || part == null) return "the wishes for " + majors[i] + " are not in the loaded trees (complete " + (whole != null) + ", earn 16 " + (part != null) + "); verdict: SETUP";
                try
                {
                    AcademicDegree d = dm.AddNewDegree(majors[i], 0);
                    if (d == null) return "the game has no degree in " + majors[i] + "; verdict: SETUP";
                    int bonus = d.NumberOfCreditsTowardDegree;  // 6 of the player's credits each
                    if (bonus > 2) return majors[i] + " starts with " + bonus * 6 + " bonus credits; verdict: SETUP";
                    if (part.Test() == CheckResult.kBecomeActive) start++;
                    dm.AddNewDegree(majors[i], 6 - bonus);
                    if (d.NumberOfCreditsTowardDegree != 6 || d.IsDegreeCompleted) return majors[i] + " has " + d.NumberOfCreditsTowardDegree * 6 + " credits, done " + d.IsDegreeCompleted + "; verdict: SETUP";
                    CheckResult r = whole.Test(), q = part.Test();
                    if (r == CheckResult.kBecomeActive) half++; else if (r != CheckResult.kThrowAway) odd += " " + PwName(r);
                    if (q == CheckResult.kAutoSatisfy) past++; else if (q == CheckResult.kThrowAway) lost++; else odd += " " + PwName(q);
                    dm.AddNewDegree(majors[i], d.RequiredNumberOfCredit);
                    if (!d.IsDegreeCompleted) return majors[i] + " cannot be completed; verdict: SETUP";
                    if (whole.Test() == CheckResult.kBecomeActive) full++;
                }
                finally { all.Remove((ulong)majors[i]); }
            }
            return "six degrees, 36 credits: wish to complete offered in " + half + ", wish to earn 16 satisfied in " + past + " and thrown away in " + lost
                + "; controls: earn 16 at the start offered in " + start + ", complete a finished one offered in " + full + odd
                + "; verdict: " + (start != 6 || full != 0 || odd != "" ? "WRONG" : half == 0 && lost == 6 ? "BROKEN" : half == 6 && past == 6 ? "FIXED" : "WRONG");
        }

        public static object DegreeWishCheck(string what) { return PwCheck("degreewish", what, kDgw, DgwForce); }

        // ---- pondfish
        static string PdfForce(Sim me)
        {
            ActiveDreamNode n = PwWish(me, 203587056u, 0);
            if (n == null) return "the wish to analyse fish is not in the loaded trees; verdict: SETUP";
            if (Terrain.Singleton == null) return "no terrain; verdict: SETUP";
            bool pond = n.RunStandaloneFeedbackFunction(new Event(EventTypeId.kAnalyzedObject, me, Terrain.Singleton));
            bool other = n.RunStandaloneFeedbackFunction(new Event(EventTypeId.kAnalyzedObject, me, me));
            return "fish analysed at a pond counts for the wish: " + pond + "; something else: " + other + "; verdict: " + (other ? "WRONG" : pond ? "FIXED" : "BROKEN");
        }

        public static object PondFishCheck(string what) { return PwCheck("pondfish", what, kPdf, PdfForce); }

        // ---- trickshotwish
        static string TswForce(Sim me)
        {
            ActiveDreamNode gnome = PwWish(me, 203586756u, 0), frappe = PwWish(me, 203586757u, 0);
            if (gnome == null || frappe == null) return "the wishes are not in the loaded trees (gnome " + (gnome != null) + ", frappe " + (frappe != null) + "); verdict: SETUP";
            if (gnome.NodeInstance.TriggerEvent != EventTypeId.kLearnTrickShotEP6Trick1) return "the gnome wish waits for " + gnome.NodeInstance.TriggerEvent + "; verdict: SETUP";
            bool had = me.SkillManager.GetSkill<PoolSkill>(SkillNames.Pool) != null;
            if (!had) me.SkillManager.AddElement(SkillNames.Pool);
            PoolSkill k = me.SkillManager.GetSkill<PoolSkill>(SkillNames.Pool);
            if (k == null) return "the Sim cannot have the pool skill; verdict: SETUP";
            Dictionary<string, float> was = k.mTrickProgress;
            try
            {
                k.mTrickProgress = new Dictionary<string, float>();
                k.mTrickProgress[PoolTable.TrickShotType.EP6Trick3.ToString()] = 1f;
                string g1 = PwName(gnome.Test()), f1 = PwName(frappe.Test());
                k.mTrickProgress = new Dictionary<string, float>();
                k.mTrickProgress[PoolTable.TrickShotType.EP6Trick4.ToString()] = 1f;
                string g2 = PwName(gnome.Test()), f2 = PwName(frappe.Test());
                string s = "knows the gnome trick: gnome wish " + g1 + ", frappe wish " + f1 + "; knows the frappe trick: gnome wish " + g2 + ", frappe wish " + f2;
                bool good = g1 == "thrown away" && f1 == "offered" && g2 == "offered" && f2 == "thrown away", bad = g1 == "offered" && f1 == "thrown away" && g2 == "thrown away" && f2 == "offered";
                return s + "; verdict: " + (good ? "FIXED" : bad ? "BROKEN" : "WRONG");
            }
            finally
            {
                k.mTrickProgress = was;
                if (!had) me.SkillManager.RemoveElement(SkillNames.Pool);
            }
        }

        public static object TrickshotWishCheck(string what) { return PwCheck("trickshotwish", what, kTsw, TswForce); }

        // ---- tenthpartner
        static string TpnForce(Sim me)
        {
            DreamNodeInstance d;
            if (!DreamsAndPromisesManager.sMajorWishes.TryGetValue(725721958u, out d) || d == null) return "the lifetime wish was not found; verdict: SETUP";
            ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(me, d);
            FieldInfo bits = typeof(LongTermRelationship).GetField("mInteraction", kInstAll);
            int want = n.NodeInstance.InputNumber, k = TpnCount(me.SimDescription), need = want - k;
            if (want != 10 || need < 2) return "the wish asks for " + want + ", the Sim has had " + k + "; verdict: SETUP";
            List<Relationship> made = new List<Relationship>();
            EventListener ear = null;
            int heard = 0, yes = 0;
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (made.Count == need) break;
                    if (s == null || s == me || s.HasBeenDestroyed || s.Household == me.Household || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAbove) continue;
                    if (Relationship.Get(me, s, false) != null) continue;
                    Relationship r = Relationship.Get(me, s, true);
                    if (r != null) made.Add(r);
                }
                if (made.Count < need) return "only " + made.Count + " of " + need + " strangers in town; verdict: SETUP";
                for (int i = 0; i < need - 1; i++) bits.SetValue(made[i].LTR, made[i].LTR.LTRInteractionBits | kTpnBit);
                int before = TpnCount(me.SimDescription);
                // the same ninth partner once more must not count as a tenth
                Sim ninth = made[0].GetOtherSim(me);
                bool twice = n.RunStandaloneFeedbackFunction(new InteractionBitAddedEvent(EventTypeId.kRelationshipInteractionBitAdded, me, ninth, kTpnBit));
                ear = EventTracker.AddListener(EventTypeId.kRelationshipInteractionBitAdded, delegate (Event e)
                {
                    heard++;
                    if (n.RunStandaloneFeedbackFunction(e)) yes++;
                    return ListenerAction.Keep;
                }, me);
                made[need - 1].LTR.AddInteractionBit(kTpnBit);
                int after = TpnCount(me.SimDescription);
                if (before != 9 || after != 10 || heard != 1) return "partners " + before + " then " + after + ", events " + heard + "; verdict: SETUP";
                return "nine partners, the ninth again: complete " + twice + "; the tenth says yes: complete " + (yes == 1) + "; verdict: " + (twice ? "WRONG" : yes == 1 ? "FIXED" : "BROKEN");
            }
            finally
            {
                if (ear != null) EventTracker.RemoveListener(ear);
                foreach (Relationship r in made) Relationship.RemoveRelationship(r);
            }
        }

        public static object TenthPartnerCheck(string what) { return PwCheck("tenthpartner", what, kTpn, TpnForce); }
    }
}
