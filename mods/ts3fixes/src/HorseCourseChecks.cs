using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Harness check of HorseCourse.cs (docs/12794). "make": a grown horse of a family of its own and copies of a jump of this town on a community lot without jumps, so that the course is
    // ours alone. coursenull: one jump, and a U of chairs around the place before it, open behind the jump; the game's run-up place is then outside, a long way round. The set-up counts only
    // when the same plan, with the jump's footprint on as in the game, answers 13.5 m or more. coursesmooth: three jumps. "force": the game's own order RunJumpingCourse, until its first plan is made. "clean" takes all away.
    public static partial class Fixes
    {
        const string kCrsName = "Crstester";
        const float kCrsNear = 4.5f, kCrsFar = 6.75f;  // the game's ring for the run-up, HorseJump.DoPlan; twice the second is its limit for the way there
        static SimDescription sCrsDesc;
        static readonly List<GameObject> sCrsThings = new List<GameObject>();
        static Vector3 sCrsAt;
        static HorseJump sCrsJump;
        static string sCrsSaid = "", sCrsAsked = "";
        static bool sCrsBusy;
        static int sCrsOffUs;  // most work in one tick in the off arm

        public static object CourseNullCheck(string what) { return CrsCheck("coursenull", what, kCrs); }
        public static object CourseSmoothCheck(string what) { return CrsCheck("coursesmooth", what, kCrs + 3); }

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        static object CrsCheck(string sw, string what, int slot)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sCrsBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sCrsSaid.Length > 0 && sCrsAsked == key) return head + sCrsSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word; verdict: SETUP";
            sCrsBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { CrsRun(head, key, what, on, sw == "coursenull"); }
                finally { sCrsBusy = false; }
            }));
            return head + "running";
        }

        static void CrsRun(string head, string key, string what, bool on, bool none)
        {
            string r;
            try { r = what == "clean" ? CrsClean() : what == "make" ? CrsMake(none) : none ? CrsForceNull(on) : CrsForceSmooth(on); }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "error: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            sCrsSaid = r;
            sCrsAsked = key;
            DiagLine(head + r);
        }

        static string CrsClean()
        {
            SimDescription d = sCrsDesc;
            sCrsDesc = null;
            sCrsJump = null;
            Sim s = d != null ? d.CreatedSim : null;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
                Simulator.Sleep(10);
            }
            if (d != null && d.Household != null) d.Household.Remove(d);
            if (s != null && !s.HasBeenDestroyed) s.Destroy();
            int n = sCrsThings.Count;
            foreach (GameObject o in sCrsThings) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sCrsThings.Clear();
            return "test horse and " + n + " things taken away, failed 0";
        }

        static bool CrsPark(Lot l)
        {
            string kind = l.CommercialLotSubType.ToString();
            return kind == "kSmallPark" || kind == "kBigPark" || kind == "kBeach" || kind == "kEP5_EquestrianCenter";
        }

        static List<Lot> CrsLots()
        {
            List<Lot> lots = new List<Lot>();
            int roomy = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || l.IsHouseboatLot() || l.IsDivingLot || l.GetObjects<HorseJump>().Length > 0) continue;
                if (CrsPark(l)) lots.Insert(roomy++, l);
                else lots.Add(l);
            }
            return lots;
        }

        static bool CrsOn(Lot l, Vector3 at) { return LotManager.GetLotAtPoint(at) == l && World.IsPositionOutside(at); }

        // One copy of the jump near this place, with ground to ride on before and behind it.
        static HorseJump CrsPut(HorseJump like, Lot lot, Vector3 near)
        {
            HorseJump jump = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as HorseJump;
            if (jump == null) return null;
            if (GlobalFunctions.PlaceAtGoodLocation(jump, new World.FindGoodLocationParams(near), false) && jump.LotCurrent == lot && jump.RoomId == 0)
            {
                Vector3 run = jump.ForwardVector * 7f;
                if (CrsOn(lot, jump.Position + run) && CrsOn(lot, jump.Position - run))
                {
                    jump.AddToWorld();
                    HorseJump.HorseJumpPortalComponent way = jump.PortalComponent as HorseJump.HorseJumpPortalComponent;
                    if (way != null) { way.RemovePortals(); way.AddPortals(); }  // they were made where the jump was born, out of the world
                    sCrsThings.Add(jump);
                    return jump;
                }
            }
            jump.Destroy();
            return null;
        }

        static void CrsDropThings()
        {
            foreach (GameObject o in sCrsThings) o.Destroy();
            sCrsThings.Clear();
            Simulator.Sleep(2);
        }

        static string CrsMake(bool none)
        {
            CrsClean();
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            HorseJump like = null;
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>())
                if (!j.HasBeenDestroyed && !j.IsCavaletti && j.IsFrontJump) { like = j; if (j is WallJump) break; }
            if (like == null) return "no jump in this town to copy; verdict: SETUP";
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            if (d == null) return "no horse made; verdict: SETUP";
            Household family = Household.Create();
            family.Name = kCrsName;
            d.FirstName = "Cora";
            d.LastName = kCrsName;
            family.Add(d);
            sCrsDesc = d;
            List<Lot> lots = CrsLots();
            if (lots.Count == 0) return "no community lot without jumps; verdict: SETUP";
            Sim s = d.Instantiate(lots[0].GetCenterPosition());
            if (s == null) return "no horse placed; verdict: SETUP";
            s.Autonomy.IncrementAutonomyDisabled();
            int want = none ? 1 : 3, tried = 0;
            float best = -1f;
            for (int n = 0; n < lots.Count && n < 15; n++)
                for (int i = 0; i < 5; i++)
                {
                    Vector3 mid = lots[n].GetCenterPosition();
                    if (i > 0) mid = (mid + lots[n].Corners[i - 1]) * 0.5f;
                    mid.y = World.GetTerrainHeight(mid.x, mid.z);
                    for (int k = 0; k < want; k++)
                        if (CrsPut(like, lots[n], mid + new Vector3(k * 9f, 0f, 0f)) == null) break;
                    if (sCrsThings.Count < want) { CrsDropThings(); continue; }
                    tried++;
                    sCrsJump = (HorseJump)sCrsThings[0];
                    Vector3 front = sCrsJump.RoutingStartSlotPos(0), away = (front - sCrsJump.RoutingEndSlotPos(0)).Normalize();
                    sCrsAt = front + away * (none ? 1.5f : 8f);
                    sCrsAt.y = World.GetTerrainHeight(sCrsAt.x, sCrsAt.z);
                    if (none) CrsPen(front, away);
                    s.SetPosition(sCrsAt);
                    s.SetForward(-away);
                    Simulator.Sleep(10);  // the things are seen by plans a moment later
                    float way = none ? CrsRunUp(s) : 0f;
                    if (way > best) best = way;
                    if (!none || way >= 2f * kCrsFar)
                        return "ready True, on " + lots[n].CommercialLotSubType + ", places tried " + tried + ", things " + sCrsThings.Count + (none ? ", way to the run-up place " + way.ToString("0.0") + " m" : "");
                    CrsDropThings();
                }
            sCrsJump = null;
            return "no place among " + tried + " with room" + (none ? ", longest way to the run-up place " + best.ToString("0.0") + " m, 13.5 wanted" : "") + "; verdict: SETUP";
        }

        // A half ring of chairs before the jump and two arms past it, open at the far end.
        static void CrsPen(Vector3 front, Vector3 away)
        {
            const float wide = 3.9f, step = 0.57f, arm = 9f;
            Vector3 side = new Vector3(away.z, 0f, -away.x);
            int ring = (int)Math.Ceiling(Math.PI * wide / step);
            for (int i = 0; i <= ring; i++)
            {
                float a = (float)(Math.PI * i / ring);
                CrsChair(front + side * ((float)Math.Cos(a) * wide) + away * ((float)Math.Sin(a) * wide));
            }
            for (float b = step; b <= arm; b += step)
            {
                CrsChair(front + side * wide - away * b);
                CrsChair(front - side * wide - away * b);
            }
        }

        static void CrsChair(Vector3 at)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (o == null) return;
            sCrsThings.Add(o);
            at.y = World.GetTerrainHeight(at.x, at.z);
            o.SetPosition(at);
            o.AddToWorld();
        }

        // The length of the way the game itself asks for when the horse stands too close to the first jump; -1 = no way. The game switches the jump's footprint on first.
        static float CrsRunUp(Sim s)
        {
            uint shape = ResourceUtils.HashString32("horsesJumpObstacle_ftp_pathingShape");
            sCrsJump.EnableFootprint(shape);
            try
            {
                Simulator.Sleep(5);
                return CrsRunUpWay(s);
            }
            finally { sCrsJump.DisableFootprint(shape); }
        }

        static float CrsRunUpWay(Sim s)
        {
            Vector3 front = sCrsJump.RoutingStartSlotPos(0);
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.DisableAvoidance, true);
            RadialRangeDestination ring = new RadialRangeDestination();
            ring.mCenterPoint = front;
            ring.mConeVector = (front - sCrsJump.RoutingEndSlotPos(0)).Normalize();
            ring.mfConeAngle = (float)Math.PI / 2f;
            ring.mfMinRadius = kCrsNear;
            ring.mfMaxRadius = kCrsFar;
            ring.ScoreFunctionWeights[0] = 0.8f;
            ring.ScoreFunctionWeights[6] = 0.2f;
            r.AddDestination(ring);
            r.SetValidRooms(sCrsJump.LotCurrent.LotId, new int[] { sCrsJump.RoomId });
            r.Plan();
            return r.PlanResult.Succeeded() ? r.GetDistanceRemaining() : -1f;
        }

        // Gives the order and waits until this horse's own first plan is finished; other horses of the town do not count. Null in "plan" = the text says why.
        static string CrsOrder(Sim s, out CrsPlan plan)
        {
            plan = null;
            Type course = typeof(HorseJump).GetNestedType("RunJumpingCourse", kStaticAll | System.Reflection.BindingFlags.Instance);
            System.Reflection.FieldInfo f = course != null ? course.GetField("Singleton", kStaticAll) : null;
            InteractionDefinition def = f != null ? f.GetValue(null) as InteractionDefinition : null;
            if (def == null) return "the game's order was not found";
            InteractionInstance order = def.CreateInstance(sCrsJump, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sCrsLast = null;
            sCrsWatch = s.ObjectId.Value;
            try
            {
                if (order == null || !s.InteractionQueue.Add(order)) return "the order was not taken";
                for (int i = 0; i < 1800 && sCrsLast == null; i++) Simulator.Sleep(1);
                plan = sCrsLast;
            }
            finally { sCrsWatch = 0; }
            return plan == null ? "no course was planned" : null;
        }

        static string CrsForceNull(bool on)
        {
            Sim s = sCrsDesc != null ? sCrsDesc.CreatedSim : null;
            if (s == null || s.HasBeenDestroyed || sCrsJump == null) return "make first; verdict: SETUP";
            s.SetPosition(sCrsAt);
            Simulator.Sleep(5);
            float way = CrsRunUp(s);
            if (way < 2f * kCrsFar) return "way to the run-up place only " + way.ToString("0.0") + " m; verdict: SETUP";
            CrsPlan p;
            string no = CrsOrder(s, out p);
            if (no != null) return no + "; verdict: SETUP";
            string line = "way to the run-up place " + way.ToString("0.0") + " m, null errors " + (p.NullError ? 1 : 0) + ", empty routes cleared " + (p.Cleared ? 1 : 0);
            return line + "; verdict: " + (p.NullError ? "BROKEN" : on && p.Cleared ? "FIXED" : "NOBUG");
        }

        static string CrsForceSmooth(bool on)
        {
            Sim s = sCrsDesc != null ? sCrsDesc.CreatedSim : null;
            if (s == null || s.HasBeenDestroyed || sCrsJump == null) return "make first; verdict: SETUP";
            if (EpSwapCount(typeof(CrsRouteHook)) < 2) return "needs a package built with --on coursesmooth; verdict: SETUP";
            s.SetPosition(sCrsAt);
            Simulator.Sleep(5);
            CrsPlan p;
            string no = CrsOrder(s, out p);
            if (no != null) return no + "; verdict: SETUP";
            if (p.PieceUs == 0) return "the plan had no pieces; verdict: SETUP";
            string line = "pieces begun too late " + p.Late + ", pauses " + p.Pauses + ", without a new tick " + p.Empty + ", most work in one tick " + CrsMs(p.StretchUs) + " ms, longest single piece " + CrsMs(p.PieceUs) + " ms";
            if (!on)
            {
                sCrsOffUs = p.StretchUs;
                return line + "; verdict: " + (p.Late >= 3 ? "BROKEN" : "NOBUG");
            }
            line += ", most work in one tick in the off arm " + CrsMs(sCrsOffUs) + " ms";
            return line + "; verdict: " + (sCrsOffUs == 0 ? "SETUP" : p.Late == 0 && p.Empty == 0 && p.Pauses > 0 && p.StretchUs < sCrsOffUs ? "FIXED" : "BROKEN");
        }

        static string CrsMs(int us) { return (us / 1000f).ToString("0.0"); }
    }
}
