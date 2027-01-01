using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12734, four switches, all ON by default. No tuning change, nothing new in a save.
    // gohomeindoor (our own fault): the unseen trip home (gohome, GoHomeHook) put a townie at a random spot in the garden. EA's own trip ends by the front door, in the
    //   room behind it (Lot.PlanRouteIntoLot). Now the spot is looked for there. Only trips that were unseen before; no door, no room or no spot = the garden as before.
    // spotwait (our own fault): the town may run one costly spot check a tick. Who came second got no verdict, and that was read as "no good spot". Now the Sim waits a
    //   tick in its own task and asks again. The limit of one check a tick stays.
    // burntchairout (EA): a high chair or crib that burnt is still "empty", so a child is put in; taking it out is refused because the thing is burnt.
    // storybedfree (EA): a child stayed for two days in "listen to a story" after the reader had gone. Cause not known: the script stack goes to the log, then the child is let go.
    public static partial class Fixes
    {
        // gohomeindoor: trips that ended in the garden (off) / indoors (on) / errors / a kept spot used again / searches / ms in them / no front door room / no spot there / seen while it waited
        const int kHmsIn = 124240;
        // spotwait: trips refused for want of a check (off) / spots found after a wait (on) / errors / ticks waited / given up after all waits / seen while it waited
        const int kHmsWait = 124250;
        // burntchairout: burnt chairs and cribs in the way (off) / set right (on) / errors / children that may be taken out / burnt ones not offered
        const int kHmsBurnt = 124260;
        // storybedfree: children who would be let go (off) / let go (on) / errors / by an exit reason / by a reset
        const int kHmsStory = 124270;

        static void ApplyBurntChairOut()
        {
            Type[] test = new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            Type chair = HmsHoldDef(typeof(HighChairBase)), crib = HmsHoldDef(typeof(Crib));
            if (chair == null || crib == null) AppliedLog().Add("burntchairout: not found: Hold.Definition of HighChairBase or Crib");
            if (chair != null) Patch(chair, "Test", test, typeof(HmsChairHoldHook), "TestHook", "TestOrig");
            if (crib != null) Patch(crib, "Test", test, typeof(HmsCribHoldHook), "TestHook", "TestOrig");
            Patch(typeof(HighChairBase), "IsEmpty", Type.EmptyTypes, typeof(HmsChairEmptyHook), "EmptyHook", "EmptyOrig");
            Patch(typeof(Crib), "IsEmpty", Type.EmptyTypes, typeof(HmsCribEmptyHook), "EmptyHook", "EmptyOrig");
        }

        static Type HmsHoldDef(Type t)
        {
            Type hold = t.GetNestedType("Hold", BindingFlags.Public | BindingFlags.NonPublic);
            return hold == null ? null : hold.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        // every world load (from UfTpCleanupWorldLoad, sim thread)
        static void HomeSpotsWorldLoad()
        {
            sHmsHouses.Clear();
            sHmsStories.Clear();
            if (AlarmManager.Global == null) return;
            if (sHmsAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sHmsAlarm);
            sHmsAlarm = AlarmManager.Global.AddAlarmRepeating(10f, TimeUnit.Minutes, delegate { try { HmsStoryPass(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kHmsStory + 2]++; } },
                10f, TimeUnit.Minutes, "Ts3Fixes.HomeSpots", AlarmType.NeverPersisted, null);
        }

        // ---- spotwait and the way into gohomeindoor ----

        const int kHmsWaits = 10;       // ticks a trip waits for its turn
        static ulong sHmsMiss;          // the task whose last question found the town's check of this tick used up (SpvPreH); 0 = none

        static bool SafeSpot(Sim sim, Lot lot, Vector3 near, out Vector3 pos, out Vector3 fwd, string who, bool asyncOk)
        {
            bool home = who == "gohome";
            if (home)
            {
                int r = HmsIndoor(sim, lot, out pos, out fwd);
                if (r != 0) return r > 0;
            }
            // "No spot" may also mean that he came into view during a wait of the first search: RunHook asks for a second one all the same (GhSecondSpot)
            pos = fwd = Vector3.Invalid;
            if (who == "gohomespot2" && !HmsUnseen(sim, lot.Position)) return false;
            ulong task = Simulator.CurrentTask.Value;
            int left = kHmsWaits;
            while (true)
            {
                sHmsMiss = 0;
                if (SafeSpot_v037(sim, lot, near, out pos, out fwd, who, asyncOk))
                {
                    if (left < kHmsWaits) PatchCounters()[kHmsWait + 1]++;
                    if ((home || who == "gohomespot2") && !ShortcutOn("gohomeindoor") && HmsRoom(pos) == 0) PatchCounters()[kHmsIn]++;
                    return true;
                }
                // set by the last question of this very search: nothing ran in between, a search without a check does not sleep
                if (sHmsMiss == 0 || sHmsMiss != task) return false;
                if (!ShortcutOn("spotwait")) { PatchCounters()[kHmsWait]++; return false; }
                left = HmsTurn(sim, near, left);
                if (left < 0) return false;
            }
        }

        // Sleeps until the check of a tick is free. Waits left, -1 = may not wait or waited long enough, -2 = gone or in view by now.
        static int HmsTurn(Sim sim, Vector3 near, int left)
        {
            if (sim == null || !ShortcutOn("spotwait") || Simulator.CurrentTask != sim.ObjectId || !MayYield()) return -1;
            while (left > 0)
            {
                left--;
                PatchCounters()[kHmsWait + 3]++;
                Simulator.Sleep(1u);
                if (!HmsUnseen(sim, near)) { PatchCounters()[kHmsWait + 5]++; return -2; }
                if (SimClock.CurrentTicks != sSpotCheckTick || sSpotChecks < kMaxSpotChecksPerTick) return left;
            }
            PatchCounters()[kHmsWait + 4]++;
            return -1;
        }

        static bool HmsUnseen(Sim sim, Vector3 near) { return !sim.HasBeenDestroyed && sim.InWorld && TownieUnseen(sim, null) && FarFromViewers(near); }

        // ---- gohomeindoor ----

        // One house for a day: the floor spot behind its front door and up to 8 places near it that passed the check.
        sealed class HmsHouse
        {
            public long Made, NoneUntil;
            public ulong Home;
            public Vector3 At, Door;
            public int Room;  // 0 = no front door with a room behind it
            public sbyte Level;
            public readonly List<Vector3> Spots = new List<Vector3>(), Fwds = new List<Vector3>();
        }
        static readonly Dictionary<ulong, HmsHouse> sHmsHouses = new Dictionary<ulong, HmsHouse>();
        const float kHmsRadius = 8f, kHmsApart2 = 0.36f;  // m from the door; people nearer than 0.6 m stand on the spot

        // The room id of a point, 0 = outdoors.
        static int HmsRoom(Vector3 p)
        {
            LotLocation l = LotLocation.Invalid;
            World.GetLotLocation(p, ref l);
            return LotManager.RoomIdIsOutside(l.mRoom) ? 0 : l.mRoom;
        }

        // 1 = a spot indoors, 0 = none (the garden as before), -1 = he or the house came into view while he waited (EA's own trip)
        static int HmsIndoor(Sim sim, Lot lot, out Vector3 pos, out Vector3 fwd)
        {
            pos = fwd = Vector3.Invalid;
            if (!ShortcutOn("gohomeindoor") || sim == null || sim.IsPet || lot == null || lot.IsWorldLot || lot.IsHouseboatLot() || lot.BuildableShells.Length > 0) return 0;
            int left = kHmsWaits;
            for (int round = 0; round < 3 + kHmsWaits; round++)
            {
                int got = HmsPick(sim, lot, out pos, out fwd);
                if (got == 0) return 0;
                int v = HmsAsk(sim, lot, pos);  // may sleep on its job
                if (!HmsUnseen(sim, lot.Position)) { PatchCounters()[kHmsIn + 8]++; return -1; }
                if (v == kSpvNone)
                {
                    if (sHmsMiss == 0 || sHmsMiss != Simulator.CurrentTask.Value) return 0;
                    left = HmsTurn(sim, lot.Position, left);
                    if (left == -2) return -1;
                    if (left < 0) return 0;
                    continue;
                }
                if (v != kSpvTrue)  // he could not leave from there
                {
                    if (got == 1) HmsDrop(lot, pos); else HmsNone(lot);
                    return 0;
                }
                if (HmsTaken(lot, pos, sim)) continue;  // somebody came home while he waited
                if (got == 1) PatchCounters()[kHmsIn + 3]++; else HmsKeep(lot, pos, fwd);
                if (left < kHmsWaits) PatchCounters()[kHmsWait + 1]++;
                PatchCounters()[kHmsIn + 1]++;
                return 1;
            }
            return 0;
        }

        // The same check as for every other spot, cached per half metre for a day; the spot stays out of the lot's list for visitors.
        static int HmsAsk(Sim sim, Lot lot, Vector3 pos)
        {
            ulong task = Simulator.CurrentTask.Value;
            sHmsMiss = 0;
            if (sSpotCtx.Count >= 64) sSpotCtx.Clear();
            sSpotCtx[task] = new SpotCtx { Who = "gohomeindoor@" + lot.Name, AsyncOk = true };
            long h = SaveHold.Put(new SpotHold(Verdicts(lot), ProfileOf(sim)));
            try
            {
                bool? v = SpotVerdictH(sim, lot, h, pos, true, false, false);
                return !v.HasValue ? kSpvNone : v.Value ? kSpvTrue : kSpvFalse;
            }
            finally { SaveHold.Drop(h); sSpotCtx.Remove(task); }
        }

        // 1 = a kept spot, 2 = a new one, 0 = none. Never sleeps.
        static int HmsPick(Sim sim, Lot lot, out Vector3 pos, out Vector3 fwd)
        {
            pos = fwd = Vector3.Invalid;
            int[] c = PatchCounters();
            try
            {
                HmsHouse k = HmsHouseOf(lot);
                if (k.Room == 0) { c[kHmsIn + 6]++; return 0; }
                long now = SimClock.CurrentTicks;
                for (int i = 0; i < k.Spots.Count; i++)
                {
                    if (HmsRoom(k.Spots[i]) != k.Room) { sHmsHouses.Remove(lot.LotId); return 0; }  // rebuilt: looked at anew next time
                    if (HmsTaken(lot, k.Spots[i], sim)) continue;
                    pos = k.Spots[i]; fwd = k.Fwds[i];
                    return 1;
                }
                if (now < k.NoneUntil) { c[kHmsIn + 7]++; return 0; }
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(k.Door);
                p.BooleanConstraints |= FindGoodLocationBooleans.StayInRoom;
                p.RequiredRoomID = k.Room;
                p.MaximumSearchRadius = kHmsRadius;
                int t0 = System.Environment.TickCount;
                bool found = GlobalFunctions.FindGoodLocation(sim, p, out pos, out fwd);
                c[kHmsIn + 4]++;
                c[kHmsIn + 5] += unchecked(System.Environment.TickCount - t0);
                LotLocation l = LotLocation.Invalid;
                if (found && World.GetLotLocation(pos, ref l) == lot.LotId && l.mRoom == k.Room && l.mLevel == k.Level) return 2;
                HmsNone(lot);
                return 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHmsIn + 2]++; return 0; }
        }

        static HmsHouse HmsHouseOf(Lot lot)
        {
            long now = SimClock.CurrentTicks;
            ulong home = lot.Household == null ? 0 : lot.Household.HouseholdId;
            HmsHouse k;
            if (sHmsHouses.TryGetValue(lot.LotId, out k) && now >= k.Made && now - k.Made < kVerdictTicks && k.Home == home && (k.At - lot.Position).LengthSqr() < 0.25f) return k;
            k = new HmsHouse { Made = now, Home = home, At = lot.Position };
            Door door = lot.FindFrontDoor();
            if (door != null && !door.HasBeenDestroyed)
                foreach (Slot s in door.GetRoutingSlots())
                {
                    Vector3 v = door.GetSlotPosition(s);
                    LotLocation l = LotLocation.Invalid;
                    World.GetLotLocation(v, ref l);
                    if (LotManager.RoomIdIsOutside(l.mRoom)) continue;
                    k.Door = v; k.Room = l.mRoom; k.Level = l.mLevel;
                    break;
                }
            sHmsHouses[lot.LotId] = k;
            return k;
        }

        // No new search for this house for an hour. The kept spots stay: they are only taken now, or good for others.
        static void HmsNone(Lot lot)
        {
            HmsHouse k;
            PatchCounters()[kHmsIn + 7]++;
            if (!sHmsHouses.TryGetValue(lot.LotId, out k)) return;
            k.NoneUntil = SimClock.CurrentTicks + SimClock.ConvertToTicks(1f, TimeUnit.Hours);
        }

        static void HmsDrop(Lot lot, Vector3 pos)
        {
            HmsHouse k;
            if (!sHmsHouses.TryGetValue(lot.LotId, out k)) return;
            int i = k.Spots.IndexOf(pos);
            if (i < 0) return;
            k.Spots.RemoveAt(i); k.Fwds.RemoveAt(i);
        }

        static void HmsKeep(Lot lot, Vector3 pos, Vector3 fwd)
        {
            HmsHouse k;
            if (!sHmsHouses.TryGetValue(lot.LotId, out k) || k.Spots.Count >= 8 || HmsRoom(pos) != k.Room) return;
            k.Spots.Add(pos); k.Fwds.Add(fwd);
        }

        static bool HmsTaken(Lot lot, Vector3 pos, Sim but)
        {
            foreach (Sim s in lot.GetSims()) if (s != null && s != but && (s.Position - pos).LengthSqr() < kHmsApart2) return true;
            return false;
        }

        // ---- burntchairout ----

        // EA refuses the burnt thing before it looks who sits in it. The mark is taken off for the second question only (the flag, not the look), nothing can run in between.
        static bool HmsAgain(GameObject o)
        {
            if (o == null || !o.Charred) return false;
            if (ShortcutOn("burntchairout")) return true;
            PatchCounters()[kHmsBurnt]++;
            return false;
        }
        static void HmsOut(InteractionTestResult r)
        {
            if (r != InteractionTestResult.Pass) return;
            PatchCounters()[kHmsBurnt + 1]++;
            PatchCounters()[kHmsBurnt + 3]++;
        }
        static bool HmsEmpty(GameObject o)
        {
            if (!o.Charred) return true;
            if (!ShortcutOn("burntchairout")) { PatchCounters()[kHmsBurnt]++; return true; }
            PatchCounters()[kHmsBurnt + 1]++;
            PatchCounters()[kHmsBurnt + 4]++;
            return false;
        }

        public class HmsChairHoldHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tip)
            {
                InteractionTestResult r = TestOrig(ref parameters, ref tip);
                if (r != InteractionTestResult.Common_Charred) return r;
                GameObject o = parameters.Target as GameObject;
                if (!HmsAgain(o)) return r;
                o.RemoveFlags(GameObject.FlagField.Charred);
                try { r = TestOrig(ref parameters, ref tip); }
                finally { o.AddFlags(GameObject.FlagField.Charred); }
                HmsOut(r);
                return r;
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tip) { return InteractionTestResult.Pass; } // receives HighChairBase.Hold.Definition.Test
        }
        public class HmsCribHoldHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tip)
            {
                InteractionTestResult r = TestOrig(ref parameters, ref tip);
                if (r != InteractionTestResult.Common_Charred) return r;
                GameObject o = parameters.Target as GameObject;
                if (!HmsAgain(o)) return r;
                o.RemoveFlags(GameObject.FlagField.Charred);
                try { r = TestOrig(ref parameters, ref tip); }
                finally { o.AddFlags(GameObject.FlagField.Charred); }
                HmsOut(r);
                return r;
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tip) { return InteractionTestResult.Pass; } // receives Crib.Hold.Definition.Test
        }
        public class HmsChairEmptyHook
        {
            public bool EmptyHook() { return EmptyOrig() && HmsEmpty((GameObject)(object)this); }
            public bool EmptyOrig() { return false; } // receives HighChairBase.IsEmpty
        }
        public class HmsCribEmptyHook
        {
            public bool EmptyHook() { return EmptyOrig() && HmsEmpty((GameObject)(object)this); }
            public bool EmptyOrig() { return false; } // receives Crib.IsEmpty
        }

        // ---- storybedfree ----

        sealed class HmsStory { public ulong Id; public long First, Alone; public int Stage; }  // Alone: since when no reading belongs to it, 0 = one does
        static readonly Dictionary<ulong, HmsStory> sHmsStories = new Dictionary<ulong, HmsStory>();  // child -> story
        static readonly List<Sim> sHmsKids = new List<Sim>();
        static readonly List<ulong> sHmsGone = new List<ulong>();
        static AlarmHandle sHmsAlarm = AlarmHandle.kInvalidHandle;
        static readonly long kHmsLong = SimClock.ConvertToTicks(60f, TimeUnit.Minutes), kHmsAlone = SimClock.ConvertToTicks(30f, TimeUnit.Minutes);

        // Every 10 sim-minutes, all Sims alike: reads the current action of each, about 0.15 ms (the same walk as partnerpull's).
        static void HmsStoryPass()
        {
            if (!GameStates.IsLiveState) return;
            sHmsKids.Clear();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.GetCurrentInteraction() is Bed.Bed_BeReadToSleep) sHmsKids.Add(s);
            if (sHmsKids.Count == 0) { sHmsStories.Clear(); return; }
            sHmsGone.Clear();
            foreach (ulong id in sHmsStories.Keys) sHmsGone.Add(id);
            foreach (Sim s in sHmsKids) { sHmsGone.Remove(s.ObjectId.Value); HmsStoryOne(s, s.InteractionQueue.GetCurrentInteraction()); }
            foreach (ulong id in sHmsGone) sHmsStories.Remove(id);
            sHmsKids.Clear();
        }

        static bool HmsReading(Sim kid, InteractionInstance ii)
        {
            InteractionInstance link = ii.LinkedInteractionInstance;
            Sim reader = ii.Target as Sim;
            if (reader == null || reader.HasBeenDestroyed || reader.InteractionQueue == null) return false;
            if (link != null && (reader.InteractionQueue.HasInteraction(link) || reader.InteractionQueue.IsRunning(link, true))) return true;
            InteractionInstance now = reader.InteractionQueue.GetCurrentInteraction();
            return now != null && now.GetType() == sPpRtsType && now.Target == kid;
        }

        // EA's story takes at most 30 minutes after the reader has begun, and the last wait for the reader 30 more.
        static void HmsStoryOne(Sim kid, InteractionInstance ii)
        {
            int[] c = PatchCounters();
            long now = SimClock.CurrentTicks;
            HmsStory k;
            if (!sHmsStories.TryGetValue(kid.ObjectId.Value, out k) || k.Id != ii.Id || k.First > now) sHmsStories[kid.ObjectId.Value] = k = new HmsStory { Id = ii.Id, First = now };
            if (HmsReading(kid, ii)) { k.Alone = 0; return; }
            if (k.Alone == 0) k.Alone = now;
            if (now - k.First <= kHmsLong || now - k.Alone < kHmsAlone) return;
            bool on = ShortcutOn("storybedfree");
            if (k.Stage == 0) HmsStoryLine(kid, ii, k, now, on);
            if (!on) { if (k.Stage == 0) { k.Stage = 1; c[kHmsStory]++; } return; }
            if (k.Stage < 2)
            {
                // the gentle way first: if the action still listens, it ends by itself and the orders behind it go on
                k.Stage = 2;
                c[kHmsStory + 1]++; c[kHmsStory + 3]++;
                kid.AddExitReason(ExitReason.CanceledByScript);
                return;
            }
            if (k.Stage >= 5) return;  // three resets did not help
            k.Stage++;
            c[kHmsStory + 4]++;
            kid.SetObjectToReset();
        }

        static void HmsStoryLine(Sim kid, InteractionInstance ii, HmsStory k, long now, bool on)
        {
            try
            {
                Sim reader = ii.Target as Sim;
                InteractionInstance r = reader == null || reader.InteractionQueue == null ? null : reader.InteractionQueue.GetCurrentInteraction();
                DiagLine("storybedfree: " + (on ? "let go" : "would be let go") + ": " + kid.FullName + ", in the story for " + (int)SimClock.ConvertFromTicks(now - k.First, TimeUnit.Minutes) + " min, without a reader for "
                    + (int)SimClock.ConvertFromTicks(now - k.Alone, TimeUnit.Minutes) + "; posture " + (kid.Posture == null ? "none" : kid.Posture.GetType().Name) + ", exit reasons " + kid.ExitReason + ", link "
                    + (ii.LinkedInteractionInstance == null ? "none" : ii.LinkedInteractionInstance.GetType().Name) + ", reader " + (reader == null ? "none" : reader.FullName + " does " + (r == null ? "nothing" : r.GetType().Name))
                    + "; stack " + Simulator.GetObjectStackTrace(kid.ObjectId).Replace("\r", "").Replace('\n', '|').Replace("    at ", ""));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHmsStory + 2]++; }
        }
    }
}
