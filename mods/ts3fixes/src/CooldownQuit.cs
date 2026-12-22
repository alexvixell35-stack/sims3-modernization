using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cooldownquit (tuning kCooldownQuit, ON by default, restores EA intent; docs/2132).
    //
    // [verified, decompiled ScienceLab, CollegeOfArts, CollegeOfBusiness] Three rabbit hole interactions keep their
    // cooldown in a plain static that holds a time of the running save's clock, and nothing clears it at world quit:
    //   ScienceLab.CorrelateScientificData.mLastCorrelationTime (long, SimClock.CurrentTicks, -1 = never),
    //   CollegeOfArts.FindMakeShiftFurniture.sLastTimeUsed (float, elapsed minutes, -1 = never),
    //   CollegeOfBusiness.AttendBudgetClass.sCooldownDict (SimDescriptionId -> elapsed hours).
    // A second save loaded in the same session compares its own clock with the first save's time. When its clock is
    // behind, "now - last" is negative, so the cooldown test holds until its clock has passed the other save's time plus
    // the cooldown: days or weeks of "on cooldown" for an interaction nobody used. The business dictionary is keyed by
    // Sim id, so it hits when the same save (or a copy of it) is loaded again at an earlier time.
    // Fix: at world quit the three statics go back to EA's initial values (-1, -1, empty). Same shape as protestlastday.
    //
    // Counters: [28850] would (switch off, a static was set at quit), [28851] statics reset at quit, [28852] errors.
    public static partial class Fixes
    {
        const int kCdqWould = 28850, kCdqReset = 28851, kCdqErrors = 28852;
        static readonly Type sCdqLab = typeof(ScienceLab).GetNestedType("CorrelateScientificData", BindingFlags.NonPublic);
        static readonly Type sCdqArts = typeof(CollegeOfArts).GetNestedType("FindMakeShiftFurniture", BindingFlags.NonPublic);
        static readonly Type sCdqBiz = typeof(CollegeOfBusiness).GetNestedType("AttendBudgetClass", BindingFlags.NonPublic);
        static readonly FieldInfo sCdqLabTime = sCdqLab == null ? null : sCdqLab.GetField("mLastCorrelationTime", kStaticAll);
        static readonly FieldInfo sCdqArtsTime = sCdqArts == null ? null : sCdqArts.GetField("sLastTimeUsed", kStaticAll);
        static readonly FieldInfo sCdqBizDict = sCdqBiz == null ? null : sCdqBiz.GetField("sCooldownDict", kStaticAll);
        static bool sCdqHooked;
        static int[] sCdqC0;
        static int sCdqStage;
        static long sCdqLab0;
        static float sCdqArts0;

        static void ApplyCooldownQuit()
        {
            if (!ShortcutOn("cooldownquit")) return;
            if (sCdqLabTime == null || sCdqArtsTime == null || sCdqBizDict == null)
            {
                AppliedLog().Add("cooldownquit: not found: ScienceLab / CollegeOfArts / CollegeOfBusiness cooldown statics (EA's code stays)");
                return;
            }
            if (sCdqHooked) return;
            sCdqHooked = true;
            World.OnWorldQuitEventHandler += CdqWorldQuit;
        }

        // Pure (also used by the check): how many of the three statics hold a value of the save that is closing.
        internal static int CdqSet(long labTicks, float artsMinutes, int bizEntries)
        {
            return (labTicks != -1L ? 1 : 0) + (artsMinutes >= 0f ? 1 : 0) + (bizEntries > 0 ? 1 : 0);
        }

        static int CdqLive()
        {
            IDictionary d = sCdqBizDict.GetValue(null) as IDictionary;
            return CdqSet((long)sCdqLabTime.GetValue(null), (float)sCdqArtsTime.GetValue(null), d == null ? 0 : d.Count);
        }

        // The quit step. Returns what it did (for the check's line).
        static string CdqReset()
        {
            int set = CdqLive();
            if (set == 0) return "nothing set";
            if (!ShortcutOn("cooldownquit")) { PatchCounters()[kCdqWould]++; return set + " cooldown statics left"; }
            sCdqLabTime.SetValue(null, -1L);
            sCdqArtsTime.SetValue(null, -1f);
            IDictionary d = sCdqBizDict.GetValue(null) as IDictionary;
            if (d != null) d.Clear();
            PatchCounters()[kCdqReset] += set;
            return set + " cooldown statics reset";
        }

        static void CdqWorldQuit(object sender, EventArgs e)
        {
            try { CdqReset(); }
            catch (Exception) { PatchCounters()[kCdqErrors]++; }
        }

        // CooldownQuitCheck run|result|setup|trigger|read.
        //   setup / trigger / read: the forced repro (cooldownquit-force). setup writes a time far ahead of this save's
        //     clock into the two time statics (what a later save leaves behind) and a far-ahead entry under key 0 into
        //     the business dictionary; trigger runs the quit step; read: BROKEN = statics still set, FIXED = all at EA's
        //     initial values. The two times are put back and the key 0 entry removed afterwards.
        public static object CooldownQuitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("cooldownquit");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 28850=" + c[kCdqWould] + ", fixed 28851=" + c[kCdqReset] + ", errors 28852=" + c[kCdqErrors];
            try
            {
                if (what == "result")
                {
                    string line = "cooldownquit result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                bool found = sCdqLabTime != null && sCdqArtsTime != null && sCdqBizDict != null;
                if (what == "run")
                {
                    bool rows = CdqSet(-1L, -1f, 0) == 0 && CdqSet(5L, -1f, 0) == 1 && CdqSet(-1L, 0f, 2) == 2 && CdqSet(9L, 3f, 1) == 3;
                    return "cooldownquit check (" + sw + "): rows=" + rows + "; live: set " + (found ? CdqLive().ToString() : "?") + "/3; handlers=" + sCdqHooked
                        + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (!found) return "cooldownquit force " + what + " refused: cooldown statics not found";
                IDictionary dict = sCdqBizDict.GetValue(null) as IDictionary;
                if (what == "setup")
                {
                    if (dict == null) return "cooldownquit force setup refused: no business cooldown dictionary";
                    if (sCdqStage == 0) { sCdqLab0 = (long)sCdqLabTime.GetValue(null); sCdqArts0 = (float)sCdqArtsTime.GetValue(null); }
                    sCdqLabTime.SetValue(null, SimClock.CurrentTicks + 100000000L);
                    sCdqArtsTime.SetValue(null, SimClock.ElapsedTime(TimeUnit.Minutes) + 1000000f);
                    dict[(ulong)0] = SimClock.ElapsedTime(TimeUnit.Hours) + 100000f;
                    sCdqC0 = (int[])c.Clone();
                    sCdqStage = 1;
                    return "cooldownquit force setup, " + sw + ": " + CdqLive() + " cooldown statics hold a later save's time";
                }
                if (what == "trigger")
                {
                    if (sCdqStage != 1) return "cooldownquit force trigger refused: run setup first";
                    string did = CdqReset();
                    sCdqStage = 2;
                    return "cooldownquit force trigger, " + sw + ": quit step: " + did;
                }
                if (what == "read")
                {
                    if (sCdqStage != 2) return "cooldownquit force read refused: run setup and trigger first";
                    int set = CdqLive();
                    int would = c[kCdqWould] - sCdqC0[kCdqWould], reset = c[kCdqReset] - sCdqC0[kCdqReset], err = c[kCdqErrors] - sCdqC0[kCdqErrors];
                    string verdict = set > 0 && would > 0 ? "BROKEN" : on && set == 0 && reset > 0 ? "FIXED" : "NOBUG";
                    if (set > 0) { sCdqLabTime.SetValue(null, sCdqLab0); sCdqArtsTime.SetValue(null, sCdqArts0); }
                    if (dict != null && dict.Contains((ulong)0)) dict.Remove((ulong)0);
                    sCdqStage = 0;
                    return "cooldownquit force (" + sw + "): cooldown statics still set " + set + "/3; deltas would 28850=" + would + ", fixed 28851=" + reset
                        + ", errors 28852=" + err + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kCdqErrors]++; return "cooldownquit " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "cooldownquit <run|result|setup|trigger|read>";
        }
    }
}
