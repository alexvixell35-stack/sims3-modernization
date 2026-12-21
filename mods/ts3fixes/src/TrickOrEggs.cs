using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // trickoreggs (tuning kTrickOrEggs, ON by default: restores EA's intended behavior; docs/2585). EA bug fix [verified,
    // decompiled TrickOrTreatSituation+CommitVandalism, InteractionQueue.InsertInteraction, InteractionDefinition.Test,
    // Autonomy.CheckAvailability; extracted interaction tuning]: CommitVandalism.Init first rolls
    // kTrickOrTreatVandalismChanceThrowEggs and on success forces TrickOrTreatThrowEggs on the vandal, with OnFailure going to
    // the next lot. The egg throw's tuning (and its base Door+PrankThrowingEggs) allows teens only (AgeSpeciesValue "T"); the
    // other TrickOrTreatVandal interactions allow C,T,Y,A,E. Vandals are trick-or-treaters (children and teens). For a child
    // the forced egg interaction fails its insert Test (Tuning_Age), OnFailure fires and the group walks on: that share of
    // every child's vandalism is lost. The tunable's comment says that when the egg chance is not met they "try to do another
    // vandalism interaction randomly", which is EA's second branch (TrickOrTreatVandal motive, FindActionsForCommodity, a
    // random pick).
    // Fix: when EA's own age test on the egg throw's tuning refuses the vandal, the egg roll is skipped and EA's second branch
    // runs (the same calls and callbacks as EA's). Teens, and anything else, keep EA's Init. No tuning value changes. All
    // trick-or-treaters (NPC and player groups); nothing teleported, faked or saved differently. The hook goes in only when
    // the switch is on at load.
    // Counters [13650] egg rolls skipped for a vandal the egg throw refuses, [13651] of those with no other vandalism found
    // (EA's next lot), [13652] errors, [14540] would: the same case seen with the switch off (EA's Init ran; detection is
    // read-only: the egg throw's tuning and the vandal's age). Log line: TrickOrEggsCheck("result").
    public static partial class Fixes
    {
        const int kToeSkipped = 13650, kToeNone = 13651, kToeErrors = 13652, kToeWould = 14540;
        static readonly Type sToeType = typeof(TrickOrTreatSituation).GetNestedType("CommitVandalism", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sToeVandal = sToeType == null ? null : sToeType.GetField("mVandal", kInstAll);
        static readonly MethodInfo sToeDone = sToeType == null ? null : sToeType.GetMethod("OnCompletion", kInstAll);
        static readonly MethodInfo sToeFail = sToeType == null ? null : sToeType.GetMethod("OnFailure", kInstAll);
        static readonly MethodInfo sToeNext = typeof(TrickOrTreatSituation).GetMethod("GoToNextLotOrHome", kInstAll);

        static void ApplyTrickOrEggs()
        {
            if (!ShortcutOn("trickoreggs")) return;
            if (sToeVandal == null || sToeDone == null || sToeFail == null || sToeNext == null) { PatchCounters()[kToeErrors]++; return; }
            Patch(typeof(TrickOrTreatSituation).GetNestedType("CommitVandalism", BindingFlags.Public | BindingFlags.NonPublic), "Init", typeof(ToeHook), "InitHook", "InitOrig");
        }

        // EA's age test on the egg throw's tuning for this vandal; tuningKnown false when no tuning is found.
        static bool ToeEggAgeOk(Sim v, out bool tuningKnown)
        {
            tuningKnown = false;
            if (v == null || v.SimDescription == null || v.LotCurrent == null) return true;
            InteractionTuning t = new InteractionObjectPair(TrickOrTreatSituation.TrickOrTreatThrowEggs.TrickOrTreatSingleton, v.LotCurrent).Tuning;
            if (t == null || t.Availability == null) return true;
            tuningKnown = true;
            uint sim = (uint)CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(v.SimDescription.Age | v.SimDescription.Species);
            return TrickOrEggsCore.AgeAllowed(sim, (uint)t.Availability.AgeSpeciesAvailabilityFlags);
        }

        // Agent check: hooks, switch, members found, the rule rows, counters.
        public static string TrickOrEggsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "trickoreggs result (switch " + (ShortcutOn("trickoreggs") ? "on" : "off") + "): would " + kToeWould + "=" + c[kToeWould]
                    + ", fixed " + kToeSkipped + "=" + c[kToeSkipped] + ", errors " + kToeErrors + "=" + c[kToeErrors]
                    + ", nonefound " + kToeNone + "=" + c[kToeNone];
                DiagLine(line);
                return line;
            }
            bool rows = TrickOrEggsCore.SkipEggRoll(true, true, true, false) && !TrickOrEggsCore.SkipEggRoll(true, true, true, true);
            return "trickoreggs " + what + ": hooks=" + EpSwapCount(typeof(ToeHook)) + "/1 switch=" + (ShortcutOn("trickoreggs") ? 1 : 0)
                + " members=" + (sToeVandal != null && sToeDone != null && sToeFail != null && sToeNext != null ? 1 : 0) + " rows=" + rows
                + " skipped=" + c[kToeSkipped] + " nonefound=" + c[kToeNone] + " would=" + c[kToeWould] + " errors=" + c[kToeErrors];
        }

        // Swapped onto TrickOrTreatSituation+CommitVandalism.Init: `this` is EA's child situation
        public class ToeHook
        {
            public void InitHook(TrickOrTreatSituation parent)
            {
                Sim v = null;
                bool skip = false;
                try
                {
                    v = sToeVandal.GetValue(this) as Sim;
                    bool known;
                    bool ok = ToeEggAgeOk(v, out known);
                    skip = TrickOrEggsCore.SkipEggRoll(true, v != null, known, ok);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kToeErrors]++; skip = false; }
                if (skip && !ShortcutOn("trickoreggs")) { PatchCounters()[kToeWould]++; skip = false; }
                if (!skip) { InitOrig(parent); return; }
                PatchCounters()[kToeSkipped]++;
                try
                {
                    // EA's second branch of CommitVandalism.Init, with EA's calls and callbacks
                    v.Motives.CreateMotive(CommodityKind.TrickOrTreatVandal);
                    List<InteractionInstance> list = v.Autonomy.FindActionsForCommodity(CommodityKind.TrickOrTreatVandal, 10, AutonomySearchType.Generic);
                    v.Motives.RemoveMotive(CommodityKind.TrickOrTreatVandal);
                    if (list.Count > 0)
                    {
                        InteractionInstance pick = RandomUtil.GetRandomObjectFromList(list);
                        Callback done = (Callback)Bind(typeof(Callback), this, sToeDone);
                        Callback fail = (Callback)Bind(typeof(Callback), this, sToeFail);
                        ((Situation)(object)this).ForceSituationSpecificInteraction(pick.Target, v, pick.InteractionDefinition, null, done, fail,
                            new InteractionPriority(InteractionPriorityLevel.UserDirected));
                    }
                    else
                    {
                        PatchCounters()[kToeNone]++;
                        sToeNext.Invoke(parent, null);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    // the group must not stall in this state: EA's own way on (as EA's OnFailure)
                    PatchCounters()[kToeErrors]++;
                    try { sToeNext.Invoke(parent, null); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kToeErrors]++; }
                }
            }
            public void InitOrig(TrickOrTreatSituation parent) { } // receives TrickOrTreatSituation+CommitVandalism.Init
        }
    }
}
