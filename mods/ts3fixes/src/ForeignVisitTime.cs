using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // foreignvisittime (tuning kForeignVisitTime, ON by default, EA bug fix; docs/3603).
    //
    // [verified, decompiled Phone.CallInviteOverForeignVisitors.OnCallConnected] The visitors' start is
    // 24 - (hour - kForeignVisitorArrivalTime) hours from now (arrival 9:00), plus 24 when under 1 h. That is right after 9:00
    // but before 8:00 it adds a day: a call at 7:00 gives 26 h, so the visitors come tomorrow at 9:00 while the dialog says
    // "9 AM" and the player expects today. EA writes the same idea correctly with two branches in CallThrowParty
    // (Phone.cs), Podium and Megaphone: hour > T ? 24 - (hour - T) : T - hour, then +24 when under 1 h.
    // Fix: OnCallConnected uses that two-branch form, keeping EA's "at least 1 h ahead" rule; every other step (the checks,
    // EA's dialog text, the ForeignVisitorsSituation with the picked guests) is EA's. Calls from 8:00 on are unchanged
    // (the two forms agree there), so the hook hands those to EA's method untouched. No tuning changes, no Sim moved.
    //
    // Counters: [35230] would (a call before 8:00 got tomorrow, runtime switch off), [35231] arrivals set to today,
    // [35232] errors.
    public static partial class Fixes
    {
        const int kFvWould = 35230, kFvFixed = 35231, kFvErrors = 35232;
        const BindingFlags kFvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sFvType = typeof(Phone).GetNestedType("CallInviteOverForeignVisitors", kFvAll);
        static readonly FieldInfo sFvSims = sFvType == null ? null : sFvType.GetField("mSimsToCall", kFvAll);
        static readonly FieldInfo sFvArrival = typeof(Phone).GetField("kForeignVisitorArrivalTime", kFvAll);

        static void ApplyForeignVisitTime()
        {
            if (!ShortcutOn("foreignvisittime")) return;
            if (sFvType == null || sFvSims == null || sFvArrival == null) { AppliedLog().Add("foreignvisittime: members not found"); return; }
            Patch(sFvType, "OnCallConnected", typeof(ForeignVisitTimeHook), "ConnectedHook", "ConnectedOrig");
        }

        // Pure: EA's hours until the arrival, and the two-branch form EA uses for parties and protests.
        internal static float FvEaHours(float hour, float arrival)
        {
            float n = 24f - (hour - arrival);
            return n < 1f ? n + 24f : n;
        }
        internal static float FvHours(float hour, float arrival)
        {
            float n = hour > arrival ? 24f - (hour - arrival) : arrival - hour;
            return n < 1f ? n + 24f : n;
        }

        public class ForeignVisitTimeHook
        {
            public Phone.Call.ConversationBehavior ConnectedHook()
            {
                try
                {
                    Phone.Call self = (Phone.Call)(object)this;
                    float arrival = (float)sFvArrival.GetValue(null), hour = SimClock.HoursPassedOfDay;
                    float ea = FvEaHours(hour, arrival), fix = FvHours(hour, arrival);
                    if (Math.Abs(ea - fix) < 0.001f || self.Actor == null || self.Actor.LotHome == null || !self.Actor.IsSelectable) return ConnectedOrig();
                    if (!ShortcutOn("foreignvisittime")) { PatchCounters()[kFvWould]++; return ConnectedOrig(); }
                    List<MiniSimDescription> guests = sFvSims.GetValue(this) as List<MiniSimDescription>;
                    if (guests == null) return ConnectedOrig();
                    // EA's own steps, with the arrival time of the two-branch form
                    DateAndTime start = SimClock.CurrentTime() + new DateAndTime(SimClock.ConvertToTicks(fix, TimeUnit.Hours));
                    string key = GameUtils.IsInstalled(ProductVersion.EP9) ? "Gameplay/Situations/Party:InviteVisitorsTitle" : "Gameplay/Situations/Party:InviteForeignVisitorsTitle";
                    PatchCounters()[kFvFixed]++;
                    SimpleMessageDialog.Show(Localization.LocalizeString(key), Localization.LocalizeString("Gameplay/Situations/Party:InviteForeignVisitorsStart", arrival), ModalDialog.PauseMode.PauseSimulator);
                    new ForeignVisitorsSituation(self.Actor.LotHome, self.Actor, new List<MiniSimDescription>(guests), start);
                    return Phone.Call.ConversationBehavior.ExpressSatisfaction;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvErrors]++; }
                return Phone.Call.ConversationBehavior.JustHangUp;
            }
            public Phone.Call.ConversationBehavior ConnectedOrig() { return Phone.Call.ConversationBehavior.JustHangUp; } // the original
        }

        // ForeignVisitTimeCheck run: the pure rows (7:00 today, 10:00 tomorrow, 8:30 next day as EA); result: the counter line.
        public static object ForeignVisitTimeCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "foreignvisittime result (switch " + (ShortcutOn("foreignvisittime") ? "on" : "off") + "): would 35230=" + c[kFvWould]
                    + ", fixed 35231=" + c[kFvFixed] + ", errors 35232=" + c[kFvErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "foreignvisittime <run|result>";
            bool on = ShortcutOn("foreignvisittime");
            bool rows = FvEaHours(7f, 9f) == 26f && FvHours(7f, 9f) == 2f && FvEaHours(10f, 9f) == 23f && FvHours(10f, 9f) == 23f
                && FvHours(8.5f, 9f) == FvEaHours(8.5f, 9f) && FvHours(3f, 9f) == 6f;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "foreignvisittime check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; would 35230=" + c[kFvWould]
                + ", fixed 35231=" + c[kFvFixed] + ", errors 35232=" + c[kFvErrors];
        }
    }
}
