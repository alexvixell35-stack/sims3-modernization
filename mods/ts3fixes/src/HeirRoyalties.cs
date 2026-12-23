using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // A dead writer's royalties (docs/12224). OFF by default: our choice, not a clear EA bug. No tuning value changes.
    // [verified, decompiled].
    //
    //   heirroyalties  [114209-114211] OFF: the household a writer died in gets the weekly payments that are left
    //
    // The weekly alarm returns when the writer has no Sim, before it counts, and it is saved with the game: the payments wait for good.
    // The gravestone holds, and saves, the household he died in (mOriginalHouseholdId), so nothing new is stored.
    // A living writer without a Sim (boarding school, a trip) stays as EA has it: his payments wait until he is back.
    public static partial class Fixes
    {
        const int kHryPay = 114209;
        const BindingFlags kHryAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HryDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HryTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HryDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HryHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sHrySkill = typeof(Writing.RoyaltyAlarm).GetField("mSkill", kHryAll);
        static readonly FieldInfo sHryLength = typeof(Writing).GetField("kRoyaltyLength", kHryAll);

        static void ApplyHeirRoyalties()
        {
            if (!ShortcutOn("heirroyalties") || !HryHave("heirroyalties", sHrySkill, "RoyaltyAlarm.mSkill") || !HryHave("heirroyalties", sHryLength, "Writing.kRoyaltyLength")) return;
            Patch(typeof(Writing.RoyaltyAlarm), "AlarmCallBack", Type.EmptyTypes, typeof(HryPayHook), "PayHook", "PayOrig");
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------------

        // Dead and in no household of his own: a ghost who lives with a family is paid by EA.
        internal static bool HryGone(bool dead, bool livesInHousehold) { return dead && !livesInHousehold; }

        // EA's count: the payment just made was the last one.
        internal static bool HryLast(int timesPaid, int length) { return timesPaid >= length; }

        static bool HryIsHome(Household h) { return h != null && !h.IsSpecialHousehold && h.AllSimDescriptions.Count > 0; }

        // True when the household was paid. False: EA's own step runs.
        static bool HryPay(Writing.RoyaltyAlarm a)
        {
            Writing w = sHrySkill.GetValue(a) as Writing;
            SimDescription d = w == null ? null : w.SkillOwner;
            if (d == null || a.RoyaltyList == null || a.RoyaltyList.Count == 0 || !HryGone(d.IsDead, HryIsHome(d.Household)) || !GameUtils.IsCurrentWorldLivable()) return false;
            Urnstone grave = Urnstone.FindGhostsGrave(d);
            Household heirs = grave == null ? null : grave.OriginalHousehold;  // the service household when his is gone
            if (!HryIsHome(heirs)) return false;
            if (!HryTry("heirroyalties", kHryPay)) return false;
            int length = (int)sHryLength.GetValue(null), sum = 0;
            string books = string.Empty;
            List<RoyaltyInfo> done = new List<RoyaltyInfo>();
            foreach (RoyaltyInfo r in a.RoyaltyList)
            {
                sum += r.RoyaltyAmount;
                if (HryLast(++r.TimesPaid, length)) done.Add(r);
                books += "\u2022 " + r.BookTitle + ": " + Localization.LocalizeString("Ui/Global/Money:Money", r.RoyaltyAmount) + "\n";
            }
            if (a.RoyaltyList.Count > 5) books = string.Empty;  // EA's limit for the list in the message
            int before = heirs.FamilyFunds;
            heirs.ModifyFamilyFunds(sum);
            HryDone(sum == 0 || heirs.FamilyFunds > before || before >= 99999999, kHryPay);
            foreach (RoyaltyInfo r in done)
            {
                w.WeeklyRoyaltyTotal -= r.RoyaltyAmount;
                a.RoyaltyList.Remove(r);
            }
            if (a.RoyaltyList.Count == 0) a.RemoveRoyaltyAlarm();
            if (heirs.IsActive)
            {
                Audio.StartSound("sting_completion_collecection");
                StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(d.IsFemale, "Gameplay/Skills/Writing:RoyaltyTNS", d, sum, books), StyledNotification.NotificationStyle.kGameMessagePositive));
            }
            return true;
        }

        public class HryPayHook
        {
            public void PayHook()
            {
                bool paid = false;
                try { paid = HryPay((Writing.RoyaltyAlarm)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHryPay + 2]++; }
                if (!paid) PayOrig();
            }
            public void PayOrig() { }
        }
    }
}
