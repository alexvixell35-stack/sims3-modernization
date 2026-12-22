using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // singagrampick / singagramrefund (tunings kSingAGramPick / kSingAGramRefund, ON by default, EA bug fixes; docs/3607).
    //
    // [verified, decompiled Phone.CallForSingAGram, SingerCareer.SingAGram, InteractionQueue.CleanupInteraction]
    // Phone > Services > Sing-a-gram lists every instantiated Sim the caller has a relationship with (pets out, and for the
    // Romantic gram teens and up), charges the price in OnCallConnected and sends an NPC singer whose SingerCareer.SingAGram
    // targets that Sim at the lot the Sim is on at order time.
    //   pick: SingAGram's own Definition.Test refuses a toddler or younger target, a child for the Romantic gram and a target
    //     with ShowSocialsOnSim off, but the NPC singer skips that Test (a.IsNPC && !isAutonomous returns true at once) and
    //     the phone picker never runs it. A Sim inside a rabbit hole is listed too, and the car goes to the rabbit hole's lot.
    //     Fix: the picker leaves out the rows SingAGram's Test would refuse plus Sims in a rabbit-hole posture.
    //   refund: SingAGram.Run returns false with no notice before StandardEntry when the jig finds no spot near the target or
    //     the singer cannot route to it (target moved on, hidden, unroutable), and a queued gram that is cancelled or reset
    //     never runs; the ordering household paid up front and gets nothing. Fix: a phone-ordered gram (OrderingSim set, which
    //     only CallForSingAGram does) that is cleaned up without reaching StandardEntry refunds EA's own price for that gram
    //     once. A gram that was performed, the failed-performance roll included, is never refunded (EA's design).
    // No Sim is moved, no tuning changed, no player order overridden.
    //
    // Counters: pick [35270] would (rows EA would list, runtime switch off), [35271] rows left out, [35272] errors;
    // refund [35273] would (switch off), [35274] grams refunded, [35275] simoleons refunded, [35276] errors.
    public static partial class Fixes
    {
        const int kSgpWould = 35270, kSgpFixed = 35271, kSgpErrors = 35272;
        const int kSgrWould = 35273, kSgrFixed = 35274, kSgrMoney = 35275, kSgrErrors = 35276;
        const BindingFlags kSgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSgCall = typeof(Phone).GetNestedType("CallForSingAGram", kSgAll);
        static readonly Type sSgDef = sSgCall != null ? sSgCall.GetNestedType("Definition", kSgAll) : null;
        static readonly FieldInfo sSgDefGram = sSgDef != null ? sSgDef.GetField("selectedSingAGram", kSgAll) : null;
        static readonly FieldInfo sSgOrdering = typeof(SingerCareer.SingAGram).GetField("mOrderingSim", kSgAll);
        static readonly FieldInfo sSgGram = typeof(SingerCareer.SingAGram).GetField("mSingAGram", kSgAll);
        static readonly string[] sSgPriceFields = { "kPriceOfCelebration", "kPriceOfCheerUp", "kPriceOfRomantic", "kPriceOfYouAreSpecial" };

        static void ApplySingAGramPhone()
        {
            if (ShortcutOn("singagrampick"))
            {
                if (sSgDef == null || sSgDefGram == null) AppliedLog().Add("singagrampick: Phone.CallForSingAGram.Definition not found, not patched");
                else Patch(sSgDef, "PopulatePieMenuPicker", typeof(SingAGramPickHook), "PickHook", "PickOrig");
            }
            if (ShortcutOn("singagramrefund"))
            {
                if (sSgOrdering == null || sSgGram == null || sSgCall == null) AppliedLog().Add("singagramrefund: SingAGram.mOrderingSim / mSingAGram not found, not patched");
                else Patch(typeof(SingerCareer.SingAGram), "Cleanup", typeof(SingAGramRefundHook), "CleanupHook", "CleanupOrig");
            }
        }

        // Pure (also used by the check): SingAGram.Definition.Test's target rules, plus a rabbit hole.
        internal static bool SgpDrop(bool toddlerOrBelow, bool childOrBelow, bool romantic, bool showSocials, bool inRabbitHole)
        {
            return toddlerOrBelow || (romantic && childOrBelow) || !showSocials || inRabbitHole;
        }

        // Pure: refund a gram that was ordered by phone and cleaned up before it was performed.
        internal static bool SgrRefund(bool ordered, bool performed, int price)
        {
            return ordered && !performed && price > 0;
        }

        // EA's price for a gram (CallForSingAGram's tunables, read, never changed); 0 when unknown.
        internal static int SgPrice(int gram)
        {
            if (sSgCall == null || gram < 0 || gram >= sSgPriceFields.Length) return 0;
            FieldInfo f = sSgCall.GetField(sSgPriceFields[gram], kSgAll);
            return f != null ? (int)f.GetValue(null) : 0;
        }

        internal static bool SgpDropSim(Sim s, bool romantic)
        {
            if (s == null || s.SimDescription == null) return false;
            SimDescription d = s.SimDescription;
            return SgpDrop(d.ToddlerOrBelow, d.ChildOrBelow, romantic, d.ShowSocialsOnSim, s.SimInRabbitHolePosture);
        }

        public class SingAGramPickHook
        {
            public void PickHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                PickOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                try
                {
                    if (listObjs == null) return;
                    bool romantic = (SingerCareer.SingAGrams)sSgDefGram.GetValue(this) == SingerCareer.SingAGrams.Romantic;
                    bool on = ShortcutOn("singagrampick");
                    foreach (ObjectPicker.TabInfo tab in listObjs)
                    {
                        if (tab == null || tab.RowInfo == null) continue;
                        for (int i = tab.RowInfo.Count - 1; i >= 0; i--)
                        {
                            ObjectPicker.RowInfo row = tab.RowInfo[i];
                            if (row == null || !SgpDropSim(row.Item as Sim, romantic)) continue;
                            if (!on) { PatchCounters()[kSgpWould]++; continue; }
                            tab.RowInfo.RemoveAt(i);
                            PatchCounters()[kSgpFixed]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgpErrors]++; }
            }
            public void PickOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            { listObjs = null; headers = null; NumSelectableRows = 0; } // the original
        }

        public class SingAGramRefundHook
        {
            public void CleanupHook()
            {
                try
                {
                    SingerCareer.SingAGram g = (SingerCareer.SingAGram)(object)this;
                    Sim ordering = sSgOrdering.GetValue(g) as Sim;
                    int price = SgPrice((int)(SingerCareer.SingAGrams)sSgGram.GetValue(g));
                    if (SgrRefund(ordering != null, g.StandardEntryCalled, price))
                    {
                        if (!ShortcutOn("singagramrefund")) PatchCounters()[kSgrWould]++;
                        else if (ordering.SimDescription != null)
                        {
                            sSgOrdering.SetValue(g, null);  // once: Cleanup can run again on a reset
                            ordering.SimDescription.ModifyFunds(price);
                            PatchCounters()[kSgrFixed]++;
                            PatchCounters()[kSgrMoney] += price;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgrErrors]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { } // the original
        }

        // SingAGramPickCheck result: the picker counter line.
        public static object SingAGramPickCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != "result") return SingAGramRefundCheck(what);
            string line = "singagrampick result (switch " + (ShortcutOn("singagrampick") ? "on" : "off") + "): would 35270=" + c[kSgpWould]
                + ", fixed 35271=" + c[kSgpFixed] + ", errors 35272=" + c[kSgpErrors];
            DiagLine(line);
            return line;
        }

        // SingAGramRefundCheck run: the pure rows and EA's prices; result: the refund counter line.
        public static object SingAGramRefundCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "singagramrefund result (switch " + (ShortcutOn("singagramrefund") ? "on" : "off") + "): would 35273=" + c[kSgrWould]
                    + ", fixed 35274=" + c[kSgrFixed] + ", simoleons 35275=" + c[kSgrMoney] + ", errors 35276=" + c[kSgrErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "singagram <run|result>";
            bool rows = SgpDrop(true, true, false, true, false) && SgpDrop(false, true, true, true, false) && !SgpDrop(false, true, false, true, false)
                && SgpDrop(false, false, false, false, false) && SgpDrop(false, false, false, true, true) && !SgpDrop(false, false, true, true, false)
                && SgrRefund(true, false, 100) && !SgrRefund(true, true, 100) && !SgrRefund(false, false, 100) && !SgrRefund(true, false, 0)
                && SgPrice(0) > 0 && SgPrice(3) > 0 && SgPrice(-1) == 0;
            return "singagramphone check: rows=" + rows + ", prices " + SgPrice(0) + "/" + SgPrice(1) + "/" + SgPrice(2) + "/" + SgPrice(3)
                + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
