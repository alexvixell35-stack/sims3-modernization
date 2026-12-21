using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/660: ts3native [GhostFootprint] (ghostfp.cpp), registered at the first sim pump when Enabled=1
    public static class GhostFootprintNative
    {
        // 2 owner live, 1 entries removed, 0 nothing found, -1 not now, -2 key 0 (ghostfp.cpp)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Sweep(ulong key, ulong lot);
    }

    // ghostfootprint / ghostfootprinthh (tunings kGhostFootprint / kGhostFootprintHousehold, default off; docs/660).
    // A no-path plan's blocker id is the footprint record's key. A record whose class mask is not all ones is keyed by the
    // complement of its owner's id (docs/107 §3.1 step 3), so GameObject.GetObject(key) is null for a live owner too; the
    // player's "0x1ABAFF0A... no object" blockers are ~0xE54500F5... object ids. BlockerOwner resolves both forms (routefail
    // and gohere lines use it). A ghost is a key whose owner is gone under both forms: such an entry outlived its object.
    // Fix: on a no-path plan with an Object blocker and no owner under either form, ts3native removes the entries under the
    // key and its complement from the Sim's lot and lot 0 with EA's own remover (0x635700), once per key per 30 s. Nothing
    // else changes: no move, no reset, no order touched. A live owner is only logged. Household and selected Sims' failures
    // trigger the sweep only with ghostfootprinthh. Counters [8830] no-path Object blockers checked, [8831] owner live (key),
    // [8832] owner live (complement), [8833] sweeps asked, [8834] removed, [8835] nothing found, [8836] not now (job running,
    // other thread), [8837] household skipped (hh off), [8838] no ts3native call (Enabled=0 or older build), [8839] errors,
    // [16338] would sweep (switch off: a no-path Object blocker whose owner is gone under the key and its complement).
    // Log "ghostfootprint: ...", capped at 10 a minute.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, int> sGfpTried = new Dictionary<ulong, int>();
        static bool sGfpNoNative;
        static int sGfpMinute = -1, sGfpLogged;

        // the object a blocker key names: the key, else its complement (a partial-class footprint record)
        static GameObject BlockerOwner(ulong key, out bool complemented)
        {
            complemented = false;
            if (key == 0) return null;
            GameObject o = GameObject.GetObject(new ObjectGuid(key));
            if (o != null) return o;
            o = GameObject.GetObject(new ObjectGuid(~key));
            complemented = o != null;
            return o;
        }

        static GameObject BlockerOwner(ulong key) { bool comp; return BlockerOwner(key, out comp); }

        static void GfpLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sGfpMinute) { sGfpMinute = minute; sGfpLogged = 0; }
            if (sGfpLogged++ < 10) DiagLine("ghostfootprint: " + s);
        }

        [MethodImpl(MethodImplOptions.NoInlining)] static int GfpSweepCall(ulong key, ulong lot) { return GhostFootprintNative.Sweep(key, lot); }

        // from RflPlan (RouteFailLog.cs), failed plans of a Sim follower only
        static void GfpPlan(Sim sim, RoutePlanResult res)
        {
            if (res.mType != RoutePlanResultType.FailedBecauseNoPathToDestination || res.mBlockerType != RouteBlockerType.Object
                || res.mBlockerObjectId == 0) return;
            int[] c = PatchCounters();
            try
            {
                ulong key = res.mBlockerObjectId;
                if (!ShortcutOn("ghostfootprint"))
                {
                    if (BlockerOwner(key) == null) c[16338]++;  // would-fix: the same owner lookup with the switch off, no sweep asked
                    return;
                }
                c[8830]++;
                bool comp;
                GameObject owner = BlockerOwner(key, out comp);
                if (owner != null) { c[comp ? 8832 : 8831]++; return; }
                if (HouseholdExempt(sim) && !ShortcutOn("ghostfootprinthh")) { c[8837]++; return; }
                if (sGfpNoNative) { c[8838]++; return; }
                int now = System.Environment.TickCount, last;
                if (sGfpTried.TryGetValue(key, out last) && now - last < 30000) return;
                if (sGfpTried.Count > 64) sGfpTried.Clear();
                ulong lot = sim.LotCurrent != null ? sim.LotCurrent.LotId : 0;
                int r;
                try { r = GfpSweepCall(key, lot); }
                catch (Exception) { sGfpNoNative = true; c[8838]++; GfpLog("no ts3native call ([GhostFootprint] Enabled=0 or an older build): off for this load"); return; }
                if (r == -1) { c[8836]++; return; }  // the next failure asks again
                sGfpTried[key] = now;
                c[8833]++;
                if (r == 2) { c[8832]++; return; }  // a native-only owner (no script object): not a ghost
                c[r == 1 ? 8834 : 8835]++;
                GfpLog((r == 1 ? "removed" : "nothing found for") + " ghost key 0x" + key.ToString("X") + " (owner 0x" + (~key).ToString("X")
                    + " gone too) on lot 0x" + lot.ToString("X") + ", " + sim.FullName + " at " + sim.Position + ", blocker at " + res.mBlockerLocation);
            }
            catch (Exception ex) { c[8839]++; GfpLog("error " + ex.GetType().Name); }
        }
    }
}
