using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // HiddenSafeSpotCheck (docs/552 sec 12, diagnostics only, no switch). Player report 2026-11-30: "bartenders still getting
    // stuck on hidden rooms" (a bartender in a black, unlit world-builder hidden room with a route-fail balloon). Checks for
    // the ways a bartender could stay in such a room with hiddenroomnpc / hiddenroomspawn on:
    //   scan     every hidden room (one per HiddenRoomMarker): portals, an FGL spot inside (StayInRoom), and whether EA's
    //            reset test (IsPointInLotSafelyRoutable, an anonymous adult route) accepts it. Accepted = a reset (EA,
    //            NRaas, StuckWatchdog, hiddenroomnpc) would leave a Sim inside. Bridgeport 2026-11-30: 0 of 82. Read-only.
    //   barslots every routing slot of every bar in a hidden or closed room (a slot snap or clip walk would land a Sim
    //            there). Bridgeport 2026-11-30: 0 of 120. Read-only.
    //   run      puts a bartender (a Bartender role Sim, else an adult NPC) in a hidden room (its bar's lot first), runs the
    //            reset placement once (AttemptToPutInSafeLocation: where it lands), then puts it back inside and registers it
    //            with HiddenRoomCheck's trap list so later "who" passes show hiddenroomnpc and the role's Tend re-push at
    //            work. Changes the world (repro bar-hidden-room-trap).
    public static partial class Fixes
    {
        public static object HiddenSafeSpotCheck(string what)
        {
            if (!GameStates.IsInWorld()) return "hiddensafespot: not in a world";
            string[] w = (what ?? "").Split(' ');
            if (w[0] == "scan") return HssScan(null);
            if (w[0] == "run") return HssRun(w.Length > 1 ? w[1] : "auto");
            if (w[0] == "barslots") return HssBarSlots();
            if (w[0] == "owreset") return HssOwReset(w.Length > 1 && w[1] == "hh");
            if (w[0] == "owresult") return HssOwResult();
            return "hiddensafespot <scan|barslots|run [lot hex|auto]|owreset [hh]|owresult>";
        }

        // barslots: every routing slot of every bar (customer and bartender sides) with its room; a slot in a hidden room or
        // in a room the probe cannot leave is a place a slot snap or clip walk (blockeduse, seatsnap) could put a Sim. Read-only.
        static object HssBarSlots()
        {
            Sim probe = HssProbe();
            StringBuilder sb = new StringBuilder();
            int bars = 0, slots = 0, bad = 0;
            foreach (BarAdvanced bar in Sims3.Gameplay.Queries.GetObjects<BarAdvanced>())
            {
                Lot lot = bar.LotCurrent;
                if (lot == null || lot.IsWorldLot) continue;
                bars++;
                Slot[] names = null;
                try { names = bar.GetRoutingSlots(); } catch (Exception) { }
                if (names == null) continue;
                foreach (Slot sl in names)
                {
                    slots++;
                    Vector3 p = bar.GetPositionOfSlot(sl);
                    int room = World.GetRoomId(p);
                    bool hid = !LotManager.RoomIdIsOutside(room) && lot.IsRoomHidden(room);
                    bool spotBad = HrSpotBad(p, probe);
                    if (!hid && !spotBad) continue;
                    bad++;
                    sb.Append(lot.Name).Append(' ').Append(bar.GetType().Name).Append(" 0x").Append(bar.ObjectId.Value.ToString("X")).Append(" slot 0x").Append(((uint)sl).ToString("X"))
                      .Append(" @").Append(Math.Round(p.x, 1)).Append(',').Append(Math.Round(p.z, 1)).Append(" room ").Append(room).Append(hid ? " hidden" : " closed").Append(" (bar room ").Append(bar.RoomId).Append(")\n");
                }
            }
            return "hiddensafespot barslots: bars " + bars + ", routing slots " + slots + ", in a hidden or closed room " + bad + "\n" + sb;
        }

        // owreset / owresult (repro owreset-hidden-room): the exact NRaas path owresethidden fixes. owreset picks a bartender
        // (a Bartender role Sim, else an adult NPC), takes a spot inside a hidden room on its bar's lot (else any lot) and
        // calls Overwatch's own StuckCheck.ResetTask.Perform(sim, spot, "Unroutable") as its route-fail check does with the
        // failed route's destination; the task runs one sim-minute later ("owreset hh": an active-household Sim instead, decision
        // 2026-12-03 docs/552 sec 13). owresult then says where the Sim stands:
        // BROKEN = in a hidden or closed room (Overwatch's FindRoutableLocation kept it there), FIXED = outside.
        static Sim sHssOwSim;
        static int sHssOwRoom;
        static Lot sHssOwLot;
        static int[] sHssOwC0;
        static object HssOwReset(bool hh)
        {
            string sw = "owresethidden " + (ShortcutOn("owresethidden") ? "on" : "off") + ", owresethiddenhhx " + (ShortcutOn("owresethiddenhhx") ? "on" : "off");
            if (sOwnPerform == null) return "hiddensafespot owreset: N/A (NRaas Overwatch StuckCheck.ResetTask not found), " + sw;
            List<KeyValuePair<Lot, HiddenRoomMarker>> rooms = new List<KeyValuePair<Lot, HiddenRoomMarker>>();
            HssScan(rooms);
            Sim sim = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.InWorld || s.Parent != null || s.SimInRabbitHolePosture) continue;
                if ((hh ? !IsPlayerSim(s) : !IsNpcSim(s)) || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.SimDescription.IsTombMummy || s == sHssOwSim) continue;
                bool bart = s.SimDescription.AssignedRole is Bartending.Bartender;
                if (sim == null || (bart && !(sim.SimDescription.AssignedRole is Bartending.Bartender))) sim = s;
            }
            if (sim == null) return "hiddensafespot owreset: no adult " + (hh ? "household Sim" : "NPC") + ", " + sw;
            Lot barLot = sim.SimDescription.AssignedRole != null && sim.SimDescription.AssignedRole.RoleGivingObject != null ? sim.SimDescription.AssignedRole.RoleGivingObject.LotCurrent : null;
            KeyValuePair<Lot, HiddenRoomMarker> pick = default(KeyValuePair<Lot, HiddenRoomMarker>);
            int pickRank = -1;
            foreach (KeyValuePair<Lot, HiddenRoomMarker> kv in rooms)
            {
                int rank = (kv.Key == barLot ? 4 : 0) + (kv.Value.Level == 0 ? 2 : 0) + (kv.Key.GetObjects<BarAdvanced>().Length > 0 ? 1 : 0);
                if (rank > pickRank) { pick = kv; pickRank = rank; }
            }
            if (pick.Key == null) return "hiddensafespot owreset: N/A (no hidden room with an FGL spot), " + sw;
            Vector3 spot = HssRoomSpot(pick.Value, sim);
            if (spot == Vector3.Invalid) spot = pick.Value.Position;
            sHssOwSim = sim; sHssOwRoom = pick.Value.RoomId; sHssOwLot = pick.Key;
            sHssOwC0 = (int[])PatchCounters().Clone();
            sOwnPerform.Invoke(null, new object[] { sim, spot, "Unroutable" });
            return "hiddensafespot owreset: " + sim.FullName + (sim.SimDescription.AssignedRole is Bartending.Bartender ? " (bartender of " + (barLot != null ? barLot.Name : "?") + ")" : hh ? " (household)" : " (npc)")
                + " now room " + sim.RoomId + " on " + (sim.LotCurrent != null ? sim.LotCurrent.Name : "?") + "; Overwatch ResetTask queued with its failed-route destination in hidden room " + sHssOwRoom
                + " on " + pick.Key.Name + " @" + Math.Round(spot.x, 1) + "," + Math.Round(spot.z, 1) + "; " + sw + "; read owresult after 1+ sim-minute";
        }

        static object HssOwResult()
        {
            Sim sim = sHssOwSim;
            if (sim == null || sim.HasBeenDestroyed) return "hiddensafespot owresult: N/A (no owreset Sim)";
            int[] c = PatchCounters();
            Lot now = sim.LotCurrent;
            int room = sim.RoomId;
            bool bad = HrSpotBad(sim.Position, sim);
            bool inRoom = now == sHssOwLot && room == sHssOwRoom;
            string d = sHssOwC0 == null ? "" : " (+" + (c[5124] - sHssOwC0[5124]) + " +" + (c[5125] - sHssOwC0[5125]) + " +" + (c[5126] - sHssOwC0[5126]) + " +" + (c[5127] - sHssOwC0[5127]) + ")";
            return "hiddensafespot owresult: " + sim.FullName + " lot " + (now != null ? now.Name : "none") + " room " + room + (inRoom ? " (the target hidden room)" : "")
                + " hidden=" + (now != null && !now.IsWorldLot && now.IsRoomHidden(room)) + " bad=" + bad + " doing " + (sim.CurrentInteraction != null ? sim.CurrentInteraction.GetType().Name : "nothing")
                + "; owresethidden " + (ShortcutOn("owresethidden") ? "on" : "off") + "; " + (bad ? "BROKEN (Overwatch's reset left the Sim in a hidden or closed room)" : "FIXED (the Sim stands outside the hidden room)")
                + "; counters 5124-5127: " + c[5124] + " " + c[5125] + " " + c[5126] + " " + c[5127] + d + ", 5140 prevented " + c[5140] + (sHssOwC0 == null ? "" : " (+" + (c[5140] - sHssOwC0[5140]) + ")") + ", 5141 " + c[5141];
        }

        static Sim HssProbe()
        {
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.IsHuman && s.SimDescription.TeenOrAbove && IsNpcSim(s)) return s;
            return null;
        }

        // The spot in a marker's room FGL finds (StayInRoom), or Invalid.
        static Vector3 HssRoomSpot(HiddenRoomMarker m, Sim probe)
        {
            Vector3 pos, fwd;
            World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(m.Position, FindGoodLocationBooleans.StayInRoom | FindGoodLocationBooleans.PreferEmptyTiles);
            if (!GlobalFunctions.FindGoodLocation(probe, fgl, out pos, out fwd)) return Vector3.Invalid;
            return World.GetRoomId(pos) == m.RoomId ? pos : Vector3.Invalid;
        }

        static object HssScan(List<KeyValuePair<Lot, HiddenRoomMarker>> rooms)
        {
            Sim probe = HssProbe();
            if (probe == null) return "hiddensafespot scan: no NPC probe";
            StringBuilder sb = new StringBuilder();
            int n = 0, withDoor = 0, spots = 0, acc = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                HiddenRoomMarker[] ms = lot.GetObjects<HiddenRoomMarker>();
                if (ms.Length == 0) continue;
                int bars = lot.GetObjects<BarAdvanced>().Length;
                foreach (HiddenRoomMarker m in ms)
                {
                    n++;
                    int portals = 0;
                    try { portals = lot.GetObjectsInRoom<IPortalConnectionObject>(m.RoomId).Count; } catch (Exception) { }
                    if (portals > 0) withDoor++;
                    Vector3 spot = HssRoomSpot(m, probe);
                    if (spot == Vector3.Invalid) continue;
                    spots++;
                    bool ok = probe.IsPointInLotSafelyRoutable(lot, spot);
                    if (ok) acc++;
                    if (rooms != null) rooms.Add(new KeyValuePair<Lot, HiddenRoomMarker>(lot, m));
                    if (ok || bars > 0)
                        sb.Append(lot.Name).Append(" (").Append(lot.LotId.ToString("X")).Append(") room ").Append(m.RoomId).Append(" level ").Append(m.Level)
                          .Append(" portals ").Append(portals).Append(" bars ").Append(bars).Append(": EA safe-spot test ").Append(ok ? "accepts " : "rejects ")
                          .Append(Math.Round(spot.x, 1)).Append(',').Append(Math.Round(spot.z, 1)).Append('\n');
                }
            }
            return "hiddensafespot scan: hidden rooms " + n + ", with portals " + withDoor + ", with an FGL spot " + spots + ", spot accepted by EA's reset test " + acc + "\n" + sb;
        }

        static object HssRun(string which)
        {
            List<KeyValuePair<Lot, HiddenRoomMarker>> rooms = new List<KeyValuePair<Lot, HiddenRoomMarker>>();
            HssScan(rooms);
            string sw = "hiddenroomnpc " + (ShortcutOn("hiddenroomnpc") ? "on" : "off") + ", hiddenroomspawn " + (ShortcutOn("hiddenroomspawn") ? "on" : "off");
            Sim sim = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.InWorld || s.Parent != null || s.SimInRabbitHolePosture) continue;
                if (!IsNpcSim(s) || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.SimDescription.IsTombMummy) continue;
                if (sHrTrapped.ContainsKey(s.SimDescription.SimDescriptionId)) continue;  // a fresh Sim per run
                bool bart = s.SimDescription.AssignedRole is Bartending.Bartender;
                if (sim == null || (bart && !(sim.SimDescription.AssignedRole is Bartending.Bartender))) sim = s;
            }
            if (sim == null) return "hiddensafespot run: no adult NPC, " + sw;
            Lot barLot = sim.SimDescription.AssignedRole != null && sim.SimDescription.AssignedRole.RoleGivingObject != null ? sim.SimDescription.AssignedRole.RoleGivingObject.LotCurrent : null;
            KeyValuePair<Lot, HiddenRoomMarker> pick = default(KeyValuePair<Lot, HiddenRoomMarker>);
            int pickRank = -1;
            foreach (KeyValuePair<Lot, HiddenRoomMarker> kv in rooms)
            {
                if (which != "auto" && kv.Key.LotId.ToString("X") != which.ToUpperInvariant()) continue;
                int rank = (kv.Key == barLot ? 4 : 0) + (kv.Value.Level == 0 ? 2 : 0) + (kv.Key.GetObjects<BarAdvanced>().Length > 0 ? 1 : 0);
                if (rank > pickRank) { pick = kv; pickRank = rank; }
            }
            if (pick.Key == null) return "hiddensafespot run: N/A (no hidden room with an FGL spot" + (which != "auto" ? " on " + which : "") + "), " + sw;
            Lot lot = pick.Key; HiddenRoomMarker m = pick.Value;
            Vector3 spot = HssRoomSpot(m, sim);
            if (spot == Vector3.Invalid) spot = m.Position;
            bool eaOk = sim.IsPointInLotSafelyRoutable(lot, spot);
            sim.InteractionQueue.CancelAllInteractions();
            if (sim.Posture != sim.Standing) sim.Posture = sim.Standing;
            sim.SetPosition(spot);
            sim.RemoveFromWorld();
            sim.AddToWorld();
            sim.SimRoutingComponent.ForceUpdateDynamicFootprint();
            int before = sim.RoomId;
            bool inBefore = sim.LotCurrent == lot && before == m.RoomId;
            bool put = sim.AttemptToPutInSafeLocation(false);
            Lot now = sim.LotCurrent;
            int room = sim.RoomId;
            bool stillIn = now == lot && room == m.RoomId;
            bool hiddenNow = now != null && !now.IsWorldLot && now.IsRoomHidden(room);
            string verdict = !inBefore ? "N/A (placement missed the room)" : stillIn || hiddenNow ? "BROKEN (the reset left the Sim in the hidden room)" : "FIXED (the reset placed the Sim outside the hidden room)";
            // follow-up: trap it again (no reset) for hiddenroomnpc / the role to act on; "who" reports it
            sim.SetPosition(spot); sim.RemoveFromWorld(); sim.AddToWorld(); sim.SimRoutingComponent.ForceUpdateDynamicFootprint();
            HrWatchStart();
            sHrTrapped[sim.SimDescription.SimDescriptionId] = new HrTrapped { Sim = sim, Lot = lot, Room = m.RoomId, AtTicks = SimClock.CurrentTicks, AtReal = DateTime.Now };
            return "hiddensafespot run: " + sim.FullName + (sim.SimDescription.AssignedRole is Bartending.Bartender ? " (bartender of " + (barLot != null ? barLot.Name : "?") + ")" : " (npc)")
                + " put in hidden room " + before + " level " + m.Level + " on " + lot.Name + " (" + lot.LotId.ToString("X") + ")" + (inBefore ? "" : " NOT in the room")
                + ", EA safe-spot test " + (eaOk ? "accepts" : "rejects") + " that spot; reset placement " + (put ? "ok" : "false") + " -> lot " + (now != null ? now.Name : "none") + " room " + room
                + " hidden=" + hiddenNow + "; " + sw + "; " + verdict + "; trapped again for who";
        }
    }
}
