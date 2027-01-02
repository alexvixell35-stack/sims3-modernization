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
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Harness check of HorseCourse.cs (docs/12794). "make": a grown horse and its rider, a family of their own, she in the saddle (the order is for riders only, a free horse is refused), and copies of a jump of this town on a community lot without jumps, so that the course is
    // ours alone. coursenull: one jump, and a U of chairs around the place before it, open behind the jump; the game's run-up place is then outside, a long way round. The set-up counts only
    // when the same plan, with the jump's footprint on as in the game, answers 13.5 m or more. coursesmooth: three jumps. "force": the game's own order RunJumpingCourse, until its first plan is made. "clean" takes all away.
    public static partial class Fixes
    {
        const string kCrsName = "Crstester";
        const float kCrsNear = 4.5f, kCrsFar = 6.75f;  // the game's ring for the run-up, HorseJump.DoPlan; twice the second is its limit for the way there
        const int kCrsWait = 1800;  // ticks
        static SimDescription sCrsDesc, sCrsRider;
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
            SimDescription[] both = new SimDescription[] { sCrsRider, sCrsDesc };  // the rider first: her order ends the horse's part
            Sim rider = CrsSim(sCrsRider), horse = CrsSim(sCrsDesc);
            sCrsRider = sCrsDesc = null;
            sCrsJump = null;
            // The order lets go of the jumps when it ends, so they must still be there.
            if (rider != null)
            {
                CrsStill(rider);
                if (rider.Posture is RidingPosture && horse != null) { rider.UnParent(); RidingPosture.PostDismount(rider, horse); }
            }
            foreach (SimDescription d in both)
            {
                Sim s = CrsSim(d);
                if (s == null) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
            }
            if (rider != null || horse != null) Simulator.Sleep(10);
            foreach (SimDescription d in both)
            {
                if (d == null) continue;
                Sim s = CrsSim(d);
                if (d.Household != null) d.Household.Remove(d);
                if (s != null) s.Destroy();
            }
            int n = sCrsThings.Count;
            foreach (GameObject o in sCrsThings) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sCrsThings.Clear();
            return "test horse, rider and " + n + " things taken away, failed 0";
        }

        static Sim CrsSim(SimDescription d)
        {
            Sim s = d != null ? d.CreatedSim : null;
            return s == null || s.HasBeenDestroyed ? null : s;
        }

        // Ends all this Sim does and waits until it is over.
        static void CrsStill(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < kCrsWait && !s.HasBeenDestroyed && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(1);
        }

        static bool CrsMounted(Sim rider, Sim horse) { return rider.Parent == horse && rider.IsInRidingPosture && horse.IsInBeingRiddenPosture; }

        // Puts the rider on the horse where it stands, with the game's own test order: no walk, no jig. Null = she rides.
        static string CrsMount(Sim rider, Sim horse)
        {
            rider.Motives.MaxEverything();
            horse.Motives.MaxEverything();
            horse.BuffManager.RemoveElement(BuffNames.PetSkillFatigue);  // a tired horse is refused
            if (CrsMounted(rider, horse)) return null;
            CrsStill(rider);
            CrsStill(horse);
            Vector3 fore = horse.ForwardVector;
            rider.SetPosition(horse.Position + new Vector3(fore.z, 0f, -fore.x));
            Simulator.Sleep(5);
            InteractionInstance up = Sim.Debug_Mount.Singleton.CreateInstance(horse, rider, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!rider.InteractionQueue.Add(up)) return "the order to mount was not taken";
            for (int i = 0; i < kCrsWait && !(CrsMounted(rider, horse) && rider.InteractionQueue.Count == 0); i++) Simulator.Sleep(1);
            return CrsMounted(rider, horse) ? null : "the rider did not get on the horse, " + CrsDoes(rider);
        }

        static string CrsDoes(Sim s)
        {
            return "she does " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name) + ", exit reason " + s.ExitReason;
        }

        static Sim CrsBorn(SimDescription d, string name, Household family, Vector3 at)
        {
            d.FirstName = name;
            d.LastName = kCrsName;
            family.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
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
            List<Lot> lots = CrsLots();
            if (lots.Count == 0) return "no community lot without jumps; verdict: SETUP";
            sCrsDesc = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            sCrsRider = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (sCrsDesc == null || sCrsRider == null) return "no horse or rider made; verdict: SETUP";
            Household family = Household.Create();
            family.Name = kCrsName;
            Sim s = CrsBorn(sCrsDesc, "Cora", family, lots[0].GetCenterPosition()), rider = CrsBorn(sCrsRider, "Rhea", family, lots[0].GetCenterPosition());
            if (s == null || rider == null) return "no horse or rider placed; verdict: SETUP";
            s.TraitManager.RemoveAllElements();  // an untrained horse is not ridden
            Skill riding = rider.SkillManager.AddElement(SkillNames.Riding);
            if (riding == null) return "no riding skill; verdict: SETUP";
            riding.ForceSkillLevelUp(6);  // the order wants 2
            Relationship.Get(rider, s, true).LTR.UpdateLiking(90f);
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
                    float way = none ? CrsShortest(s) : 0f;
                    if (way > best) best = way;
                    if (!none || way >= 2f * kCrsFar + 1.5f)  // some spare, the plans differ
                    {
                        string no = CrsMount(rider, s);
                        if (no != null) return no + "; verdict: SETUP";
                        return "ready True, on " + lots[n].CommercialLotSubType + ", places tried " + tried + ", things " + sCrsThings.Count + (none ? ", way to the run-up place " + way.ToString("0.0") + " m" : "");
                    }
                    CrsDropThings();
                }
            sCrsJump = null;
            return "no place among " + tried + " with room" + (none ? ", longest way to the run-up place " + best.ToString("0.0") + " m, 15 wanted" : "") + "; verdict: SETUP";
        }

        // A half ring of chairs before the jump and two arms past it, open at the far end.
        static void CrsPen(Vector3 front, Vector3 away)
        {
            const float step = 0.57f, arm = 12f;
            Vector3 side = new Vector3(away.z, 0f, -away.x);
            for (int row = 0; row < 2; row++)  // the second row covers the gaps of the first: with one row the way was 12 m in one plan and 17 m in another
            {
                float wide = 3.4f + row * 0.5f;
                int ring = (int)Math.Ceiling(Math.PI * wide / step);
                for (int i = 0; i <= ring; i++)
                {
                    float a = (float)(Math.PI * i / ring);
                    CrsChair(front + side * ((float)Math.Cos(a) * wide) + away * ((float)Math.Sin(a) * wide));
                }
                for (float b = step * (row == 0 ? 1f : 0.5f); b <= arm; b += step)
                {
                    CrsChair(front + side * wide - away * b);
                    CrsChair(front - side * wide - away * b);
                }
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

        // The shortest of three such plans: the game's search does not end at the same point each time.
        static float CrsShortest(Sim s)
        {
            float low = float.MaxValue;
            for (int i = 0; i < 3; i++) low = Math.Min(low, CrsRunUp(s));
            return low;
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

        // Gives the rider the order and waits until her own first plan is finished; other riders of the town do not count. Null in "plan" = the text says why.
        static string CrsOrder(Sim rider, out CrsPlan plan)
        {
            plan = null;
            Type course = typeof(HorseJump).GetNestedType("RunJumpingCourse", kStaticAll | System.Reflection.BindingFlags.Instance);
            System.Reflection.FieldInfo f = course != null ? course.GetField("Singleton", kStaticAll) : null;
            InteractionDefinition def = f != null ? f.GetValue(null) as InteractionDefinition : null;
            if (def == null) return "the game's order was not found";
            InteractionInstance order = def.CreateInstance(sCrsJump, rider, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sCrsLast = null;
            sCrsWatch = rider.ObjectId.Value;  // the plan is made in her task
            try
            {
                if (order == null) return "the order was not made";
                if (!rider.InteractionQueue.Add(order)) return "the order was not taken: " + CrsAnswer(order);
                for (int i = 0; i < kCrsWait && sCrsLast == null; i++) Simulator.Sleep(1);
                plan = sCrsLast;
                if (plan == null) return "no course was planned, " + CrsDoes(rider);
                rider.InteractionQueue.CancelInteraction(order, true);  // the plan is all we want, the ride would go on for hours
                return null;
            }
            finally { sCrsWatch = 0; }
        }

        // The game's own answer to the order, by name.
        static string CrsAnswer(InteractionInstance order)
        {
            InteractionInstanceParameters p = order.GetInteractionParameters();
            GreyedOutTooltipCallback why = null;
            return order.InteractionDefinition.Test(ref p, ref why).ToString();
        }

        static string CrsForceNull(bool on)
        {
            Sim s = CrsSim(sCrsDesc), rider = CrsSim(sCrsRider);
            if (s == null || rider == null || sCrsJump == null) return "make first; verdict: SETUP";
            string no = CrsMount(rider, s);
            if (no != null) return no + "; verdict: SETUP";
            s.SetPosition(sCrsAt);  // she goes with the horse
            Simulator.Sleep(5);
            float way = CrsShortest(s);
            if (way < 2f * kCrsFar) return "way to the run-up place only " + way.ToString("0.0") + " m; verdict: SETUP";
            CrsPlan p;
            no = CrsOrder(rider, out p);
            if (no != null) return no + "; verdict: SETUP";
            string line = "way to the run-up place " + way.ToString("0.0") + " m, null errors " + (p.NullError ? 1 : 0) + ", empty routes cleared " + (p.Cleared ? 1 : 0);
            return line + "; verdict: " + (p.NullError ? "BROKEN" : on && p.Cleared ? "FIXED" : "NOBUG");
        }

        static string CrsForceSmooth(bool on)
        {
            Sim s = CrsSim(sCrsDesc), rider = CrsSim(sCrsRider);
            if (s == null || rider == null || sCrsJump == null) return "make first; verdict: SETUP";
            if (EpSwapCount(typeof(CrsRouteHook)) < 2) return "coursesmooth was off at load; verdict: SETUP";
            string no = CrsMount(rider, s);
            if (no != null) return no + "; verdict: SETUP";
            s.SetPosition(sCrsAt);  // she goes with the horse
            Simulator.Sleep(5);
            CrsPlan p;
            no = CrsOrder(rider, out p);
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
