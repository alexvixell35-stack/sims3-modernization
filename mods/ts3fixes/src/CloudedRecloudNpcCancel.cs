using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using DH = Ts3Fixes.DesimRefsCore;

namespace Ts3Fixes
{
    // cloudedrecloudnpccancel (docs/handoff/recloud-cancel-npc-1224.md): an unseen NPC whose route or action holds a lot gets EA's
    // CancelAllInteractions; the lot is refused "(retry)" until the Sim no longer holds it. No fade, no teleport, the Sim stays.
    public static partial class Fixes
    {
        sealed class RtNc { public Sim S; public long At; public bool Sent, TimedOut, Blocked; public int Reason; public ulong Lot; }
        static readonly Dictionary<Sim, RtNc> sRtNc = new Dictionary<Sim, RtNc>();   // bounded at 256, cleared on world reset
        static readonly int[] sRtNcN = new int[12];   // reason (route, use, tied, situation) x (blocked, cancelled, timed out)
        static bool RtNcOn() { return RtOn() && ShortcutOn("cloudedrecloudnpccancel"); }
        // the Sim let go of the lot: the entry stays (10 min cooldown); TimedOut only stops a "timed out" count for a Sim that complied
        static void RtNcFree(Sim s, ulong lot) { RtNc c; if (sRtNc.TryGetValue(s, out c) && c.Lot == lot && c.Sent) c.TimedOut = true; }

        // full table: drop entries with no running cooldown; still full = false, the caller keeps its refusal
        static bool RtNcRoom()
        {
            if (sRtNc.Count < 256) return true;
            long now = CbNowUs();
            List<Sim> old = new List<Sim>();
            foreach (KeyValuePair<Sim, RtNc> e in sRtNc)
                if (e.Key.HasBeenDestroyed || RecloudCore.NpcCancelStep(e.Value.Sent, now - e.Value.At) == RecloudCore.kNcSend) old.Add(e.Key);
            foreach (Sim s in old) sRtNc.Remove(s);
            return sRtNc.Count < 256;
        }

        // null = may not be cancelled: the caller keeps its refusal
        static RtNc RtNcAsk(Sim s, string hold, ulong lot)
        {
            RtNc c;
            if (!sRtNc.TryGetValue(s, out c))
            {
                if (!RtNcRoom()) return null;
                sRtNc[s] = c = new RtNc { S = s };
            }
            c.Lot = lot;
            bool tied = false, situation = false;
            string block;
            try
            {
                SimDescription d = s.SimDescription;
                Sims3.Gameplay.CAS.Household hh = Sims3.Gameplay.CAS.Household.ActiveHousehold;
                bool unknown = UdPlayer(s) || hh == null || s.SimRoutingComponent == null || s.InteractionQueue == null;
                if (unknown) block = RecloudCore.NpcCancelBlock(true, false, false, false, false, false, false);
                else
                {
                    bool guest = TieGuest(s, d, hh) || TiePhone(hh) || FqOppTie(hh, s), pregnant = OsPregHolds(d);
                    tied = pregnant || guest || TieRomance(d);
                    bool with = false, act = false, other = false;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    {
                        if (i == null) continue;
                        Sim t = i.Target as Sim;
                        if (t != null && t != s && UdPlayer(t)) with = true;
                        if (HhLinkedNpc(s, i)) with = true;   // linked interaction of a household Sim; unreadable = linked
                        System.Reflection.Assembly a = i.GetType().Assembly;
                        bool ea = a == typeof(Situation).Assembly || a == typeof(Sims3.Gameplay.Objects.Electronics.Computer).Assembly;
                        if (RecloudCore.NpcProtectedAct(i.GetType().FullName, ea)) act = true;
                    }
                    List<Sim> players = new List<Sim>(hh.AllActors);
                    foreach (Sim p in players)
                        if (p.InteractionQueue != null)
                            foreach (InteractionInstance i in p.InteractionQueue.InteractionList)
                                if (i != null && i.Target == s) with = true;
                    RtNcSituations(s, players, ref situation, ref with, ref other);
                    if (RtNcShares(s, players)) with = true;
                    bool role = d.AssignedRole != null || d.IsGenie || d.IsImaginaryFriend || d.CreatedByService != null || s.Parent != null;
                    block = RecloudCore.NpcCancelBlock(false, !TownieUnseen(s, null), role, pregnant || guest, with, act, other);
                }
            }
            catch (Exception) { block = "unreadable"; }
            // the guard is TownieUnseen (it needs Standing, which protects carriers and riders); only the logged reason is split
            if (block == "seen" && s.Posture != s.Standing) block = "not standing";
            c.Reason = RecloudCore.NpcCancelReason(tied, situation, hold);
            if (block == null) return c;
            if (!c.Blocked) { c.Blocked = true; RtNcCount(c, 0, "blocked (" + block + ")"); }
            return null;
        }

        // a household Sim queues on or sits in the same object (chess, TV, hot tub); a household Sim without a queue is unknown
        static bool RtNcShares(Sim s, List<Sim> players)
        {
            List<object> mine = RtNcObjects(s);
            foreach (Sim p in players)
            {
                if (p.InteractionQueue == null) return true;
                foreach (object o in RtNcObjects(p)) if (mine.Contains(o)) return true;
            }
            return false;
        }
        // the ground and the lot are everybody's target, so they do not count
        static List<object> RtNcObjects(Sim s)
        {
            List<object> l = new List<object>();
            object on = s.Posture == null ? null : s.Posture.Container;
            if (on != null && !(on is Sim)) l.Add(on);
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                object t = i == null ? null : i.Target;
                if (t != null && !(t is Sim) && !(t is Sims3.Gameplay.Core.Terrain) && !(t is Sims3.Gameplay.Core.Lot)) l.Add(t);
            }
            return l;
        }

        static void RtNcSituations(Sim s, List<Sim> players, ref bool named, ref bool with, ref bool other)
        {
            DH.Decide hit = delegate (object o) { return DhNames(o, s) ? DH.kClear : DH.kLeave; };
            DH.Decide hhHit = delegate (object o) { foreach (Sim p in players) if (DhNames(o, p)) return DH.kClear; return DH.kLeave; };
            // the Sim's own list, as TieGuest reads it (the field scan below is shallow)
            foreach (Situation x in s.Autonomy.SituationComponent.Situations)
            {
                if (x == null || x.SituationExited) continue;
                foreach (Sim p in players) if (p.Autonomy.SituationComponent.Situations.Contains(x)) with = true;
                if (x is GroupInteractionSituation) continue;
                named = true;
                if (!RecloudCore.NpcSituationOk(x.GetType().Name, x.GetType().Assembly == typeof(Situation).Assembly)) other = true;
            }
            int scanned = 0;
            foreach (Situation root in new List<Situation>(Situation.sAllSituations))
            {
                if (root == null || root.SituationExited) continue;
                if (scanned++ >= 256) { other = true; return; }   // too many to read: unknown
                int n = 0, h = 0, none = 0;
                Situation c = root;
                for (int i = 0; i < 16 && c != null && n == 0; i++) { DH.Scrub(c, hit, false, ref n, ref none, null); c = c.Child; }
                if (n == 0) continue;
                c = root;
                for (int i = 0; i < 16 && c != null && h == 0; i++) { DH.Scrub(c, hhHit, false, ref h, ref none, null); c = c.Child; }
                if (h > 0) with = true;
                if (root is GroupInteractionSituation) continue;   // a chat: only who is in it counts
                named = true;
                if (!RecloudCore.NpcSituationOk(root.GetType().Name, root.GetType().Assembly == typeof(Situation).Assembly)) other = true;
            }
        }

        // The pre-check passed every other gate. Scan and guards run again, whole and in this step (the first pass may be slices old),
        // then the cancel. null = nobody holds the lot any more.
        static string RtNcCancelNow(Sims3.Gameplay.Core.Lot lot, RtRound p)
        {
            long t0 = CbNowUs();
            RtMovers m;
            try { m = RtScan(Sims3.Gameplay.Queries.GetObjects<Sim>()); }
            catch (Exception x) { return "Sim check threw " + x.GetType().Name + " (unknown scope)"; }
            m.Cancel = true;
            string why = RtNpcHold(lot, m, t0 + (long)(CloudedSlicedCore.kMaxMs * 1000), "the Sim check ran out of time (retry)");
            if (why != null || m.Nc.Count == 0) return why;
            return RtNcCancel(lot.LotId, m.Nc, p);
        }

        // send EA's cancel once, then wait up to kNcCeilingUs across tries. Every entry is checked before the first send: one that
        // keeps the lot held (timed out, household) means nobody is cancelled. A send that throws ends the sending.
        static string RtNcCancel(ulong lot, List<RtNc> list, RtRound p)
        {
            int sent = 0, wait = 0, late = 0;
            long now = CbNowUs();
            List<RtNc> send = new List<RtNc>();
            foreach (RtNc c in list)
            {
                if (UdPlayer(c.S)) { DiagLine("recloud npc-cancel household-touched sim=" + RcSimName(c.S) + " (refused)"); late++; continue; }
                int step = RecloudCore.NpcCancelStep(c.Sent, now - c.At);
                if (step == RecloudCore.kNcWait) wait++;
                else if (step == RecloudCore.kNcTimedOut) { late++; if (!c.TimedOut) { c.TimedOut = true; RtNcCount(c, 2, "timed out"); } }
                else send.Add(c);
            }
            if (late == 0)
                foreach (RtNc c in send)
                {
                    p.Cancelled = true;   // one lot per round: the job queue takes at most one, and may still refuse it
                    try { c.S.InteractionQueue.CancelAllInteractions(); }
                    catch (Exception) { c.At = now - RecloudCore.kNcCeilingUs; c.Sent = c.TimedOut = true; late++; break; }   // timed out from now: blocks the next tries too
                    c.At = now; c.Sent = true; c.TimedOut = false; sent++;
                    RtNcCount(c, 1, "cancelled");
                }
            return "npc cancel lot=0x" + lot.ToString("X16") + " sent=" + sent + " waiting=" + wait + " timedout=" + late + (sent + wait > 0 ? " (retry)" : "");
        }

        static readonly string[] kRtNcNames = { "route", "use", "tied", "situation" };
        static readonly int[] sRtNcLines = new int[3];   // per outcome: "blocked" lines must not use up the "cancelled" ones

        // the trigger took out a lot it had cancelled Sims on: they let go of it (the pre-check passed) and it paged out
        static void RtNcLotOut(ulong lot)
        {
            int n = 0; long now = CbNowUs();
            foreach (RtNc c in sRtNc.Values) if (c.Sent && c.Lot == lot && RecloudCore.CancelKept(now - c.At)) n++;
            if (n > 0) DiagLine("recloud npc-cancel lot-out lot=0x" + lot.ToString("X16") + " sims=" + n + " tracked=" + sRtNc.Count);
        }
        static void RtNcCount(RtNc c, int outcome, string what)
        {
            sRtNcN[c.Reason * 3 + outcome]++;
            if (sRtNcLines[outcome] >= 200) return;
            sRtNcLines[outcome]++;
            string t = "";
            for (int r = 0; r < 4; r++) t += " " + kRtNcNames[r] + "=" + sRtNcN[r * 3] + "/" + sRtNcN[r * 3 + 1] + "/" + sRtNcN[r * 3 + 2];
            DiagLine("recloud npc-cancel " + what + " reason=" + kRtNcNames[c.Reason] + " lot=0x" + c.Lot.ToString("X16") + " sim=" + RcSimName(c.S) + " tracked=" + sRtNc.Count + " blocked/cancelled/timedout" + t);
        }
    }
}
