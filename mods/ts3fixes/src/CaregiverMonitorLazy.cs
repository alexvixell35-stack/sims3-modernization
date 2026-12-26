using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // caregivermonitorlazy (tuning kCaregiverMonitorLazy, ON by default; docs/4104). Performance, same result.
    //
    // [verified, decompiled CaregiverRoutingMonitor / Household / SimScriptAdaptor / InteractionQueue]
    // CaregiverRoutingMonitor.StartMonitoring(Household, Lot) is called on every route of a teen-or-older household Sim while a
    // baby or toddler of the household is on the same lot (SimScriptAdaptor), on each pushed interaction of such a household
    // (InteractionQueue), and from ToddlerWander, moving, traits and the balloon. With no monitor for that lot it allocates a
    // monitor (object + Dictionary), stores it in Household.mCaregiverRoutingMonitors, adds an AlwaysPersisted repeating alarm
    // (with a "Caregiver Monitor for Household " + name string) and runs AlarmCallback at once. In the common case (enough
    // caregivers not routing, or no baby or toddler counted) that first callback finds EnoughCaregiversRemain(...) true with
    // stopMonitoring and removes the alarm and the monitor again. Fix: when no monitor exists for the lot, EA's own static
    // EnoughCaregiversRemain(household, lot, <new empty positions>, true, ...) runs first, the exact call the new monitor's first
    // callback would make; if it says "enough, stop", nothing is created (EA would create and remove it in the same call).
    // Otherwise, or on any error, EA's StartMonitoring runs unchanged. A monitor that already exists is never touched.
    // Not a save change, not a teleport, applies to every household (docs/1024).
    //
    // Counters: [38240] monitor not created (EA would create and stop it at once), [38241] would (switch off at runtime),
    // [38242] errors (EA's path ran). Check: CaregiverMonitorChecks.cs.
    public static partial class Fixes
    {
        const int kCgmSkip = 38240, kCgmWould = 38241, kCgmErrors = 38242;
        static readonly FieldInfo sCgmMonitors = typeof(Household).GetField("mCaregiverRoutingMonitors", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyCaregiverMonitorLazy()
        {
            if (!ShortcutOn("caregivermonitorlazy")) return;
            if (sCgmMonitors == null) { AppliedLog().Add("caregivermonitorlazy: Household.mCaregiverRoutingMonitors not found, not patched"); return; }
            Patch(typeof(CaregiverRoutingMonitor), "StartMonitoring", new Type[] { typeof(Household), typeof(Lot) }, typeof(CgmHook), "StartHook", "StartOrig");
        }

        // Pure (also used by the check). 0 = EA's StartMonitoring, 1 = skip (nothing to create), 2 = would (switch off).
        internal static int CgmDecide(bool on, bool monitorExists, bool enough, bool stop)
        {
            if (monitorExists || !enough || !stop) return 0;
            return on ? 1 : 2;
        }

        internal static bool CgmMonitorExists(Household household, Lot lot)
        {
            Dictionary<Lot, CaregiverRoutingMonitor> d = sCgmMonitors != null ? sCgmMonitors.GetValue(household) as Dictionary<Lot, CaregiverRoutingMonitor> : null;
            return d != null && d.ContainsKey(lot);
        }

        public class CgmHook
        {
            public static void StartHook(Household household, Lot lot)
            {
                if (household != null && lot != null)
                {
                    int[] c = PatchCounters();
                    try
                    {
                        if (!CgmMonitorExists(household, lot))
                        {
                            bool stop; int count; Sim arb;
                            bool enough = CaregiverRoutingMonitor.EnoughCaregiversRemain(household, lot, new Dictionary<Sim, Vector3>(), true, out stop, out count, out arb);
                            int d = CgmDecide(ShortcutOn("caregivermonitorlazy"), false, enough, stop);
                            if (d == 1) { c[kCgmSkip]++; return; }
                            if (d == 2) c[kCgmWould]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kCgmErrors]++; }
                }
                StartOrig(household, lot);
            }
            public static void StartOrig(Household household, Lot lot) { } // receives CaregiverRoutingMonitor.StartMonitoring(Household, Lot)'s original body
        }
    }
}
