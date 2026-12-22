using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/699: ts3native [LevelPin] (levelpin.cpp), registered at the first sim pump when Enabled=1
    public static class LevelPinNative
    {
        // 2 pin cleared and the level changed, 1 pin cleared, 0 not pinned, -1 not now, -2 no record, -3 not on this exe
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Refresh(ulong id);
    }

    // levelpin / levelpinhh (tunings kLevelPin / kLevelPinHousehold, default off; docs/699). Root of the player log 1210c strand
    // (a Sim standing in a level 1 bedroom whose engine record said level -1 room 14, every plan NoDestinationSpecified): the
    // route follower writes each path location's level into the Sim's location record and sets flag 0x80, which keeps the
    // engine from taking the level from the position; nothing clears it when the route ends (only a SetPosition that moves
    // the Sim does). When the last path location's level is not the floor the Sim ends on, the Sim keeps the wrong level and
    // the room under it at that level, and the planner starts there.
    // Fix, before each Plan of a Sim standing free (RouteBackoff.cs PlanHook): when its engine level differs from the level of
    // the floor under its position on the same lot, ts3native clears the route's pin and runs EA's own location refresh
    // (0xC8AD90: level from the position, room at that level, the engine's lot / room callbacks). Nothing moves; the plan
    // then starts from the right room. A Sim that is not pinned is left alone (counted). One try per Sim in 10 s.
    // levelpinhh adds household, selected and unknown-scope Sims (needs levelpin). Counters [8870] cases, [8871] household
    // skipped (hh off), [8872] cooling, [8873] fixed, [8874] refreshed but still differs, [8875] not pinned, [8876] not now /
    // no record / no native call ([LevelPin] Enabled=0 or an older ts3native), [8877] errors. Log "levelpin: ...", 10 a minute.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, int> sLpTried = new Dictionary<ulong, int>();
        static readonly LineCapCore sLpCap = new LineCapCore(10, 60000, 200);
        static bool sLpNoNative;

        [MethodImpl(MethodImplOptions.NoInlining)] static int LpRefreshCall(ulong id) { return LevelPinNative.Refresh(id); }

        // One native refresh of a Sim's level pin (the code of LevelPinNative.Refresh), or -3 when the internal call is missing
        // ([LevelPin] Enabled=0 or an older ts3native). Shared by levelpin, footprintescape (docs/660 sec. 7) and stalelevel.
        static int LpRefresh(Sim sim)
        {
            if (sLpNoNative || sim == null) return -3;
            try { return LpRefreshCall(sim.ObjectId.Value); }
            catch (Exception) { sLpNoNative = true; return -3; }
        }

        // RouteBackoff.cs PlanHook, before the plan; zero work while levelpin is off
        static void LpBeforePlan(ScriptCore.Route route)
        {
            if (!ShortcutOn("levelpin")) return;
            int[] c = PatchCounters();
            try
            {
                IScriptProxy proxy = route.Follower;
                Sim sim = proxy != null ? proxy.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null) return;
                bool free = sim.Parent == null && !sim.IsRouting && sim.Standing != null && sim.Posture == sim.Standing;
                if (!free) return;
                Vector3 at = sim.Position;
                LotLocation live = LotLocation.Invalid;
                ulong liveLot = World.GetLotLocation(at, ref live, eRoomDefinition.Default);
                ulong nLot; int nLevel, nRoom;
                Sims3.SimIFace.Objects.GetLocation(sim.ObjectId, out nLot, out nLevel, out nRoom);
                bool liveValid = liveLot != 0 && live.mRoom >= 0;
                if (!LevelPinCore.Differs(true, nLot == liveLot, liveValid, nLevel, live.mLevel)) return;
                c[8870]++;
                if (LevelPinCore.Scope(true, ShortcutOn("levelpinhh"), IsPlayerSim(sim)) != LevelPinCore.kGo) { c[8871]++; return; }
                ulong key = sim.SimDescription.SimDescriptionId;
                int now = System.Environment.TickCount, last;
                if (LevelPinCore.Cooling(sLpTried.TryGetValue(key, out last), now, last)) { c[8872]++; return; }
                if (sLpTried.Count > 256) sLpTried.Clear();
                sLpTried[key] = now;
                int code = LpRefresh(sim);
                ulong lot2; int level2, room2;
                Sims3.SimIFace.Objects.GetLocation(sim.ObjectId, out lot2, out level2, out room2);
                bool ok = level2 == live.mLevel;
                c[8870 + LevelPinCore.Outcome(code, ok)]++;
                if (sLpCap.Take(now))
                    DiagLine("levelpin: " + sim.FullName + (IsPlayerSim(sim) ? " (household)" : " (npc)") + " at " + V(at) + ": engine level " + nLevel
                        + " room " + nRoom + ", floor level " + live.mLevel + " room " + live.mRoom + "; native " + code
                        + (code >= 1 ? ", now level " + level2 + " room " + room2 + (ok ? "" : " (still differs)") : code == 0 ? " (not pinned, left alone)" : " (no refresh)"));
            }
            catch (Exception) { c[8877]++; }
        }
    }
}
