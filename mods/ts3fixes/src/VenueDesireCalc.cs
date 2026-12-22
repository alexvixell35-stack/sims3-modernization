using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Venue population math (docs/3025): two exact cuts in MetaAutonomyTuning's desired-Sim count, which every venue score,
    // Lot.HowMuchItWantsSimToCome, BakeSaleTable and the hourly MetaAutonomyManager.CalculateTotalDesiredNumSims (24 hours x
    // every public venue) run.
    //
    // venuedesireconst (tuning kVenueDesireConst, ON): [verified, decompiled MetaAutonomyTuning] DesiredNumSims asks the
    //   engine for the processor level on every call (GetCapForSimsBasedOnDeviceConfiguration -> DeviceConfig.GetProcessorLevel,
    //   a native call), and TryGetDesireCurve and GetSimCountForVenueWithCustomDesireFunction each ask for the world type
    //   (GameUtils.IsDowntownWorld) and the moon (SimClock.IsFullMoon -> World.GetLunarPhase). The hooks keep the cap once per
    //   session (the device rating does not change while the game runs), the world type once per world (cleared at world
    //   load finish and quit) and the full-moon answer once per sim tick (TickStamp: also rebuilt after 100 ms of wall time,
    //   so a phase set from the options panel while paused shows at once), then run EA's own selection steps.
    // venuedesirefn (tuning kVenueDesireFn, ON): GetSimCountForVenueWithCustomDesireFunction calls the venue tuning's 'Time'
    //   function (Theatre / Stadium / EquestrianCenter IsShowing(RabbitHole, float)) by MethodBase.Invoke with a new object[]
    //   and a boxed float and bool on every call. The hook binds a typed delegate once per MethodInfo and calls that. EA's
    //   Invoke stays the path when no delegate binds (a mod's function with another signature) or the venue is not a
    //   RabbitHole (Invoke's own argument error then comes as before). An exception from the function comes wrapped in a
    //   TargetInvocationException, as Invoke wraps it.
    // Off the sim thread (the [AutShadow] worker) every hook runs the game's method: no memo writes there, and docs/122 H5
    // (AutShadow's AutDesireHook on the same method, stacked) still aborts `desirefn` on the worker whichever swap is outer.
    // Hooks go in only when a switch is on at load (ApplyTuned); the runtime switch picks EA's path per call.
    //
    // Counters: venuedesireconst [31800] would (runtime switch off: an engine read the memo would answer), [31801] fixed
    // (answers from the memo), [31802] errors (a check found an answer that differs from EA's), [31803] memo fills,
    // [31804] world clears, [31805] check compares. venuedesirefn [31810] would (runtime switch off: Invoke), [31811] fixed
    // (typed delegate calls), [31812] errors (bind threw, or a check found a different answer), [31813] EA's Invoke kept
    // (no delegate for this function or the venue is no RabbitHole), [31814] delegates bound, [31815] check compares.
    // Check: VenueDesireCalcChecks.cs.
    public static partial class Fixes
    {
        const int kVdcWould = 31800, kVdcFixed = 31801, kVdcErrors = 31802, kVdcFills = 31803, kVdcClears = 31804, kVdcChecks = 31805;
        const int kVdfWould = 31810, kVdfFixed = 31811, kVdfErrors = 31812, kVdfInvoke = 31813, kVdfBinds = 31814, kVdfChecks = 31815;

        static bool sVdBypass;                 // the check's EA reference calls
        static bool sVdCapKnown;
        static float sVdCap;
        static int sVdDowntown = -1;           // -1 not read in this world, else 0 / 1
        static bool sVdFullMoon;
        static readonly TickStamp sVdMoon = new TickStamp();
        delegate bool VdDesireFn(RabbitHole venue, float hours24);
        static readonly Dictionary<MethodInfo, VdDesireFn> sVdFns = new Dictionary<MethodInfo, VdDesireFn>();  // null value: does not bind

        static void ApplyVenueDesireCalc()
        {
            bool cst = ShortcutOn("venuedesireconst"), fn = ShortcutOn("venuedesirefn");
            if (!cst && !fn) return;
            if (cst)
            {
                Patch(typeof(MetaAutonomyTuning), "GetCapForSimsBasedOnDeviceConfiguration", Type.EmptyTypes, typeof(VdcCapHook), "CapHook", "CapOrig");
                Patch(typeof(MetaAutonomyTuning), "TryGetDesireCurve", null, typeof(VdcCurveHook), "CurveHook", "CurveOrig");
                World.OnWorldLoadFinishedEventHandler += delegate { VdClear(); };
                World.OnWorldQuitEventHandler += delegate { VdClear(); };
            }
            Patch(typeof(MetaAutonomyTuning), "GetSimCountForVenueWithCustomDesireFunction", null, typeof(VdCountHook), "CountHook", "CountOrig");
        }

        static void VdClear()
        {
            if (sVdDowntown >= 0) PatchCounters()[kVdcClears]++;
            sVdDowntown = -1;
            sVdMoon.Reset();
        }

        static bool VdDowntown(int[] c)
        {
            if (sVdDowntown < 0) { sVdDowntown = GameUtils.IsDowntownWorld() ? 1 : 0; c[kVdcFills]++; }
            else c[kVdcFixed]++;
            return sVdDowntown == 1;
        }

        static bool VdFullMoon(int[] c)
        {
            if (sVdMoon.Renew(SimClock.CurrentTicks, null, System.Environment.TickCount)) { sVdFullMoon = SimClock.IsFullMoon(); c[kVdcFills]++; }
            else c[kVdcFixed]++;
            return sVdFullMoon;
        }

        // Pure (also used by the check): EA's TryGetDesireCurve index for a population type (VenuePopulationCurveType as int:
        // 0-3 plain, 4-7 _Downtown, 8-11 _FullMoon, 12-15 _Downtown_FullMoon) in a world that is or is not downtown and a
        // night that is or is not a full moon. -1 = no curve (a _Downtown type outside a downtown world). The length test
        // EA makes first, and a negative type (EA indexes the array with it and throws), stay with the caller.
        internal static int VdCurveIndex(int type, bool downtown, bool fullMoon)
        {
            if (type >= 4 && type <= 7 && !downtown) return -1;
            if (downtown && type >= 0 && type <= 3) type += 4;
            if (fullMoon && type >= 0 && type <= 7) type += 8;
            return type;
        }

        // EA's count pick of GetSimCountForVenueWithCustomDesireFunction once the function said "showing".
        static float VdCount(MetaAutonomyTuning t, bool downtown, bool fullMoon, bool here)
        {
            if (downtown)
                return here ? (fullMoon ? t.DowntownDesiredSimsCountWhenActiveHouseholdIsHereDuringFullMoon : t.DowntownDesiredSimsCountWhenActiveHouseholdIsHere)
                            : (fullMoon ? t.DowntownDesiredSimsCountWhenActiveHouseholdIsNotHereDuringFullMoon : t.DowntownDesiredSimsCountWhenActiveHouseholdIsNotHere);
            return here ? (fullMoon ? t.DesiredSimsCountWhenActiveHouseholdIsHereDuringFullMoon : t.DesiredSimsCountWhenActiveHouseholdIsHere)
                        : (fullMoon ? t.DesiredSimsCountWhenActiveHouseholdIsNotHereDuringFullMoon : t.DesiredSimsCountWhenActiveHouseholdIsNotHere);
        }

        static VdDesireFn VdBind(MethodInfo m, int[] c)
        {
            VdDesireFn f;
            if (sVdFns.TryGetValue(m, out f)) return f;
            try { f = Delegate.CreateDelegate(typeof(VdDesireFn), m) as VdDesireFn; }
            catch (ArgumentException) { f = null; }  // another signature (a mod's function): EA's Invoke stays
            catch (Exception) { f = null; c[kVdfErrors]++; }
            if (f != null) c[kVdfBinds]++;
            sVdFns[m] = f;
            return f;
        }

        // The tuning's desire function, as EA's (bool)m.Invoke(null, new object[] { venue, hours24 }).
        static bool VdShowing(MethodInfo m, IMetaObject venue, float hours24, bool typed, int[] c)
        {
            if (!typed) { c[kVdfWould]++; return (bool)m.Invoke(null, new object[] { venue, hours24 }); }
            RabbitHole rh = venue as RabbitHole;
            VdDesireFn f = m != null && (venue == null || rh != null) ? VdBind(m, c) : null;
            if (f == null) { c[kVdfInvoke]++; return (bool)m.Invoke(null, new object[] { venue, hours24 }); }  // m null: EA's NullReferenceException
            c[kVdfFixed]++;
            try { return f(rh, hours24); }
            catch (Exception e) { throw new TargetInvocationException(e); }  // as MethodBase.Invoke hands the callee's exception on
        }

        public static class VdcCapHook
        {
            public static float CapHook()
            {
                if (sVdBypass || OnWorker()) return CapOrig();
                int[] c = PatchCounters();
                if (!ShortcutOn("venuedesireconst")) { c[kVdcWould]++; return CapOrig(); }
                if (sVdCapKnown) { c[kVdcFixed]++; return sVdCap; }
                float v = CapOrig();
                sVdCap = v; sVdCapKnown = true; c[kVdcFills]++;
                return v;
            }
            public static float CapOrig() { return -1f; } // receives MetaAutonomyTuning.GetCapForSimsBasedOnDeviceConfiguration's original header
        }

        public class VdcCurveHook : MetaAutonomyTuning
        {
            VdcCurveHook() : base(MetaAutonomyVenueType.Restaurant) { }  // never constructed: the class only lends `this`

            // populationType is EA's internal VenuePopulationCurveType (an int enum)
            public bool CurveHook(int populationType, out DesireCurve curve)
            {
                if (sVdBypass || OnWorker()) return CurveOrig(populationType, out curve);
                int[] c = PatchCounters();
                if (!ShortcutOn("venuedesireconst")) { c[kVdcWould]++; return CurveOrig(populationType, out curve); }
                if (populationType < 0) return CurveOrig(populationType, out curve);  // EA's own IndexOutOfRangeException
                if (populationType > Curve.Length - 1) { curve = null; return false; }
                int i = VdCurveIndex(populationType, VdDowntown(c), VdFullMoon(c));
                if (i < 0) { curve = null; return false; }
                curve = Curve[i];
                return true;
            }
            public bool CurveOrig(int populationType, out DesireCurve curve) { curve = null; return populationType < 0; } // receives TryGetDesireCurve's original header
        }

        public class VdCountHook : MetaAutonomyTuning
        {
            VdCountHook() : base(MetaAutonomyVenueType.Restaurant) { }  // never constructed: the class only lends `this`

            public float CountHook(IMetaObject venue, float hours24, bool bAtleastOneActiveSimAtVenue)
            {
                if (sVdBypass || OnWorker()) return CountOrig(venue, hours24, bAtleastOneActiveSimAtVenue);
                bool typed = ShortcutOn("venuedesirefn"), cst = ShortcutOn("venuedesireconst");
                int[] c = PatchCounters();
                if (!typed && !cst) { c[kVdfWould]++; c[kVdcWould]++; return CountOrig(venue, hours24, bAtleastOneActiveSimAtVenue); }
                if (!VdShowing(DesiredSimFunction, venue, hours24, typed, c)) return 0f;
                bool downtown, fullMoon;
                if (cst) { downtown = VdDowntown(c); fullMoon = VdFullMoon(c); }
                else { c[kVdcWould]++; downtown = GameUtils.IsDowntownWorld(); fullMoon = SimClock.IsFullMoon(); }
                return VdCount(this, downtown, fullMoon, bAtleastOneActiveSimAtVenue);
            }
            public float CountOrig(IMetaObject venue, float hours24, bool bAtleastOneActiveSimAtVenue) { return -1f; } // receives GetSimCountForVenueWithCustomDesireFunction's original header
        }
    }
}
