using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // autqueuehh (docs/983, ON since docs/12617) / autqueuelog (default off). Household Sims wait in EA's autonomy queue behind the whole town.
    //
    // [verified, decompiled AutonomyManager] One threaded task. Each pass: GetNextAutonomyQueue() (alternates between the
    // high-LOD and the low-LOD list, the other one when its turn's list is empty), the list's First is removed and searched
    // (Autonomy.TryFindBestAction), Simulator.Sleep(0). kNumSimsCanRunAutonomy = 1: one search a pass for every Sim in town.
    // AutonomyManager.Add (the idle branch of Sim.DoInteraction, and repickhh) appends at the tail, so an idle household Sim
    // waits for every NPC queued before it. docs/935 §8 (s1610, 8-Sim house): 97 sim-s per Sim-hour in this queue, 165 with
    // repickhh.
    // Fix (autqueuehh): after EA's GetNextAutonomyQueue, when a household (or selected, or unknown-scope) Sim and an NPC both
    // wait, the first household entry is moved to the front of its own list and that list is returned. At most
    // kAutQueueHhRun household picks in a row while an NPC waits, then the first NPC entry in EA's order is taken, so NPCs
    // keep at least 1 of every kAutQueueHhRun + 1 passes. Order only: the search, its result, its scores, EA's delays, the
    // one-search-a-pass throttle and the LOD alternation are EA's. No entry is added or dropped.
    // autqueuelog (or autqueuehh off with the hook in): compare mode, nothing moves; the same counters and "would".
    // Census (both modes): queue wait per kind from the pass an entry is first seen at a list's tail to its pick (the
    // manager runs once a frame, so the stamp is at most one pass late), picks per kind, max wait, depth.
    // Works with: AutShadow's AutQueueHook and unseenpark (both on AutonomyManager.Add, untouched: no third swap there),
    // AutLive's own Add-to-search wait (counters 785-798, 867-868: an independent read of the same wait), repickhh (its
    // early AutonomyManager.Add lands in this queue and gets the same turn rule).
    // Swap: AutonomyManager.GetNextAutonomyQueue (never yields; installed only when the package has kAutQueueHh,
    // kFreshFirst or kAutQueueLog True). Counters 7120-7137. Check: AutQueueCheck.
    // Sibling census: the same task serves its reaction queue (mReactions) one entry a pass; depth is counted, nothing moved.
    public static partial class Fixes
    {
        const int kAqHh = 7120, kAqNpc = 7121, kAqHhTicks = 7122, kAqNpcTicks = 7123, kAqHhMax = 7124, kAqNpcMax = 7125, kAqMoved = 7126, kAqNpcTurn = 7127,
            kAqWould = 7128, kAqNoStamp = 7129, kAqErrors = 7130, kAqDepth = 7131, kAqDepthN = 7132, kAqPurged = 7133, kAqEmpty = 7134,
            kAqReactN = 7135, kAqReactSum = 7136, kAqReactMax = 7137;  // sibling census: the manager's reaction queue (one a pass too)

        // Sim ObjectId -> (first-seen tick << 1) | kind. Ids only: a Sim destroyed in the queue is not kept alive (issue #40).
        static readonly Dictionary<ulong, long> sAqStamp = new Dictionary<ulong, long>();
        static readonly AutQueueKind<Autonomy> sAqKind = AqKind;
        static FieldInfo sAqHigh, sAqLow, sAqReact;
        static bool sAqHooked;
        static int sAqRun, sAqMaxRun = AutQueueCore.kMaxRunDefault, sAqHhStamped;
        static long sAqHhTicks, sAqNpcTicks, sAqSince = -1;
        static string sAqMissing = "", sAqLastError = "", sAqLast = "";

        static void ApplyAutQueue()
        {
            if (!Instantiator.kAutQueueHh && !Instantiator.kAutQueueLog && !Instantiator.kFreshFirst) return;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            sAqMaxRun = AutQueueCore.MaxRun(Instantiator.kAutQueueHhRun);
            sAqHigh = typeof(AutonomyManager).GetField("mAutonomyQueueHighLOD", inst);
            sAqLow = typeof(AutonomyManager).GetField("mAutonomyQueueLowLOD", inst);
            sAqReact = typeof(AutonomyManager).GetField("mReactions", inst);  // census only; its absence stops nothing
            if (sAqReact != null && sAqReact.FieldType != typeof(System.Collections.Queue)) sAqReact = null;
            sAqMissing = "";
            if (sAqHigh == null || sAqHigh.FieldType != typeof(LinkedList<Autonomy>)) sAqMissing += "AutonomyManager.mAutonomyQueueHighLOD ";
            if (sAqLow == null || sAqLow.FieldType != typeof(LinkedList<Autonomy>)) sAqMissing += "AutonomyManager.mAutonomyQueueLowLOD ";
            if (sAqMissing.Length == 0)
            {
                sAqHooked = Patch(typeof(AutonomyManager), "GetNextAutonomyQueue", Type.EmptyTypes, typeof(AqMgrHook), "NextHook", "NextOrig");
                if (!sAqHooked) sAqMissing += "AutonomyManager.GetNextAutonomyQueue";
            }
            sAqMissing = sAqMissing.Trim();
            if (sAqMissing.Length > 0) AppliedLog().Add("autqueue: not found: " + sAqMissing);
        }

        // world load: the old world's manager and Sims are gone
        static void AutQueueWorldLoad() { sAqStamp.Clear(); sAqHhStamped = 0; sAqRun = 0; sFsqRepeat.Clear(); sFsqRun = 0; ErqWorldLoad(); }

        public class AqMgrHook
        {
            public LinkedList<Autonomy> NextHook()
            {
                LinkedList<Autonomy> q = NextOrig();
                try { return AqNext(this, q); }
                catch (ResetException) { throw; }
                catch (Exception e) { AqError(e); return q; }
            }

            public LinkedList<Autonomy> NextOrig() { return null; }  // receives AutonomyManager.GetNextAutonomyQueue's body
        }

        static ulong AqId(Autonomy a) { Sim s = a != null ? a.Actor : null; return s != null ? s.ObjectId.Value : 0UL; }

        // household = household, selected or unknown scope (IsPlayerSim); a destroyed Sim's entry is skipped by EA: no turn for it
        static int AqKindNow(Autonomy a)
        {
            Sim s = a != null ? a.Actor : null;
            return s != null && !s.HasBeenDestroyed && IsPlayerSim(s) ? AutQueueCore.kKindHousehold : AutQueueCore.kKindNpc;
        }

        static int AqKind(Autonomy a)
        {
            long v;
            return sAqStamp.TryGetValue(AqId(a), out v) ? (int)(v & 1) : AqKindNow(a);
        }

        // New entries are appended (AutonomyManager.Enqueue, OnAutonomyLODChanged: AddLast only), so the unstamped ones sit at
        // the tail: walk back until three stamped entries in a row (an LOD move re-appends a stamped entry behind new ones).
        static void AqStampTail(LinkedList<Autonomy> list, long now)
        {
            int known = 0;
            for (LinkedListNode<Autonomy> n = list.Last; n != null && known < 3; n = n.Previous)
            {
                ulong id = AqId(n.Value);
                if (id == 0 || sAqStamp.ContainsKey(id)) { known++; continue; }
                known = 0;
                int kind = AqKindNow(n.Value);
                sAqStamp[id] = (now << 1) | (long)kind;
                if (kind == AutQueueCore.kKindHousehold) sAqHhStamped++;
                else FsqStamp(id, n.Value);
            }
        }

        // stamps of entries that left the queue without a pick (AutonomyManager.RemoveActor: reset, destroyed)
        static void AqPurge(LinkedList<Autonomy> high, LinkedList<Autonomy> low)
        {
            Dictionary<ulong, long> keep = new Dictionary<ulong, long>();
            int hh = 0;
            for (int i = 0; i < 2; i++)
                for (LinkedListNode<Autonomy> n = (i == 0 ? high : low).First; n != null; n = n.Next)
                {
                    ulong id = AqId(n.Value);
                    long v;
                    if (id != 0 && !keep.ContainsKey(id) && sAqStamp.TryGetValue(id, out v)) { keep[id] = v; hh += (int)(v & 1); }
                }
            PatchCounters()[kAqPurged] += sAqStamp.Count - keep.Count;
            sAqStamp.Clear();
            foreach (KeyValuePair<ulong, long> kv in keep) sAqStamp[kv.Key] = kv.Value;
            sAqHhStamped = hh;
            FsqPurge();
        }

        static LinkedList<Autonomy> AqNext(object mgr, LinkedList<Autonomy> q)
        {
            int[] c = PatchCounters();
            if (sAqReact != null)
            {
                System.Collections.Queue rq = sAqReact.GetValue(mgr) as System.Collections.Queue;
                int rn = rq != null ? rq.Count : 0;
                if (rn > 0) { c[kAqReactN]++; c[kAqReactSum] = AutQueueCore.SatAdd(c[kAqReactSum], rn); if (rn > c[kAqReactMax]) c[kAqReactMax] = rn; }
            }
            if (q == null) { c[kAqEmpty]++; return q; }  // both lists empty
            LinkedList<Autonomy> high = sAqHigh.GetValue(mgr) as LinkedList<Autonomy>, low = sAqLow.GetValue(mgr) as LinkedList<Autonomy>;
            if (high == null || low == null || (q != high && q != low)) return q;
            long now = Simulator.TicksElapsed();
            if (sAqSince < 0) sAqSince = now;
            AqStampTail(high, now); AqStampTail(low, now);
            int depth = high.Count + low.Count;
            if (sAqStamp.Count > depth + 32) AqPurge(high, low);
            c[kAqDepth] = AutQueueCore.SatAdd(c[kAqDepth], depth); c[kAqDepthN]++;

            LinkedList<Autonomy> pickList = q;
            // no household entry stamped: EA's order, no scan (the common pass)
            if (sAqHhStamped > 0)
            {
                bool on = ShortcutOn("autqueuehh"), moved;
                int what;
                pickList = AutQueueCore.Pick(q, q == high ? low : high, sAqKind, on, sAqMaxRun, ref sAqRun, out what, out moved);
                if (what == AutQueueCore.kEa && AqKind(q.First.Value) == AutQueueCore.kKindNpc) AqPurge(high, low);  // no household entry left: its stamp was stale
                if (moved)
                {
                    if (!on) c[kAqWould]++;
                    else if (what == AutQueueCore.kNpc) c[kAqNpcTurn]++;
                    else c[kAqMoved]++;
                }
            }
            else sAqRun = 0;
            FsqOrder(pickList, c);  // freshfirst (FreshFirst.cs)

            Autonomy a = pickList.First.Value;
            ulong id = AqId(a);
            long v;
            if (id != 0 && sAqStamp.TryGetValue(id, out v))
            {
                sAqStamp.Remove(id);
                bool hh = (v & 1) != 0;
                long wait = now - (v >> 1);
                if (wait < 0) wait = 0;
                if (hh)
                {
                    if (sAqHhStamped > 0) sAqHhStamped--;
                    c[kAqHh]++; sAqHhTicks += wait; c[kAqHhTicks] = AutQueueCore.SatAdd(c[kAqHhTicks], wait);
                    if (wait > c[kAqHhMax]) { c[kAqHhMax] = AutQueueCore.SatAdd(0, wait); sAqLast = "longest household wait " + wait + " ticks, depth " + depth; }
                }
                else
                {
                    FsqPicked(id, wait, c);
                    c[kAqNpc]++; sAqNpcTicks += wait; c[kAqNpcTicks] = AutQueueCore.SatAdd(c[kAqNpcTicks], wait);
                    if (wait > c[kAqNpcMax]) c[kAqNpcMax] = AutQueueCore.SatAdd(0, wait);
                }
            }
            else c[kAqNoStamp]++;
            return pickList;
        }

        static void AqError(Exception e)
        {
            int n = PatchCounters()[kAqErrors]++;
            sAqLastError = "autqueue: error: " + e.GetType().Name + ": " + e.Message;
            if (n < 3) DiagLine(sAqLastError);
        }

        // ---- check ----

        const float kAqTicksPerSimMinute = 37.5f;  // [verified, decompiled SimClock.kSimulatorTicksPerSimMinute]

        static string AqMean(long ticks, int n) { return n > 0 ? (ticks / (float)n).ToString("0.0") + " ticks = " + (ticks / (float)n / kAqTicksPerSimMinute).ToString("0.00") + " sim-min" : "-"; }

        static string AqCounters()
        {
            int[] c = PatchCounters();
            int sims = 0;
            try { Sims3.Gameplay.CAS.Household h = Sims3.Gameplay.CAS.Household.ActiveHousehold; if (h != null) sims = h.CurrentMembers.Count; } catch (Exception) { }
            long span = sAqSince >= 0 ? Simulator.TicksElapsed() - sAqSince : 0;
            // household wait as docs/935 reports it: sim-seconds per Sim-hour (span x the household's size now)
            float simHours = span / kAqTicksPerSimMinute / 60f * sims;
            return "autqueue: picks household " + c[kAqHh] + " (wait mean " + AqMean(sAqHhTicks, c[kAqHh]) + ", max " + c[kAqHhMax] + " ticks, sum " + sAqHhTicks
                + (simHours > 0f ? ", " + (sAqHhTicks / kAqTicksPerSimMinute * 60f / simHours).ToString("0.0") + " sim-s per Sim-hour over " + simHours.ToString("0") + " Sim-hours of " + sims + " Sims" : "")
                + "); NPC " + c[kAqNpc] + " (wait mean " + AqMean(sAqNpcTicks, c[kAqNpc]) + ", max " + c[kAqNpcMax] + " ticks, sum " + sAqNpcTicks
                + "); household moved ahead " + c[kAqMoved] + ", NPC turns after " + sAqMaxRun + " in a row " + c[kAqNpcTurn] + "; off: would move " + c[kAqWould]
                + "; depth mean " + (c[kAqDepthN] > 0 ? (c[kAqDepth] / (float)c[kAqDepthN]).ToString("0.0") : "-") + " over " + c[kAqDepthN] + " passes, empty passes " + c[kAqEmpty]
                + "; reaction queue: passes with a reaction waiting " + c[kAqReactN] + ", mean depth " + (c[kAqReactN] > 0 ? (c[kAqReactSum] / (float)c[kAqReactN]).ToString("0.0") : "-") + ", max " + c[kAqReactMax]
                + "; picks without a stamp " + c[kAqNoStamp] + ", stamps purged " + c[kAqPurged] + ", open " + sAqStamp.Count + " (household " + sAqHhStamped + ")"
                + "; hook " + (sAqHooked ? "in" : "not installed") + "; errors " + c[kAqErrors] + (sAqLastError.Length > 0 ? " (last: " + sAqLastError + ")" : "")
                + "; " + GlMembers(sAqMissing) + (sAqLast.Length > 0 ? "; " + sAqLast : "");
        }

        class AqEnt { public int Kind; public AqEnt(int k) { Kind = k; } }
        static int AqEntKind(AqEnt e) { return e.Kind; }

        // AutQueueCheck run: the rules on lists of our own (no game state touched). result: the counters. reset: counters to 0.
        public static object AutQueueCheck(string what)
        {
            if (what == "result") return AqCounters();
            if (what == "reset")
            {
                int[] c = PatchCounters();
                for (int i = kAqHh; i <= kAqReactMax; i++) c[i] = 0;
                sAqHhTicks = sAqNpcTicks = 0; sAqSince = -1; sAqLast = "";
                return "autqueue: counters reset";
            }
            if (what != "run") return "autqueue <run|result|reset>";
            bool on = ShortcutOn("autqueuehh");
            const int N = AutQueueCore.kKindNpc, H = AutQueueCore.kKindHousehold;
            AutQueueKind<AqEnt> kind = AqEntKind;
            // high: N N H, low: N H. EA's turn: high.
            LinkedList<AqEnt> high = new LinkedList<AqEnt>(), low = new LinkedList<AqEnt>();
            AqEnt h1 = new AqEnt(H), h2 = new AqEnt(H), n1 = new AqEnt(N);
            high.AddLast(n1); high.AddLast(new AqEnt(N)); high.AddLast(h1); low.AddLast(new AqEnt(N)); low.AddLast(h2);
            int run = 0, w; bool moved;
            LinkedList<AqEnt> r = AutQueueCore.Pick(high, low, kind, true, 1, ref run, out w, out moved);
            bool fixedNow = r == high && high.First.Value == h1 && moved && w == AutQueueCore.kHousehold && run == 1 && high.Count == 3 && low.Count == 2;
            high.RemoveFirst();
            // the run is used up: the NPC at EA's head goes next although a household entry waits in the other list
            r = AutQueueCore.Pick(high, low, kind, true, 1, ref run, out w, out moved);
            bool fair = r == high && high.First.Value == n1 && !moved && w == AutQueueCore.kNpc && run == 0;
            // compare mode moves nothing; one kind alone keeps EA's order
            LinkedList<AqEnt> only = new LinkedList<AqEnt>();
            only.AddLast(new AqEnt(N)); only.AddLast(new AqEnt(N));
            int run2 = 0;
            AqEnt lowHead = low.First.Value, highHead = high.First.Value;
            bool controls = AutQueueCore.Pick(low, high, kind, false, 1, ref run2, out w, out moved) == low && moved && low.First.Value == lowHead && high.First.Value == highHead
                && AutQueueCore.Pick(only, new LinkedList<AqEnt>(), kind, true, 1, ref run2, out w, out moved) == only && !moved && w == AutQueueCore.kEa
                && AutQueueCore.Pick<AqEnt>(null, low, kind, true, 1, ref run2, out w, out moved) == null
                && AutQueueCore.Decide(true, true, 2, 2) == AutQueueCore.kNpc && AutQueueCore.Decide(true, true, 1, 2) == AutQueueCore.kHousehold && AutQueueCore.MaxRun(0) == 1;
            return "autqueue check (switch " + (on ? "on" : "off") + ", max run " + sAqMaxRun + "): a waiting household entry is searched before the NPCs=" + (fixedNow && on)
                + "; control: an NPC turn after the run, compare mode moves nothing, one kind alone keeps EA's order, empty queue=" + (fair && controls)
                + "; verdict: " + GlVerdict(on, fixedNow && on, fair && controls, sAqMissing.Length == 0 && (sAqHooked || !on)) + "; " + AqCounters();
        }
    }
}
