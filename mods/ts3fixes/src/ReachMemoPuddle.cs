using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // reachmemopuddle / reachmemopuddlehh (tunings kReachMemoPuddle, kReachMemoPuddleHh; default off; docs/721 §7). A site of
    // the shared reach memo (ReachMemo.cs, rules in ReachMemoCore.cs).
    // [verified, decompiled] Sim.AutonomousSplashInPuddle: the autonomy test only asks World.HasAnyValidRainPuddlesOnLot; Run
    // sorts the lot's valid outdoor rain puddles by distance and plans a sync PlanToPoint to the nearest three until one
    // succeeds, else returns false. A puddle the Sim cannot reach (IP soaks s2781-s2784, Collins: level 2 room 12, which no
    // room of the Sims connects to) is planned again on every pick: 82+ FailedBecauseNoDestinationSpecified routefails per run.
    // Fix: Run registers its Sim; RouteBackoffHook.PlanHook reports each plan's goal and final result (RmpNote). After Run,
    // each puddle whose plan failed with no destination, no path or a locked portal (ReachMemoCore.kMaskPuddle) is kept per
    // (lot, puddle point, Sim, level, the start room's portal-linked group; the room alone while a door of the lot is locked)
    // for kReachMemoMinutes. The autonomy test then answers false (EA's own answer for "nothing to splash in") when each
    // puddle Run could plan (the three nearest valid ones, ReachMemoCore.PicksRemembered) is remembered for that Sim; one not
    // yet planned keeps EA's answer. Both plan paths feed it (sync and the native async job both return through
    // RouteBackoffHook.PlanHook). Entries drop as the shared memo's do (portal-cache version: build / buy, doors, locks;
    // another level or room group is another key; age). Only the autonomous pick is touched (EA's Test refuses the user-directed
    // case anyway); the splash itself (Terrain.SplashInPuddle) is untouched.
    // reachmemopuddle: NPCs; reachmemopuddlehh: household and selected Sims, only with reachmemopuddle on (DecideGated).
    // Installed only when reachmemopuddle is on at load.
    // Counters: [8756] tests answered false NPC, [8757] household, [8758] would (switch off), [8759] answers remembered,
    // [8760] errors; stale entries dropped count in [8237] with the other sites.
    public static partial class Fixes
    {
        const int kRmp = 8756;

        sealed class RmpPlan { public Vector3 Goal; public RoutePlanResultType Type; }
        static readonly Dictionary<Sim, List<RmpPlan>> sRmpProbe = new Dictionary<Sim, List<RmpPlan>>();
        static readonly Dictionary<ulong, bool> sRmpLots = new Dictionary<ulong, bool>();  // lots that hold a puddle answer (cheap test skip)
        static string sRmpMissing = "";

        static void ApplyReachMemoPuddle()
        {
            if (!Instantiator.kReachMemoPuddle) return;  // reachmemopuddlehh needs reachmemopuddle
            Type ia = typeof(Sim).GetNestedType("AutonomousSplashInPuddle", BindingFlags.Public | BindingFlags.NonPublic);
            Type def = ia != null ? ia.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic) : null;
            Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            sRmpMissing = ia == null ? "Sim+AutonomousSplashInPuddle" : def == null ? "Sim+AutonomousSplashInPuddle+Definition"
                : ((NotPatchable(ia, "Run", Type.EmptyTypes) ?? "") + " " + (NotPatchable(def, "Test", test) ?? "")).Trim();
            if (sRmpMissing.Length > 0) { AppliedLog().Add("reachmemopuddle: not patchable: " + sRmpMissing); return; }
            TunedLog("kReachMemoPuddle", Patch(ia, "Run", Type.EmptyTypes, typeof(RmpRunHook), "RunHook", "RunOrig")
                & Patch(def, "Test", test, typeof(RmpTestHook), "TestHook", "TestOrig"),
                "Sim+AutonomousSplashInPuddle.Run, +Definition.Test");
        }

        // From RouteBackoffHook.PlanHook: goal and final result of a plan routed by sim. Cheap when no Run is open.
        internal static void RmpNote(Sim sim, Vector3 goal, RoutePlanResult r)
        {
            if (sRmpProbe.Count == 0 || sim == null) return;
            List<RmpPlan> l;
            if (sRmpProbe.TryGetValue(sim, out l) && l.Count < 8) l.Add(new RmpPlan { Goal = goal, Type = r.mType });
        }

        // Keyed by the puddle point (not the route's goal, which the router may move), the Sim, its level and its room group
        // (RmpGroup).
        static string RmpKey(Lot lot, Vector3 p, Sim actor, long stamp)
        {
            return "p/" + lot.LotId.ToString("X") + "/" + Math.Round(p.x * 2) + "," + Math.Round(p.y * 2) + "," + Math.Round(p.z * 2) + "/" + RmId(actor) + "/" + RmpGroup(lot, actor.RoomId, actor.Level, stamp) + "/" + actor.Level;
        }

        // The start room's portal-linked group (ReachMemoCore.RoomGroup), cached per lot and stamp. While any door of the lot
        // is locked, the room alone: a lock splits the group for the Sims it keeps out (never assume past a player's lock).
        static readonly Dictionary<long, int> sRmpGroups = new Dictionary<long, int>();
        static ulong sRmpGroupLot;
        static long sRmpGroupStamp = long.MinValue;
        static bool sRmpGroupLocked;

        static int RmpGroup(Lot lot, int room, int level, long stamp)
        {
            if (lot.LotId != sRmpGroupLot || stamp != sRmpGroupStamp)
            {
                sRmpGroups.Clear();
                sRmpGroupLot = lot.LotId; sRmpGroupStamp = stamp;
                sRmpGroupLocked = false;
                foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                    if (d != null && d.LockType != CommonDoor.tLock.Anybody) { sRmpGroupLocked = true; break; }
            }
            if (sRmpGroupLocked) return room;
            long k = ((long)level << 32) | (uint)room;
            int g;
            if (sRmpGroups.TryGetValue(k, out g)) return g;
            ulong lotId = lot.LotId;
            g = ReachMemoCore.RoomGroup(room, delegate(int r) { return World.GetConnectedRooms(lotId, r, level); });
            if (sRmpGroups.Count < 256) sRmpGroups[k] = g;
            return g;
        }

        // Each plan's goal matched to the lot's valid puddle within 1 m (the point Run planned to); a goal with none is not kept.
        static void RmpAfter(Sim actor, List<RmpPlan> plans)
        {
            Lot lot = actor.LotCurrent;
            if (lot == null || plans == null || plans.Count == 0) return;
            long stamp = RmStamp(lot, 0);
            List<Vector3> puddles = World.GetRainPuddles(lot.LotId);
            foreach (RmpPlan p in plans)
            {
                if (p.Goal == Vector3.Invalid || !ReachMemoCore.Remember((int)p.Type, ReachMemoCore.kMaskPuddle)) continue;
                Vector3 q = Vector3.Invalid;
                float best = 1f;
                foreach (Vector3 c in puddles)
                {
                    float d = (c - p.Goal).LengthSqr();
                    if (d < best) { best = d; q = c; }
                }
                if (q == Vector3.Invalid) continue;
                RmPut(RmpKey(lot, q, actor, stamp), q, stamp, stamp, p.Type);
                sRmpLots[lot.LotId] = true;
                PatchCounters()[kRmp + 3]++;
            }
        }

        // ReachMemoPuddleCheck result: the counters and hook state (read-only). ReachMemoPuddleCheck lot: the selected Sim's lot's
        // valid puddles and which are remembered for it.
        public static object ReachMemoPuddleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "reachmemopuddle (switch " + (ShortcutOn("reachmemopuddle") ? "on" : "off") + ", household " + (ShortcutOn("reachmemopuddlehh") ? "on" : "off")
                + "): tests refused npc " + c[kRmp] + ", household " + c[kRmp + 1] + ", would " + c[kRmp + 2] + ", answers remembered " + c[kRmp + 3] + ", errors " + c[kRmp + 4]
                + ", lots " + sRmpLots.Count + ", stale dropped (all sites) " + c[kRm + 7] + "; " + (Instantiator.kReachMemoPuddle ? GlMembers(sRmpMissing) : "not installed (off at load)");
            if (what == "result") return counters;
            if (what != "lot") return "reachmemopuddle <result|lot>";
            try
            {
                Sim a = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
                Lot lot = a != null ? a.LotCurrent : null;
                if (lot == null) return "reachmemopuddle lot: no selected Sim on a lot; " + counters;
                long stamp = RmStamp(lot, 0);
                string s = "reachmemopuddle lot: " + a.FullName + " room " + a.RoomId + " level " + a.Level + ":";
                int n = 0;
                foreach (Vector3 p in World.GetRainPuddles(lot.LotId))
                {
                    if (!Terrain.SplashInPuddle.IsPuddleValid(p, false, true) || n++ >= 12) continue;
                    RoutePlanResultType t;
                    s += " " + V(p) + (RmLookup(RmpKey(lot, p, a, stamp), p, stamp, stamp, Instantiator.kReachMemoMinutes, out t) ? " (" + t + ")" : " (not remembered)");
                }
                return (n == 0 ? s + " no valid puddle" : s) + "; " + counters;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "reachmemopuddle lot: " + e.GetType().Name; }
        }

        // `this` is the game's AutonomousSplashInPuddle.
        public abstract class RmpRunHook : Interaction<Sim, Sim>
        {
            public bool RunHook()
            {
                Sim actor = Actor;
                bool mine = actor != null && !sRmpProbe.ContainsKey(actor);
                if (mine) sRmpProbe[actor] = new List<RmpPlan>(3);
                bool ok = false;
                try { ok = RunOrig(); }
                finally
                {
                    if (mine)
                    {
                        List<RmpPlan> l;
                        sRmpProbe.TryGetValue(actor, out l);
                        sRmpProbe.Remove(actor);
                        try { RmpAfter(actor, l); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kRmp + 4]++; }
                    }
                }
                return ok;
            }
            public bool RunOrig() { return false; }  // receives Run's original body
        }

        // `this` is the game's AutonomousSplashInPuddle.Definition.
        public class RmpTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    Lot lot = a.LotCurrent;
                    if (lot == null || !sRmpLots.ContainsKey(lot.LotId)) return true;
                    long stamp = RmStamp(lot, 0);
                    List<Vector3> all = World.GetRainPuddles(lot.LotId);
                    float[] d2 = new float[all.Count];
                    bool[] known = new bool[all.Count];
                    Vector3 at = a.Position;
                    int n = 0;
                    foreach (Vector3 p in all)
                    {
                        if (!Terrain.SplashInPuddle.IsPuddleValid(p, false, true)) continue;  // Run's own filter and distance
                        d2[n] = (at - p).LengthSqr();
                        RoutePlanResultType t;
                        known[n++] = RmLookup(RmpKey(lot, p, a, stamp), p, stamp, stamp, Instantiator.kReachMemoMinutes, out t);
                    }
                    if (!ReachMemoCore.PicksRemembered(d2, known, n)) return true;  // a puddle Run could plan is not (or no longer) remembered: EA's answer
                    bool player = IsPlayerSim(a);
                    int v = ReachMemoCore.DecideGated(true, player, ShortcutOn("reachmemopuddle"), ShortcutOn("reachmemopuddlehh"));
                    if (v == ReachMemoCore.kSkip) { PatchCounters()[player ? kRmp + 1 : kRmp]++; return false; }
                    if (v == ReachMemoCore.kWould) PatchCounters()[kRmp + 2]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmp + 4]++; }
                return true;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }  // receives Test's original body
        }
    }
}
