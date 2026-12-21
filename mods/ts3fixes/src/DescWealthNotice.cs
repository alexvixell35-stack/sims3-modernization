using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.TimeTravel;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // descwealthnotice / descwealthnoticehh (docs/2140) [verified, ilspycmd FutureDescendantService]: the "descendants have
    //   changed" notice on a money change scores another worth than the descendants do. FutureDescendantHouseholdInfo.
    //   CalculateHouseholdScores scores family funds (EA's kUseActiveHouseholdHomeLotValue is false) plus owned properties and
    //   seeds mPreviousHouseholdWealthScoreOnTNS with it; OnFundsChanged always scores CalculateTotalWorth() (funds plus the
    //   home lot) plus properties and compares the bands of the two. So the first money change after a future trip can show a
    //   notice although the descendants' band did not move, and later family-funds band moves can be missed while the house
    //   value holds the total. Fix: OnFundsChanged scores the same worth as CalculateHouseholdScores (it follows EA's own
    //   tunable). Every progenitor is a household Sim and the score is saved, so both switches must be on. Members missing or
    //   any error: EA's OnFundsChanged runs.
    //   Counters [10700] notice decisions changed, [10701] notices shown, [10702] errors (EA ran), [16180] would change (off).
    public static partial class Fixes
    {
        const BindingFlags kDwnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sDwnData = typeof(FutureDescendantService).GetField("sPersistableData", kDwnAll);
        static readonly FieldInfo sDwnUseLot = typeof(FutureDescendantService).GetField("kUseActiveHouseholdHomeLotValue", kDwnAll);
        static readonly MethodInfo sDwnBand = typeof(FutureDescendantService).GetMethod("CalculateWealthType", kDwnAll);
        static readonly MethodInfo sDwnTns = typeof(FutureDescendantService).GetMethod("ShowDescendantsChangedTns", kDwnAll, null,
            new Type[] { typeof(IMiniSimDescription), typeof(string) }, null);
        static FieldInfo sDwnActive;

        internal static string DwnMissing()
        {
            string m = "";
            if (sDwnData == null) m += "sPersistableData ";
            if (sDwnUseLot == null) m += "kUseActiveHouseholdHomeLotValue ";
            if (sDwnBand == null) m += "CalculateWealthType ";
            if (sDwnTns == null) m += "ShowDescendantsChangedTns ";
            if (sDwnData != null && DwnActiveField() == null) m += "ActiveDescendantHouseholdsInfo ";
            return m.Trim();
        }

        static FieldInfo DwnActiveField()
        {
            if (sDwnActive == null && sDwnData != null) sDwnActive = sDwnData.FieldType.GetField("ActiveDescendantHouseholdsInfo", kDwnAll);
            return sDwnActive;
        }

        static void ApplyDescWealthNotice()
        {
            string miss = DwnMissing();
            if (miss.Length > 0) { AppliedLog().Add("descwealthnotice: not found: " + miss); return; }
            Patch(typeof(FutureDescendantService), "OnFundsChanged", typeof(DescWealthNoticeHook), "FundsHook", "FundsOrig");
        }

        static int DwnBand(int score) { return (int)sDwnBand.Invoke(null, new object[] { score }); }

        public class DescWealthNoticeHook
        {
            public ListenerAction FundsHook(Event e)
            {
                List<FutureDescendantService.FutureDescendantHouseholdInfo> notify = null;
                List<int> scores = null;
                Sim sim = null;
                bool on = false;
                try
                {
                    // Off: the same read-only decision runs and only counts would-fix [16180]; EA's body runs unchanged.
                    on = ShortcutOn("descwealthnotice") && ShortcutOn("descwealthnoticehh");
                    if (GameStates.IsTravelling) return FundsOrig(e);
                    sim = e == null ? null : e.Actor as Sim;
                    if (!(e is FamilyFundsChangedEvent) || sim == null || sim.SimDescription == null) return FundsOrig(e);
                    object data = sDwnData.GetValue(null);
                    List<FutureDescendantService.FutureDescendantHouseholdInfo> active = data == null ? null
                        : DwnActiveField().GetValue(data) as List<FutureDescendantService.FutureDescendantHouseholdInfo>;
                    if (active == null) return FundsOrig(e);
                    Household h = Household.ActiveHousehold;
                    int worth = 0, eaWorth = 0;
                    if (h != null)
                    {
                        int props = h.RealEstateManager.GetValueOfAllProperties(), total = h.CalculateTotalWorth();
                        worth = DescWealthNoticeCore.Worth((bool)sDwnUseLot.GetValue(null), h.FamilyFunds, total, props);
                        eaWorth = total + props;
                    }
                    ulong id = sim.SimDescription.SimDescriptionId;
                    notify = new List<FutureDescendantService.FutureDescendantHouseholdInfo>();
                    scores = new List<int>();
                    foreach (FutureDescendantService.FutureDescendantHouseholdInfo item in active)
                    {
                        if (item == null || !item.IsSimAProgenitor(id)) continue;
                        int prev = DwnBand(item.mPreviousHouseholdWealthScoreOnTNS);
                        int score = h == null ? 0 : item.CalculateHouseholdWealthScore(worth);
                        bool ours = DescWealthNoticeCore.BandMoved(prev, DwnBand(score));
                        bool ea = DescWealthNoticeCore.BandMoved(prev, DwnBand(h == null ? 0 : item.CalculateHouseholdWealthScore(eaWorth)));
                        if (ours != ea) PatchCounters()[on ? 10700 : 16180]++;
                        if (ours) { notify.Add(item); scores.Add(score); }
                    }
                }
                catch (Exception) { PatchCounters()[10702]++; return FundsOrig(e); }
                if (!on) return FundsOrig(e);
                // EA's own actions for the households whose band moved (decided above, before anything changed).
                for (int i = 0; i < notify.Count; i++)
                {
                    try
                    {
                        notify[i].mPreviousHouseholdWealthScoreOnTNS = scores[i];
                        sDwnTns.Invoke((object)this, new object[] { sim.SimDescription, "GeneralDescendantChange" });
                        PatchCounters()[10701]++;
                    }
                    catch (Exception) { PatchCounters()[10702]++; }
                }
                return ListenerAction.Keep;
            }
            public ListenerAction FundsOrig(Event e) { return ListenerAction.Keep; }
        }
    }
}
