using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // blockeduse / blockedusehh (docs/686 §10, default off). A player's wish: a Sim that cannot reach a tub, a bed side, a
    // toilet or a chair because furniture or a wall is in the way should use it anyway; clipping on the last stretch and
    // a short jump onto the slot and back are fine, ordinary walking stays real. Rules in BlockedUseCore.cs.
    //
    // [verified, decompiled] Object use walks to a routing slot: RoutingComponent.RouteToSlot (one slot or a list) and
    // SimRoutingComponent.RouteToUnusedPart (beds, seats: one slot destination per free part) build a route with slot
    // destinations, plan it and hand it to SimRoutingComponent.DoRoute. DoRoute's first test is the plan result: a
    // failed plan runs the route-fail behaviour (a walk to 1-3 m from the blocker, the balloon), adds the exit reason
    // RouteFailed and returns false, and the interaction ends. The callers read only the route's plan result afterwards
    // (the slot's name hash; RouteToUnusedPart also the end point, which it compares with the slot's place).
    // [verified, storm logs] Of 6,622 failed plans of object-use interactions 403 name a piece of furniture as blocker,
    // 16 a wall; 1,719 answer "no destination" (every wanted slot refused before the search) [what refused them: not logged].
    //
    // Fix, in DoRoute, for a failed plan to an object's slots that no Sim blocks:
    //   1. Walk up: unless the Sim already stands in the object's room within kBuNearMax of a wanted slot, the game's own
    //      "near the object" plan (1-3 m, the object's room, the plan its route-fail behaviour makes) is walked as a
    //      normal route. No such plan = the object is out of reach: the game's behaviour stays.
    //   2. Grace, then clip: the Sim first stands the shared grace (HhGraceMs, 2-3 s; a shower is entered at once) and
    //      the route is planned again as the game planned it; a plan that now succeeds is walked. Else the route is planned again with the game's options "pass through objects" and "no slot obstruction
    //      test" (walls still count). A plan of at most kBuClipMax metres whose end no Sim stands on is walked.
    //   3. Snap: otherwise the Sim is put on the nearest wanted slot within kBuSnapMax on its level, facing as the slot
    //      does, and the route answers as arrived at that slot. Only a slot in the Sim's own room, not one behind a wall
    //      (HhSnapEnd: same room and level, no lock, no privacy situation, no Sim, no crib).
    //   4. Out: the Sim is remembered with the spot it came from. When it later plans a route from the slot, is done with
    //      the interaction, sits or lies in nothing, the plan fails and a plan to the spot it came from fails too, it is
    //      put back on that spot and the plan is made again: only from the Sim's own task, and only when the spot passes
    //      the snap's end rules (HhSnapEnd: no Sim or crib there, same room and level, no lock or privacy, 2 m at most).
    // The game's choice of slot stays whenever one of the wanted slots can be reached: the plan succeeds and none of this
    // runs (a double bed with one free side reachable). Parts in use and slots with weight 0 are never taken.
    //
    // Scope: blockeduse = Sims the player does not control, blockedusehh = household and selected Sims; each stands
    // alone. Humans only, not riding, not in a vehicle. Not for Sims, doors, stairs, rabbit holes and vehicles as the
    // object. Point routes (Go Here) have no slot destination and never come here. A case that kept the game's
    // behaviour is not tried again for kBuCooldownMinutes.
    // Off = compare mode: counted, nothing done. Counters 4414-4429. Check: BlockedUseCheck.
    // reachuse (ReachUse.cs, docs/686 §12) shares the DoRoute hook: failed plans without slot destinations go to its
    // rules, and its switches turn these rules on for chores at their target's own slots.
    // A plan that fails during the walk (a replan; the walk answers false, no exit reason on the Sim)
    // gets the same rules as a failed first plan, minus the game's route-fail behaviour, which the walk has had.
    // socialreach (SocialReach.cs, docs/686 §17) is the fourth step of the hook's chain, unstuck (Unstuck.cs, §18) the
    // last: every failed plan the steps before it leave to the game passes its count.
    public static partial class Fixes
    {
        const int kBuTries = 4414, kBuWould = 4415, kBuExempt = 4416, kBuNear = 4417, kBuClip = 4418, kBuSnapIn = 4419, kBuSnapOut = 4420,
            kBuWalkedOut = 4421, kBuNotKind = 4422, kBuUnreachable = 4423, kBuNoSlot = 4424, kBuNearStopped = 4425, kBuErrors = 4426,
            kBuClipStopped = 4427, kBuOutFound = 4428, kBuCooling = 4429;
        const float kBuNearMax = 3f;        // the game's outer radius of its "near the object" plan
        const float kBuNearMin = 1f;
        const float kBuClipMax = 6f;        // longest walk through objects, metres
        const float kBuSnapMax = HhSharedCore.kSnapCap;  // farthest slot the Sim is put on, metres (flat): the cap of every snap
        const float kBuSnapMaxDy = 1f;      // and in height
        const float kBuSimRadius = 0.5f;    // a Sim this close to a slot holds it
        const float kBuLeftDist = 0.75f;    // a remembered Sim farther than this from its slot has walked away
        const float kBuCooldownMinutes = 30f, kBuExitMaxHours = 24f;
        const int kBuMaxRecs = 256, kBuMaxExits = 64, kBuMaxCool = 256, kBuMaxDests = 8;

        // the slot destinations of a route, by the route's handle (the native list cannot be read back)
        sealed class BuRec { public int N; public SlotArrayDestination[] D = new SlotArrayDestination[kBuMaxDests]; }
        // one handled failure
        sealed class BuCase
        {
            public GameObject Obj; public BuRec Rec; public Route Near; public Vector3 Origin, Goal;
            public RoutePlanResult Saved; public bool OptObjects, OptOverride, OptChecks;
            public bool Seat;  // seatreach (DoorSeat.cs, docs/686 §39): a seat case; grace replan first, snap only with seatsnap, faded on screen
            public bool Door;  // dooradjsnap (DoorAdj.cs, docs/914): a slot by a door or arch; grace replan first, faded when seen
            public bool Cancelled;  // the Sim was cancelled or destroyed during the grace: the answer is false, nothing else runs
            public Route Walk;  // the failed route, for the end of the walk (BuEnd)
            public bool GraceWalk;  // the walk is the plan the grace found (a normal walk): the Sim is not remembered for a snap out
            public ReachPolicy Assist;  // reachuse2 (ReachAssist.cs, docs/626): a kitchen, food or carry case; the shared grace first, snap 2 m at most
            public float SnapDist, SnapLen; public bool SnapClip, SnapAtGoal;  // the picked snap, for BuSnapTail's line (the snap itself runs in a frame without this case)
        }
        // a Sim that was let onto a slot
        // Obj: the object whose slot it is (0 = none). Owner: 0 blockeduse, 1 woohoosnap, 2 pairsnap (WooHooSnap.cs)
        sealed class BuExit { public Vector3 Origin, Slot; public WeakReference Ia; public long At; public bool Snap, Up; public ulong Obj; public int Owner; }

        static readonly Dictionary<uint, BuRec> sBuRecs = new Dictionary<uint, BuRec>();
        static readonly Dictionary<ulong, BuExit> sBuExits = new Dictionary<ulong, BuExit>();  // by Sim object id
        static readonly Dictionary<ulong, long> sBuCool = new Dictionary<ulong, long>();       // Sim ^ object -> ticks of the last kept case
        static readonly LineCapCore sBuCap = new LineCapCore(20, 60000, 300);
        static readonly string[] kBuSites = { "begin", "approach", "out", "destination", "clip end" };
        static readonly int[] sBuSiteErrors = new int[5];
        static string sBuLast = "", sBuLastError = "", sBuMissing = "";
        static bool sBuBusy;

        static void ApplyBlockedUse()
        {
            sBuMissing = "";
            if (!Patch(typeof(ScriptCore.Route), "AddDestination", new Type[] { typeof(RouteDestination) }, typeof(RouteBackoffHook), "BuDestHook", "BuDestOrig")) sBuMissing += "Route.AddDestination ";
            if (!Patch(typeof(ScriptCore.Route), "ClearDestinationList", Type.EmptyTypes, typeof(RouteBackoffHook), "BuClearHook", "BuClearOrig")) sBuMissing += "Route.ClearDestinationList ";
            if (!Patch(typeof(SimRoutingComponent), "DoRoute", new Type[] { typeof(Route) }, typeof(BuRouteHook), "RouteHook", "RouteOrig")) sBuMissing += "SimRoutingComponent.DoRoute ";
            sBuMissing = sBuMissing.Trim();
            if (sBuMissing.Length > 0) AppliedLog().Add("blockeduse: not found: " + sBuMissing);
        }

        static void BuError(int site, Exception e)
        {
            PatchCounters()[kBuErrors]++;
            sBuLastError = "blockeduse: error at " + kBuSites[site] + ": " + e.GetType().Name + ": " + e.Message;
            if (sBuSiteErrors[site]++ < 3) DiagLine(sBuLastError);
        }

        static void BuLine(string text)
        {
            sBuLast = text;
            if (sBuCap.Take(System.Environment.TickCount)) DiagLine("blockeduse: " + text);
        }

        static string BuWho(Sim s) { return s == PlumbBob.SelectedActor ? "selected" : IsPlayerSim(s) ? "household" : "npc"; }

        static string BuAt(Vector3 v) { return v.x.ToString("0.0") + "," + v.y.ToString("0.0") + "," + v.z.ToString("0.0"); }

        static float BuFlat(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return (float)Math.Sqrt(dx * dx + dz * dz); }

        static bool BuValid(Vector3 v) { return v != Vector3.Invalid && v != Vector3.OutOfWorld && v != Vector3.Origin; }

        // ---- the route's slot destinations ----

        static void BuNoteDest(uint handle, RouteDestination d)
        {
            SlotArrayDestination s = d as SlotArrayDestination;
            if (s == null || handle == 0 || s.mSlotTargets == null) return;
            BuRec rec;
            if (!sBuRecs.TryGetValue(handle, out rec))
            {
                if (sBuRecs.Count >= kBuMaxRecs) sBuRecs.Clear();  // routes in flight lose their list: their failure keeps the game's behaviour
                rec = new BuRec();
                sBuRecs[handle] = rec;
            }
            if (rec.N < kBuMaxDests) rec.D[rec.N++] = s;
        }

        static void BuNoteClear(uint handle)
        {
            BuRec rec;
            if (sBuRecs.Count == 0 || !sBuRecs.TryGetValue(handle, out rec)) return;
            for (int i = 0; i < rec.N; i++) rec.D[i] = null;
            rec.N = 0;
        }

        public partial class RouteBackoffHook
        {
            public void BuDestHook(RouteDestination destination)
            {
                try { BuNoteDest(Handle, destination); RcNoteDest(Handle, destination); }  // RcNoteDest: reachcache (ReachCache.cs)
                catch (Exception e) { BuError(3, e); }
                BuDestOrig(destination);
            }

            public void BuDestOrig(RouteDestination destination) { }  // receives AddDestination's original body

            public void BuClearHook()
            {
                try { BuNoteClear(Handle); RcNoteClear(Handle); }
                catch (Exception e) { BuError(3, e); }
                BuClearOrig();
            }

            public void BuClearOrig() { }  // receives ClearDestinationList's original body
        }

        // The wanted slots of a failed route: place, facing, flat distance and height from the Sim. A slot of a
        // destination with weight 0 (a part in use), a slot with weight 0, an unknown place or a Sim on it is not usable.
        sealed class BuSlots
        {
            public int N; public Slot[] Name = new Slot[16]; public GameObject[] Obj = new GameObject[16]; public uint[] Tag = new uint[16];
            public Vector3[] Pos = new Vector3[16]; public float[] Dist = new float[16], Dy = new float[16]; public bool[] Usable = new bool[16];
        }

        static bool BuSimAt(Vector3 pos, Sim self, Lot lot) { return BuSimOn(pos, self, lot) != null; }

        // The Sim that holds a slot's place. Babies and toddlers hold none: one lies in the crib next to the crib's
        // routing slot (run all-ipbig-33701: every plan to the Collins crib was kept, "a Sim on it") or is carried by the Sim itself.
        static Sim BuSimOn(Vector3 pos, Sim self, Lot lot)
        {
            if (lot == null) return null;
            foreach (Sim o in lot.GetAllActors())
                if (o != null && o != self && !o.HasBeenDestroyed && BuFlat(o.Position, pos) < kBuSimRadius && Math.Abs(o.Position.y - pos.y) < kBuSnapMaxDy
                    && !(o.SimDescription != null && o.SimDescription.ToddlerOrBelow)) return o;
            return null;
        }

        static BuSlots BuReadSlots(Sim sim, BuRec rec, bool checkSims)
        {
            BuSlots s = new BuSlots();
            Vector3 at = sim.Position;
            for (int i = 0; i < rec.N && s.N < 16; i++)
            {
                SlotArrayDestination d = rec.D[i];
                GameObject o = d != null ? d.mTargetObject as GameObject : null;
                if (o == null || o.HasBeenDestroyed || d.mSlotTargets == null) continue;
                foreach (SlotArrayDestination.SlotTarget t in d.mSlotTargets)
                {
                    if (t == null || t.mSlot == Slot.None || s.N >= 16) continue;
                    int k = s.N++;
                    s.Name[k] = t.mSlot; s.Obj[k] = o; s.Tag[k] = d.Tag;
                    Vector3 p = o.GetPositionOfSlot(t.mSlot, sim.SimDescription.AgeGenderSpecies, false);
                    s.Pos[k] = p;
                    bool ok = d.Weight > 0f && t.mWeight > 0f && BuValid(p) && BuFlat(p, o.Position) < 12f;
                    s.Dist[k] = ok ? BuFlat(p, at) : float.MaxValue;
                    s.Dy[k] = ok ? p.y - at.y : 0f;
                    s.Usable[k] = ok && !(checkSims && BuSimAt(p, sim, o.LotCurrent));
                }
            }
            return s;
        }

        // Does the route hold slot destinations (the last plan was a plan to routing slots)?
        static bool BuIsSlotRoute(Route r)
        {
            BuRec rec;
            return sBuRecs.TryGetValue(r.Handle, out rec) && rec.N > 0;
        }

        // ---- a failed plan in DoRoute ----

        static bool BuSimOk(Sim sim)
        {
            if (!sim.IsHuman || sim.IsInRidingPosture || sim.Posture is SittingInVehicle) return false;
            return sim.RoutingComponent != null && sim.RoutingComponent.RoutingParent == null && sim.LotCurrent != null;
        }

        static bool BuObjOk(GameObject o)
        {
            if (o == null || o is Sim || o.HasBeenDestroyed || !o.InWorld || o.InInventory) return false;
            if (o.PortalComponent != null || o is RabbitHole || o is Vehicle) return false;
            Lot lot = o.LotCurrent;
            return lot != null && !lot.IsWorldLot;
        }

        // a shower is entered at once, as a portal is (the clip rule: a grace everywhere else)
        static bool BuShower(GameObject o) { return o.GetType().Name.StartsWith("Shower"); }

        static ulong BuCoolKey(Sim sim, GameObject o) { return sim.ObjectId.Value ^ (o.ObjectId.Value * 31UL); }

        static void BuCoolSet(Sim sim, GameObject o)
        {
            if (sBuCool.Count >= kBuMaxCool) sBuCool.Clear();
            sBuCool[BuCoolKey(sim, o)] = SimClock.CurrentTicks;
        }

        // Null = the game's behaviour. Reads, counts and plans the walk up; moves nothing.
        static BuCase BuBegin(Sim sim, Route r)
        {
            BuRec rec;
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || !sBuRecs.TryGetValue(r.Handle, out rec) || rec.N == 0) return null;
            GameObject obj = r.DestObj as GameObject;
            if (obj == null || !ReferenceEquals(obj, rec.D[rec.N - 1].mTargetObject)) return null;  // the list is of another plan of this route
            int[] c = PatchCounters();
            c[kBuTries]++;
            RoutePlanResult pr = r.PlanResult;
            bool blockerSim = pr.mBlockerType == RouteBlockerType.Sim || (pr.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(pr.mBlockerObjectId)) is Sim);
            bool kind = BlockedUseCore.Kind((int)pr.mType, blockerSim) && BuSimOk(sim) && BuObjOk(obj);
            int d = BlockedUseCore.Decide(kind, IsPlayerSim(sim), ShortcutOn("blockeduse"), ShortcutOn("blockedusehh"));
            ReachPolicy assist = kind ? RaSlotCase(sim, obj) : null;  // reachuse2 (ReachAssist.cs, docs/626): its order and snap limit, whoever else covers the case
            if (assist != null) d = BlockedUseCore.kGo;
            if (kind && d != BlockedUseCore.kGo && RuSlotCase(sim, obj)) d = BlockedUseCore.kGo;  // reachuse (ReachUse.cs, docs/686 §12): a chore at its target's own slots
            bool seat = kind && d != BlockedUseCore.kGo && SrSeatCase(sim, obj);  // seatreach (DoorSeat.cs, docs/686 §39): a seat's own slots
            if (seat) d = BlockedUseCore.kGo;
            bool door = kind && d != BlockedUseCore.kGo && DaSnapCase(sim, obj, rec);  // dooradjsnap (DoorAdj.cs, docs/914): a slot by a door or arch
            if (door) d = BlockedUseCore.kGo;
            if (d == BlockedUseCore.kNone) { c[kBuNotKind]++; return null; }
            if (d == BlockedUseCore.kWould) { c[kBuWould]++; return null; }
            if (d == BlockedUseCore.kExempt) { c[kBuExempt]++; return null; }
            long last;
            if (sBuCool.TryGetValue(BuCoolKey(sim, obj), out last) && BlockedUseCore.Cooling(SimClock.CurrentTicks, last, SimClock.ConvertToTicks(kBuCooldownMinutes, TimeUnit.Minutes)))
            { c[kBuCooling]++; return null; }

            BuCase k = new BuCase();
            k.Obj = obj; k.Rec = rec; k.Saved = pr; k.Seat = seat; k.Door = door; k.Assist = assist;
            BuSlots s = BuReadSlots(sim, rec, false);
            float nearest = float.MaxValue;
            for (int i = 0; i < s.N; i++) if (s.Usable[i] && s.Dist[i] < nearest) nearest = s.Dist[i];
            if (nearest == float.MaxValue) { c[kBuNoSlot]++; BuCoolSet(sim, obj); return null; }
            if (BlockedUseCore.NeedNear(sim.LotCurrent == obj.LotCurrent, sim.Level == obj.Level, sim.RoomId == obj.RoomId, nearest, kBuNearMax))
            {
                Route near = sim.CreateRoute();
                near.DoRouteFail = false;
                near.ExecutionFromNonSimTaskIsSafe = r.ExecutionFromNonSimTaskIsSafe;
                near.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
                near.PlanToPointRadialRange(obj, obj.PositionOnFloor, kBuNearMin, kBuNearMax, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.TowardsObject, obj.LotCurrent.LotId, new int[] { obj.RoomId });
                if (!near.PlanResult.Succeeded()) { c[kBuUnreachable]++; BuCoolSet(sim, obj); return null; }
                k.Near = near;
                c[kBuNear]++;
            }
            return k;
        }

        static void BuRestoreOptions(Route r, BuCase k)
        {
            r.SetOption(Route.RouteOption.PassThroughObjects, k.OptObjects);
            r.SetOption(Route.RouteOption.UserOverrideSlotObstruction, k.OptOverride);
            r.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, k.OptChecks);
        }

        static void BuRemember(Sim sim, BuCase k, bool snap)
        {
            ulong id = sim.ObjectId.Value;
            BuExit x;
            if (!sBuExits.TryGetValue(id, out x))
            {
                if (sBuExits.Count >= kBuMaxExits) sBuExits.Clear();
                x = new BuExit();
                x.Origin = k.Origin;  // a Sim let on twice keeps the first spot: that one it walked to
                sBuExits[id] = x;
            }
            x.Slot = k.Goal; x.Snap = snap; x.Up = false; x.At = SimClock.CurrentTicks; x.Owner = 0;
            x.Obj = k.Obj != null ? k.Obj.ObjectId.Value : 0UL;
            InteractionInstance ia = sim.CurrentInteraction;
            x.Ia = ia != null ? new WeakReference(ia) : null;
        }

        // The game waits for a Sim's new outfit (sleepwear: EnterSleeping.Run, Sim.SwitchOutfitHelper.Wait) after the route,
        // on the slot. A Sim that is about to be snapped onto a slot behind a wall waits here instead, on real ground, so
        // it is not seen standing behind the wall (user test 2026-11-23). The game's own Wait then returns at once.
        static System.Reflection.FieldInfo fBuOutfit;
        static void BuOutfitWait(Sim sim)
        {
            if (fBuOutfit == null) fBuOutfit = typeof(Sim).GetField("mActiveSwitchOutfitHelper", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            Sim.SwitchOutfitHelper h = fBuOutfit != null && sim != null ? fBuOutfit.GetValue(sim) as Sim.SwitchOutfitHelper : null;
            if (h != null) h.Wait(true);
        }

        // After the walk up. kClip: r holds a plan through objects, options still relaxed (the caller walks it and puts
        // them back). kSnap: the Sim stands on the slot and r answers "arrived". kKeep: r is as it was.
        // Frozen callers (RouteUse_v035 / _v034) pass the case itself; live code passes the token (docs/873).
        static int BuApproach(Sim sim, Route r, BuCase k)
        {
            long h = SaveHold.Put(k);
            try { return BuApproach(sim, r, h); }
            finally { SaveHold.Drop(h); }
        }

        // After the snap (BuApproach): the counts, the answer "arrived" and the line. A case lost to a load in between: the Sim already
        // stands on the slot, so only the answer is set.
        static int BuSnapTail(Sim sim, Route r, long kt, Vector3 pos, uint name, uint tag, bool fade)
        {
            RoutePlanResult ok = new RoutePlanResult();
            ok.mType = RoutePlanResultType.Succeeded;
            ok.mDestSlotNameHash = name;
            ok.mDestination = pos;
            ok.mDestinationTag = tag;
            BuCase k = SaveHold.Get<BuCase>(kt);
            if (k == null) { r.PlanResult = ok; return BlockedUseCore.kSnap; }
            GameObject obj = k.Obj;
            if (k.Seat) SrSnapped(fade);
            if (k.Door) { PatchCounters()[kDaSnap]++; if (fade) PatchCounters()[kDaFaded]++; }
            if (k.Assist != null) RaSlotStep(sim, obj, k.Assist, BlockedUseCore.kSnap, fade);
            r.PlanResult = ok;
            k.Goal = pos;
            BuRemember(sim, k, true);
            PatchCounters()[kBuSnapIn]++;
            string head = BuWho(sim) + " " + sim.FullName + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X") + " (" + k.Saved.mType + ", blocker " + k.Saved.mBlockerType + ")";
            BuLine(head + ": snap in " + k.SnapDist.ToString("0.0") + " m to slot 0x" + name.ToString("X") + " at " + BuAt(pos) + " from " + BuAt(k.Origin)
                + (k.SnapClip ? " (plan through objects " + k.SnapLen.ToString("0.0") + " m" + (k.SnapAtGoal ? ", a Sim at its end" : "") + ")" : " (no plan through objects)") + (k.Near != null ? ", walked up first" : ""));
            return BlockedUseCore.kSnap;
        }

        // The sleeping frame keeps only the token: the grace waits run here with game types and a struct, the case is read
        // again after them (a load between = null = the game's answer, kKeep).
        static int BuApproach(Sim sim, Route r, long kt)
        {
            RoutePlanResult saved;
            int task;
            int f = BuApproachPre(sim, r, kt, out saved, out task);
            if ((f & 4) != 0) return BlockedUseCore.kKeep;
            if ((f & 1) != 0 && SrGrace(sim, r, kt)) return BlockedUseCore.kClip;  // the slot opened during the grace: walked as planned, options unchanged
            if ((f & 2) != 0 && RaGraceWait(sim, r, saved)) { BuGraceGo(sim, kt, task); return BlockedUseCore.kClip; }  // the shared grace (HhGraceMs)
            Vector3 pos, fwd;
            bool setFwd, fade;
            uint name, tag;
            int step = BuApproachRest(sim, r, kt, out pos, out fwd, out setFwd, out fade, out name, out tag);
            if (step != BlockedUseCore.kSnap) return step;
            // The faded snap sleeps (FadeOut): this frame holds the token and game values only, the case is read again after it (review 2026-12-20, F2 #1).
            HhSnap(sim, pos, fwd, setFwd, fade);
            return BuSnapTail(sim, r, kt, pos, name, tag, fade);
        }

        // The slot opened during the shared grace: the game's own plan is walked.
        static void BuGraceGo(Sim sim, long kt, int task)
        {
            BuCase k = SaveHold.Get<BuCase>(kt);
            if (k == null) return;
            if (k.Assist != null) { PatchCounters()[kRaGrace]++; RpArrived(task); }
            BuLine(BuWho(sim) + " " + sim.FullName + " -> " + k.Obj.GetType().Name + ": the slot opened during the grace, walks");
        }

        // Flags: 1 seat grace, 2 shared grace, 4 keep at once. Never sleeps.
        static int BuApproachPre(Sim sim, Route r, long kt, out RoutePlanResult saved, out int task)
        {
            saved = default(RoutePlanResult);
            task = 0;
            BuCase k = SaveHold.Get<BuCase>(kt);
            if (k == null) return 4;
            GameObject obj = k.Obj;
            if (sim.HasBeenDestroyed || !BuObjOk(obj)) return 4;
            bool here = sim.LotCurrent == obj.LotCurrent && sim.Level == obj.Level;
            k.Origin = sim.Position;
            k.OptObjects = r.GetOption(Route.RouteOption.PassThroughObjects);
            k.OptOverride = r.GetOption(Route.RouteOption.UserOverrideSlotObstruction);
            k.OptChecks = r.GetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride);
            saved = k.Saved;
            int f = 0;
            k.Walk = r;
            k.GraceWalk = true;  // until BuApproachRest runs: a walk that starts before it is the grace's own plan
            if ((k.Seat || k.Door) && here) f |= 1;
            // Every other case waits the shared grace (HhGraceMs) before anything clips or snaps, household Sims too: plain
            // blockeduse and reachuse's slot cases as well as reachuse2's (review 1211 r2-clip #1).
            if (BlockedUseCore.NeedGrace(here, k.Seat, BuShower(obj))) f |= 2;
            if (k.Assist != null) task = k.Assist.Task;
            return f;
        }

        // The rest of the approach after the graces (the Sims is unchanged: the graces only wait and plan).
        // kSnap = the snap is picked but not made (the caller's token-only frame makes it, then BuSnapTail): pos .. tag say where.
        static int BuApproachRest(Sim sim, Route r, long kt, out Vector3 snapPos, out Vector3 snapFwd, out bool snapSetFwd, out bool snapFade, out uint snapName, out uint snapTag)
        {
            snapPos = snapFwd = default(Vector3); snapSetFwd = snapFade = false; snapName = snapTag = 0;
            BuCase k = SaveHold.Get<BuCase>(kt);
            if (k == null) return BlockedUseCore.kKeep;
            int[] c = PatchCounters();
            GameObject obj = k.Obj;
            bool here;
            bool clipOk = false, simAtGoal = false;
            float len = 0f;
            RoutePlanResult pr = k.Saved;
            k.GraceWalk = false;  // no plan came out of the grace
            // a cancel during the grace (seat's or the shared one) stops here, whatever the policy; no cooldown (review 1211 r2-clip #5, #11)
            if (HhSharedCore.GraceCancelled(sim.HasBeenDestroyed, !sim.HasBeenDestroyed && sim.HasExitReason()))
            {
                k.Cancelled = true;
                r.PlanResult = k.Saved;
                return BlockedUseCore.kKeep;
            }
            // read again after the 2-3 s: the Sim and the object may have changed (sold, moved, another level); the slots are
            // read below, after this (review 1211 r2-clip #9)
            if (HhSharedCore.GraceStale(BuSimOk(sim), BuObjOk(obj), 0f, 0f))
            {
                r.PlanResult = k.Saved;
                BuLine(BuWho(sim) + " " + sim.FullName + ": kept, the Sim or the object changed during the grace");
                return BlockedUseCore.kKeep;
            }
            string head = BuWho(sim) + " " + sim.FullName + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X") + " (" + k.Saved.mType + ", blocker " + k.Saved.mBlockerType + ")";
            here = sim.LotCurrent == obj.LotCurrent && sim.Level == obj.Level;
            k.Origin = sim.Position;
            bool noClip = k.Assist != null && !k.Assist.ClipWalk;  // reachplay's slots (crib, a jig): the goal repair only, a normal walk
            if (here)
            {
                if (!noClip) r.SetOption(Route.RouteOption.PassThroughObjects, true);
                r.SetOption(Route.RouteOption.UserOverrideSlotObstruction, true);
                r.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, false);
                pr = r.Plan();
                clipOk = pr.Succeeded();
                if (clipOk)
                {
                    len = pr.mDistanceTotal > 0f ? pr.mDistanceTotal : r.GetRouteLength();
                    simAtGoal = BuSimAt(pr.mDestination, sim, obj.LotCurrent);
                }
            }
            BuSlots s = BuReadSlots(sim, k.Rec, true);
            int pick = BlockedUseCore.PickSlot(s.Dist, s.Dy, s.Usable, s.N, k.Assist != null ? ReachAssistCore.SnapLimit(k.Assist.SnapMax) : kBuSnapMax, kBuSnapMaxDy);
            int step = BlockedUseCore.Step(here, clipOk, len, kBuClipMax, simAtGoal, pick);
            if (step == BlockedUseCore.kSnap && k.Assist != null && ReachAssistCore.SnapLimit(k.Assist.SnapMax) <= 0f) step = BlockedUseCore.kKeep;  // a policy that never snaps
            if (step == BlockedUseCore.kClip)
            {
                k.Goal = pr.mDestination;
                c[kBuClip]++;
                if (k.Seat) c[kSrClip]++;
                if (k.Door) c[kDaClip]++;
                if (k.Assist != null) RaSlotStep(sim, obj, k.Assist, step, false);
                BuLine(head + ": " + (noClip ? "goal repaired, " : "clip ") + len.ToString("0.0") + " m to slot 0x" + pr.mDestSlotNameHash.ToString("X") + " at " + BuAt(k.Goal) + (k.Near != null ? ", walked up first" : ""));
                return step;
            }
            BuRestoreOptions(r, k);
            // no snap behind a wall just to make the bed: the Sim would be seen standing in the wall for a chore
            bool chore = step == BlockedUseCore.kSnap && sim.CurrentInteraction is Sims3.Gameplay.Objects.Beds.BedMakeBed;
            if (chore) step = BlockedUseCore.kKeep;
            if (step == BlockedUseCore.kSnap && k.Seat && !ShortcutOn("seatsnap")) step = BlockedUseCore.kKeep;  // seatreach without seatsnap: clip only
            // Every snap ends in the Sim's own room and level within 2 m; the player's door lock and EA's privacy are asked for
            // the slot's room all the same (HhShared.cs HhSnapEnd, docs/686 §41; review 1211 r2-clip #2, #3).
            int end = step == BlockedUseCore.kSnap ? HhSnapEnd(sim, s.Pos[pick], kBuSnapMax) : HhSharedCore.kEndOk;
            if (end != HhSharedCore.kEndOk) step = BlockedUseCore.kKeep;
            if (step == BlockedUseCore.kSnap && k.Seat && IsPlayerSim(sim) && !SrHhSnapOk(sim, s.Pos[pick])) step = BlockedUseCore.kKeep;  // seatsnaphh (DoorSeat.cs): household, selected and unknown-scope Sims snap only when unseen at the Sim and at the seat
            if (step == BlockedUseCore.kSnap)
            {
                GameObject target = s.Obj[pick];
                Vector3 pos = s.Pos[pick], fwd = target.GetForwardOfSlot(s.Name[pick]);
                bool fade = HhSnapSeen(sim, pos);  // every snap that can be seen is faded (HhShared.cs, docs/686 §41)
                k.SnapDist = s.Dist[pick]; k.SnapLen = len; k.SnapClip = clipOk; k.SnapAtGoal = simAtGoal;
                snapPos = pos; snapFwd = fwd; snapSetFwd = BuValid(fwd); snapFade = fade; snapName = (uint)s.Name[pick]; snapTag = s.Tag[pick];
                return step;
            }
            r.PlanResult = k.Saved;
            c[kBuNoSlot]++;
            BuCoolSet(sim, obj);
            if (k.Assist != null) RaSlotStep(sim, obj, k.Assist, BlockedUseCore.kKeep, false);
            BuLine(head + ": kept, " + (chore ? "no snap for making the bed" : end != HhSharedCore.kEndOk ? "no snap: " + kHhEndWhy[end] : here ? "no slot within " + kBuSnapMax + " m (" + s.N + " wanted)" + BuWhyNoSlot(sim, obj, s) : "the Sim is not on the object's level"));
            return step;
        }

        // Why no slot (user 2026-11-23: cribs are never snapped to): each wanted slot's distance, height, weights, a Sim on it.
        static string BuWhyNoSlot(Sim sim, GameObject obj, BuSlots s)
        {
            string why = "";
            for (int i = 0; i < s.N && i < 3; i++)
            {
                Vector3 sp = s.Pos[i];
                Sim on = BuValid(sp) ? BuSimOn(sp, sim, obj.LotCurrent) : null;
                why += "; slot 0x" + ((uint)s.Name[i]).ToString("X") + (BuValid(sp) ? " " + BuFlat(sp, sim.Position).ToString("0.0") + " m dy " + (sp.y - sim.Position.y).ToString("0.0") : " no place")
                    + (s.Dist[i] == float.MaxValue ? " weight 0 or off the object" : "") + (on != null ? " " + on.FullName + " on it" : "");
            }
            return why;
        }

        // `this` is the game's SimRoutingComponent. The only DoRoute hook (issue #92, docs/130 §11): petrelax's step runs
        // here first, and the failed-plan rules answer with a step code, so the game's own DoRoute body always runs one
        // hook frame deep (the game's route-fail behaviour used to run 9 of our frames deep, two hook layers and a chain of
        // 7 rule calls). A Sim saved mid-route has a frame in RouteHook, and a build that changes its IL resets those Sims
        // once at the first load (docs/242 §2): changed 2026-11-22 (replans to RouteEnded) and 2026-11-24 (this fold;
        // no release had a DoRoute hook, so release saves are not affected). New rules belong in RouteBlocked and what
        // it calls, as step codes.
        public class BuRouteHook : SimRoutingComponent
        {
            // Step codes of the failed-plan rules. Final: answer true / false, the game's DoRoute body, the same with its
            // route-fail balloon off. Inside RouteBlocked only: next rule, unstuck's look, the game's answer (kStEa: the
            // body before a walk, false after one, which has had it).
            const int kStNo = 0, kStYes = 1, kStOrig = 2, kStQuiet = 3, kStNext = 4, kStStuck = 5, kStEa = 6;
            // Only between a rule's start and its end helper: a walk to do (kStWalk), the same for a WooHoo case (kStWhs). The rule's case lives in
            // SaveHold, never in the sleeping frame (docs/873): a frame that holds a class of ours fails the Sim's save.
            const int kStWalk = 7, kStWhs = 8;

            public bool RouteHook(Route r)
            {
                if (r == null) return RouteOrig(r);
                if (r.PlanResult.mType != RoutePlanResultType.Succeeded) PrxPlanFailed(OwnerSim, r);  // petrelax (PetRelax.cs) may plan again
                int s;
                if (r.PlanResult.mType != RoutePlanResultType.Succeeded) s = RouteBlocked(r, false);
                else
                {
                    // alibiwalk (AlibiWalk.cs, docs/691): an unseen NPC's long walk cut to its tail first, off by default. Called
                    // here, not in a helper that runs the body: a helper frame under every walk hit the 63-frame interpreter
                    // limit (docs/130 §11, v0.3.3 gate 2026-12-03).
                    AlwBefore(OwnerSim, r);
                    if (RouteOrig(r)) return true;
                    s = RouteEnded(r);
                }
                if (s == kStOrig) return RouteOrig(r);
                if (s != kStQuiet) return s == kStYes;
                bool show = r.DoRouteFail;  // viewlenient: the game's answer for a failed plan, its balloon switched off
                r.DoRouteFail = false;
                try { return RouteOrig(r); }
                finally { r.DoRouteFail = show; }
            }

            public bool RouteOrig(Route r) { return false; }  // receives DoRoute's original body

            // The walk answered false. A plan that failed on the way (a replan) with no exit reason on the Sim gets the
            // rules of a failed first plan; a walk that was cancelled or interrupted keeps its answer.
            int RouteEnded(Route r)
            {
                Sim sim = OwnerSim;
                if (r.PlanResult.mType == RoutePlanResultType.Succeeded || sim == null || sim.HasBeenDestroyed || sim.HasExitReason()) return kStNo;
                return RouteBlocked(r, true);
            }

            // The rules in order, each called from here (one frame under RouteHook): a rule's own walk runs 3 frames deep.
            int RouteBlocked(Route r, bool afterWalk)
            {
                Sim sim = OwnerSim;
                int s = RouteJig(sim, r, afterWalk);
                if (s == kStNext) s = RouteUse(sim, r, afterWalk);
                if (s == kStNext) s = RouteReach(sim, r, afterWalk);
                if (s == kStNext) s = RouteReach2(sim, r, afterWalk);
                if (s == kStNext) s = RouteView(sim, r, afterWalk);
                if (s == kStNext) s = RouteSocial(sim, r, afterWalk);
                if (s == kStStuck) s = RouteStuck(r);  // a failed plan the rules above leave to the game: unstuck's look first (Unstuck.cs)
                if (s == kStEa) s = afterWalk ? kStNo : kStOrig;
                return s;
            }

            // BuRouteHook.RouteBlocked as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            int RouteBlocked_v034(Route r, bool afterWalk)
            {
                Sim sim = OwnerSim;
                int s = RouteUse(sim, r, afterWalk);
                if (s == kStNext) s = RouteReach(sim, r, afterWalk);
                if (s == kStNext) s = RouteReach2(sim, r, afterWalk);
                if (s == kStNext) s = RouteView(sim, r, afterWalk);
                if (s == kStNext) s = RouteSocial(sim, r, afterWalk);
                if (s == kStStuck) s = RouteStuck(r);  // a failed plan the rules above leave to the game: unstuck's look first (Unstuck.cs)
                if (s == kStEa) s = afterWalk ? kStNo : kStOrig;
                return s;
            }

            // socialjigclip (SocialJigClip.cs, docs/761): a plan that only another pair's social jig blocks. After the grace
            // the Sim walks with that jig's footprint ignored (Sims, objects, walls and doors still block); a goal inside
            // the jig keeps the game's answer. No catch round the walk.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteJig_v035(Sim sim, Route r, bool afterWalk)
            {
                SjcCase j = new SjcCase();
                bool hit = false;
                try { hit = SjcBegin(sim, r, j); }
                catch (ResetException) { SjcUnignore(r, j); throw; }
                catch (Exception e)
                {
                    SjcError(e);
                    try { if (j.Ignored.Count > 0) { SjcUnignore(r, j); r.PlanResult = j.Saved; } } catch (Exception) { }  // the game's answer
                }
                if (!hit) return kStNext;
                if (j.Step == SocialJigClipCore.kKeep) return j.InJig ? kStEa : kStNext;
                bool walked;
                try { walked = RouteOrig(r); }
                finally { SjcUnignore(r, j); }
                if (!walked) PatchCounters()[kSjcStopped]++;
                return walked ? kStYes : kStNo;
            }
            int RouteJig(Sim sim, Route r, bool afterWalk)
            {
                long h;
                int s = JigStart(sim, r, out h);
                if (s != kStWalk) return s;
                bool walked = false;
                try { walked = RouteOrig(r); }
                finally { JigEnd(r, h); }
                if (!walked) PatchCounters()[kSjcStopped]++;
                return walked ? kStYes : kStNo;
            }
            // The grace sleeps inside SjcBegin: the frames over it hold the token only (docs/873).
            int JigStart(Sim sim, Route r, out long h)
            {
                h = 0;
                long jt = SaveHold.Put(new SjcCase());
                bool keep = false;
                try
                {
                    int s = JigBegin(sim, r, jt);
                    keep = s == kStWalk;
                    if (keep) h = jt;
                    return s;
                }
                finally { if (!keep) SaveHold.Drop(jt); }
            }
            int JigBegin(Sim sim, Route r, long jt)
            {
                bool hit = false;
                try { hit = SjcBegin(sim, r, jt); }
                catch (ResetException) { JigUndo(r, jt, false); throw; }
                catch (Exception e)
                {
                    SjcError(e);
                    JigUndo(r, jt, true);  // the game's answer
                }
                return JigAnswer(jt, hit);
            }
            void JigUndo(Route r, long jt, bool plan)
            {
                try
                {
                    SjcCase j = SaveHold.Get<SjcCase>(jt);
                    if (j == null || (plan && j.Ignored.Count == 0)) return;
                    SjcUnignore(r, j);
                    if (plan) r.PlanResult = j.Saved;
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
            }
            int JigAnswer(long jt, bool hit)
            {
                SjcCase j = SaveHold.Get<SjcCase>(jt);
                if (j == null) return kStEa;  // a record lost to a load: the game's answer, not another rule on a failed plan (review 2026-12-20, F2 #5)
                if (!hit) return kStNext;
                if (j.Step == SocialJigClipCore.kKeep) return j.InJig ? kStEa : kStNext;
                return kStWalk;
            }
            void JigEnd(Route r, long h)
            {
                SjcCase j = SaveHold.Get<SjcCase>(h);  // null after a load: nothing to undo here
                try { if (j != null) SjcUnignore(r, j); }
                finally { SaveHold.Drop(h); }
            }

            // No catch round a walk: a reset must unwind the Sim's stack.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteUse_v035(Sim sim, Route r, bool afterWalk)
            {
                // woohoosnap / pairsnap (WooHooSnap.cs, docs/686 §20): a WooHoo partner's or a paired social's failed plan
                WhsCase w = null;
                try { w = WhsBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { WhsError(false, 0, e); }
                if (w != null) return RouteSnap(sim, r, w);
                BuCase k = null;
                try { k = BuBegin(sim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { BuError(0, e); }
                if (k == null) return kStNext;
                if (k.Near != null && !RouteOrig(k.Near))
                {
                    PatchCounters()[kBuNearStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                    return kStStuck;
                }
                int step = BlockedUseCore.kKeep;
                try { step = BuApproach(sim, r, k); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    BuError(1, e);
                    try { BuRestoreOptions(r, k); r.PlanResult = k.Saved; } catch (Exception) { }
                }
                if (step == BlockedUseCore.kSnap) return kStYes;
                if (step != BlockedUseCore.kClip) return kStStuck;
                bool walked;
                try { walked = RouteOrig(r); }
                finally { BuRestoreOptions(r, k); }
                try
                {
                    if (walked && (k.Assist == null || k.Assist.ClipWalk)) BuRemember(sim, k, false);  // a normal walk (reachplay's no-clip slots) needs no way out
                    else PatchCounters()[kBuClipStopped]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { BuError(4, e); }
                return walked ? kStYes : kStNo;
            }
            int RouteUse(Sim sim, Route r, bool afterWalk)
            {
                long h;
                Route walk;
                int s = UseStart(sim, r, afterWalk, out h, out walk);
                if (s != kStWhs && s != kStWalk) return s;
                bool ok = true, done = false;
                try { if (walk != null) ok = RouteOrig(walk); done = true; }
                finally { if (!done) SaveHold.Drop(h); }
                if (s == kStWhs) return WhsFinish(sim, r, h, ok);
                s = BuNear(sim, r, h, ok);
                if (s != kStWalk) return s;
                bool walked = false;
                done = false;
                try { walked = RouteOrig(r); done = true; }
                finally { BuRestore(r, h, !done); }
                return BuEnd(sim, h, walked);
            }
            // The cases of RouteUse, none of these walks: the held case comes back by its token, a miss (a load between) is the game's answer.
            int UseStart(Sim sim, Route r, bool afterWalk, out long h, out Route walk)
            {
                h = 0;
                walk = null;
                // woohoosnap / pairsnap (WooHooSnap.cs, docs/686 §20): a WooHoo partner's or a paired social's failed plan
                WhsCase w = null;
                try { w = WhsBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { WhsError(false, 0, e); }
                if (w != null) { walk = w.Near; h = SaveHold.Put(w); return kStWhs; }
                BuCase k = null;
                try { k = BuBegin(sim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { BuError(0, e); }
                if (k == null) return kStNext;
                walk = k.Near;
                h = SaveHold.Put(k);
                return kStWalk;
            }
            int WhsFinish(Sim sim, Route r, long h, bool ok)
            {
                WhsCase w = SaveHold.Get<WhsCase>(h);
                SaveHold.Drop(h);
                if (w == null) return kStEa;
                if (!ok && (sim.HasBeenDestroyed || sim.HasExitReason()))
                {
                    try { WhsKeep(WooHooSnapCore.kWhyStopped, w.Head); } catch (Exception) { }
                    return kStEa;
                }
                bool arrived = false;
                try { arrived = w.Pair ? PrsArrive(sim, r, w) : WhsArrive(sim, r, w); }
                catch (ResetException) { throw; }
                catch (Exception e) { WhsError(w.Pair, 1, e); }
                return arrived ? kStYes : kStStuck;
            }
            int BuNear(Sim sim, Route r, long h, bool ok)
            {
                bool keep = false;
                try
                {
                    if (SaveHold.Get<BuCase>(h) == null) return kStEa;
                    if (!ok)
                    {
                        PatchCounters()[kBuNearStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                        return kStStuck;
                    }
                    BuOutfitWait(sim);
                    int step = BlockedUseCore.kKeep;
                    try { step = BuApproach(sim, r, h); }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        BuError(1, e);
                        BuFailRestore(r, h);
                    }
                    if (step == BlockedUseCore.kSnap) return kStYes;
                    if (step != BlockedUseCore.kClip) return kStStuck;
                    keep = true;
                    return kStWalk;
                }
                finally { if (!keep) SaveHold.Drop(h); }
            }

            // BuNear as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            int BuNear_v036(Sim sim, Route r, long h, bool ok)
            {
                bool keep = false;
                try
                {
                    if (SaveHold.Get<BuCase>(h) == null) return kStEa;
                    if (!ok)
                    {
                        PatchCounters()[kBuNearStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                        return kStStuck;
                    }
                    int step = BlockedUseCore.kKeep;
                    try { step = BuApproach(sim, r, h); }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        BuError(1, e);
                        BuFailRestore(r, h);
                    }
                    if (step == BlockedUseCore.kSnap) return kStYes;
                    if (step != BlockedUseCore.kClip) return BuCancelled(h) ? kStNo : kStStuck;  // cancelled in the grace: false at once, no unstuck look, no route-fail balloon
                    keep = true;
                    return kStWalk;
                }
                finally { if (!keep) SaveHold.Drop(h); }
            }

            // BuNear as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            int BuNear_v036(Sim sim, Route r, long h, bool ok)
            {
                bool keep = false;
                try
                {
                    if (SaveHold.Get<BuCase>(h) == null) return kStEa;
                    if (!ok)
                    {
                        PatchCounters()[kBuNearStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                        return kStStuck;
                    }
                    int step = BlockedUseCore.kKeep;
                    try { step = BuApproach(sim, r, h); }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        BuError(1, e);
                        BuFailRestore(r, h);
                    }
                    if (step == BlockedUseCore.kSnap) return kStYes;
                    if (step != BlockedUseCore.kClip) return kStStuck;
                    keep = true;
                    return kStWalk;
                }
                finally { if (!keep) SaveHold.Drop(h); }
            }
            bool BuCancelled(long h)
            {
                BuCase k = SaveHold.Get<BuCase>(h);
                return k != null && k.Cancelled;
            }
            void BuFailRestore(Route r, long h)
            {
                try { BuCase k = SaveHold.Get<BuCase>(h); if (k != null) { BuRestoreOptions(r, k); r.PlanResult = k.Saved; } } catch (Exception) { }
            }
            void BuRestore(Route r, long h, bool drop)
            {
                try { BuCase k = SaveHold.Get<BuCase>(h); if (k != null) BuRestoreOptions(r, k); }
                finally { if (drop) SaveHold.Drop(h); }
            }
            int BuEnd(Sim sim, long h, bool walked)
            {
                BuCase k = SaveHold.Get<BuCase>(h);
                try
                {
                    if (k == null) return walked ? kStYes : kStNo;
                    bool onSim = false;
                    try
                    {
                        // the clip walk runs without the game's end test: a Sim that came to the slot meanwhile is stood on (grace walks have the game's test)
                        onSim = walked && !k.GraceWalk && !sim.HasBeenDestroyed && !BlockedUseCore.ClipArrived(true, BuSimAt(sim.Position, sim, sim.LotCurrent));
                        if (onSim)
                        {
                            PatchCounters()[kBuClipStopped]++;
                            BuCoolSet(sim, k.Obj);
                            if (k.Walk != null) k.Walk.PlanResult = k.Saved;  // the failed plan again: the game's route-fail step leads the Sim away
                            BuLine(BuWho(sim) + " " + sim.FullName + ": the clip walk ended on a Sim, the game's answer");
                        }
                        else if (walked)
                        {
                            // a normal walk (the grace's plan, reachplay's no-clip slots) needs no way out
                            if (!k.GraceWalk && (k.Assist == null || k.Assist.ClipWalk)) BuRemember(sim, k, false);
                        }
                        else
                        {
                            PatchCounters()[kBuClipStopped]++;
                            if (HhSharedCore.StoppedCools(false, sim.HasBeenDestroyed, !sim.HasBeenDestroyed && sim.HasExitReason())) BuCoolSet(sim, k.Obj);  // review 1211 r2-clip #10
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { BuError(4, e); }
                    return onSim ? kStStuck : walked ? kStYes : kStNo;
                }
                finally { SaveHold.Drop(h); }
            }

            // BuEnd as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            int BuEnd_v036(Sim sim, long h, bool walked)
            {
                BuCase k = SaveHold.Get<BuCase>(h);
                try
                {
                    if (k == null) return walked ? kStYes : kStNo;
                    try
                    {
                        if (walked && (k.Assist == null || k.Assist.ClipWalk)) BuRemember(sim, k, false);  // a normal walk (reachplay's no-clip slots) needs no way out
                        else PatchCounters()[kBuClipStopped]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { BuError(4, e); }
                    return walked ? kStYes : kStNo;
                }
                finally { SaveHold.Drop(h); }
            }

            // BuRouteHook.RouteUse as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            int RouteUse_v034(Sim sim, Route r, bool afterWalk)
            {
                // woohoosnap / pairsnap (WooHooSnap.cs, docs/686 §20): a WooHoo partner's or a paired social's failed plan
                WhsCase w = null;
                try { w = WhsBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { WhsError(false, 0, e); }
                if (w != null) return RouteSnap(sim, r, w);
                BuCase k = null;
                try { k = BuBegin(sim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { BuError(0, e); }
                if (k == null) return kStNext;
                if (k.Near != null && !RouteOrig(k.Near))
                {
                    PatchCounters()[kBuNearStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                    return kStStuck;
                }
                int step = BlockedUseCore.kKeep;
                try { step = BuApproach(sim, r, k); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    BuError(1, e);
                    try { BuRestoreOptions(r, k); r.PlanResult = k.Saved; } catch (Exception) { }
                }
                if (step == BlockedUseCore.kSnap) return kStYes;
                if (step != BlockedUseCore.kClip) return kStStuck;
                bool walked;
                try { walked = RouteOrig(r); }
                finally { BuRestoreOptions(r, k); }
                try
                {
                    if (walked) BuRemember(sim, k, false);
                    else PatchCounters()[kBuClipStopped]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { BuError(4, e); }
                return walked ? kStYes : kStNo;
            }

            // woohoosnap / pairsnap (WooHooSnap.cs, docs/686 §20): the Sim walks up to the object's room when a normal plan
            // gets it there, then it is put on its spot. A walk up that was cancelled keeps the game's answer.
            int RouteSnap(Sim sim, Route r, WhsCase w)
            {
                if (w.Near != null && !RouteOrig(w.Near) && (sim.HasBeenDestroyed || sim.HasExitReason()))
                {
                    try { WhsKeep(WooHooSnapCore.kWhyStopped, w.Head); } catch (Exception) { }
                    return kStEa;
                }
                bool arrived = false;
                try { arrived = w.Pair ? PrsArrive(sim, r, w) : WhsArrive(sim, r, w); }
                catch (ResetException) { throw; }
                catch (Exception e) { WhsError(w.Pair, 1, e); }
                return arrived ? kStYes : kStStuck;
            }

            // reachuse (ReachUse.cs, docs/686 §12): a failed plan that blockeduse left alone. A chore whose route has no
            // slot destination is done from within reach of its target; anything else gets the game's answer.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteReach_v035(Sim sim, Route r, bool afterWalk)
            {
                RuCase q = null;
                try { q = RuBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { RuError(0, e); }
                if (q == null) return kStNext;
                if (q.Near != null && !RouteOrig(q.Near))
                {
                    PatchCounters()[kRuStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                    return kStStuck;
                }
                bool arrived = false;
                try { arrived = RuArrive(sim, r, q); }
                catch (ResetException) { throw; }
                catch (Exception e) { RuError(1, e); }
                return arrived ? kStYes : kStStuck;
            }
            int RouteReach(Sim sim, Route r, bool afterWalk)
            {
                long h;
                Route walk;
                int s = RuStart(sim, r, afterWalk, out h, out walk);
                if (s != kStWalk) return s;
                bool ok = true, done = false;
                try { if (walk != null) ok = RouteOrig(walk); done = true; }
                finally { if (!done) SaveHold.Drop(h); }
                return RuEnd(sim, r, h, ok);
            }
            int RuStart(Sim sim, Route r, bool afterWalk, out long h, out Route walk)
            {
                h = 0;
                walk = null;
                RuCase q = null;
                try { q = RuBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { RuError(0, e); }
                if (q == null) return kStNext;
                walk = q.Near;
                h = SaveHold.Put(q);
                return kStWalk;
            }
            int RuEnd(Sim sim, Route r, long h, bool ok)
            {
                RuCase q = SaveHold.Get<RuCase>(h);
                SaveHold.Drop(h);
                if (q == null) return kStEa;
                if (!ok)
                {
                    PatchCounters()[kRuStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                    return kStStuck;
                }
                bool arrived = false;
                try { arrived = RuArrive(sim, r, q); }
                catch (ResetException) { throw; }
                catch (Exception e) { RuError(1, e); }
                return arrived ? kStYes : kStStuck;
            }

            // reachuse2 (ReachAssist.cs, docs/626): a failed point plan of a kitchen, food or carry task that reachuse left
            // alone goes through ReachAssist: the grace, the goal repair, the clip walk, the near spot, the faded snap; else the
            // game's answer. The walk runs here, one frame under RouteHook, as reachuse's.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteReach2_v035(Sim sim, Route r, bool afterWalk)
            {
                ReachPolicy p = null;
                try { p = RaPointCase(sim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { RaError(4, e); }
                if (p == null) return kStNext;
                ReachResult res = ReachAssist.TryResolve(sim, r, sim.CurrentInteraction, sim.CurrentInteraction != null ? sim.CurrentInteraction.Target : null, Vector3.Invalid, p);
                if (res.Step == ReachAssistCore.kKeep) return res.Tried ? kStStuck : kStNext;  // kept: unstuck's look, then the game; not tried: the next rule
                bool walked = true;
                if (res.Walk != null)
                {
                    try { walked = RouteOrig(res.Walk); }
                    finally { RaRestore(r, res); }  // the clip walk's options off again at once
                }
                bool done = ReachAssist.Finish(sim, r, res, walked);
                return done ? kStYes : walked ? kStStuck : kStNo;
            }
            int RouteReach2(Sim sim, Route r, bool afterWalk)
            {
                long h;
                Route walk;
                int s = RaStart(sim, r, out h, out walk);
                if (s != kStWalk) return s;
                bool walked = true, done = false;
                try { if (walk != null) walked = RouteOrig(walk); done = true; }
                finally
                {
                    try { if (walk != null) RaRestoreHeld(r, h); }  // the clip walk's options off again at once
                    finally { if (!done) SaveHold.Drop(h); }
                }
                return RaEnd(sim, r, h, walked);
            }
            // The sleeping frames (the grace) hold tokens only: the policy goes in as one, the result comes back as one (docs/873).
            int RaStart(Sim sim, Route r, out long h, out Route walk)
            {
                h = 0;
                walk = null;
                long pt = RaPointHold(sim, r);
                if (pt == 0) return kStNext;
                long rt = 0;
                try { rt = ReachAssist.TryResolveHeld(sim, r, sim.CurrentInteraction, sim.CurrentInteraction != null ? sim.CurrentInteraction.Target : null, Vector3.Invalid, pt); }
                finally { SaveHold.Drop(pt); }
                int s = RaStartTail(rt, out walk);
                if (s == kStWalk) h = rt; else SaveHold.Drop(rt);
                return s;
            }
            long RaPointHold(Sim sim, Route r)
            {
                ReachPolicy p = null;
                try { p = RaPointCase(sim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { RaError(4, e); }
                return SaveHold.Put(p);
            }
            // After the grace, never sleeps. A result lost to a load (Get answers null) leaves the game's own answer.
            int RaStartTail(long rt, out Route walk)
            {
                walk = null;
                ReachResult res = SaveHold.Get<ReachResult>(rt);
                if (res == null) return kStEa;
                if (res.Cancelled) return kStNo;
                if (res.Step == ReachAssistCore.kKeep) return res.Tried ? kStStuck : kStNext;  // kept: unstuck's look, then the game; not tried: the next rule
                walk = res.Walk;
                return kStWalk;
            }

            // RaStartTail as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            int RaStartTail_v036(long rt, out Route walk)
            {
                walk = null;
                ReachResult res = SaveHold.Get<ReachResult>(rt);
                if (res == null) return kStEa;
                if (res.Step == ReachAssistCore.kKeep) return res.Tried ? kStStuck : kStNext;  // kept: unstuck's look, then the game; not tried: the next rule
                walk = res.Walk;
                return kStWalk;
            }
            void RaRestoreHeld(Route r, long h)
            {
                ReachResult res = SaveHold.Get<ReachResult>(h);
                if (res != null) RaRestore(r, res);
            }
            int RaEnd(Sim sim, Route r, long h, bool walked)
            {
                try
                {
                    int st = ReachAssist.FinishHeld(sim, r, h, walked);  // the record stays in SaveHold: the faded snap inside sleeps
                    if (st < 0) return kStEa;
                    return st == 1 ? kStYes : walked ? kStStuck : kStNo;
                }
                finally { SaveHold.Drop(h); }
            }

            // viewlenient (ViewLenient.cs, docs/686 §16): a failed plan that blockeduse and reachuse left alone. A Sim that
            // only looks at something (contemplate, view, watch) looks from where it stands or from the nearest place
            // with a view; with no such place the interaction ends without the route-fail balloon.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteView_v035(Sim sim, Route r, bool afterWalk)
            {
                VlCase v = null;
                try { v = VlBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { VlError(0, e); }
                if (v == null) return kStNext;
                bool arrived = false;
                if (!v.Quiet && (v.Near == null || RouteOrig(v.Near)))
                {
                    try { arrived = VlArrive(sim, r, v); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { VlError(1, e); }
                }
                else if (!v.Quiet) PatchCounters()[kVlStopped]++;  // cancelled or stopped on the way
                if (arrived) return kStYes;
                try { VlQuietEnd(sim, v, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { VlError(2, e); }
                // the game's own answer for a failed plan (exit reason RouteFailed, false), its balloon switched off (RouteHook)
                return afterWalk ? kStNo : kStQuiet;
            }
            int RouteView(Sim sim, Route r, bool afterWalk)
            {
                long h;
                Route walk;
                int s = VlStart(sim, r, afterWalk, out h, out walk);
                if (s != kStWalk) return s;
                bool ok = true, done = false;
                try { if (walk != null) ok = RouteOrig(walk); done = true; }
                finally { if (!done) SaveHold.Drop(h); }
                return VlEnd(sim, r, h, afterWalk, ok);
            }
            int VlStart(Sim sim, Route r, bool afterWalk, out long h, out Route walk)
            {
                h = 0;
                walk = null;
                VlCase v = null;
                try { v = VlBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { VlError(0, e); }
                if (v == null) return kStNext;
                if (!v.Quiet) walk = v.Near;
                h = SaveHold.Put(v);
                return kStWalk;
            }
            int VlEnd(Sim sim, Route r, long h, bool afterWalk, bool ok)
            {
                VlCase v = SaveHold.Get<VlCase>(h);
                SaveHold.Drop(h);
                if (v == null) return kStEa;
                bool arrived = false;
                if (!v.Quiet && ok)
                {
                    try { arrived = VlArrive(sim, r, v); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { VlError(1, e); }
                }
                else if (!v.Quiet) PatchCounters()[kVlStopped]++;  // cancelled or stopped on the way
                if (arrived) return kStYes;
                try { VlQuietEnd(sim, v, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { VlError(2, e); }
                // the game's own answer for a failed plan (exit reason RouteFailed, false), its balloon switched off (RouteHook)
                return afterWalk ? kStNo : kStQuiet;
            }

            // socialreach (SocialReach.cs, docs/686 §17): a failed plan of a Sim in a talk social that the rules above
            // left alone. Within reach of the partner the Sim talks from where it stands; the starter otherwise walks
            // to the nearest place near the partner.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteSocial_v035(Sim sim, Route r, bool afterWalk)
            {
                SrCase s = null;
                try { s = SrBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { SrError(0, e); }
                if (s == null) return kStStuck;
                if (s.Near != null && !RouteOrig(s.Near))
                {
                    PatchCounters()[kSrStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                    return kStEa;
                }
                bool arrived = false;
                try { arrived = SrArrive(sim, r, s); }
                catch (ResetException) { throw; }
                catch (Exception e) { SrError(1, e); }
                return arrived ? kStYes : kStEa;
            }
            int RouteSocial(Sim sim, Route r, bool afterWalk)
            {
                long h;
                Route walk;
                int s = SrStart(sim, r, afterWalk, out h, out walk);
                if (s != kStWalk) return s;
                bool ok = true, done = false;
                try { if (walk != null) ok = RouteOrig(walk); done = true; }
                finally { if (!done) SaveHold.Drop(h); }
                return SrEnd(sim, r, h, ok);
            }
            int SrStart(Sim sim, Route r, bool afterWalk, out long h, out Route walk)
            {
                h = 0;
                walk = null;
                SrCase s = null;
                try { s = SrBegin(sim, r, afterWalk); }
                catch (ResetException) { throw; }
                catch (Exception e) { SrError(0, e); }
                if (s == null) return kStStuck;
                walk = s.Near;
                h = SaveHold.Put(s);
                return kStWalk;
            }
            int SrEnd(Sim sim, Route r, long h, bool ok)
            {
                SrCase s = SaveHold.Get<SrCase>(h);
                SaveHold.Drop(h);
                if (s == null) return kStEa;
                if (!ok)
                {
                    PatchCounters()[kSrStopped]++;  // cancelled or stopped on the way: the game's answer for the failed plan
                    return kStEa;
                }
                bool arrived = false;
                try { arrived = SrArrive(sim, r, s); }
                catch (ResetException) { throw; }
                catch (Exception e) { SrError(1, e); }
                return arrived ? kStYes : kStEa;
            }

            // unstuck (Unstuck.cs, docs/686 §18): every failed plan the rules above leave to the game is counted per
            // Sim and spot. A Sim found boxed in walks out through the objects (a real walk, walls count), its route is
            // planned again and walked when it now has a plan; anything else gets the game's answer.
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            int RouteStuck_v035(Route r)
            {
                Sim sim = OwnerSim;
                UnCase k = null;
                try { k = UnBegin(sim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { UnError(0, e); }
                if (k == null) return kStEa;
                bool walked = RouteOrig(k.Out);
                bool again = false;
                try { again = UnAfter(sim, r, k, walked); }
                catch (ResetException) { throw; }
                catch (Exception e) { UnError(1, e); }
                return again ? kStOrig : kStEa;
            }
            int RouteStuck(Route r)
            {
                long h;
                Route walk;
                int s = UnStart(r, out h, out walk);
                if (s != kStWalk) return s;
                bool walked = false, done = false;
                try { walked = RouteOrig(walk); done = true; }
                finally { if (!done) SaveHold.Drop(h); }
                return UnEnd(r, h, walked);
            }
            int UnStart(Route r, out long h, out Route walk)
            {
                h = 0;
                walk = null;
                UnCase k = null;
                try { k = UnBegin(OwnerSim, r); }
                catch (ResetException) { throw; }
                catch (Exception e) { UnError(0, e); }
                if (k == null) return kStEa;
                walk = k.Out;
                h = SaveHold.Put(k);
                return kStWalk;
            }
            int UnEnd(Route r, long h, bool walked)
            {
                UnCase k = SaveHold.Get<UnCase>(h);
                SaveHold.Drop(h);
                if (k == null) return kStEa;
                bool again = false;
                try { again = UnAfter(OwnerSim, r, k, walked); }
                catch (ResetException) { throw; }
                catch (Exception e) { UnError(1, e); }
                return again ? kStOrig : kStEa;
            }
        }

        // ---- out again: called after every Plan / Replan (RouteBackoff.cs); one count test when nobody is remembered ----

        // Save stack (review 2026-12-20): the faded snap out sleeps (FadeOut), so this frame holds game values only; BuOutPre reads the
        // remembered exit (BuExit, ours) and BuOutTail works with plain values.
        internal static RoutePlanResult BuAfterPlan(ScriptCore.Route route, int kind, RoutePlanResult r)
        {
            if (sRpTagOn && !r.Succeeded() && kind <= 1) r = RpTagPlan(route, r);  // reachplay (ReachPlay.cs, docs/733): a tag hunter's near place
            if (sUnRecs.Count != 0) UnPlanSeen(route, kind, r);  // unstuck (Unstuck.cs, docs/686 §18): a plan that leads away clears the Sim's count
            if (sBuExits.Count == 0 || sBuBusy) return r;
            try
            {
                Sim sim;
                Vector3 to, fwd, from;
                bool setFwd, found, fade, snapIn;
                int owner;
                if (!BuOutPre(route, kind, r, out sim, out to, out fwd, out from, out setFwd, out found, out fade, out owner, out snapIn)) return r;
                HhSnap(sim, to, fwd, setFwd, fade);  // faded when seen; a woohoosnap / pairsnap exit keeps its own timing
                BuOutTail(sim, owner, from, to, found, snapIn);
                r = kind == 0 ? route.Plan() : route.Replan();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sBuBusy = false; BuError(2, e); }
            finally { sBuBusy = false; }  // BuOutPre sets it before its probe plan; it was false on entry
            return r;
        }

        // The look at the remembered exit. True: the Sim is to be snapped out (sBuBusy is set, the caller clears it); false: the plan stands.
        static bool BuOutPre(ScriptCore.Route route, int kind, RoutePlanResult r, out Sim sim, out Vector3 to, out Vector3 fwd, out Vector3 from,
            out bool setFwd, out bool found, out bool fade, out int owner, out bool snapIn)
        {
            sim = null; to = fwd = from = default(Vector3); setFwd = found = fade = snapIn = false; owner = 0;
            IScriptProxy f = route.Follower;
            sim = f != null ? f.Target as Sim : null;
            BuExit x;
            if (sim == null || !sBuExits.TryGetValue(sim.ObjectId.Value, out x)) return false;
            int[] c = PatchCounters();
            ulong id = sim.ObjectId.Value;
            Posture p = sim.Posture;
            bool inPosture = p != null && p.Container != null && !ReferenceEquals(p.Container, sim);
            object ia = x.Ia != null ? x.Ia.Target : null;
            int look = BlockedUseCore.ExitLook(ia != null && ReferenceEquals(ia, sim.CurrentInteraction), inPosture, BuFlat(sim.Position, x.Slot), kBuLeftDist,
                SimClock.CurrentTicks - x.At, SimClock.ConvertToTicks(kBuExitMaxHours, TimeUnit.Hours));
            if (look == BlockedUseCore.kExitWait) return false;
            // A Sim that got up on the slot it was snapped onto goes back even when its plan succeeded, without the walk test: from a
            // half-played get-up that test answered "can walk" and left the Sim behind the wall (run prtb-apt-33603).
            bool up = x.Up && !inPosture;
            if (up && BuFlat(sim.Position, x.Slot) > kBuLeftDist)
            {
                if (BuFlat(sim.Position, x.Slot) > 2f || r.Succeeded()) { sBuExits.Remove(id); c[kBuWalkedOut]++; }  // else: still getting up next to the slot
                return false;
            }
            if (!up && (look == BlockedUseCore.kExitGone || r.Succeeded())) { sBuExits.Remove(id); c[kBuWalkedOut]++; return false; }
            if (kind > 1) return false;  // a plan from a point the caller named says nothing about where the Sim stands
            // Only on the Sim's own task: the snap out fades (a yield inside Plan) and moves the Sim. A plan made for it from
            // another task leaves the entry for the Sim's own next plan (review 1211 r2-clip #8).
            if (!HhSharedCore.OwnTask(Simulator.CurrentTask.Value, id)) return false;
            sBuBusy = true;
            Route probe = sim.CreateRoute();
            probe.DoRouteFail = false;
            bool probeOk = !up && BuValid(x.Origin) && probe.PlanToPoint(x.Origin).Succeeded();
            sBuExits.Remove(id);
            if (!BlockedUseCore.ExitSnap(false, true, probeOk)) { c[kBuWalkedOut]++; return false; }  // it can walk: the plan failed for its own reasons
            if (!BuOutSpot(sim, x, probe, out to, out fwd, out found)) return false;
            // the way out is a snap like any other: no Sim or crib there, the Sim's room and level, no lock, no privacy,
            // 2 m at most (the spot can be 6 m away after a clip walk). Else the game's answer (review 1211 r2-clip #6).
            int end = HhSnapEnd(sim, to, kBuSnapMax);
            if (!HhSharedCore.SnapOutOk(end, x.Owner == 0))
            {
                if (end == HhSharedCore.kEndSim) sBuExits[id] = x;  // a Sim stands there now: asked again at the Sim's next failed plan
                BuLine(BuWho(sim) + " " + sim.FullName + ": no snap out to " + BuAt(to) + " (" + kHhEndWhy[end] + "), the game's answer");
                return false;
            }
            from = sim.Position;
            setFwd = found && BuValid(fwd);
            owner = x.Owner;
            fade = owner == 0 && HhSnapSeen(sim, to);
            snapIn = x.Snap;
            if (snapIn && x.Obj != 0UL) MbFollow(sim, GameObject.GetObject(new ObjectGuid(x.Obj)) as GameObject, x.Slot);  // MakeBedBoth.cs
            return true;
        }

        // Where a let-on Sim goes back to: the spot it came from, or one near it when that is closed or another Sim stands on it.
        static bool BuOutSpot(Sim sim, BuExit x, Route probe, out Vector3 to, out Vector3 fwd, out bool found)
        {
            to = x.Origin; fwd = sim.ForwardVector; found = false;
            if (!BuValid(to) || !probe.IsPointRoutable(to) || BuSimAt(to, sim, sim.LotCurrent))
            {
                Vector3 fp, ff;
                if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(sim, new World.FindGoodLocationParams(BuValid(to) ? to : sim.Position), out fp, out ff)) { to = fp; fwd = ff; found = true; }
            }
            return BuValid(to);
        }

        // Called from the Sim.set_Posture hook (PosturePop.cs) while a Sim is remembered. A Sim that was snapped onto a
        // slot and now leaves the object (gets up) is put back at once: it does not stand behind the wall until its
        // next plan. Never sleeps (the game's setter runs on any task): a move that can be seen fades in at the new spot,
        // without the fade out of HhSnap. The entry stays: the next plan forgets it (BuOutPre).
        internal static void BuPostureSet(Sim sim, Posture was)
        {
            if (sBuBusy) return;
            try
            {
                BuExit x;
                if (!sBuExits.TryGetValue(sim.ObjectId.Value, out x) || !x.Snap) return;
                Posture p = sim.Posture;
                bool wasIn = was != null && was.Container != null && !ReferenceEquals(was.Container, sim);
                bool inNow = p != null && p.Container != null && !ReferenceEquals(p.Container, sim);
                if (!wasIn || inNow) return;
                // snapped 0 m (it stood on the slot already, runs prtb-ipbig-33605: dining chairs): nothing to go back to
                if (BuFlat(x.Origin, x.Slot) < 0.3f) { sBuExits.Remove(sim.ObjectId.Value); return; }
                x.Up = true;
                float d = BuFlat(sim.Position, x.Slot);
                BuLine(BuWho(sim) + " " + sim.FullName + ": got up " + d.ToString("0.00") + " m from its snap slot, at " + BuAt(sim.Position) + " room " + sim.RoomId);
                if (d > kBuLeftDist) return;  // the next plan looks again (BuOutPre)
                sBuBusy = true;
                try
                {
                    Route probe = sim.CreateRoute();
                    probe.DoRouteFail = false;
                    Vector3 to, fwd, from = sim.Position;
                    bool found;
                    if (!BuOutSpot(sim, x, probe, out to, out fwd, out found)) return;
                    // same end rules as BuOutPre; refused: the entry stays, the next plan asks again
                    int end = HhSnapEnd(sim, to, kBuSnapMax);
                    if (!HhSharedCore.SnapOutOk(end, x.Owner == 0))
                    {
                        BuLine(BuWho(sim) + " " + sim.FullName + ": no snap out to " + BuAt(to) + " (" + kHhEndWhy[end] + "), got up where it is");
                        return;
                    }
                    bool fade = x.Owner == 0 && HhSnapSeen(sim, to);
                    if (x.Obj != 0UL) MbFollow(sim, GameObject.GetObject(new ObjectGuid(x.Obj)) as GameObject, x.Slot);  // MakeBedBoth.cs
                    if (fade) sim.SetOpacity(0f, 0f);
                    HhSnap(sim, to, fwd, found && BuValid(fwd), false);
                    if (fade) sim.FadeIn();
                    BuOutTail(sim, x.Owner, from, to, found, true);
                }
                finally { sBuBusy = false; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BuError(2, e); }
        }

        static void BuOutTail(Sim sim, int owner, Vector3 from, Vector3 to, bool found, bool snapIn)
        {
            int[] c = PatchCounters();
            c[kBuSnapOut]++;
            if (found) c[kBuOutFound]++;
            if (owner != 0) WhsOut(sim, owner, from, to);  // woohoosnap / pairsnap (WooHooSnap.cs, docs/686 §20)
            BuLine(BuWho(sim) + " " + sim.FullName + ": snap out from " + BuAt(from) + " to " + BuAt(to) + (found ? " (a spot found near the one it came from)" : " (the spot it came from)")
                + ", came by " + (snapIn ? "snap" : "clip"));
        }

        // ---- check ----

        static string BuCounters()
        {
            int[] c = PatchCounters();
            string sites = "";
            for (int i = 0; i < sBuSiteErrors.Length; i++)
                if (sBuSiteErrors[i] > 0) sites += (sites.Length > 0 ? ", " : "") + kBuSites[i] + " " + sBuSiteErrors[i];
            return "blockeduse: failed slot plans " + c[kBuTries] + ", not this kind (a Sim blocks, portal locked, pet, object kind) " + c[kBuNotKind] + "; on: walked up " + c[kBuNear]
                + ", clip " + c[kBuClip] + ", snap in " + c[kBuSnapIn] + ", snap out " + c[kBuSnapOut] + " (to a found spot " + c[kBuOutFound] + "), walked out " + c[kBuWalkedOut]
                + "; kept: object out of reach " + c[kBuUnreachable] + ", no slot in range " + c[kBuNoSlot] + ", walk up stopped " + c[kBuNearStopped] + ", clip walk stopped " + c[kBuClipStopped]
                + ", cooling down " + c[kBuCooling] + ", exempt (household without blockedusehh) " + c[kBuExempt] + "; off: would " + c[kBuWould]
                + "; errors " + c[kBuErrors] + (sites.Length > 0 ? " (" + sites + "; last: " + sBuLastError + ")" : "") + "; remembered Sims " + sBuExits.Count + ", routes with slots " + sBuRecs.Count
                + "; " + GlMembers(sBuMissing) + (sBuLast.Length > 0 ? "; last: " + sBuLast : "");
        }

        // BlockedUseCheck run: the rules with controls (read-only). Bug case: an NPC's plan to a tub's slots answers "no
        // path" with a dresser as blocker; near the tub a plan through objects of 1.5 m is walked; with no such plan the
        // Sim is put on the slot 0.8 m away. result: the counters and the last line. lot: tubs, showers, toilets, sinks,
        // beds and seats of the selected Sim's lot whose routing slots the selected Sim cannot plan to now (read-only plans).
        public static object BlockedUseCheck(string what)
        {
            if (what == "result")
            {
                int[] k = PatchCounters();
                string line = "blockeduse result (switch " + (ShortcutOn("blockeduse") ? "on" : "off") + "): would " + kBuWould + "=" + k[kBuWould]
                    + ", fixed " + kBuSnapOut + "=" + k[kBuSnapOut] + ", fixed " + kBuSnapIn + "=" + k[kBuSnapIn] + ", fixed " + kBuClip + "=" + k[kBuClip]
                    + ", fixed " + kBuNear + "=" + k[kBuNear] + ", errors " + kBuErrors + "=" + k[kBuErrors] + ", found spot " + kBuOutFound + "=" + k[kBuOutFound]
                    + ", no slot " + kBuNoSlot + "=" + k[kBuNoSlot];
                DiagLine(line);
                return line + "; " + BuCounters();
            }
            if (what == "lot") return BuLot();
            if (what == "getup" || what == "cribprep" || what == "crib") return BuForce(what);  // BlockedUseForce.cs
            if (what != "run") return "blockeduse <run|result|lot|getup|cribprep|crib>";
            bool on = ShortcutOn("blockeduse"), hh = ShortcutOn("blockedusehh");
            const int G = BlockedUseCore.kGo;
            bool kind = BlockedUseCore.Kind(BlockedUseCore.kNoPath, false) && BlockedUseCore.Kind(BlockedUseCore.kNoDestination, false);
            float[] dist = { 2.5f, 0.8f, 0.3f }, dy = { 0f, 0f, 0f };
            bool[] usable = { true, true, false };
            int pick = BlockedUseCore.PickSlot(dist, dy, usable, 3, kBuSnapMax, kBuSnapMaxDy);
            bool clip = BlockedUseCore.Step(true, true, 1.5f, kBuClipMax, false, pick) == BlockedUseCore.kClip;
            bool snap = pick == 1 && BlockedUseCore.Step(true, false, 0f, kBuClipMax, false, pick) == BlockedUseCore.kSnap
                && BlockedUseCore.Step(true, true, 14f, kBuClipMax, false, pick) == BlockedUseCore.kSnap;
            bool outAgain = BlockedUseCore.ExitLook(false, false, 0.1f, kBuLeftDist, 10, 1000) == BlockedUseCore.kExitCheck && BlockedUseCore.ExitSnap(false, true, false);
            bool fixedNow = kind && clip && snap && outAgain && BlockedUseCore.Decide(true, false, on, hh) == G;
            bool ctlKind = !BlockedUseCore.Kind(BlockedUseCore.kNoPath, true) && !BlockedUseCore.Kind(18, false) && !BlockedUseCore.Kind(3, false) && !BlockedUseCore.Kind(BlockedUseCore.kSucceeded, false);
            bool ctlScope = BlockedUseCore.Decide(true, true, true, false) == BlockedUseCore.kExempt && BlockedUseCore.Decide(true, true, false, true) == G
                && BlockedUseCore.Decide(true, false, false, true) == BlockedUseCore.kWould && BlockedUseCore.Decide(true, true, false, false) == BlockedUseCore.kWould
                && BlockedUseCore.Decide(false, false, true, true) == BlockedUseCore.kNone;
            bool ctlNear = BlockedUseCore.NeedNear(true, true, false, 1f, kBuNearMax) && BlockedUseCore.NeedNear(true, false, true, 1f, kBuNearMax)
                && BlockedUseCore.NeedNear(true, true, true, 5f, kBuNearMax) && !BlockedUseCore.NeedNear(true, true, true, 2f, kBuNearMax);
            bool ctlKeep = BlockedUseCore.Step(false, true, 1f, kBuClipMax, false, 1) == BlockedUseCore.kKeep && BlockedUseCore.Step(true, false, 0f, kBuClipMax, false, -1) == BlockedUseCore.kKeep
                && BlockedUseCore.Step(true, true, 1f, kBuClipMax, true, -1) == BlockedUseCore.kKeep
                && BlockedUseCore.PickSlot(new float[] { 5f, 1f }, new float[] { 0f, 3f }, new bool[] { true, true }, 2, kBuSnapMax, kBuSnapMaxDy) == -1;
            bool ctlOut = BlockedUseCore.ExitLook(true, false, 0.1f, kBuLeftDist, 10, 1000) == BlockedUseCore.kExitWait && BlockedUseCore.ExitLook(false, true, 0.1f, kBuLeftDist, 10, 1000) == BlockedUseCore.kExitWait
                && BlockedUseCore.ExitLook(false, false, 2f, kBuLeftDist, 10, 1000) == BlockedUseCore.kExitGone && BlockedUseCore.ExitLook(false, false, 0.1f, kBuLeftDist, 2000, 1000) == BlockedUseCore.kExitGone
                && !BlockedUseCore.ExitSnap(true, true, false) && !BlockedUseCore.ExitSnap(false, false, false) && !BlockedUseCore.ExitSnap(false, true, true);
            bool ctlCool = BlockedUseCore.Cooling(100, 90, 20) && !BlockedUseCore.Cooling(100, 70, 20) && !BlockedUseCore.Cooling(100, 110, 20);
            bool controls = ctlKind && ctlScope && ctlNear && ctlKeep && ctlOut && ctlCool;
            return "blockeduse check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + "): a slot closed by furniture or a wall is used (clip, else snap, and out again)=" + fixedNow
                + "; control: a Sim as blocker, portal locked, aborted kept=" + ctlKind + ", scope per switch=" + ctlScope + ", walk up unless near in the room=" + ctlNear
                + ", other level, no slot, a Sim on the slot kept=" + ctlKeep + ", out only when done, standing, at the slot and unable to walk=" + ctlOut + ", cooldown=" + ctlCool
                + "; controls ok=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sBuMissing.Length == 0) + "; " + BuCounters();
        }

        static string BuLot()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sel.LotCurrent == null || sel.SimDescription == null) return "blockeduse lot: no selected Sim on a lot";
            System.Text.StringBuilder b = new System.Text.StringBuilder("blockeduse lot:");
            int objects = 0, closed = 0, slots = 0;
            foreach (GameObject o in sel.LotCurrent.GetObjects<GameObject>())
            {
                if (objects >= 60) break;
                string n = o.GetType().Name;
                if (!BuObjOk(o) || !(n.StartsWith("Bathtub") || n.StartsWith("Shower") || n.StartsWith("Toilet") || n.StartsWith("Sink") || n.StartsWith("Bed") || n.StartsWith("Chair") || n.StartsWith("Sofa"))) continue;
                Slot[] rs = o.GetRoutingSlots();
                if (rs == null || rs.Length == 0) continue;
                objects++;
                int bad = 0;
                string first = "";
                foreach (Slot s in rs)
                {
                    slots++;
                    Route t = sel.CreateRoute();
                    t.DoRouteFail = false;
                    RoutePlanResult pr = t.PlanToSlot(o, s);
                    if (pr.Succeeded()) continue;
                    bad++;
                    if (first.Length == 0) first = pr.mType + " blocker " + pr.mBlockerType;
                }
                if (bad == 0) continue;
                closed++;
                if (b.Length < 500) b.Append(" " + n + " 0x" + o.ObjectId.Value.ToString("X") + " at " + BuAt(o.Position) + " room " + o.RoomId + ": " + bad + " of " + rs.Length + " slots closed (" + first + ");");
            }
            return b.Append(" objects " + objects + ", slots " + slots + ", with a closed slot " + closed).ToString();
        }
    }
}
