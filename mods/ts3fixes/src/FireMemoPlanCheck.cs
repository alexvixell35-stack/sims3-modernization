using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FireMemoPlanCheck (test only, docs/12801, repro firememoplan-force): reachmemofire and fireclip on the same fire.
    //   old / new  the answers of reachmemofire's hook before / after docs/12801 (old is the off arm)
    //   setup      one fire outdoors on the home lot inside a closed ring of 24 chairs, a Sim the player does not control 4 m off.
    //   gate       throws unless EA's two plans fail with an answer the memo keeps and fireclip's walk through objects has a plan
    //   push       Fire.Extinguish on that Sim, as ReachMemoCheck pushnpc does
    //   verdict    BROKEN: fireclip's way was thrown away (the fire may still go out later by another way); FIXED: it was handed over and the fire was put out
    //   clean      fire and chairs gone, the new answers back
    public static partial class Fixes
    {
        const int kFmpChairs = 24;
        const float kFmpRing = 2.2f, kFmpStand = 4f;
        static readonly List<GameObject> sFmpChairs = new List<GameObject>();
        static Fire sFmpFire;
        static Sim sFmpNpc;
        static readonly int[] sFmpSnap = new int[4];
        static readonly FieldInfo sFmpWatch = typeof(FireSource).GetField("mSimsWatchingFire", kInstAll);

        static int[] FmpCounts()
        {
            int[] c = PatchCounters();
            return new int[] { c[kRmHandover], c[kRmThrown], c[kFcpPutOut], c[kRm + 4] + c[kFcpErrors] };
        }

        // Which parts the build holds. FcpFireReactOnly is fireclip's repair for a put-out outranked by the fire reaction (another pull request).
        static string FmpBuild()
        {
            return "build: reachmemofire " + (Instantiator.kReachMemoFire && sRmMissing.Length == 0 ? "in" : "MISSING")
                + ", reachuse " + (Instantiator.kReachUse && sRuMissing.Length == 0 ? "in" : "MISSING") + ", fireclip " + (sFcpHooked && sFcpCur != null ? "in" : "MISSING")
                + ", fireclip reaction repair " + (typeof(Fixes).GetMethod("FcpFireReactOnly", BindingFlags.Static | BindingFlags.NonPublic) != null ? "in" : "not in");
        }

        static Vector3 FmpAt(Vector3 c, float r, int i, int n)
        {
            double a = i * 2.0 * Math.PI / n;
            Vector3 p = new Vector3(c.x + r * (float)Math.Cos(a), c.y, c.z + r * (float)Math.Sin(a));
            p.y = World.GetTerrainHeight(p.x, p.z);
            return p;
        }

        // Open, flat ground of the lot round c, out to where the Sim stands.
        static bool FmpOpen(Lot lot, Vector3 c)
        {
            for (int i = 0; i < 16; i++)
            {
                Vector3 p = FmpAt(c, kFmpStand + 0.5f, i, 16);
                if (LotManager.GetLotAtPoint(p) != lot || !LotManager.RoomIdIsOutside(World.GetRoomId(p)) || Math.Abs(p.y - c.y) > 0.5f) return false;
            }
            return true;
        }

        static void FmpClean()
        {
            foreach (GameObject o in sFmpChairs) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFmpChairs.Clear();
            if (sFmpFire != null && !sFmpFire.HasBeenDestroyed) sFmpFire.Destroy();
            sFmpFire = null;
            sFmpNpc = null;
        }

        // EA's two plans of Fire.PlanRouteToExtinguish on routes of our own, so neither the memo nor fireclip hears of it.
        static RoutePlanResultType FmpEaPlan(Sim s, Fire f)
        {
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.UseMostDirectPath, true);
            r.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, true);
            int[] room = { f.RoomId };
            if (!r.PlanToPointRadialRange(f.Position, FcpMin(), FcpMax(), RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, f.LotCurrent.LotId, room).Succeeded())
            {
                r.AddObjectToIgnoreForRoute(f.ObjectId);
                r.PlanToPointRadialRange(f.Position, 0f, FcpMax(), RouteDistancePreference.PreferFurthestFromRouteDestination, RouteOrientationPreference.TowardsObject, f.LotCurrent.LotId, room);
            }
            return r.PlanResult.mType;
        }

        // The object that makes Sims react: one per lot with a fire, made with its first fire and gone with its last (FireManager.RegisterFire).
        static FireSource FmpSource()
        {
            Lot lot = sFmpFire.LotCurrent;
            return lot != null && lot.FireManager != null ? lot.FireManager.FireSource : null;
        }

        static bool FmpCalm()
        {
            FireSource src = FmpSource();
            List<Sim> calm = src != null && sFmpWatch != null ? sFmpWatch.GetValue(src) as List<Sim> : null;
            return calm != null && calm.Contains(sFmpNpc);
        }

        static string FmpSetup()
        {
            FmpClean();
            Sim sim = PlumbBob.SelectedActor;
            Lot lot = sim != null ? sim.LotHome : null;
            if (lot == null || lot.IsWorldLot) throw new RmGateException("firememoplan setup: NO CASE (no selected Sim with a home lot)");
            Vector3 c = Vector3.Invalid;
            for (int i = 0; i < 200 && c == Vector3.Invalid; i++)
            {
                Vector3 p = lot.GetRandomPosition(false, true);
                if (p != Vector3.Invalid && LotManager.GetLotAtPoint(p) == lot && FmpOpen(lot, p)) c = p;
            }
            if (c == Vector3.Invalid) throw new RmGateException("firememoplan setup: NO CASE (no open ground 9 m wide on the home lot)");
            sFmpNpc = RmNpcPlace(lot, sim.Household);
            if (sFmpNpc == null) throw new RmGateException("firememoplan setup: NO CASE (no Sim of another household)");
            sFmpFire = FireManager.AddFire(c, true);
            if (sFmpFire == null) throw new RmGateException("firememoplan setup: NO CASE (the game refused the fire)");
            c = sFmpFire.Position;  // the fire stands on the middle of its tile
            // A fire department's Sim is in its situation and gets no fire reaction (FireSource.ShouldReactToFire); a townsperson would,
            // and that ends the put-out. EA's own list of Sims the lot's fire source leaves alone gives this one the same.
            FireSource src = FmpSource();
            if (src == null) throw new RmGateException("firememoplan setup: NO CASE (the lot has no FireSource)");
            if (sFmpWatch == null) throw new RmGateException("firememoplan setup: NO CASE (FireSource.mSimsWatchingFire not found)");
            List<Sim> calm = sFmpWatch.GetValue(src) as List<Sim>;
            if (calm == null) sFmpWatch.SetValue(src, calm = new List<Sim>());
            calm.Add(sFmpNpc);
            for (int i = 0; i < kFmpChairs; i++)
            {
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
                if (o == null) throw new RmGateException("firememoplan setup: NO CASE (no chair made)");
                sFmpChairs.Add(o);
                o.SetPosition(FmpAt(c, kFmpRing, i, kFmpChairs));
                o.AddToWorld();
            }
            sFmpNpc.InteractionQueue.CancelAllInteractions();
            sFmpNpc.SetPosition(FmpAt(c, kFmpStand, 0, 1));
            return "firememoplan setup: fire " + RmId(sFmpFire) + ", chairs " + sFmpChairs.Count + ", " + sFmpNpc.FullName + "; " + FmpBuild();
        }

        static string FmpGate()
        {
            if (sFmpFire == null || sFmpFire.HasBeenDestroyed || sFmpNpc == null || sFmpNpc.HasBeenDestroyed) throw new RmGateException("firememoplan gate: NO CASE (the fire or the Sim is gone)");
            if (!FmpCalm()) throw new RmGateException("firememoplan gate: NO CASE (the lot's FireSource does not leave the Sim alone)");
            Lot lot = sFmpFire.LotCurrent;
            RoutePlanResultType ea = FmpEaPlan(sFmpNpc, sFmpFire);
            Route clip = FrPlan(sFmpNpc, FcpPolicy(lot, sFmpFire, FcpMin(), FcpMax(), false), lot.GetObjects<Fire>(), true, false, true);
            string line = " (the game's plan " + ea + ", fireclip's walk " + (clip != null ? "found" : "none") + ", player's Sim " + IsPlayerSim(sFmpNpc) + "); " + FmpBuild();
            if (!ReachMemoCore.Remember((int)ea, ReachMemoCore.kMaskFire) || clip == null || IsPlayerSim(sFmpNpc)) throw new RmGateException("firememoplan gate: NO CASE" + line);
            return "firememoplan gate: CASE" + line;
        }

        static string FmpPush()
        {
            if (sFmpFire == null || sFmpFire.HasBeenDestroyed || sFmpNpc == null || sFmpNpc.HasBeenDestroyed) return "firememoplan push: no fire or no Sim";
            RmClear();
            sFcpCool.Clear();
            Array.Copy(FmpCounts(), sFmpSnap, sFmpSnap.Length);
            sFmpNpc.InteractionQueue.CancelAllInteractions();
            bool ok = sFmpNpc.InteractionQueue.Add(Fire.Extinguish.Singleton.CreateInstance(sFmpFire, sFmpNpc, new InteractionPriority(InteractionPriorityLevel.Fire, 5f), false, true));
            return "firememoplan push: " + (ok ? "queued" : "refused") + " for " + sFmpNpc.FullName;
        }

        static string FmpVerdict()
        {
            int[] n = FmpCounts();
            for (int i = 0; i < n.Length; i++) n[i] -= sFmpSnap[i];
            bool burns = sFmpFire != null && !sFmpFire.HasBeenDestroyed;
            string v = sRmPlanOld ? (n[1] > 0 && n[0] == 0 ? "BROKEN"  /* a second Sim may still put the fire out by another way, so the fire is shown, not asked for */ : "UNEXPECTED")
                : (n[0] > 0 && n[1] == 0 && !burns ? "FIXED"  /* fireclip counts a tile only when it is gone in the same moment, so its count is shown, not asked for */ : "UNEXPECTED");
            if (n[3] != 0) v = "UNEXPECTED";
            return "firememoplan result (" + (sRmPlanOld ? "old" : "new") + "): handed over " + n[0] + ", thrown away " + n[1] + ", put out after fireclip " + n[2]
                + ", fire burns " + burns + ", errors " + n[3] + "; verdict: " + v + "; " + FmpBuild();
        }

        public static object FireMemoPlanCheck(string what)
        {
            string line;
            switch (what)
            {
                case "old": sRmPlanOld = true; line = "firememoplan: old answers"; break;
                case "new": sRmPlanOld = false; line = "firememoplan: new answers"; break;
                case "setup": line = FmpSetup(); break;
                case "gate": line = FmpGate(); break;
                case "push": line = FmpPush(); break;
                case "verdict": line = FmpVerdict(); break;
                case "clean": FmpClean(); sRmPlanOld = false; line = "firememoplan: clean"; break;
                default: return "firememoplan: old | new | setup | gate | push | verdict | clean";
            }
            DiagLine(line);
            return line;
        }
    }
}
