using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sperrorclone (tuning kSpErrorClone, ON by default, performance; docs/4008).
    //
    // [verified, decompiled Demographics.CalculateNewError / ScoreAction / Demographic] Story progression scores every
    // candidate action by the town's error after it: CalculateNewError clones every demographic (about 35: each histogram
    // clone copies its value array, and its StartChangeCollection allocates two lists), lets the action apply its change to
    // the clones, and sums each clone's EndChangeCollectionError. An action touches only a few of them: a relationship
    // change calls only the relationship overloads (Add / Modify with a RelationshipSpec), which the household, lot and Sim
    // demographics do not override. A clone nobody changes returns its start error, which is the original's Error (a
    // single-valued clone with an unchanged value returns Error; a histogram clone with no added or removed items returns
    // the error taken at StartChangeCollection). Cloning all of them is a work-saving shortcut.
    // Fix: a swap of CalculateNewError. The action first applies its change to one recording probe (a Demographic that
    // records which overload families it is called with: lot, household, Sim, relationship). Only demographics whose type
    // overrides a method of a called family (Modify's default calls Remove and Add of the same family) are cloned and
    // handed to the action; every other one adds its Error. A call to any other member, an empty record, or an error
    // falls back to EA's full clone. Same sum (to float rounding); no EA tuning value changes.
    // Existing hooks: upstream's Batch588 hooks on some demographics' Clone / Add (HouseholdTooBig / TooSmall, Horse,
    // LotDensity) and on CombinationAction.UpdateDemographics stay in the path: the clones are made with the virtual Clone
    // and the action's own UpdateDemographics runs (twice: probe, then clones).
    //
    // Counters: [37680] would (EA's full clone, runtime switch off), [37681] actions scored the short way, [37682] clones
    // skipped, [37683] EA fallbacks (unknown member called), [37684] errors (EA's full clone). Check: SpErrorCloneChecks.cs.
    public static partial class Fixes
    {
        const int kEzWould = 37680, kEzServed = 37681, kEzSkipped = 37682, kEzFallback = 37683, kEzErrors = 37684;
        internal const int kEzLot = 1, kEzHh = 2, kEzSim = 4, kEzRel = 8, kEzOther = 16;
        static readonly Dictionary<Type, int> sEzBits = new Dictionary<Type, int>();
        static bool sEzSwapped;

        static void ApplySpErrorClone()
        {
            if (!ShortcutOn("sperrorclone")) return;
            Patch(typeof(Demographics), "CalculateNewError", null, typeof(EzHook), "CalcHook", "CalcOrig");
            sEzSwapped = true;
        }

        static bool EzOverrides(Type t, string name, params Type[] args)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public, null, args, null);
            return m != null && m.DeclaringType != typeof(Demographics.Demographic);
        }

        // The overload families a demographic type overrides (cached per type).
        internal static int EzTypeBits(Type t)
        {
            int b;
            if (sEzBits.TryGetValue(t, out b)) return b;
            b = 0;
            if (EzOverrides(t, "Add", typeof(Lot))) b |= kEzLot;
            if (EzOverrides(t, "Add", typeof(Household)) || EzOverrides(t, "Add", typeof(SimUtils.HouseholdCreationSpec))
                || EzOverrides(t, "Remove", typeof(Household)) || EzOverrides(t, "Modify", typeof(Household), typeof(SimUtils.HouseholdCreationSpec))) b |= kEzHh;
            if (EzOverrides(t, "Add", typeof(SimDescription)) || EzOverrides(t, "Add", typeof(SimUtils.SimCreationSpec))
                || EzOverrides(t, "Remove", typeof(SimDescription)) || EzOverrides(t, "Modify", typeof(SimDescription), typeof(SimUtils.SimCreationSpec))) b |= kEzSim;
            if (EzOverrides(t, "Add", typeof(SimUtils.RelationshipSpec), typeof(SimDescription), typeof(SimDescription))
                || EzOverrides(t, "Modify", typeof(SimUtils.RelationshipSpec), typeof(SimUtils.RelationshipSpec), typeof(SimDescription), typeof(SimDescription))) b |= kEzRel;
            sEzBits[t] = b;
            return b;
        }

        // Pure: must this demographic be cloned for an action that called these families? (kEzOther never gets here.)
        internal static bool EzTouched(int typeBits, int called) { return (typeBits & called) != 0; }

        // Records which overload families an action's UpdateDemographics calls; changes nothing.
        public class EzProbe : Demographics.Demographic
        {
            public int Called;
            public override Interest InterestSet { get { Called |= kEzOther; return Interest.None; } }
            public override string TuningKey { get { Called |= kEzOther; return "ts3fixes probe"; } }
            public override float Error { get { Called |= kEzOther; return 0f; } }
            public override bool IgnorePets { get { Called |= kEzOther; return true; } }
            public override void Clear() { Called |= kEzOther; }
            public override void Complete() { Called |= kEzOther; }
            public override StoryAction GetActionItem() { Called |= kEzOther; return null; }
            public override Demographics.Demographic Clone() { Called |= kEzOther; return this; }
            public override void StartChangeCollection() { Called |= kEzOther; }
            public override float EndChangeCollectionError() { Called |= kEzOther; return 0f; }
            public override int BucketOf(Household household) { Called |= kEzOther; return -1; }
            public override int BucketOf(SimDescription simDesc) { Called |= kEzOther; return -1; }
            public override bool IsEnabledInOptions() { Called |= kEzOther; return true; }
            public override void CustomCollect() { Called |= kEzOther; }
            public override bool AttachTuning(DemographicTuningTable tuningTable) { Called |= kEzOther; return false; }
            public override void Add(Lot lot) { Called |= kEzLot; }
            public override void Add(Household household) { Called |= kEzHh; }
            public override void Add(SimUtils.HouseholdCreationSpec household) { Called |= kEzHh; }
            public override void Remove(Household household) { Called |= kEzHh; }
            public override void Modify(Household oldHousehold, SimUtils.HouseholdCreationSpec newHousehold) { Called |= kEzHh; }
            public override void Add(SimDescription sim) { Called |= kEzSim; }
            public override void Add(SimUtils.SimCreationSpec sim) { Called |= kEzSim; }
            public override void Remove(SimDescription sim) { Called |= kEzSim; }
            public override void Modify(SimDescription oldSim, SimUtils.SimCreationSpec newSim) { Called |= kEzSim; }
            public override void Modify(SimUtils.RelationshipSpec oldLtr, SimUtils.RelationshipSpec newLtr, SimDescription simA, SimDescription simB) { Called |= kEzRel; }
            public override void Add(SimUtils.RelationshipSpec ltr, SimDescription simA, SimDescription simB) { Called |= kEzRel; }
        }

        // The short way; returns false (and no sum) when EA's full clone must run.
        internal static bool EzCalc(Demographics me, StoryAction action, out float sum, out int skipped)
        {
            sum = 0f; skipped = 0;
            EzProbe probe = new EzProbe();
            action.UpdateDemographics(new List<Demographics.Demographic>(new Demographics.Demographic[] { probe }));
            if (probe.Called == 0 || (probe.Called & kEzOther) != 0) return false;
            List<Demographics.Demographic> clones = new List<Demographics.Demographic>();
            foreach (Demographics.Demographic d in me.DemographicList)
            {
                if (EzTouched(EzTypeBits(d.GetType()), probe.Called))
                {
                    Demographics.Demographic c = d.Clone();
                    clones.Add(c);
                    c.StartChangeCollection();
                }
                else { sum += d.Error; skipped++; }
            }
            action.UpdateDemographics(clones);
            foreach (Demographics.Demographic c in clones) sum += c.EndChangeCollectionError();
            return true;
        }

        public class EzHook
        {
            public float CalcHook(StoryAction action)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("sperrorclone")) { c[kEzWould]++; return CalcOrig(action); }
                try
                {
                    float sum; int skipped;
                    if (EzCalc((Demographics)(object)this, action, out sum, out skipped)) { c[kEzServed]++; c[kEzSkipped] += skipped; return sum; }
                    c[kEzFallback]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kEzErrors]++; }
                return CalcOrig(action);
            }
            public float CalcOrig(StoryAction action) { return 0f; } // the original
        }
    }
}
