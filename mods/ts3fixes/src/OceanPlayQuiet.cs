using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oceanplayquiet (tuning kOceanPlayQuiet, ON by default, water rule 12-22; docs/2691). Beach NPCs that cannot play in the
    // ocean play the route-fail animation and try again and again.
    //
    // [verified, decompiled Terrain.GoAndPlayInOcean / Terrain.PlayInOcean, extracted ITUN] GoAndPlayInOcean (autonomous only:
    // its ITUN disallows user-directed use) is offered on any beach or partly-in-sea lot. Its Run builds a PlayInOcean
    // definition with mAutonomyCall set, aims it at the nearest swimming point and runs it. PlayInOcean.Run needs a jig spot in
    // 0.2-1 m of water (kPlayInOceanMin/MaxJigDepth) within kPlayInOceanRouteDist of that point (TryPlaceJig) and a plan to the
    // jig's slot (GetSucceededPlanRouteToOcean). When either fails, Run skips the "could not place" notice for the autonomy call
    // but still calls Actor.PlayRouteFailure() (balloon + route-fail animation), and nothing stops autonomy from picking the
    // same activity on the same shore again: the failure is geometric (steep shore, no shallow strip), so it repeats.
    // Fix (NPCs only, autonomous calls only; player-ordered Play in Ocean keeps EA's behaviour fully):
    //   - while an NPC's autonomous PlayInOcean runs, a failed TryPlaceJig / plan for that Sim sets EA's own
    //     Sim.PlayRouteFailFrequency to NeverPlayRouteFail for the PlayRouteFailure call that follows (EA's own pattern, as in
    //     Sim's foal follow and Daycare), restored right after Run; the interaction queue also resets it per transition;
    //   - the lot is remembered for kOpqMemoHours sim-hours (our own constant, no EA value changed): GoAndPlayInOcean's test
    //     then refuses that NPC pick on that lot (sim thread only; the autonomy worker gets EA's answer), and an autonomous
    //     PlayInOcean that still starts there ends at once with no animation (GoAndPlayInOcean adds EA's RouteFailed exit).
    // Household, selected and unknown-scope Sims (IsPlayerSim) keep EA's path (the 12-22 rule: skips and throttles stay NPC-only).
    // The hooks go in only when the switch is on at load; flipped off at runtime the failure is only counted ("would").
    // Counters: [28960] fixed (route fail skipped, lot remembered), [28961] GoAndPlayInOcean tests refused (memo), [28962]
    // PlayInOcean runs ended at start (memo), [28963] would (failure seen, switch off), [28964] errors. Check: OceanPlayQuietChecks.cs.
    public static partial class Fixes
    {
        const int kOpqFixed = 28960, kOpqTestRefused = 28961, kOpqRunRefused = 28962, kOpqWould = 28963, kOpqErrors = 28964;
        internal const float kOpqMemoHours = 4f;  // our memo length, not an EA tunable
        const int kOpqMax = 256;

        internal sealed class OpqState { public Sim Sim; public bool Failed, Changed; public Sim.RouteFailFrequency Old; }
        struct OpqEntry { public long From, Until; }

        static readonly Dictionary<ulong, OpqState> sOpqActive = new Dictionary<ulong, OpqState>();  // Sim id -> running autonomous PlayInOcean
        static readonly Dictionary<ulong, OpqEntry> sOpqMemo = new Dictionary<ulong, OpqEntry>();     // lot id -> failed play remembered
        static int sOpqMinute = -1, sOpqLogged;

        static void ApplyOceanPlayQuiet()
        {
            if (!ShortcutOn("oceanplayquiet")) return;
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            Type play = typeof(Terrain.PlayInOcean);
            Patch(play, "Run", Type.EmptyTypes, typeof(OpqRunHook), "RunHook", "RunOrig");
            Patch(play, "TryPlaceJig", new Type[] { typeof(Vector3), typeof(ObjectGuid[]) }, typeof(OpqJigHook), "JigHook", "JigOrig");
            Patch(play, "GetSucceededPlanRouteToOcean", new Type[] { typeof(Sim), typeof(SocialJigTwoPerson), typeof(bool) }, typeof(OpqPlanHook), "PlanHook", "PlanOrig");
            Type gd = typeof(Terrain.GoAndPlayInOcean).GetNestedType("Definition", nested);
            if (gd != null) Patch(gd, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(OpqTestHook), "TestHook", "TestOrig");
            else AppliedLog().Add("oceanplayquiet: GoAndPlayInOcean+Definition not found, memo not used in the test");
            World.OnWorldQuitEventHandler += delegate { sOpqMemo.Clear(); sOpqActive.Clear(); };
        }

        static void OpqLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sOpqMinute) { sOpqMinute = minute; sOpqLogged = 0; }
            if (sOpqLogged++ < 10) DiagLine("oceanplayquiet: " + s);
        }

        // Pure (also used by the check): is a memo entry live now? (a clock that went back, another save, drops it)
        internal static bool OpqLive(long from, long until, long now) { return from <= now && now < until; }

        static bool OpqMemoLive(ulong lot, long now)
        {
            OpqEntry e;
            if (!sOpqMemo.TryGetValue(lot, out e)) return false;
            if (OpqLive(e.From, e.Until, now)) return true;
            sOpqMemo.Remove(lot);
            return false;
        }

        static void OpqRemember(ulong lot, long now)
        {
            if (sOpqMemo.Count >= kOpqMax)
            {
                List<ulong> old = new List<ulong>();
                foreach (KeyValuePair<ulong, OpqEntry> kv in sOpqMemo) if (!OpqLive(kv.Value.From, kv.Value.Until, now)) old.Add(kv.Key);
                foreach (ulong k in old) sOpqMemo.Remove(k);
                if (sOpqMemo.Count >= kOpqMax) sOpqMemo.Clear();
            }
            OpqEntry e;
            e.From = now;
            e.Until = now + SimClock.ConvertToTicks(kOpqMemoHours, TimeUnit.Hours);
            sOpqMemo[lot] = e;
        }

        // A jig or plan for a Sim inside our autonomous PlayInOcean failed: Run calls PlayRouteFailure next.
        static void OpqFailed(ulong sim)
        {
            OpqState st;
            if (!sOpqActive.TryGetValue(sim, out st) || st.Failed) return;
            st.Failed = true;
            if (!ShortcutOn("oceanplayquiet") || st.Sim == null || st.Sim.HasBeenDestroyed) return;
            if (!st.Changed) { st.Old = st.Sim.PlayRouteFailFrequency; st.Changed = true; }
            st.Sim.PlayRouteFailFrequency = Sim.RouteFailFrequency.NeverPlayRouteFail;  // EA's own switch for this one failure
        }

        public class OpqRunHook
        {
            public bool RunHook()
            {
                Terrain.PlayInOcean self = (Terrain.PlayInOcean)(object)this;
                Sim a = self.Actor;
                Terrain.PlayInOcean.Definition d = self.InteractionDefinition as Terrain.PlayInOcean.Definition;
                if (a == null || d == null || !d.mAutonomyCall || !self.Autonomous || IsPlayerSim(a)) return RunOrig();  // player orders, household: EA
                int[] c = PatchCounters();
                ulong id = a.ObjectId.Value;
                Lot lot = a.LotCurrent;
                try
                {
                    if (lot != null && sOpqMemo.Count > 0 && ShortcutOn("oceanplayquiet") && OpqMemoLive(lot.LotId, SimClock.CurrentTicks))
                    {
                        c[kOpqRunRefused]++;
                        OpqLog("run ended at start: " + a.FullName + " on " + lot.Name + " (remembered)");
                        return false;  // GoAndPlayInOcean adds EA's RouteFailed exit reason
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOpqErrors]++; }
                if (sOpqActive.ContainsKey(id)) return RunOrig();
                OpqState st = new OpqState();
                st.Sim = a;
                sOpqActive[id] = st;
                bool ok;
                try { ok = RunOrig(); }
                finally
                {
                    sOpqActive.Remove(id);
                    if (st.Changed && !a.HasBeenDestroyed) a.PlayRouteFailFrequency = st.Old;
                }
                if (ok || !st.Failed) return ok;
                try
                {
                    if (!st.Changed) { c[kOpqWould]++; return ok; }  // switch off: EA played the route failure
                    if (lot != null) OpqRemember(lot.LotId, SimClock.CurrentTicks);
                    c[kOpqFixed]++;
                    OpqLog("no route-fail, lot remembered " + kOpqMemoHours + " sim-h: " + a.FullName + " on " + (lot != null ? lot.Name : "no lot"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOpqErrors]++; }
                return ok;
            }
            public bool RunOrig() { return false; } // receives Terrain.PlayInOcean.Run's original body
        }

        public class OpqJigHook
        {
            public static SocialJigTwoPerson JigHook(Vector3 destination, ObjectGuid[] objsToIgnore)
            {
                SocialJigTwoPerson r = JigOrig(destination, objsToIgnore);
                if (r == null && sOpqActive.Count > 0 && objsToIgnore != null && objsToIgnore.Length > 0)
                {
                    try { OpqFailed(objsToIgnore[0].Value); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kOpqErrors]++; }
                }
                return r;
            }
            public static SocialJigTwoPerson JigOrig(Vector3 destination, ObjectGuid[] objsToIgnore) { return null; } // receives Terrain.PlayInOcean.TryPlaceJig's original body
        }

        public class OpqPlanHook
        {
            public static Route PlanHook(Sim routingActor, SocialJigTwoPerson routingJig, bool isLeadingSim)
            {
                Route r = PlanOrig(routingActor, routingJig, isLeadingSim);
                if (r == null && isLeadingSim && routingActor != null && sOpqActive.Count > 0)
                {
                    try { OpqFailed(routingActor.ObjectId.Value); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kOpqErrors]++; }
                }
                return r;
            }
            public static Route PlanOrig(Sim routingActor, SocialJigTwoPerson routingJig, bool isLeadingSim) { return null; } // receives Terrain.PlayInOcean.GetSucceededPlanRouteToOcean's original body
        }

        public class OpqTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!ea || !isAutonomous || a == null || sOpqMemo.Count == 0 || OnWorker() || !ShortcutOn("oceanplayquiet")) return ea;
                try
                {
                    Lot lot = a.LotCurrent;
                    if (lot == null || IsPlayerSim(a) || !OpqMemoLive(lot.LotId, SimClock.CurrentTicks)) return ea;
                    PatchCounters()[kOpqTestRefused]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOpqErrors]++; }
                return ea;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Terrain.GoAndPlayInOcean.Definition.Test's original body
        }
    }
}
