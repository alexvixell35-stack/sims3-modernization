using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness checks of WishCounts.cs (docs/12690). Real: the shipped wishes, EA's events, EA's retest and EA's choice of a lifetime wish. Forced: what the Sim
    // knows, caught, grew and studied. What a check sets is put back by the same step or by "clean", with the points and the moodlet of a paid lifetime wish. What
    // EA's events set off beside that stays (docs/12690, Test). Test game only, never saved.
    public static partial class Fixes
    {
        delegate string WcStep(string what, Sim me);

        static object WcCheck(string sw, string what, int slot, WcStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = WcWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no grown Sim with wishes in the selected family; verdict: SETUP";
                else
                {
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // The selected Sim may be a child. The same one until "clean".
        static Sim sWcWho;
        static Sim WcWho()
        {
            if (sWcWho != null && !sWcWho.HasBeenDestroyed) return sWcWho;
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return null;
            foreach (Sim s in a.Household.Sims)
                if (s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.DreamsAndPromisesManager != null && s.CareerManager != null && s.LotHome != null) return s;
            return null;
        }

        static string WcVerdict(bool setup, bool well, bool broken) { return "; verdict: " + (setup ? "SETUP" : !well ? "WRONG" : broken ? "BROKEN" : "FIXED"); }

        // ---- the lifetime wish of the test Sim
        static uint sWcWas;
        static bool sWcHad, sWcGlad;
        static object sWcEarned, sWcSpend;
        static readonly FieldInfo sWcEarnedF = typeof(SimDescription).GetField("mLifetimeHappiness", kInstAll), sWcSpendF = typeof(SimDescription).GetField("mSpendableHappiness", kInstAll);
        static void WcGive(Sim me, uint wish)
        {
            if (sWcWho == null)
            {
                SimDescription d = me.SimDescription;
                sWcEarned = sWcEarnedF.GetValue(d);
                sWcSpend = sWcSpendF.GetValue(d);
                sWcGlad = me.BuffManager.HasElement(BuffNames.Fulfilled);
                sWcWas = d.LifetimeWish;
                sWcHad = d.HasCompletedLifetimeWish;
                sWcWho = me;
            }
            me.SimDescription.HasCompletedLifetimeWish = false;
            me.SimDescription.LifetimeWish = wish;
            me.DreamsAndPromisesManager.TryAddLifetimeWish();
        }
        static void WcGiveBack()
        {
            if (sWcWho == null) return;
            sWcWho.SimDescription.LifetimeWish = sWcWas;
            sWcWho.SimDescription.HasCompletedLifetimeWish = sWcHad;
            sWcWho.DreamsAndPromisesManager.RemoveExistingLifetimeWish();  // breaks the promise: a wish not paid yet is not paid later
            sWcEarnedF.SetValue(sWcWho.SimDescription, sWcEarned);
            sWcSpendF.SetValue(sWcWho.SimDescription, sWcSpend);
            if (!sWcGlad) sWcWho.BuffManager.RemoveElement(BuffNames.Fulfilled);
            sWcWho.DreamsAndPromisesManager.TryAddLifetimeWish();
            sWcWho = null;
        }

        // ---- countwishkept -------------------------------------------------------------------------------------------------
        const uint kCwkTraits = 2180843214u, kCwkFish = 1435562682u;  // "Learn $n traits about $sim", "Catch $n new types of fish"
        delegate void CwkRetest(ActiveDreamNode node, int i, List<ActiveNodeBase> timeout, List<ActiveNodeBase> completed);

        // Does EA's retest keep the promised wish?
        static bool CwkKept(DreamsAndPromisesManager m, ActiveDreamNode n)
        {
            List<ActiveNodeBase> gone = new List<ActiveNodeBase>(), done = new List<ActiveNodeBase>();
            ((CwkRetest)Bind(typeof(CwkRetest), m, typeof(DreamsAndPromisesManager).GetMethod("RetestNode", kInstAll)))(n, 1, gone, done);
            return !gone.Contains(n) && !done.Contains(n);
        }

        static ActiveDreamNode CwkWish(Sim me, uint id, int number, ActiveNodeBase.NodeSubject subject)
        {
            return DreamsAndPromisesManager.CreateOneOffDream(me, id, number, 100f, subject, default(SocialNodeInstance.SocialAction));
        }

        static string CwkForce(string what, Sim me)
        {
            DreamsAndPromisesManager m = me.DreamsAndPromisesManager;
            FieldInfo known = typeof(InformationLearnedAboutSim).GetField("TraitsKnown", kInstAll), caught = typeof(Fishing).GetField("mUniqueFishCaught", kInstAll);
            if (known == null || caught == null) return "fields: traits known " + (known != null) + ", kinds caught " + (caught != null) + "; verdict: SETUP";

            // a resident with three traits or more, of them two that can be learned in a talk
            SimDescription x = null;
            List<Trait> learn = new List<Trait>();
            List<TraitNames> others = new List<TraitNames>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == me.Household || h.IsSpecialHousehold || h.LotHome == null) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (!d.IsHuman || d.CreatedSim == null || !d.IsContactable || d.IsDead || d.TraitManager.CountVisibleTraits() < 3) continue;
                    learn.Clear(); others.Clear();
                    foreach (Trait t in d.TraitManager.List)
                    {
                        if (!t.IsVisible) continue;
                        if (learn.Count < 2 && t.CanBeLearnedThroughConversation) learn.Add(t); else others.Add(t.Guid);
                    }
                    if (learn.Count == 2) { x = d; break; }
                }
                if (x != null) break;
            }
            if (x == null) return "no resident with two traits to learn; verdict: SETUP";

            // EA's LearnTrait teaches the resident the same trait about the Sim when both have it
            Relationship pair = Relationship.Get(me.SimDescription, x, true);
            InformationLearnedAboutSim info = pair.InformationAbout(x), back = pair.InformationAbout(me.SimDescription);
            object wasKnown = known.GetValue(info), wasKnownBack = known.GetValue(back);
            int wasLearned = me.SimDescription.CharismaStats.TraitsLearned, wasLearnedBack = x.CharismaStats.TraitsLearned;
            ActiveDreamNode a = null, b = null;
            bool began, kept, none, half;
            known.SetValue(info, new List<TraitNames>(others));
            known.SetValue(back, new List<TraitNames>((List<TraitNames>)wasKnownBack));
            try
            {
                a = CwkWish(me, kCwkTraits, 2, ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, (IMiniSimDescription)x));
                began = CwkKept(m, a) && a.InternalCount == 0f;  // two are left: all is well
                info.LearnTrait(learn[0], me.SimDescription, x, false, false);
                half = a.InternalCount == 1f && !a.IsComplete;
                kept = CwkKept(m, a);
                b = CwkWish(me, kCwkTraits, 2, ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, (IMiniSimDescription)x));
                none = !CwkKept(m, b);  // a new wish for two when one is left: rightly thrown away
            }
            finally
            {
                known.SetValue(info, wasKnown);
                known.SetValue(back, wasKnownBack);
                me.SimDescription.CharismaStats.TraitsLearned = wasLearned;
                x.CharismaStats.TraitsLearned = wasLearnedBack;
                if (a != null) a.RemoveListenerFromTracker();
                if (b != null) b.RemoveListenerFromTracker();
            }

            bool hadSkill = me.SkillManager.GetSkill<Fishing>(SkillNames.Fishing) != null, fBegan, fKept, fNone, fHalf;
            if (!hadSkill) me.SkillManager.AddElement(SkillNames.Fishing);
            Fishing f = me.SkillManager.GetSkill<Fishing>(SkillNames.Fishing);
            if (f == null) return "no fishing skill; verdict: SETUP";
            object wasCaught = caught.GetValue(f);
            int all = (int)Fishing.NumberOfFishTypes;
            a = null; b = null;
            try
            {
                caught.SetValue(f, all - 3);
                a = CwkWish(me, kCwkFish, 3, ActiveNodeBase.NodeSubject.Create());
                fBegan = CwkKept(m, a) && a.InternalCount == 0f;
                EventTracker.SendEvent(new GuidEvent<FishType>(EventTypeId.kCaughtFishTypeForFirstTime, me, FishType.Anchovy));
                caught.SetValue(f, all - 2);  // Fishing.FirstTimeCaught too counts the kind after the event
                fHalf = a.InternalCount == 1f && !a.IsComplete;
                fKept = CwkKept(m, a);
                b = CwkWish(me, kCwkFish, 3, ActiveNodeBase.NodeSubject.Create());
                fNone = !CwkKept(m, b);
            }
            finally
            {
                caught.SetValue(f, wasCaught);
                if (!hadSkill) me.SkillManager.RemoveElement(SkillNames.Fishing);
                if (a != null) a.RemoveListenerFromTracker();
                if (b != null) b.RemoveListenerFromTracker();
            }
            bool ready = began && half && fBegan && fHalf;
            return "traits: open at first " + began + ", one learned " + half + ", kept " + kept + ", new one dropped " + none + "; fish: " + fBegan + ", " + fHalf + ", kept " + fKept + ", new one dropped " + fNone
                + WcVerdict(!ready, none && fNone && kept == fKept, !kept);
        }

        public static object CountWishKeptCheck(string what) { return WcCheck("countwishkept", what, kCwk, CwkForce); }

        // ---- wishknownside -------------------------------------------------------------------------------------------------
        const uint kKnsEvil = 3168782846u, kKnsSnob = 2696082434u;  // "Find out $sim is evil", "Learn that $sim is a snob"

        static string KnsAsk(ActiveDreamNode n) { return n.Test() == ActiveNodeBase.CheckResult.kBecomeActive ? "open" : "dropped"; }

        static string KnsForce(string what, Sim me)
        {
            FieldInfo known = typeof(InformationLearnedAboutSim).GetField("TraitsKnown", kInstAll);
            if (known == null) return "field of the known traits missing; verdict: SETUP";
            SimDescription x = null;
            bool evil = false;
            List<TraitNames> seen = new List<TraitNames>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == me.Household || h.IsSpecialHousehold || h.LotHome == null) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    evil = d.TraitManager.HasElement(TraitNames.Evil);
                    if (!d.IsHuman || d.CreatedSim == null || !d.IsContactable || d.IsDead || d.TraitManager.CountVisibleTraits() < 3 || !evil && !d.TraitManager.HasElement(TraitNames.Snob)) continue;
                    foreach (Trait t in d.TraitManager.List) if (t.IsVisible) seen.Add(t.Guid);
                    x = d;
                    break;
                }
                if (x != null) break;
            }
            if (x == null) return "no evil resident and no snob; verdict: SETUP";

            TraitNames one = evil ? TraitNames.Evil : TraitNames.Snob;
            Relationship pair = Relationship.Get(me.SimDescription, x, true);
            InformationLearnedAboutSim mine = pair.InformationAbout(x), his = pair.InformationAbout(me.SimDescription);
            object wasMine = known.GetValue(mine), wasHis = known.GetValue(his);
            ActiveDreamNode a = null, b = null;
            string mutual, iKnow, heKnows, iKnowOne, heKnowsOne, text;
            try
            {
                ActiveNodeBase.NodeSubject who = ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, (IMiniSimDescription)x);
                a = CwkWish(me, kCwkTraits, 2, who);
                b = CwkWish(me, evil ? kKnsEvil : kKnsSnob, 0, who);
                List<TraitNames> none = new List<TraitNames>();
                known.SetValue(mine, none); known.SetValue(his, none);
                mutual = KnsAsk(a) + "/" + KnsAsk(b);
                known.SetValue(mine, new List<TraitNames>(seen));
                iKnow = KnsAsk(a); iKnowOne = KnsAsk(b);
                known.SetValue(mine, none); known.SetValue(his, new List<TraitNames>(seen));
                heKnows = KnsAsk(a); heKnowsOne = KnsAsk(b);
                a.InternalCount = 1f;
                text = a.AmountCompleted;
            }
            finally
            {
                known.SetValue(mine, wasMine);
                known.SetValue(his, wasHis);
                if (a != null) a.RemoveListenerFromTracker();
                if (b != null) b.RemoveListenerFromTracker();
            }
            bool right = iKnow == "dropped" && iKnowOne == "dropped" && heKnows == "open" && heKnowsOne == "open";
            bool wrong = iKnow == "open" && iKnowOne == "open" && heKnows == "dropped" && heKnowsOne == "dropped";
            return "two traits/one trait, nobody knows anything: " + mutual + "; the Sim knows all: " + iKnow + "/" + iKnowOne + "; only the other one knows all: " + heKnows + "/" + heKnowsOne + "; one learned is shown as " + text.Trim()
                + WcVerdict(mutual != "open/open", right || wrong, wrong);
        }

        public static object WishKnownSideCheck(string what) { return WcCheck("wishknownside", what, kKns, KnsForce); }

        // ---- perfectplants -------------------------------------------------------------------------------------------------
        const uint kPpldonWish = 3631643856u;  // "*Have at least $n different perfect plants"
        static readonly List<Plant> sPpldonMade = new List<Plant>();
        static int sPpldonNumber = -1;

        static Plant PpldonGrow(Sim me, IngredientData data, Vector3 near)
        {
            Ingredient seed = Ingredient.Create(data, Quality.Perfect, true, PlayerDisclosure.Exposed);
            if (seed == null) return null;
            Plant p = null;
            Vector3 pos = PlantHelper.GetPlantDefinition(seed) == null ? Vector3.Invalid : AlSpotIn(me, near, 0);
            if (pos != Vector3.Invalid)
            {
                Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
                soil.AddToWorld();
                soil.SetOwnerLot(me.LotHome);
                soil.SetPlanted();
                soil.SetPosition(pos);
                p = Plant.CreatePlantFromSeed(seed, soil, me);
                if (p == null) soil.Destroy();
            }
            seed.Destroy();
            return p;
        }

        static string PpldonStep(string what, Sim me)
        {
            DreamNodeInstance wish;
            if (!DreamsAndPromisesManager.sMajorWishes.TryGetValue(kPpldonWish, out wish)) return "no such lifetime wish; verdict: SETUP";
            if (what == "clean")
            {
                if (sPpldonNumber >= 0) wish.InputNumber = sPpldonNumber;
                sPpldonNumber = -1;
                foreach (Plant p in sPpldonMade)
                {
                    if (p == null || p.HasBeenDestroyed) continue;
                    Soil soil = p.GetSoil();
                    p.Destroy();
                    if (soil != null) soil.Destroy();
                }
                sPpldonMade.Clear();
                WcGiveBack();
                return "cleaned";
            }
            if (what == "make")
            {
                Vector3 door = me.LotHome.EntryPoint();
                if (door == Vector3.Invalid) door = me.LotHome.Position;
                foreach (string kind in new string[] { "Tomato", "Lettuce", "Apple", "Grapes", "Onion", "Potato" })
                {
                    IngredientData data;
                    if (sPpldonMade.Count >= 2 || !IngredientData.NameToDataMap.TryGetValue(kind, out data)) continue;
                    Plant p = PpldonGrow(me, data, door + new Vector3(3f * sPpldonMade.Count, 0f, 0f));
                    if (p != null) sPpldonMade.Add(p);
                }
                return "ready " + (sPpldonMade.Count == 2) + ": plants made " + sPpldonMade.Count;
            }
            if (sPpldonMade.Count != 2) return "plants made " + sPpldonMade.Count + "; verdict: SETUP";
            Plant one = sPpldonMade[0], last = sPpldonMade[1];
            List<Plant> there = new List<Plant>(me.LotHome.GetObjects<Plant>());
            bool found = there.Contains(one) && there.Contains(last), helped = true;
            FieldInfo who = typeof(Plant).GetField("mSimsWhoHelpedGrow", kInstAll);
            foreach (Plant p in sPpldonMade) helped &= ((List<SimDescription>)who.GetValue(p)).Contains(me.SimDescription);
            one.QualityLevel = Plant.GetQualityLevelUpperBound(Quality.Perfect);
            one.SetGrowthState(PlantGrowthState.Mature);
            last.SetGrowthState(PlantGrowthState.Planted);

            // as many kinds as grow perfectly here now, and one more
            if (sPpldonNumber < 0) sPpldonNumber = wish.InputNumber;
            List<string> kinds = new List<string>();
            foreach (Plant p in there) if (p.GrowthState >= PlantGrowthState.Mature && PpldonPerfect(p) && !kinds.Contains(p.PlantDef.PlantName)) kinds.Add(p.PlantDef.PlantName);
            bool other = kinds.Contains(one.PlantDef.PlantName) && !kinds.Contains(last.PlantDef.PlantName);
            wish.InputNumber = kinds.Count + 1;
            WcGive(me, kPpldonWish);
            SimDescription d = me.SimDescription;
            ActiveDreamNode n = me.DreamsAndPromisesManager.LifetimeWishNode;
            bool open = n != null && n.PrimitiveId == kPpldonWish && !n.IsComplete && !d.HasCompletedLifetimeWish;
            if (!found || !helped || !other || !open) return "ready False: plants on the home lot " + found + ", grown by the Sim " + helped + ", one kind missing " + other + ", wish open " + open + "; verdict: SETUP";

            last.QualityLevel = Plant.GetQualityLevelMedian(Quality.Neutral);
            last.SetGrowthState(PlantGrowthState.Mature);
            bool plain = d.HasCompletedLifetimeWish || n.IsComplete;  // not perfect: does not count
            last.SetGrowthState(PlantGrowthState.Planted);
            last.QualityLevel = Plant.GetQualityLevelUpperBound(Quality.Perfect);
            bool perfect = PpldonPerfect(last);
            last.SetGrowthState(PlantGrowthState.Mature);
            bool paid = d.HasCompletedLifetimeWish || n.IsComplete;
            return "ready " + perfect + ": the last plant ripens; not perfect, wish fulfilled " + plain + "; perfect, wish fulfilled " + paid + ", all there for EA's own count "
                + (n.RunCheckFunction() == ActiveNodeBase.CheckResult.kMajorDreamComplete) + WcVerdict(!perfect, !plain, !paid);
        }

        public static object PerfectPlantsCheck(string what) { return WcCheck("perfectplants", what, kPpldon, PpldonStep); }

        // ---- ltwalreadydone ------------------------------------------------------------------------------------------------
        static readonly List<AcademicDegreeNames> sLadAdded = new List<AcademicDegreeNames>();

        // keep: false takes the wish back at once, before the next event pays it.
        static bool LadGiven(Sim me, uint wish, bool keep, out bool complete)
        {
            WcGive(me, wish);
            ActiveDreamNode n = me.DreamsAndPromisesManager.LifetimeWishNode;
            complete = n != null && (n.IsComplete || me.SimDescription.HasCompletedLifetimeWish);
            bool given = n != null && n.PrimitiveId == wish;
            if (!keep) me.DreamsAndPromisesManager.RemoveExistingLifetimeWish();
            return given;
        }

        // Science at this level and a medical career left at level 10, for the moment of the choice.
        static bool LadScience(Sim me, int level, out bool complete)
        {
            Dictionary<OccupationNames, Occupation> quit = me.CareerManager.QuitCareers;
            Occupation was;
            bool had = quit.TryGetValue(OccupationNames.Medical, out was), hadSkill = me.SkillManager.GetElement(SkillNames.Science) != null;
            Medical job = (Medical)FormatterServices.GetUninitializedObject(typeof(Medical));
            typeof(Career).GetField("mCurLevelVal", kInstAll).SetValue(job, 10);
            if (!hadSkill) me.SkillManager.AddElement(SkillNames.Science);
            Skill skill = me.SkillManager.GetElement(SkillNames.Science);
            int old = skill.SkillLevel;
            quit[OccupationNames.Medical] = job;
            skill.SkillLevel = level;
            try { return LadGiven(me, kLadScience, false, out complete) && job.Level == 10; }
            finally
            {
                skill.SkillLevel = old;
                if (!hadSkill) me.SkillManager.RemoveElement(SkillNames.Science);
                if (had) quit[OccupationNames.Medical] = was; else quit.Remove(OccupationNames.Medical);
            }
        }

        static string LadStep(string what, Sim me)
        {
            AcademicDegreeManager m = me.CareerManager.DegreeManager;
            if (!GameUtils.IsInstalled(ProductVersion.EP9) || m == null) return "University Life " + GameUtils.IsInstalled(ProductVersion.EP9) + ", degrees " + (m != null) + "; verdict: SETUP";
            if (what == "clean")
            {
                System.Collections.IDictionary all = (System.Collections.IDictionary)typeof(GenericManager<AcademicDegreeNames, AcademicDegreeStaticData, AcademicDegree>).GetField("mValues", kInstAll).GetValue(m);
                foreach (AcademicDegreeNames g in sLadAdded) all.Remove((ulong)g);
                sLadAdded.Clear();
                WcGiveBack();
                return "cleaned";
            }
            if (what == "look")
            {
                bool paid = me.SimDescription.HasCompletedLifetimeWish;
                return "the Sim with all degrees got the lifetime wish paid " + paid + WcVerdict(sWcWho == null || sLadAdded.Count == 0, true, !paid);
            }
            DreamNodeInstance wish;
            if (!DreamsAndPromisesManager.sMajorWishes.TryGetValue(kLadMajors, out wish) || !DreamsAndPromisesManager.sMajorWishes.ContainsKey(kLadScience)) return "one of the two wishes is not there; verdict: SETUP";
            int have = m.GetCompletedDegreeEntries().Count, need = wish.InputNumber;
            if (have >= need) return "has " + have + " degrees already; verdict: SETUP";

            bool nine, ten, few, done;
            bool ready = LadScience(me, 9, out nine);
            ready &= LadScience(me, 10, out ten);
            for (AcademicDegreeNames g = AcademicDegreeNames.Business; g < AcademicDegreeNames.MaxDegreeNames && have < need - 1; g++) have += LadDegree(m, g);
            ready &= LadGiven(me, kLadMajors, false, out few) && have == need - 1;
            for (AcademicDegreeNames g = AcademicDegreeNames.Business; g < AcademicDegreeNames.MaxDegreeNames && have < need; g++) have += LadDegree(m, g);
            ready &= have == need && m.GetCompletedDegreeEntries().Count == need;
            ready &= LadGiven(me, kLadMajors, true, out done);
            return "ready " + ready + ": Scientific Specialist with science 9 fulfilled " + nine + ", with 10 " + ten + "; Major Master with one degree too few " + few + ", with all " + done
                + WcVerdict(!ready, !nine && !few && ten == done, !ten);
        }

        // 1 when the Sim got this degree now.
        static int LadDegree(AcademicDegreeManager m, AcademicDegreeNames g)
        {
            if (m.GetElement(g) != null) return 0;
            AcademicDegree d = m.AddNewDegree(g, AcademicDegreeManager.GetRequiredNumberOfCredits(g));
            if (d == null) return 0;
            sLadAdded.Add(g);
            return d.IsDegreeCompleted ? 1 : 0;
        }

        public static object LtwAlreadyDoneCheck(string what) { return WcCheck("ltwalreadydone", what, kLad, LadStep); }
    }
}
