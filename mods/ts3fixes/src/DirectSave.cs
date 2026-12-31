using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using UD = Ts3Fixes.UnloadDesimCore;
using DV = Ts3Fixes.DirectSaveCore;
using FC = Ts3Fixes.FarCareerCore;

namespace Ts3Fixes
{
    // docs/1004, kDirectSimSave (default off): instead of making a Sim for each held NPC before a game save (DesimSave.cs), one EA
    // alarm per NPC (EA's SimDescription.SendSimHome, AlwaysPersisted, owned by the description) is in the file and leaves memory
    // after the write. EA makes the Sim when the alarm fires in the loaded game, with or without this mod.
    // Travel saves, other worlds and every NPC in doubt use the fallback. Household, selected, unknown scope: never (DsDecide).
    public static partial class Fixes
    {
        static readonly DV sDv = new DV();
        static readonly Dictionary<ulong, AlarmHandle> sDvH = new Dictionary<ulong, AlarmHandle>();
        static readonly List<ulong> sDvFading = new List<ulong>();       // caught mid-fade by this save
        static readonly List<SimDescription> sDvHold = new List<SimDescription>();   // a loaded save's, not yet far-held
        static readonly int[] sDvHeldN = new int[DV.kHoldKinds];
        static long sDvHoldUs;
        static int sDvBuilt;   // Sims made for NPCs still in sDvHold: must read 0

        static bool DvOn(bool travel)
        {
            return !travel && ShortcutOn("directsimsave") && UdOn() && !GameUtils.IsOnVacation() && !GameUtils.IsUniversityWorld() && !GameUtils.IsFutureWorld();
        }
        static void DvReset() { sDv.Ids.Clear(); sDvH.Clear(); sDvFading.Clear(); sDvHold.Clear(); Array.Clear(sDvHeldN, 0, sDvHeldN.Length); sDvBuilt = 0; }   // the alarms go with EA's world

        static bool DvArmed(ulong id) { AlarmHandle h; return sDvH.TryGetValue(id, out h) && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f; }
        static void DvRemove(ulong id)
        {
            AlarmHandle h;
            if (!sDvH.TryGetValue(id, out h)) return;
            if (AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(h);
            sDvH.Remove(id);
        }

        // docs/1004 §8, kDirectSimItems (default off). A held NPC's items are in its household's family inventory (UdKeepState), in the
        // file too. sUdStash, this session only, says whose they are; after a load they stay in the family inventory. What EA grants
        // a Sim it makes is noted here, so it never joins them: the count stays flat. Nothing of ours is in the file.
        static readonly Dictionary<ulong, List<InventoryItem>> sDvGranted = new Dictionary<ulong, List<InventoryItem>>();
        static bool DvItemsOn() { return ShortcutOn("directsimitems"); }
        static Inventory DvFamily(SimDescription d)
        {
            return d == null || d.Household == null || d.Household.SharedFamilyInventory == null ? null : d.Household.SharedFamilyInventory.Inventory;
        }
        // EA makes a new inventory entry each time an item goes in, and its interactions take an item out (or mark it in use) to use
        // it: the same entry still there, not in use = never used. Anything else counts as the Sim's own
        static bool DvGranted(Inventory inv, ulong id, IGameObject o)
        {
            List<InventoryItem> l;
            if (!sDvGranted.TryGetValue(id, out l)) return false;
            foreach (InventoryItem it in inv.FindItemListNotInUse(o.GetType(), null, null)) if (it.Object == o) return l.Contains(it);
            return false;
        }
        // right after EA made the Sim (it had none), before its own items come back
        static void DvGrant(SimDescription d, Sim s)
        {
            try
            {
                sDvGranted.Remove(d.SimDescriptionId);
                if (DvItemsOn() && !IsPlayerDesc(d) && s.Inventory != null) sDvGranted[d.SimDescriptionId] = s.Inventory.FindItemListNotInUse(typeof(Sims3.Gameplay.Abstracts.GameObject), null, null);
            }
            catch (Exception) { }   // not noted = kept
        }

        static int DvSort(ulong id, SimDescription d)
        {
            try
            {
                Lot home = d.LotHome;
                // apartment and houseboat residents: SendSimHome's entry point is not their door
                bool homeGone = home == null || LotManager.GetLot(home.LotId) != home || d.VirtualLotHome != null || home.IsHouseboatLot();
                bool special = !d.IsHuman || d.ToddlerOrBelow || d.IsPregnant || d.IsGenie || d.IsEP11Bot || d.IsServicePerson || d.AssignedRole != null
                    || d.DeathStyle != SimDescription.DeathType.None || d.IsTravelingForPassport || d.IsAwayForPassport || sHeldNeeded.ContainsKey(id) || sFt4Ph.ContainsKey(id) && sFt4Ph[id] != null;
                FC.Rec r;
                sFc.TryGetValue(id, out r);
                int w = DV.Sort(sDvFading.Contains(id), DV.ItemsBlock(sUdStash.Has(id), DvItemsOn(), DvFamily(d) != null), special, homeGone, sFt4Car.ContainsKey(id), r != null && (r.Handed || r.Pending != 0));
                if (w != DV.kDirect || r == null) return w;
                // the far career's pay applies now and EA's work alarms are in the file; FcTick takes it far again after the save
                if (!FcReflect()) return DV.kCareer;
                Career c = d.Occupation as Career;
                if (FC.ReattachRule(d.IsValidDescription, c != null && c == sFcJob[id] && c.CurLevel != null, FcPlayer(d), false, true, FcOn(), false) != FC.AStay) return DV.kCareer;
                FcSettle(id, d, c, FcNowH(), true);
                if (r.Pending != 0) return DV.kCareer;   // a level change needs the Sim
                FcReattach(id, FC.AReleased, FcNowH());
                return DV.kDirect;
            }
            catch (Exception x) { ShortcutLog("directsave: sort threw " + x.GetType().Name); return DV.kError; }
        }

        // before the fallback: what is armed leaves ids
        static void DvBeforeSave(bool travel, List<ulong> ids, Dictionary<ulong, SimDescription> desc)
        {
            if (!SaveGate.Shared()) DvClear();   // a save that overlaps a failed clear; never a running save's alarms
            if (!DvOn(travel)) return;
            sDv.Arm(ids, delegate(ulong id) { return DsDecide(desc[id]); }, delegate(ulong id) { return DvSort(id, desc[id]); },
                delegate(ulong id, double min)
                {
                    SimDescription d = desc[id];
                    AlarmHandle h = AlarmManager.Global.AddAlarm((float)min, TimeUnit.Minutes, d.SendSimHome, "SendSimHome", AlarmType.AlwaysPersisted, d);
                    sDvH[id] = h;
                    AlarmManager.Global.AlarmWillYield(h);   // EA runs it as its own task
                    return true;
                }, DvArmed, DvRemove);
        }

        // in the write step, after the settle: the NPCs that would be lost, else null
        // (ignored = EA ignores the result: written as it is, DsRefuse only tells)
        static string DvRecheck(bool ignored, bool move, bool there, string kind)
        {
            if (sDv.Ids.Count == 0) return null;
            List<ulong> unsure = new List<ulong>();
            string names = "";
            foreach (ulong id in sDv.Recheck(delegate(ulong i) { return DsDecide(SimDescription.Find(i)); }, DvArmed, DvRemove, unsure))
            {
                SimDescription d = SimDescription.Find(id);
                if (!DsMake(d, 1)) { DsAddName(ref names, d); ShortcutLog("directsave: lost alarm and no Sim: " + DsName(d)); }
            }
            foreach (ulong id in unsure) { SimDescription d = SimDescription.Find(id); DsAddName(ref names, d); ShortcutLog("directsave: cannot be read: " + DsName(d)); }
            if (names.Length == 0) return null;
            if (move) return SbMoveLost(names, there) ? names : null;
            if (ignored) { if (kind != CloudedSaveGuardCore.kHold) DsRefuse(names); return null; }   // the hold writes nothing
            return names;
        }

        // after the write, also a failed one
        static void DvClear()
        {
            if (sDv.Ids.Count == 0) return;
            int built = 0;   // Sims made during the save for an NPC whose alarm is in the file: must read 0
            foreach (ulong id in sDv.Ids) { SimDescription d = SimDescription.Find(id); if (d != null && DsHasSim(d)) built++; }
            int n = sDv.Ids.Count, left = sDv.Clear(DvRemove, DvArmed);
            sFcDue = true;   // the careers handed back for the file go far again
            string l = "directsave: alarms removed " + (n - left) + " left " + left + " built " + built;
            ShortcutLog(l); DiagLine(l);
        }

        // once, at a load with the clouding on, before UdReinstate: the file's alarms. Claimed first, removed second, so an early
        // save has the NPC either way. An alarm this misses fires as EA's.
        static void DvLoad()
        {
            AlarmManager am = AlarmManager.Global;
            FieldInfo q = typeof(AlarmManager).GetField("mTimerQueue", kInstAll);
            IEnumerable timers = am == null || q == null ? null : q.GetValue(am) as IEnumerable;
            if (timers == null) { ShortcutLog("directsave: load, no alarm list"); return; }
            List<KeyValuePair<AlarmHandle, SimDescription>> found = new List<KeyValuePair<AlarmHandle, SimDescription>>();
            foreach (object t in timers)
            {
                if (t == null) continue;
                Delegate cb = t.GetType().GetField("CallBack", kInstAll).GetValue(t) as Delegate;
                SimDescription d = cb == null ? null : cb.Target as SimDescription;
                if (d == null || cb.Method.Name != "SendSimHome" || t.GetType().GetField("ObjectRef", kInstAll).GetValue(t) != (object)d) continue;
                found.Add(new KeyValuePair<AlarmHandle, SimDescription>((AlarmHandle)t.GetType().GetField("Handle", kInstAll).GetValue(t), d));
            }
            int[] n = new int[3];
            foreach (KeyValuePair<AlarmHandle, SimDescription> e in found)
                try
                {
                    SimDescription d = e.Value;
                    int r = DV.LoadRule(IsPlayerDesc(d), DsHasSim(d), !d.IsValidDescription || d.IsDead || DsHome(d) == null);
                    n[r]++;
                    if (r == DV.kLeave) continue;
                    if (r == DV.kTake && !sDvHold.Contains(d))
                    {
                        DsClaim(d, null);   // the file's alarm says it is ours, also after a game restart
                        sDvHold.Add(d); sDvHoldUs = CbNowUs();
                    }
                    am.RemoveAlarm(e.Key);
                }
                catch (Exception x) { ShortcutLog("directsave: load threw " + x.GetType().Name); }   // EA's alarm does it
            string l = "directsave: load alarms " + found.Count + " taken " + n[DV.kTake] + " dropped " + n[DV.kDrop] + " left to EA " + n[DV.kLeave];
            ShortcutLog(l); DiagLine(l);
        }

        // once a frame: each NPC of the file goes straight back to far-held, no Sim built. The far model may start seconds after the
        // load: until then it is a claimed NPC (sDs: an early save keeps it). One that far-Sim cannot hold waits for its home.
        static void DvTick()
        {
            if (sDv.Ids.Count > 0 && !sSaveBarrier && !SaveInProgress()) DvClear();
            if (sDvHold.Count == 0 || sSaveBarrier || SaveInProgress() || !GameStates.IsLiveState) return;
            bool farOn = UhOn(), late = CbNowUs() - sDvHoldUs > 30000000;
            for (int i = sDvHold.Count - 1; i >= 0; i--)
            {
                SimDescription d = sDvHold[i];
                int r = DV.kHoldLater;
                try
                {
                    r = DV.HoldRule(DsDecide(d), Ft4AgeOk(d) && Ft4CareerOk(d), farOn, late);
                    if (r == DV.kHoldWait) continue;
                    ulong id = d.SimDescriptionId;
                    if (r == DV.kHoldFar && !sFt4.Has(id))
                    {
                        sFt4Pos[id] = Service.GetPositionInRandomLot(DsHome(d));   // the footpath beside its home (DsMake)
                        sFt4Desc[id] = d; sUhNoPh[id] = true; FteTake(d);
                        sFt4.Held(id, SimClock.CurrentTicks);
                        UhHomeOutAtHold(id); sUhWhy[id] = "load-direct";
                        sFcDue = true;
                        UdLog("clouded-desim: far-held sim=" + d.FullName + " why=load");
                    }
                }
                catch (Exception x) { ShortcutLog("directsave: hold threw " + x.GetType().Name); r = DV.kHoldLater; }
                sDvHold.RemoveAt(i);
                sDvHeldN[r]++;
                if (r == DV.kHoldLater) UdReinstateLater(d, DsHome(d));
                if (r == DV.kHoldEa) try { d.SendSimHome(); } catch (Exception) { }   // joined a household meanwhile: what its alarm did
            }
            if (sDvHold.Count > 0) return;
            string l = "directsave: load held " + sDvHeldN[DV.kHoldFar] + " wait-home " + sDvHeldN[DV.kHoldLater] + " not-needed " + sDvHeldN[DV.kHoldDone] + " left to EA " + sDvHeldN[DV.kHoldEa] + " built " + sDvBuilt;
            ShortcutLog(l); DiagLine(l);
        }
    }
}
