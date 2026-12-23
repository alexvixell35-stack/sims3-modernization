using System;
namespace Ts3Fixes
{
    // What one blocked-target fix needs from the shared mechanism (ReachAssist.cs, docs/626). A small table per task.
    //   Task      per-task counters and log name (ReachAssistCore.kTask*)
    //   Switch    the switch for Sims the player does not control; HhSwitch for household and selected Sims, which acts
    //             only with Switch on too (null: no household variant)
    //   Reach     the near spot lies MinDist..Reach metres (flat) from the goal
    //   Grace     wait the shared grace and plan again first (false only at portals and showers, where clipping is at once)
    //   ClipWalk  the walk through objects is allowed (walls and locked doors always count)
    //   SnapMax   0 = never snapped; otherwise at most kSnapCap metres
    //   SimRing   the goal is a ring round a Sim (a guest's cheer, a scare): the target may be a Sim; the near spot keeps
    //             MinDist from it, a clip walk never ends on a Sim, and the policy never snaps (SnapMax 0)
    //   NearFirst the near spot (a normal walk, doorway places first) is tried before the clip walk (fire: spray from the
    //             doorway before walking through a burning room's furniture)
    //   PlaceOk   the caller's own test of a place to stand (x, y, z), on top of reach / level / wall (fire: not on a burning
    //             tile); asked of the repaired goal, the clip walk's end and every near place. Null: none
    public delegate bool PlaceTest(float x, float y, float z);

    public sealed class ReachPolicy
    {
        public int Task;
        public string Switch, HhSwitch;
        public float Reach, MinDist, SnapMax;
        public bool Grace, ClipWalk, SimRing, NearFirst;
        public PlaceTest PlaceOk;
    }

    // Game-independent rules of ReachAssist.cs (reachuse2 / reachuse2hh and every fix that calls ReachAssist.TryResolve),
    // checked offline by tools/selftest/reachassist.
    //
    // A task whose spot is closed by objects (not by a Sim, not by a locked door) gets, in this order:
    //   1. the grace: the Sim stands the shared grace (HhGraceMs) and the game plans again; an open spot is walked normally
    //   2. the goal repair: a plan whose goal points ignore slot obstruction and footprints near the goal, walked normally
    //   3. the clip walk: a plan that passes through objects to the real spot, at most kClipMax, no Sim at its end
    //   4. the near spot: the nearest place MinDist..Reach from the goal, on its level, no wall between
    //   5. the faded snap: onto the goal, at most SnapMax, same lot and level, no wall between, never into a room the player
    //      locked against the Sim, no Sim there
    //   6. otherwise the game's own answer, and the case cools down (no retry loop)
    public static class ReachAssistCore
    {
        public const int kTaskOther = 0, kTaskFire = 1, kTaskFood = 2, kTaskKitchen = 3, kTaskCarry = 4, kTaskCheer = 5, kTaskScare = 6, kTaskComeSee = 7,
            kTaskDance = 8, kTaskCrib = 9, kTaskMeet = 10, kTaskPlay = 11, kTaskChild = 12;
        public const int kKeep = 0, kGrace = 1, kRepair = 2, kClip = 3, kNear = 4, kSnap = 5;
        public const float kClipMax = 6f, kMaxDy = 1f, kSnapCap = HhSharedCore.kSnapCap;

        // The table. Fire: the game's own extinguish ring ends at 2.5 m, reachuse reached 4 m. Kitchen, food, carry: the
        // game's 0.7-1 m use radius plus one tile; slot routes snap 2 m at most (blockeduse's walk up puts the Sim near the
        // object first), point routes 1.5 m.
        public static ReachPolicy Policy(int task)
        {
            ReachPolicy p = new ReachPolicy();
            p.Task = task; p.Grace = true; p.ClipWalk = true;
            switch (task)
            {
                case kTaskFire: p.Switch = "fireclip"; p.HhSwitch = "fireclip" + "hh"; p.Reach = 4f; p.MinDist = 0.5f; p.SnapMax = 1.5f; break;
                case kTaskFood: case kTaskKitchen: case kTaskCarry: p.Switch = "reachuse2"; p.HhSwitch = "reachuse2" + "hh"; p.Reach = 1.5f; p.SnapMax = 1.5f; break;
                // rings round a Sim (docs/624): EA's own ring, without its room and angle limits, plus one tile for the cheer
                case kTaskCheer: p.Switch = "reachmore"; p.HhSwitch = "reachmore" + "hh"; p.SimRing = true; p.MinDist = kCheerMin; p.Reach = kCheerMax + 1f; p.SnapMax = 0f; break;
                case kTaskScare: p.Switch = "reachmore"; p.HhSwitch = "reachmore" + "hh"; p.SimRing = true; p.MinDist = kScareMin; p.Reach = kScareMax; p.SnapMax = 0f; break;
                // EA's goal limited to the target's room (docs/642, reachprop): look from the doorway, never a clip walk, never a snap
                case kTaskComeSee: p.Switch = "reachprop"; p.HhSwitch = "reachprop" + "hh"; p.ClipWalk = false; p.MinDist = kComeSeeMin; p.Reach = kComeSeeMax + 1f; p.SnapMax = 0f; break;
                // reachplay (docs/733): EA's dance ring round a music object (the stereo's 2-7 m here; Policy(task, ia) takes the
                // interaction's own ring, DanceRing) without its room limit: the doorway and ring places; never a clip walk, never a snap
                case kTaskDance: p.Switch = "reachplay"; p.HhSwitch = "reachplay" + "hh"; p.ClipWalk = false; p.MinDist = kDanceMin; p.Reach = kDanceMax; p.SnapMax = 0f; break;
                // a slot the Sim must stand on (the crib's side, a social jig's slot): the grace (planned again from where the
                // Sim stands) and the goal repair only; never a clip walk (never into a crib, never onto a partner), no near
                // spot (the animation needs the slot), never a snap
                case kTaskCrib: case kTaskMeet: p.Switch = "reachplay"; p.HhSwitch = "reachplay" + "hh"; p.ClipWalk = false; p.Reach = 0f; p.SnapMax = 0f; break;
                // play partners and a carried child (ReachPlay.cs): scope only; their own rules (a reachable meeting place, a
                // near place in EA's tag reach, the nearest free floor place); never a clip walk, never a snap
                case kTaskPlay: case kTaskChild: p.Switch = "reachplay"; p.HhSwitch = "reachplay" + "hh"; p.ClipWalk = false; p.Reach = kTagNear; p.SnapMax = 0f; break;
                default: p.Reach = 1.5f; p.SnapMax = 0f; break;
            }
            return p;
        }

        // EA's rings (AgingManager.kCheerForBirthdayMin/MaxDistanceToCheer, Sim+BaseScare.kMin/MaxRouteRadius)
        public const float kCheerMin = 2f, kCheerMax = 3.5f, kScareMin = 1f, kScareMax = 2.5f;
        // ComeAndSeeComponent.ComeAndSee.kRouteRange (0.5-2 m, in the target's room only)
        public const float kComeSeeMin = 0.5f, kComeSeeMax = 2f;

        // Stereo.kMinDistanceToUse / kMaxDistanceToUse (RouteNearStereo's ring): Policy(kTaskDance) without an interaction
        public const float kDanceMin = 2f, kDanceMax = 7f;
        // PlayTagInteraction tags a prey within 3 m (RunAfterPreyLoop: GetDistanceToObject < 3); its walk goes 0.7 m from the
        // prey's spot. The near place stays inside the tag reach: kTagMin..kTagNear from that spot.
        public const float kTagMin = 0.7f, kTagNear = 2.5f;
        // PlayCatchInteraction.CreateJig: further random jig places tried when a player cannot reach its slot
        public const int kMeetTries = 3;

        // slot routes (blockeduse's steps) may snap a little farther: the Sim walked up to the object's room first
        public const float kSnapSlot = 2f;

        public static float SnapLimit(float policyMax) { return policyMax <= 0f ? 0f : policyMax > kSnapCap ? kSnapCap : policyMax; }

        static bool Has(string chain, string part) { return chain != null && chain.IndexOf(part) >= 0; }

        static bool HasAny(string chain, string[] parts)
        {
            foreach (string p in parts) if (Has(chain, p)) return true;
            return false;
        }

        // reachuse2's tasks, by interaction names (class and bases, nested with their owner, between bars), from the
        // route-failure logs (docs/626).
        static readonly string[] kFoodActs = { "Fridge_", "GrabAServing", "CookOnStove", "FoodTray_Prepare", "_Prepare|", "Cuttingboard_", "FutureFoodSynthesizer+" };
        static readonly string[] kKitchenActs = { "Dishwasher", "CleanOutBadFood" };
        static readonly string[] kCarryActs = { "PutAway", "PutDownHeldObject", "PutBookDown", "Dispose", "EmptyTrash", "TakeOutTrash", "CleanUp", "Recycle", "ThrowAway" };
        // never through reachuse2: fire (its own policy, fireclip), toys and play
        static readonly string[] kNever = { "Extinguish", "|Fire|", "Toy", "Play" };
        // reachmore's rings round a Sim (docs/624): a guest's cheer for a birthday, a scare (and its static-shock subclass)
        static readonly string[] kCheerActs = { "|ParticipateInBirthdayCelebration|" };
        static readonly string[] kScareActs = { "+BaseScare|" };
        // reachprop's EA policies (docs/642): a goal limited to the target's room with no doorway fallback
        static readonly string[] kComeSeeActs = { "+ComeAndSee|" };
        // reachplay (docs/733): a carried child put in a crib; a jig's slot walked with no check that it can be reached
        // (pillow fight, catch as a social, the EP7 wand duel and two-person spell: MagicWand.SpellcastingDuel /
        // CastSpell / BeTargetOfSpell plan from where the approach ended, FindGoodLocationNearby never asks the slots)
        static readonly string[] kCribActs = { "+PutCarriedChildInCrib|" };
        static readonly string[] kMeetActs = { "|Sim+PillowFight|", "|PlayCatchSocialInteraction|", "|MagicWand+SpellcastingDuel|", "|MagicWand+CastSpell|",
            "|MagicWand+BeTargetOfSpell|" };
        // reachplay's dance rings (docs/733 §3): EA's ring round a music object, limited to its room, handed unchecked to
        // DoRoute with nothing after it (route-reach DANCERING). Matched on the interaction's own class (the first name of the
        // chain), so a subclass with its own ring never takes its base's. min / max: EA's ring.
        //   Stereo.RouteNearStereo 2-7 m (DanceSolo after RouteInFrontOfStereo's cone; TurnOnInteraction, FrugalTurnOff)
        //   Jukebox / KaraokeMachine.RouteToDance 0.5-4 m (after the 1-5 m cone; karaoke's watch too)
        //   WallMountedSpeaker.RouteNearSpeaker 0.5-4 m (after RouteInFrontOfSpeaker's cone)
        //   DJTurntable.RouteNearTable 2-4 m (DanceSolo, RequestMusic after RouteInFrontOfTable's cone); WatchDJForTips 2-7 m
        static readonly string[] kDanceRingActs = { "|Stereo+DanceSolo|", "|Stereo+TurnOnInteraction|", "|Stereo+FrugalTurnOff|", "|Jukebox+Dance|",
            "|KaraokeMachine+DanceKaraokeMachine|", "|KaraokeMachine+WatchKaraokeMachine|", "|WallMountedSpeaker+Dance|", "|DJTurntable+DanceSolo|",
            "|DJTurntable+RequestMusic|", "|DJTurntable+WatchDJForTips|" };
        static readonly float[] kDanceRingMin = { 2f, 2f, 2f, 0.5f, 0.5f, 0.5f, 0.5f, 2f, 2f, 2f };
        static readonly float[] kDanceRingMax = { 7f, 7f, 7f, 4f, 4f, 4f, 4f, 4f, 4f, 7f };

        // The dance ring of an interaction (its own class), -1: none. The one lookup for the task and the policy's ring.
        public static int DanceRing(string ia)
        {
            if (ia == null) return -1;
            for (int i = 0; i < kDanceRingActs.Length; i++) if (ia.StartsWith(kDanceRingActs[i], StringComparison.Ordinal)) return i;
            return -1;
        }

        // Policy(task) with the interaction's own ring (a dance ring's MinDist / Reach); other tasks: Policy(task).
        public static ReachPolicy Policy(int task, string ia)
        {
            ReachPolicy p = Policy(task);
            int ring = task == kTaskDance ? DanceRing(ia) : -1;
            if (ring >= 0) { p.MinDist = kDanceRingMin[ring]; p.Reach = kDanceRingMax[ring]; }
            return p;
        }

        // reachuse2's task of a running interaction whose route failed. carrying: the Sim holds something; reachKind:
        // reachuse's kind (ReachUseCore.Kind); atTarget: the route goes to the interaction's own target (spot or own slots).
        public static int Task(string ia, string target, bool targetIsSim, bool carrying, int reachKind, bool atTarget)
        {
            if (ia == null || ia.Length == 0) return kTaskOther;
            if (targetIsSim && !carrying)
            {
                if (HasAny(ia, kCheerActs)) return kTaskCheer;
                if (HasAny(ia, kScareActs)) return kTaskScare;
                if (!atTarget && HasAny(ia, kMeetActs)) return kTaskMeet;  // the jig's slot, never the partner itself
            }
            if (targetIsSim) return kTaskOther;
            if (HasAny(ia, kCribActs)) return atTarget ? kTaskCrib : kTaskOther;  // the crib's own slot only
            if (!carrying && HasAny(ia, kComeSeeActs)) return kTaskComeSee;
            if (!carrying && DanceRing(ia) >= 0) return kTaskDance;
            if (HasAny(ia, kNever) || HasAny(target, kNever)) return kTaskOther;
            if (reachKind != ReachUseCore.kNoKind && atTarget) return kTaskOther;  // reachuse's own case
            if (HasAny(ia, kFoodActs)) return kTaskFood;
            if (HasAny(ia, kKitchenActs)) return kTaskKitchen;
            if (carrying && (reachKind != ReachUseCore.kNoKind || HasAny(ia, kCarryActs))) return kTaskCarry;
            return kTaskOther;
        }

        // Detect: a failed plan of this kind: no destination, no path, obstructed slots or points; not by a Sim. "Portal
        // locked", an aborted plan and a missing object keep the game's behaviour. Numbers = RoutePlanResultType.
        public static bool PlanKind(int resultType, bool blockerIsSim)
        {
            if (blockerIsSim) return false;
            return resultType == 10 || resultType == 14 || resultType == 15 || resultType == 16;
        }

        // The step, in the order above. repairOk / clipOk: that plan succeeded; nearOk: a near plan passed the stand test.
        public static int Step(ReachPolicy p, bool graceOk, bool repairOk, bool clipOk, float clipLen, bool simAtClipEnd, bool nearOk, bool snapOk)
        {
            if (graceOk) return kGrace;
            if (repairOk) return kRepair;
            if (p.ClipWalk && clipOk && clipLen <= kClipMax && !simAtClipEnd) return kClip;
            if (nearOk && p.Reach > 0f) return kNear;
            return snapOk && SnapLimit(p.SnapMax) > 0f ? kSnap : kKeep;
        }

        // The near spot round the goal (step 4, every policy), when the planner's one nearest place fails the stand test (it
        // is often behind the goal room's own wall): places on rings MinDist..Reach round the goal, kNearAngles each, nearest
        // to the Sim first, at most kNearTries plans. A place counts when it is within reach on the goal's level, no wall
        // stands between (a door portal is no wall: the doorway and the tile outside it count) and, in another room than the
        // goal's, that room is not locked against the Sim (a player's lock stays a wall).
        public const int kNearAngles = 12, kNearTries = 8;
        public const float kNearStep = 0.5f;

        public static bool NearPlaceOk(float flat, float dy, float min, float max, bool wallBetween, bool otherRoom, bool goalRoomLocked)
        {
            float h = dy < 0f ? -dy : dy;
            return flat >= min - 0.01f && flat <= max + 0.01f && h <= kMaxDy && !wallBetween && !(otherRoom && goalRoomLocked);
        }

        // Places at a door of the goal's room: the opening centre (on the wall line) and points just outside it, metres along
        // the door's normal away from the goal; only those MinDist..Reach from the goal are tried.
        public static readonly float[] kDoorSteps = { 0f, 0.5f, 1f };

        // The door's outward normal (x, z), away from the goal: the door's forward or its perpendicular, whichever lines up
        // better with goal -> door (s2414: a door's forward may run along its wall, so places slid along the wall, not out
        // through the doorway). Null when the door has no facing.
        public static float[] DoorOut(float fx, float fz, float toDoorX, float toDoorZ)
        {
            float l = (float)Math.Sqrt(fx * fx + fz * fz);
            if (l < 0.001f) return null;
            fx /= l; fz /= l;
            float px = -fz, pz = fx;
            float df = fx * toDoorX + fz * toDoorZ, dp = px * toDoorX + pz * toDoorZ;
            float[] n = Math.Abs(df) >= Math.Abs(dp) ? new float[] { fx, fz } : new float[] { px, pz };
            if (n[0] * toDoorX + n[1] * toDoorZ < 0f) { n[0] = -n[0]; n[1] = -n[1]; }
            return n;
        }

        // A place out through a door of the goal's room, without a ray across the door (s2416: the wall test counts the
        // door itself, so every leg touching the door line was "a wall"). The door is its opening: centre (cx, cz) on the
        // wall line, normal (nx, nz) away from the goal, half width `half`. DoorCross: kDoorSide when the goal is not on
        // the inner side or the place not on the outer side (on the line counts as outer), kDoorMiss when the straight
        // line goal -> place crosses the wall line outside the opening; else kDoorOk and legs = the two legs that stop
        // kDoorGap short of the wall line, {goal x, z, goal leg end x, z, place x, z, place leg end x, z} (a point
        // within kDoorGap of the line: its leg is empty, end = start).
        public const float kDoorGap = 0.3f, kDoorOnLine = 0.05f, kDoorHalf = 0.5f;
        public const int kDoorOk = 0, kDoorNear = 1, kDoorFar = 2, kDoorWall = 3, kDoorLevel = 4, kDoorSide = 5, kDoorMiss = 6, kDoorRoom = 7, kDoorLocked = 8;
        public static int DoorCross(float gx, float gz, float vx, float vz, float cx, float cz, float nx, float nz, float half, float[] legs)
        {
            float sg = (gx - cx) * nx + (gz - cz) * nz, sv = (vx - cx) * nx + (vz - cz) * nz;
            if (sg > kDoorOnLine || sv < -kDoorOnLine) return kDoorSide;
            float span = sv - sg;
            float s = span < 0.001f ? 0f : -sg / span;
            float xx = gx + s * (vx - gx), xz = gz + s * (vz - gz);
            float lat = (xx - cx) * -nz + (xz - cz) * nx;
            if ((lat < 0f ? -lat : lat) > half + 0.01f) return kDoorMiss;
            float s1 = sg < -kDoorGap && span >= 0.001f ? (-kDoorGap - sg) / span : 0f;
            float s2 = sv > kDoorGap && span >= 0.001f ? (kDoorGap - sg) / span : 1f;
            if (legs != null && legs.Length >= 8)
            {
                legs[0] = gx; legs[1] = gz; legs[2] = gx + s1 * (vx - gx); legs[3] = gz + s1 * (vz - gz);
                legs[4] = vx; legs[5] = vz; legs[6] = s2 < 1f ? gx + s2 * (vx - gx) : vx; legs[7] = s2 < 1f ? gz + s2 * (vz - gz) : vz;
            }
            return kDoorOk;
        }

        // Why a door place is refused (kDoorOk = taken), in this order: distance from the goal, level, the DoorCross
        // geometry, the place in neither of the door's rooms (roomOk false; on the wall line it is not asked), the door
        // locked against the Sim (the player's lock stays a wall), a wall on either short leg.
        public static int DoorPlace(float flat, float dy, float min, float max, int cross, bool roomOk, bool doorLocked, bool legWall)
        {
            if (flat < min - 0.01f) return kDoorNear;
            if (flat > max + 0.01f) return kDoorFar;
            if ((dy < 0f ? -dy : dy) > kMaxDy) return kDoorLevel;
            if (cross != kDoorOk) return cross;
            if (!roomOk) return kDoorRoom;
            if (doorLocked) return kDoorLocked;
            return legWall ? kDoorWall : kDoorOk;
        }

        public static string DoorWhy(int why)
        {
            switch (why)
            {
                case kDoorOk: return "ok";
                case kDoorNear: return "near";
                case kDoorFar: return "far";
                case kDoorLevel: return "level";
                case kDoorSide: return "side";
                case kDoorMiss: return "past the opening";
                case kDoorRoom: return "room";
                case kDoorLocked: return "locked";
                default: return "wall";
            }
        }

        // A wall test of the older reach fixes (reachuse, viewlenient, socialreach, fireclip's place test) that may count a
        // door of the goal's room as a wall (docs/642, reachdoor). wall: the game's straight-line wall test; door: the
        // line passes through the opening of a door of the goal's room not locked against the Sim, legs clear
        // (DoorCross); scope: ReachAssistCore.Scope of reachdoor / reachdoorhh. kSightOpen = no wall (the door is an
        // opening); kSightWould = the same, switch off (counted, still a wall).
        public const int kSightClear = 0, kSightWall = 1, kSightOpen = 2, kSightWould = 3;
        public static int Sight(bool wall, bool door, int scope)
        {
            if (!wall) return kSightClear;
            if (!door) return kSightWall;
            return scope == HhSharedCore.kGo ? kSightOpen : scope == HhSharedCore.kWould ? kSightWould : kSightWall;
        }
        public static bool SightWall(int sight) { return sight == kSightWall || sight == kSightWould; }

        // The ring radii: MinDist, then every kNearStep out to Reach (Reach itself last). MinDist 0 starts at kNearStep.
        public static float[] NearRadii(float min, float max)
        {
            System.Collections.Generic.List<float> r = new System.Collections.Generic.List<float>();
            float a = min > 0f ? min : kNearStep;
            for (int i = 0; i < 16 && a < max - 0.01f; i++, a += kNearStep) r.Add(a);
            if (max > 0f) r.Add(max);
            return r.ToArray();
        }

        // Slot-only policies (a slot the Sim must stand on): never through DoRoute's point steps.
        public static bool SlotOnly(int task) { return task == kTaskCrib || task == kTaskMeet; }

        // PlayCatch: the jig stays where EA put it when both players plan to their slots; otherwise another random place,
        // at most kMeetTries; none found: EA's jig (the game's answer).
        public static bool MeetMove(bool aPlans, bool bPlans, int scope) { return (!aPlans || !bPlans) && scope == HhSharedCore.kGo; }

        // PlayTag: the hunter's failed walk to the prey's spot gets a near place kTagMin..kTagNear from it, on its level, with
        // no wall between (the hunter then tags within EA's 3 m).
        public static bool TagPlaceOk(float flat, float dy, bool wallBetween) { return NearPlaceOk(flat, dy, 0f, kTagNear, wallBetween, false, false); }

        // A carried child's put-down facing: the place in front of the parent (the jig's child slot) is free when the floor
        // between parent and place is clear, on the parent's level and lot. The first free facing (least turn) wins; none: kept.
        public static int ChildFacing(bool[] free)
        {
            if (free == null) return -1;
            for (int i = 0; i < free.Length; i++) if (free[i]) return i;
            return -1;
        }

        // The near spot is a redirect: fine for a Sim's own pick, never for a player's order to food, a kitchen task or a carry
        // (the order gets the grace, the repair, the clip walk and the short snap, which all end at the goal). For the other
        // tasks (fire, cheer, come and see, dance) a place near the goal is what the order asks for: it stays their fallback.
        public static bool NearOk(bool playerOrder, int task, float reach)
        {
            return reach > 0f && !(playerOrder && (task == kTaskFood || task == kTaskKitchen || task == kTaskCarry));
        }

        // No walk of ours may end on a Sim. The repaired goal is refused at plan time when a Sim stands on it; a repair,
        // clip or near walk that ends on a Sim (one that came during the walk) is not an arrival.
        public static bool RepairOk(bool planOk, bool simAtEnd) { return planOk && !simAtEnd; }

        public static bool EndOnSim(int step, bool simAtEnd) { return simAtEnd && (step == kRepair || step == kClip || step == kNear); }

        // The faded snap: same lot and level, within the snap limit (flat), no wall between, not into a locked room, no Sim there.
        public static bool SnapOk(bool sameLot, float flat, float dy, float snapMax, bool wallBetween, bool endRefused, bool simThere)
        {
            float h = dy < 0f ? -dy : dy;
            return sameLot && h <= kMaxDy && flat <= SnapLimit(snapMax) && !wallBetween && !endRefused && !simThere;
        }

        // A plan the game answers before DoRoute (Fridge.RouteToOpen) goes to DoRoute when the Sim is in scope (kGo).
        public static bool HandOver(bool planFailed, int scope) { return planFailed && scope == HhSharedCore.kGo; }

        // After DoRoute answered false for such a plan and the steps kept it: the game's early answer comes back (no
        // RouteFailed exit reason the Sim did not have before).
        public static bool DropExitReason(bool walked, bool planStillFailed, bool hadBefore) { return !walked && planStillFailed && !hadBefore; }

        // Scope, once for every task: the household switch acts only with the base switch on.
        // The snap runs only after EA's own plan failed, and only in scope (kGo: household, selected and unknown-scope Sims
        // need the twin switch; Rodney 2026-12-19: short jumps that fix a route failure are fine, docs/1024).
        public static bool SnapRun(bool eaRouteFailed, int scope) { return eaRouteFailed && scope == HhSharedCore.kGo; }

        public static int Scope(bool human, bool player, bool on, bool hhOn) { return HhSharedCore.Scope(true, human, player, on, on && hhOn); }
    }
}
// mutant: ["clip walk onto a Sim","clipLen <= kClipMax && !simAtClipEnd) return kClip;","clipLen <= kClipMax) return kClip;"]
// mutant: ["clip walk without a bound","clipOk && clipLen <= kClipMax && !simAtClipEnd","clipOk && !simAtClipEnd"]
// mutant: ["snap into a locked room","&& !wallBetween && !lockedRoom && !simThere;","&& !wallBetween && !simThere;"]
// mutant: ["snap past the cap","policyMax > kSnapCap ? kSnapCap : policyMax;","policyMax;"]
// mutant: ["player lock opened at a door","if (doorLocked) return kDoorLocked;",""]
// mutant: ["place in a room locked for the Sim","&& !wallBetween && !(otherRoom && goalRoomLocked);","&& !wallBetween;"]
// mutant: ["hh switch alone acts","HhSharedCore.Scope(true, human, player, on, on && hhOn);","HhSharedCore.Scope(true, human, player, on, hhOn);"]
// mutant: ["Sim in the way counts as blocked","if (blockerIsSim) return false;",""]
// mutant: ["snap without a failed EA route","return eaRouteFailed && scope == HhSharedCore.kGo; }","return scope == HhSharedCore.kGo; }"]
// mutant: ["snap out of scope","return eaRouteFailed && scope == HhSharedCore.kGo; }","return eaRouteFailed; }"]
