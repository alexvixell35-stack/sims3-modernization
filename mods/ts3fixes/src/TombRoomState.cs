using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/4600: three tomb / hidden-room room-state bugs, all ON (they restore EA's evident intent or guard a script error).
    //
    // [verified, decompiled TombRoomManager, TravelUtil, DrillHole, Windows.LookThrough]
    // tombadvbuff (A1). OnSimsRoomChanged, on any lot with a TombRoomManager (tomb lots, Bridgeport apartment buildings),
    //   removes BuffNames.Adventuring from every Sim that steps into a room outside the tomb table, whatever gave it. The
    //   tomb branch adds it with Origin.FromTombRoom for Adventurous Sims; the same buff also comes from travel
    //   (TravelUtil.AdventurousTraitBenefit, Origin.FromTravel, first visit to a destination) and from a good DrillHole
    //   outcome. Those are lost the first time the Sim walks outside on such a lot. Fix: during OnSimsRoomChanged's exit
    //   branch the removal of Adventuring is skipped when the Sim's buff did not come from a tomb room (BuffOrigin is not
    //   FromTombRoom). The tomb-type buffs (RemoveTombRoomBuff) are added only by this code, so they stay as EA wrote them.
    //   How: a pre-step marks the Sim's BuffManager for the call; a hook on BuffManager.RemoveElement(BuffNames) (chained
    //   with buffremovenoop's, ExactMemos.cs) skips Adventuring for that BuffManager only. OnSimsRoomChanged does not yield.
    // tombunfogguard (A5). UnfogRoom(short, Sim) indexes mTombRoomInfoTable[roomId] without a check when the room is not
    //   fogged, and IsRoomFogged is false for every room outside the table, so any room outside the table throws
    //   KeyNotFoundException. Reachable: Windows.LookThrough passes its test on a tomb-manager lot whenever the lot has a
    //   sliding bookcase, even when the window joins two rooms outside the table, and Run then calls UnfogRoom(adjoining
    //   room, Actor). A null Sim (EA's UnfogRoomContainingObject passes PlumbBob.SelectedActor) throws too. Fix: such
    //   calls return false (nothing to unfog).
    // tombunfogactive (A3). UnfogRoom(short, Sim) runs for every Sim on the lot (OnSimsRoomChanged's tomb branch,
    //   UnfogAdjacentRooms through arches and open doors, NotifyDoorChanged, window looks). When the room is fogged for the
    //   active household it fades the room in for the player and counts the walker's TombStats, but records the visit only
    //   for the walker's household. For a mummy, a sneaking NPC or a Sim of another household the room is then visible
    //   while IsRoomFogged still says fogged for the player (objects greyed, doors forbidden in route plans, camera level
    //   blocked), and the next RefogAppropriateRooms (household switch) fogs it again. Fix: for a Sim outside the selected
    //   Sim's household the visit is recorded for its own household (as EA does) and the room stays fogged; the player's
    //   own Sims unfog it as before. Buffs, sneak situations and events of the walker stay as EA wrote them.
    // Household Sims: tombadvbuff keeps their buff (a buff not taken away), tombunfogactive changes nothing for them.
    // Counters 41200-41219: 41200 tombadvbuff kept (buff not from a tomb room left on the Sim) / 41201 would / 41202 errors;
    // 41203 tombunfogguard returned false (room not in the table or no Sim) / 41204 would (EA throws) / 41205 errors;
    // 41206 tombunfogactive visit recorded, room left fogged (Sim outside the active household) / 41207 would / 41208 errors.
    // Check: TombRoomStateChecks.cs.
    public static partial class Fixes
    {
        const int kTrsAdvKept = 41200, kTrsAdvWould = 41201, kTrsAdvErr = 41202, kTrsGuard = 41203, kTrsGuardWould = 41204, kTrsGuardErr = 41205,
            kTrsActive = 41206, kTrsActiveWould = 41207, kTrsActiveErr = 41208;

        static BuffManager sTrsKeep;          // the BuffManager whose Adventuring buff OnSimsRoomChanged must not take
        delegate bool TrsFoggedFn(short room);
        static MethodInfo sTrsRoomId, sTrsFogged;

        static void ApplyTombRoomState()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
            if (ShortcutOn("tombadvbuff"))
            {
                sTrsRoomId = typeof(TombRoomManager).GetMethod("GetRoomId", any, null, new Type[] { typeof(IGameObject) }, null);
                if (sTrsRoomId == null) AppliedLog().Add("tombadvbuff: TombRoomManager.GetRoomId(IGameObject) not found, not patched");
                else if (Patch(typeof(TombRoomManager), "OnSimsRoomChanged", new Type[] { typeof(Sim), typeof(int), typeof(Lot) }, typeof(TrsRoomHook), "RoomHook", "RoomOrig"))
                    Patch(typeof(BuffManager), "RemoveElement", new Type[] { typeof(BuffNames) }, typeof(TrsBuffHook), "RemoveHook", "RemoveOrig");
            }
            if (ShortcutOn("tombunfogguard") || ShortcutOn("tombunfogactive"))
            {
                sTrsFogged = typeof(TombRoomManager).GetMethod("IsRoomFogged", any, null, new Type[] { typeof(short) }, null);
                if (sTrsFogged == null) AppliedLog().Add("tombunfogguard/tombunfogactive: TombRoomManager.IsRoomFogged(short) not found, not patched");
                else Patch(typeof(TombRoomManager), "UnfogRoom", new Type[] { typeof(short), typeof(Sim) }, typeof(TrsUnfogHook), "UnfogHook", "UnfogOrig");
            }
        }

        // Pure (also used by the check): does EA's exit branch take a buff it should leave? Only an Adventuring buff that
        // did not come from a tomb room, when the new room is outside the tomb table.
        internal static bool TrsKeepsBuff(bool hasBuff, Origin origin, bool roomInTable)
        {
            return hasBuff && origin != Origin.FromTombRoom && !roomInTable;
        }

        // Pure: what UnfogRoom(short, Sim) does. 0 EA's body, 1 return false (guard), 2 record the visit only (not active).
        internal static int TrsUnfogCase(bool inTable, bool simOk, bool walkerActive, bool foggedForActive)
        {
            if (!inTable || !simOk) return 1;
            if (!walkerActive && foggedForActive) return 2;
            return 0;
        }

        // Is s in the household that decides fog (EA's IsRoomFogged: the selected Sim's)? Unknown counts as yes (EA's body).
        static bool TrsActive(Sim s)
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || s.Household == null || sel.Household == null) return true;
            return ReferenceEquals(s.Household, sel.Household);
        }

        public class TrsRoomHook
        {
            public void RoomHook(Sim actor, int previousRoomId, Lot previousLot)
            {
                BuffManager prev = sTrsKeep, keep = null;
                if (actor != null && actor.BuffManager != null && !OnWorker())
                {
                    try
                    {
                        BuffInstance b = actor.BuffManager.GetElement(BuffNames.Adventuring);
                        if (b != null)
                        {
                            TombRoomManager m = (TombRoomManager)(object)this;
                            short room = (short)sTrsRoomId.Invoke(null, new object[] { actor });
                            if (TrsKeepsBuff(true, b.BuffOrigin, m.GetTombRoomInfo(room) != null))
                            {
                                if (ShortcutOn("tombadvbuff")) keep = actor.BuffManager;
                                else PatchCounters()[kTrsAdvWould]++;
                            }
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTrsAdvErr]++; keep = null; }
                }
                sTrsKeep = keep;
                try { RoomOrig(actor, previousRoomId, previousLot); }
                finally { sTrsKeep = prev; }
            }
            public void RoomOrig(Sim actor, int previousRoomId, Lot previousLot) { } // receives TombRoomManager.OnSimsRoomChanged's original body
        }

        public class TrsBuffHook
        {
            public void RemoveHook(BuffNames guid)
            {
                if (sTrsKeep != null && guid == BuffNames.Adventuring && ReferenceEquals(this, sTrsKeep))
                {
                    PatchCounters()[kTrsAdvKept]++;
                    return;
                }
                RemoveOrig(guid);
            }
            public void RemoveOrig(BuffNames guid) { } // receives BuffManager.RemoveElement(BuffNames)'s body (or buffremovenoop's hook, chained)
        }

        public class TrsUnfogHook
        {
            public bool UnfogHook(short roomId, Sim sim)
            {
                if (OnWorker()) return UnfogOrig(roomId, sim);
                int[] c = PatchCounters();
                TombRoomManager m = (TombRoomManager)(object)this;
                TombRoomInfo info;
                int what;
                try
                {
                    info = m.GetTombRoomInfo(roomId);
                    bool simOk = sim != null && sim.SimDescription != null;
                    bool active = !simOk || TrsActive(sim);
                    bool fogged = info != null && simOk && !active && ((TrsFoggedFn)Bind(typeof(TrsFoggedFn), m, sTrsFogged))(roomId);
                    what = TrsUnfogCase(info != null, simOk, active, fogged);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTrsGuardErr]++; return UnfogOrig(roomId, sim); }
                if (what == 1)
                {
                    if (!ShortcutOn("tombunfogguard")) { c[kTrsGuardWould]++; return UnfogOrig(roomId, sim); }
                    c[kTrsGuard]++;
                    return false;
                }
                if (what == 2)
                {
                    if (!ShortcutOn("tombunfogactive")) { c[kTrsActiveWould]++; return UnfogOrig(roomId, sim); }
                    try
                    {
                        info.SetWhetherOrNotHouseholdHasBeenToThisRoom(sim.SimDescription.HouseholdMembers, true);
                        c[kTrsActive]++;
                        return false;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kTrsActiveErr]++; return false; }
                }
                return UnfogOrig(roomId, sim);
            }
            public bool UnfogOrig(short roomId, Sim sim) { return false; } // receives TombRoomManager.UnfogRoom(short, Sim)'s original body
        }
    }
}
