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
using Sims3.Gameplay.Situations;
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
        static bool sCfcWanted;
        static string sCfcUsed = "";
        static readonly List<Sim> sCfcHeld = new List<Sim>();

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
                sCfcSim.Motives.SetValue(CommodityKind.Bladder, sCfcBladder);
            }
            foreach (Sim s in sCfcHeld) if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            sCfcHeld.Clear();
            if (sCfcToilet != null && !sCfcToilet.HasBeenDestroyed) { sCfcToilet.Destroy(); n++; }
            if (sCfcChair != null && !sCfcChair.HasBeenDestroyed) { sCfcChair.Destroy(); n++; }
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

        // A thing on this lot, near the points given and then anywhere on the lot. First EA's usual rules, then its loosest ones (its
        // own search ends with them too): nobody walks to the thing here, so a way to it is not needed. inside: 0 = yard, 1 = house, 2 = both.
        static GameObject CfcPut(string name, Lot lot, int inside, out string why, params Vector3[] near)
        {
            GameObject o = null;
            try { o = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject; }
            catch (ResetException) { throw; }
            catch (Exception ex) { why = name + " not made (" + ex.GetType().Name + ")"; return null; }
            if (o == null || o is FailureObject) { if (o != null) o.Destroy(); why = name + " not made"; return null; }
            int asked = 0, found = 0, off = 0;
            for (int loose = 0; loose < 2; loose++)
            {
                for (int i = 0; i < near.Length + 12; i++)
                {
                    Vector3 from = i < near.Length ? near[i] : lot.GetRandomPosition(inside != 0, inside != 1), at, way;
                    if (from == Vector3.Invalid) continue;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(from);
                    if (loose == 1) f.BooleanConstraints = FindGoodLocationBooleans.AllowOnSlopes | FindGoodLocationBooleans.AllowInFrontOfDoors;
                    asked++;
                    Simulator.Sleep(0);  // one search of a full lot can take a quarter of a second
                    if (!GlobalFunctions.FindGoodLocation(o, f, out at, out way)) continue;
                    found++;
                    if (LotManager.GetLotAtPoint(at) != lot) { off++; continue; }
                    o.SetPosition(at);
                    o.SetForward(way);
                    o.AddToWorld();
                    why = loose == 1 ? "loose rules" : "usual rules";
                    return o;
                }
            }
            o.Destroy();
            why = "no spot for " + name + " (" + asked + " searches, " + found + " spots, " + off + " of them off the lot)";
            return null;
        }

        static string CfcAt(GameObject o)
        {
            Vector3 p = o.Position;
            return p.x.ToString("0.0") + "," + p.y.ToString("0.0") + "," + p.z.ToString("0.0") + " room " + o.RoomId;
        }

        static string CfcLot(Lot l) { return l == null ? "no lot" : "\"" + l.Name + "\" 0x" + l.LotId.ToString("X") + (l.IsCommunityLot ? " community" : " home"); }

        static CommonDoor CfcFreeDoor(Lot l)
        {
            foreach (CommonDoor d in l.GetObjects<CommonDoor>()) if (d is Door && d.LockType == CommonDoor.tLock.Anybody) return d;
            return null;
        }

        static float CfcArea(Lot l) { Vector3 d = l.Corners[2] - l.Corners[0]; return Math.Abs(d.x * d.z); }

        // she stands still with nothing to do: another room during the steps would end a block by itself
        static bool CfcStill(out string doing)
        {
            Vector3 was = Vector3.Invalid;
            int quiet = 0;
            doing = "";
            for (int i = 0; i < 300; i++)
            {
                InteractionInstance h = sCfcSim.InteractionQueue.GetHeadInteraction();
                Vector3 p = sCfcSim.Position;
                quiet = h == null && sCfcSim.InWorld && was != Vector3.Invalid && (p - was).Length() < 0.05f ? quiet + 1 : 0;
                if (quiet >= 3) return true;
                doing = h != null && h.InteractionDefinition != null ? h.InteractionDefinition.GetType().FullName : "nothing" + (sCfcSim.InWorld ? "" : ", not in the world");
                if (h != null && i % 10 == 0) sCfcSim.InteractionQueue.CancelAllInteractions();
                was = p;
                Simulator.Sleep(10);
            }
            return false;
        }

        static bool CfcGrown(Sim s) { return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove; }

        // The family the repro makes (Ada Vale), not the played one: that one is often large, and bathroomwait sends its waiting
        // members to any free toilet of their home. The played family only when there is no test family with a home.
        static Household CfcFamily(out bool made)
        {
            made = true;
            Household vale = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!CfcGrown(s) || s.FirstName != "Ada" || s.LastName != "Vale" || s.Household == null || s.Household.LotHome == null) continue;
                vale = s.Household;
                if (vale != Household.ActiveHousehold) break;
            }
            if (vale != null) return vale;
            made = false;
            return Household.ActiveHousehold;
        }

        static string CfcMake()
        {
            CfcClean();
            Simulator.Sleep(2);  // the old things are gone only after a pause
            bool made;
            Household h = CfcFamily(out made);
            if (h == null || h.LotHome == null) return "no family with a home; verdict: SETUP";
            string family = (made ? "test family " : "played family (no Ada Vale with a home found) ") + h.Name + ", home " + CfcLot(h.LotHome);
            foreach (Sim s in h.Sims)
                if (CfcGrown(s) && (sCfcSim == null || made && s.FirstName == "Ada" || !made && sCfcSim.LotCurrent != h.LotHome && s.LotCurrent == h.LotHome)) sCfcSim = s;
            if (sCfcSim == null) return "no grown Sim, " + family + "; verdict: SETUP";
            sCfcBladder = sCfcSim.Motives.GetValue(CommodityKind.Bladder);
            // the whole family is held until "clean": nobody of them goes to the test toilet by free will
            foreach (Sim s in h.AllActors)
                if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) { s.Autonomy.IncrementAutonomyDisabled(); sCfcHeld.Add(s); }
            GroupingSituation.RemoveSimFromGroupSituation(sCfcSim);  // in a group EA scores with the needs of its leader
            string doing;
            bool still = CfcStill(out doing);  // also brings her out of a shop or a workplace
            string came = "";
            if (still && sCfcSim.LotCurrent != h.LotHome)
            {
                came = ", set down at home from " + CfcLot(sCfcSim.LotCurrent) + " " + GlobalFunctions.PlaceAtGoodLocation(sCfcSim, new World.FindGoodLocationParams(h.LotHome.EntryPoint()), false);
                Simulator.Sleep(30);
                still = CfcStill(out doing);
            }
            string who = sCfcSim.FullName + " at " + CfcAt(sCfcSim) + " on " + CfcLot(sCfcSim.LotCurrent) + came + ", " + family;
            if (!still) return who + " does not come to rest, doing " + doing + "; verdict: SETUP";

            // home first (beside her, the yard, the house), then the largest public lots that have an unlocked door
            string tried = "";
            if (CfcTry(h.LotHome, 2, sCfcSim.LotCurrent == h.LotHome, ref tried) || CfcTry(h.LotHome, 0, false, ref tried) || CfcTry(h.LotHome, 1, false, ref tried)) return CfcMade(who, tried);
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.Lots) if (l != null && !l.IsWorldLot && l.IsCommunityLot && CfcFreeDoor(l) != null) lots.Add(l);
            lots.Sort(delegate (Lot a, Lot b) { return CfcArea(b).CompareTo(CfcArea(a)); });
            for (int i = 0; i < lots.Count && i < 5; i++) if (CfcTry(lots[i], 2, false, ref tried)) return CfcMade(who, tried);
            return "no place for the test, " + who + ", tried:" + tried + "; verdict: SETUP";
        }

        static string CfcMade(string who, string tried)
        {
            return "ready True, " + who + "; toilet at " + CfcAt(sCfcToilet) + ", chair at " + CfcAt(sCfcChair) + ", door " + sCfcDoor.GetType().Name + " at " + CfcAt(sCfcDoor) + ", lot " + CfcLot(sCfcToilet.LotCurrent) + ", tried:" + tried;
        }

        // Toilet, chair and an unlocked door on this lot, and free will wants the toilet, also with that door locked for her own family
        static bool CfcTry(Lot lot, int inside, bool beside, ref string tried)
        {
            tried += " [" + CfcLot(lot) + (beside ? " beside her: " : inside == 0 ? " yard: " : inside == 1 ? " house: " : ": ");
            sCfcDoor = CfcFreeDoor(lot);
            if (sCfcDoor == null) { tried += "no unlocked door]"; return false; }
            string why;
            Vector3[] near = beside ? new Vector3[] { sCfcSim.Position } : new Vector3[0];
            GameObject t = CfcPut("ToiletCheap", lot, inside, out why, near);
            sCfcToilet = t as Toilet;
            if (sCfcToilet == null) { if (t != null) { why = "made a " + t.GetType().FullName; t.Destroy(); } tried += why + "]"; return false; }
            tried += "toilet by " + why;
            sCfcChair = CfcPut("ChairDiningPatioPlastic", lot, 2, out why, sCfcToilet.Position);
            bool ok = false;
            if (sCfcChair == null) tried += ", " + why;
            else
            {
                tried += ", chair by " + why;
                Simulator.Sleep(60);  // new things are known to the searches a moment later
                CfcForget();  // real failed walks of hers, also a block on every target, must not count against the new toilet
                CfcNeed(true);
                sCfcPair = null;
                float best = 0f;
                sCfcUsed = "";
                foreach (InteractionObjectPair p in new List<InteractionObjectPair>(sCfcToilet.Interactions))
                {
                    if (p.InteractionDefinition == null) continue;
                    float v = CfcScore(p, AutonomySearchType.Autonomy);
                    if (v > best) { best = v; sCfcPair = p; }
                    if (v > 0f) tried += ", " + p.InteractionDefinition.GetType().FullName + "=" + v;
                }
                bool open = sCfcPair != null && CfcOpen(), solve = open && CfcScore(sCfcPair, AutonomySearchType.BuffAutoSolve) > 0f, locked = false;
                if (open)
                {
                    CommonDoor.tLock type = sCfcDoor.LockType;
                    SimDescription owner = sCfcDoor.LockOwner;
                    int oneWay = sCfcDoor.OneWayRoomDestinationId;
                    try { sCfcDoor.SetLockTypeAndOwner(CommonDoor.tLock.SelectedHousehold, sCfcSim.SimDescription, oneWay); locked = CfcOpen(); }
                    finally { sCfcDoor.SetLockTypeAndOwner(type, owner, oneWay); }
                }
                CfcNeed(false);  // her need must not send her to a toilet between the steps
                ok = open && solve && locked;
                tried += ", using it wanted " + open + ", by a moodlet " + solve + ", with the door locked for her family " + locked + (sCfcUsed.Length == 0 ? "" : ", toilet used by" + sCfcUsed);
            }
            tried += "]";
            if (ok) return true;
            sCfcToilet.Destroy();
            if (sCfcChair != null) sCfcChair.Destroy();
            sCfcToilet = null; sCfcChair = null; sCfcPair = null; sCfcDoor = null;
            Simulator.Sleep(2);
            return false;
        }

        static void CfcNeed(bool full)
        {
            sCfcSim.Motives.SetValue(CommodityKind.Bladder, full ? -60f : 80f);
            CfcTick();
        }

        // desireslope keeps the worth of a need for one tick of the clock
        static void CfcTick()
        {
            long t = SimClock.CurrentTicks;
            for (int i = 0; i < 600 && SimClock.CurrentTicks == t; i++) Simulator.Sleep(1);
        }

        static float CfcScore(InteractionObjectPair p, AutonomySearchType type) { return p.TestAndCalculateScore(sCfcSim.Autonomy, type, InteractionFlags.Autonomous); }
        static bool CfcOpen() { CfcUsers(); return CfcScore(sCfcPair, AutonomySearchType.Autonomy) > 0f; }

        // somebody at the toilet or in its line: EA then gives it no score, whatever the block says
        static void CfcUsers()
        {
            foreach (Sim s in sCfcToilet.ActorsUsingMe) if (s != null && sCfcUsed.IndexOf(s.FullName, StringComparison.Ordinal) < 0) sCfcUsed += " " + s.FullName;
            if (sCfcToilet.SimLine != null && sCfcToilet.SimLine.HasMembers() && sCfcUsed.IndexOf("(line)", StringComparison.Ordinal) < 0) sCfcUsed += " (line)";
        }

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

        static bool CfcReady() { return sCfcPair != null && sCfcSim != null && !sCfcSim.HasBeenDestroyed && sCfcToilet != null && !sCfcToilet.HasBeenDestroyed && sCfcChair != null && !sCfcChair.HasBeenDestroyed && sCfcDoor != null && !sCfcDoor.HasBeenDestroyed; }

        // A round is spoiled when she changed rooms (that alone ends a block), somebody used the toilet, or free will did not want it
        // without any block: it is done again, at most three times. A spoiled round never gives BROKEN or FIXED.
        static string CfcWalks(bool on)
        {
            string r = "", spoiled = "";
            for (int i = 0; i < 3; i++)
            {
                if (!CfcReady()) return "make first; verdict: SETUP";
                string doing;
                if (!CfcStill(out doing)) return sCfcSim.FullName + " does not come to rest, doing " + doing + "; verdict: SETUP";
                Lot lot = sCfcSim.LotCurrent;
                int room = sCfcSim.RoomId;
                sCfcUsed = "";
                sCfcWanted = true;
                r = CfcRound(on);
                CfcUsers();
                CfcNeed(false);
                bool stayed = sCfcSim.LotCurrent == lot && sCfcSim.RoomId == room;
                r += "; round " + (i + 1) + ", " + sCfcSim.FullName + " room " + room + (stayed ? "" : " then " + sCfcSim.RoomId) + ", toilet used by" + (sCfcUsed.Length == 0 ? " nobody" : sCfcUsed) + ", lot " + CfcLot(sCfcToilet.LotCurrent);
                if (stayed && sCfcUsed.Length == 0 && sCfcWanted) return r;
                spoiled += " [" + (i + 1) + ":" + (stayed ? "" : " other room") + (sCfcUsed.Length == 0 ? "" : " used by" + sCfcUsed) + (sCfcWanted ? "" : " not wanted without a block") + "]";
                Simulator.Sleep(300);
            }
            return "all three rounds spoiled:" + spoiled + ", last round: " + r.Replace("verdict:", "said") + "; verdict: SETUP";
        }

        static string CfcRound(bool on)
        {
            if (!ShortcutOn("autonomyfailcooldown")) return "autonomyfailcooldown is off; verdict: SETUP";
            for (int i = 0; i < 10; i++) PatchCounters()[kCfr + i] = 0;
            sCfrEpoch = sBbEpoch;
            CfcForget();
            CfcNeed(true);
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
            Vector3 stood = sCfcChair.Position, faced = sCfcChair.ForwardVector;
            sCfcChair.Destroy();
            Simulator.Sleep(2);
            bool gone = CfcScore(sCfcPair, AutonomySearchType.BuffAutoSolve) > 0f;
            CfcForget();
            bool after = CfcOpen();
            sCfcChair = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;  // for the next step, where the old one stood
            if (sCfcChair != null) { sCfcChair.SetPosition(stood); sCfcChair.SetForward(faced); sCfcChair.AddToWorld(); }
            sCfcWanted = before && after;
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
