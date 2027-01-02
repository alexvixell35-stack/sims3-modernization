using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // docs/12778: Sims and animals who stand at a place that is no place (a position that is no number, infinite, or far outside the world). All switches on by default.
    // catjumpsafe [verified, decompiled]: PetSurfaceComponent.PlayJumpAnimation works out the speed of a cat's jump with the square root of a ratio of two heights. When the
    //   landing is not lower (down) or not higher (up) than the start, the ratio is negative or zero and the speed is no number; the engine does the same sum again. In the
    //   game (multi-29b) the jump then never ended: the cat hung in the air by the seat with the order still there. She did not land at no place. PetSurfaceData.StartPosition, the landing of a jump down, is infinite until a pose sets it and after every jump off.
    //   Now: such a jump is played without the worked-out part and the cat is set on the seat or on a good spot of the floor. An infinite landing is replaced before the jump off.
    // lostrescue: nobody fetches a Sim at such a place. LotManager's stuck check compares her place with the one before, and "no number" is never equal to itself, so she counts
    //   as having moved. Now a few Sims are looked at each sim-minute, all of them once after a load; who is lost in two looks is set on a real point of the home lot (or of the
    //   played lot), reset by the game's own way, and set on a safe spot there when the reset found none. Whatever brought her there is NOT known (the engine refuses such a place in SetPosition, but not when an animation moves her), so one log line names the last good
    //   place and the order she had there.
    // liftlanding [verified, decompiled]: ElevatorPortalComponent.TeleportIfNecessary does not look whether its search for a free spot on the landing found one; without one the Sim
    //   is set to infinity, which the engine refuses [verified, asm 0x959900]: she stays standing in the car and is no longer counted as a rider. Now she stands at the slot of the door that was handed in.
    // Counters: [125660] bad jumps (off), [125661] played the plain way, [125662] errors, [125663] landings put right before the jump off.
    //   [125670] lost (off), [125671] back at a real place, [125672] errors, [125673] still lost after a try. [125680] full landings (off), [125681] set at the door, [125682] errors.
    public static partial class Fixes
    {
        const int kNwrJump = 125660, kNwrLost = 125670, kNwrLift = 125680;
        const float kNwrWorld = 10000f;     // no town reaches so far; the game's own "out of world" is -20000 and left alone
        const int kNwrPerStep = 20;

        static int sNwrLines;

        static void ApplyNowhere()
        {
            Patch(typeof(PetSurfaceComponent), "PlayJumpAnimation", typeof(NwrJumpHook), "RunHook", "RunOrig");
            Patch(typeof(PetSurfaceComponent), "StateMachineJumpOffAndExit", typeof(NwrJumpOffHook), "RunHook", "RunOrig");
            Patch(typeof(ElevatorInterior.ElevatorPortalComponent), "TeleportIfNecessary", new Type[] { typeof(Sim), typeof(bool), typeof(Vector3) }, typeof(NwrLiftHook), "RunHook", "RunOrig");
        }

        static void NwrError(int slot, Exception e)
        {
            if (PatchCounters()[slot]++ < 5) DiagLine("nowhere: error " + slot + " " + e.GetType().Name + " " + e.Message);
        }

        static void NwrLog(string s) { if (sNwrLines < 60) { sNwrLines++; DiagLine(s); } }

        static bool NwrNumber(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
        static bool NwrFinite(Vector3 v) { return NwrNumber(v.x) && NwrNumber(v.y) && NwrNumber(v.z); }

        // No place at all: no number, infinite, or far outside every town. The game's own parking place for things that are out of the world is left alone.
        internal static bool NwrLost(Vector3 v)
        {
            if (!NwrFinite(v)) return true;
            if (v.x == Vector3.OutOfWorld.x && v.z == Vector3.OutOfWorld.z) return false;
            return Math.Abs(v.x) > kNwrWorld || Math.Abs(v.y) > kNwrWorld || Math.Abs(v.z) > kNwrWorld;
        }

        static string NwrAt(Vector3 v) { return v.x.ToString("0.0") + "," + v.y.ToString("0.0") + "," + v.z.ToString("0.0"); }

        // ---- catjumpsafe ----

        // part 1 to 3 of EA's jump
        static ResourceKey NwrClip(int part, bool up, bool funnyFail, bool soft)
        {
            string name = !up && funnyFail && part == 3 ? "ac2o_catSurface_jumpDown_jumpPt3_funnyFail_x"
                : "ac2o_catSurface_jump" + (up ? "Up" : "Down") + (soft ? "_bed" : "") + "_jumpPt" + part + "_x";
            ResourceKey k = new ResourceKey(0uL, 0x6B20C4F3u, ResourceUtils.ProductVersionToGroupId(ProductVersion.EP5));
            k.InstanceId = Animation.GetClipInstanceIdForAges(name, 605084422u, 0u);
            return k;
        }

        // EA's sum for the speed, asked beforehand. "" when it comes out right.
        static string NwrJumpFault(Vector3 start, Vector3 end, Vector3 clip)
        {
            if (!NwrFinite(start)) return "the start is no place";
            if (!NwrFinite(end)) return "the end is no place";
            Vector3 way = end - start;
            float size = clip.Length(), ratio = way.y / clip.y, speed = way.Length() / size * (1f / (float)Math.Sqrt(ratio));
            if (!NwrNumber(size) || size <= 0f) return "the animation has no length";
            if (!NwrNumber(ratio) || ratio <= 0f) return "the end is not " + (clip.y > 0f ? "higher" : "lower") + " than the start";
            return NwrNumber(speed) && speed > 0f ? "" : "the speed cannot be worked out";
        }

        // True when the jump is to be played the plain way.
        static bool NwrJumpBad(Sim sim, PetSurfaceData part, Vector3 start, Vector3 end, bool up, bool soft)
        {
            try
            {
                if (sim == null || !sim.IsCat) return false;
                string fault = NwrJumpFault(start, end, Animation.MeasureControllerDistanceTravelled(sim.ObjectId, NwrClip(2, up, false, soft)));
                if (fault == "") return false;
                bool on = ShortcutOn("catjumpsafe");
                PatchCounters()[kNwrJump + (on ? 1 : 0)]++;
                NwrLog("catjumpsafe: " + sim.FullName + " jumps " + (up ? "onto " : "off ") + (part == null || part.Container == null ? "?" : part.Container.GetType().Name) + " from " + NwrAt(start) + " to " + NwrAt(end)
                    + ": " + fault + (on ? ", played the plain way" : ", switch off"));
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwrError(kNwrJump + 2, e); return false; }
        }

        // The jump without the worked-out middle part: take-off, then the cat is at the end, then the landing.
        static void NwrPlainJump(Sim sim, StateMachineClient smc, PetSurfaceData part, string state, Vector3 end, bool up, bool funnyFail, bool soft)
        {
            smc.RequestState(true, "x", state);
            Animation.PlayAnimation(sim.ObjectId, 10000u, NwrClip(1, up, funnyFail, soft), 1f, true);
            NwrSetEnd(sim, part, end, up);
            Animation.PlayAnimation(sim.ObjectId, 10000u, NwrClip(3, up, funnyFail, soft), 1f, true);
            // the clip may have carried a cat on that was lost before the jump
            if (!NwrFinite(sim.Position)) NwrSetEnd(sim, part, end, up);
        }

        static void NwrSetEnd(Sim sim, PetSurfaceData part, Vector3 end, bool up)
        {
            if (!up) end = NwrFloor(sim, part, end);
            else if (!NwrFinite(end)) end = Slots.GetPositionOfSlot(part.Container.ObjectId, (uint)part.GetContainmentSlot());
            if (NwrFinite(end)) sim.SetPosition(end);
        }

        // A good spot on the floor by `near`, else by the seat; no search found one = that point itself, on the floor.
        static Vector3 NwrFloor(Sim sim, PetSurfaceData part, Vector3 near)
        {
            if (!NwrFinite(near)) near = part.Container.Position;
            Vector3 at, facing;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(near);
            p.BooleanConstraints |= FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.StayInRoom;
            if (GlobalFunctions.FindGoodLocation(sim, p, out at, out facing) && NwrFinite(at)) return at;
            p = new World.FindGoodLocationParams(near);
            p.BooleanConstraints |= FindGoodLocationBooleans.Routable;
            if (GlobalFunctions.FindGoodLocation(sim, p, out at, out facing) && NwrFinite(at)) return at;
            at = World.SnapToFloor(near);
            return NwrFinite(at) ? at : near;
        }

        // Before the jump off: a landing that is no place (for cats and dogs; the landing jig, the last step and the small dog's own move use it too).
        static void NwrFixLanding(PetSurfaceComponent surface, Sim sim)
        {
            try
            {
                if (surface == null || sim == null) return;
                PetSurfaceData part = surface.GetPartSimIsIn(sim);
                if (part == null || part.Container == null || NwrFinite(part.StartPosition) || !ShortcutOn("catjumpsafe")) return;
                string was = NwrAt(part.StartPosition);
                part.StartPosition = NwrFloor(sim, part, part.StartPosition);
                PatchCounters()[kNwrJump + 3]++;
                NwrLog("catjumpsafe: " + sim.FullName + " on " + part.Container.GetType().Name + ": the landing was " + was + ", now " + NwrAt(part.StartPosition));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwrError(kNwrJump + 2, e); }
        }

        public class NwrJumpHook
        {
            public void RunHook(Sim sim, StateMachineClient smc, PetSurfaceData part, Vector3 startPos, Vector3 endPos, bool jumpingUp, bool mirrored, bool funnyFail, bool useSoftAudio)
            {
                if (NwrJumpBad(sim, part, startPos, endPos, jumpingUp, useSoftAudio))
                {
                    PetSurfaceComponent c = (PetSurfaceComponent)(object)this;
                    NwrPlainJump(sim, smc, part, jumpingUp ? c.GetJumpUpStartStateName() : c.GetJumpDownStartStateName(), endPos, jumpingUp, funnyFail, useSoftAudio);
                    return;
                }
                RunOrig(sim, smc, part, startPos, endPos, jumpingUp, mirrored, funnyFail, useSoftAudio);
            }
            public void RunOrig(Sim sim, StateMachineClient smc, PetSurfaceData part, Vector3 startPos, Vector3 endPos, bool jumpingUp, bool mirrored, bool funnyFail, bool useSoftAudio) { }  // receives PlayJumpAnimation's body
        }

        public class NwrJumpOffHook
        {
            public bool RunHook(Sim sim, StateMachineClient smc)
            {
                NwrFixLanding((PetSurfaceComponent)(object)this, sim);
                return RunOrig(sim, smc);
            }
            public bool RunOrig(Sim sim, StateMachineClient smc) { return false; }  // receives StateMachineJumpOffAndExit's body
        }

        // ---- liftlanding ----

        // EA's own question for the landing. False: no free spot in that room.
        static bool NwrLandingFree(Sim s, Vector3 door, out Vector3 at)
        {
            Vector3 facing;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(door);
            p.BooleanConstraints |= FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.StayInRoom;
            return GlobalFunctions.FindGoodLocation(s, p, out at, out facing) && NwrFinite(at);
        }

        static bool NwrLandingFull(Sim s, Vector3 door)
        {
            try
            {
                Vector3 at;
                if (!NwrFinite(door) || NwrLandingFree(s, door, out at)) return false;
                bool on = ShortcutOn("liftlanding");
                PatchCounters()[kNwrLift + (on ? 1 : 0)]++;
                NwrLog("liftlanding: " + s.FullName + " finds no free spot on the landing at " + NwrAt(door) + (on ? ", set at the door" : ", switch off"));
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwrError(kNwrLift + 2, e); return false; }
        }

        static readonly FieldInfo sNwrRiders = typeof(ElevatorInterior.ElevatorPortalComponent).GetField("mAssignedSims", kInstAll);

        // The place in the car of a Sim EA's method would move: in the car itself, in the hidden extra place, or anywhere when it is always to be done. Slot.None: it does nothing.
        static Slot NwrRides(ElevatorInterior.ElevatorPortalComponent c, Sim s, bool always)
        {
            try
            {
                System.Collections.IDictionary d = sNwrRiders == null || s == null || s.SimDescription == null ? null : sNwrRiders.GetValue(c) as System.Collections.IDictionary;
                if (d == null || !d.Contains(s.SimDescription)) return Slot.None;
                object e = d[s.SimDescription];
                Slot slot = (Slot)e.GetType().GetField("mSlotAssignment", kInstAll).GetValue(e);
                return always || slot != Slot.RoutingSlot_0 && slot != Slot.RoutingSlot_1 ? slot : Slot.None;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwrError(kNwrLift + 2, e); return Slot.None; }
        }

        public class NwrLiftHook
        {
            public bool RunHook(Sim s, bool bAlwaysTeleport, Vector3 position)
            {
                ElevatorInterior.ElevatorPortalComponent c = (ElevatorInterior.ElevatorPortalComponent)(object)this;
                Slot slot = NwrRides(c, s, bAlwaysTeleport);
                if (slot == Slot.None || !NwrLandingFull(s, position)) return RunOrig(s, bAlwaysTeleport, position);
                // EA's own steps, with the slot of the door in place of the search's empty answer
                bool hidden = slot == Slot.ContainmentSlot_15;
                if (!hidden) s.FadeOut(true, false, 0f);
                if (!hidden) s.SetForward(c.Owner.GetForwardOfSlot(slot));
                s.SetPosition(position);
                s.FadeIn();
                return true;
            }
            public bool RunOrig(Sim s, bool bAlwaysTeleport, Vector3 position) { return false; }  // receives TeleportIfNecessary's body
        }

        // ---- lostrescue ----

        // By SimDescription id. Holds no Sim, so nothing of an old town is kept.
        internal sealed class NwrSeen
        {
            public Vector3 Pos = Vector3.Invalid;   // the last good place, when, in which order and pose
            public float At = -1f, LostAt = -1f, NextTry;
            public Type Order, Pose;
            public int Tries;
            public bool Told;
        }

        static readonly Dictionary<ulong, NwrSeen> sNwrSeen = new Dictionary<ulong, NwrSeen>();
        static readonly List<ulong> sNwrTodo = new List<ulong>();
        static int sNwrTown, sNwrIndex;
        static bool sNwrAll;
        static ObjectGuid sNwrTask = ObjectGuid.InvalidObjectGuid;

        static void NwrWorldLoad()
        {
            sNwrSeen.Clear(); sNwrTodo.Clear();
            sNwrIndex = 0; sNwrLines = 0;
            sNwrTask = ObjectGuid.InvalidObjectGuid;
            sNwrAll = true;   // the whole town once after a load
            int town = ++sNwrTown;
            AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { if (town == sNwrTown) NwrStep(); }, 1f, TimeUnit.Minutes, "Ts3Fixes.Nowhere", AlarmType.NeverPersisted, null);
        }

        static void NwrStep()
        {
            try
            {
                IList<Sim> all = LotManager.Actors;
                int n = all.Count, todo = sNwrAll ? n : Math.Min(kNwrPerStep, n);
                sNwrAll = false;
                if (sNwrSeen.Count > 2000) sNwrSeen.Clear();
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                for (int i = 0; i < todo; i++)
                {
                    if (++sNwrIndex >= n) sNwrIndex = 0;
                    NwrLook(all[sNwrIndex], now);
                }
                if (sNwrTodo.Count > 0 && (sNwrTask == ObjectGuid.InvalidObjectGuid || Simulator.GetProxy(sNwrTask) == null)) sNwrTask = Simulator.AddObject(new LoopTask(NwrFetchAll));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwrError(kNwrLost + 2, e); }
        }

        static void NwrLook(Sim s, float now)
        {
            if (s == null || s.HasBeenDestroyed || s.SimDescription == null) return;
            ulong id = s.SimDescription.SimDescriptionId;
            Vector3 at = s.Position;
            InteractionInstance cur = s.CurrentInteraction;
            NwrSeen n;
            if (!sNwrSeen.TryGetValue(id, out n)) sNwrSeen[id] = n = new NwrSeen();
            if (!NwrLost(at))
            {
                n.Pos = at; n.At = now; n.LostAt = -1f; n.Told = false; n.Tries = 0;
                n.Order = cur == null ? null : cur.GetType();
                n.Pose = s.Posture == null ? null : s.Posture.GetType();
                return;
            }
            // her place is another one's: in a car, in someone's arms, on a horse, inside a building
            if (s.SimInRabbitHolePosture || s.IsInRidingPosture || s.Parent is Sim || s.Parent is Vehicle) return;
            if (n.LostAt < 0f || n.LostAt > now) { n.LostAt = now; n.NextTry = now + 0.5f; sNwrAll = true; return; }   // a second look at the next step
            if (now < n.NextTry) return;
            bool on = ShortcutOn("lostrescue");
            if (!n.Told)
            {
                n.Told = true;
                if (!on) PatchCounters()[kNwrLost]++;
                NwrTell(s, n, at, cur, now, on);
            }
            if (!on) return;
            if (n.Tries > 0) PatchCounters()[kNwrLost + 3]++;
            n.Tries++;
            n.NextTry = now + (n.Tries < 4 ? 5f : 60f);
            if (!sNwrTodo.Contains(id)) sNwrTodo.Add(id);
        }

        static void NwrTell(Sim s, NwrSeen n, Vector3 at, InteractionInstance cur, float now, bool on)
        {
            Lot lot = n.At < 0f ? null : LotManager.GetLotAtPoint(n.Pos);
            NwrLog("lostrescue: " + s.FullName + " (" + s.SimDescription.Species + (IsPlayerSim(s) ? ", played family" : "") + ") stands at " + NwrAt(at) + (on ? ", fetched" : ", switch off")
                + "; now in " + (cur == null ? "no order" : cur.GetType().FullName) + ", pose " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + ", walking " + s.IsRouting);
            NwrLog("lostrescue: last seen " + (n.At < 0f ? "never at a real place since the load" : (now - n.At).ToString("0") + " min ago at " + NwrAt(n.Pos) + " on " + (lot == null ? "?" : lot.IsWorldLot ? "the street" : lot.Name)
                + ", in " + (n.Order == null ? "no order" : n.Order.FullName) + ", pose " + (n.Pose == null ? "none" : n.Pose.Name)));
        }

        // In a task of its own: EA's reset takes a moment, and the search for a safe spot may wait.
        static void NwrFetchAll()
        {
            while (sNwrTodo.Count > 0)
            {
                ulong id = sNwrTodo[0];
                sNwrTodo.RemoveAt(0);
                try { NwrFetch(id); }
                catch (ResetException) { throw; }
                catch (Exception e) { NwrError(kNwrLost + 2, e); }
            }
        }

        static Sim NwrSimOf(ulong id) { SimDescription d = SimDescription.Find(id); Sim s = d == null ? null : d.CreatedSim; return s == null || s.HasBeenDestroyed ? null : s; }

        static bool NwrRealLot(Lot l) { return l != null && !l.IsWorldLot; }

        // Her home, else the place of a tenant, else the lot of the played family.
        static Lot NwrHome(Sim s)
        {
            Lot l = s.LotHome;
            if (!NwrRealLot(l)) l = s.SimDescription.VirtualLotHome;
            if (!NwrRealLot(l)) l = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (!NwrRealLot(l)) l = Household.ActiveHouseholdLot;
            return NwrRealLot(l) ? l : null;
        }

        static Vector3 NwrEntry(Lot lot)
        {
            Vector3 v = lot.EntryPoint();
            if (NwrLost(v)) { v = lot.Position; v.y = World.GetTerrainHeight(v.x, v.z); }
            return v;
        }

        static void NwrFetch(ulong id)
        {
            Sim s = NwrSimOf(id);
            if (s == null || !NwrLost(s.Position)) return;
            Lot lot = NwrHome(s);
            if (lot == null) return;
            // a real place first: the reset looks for a spot from where she stands
            s.SetPosition(NwrEntry(lot));
            s.SetObjectToReset();   // ends the walk, the order and the pose
            for (int i = 0; i < 10; i++) Simulator.Sleep(3u);
            s = NwrSimOf(id);
            if (s == null) return;
            // what still ran until the reset can have carried her off again, and the reset itself may have found no spot on the lot
            if (NwrLost(s.Position)) s.SetPosition(NwrEntry(lot));
            if (s.LotCurrent != lot || !s.IsPointInLotSafelyRoutable(lot, s.Position)) NwrPlace(s, lot);
            s = NwrSimOf(id);
            if (s == null || NwrLost(s.Position)) return;   // the next step sees her again
            PatchCounters()[kNwrLost + 1]++;
            NwrLog("lostrescue: " + s.FullName + " is back, at " + NwrAt(s.Position) + " on " + (s.LotCurrent == null ? "?" : s.LotCurrent.Name));
        }

        static void NwrPlace(Sim s, Lot lot)
        {
            Vector3 at, facing;
            if (!SafeSpot(s, lot, NwrEntry(lot), out at, out facing, "lostrescue", false) || NwrLost(at) || s.HasBeenDestroyed) return;
            PlaceSim(s, at, facing, "lostrescue " + lot.Name);
            // PlaceSim turns her footprint off for a walk that follows; here she stays standing, so on again as at the end of EA's reset
            s.SimRoutingComponent.EnableDynamicFootprint();
            s.SimRoutingComponent.ForceUpdateDynamicFootprint();
        }
    }
}
