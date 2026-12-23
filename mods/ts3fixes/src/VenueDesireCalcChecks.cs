using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;

namespace Ts3Fixes
{
    // venuedesireconst / venuedesirefn harness check (docs/3025). Read-only: EA's population math is pure for these calls.
    public static partial class Fixes
    {
        delegate bool VdTryFn(int populationType, out DesireCurve curve);  // VenuePopulationCurveType as int, as in CurveHook
        // VenueDesireCalcCheck run: the curve-index rows (EA's TryGetDesireCurve mapping for all 16 types, downtown and full
        //   moon on and off), then live: for every public venue with a tuning and every hour 0-23, DesiredNumSims through the
        //   hooks against EA's own method (the hooks pass through while sVdBypass is set), bit for bit, and TryGetDesireCurve
        //   for all 16 types of every venue tuning (answer and curve object). A difference counts into the errors counters.
        //   result  one line "venuedesirecalc result (const on|off, fn on|off): ..." (also to ts3native.log)
        public static object VenueDesireCalcCheck(string what)
        {
            int[] c = PatchCounters();
            bool cst = ShortcutOn("venuedesireconst"), fn = ShortcutOn("venuedesirefn");
            string sw = "const " + (cst ? "on" : "off") + ", fn " + (fn ? "on" : "off");
            string counters = "const would 31800=" + c[kVdcWould] + ", fixed 31801=" + c[kVdcFixed] + ", errors 31802=" + c[kVdcErrors]
                + ", fills 31803=" + c[kVdcFills] + "; fn would 31810=" + c[kVdfWould] + ", fixed 31811=" + c[kVdfFixed] + ", errors 31812=" + c[kVdfErrors]
                + ", invoke kept 31813=" + c[kVdfInvoke] + ", bound 31814=" + c[kVdfBinds];
            if (what == "result")
            {
                string line = "venuedesirecalc result (" + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "venuedesirecalc <run|result>";
            bool rows = VdCurveIndex(0, false, false) == 0 && VdCurveIndex(3, false, true) == 11 && VdCurveIndex(1, true, false) == 5
                && VdCurveIndex(2, true, true) == 14 && VdCurveIndex(4, false, false) == -1 && VdCurveIndex(7, false, true) == -1
                && VdCurveIndex(6, true, false) == 6 && VdCurveIndex(5, true, true) == 13 && VdCurveIndex(9, false, false) == 9
                && VdCurveIndex(12, true, true) == 12;
            MethodInfo tryCurve = typeof(MetaAutonomyTuning).GetMethod("TryGetDesireCurve", BindingFlags.Instance | BindingFlags.NonPublic);
            int venues = 0, fnVenues = 0, compares = 0, diffs = 0;
            Dictionary<MetaAutonomyTuning, bool> seen = new Dictionary<MetaAutonomyTuning, bool>();
            foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
            {
                MetaAutonomyTuning t = v != null ? MetaAutonomyManager.GetTuning(v.GetMetaAutonomyVenueType()) : null;
                if (t == null) continue;
                venues++;
                if (t.DesiredSimFunction != null && v is RabbitHole) fnVenues++;
                for (int h = 0; h < 24; h++)
                {
                    float ours = t.DesiredNumSims(v, h, true), ea;
                    sVdBypass = true;
                    try { ea = t.DesiredNumSims(v, h, true); }
                    finally { sVdBypass = false; }
                    compares++;
                    if (!TuningMemo.SameFloat(ours, ea)) diffs++;
                }
                if (tryCurve == null || seen.ContainsKey(t)) continue;
                seen[t] = true;
                VdTryFn curve = (VdTryFn)Bind(typeof(VdTryFn), t, tryCurve);  // not Invoke: CurveHook sits on it
                for (int k = 0; k < 16; k++)
                {
                    DesireCurve d1, d2;
                    bool r1 = curve(k, out d1), r2;
                    sVdBypass = true;
                    try { r2 = curve(k, out d2); }
                    finally { sVdBypass = false; }
                    compares++;
                    if (r1 != r2 || !ReferenceEquals(d1, d2)) diffs++;
                }
            }
            if (diffs > 0) { if (cst) c[kVdcErrors] += diffs; if (fn) c[kVdfErrors] += diffs; }
            if (cst) c[kVdcChecks] += compares;
            if (fn) c[kVdfChecks] += compares;
            string verdict = !rows ? "UNEXPECTED" : diffs > 0 ? "MISMATCH" : "SAME";
            return "venuedesirecalc check (" + sw + "): rows=" + rows + "; live: " + venues + " venues with a tuning, " + fnVenues + " with a desire function; "
                + compares + " answers compared with EA's, " + diffs + " differ; verdict: " + verdict + "; " + counters;
        }
    }
}
