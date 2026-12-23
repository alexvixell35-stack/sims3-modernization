using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two single NPCs who are strangers get a new relationship; undo takes it away again. The midnight fade is EA's own
    // (Relationship.DecayAll), run for this pair only.
    public static partial class Handlers
    {
        static void RegisterForceFriendFade()
        {
            Dispatcher.Register("lostfriendreal_force", delegate (Args a) { return GfdRun(a, 0); });
            Dispatcher.Register("oldfriendbest_force", delegate (Args a) { return GfdRun(a, 1); });
            Dispatcher.Register("bestfriendwish_force", delegate (Args a) { return GfdRun(a, 2); });
            Dispatcher.Register("oldfriendtopic_force", delegate (Args a) { return GfdRun(a, 3); });
            Dispatcher.Register("coparentkeep_force", delegate (Args a) { return GfdRun(a, 4); });
            Dispatcher.Register("inlawkeep_force", delegate (Args a) { return GfdRun(a, 5); });
            Dispatcher.Register("oldflirtgone_force", delegate (Args a) { return GfdRun(a, 6); });
            Dispatcher.Register("genieloveend_force", delegate (Args a) { return GfdRun(a, 7); });
        }

        static readonly string[] kGfdSwitch = { "lostfriendreal", "oldfriendbest", "bestfriendwish", "oldfriendtopic", "coparentkeep", "inlawkeep", "oldflirtgone", "genieloveend" };
        static readonly int[] kGfdWould = { 107000, 107003, 107006, 107009, 107012, 107015, 107018, 107021 };
        const BindingFlags kGfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGfdBase;
        static bool sGfdSet;
        delegate void GfdVoidFn();
        static object GfdGet(object o, Type t, string f) { return t.GetField(f, kGfdAll).GetValue(o); }
        static void GfdSet(object o, Type t, string f, object v) { t.GetField(f, kGfdAll).SetValue(o, v); }
        // By the parameters of the delegate: a social's Definition has a second, inherited Test with other ones, and calling that one ends the game.
        // EA's own test of "Reminisce about ...". "GoodOldDays" needs nothing but two Sims who can talk: the control.
        static bool GfdReminisce(Sim a, Sim target, string what)
        {
            Type topic = typeof(Sim.ReminiseAbout).GetNestedType("Definition", kGfdAll);
            object def = Activator.CreateInstance(topic, true);
            FieldInfo about = topic.GetField("Rambling", kGfdAll);
            about.SetValue(def, Enum.Parse(about.FieldType, what));
            GreyedOutTooltipCallback tip = null;
            return ((GfdTestFn)GfdFn(typeof(GfdTestFn), def, topic, "Test"))(a, target, false, ref tip);
        }
        static bool GfdTalks(Sim a, Sim target) { return a != null && target != null && GfdReminisce(a, target, "GoodOldDays"); }

        static Delegate GfdFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kGfdAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }

        static SimDescription sGfdA, sGfdB, sGfdC;
        static Relationship sGfdRel;
        static bool sGfdBug;
        static string sGfdWhat;
        delegate void GfdUndoFn();
        static readonly List<GfdUndoFn> sGfdBack = new List<GfdUndoFn>();

        // Strangers from different homes in the world, NPCs, single, no job in common; a new relationship, taken away by undo.
        static void GfdPair(bool withThird)
        {
            List<Sim> met = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.SimDescription.IsValidDescription
                    && s.Household != null && s.SimDescription.Partner == null && s.SimDescription.Genealogy != null && s.SimDescription.Genealogy.Spouse == null && !s.HasTrait(TraitNames.LongDistanceFriend) && !s.HasTrait(TraitNames.BroodingTrait)) met.Add(s);
            for (int i = 0; i < met.Count && sGfdRel == null; i++)
                for (int j = 0; j < met.Count && sGfdRel == null; j++)
                {
                    SimDescription a = met[i].SimDescription, b = met[j].SimDescription;
                    if (i == j || a.Household == b.Household || a.Age != b.Age || Relationship.Get(a, b, false) != null || a.Genealogy.IsBloodRelated(b.Genealogy) || Sims3.Gameplay.Careers.Occupation.HaveWorkingRelation(a, b)) continue;
                    sGfdA = a; sGfdB = b;
                    if (withThird)
                    {
                        sGfdC = null;
                        foreach (Sim s in met) if (s.SimDescription != a && s.SimDescription != b && s.Household != a.Household && s.Household != b.Household) sGfdC = s.SimDescription;
                        if (sGfdC == null) throw new McpException("no third NPC");
                    }
                    sGfdRel = Relationship.Get(a, b, true);
                }
            if (sGfdRel == null) throw new McpException("no two single NPCs who are strangers");
        }

        static void GfdStarted(float days) { GfdSet(sGfdRel.LTR, typeof(LongTermRelationship), "mWhenStateStarted", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, days)); }

        // EA's midnight fade for this pair only: for the length of the call the town's list of relationships holds just this one.
        static void GfdFade()
        {
            Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> all = Relationship.sAllRelationships, one = new Dictionary<SimDescription, Dictionary<SimDescription, Relationship>>();
            one[sGfdA] = new Dictionary<SimDescription, Relationship>(); one[sGfdB] = new Dictionary<SimDescription, Relationship>();
            one[sGfdA][sGfdB] = sGfdRel; one[sGfdB][sGfdA] = sGfdRel;
            Relationship.sAllRelationships = one;
            try { Relationship.DecayAll(); sGfdKept = one[sGfdA].ContainsKey(sGfdB); }
            finally { Relationship.sAllRelationships = all; }
        }
        static bool sGfdKept;

        delegate Sims3.Gameplay.DynamicChallenges.ChallengeFeedbackResult GfdWishFn(Event e, Sims3.Gameplay.DynamicChallenges.ChallengeNode node, Sim owner);
        delegate bool GfdTestFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static object GfdRun(Args a, int part)
        {
            RequireLive();
            string sw = kGfdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GfdUndo(); sGfdSet = true; GfdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGfdSet; GfdUndo(); return r; }
            if (!sGfdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 107023) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGfdBase = (int[])c.Clone(); GfdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGfdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGfdWould[part];
            int would = c[ws] - sGfdBase[ws], fixd = c[ws + 1] - sGfdBase[ws + 1], err = c[ws + 2] - sGfdBase[ws + 2];
            bool bug;
            string detail = GfdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GfdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kGfdSwitch[part];
            switch (sw)
            {
                case "lostfriendreal":
                {
                    GfdPair(false);
                    sGfdRel.LTR.SetLiking(40.0005f);  // two NPCs fade by a thousandth of the usual step
                    GfdStarted(5f);
                    if (!sGfdRel.AreFriends()) throw new McpException("the pair is " + sGfdRel.LTR.CurrentLTR + ", not friends");
                    r["pair"] = sGfdRel.LTR.ToString();
                    break;
                }
                case "oldfriendbest":
                {
                    GfdPair(false);
                    sGfdRel.LTR.SetLiking(50f);
                    GfdStarted(15f);
                    r["pair"] = sGfdRel.LTR.ToString();
                    break;
                }
                case "bestfriendwish":
                {
                    GfdPair(false);
                    sGfdRel.LTR.SetLiking(85f);
                    sGfdRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.BFF);
                    if (sGfdRel.LTR.CurrentLTR != LongTermRelationshipTypes.BestFriendsForever) throw new McpException("the pair is " + sGfdRel.LTR.CurrentLTR);
                    r["pair"] = sGfdRel.LTR.ToString();
                    break;
                }
                case "oldfriendtopic":
                {
                    GfdPair(false);
                    foreach (Relationship q in Relationship.Get(sGfdA)) if (q != sGfdRel && q.LTR.CurrentLTR == LongTermRelationshipTypes.OldFriend) throw new McpException("this NPC has an old friend already, run setup again later");
                    sGfdRel.LTR.SetLiking(85f);
                    GfdStarted(15f);
                    GfdSet(sGfdRel.LTR, typeof(LongTermRelationship), "mCurrentLtr", LongTermRelationshipTypes.BestFriend);
                    Sim listener = null;
                    foreach (Sim s in sGfdA.Household.Sims) if (s.SimDescription != sGfdA && s.IsHuman && s.SimDescription.TeenOrAbove && GfdTalks(sGfdA.CreatedSim, s)) listener = s;
                    if (listener == null && GfdTalks(sGfdA.CreatedSim, sGfdB.CreatedSim)) listener = sGfdB.CreatedSim;
                    if (listener == null) throw new McpException("setup: EA offers this NPC no reminiscing at all now (posture, service or greeting), run setup again later");
                    sGfdC = listener.SimDescription;
                    r["listener"] = listener.FullName;
                    break;
                }
                case "coparentkeep":
                {
                    GfdPair(true);
                    sGfdRel.LTR.SetLiking(0f);
                    GfdStarted(5f);
                    GfdSet(sGfdRel, typeof(Relationship), "mWhenStartedBeingZero", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 4f));
                    Genealogy child = sGfdC.Genealogy, one = sGfdA.Genealogy, two = sGfdB.Genealogy;  // for the test both have this child
                    one.Children.Add(child); two.Children.Add(child);
                    sGfdBack.Add(delegate { one.Children.Remove(child); two.Children.Remove(child); });
                    break;
                }
                case "inlawkeep":
                {
                    GfdPair(true);
                    sGfdRel.LTR.SetLiking(0f);
                    GfdStarted(5f);
                    GfdSet(sGfdRel, typeof(Relationship), "mWhenStartedBeingZero", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 4f));
                    Genealogy husband = sGfdA.Genealogy, mother = sGfdB.Genealogy, wife = sGfdC.Genealogy;  // for the test: A is married to C, and B is the mother of C
                    object type = GfdGet(husband, typeof(Genealogy), "mPartnerType");
                    GfdSet(husband, typeof(Genealogy), "mSpouse", wife);
                    GfdSet(husband, typeof(Genealogy), "mPartnerType", Enum.Parse(type.GetType(), "Marriage"));
                    System.Collections.IList parents = (System.Collections.IList)GfdGet(wife, typeof(Genealogy), "mNaturalParents");
                    parents.Add(mother);
                    sGfdBack.Add(delegate { parents.Remove(mother); GfdSet(husband, typeof(Genealogy), "mSpouse", null); GfdSet(husband, typeof(Genealogy), "mPartnerType", type); });
                    break;
                }
                case "oldflirtgone":
                {
                    GfdPair(false);
                    sGfdRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic);
                    sGfdRel.LTR.SetLiking(0.001f);
                    GfdStarted(5f);
                    r["pair"] = sGfdRel.LTR.ToString();
                    break;
                }
                case "genieloveend":
                {
                    GfdPair(false);
                    sGfdRel.LTR.SetLiking(-100f);
                    GfdSet(sGfdRel, typeof(Relationship), "mIsGenieWishRelationship", true);
                    GfdStarted(5f);
                    r["pair"] = sGfdRel.LTR.ToString();
                    break;
                }
            }
        }

        static void GfdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kGfdSwitch[part];
            switch (sw)
            {
                case "lostfriendreal":
                {
                    GfdFade();
                    bool lost = sGfdRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HaveLostFriendship);
                    LongTermRelationshipTypes at40 = sGfdRel.LTR.CurrentLTR;
                    sGfdRel.LTR.SetLiking(10f);  // the same friendship falls apart
                    bool sad = sGfdB.CreatedSim.BuffManager.HasElement(BuffNames.LostAFriend);
                    sGfdBug = lost && !sad;
                    sGfdWhat = "below 40: " + at40 + ", counted as lost " + lost + "; at 10: " + sGfdRel.LTR.CurrentLTR + ", Lost a Friend " + sad;
                    break;
                }
                case "oldfriendbest":
                {
                    sGfdRel.LTR.SetLiking(85f);
                    bool best = sGfdRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HaveBeenBestFriends);
                    sGfdBug = sGfdRel.LTR.CurrentLTR == LongTermRelationshipTypes.OldFriend;
                    sGfdWhat = "friends for 15 days, liking 85: " + sGfdRel.LTR.CurrentLTR + ", counted as best friends " + best;
                    break;
                }
                case "bestfriendwish":
                {
                    WeddingParty party = (WeddingParty)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(WeddingParty));
                    GfdWishFn f = (GfdWishFn)GfdFn(typeof(GfdWishFn), null, typeof(Sims3.Gameplay.Objects.ChallengeDelegates.ChallengeDelegateFunctions), "InviteBestFriendToWeddingPartyFeedbackFunction");
                    bool counts = f(new PartyEvent(EventTypeId.kInvitedSimToParty, sGfdA.CreatedSim, sGfdB, party), null, sGfdA.CreatedSim).Result;
                    sGfdBug = !counts;
                    sGfdWhat = "a best friend forever is invited to the wedding, the wish to invite a best friend counts it " + counts;
                    break;
                }
                case "oldfriendtopic":
                {
                    if (!GfdTalks(sGfdA.CreatedSim, sGfdC.CreatedSim)) throw new McpException("setup: EA offers no reminiscing at all any more (posture, service or greeting), run again");
                    bool offered = GfdReminisce(sGfdA.CreatedSim, sGfdC.CreatedSim, "OldFriends");
                    sGfdBug = !offered;
                    sGfdWhat = "best friends for 15 days, the topic old friends is offered " + offered + ", state afterwards " + sGfdRel.LTR.CurrentLTR;
                    break;
                }
                case "coparentkeep":
                {
                    GfdFade();
                    sGfdBug = !sGfdKept;
                    sGfdWhat = "parents of one child, liking 0 for four days: still in the list " + sGfdKept;
                    break;
                }
                case "inlawkeep":
                {
                    GfdFade();
                    sGfdBug = !sGfdKept;
                    sGfdWhat = "mother-in-law, liking 0 for four days: still in the list " + sGfdKept;
                    break;
                }
                case "oldflirtgone":
                {
                    GfdFade();
                    float faded = sGfdRel.LTR.Liking;
                    sGfdRel.LTR.UpdateLiking(5f);  // years later: one friendly talk
                    sGfdBug = sGfdRel.AreRomantic() || sGfdRel.LTR.CurrentLTR == LongTermRelationshipTypes.RomanticInterest;
                    sGfdWhat = "a flirt faded to " + faded + ", then a friendly talk: " + sGfdRel.LTR.CurrentLTR;
                    break;
                }
                case "genieloveend":
                {
                    GfdFade();
                    bool mark = (bool)GfdGet(sGfdRel, typeof(Relationship), "mIsGenieWishRelationship");
                    sGfdBug = sGfdRel.LTR.Liking == -100f;
                    sGfdWhat = "a wish for love that ended in hate, liking after a night " + sGfdRel.LTR.Liking.ToString("0.000") + ", the mark is still there " + mark;
                    break;
                }
            }
        }

        static string GfdRead(int part, out bool bug)
        {
            bug = sGfdBug;
            return sGfdWhat;
        }

        static void GfdUndo()
        {
            for (int i = sGfdBack.Count - 1; i >= 0; i--) sGfdBack[i]();
            sGfdBack.Clear();
            if (sGfdRel != null)
            {
                foreach (SimDescription d in new SimDescription[] { sGfdA, sGfdB })
                    if (d.CreatedSim != null)
                        foreach (BuffNames n in new BuffNames[] { BuffNames.LostAFriend, BuffNames.NewFriend, BuffNames.Betrayed, BuffNames.HeartBroken, BuffNames.FirstRomance }) d.CreatedSim.BuffManager.RemoveElement(n);
                Relationship.RemoveRelationship(sGfdRel);
            }
            sGfdRel = null; sGfdA = null; sGfdB = null; sGfdC = null; sGfdWhat = null; sGfdBug = false;
            sGfdSet = false; sGfdBase = null;
        }
    }
}
