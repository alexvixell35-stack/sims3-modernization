using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Which portal and which handler made a plan fail with "destination portal locked" (docs/686 §7a).
    // The planner names no portal, and routecause's "locked doors" is SimRoutingComponent.LockedDoorsDuringPlan, which only
    // Sim.OnPortalPathPlan fills (a Door it refuses) and which EA's AboutToPlanCallback clears after an async job. A lock from a
    // later handler (PrivacySituation, a mod) reads "locked doors 0". [verified in game, s2691 Collins IP soak] every household
    // lock there came from PrivacySituation.OnPortalPathPlan of an occupied bathroom (owner inside), with the door itself open
    // (lock Anybody) and Sim.OnPortalPathPlan open; ts3native's DoorShare / DoorMemo rows only ever share "unlocked" answers.
    // Here, at each locked answer of the game's event 59 callback (DoorShareCbHook, after LotManager.PortalLockedCallback), the
    // lot's handlers run once more each alone on fresh args. The result is kept per Sim (privacy only, or something else: a
    // door rule, the engine's initial lock, a mod) for standwaitlockway (StandWaitLocked.cs), and with routecauselog on one line
    // names the portal (type, id, spot, rooms, door lock, owner, hidden rooms) and every handler's answer. Re-running a handler
    // has one side effect, Sim.OnPortalPathPlan's LockedDoorsDuringPlan.Add, undone here. Only locked answers come here.
    // Log: at most 3 lines per Sim, portal and room pair, 300 per session, of them 60 for NPCs. Counters: [8800] portal lines,
    // [8801] errors.
    public static partial class Fixes
    {
        const int kRcpMax = 300, kRcpNpcMax = 60, kRcpPerKey = 3;
        const int kRcpPrivacy = 1, kRcpOther = 2;  // RcpClassify bits
        const int kRcpLinesSlot = 8800, kRcpErrSlot = 8801;  // own slots (were routecauselog's 2709 / 2710)
        static readonly Dictionary<string, int> sRcpKeys = new Dictionary<string, int>();
        static int sRcpLines, sRcpNpcLines, sRcpPoll;
        static bool sRcpLog, sRcpWay;
        static FieldInfo sRcpHandlers;

        // per Sim: the locked answers of its latest plan (a burst of asks closer than kRcpBurstMs apart)
        internal class RcpLast { public int First, Last, Bits; public string Who = ""; }
        const int kRcpBurstMs = 500;
        static readonly Dictionary<ulong, RcpLast> sRcpLast = new Dictionary<ulong, RcpLast>();

        static void RcpWorldLoad() { sRcpLast.Clear(); }

        // DoorShareCbHook, after the game's callback answered PortalLocked
        static void RcpLocked(ulong lotId, ulong routingObjectId, ulong portalObjectId, short roomFrom, short roomTo, bool initialLocked)
        {
            if ((++sRcpPoll & 63) == 1) { sRcpLog = ShortcutOn("routecauselog"); sRcpWay = ShortcutOn("standwaitlockway") || ShortcutOn("standwaitlane"); }  // standwaitlane (StandWaitLane.cs) reads the record too
            if (!sRcpLog && !sRcpWay) return;
            try
            {
                Sim sim = new ObjectGuid(routingObjectId).ObjectFromId<Sim>();
                if (sim == null) return;  // a boat or car: Sim.OnPortalPathPlan and the privacy rule never look at it
                Lot lot = LotManager.GetLot(lotId);
                GameObject portal = new ObjectGuid(portalObjectId).ObjectFromId<GameObject>();
                bool npc = IsNpcSim(sim);
                string key = null;
                if (sRcpLog && sRcpLines < kRcpMax && !(npc && sRcpNpcLines >= kRcpNpcMax))  // town NPCs at gender / resort doors would fill the cap
                {
                    key = routingObjectId.ToString("X") + "/" + portalObjectId.ToString("X") + "/" + roomFrom + ">" + roomTo;
                    int n;
                    sRcpKeys.TryGetValue(key, out n);
                    if (n >= kRcpPerKey) key = null;
                    else sRcpKeys[key] = n + 1;
                }
                StringBuilder hb = key != null ? new StringBuilder() : null;
                string who;
                int bits = RcpClassify(lot, sim, portal, roomFrom, roomTo, initialLocked, hb, out who);
                RcpNote(routingObjectId, bits, who);  // routecauselog alone: the off arm's standwait line says what standwaitlockway would do
                if (key == null) return;
                sRcpLines++;
                if (npc) sRcpNpcLines++;
                StringBuilder b = new StringBuilder("routecause portal: ");
                b.Append(sim.FullName).Append(npc ? " npc" : " household");
                InteractionInstance ia = sim.InteractionQueue.GetCurrentInteraction() ?? sim.InteractionQueue.TransitionInteraction;
                if (ia != null)
                    b.Append(", ").Append(ia.GetType().DeclaringType != null ? ia.GetType().DeclaringType.Name : ia.GetType().Name)
                        .Append(ia.Autonomous ? " auto " : " ordered ").Append(ia.GetPriority().Level);
                b.Append(", portal ").Append(portal != null ? portal.GetType().Name : "none").Append(" 0x").Append(portalObjectId.ToString("X"));
                if (portal != null) b.Append(" at ").Append(V(portal.Position)).Append(" level ").Append(portal.Level);
                b.Append(", rooms ").Append(roomFrom).Append('>').Append(roomTo).Append(", initial ").Append(initialLocked ? "locked" : "open");
                if (sim.RoomId == roomTo) b.Append(", Sim in the to-room");
                CommonDoor door = portal as CommonDoor;
                if (door != null && lot != null)
                {
                    b.Append(", door lock ").Append(door.LockType);
                    if (door.LockOwner != null) b.Append(" owner ").Append(door.LockOwner.FullName);
                    if (lot.IsRoomHidden(roomFrom) || lot.IsRoomHidden(roomTo)) b.Append(", hidden room");
                    b.Append(", door rule ").Append(door.IsAllowedThrough(roomFrom, roomTo, sim));
                }
                b.Append(", handlers:").Append(hb.ToString()).Append(" -> ").Append(RcpBitsName(bits));
                DiagLine(b.ToString());
                PatchCounters()[kRcpLinesSlot]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PatchCounters()[kRcpErrSlot]++; if (sRcpLog) DiagLine("routecause portal: error " + e.GetType().Name); }
        }

        internal static string RcpBitsName(int bits)
        {
            return bits == kRcpPrivacy ? "privacy only" : bits == 0 ? "no handler locks alone" : (bits & kRcpPrivacy) != 0 ? "privacy and other" : "other";
        }

        // Pure: fold one locked answer into the Sim's record of its latest plan. Asks closer than kRcpBurstMs belong to one plan.
        internal static void RcpFold(RcpLast r, int now, int bits, string who)
        {
            if (r.Bits == -1 || unchecked(now - r.Last) > kRcpBurstMs) { r.First = now; r.Bits = 0; r.Who = ""; }
            r.Last = now;
            r.Bits |= bits == 0 ? kRcpOther : bits;  // nothing locks alone: an unknown source, never "privacy only"
            if (r.Who.Length == 0 && who.Length > 0) r.Who = who;
        }

        static void RcpNote(ulong simId, int bits, string who)
        {
            RcpLast r;
            if (!sRcpLast.TryGetValue(simId, out r)) { if (sRcpLast.Count >= 512) sRcpLast.Clear(); r = new RcpLast { Bits = -1 }; sRcpLast[simId] = r; }
            RcpFold(r, System.Environment.TickCount, bits, who);
        }

        // Pure: the lock of the plan that just failed was a privacy lock and nothing else (the record is from that plan).
        internal static bool RcpPrivacyOnly(RcpLast r, int now, int maxAgeMs)
        {
            return r != null && r.Bits == kRcpPrivacy && unchecked(now - r.Last) <= maxAgeMs;
        }

        // Pure: as RcpPrivacyOnly, or the record is privacy only and from this wait's own plans (first answer at most
        // kRcpWaitLeadMs before the wait began) with no locked answer since. s2693 [inferred from the log]: Rosemarie's
        // MopPuddle wait had one async replan (39 ms), then sync replans of 1-2 ms failing DestinationPortalLocked with no new
        // locked answer, so the 1 s record was always stale and the wait read "other" to EA's timeout. A newer locked answer
        // of any other kind replaces the record, so a door rule or unknown source still keeps the wait.
        internal static bool RcpPrivacyInWait(RcpLast r, int now, int maxAgeMs, int waitStart)
        {
            return RcpPrivacyOnly(r, now, maxAgeMs) || (r != null && r.Bits == kRcpPrivacy && unchecked(r.First - waitStart) >= -kRcpWaitLeadMs);
        }
        const int kRcpWaitLeadMs = 2000;

        // Pure: no script callback answered "locked" for this Sim since its wait began (no record, or the record's last locked
        // answer is older than the wait). The planner's DestinationPortalLocked then came from its own portal edge cost (docs/686
        // §7a: a lane end that fails the cell test), not from a door rule, a privacy situation or a mod's handler.
        internal static bool RcpNoAnswerInWait(RcpLast r, int waitStart)
        {
            return r == null || r.Bits == -1 || unchecked(r.Last - waitStart) < 0;
        }

        // each handler of the lot alone, on fresh args: kRcpPrivacy when a privacy situation locks, kRcpOther for any other
        // handler or the engine's initial lock. who = the first privacy situation that locks. b (may be null) gets the answers.
        static int RcpClassify(Lot lot, Sim sim, GameObject portal, int roomFrom, int roomTo, bool initialLocked, StringBuilder b, out string who)
        {
            who = "";
            int bits = initialLocked ? kRcpOther : 0;
            if (initialLocked && b != null) b.Append(" engine initial lock;");
            if (lot == null) { if (b != null) b.Append(" no lot"); return bits | kRcpOther; }
            if (sRcpHandlers == null) sRcpHandlers = typeof(Lot).GetField("mOnPortalPathPlanHandler", BindingFlags.Instance | BindingFlags.NonPublic);
            Delegate d = sRcpHandlers != null ? sRcpHandlers.GetValue(lot) as Delegate : null;
            if (d == null) { if (b != null) b.Append(" none"); return bits | kRcpOther; }
            List<Door> doors = sim.SimRoutingComponent != null ? sim.SimRoutingComponent.LockedDoorsDuringPlan : null;
            foreach (Delegate h in d.GetInvocationList())
            {
                PortalPathPlanHandler ph = h as PortalPathPlanHandler;
                if (ph == null) { bits |= kRcpOther; continue; }
                PortalPlanEventArgs a = new PortalPlanEventArgs(sim, portal, lot, roomFrom, roomTo, false);
                int had = doors != null ? doors.Count : 0;
                bool locked = false, failed = false;
                try { ph(a); locked = a.Locked; }
                catch (ResetException) { throw; }
                catch (Exception) { failed = true; }
                if (doors != null && doors.Count > had) doors.RemoveRange(had, doors.Count - had);  // the re-run's own add
                PrivacySituation ps = h.Target as PrivacySituation;
                if (locked || failed) bits |= ps != null && !failed ? kRcpPrivacy : kRcpOther;
                if (locked && ps != null && who.Length == 0)
                    who = ps.GetType().Name + " of " + (ps.SyncTarget != null ? ps.SyncTarget.FullName : "?") + " on the way, room " + roomTo;
                if (b == null) continue;
                b.Append(' ').Append(h.Method.DeclaringType != null ? h.Method.DeclaringType.Name : "?").Append('.').Append(h.Method.Name);
                if (ps != null)
                    b.Append("(").Append(ps.GetType().Name).Append(' ').Append(ps.SyncTarget != null ? ps.SyncTarget.FullName : "no owner").Append(", room ").Append(ps.RoomId)
                        .Append(ps.SyncTarget != null ? ", owner room " + ps.SyncTarget.RoomId : "").Append(ps.SituationExited ? ", exited" : "").Append(')');
                b.Append('=').Append(failed ? "error" : locked ? "LOCKED" : a.Discouraged ? "discouraged" : "open").Append(';');
            }
            return bits;
        }
    }
}
