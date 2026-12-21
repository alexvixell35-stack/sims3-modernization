using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // simblockmemo / simblockmemohh (docs/977 §2) and replanmemo / replanmemohh (docs/977 §7), default off. Failed replans that
    // cannot give a new answer.
    //
    // [verified, decompiled ObstacleEncounteredRouteInterruptAction / DestinationObstructedRouteInterruptAction] A walking
    // Sim that stops for a Sim runs the game's stand-and-wait with "blocked by people" set on its route and, while the plan
    // stays failed, replans that route at the top of every wait cycle (one wait animation, about 3.7 sim-min), up to 50
    // sim-min; PerformAction's forced first replan asks the same route again each time the wait starts over. [measured,
    // routefaillog lines in 558 run logs, docs/977 §1] failed household replans that were the same route asking again with
    // the same result, the same blocker and the walker, the blocker and the goal in the same place to 0.1 m: blocker a Sim
    // 3944 of 6009 (101 s of sim-thread planning), no blocker named 12250 of 17987 (209 s), an object 690 of 2298 (15 s).
    //
    // Fix, in the Replan hook (RouteBackoff.cs ReplanHook), rules in SimBlockMemoCore: a Replan of a route that still holds
    // the failure of its last real plan returns that failure without planning when nothing it reads has changed: the scene
    // (the walker, the goal and every Sim within kSceneRadiusM of either, to 5 cm), the route signature (every route option,
    // the destination point and object, the ignore list) and the world near the walker or the goal (no object placed or
    // removed, no door lock or door rule changed, no build/buy edit: SbmWorld* below, fed by the World events and by the
    // existing DoorGen.cs and EnvBcProbes.cs ElHooks swaps). At most kSimBlockMemoMaxSkips answers in a row and within
    // kSimBlockMemoMaxAgeMin of the real plan. The route is not touched (it already holds that result), so every caller takes
    // the branch it took last time. Any success, any Plan of the route and any changed signature forget or skip the memo.
    //
    // Scope (HhSharedCore.Scope, each switch alone): routes with "blocked by people" set use simblockmemo (NPC walkers) /
    // simblockmemohh (household and selected walkers); every other failed route uses replanmemo / replanmemohh. Off: counts
    // what it would answer. Counters 6540-6549 (people-blocked), 6564-6579 (the rest and the world change log).
    public static partial class Fixes
    {
        const int kSbmAsks = 6540, kSbmRemembered = 6541, kSbmAnswered = 6542, kSbmWould = 6543, kSbmMsSaved = 6544, kSbmCapped = 6545,
            kSbmChanged = 6546, kSbmErrors = 6547, kSbmExempt = 6548, kSbmOld = 6549;
        const int kRmAsks = 6564, kRmRemembered = 6565, kRmAnswered = 6566, kRmWould = 6567, kRmMsSaved = 6568, kRmCapped = 6569,
            kRmChanged = 6570, kRmWorld = 6571, kSbmWorld = 6572, kRmExempt = 6573, kRmOld = 6574, kRmForced = 6575, kRmForcedWould = 6576,
            kRmChangesLogged = 6577, kRmErrors = 6578;

        static readonly Dictionary<ulong, SimBlockMemoCore.Entry> sSbm = new Dictionary<ulong, SimBlockMemoCore.Entry>();
        static readonly Dictionary<ulong, DateAndTime> sSbmAt = new Dictionary<ulong, DateAndTime>();
        static readonly SimBlockMemoCore.Changes sSbmWorld = new SimBlockMemoCore.Changes();
        static bool sSbmSubscribed;
        static object sSbmForced;  // StandWait.cs PerformHook: the route whose forced first replan may come next
        static Sims3.SimIFace.Route.RouteOption[] sSbmOpts;
        static Sims3.SimIFace.Route.RouteOption2[] sSbmOpts2;
        static FieldInfo sSbmDestObj, sSbmDestPoint, sSbmDestInvalid;
        static EventHandler sSbmPlaced, sSbmGone, sSbmReset, sSbmQuit;

        static long SbmScene(Sims3.Gameplay.Actors.Sim sim, Vector3 goal)
        {
            long h = 0;
            unchecked
            {
                Vector3 p = sim.Position;
                h += SimBlockMemoCore.Mix(sim.ObjectId.Value, p.x, p.y, p.z);
                if (goal != Vector3.Invalid) h += SimBlockMemoCore.Mix(1UL, goal.x, goal.y, goal.z);
                foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>(p, SimBlockMemoCore.kSceneRadiusM))
                    if (s != sim) { Vector3 q = s.Position; h += SimBlockMemoCore.Mix(s.ObjectId.Value, q.x, q.y, q.z); }
                if (goal != Vector3.Invalid)
                    foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>(goal, SimBlockMemoCore.kSceneRadiusM))
                        if (s != sim) { Vector3 q = s.Position; h += SimBlockMemoCore.Mix(s.ObjectId.Value ^ 0x5555UL, q.x, q.y, q.z); }
            }
            return h;
        }

        // Every route option bit, the destination fields AddDestination writes, and the ignore list: a caller that changed
        // the route between two Replans gets a real plan.
        static long SbmSig(ScriptCore.Route r)
        {
            if (sSbmOpts == null)
            {
                sSbmOpts = (Sims3.SimIFace.Route.RouteOption[])Enum.GetValues(typeof(Sims3.SimIFace.Route.RouteOption));
                sSbmOpts2 = (Sims3.SimIFace.Route.RouteOption2[])Enum.GetValues(typeof(Sims3.SimIFace.Route.RouteOption2));
                const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
                sSbmDestObj = typeof(ScriptCore.Route).GetField("mDestObjId", f);
                sSbmDestPoint = typeof(ScriptCore.Route).GetField("mDestinationPoint", f);
                sSbmDestInvalid = typeof(ScriptCore.Route).GetField("mbDestObjInvalid", f);
            }
            long h = 17;
            ulong bits = 0, bits2 = 0;
            foreach (Sims3.SimIFace.Route.RouteOption o in sSbmOpts) if (o != 0 && r.GetOption(o)) bits |= (ulong)o;
            foreach (Sims3.SimIFace.Route.RouteOption2 o in sSbmOpts2) if (o != 0 && r.GetOption2(o)) bits2 |= (ulong)o;
            h = SimBlockMemoCore.Step(h, (long)bits);
            h = SimBlockMemoCore.Step(h, (long)bits2);
            if (sSbmDestObj != null) h = SimBlockMemoCore.Step(h, (long)((ObjectGuid)sSbmDestObj.GetValue(r)).Value);
            if (sSbmDestPoint != null) { Vector3 d = (Vector3)sSbmDestPoint.GetValue(r); h = SimBlockMemoCore.Step(h, SimBlockMemoCore.Mix(2UL, d.x, d.y, d.z)); }
            if (sSbmDestInvalid != null) h = SimBlockMemoCore.Step(h, (bool)sSbmDestInvalid.GetValue(r) ? 1 : 0);
            ObjectGuid[] ign = r.GetObjectsToIgnoreForRoute();
            if (ign != null) foreach (ObjectGuid g in ign) h = SimBlockMemoCore.Step(h, (long)g.Value);
            return h;
        }

        static bool SbmWorldNear(SimBlockMemoCore.Entry e, Sims3.Gameplay.Actors.Sim sim, Vector3 goal)
        {
            Vector3 p = sim.Position;
            bool g = goal != Vector3.Invalid;
            return sSbmWorld.Near(e.Epoch, p.x, p.z, g, g ? goal.x : 0f, g ? goal.z : 0f, SimBlockMemoCore.kSceneRadiusM);
        }

        static Sims3.Gameplay.Actors.Sim SbmSim(ScriptCore.Route r)
        {
            IScriptProxy f = r.Follower;
            return f != null ? f.Target as Sims3.Gameplay.Actors.Sim : null;
        }

        // Before the real Replan. True = answered (res = the route's own failed result, nothing planned).
        static bool SbmAnswer(ScriptCore.Route r, out RoutePlanResult res)
        {
            res = default(RoutePlanResult);
            if (sSbm.Count == 0 || Sims3.Gameplay.Core.LotManager.sIsBuildBuyModeOn) return false;  // build/buy open: always plan
            int[] c = PatchCounters();
            bool people = false;
            try
            {
                Sims3.Gameplay.Actors.Sim sim = SbmSim(r);
                SimBlockMemoCore.Entry e;
                if (sim == null || !sSbm.TryGetValue(sim.ObjectId.Value, out e)) return false;
                RoutePlanResult cur = r.PlanResult;
                if (!object.ReferenceEquals(e.Route, r) || cur.Succeeded()) return false;
                people = r.GetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople);
                bool forced = object.ReferenceEquals(sSbmForced, r);
                c[people ? kSbmAsks : kRmAsks]++;
                DateAndTime at;
                float age = sSbmAt.TryGetValue(sim.ObjectId.Value, out at) ? SimClock.ElapsedTime(TimeUnit.Minutes, at) : float.NaN;
                Vector3 goal = r.GetApproximateOriginalDestination();
                bool world = e.Epoch != sSbmWorld.Epoch && SbmWorldNear(e, sim, goal);
                int d = SimBlockMemoCore.Decide(e, r, people, true, (int)cur.mType, cur.mBlockerObjectId, SbmScene(sim, goal), SbmSig(r), world,
                    age, Instantiator.kSimBlockMemoMaxSkips, Instantiator.kSimBlockMemoMaxAgeMin);
                if (d == SimBlockMemoCore.kChanged) { c[people ? kSbmChanged : kRmChanged]++; return false; }
                if (d == SimBlockMemoCore.kWorld) { c[people ? kSbmWorld : kRmWorld]++; return false; }
                if (d == SimBlockMemoCore.kCapped) { c[people ? kSbmCapped : kRmCapped]++; return false; }
                if (d == SimBlockMemoCore.kOld) { c[people ? kSbmOld : kRmOld]++; return false; }
                if (d != SimBlockMemoCore.kAnswer) return false;
                int s = people ? HhSharedCore.Scope(true, true, IsPlayerSim(sim), ShortcutOn("simblockmemo"), ShortcutOn("simblockmemohh"))
                    : HhSharedCore.Scope(true, true, IsPlayerSim(sim), ShortcutOn("replanmemo"), ShortcutOn("replanmemohh"));
                if (s == HhSharedCore.kExempt) { c[people ? kSbmExempt : kRmExempt]++; return false; }
                e.Skips++;  // compare mode keeps the cap too, so "would" counts the same asks as the on arm
                if (s != HhSharedCore.kGo) { c[people ? kSbmWould : kRmWould]++; if (forced) c[kRmForcedWould]++; return false; }
                c[people ? kSbmAnswered : kRmAnswered]++;
                c[people ? kSbmMsSaved : kRmMsSaved] += e.Ms;
                if (forced) c[kRmForced]++;
                res = cur;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[people ? kSbmErrors : kRmErrors]++; return false; }  // on any doubt the route plans as usual
        }

        static void SbmForget(ScriptCore.Route r)
        {
            try
            {
                Sims3.Gameplay.Actors.Sim sim = SbmSim(r);
                SimBlockMemoCore.Entry e;
                if (sim != null && sSbm.TryGetValue(sim.ObjectId.Value, out e) && object.ReferenceEquals(e.Route, r)) { sSbm.Remove(sim.ObjectId.Value); sSbmAt.Remove(sim.ObjectId.Value); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSbmErrors]++; }
        }

        // After every real Replan of a Sim's route: remember a failure, forget a success.
        static void SbmNote(ScriptCore.Route r, RoutePlanResult res, uint t0)
        {
            bool people = false;
            try
            {
                Sims3.Gameplay.Actors.Sim sim = SbmSim(r);
                if (sim == null) return;
                ulong id = sim.ObjectId.Value;
                if (res.Succeeded())
                {
                    if (sSbm.Count > 0) { sSbm.Remove(id); sSbmAt.Remove(id); }
                    return;
                }
                if (!sSbmSubscribed) SbmSubscribe();
                people = r.GetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople);
                if (sSbm.Count > 128) { sSbm.Clear(); sSbmAt.Clear(); }  // bound: entries of Sims that left (one per Sim at most)
                SimBlockMemoCore.Entry e;
                sSbm.TryGetValue(id, out e);
                int ms = unchecked((int)((SrcNowUs() - t0) / 1000));
                e = SimBlockMemoCore.Note(e, r, people, true, (int)res.mType, res.mBlockerObjectId, SbmScene(sim, r.GetApproximateOriginalDestination()),
                    SbmSig(r), sSbmWorld.Epoch, ms);
                sSbm[id] = e;
                sSbmAt[id] = SimClock.CurrentTime();
                PatchCounters()[people ? kSbmRemembered : kRmRemembered]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[people ? kSbmErrors : kRmErrors]++; }
        }

        // ---- the world change log ----

        static void SbmChangeAt(Vector3 p) { sSbmWorld.At(p.x, p.z); PatchCounters()[kRmChangesLogged]++; }
        static void SbmChangeAnywhere() { sSbmWorld.Anywhere(); PatchCounters()[kRmChangesLogged]++; }

        // an object (not a Sim: Sims are in the scene hash) placed in or about to leave the world
        static void SbmChangeObject(ulong id)
        {
            if (sSbm.Count == 0) return;  // nothing remembered: nothing to drop (the log is read only against entries)
            try
            {
                GameObject o = GameObject.GetObject(new ObjectGuid(id));
                if (o is Sims3.Gameplay.Actors.Sim) return;
                if (o == null) SbmChangeAnywhere(); else SbmChangeAt(o.Position);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRmErrors]++; SbmChangeAnywhere(); }
        }

        // DoorGen.cs: a door's lock, owners or rule changed (door known: its place; else anywhere)
        static void SbmChangeDoor(object door)
        {
            if (sSbm.Count == 0) return;
            try { GameObject g = door as GameObject; if (g != null) SbmChangeAt(g.Position); else SbmChangeAnywhere(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRmErrors]++; SbmChangeAnywhere(); }
        }

        static void SbmSubscribe()
        {
            if (sSbmPlaced == null) { sSbmPlaced = SbmPlaced; sSbmGone = SbmGone; sSbmReset = SbmReset; sSbmQuit = SbmQuit; }
            World.OnObjectPlacedInLotEventHandler -= sSbmPlaced; World.OnObjectPlacedInLotEventHandler += sSbmPlaced;
            World.OnObjectPendingDestructionEventHandler -= sSbmGone; World.OnObjectPendingDestructionEventHandler += sSbmGone;
            World.OnLotAddedEventHandler -= sSbmReset; World.OnLotAddedEventHandler += sSbmReset;
            World.OnLotRemovedEventHandler -= sSbmReset; World.OnLotRemovedEventHandler += sSbmReset;
            World.OnLotBoundsChangedEventHandler -= sSbmReset; World.OnLotBoundsChangedEventHandler += sSbmReset;
            World.OnLotTypeChangedEventHandler -= sSbmReset; World.OnLotTypeChangedEventHandler += sSbmReset;
            World.OnWorldQuitEventHandler -= sSbmQuit; World.OnWorldQuitEventHandler += sSbmQuit;
            sSbmSubscribed = true;
        }

        static void SbmPlaced(object sender, EventArgs e)
        {
            World.OnObjectPlacedInLotEventArgs a = e as World.OnObjectPlacedInLotEventArgs;
            if (a != null) SbmChangeObject(a.ObjectId.Value); else SbmChangeAnywhere();
        }
        static void SbmGone(object sender, EventArgs e)
        {
            World.OnObjectPendingDestructionEventArgs a = e as World.OnObjectPendingDestructionEventArgs;
            if (a != null) SbmChangeObject(a.ObjectId.Value); else SbmChangeAnywhere();
        }
        static void SbmReset(object sender, EventArgs e) { SbmChangeAnywhere(); }
        static void SbmQuit(object sender, EventArgs e) { sSbm.Clear(); sSbmAt.Clear(); SbmChangeAnywhere(); sSbmSubscribed = false; }

        // SimBlockMemoCheck run|result (docs/977 §2, §7): one line per switch pair; result also writes them to the log
        // (queue logRequire reads ts3native.log). would = answer seen with the switch off (EA planned), fixed = answered.
        public static object SimBlockMemoCheck(string what)
        {
            int[] c = PatchCounters();
            string a = "simblockmemo result (switch " + (ShortcutOn("simblockmemo") ? "on" : "off") + "): would " + kSbmWould + "=" + c[kSbmWould]
                + ", fixed " + kSbmAnswered + "=" + c[kSbmAnswered] + ", errors " + kSbmErrors + "=" + c[kSbmErrors] + ", exempt " + kSbmExempt + "=" + c[kSbmExempt]
                + ", asks " + kSbmAsks + "=" + c[kSbmAsks] + ", remembered " + kSbmRemembered + "=" + c[kSbmRemembered] + "; hh " + (ShortcutOn("simblockmemohh") ? "on" : "off");
            string b = "replanmemo result (switch " + (ShortcutOn("replanmemo") ? "on" : "off") + "): would " + kRmWould + "=" + c[kRmWould]
                + ", fixed " + kRmAnswered + "=" + c[kRmAnswered] + ", errors " + kRmErrors + "=" + c[kRmErrors] + ", exempt " + kRmExempt + "=" + c[kRmExempt]
                + ", asks " + kRmAsks + "=" + c[kRmAsks] + ", remembered " + kRmRemembered + "=" + c[kRmRemembered] + "; hh " + (ShortcutOn("replanmemohh") ? "on" : "off");
            if (what == "result") { DiagLine(a); DiagLine(b); return a + " | " + b; }
            if (what != "run") return "simblockmemo <run|result>";
            return a + " | " + b;
        }
    }
}
