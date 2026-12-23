using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // tripmergefields (tuning kTripMergeFields, ON by default, restores EA intent; docs/2751).
    //
    // [verified, decompiled] When a traveller comes home (or revisits a world that kept a copy), EA imports the travelling
    // description and copies it field by field into the resident one: SimDescription.MergeTravelInformation, which calls
    // CelebrityManager.MergeTravelData and, per skill, Skill.MergeTravelData. Three shapes of omission in those copies:
    //  A. Exported and imported, but not merged: the trip's value is dropped at the merge.
    //     CelebrityManager: the 8 celebrity-journal counts (falsely accused, publicly disgraced, discounts, freebies, money
    //     saved, bars visited, times photographed, autographs signed); SculptingSkill mHighestValueSculptureSold,
    //     mTotalMoneyEarned; Jumping mLowSuccesses; Bartending mIsAutoPickIngredientsEnabled and its 5 lifetime-opportunity
    //     "new" flags; CatHuntingSkill's 4 and ScienceSkill's 2 "new" flags; InventingSkill mOppKnowFrankensimRecipeIsNew
    //     (its 4 siblings are merged); FutureSkill mFoodSynthesized, mDigitalDreamer.
    //  B. Merged, but never exported: the imported copy holds the constructor default, which overwrites the home value on
    //     every return. Collecting mAmateurRockCollectorIsNew (the badge is "new" again after each trip) and StreetArtSkill
    //     mPreventGettingCaught (set while a mural commission is active: after any trip the Sim can be caught again).
    //  C. Merged and exported, but not imported: Racing's three "new" flags. Same symptom as B.
    // Fix: A: the travel copy's value is copied in the merge. B: the home value is kept (it is put on the travel copy, a
    // throw-away, before EA's merge copies it). C: Racing.ImportContent reads the three flags EA's export writes.
    // Every skill override calls base.MergeTravelData first, so one hook on Skill.MergeTravelData covers the skills; the
    // fields in A are not touched by the overrides. Only travellers (the active household) are merged; nothing else changes.
    // The hooks go in only when the switch is on at load.
    //
    // Counters: [28752] would (switch off: a field value EA's merge or import drops), [28753] fixed (a field value carried
    // over), [28754] errors. Check: TripMergeFieldsCheck (below).
    public static partial class Fixes
    {
        const int kTmfWould = 28752, kTmfFixed = 28753, kTmfErrors = 28754;
        const BindingFlags kTmfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static Dictionary<Type, FieldInfo[]> sTmfCopy, sTmfKeep;
        static FieldInfo[] sTmfRacing;
        static readonly uint[] kTmfRacingKeys = { 196504812u, 196504816u, 196504820u };  // the keys Racing.ExportContent writes the three flags with

        static FieldInfo[] TmfFields(Type t, params string[] names)
        {
            List<FieldInfo> l = new List<FieldInfo>();
            foreach (string n in names)
            {
                FieldInfo f = t.GetField(n, kTmfInst);
                if (f == null) AppliedLog().Add("tripmergefields: not found: " + t.Name + "." + n); else l.Add(f);
            }
            return l.ToArray();
        }

        static void TmfInit()
        {
            if (sTmfCopy != null) return;
            Dictionary<Type, FieldInfo[]> copy = new Dictionary<Type, FieldInfo[]>(), keep = new Dictionary<Type, FieldInfo[]>();
            copy[typeof(CelebrityManager)] = TmfFields(typeof(CelebrityManager), "mFalselyAccusedCount", "mPubliclyDisgracedCount", "mDiscountCount", "mFreebiesCount",
                "mMoneySaved", "mBarsVisitedCount", "mNumberOfTimesPhotographed", "mAutographsSignedCount");
            copy[typeof(SculptingSkill)] = TmfFields(typeof(SculptingSkill), "mHighestValueSculptureSold", "mTotalMoneyEarned");
            copy[typeof(Jumping)] = TmfFields(typeof(Jumping), "mLowSuccesses");
            copy[typeof(Bartending)] = TmfFields(typeof(Bartending), "mIsAutoPickIngredientsEnabled", "mLifetimeOpportunityMoodDrinksIsNew", "mLifetimeOpportunityTotalDrinksIsNew",
                "mLifetimeOpportunityUniqueDrinksIsNew", "mLifetimeOpportunityServedDrinksIsNew", "mLifetimeOpportunityLearnedDrinksIsNew");
            copy[typeof(CatHuntingSkill)] = TmfFields(typeof(CatHuntingSkill), "mOppCreepingAndCrawlingIsNew", "mOppSlitherStalkerIsNew", "mOppFelineFisherIsNew", "mOppHomingWhiskersIsNew");
            copy[typeof(InventingSkill)] = TmfFields(typeof(InventingSkill), "mOppKnowFrankensimRecipeIsNew");
            copy[typeof(ScienceSkill)] = TmfFields(typeof(ScienceSkill), "mFreeRangeScientistIsNew", "mExperiencedExperimentalistIsNew");
            copy[typeof(FutureSkill)] = TmfFields(typeof(FutureSkill), "mFoodSynthesized", "mDigitalDreamer");
            keep[typeof(Collecting)] = TmfFields(typeof(Collecting), "mAmateurRockCollectorIsNew");
            keep[typeof(StreetArtSkill)] = TmfFields(typeof(StreetArtSkill), "mPreventGettingCaught");
            sTmfRacing = TmfFields(typeof(Racing), "mChampionRacehorseIsNew", "mLongDistanceRacerIsNew", "mEnduranceEquineIsNew");
            sTmfKeep = keep;
            sTmfCopy = copy;
        }

        static void ApplyTripMergeFields()
        {
            if (!ShortcutOn("tripmergefields")) return;
            TmfInit();
            Patch(typeof(Skill), "MergeTravelData", new Type[] { typeof(Skill) }, typeof(TmfSkillHook), "MergeHook", "MergeOrig");
            Patch(typeof(CelebrityManager), "MergeTravelData", new Type[] { typeof(CelebrityManager) }, typeof(TmfCelebHook), "MergeHook", "MergeOrig");
            Patch(typeof(Racing), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(TmfRacingHook), "ImportHook", "ImportOrig");
        }

        // Pure (also used by the check): what happens to one field. 0 = nothing (same value), 1 = would (switch off), 2 = carry the value over.
        internal static int TmfPlan(bool differs, bool on)
        {
            return !differs ? 0 : on ? 2 : 1;
        }

        // Copies the fields' values from one object to the other where they differ (counted; switch off: counted as would only).
        static void TmfCarry(FieldInfo[] fields, object from, object to)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("tripmergefields");
            foreach (FieldInfo f in fields)
            {
                object v = f.GetValue(from);
                int plan = TmfPlan(!object.Equals(v, f.GetValue(to)), on);
                if (plan == 2) { f.SetValue(to, v); c[kTmfFixed]++; }
                else if (plan == 1) c[kTmfWould]++;
            }
        }

        // Before EA's merge of one object pair of the same class: shape A travel -> home, shape B home -> travel copy.
        static void TmfMerge(object home, object travel)
        {
            if (home == null || travel == null || ReferenceEquals(home, travel)) return;
            TmfInit();
            Type t = home.GetType();
            if (travel.GetType() != t) return;
            FieldInfo[] fields;
            if (sTmfCopy.TryGetValue(t, out fields)) TmfCarry(fields, travel, home);
            if (sTmfKeep.TryGetValue(t, out fields)) TmfCarry(fields, home, travel);
        }

        // Shape C: after EA's Racing.ImportContent, the three flags its export wrote.
        static void TmfRacingRead(Racing skill, IPropertyStreamReader reader)
        {
            if (skill == null || reader == null) return;
            TmfInit();
            int[] c = PatchCounters();
            bool on = ShortcutOn("tripmergefields");
            for (int i = 0; i < sTmfRacing.Length && i < kTmfRacingKeys.Length; i++)
            {
                bool cur = (bool)sTmfRacing[i].GetValue(skill), v;
                if (!reader.ReadBool(kTmfRacingKeys[i], out v, cur)) continue;
                int plan = TmfPlan(v != cur, on);
                if (plan == 2) { sTmfRacing[i].SetValue(skill, v); c[kTmfFixed]++; }
                else if (plan == 1) c[kTmfWould]++;
            }
        }

        public class TmfSkillHook
        {
            public void MergeHook(Skill skill)
            {
                try { TmfMerge(this, skill); } catch (Exception) { PatchCounters()[kTmfErrors]++; }
                MergeOrig(skill);
            }
            public void MergeOrig(Skill skill) { } // receives Skill.MergeTravelData(Skill)
        }

        public class TmfCelebHook
        {
            public void MergeHook(CelebrityManager cm)
            {
                try { TmfMerge(this, cm); } catch (Exception) { PatchCounters()[kTmfErrors]++; }
                MergeOrig(cm);
            }
            public void MergeOrig(CelebrityManager cm) { } // receives CelebrityManager.MergeTravelData(CelebrityManager)
        }

        public class TmfRacingHook
        {
            public bool ImportHook(IPropertyStreamReader reader)
            {
                bool r = ImportOrig(reader);
                try { TmfRacingRead((Racing)(object)this, reader); } catch (Exception) { PatchCounters()[kTmfErrors]++; }
                return r;
            }
            public bool ImportOrig(IPropertyStreamReader reader) { return false; } // receives Racing.ImportContent(IPropertyStreamReader)
        }

        // TripMergeFieldsCheck (harness, docs/2751).
        //   force   forced repro, any world: EA's own MergeTravelData on two pairs of throw-away skill objects that no Sim owns.
        //           Shape A: a Jumping travel copy with mLowSuccesses 123 merged into a fresh one (not sculpting:
        //           simler90's core copies those two fields itself, so its off side shows nothing). Shape B: a fresh
        //           StreetArtSkill travel copy merged into one with mPreventGettingCaught set. One line "tripmergefields force
        //           (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
        //   result  one line "tripmergefields result (switch on|off): would 28752=, fixed 28753=, errors 28754=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object TripMergeFieldsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("tripmergefields");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "tripmergefields result " + sw + ": would " + kTmfWould + "=" + c[kTmfWould] + ", fixed " + kTmfFixed + "=" + c[kTmfFixed]
                    + ", errors " + kTmfErrors + "=" + c[kTmfErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "tripmergefields <force|result>";
            TmfInit();
            bool rows = TmfPlan(false, true) == 0 && TmfPlan(false, false) == 0 && TmfPlan(true, false) == 1 && TmfPlan(true, true) == 2;
            int missing = 0, total = 0;
            foreach (KeyValuePair<Type, FieldInfo[]> kv in sTmfCopy) total += kv.Value.Length;
            foreach (KeyValuePair<Type, FieldInfo[]> kv in sTmfKeep) total += kv.Value.Length;
            total += sTmfRacing.Length;
            missing = 31 - total;  // 8 + 2 + 1 + 6 + 4 + 1 + 2 + 2 copied, 2 kept, 3 read
            FieldInfo low = typeof(Jumping).GetField("mLowSuccesses", kTmfInst), caught = typeof(StreetArtSkill).GetField("mPreventGettingCaught", kTmfInst);
            if (low == null || caught == null) return "tripmergefields force " + sw + ": fields not found; verdict: NOBUG";
            int w0 = c[kTmfWould], f0 = c[kTmfFixed], e0 = c[kTmfErrors];
            Jumping homeA = new Jumping(SkillNames.Jumping), travelA = new Jumping(SkillNames.Jumping);
            low.SetValue(travelA, 123u);
            homeA.MergeTravelData(travelA);
            uint gotA = (uint)low.GetValue(homeA);
            StreetArtSkill homeB = new StreetArtSkill(), travelB = new StreetArtSkill();
            caught.SetValue(homeB, true);
            homeB.MergeTravelData(travelB);
            bool gotB = (bool)caught.GetValue(homeB);
            int would = c[kTmfWould] - w0, fixd = c[kTmfFixed] - f0, err = c[kTmfErrors] - e0;
            string verdict = !rows || missing != 0 || err > 0 ? "NOBUG"
                : would == 2 && fixd == 0 && gotA == 0u && !gotB ? "BROKEN"
                : fixd == 2 && would == 0 && gotA == 123u && gotB ? "FIXED" : "NOBUG";
            return "tripmergefields force " + sw + ": rows=" + rows + ", fields missing " + missing + "; low jumps cleared on the trip 123 -> home " + gotA
                + ", street art commission flag at home True -> " + gotB + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
