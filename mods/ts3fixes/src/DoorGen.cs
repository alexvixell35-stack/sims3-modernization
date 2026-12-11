using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Door-answer generation for ts3native's [RouteSnap] DoorMemoX=3 (hostcalls.cpp): the native memo reuses another job's
    // "unlocked" door answer only while nothing it depends on changed. Its own generation covers the portal ICs, lot world events
    // and the global event 59 delegate. This adds the managed inputs of Lot.OnPortalPathPlan / CommonDoor.IsAllowedThrough that
    // change on the sim thread without any of those: each setter below sends UserDiag op 36 (lo 0 = bump) right after EA's body,
    // so the native generation moves before any later ask is served. Switch "doorgen" (default off): on at world load it also
    // sends op 36 lo 1 (armed); DoorMemoX=3 acts only once armed, so a package without this file (or the switch off) never
    // gets mode 3's memo. Observe-and-bump only: every hooked body runs unchanged.
    // Covered: lock type / owner / one-way room (both SetLockTypeAndOwner overloads), owner lists (SetLockTypeOwnerList,
    // AddToOwnerList, RemoveFromOwnerList), greeting (Household.AddGreetedLotToHousehold / RemoveGreetedLotForHousehold),
    // per-lot portal handlers (Lot.PortalPathPlan add / remove: PrivacySituation and mods, also the 2nd+ handler, which
    // SetPortalLockStatus does not report; a lot with such a handler is held out of the memo, DoorGenHold; docs/729: with
    // ts3native [RouteSnap] DoorHoldRooms only the room a privacy situation's Sim stands in), household membership (Household.Add / Remove: SelectedHousehold locks).
    // Also covered: fire on the lot (FireManager.RegisterFire / UnregisterFire, the OnFire / Torched buffs' OnAddition /
    // OnRemoval: Lot.IsFireOnLot), Sim.SimFlags.IgnoreDoorLocks (Sim.FlagSet with that bit), tomb mummy (OccultManager
    // AddOccultType / RemoveOccultType; its NPC-household half is Household.Add / Remove above), proprietor and every other role
    // (Role.CreateRole, Role.RemoveSimFromRole, RoleManagerTask.FillInWorldRole, which clears other Sims' roles), resort VIP data
    // and closing (ResortManager set_Closed, DoUpdate when Closed changed, CreateNewVIPDoorGroup, RemoveDoorFromVIPRoom,
    // FindVIPRoomData when it created a row, RefreshVIPRooms, VIPRoomData.AddGuest / RemoveGuest), gender, age and visible
    // pregnancy (SimDescription set_Gender / set_Age / set_IsVisuallyPregnant: gender doors, diving board), every household
    // change (SimDescription.OnHouseholdChanged: also the pet pool's and temporary households' paths) and Sim.set_Service,
    // the owner-list cleanup CommonDoor.HouseholdSimChanged and the pool writers PetPool.UpdateSimDescriptionId / Copy.
    // docs/585 §9: ts3native keeps a row only for an answer this file vouched for during that very ask (DoorGenMemoNote):
    // doors with their own rule (single-gender doors follow the clock), special portals, routers that are no Sim, Sims
    // outside the ordinary class and resort lots are always asked live, so their inputs need no hook here.
    // Not covered: inputs of portal types with their own IsAllowedThrough beyond these (elevators, box stalls, horse jumps,
    // spiral stairs, pools, tube elevators, ladders) and world-switch role teardown (RoleManager.DestroyAllRoleBots: travel
    // starts a new world and table). Those stay on the native 1-in-8 re-ask, the self-disable and DoorMemoXMs.
    public static partial class Fixes
    {
        const int kDoorGenOp = 36;
        static bool sDoorGenOn;

        // r5-doors F2: the swaps without which a lock, owner-list or handler change would go unbumped. One refused = the
        // native memo is never armed (DoorGenWorldLoad), and the log names it.
        static string sDgMustMissing = "";
        static void DgMust(string name, bool patched) { if (!patched) sDgMustMissing = EpJoin(sDgMustMissing, name); }

        static void ApplyDoorGen()
        {
            DgMust("SetLockTypeAndOwner/2", Patch(typeof(CommonDoor), "SetLockTypeAndOwner", new Type[] { typeof(CommonDoor.tLock), typeof(SimDescription) }, typeof(DoorGenDoorHook), "Lock2Hook", "Lock2Orig"));
            DgMust("SetLockTypeAndOwner/3", Patch(typeof(CommonDoor), "SetLockTypeAndOwner", new Type[] { typeof(CommonDoor.tLock), typeof(SimDescription), typeof(int) }, typeof(DoorGenDoorHook), "Lock3Hook", "Lock3Orig"));
            DgMust("SetLockTypeOwnerList", Patch(typeof(CommonDoor), "SetLockTypeOwnerList", new Type[] { typeof(List<SimDescription>) }, typeof(DoorGenDoorHook), "ListHook", "ListOrig"));
            DgMust("AddToOwnerList", Patch(typeof(CommonDoor), "AddToOwnerList", new Type[] { typeof(Sim) }, typeof(DoorGenDoorHook), "AddHook", "AddOrig"));
            DgMust("RemoveFromOwnerList", Patch(typeof(CommonDoor), "RemoveFromOwnerList", new Type[] { typeof(Sim) }, typeof(DoorGenDoorHook), "RemoveHook", "RemoveOrig"));
            Patch(typeof(Household), "AddGreetedLotToHousehold", new Type[] { typeof(Lot), typeof(ObjectGuid) }, typeof(DoorGenHouseholdHook), "GreetHook", "GreetOrig");
            Patch(typeof(Household), "RemoveGreetedLotForHousehold", new Type[] { typeof(Lot), typeof(ObjectGuid) }, typeof(DoorGenHouseholdHook), "UngreetHook", "UngreetOrig");
            Patch(typeof(Household), "Add", new Type[] { typeof(SimDescription) }, typeof(DoorGenHouseholdHook), "AddHook", "AddOrig");
            Patch(typeof(Household), "Remove", new Type[] { typeof(SimDescription) }, typeof(DoorGenHouseholdHook), "RemoveHook", "RemoveOrig");
            DgMust("Lot.add_PortalPathPlan", Patch(typeof(Lot), "add_PortalPathPlan", new Type[] { typeof(PortalPathPlanHandler) }, typeof(DoorGenLotHook), "AddHook", "AddOrig"));
            DgMust("Lot.remove_PortalPathPlan", Patch(typeof(Lot), "remove_PortalPathPlan", new Type[] { typeof(PortalPathPlanHandler) }, typeof(DoorGenLotHook), "RemoveHook", "RemoveOrig"));
            // fire
            Patch(typeof(FireManager), "RegisterFire", new Type[] { typeof(Fire), typeof(LotLocation) }, typeof(DoorGenFireHook), "RegHook", "RegOrig");
            Patch(typeof(FireManager), "UnregisterFire", new Type[] { typeof(Fire) }, typeof(DoorGenFireHook), "UnregHook", "UnregOrig");
            Patch(typeof(BuffOnFire), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(DoorGenBuffHook), "AddHook", "AddOrig");
            Patch(typeof(BuffOnFire), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(DoorGenBuffHook), "RemHook", "RemOrig");
            Patch(typeof(BuffTorched), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(DoorGenBuffHook2), "AddHook", "AddOrig");
            Patch(typeof(BuffTorched), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(DoorGenBuffHook2), "RemHook", "RemOrig");
            // IgnoreDoorLocks
            Patch(typeof(Sim), "FlagSet", new Type[] { typeof(Sim.SimFlags), typeof(bool) }, typeof(DoorGenSimHook), "FlagHook", "FlagOrig");
            // docs/585 §8: a Sim's household on every path (pet pool, temporary households) and its service
            Patch(typeof(SimDescription), "OnHouseholdChanged", new Type[] { typeof(Household), typeof(bool) }, typeof(DoorGenDescHook), "HouseholdHook", "HouseholdOrig");
            Patch(typeof(Sim), "set_Service", new Type[] { typeof(Service) }, typeof(DoorGenSimHook), "ServiceHook", "ServiceOrig");
            // occults (tomb mummy)
            Patch(typeof(OccultManager), "AddOccultType", new Type[] { typeof(OccultTypes), typeof(bool), typeof(bool), typeof(bool), typeof(OccultBaseClass) }, typeof(DoorGenOccultHook), "AddHook", "AddOrig");
            Patch(typeof(OccultManager), "RemoveOccultType", new Type[] { typeof(OccultTypes) }, typeof(DoorGenOccultHook), "RemHook", "RemOrig");
            // roles
            Patch(typeof(Role), "CreateRole", new Type[] { typeof(RoleData), typeof(SimDescription), typeof(IRoleGiver) }, typeof(DoorGenRoleHook), "CreateHook", "CreateOrig");
            Patch(typeof(Role), "RemoveSimFromRole", Type.EmptyTypes, typeof(DoorGenRoleHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(RoleManagerTask), "FillInWorldRole", new Type[] { typeof(Role.RoleType), typeof(IRoleGiver), typeof(List<SimDescription>), typeof(List<SimDescription>) }, typeof(DoorGenRoleTaskHook), "FillHook", "FillOrig");
            // service workers: CommonDoor.IsAllowedThrough lets a Sim with a Service through some locks (issue #438, aptbig mismatch)
            Patch(typeof(Sims3.Gameplay.Services.Service), "EndService", new Type[] { typeof(SimDescription) }, typeof(DoorGenServiceHook), "EndHook", "EndOrig");
            Patch(typeof(Sims3.Gameplay.Services.Service), "CreateNpcSim", new Type[] { typeof(SimDescription), typeof(Vector3) }, typeof(DoorGenServiceHook), "NpcHook", "NpcOrig");
            // resort VIP data and closing
            Patch(typeof(ResortManager), "set_Closed", new Type[] { typeof(bool) }, typeof(DoorGenResortHook), "ClosedHook", "ClosedOrig");
            Patch(typeof(ResortManager), "DoUpdate", Type.EmptyTypes, typeof(DoorGenResortHook), "UpdateHook", "UpdateOrig");
            Patch(typeof(ResortManager), "CreateNewVIPDoorGroup", new Type[] { typeof(ulong), typeof(ObjectGuid) }, typeof(DoorGenResortHook), "GroupHook", "GroupOrig");
            Patch(typeof(ResortManager), "RemoveDoorFromVIPRoom", new Type[] { typeof(ObjectGuid) }, typeof(DoorGenResortHook), "RemDoorHook", "RemDoorOrig");
            Patch(typeof(ResortManager), "FindVIPRoomData", new Type[] { typeof(ulong), typeof(bool) }, typeof(DoorGenResortHook), "FindHook", "FindOrig");
            Patch(typeof(ResortManager), "RefreshVIPRooms", Type.EmptyTypes, typeof(DoorGenResortHook), "RefreshHook", "RefreshOrig");
            Patch(typeof(ResortManager.VIPRoomData), "AddGuest", new Type[] { typeof(ulong) }, typeof(DoorGenVipHook), "AddHook", "AddOrig");
            Patch(typeof(ResortManager.VIPRoomData), "RemoveGuest", new Type[] { typeof(ulong) }, typeof(DoorGenVipHook), "RemHook", "RemOrig");
            // gender, age, visible pregnancy
            Patch(typeof(SimDescription), "set_Gender", new Type[] { typeof(CASAgeGenderFlags) }, typeof(DoorGenDescHook), "GenderHook", "GenderOrig");
            Patch(typeof(SimDescription), "set_Age", new Type[] { typeof(CASAgeGenderFlags) }, typeof(DoorGenDescHook), "AgeHook", "AgeOrig");
            Patch(typeof(SimDescription), "set_IsVisuallyPregnant", new Type[] { typeof(bool) }, typeof(DoorGenDescHook), "PregHook", "PregOrig");
            // docs/585 §9: the owner-list cleanup when a Sim leaves the lot's household (EA's direct mOwnerList.Remove, no setter),
            // and the pet pool writers that make a Sim a stray without a household change (an id renumbered, a pool copied in)
            DgMust("HouseholdSimChanged", Patch(typeof(CommonDoor), "HouseholdSimChanged", new Type[] { typeof(Sims3.Gameplay.CAS.HouseholdEvent), typeof(IActor), typeof(Household) }, typeof(DoorGenDoorHook), "OwnerGoneHook", "OwnerGoneOrig"));
            Patch(typeof(PetPool), "UpdateSimDescriptionId", new Type[] { typeof(ulong), typeof(ulong) }, typeof(DoorGenPoolHook), "RenumberHook", "RenumberOrig");
            Patch(typeof(PetPool), "Copy", new Type[] { typeof(PetPool) }, typeof(DoorGenPoolHook), "CopyHook", "CopyOrig");
        }

        // docs/585 §9: the hook after LotManager.PortalLockedCallback (DoorShare.cs DoorShareCbHook) calls this for every
        // "unlocked" answer, inside the served call, so ts3native's worker reads the note right after its own live ask. Sub 3 =
        // the answer depends only on inputs this file bumps: the lot runs the game's handler alone and event 59 the game's
        // callback alone, the router is a Sim of DoorShare's ordinary class (no horse, stray, tomb mummy, proprietor, service,
        // IgnoreDoorLocks), and the portal is a Door with CommonDoor's own rule on a lot that is no resort, or a portal no rule
        // of the handler names. Sub 4 = anything else, kept live by ts3native: a single-gender door (its rule reads
        // Lot.IsOpenVenue, the clock: bp-vbowner 11-24, the bouncer at The Prosper Room, 2 -> 1 within 25 ms with no bump), a
        // turnstile, a secret or non-animated door, elevators, poles, ladders, pools, a router that is no Sim, a resort lot
        // (VIP rooms read real estate and services), a lot with a privacy or mod handler. An error = sub 4.
        // Why ordinary-only puts are enough for the Sim side: a Sim leaving the class (service ends, role ends, flag cleared)
        // only ever restricts back to the answer it had while ordinary; entering it from outside starts with no row; becoming a
        // stray (household or pool: bumped), a tomb mummy (occult: bumped) are the only ordinary -> locked paths.
        static int sDgSkipNotes;
        static readonly Dictionary<Type, bool> sDgSkipTypes = new Dictionary<Type, bool>();
        static void DoorGenMemoNote(ulong lotId, ulong simId, ulong portalId, int from, int to)
        {
            uint h = DoorShareCore.NoteHash(portalId, simId, from, to);
            string why = null;
            GameObject p = null;
            try
            {
                Lot lot = LotManager.GetLot(lotId);
                Sim actor = new ObjectGuid(simId).ObjectFromId<Sim>();
                p = new ObjectGuid(portalId).ObjectFromId<GameObject>();
                Door door = p as Door;
                if (lot == null || p == null) why = "no lot or portal";
                else if (!DshLotPureFor(lot, to) || !DshWorldPure()) why = "extra handler";
                else if (actor == null) why = "router is no Sim";
                else if (DshWhy(actor) != 0) why = "Sim not ordinary";
                else if (DshSpecial(p)) why = "special portal";
                else if (door != null && !DshCommonRule(door.GetType())) why = "own door rule";
                else if (door != null && (door.LotCurrent == null || door.LotCurrent.CommercialLotSubType == CommercialLotSubType.kEP10_Resort)) why = "resort lot";
            }
            catch (ResetException) { throw; }
            catch (Exception) { why = "error"; }
            try { DiagSend(kDoorGenOp, h, why == null ? (ushort)3 : (ushort)4); } catch (Exception) { }
            sDgVerdicts[DgWhyIndex(why)]++;
            if (why == null || p == null || sDgSkipNotes >= 40) return;
            try
            {
                Type t = p.GetType();
                if (sDgSkipTypes.ContainsKey(t)) return;
                sDgSkipTypes[t] = true;
                sDgSkipNotes++;
                DiagLine("doorgen: memo skips " + t.Name + " 0x" + portalId.ToString("X16") + " on lot 0x" + lotId.ToString("X16") + " (" + why + ")");
            }
            catch (Exception) { }
        }

        // world load: read the switch once and arm the native side (op 36 lo 1); off = nothing is sent all session
        public static void DoorGenWorldLoad()
        {
            sDoorGenOn = ShortcutOn("doorgen");
            if (sDoorGenOn && sDgMustMissing.Length != 0)
            {
                sDoorGenOn = false;  // nothing is armed, nothing is sent: ts3native asks every door live
                DiagLine("doorgen: NOT armed, hooks refused: " + sDgMustMissing);
            }
            sDgSwapOn = sDgSwapReady && ShortcutOn("doorgenholdswap");  // DoorMirror's one-handler flag reads it without doorgen too
            sDgPrivacySeen = 0; sDgRoomsSaid = false; sDgRoomSendsAtLoad = sDgRoomSends;
            if (!sDoorGenOn) return;
            DoorGenSend(1);
            sDgHeld.Clear();  // native cleared its holds on arm
            sDgRoomLots.Clear();
            // docs/729: sub 8 = "room lists on?"; 0 = yes (a ts3native without them answers 1 to every op 36 call)
            sDgRooms = false;
            try { sDgRooms = !DiagSend(kDoorGenOp, 0u, 8) && DiagSend(0, 0); } catch (Exception) { sDgRooms = false; }
            if (sDgRoomListener != null) { EventTracker.RemoveListener(sDgRoomListener); sDgRoomListener = null; }
            if (sDgRooms) sDgRoomListener = EventTracker.AddListener(EventTypeId.kRoomChanged, DgOnRoomChanged);
            DiagLine("doorgen: room holds " + (sDgRooms ? "on (ts3native DoorHoldRooms=1): a privacy situation holds its Sim's room, a single-gender door holds no lot" : "off: lots are held whole"));
            if (sDgSwapReady) DiagLine("doorgenholdswap: " + (sDgSwapOn ? "on (docs/899): handlers are read by method, the game's Sim handler under our own swap holds no lot" : "off (not ready or switched off): handlers are read by class and name"));
            foreach (Lot lot in LotManager.AllLots) DoorGenHold(lot);  // privacy situations restored before the switch was read
            if (sDgRooms) AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, DgRoomsCheck, 1f, TimeUnit.Minutes, "ts3fixes doorgen room check", AlarmType.NeverPersisted, null);
            AlarmManager.Global.AddAlarmRepeating(10f, TimeUnit.Minutes, DoorGenPoll, 10f, TimeUnit.Minutes, "ts3fixes doorgen mismatch names", AlarmType.NeverPersisted, null);
        }

        // ts3native keeps the last door memo x mismatch (op 42, hostcalls.cpp DmxKeyOp) until read: every 10 sim minutes this
        // names its lot, Sim and door while they likely still exist, to find the input DoorGen misses (issue #438). One bit per
        // DiagSend (it returns a bool): 352 calls per mismatch; native keeps one waiting at most, an older one answers 0.
        const int kDoorKeyOp = 42;
        static void DoorGenPoll()
        {
            try
            {
                // shortcut: gender doors placed (or lot types changed) after world load are held up to 10 sim minutes late; hook
                // door placement if a mismatch ever names one
                foreach (Lot lot in LotManager.AllLots)
                    if (DoorGenHold(lot)) DoorGenBumpLot(DoorShareCore.kSrcLotHandler, lot);  // r5-doors F7: a hold resent here bumps like every other caller's
                // r5-doors F1: EventTracker drops a listener whose call threw (a reset inside DgOnRoomChanged), so it is put back here
                if (sDgRooms && sDgRoomListener != null) { EventTracker.RemoveListener(sDgRoomListener); sDgRoomListener = EventTracker.AddListener(EventTypeId.kRoomChanged, DgOnRoomChanged); }
                DgRoomsVerdictLine();
                DgNotesLine();
                if (!DiagSend(kDoorKeyOp, 0, 0)) return;
                uint[] w = new uint[11];
                for (uint b = 0; b < 352; b++) if (DiagSend(kDoorKeyOp, b, 1)) w[b >> 5] |= 1u << (int)(b & 31);
                DiagSend(kDoorKeyOp, 0, 2);
                DiagLine("doorgen mismatch: live answer " + w[9] + ", memo " + w[10] + ", lot " + DgName(w[0], w[1]) + ", Sim " + DgName(w[2], w[3])
                    + ", door " + DgName(w[4], w[5]) + ", rooms " + w[6] + " " + w[7] + ", initialLocked " + w[8]);
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
        }

        static string DgName(uint lo, uint hi)
        {
            ulong id = (ulong)hi << 32 | lo;
            string s = id.ToString("X16");
            try
            {
                object o = GameObject.GetObject(new ObjectGuid(id));
                Sim sim = o as Sim;
                if (sim != null)
                    return s + " " + sim.FullName + " (" + (sim.Household != null ? "household " + sim.Household.Name : "no household")
                        + (sim.Service != null ? ", service " + sim.Service.GetType().Name : "")
                        + (sim.SimDescription.AssignedRole != null ? ", role " + sim.SimDescription.AssignedRole.Type : "")
                        + (sim.SimDescription.IsStray ? ", stray" : "") + ")";
                CommonDoor d = o as CommonDoor;
                if (d != null) return s + " " + d.GetType().Name + " (lock " + d.LockType + ")";
                Lot l = o as Lot;
                if (l == null && o == null) l = LotManager.GetLot(id);
                if (l != null) return s + " lot '" + l.Name + "'" + (l.IsResidentialLot ? " (residential)" : "");
                if (o != null) return s + " " + o.GetType().Name;
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
            return s + " (not found)";
        }

        // A lot's PortalPathPlan handlers beyond EA's Sim.OnPortalPathPlan (PrivacySituation, mods) answer from the asking Sim's
        // current interaction, which nothing bumps: the native memo leaves such a lot alone (op 36 hi 1 = held, 2 = free; key is
        // the lot id's low dword). Unknown (field missing, error) = held.
        // Also held: a non-residential lot with a gender door. DoorSingleGender.IsAllowedThrough stops the other gender there only
        // while Lot.IsOpenVenue(), which reads SimClock: the answer flips at opening and closing time with no input to bump
        // (Banzai Lounge bouncer, doorhunt 2026-11-24). Sent only on a change: each send bumps the native generation.
        // docs/729 (ts3native [RouteSnap] DoorHoldRooms, asked at the arm: sDgRooms): EA's PrivacySituation.OnPortalPathPlan
        // returns at once unless args.RoomTo is the room its SyncTarget stands in [verified, decompiled], so a lot whose extra
        // handlers are all that method holds those rooms only (op 36 hi 9 = start a list for the lot, 10 = a room, 11 = commit);
        // DgOnRoomChanged follows the Sims. A handler that is not EA's, a situation without a Sim or more than kHoldRoomMax
        // of them hold the whole lot. With room lists on, a single-gender door holds no lot: its own answers are never vouched
        // for (DoorGenMemoNote: "own door rule") and no other door's answer reads the clock.
        static FieldInfo sDgLotHandlers;
        class DgHold
        {
            public Lot lot;
            public bool whole;
            public int n;                                                             // rooms held (whole = false)
            public readonly ushort[] rooms = new ushort[DoorShareCore.kHoldRoomMax];
            public readonly Sim[] sims = new Sim[DoorShareCore.kHoldRoomMax];         // the Sim each room follows
            public object list;                                                       // the handler list object this was read from
        }
        static readonly Dictionary<ulong, DgHold> sDgHeld = new Dictionary<ulong, DgHold>();  // lot id -> hold state last sent
        static readonly List<DgHold> sDgRoomLots = new List<DgHold>();  // the states with a room list (few: one per privacy lot)
        static readonly List<Lot> sDgMoved = new List<Lot>();
        static bool sDgRooms;
        static EventListener sDgRoomListener;
        static readonly ushort[] sDgNewRooms = new ushort[DoorShareCore.kHoldRoomMax];
        static readonly Sim[] sDgNewSims = new Sim[DoorShareCore.kHoldRoomMax];
        static int sDgRoomSends, sDgRoomMoves, sDgRoomVouched, sDgRoomRefused, sDgRoomHealed;
        static readonly int[] sDgVerdicts = new int[9];
        static readonly string[] sDgWhyNames = { "vouched", "no lot or portal", "extra handler", "router is no Sim", "Sim not ordinary", "special portal", "own door rule", "resort lot", "error" };
        static int DgWhyIndex(string why)
        {
            if (why == null) return 0;
            for (int i = 1; i < sDgWhyNames.Length; i++) if (sDgWhyNames[i] == why) return i;
            return sDgWhyNames.Length - 1;
        }

        // every 10 sim minutes (DoorGenPoll): what the "unlocked" answers of live door asks were, by doorgen's verdict
        static void DgNotesLine()
        {
            string s = "doorgen notes:";
            for (int i = 0; i < sDgWhyNames.Length; i++) s += (i == 0 ? " " : ", ") + sDgWhyNames[i] + " " + sDgVerdicts[i];
            DiagLine(s + "; room holds " + (sDgRooms ? "on" : "off") + ": lists sent " + sDgRoomSends + ", Sim room changes followed " + sDgRoomMoves
                + ", lots with rooms now " + sDgRoomLots.Count + ", asks on such a lot vouched (room not held) " + sDgRoomVouched + ", refused (held room) "
                + sDgRoomRefused + ", lists found stale at an ask and resent " + sDgRoomHealed + ", by the minute check " + sDgRoomLate);
        }

        // doorgenholdswap (docs/899, DoorGenSwapCore.cs; tuning kDoorGenHoldSwap, off): the handler list is read by method
        // identity, so the game's Sim handler is still known after portalask swapped it. No swap of its own: the two method
        // handles are resolved only when the tuning is True at load (ApplyDoorGenHoldSwap, from ApplyTuned), and the switch is
        // read once per world with doorgen's (a flip inside a load would leave native holds sent under the other rule).
        // Three readers, one test (DgHandlerKind): DoorGenHold, DoorShare's DshLotPure and DoorMirror's one-handler flag.
        static bool sDgSwapReady, sDgSwapOn;
        static int sDgPrivacySeen, sDgRoomSendsAtLoad;  // this world: privacy handler entries read; sDgRoomSends when it loaded
        static bool sDgRoomsSaid;

        // Own log prefix: the "doorgen" prefix shares ts3native's 400 lines per prefix with the household notes.
        // DoorGenPoll, once per world after the first privacy handler was read (packages with kDoorGenHoldSwap True only): with
        // room lists on, such a read either sent a room list or held the lot whole. None sent = the room arm did nothing here,
        // and a soak job fails on the line (docs/899 §6).
        static void DgRoomsVerdictLine()
        {
            if (!Instantiator.kDoorGenHoldSwap || !sDgRooms || sDgRoomsSaid || sDgPrivacySeen == 0) return;
            sDgRoomsSaid = true;
            int sent = sDgRoomSends - sDgRoomSendsAtLoad;
            DiagLine(sent > 0 ? "doorgenholdswap: room holds ok: " + sent + " room list(s) sent for " + sDgPrivacySeen + " privacy handler entries read"
                : "doorgenholdswap: FAIL room holds: " + sDgPrivacySeen + " privacy handler entries read and no room list sent (those lots are held whole)");
        }
        static IntPtr sDgSimMethod, sDgPrivacyMethod;

        static void ApplyDoorGenHoldSwap()
        {
            if (!Instantiator.kDoorGenHoldSwap) return;
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            try
            {
                MethodInfo sim = typeof(Sim).GetMethod("OnPortalPathPlan", any, null, new Type[] { typeof(PortalPlanEventArgs) }, null);
                MethodInfo pv = typeof(PrivacySituation).GetMethod("OnPortalPathPlan", any, null, new Type[] { typeof(PortalPlanEventArgs) }, null);
                if (sim == null || pv == null || !sim.IsStatic || pv.IsStatic)
                {
                    AppliedLog().Add("doorgenholdswap: " + (sim == null || !sim.IsStatic ? "Sim.OnPortalPathPlan " : "") + (pv == null || pv.IsStatic ? "PrivacySituation.OnPortalPathPlan " : "") + "not as expected, the class-and-name read stays");
                    return;
                }
                sDgSimMethod = sim.MethodHandle.Value;
                sDgPrivacyMethod = pv.MethodHandle.Value;
                sDgSwapReady = sDgSwapOn = true;  // DoorMirror reads lots before the first DoorGenWorldLoad
                AppliedLog().Add("doorgenholdswap: ok");
            }
            catch (Exception e) { AppliedLog().Add("doorgenholdswap: " + e.GetType().Name + ", the class-and-name read stays"); }
        }

        // one entry of a lot's portal handler list: DoorGenSwapCore.kEaSim / kEaPrivacy / kOther. An error reads as kOther
        // (the lot is held whole).
        static int DgHandlerKind(Delegate h)
        {
            try
            {
                MethodInfo m = h.Method;
                if (!sDgSwapOn)
                {
                    bool named = m.Name == "OnPortalPathPlan";
                    return DoorGenSwapCore.Entry(false, false, false, false, false, false, named && m.DeclaringType == typeof(Sim), named && m.DeclaringType == typeof(PrivacySituation));
                }
                IntPtr v = m.MethodHandle.Value;
                bool sim = v == sDgSimMethod, pv = v == sDgPrivacyMethod;
                // r5-doors F5: our swap counts only as portalask's own hook on a method nobody had swapped before it
                Type hook;
                bool plain = (sim || pv) && L3Ok(m), own = sim && !plain && OwnSwap(m) && sCleanAtSwap.ContainsKey(v) && sPatched.TryGetValue(v, out hook) && hook == typeof(PaPlanHook);
                int kind = DoorGenSwapCore.Entry(true, h.Target != null, sim, pv, plain, own, false, false);
                int[] c = PatchCounters();
                c[DoorGenSwapCore.Slot(kind, own)]++;
                if (DoorGenSwapCore.Foreign(kind, sim, pv)) c[DoorGenSwapCore.kCntForeign]++;
                return kind;
            }
            catch (ResetException) { throw; }
            catch (Exception) { if (sDgSwapOn) PatchCounters()[DoorGenSwapCore.kCntErrors]++; return DoorGenSwapCore.kOther; }
        }

        // DoorShare's lot test (DshLotPure): every entry is the game's Sim handler. Switch off: DshOnly, as before.
        static bool DgOnlySimHandler(object list)
        {
            if (!sDgSwapOn) return DshOnly(list, sDshSimHandler);
            Delegate d = list as Delegate;
            if (d == null) return false;
            Delegate[] l = d.GetInvocationList();
            for (int i = 0; i < l.Length; i++)
                if (DgHandlerKind(l[i]) != DoorGenSwapCore.kEaSim) return false;
            return l.Length != 0;
        }

        // true = the lot's hold state changed and was sent
        static bool DoorGenHold(Lot lot)
        {
            if (!sDoorGenOn || lot == null) return false;
            bool whole = false;
            int n = 0;
            object list = null;
            try
            {
                if (sDgLotHandlers == null) sDgLotHandlers = typeof(Lot).GetField("mOnPortalPathPlanHandler", BindingFlags.Instance | BindingFlags.NonPublic);
                Delegate d = sDgLotHandlers != null ? sDgLotHandlers.GetValue(lot) as Delegate : null;
                list = d;
                if (sDgLotHandlers == null) whole = true;
                else if (d != null)
                    foreach (Delegate h in d.GetInvocationList())
                    {
                        int kind = DgHandlerKind(h);
                        if (kind == DoorGenSwapCore.kEaSim) continue;
                        if (kind == DoorGenSwapCore.kEaPrivacy) sDgPrivacySeen++;
                        PrivacySituation ps = sDgRooms && kind == DoorGenSwapCore.kEaPrivacy ? h.Target as PrivacySituation : null;
                        Sim who = ps != null ? ps.SyncTarget : null;
                        if (who == null || n == DoorShareCore.kHoldRoomMax) { whole = true; break; }
                        sDgNewSims[n] = who;
                        sDgNewRooms[n++] = (ushort)who.RoomId;
                    }
                if (!whole && !sDgRooms && !lot.IsResidentialLot) whole = lot.GetObjects<DoorSingleGender>().Length > 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { whole = true; }
            if (whole) n = 0;
            ulong id = lot.LotId;
            DgHold st;
            bool known = sDgHeld.TryGetValue(id, out st);
            if (!known) { st = new DgHold(); sDgHeld[id] = st; }
            st.lot = lot;  // r5-doors F8: a lot replaced under the same id
            bool same = known && st.whole == whole && DoorShareCore.RoomsSame(st.rooms, st.n, sDgNewRooms, n);
            bool hadRooms = st.n != 0;
            st.whole = whole;
            st.n = n;
            st.list = list;
            for (int i = 0; i < st.sims.Length; i++) { st.sims[i] = i < n ? sDgNewSims[i] : null; sDgNewSims[i] = null; if (i < n) st.rooms[i] = sDgNewRooms[i]; }
            if (hadRooms != (n != 0)) { if (n != 0) sDgRoomLots.Add(st); else sDgRoomLots.Remove(st); }
            if (same || (sDgRooms && !known && !whole && n == 0)) return false;  // room lists: a lot first seen free has nothing to send
            if (sDgSwapOn) PatchCounters()[DoorGenSwapCore.kCntChanged]++;
            try
            {
                uint lo = (uint)id;
                if (whole) DiagSend(kDoorGenOp, lo, 1);
                else if (n == 0) DiagSend(kDoorGenOp, lo, 2);
                else
                {
                    DiagSend(kDoorGenOp, lo, 9);
                    for (int i = 0; i < n; i++) DiagSend(kDoorGenOp, st.rooms[i], 10);
                    DiagSend(kDoorGenOp, lo, 11);
                    sDgRoomSends++;
                }
            }
            catch (Exception) { }
            return true;
        }

        // r5-doors F1: every sim minute, the few lots with a room list: EA writes mRoomId before Sim.RoomChanged runs and sends
        // kRoomChanged near its end, so an exception in between moves the Sim with no event. A moved room is resent and bumped.
        static int sDgRoomLate;
        static void DgRoomsCheck()
        {
            try
            {
                if (!sDgRooms || sDgRoomLots.Count == 0) return;
                sDgMoved.Clear();
                for (int i = 0; i < sDgRoomLots.Count; i++)
                {
                    DgHold st = sDgRoomLots[i];
                    for (int k = 0; k < st.n; k++) if (st.sims[k] == null || (ushort)st.sims[k].RoomId != st.rooms[k]) { sDgMoved.Add(st.lot); break; }
                }
                for (int i = 0; i < sDgMoved.Count; i++)
                    if (DoorGenHold(sDgMoved[i])) { sDgRoomLate++; DoorGenBumpLot(DoorShareCore.kSrcLotHandler, sDgMoved[i]); }
                sDgMoved.Clear();
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
        }

        // kRoomChanged (Sim.RoomChanged sends it right after GameObject.mRoomId is written): a Sim a privacy situation follows
        // changed rooms, so the room its handler answers for moved with it
        static ListenerAction DgOnRoomChanged(Event e)
        {
            try
            {
                if (!sDgRooms || sDgRoomLots.Count == 0 || e == null) return ListenerAction.Keep;
                Sim sim = e.Actor as Sim;
                if (sim == null) return ListenerAction.Keep;
                sDgMoved.Clear();
                for (int i = 0; i < sDgRoomLots.Count; i++)
                {
                    DgHold st = sDgRoomLots[i];
                    for (int k = 0; k < st.n; k++) if (object.ReferenceEquals(st.sims[k], sim)) { sDgMoved.Add(st.lot); break; }
                }
                for (int i = 0; i < sDgMoved.Count; i++)
                    if (DoorGenHold(sDgMoved[i])) { sDgRoomMoves++; DoorGenBumpLot(DoorShareCore.kSrcLotHandler, sDgMoved[i]); }
                sDgMoved.Clear();
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
            return ListenerAction.Keep;
        }

        // DoorGenMemoNote / DshNote, inside a served ask: the lot runs EA's handlers alone and none of its privacy situations
        // answers for an ask into room to. Read live, not from the list sent: a list found stale (a room change with no event)
        // is resent and the ask is not vouched for.
        static bool DgLotRoomFree(Lot lot, int to)
        {
            if (!sDgRooms) return false;
            DgHold st;
            if (!sDgHeld.TryGetValue(lot.LotId, out st) || st.whole || st.n == 0) return false;
            if (!object.ReferenceEquals(st.list, sDshLotHandlers.GetValue(lot))) return false;  // the handler list changed since (its hook resends)
            bool stale = false;
            for (int i = 0; i < st.n; i++) stale |= st.sims[i] == null || (ushort)st.sims[i].RoomId != st.rooms[i];
            if (stale)
            {
                sDgRoomHealed++;
                if (DoorGenHold(lot)) DoorGenBumpLot(DoorShareCore.kSrcLotHandler, lot);
                sDgRoomRefused++;
                return false;
            }
            bool free = !DoorShareCore.RoomHeld(st.rooms, st.n, to);
            if (free) sDgRoomVouched++; else sDgRoomRefused++;
            return free;
        }

        // the game's handler alone, or (docs/729) EA privacy handlers that do not answer for an ask into room to
        static bool DshLotPureFor(Lot lot, int to)
        {
            return DshLotPure(lot) || DgLotRoomFree(lot, to);
        }

        // src = DoorShareCore.kSrc* (which input changed), id = the door's object id or the lot id it changed on (0 = neither).
        // ts3native bumps DoorMemoX's generation on every one and DoorShare's per door, per lot or not at all by the source
        // (docs/674 §9; native/ts3native/doorshare-core.h DsSrcScope). No PatchCounters slot: ts3native counts them by source.
        static void DoorGenBump(int src, ulong id)
        {
            if (!sDoorGenOn) return;
            try { DiagSend(kDoorGenOp, id != 0 ? DoorShareCore.IdHash(id) : 0u, (ushort)(DoorShareCore.kSrcOpBase + src)); } catch (Exception) { }  // hi 1 / 2 are DoorGenHold's
        }

        // docs/585 §9: op 36 hi 5 / 6 / 7 = HouseholdSimChanged / PetPool.UpdateSimDescriptionId / PetPool.Copy ran (native counts only)
        static void DoorGenWriter(ushort hi)
        {
            if (!sDoorGenOn) return;
            try { DiagSend(kDoorGenOp, 0u, hi); } catch (Exception) { }
        }

        static void DoorGenBumpDoor(int src, object door)
        {
            if (!sDoorGenOn) return;
            ulong id = 0;
            try { id = ((CommonDoor)door).ObjectId.Value; } catch (Exception) { }
            DoorGenBump(id != 0 ? src : DoorShareCore.kSrcUnknown, id);  // no id: every row goes
        }

        static void DoorGenBumpLot(int src, object lot)
        {
            if (!sDoorGenOn) return;
            ulong id = 0;
            try { id = ((Lot)lot).LotId; } catch (Exception) { }
            DoorGenBump(id != 0 ? src : DoorShareCore.kSrcUnknown, id);
        }

        static void DoorGenSend(uint lo)
        {
            try { DiagSend(kDoorGenOp, lo); } catch (Exception) { }
        }

        public class DoorGenDoorHook
        {
            public void Lock2Hook(CommonDoor.tLock t, SimDescription o) { Lock2Orig(t, o); DoorGenBumpDoor(DoorShareCore.kSrcLock, this); }
            public void Lock2Orig(CommonDoor.tLock t, SimDescription o) { }
            public void Lock3Hook(CommonDoor.tLock t, SimDescription o, int room) { Lock3Orig(t, o, room); DoorGenBumpDoor(DoorShareCore.kSrcLock, this); }
            public void Lock3Orig(CommonDoor.tLock t, SimDescription o, int room) { }
            public void ListHook(List<SimDescription> l) { ListOrig(l); DoorGenBumpDoor(DoorShareCore.kSrcOwnerList, this); }
            public void ListOrig(List<SimDescription> l) { }
            public void AddHook(Sim s) { AddOrig(s); DoorGenBumpDoor(DoorShareCore.kSrcOwnerList, this); }
            public void AddOrig(Sim s) { }
            public void RemoveHook(Sim s) { RemoveOrig(s); DoorGenBumpDoor(DoorShareCore.kSrcOwnerList, this); }
            public void OwnerGoneHook(Sims3.Gameplay.CAS.HouseholdEvent e, IActor m, Household old) { OwnerGoneOrig(e, m, old); DoorGenBumpDoor(DoorShareCore.kSrcOwnerList, this); DoorGenWriter(5); }
            public void OwnerGoneOrig(Sims3.Gameplay.CAS.HouseholdEvent e, IActor m, Household old) { }
            public void RemoveOrig(Sim s) { }
        }

        public class DoorGenHouseholdHook
        {
            // docs/997 doorbumpdedup (NpcPop.cs): no bump when the call left the greeted state / membership as it was
            public void GreetHook(Lot lot, ObjectGuid sim)
            {
                int l0 = -1, s0 = -1, l1, s1;
                if (sDoorGenOn && sNpDedupWork) NpGreetState((Household)(object)this, lot, out l0, out s0);
                GreetOrig(lot, sim);
                if (!sDoorGenOn) return;
                if (!sNpDedupWork) { DoorGenBump(DoorShareCore.kSrcGreet, 0); return; }
                NpGreetState((Household)(object)this, lot, out l1, out s1);
                if (NpGreetBump(l0, s0, l1, s1)) DoorGenBump(DoorShareCore.kSrcGreet, 0);
            }
            public void GreetOrig(Lot lot, ObjectGuid sim) { }
            public void UngreetHook(Lot lot, ObjectGuid sim)
            {
                int l0 = -1, s0 = -1, l1, s1;
                if (sDoorGenOn && sNpDedupWork) NpGreetState((Household)(object)this, lot, out l0, out s0);
                UngreetOrig(lot, sim);
                if (!sDoorGenOn) return;
                if (!sNpDedupWork) { DoorGenBump(DoorShareCore.kSrcGreet, 0); return; }
                NpGreetState((Household)(object)this, lot, out l1, out s1);
                if (NpGreetBump(l0, s0, l1, s1)) DoorGenBump(DoorShareCore.kSrcGreet, 0);
            }
            public void UngreetOrig(Lot lot, ObjectGuid sim) { }
            public void AddHook(SimDescription d)
            {
                bool was = false;
                if (sDoorGenOn && sNpDedupWork) { try { was = d != null && ((Household)(object)this).Contains(d); } catch (Exception) { was = false; } }
                AddOrig(d);
                if (sDoorGenOn && (!sNpDedupWork || NpAddBump(was))) DoorGenBump(DoorShareCore.kSrcHousehold, 0);
            }
            public void AddOrig(SimDescription d) { }
            public void RemoveHook(SimDescription d) { RemoveOrig(d); DoorGenBump(DoorShareCore.kSrcHousehold, 0); }
            public void RemoveOrig(SimDescription d) { }
        }

        public class DoorGenFireHook
        {
            public void RegHook(Fire f, LotLocation l) { RegOrig(f, l); DoorGenBump(DoorShareCore.kSrcFire, 0); }
            public void RegOrig(Fire f, LotLocation l) { }
            public void UnregHook(Fire f) { UnregOrig(f); DoorGenBump(DoorShareCore.kSrcFire, 0); }
            public void UnregOrig(Fire f) { }
        }

        public class DoorGenBuffHook
        {
            // docs/997 doorbumpdedup: no bump while the lot stays on fire whatever this buff does (NpFireBuffBump)
            public void AddHook(BuffManager bm, BuffInstance bi, bool travel) { AddOrig(bm, bi, travel); if (sDoorGenOn && (!sNpDedupWork || NpFireBuffBump(bm))) DoorGenBump(DoorShareCore.kSrcFireBuff, 0); }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travel) { }
            public void RemHook(BuffManager bm, BuffInstance bi) { RemOrig(bm, bi); if (sDoorGenOn && (!sNpDedupWork || NpFireBuffBump(bm))) DoorGenBump(DoorShareCore.kSrcFireBuff, 0); }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }

        public class DoorGenBuffHook2
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travel) { AddOrig(bm, bi, travel); if (sDoorGenOn && (!sNpDedupWork || NpFireBuffBump(bm))) DoorGenBump(DoorShareCore.kSrcFireBuff, 0); }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travel) { }
            public void RemHook(BuffManager bm, BuffInstance bi) { RemOrig(bm, bi); if (sDoorGenOn && (!sNpDedupWork || NpFireBuffBump(bm))) DoorGenBump(DoorShareCore.kSrcFireBuff, 0); }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }

        public class DoorGenSimHook
        {
            // only the IgnoreDoorLocks bit, and only when it really changes (FlagSet is common)
            public void FlagHook(Sim.SimFlags f, bool v)
            {
                Sim s = (Sim)(object)this;
                bool watch = sDoorGenOn && (f & Sim.SimFlags.IgnoreDoorLocks) != 0;
                bool before = watch && s.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks);
                FlagOrig(f, v);
                if (watch && s.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks) != before) DoorGenBump(DoorShareCore.kSrcIgnoreLocks, 0);
            }
            public void FlagOrig(Sim.SimFlags f, bool v) { }
            // CommonDoor.IsAllowedThrough: a police, firefighter, reaper, burglar, repoman or social worker service ignores locks
            public void ServiceHook(Service v) { ServiceOrig(v); DoorGenBump(DoorShareCore.kSrcRole, 0); DoorGenNote("service", ((Sim)(object)this).SimDescription); }
            public void ServiceOrig(Service v) { }
        }

        // docs/585 §8: names the Sim behind a Sim-side bump (first 40 per session), so a later "door memo x shadow" key's actor
        // can be matched to the change that came before it
        static int sDgNotes;
        static void DoorGenNote(string what, SimDescription d)
        {
            if (!sDoorGenOn || sDgNotes >= 40) return;
            try
            {
                Sim s = d != null ? d.CreatedSim : null;
                if (s == null) return;  // not in the world: routes nothing
                sDgNotes++;
                Household h = d.Household;
                DiagLine("doorgen: " + what + " " + d.FullName + " 0x" + s.ObjectId.Value.ToString("X16") + " household "
                    + (h == null ? "none" : h.IsPetHousehold ? "pet" : h.IsServiceNpcHousehold ? "service" : h.IsTouristHousehold ? "tourist" : h.IsActive ? "active" : "other")
                    + ", stray " + d.IsStray + ", service " + (d.Service != null ? d.Service.ServiceType.ToString() : "none"));
            }
            catch (Exception) { }
        }

        public class DoorGenOccultHook
        {
            // docs/997 doorbumpdedup: no bump when the occult type mask did not move (NpOccultBump)
            public bool AddHook(OccultTypes t, bool outfit, bool reward, bool restore, OccultBaseClass o)
            {
                OccultTypes b = sDoorGenOn && sNpDedupWork ? NpOccultMask(this) : OccultTypes.None;
                bool r = AddOrig(t, outfit, reward, restore, o);
                if (sDoorGenOn && (!sNpDedupWork || NpOccultBump(b, NpOccultMask(this)))) DoorGenBump(DoorShareCore.kSrcOccult, 0);
                return r;
            }
            public bool AddOrig(OccultTypes t, bool outfit, bool reward, bool restore, OccultBaseClass o) { return false; }
            public bool RemHook(OccultTypes t)
            {
                OccultTypes b = sDoorGenOn && sNpDedupWork ? NpOccultMask(this) : OccultTypes.None;
                bool r = RemOrig(t);
                if (sDoorGenOn && (!sNpDedupWork || NpOccultBump(b, NpOccultMask(this)))) DoorGenBump(DoorShareCore.kSrcOccult, 0);
                return r;
            }
            public bool RemOrig(OccultTypes t) { return false; }
        }

        public class DoorGenRoleHook
        {
            public static Role CreateHook(RoleData d, SimDescription s, IRoleGiver g) { Role r = CreateOrig(d, s, g); DoorGenBump(DoorShareCore.kSrcRole, 0); return r; }
            public static Role CreateOrig(RoleData d, SimDescription s, IRoleGiver g) { return null; }
            public void RemoveHook() { RemoveOrig(); DoorGenBump(DoorShareCore.kSrcRole, 0); }
            public void RemoveOrig() { }
        }

        // SimDescription.Service is a field, so these three cover its writers: Sim.Service's setter (most sites), and the
        // two Service methods that write the field. shortcut: Service.CheckIfSimsShouldBeRemovedFromPool and the two
        // TimeTravelerSituation writes are not covered; hook them if #438 mismatches come back with a service Sim.
        public class DoorGenServiceHook
        {
            public bool EndHook(SimDescription d)
            {
                bool before = d != null && d.Service != null;
                bool r = EndOrig(d);
                if (before && d.Service == null) DoorGenBump(DoorShareCore.kSrcRole, 0);
                return r;
            }
            public bool EndOrig(SimDescription d) { return false; }
            public Sim NpcHook(SimDescription d, Vector3 pos)
            {
                Sims3.Gameplay.Services.Service before = d != null ? d.Service : null;
                Sim r = NpcOrig(d, pos);
                if (d != null && d.Service != before) DoorGenBump(DoorShareCore.kSrcRole, 0);
                return r;
            }
            public Sim NpcOrig(SimDescription d, Vector3 pos) { return null; }
        }

        public class DoorGenRoleTaskHook
        {
            public Role FillHook(Role.RoleType t, IRoleGiver g, List<SimDescription> res, List<SimDescription> town) { Role r = FillOrig(t, g, res, town); if (sDoorGenOn && (!sNpDedupWork || NpFillBump(r))) DoorGenBump(DoorShareCore.kSrcRole, 0); return r; }
            public Role FillOrig(Role.RoleType t, IRoleGiver g, List<SimDescription> res, List<SimDescription> town) { return null; }
        }

        public class DoorGenResortHook
        {
            public void ClosedHook(bool v) { ClosedOrig(v); DoorGenBump(DoorShareCore.kSrcResort, 0); }
            public void ClosedOrig(bool v) { }
            public void UpdateHook()
            {
                ResortManager m = (ResortManager)(object)this;
                bool before = m.Closed;
                UpdateOrig();
                if (m.Closed != before) DoorGenBump(DoorShareCore.kSrcResort, 0);
            }
            public void UpdateOrig() { }
            public ulong GroupHook(ulong id, ObjectGuid door) { ulong r = GroupOrig(id, door); DoorGenBump(DoorShareCore.kSrcResort, 0); return r; }
            public ulong GroupOrig(ulong id, ObjectGuid door) { return 0; }
            public void RemDoorHook(ObjectGuid door) { RemDoorOrig(door); DoorGenBump(DoorShareCore.kSrcResort, 0); }
            public void RemDoorOrig(ObjectGuid door) { }
            public ResortManager.VIPRoomData FindHook(ulong group, bool create)
            {
                ResortManager m = (ResortManager)(object)this;
                int n = m.VIPRooms != null ? m.VIPRooms.Count : 0;
                ResortManager.VIPRoomData r = FindOrig(group, create);
                if (create && (m.VIPRooms != null ? m.VIPRooms.Count : 0) != n) DoorGenBump(DoorShareCore.kSrcResort, 0);
                return r;
            }
            public ResortManager.VIPRoomData FindOrig(ulong group, bool create) { return null; }
            public void RefreshHook() { RefreshOrig(); DoorGenBump(DoorShareCore.kSrcResort, 0); }
            public void RefreshOrig() { }
        }

        public class DoorGenVipHook
        {
            public void AddHook(ulong id) { AddOrig(id); DoorGenBump(DoorShareCore.kSrcResort, 0); }
            public void AddOrig(ulong id) { }
            public void RemHook(ulong id) { RemOrig(id); DoorGenBump(DoorShareCore.kSrcResort, 0); }
            public void RemOrig(ulong id) { }
        }

        public class DoorGenDescHook
        {
            public void GenderHook(CASAgeGenderFlags g) { GenderOrig(g); DoorGenBump(DoorShareCore.kSrcDesc, 0); }
            public void GenderOrig(CASAgeGenderFlags g) { }
            public void AgeHook(CASAgeGenderFlags a) { AgeOrig(a); DoorGenBump(DoorShareCore.kSrcDesc, 0); }
            public void AgeOrig(CASAgeGenderFlags a) { }
            public void PregHook(bool v) { PregOrig(v); DoorGenBump(DoorShareCore.kSrcDesc, 0); }
            public void PregOrig(bool v) { }
            // the only writer of SimDescription.Household besides Delete: Household.Add / Remove and also AddTemporary /
            // RemoveTemporary and PetPool.AddPet / RemovePet (AddSilent), which Household.Add / Remove never see. IsStray,
            // IsGreetedOnLot, SelectedHousehold locks and the home-lot test read it
            public void HouseholdHook(Household h, bool home) { HouseholdOrig(h, home); DoorGenBump(DoorShareCore.kSrcHousehold, 0); DoorGenNote("household", (SimDescription)(object)this); }
            public void HouseholdOrig(Household h, bool home) { }
        }

        // PetPool.UpdateSimDescriptionId (a description renumbered) and Copy (a pool restored) put ids in a pool with no
        // household change: IsStray can turn true there
        public class DoorGenPoolHook
        {
            public bool RenumberHook(ulong o, ulong n) { bool r = RenumberOrig(o, n); DoorGenBump(DoorShareCore.kSrcHousehold, 0); DoorGenWriter(6); return r; }
            public bool RenumberOrig(ulong o, ulong n) { return false; }
            public void CopyHook(PetPool p) { CopyOrig(p); DoorGenBump(DoorShareCore.kSrcHousehold, 0); DoorGenWriter(7); }
            public void CopyOrig(PetPool p) { }
        }

        public class DoorGenLotHook
        {
            public void AddHook(PortalPathPlanHandler h) { AddOrig(h); DoorGenHold((Lot)(object)this); DoorGenBumpLot(DoorShareCore.kSrcLotHandler, this); }
            public void AddOrig(PortalPathPlanHandler h) { }
            public void RemoveHook(PortalPathPlanHandler h) { RemoveOrig(h); DoorGenHold((Lot)(object)this); DoorGenBumpLot(DoorShareCore.kSrcLotHandler, this); }
            public void RemoveOrig(PortalPathPlanHandler h) { }
        }
    }
}
