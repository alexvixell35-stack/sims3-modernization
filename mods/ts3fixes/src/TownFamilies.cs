using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // youngfamily, falsefarewell (EA bug fixes), homelesskin, babyfit (better choices): tunings kYoungFamily, kFalseFarewell,
    // kHomelessKin, kBabyFit, all ON by default; docs/12387.
    //
    // youngfamily [verified, decompiled SplitHousehold.Execute]: story progression takes one grown-up out of a house and sets
    // his Partner to null when the partner stays; own children stay too. The relationship still says Spouse. Fix: partner and
    // own children under age leave with him and the family moves into a free house through EA's own "Move In Household (new)"
    // action. No free house, a pregnant member or nobody grown-up left behind: the action is not valid, so nobody moves. Runs
    // inside the hooks of splitpartner (HouseholdLogic.cs), which sit on the same two methods.
    //
    // falsefarewell [verified, decompiled Notifications.OnFamilyMovedOutOfHouse]: a family that only loses its house stays in
    // town, but the phone call says it moves to another town. Fix: that call is left out; the newspaper has the right text.
    //
    // homelesskin [verified, decompiled MoveInHousehold ctor]: the free house goes to a random homeless family. Now: to one of
    // those with friends or relatives living in a house in town, if there are any.
    //
    // babyfit [verified, decompiled AddSim ctor]: household and parents of a baby or adoption are random. Now: when EA's draw
    // is valid, a few more are made the same way and the couple that suits best is kept. An invalid draw stays invalid and the
    // weight of the action stays the same, so the number of babies is EA's.
    //
    // simler90's core replaces SplitHousehold.Execute, MoveInHousehold and AddSim: the installed bodies run in every case.
    //
    // Counters: [119171] youngfamily would (switch off), [119172] families moved, [119173] refused, nobody moved, [119174]
    // errors, [119175] moved but no house; [119181] falsefarewell would, [119182] calls left out, [119184] errors;
    // [119191] homelesskin would, [119192] picks with ties, [119193] nobody with ties (EA's pick), [119194] errors;
    // [119201] babyfit would, [119202] choices, [119203] another couple than EA's draw, [119204] errors.
    public static partial class Fixes
    {
        const int kYfmWould = 119171, kYfmMoved = 119172, kYfmRefused = 119173, kYfmErrors = 119174, kYfmHomeless = 119175;
        const int kFfwWould = 119181, kFfwDropped = 119182, kFfwErrors = 119184;
        const int kHmkWould = 119191, kHmkPicks = 119192, kHmkNone = 119193, kHmkErrors = 119194;
        const int kBftWould = 119201, kBftChoices = 119202, kBftOther = 119203, kBftErrors = 119204;
        const int kBftCandidates = 4;   // ours: EA's draw and up to three more valid ones
        const int kBftDraws = 8;        // ours: draws at most, with EA's
        const int kBftTrait = 2;        // ours: one parent's trait counts like two children
        const int kBftCrowded = 2;      // ours: no bed for the child counts like two children
        const BindingFlags kYfmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sYfmType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.SplitHousehold");  // own: the order of static fields across files is not fixed
        static readonly FieldInfo sYfmFrom = sYfmType == null ? null : sYfmType.GetField("mPrimaryHousehold", kYfmAll);
        static readonly FieldInfo sYfmTo = sYfmType == null ? null : sYfmType.GetField("mSecondaryHousehold", kYfmAll);
        static readonly Type sBftType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddSim");
        static readonly FieldInfo sBftHome = sBftType == null ? null : sBftType.GetField("mHouseholdId", kYfmAll);
        static readonly FieldInfo sBftMom = sBftType == null ? null : sBftType.GetField("mMom", kYfmAll);
        static readonly FieldInfo sBftDad = sBftType == null ? null : sBftType.GetField("mDad", kYfmAll);
        static readonly Type sFfwType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
        static int sFfwSwaps, sHmkSwaps, sBftSwaps;

        static void ApplyTownFamilies()
        {
            if (sFfwType == null) AppliedLog().Add("falsefarewell: Notifications not found");
            else if (Patch(sFfwType, "PlaceNotificationCall", null, typeof(FfwHook), "CallHook", "CallOrig")) sFfwSwaps++;
            if (Patch(typeof(StoryAction), "SelectRandomHousehold", null, typeof(HmkHook), "PickHook", "PickOrig")) sHmkSwaps++;
            Type factory = sBftType == null ? null : sBftType.GetNestedType("Factory", kYfmAll);
            if (factory == null || sBftHome == null || sBftMom == null || sBftDad == null) AppliedLog().Add("babyfit: AddSim members not found");
            else if (Patch(factory, "CreateAction", null, typeof(BftHook), "MakeHook", "MakeOrig")) sBftSwaps++;
        }

        // ---- youngfamily ----

        // Pure: does a child under age go with the leaving couple? Not when another parent of it stays in the house.
        internal static bool YfmChildGoes(bool underAge, bool ownChild, bool otherParentStays) { return underAge && ownChild && !otherParentStays; }

        // Pure: 0 = EA's move as it is, 1 = the family goes, 2 = nobody moves.
        internal static int YfmPlan(int followers, bool nearPlayed, bool pregnant, bool grownUpStays, bool homeFree)
        {
            if (followers == 0 || nearPlayed) return 0;
            return pregnant || !grownUpStays || !homeFree ? 2 : 1;
        }

        // Partner and own children under age in the same house.
        internal static List<SimDescription> YfmFollowers(Household house, SimDescription leaver)
        {
            List<SimDescription> l = new List<SimDescription>();
            SimDescription partner = leaver.Partner;
            if (partner == null || !partner.IsHuman || !house.Contains(partner)) partner = null;
            else l.Add(partner);
            foreach (SimDescription kid in house.SimDescriptions)
            {
                if (kid == leaver || kid == partner || !kid.TeenOrBelow || kid.Genealogy == null) continue;
                bool own = false, stays = false;
                foreach (Genealogy p in kid.Genealogy.Parents)
                {
                    SimDescription sd = p.SimDescription;
                    if (sd == null) continue;
                    if (sd == leaver || sd == partner) own = true;
                    else if (house.Contains(sd)) stays = true;
                }
                if (YfmChildGoes(true, own, stays)) l.Add(kid);
            }
            return l;
        }

        static bool YfmNearPlayed(SimDescription sd) { return sd.Household != null && sd.Household.IsActive || sd.Partner != null && sd.Partner.Household != null && sd.Partner.Household.IsActive; }

        // EA's own move-in action with a free house for the family, or null. IsValid also keeps EA's reserve of empty houses.
        static MoveInHousehold YfmHome(List<SimDescription> family)
        {
            MoveInHousehold m = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams("Move In Household (new)")) as MoveInHousehold;
            if (m == null) return null;
            SimUtils.HouseholdCreationSpec spec = new SimUtils.HouseholdCreationSpec();
            foreach (SimDescription sd in family) spec.Sims.Add(SimUtils.SimCreationSpec.MakeFromSimDescription(sd));
            m.PickLotForHousehold(spec);
            return m.IsValid() ? m : null;
        }

        internal class YfmMove { public int Plan; public Household House; public SimDescription Leaver; public List<SimDescription> Followers; public MoveInHousehold Home; }

        // What the switch does with this split; null = leave it to EA. Only looks.
        internal static YfmMove YfmLook(object action, bool count)
        {
            try
            {
                Household house = Household.Find((ulong)sSpHousehold.GetValue(action));
                SimDescription leaver = house == null ? null : house.FindMember((ulong)sSpLeaver.GetValue(action));
                if (leaver == null || house.IsActive || !leaver.YoungAdultOrAbove) return null;
                YfmMove m = new YfmMove();
                m.House = house; m.Leaver = leaver; m.Followers = YfmFollowers(house, leaver);
                if (m.Followers.Count == 0) return null;
                List<SimDescription> all = new List<SimDescription>(m.Followers);
                all.Add(leaver);
                bool near = false, pregnant = false, stays = false;
                foreach (SimDescription sd in all) { near |= YfmNearPlayed(sd); pregnant |= sd.IsPregnant; }
                if (near) return null;
                if (!ShortcutOn("youngfamily")) { if (count) PatchCounters()[kYfmWould]++; return null; }
                foreach (SimDescription sd in house.SimDescriptions) stays |= sd.YoungAdultOrAbove && !all.Contains(sd);
                if (!pregnant && stays) m.Home = YfmHome(all);
                m.Plan = YfmPlan(m.Followers.Count, false, pregnant, stays, m.Home != null);
                return m;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kYfmErrors]++; return null; }
        }

        // IsValid, after EA's yes: false = nobody moves. Also puts the family on the right side of EA's forecast.
        internal static bool YfmValid(object action)
        {
            YfmMove m = YfmLook(action, false);
            if (m == null) return true;
            if (m.Plan == 2) { PatchCounters()[kYfmRefused]++; return false; }
            try
            {
                SimUtils.HouseholdCreationSpec from = sYfmFrom == null ? null : sYfmFrom.GetValue(action) as SimUtils.HouseholdCreationSpec;
                SimUtils.HouseholdCreationSpec to = sYfmTo == null ? null : sYfmTo.GetValue(action) as SimUtils.HouseholdCreationSpec;
                if (from == null || to == null) return true;
                foreach (SimDescription sd in m.Followers)
                    foreach (SimUtils.SimCreationSpec s in from.Sims)
                        if (s.Age == sd.Age && s.Gender == sd.Gender && s.GivenName == sd.FirstName) { from.Sims.Remove(s); to.Sims.Add(s); break; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kYfmErrors]++; }
            return true;
        }

        // Before the installed Execute: the followers leave the old house first, so its partner cut finds nobody to cut.
        internal static void YfmLeave(YfmMove m) { foreach (SimDescription sd in m.Followers) m.House.Remove(sd); }

        // After it (also when it threw): the followers join the leaver, wherever he is now, and the family gets its house.
        internal static void YfmJoin(YfmMove m)
        {
            int[] c = PatchCounters();
            Household to = m.Leaver.Household ?? m.House;
            foreach (SimDescription sd in m.Followers)
            {
                try
                {
                    if (sd.Household == null) to.Add(sd);
                    Sim sim = sd.CreatedSim;
                    if (sim != null && to != m.House) VisitSituation.Create(sim, sim.LotCurrent);  // as EA does for the leaver
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kYfmErrors]++; }
            }
            if (to == m.House) return;
            try
            {
                m.Home.SetHouseholdId(to.HouseholdId);
                m.Home.Execute();  // the installed body: house, "moved", send home, newspaper
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kYfmErrors]++; }
            c[to.LotHome != null ? kYfmMoved : kYfmHomeless]++;
        }

        // ---- falsefarewell ----

        // Pure: EA's call for a family that lost its house has no text for a missed call; the one for a family that really
        // leaves town has.
        internal static bool FfwFalse(string answerKey, string missedKey) { return answerKey == "FamilyMovedAway:PhoneCall" && missedKey == null; }

        public class FfwHook
        {
            public static void CallHook(Household house, IMiniSimDescription sim, string answerKey, string missedKey)
            {
                if (FfwFalse(answerKey, missedKey))
                {
                    if (ShortcutOn("falsefarewell")) { PatchCounters()[kFfwDropped]++; return; }
                    PatchCounters()[kFfwWould]++;
                }
                CallOrig(house, sim, answerKey, missedKey);
            }
            public static void CallOrig(Household house, IMiniSimDescription sim, string answerKey, string missedKey) { } // the original
        }

        // ---- homelesskin ----

        static bool HmkLivesInTown(SimDescription sd, Household not)
        {
            return sd != null && sd.Household != null && sd.Household != not && !sd.Household.IsSpecialHousehold && sd.LotHome != null;
        }

        static bool HmkAny(List<Genealogy> l, Household not)
        {
            if (l != null) foreach (Genealogy g in l) if (g != null && HmkLivesInTown(g.SimDescription, not)) return true;
            return false;
        }

        // Does a member have a friend, lover, parent, child, sibling, grandparent or grandchild who lives in a house in town?
        internal static bool HmkTies(Household house)
        {
            foreach (SimDescription sd in house.SimDescriptions)
            {
                Genealogy g = sd.Genealogy;
                if (g != null)
                {
                    if (HmkAny(g.Parents, house) || HmkAny(g.Children, house) || HmkAny(g.GetSiblings(), house) || HmkAny(g.GetGrandchildren(), house)) return true;
                    foreach (Genealogy p in g.Parents) if (p != null && HmkAny(p.Parents, house)) return true;
                }
                Relationship[] rs = Relationship.GetRelationships(sd);
                if (rs != null)
                    foreach (Relationship r in rs)
                        if (r != null && r.AreFriendsOrRomantic() && HmkLivesInTown(r.GetOtherSimDescription(sd), house)) return true;
            }
            return false;
        }

        // Derives from StoryAction for its protected delegate type; `this` is the real action at run time.
        public class HmkHook : StoryAction
        {
            public HmkHook() : base(null) { }
            protected override bool IsMajorAction { get { return false; } }
            public override void UpdateDemographics(IEnumerable<Demographics.Demographic> demographics) { }
            public override void Execute() { }

            protected Household PickHook(HouseholdPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams)
            {
                object me = this;
                if (!(me is MoveInHousehold) || predicate == null) return PickOrig(predicate, actionParams);
                int[] c = PatchCounters();
                if (!ShortcutOn("homelesskin")) { c[kHmkWould]++; return PickOrig(predicate, actionParams); }
                try
                {
                    Household h = PickOrig(delegate (Household x) { return predicate(x) && HmkTies(x); }, actionParams);
                    if (h != null) { c[kHmkPicks]++; return h; }
                    c[kHmkNone]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHmkErrors]++; }
                return PickOrig(predicate, actionParams);
            }
            protected Household PickOrig(HouseholdPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // the original
        }

        // ---- babyfit ----

        // Pure: how well a child suits; higher is better.
        internal static int BftPoints(int familyOriented, int dislikesChildren, int children, bool crowded)
        {
            return (familyOriented - dislikesChildren) * kBftTrait - children - (crowded ? kBftCrowded : 0);
        }

        internal static int BftScore(object action)
        {
            Household house = Household.Find((ulong)sBftHome.GetValue(action));
            int likes = 0, dislikes = 0, children = 0;
            foreach (FieldInfo f in new FieldInfo[] { sBftMom, sBftDad })
            {
                SimDescription sd = SimDescription.Find((ulong)f.GetValue(action));
                if (sd == null) continue;
                if (sd.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.FamilyOriented)) likes++;
                if (sd.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.DislikesChildren)) dislikes++;
                if (sd.Genealogy != null) children = Math.Max(children, sd.Genealogy.Children.Count);
            }
            Lot home = house == null ? null : house.LotHome;
            return BftPoints(likes, dislikes, children, home == null || !home.CanSupportPopulation(house.NumActorMembersCountingPregnancy + 1));
        }

        public class BftHook
        {
            public StoryAction MakeHook(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning)
            {
                StoryAction first = MakeOrig(actionParams, tuning);
                int[] c = PatchCounters();
                try
                {
                    if (first == null || !first.IsValid()) return first;  // EA would have had no baby here either
                    if (!ShortcutOn("babyfit")) { c[kBftWould]++; return first; }
                    float weight = first.Multiplier();
                    StoryAction best = first;
                    int top = BftScore(first);
                    for (int draws = 1, valid = 1; draws < kBftDraws && valid < kBftCandidates; draws++)
                    {
                        StoryAction a = MakeOrig(actionParams, tuning);
                        if (a == null || !a.IsValid() || a.Multiplier() != weight) continue;
                        valid++;
                        int s = BftScore(a);
                        if (s > top) { top = s; best = a; }
                    }
                    c[kBftChoices]++;
                    if (best != first) c[kBftOther]++;
                    return best;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBftErrors]++; return first; }
            }
            public StoryAction MakeOrig(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning) { return null; } // the original
        }
    }
}
