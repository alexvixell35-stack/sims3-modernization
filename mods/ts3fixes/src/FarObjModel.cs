using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Far-object lot machine (docs/350 §4, §5; lane FO), the part FarLight needs. No EA types: compiled into tools/selftest/farobj.
    // Built: states Live, GoFarPending, FarLight, Excluded and transitions L1, L2, L4, L6, L11, L12, L13, L14 (FarLight side).
    // L6 as built: the caller resets the lot's pulse timers and pays the skipped zombie time once (Leave / TakeLeft).
    // FO-4 (docs/358 §9): FarParked with its park snapshot (L3, L5), promote (L8-L10 in one step: nothing to catch up, see
    // below), the owner state flag, the fire-list function, seed / draw / range (§8) and the transition trace.
    // G-model as built: no timer row has a machine yet (FO-6), so a park is exact only while none of the lot's timers
    // comes due. The park therefore ends on the tick of the first due row (Due, asked by Hook A on every call) and a lot
    // whose first timer is nearer than MinParkMin does not park. EA fires every timer itself, on its own tick.
    // FO-7 (FarObjApply.cs, docs/358 §12): a row whose class has a model and an apply step (Cls > 0) does not bound
    // NextDue; Unpark applies its model fires through EA's callbacks and re-arms it. Every other row still ends the park.
    // Not built: PendingLive as a state that lasts, L7, L15, the Leave / Remove actions as such, due queue (Hook A asks per lot).
    // A record exists only for GoFarPending, FarLight and FarParked lots (Live and Excluded lots have none) and holds ids
    // and numbers only. One drop function removes a record and releases the lot's own park from FarHold. A FarHold row
    // without the state flag (a diagnostic park) is not this machine's and is never released here.
    public static class FarObjModel
    {
        public const int Live = 0, GoFarPending = 1, FarLight = 2, FarParked = 3, PendingLive = 4, Excluded = 5;
        // docs/350 §4.3 rows as bits; XBoat is ours (a houseboat lot moves: never far in this build)
        public const int X1 = 1, X2 = 2, X3 = 4, X4 = 8, X6 = 16, X7 = 32, X8 = 64, X9 = 128, X10 = 256, XBoat = 512;
        public const int kHouseholdRows = X1 | X2 | X3 | X4 | X6 | X8;
        // per-pulse answers
        public const int Run = 0, Skip = 1, Would = 2;
        // reason of a logged transition (docs/350 §5.2, the part built)
        public const int WhyDwell = 1, WhyNear = 2, WhySim = 3, WhyScope = 4, WhyDue = 5, WhyWrite = 6, WhyExcl = 7, WhySwitch = 8, WhyGone = 9, WhyAll = 10, WhyOrphan = 11, WhyFlush = 12, WhyDoor = 13;
        // G-model bits that kept a lot out of FarParked: a timer due soon, too many rows, manager not readable, FarHold refused,
        // FO-10: an object with its own script loop and no pause hook on the lot
        public const int BSoon = 1, BRows = 2, BRead = 4, BHold = 8, BThread = 16;
        public const ulong ModelVersion = 2;  // mv.fo (docs/343 W line): a new slot or a changed model bumps it (2: FO-9 model fixes)

        // docs/350 §14 defaults; read at use, so a harness can shorten them
        public static float ParkEdgeM = 200f, NearEdgeM = 150f, MinPulseM = 10f;
        public static int ParkDwellMin = 30, BoundaryPassMin = 5, MinParkMin = 30, TimerRowsMax = 512;
        // RX-5: the boundary pass judges at most LotsPerSlice lots per sim tick, a count: real time never decides which
        // lots are judged on which tick (the FarHub 2 ms budget did).
        public static int LotsPerSlice = 32;
        public static int SliceEnd(int idx, int n) { return Math.Min(n, idx + Math.Max(1, LotsPerSlice)); }

        public sealed class Rec
        {
            public int State, Pass, Dec;
            public long Since, At = -1;      // dwell start (sim ticks); tick of the cached pulse answer
            public bool Skipped;             // a pulse was really skipped since the lot took FarLight (never in shadow)
            public float ZombieOwed;         // sim minutes of skipped UpdateNumZombiesOnLot calls, paid back at go-near (L6)
            public float X, Y, Z, R;         // lot centre and bounding radius, as of the last pass
            // FO-4, FarParked only: tick of the park, earliest due of the snapshot rows (long.MaxValue = none)
            public long ParkStart = -1, NextDue = long.MaxValue, RetryAt;
            public int Ti, Why, Block, Rows; // logged transitions, last reason, G-model bits of the last refused park, snapshot rows
            public long[] Due, Period;       // park snapshot (docs/350 §9.1 step 2): one row per armed timer, numbers only
            public bool Shadow;              // FO-5: a would-park (farobjlotshadow): record and snapshot only, no FarHold row
            // FO-7, per snapshot row: machine id of a skipped row (0 = ends the park when due), owner object id, handle id,
            // the model row read at park (J4, numbers only) and its tuning value (J5). Skips = rows with Cls > 0.
            public int[] Cls, Tune;
            public ulong[] Obj, H;
            public object[] Row;
            public int Skips;
        }

        static readonly Dictionary<ulong, Rec> sRecs = new Dictionary<ulong, Rec>();
        static readonly List<ulong> sTmp = new List<ulong>();

        public static int RecordsHigh, LightLots, LightIn, GoNear, Gone, BlockSim, ExclHousehold, ExclOther, Drops, NearCall, SimArrive, HhCaught, LeftLost;
        // FO-4. LightLots counts every lot whose pulses stop (FarLight and FarParked).
        public static int ParkedLots, ParkedHigh, Parks, Promotes, PromoteDue, PromoteWrite, Orphans, Late, Resnaps, TimerRows, BlockSoon, BlockRows, BlockRead, BlockHold, HhParked;
        static long sNow;  // tick of the last call that carried one (trace stamp of a drop)
        // FO-5: would-parks, would-parks whose timers changed with nothing due, sim ticks spent would-parked, lots promoted by a save flush
        public static int ShadowParks, ShadowDiff, FlushLots;
        // FO-10: parks refused by an own-thread object, far lots woken by queued door privacy work
        public static int BlockThread, DoorWake;
        public static int Mutate;  // selftests only: 1 = own-thread guard off, 2 = door wake off, 4 = a Sim on the lot does not wake it
        public static long ShadowTicks;

        // L6 work for the caller: lots that left FarLight after a real skip, with the zombie time they are owed. The caller
        // takes the rows in the same call that produced them (pulse timers reset, zombie body paid once on its next run).
        public const int kLeftMax = 65536;
        static readonly List<ulong> sLeftIds = new List<ulong>();
        static readonly List<float> sLeftOwed = new List<float>();
        public static int LeftCount { get { return sLeftIds.Count; } }
        public static void TakeLeft(List<ulong> ids, List<float> owed) { ids.AddRange(sLeftIds); owed.AddRange(sLeftOwed); ClearLeft(); }
        public static void ClearLeft() { sLeftIds.Clear(); sLeftOwed.Clear(); }
        static void Leave(ulong lot, Rec r)
        {
            LightLots--;
            if (!r.Skipped) return;  // shadow, or nothing was skipped: the lot is exactly as EA left it
            if (sLeftIds.Count >= kLeftMax) { LeftLost += sLeftIds.Count; ClearLeft(); }  // a caller that never takes them
            sLeftIds.Add(lot); sLeftOwed.Add(r.ZombieOwed);
            r.Skipped = false; r.ZombieOwed = 0f;
        }
        public static int Records { get { return sRecs.Count; } }
        public static Rec Get(ulong lot) { Rec r; return sRecs.TryGetValue(lot, out r) ? r : null; }
        public static int State(ulong lot) { Rec r; return sRecs.TryGetValue(lot, out r) ? r.State : Live; }

        // The one drop function (docs/350 §13.3): the record goes and the lot leaves FarHold. Leaving FarLight after a real
        // skip queues the L6 row (Leave) for the caller.
        public static bool Drop(ulong lot, int why = WhyAll)
        {
            Rec r;
            if (!sRecs.TryGetValue(lot, out r)) return false;
            Watch(lot, "drop@" + sNow + " w" + why + " from" + r.State);
            if (r.State == FarParked) Unpark(lot, r, sNow, why);
            if (r.State == FarLight) Leave(lot, r);
            sRecs.Remove(lot);
            return true;
        }

        // ---- FO-4: park, promote, fire list, seed -----------------------------------------------------------------------

        // EA fires a timer on the first Simulate whose clock is past its due (due < now) and re-arms a repeating one to the
        // first period boundary not before now [verified, AlarmManager.Simulate]. Fire list of docs/350 §6.3 as a count:
        // fires of one timer on the ticks (from, to] of a manager that is simulated on every tick (fire k on due + k * period + 1).
        public static long Fires(long due, long period, long from, long to)
        {
            if (to <= from || due >= to) return 0;
            if (period <= 0) return due >= from ? 1 : 0;
            long last = (to - 1 - due) / period;
            long first = due >= from ? 0 : (from - due + period - 1) / period;
            return last >= first ? last - first + 1 : 0;
        }

        // docs/350 §8 (M of docs/345 §8.1, the SplitMix64 finaliser). No draw is used by a built model yet: FO-6's models call these.
        public static ulong M(ulong z)
        {
            unchecked
            {
                z += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
        public static ulong SeedObj(ulong worldSeed, ulong lotId, ulong objectId, ulong modelVersion) { return M(M(M(M(worldSeed) ^ lotId) ^ objectId) ^ modelVersion); }
        public static ulong Draw(ulong seedObj, ulong slot, ulong dueTick, ulong k) { return M(M(M(seedObj ^ slot) ^ dueTick) ^ k); }
        public static uint Range(ulong draw, uint n) { return (uint)(((draw >> 32) * n) >> 32); }

        // Trace (docs/350 §13.1): the last kTraceMax park / promote transitions and a running hash over all of them.
        // FO-5 writes the docs/343 E lines from it.
        public const int kTraceMax = 256;
        static readonly long[] sTrTick = new long[kTraceMax];
        static readonly ulong[] sTrLot = new ulong[kTraceMax];
        static readonly int[] sTrInfo = new int[kTraceMax];
        public static int TraceCount;
        // RX-5: the hash folds its lines sorted by (tick, lot, object, info), per batch of one call tick (sNow), as docs/350
        // §13.1 and the FS trace do: the order events are handled in (dictionary walks, lot order) cannot change it. A read
        // folds the open batch into a copy, so reading never splits a batch.
        static ulong sTraceHash;
        static long sBatchAt = long.MinValue;
        static readonly List<long> sBT = new List<long>();
        static readonly List<ulong> sBL = new List<ulong>(), sBO = new List<ulong>(), sBI = new List<ulong>();
        static readonly List<int> sBIdx = new List<int>();
        public static ulong TraceHash { get { return Fold(sTraceHash); } }
        public static void TraceAdd(long tick, ulong lot, ulong obj, ulong info)
        {
            if (sNow != sBatchAt) { sTraceHash = Fold(sTraceHash); sBT.Clear(); sBL.Clear(); sBO.Clear(); sBI.Clear(); sBatchAt = sNow; }
            sBT.Add(tick); sBL.Add(lot); sBO.Add(obj); sBI.Add(info);
        }
        static ulong Fold(ulong h)
        {
            sBIdx.Clear();
            for (int i = 0; i < sBT.Count; i++) sBIdx.Add(i);
            sBIdx.Sort(delegate(int a, int b)
            {
                int c = sBT[a].CompareTo(sBT[b]);
                if (c == 0) c = sBL[a].CompareTo(sBL[b]);
                if (c == 0) c = sBO[a].CompareTo(sBO[b]);
                if (c == 0) c = sBI[a].CompareTo(sBI[b]);
                return c;
            });
            foreach (int i in sBIdx) h = TraceMix(h, sBT[i], sBL[i], sBO[i], sBI[i]);
            return h;
        }
        // one lot's trace lines since a tick, oldest first: "+<min> <from>><to> w<why>" (seedlot diagnostic; perMin = ticks per sim minute)
        public static string TraceOf(ulong lot, long since, long perMin)
        {
            string s = "";
            for (int i = Math.Max(0, TraceCount - kTraceMax); i < TraceCount; i++)
            {
                int k = i % kTraceMax, info = sTrInfo[k];
                if (sTrLot[k] != lot || sTrTick[k] < since) continue;
                s += " +" + (sTrTick[k] - since) / Math.Max(1L, perMin) + " " + (info >> 12 & 15) + ">" + (info >> 8 & 15) + " w" + (info & 255);
            }
            return s.Length == 0 ? "none" : s.Substring(1);
        }
        static void Log(ulong lot, Rec r, long tick, int from, int to, int why)
        {
            r.Ti++; r.Why = why;
            int i = TraceCount++ % kTraceMax;
            sTrTick[i] = tick; sTrLot[i] = lot; sTrInfo[i] = (r.Ti & 0xFFFF) << 16 | from << 12 | to << 8 | why;
            TraceAdd(tick, lot, 0, (ulong)(from << 12 | to << 8 | why));
        }
        // One trace line into a running hash. Lot lines (obj 0, info = from << 12 | to << 8 | why) hash as FO-4 did; an
        // object line of a named model (FarObjClasses, FO-6) also mixes its object id, info = from << 32 | to << 8 | why.
        public static ulong TraceMix(ulong h, long tick, ulong lot, ulong obj, ulong info)
        {
            h = M(M(h ^ (ulong)tick) ^ lot);
            return M((obj == 0 ? h : M(h ^ obj)) ^ info);
        }
        // i counts from the oldest kept line (0 .. min(TraceCount, kTraceMax) - 1).
        public static bool TraceAt(int i, out long tick, out ulong lot, out int ti, out int from, out int to, out int why)
        {
            int n = TraceCount < kTraceMax ? TraceCount : kTraceMax, j = (TraceCount - n + i) % kTraceMax;
            bool ok = i >= 0 && i < n;
            if (!ok) j = 0;
            tick = sTrTick[j]; lot = sTrLot[j]; ti = sTrInfo[j] >> 16 & 0xFFFF; from = sTrInfo[j] >> 12 & 15; to = sTrInfo[j] >> 8 & 15; why = sTrInfo[j] & 255;
            return ok;
        }

        // L3 / L5 guard part that needs no EA read: true = the caller reads the lot's timer rows and calls Park.
        public static bool WantsPark(ulong lot, long now, long dwellTicks)
        {
            Rec r;
            return sRecs.TryGetValue(lot, out r) && now >= r.RetryAt && (r.State == FarLight || (r.State == GoFarPending && now - r.Since >= dwellTicks));
        }

        // L3 / L5. due / period: the lot manager's armed timers as read on this tick (n rows, copied). readOk: the manager
        // was readable. holdOk: FarHold would take the lot (switch on, not shadow, lot not exempt: EP2). False = not parked.
        // shadow (FO-5): every guard is asked, the record and the snapshot are kept, FarHold is not touched.
        // FO-7: cls / obj / h / row / tune per row (null = no row is skipped); a row with cls > 0 does not bound the park.
        public static bool Park(ulong lot, long now, long minTicks, long[] due, long[] period, int n, bool readOk, bool holdOk, bool shadow = false,
            int[] cls = null, ulong[] obj = null, ulong[] h = null, object[] row = null, int[] tune = null, int threads = 0)
        {
            Rec r;
            sNow = now;
            if (!sRecs.TryGetValue(lot, out r) || r.State == FarParked) return false;
            int b = !readOk ? BRead : n > TimerRowsMax ? BRows : 0;
            long min = long.MaxValue;
            if (b == 0) for (int i = 0; i < n; i++) if (due[i] < min && (cls == null || cls[i] == 0)) min = due[i];
            if (b == 0 && min - now < minTicks) { b = BSoon; r.RetryAt = min + 1; }   // once that timer has fired, the lot asks again
            if (b == 0 && threads > 0 && (Mutate & 1) == 0) { b = BThread; r.RetryAt = now + minTicks; }  // FO-10: the object runs on; ask again later
            if (b == 0 && (!holdOk || (!shadow && !FarHoldCore.ParkLotModel(lot)))) b = BHold;
            r.Block = b;
            if (b != 0)
            {
                if (b == BSoon) BlockSoon++; else if (b == BRows) BlockRows++; else if (b == BRead) BlockRead++; else if (b == BThread) BlockThread++; else BlockHold++;
                return false;
            }
            int from = r.State;
            if (from != FarLight) { LightLots++; r.At = -1; r.Skipped = false; r.ZombieOwed = 0f; }  // L3: the pulses stop with the park
            r.State = FarParked; r.ParkStart = now; r.NextDue = min; r.Rows = n;
            r.Due = new long[n]; r.Period = new long[n];
            Array.Copy(due, r.Due, n); Array.Copy(period, r.Period, n);
            r.Cls = new int[n]; r.Tune = new int[n]; r.Obj = new ulong[n]; r.H = new ulong[n]; r.Row = new object[n]; r.Skips = 0;
            if (cls != null)
            {
                Array.Copy(cls, r.Cls, n); Array.Copy(tune, r.Tune, n); Array.Copy(obj, r.Obj, n); Array.Copy(h, r.H, n); Array.Copy(row, r.Row, n);
                for (int i = 0; i < n; i++) if (cls[i] > 0) r.Skips++;
                FarObjApply.Rows += r.Skips;
            }
            r.Shadow = shadow;
            if (lot == WatchLot && WatchLot != 0)
            {
                string c = "";
                if (cls != null) for (int i = 0; i < n; i++) if (cls[i] > 0) c += (c.Length == 0 ? "" : ",") + cls[i];
                Watch(lot, "park@" + now + " n" + n + " s" + r.Skips + (c.Length == 0 ? "" : "(" + c + ")"));
            }
            if (shadow) ShadowParks++; else Parks++;
            TimerRows += n;
            if (++ParkedLots > ParkedHigh) ParkedHigh = ParkedLots;
            Log(lot, r, now, from, FarParked, WhyDwell);
            return true;
        }

        // L8-L10 in one step: nothing was skipped that EA has to get back, so the lot only leaves FarHold and keeps FarLight.
        static void Unpark(ulong lot, Rec r, long now, int why)
        {
            if (r.Shadow) ShadowTicks += now - r.ParkStart; else FarHoldCore.ReleaseLotModel(lot);
            // FO-7: the skipped rows' model fires through EA's callbacks, before anything else of EA runs on the lot (Hook A
            // returns into Simulate, the flush into SaveGame). A gone lot has nothing to apply to. The record is FarLight
            // before any callback runs (a nested drop of this lot then finds a consistent record): Run gets a detached copy.
            Rec ap = null;
            if (r.Skips > 0 && !r.Shadow && why != WhyGone) { ap = new Rec(); ap.Rows = r.Rows; ap.Due = r.Due; ap.Cls = r.Cls; ap.Tune = r.Tune; ap.Obj = r.Obj; ap.H = r.H; ap.Row = r.Row; }
            r.Shadow = false;
            ParkedLots--; Promotes++; TimerRows -= r.Rows;
            if (why == WhyDue) PromoteDue++; else if (why == WhyWrite) PromoteWrite++; else if (why == WhyScope) HhParked++;
            r.State = FarLight; r.ParkStart = -1; r.NextDue = long.MaxValue; r.Rows = 0; r.Due = null; r.Period = null;
            r.Cls = r.Tune = null; r.Obj = r.H = null; r.Row = null; r.Skips = 0;
            Log(lot, r, now, FarParked, FarLight, why);
            Watch(lot, "wake@" + now + " w" + why + (ap == null ? "" : " a" + ap.Rows));
            if (ap != null) try { FarObjApply.Run(lot, ap, now, why == WhyFlush); } catch (Exception) { FarObjApply.Fallback++; }
        }

        // Hook A, every call for a lot whose FarHold row has the state flag. timers: the manager's armed timer count now
        // (-1 = not readable). True = simulate the manager now: a row is due on this tick, or the queue changed since the
        // park (an outside write, near trigger 4), or the row has no record (counted, released).
        public static bool Due(ulong lot, long now, int timers)
        {
            Rec r;
            sNow = now;
            if (!sRecs.TryGetValue(lot, out r) || r.State != FarParked) { Orphans++; FarHoldCore.ReleaseLotModel(lot); return true; }
            if (r.NextDue >= now && timers == r.Rows) return false;
            Unpark(lot, r, now, r.NextDue < now ? WhyDue : WhyWrite);
            return true;
        }

        // Save flush (docs/350 §9.4, FO-5): every FarParked lot leaves FarHold before EA writes and asks to park again
        // only from retryAt on. Returns how many.
        public static int FlushParked(long now, long retryAt)
        {
            if (ParkedLots == 0) return 0;
            sNow = now;
            int n = 0;
            sTmp.Clear();
            foreach (KeyValuePair<ulong, Rec> kv in sRecs) if (kv.Value.State == FarParked) sTmp.Add(kv.Key);
            sTmp.Sort();  // lot id order: the trace does not depend on dictionary order
            foreach (ulong id in sTmp) { Rec r = sRecs[id]; Unpark(id, r, now, WhyFlush); r.RetryAt = retryAt; n++; }
            sTmp.Clear();
            FlushLots += n;
            return n;
        }

        // Hook A found the lot exempt (EP5: world / active / home lot, a household, selected or unknown-scope Sim on it).
        public static bool Evict(ulong lot, long now) { sNow = now; return Drop(lot, WhyScope); }

        // FO-12 (docs/358 §16): an outside write is about to land on a parked lot (EA's nightly Lot.MagicallyCleanUp: throw-aways,
        // puddle removal, the season kick). The lot leaves FarHold first, its skipped rows applied as on any promote, and keeps
        // FarLight; it parks again on a later pass. Hook A's timer-count check misses a write that adds as many timers as it
        // removes, and an apply after EA destroyed a skipped row's object has nothing to apply to.
        public static int Wakes;
        // seedlot diagnostic: one watched lot's parks (timer rows, skipped rows by class) and promotes (why, skipped rows applied)
        public static ulong WatchLot;
        public static string WatchLog = "";
        static void Watch(ulong lot, string s) { if (lot == WatchLot && WatchLot != 0 && WatchLog.Length < 600) WatchLog += (WatchLog.Length == 0 ? "" : " ") + s; }
        public static bool Wake(ulong lot, long now)
        {
            Rec r;
            sNow = now;
            if (!sRecs.TryGetValue(lot, out r) || r.State != FarParked) return false;
            Unpark(lot, r, now, WhyWrite);
            Wakes++;
            return true;
        }

        // Boundary pass, a FarParked lot: its timers read again. A timer re-timed while parked (UpdateAlarmTime,
        // SetNewAlarmTime: same count, so Hook A cannot see it) moves NextDue; one already past its due fires late (Late, must be 0).
        // shortcut: such a timer is seen at the next pass (BoundaryPassMin), not on its tick; hook the two setters once a game run shows Late above 0.
        // shadow (FO-5): the same read as the compare of a would-park. EA simulated the manager, so until the first due
        // row nothing may have changed; a change with nothing due is what Hook A's count check or Late would have met (ShadowDiff).
        // FO-7: cls as at Park; a lot with skipped rows is promoted (and applied) on any change instead of re-snapped.
        public static void Resnap(ulong lot, long now, long[] due, long[] period, int n, bool shadow = false, int[] cls = null)
        {
            Rec r;
            sNow = now;
            if (!sRecs.TryGetValue(lot, out r) || r.State != FarParked) return;
            long min = long.MaxValue;
            for (int i = 0; i < n; i++) if (due[i] < min && (cls == null || cls[i] == 0)) min = due[i];
            if (r.Shadow != shadow || (cls == null && r.Skips > 0)) { Unpark(lot, r, now, WhySwitch); return; }  // FO-7: farobjapply turned off
            if (shadow)
            {
                if (r.NextDue < now) Unpark(lot, r, now, WhyDue);
                else if (n != r.Rows || min != r.NextDue) { if (n >= 0) ShadowDiff++; Unpark(lot, r, now, WhyWrite); }
                return;
            }
            if (n < 0 || min < now) { if (n >= 0 && min < r.NextDue) Late++; Unpark(lot, r, now, n < 0 || min < r.NextDue ? WhyWrite : WhyDue); return; }
            if (n == r.Rows && min == r.NextDue) return;
            if (r.Skips > 0) { Unpark(lot, r, now, WhyWrite); return; }
            Resnaps++; TimerRows += n - r.Rows;
            r.Rows = n; r.NextDue = min; r.Due = new long[n]; r.Period = new long[n];
            Array.Copy(due, r.Due, n); Array.Copy(period, r.Period, n);
        }

        // The slow near test (every Sim against the lot's circle) is only worth asking for a lot that is, or is about to be, FarLight.
        public static bool NeedsNear(ulong lot, long now, long dwellTicks)
        {
            Rec r;
            return sRecs.TryGetValue(lot, out r) && (r.State == FarLight || now - r.Since >= dwellTicks);
        }

        // One lot in the boundary pass (EP1 and EP2 in one call: the rows are read on the tick of the transition).
        // edgeDist: nearest viewer to the lot's bounding circle. excl: §4.3 rows that hold. simNear: any Sim on the lot or
        // within its pulse radius (every Sim is EA-owned until the far-Sim model owns some). lightOn: farobjlight or the shadow.
        // lotOn: farobjlot with farhold (FO-4); off = a FarParked lot leaves FarHold at once (the pulses follow lightOn).
        public static int Judge(ulong lot, int pass, long now, long dwellTicks, float edgeDist, int excl, bool simNear, bool lightOn, float x, float y, float z, float r, bool lotOn = true)
        {
            Rec rec;
            bool has = sRecs.TryGetValue(lot, out rec);
            sNow = now;
            if (excl != 0)
            {
                if ((excl & kHouseholdRows) != 0) ExclHousehold++; else ExclOther++;
                if (has) { if (rec.State >= FarLight) GoNear++; Drop(lot, WhyExcl); }   // L11
                return Excluded;
            }
            if (!has)
            {
                if (!(edgeDist > ParkEdgeM) || simNear) return Live;
                rec = new Rec();                                               // L1
                rec.State = GoFarPending; rec.Since = now;
                sRecs[lot] = rec;
                if (sRecs.Count > RecordsHigh) RecordsHigh = sRecs.Count;
            }
            rec.Pass = pass; rec.X = x; rec.Y = y; rec.Z = z; rec.R = r;
            if (edgeDist < NearEdgeM || simNear)                               // L2, L6: any near trigger
            {
                if (simNear && !(edgeDist < NearEdgeM)) BlockSim++;
                if (rec.State >= FarLight) GoNear++;
                Drop(lot, edgeDist < NearEdgeM ? WhyNear : WhySim);
                return Live;
            }
            if (rec.State == FarParked && (!lotOn || (!rec.Shadow && !FarHoldCore.IsModel(lot))))   // V2: a FarParked record without its FarHold row
            {
                if (lotOn) Orphans++;
                Unpark(lot, rec, now, lotOn ? WhyOrphan : WhySwitch);
            }
            if (rec.State == GoFarPending && lightOn && now - rec.Since >= dwellTicks) { rec.State = FarLight; rec.At = -1; rec.Skipped = false; rec.ZombieOwed = 0f; LightIn++; LightLots++; }  // L4
            else if (rec.State == FarLight && !lightOn) { Leave(lot, rec); rec.State = GoFarPending; }  // farobjlight off: no FarLight, the dwell stays met
            return rec.State;
        }

        // A skipped UpdateNumZombiesOnLot call: its time is owed (the zombie-dance time-out and the search interval run on it).
        public static void OweZombie(Rec rec, float minutes) { if (rec != null && minutes > 0f) rec.ZombieOwed += minutes; }

        // FO-10 (docs/358 §15): EA work queued on a far lot that has to run at EA's time (door privacy) wakes it: the record goes
        // (a parked lot is promoted, L8 + L9 in one step) and the caller runs EA's body. False = the lot was not far.
        public static bool Wake(ulong lot, long now, int why)
        {
            Rec r;
            if ((Mutate & 2) != 0 || !sRecs.TryGetValue(lot, out r) || (r.State != FarLight && r.State != FarParked)) return false;
            sNow = now;
            GoNear++;
            if (why == WhyDoor) DoorWake++;
            return Drop(lot, why);
        }

        // FO-10, docs/350 §6.6: classes with their own script loop (docs/348 §2) [verified: each loop method is in the IL index].
        // No pause hook is built, so a lot holding one does not park (G-model ownThread) and stays FarLight, where its loop and
        // its alarms run as EA wrote them. Matched on the object's class or a base class, by simple name. 0 = not one.
        public static readonly string[] OwnThread = { "BirdCage", "MinorPet", "TreeOfProsperity", "CrowdMonster", "HoloDisc" };
        public static int OwnThreadOf(string type) { return Array.IndexOf(OwnThread, type) + 1; }

        // EP4, per call of a pulse hook on a FarLight lot (the three hooks of one lot tick share one answer).
        // frozen: FarHubPaused. scopeOk: an active household and a selected Sim exist. hhLot: X1-X3 re-read (home lot, active
        // lot, a household Sim's current lot). actors: Sims and animals on the lot right now. live: skip for real (else count).
        // Any failed check runs the body and the lot leaves FarLight at once.
        public static int Pulse(ulong lot, Rec rec, long now, bool frozen, bool scopeOk, bool hhLot, int actors, float edgeDist, bool live)
        {
            if (rec == null || (rec.State != FarLight && rec.State != FarParked)) return Run;
            if (frozen) return Run;              // before the cached answer: the sim tick stands still while frozen
            if (rec.At == now) return rec.Dec;
            int leave = 0;
            sNow = now;
            if (edgeDist < NearEdgeM) { NearCall++; leave = WhyNear; }
            else if (!scopeOk || hhLot) { HhCaught++; leave = WhyScope; }
            else if (actors != 0 && (Mutate & 4) == 0) { SimArrive++; leave = WhySim; }  // any Sim, a zombie too (FO-10)
            if (leave != 0) { GoNear++; Drop(lot, leave); return Run; }
            rec.At = now;
            if (live) rec.Skipped = true;
            return rec.Dec = live ? Skip : Would;
        }

        // After a complete pass: a record the pass did not touch belongs to a lot that is gone (L13: no catch-up).
        public static int Sweep(int pass)
        {
            sTmp.Clear();
            foreach (KeyValuePair<ulong, Rec> kv in sRecs) if (kv.Value.Pass != pass) sTmp.Add(kv.Key);
            sTmp.Sort();  // RX-5: lot id order, never dictionary order
            foreach (ulong id in sTmp) { Drop(id, WhyGone); Gone++; }
            int n = sTmp.Count;
            sTmp.Clear();
            return n;
        }

        public static void LotGone(ulong lot) { if (Drop(lot, WhyGone)) Gone++; }

        // L14 (world quit, travel, Edit Town, switch off, stand-down): every record goes; FarLight needs no catch-up.
        // FO-8: a world quit passes WhyGone (the lots are gone: nothing is applied and no row counts as left to EA).
        public static int DropAll(int why = WhyAll)
        {
            int n = sRecs.Count;
            if (n == 0) return 0;
            sTmp.Clear();
            sTmp.AddRange(sRecs.Keys);
            sTmp.Sort();  // RX-5: lot id order: the EA callbacks of the applies run in it, never in dictionary order
            foreach (ulong id in sTmp) Drop(id, why);
            sTmp.Clear();
            Drops += n;
            return n;
        }

        // docs/322 bands (50 / 150 / 400 / 1000 m) for the pulse probe
        public static int Band(float edgeDist) { return edgeDist < 50f ? 0 : edgeDist < 150f ? 1 : edgeDist < 400f ? 2 : edgeDist < 1000f ? 3 : 4; }

        // Selftests only.
        public static void Reset()
        {
            sRecs.Clear(); sTmp.Clear(); ClearLeft();
            RecordsHigh = LightLots = LightIn = GoNear = Gone = BlockSim = ExclHousehold = ExclOther = Drops = NearCall = SimArrive = HhCaught = LeftLost = 0;
            ParkEdgeM = 200f; NearEdgeM = 150f; MinPulseM = 10f; ParkDwellMin = 30; BoundaryPassMin = 5; MinParkMin = 30; TimerRowsMax = 512;
            ParkedLots = ParkedHigh = Parks = Promotes = PromoteDue = PromoteWrite = Orphans = Late = Resnaps = TimerRows = BlockSoon = BlockRows = BlockRead = BlockHold = HhParked = TraceCount = 0;
            sTraceHash = 0; sNow = 0; sBatchAt = long.MinValue; sBT.Clear(); sBL.Clear(); sBO.Clear(); sBI.Clear(); LotsPerSlice = 32;
            ShadowParks = ShadowDiff = FlushLots = Wakes = 0; ShadowTicks = 0;
            BlockThread = DoorWake = Mutate = 0;
            FarObjApply.Reset();
        }
    }
}
