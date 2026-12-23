using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petlock / petlockhh / petlocklog (docs/694; tunings kPetLock / kPetLockHh / kPetLockLog, all off; kPetLockHours 24).
    // An owned pet that cannot leave the spot it stands on (a puppy or kitten behind stairs: Stairs.IsAllowedThrough refuses
    // puppies, kittens, horses and wild animals; an elevator, a stall) fails every trip with DestinationPortalLocked, and
    // nothing remembers it: GoToLot / VisitCommunityLot have no failure memory, autonomyfailcooldown never counts a locked
    // plan (a privacy lock clears on its own), objfailmemo leaves Lot targets to the trip code. So each new trip plans
    // again (2-3 plans, 0.2-1 s of route worker each) and fails again (SV storm runs: 15-700 such plans a run, 2-5 pets).
    // Record: GoToLot.Run / VisitCommunityLot.Run / GoHome.Run (the trip hooks in Fixes.cs) of an owned pet returned false, a plan
    // in that Run failed DestinationPortalLocked (any plan: EA's route-failure step plans a short walk after it), it still stands on the same lot, level and room, and no door of its lot or
    // the target lot refuses it (CommonDoor.IsAllowedThrough: a door lock the player set is never part of the memo), unless it is
    // a puppy or kitten on an upper level or whose locked plan named stairs (stairs refuse it before any door; s1001a: Morgan
    // Alto, level 1, 13 locked plans; s1121: 3 puppies and a kitten in Central Park, 87 GoHome plans, docs/694 section 6). The memo
    // row is (pet; lot, level, room, age; the lot's portal cache version, which EA bumps on every lock change, privacy and
    // build / buy refresh) with the target lots that failed.
    // Refuse: a later trip of that pet to a remembered lot, or to any lot once 2 different lots failed from that spot (the
    // block is at the spot), ends at once (Run returns false, as EA's failed plans make it) for kPetLockHours, while the
    // row's spot and version still match; autonomy leaves those lot pairs out (ArmPairHook, Autonomy search only). The row
    // drops when the pet moves, ages up, the lot's portals change or the hours pass. No route, lock or door is changed.
    // Scope: petlock = NPC pets, petlockhh = household and selected pets; a player's order (UserDirected or higher) is never
    // refused. Strays, wild horses and NPC animals (no home lot) are left to strayleave / wildlotskip.
    // Counters 5240 locked trips recorded / 5241 trips refused / 5242 would refuse (switch off for that pet) / 5243
    // autonomy pairs left out / 5244 not recorded: a door refuses the pet / 5245 player's order or out of scope / 5246
    // errors / 5247 rows dropped (moved, aged, portals changed, expired) / 5248 spot-wide rows (2+ lots) / 5249 lines.
    // Check: PetLockCheck.
    public static partial class Fixes
    {
        sealed class PlkRow { public ulong Lot; public int Level, Room, Age, Version; public long Until; public List<ulong> Lots = new List<ulong>(); }
        sealed class PlkRun { public bool Locked; public string Blocker; public ulong BlockerId; }

        static readonly Dictionary<ulong, PlkRow> sPlkRows = new Dictionary<ulong, PlkRow>();
        static readonly Dictionary<ulong, PlkRun> sPlkRuns = new Dictionary<ulong, PlkRun>();
        static readonly LineCapCore sPlkCap = new LineCapCore(10, 60000, 300);
        const int kPlkMaxRows = 256;

        static void PlkLine(string s) { if (sPlkCap.Take(System.Environment.TickCount)) { PatchCounters()[5249]++; DiagLine("petlock: " + s); } }

        static bool PlkAny() { return ShortcutOn("petlock") || ShortcutOn("petlockhh") || ShortcutOn("petlocklog"); }

        // an owned pet (strays, wild horses and NPC animals have no home lot)
        static bool PlkPet(Sim s) { return s != null && s.SimDescription != null && s.SimDescription.IsPet && s.LotHome != null; }

        static long PlkSpan()
        {
            float h = Instantiator.kPetLockHours;
            return SimClock.ConvertToTicks(h > 0f && h <= 1000f ? h : 24f, TimeUnit.Hours);
        }

        // doors of a lot that refuse the pet (EA's own lock answer)
        static int PlkDoorsRefusing(Lot lot, Sim s)
        {
            if (lot == null || lot.IsWorldLot) return 0;
            int n = 0;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>()) if (d != null && !d.IsAllowedThrough(s)) n++;
            return n;
        }

        static bool PlkSameSpot(PlkRow r, Sim s, Lot cur, int version)
        {
            return cur != null && r.Lot == cur.LotId && r.Level == s.Level && r.Room == s.RoomId && r.Age == (int)s.SimDescription.Age && r.Version == version;
        }

        // the live row of a pet, or null (a stale row is dropped)
        static PlkRow PlkLive(Sim s, Lot cur)
        {
            PlkRow r;
            if (!sPlkRows.TryGetValue(s.ObjectId.Value, out r)) return null;
            if (SimClock.CurrentTicks < r.Until && PlkSameSpot(r, s, cur, cur.GetObjectCacheVersion<IPortalConnectionObject>())) return r;
            sPlkRows.Remove(s.ObjectId.Value);
            PatchCounters()[5247]++;
            return null;
        }

        static bool PlkStairs(ulong id) { return id != 0 && GameObject.GetObject(new ObjectGuid(id)) is Stairs; }

        static bool PlkCovers(PlkRow r, Lot target) { return r.Lots.Count >= 2 || r.Lots.Contains(target.LotId); }

        static string PlkWho(Sim s)
        {
            SimDescription d = s.SimDescription;
            return s.FullName + " (" + d.Species + " " + d.Age + (IsPlayerSim(s) ? ", household" : ", npc") + ")";
        }

        static string PlkLotName(Lot l) { return l == null ? "?" : "'" + l.Name + "'" + (l.IsCommunityLot ? " com" : " res"); }

        static bool sPlkQuit;  // the two tables are emptied at every world quit

        // the trip hooks (Fixes.cs GoToLotHook / VisitCommunityLotHook / GoHomeHook), before EA's Run: true = end the trip now
        static bool PlkBefore(Sim s, Lot target, InteractionInstance ia, string kind)
        {
            if (sPlkRows.Count == 0 && sPlkRuns.Count == 0 && !PlkAny()) return false;
            try
            {
                if (!PlkPet(s) || target == null) return false;
                Lot cur = s.LotCurrent;
                if (cur == null || cur == target) return false;
                if (!PlkAny()) { sPlkRows.Clear(); sPlkRuns.Clear(); return false; }
                PlkRow r = sPlkRows.Count > 0 ? PlkLive(s, cur) : null;
                if (r != null && PlkCovers(r, target))
                {
                    int[] c = PatchCounters();
                    if (ia.GetPriority().Level >= InteractionPriorityLevel.UserDirected) { c[5245]++; }
                    else if (ShlScope(s, ShortcutOn("petlockhh")) && (ShortcutOn("petlock") || IsPlayerSim(s)))
                    {
                        c[5241]++;
                        if (ShortcutOn("petlocklog")) PlkLine("refused " + PlkWho(s) + " " + kind + " to " + PlkLotName(target) + " from " + PlkLotName(cur)
                            + " level " + s.Level + " room " + s.RoomId + " (" + r.Lots.Count + " lots failed there)");
                        return true;
                    }
                    else c[5242]++;
                }
                if (!sPlkQuit) { sPlkQuit = true; Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sPlkRows.Clear(); sPlkRuns.Clear(); }; }  // locked ways of the game played before; an earlier save has an earlier clock
                PlkRun run;
                if (!sPlkRuns.TryGetValue(s.ObjectId.Value, out run)) { run = new PlkRun(); sPlkRuns[s.ObjectId.Value] = run; }
                run.Locked = false; run.Blocker = null; run.BlockerId = 0;
                return false;
            }
            catch (Exception) { PatchCounters()[5246]++; return false; }
        }

        // RouteFailLog.RflPlan, every plan of a Sim follower: notes a locked plan of a tracked trip
        static void PlkPlan(Sim s, bool ok, RoutePlanResult res)
        {
            if (sPlkRuns.Count == 0) return;
            PlkRun run;
            if (!sPlkRuns.TryGetValue(s.ObjectId.Value, out run)) return;
            if (ok || res.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return;
            run.Locked = true;  // any locked plan of the trip (EA's route-failure step plans a short walk after it, which may succeed)
            run.Blocker = res.mBlockerType + (res.mBlockerObjectId != 0 ? " " + RflBlocker(res.mBlockerObjectId) : "");
            run.BlockerId = res.mBlockerObjectId;
        }

        // the trip hooks, after EA's Run
        static void PlkAfter(Sim s, Lot target, bool result, Lot from, string kind)
        {
            PlkRun run;
            if (s == null || sPlkRuns.Count == 0 || !sPlkRuns.TryGetValue(s.ObjectId.Value, out run)) return;
            sPlkRuns.Remove(s.ObjectId.Value);
            if (result || !run.Locked) return;
            int[] c = PatchCounters();
            try
            {
                Lot cur = s.LotCurrent;
                if (cur == null || cur != from || s.HasBeenDestroyed) return;
                int doors = PlkDoorsRefusing(cur, s), tdoors = PlkDoorsRefusing(target, s);
                bool log = ShortcutOn("petlocklog");
                string where = PlkWho(s) + " " + kind + " to " + PlkLotName(target) + " from " + PlkLotName(cur) + (cur == s.LotHome ? " (home)" : "")
                    + " level " + s.Level + " room " + s.RoomId + (s.IsOutside ? " outside" : " inside") + " at " + V(s.Position)
                    + ", doors refusing it here " + doors + ", there " + tdoors + ", blocker " + run.Blocker;
                // a puppy or kitten on an upper level, or whose locked plan named stairs (a level-0 spot ringed by outdoor stairs):
                // Stairs.IsAllowedThrough refuses it whatever the doors say, so a door lock on the lot is not what holds it (the row
                // still drops at any lock change: the portal version)
                bool upstairs = (s.SimDescription.IsPuppy || s.SimDescription.IsKitten) && (s.Level > 0 || PlkStairs(run.BlockerId));
                if (!upstairs && (doors > 0 || tdoors > 0)) { c[5244]++; if (log) PlkLine("not recorded (a door lock) " + where); return; }
                int version = cur.GetObjectCacheVersion<IPortalConnectionObject>();
                PlkRow r = PlkLive(s, cur);
                if (r == null)
                {
                    if (sPlkRows.Count >= kPlkMaxRows) sPlkRows.Clear();
                    r = new PlkRow();
                    r.Lot = cur.LotId; r.Level = s.Level; r.Room = s.RoomId; r.Age = (int)s.SimDescription.Age; r.Version = version;
                    sPlkRows[s.ObjectId.Value] = r;
                }
                r.Until = SimClock.CurrentTicks + PlkSpan();
                if (!r.Lots.Contains(target.LotId)) { r.Lots.Add(target.LotId); if (r.Lots.Count == 2) c[5248]++; }
                c[5240]++;
                if (log) PlkLine("recorded " + where + " (" + r.Lots.Count + " lots failed from this spot)");
            }
            catch (Exception) { c[5246]++; }
        }

        // ArmPairHook (AutRoomMemo.cs), before EA scores an autonomy pair: true = leave the pair out
        static bool PlkRefusePair(Autonomy a, InteractionObjectPair iop)
        {
            if (sPlkRows.Count == 0) return false;
            try
            {
                if (a == null || iop == null || a.CurrentSearchType != AutonomySearchType.Autonomy) return false;
                Sim s = a.Actor;
                Lot target = iop.Target as Lot;
                if (target == null || s == null || !PlkPet(s)) return false;
                Lot cur = s.LotCurrent;
                if (cur == null || cur == target) return false;
                PlkRow r = PlkLive(s, cur);
                if (r == null || !PlkCovers(r, target)) return false;
                if (!ShlScope(s, ShortcutOn("petlockhh")) || !(ShortcutOn("petlock") || IsPlayerSim(s))) return false;
                PatchCounters()[5243]++;
                return true;
            }
            catch (Exception) { PatchCounters()[5246]++; return false; }
        }

        public static string PetLockCheck(string what)
        {
            int[] c = PatchCounters();
            return "petlock (npc " + (ShortcutOn("petlock") ? "on" : "off") + ", household " + (ShortcutOn("petlockhh") ? "on" : "off") + ", log "
                + (ShortcutOn("petlocklog") ? "on" : "off") + "): locked trips recorded " + c[5240] + ", refused " + c[5241] + ", would refuse " + c[5242]
                + ", autonomy pairs left out " + c[5243] + ", not recorded (door lock) " + c[5244] + ", order / out of scope " + c[5245]
                + ", errors " + c[5246] + ", rows dropped " + c[5247] + ", spot-wide rows " + c[5248] + ", lines " + c[5249] + ", rows now " + sPlkRows.Count;
        }
    }
}
