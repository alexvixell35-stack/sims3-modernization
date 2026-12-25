using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros friendstalk-force, talklonger-force, dislikeskids-force, divaask-force (docs/12404). SIMULATED: "trigger" makes test
    // Sims off the map, gives them lot, traits, needs and relationship by hand, calls EA's own method on them and removes them, all in
    // one call; nobody walks or talks. "read" gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceFriendsTalk()
        {
            Dispatcher.Register("friendstalk_force", ForceFriendsTalk);
            Dispatcher.Register("talklonger_force", ForceTalkLonger);
            Dispatcher.Register("dislikeskids_force", ForceDislikesKids);
            Dispatcher.Register("divaask_force", ForceDivaAsk);
        }

        static object ForceFriendsTalk(Args a) { RequireLive(); return FrtRun(a, "friendstalk", 119681, 119682, 119684, FrtScores); }
        static object ForceTalkLonger(Args a) { RequireLive(); return FrtRun(a, "talklonger", 119691, 119692, 119695, FrtTalks); }
        static object ForceDislikesKids(Args a) { RequireLive(); return FrtRun(a, "dislikeschildrenvisit", 0, 0, 0, FrtGuest); }
        static object ForceDivaAsk(Args a) { RequireLive(); return FrtRun(a, "divaask", 119701, 119702, 119704, FrtDiva); }

        const BindingFlags kFrtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kFrtTalks = 60;  // fresh talks per pair
        static readonly List<SimDescription> sFrtSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sFrtLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string FrtBody(out bool control, out bool good, out bool bad);

        static object FrtRun(Args a, string name, int wouldAt, int fixedAt, int errorsAt, FrtBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sFrtLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119710) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = (bool)FrtFix("ShortcutOn").Invoke(null, new object[] { name });
            int w0 = c[wouldAt], f0 = c[fixedAt], e0 = c[errorsAt];
            bool control, good, bad;
            string text;
            try { text = body(out control, out good, out bad); }
            finally { FrtUndo(); }
            int errors = errorsAt == 0 ? 0 : c[errorsAt] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + (wouldAt == 0 ? "" : "; would " + (c[wouldAt] - w0) + ", fixed " + (c[fixedAt] - f0)) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sFrtLines[name] = line;
            res["line"] = line;
            return res;
        }

        static MethodInfo FrtFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kFrtAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static void FrtUndo()
        {
            foreach (SimDescription d in sFrtSims)
            {
                try { if (d.CreatedSim != null) { d.CreatedSim.SocialComponent.Conversation = null; d.CreatedSim.Destroy(); } } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sFrtSims.Clear();
        }

        // A test Sim off the map, in a home of its own, without traits, whose lot field says 'lot'.
        static Sim FrtMake(CASAgeGenderFlags age, Lot lot)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made" + sFrtSims.Count; s.FamilyName = "Frt";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sFrtSims.Add(d);
            Household h = Household.Create();
            h.Name = "Frt";
            h.Add(d);
            d.TraitManager.RemoveAllElements();
            Sim m = d.Instantiate(Vector3.OutOfWorld);
            if (m == null || m.SocialComponent == null || m.Motives == null) throw new McpException("setup: the test Sim has no body or no needs");
            m.Autonomy.IncrementAutonomyDisabled();
            m.InteractionQueue.CancelAllInteractions();
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social })
                if (m.Motives.HasMotive(k)) m.Motives.SetMax(k);
            typeof(GameObject).GetField("mLotCurrent", kFrtAll).SetValue(m, lot);
            if (m.LotCurrent != lot) throw new McpException("setup: the test Sim's lot did not take");
            return m;
        }

        static Lot FrtLot(bool community)
        {
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot == community) return l;
            throw new McpException("setup: this world has no " + (community ? "community" : "home") + " lot");
        }

        static Relationship FrtKnow(Sim a, Sim b, LongTermRelationshipTypes t)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(t);
            if (r.LTR.CurrentLTR != t) throw new McpException("setup: the relationship did not become " + t);
            return r;
        }

        static string FrtF(float f) { return f.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        // EA's weight and EA's whole wish to talk (Social empty, Fun half), against a plain object that fills Fun.
        static string FrtScores(out bool control, out bool good, out bool bad)
        {
            Lot park = FrtLot(true), home = FrtLot(false);
            Sim me = FrtMake(CASAgeGenderFlags.Adult, park), friend = FrtMake(CASAgeGenderFlags.Adult, park), enemy = FrtMake(CASAgeGenderFlags.Adult, park), stranger = FrtMake(CASAgeGenderFlags.Adult, park);
            Relationship rf = FrtKnow(me, friend, LongTermRelationshipTypes.Friend), re = FrtKnow(me, enemy, LongTermRelationshipTypes.Enemy);
            SocialComponent sc = me.SocialComponent;
            float party = (float)typeof(SocialComponent).GetField("kSocialMultiplierForGuestAtParty", kFrtAll).GetValue(null);
            float own = LTRData.Get(LongTermRelationshipTypes.Friend).AutonomyMultiplier, foe = LTRData.Get(LongTermRelationshipTypes.Enemy).AutonomyMultiplier, nobody = LTRData.Get(LongTermRelationshipTypes.Stranger).AutonomyMultiplier;
            float wf = sc.SocializeWithMultiplier(friend, rf), we = sc.SocializeWithMultiplier(enemy, re), ws = sc.SocializeWithMultiplier(stranger, null);
            me.Motives.SetValue(CommodityKind.Social, 0f);
            me.Motives.SetValue(CommodityKind.Fun, 45.9f);  // EA's value for a Sim nobody watched
            float df = sc.DesireToSocializeWith(friend, rf), ds = sc.DesireToSocializeWith(stranger, null), obj = 0.5f * me.Autonomy.InteractionScorer.HowMuchCommoditySetToMaxIsDesired(CommodityKind.Fun);
            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFrtAll);
            at.SetValue(me, home); at.SetValue(friend, home);
            float wh = sc.SocializeWithMultiplier(friend, rf);
            string played;
            bool scope = FrtPlayedStarts(friend, park, home, party, out played);
            control = scope && own < party && Math.Abs(we - foe) < 0.001f && Math.Abs(ws - nobody) < 0.001f && Math.Abs(wh - own) < 0.001f;
            good = Math.Abs(wf - party) < 0.001f; bad = Math.Abs(wf - own) < 0.001f;
            return "weight on a community lot: friend " + FrtF(wf) + " (party guest " + FrtF(party) + "), enemy " + FrtF(we) + ", stranger " + FrtF(ws) + "; friend on a home lot " + FrtF(wh)
                + played + "; score with Social at 0: friend " + FrtF(df) + ", stranger " + FrtF(ds) + ", an object with 100 Fun about " + FrtF(obj);
        }

        // The selected Sim as the one who would start: raised only with friendstalkhh. Her lot field is lent and put back; the
        // relationship goes with the test Sim. False = the scope is wrong.
        static bool FrtPlayedStarts(Sim friend, Lot park, Lot home, float party, out string text)
        {
            text = "";
            Sim she = PlumbBob.SelectedActor;
            if (she == null || !she.IsHuman || she.SocialComponent == null || she.BuffManager.HasElement(BuffNames.InnerBeauty)) { text = "; played Sim who starts: not tested"; return true; }
            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFrtAll);
            object was = at.GetValue(she), his = at.GetValue(friend);
            bool raise = (bool)FrtFix("ShortcutOn").Invoke(null, new object[] { "friendstalk" }) && (bool)FrtFix("ShortcutOn").Invoke(null, new object[] { "friendstalkhh" });
            float there, plain;
            try
            {
                Relationship r = FrtKnow(she, friend, LongTermRelationshipTypes.Friend);
                at.SetValue(she, home); at.SetValue(friend, home);
                plain = she.SocialComponent.SocializeWithMultiplier(friend, r);
                at.SetValue(she, park); at.SetValue(friend, park);
                there = she.SocialComponent.SocializeWithMultiplier(friend, r);
            }
            finally { at.SetValue(she, was); at.SetValue(friend, his); }
            text = "; played Sim who starts " + FrtF(there) + " (home lot " + FrtF(plain) + ", hh " + (raise ? "on" : "off") + ")";
            return Math.Abs(there - (raise && plain > 0f ? Math.Max(plain, party) : plain)) < 0.001f;
        }

        // How many of the talks go on at EA's "consider leaving"; a talk that went on once must end the next time.
        static int FrtGoOn(Sim a, Sim b, out int twice)
        {
            int n = 0;
            twice = 0;
            FieldInfo members = typeof(Conversation).GetField("mMembers", kFrtAll);
            for (int i = 0; i < kFrtTalks; i++)
            {
                Conversation t = (Conversation)Activator.CreateInstance(typeof(Conversation), true);
                List<Sim> l = (List<Sim>)members.GetValue(t);
                l.Add(a); l.Add(b);
                a.SocialComponent.Conversation = t; b.SocialComponent.Conversation = t;
                t.NumSocialsLeftInConversationBeforeSimsConsiderAutonomouslyLeaving = 0;
                string balloon = null;
                if (a.ShouldConsiderExitingConversation(ref balloon)) continue;
                n++;
                t.NumSocialsLeftInConversationBeforeSimsConsiderAutonomouslyLeaving = 0;
                if (!b.ShouldConsiderExitingConversation(ref balloon)) twice++;
            }
            a.SocialComponent.Conversation = null; b.SocialComponent.Conversation = null;
            return n;
        }

        static string FrtTalks(out bool control, out bool good, out bool bad)
        {
            Lot park = FrtLot(true);
            Sim me = FrtMake(CASAgeGenderFlags.Adult, park), friend = FrtMake(CASAgeGenderFlags.Adult, park), stranger = FrtMake(CASAgeGenderFlags.Adult, park);
            FrtKnow(me, friend, LongTermRelationshipTypes.Friend);
            int tf, ts, tn;
            int f = FrtGoOn(me, friend, out tf), s = FrtGoOn(me, stranger, out ts);
            // the same friends, but one has to go: a need in distress
            friend.Motives.SetValue(CommodityKind.Bladder, -100f);
            bool need = friend.Motives.MotiveInDistress != null;
            int n = need ? FrtGoOn(me, friend, out tn) : 0;
            control = tf == 0 && ts == 0 && n == 0 && s <= kFrtTalks / 4;
            good = f >= kFrtTalks / 2; bad = f == 0;
            return "talks that go on at the end of EA's count, of " + kFrtTalks + ": friends " + f + ", strangers " + s + ", friends of whom one has a need in distress " + (need ? n.ToString() : "not tested") + ", a second time " + (tf + ts);
        }

        // A guest who dislikes children and a child of another home; the visit is an empty situation of EA's class with this guest.
        static string FrtGuest(out bool control, out bool good, out bool bad)
        {
            Lot home = FrtLot(false);
            Sim me = FrtMake(CASAgeGenderFlags.Adult, home), child = FrtMake(CASAgeGenderFlags.Child, home), adult = FrtMake(CASAgeGenderFlags.Adult, home);
            if (!me.TraitManager.AddElement(TraitNames.DislikesChildren)) throw new McpException("setup: the trait did not take");
            SocialComponent sc = me.SocialComponent;
            float before = sc.SocializeWithMultiplier(child, null), guest, other;
            VisitSituation v = (VisitSituation)Activator.CreateInstance(typeof(VisitSituation), true);
            FieldInfo who = typeof(VisitSituation).GetField("mGuest", kFrtAll);
            who.SetValue(v, me);
            List<Situation> list = me.Autonomy.SituationComponent.Situations;
            list.Add(v);
            try
            {
                if (!VisitSituation.IsVisiting(me)) throw new McpException("setup: EA does not see the visit");
                guest = sc.SocializeWithMultiplier(child, null);
                other = sc.SocializeWithMultiplier(adult, null);
            }
            finally
            {
                list.Remove(v);
                who.SetValue(v, null);
                Situation.sAllSituations.Remove(v);
                try { v.Dispose(); } catch (Exception) { }
            }
            control = before == 0f && other > 0f;
            good = guest == 0f; bad = guest > 0f;
            return "weight of a strange child for a Sim who dislikes children: without a visit " + FrtF(before) + ", as a guest " + FrtF(guest) + "; of a grown-up as a guest " + FrtF(other);
        }

        static string FrtDiva(out bool control, out bool good, out bool bad)
        {
            FrtFix("FrtDivaSync").Invoke(null, null);  // the row follows the switch
            ActionData d = ActionData.Get("Request Compliment");
            if (d == null) throw new McpException("setup: no Request Compliment (Showtime not installed)");
            Lot park = FrtLot(true);
            Sim diva = FrtMake(CASAgeGenderFlags.Adult, park), other = FrtMake(CASAgeGenderFlags.Adult, park);
            if (!diva.TraitManager.AddElement(TraitNames.Diva)) throw new McpException("setup: the trait did not take");
            string free = FrtTest(d, diva, other, true), order = FrtTest(d, diva, other, false), plain = FrtTest(d, other, diva, true);
            control = order == "Pass" && plain != "Pass";
            good = free == "Pass"; bad = free == "Social_AD_UserDirectedOnly";
            return "EA's test of Request Compliment: a Diva's free will " + free + ", an order " + order + ", free will without the trait " + plain;
        }

        static string FrtTest(ActionData d, Sim a, Sim b, bool free)
        {
            Sims3.SimIFace.GreyedOutTooltipCallback why = null;
            return d.Test(a, b, free, null, ref why).ToString();
        }
    }
}
