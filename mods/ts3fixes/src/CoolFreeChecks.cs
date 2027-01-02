using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Forced check of coolfree (CoolFree.cs, docs/12806). Test only. SIMULATED: the failed walks (entered by hand through the
    // same calls the game side makes), the other room (the remembered number is changed) and the count of build/buy enters.
    // Real: the Sim, the toilet, the chair in the way, the lock of a door and the game's own scoring call.
    public static partial class Fixes
    {
        static string sCfcSaid = "", sCfcAsked = "";
        static bool sCfcBusy;
        static Sim sCfcSim;
        static Toilet sCfcToilet;
        static GameObject sCfcChair;
        static CommonDoor sCfcDoor;
        static InteractionObjectPair sCfcPair;
        static float sCfcBladder;
        static bool sCfcHeld;

        // "make", "walks", "object" and "clean" run in a task of their own; ask again until the answer is there.
        public static object CoolFreeCheck(string what)
        {
            bool on = ShortcutOn("coolfree");
            string head = "coolfree " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sCfcBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kCfr + "=" + c[kCfr] + ", done " + (kCfr + 1) + "=" + c[kCfr + 1] + ", errors " + (kCfr + 2) + "=" + c[kCfr + 2];
                DiagLine(line);
                return line;
            }
            if (sCfcSaid.Length > 0 && sCfcAsked == key) return head + sCfcSaid;
            if (what != "make" && what != "walks" && what != "object" && what != "clean") return head + "unknown word; verdict: SETUP";
            sCfcBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    string r;
                    try { r = what == "make" ? CfcMake() : what == "clean" ? CfcClean() : what == "walks" ? CfcWalks(on) : CfcObject(on); }
                    catch (ResetException) { throw; }
                    catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
                    sCfcSaid = r;
                    sCfcAsked = key;
                    DiagLine(head + r);
                }
                finally { sCfcBusy = false; }
            }));
            return head + "running";
        }

        static string CfcClean()
        {
            int n = 0;
            if (sCfcSim != null && !sCfcSim.HasBeenDestroyed)
            {
                CfcForget();
                if (sCfcHeld) { sCfcSim.Autonomy.DecrementAutonomyDisabled(); sCfcSim.Motives.SetValue(CommodityKind.Bladder, sCfcBladder); }
            }
            if (sCfcToilet != null && !sCfcToilet.HasBeenDestroyed) { sCfcToilet.Destroy(); n++; }
            if (sCfcChair != null && !sCfcChair.HasBeenDestroyed) { sCfcChair.Destroy(); n++; }
            sCfcHeld = false;
            sCfcSim = null; sCfcToilet = null; sCfcChair = null; sCfcPair = null; sCfcDoor = null;
            return "cleaned " + n + " things, failed 0";
        }

        static void CfcForget()
        {
            ulong id = sCfcSim.ObjectId.Value;
            sAfcRows.Remove(id);
            sAfcDefRows.Remove(id);
            sCfrSight.Remove(id);
            if (sCfcToilet != null) sOfm.Forget(id, sCfcToilet.ObjectId.Value);
        }

        static GameObject CfcPut(string name, Vector3 near)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject;
            if (o == null || o is FailureObject) { if (o != null) o.Destroy(); return null; }
            Vector3 at, way;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out at, out way)) { o.Destroy(); return null; }
            o.SetPosition(at);
            o.SetForward(way);
            o.AddToWorld();
            return o;
        }

        static string CfcMake()
        {
            CfcClean();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return "no played family with a home; verdict: SETUP";
            foreach (Sim s in h.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == h.LotHome) { sCfcSim = s; break; }
            if (sCfcSim == null) return "no grown Sim at home; verdict: SETUP";
            sCfcBladder = sCfcSim.Motives.GetValue(CommodityKind.Bladder);
            sCfcSim.Autonomy.IncrementAutonomyDisabled();
            sCfcHeld = true;
            sCfcSim.InteractionQueue.CancelAllInteractions();
            sCfcToilet = CfcPut("ToiletCheap", sCfcSim.Position) as Toilet;
            if (sCfcToilet == null) return "no toilet placed; verdict: SETUP";
            foreach (CommonDoor d in sCfcToilet.LotCurrent.GetObjects<CommonDoor>()) if (d is Door && d.LockType == CommonDoor.tLock.Anybody) { sCfcDoor = d; break; }
            if (sCfcDoor == null) return "no unlocked door on the lot of the toilet; verdict: SETUP";
            sCfcChair = CfcPut("ChairDiningPatioPlastic", sCfcToilet.Position);
            if (sCfcChair == null) return "no chair placed; verdict: SETUP";
            Simulator.Sleep(60);  // new things are known to the searches a moment later
            sCfcSim.Motives.SetValue(CommodityKind.Bladder, -60f);
            CfcTick();
            float best = 0f;
            string seen = "";
            foreach (InteractionObjectPair p in new List<InteractionObjectPair>(sCfcToilet.Interactions))
            {
                if (p.InteractionDefinition == null) continue;
                float v = CfcScore(p, AutonomySearchType.Autonomy);
                if (v > 0f) seen += " " + p.InteractionDefinition.GetType().FullName + "=" + v;
                if (v > best) { best = v; sCfcPair = p; }
            }
            return sCfcPair == null ? "free will wants nothing of the toilet; verdict: SETUP" : "ready True," + seen + ", lot of the toilet is home " + (sCfcToilet.LotCurrent == h.LotHome);
        }

        // desireslope keeps the worth of a need for one tick of the clock
        static void CfcTick()
        {
            long t = SimClock.CurrentTicks;
            for (int i = 0; i < 600 && SimClock.CurrentTicks == t; i++) Simulator.Sleep(1);
        }

        static float CfcScore(InteractionObjectPair p, AutonomySearchType type) { return p.TestAndCalculateScore(sCfcSim.Autonomy, type, InteractionFlags.Autonomous); }
        static bool CfcOpen() { return CfcScore(sCfcPair, AutonomySearchType.Autonomy) > 0f; }

        // one failed walk, as AfcDeQueue enters it. target: another id than the toilet's for the block on every target.
        // wall: after the plan that met the chair, a second plan of the same order fails with nothing in the way
        static void CfcFail(IGameObject t, ulong target) { CfcFail(t, target, false); }
        static void CfcFail(IGameObject t, ulong target, bool wall)
        {
            ulong id = sCfcSim.ObjectId.Value;
            Type def = sCfcPair.InteractionDefinition.GetType();
            object order = new object();
            if (sCfcChair != null && !sCfcChair.HasBeenDestroyed) CfrSaw(id, order, sCfcChair.ObjectId.Value, sCfcChair.Position);
            if (wall) CfrSaw(id, order, 0, Vector3.Zero);
            CfrSight sight = CfrTake(id, order);
            CfrSync();
            List<AfcRow> rows;
            if (!sAfcRows.TryGetValue(id, out rows)) { rows = new List<AfcRow>(); sAfcRows[id] = rows; }
            AfcRow r = AfcFind(rows, def, target);
            if (r == null) { r = new AfcRow(); r.Target = target; r.Def = def; rows.Add(r); }
            long now = SimClock.CurrentTicks;
            bool one = r.Fail(now, AfcWin(), AfcLen());
            AfcDefRow dr;
            bool all = AfcDefFail(id, def, target, now, out dr);
            if (one && r.Until > sAfcUntilMax) sAfcUntilMax = r.Until;
            if (all && dr.Until > sAfcUntilMax) sAfcUntilMax = dr.Until;
            if (one || all) CfrStart(sCfcSim, sight, t, one ? r : null, all ? dr : null);
        }

        static void CfcBlock()
        {
            CfcForget();
            CfcFail(sCfcToilet, sCfcToilet.ObjectId.Value);
            CfcFail(sCfcToilet, sCfcToilet.ObjectId.Value);
        }

        static void CfcPush(float by) { Vector3 p = sCfcChair.Position; sCfcChair.SetPosition(new Vector3(p.x + by, p.y, p.z)); Simulator.Sleep(1); }

        static void CfcRoom()
        {
            AfcRow r = AfcFind(sAfcRows[sCfcSim.ObjectId.Value], sCfcPair.InteractionDefinition.GetType(), sCfcToilet.ObjectId.Value);
            if (r != null && r.Note != null) r.Note.Room += 1000;
        }

        static bool CfcReady() { return sCfcPair != null && sCfcSim != null && !sCfcSim.HasBeenDestroyed && !sCfcToilet.HasBeenDestroyed && !sCfcChair.HasBeenDestroyed && sCfcDoor != null && !sCfcDoor.HasBeenDestroyed; }

        static string CfcWalks(bool on)
        {
            if (!CfcReady()) return "make first; verdict: SETUP";
            if (!ShortcutOn("autonomyfailcooldown")) return "autonomyfailcooldown is off; verdict: SETUP";
            for (int i = 0; i < 10; i++) PatchCounters()[kCfr + i] = 0;
            sCfrEpoch = sBbEpoch;
            CfcForget();
            sCfcSim.Motives.SetValue(CommodityKind.Bladder, -60f);
            CfcTick();
            bool before = CfcOpen();
            ulong toilet = sCfcToilet.ObjectId.Value;

            CfcBlock();
            bool kept = !CfcOpen();
            CfcPush(2f);
            bool moved = CfcOpen();
            CfcFail(sCfcToilet, toilet);  // the one new try fails too (off: a first failure during the block)
            bool again = !CfcOpen();
            CfcPush(-2f);

            CfcBlock();
            CfcRoom();
            bool room = CfcOpen();
            CfcFail(sCfcToilet, toilet);
            CfcRoom();
            bool roomTwice = CfcOpen();

            CfcBlock();
            sCfcToilet.LotCurrent.RefreshObjectCacheUsers();  // EA's own call when a shower starts or ends: no door changed
            bool shower = !CfcOpen();
            CommonDoor.tLock type = sCfcDoor.LockType;
            SimDescription owner = sCfcDoor.LockOwner;
            int oneWay = sCfcDoor.OneWayRoomDestinationId;
            bool door, doorAgain;
            try
            {
                sCfcDoor.SetLockTypeAndOwner(CommonDoor.tLock.SelectedHousehold, sCfcSim.SimDescription, oneWay);  // she may still pass
                door = CfcOpen();
                CfcFail(sCfcToilet, toilet);
                sCfcToilet.LotCurrent.RefreshObjectCacheUsers();
                doorAgain = !CfcOpen();
            }
            finally { sCfcDoor.SetLockTypeAndOwner(type, owner, oneWay); }

            // control: the last plan of the order failed at a wall, the chair was not the reason
            CfcForget();
            CfcFail(sCfcToilet, toilet, true); CfcFail(sCfcToilet, toilet, true);
            CfcPush(2f);
            bool wall = !CfcOpen();
            CfcPush(-2f);

            CfcForget();
            CfcFail(sCfcToilet, 1); CfcFail(sCfcToilet, 2); CfcFail(sCfcToilet, 3);  // three targets: refused on every one
            bool allKept = !CfcOpen();
            CfcPush(2f);
            bool all = CfcOpen();
            CfcFail(sCfcToilet, 4);
            bool allAgain = !CfcOpen();
            CfcPush(-2f);

            // control: a Sim is not a thing one needs, her block stays
            CfcForget();
            CfcFail(sCfcSim, sCfcSim.ObjectId.Value); CfcFail(sCfcSim, sCfcSim.ObjectId.Value);
            CfcPush(2f);
            bool sim = AfcRefuse(new InteractionObjectPair(sCfcPair.InteractionDefinition, sCfcSim), sCfcSim.Autonomy, InteractionFlags.Autonomous);
            CfcPush(-2f);

            CfcBlock();
            sBbEpoch++;
            bool build = CfcOpen();
            // a block that starts after build/buy is not dropped with the old ones
            CfcForget();
            sBbEpoch++;
            CfcFail(sCfcToilet, toilet); CfcFail(sCfcToilet, toilet);
            bool fresh = !CfcOpen();

            CfcBlock();
            sCfcChair.Destroy();
            Simulator.Sleep(2);
            bool gone = CfcScore(sCfcPair, AutonomySearchType.BuffAutoSolve) > 0f;
            CfcForget();
            bool after = CfcOpen();
            sCfcChair = CfcPut("ChairDiningPatioPlastic", sCfcToilet.Position);  // for the next step
            bool ready = before && after && kept && allKept && sim;
            bool stay = shower && doorAgain && wall && fresh;  // both arms
            bool every = moved && room && door && all && build && gone, none = !moved && !room && !door && !all && !build && !gone;
            return "wanted " + before + " and " + after + ", two failed walks: refused " + kept + "; free again after: the chair moved " + moved + ", chair gone (moodlet search) " + gone + ", another room " + room
                + ", a door locked " + door + ", build/buy " + build + ", block on all targets " + all + "; refused again after one more failure " + again + "/" + allAgain
                + ", stays refused: shower " + shower + ", shower after the door " + doorAgain + ", wall " + wall + ", block after build/buy " + fresh
                + ", second room change frees " + roomTwice + ", block on a Sim stays " + sim
                + "; verdict: " + (!ready ? "SETUP" : !stay ? "WRONG" : on ? (every && again && allAgain && !roomTwice ? "FIXED" : "WRONG") : none ? "BROKEN" : "WRONG");
        }

        // objfailmemo: cleaning failed twice. The search type is set by hand, as Autonomy.RunAutonomy does.
        static string CfcObject(bool on)
        {
            if (!CfcReady()) return "make first; verdict: SETUP";
            if (!ShortcutOn("objfailmemo")) return "objfailmemo is off; verdict: SETUP";
            FieldInfo f = typeof(AutonomyT).GetField("mCurrentSearchType", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) return "no search type field; verdict: SETUP";
            for (int i = 0; i < 10; i++) PatchCounters()[kCfr + i] = 0;
            CfcForget();
            AutonomyT a = sCfcSim.Autonomy;
            object old = f.GetValue(a);
            InteractionObjectPair clean = new InteractionObjectPair(Toilet.Clean.Singleton, sCfcToilet);
            bool use0, kept, use, moved, again;
            try
            {
                f.SetValue(a, AutonomySearchType.Autonomy);
                use0 = !OfmRefuse(a, sCfcPair);
                CfcObjFail(1); CfcObjFail(2);
                kept = OfmRefuse(a, clean);
                use = !OfmRefuse(a, sCfcPair);
                CfcPush(2f);
                moved = !OfmRefuse(a, clean);
                CfcObjFail(3);
                again = OfmRefuse(a, clean);
                CfcPush(-2f);
            }
            finally { f.SetValue(a, old); CfcForget(); }
            bool different = sCfcPair.InteractionDefinition.GetType() != Toilet.Clean.Singleton.GetType();
            return "cleaning failed twice: cleaning refused " + kept + ", using the toilet free " + use + ", cleaning free after the chair moved " + moved + ", refused again after one more failure " + again
                + "; verdict: " + (!use0 || !kept || !different ? "SETUP" : on ? (use && moved && again ? "FIXED" : "WRONG") : !use && !moved ? "BROKEN" : "WRONG");
        }

        static void CfcObjFail(int attempt)
        {
            ulong id = sCfcSim.ObjectId.Value, t = sCfcToilet.ObjectId.Value;
            long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            int fails, r = sOfm.Record(id, t, false, ObjFailMemoCore.kNoPath, attempt, SimClock.CurrentTicks, 2 * hour, hour, CfrObjFails(), out fails);
            if (r == ObjFailMemoCore.kCounted || r == ObjFailMemoCore.kBlocked) CfrObjNote(id, t, Toilet.Clean.Singleton.GetType(), sCfcChair.ObjectId.Value, sCfcChair.Position, fails);
        }
    }
}
