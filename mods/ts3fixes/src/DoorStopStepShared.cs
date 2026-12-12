using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // doorstopstep's small helpers (docs/2009). On the fork they are shared with fixes that are not on main yet
    // (laneidlenudge LaneIdle.cs, standwaitlane StandWaitLane.cs, routecauselog's portal lookup, standwait's crib test,
    // laneplanclip LanePlanClip.cs). Copied here under Dss names so this PR builds alone; when those land, these fold
    // back into the shared ones.
    public static partial class Fixes
    {
        static float DssNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        // flat distance on one floor; another floor = float.MaxValue
        static float DssNear(Vector3 a, Vector3 b)
        {
            if (Math.Abs(a.y - b.y) > DoorStopStepCore.kLevelDy) return float.MaxValue;
            float dx = a.x - b.x, dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static bool DssInInventory(InteractionInstance ia)
        {
            GameObject t = ia != null ? ia.Target as GameObject : null;
            return t != null && !(t is Sim) && !t.HasBeenDestroyed && t.InInventory;
        }

        // the portal object nearest p within 2 m
        static GameObject DssNearestPortal(Vector3 p, out float dist)
        {
            GameObject best = null;
            dist = float.MaxValue;
            if (p == Vector3.Invalid) return null;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, 2f))
            {
                if (o == null || o is Sim || o.HasBeenDestroyed || o.PortalComponent == null) continue;
                float d = (o.Position - p).Length();
                if (d < dist) { dist = d; best = o; }
            }
            return best;
        }

        static bool DssIsDoor(GameObject o) { return o is Door || o is NonAnimatedDoor; }

        static bool DssPlayerOrder(Sim s)
        {
            if (s.InteractionQueue == null) return false;
            InteractionInstance ia = s.CurrentInteraction ?? s.InteractionQueue.GetHeadInteraction();
            return ia != null && !ia.Autonomous && ia.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
        }

        static FieldInfo sDssLotHandlers;
        static bool sDssLooked;

        // the Sim takes part in a privacy situation on its lot; unreadable = in one (never empty a bathroom on a guess)
        static bool DssInPrivacy(Sim s)
        {
            Lot lot = s.LotCurrent;
            if (lot == null || !lot.HasPrivacySituation) return false;
            if (!sDssLooked)
            {
                sDssLooked = true;
                sDssLotHandlers = typeof(Lot).GetField("mOnPortalPathPlanHandler", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            Delegate dl = sDssLotHandlers != null ? sDssLotHandlers.GetValue(lot) as Delegate : null;
            if (dl == null) return true;
            foreach (Delegate h in dl.GetInvocationList())
            {
                PrivacySituation p = h.Target as PrivacySituation;
                if (p != null && (p.SyncTarget == s || p.SimIsInPrivacySituation(s))) return true;
            }
            return false;
        }

        static bool DssCribNear(Vector3 p)
        {
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, 1f))
                if (o != null && o.GetType().Name.IndexOf("Crib", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // TEST-ONLY helpers of DoorStopStepCheck's stage (the repro doorstopstep-force)

        static Sim DssFind(string name)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.FullName == name) return s;
            return null;
        }

        // the lane of a door nearest p: its near and far end
        static bool DssLaneOf(GameObject door, Vector3 p, out Vector3 near, out Vector3 far)
        {
            near = far = Vector3.Invalid;
            PortalComponent pc = door.PortalComponent;
            if (pc == null) return false;
            float best = float.MaxValue;
            uint lanes = pc.GetNumLanes();
            for (uint i = 0; i < lanes && i < 4; i++)
            {
                Slot[] ss = pc.GetSlotsForLaneIndex(i);
                if (ss == null || ss.Length == 0) continue;
                Vector3 a = door.GetPositionOfSlot(ss[0]), b = door.GetPositionOfSlot(ss[ss.Length - 1]);
                float da = (a - p).Length(), db = (b - p).Length();
                if (Math.Min(da, db) >= best) continue;
                best = Math.Min(da, db);
                near = da <= db ? a : b;
                far = da <= db ? b : a;
            }
            return best < float.MaxValue;
        }

        static Vector3 DssOut(Route probe, Vector3 from, Vector3 dir)
        {
            float[] d = { 2f, 1.5f, 1f };
            for (int i = 0; i < d.Length; i++)
            {
                Vector3 p = new Vector3(from.x + dir.x * d[i], from.y, from.z + dir.z * d[i]);
                if (probe.IsPointRoutable(p)) return p;
            }
            return Vector3.Invalid;
        }

        // The repro's door: on the active household's home lot, the door nearest the waiter with a lane whose ends lie in two
        // rooms and room on both sides; the waiter's spot up to 2 m before the near end, the goal up to 2 m past the far end.
        static string DssStageDoor(Sim w, Route probe, out GameObject best, out Vector3 near, out Vector3 far, out Vector3 wAt, out Vector3 goal)
        {
            best = null;
            near = far = wAt = goal = Vector3.Invalid;
            Lot lot = HhHomeLot();
            if (lot == null) return "stage: home lot not found";
            float bestD = float.MaxValue;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                Vector3 n, f;
                if (d == null || d.HasBeenDestroyed || d.LockType != CommonDoor.tLock.Anybody || !DssLaneOf(d, w.Position, out n, out f)) continue;
                LotLocation ln = LotLocation.Invalid, lf = LotLocation.Invalid;
                World.GetLotLocation(n, ref ln);
                World.GetLotLocation(f, ref lf);
                if (ln == LotLocation.Invalid || lf == LotLocation.Invalid || ln.mRoom == lf.mRoom) continue;
                Vector3 ax = f - n;
                ax.y = 0f;
                if (ax.Length() < 0.1f) continue;
                ax.Normalize();
                Vector3 a = DssOut(probe, n, -ax), g = DssOut(probe, f, ax);
                float dist = (d.Position - w.Position).Length();
                if (a == Vector3.Invalid || g == Vector3.Invalid || dist >= bestD) continue;
                bestD = dist; best = d; near = n; far = f; wAt = a; goal = g;
            }
            return best == null ? "stage: no door with a lane between two rooms and room on both sides" : null;
        }

        static string DssCallWhy(Sim h, Phone ph, bool auto, bool hasCallable)
        {
            if (h.LotCurrent != null && h.LotCurrent.IsFireOnLot()) return "a fire on the lot";
            if (!ph.IsUsableBy(h)) return "phone not usable";
            if (auto && (h.LotCurrent == null || h.LotCurrent.IsWorldLot)) return "autonomous: on the world lot";
            float hr = SimClock.HoursPassedOfDay;
            if (auto && (hr < Sims3.Gameplay.Controllers.PhoneService.HourItsTooEarlyToCall || hr >= Sims3.Gameplay.Controllers.PhoneService.HourItsTooLateToCall)) return "autonomous: hour " + hr.ToString("0.0");
            if (auto && !hasCallable) return "autonomous: no relationship with a Sim it may call";
            return "the queue refused it (test or queue state)";
        }

        // up to three Sims the caller may call: related ones first, then any callable teen-or-older human by id
        static List<SimDescription> DssCallees(Sim h, out bool related)
        {
            List<SimDescription> to = new List<SimDescription>();
            related = false;
            foreach (Relationship r in h.SocialComponent.Relationships)
            {
                SimDescription d = r != null ? r.GetOtherSimDescription(h.SimDescription) : null;
                if (d == null || to.Contains(d) || !Phone.Call.CanCallSim(h.SimDescription, d, true, false, false)) continue;
                to.Add(d);
                related = true;
                if (to.Count >= 2) break;
            }
            List<SimDescription> rest = new List<SimDescription>();
            foreach (Household hh in Household.sHouseholdList)
                if (hh != null)
                    foreach (SimDescription d in hh.AllSimDescriptions)
                        if (d != null && d != h.SimDescription && d.IsHuman && d.TeenOrAbove && !to.Contains(d) && Phone.Call.CanCallSim(h.SimDescription, d, true, false, false)) rest.Add(d);
            rest.Sort(delegate(SimDescription a, SimDescription b) { return a.SimDescriptionId.CompareTo(b.SimDescriptionId); });
            for (int i = 0; i < rest.Count && to.Count < 3; i++) to.Add(rest[i]);
            return to;
        }
    }
}
