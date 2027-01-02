using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stalelevel / stalelevelhh (fix, default off) and stalelevellog (log only, default off). Player log 1210c: a household Sim
    // stood in a level 1 bedroom while his level / room said basement room 14; every plan, even GoHere to his own spot, failed
    // FailedBecauseNoDestinationSpecified until a mod moved him.
    // Engine (TS3W 1.67 repack in our Ghidra project; addresses there): the object's location record (component read by Objects_GetLocation
    // 0x7451D0: +0x18 level, +0x20 room) is updated by FUN_00C8A8A0 on every transform change: the room is looked up at the
    // stored level (FUN_00B499D0), but the level is recomputed from the position (FUN_00B123F0) only while flag 0x80 of +0x2C is
    // clear. The route follower sets the level directly (FUN_00C8A0E0, callers in 0xD02260 / 0xD02C70 / 0xD03160) and sets
    // 0x80: the level then stays pinned to the route's level. Only Objects_SetPosition with a changed position (0x744E30, it
    // clears 0x80), a parent change (FUN_00C8A5E0) or an invalidation unpins it. A Sim whose route left the pin on the wrong
    // level (here -1 on a lot with a direct -1 > 1 stair, after build edits around it) keeps it while standing: the room
    // lookup at level -1 gives the basement room under him (14), the planner starts there, and the script copy
    // (GameObject.mLevel / mRoomId, written only by the engine's LotManager.UpdateObjectLot callback) mirrors it.
    // There is no IC that recomputes the level in place; re-running UpdateObjectLot would fix only the script copy.
    // Fix: on a failed NoDestinationSpecified plan of a Sim standing free whose engine record differs from the lot location of
    // its position, first levelpin's native refresh (LpRefresh, docs/699: clears the pin and runs EA's location refresh, no
    // position change; [LevelPin] Enabled=1). When that is missing or leaves the record wrong, call EA's Objects_SetPosition twice in the same script call: 1 mm along x, then back to the exact old
    // position. Each call is a changed position, so the engine drops the pin and recomputes level and room from the
    // position, and fires its own lot / room update (UpdateObjectLot, RoomChanged) as for any placement. Net movement 0, no
    // frame in between, no route, the queue and locks untouched; EA's next plan (its own route-fail retry or the next
    // interaction) starts from the right room. Household, selected and unknown-scope Sims too (docs/1024). One
    // refresh per Sim per 10 s. Which build step leaves the pin on the wrong level is not proven yet: the log names the last
    // build edit near the Sim.
    // Line (stalelevellog, or with a refresh): first 3 per Sim, then every 25th, 120 a session:
    //   "stalelevel: <Sim> (household|npc) #n at <pos>, cached level L room R, native level L room R, live level L room R,
    //    stale <script|native|both>[; refreshed in place: native level L room R]; last build edit near: <what> <d> m level L,
    //    <s> s ago (or none within 12 m)"
    // Counters [8823] lines, [8824] stale script copy only, [8825] stale engine record, [8826] errors, [8827] refreshes that
    // fixed the engine record, [8828] refreshes that did not, [8829] stale engine record left alone (switch for its scope off,
    // Sim not standing free, or refreshed < 10 s ago). Rule: StaleLevelCore (tools/selftest/stalelevel).
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, int> sSlvFails = new Dictionary<ulong, int>(), sSlvRefreshMs = new Dictionary<ulong, int>();
        static int sSlvLines, sSlvNext;
        static readonly ulong[] sSlvEditLot = new ulong[StaleLevelCore.kEdits];
        static readonly Vector3[] sSlvEditAt = new Vector3[StaleLevelCore.kEdits];
        static readonly int[] sSlvEditLevel = new int[StaleLevelCore.kEdits], sSlvEditMs = new int[StaleLevelCore.kEdits];
        static readonly string[] sSlvEditWhat = new string[StaleLevelCore.kEdits];

        static bool SlvAny() { return ShortcutOn("stalelevellog") || ShortcutOn("stalelevel") || ShortcutOn("stalelevelhh"); }

        // RouteFailLog's World event handlers (RflWorldLoad): an object placed in / pending destruction on a lot
        static void SlvEdit(ObjectGuid id, ulong lot, bool added)
        {
            try
            {
                if (!GameStates.IsBuildBuyLikeState || !SlvAny()) return;
                GameObject o = GameObject.GetObject(id);
                if (o == null) return;
                int i = sSlvNext;
                sSlvNext = (sSlvNext + 1) % StaleLevelCore.kEdits;
                sSlvEditLot[i] = lot;
                sSlvEditAt[i] = o.Position;
                sSlvEditLevel[i] = o.Level;
                sSlvEditMs[i] = System.Environment.TickCount;
                sSlvEditWhat[i] = (added ? "Added " : "Removed ") + o.GetType().Name;
            }
            catch (Exception) { PatchCounters()[8826]++; }
        }

        // RouteFailLog.RflPlan, every failed plan of a Sim
        static void SlvPlan(Sim sim, RoutePlanResult res)
        {
            if (res.mType != RoutePlanResultType.FailedBecauseNoDestinationSpecified || !SlvAny()) return;
            int[] c = PatchCounters();
            try
            {
                Vector3 at = sim.Position;
                LotLocation live = LotLocation.Invalid;
                ulong liveLot = World.GetLotLocation(at, ref live, eRoomDefinition.Default);
                ulong nLot; int nLevel, nRoom;
                Sims3.SimIFace.Objects.GetLocation(sim.ObjectId, out nLot, out nLevel, out nRoom);
                string layer = StaleLevelCore.Layer(sim.Level, sim.RoomId, nLevel, nRoom, live.mLevel, live.mRoom);
                if (layer == null || sim.SimDescription == null) return;
                ulong key = sim.SimDescription.SimDescriptionId;
                if (layer == "script") c[8824]++;
                else c[8825]++;

                string fixedText = "";
                if (layer != "script")
                {
                    int now = System.Environment.TickCount, last, since = int.MaxValue;
                    if (sSlvRefreshMs.TryGetValue(key, out last)) since = unchecked(now - last);
                    bool free = sim.Parent == null && sim.Standing != null && sim.Posture == sim.Standing;
                    bool liveValid = liveLot != 0 && live.mLevel != int.MaxValue && live.mRoom >= 0;
                    // docs/1024: a location refresh with no position change is an EA bug fix, so every Sim gets it (stalelevelhh unused)
                    if (StaleLevelCore.WantsRefresh(true, layer, free, liveValid, false, ShortcutOn("stalelevel"), ShortcutOn("stalelevelhh"), since))
                    {
                        if (sSlvRefreshMs.Count > 256) sSlvRefreshMs.Clear();
                        sSlvRefreshMs[key] = now;
                        // levelpin's native first (LevelPin.cs LpRefresh, docs/699; [LevelPin] Enabled=1): clears the pin and runs
                        // EA's own location refresh, no position change at all
                        int code = LpRefresh(sim);
                        ulong lot2; int level2, room2;
                        Sims3.SimIFace.Objects.GetLocation(sim.ObjectId, out lot2, out level2, out room2);
                        bool ok = code >= 1 && level2 == live.mLevel && room2 == live.mRoom;
                        string how = "native refresh " + code;
                        if (!ok)  // no native call, not pinned, or still wrong: the 1 mm nudge
                        {
                            sim.SetPosition(new Vector3(at.x + 0.001f, at.y, at.z));  // a changed position: the engine drops the route's level pin
                            sim.SetPosition(at);                                       // and back: net movement 0, level and room from the position
                            Sims3.SimIFace.Objects.GetLocation(sim.ObjectId, out lot2, out level2, out room2);
                            ok = level2 == live.mLevel && room2 == live.mRoom;
                            how += ", then nudge";
                        }
                        c[ok ? 8827 : 8828]++;
                        fixedText = "; refreshed in place (" + how + "): native level " + level2 + " room " + room2 + (ok ? "" : " (engine record not updated in this call)");
                    }
                    else c[8829]++;
                }

                if (!ShortcutOn("stalelevellog") && fixedText.Length == 0) return;
                int n;
                sSlvFails.TryGetValue(key, out n);
                if (sSlvFails.Count > 256) sSlvFails.Clear();
                sSlvFails[key] = ++n;
                if (sSlvLines >= StaleLevelCore.kMaxLines || !StaleLevelCore.Due(n)) return;
                sSlvLines++;
                c[8823]++;
                float[] dist = new float[StaleLevelCore.kEdits];
                for (int i = 0; i < dist.Length; i++)
                    dist[i] = sSlvEditWhat[i] != null && sSlvEditLot[i] == liveLot ? (sSlvEditAt[i] - at).Length() : -1f;
                int e = StaleLevelCore.Nearest(dist);
                string edit = e < 0 ? "none within " + StaleLevelCore.kNear + " m this session"
                    : sSlvEditWhat[e] + " " + dist[e].ToString("0.0") + " m level " + sSlvEditLevel[e] + ", " + (unchecked(System.Environment.TickCount - sSlvEditMs[e]) / 1000) + " s ago";
                DiagLine("stalelevel: " + sim.FullName + (sim.IsInActiveHousehold ? " (household)" : " (npc)") + " #" + n + " at " + V(at)
                    + ", cached level " + sim.Level + " room " + sim.RoomId + ", native level " + nLevel + " room " + nRoom + (nLot == liveLot ? "" : " lot 0x" + nLot.ToString("X"))
                    + ", live level " + live.mLevel + " room " + live.mRoom + ", stale " + layer + fixedText + "; last build edit near: " + edit);
            }
            catch (Exception) { c[8826]++; }
        }
    }
}
