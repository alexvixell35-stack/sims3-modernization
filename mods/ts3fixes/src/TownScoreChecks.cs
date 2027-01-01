using System;
using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Harness checks of TownScore.cs (docs/11503). Nothing in the game is changed.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LaundryleaveCheck(string what) { return TscCheck("laundryleave", what, kTscLaundry); }
        public static object VenuelastplaceCheck(string what) { return TscCheck("venuelastplace", what, kTscLast); }
        public static object NightdayCheck(string what) { return TscCheck("nightday", what, kTscDay); }
        public static object VenuenowantCheck(string what) { return what == "asks" || what == "forget" ? TscAsks(what) : TscCheck("venuenowant", what, kTscNowant); }
        public static object FamilyfitsCheck(string what) { return TscCheck("familyfits", what, kTscFamily); }
        public static object StaffguestsCheck(string what) { return TscCheck("staffguests", what, kTscStaff); }

        // The shadow of venuenowant: every skipped lot is scored as well while venuenowantverify is on. mismatches must be 0.
        public static object VenuenowantShadow()
        {
            int[] c = PatchCounters();
            string line = "venuenowant shadow: checked " + kTscChecked + "=" + c[kTscChecked] + ", mismatches " + kTscMismatch + "=" + c[kTscMismatch];
            DiagLine(line);
            return line;
        }

        static bool TscOldAsk(Lot l) { return TscOnlyVisits(l.MetaAds) && TscWantsNobody(l); }

        static uint TscAskTime(List<Lot> lots, bool old)
        {
            uint t = SrcNowUs();
            for (int i = 0; i < 100; i++) foreach (Lot l in lots) if (old) TscOldAsk(l); else TscLeaveOut(l);
            return SrcNowUs() - t;
        }

        // asks: every community lot of the town is asked the old way and the way the hook asks now. A lot may be left out only when the old
        // answer says so, too. "Late" (EA scores a full lot once more) is allowed. The time is that of the lots that want somebody. The gain is
        // judged by the town's own asks since "forget", not by this loop. forget: the kept answers are dropped and the counts start at 0.
        static object TscAsks(string what)
        {
            string line = "venuenowant " + what + " (switch " + (ShortcutOn("venuenowant") ? "on" : "off") + "): ";
            try
            {
                if (what == "forget") { TscWorldLoad(); return line + "kept answers dropped"; }
                int asks = sTscAsks, hits = sTscKept;
                line += "in the town so far " + asks + " asks, " + hits + " answered from memory; ";
                sTscWanted.Clear();
                List<Lot> lots = new List<Lot>(), want = new List<Lot>();
                foreach (Lot l in LotManager.AllLots) if (l != null && l.IsCommunityLot && !l.IsWorldLot) lots.Add(l);
                int some = 0, wrong = 0, kept = sTscKept;
                Lot none = null;
                for (int pass = 0; pass < 2; pass++)
                    foreach (Lot l in lots)
                    {
                        bool old = TscOldAsk(l), now = TscLeaveOut(l);
                        if (old != now) wrong++;
                        if (pass > 0) continue;
                        if (old) none = l; else { some++; want.Add(l); }
                    }
                kept = sTscKept - kept;
                string late = "no lot wants nobody now, the late case not tested";
                if (none != null)
                {
                    long t = SimClock.CurrentTicks;
                    sTscWanted[none.LotId] = t - kTscKeepTicks + 1;
                    bool inside = TscLeaveOut(none);
                    sTscWanted[none.LotId] = t - kTscKeepTicks;
                    bool after = TscLeaveOut(none);
                    sTscWanted.Remove(none.LotId);
                    if (inside || !after) wrong++;
                    late = "a lot that just filled up is left out at once " + inside + ", after " + kTscKeepTicks + " ticks " + after;
                }
                uint o1 = TscAskTime(want, true), n1 = TscAskTime(want, false), n2 = TscAskTime(want, false), o2 = TscAskTime(want, true);
                // what the kept answers saved, less the look into the table that every ask pays
                long saved = some == 0 ? 0 : (hits * (long)(o1 + o2) - asks * (long)(n1 + n2)) / (200 * some);
                sTscAsks = asks;
                sTscKept = hits;
                line += "community lots " + lots.Count + ", want somebody " + some + ", second ask from memory " + kept + ", wrong answers " + wrong + ", " + late
                    + ", 100 rounds old/new " + o1 + "/" + n1 + " us, new/old " + n2 + "/" + o2 + " us, saved in the town about " + saved + " us; verdict: "
                    + (some == 0 ? "SETUP (no lot wants anybody)" : wrong > 0 || kept != some ? "WRONG" : n1 >= o1 || n2 >= o2 ? "NOT FASTER" : hits == 0 || saved <= 0 ? "NO GAIN IN TOWN" : "FIXED");
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // would / fixed / errors are three slots in a row
        static object TscCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = TscShare(30, 5, 5.6f) < 4 && TscShare(30, 0, 0.5f) == 30 && TscShare(8, 4, 5.6f) == 8 && TscShare(0, 5, 5.6f) == 0 && TscLastNight(true, 17, 4, 1) && !TscLastNight(true, 17, 4, 5) && !TscLastNight(true, 8, 20, 1) && !TscLastNight(false, 17, 4, 1)
                && TscFits(0, 3) == 0 && TscFits(0.5f, 3) == 1 && TscFits(2, 3) == 2 && TscFits(9, 3) == 3;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
