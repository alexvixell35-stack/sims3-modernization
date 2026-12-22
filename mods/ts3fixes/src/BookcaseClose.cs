using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bookcaseclose (tuning kBookcaseClose, ON by default (a clear improvement), routing-adjacent; docs/2142).
    //
    // [verified, decompiled SlidingBookcase+SlidingBookcasePortalComponent / AlarmManager] OnPortalStart refuses every Sim (route
    // failure) while the component's state machine client smc is set. After opening it adds the close step as a 2-minute
    // DeleteOnReset alarm owned by the walking Sim (AlarmManager.Global, owner sim). Only that callback (CloseBookcase) and the
    // bookcase's own OnReset dispose smc and set it to null. When the walking Sim is reset (DeleteOnReset drops the alarm) or its
    // Sim object goes (AlarmManager drops a disposed owner's alarms) within the 2 minutes, the bookcase stays open and every later
    // Sim gets a route failure there until the bookcase itself is reset (tomb progress can be blocked). Also, OnPortalStart writes
    // mCurrentlyRoutingSim before its two refusal checks, so a refused Sim replaces the Sim walking through and the close step then
    // takes the wrong Sim off the use list.
    // Fix: before EA's OnPortalStart, a set smc with no pending CloseBookcase timer for this component runs EA's own CloseBookcase
    // first (door closed, use list cleaned), then EA's body opens for the new Sim. When EA's body refuses the Sim, the routing Sim it
    // overwrote is put back. A pending close step or an unreadable alarm table leaves EA's state. Off by default (routing).
    //
    // Counters: [28632] stale open bookcase closed, [28633] would (stale open seen with the runtime switch off), [28634] routing Sim
    // kept on a refusal, [28635] errors. Check: BookcaseCloseChecks.cs.
    public static partial class Fixes
    {
        const int kBccClosed = 28632, kBccWould = 28633, kBccKept = 28634, kBccErrors = 28635;
        const BindingFlags kBccAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static readonly Type sBccComp = typeof(SlidingBookcase).GetNestedType("SlidingBookcasePortalComponent", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sBccSmc = sBccComp == null ? null : sBccComp.GetField("smc", kBccAll);
        static readonly FieldInfo sBccRouting = sBccComp == null ? null : sBccComp.GetField("mCurrentlyRoutingSim", kBccAll);
        static readonly MethodInfo sBccClose = sBccComp == null ? null : sBccComp.GetMethod("CloseBookcase", kBccAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sBccTimers = typeof(AlarmManager).GetField("mTimers", kBccAll);

        static void ApplyBookcaseClose()
        {
            if (!ShortcutOn("bookcaseclose")) return;
            Type comp = sBccComp;
            if (comp == null || sBccSmc == null || sBccRouting == null || sBccClose == null || sBccTimers == null)
            {
                AppliedLog().Add("bookcaseclose: SlidingBookcasePortalComponent members or AlarmManager.mTimers not found, not patched");
                return;
            }
            Patch(comp, "OnPortalStart", new Type[] { typeof(Sim) }, typeof(BccHook), "StartHook", "StartOrig");
        }

        // Pure (also used by the check): the bookcase is stuck open when smc is set, the table was read and no close step is pending.
        internal static bool BccStale(bool smcSet, bool known, bool pending) { return smcSet && known && !pending; }

        // Pure: the routing Sim after EA's call: a refusal keeps the Sim that was there before (EA's own value on success).
        internal static object BccRoutingAfter(bool on, bool eaResult, object before, object eaValue) { return on && !eaResult ? before : eaValue; }

        // Does AlarmManager.Global keep a CloseBookcase timer for this component? known = false: the table could not be read.
        internal static bool BccPending(object comp, out bool known)
        {
            known = false;
            AlarmManager m = AlarmManager.Global;
            IDictionary timers = m == null ? null : sBccTimers.GetValue(m) as IDictionary;
            if (timers == null) return true;
            known = true;
            foreach (object v in timers.Values)
            {
                IList list = v as IList;
                if (list == null) continue;
                foreach (object t in list)
                {
                    FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", kBccAll);
                    Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                    if (cb != null && cb.Method.Name == "CloseBookcase" && object.ReferenceEquals(cb.Target, comp)) return true;
                }
            }
            return false;
        }

        public class BccHook
        {
            public bool StartHook(Sim sim)
            {
                object self = this;
                int[] c = PatchCounters();
                bool on = ShortcutOn("bookcaseclose");
                object before = null;
                try
                {
                    before = sBccRouting.GetValue(self);
                    if (sBccSmc.GetValue(self) != null)
                    {
                        bool known;
                        bool pending = BccPending(self, out known);
                        if (BccStale(true, known, pending))
                        {
                            if (!on) c[kBccWould]++;
                            else { sBccClose.Invoke(self, null); c[kBccClosed]++; } // EA's own close step, as the lost alarm would have run it
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBccErrors]++; }
                bool r = StartOrig(sim);
                if (!r && on)
                {
                    try
                    {
                        object now = sBccRouting.GetValue(self);
                        object keep = BccRoutingAfter(true, false, before, now);
                        if (!object.ReferenceEquals(keep, now)) { sBccRouting.SetValue(self, keep); c[kBccKept]++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kBccErrors]++; }
                }
                return r;
            }
            public bool StartOrig(Sim sim) { return false; } // receives SlidingBookcase+SlidingBookcasePortalComponent.OnPortalStart's original body
        }
    }
}
