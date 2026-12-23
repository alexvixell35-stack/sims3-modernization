using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.UI.Hud;
using Sims3.UI.OnlineDating;

namespace Ts3Fixes
{
    // The people around the player are chosen with sense (docs/12388). Four switches, ON by default. EA draws them blindly; that is no
    // fault, so all four go beyond EA. Counters are would / fixed / errors.
    //
    //   bossrank      [119211-119213] a new boss is a colleague of higher level than the Sim, if there is one
    //   datingfit     [119214-119216] online dating shows singles first, and those who fit by EA's attraction score more often
    //   welcomefit    [119217-119219] friendly neighbours come with the welcome wagon, grumpy ones, loners and those who dislike the family last
    //   occultreason  [119220-119222] story progression turns fans of the supernatural and friends of the kind first, skeptics last
    //
    // The installed body (EA's or simler90's core) always runs and does the work; we only narrow what it can draw from. Nothing is saved.
    public static partial class Fixes
    {
        const int kTroBoss = 119211, kTroDates = 119214, kTroWagon = 119217, kTroOccult = 119220;
        const int kTroDraw = 3;     // our number: datingfit lets EA draw this many times the Sims it needs, the list is chosen from them
        const float kTroLess = 4f;  // our number: a taken Sim, and one who does not fit by gender preference, is this much less likely each
        const BindingFlags kTroAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sTroRecord = typeof(OnlineDatingManager).GetNestedType("OnlineDatingRecord", kTroAll), sTroPrepare = typeof(WelcomeWagonSituation).GetNestedType("Prepare", kTroAll);
        static readonly FieldInfo sTroMatches = TroField(sTroRecord, "mPossibleMatches"), sTroSeeker = TroField(sTroRecord, "mOwnerSimDescription"),
            sTroBase = TroField(typeof(Relationship), "kBaseRandomAttraction"), sTroTrait = TroField(typeof(Relationship), "kTraitModifier"), sTroSign = TroField(typeof(Relationship), "kMatchingSignsBonus"),
            sTroMin = TroField(typeof(WelcomeWagonSituation), "kMinumumNumberOfWagoners"), sTroMax = TroField(typeof(WelcomeWagonSituation), "kMaximumNumberOfWagoners"),
            sTroRadius = TroField(typeof(WelcomeWagonSituation), "kMaximumNeighborRadius"), sTroStars = TroField(typeof(WelcomeWagonSituation), "kMaximumCelebrityLevel");
        static List<Sim> sTroStay;  // welcomefit: who stays at home; set only while the installed Prepare.Init runs

        static FieldInfo TroField(Type t, string name) { return t == null ? null : t.GetField(name, kTroAll); }

        static void ApplyTownRoles()
        {
            Patch(typeof(Career), "ChooseBoss", Type.EmptyTypes, typeof(TroBossHook), "BossHook", "BossOrig");
            if (sTroMatches != null && sTroSeeker != null && sTroBase != null && sTroTrait != null && sTroSign != null)
                Patch(sTroRecord, "PopulateMatches", Type.EmptyTypes, typeof(TroDateHook), "DateHook", "DateOrig");
            else AppliedLog().Add("datingfit: a member of OnlineDatingRecord or Relationship was not found");
            if (sTroPrepare != null && sTroMin != null && sTroMax != null && sTroRadius != null && sTroStars != null)
            {
                Patch(sTroPrepare, "Init", new Type[] { typeof(WelcomeWagonSituation) }, typeof(TroWagonHook), "InitHook", "InitOrig");
                Patch(typeof(Sim), "get_IsSimInSituationWhichRulesOutMetaAutonomy", Type.EmptyTypes, typeof(TroStayHook), "StayHook", "StayOrig");
            }
            else AppliedLog().Add("welcomefit: a member of WelcomeWagonSituation was not found");
            TroPickHook.Install();
        }

        static bool TroOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            if (!on) PatchCounters()[would]++;
            return on;
        }

        // ---- bossrank ----------------------------------------------------------------------------------------------------

        // The installed body takes the former boss first, if he still works there. The chosen colleague is put in that place, and the body
        // does the rest. Nobody chosen: the body runs as it is. That also holds when there is a real former boss: he is kept.
        public abstract class TroBossHook : Career
        {
            public void BossHook()
            {
                SimDescription up = null, was = FormerBoss;
                try
                {
                    if (!Works(was))
                    {
                        up = Higher();
                        if (up != null && !TroOn("bossrank", kTroBoss)) up = null;
                    }
                }
                catch (Exception) { up = null; PatchCounters()[kTroBoss + 2]++; }
                if (up == null) { BossOrig(); return; }
                bool mate = Coworkers.Contains(up);
                if (mate) RemoveCoworker(up);
                FormerBoss = up;
                try { BossOrig(); }
                finally { FormerBoss = was; }
                if (mate) AddCoworker();  // as EA does when it makes a co-worker the boss
                PatchCounters()[Boss == up ? kTroBoss + 1 : kTroBoss + 2]++;
            }
            public void BossOrig() { }

            // EA's own test for the former boss
            bool Works(SimDescription d)
            {
                if (d == null || !d.IsValidDescription || d.IsGhost && !d.IsPlayableGhost || d.CareerManager == null) return false;
                Career c = d.CareerManager.OccupationAsCareer;
                return c != null && c.CareerLoc == CareerLoc;
            }

            // Any of them, as EA draws. A co-worker of the Sim only when there is no other, because EA too looks at the others first.
            SimDescription Higher()
            {
                if (CareerLoc == null || CurLevel == null) return null;
                List<SimDescription> others = new List<SimDescription>(), mates = new List<SimDescription>();
                foreach (SimDescription d in CareerLoc.Workers)
                    if (d != OwnerDescription && Works(d) && d.Household != OwnerDescription.Household && d.CareerManager.OccupationAsCareer.Level > Level)
                        (Coworkers.Contains(d) ? mates : others).Add(d);
                if (others.Count == 0) others = mates;
                return others.Count == 0 ? null : RandomUtil.GetRandomObjectFromList(others);
            }
        }

        // ---- datingfit ---------------------------------------------------------------------------------------------------

        // The installed body draws more Sims than it needs, by all its own rules; EA's number of them stays. No Relationship is made: its
        // constructor would enter it with both Sims, and EA's calculation shows notices.
        public class TroDateHook
        {
            public void DateHook()
            {
                object self = this;
                SimDescription me = sTroSeeker.GetValue(self) as SimDescription;
                List<IDatingProfile> l = sTroMatches.GetValue(self) as List<IDatingProfile>;
                int[] k = OnlineDatingManager.kMinMaxPossibleMatches;
                if (me == null || l == null || k == null || k.Length < 2 || !TroOn("datingfit", kTroDates)) { DateOrig(); return; }
                int low = k[0], high = k[1], before = l.Count, want = RandomUtil.GetInt(low, high);
                k[0] = k[1] = want * kTroDraw;
                try
                {
                    // A resident who is out of the world stops the installed body in the middle. Drawing more makes that likelier, so it is
                    // asked again; what is there by then is enough. With nothing there it fails as without us.
                    for (int i = 0; i < 5; i++)
                    {
                        try { DateOrig(); break; }
                        catch (NullReferenceException) { if (i == 4 && l.Count == before) throw; if (l.Count >= want) break; }
                    }
                }
                finally { k[0] = low; k[1] = high; }
                try
                {
                    l = sTroMatches.GetValue(self) as List<IDatingProfile>;
                    TroChoose(me, l, before, Math.Max(1, want - before));
                    PatchCounters()[kTroDates + 1]++;
                }
                catch (Exception)
                {
                    PatchCounters()[kTroDates + 2]++;
                    if (l != null && l.Count > want) l.RemoveRange(want, l.Count - want);
                }
            }
            public void DateOrig() { }
        }

        // Keeps n of the entries from index "from" on, drawn by weight, singles in front.
        static void TroChoose(SimDescription me, List<IDatingProfile> l, int from, int n)
        {
            List<IDatingProfile> pool = l.GetRange(from, l.Count - from), taken = new List<IDatingProfile>(), single = new List<IDatingProfile>();
            List<float> weight = new List<float>();
            float sum = 0f;
            foreach (IDatingProfile p in pool) { float w = TroWeight(me, SimDescription.Find(p.OwnerId)); weight.Add(w); sum += w; }
            for (; n > 0 && pool.Count > 0; n--)
            {
                float at = RandomUtil.GetFloat(0f, sum);
                int i = 0;
                while (i < pool.Count - 1 && at >= weight[i]) at -= weight[i++];
                SimDescription d = SimDescription.Find(pool[i].OwnerId);
                (d != null && d.Partner != null ? taken : single).Add(pool[i]);
                sum -= weight[i];
                pool.RemoveAt(i);
                weight.RemoveAt(i);
            }
            l.RemoveRange(from, l.Count - from);
            l.AddRange(single);
            l.AddRange(taken);
        }

        static float TroWeight(SimDescription me, SimDescription d)
        {
            if (d == null) return 1f;
            float w = Math.Max(1f, TroScore(me, d));
            if (d.Partner != null) w /= kTroLess;
            if (!me.CheckAutonomousGenderPreference(d)) w /= kTroLess;
            return w;
        }

        // EA's score where the two have one. Two who never met have none yet: then the parts of EA's score that depend on the pair, traits
        // and star sign with EA's values, on top of the middle of EA's random start.
        static float TroScore(SimDescription me, SimDescription d)
        {
            Relationship r = Relationship.Get(me, d, false);
            if (r != null && !float.IsInfinity(r.AttractionScore)) return r.AttractionScore;
            float[] start = (float[])sTroBase.GetValue(null);
            float trait = (float)sTroTrait.GetValue(null), s = (start[0] + start[1]) / 2f;
            foreach (Trait a in me.TraitManager.List)
                foreach (Trait b in d.TraitManager.List)
                    if (a.TraitGuid == b.TraitGuid) s += trait;
                    else if (TraitManager.DoTraitsConflict(a.Guid, b.Guid)) s -= trait;
            return me.Zodiac == d.Zodiac ? s + (float)sTroSign.GetValue(null) : s;
        }

        // ---- welcomefit --------------------------------------------------------------------------------------------------

        // The installed body draws the neighbours and sends them off in one go. So the number is drawn here with EA's limits, that many are
        // chosen, and while the body runs all others count as busy. Both limits are put back right after.
        public class TroWagonHook
        {
            public void InitHook(WelcomeWagonSituation parent)
            {
                object min = null, max = null;
                bool fit = false;
                try
                {
                    min = sTroMin.GetValue(null);
                    max = sTroMax.GetValue(null);
                    int n = RandomUtil.GetInt((int)min, (int)max);
                    List<Sim> pool = TroNeighbours(parent.Lot);
                    if (n > 0 && pool.Count > n && TroMixed(pool, parent.Lot.Household) && TroOn("welcomefit", kTroWagon))
                    {
                        fit = true;
                        int come = n;
                        for (int rank = 0; rank < 3 && n > 0; rank++)
                        {
                            List<Sim> same = new List<Sim>();
                            foreach (Sim s in pool) if (TroRank(s, parent.Lot.Household) == rank) same.Add(s);
                            for (; n > 0 && same.Count > 0; n--)
                            {
                                Sim s = RandomUtil.GetRandomObjectFromList(same);
                                same.Remove(s);
                                pool.Remove(s);
                            }
                        }
                        sTroMin.SetValue(null, come);
                        sTroMax.SetValue(null, come);
                        sTroStay = pool;
                    }
                }
                catch (Exception) { fit = false; sTroStay = null; PatchCounters()[kTroWagon + 2]++; }
                try { InitOrig(parent); if (fit) PatchCounters()[kTroWagon + 1]++; }
                finally
                {
                    sTroStay = null;
                    if (min != null && max != null) { sTroMin.SetValue(null, min); sTroMax.SetValue(null, max); }
                }
            }
            public void InitOrig(WelcomeWagonSituation parent) { }
        }

        public abstract class TroStayHook : Sim
        {
            public bool StayHook()
            {
                List<Sim> stay = sTroStay;
                return stay != null && stay.Contains(this) || StayOrig();
            }
            public bool StayOrig() { return false; }
        }

        // The Sims EA draws from, by its own conditions.
        static List<Sim> TroNeighbours(Lot home)
        {
            List<Sim> l = new List<Sim>();
            int stars = (int)sTroStars.GetValue(null);
            foreach (Lot lot in LotManager.LotsWithinRadialRange(home.PositionXZ, (float)sTroRadius.GetValue(null)))
            {
                if (!lot.IsResidentialLot || lot.Household == null || lot.IsPlayerHomeLot || lot.IsActive) continue;
                foreach (Sim s in lot.Household.Sims)
                    if (s.SimDescription.YoungAdultOrAbove && s.IsAtHome && !s.IsSimInSituationWhichRulesOutMetaAutonomy && s.SimDescription.CelebrityLevel <= stars) l.Add(s);
            }
            return l;
        }

        // 0 friendly, 1 anybody, 2 last: grumpy, a loner, or somebody of the family is disliked
        static int TroRank(Sim s, Household family)
        {
            if (s.HasTrait(TraitNames.Grumpy) || s.HasTrait(TraitNames.Loner)) return 2;
            if (family != null)
                foreach (SimDescription d in family.SimDescriptions)
                {
                    Relationship r = Relationship.Get(s.SimDescription, d, false);
                    if (r != null && r.LTR.Liking < 0f) return 2;
                }
            return s.HasTrait(TraitNames.Friendly) ? 0 : 1;
        }

        static bool TroMixed(List<Sim> pool, Household family)
        {
            int first = TroRank(pool[0], family);
            foreach (Sim s in pool) if (TroRank(s, family) != first) return true;
            return false;
        }

        // ---- occultreason ------------------------------------------------------------------------------------------------

        // The five "Increase ... Population" actions ask this one method for a resident. The installed body is asked for the best group
        // first, then for the next. The last question is EA's own, so somebody is found whenever EA finds somebody.
        public abstract class TroPickHook : StoryAction
        {
            protected TroPickHook() : base(null) { }

            internal static void Install()
            {
                Patch(typeof(StoryAction), "SelectRandomSimDescription", new Type[] { typeof(SimDescriptionPredicate), typeof(StoryProgressionService.StoryActionCreationParams), typeof(bool) },
                    typeof(TroPickHook), "PickHook", "PickOrig");
            }

            protected SimDescription PickHook(SimDescriptionPredicate can, StoryProgressionService.StoryActionCreationParams p, bool all)
            {
                OccultTypes kind = OccultTypes.None;
                try { kind = TroKind(GetType().Name); }
                catch (Exception) { PatchCounters()[kTroOccult + 2]++; }
                if (kind == OccultTypes.None || can == null) return PickOrig(can, p, all);
                if (!ShortcutOn("occultreason"))
                {
                    SimDescription d = PickOrig(can, p, all);
                    if (d != null) PatchCounters()[kTroOccult]++;
                    return d;
                }
                for (int rank = 0; rank < 2; rank++)
                {
                    int now = rank;
                    SimDescription d = PickOrig(delegate(SimDescription s) { return can(s) && TroReason(s, kind) <= now; }, p, all);
                    if (d != null) { PatchCounters()[kTroOccult + 1]++; return d; }
                }
                return PickOrig(can, p, all);
            }
            protected SimDescription PickOrig(SimDescriptionPredicate can, StoryProgressionService.StoryActionCreationParams p, bool all) { return null; }
        }

        static OccultTypes TroKind(string action)
        {
            switch (action)
            {
                case "AddVampires": return OccultTypes.Vampire;
                case "AddWerewolves": return OccultTypes.Werewolf;
                case "AddWitches": return OccultTypes.Witch;
                case "AddFairies": return OccultTypes.Fairy;
                case "AddMermaids": return OccultTypes.Mermaid;
                default: return OccultTypes.None;
            }
        }

        // 0 has a reason, 1 has none, 2 does not believe in it
        static int TroReason(SimDescription d, OccultTypes kind)
        {
            try
            {
                if (d.TraitManager.HasElement(TraitNames.SupernaturalSkeptic)) return 2;
                if (d.TraitManager.HasElement(TraitNames.SupernaturalFanTrait) || TroIs(d.Partner, kind)) return 0;
                foreach (Relationship r in Relationship.GetRelationships(d))
                    if (r.AreFriends() && TroIs(r.GetOtherSimDescription(d), kind)) return 0;
            }
            catch (Exception) { PatchCounters()[kTroOccult + 2]++; }
            return 1;
        }

        static bool TroIs(SimDescription d, OccultTypes kind) { return d != null && d.OccultManager != null && d.OccultManager.HasOccultType(kind); }

        // ---- harness checks: "run" the hooks, "result" the counters (also to ts3native.log) -------------------------------

        public static object BossrankCheck(string what) { return TroCheck("bossrank", what, kTroBoss, typeof(TroBossHook)); }
        public static object DatingfitCheck(string what) { return TroCheck("datingfit", what, kTroDates, typeof(TroDateHook)); }
        public static object WelcomefitCheck(string what) { return TroCheck("welcomefit", what, kTroWagon, typeof(TroWagonHook), typeof(TroStayHook)); }
        public static object OccultreasonCheck(string what) { return TroCheck("occultreason", what, kTroOccult, typeof(TroPickHook)); }

        static object TroCheck(string sw, string what, int w, params Type[] hooks)
        {
            int[] c = PatchCounters();
            bool rows = true;
            foreach (Type t in hooks) if (EpSwapCount(t) != 1) rows = false;
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
