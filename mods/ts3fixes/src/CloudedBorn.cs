using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Internal calls of ts3native clouded.cpp ([Clouded] Born, docs/370 P2). u64 lot ids as (low, high). Call none of them
    // before viewer code 38 answers 1 (CloudedNative is registered then).
    public static class CloudedNative
    {
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Version();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Count();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong Id(int i);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint Expect(uint lo, uint hi, int what);   // 0 count, 1 census, 2 worth, 3 flags, 4 defer bits, 5 ext (docs/370 §55)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PageIn(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Done(uint lo, uint hi, int rc, int censusOk);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Mark(int op, uint lo, uint hi, uint count, uint census, uint worth, uint flags);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int MarkExt(uint lo, uint hi, uint ext);   // docs/370 §55: ext word of a row Mark(1) added
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Clock(uint gLo, uint gHi, uint tLo, uint tHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Open(string world, uint gLo, uint gHi, uint tLo, uint tHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Quit();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int LotCount(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Log(string line);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Seen(string line);   // docs/370 §49: lw/clouded/clouded-create-seen.txt, deduplicated (0 added, 1 had it)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int LodDist();   // docs/1007: WorldManager+0xDC, whole metres, 0 = none
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong TakeRequest();   // docs/1008: next page-in request of another module, 0 = none
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int RecHash(object[] objs, int[] fmts, long[] hashes, int[] status, int[] bytes, int[] arrlen, int from, int to, int threads);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint ListRow(uint lo, uint hi, int what);   // skip-list row (0 count, 1 census, 2 worth, 3 flags, 5 ext, docs/370 §55); ~0 = none
        // re-cloud (docs/370 §75, CloudedRecloud.cs): page-out begin (0 ok, -1..-8 refused, <= -9 fail, -99 fault), write
        // (0 ok, -20 cycle not ended, -99 fault), abort, lot vector object by index, imposter byte (0 save, 1 restore),
        // row state (-1 no row, else flags: 8 page row, 16 same)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int OutBegin(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int OutWrite(int objectCount, uint census, int same);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int OutAbort();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong LotObject(uint lo, uint hi, int index);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Imposter(uint lo, uint hi, int op);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PagedState(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PagedExt(uint lo, uint hi, uint ext);   // docs/370 §78.2: ext word of a re-cloud page row (-1 no row, -2 not paged)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Reserve(int op, uint lo, uint hi);   // docs/370 §65.8 id reserve + page-in remap pairs (ops in clouded.cpp)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Rng(int op);   // docs/370 sec. 69.4: script RNG 0 usable, 1 save, 2 restore (1 = ok)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint RhRec(int i, int what);   // docs/370 sec. 69: rabbit-hole record i (i < 0 = count; 0/1 lot, 2..9 v0..v7)
        // docs/370 §70.5: the mark's adventure keys ('t' lines of the skip list): add one (after its row), count / ids (0 lot, 1 object) / chars of the list's
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int MarkKey(string key, uint lo, uint hi, uint objLo, uint objHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int AdvKeyCount();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong AdvKeyId(int i, int what);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int AdvKeyChar(int i, int j);   // skip-list row (0 count, 1 census, 2 worth, 3 flags, 5 ext, docs/370 §55); ~0 = none
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int ScriptPairs();   // docs/370 §64.5: (id, stream index) pairs of the last page-in; -1 off, -2 refill, -3 page file
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint ScriptPair(int i, int what);   // 0 id lo, 1 id hi, 2 stream index
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint TreeMerge(int i, int what);   // docs/370 §120 (ic version 4; 3 on treedrop1207e only): i < 0 count; 0/1 removed, 2/3 kept, 4/5 lot (lo/hi)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint PageInCost(int what);   // docs/384 §7: timers of the last page-in, us (CL_IC_VERSION 3)
        // save-load deferral (docs/370 10.1, §10.2; CL_IC_VERSION 5): stage op 0 begin (source of lot id), 1 row, 4 vacant-home row, 2 drop, 3 arm (lo 1) / disarm
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int DeferStage(int op, uint lo, uint hi, uint count, uint census, uint worth);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int DeferMatch(uint gLo, uint gHi, uint tLo, uint tHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int DeferCount();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Bound(int i);   // save index bound by the last page-in; i < 0 = count
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint DeferRow(uint lo, uint hi, int what);   // defer list row of the load (0 count, 1 census, ic >= 14: 2/3 t0 lo/hi); ~0 = none
        // docs/1001 (ic version >= 14): [Clouded] CarrySave. op 0 ready (record + patch table, switch on), 1 a held task stack, 2 mark
        // carried for this save, 3 clear every mark; < 0 off
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Carry(int op, uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int KeepFrom(string save);   // the save a travel save's full copy takes (savewrite.cpp); 1 taken
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int DeferLoadNow();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint Census(int op, uint lo, uint hi, uint count, uint census);   // 0 begin, 1 add, 2 write, 3 read (count 0 = count, else census)
        // docs/384 §12 (P2, ic version >= 5 only: 3 = M0 PageInCost, 4 = TreeMerge): native page-in of one lot in slices. budgetUs > 0 = one slice,
        // budgetUs < 0 = the rest now. Returns 1 while work is left, else the final PageIn rc (0, -7, -21, ...): the done signal.
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PageInSlice(uint lo, uint hi, int budgetUs);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint PageInSliced(int what);   // docs/384 §13 (ic version >= 5): 0/1 in-flight lot lo/hi, 2 slices, 3 max slice us, 4 slicing live (docs/370 §154; 0 before 0.36.319-b3r1f1208sl)
        // docs/382 §8 (ic version >= 6; 3 on clouded-imposter-veto-1206 only): op 0 begin (lo 1 = live mode), 1 add a household destination lot, 2 end; -1 = [Clouded] ImposterVeto off
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int ImposterGate(int op, uint lo, uint hi);
        // docs/384 §4.1 r2k (ic version >= 7): the destroy ring ([Clouded] DestroyRecord); op 0 next seq (-1 off), 1 record flags (1 ours,
        // 0 game, -1 gone), 2 drop window open (1) / close (0), 3 capacity; DestroyRecId(seq) = the record's object id (0 gone)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int DestroyRec(int op, int arg);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong DestroyRecId(int seq);
        // docs/389 N2 (ic version >= 9): the create ring ([Clouded] LotJournal); op 0 next seq (-1 off), 1 arm the object-created
        // node (1 listed, 0 refused), 2 capacity; LotJournalId(seq) = the created object's id (0 not written or overwritten)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int LotJournal(int op, int arg);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong LotJournalId(int seq);
        // docs/389 N1 (ic version >= 8): row of a lot (-1 none; the Count + Id loop in one call), set generation (changes at every
        // row add / removal / reorder / reset), every object id of a lot's vector into buf (returns LotCount's value; ids past
        // buf.Length are not written; an unreadable object is id 0, as LotObject)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int IndexOf(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint Gen();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int LotObjects(uint lo, uint hi, ulong[] buf);
        // docs/370 §159.3 (ic version >= 10): this thread's interpreter frames, innermost first, "<assembly>|<class>|<method>\n" rows
        // into buf; returns the chars written, -1 unreadable / no context, -2 EA 1.69 (walk verified on Steam 1.67 only, docs/51 §737)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int CallerFrames(char[] buf);
        // docs/395 (ic version >= 11; 10 = CallerFrames): preload names a lot it is about to page in; native reads and checks a paged row's page file on its
        // file worker ([Clouded] Offload). 1 posted, 0 not a paged row / one in flight, -1 off
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Prefetch(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int RcKeep(int op, uint lo, uint hi, uint objLo, uint objHi);   // docs/370 §217.6 (ic version 12)
    }

    // docs/370 §113: the only callers of CloudedNative besides Fixes.CbLive. ts3native registers the icalls only when [Clouded]
    // Born=1 went live; an unregistered icall jumps to address 0 (C0000005 at EIP 0, no managed catch), so every wrapper asks
    // CbLive first (cached bool; native's viewer code 38 = registered) and returns the "no row / refused / none" value otherwise.
    // tools/selftest/cloudednativeguard fails on any other CloudedIc.* call.
    public static class CloudedIc
    {
        public static int Version() { return Fixes.CbLive() ? CloudedNative.Version() : 0; }
        public static int Count() { return Fixes.CbLive() ? CloudedNative.Count() : 0; }
        public static ulong Id(int i) { return Fixes.CbLive() ? CloudedNative.Id(i) : 0; }
        public static uint Expect(uint lo, uint hi, int what) { return Fixes.CbLive() ? CloudedNative.Expect(lo, hi, what) : 0; }
        public static int PageIn(uint lo, uint hi) { if (!Fixes.CbLive()) return -1; Fixes.LrArm((ulong)hi << 32 | lo); try { return CloudedNative.PageIn(lo, hi); } finally { Fixes.LrArm(0); } }
        public static int Done(uint lo, uint hi, int rc, int censusOk) { return Fixes.CbLive() ? CloudedNative.Done(lo, hi, rc, censusOk) : -1; }
        public static int Mark(int op, uint lo, uint hi, uint count, uint census, uint worth, uint flags) { return Fixes.CbLive() ? CloudedNative.Mark(op, lo, hi, count, census, worth, flags) : -1; }
        public static int MarkExt(uint lo, uint hi, uint ext) { return Fixes.CbLive() ? CloudedNative.MarkExt(lo, hi, ext) : -1; }
        // docs/370 §56.5 keep identity (CL_IC_VERSION 12): object o is a kept object of lot id's born keep load; KeptOn = how many
        // of them are live on the lot now (native count, objects the lot query misses included). Older ts3native: false / 0.
        public static bool IsKept(ulong id, ulong o) { return Fixes.CbLive() && CloudedNative.Version() >= 12 && CloudedNative.Mark(12, (uint)id, (uint)(id >> 32), (uint)o, (uint)(o >> 32), 0, 0) > 0; }
        public static int KeptOn(ulong id) { return Fixes.CbLive() && CloudedNative.Version() >= 12 ? Math.Max(0, CloudedNative.Mark(13, (uint)id, (uint)(id >> 32), 0, 0, 0, 0)) : 0; }
        // docs/1003 (CL_IC_VERSION 13): [Clouded] RabbitHoleCloud read back (1 only with the native keep gate); RhKeepArm names object o
        // of lot id as kept live by the page-out open now (>0 = kept count, <0 = refused: the lot stays). Older ts3native: off / -1.
        public static bool RhCloudOn() { return Fixes.CbLive() && CloudedNative.Version() >= 14 && CloudedNative.Mark(15, 0, 0, 0, 0, 0, 0) == 1; }
        public static int RhKeepArm(ulong id, ulong o) { return Fixes.CbLive() && CloudedNative.Version() >= 14 ? CloudedNative.Mark(16, (uint)id, (uint)(id >> 32), (uint)o, (uint)(o >> 32), 0, 0) : -1; }
        public static void Clock(uint gLo, uint gHi, uint tLo, uint tHi) { if (Fixes.CbLive()) CloudedNative.Clock(gLo, gHi, tLo, tHi); }
        public static int Open(string world, uint gLo, uint gHi, uint tLo, uint tHi) { return Fixes.CbLive() ? CloudedNative.Open(world, gLo, gHi, tLo, tHi) : -1; }
        public static int Quit() { return Fixes.CbLive() ? CloudedNative.Quit() : -1; }
        public static int LotCount(uint lo, uint hi) { return Fixes.CbLive() ? CloudedNative.LotCount(lo, hi) : -1; }
        public static void Log(string line) { if (Fixes.CbLive()) CloudedNative.Log(line); }
        public static int Seen(string line) { return Fixes.CbLive() ? CloudedNative.Seen(line) : 1; }
        public static uint ListRow(uint lo, uint hi, int what) { return Fixes.CbLive() ? CloudedNative.ListRow(lo, hi, what) : ~0u; }
        // save-load (docs/370 §10.2, CL_IC_VERSION 5): callers also check CslNative() (Version >= 5)
        public static int DeferStage(int op, uint lo, uint hi, uint count, uint census, uint worth) { return Fixes.CbLive() ? CloudedNative.DeferStage(op, lo, hi, count, census, worth) : -1; }
        public static int DeferMatch(uint gLo, uint gHi, uint tLo, uint tHi) { return Fixes.CbLive() ? CloudedNative.DeferMatch(gLo, gHi, tLo, tHi) : 0; }
        public static int DeferCount() { return Fixes.CbLive() ? CloudedNative.DeferCount() : 0; }
        public static int Bound(int i) { return Fixes.CbLive() ? CloudedNative.Bound(i) : -1; }
        public static uint DeferRow(uint lo, uint hi, int what) { return Fixes.CbLive() ? CloudedNative.DeferRow(lo, hi, what) : ~0u; }
        public static int Carry(int op, uint lo, uint hi) { return Fixes.CbLive() ? CloudedNative.Carry(op, lo, hi) : -1; }   // docs/1001, ic >= 14
        public static int KeepFrom(string save) { return Fixes.CbLive() ? CloudedNative.KeepFrom(save) : -1; }
        public static int DeferLoadNow() { return Fixes.CbLive() ? CloudedNative.DeferLoadNow() : -1; }
        public static uint Census(int op, uint lo, uint hi, uint count, uint census) { return Fixes.CbLive() ? CloudedNative.Census(op, lo, hi, count, census) : 0; }
        public static int OutBegin(uint lo, uint hi) { return Fixes.CbLive() ? CloudedNative.OutBegin(lo, hi) : -1; }
        public static int OutWrite(int objectCount, uint census, int same) { return Fixes.CbLive() ? CloudedNative.OutWrite(objectCount, census, same) : -99; }
        public static int OutAbort() { return Fixes.CbLive() ? CloudedNative.OutAbort() : 0; }
        public static ulong LotObject(uint lo, uint hi, int index) { return Fixes.CbLive() ? CloudedNative.LotObject(lo, hi, index) : 0; }
        public static int Imposter(uint lo, uint hi, int op) { return Fixes.CbLive() ? CloudedNative.Imposter(lo, hi, op) : -1; }
        public static int PagedState(uint lo, uint hi) { return Fixes.CbLive() ? CloudedNative.PagedState(lo, hi) : -1; }
        public static int PagedExt(uint lo, uint hi, uint ext) { return Fixes.CbLive() ? CloudedNative.PagedExt(lo, hi, ext) : -1; }
        public static int Reserve(int op, uint lo, uint hi) { return Fixes.CbLive() ? CloudedNative.Reserve(op, lo, hi) : -1; }
        public static int Rng(int op) { return Fixes.CbLive() ? CloudedNative.Rng(op) : 0; }
        public static uint RhRec(int i, int what) { return Fixes.CbLive() ? CloudedNative.RhRec(i, what) : 0; }
        public static uint TreeMerge(int i, int what) { return Fixes.CbLive() && CloudedNative.Version() >= 4 ? CloudedNative.TreeMerge(i, what) : 0; }   // older ts3native: no icall, no records
        public static int MarkKey(string key, uint lo, uint hi, uint objLo, uint objHi) { return Fixes.CbLive() ? CloudedNative.MarkKey(key, lo, hi, objLo, objHi) : -1; }
        public static int AdvKeyCount() { return Fixes.CbLive() ? CloudedNative.AdvKeyCount() : 0; }
        public static ulong AdvKeyId(int i, int what) { return Fixes.CbLive() ? CloudedNative.AdvKeyId(i, what) : 0; }
        public static int AdvKeyChar(int i, int j) { return Fixes.CbLive() ? CloudedNative.AdvKeyChar(i, j) : 0; }
        public static int ScriptPairs() { return Fixes.CbLive() ? CloudedNative.ScriptPairs() : -1; }
        public static uint ScriptPair(int i, int what) { return Fixes.CbLive() ? CloudedNative.ScriptPair(i, what) : 0; }
        public static uint PageInCost(int what) { return Fixes.CbLive() ? CloudedNative.PageInCost(what) : 0; }   // callers check Version() >= 3 first
        // docs/384 §12: without P2 (ic version < 5) the icall is not registered: today's single call instead (done at once)
        public static int PageInSlice(uint lo, uint hi, int budgetUs) { Fixes.LrArm((ulong)hi << 32 | lo); try { return Fixes.CbLive() && CloudedNative.Version() < 5 ? CloudedNative.PageIn(lo, hi) : Fixes.CbLive() ? CloudedNative.PageInSlice(lo, hi, budgetUs) : -40; } finally { Fixes.LrArm(0); } }
        public static uint PageInSliced(int what) { return Fixes.CbLive() && CloudedNative.Version() >= 5 ? CloudedNative.PageInSliced(what) : 0; }
        public static int ImposterGate(int op, uint lo, uint hi) { return Fixes.CbLive() && CloudedNative.Version() >= 6 ? CloudedNative.ImposterGate(op, lo, hi) : -1; }   // docs/382 §8: -1 = off or older ts3native
        public static int DestroyRec(int op, int arg) { return Fixes.CbLive() && CloudedNative.Version() >= 7 ? CloudedNative.DestroyRec(op, arg) : -1; }   // docs/384 §4.1 r2k: -1 = off or older ts3native
        public static ulong DestroyRecId(int seq) { return Fixes.CbLive() && CloudedNative.Version() >= 7 ? CloudedNative.DestroyRecId(seq) : 0; }
        public static int LotJournal(int op, int arg) { return Fixes.CbLive() && CloudedNative.Version() >= 9 ? CloudedNative.LotJournal(op, arg) : -1; }   // docs/389 N2: -1 = off or older ts3native
        public static ulong LotJournalId(int seq) { return Fixes.CbLive() && CloudedNative.Version() >= 9 ? CloudedNative.LotJournalId(seq) : 0; }
        // docs/389 N1: callers check IcV8() first (older ts3native: no icall; IndexOf callers keep the Count + Id loop)
        public static bool IcV8() { if (sIcV8 == 0) sIcV8 = Fixes.CbLive() ? (CloudedNative.Version() >= 8 ? 1 : -1) : 0; return sIcV8 > 0; }
        static int sIcV8;   // 0 unknown (asked again: CbLive caches only a yes), 1 yes, -1 no (fixed for the process)
        public static int IndexOf(uint lo, uint hi) { return Fixes.CbLive() && IcV8() ? CloudedNative.IndexOf(lo, hi) : -1; }
        public static uint Gen() { return Fixes.CbLive() && IcV8() ? CloudedNative.Gen() : 0; }
        public static int LotObjects(uint lo, uint hi, ulong[] buf) { return Fixes.CbLive() && IcV8() && buf != null ? CloudedNative.LotObjects(lo, hi, buf) : -1; }
        public static int CallerFrames(char[] buf) { return Fixes.CbLive() && buf != null && CloudedNative.Version() >= 10 ? CloudedNative.CallerFrames(buf) : -1; }   // docs/370 §159.3: -1 = no answer, read StackTrace
        // docs/370 §217.6: 0 probe (1 = keep re-cloud live), 1 clear, 2 add a dropped id, 3 count, 4 kept count; -1 = off or older ts3native
        public static int RcKeep(int op, uint lo, uint hi, uint objLo, uint objHi) { return Fixes.CbLive() && CloudedNative.Version() >= 12 ? CloudedNative.RcKeep(op, lo, hi, objLo, objHi) : -1; }
        public static int Prefetch(uint lo, uint hi) { return Fixes.CbLive() && CloudedNative.Version() >= 11 ? CloudedNative.Prefetch(lo, hi) : -1; }   // docs/395: -1 = off or older ts3native
        public static int LodDist() { return Fixes.CbLive() && CloudedNative.Version() >= 16 ? CloudedNative.LodDist() : 0; }   // docs/1007: 0 = none, off or older ts3native
        public static ulong TakeRequest() { return Fixes.CbLive() && CloudedNative.Version() >= 16 ? CloudedNative.TakeRequest() : 0; }   // docs/1008: 0 = none, off or older ts3native
        public static int RecHash(object[] o, int[] f, long[] h, int[] s, int[] b, int[] a, int from, int to, int threads) { return Fixes.CbLive() && CloudedNative.Version() >= 22 ? CloudedNative.RecHash(o, f, h, s, b, a, from, to, threads) : -1; }
    }

    // cloudedborn (docs/370 P2 managed half; tuning kCloudedBorn, vacant homes later only with kCloudedVacant; both off).
    // - Mark: after a first-visit load (a new game from a .world file) with no born set, the skip list of the world file:
    //   every lot CloudedCore.Decide finds cloudable on its lot facts (household, camera and active-lot facts are decided
    //   live at each load), with its vanilla object count, class census and worth. The next new game on that world file
    //   skips those lots at load (native), and this file pages them back in.
    // - Live: once a second every born lot is re-decided on live facts; a must-load lot (household home / property / near,
    //   active, a Sim on it or referring to it, a role / situation / service, camera near, unknown scope, no active
    //   household) pages in at once, one per frame. Unknown scope counts as household.
    // - Fill: the rest page in nearest the camera first, only in live mode, unpaused, and only from a light tick's slack
    //   (CloudedCore.SlackStep: 33 ms target, 8 ms cap per tick, nothing in heavy ticks).
    // - First (Rodney 2026-12-04: real estate, move-in and Edit Town force a lot to load first): Edit Town pages every born
    //   lot in, Play Flow every vacant one; pre-hooks page in before EA reads the lot: Lot.MoveIn (any move-in, player or
    //   NPC), LotManager.SelectRandomLotForNPCMoveIn (the NPC pick: its predicates read beds and worth), RealEstateManager
    //   .ChooseLot (purchase prices), MovingDialog.Show (the player's move dialog lists lots with prices).
    // - Every page-in: Done at once; once the objects finished script init (next simulate pass, docs/370 §14) EnsureLotObjects,
    //   Recompute as Atlas, and the census check (native object count, class census, worth vs the mark).
    // The born set lives in ts3native (skip list, save manifest sidecar; never inside the .sims3). With born lots present the
    // fill runs whatever the switch says: a lot is never left empty. Counters [6003] marks, [6004] page-ins ok, [6005]
    // page-ins failed, [6006] refills, [6007] forced-first loads (real estate, move-in, Edit Town, Play Flow), [6008]
    // manifests read, [6009] unknown-scope page-ins, [6010] census differs, [6011] situations created on a pending lot (docs/370 12.3),
    // [6012] EnsureLotObjects placeholders removed before a page-in (docs/370 §13).
    public static partial class Fixes
    {
        static bool sCbNative, sCbChecked;
        static int sCbTaskEp = -1;   // the world epoch the live clouded task serves (-1 none)
        static bool sCbHold;   // harness "hold": no background fill until the world ends (save mid-fill test); must-loads still run
        static int sCbEpoch;
        static double sCbBank;
        static long sCbFillLastUs, sSlFloorLogUs;   // CloudedCore.SlackGo floor clock of the fill; last "slack: floor slice" line
        static int sSlFloorN;

        // the floor's gate on top of the caller's pause gate: live, clock running, no CAS / build-buy / edit town / save (as PlGated)
        static bool SlackFloorLive()
        {
            return !SimFrozenOrNotLive() && !GameStates.IsCasState && !GameStates.IsBuildBuyLikeState && !GameStates.IsEditTownState && !sSaveBarrier;
        }

        static void SlackFloorNote(string who, long now)
        {
            sSlFloorN++;
            if (now - sSlFloorLogUs < 60000000 && sSlFloorLogUs != 0) return;   // at most once a minute
            sSlFloorLogUs = now;
            DiagLine("slack: floor slice " + who + " count=" + sSlFloorN);
        }
        static readonly Dictionary<ulong, long> sCbBackoff = new Dictionary<ulong, long>();   // lot -> retry time (us)
        static readonly Dictionary<ulong, int> sCbFails = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, int[]> sCbSettle = new Dictionary<ulong, int[]>();   // lot -> {uncounted settle tries, first lag kind} (docs/370 §58)
        // docs/370 §114 + bp-treededupe-b r1f: a one-shot page-in ask (apartment door, recloud-in) refused only by the flush settle window was
        // dropped (lot out 78 s until npc move-in asked again); it is kept here and retried once the window is over. lot -> first why
        static readonly RecloudCore.AfterFlush sCbAfterFlush = new RecloudCore.AfterFlush();
        static readonly List<KeyValuePair<ulong, int>> sCbMust = new List<KeyValuePair<ulong, int>>();   // lot, must-load reason
        static long sCbClockUs, sCbNextScan;
        static string sCbMarkedWorld;   // the world this session's mark ran for (harness markworld / markforce)
        static bool sCbMarkPending;   // world loaded with no list: mark after EA's WorldBuilderData.StartupComplete (docs/370 §28)
        static uint sCbLastUs;

        static bool CbVacantOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedVacant; }
        static bool CbOwnablesOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedOwnables; }   // docs/370 sec. 50
        static bool CbKeepOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedKeepObjects; }
        // docs/370 §63 sub-switches (default off; each needs cloudedborn)
        static bool CbFutureReplaysOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedFutureReplays; }
        static bool CbHorseJumpOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedHorseJump; }
        // vacation spawner lots are born without their spawners; EA's pre-spawn runs per lot at page-in (CbVacationPreSpawn,
        // random-equal: Rodney 2026-12-05, EA's own draws, not vanilla's sequence)
        static bool CbSpawnersOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedSpawners && GameUtils.IsOnVacation(); }

        // docs/370 sec. 56: a kept kind = a RabbitHole or an IRoleGiver of EA's own assemblies whose class reads no other lot object.
        // The careers-settle 1210 triage dropped RabbitHole for two keep-load bugs that hit every kept kind (page-in read kept objects
        // as script spawns; kept = census count - cloud list went negative); both are fixed at the source (sec. 56.5 keep identity),
        // so the rabbit hole is kept again: loaded at world load, its CareerLocations registered as vanilla (sec. 201 rule 1).
        // docs/990 §3.3: keep kind "vehicle" (own off switch kCloudedKeepVehicles) on an NPC home; null = not kept
        static bool CbKeepVehOn() { return CbKeepOn() && Instantiator.kCloudedKeepVehicles; }
        // docs/990 §3.5: keep kind "urnstone" (own off switch kCloudedKeepUrns); on, it replaces the born-urn park path (BuOn off)
        static bool CbKeepUrnOn() { return CbKeepOn() && Instantiator.kCloudedKeepUrns; }
        // docs/990 §3.2: M5 givers keep their partner set (own off switch kCloudedKeepRoleSets)
        static bool CbKeepSetsOn() { return CbKeepOn() && Instantiator.kCloudedKeepRoleSets; }
        // docs/990 §3.4: empty-port gangways (own off switch kCloudedKeepGangways); a hull bound to a kept gangway pages the port in (PortHook)
        static bool CbKeepGwOn() { return CbKeepOn() && Instantiator.kCloudedKeepGangways; }
        // docs/414 / docs/370 §215: the WeatherStone (own off switch kCloudedKeepWeatherStone); off = its lot stays whole (StoneLot fact)
        static bool CbKeepStoneOn() { return CbKeepOn() && Instantiator.kCloudedKeepWeatherStone; }
        static string[] CbChain(GameObject g)
        {
            List<string> c = new List<string>();
            for (Type t = g.GetType(); t != null && t != typeof(object); t = t.BaseType) c.Add(t.Name);
            return c.ToArray();
        }
        static string CbKeepKind(GameObject g, Lot lot, bool hhExempt, List<string> partners)
        {
            if (Array.IndexOf(kCldGameplay, g.GetType().Assembly.GetName().Name) < 0) return null;
            // the rabbit hole's door jigs (RabbitHole.SlotToSlotInfo footprints, not slotted children) load with it: clouded, the
            // page-in census missed every one (careers-settle keep tier 1208x, 14 of 14 rabbit-hole lots "missing RabbitHoleDoorJig")
            if (!CbKeepOn()) return null;
            if (g is RabbitHole || g is Sims3.Gameplay.Abstracts.RabbitHoleDoorJig)
            {
                for (Type t = g.GetType(); t != null && t != typeof(object); t = t.BaseType) if (CloudedCore.KeepNeedsOthers(t.Name)) return null;
                return "rabbit hole";   // merge 1208z: §56.5 keeps it again (Steam); not a §217.6 re-cloud kind
            }
            if (CloudedCore.KeepVehicle(CbKeepVehOn(), g is Sims3.Gameplay.Objects.Vehicles.Vehicle, lot.Household != null && !lot.IsWorldLot, hhExempt)) return "vehicle";
            if (CloudedCore.KeepUrn(CbKeepUrnOn(), g is Sims3.Gameplay.Objects.Urnstone, hhExempt)) return "urnstone";
            Sims3.Gameplay.Objects.Environment.WeatherStone ws = g as Sims3.Gameplay.Objects.Environment.WeatherStone;   // docs/414 §3.1: the stone stays live in place, sInstance stays bound
            if (ws != null && CloudedCore.KeepStone(CbKeepStoneOn(), true, StoneCalmNow(ws), hhExempt)) return "weather stone";
            Sims3.Gameplay.Objects.Island.Gangway gw = g as Sims3.Gameplay.Objects.Island.Gangway;
            if (gw != null && CloudedCore.KeepGangway(CbKeepGwOn(), true, gw.GetHouseboat() != null, GameUtils.GetCurrentWorld() == WorldName.IslaParadiso, hhExempt || HbHouseholdSails())) return "gangway";
            return CloudedCore.KeepRoleKind(CbKeepSetsOn(), g is Sims3.Gameplay.Interfaces.IRoleGiver, CbChain(g), partners, hhExempt || !lot.IsCommunityLot);   // role sets: community lots only (the role-giver pin rule, CldHookPin)
        }

        // the lot's cloud ids (every object outside the keep set) when the lot can be born with its kept objects, else null.
        // Objects the lot query does not return (combo rabbit-hole parts, world-file door jigs) are on no list: they load.
        static string sCbKeepKinds;   // docs/990: the kept kinds of the last CbKeepCloud (keepkind line)
        static readonly int[] sCbKeepHits = new int[CloudedCore.kHits];   // the last CbKeepCloud's kept objects per switch (rules line)
        static int sCbKeepWbd;   // §213: data objects the last CbKeepCloud added off the lot query
        // §214 / §219.7: this load's world-builder data objects as EA's StartupComplete found them, before its destroy: {id, lot (0 = none
        // or the world lot), lot at its position (0 = none)}. Their records must be on the keep cloud list (flagged at the world load): a
        // record that loads at the world load comes back empty at the page-in (§219.7: every France keep row old-instance=1, readers 0).
        static readonly List<ulong[]> sCbWbdSnap = new List<ulong[]>();
        static void CbWbdSnapTake()
        {
            sCbWbdSnap.Clear();
            int off = 0;
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                ulong cur = o.LotCurrent == null || o.LotCurrent.IsWorldLot ? 0UL : o.LotCurrent.LotId;
                Lot at = cur == 0 ? LotManager.GetLotAtPoint(o.Position) : null;
                if (cur == 0) off++;
                sCbWbdSnap.Add(new ulong[] { o.ObjectId.Value, cur, at == null ? 0UL : at.LotId });
            }
            CbDiag("cloudedborn: wbd-snap objects=" + sCbWbdSnap.Count + " off-lot=" + off);
        }
        // lotPins = the mark's pin keys of the lot (f.Pins; null = no mark walk, the live re-cloud): CloudedCore.KeepPinsCovered
        static List<ObjectGuid> CbKeepCloud(Lot lot, bool wbKnown, bool spawnerQuiet, List<string> lotPins)
        {
            List<string> checkedKeys = new List<string>();
            List<GameObject> objs = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim)) objs.Add(g);
            int n = objs.Count;
            int[] parent = new int[n];
            bool[] kind = new bool[n], pins = new bool[n];
            List<string> kinds = new List<string>();
            Array.Clear(sCbKeepHits, 0, sCbKeepHits.Length);
            // docs/990 rules: the active household's home, or any home while the active household is not known, is never a keep row
            bool hhExempt = Household.ActiveHousehold == null || lot.Household == Household.ActiveHousehold;
            List<string> partners = new List<string>();   // docs/990 §3.2: partner classes of the lot's M5 givers
            if (CbKeepSetsOn() && !hhExempt && lot.IsCommunityLot) foreach (GameObject g in objs) if (g is Sims3.Gameplay.Interfaces.IRoleGiver) CloudedCore.KeepAddPartners(CbChain(g), partners);
            sCldLiftWb = wbKnown ? 1 : 0; sCldLiftSpawner = spawnerQuiet ? 1 : 0;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    GameObject g = objs[i];
                    string key;
                    pins[i] = CldHookPin(g, false, out key) != null;   // no apartment-unit lift on a keep lot (shell pins stay: conservative)
                    if (pins[i]) checkedKeys.Add(key);
                    // docs/990 §3.3: a lifted vehicle's §50 hold (CldFacts) pins too, so a vehicle the kind does not keep still refuses
                    if (!pins[i] && CloudedCore.OwnablesLift && g is Sims3.Gameplay.Objects.Vehicles.Vehicle)
                    {
                        Lot owner = g.GetOwnerLot();
                        key = CloudedCore.OwnableHold(lot.Household != null, owner != null && owner != lot, sCldVehPicks.ContainsKey(g.ObjectId));
                        pins[i] = key != null;
                        if (pins[i]) checkedKeys.Add(key);
                    }
                    string k = CbKeepKind(g, lot, hhExempt, partners);
                    kind[i] = k != null;
                    if (k != null && !kinds.Contains(k)) kinds.Add(k);
                    int hit = CloudedCore.KeepHit(k);
                    if (hit >= 0) sCbKeepHits[hit]++;
                    GameObject p = g.Parent as GameObject;
                    int at = p == null ? -1 : objs.IndexOf(p);
                    parent[i] = g.Parent == null ? -1 : at >= 0 ? at : -2;   // a parent off the lot (or not a GameObject): -2
                }
            }
            finally { sCldLiftWb = sCldLiftSpawner = -1; }
            if (!CloudedCore.KeepPinsCovered(lotPins, checkedKeys)) return null;
            bool[] keep = CloudedCore.KeepPlan(parent, kind, pins);
            if (keep == null) return null;
            sCbKeepKinds = string.Join("+", kinds.ToArray());
            List<ObjectGuid> cloud = new List<ObjectGuid>();
            for (int i = 0; i < n; i++) if (!keep[i]) cloud.Add(objs[i].ObjectId);
            // docs/370 §213/§214, back in §219.7: the lot's world-builder data objects join the cloud list (ids from the snapshot taken
            // before EA's StartupComplete destroy), so the world load flags their records and the keep page-in creates them with their data.
            // §219's dead-id rule alone loaded them at the world load; EA's start used them up and the page-in copy came back empty.
            sCbKeepWbd = 0;
            foreach (ulong[] w in sCbWbdSnap)
            {
                ObjectGuid id = new ObjectGuid(w[0]);
                if (cloud.Contains(id)) continue;
                if (CloudedCore.KeepCloudWbd(w[1] == lot.LotId, w[1] == 0, w[1] == 0 && w[2] == lot.LotId)) { cloud.Add(id); sCbKeepWbd++; }
            }
            return cloud;
        }

        static bool sCbNpcPickHooked;
        static void ApplyCloudedBorn()
        {
            World.OnWorldLoadFinishedEventHandler -= CbWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += CbWorldLoaded;
            World.OnWorldQuitEventHandler -= CbWorldQuit;
            World.OnWorldQuitEventHandler += CbWorldQuit;
            LoadSaveManager.ObjectGroupLoaded -= BsGroupLoaded;   // docs/370 §64.5: the capture sentinel rides in the world-file reader
            LoadSaveManager.ObjectGroupLoaded += BsGroupLoaded;
            // live-swaps: CbLotHook 2   (the checker skips the assigned MoveIn result)
            sRsMoveInGate = Patch(typeof(Lot), "MoveIn", new Type[] { typeof(Household), typeof(bool) }, typeof(CbLotHook), "MoveInHook", "MoveInOrig");
            Patch(typeof(Lot), "MoveOut", new Type[] { typeof(Household) }, typeof(CbLotHook), "MoveOutHook", "MoveOutOrig");
            sCbNpcPickHooked = Patch(typeof(LotManager), "SelectRandomLotForNPCMoveIn", new Type[] { typeof(LotManager.LotPredicate) }, typeof(CbHooks), "NpcPickHook", "NpcPickOrig");
            Patch(typeof(RealEstateManager), "ChooseLot", typeof(CbHooks), "ChooseLotHook", "ChooseLotOrig");
            Patch(typeof(Sims3.Gameplay.UI.MovingDialog), "Show", typeof(CbHooks), "MovingShowHook", "MovingShowOrig");
            Patch(typeof(Sims3.Gameplay.Moving.GameplayMovingModel), "Apply", Type.EmptyTypes, typeof(CmiModelHook), "ApplyHook", "CmiApplyOrig");   // CloudedMoveIn.cs: after ApplyMoveFix, so a refused move skips its work too
            Patch(typeof(Sims3.Gameplay.GameEntryMovingModel), "Apply", Type.EmptyTypes, typeof(CmiModelHook), "EditTownHook", "CmiEditTownOrig");   // CloudedMoveIn.cs
            FsApply();   // CloudedFamilySwitch.cs
            // docs/990 §3.4 / docs/370 §217.3: a hull bound to a port (helm pick, NPC move, change-port social, a hull created at the gangway)
            // moves a non-Sim onto the port lot; the §56 destination rule sees only Sims, so the port pages in here
            Patch(typeof(Sims3.Gameplay.Objects.Island.Houseboat), "SetPortGangway", new Type[] { typeof(Sims3.Gameplay.Objects.Island.Gangway) }, typeof(CbPortHook), "PortHook", "PortOrig");
            sCbWbHooked |= Patch(typeof(Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData), "StartupComplete", null, typeof(CbHooks), "WbCompleteHook", "WbCompleteOrig");
            // docs/370 §65.7 urn lookups (kCloudedStableIds): ApplyCloudedIdentity runs in Fixes.ApplyTuned, here it read the C# default
            ApplyCloudedTimeStatue();   // docs/370 §72 (CloudedTimeStatue.cs), inert while kCloudedTimeStatue is off
            ApplyCloudedWorldTypes();   // lever 3 (CloudedWorldTypes.cs): CauseEffectService arrival-pass read hook, inert while kCloudedWorldTypes is off
            ApplyCloudedVenueType();   // docs/370 §60 B3
            ApplyCloudedResortStaff();
            ApplyCloudedResort();   // docs/415 §2 resorts: DoUpdate skipped while out, caught up at page-in
            // docs/370 §60 B4: EA's required-venue placement writes a venue onto a target lot; a born target would get the venue while
            // its own layer is still to page in, so the targets page in first (new game: PlayFlowState; old save: the wizard)
            Patch(typeof(InWorldSubState), "PlaceRequiredEPVenues", typeof(CbEpVenueHook), "RequiredHook", "RequiredOrig");
            Patch(typeof(InWorldSubState), "PlaceLotWizardCheck", typeof(CbEpVenueHook), "WizardHook", "WizardOrig");
            ApplyCloudedTomb();        // docs/370 §60 B2
            ApplyCloudedTimePortal();  // docs/370 §77, inert while kCloudedTimePortal is off (counts only)
            ApplyCloudedAdvKeys();     // docs/370 §70.4 (CloudedSpecial.cs): pre-hooks on EA's AdventureKeys readers, inert without kExtAdvKeys rows
            ApplyCloudedWeatherStone();   // docs/370 §63
            ApplyRecSkipPlayer();   // RecordSkip: buy / build / bulldoze page the lot in first, inert while nothing is out
            ApplyCloudedSeasonMutations();   // docs/370 §161: M18 lot type change pages in first (always), M5 egg refresh (inert while off)
            ApplyCloudedSpawnerSweep();   // docs/380 S5 S6 S9 S21 S24 (CloudedSpawnerSweep.cs), inert while its sub-switches are off
            ApplyCatchupTimed();          // docs/404 ranks 1 2 4 (CatchupTimed.cs), inert while their switches are off
            ApplyCloudedShell();          // docs/370 §63
            ApplyCloudedHomesAtLoad();    // docs/370 §216 arrival pre-hooks (CloudedHomesAtLoad.cs), inert while kCloudedHomesAtLoad is off
            ApplyCloudedEpCensus();       // docs/370 §165 A/D: origin records only
            Patch(typeof(Sims3.Gameplay.Objects.Miscellaneous.TreasureChestEP10), "OnHouseholdChanged", typeof(CbChestHooks), "SelHook", "SelOrig");   // docs/370 B1 (section 48)
            Patch(typeof(Lot), "UpdateVirtualResidentialSlots", typeof(CbAptHooks), "SlotsHook", "SlotsOrig");   // docs/370 B2 (section 48)
            Patch(typeof(Lot), "AssignNPCDoors", typeof(CbAptHooks), "DoorsHook", "DoorsOrig");
            Patch(typeof(Lot), "GetAssociatedNPCDoor", typeof(CbAptHooks), "DoorOfHook", "DoorOfOrig");
            // docs/370 §53: food trucks (no Sim, so no Sim destination page-in) read the destination lot's parking after the drive
            Patch(typeof(Sims3.Gameplay.Objects.Vehicles.FoodTruckBase), "OneShotRouteToLot", Type.EmptyTypes, typeof(CbTruckHook), "RouteHook", "RouteOrig");
            Patch(typeof(Sims3.Gameplay.Objects.Vehicles.IceCreamTruck), "OneShotRouteToLot", Type.EmptyTypes, typeof(CbTruckHook), "IceHook", "IceOrig");
            // §53 S3: every save path (menu, sync callers, autosave mods, travel) passes one of EA's two static save calls
            sCbSaveHooked = Patch(typeof(LoadSaveManager), "SaveGame", new Type[] { typeof(LoadSaveFileInfo), typeof(bool) }, typeof(CbSaveHook), "SaveGameHook", "SaveGameOrig");
            sCbSaveHooked &= Patch(typeof(LoadSaveManager), "SaveTravel", Type.EmptyTypes, typeof(CbSaveHook), "SaveTravelHook", "SaveTravelOrig");
            ThInstall();   // CloudedTravelHold.cs
        }

        // native first: CloudedNative is registered only when [Clouded] Born=1 went live; every CloudedIc wrapper asks this first.
        // docs/370 §113: only a yes is cached (a no asked before native registered at the first lot load must not stick)
        internal static bool CbLive()
        {
            if (!sCbChecked) { try { sCbNative = ViewerSend(38, 0) && CloudedNative.Version() >= 1; } catch (Exception) { sCbNative = false; } sCbChecked = sCbNative; }
            return sCbNative;
        }

        // docs/382 §8 [Clouded] ImposterVeto (native switch, default 0): once a second (CbScan) native learns whether the game
        // is in live mode (CAS, Build/Buy, Edit Town, travel: no veto) and which lots household-scope Sims (IsPlayerSim:
        // household, selected, selectable, unknown) are on or head to: current and queued interaction targets and the current
        // route's end. Those lots are never vetoed. A Sim that cannot be read turns the push into "not live" (unknown scope =
        // household); native treats a push older than 3 s the same way. Native -1 = the switch is off: no further pushes.
        static int sCbImp;   // 0 unchecked, 1 pushing, -1 off
        static readonly List<ulong> sCbImpLots = new List<ulong>();
        static void CbImposterGate(Sim[] sims, Lot active)
        {
            if (sCbImp == 0) { try { sCbImp = CloudedIc.ImposterGate(3, 0, 0) >= 0 ? 1 : -1; } catch (Exception) { sCbImp = -1; } }
            if (sCbImp < 0) return;
            bool live = GameStates.IsLiveState && !GameStates.IsCasState && !GameStates.IsBuildBuyLikeState && !GameStates.IsEditTownState && !GameStates.IsTravelling;
            sCbImpLots.Clear();
            if (live)
            {
                try
                {
                    CbImpLot(active);
                    Household ah = Household.ActiveHousehold;
                    if (ah == null) live = false;   // unknown household = no veto
                    else CbImpLot(ah.LotHome);
                    foreach (Sim s in sims)
                    {
                        if (s == null || s.HasBeenDestroyed || !IsPlayerSim(s)) continue;
                        CbImpLot(s.LotCurrent);
                        if (s.CurrentInteraction != null) CbImpLot(CbImpTargetLot(s.CurrentInteraction.Target));
                        if (s.InteractionQueue != null)
                            foreach (Sims3.Gameplay.Interactions.InteractionInstance ii in s.InteractionQueue.InteractionList) if (ii != null) CbImpLot(CbImpTargetLot(ii.Target));
                        if (s.SimRoutingComponent != null && s.SimRoutingComponent.IsRouting)
                        {
                            Route r = s.SimRoutingComponent.GetCurrentRoute();
                            uint n = r == null ? 0 : r.GetNumSegments();
                            Vector3 end;
                            if (n == 0 || !r.GetSegmentEndPoint(n - 1, out end)) { live = false; break; }   // route end unknown: unknown scope
                            CbImpLot(LotManager.GetLotAtPoint(end));
                        }
                    }
                }
                catch (Exception) { live = false; }
            }
            if (CloudedIc.ImposterGate(0, live ? 1u : 0u, 0) < 0) { sCbImp = -1; return; }
            if (live) foreach (ulong id in sCbImpLots) CloudedIc.ImposterGate(1, (uint)id, (uint)(id >> 32));
            CloudedIc.ImposterGate(2, 0, 0);
        }
        static Lot CbImpTargetLot(object t) { GameObject g = t as GameObject; return g == null || g.HasBeenDestroyed ? null : g.LotCurrent; }
        static void CbImpLot(Lot l) { if (l != null && !l.IsWorldLot && !sCbImpLots.Contains(l.LotId)) sCbImpLots.Add(l.LotId); }

        static int CbCount() { try { return CbLive() ? CloudedIc.Count() : -1; } catch (Exception) { return -1; } }
        static uint Lo(ulong v) { return (uint)v; }
        static uint Hi(ulong v) { return (uint)(v >> 32); }

        static void CbClock()
        {
            ulong g = 0; long t = 0;
            try { g = LoadSaveManager.GetCurrentGameGuid(); t = SimClock.CurrentTicks; } catch (Exception) { }
            CloudedIc.Clock(Lo(g), Hi(g), Lo((ulong)t), Hi((ulong)t));
            if (g != 0) sCbMarkGuid = g;   // a new game's guid at its first save names the mark lists
        }

        static void CbWorldLoaded(object sender, EventArgs e)
        {
            SsfWorldLoaded();   // docs/2074 (SaveStaleFlag1216.cs)
            sCbChecked = false; sCbMarkedWorld = null; sCbWorldStarted = false; SpTravelHook(); SmWorldLoaded();   // docs/370 §161 season log
            RcWorldLoaded();   // re-cloud (CloudedRecloud.cs): this world's state starts empty
            try { HmLoad(); } catch (Exception) { }   // docs/2016: household Sims' visits are followed from here on
            try { LsWorldLoaded(); } catch (Exception) { }   // LostSim.cs, clouding or not
            SpiReset();   // docs/384
            if (!CbLive()) return;
            SgLoadLine();
            CslArm();   // docs/370 §10.1: native defers a save load only while armed
            sCbEpoch++; RecSkipEnsureCore.Clear(); sCbBornT0 = -1; sCbHold = false; sCbFreezeChecks = false; sCbBank = 0; sCbFillLastUs = 0; sCbBackoff.Clear(); foreach (ulong id in sSgPartial.Keys) SgBackoff(id); /* given up on during this load: stays so */ sCbFails.Clear(); sCbSettle.Clear(); sCbAfterFlush.Clear(); sNevPaged.Clear(); sNevFlush.Clear(); sVnArrivals.Clear(); sCbMust.Clear(); sCbSeenSit.Clear(); sCbHhBorn.Clear(); sCbHeldBorn.Clear(); sCbNextScan = 0; UdReset(); CbChestReset(); ScReset(); RzReset();
            // docs/370 §92: a travel / save load pages born lots in before this event (Sim.InternalOnSetLotCurrent -> VnDest; OL
            // c1205c13: 20 of 28). Their checks, kept / arch lists and data-object notes stay (CbWorldQuit drops the last world's);
            // EA's world start still runs on those lots, so their check skips our replay of it. sCbPageIn holds this load's checks only.
            sCbChecks.RemoveAll(c => LotManager.GetLot(c.Id) == null);
            foreach (CbCheck c in sCbChecks) c.PreStart = true;
            sCbPageIn.Clear(); CslPageOneReset();
            int n = -1;
            try
            {
                ulong g = LoadSaveManager.GetCurrentGameGuid(); long t = SimClock.CurrentTicks;
                n = CloudedIc.Open(GameUtils.GetCurrentWorld().ToString(), Lo(g), Hi(g), Lo((ulong)t), Hi((ulong)t));
                sCbListOwed = n == -3; sCbListNextUs = 0; sCbListBadTold = false; sCbListGot = sCbListTries = 0;
                // docs/1074 trips: after the open; only a trip or return load may take the page history noted at the travel save.
                // A first arrival in a vacation world has IsNewGame set too (docs/370, ObjectSpawner): the carry asks IsTravelling alone
                bool trip = GameStates.IsTravelling;
                CloudedIc.Mark(26, 0, 0, 5, trip ? 1u : 0u, 0, 0);
                DiagLine("cloudedborn: world load travelling=" + (trip ? "yes" : "no"));
                CbMarkDataFor(g);
                CbSnapFor(g, t);
                if (n == -3 && !CbListBadTell()) SgNotice("The list of clouded lots could not be opened, so those lots show empty for now. Their saved contents are kept. Do not build on them until this save is loaded again.");
                CbListOpened(n, t);
                // docs/370 §28: this event runs before InWorldState.Startup's PostWorldInitializers (EA's ToInWorldState queues the
                // state change from it), so HasData is not known yet; the mark runs at the end of WorldBuilderData.StartupComplete
                // a travel load of a world this save already holds (home after the future, new-game False) comes from the travel
                // save, never a .world file: native refuses that mark by design (mark-refused, c1207 fxjig), so none is asked for
                bool savedTravel = trip && !GameStates.IsNewGame;
                // lever1c 1209: a save load with no manifest (save-complete paged every born lot in, §53) is no .world load either:
                // native refused that mark (mark-refused, a forbid hit on every reload); none is asked for, as for a saved travel
                bool savedLoad = !GameStates.IsNewGame;
                sCbMarkPending = n == 0 && !savedLoad && ShortcutOn("cloudedborn");
                if (n == 0 && savedLoad) DiagLine("cloudedborn: mark skipped world " + GameUtils.GetCurrentWorld() + (savedTravel ? " (travel load of a saved world, no .world source)" : " (save load, no .world source)"));
                BsWorldLoaded(n);   // docs/370 §64.5: held world-file script state kept (new game) or dropped; orphan alarms parked
            }
            catch (Exception x) { ShortcutLog("cloudedborn: world load threw " + x.GetType().Name + ": " + x.Message); }
            EtcWorldLoaded(n);   // docs/370 sec. 229
            GlWorldLoaded();     // docs/370 sec. 229.2
            sCbVenueSet = 0;
            CbActiveLotLine("world-load");   // I-660-53
            string wl = "cloudedborn: world " + GameUtils.GetCurrentWorld() + " born lots " + n + " switch " + ShortcutOn("cloudedborn") + " vacant " + CbVacantOn();
            ShortcutLog(wl);
            DiagLine(wl);  // ts3native.log (the ring keeps 40 lines)
            CbEnsureTask();
        }

        // ---- the owed lot list (native -3: it would not open at load) ----
        static bool sCbListOwed;
        static int sCbListGot, sCbListTries;   // the late read's count while its steps are unfinished; failed tries
        static long sCbListNextUs;
        static bool sCbListLate;   // a save could not write its list or owed mark: native keeps it (op 36)

        // every step of a world load that reads the list: at the load, and once more when an owed list opens
        static void CbListOpened(int n, long t)
        {
            SgStaleTell();
            CiResWorld(n > 0);   // docs/370 §65.8: native id reserve starts empty, born lots' mark ids go in
            if (n > 0 && !GameStates.IsNewGame) PatchCounters()[6008]++;
            if (n > 0 && GameStates.IsNewGame) sCbBornT0 = t;   // §54: a new game's born lots are born from this load (a save's: since its day 0)
            CbAdvKeysLoad(n);   // §70.5 the mark's adventure keys, seeded before any opportunity runs
            if (sBuParked.Count == 0) BuWorldLoaded(n);   // docs/370 §71.4: world-file urns stranded on born lots parked (kCloudedBornUrns); a second run would forget parked ones
        }

        static void CbListStep(long nowUs)
        {
            // not while a save is being written; the save itself tries at its start (SbRunOnce)
            if ((!sCbListOwed && !sCbListLate) || nowUs < sCbListNextUs || sSaveBarrier || SaveInProgress()) return;
            sCbListNextUs = nowUs + 2000000;
            CbListWriteLate();
            CbListRetry();
        }

        static void CbListWriteLate()
        {
            if (!sCbListLate) return;
            try { sCbListLate = CloudedIc.Carry(36, 0, 0) == -1; }   // 0 nothing waits, 1 written, -1 still failing: one try, no wait
            catch (Exception x) { ShortcutLog("cloudedborn: list write retry threw " + x.GetType().Name + ": " + x.Message); }
        }

        static void CbListRetry()
        {
            if (!sCbListOwed) return;
            try
            {
                // native ClReread: one try, no wait. It answers the count once (0 after), so a retry of the steps keeps it
                int r = sCbListGot > 0 ? sCbListGot : CloudedIc.Carry(32, 0, 0);
                if (r == -3) { CbListBadTell(); return; }   // held at the load, damaged once it could be read
                sCbListGot = r;
                CbListOpened(r, SimClock.CurrentTicks);
                if (r > 0)
                {
                    CbVenueLate();   // at a load EA asks these two itself, through our hooks
                    MtListLate();
                    SgNotice("The list of clouded lots was opened, so those lots are back.");
                }
                sCbListOwed = false;   // last: a throw above runs the steps again
            }
            catch (Exception x)
            {
                if (++sCbListTries >= 3) sCbListOwed = false;   // a step that always throws must not repeat for the whole session
                ShortcutLog("cloudedborn: list retry " + sCbListTries + " threw " + x.GetType().Name + ": " + x.Message);
            }
        }
        static bool sCbListBadTold;
        // true = the owed list is damaged (native op 37; an older native answers -1), told once per load
        static bool CbListBadTell()
        {
            if (CloudedIc.Carry(37, 0, 0) != 1) return false;
            if (!sCbListBadTold) SgNotice("The list of clouded lots is damaged and cannot be read, so those lots show empty. Their saved contents are kept. Loading this save again will not bring them back; a save made before this problem may still show them. Do not build on the empty lots.");
            sCbListBadTold = true;
            return true;
        }
        // the end of a save, res -2 / -3: its write is retried. While the list is owed it was the marker (true = told here)
        static bool CbListSaveFailed(int res)
        {
            if (res != -2 && res != -3) return false;
            sCbListLate = true;
            if (!sCbListOwed) return false;
            CbListNotStoredNotice(res == -3);
            return true;
        }
        static void CbListNotStoredNotice(bool copied)
        {
            SgNotice("Your game was saved, but the list of clouded lots could not be stored. "
                + (copied ? "A full copy of your earlier save was made first. " : "") + "Keep a copy of this save, and do not build on lots that look empty.");
        }
        // ---- end of the owed lot list ----

        // one task per world epoch; also called when a harness re-cloud is queued (a task that ended must not strand it)
        static bool CbEnsureTask()
        {
            if (!RecloudCore.TaskNeeded(sCbTaskEp, sCbEpoch, CbLive())) return sCbTaskEp == sCbEpoch;
            sCbTaskEp = sCbEpoch;
            Simulator.AddObject(new CbTask(sCbEpoch));   // R3 (docs/370 §66): the epoch is fixed at creation
            return true;
        }

        static void CbWorldQuit(object sender, EventArgs e)
        {
            EtcWorldQuit();
            if (sSmPend.Count > 0) DiagLine("cloudedborn: world quit cleared lot-type pending n=" + sSmPend.Count);   // repro clouded-lottype-nextsave-sv requires it
            sSmPend.Clear();
            sCbEpoch++; RecSkipEnsureCore.Clear(); sCbHold = false; sCbListOwed = false; sCbListLate = false; sCbFreezeChecks = false; sCbWbData = -1; sCbMarkPending = false; sCbWorldStarted = false; UdReset(); RhReset();
            TkpWorldQuit();   // docs/370 §242 (cloudedtokenprune; off: only its own state): before RcWorldQuit drops the token maps
            RcWorldQuit(); VgReset(); ScReset(); EvrReset(); SgShortReset(); SgSepReset(); LrReset(); /* only here: load-now fills the lists before CbWorldLoaded */ sSpRecs.Clear(); SpiReset(); BuReset(); BsReset(); TpWorldQuit(); CiEpReset();
            sCbChecks.Clear(); sCbEnsureHeld.Clear(); sCbJudgeLate.Clear(); sCbEnsureBase.Clear(); sCbEnsureList.Clear(); sCslNoReader.Clear(); sCbKept.Clear(); sCbKeepLive.Clear(); sCbReplayKept.Clear(); sCbLedger.Clear(); sCbArch.Clear(); sCbWbdOurs.Clear(); sCbWbdForeign.Clear(); sCbWbdPreAt.Clear(); sCbSitPreAt.Clear(); sCbWbdKept.Clear();   // §92: not at the next load
            CbWbdJReset();   // docs/389 N2
            sCbPlaced.Clear();   // §104 R2b
            MpReset();   // docs/376 §11.12 GC-11
            sCbTransient.Clear();   // §165 A/D
            CslDrop();   // docs/370 §10.1: a held save load ends with its world
            CxReset();   // docs/389 S2
            CxJobsReset();   // docs/370 §54.10: open catch-up runs end with their world
            CslAlarmReset();   // docs/418 §4.1: parked held-object alarms end with their world
            CarryReset();   // docs/1001
            CaReset();   // docs/391 MP-1
            StoneReset();   // docs/924 §4 stone pin
            Cb2Reset(); sTsHeld.Clear(); sCbMsPar.Clear();   // docs/405 §10.1: second-pass feed (lot ids, due times), twin-slot baselines, movie-set parents end with their world (were reset only at a new game's mark)
            if (!CbLive()) return;
            CslArm();
            CdQuit();
            CiResWorld(false);   // docs/370 §65.8
            try { CloudedIc.Quit(); } catch (Exception) { }
            sCbMust.Clear(); sCbSeenSit.Clear(); sCbChecks.Clear(); sCbEnsureHeld.Clear(); sCbJudgeLate.Clear(); sCbEnsureBase.Clear(); sCbEnsureList.Clear(); sCslNoReader.Clear();
        }

        static ulong sCbMarkGuid;   // the game the mark lists below belong to; refreshed at each save
        static ulong CbGameGuid() { try { return LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { return 0; } }
        static void CbMarkDataClear() { sCbMarkClasses.Clear(); sCbMarkIds.Clear(); sCbMarkLv.Clear(); sCbMarkOut.Clear(); sCbMarkNoScript.Clear(); sCbMarkGate.Clear(); CiMarkClear(); }
        static string sCbMarkWorld;   // the world file the mark lists were read from
        // The lists describe the world file's lots, so a new game on the same world keeps them: native keeps its skip list there and no
        // second mark runs. A load of another game's save must not be judged by them, nor another world (a reload of the same game keeps them)
        static void CbMarkDataFor(ulong game)
        {
            string world = World.GetWorldFileName();
            bool newGame = GameStates.IsNewGame, trip = GameStates.IsTravelling, fresh = newGame && !trip;
            ulong old = sCbMarkGuid; int n = sCbMarkClasses.Count;
            // guid 0 lists (a never saved new game) are dropped too; an empty set keeps CiEpReset off a session's first load
            bool drop = fresh ? n != 0 && world != sCbMarkWorld : game != 0 && game != sCbMarkGuid && (sCbMarkGuid != 0 || n != 0);
            if (drop) { sCbMarkGuid = 0; CbMarkDataClear(); FpClear(); }
            else if (fresh && n != 0) sCbMarkGuid = game;
            DiagLine("cloudedborn: mark lists " + (drop ? "dropped" : "kept") + " n=" + n + " old-guid=0x" + old.ToString("X16") + " guid=0x" + game.ToString("X16")
                + " new-game=" + (newGame ? "yes" : "no") + " travelling=" + (trip ? "yes" : "no") + " world=" + world);
        }

        // the skip list of this world file (native refuses a save load: no world-file source)
        static void CbMark()
        {
            Lot first = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot) { first = l; break; }
            if (first == null || CloudedIc.Mark(0, Lo(first.LotId), Hi(first.LotId), 0, 0, 0, 0) != 0) return;
            sCbBornT0 = SimClock.CurrentTicks;   // §43.6: lots marked now are born from this clock on
            sCbKeepLive.Clear(); CbMarkDataClear(); sCbMarkGuid = CbGameGuid(); sCbMarkWorld = World.GetWorldFileName(); CbSnapClear(); sCbPageIn.Clear(); FpClear(); sCbMsPar.Clear(); sTsHeld.Clear();
            sCbSumKept = sCbSumHidden = sCbSumTwins = sCbSumUnpaired = sCbSumKeepLots = sCbSumProxy = sCbSumNpcHomes = 0; sCbSumClasses.Clear();
            Cb2Reset();   // docs/370 §187: a new first mark drops the last one's deferred list
            HbBuildUnits();   // docs/370 §44 lever 2: port + houseboat units (kCloudedHouseboats; nothing when off)
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool future = GameUtils.IsFutureWorld(), vacantOn = CbVacantOn();
            // docs/370 §27 replays: world-builder data only when this load's StartupComplete was seen (its HasData goes into each
            // row, flag 8); ObjectSpawner only where its world-start statics are no-ops (no vacation pre-spawn, no warnings)
            bool wbKnown = sCbWbData >= 0 && !Sims3.SimIFace.Environment.HasEditInGameModeSwitch;
            CwtMarkStart(future);   // lever 3b: cause-effect dirty flag + descendant pick records (CloudedWorldTypes.cs)
            bool spawnerQuiet = CwtSpawnerQuiet(future);   // lever 3 off: !future && !vacation && !warnings (CloudedWorldTypesCore)
            uint wbFlag = wbKnown && sCbWbData == 1 ? CloudedCore.kFlagWbData : 0u;
            // docs/370 sec. 50: Vehicle / BikeRack / Crib replayed at page-in; vehicles read from other lots keep theirs (OwnableHold)
            CloudedCore.UrnLift = BuOn(); BuMarkStart();   // docs/370 §71.4 born cemeteries (CloudedBornUrn.cs)
            CloudedCore.OwnablesLift = CbOwnablesOn();
            CloudedCore.SpecialLift = CbSpecialLift();   // docs/370 sec. 70: tombs / festivals / dive sites / beaches (CloudedSpecial.cs)
            CbSpecialMarkStart();
            CloudedCore.FutureReplaysLift = CbFutureReplaysOn();   // docs/370 §63
            CloudedCore.GenericLift = GnOn(); GnSnapReset();   // docs/376 GC-2 (CloudedGeneric.cs)
            CloudedCore.SmallReplaysLift = ShortcutOn("cloudedborn") && Instantiator.kCloudedSmallReplays;   // docs/370 §63
            CloudedCore.TimePortalLift = TpOn();   // docs/370 §77 (CloudedTimePortal.cs)
            if (CloudedCore.OwnablesLift) CldVehPicksFill(sims);
            string rl = "cloudedborn: mark replays world-builder data " + (wbKnown ? (sCbWbData == 1 ? "yes" : "none in world") : "unknown (pin kept)") + ", spawner " + (spawnerQuiet ? "quiet" : "pin kept");
            ShortcutLog(rl);
            DiagLine(rl);  // ts3native.log: the queue read-back (rerun2 had it only in the 40-line ring)
            int added = 0, noCount = 0, ensureOnly = 0;
            int hhDeferred = 0, hhHeld = 0; Household markHh = Household.ActiveHousehold;   // §167
            int[] why = new int[CloudedCore.kReasonCount];
            Dictionary<string, int> pins = new Dictionary<string, int>();
            // every failing rule per refused lot (rerun4 named only the first): lots failing each rule, lots holding each pin
            // class, lots refused by one rule only (the next blocker to lift); per-lot lines capped, Verbose=0-safe
            int[] ruleLots = new int[CloudedCore.kReasonCount];
            Dictionary<string, int> pinLots = new Dictionary<string, int>(), sole = new Dictionary<string, int>();
            int lines = 0;
            Dictionary<ulong, bool> markSp = CbSpawned();   // §104 R2: spawn sets read once for the mark
            // docs/370 §60 B4 (ST 1208l BigPark 815/251): EA's PlaceRequiredEPVenues bulldozes and rebuilds its target lots at Play,
            // after our B4 page-in's native half but before its script init, so 223 old objects stayed beside the new venue. A
            // new game's candidate targets stay loaded (vanilla); only narrows what we cloud. Unknown targets: old B4 path.
            List<ulong> epKeep = null; int epKept = 0;
            EvrReset();   // docs/405 §10: this load only
            try { int rows; int[] vt; if (InWorldSubState.ShouldPlaceRequiredEPVenues()) { epKeep = CbEpTargetList("ep venue mark", out rows, out vt); sEvrPlacing = epKeep != null; } }
            catch (Exception x) { ShortcutLog("cloudedborn: ep venue mark threw " + x.GetType().Name); }
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null) continue;
                try
                {
                    CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                    sCldAllPins = true;
                    sCldLiftWb = wbKnown ? 1 : 0; sCldLiftSpawner = spawnerQuiet ? 1 : 0; CldHooksReset(wbKnown, spawnerQuiet);
                    sCwtMarkFuture = CwtFutureOn(future);
                    try { CldFacts(f, lot, null, active, cam, sims, refs, refsKnown, CwtFutureRefuses(future, lot)); } finally { sCldAllPins = false; sCldLiftWb = sCldLiftSpawner = -1; sCwtMarkFuture = false; }
                    CloudedCore.MarkFacts(f);
                    CldScriptFact(f, lot, scriptRefs, scriptKnown);
                    // docs/370 §42: NPC homes mark too; their Sims are cleared live by UnloadDesim (household decided live, rules 3-5)
                    if (UdOn()) f.DesimClear = CloudedCore.kYes;
                    // docs/370 §60 B3: an untagged venue whose counted type our rule reproduces is stored in the row, not pinned
                    int venueType = 0;
                    if (VnOn() && f.UntaggedVenue == CloudedCore.kYes) { venueType = CbCountedVenueType(lot); if (venueType > 0) f.UntaggedVenue = CloudedCore.kNo; else venueType = 0; }
                    int r = CloudedCore.Decide(f, vacantOn, VnOn());
                    int hbUnit = HbUnitAtMark(lot.LotId);
                    if (hbUnit > 0) r = HbMember(lot, f, vacantOn, r, false);   // docs/370 §44 / §174: the unit's houseboat-lot lift; NPC homes as static ones (DesimClear above)
                    // docs/370 sec. 56 kCloudedKeepObjects: a lot pinned only by kept kinds is born with them loaded. Sims on or bound
                    // for it page it in (SimRefers / SimsOn), never de-simmed: the desim lift is dropped for these lots.
                    // cloudIds = record ids for the NEXT load; a destroyed id stays on it (a one-shot in the .world is loaded as kept when its id is missing), docs/370 s223
                    List<ObjectGuid> cloudIds = null;
                    if ((r == CloudedCore.kPinned || r == CloudedCore.kWeatherStoneLot) && hbUnit == 0 && CbKeepOn())   // §215: the stone lot tries its keep row
                    {
                        cloudIds = CbKeepCloud(lot, wbKnown, spawnerQuiet, f.Pins);
                        if (cloudIds != null)
                        {
                            f.PinnedObject = null; if (!CloudedCore.KeepDesim(sCbKeepKinds)) f.DesimClear = CloudedCore.kUnknown;
                            f.StoneLot = CloudedCore.StoneKeptLift(f.StoneLot, sCbKeepKinds);   // a row without the stone keeps the lot whole   // docs/990 §3.3: an NPC home's vehicle row keeps the §42 de-sim lift
                            r = CloudedCore.Decide(f, vacantOn, VnOn());
                            if (r != CloudedCore.kCloudable) cloudIds = null;
                        }
                    }
                    // docs/370 sec. 52 kCloudedReaderProxy: a lot pinned only by served readers is born with no kept objects; the row
                    // carries the families and the role window the live rules read (CbProxyMust, CbRhHold)
                    uint pxRec = 0;
                    if (r == CloudedCore.kPinned && hbUnit == 0 && cloudIds == null && CbProxyOn() && f.Pins != null)
                    {
                        pxRec = CbProxyRecord(lot, f.Pins);
                        if (pxRec != 0)
                        {
                            f.PinnedObject = null;
                            r = CloudedCore.Decide(f, vacantOn, VnOn());
                            if (r != CloudedCore.kCloudable) pxRec = 0;
                        }
                    }
                    r = CbHomeGate(lot, r, markHh, ref hhDeferred, ref hhHeld);   // docs/370 §167 household rule
                    if (r == CloudedCore.kHomeUnknownHh && hbUnit == 0) Cb2Defer(lot, markSp);   // §187: read now, offered again once the household is known
                    else if (r == CloudedCore.kPinned && hbUnit == 0 && markHh == null && RkOn()) Cb2Defer(lot, markSp);   // §217.5 (a): pinned, maybe by keep kinds the unknown household blocked
                    if (r >= 0 && r < why.Length) why[r]++;
                    if (r != CloudedCore.kCloudable && r != CloudedCore.kWorldLot) CbRefusedLot(lot, f, vacantOn, ruleLots, pinLots, sole, ref lines);
                    if (r == CloudedCore.kPinned) { int k; pins.TryGetValue(f.PinnedObject, out k); pins[f.PinnedObject] = k + 1; }
                    if (r != CloudedCore.kCloudable) continue;
                    if (CloudedCore.EpMarkKeep(epKeep, lot.LotId)) { epKept++; sEvrKept.Add(lot.LotId); CbDiag("cloudedborn: ep-venue target lot=0x" + lot.LotId.ToString("X16") + " kept loaded (EA rebuilds it at Play)"); continue; }
                    bool vacant = CloudedCore.VacantRow(f, vacantOn);
                    int count = CloudedIc.LotCount(Lo(lot.LotId), Hi(lot.LotId));
                    if (count <= 0) { noCount++; continue; }
                    // rerun5: 12 of 18 marked lots held only Mailbox + TrashcanOutside, which EnsureLotObjects recreates on the skipped lot
                    // ponds too (rerun8): EA makes LotPond from the lot's terrain, also on a skipped lot
                    if (CloudedCore.WorldContentOnly(count, CbEnsureObjects(lot).Count, CbPonds(lot).Count)) { ensureOnly++; continue; }
                    // recorded without the random fruit (docs/370 §16): the check compares what every vanilla load gives
                    uint rowExt = CwtRow(future, lot.LotId)   // docs/370 §55: lever 3c bits ride in the ext word
                        | (sSpKeyLots.ContainsKey(lot.LotId) ? CloudedCore.kExtAdvKeys : 0u);   // §70.4 adventure-key tomb lot (ext bit 31)
                    CbLotState st = CbStateMk(lot, lot.LotId, markSp, hbUnit > 0 ? "mark" : null);   // §104 R1 + R2
                    rowExt = CloudedCore.EnsurePack(rowExt, st.Gate);
                    if (!CbShellExt(lot, ref rowExt)) { CbDiag("cloudedborn: penthouse lot=0x" + lot.LotId.ToString("X16") + " kept (no ext room for the shell record)"); continue; }   // §63
                    // docs/370 §106: gated spawns go before the mark (kCloudedSpawnGate), once nothing but the Mark can refuse the lot; a unit
                    // member's spawns go in HbMarkUnits, after the whole-unit test. The row is then read again
                    if (hbUnit <= 0 && !CloudedHouseboatsCore.RowsFit(added, 1)) { CbDiag("cloudedborn: lot=0x" + lot.LotId.ToString("X16") + " kept (mark table full)"); continue; }
                    if (hbUnit <= 0) SgClear(lot, markSp, "born", null);
                    if (hbUnit <= 0)
                    {
                        st = CbStateMk(lot, lot.LotId, markSp, "mark");
                        rowExt = CloudedCore.EnsurePack(rowExt, st.Gate);
                    }
                    uint rowFlags = (vacant ? 2u : 0u) | wbFlag | ((uint)venueType << CloudedCore.kFlagVenueShift)
                        | (cloudIds != null ? CloudedCore.kFlagKeeps : 0u) | (pxRec != 0 ? CloudedReaderProxyCore.kFlagProxy | pxRec : 0u);   // §56 keeps, §52 proxy record (§55 layout)
                    if (hbUnit > 0) { HbDefer(hbUnit, lot, st, rowFlags, rowExt); continue; }   // marked after the loop, only whole units
                    if (CloudedIc.Mark(1, Lo(lot.LotId), Hi(lot.LotId), (uint)st.Count, st.Census, st.Worth, rowFlags) > 0)
                    {
                        if (rowExt != 0) CloudedIc.MarkExt(Lo(lot.LotId), Hi(lot.LotId), rowExt);
                        if (cloudIds != null)
                        {
                            int ok = 0;
                            foreach (ObjectGuid o in cloudIds) if (CloudedIc.Mark(6, Lo(lot.LotId), Hi(lot.LotId), Lo(o.Value), Hi(o.Value), 0, 0) > 0) ok++;
                            sCbSumKeepLots++;
                            CbDiag("cloudedborn: keep lot=0x" + lot.LotId.ToString("X16") + " objects=" + st.Count + " clouded=" + ok + "/" + cloudIds.Count + " census-count=" + st.Count + " wbd=" + sCbKeepWbd);   // §56.5: no kept count here (census count and cloud list are two object sets); native logs it at the born load
                            CbDiag(CloudedCore.KeepKindLine(lot.LotId, sCbKeepKinds, st.Count - ok, ok));   // docs/990: once per keep row
                        }
                        sCbMarkClasses[lot.LotId] = st.Classes; sCbMarkLv[lot.LotId] = st.Lv; sCbMarkOut[lot.LotId] = st.Outside; sCbMarkNoScript[lot.LotId] = st.NoScript; sCbMarkGate[lot.LotId] = st.Gate; sCbMarkIds[lot.LotId] = st.Ids; CiMark(lot.LotId, st.Ids); CbStationsMark(lot); CbMovieSetMark(lot.LotId, st.Ids, st.Classes);
                        CbSpecialMarkKeys(lot.LotId);   // §70.5 the row's adventure keys
                        CbRulesLine(lot, f, vacant && vacantOn, cloudIds != null, rowExt);   // proof line: the lot is marked
                        CbSpecialState(lot, "mark");  
                        added++;
                        if (vacant && f.Occupied == CloudedCore.kYes) sCbSumNpcHomes++;   // NPC home row (VacantRow under unloaddesim)
                        if ((pxRec & CloudedReaderProxyCore.kPxRabbitHole) != 0) RhRecMark(lot);   // docs/370 sec. 69 (CloudedRhQuery.cs)
                        if (pxRec != 0) { sCbSumProxy++; CbDiag("cloudedborn: proxy lot=0x" + lot.LotId.ToString("X16") + " objects=" + st.Count + " record=0x" + pxRec.ToString("X8") + " pins=" + string.Join(",", f.Pins.ToArray())); }
                        FpMark(lot, lot.LotId, markSp);   // docs/370 §145 (kCloudedBornIdentity; nothing when off)
                        if (added <= kCbRefusedLines) CbDiag("cloudedborn: marked lot=0x" + lot.LotId.ToString("X16") + " objects=" + st.Count + " random=" + st.Rand + " classes " + CloudedCore.ClassList(st.Classes));
                        if (lot.LotType != LotType.Residential) CbDiag("cloudedborn: marked-venue lot=0x" + lot.LotId.ToString("X16") + " sub=" + lot.CommercialLotSubType + " type=" + lot.GetMetaAutonomyType);   // §43.4
                    }
                    else CbDiag("cloudedborn: mark refused lot=0x" + lot.LotId.ToString("X16") + " (stays loaded)");
                }
                catch (Exception x) { ShortcutLog("cloudedborn: mark lot 0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + " (stays loaded)"); }
            }
            added += HbMarkUnits(markSp, added);
            RhRecMarkAll();   // docs/370 sec. 69.4: every rabbit hole in global query order (CloudedRhQuery.cs)
            int listed = CloudedIc.Mark(2, 0, 0, 0, 0, 0, 0);
            if (listed >= 0) PatchCounters()[6003]++;
            else CbDiag("cloudedborn: mark list refused rc=" + listed + " (every lot stays loaded)");
            // why the other lots stay loaded (rerun3 marked 0 with no reason logged): Decide reasons, pins by class, no native count
            string mix = "";
            for (int i = 0; i < why.Length; i++) if (why[i] > 0 && i != CloudedCore.kCloudable) mix += (mix.Length > 0 ? ", " : "") + CloudedCore.Name(i) + " " + why[i];
            foreach (KeyValuePair<string, int> p in pins) mix += "; pin " + p.Key + " " + p.Value;
            string bl = "cloudedborn: mark blockers world " + GameUtils.GetCurrentWorld() + " (every failing rule, lots) ";
            for (int i = 1; i < ruleLots.Length; i++) if (ruleLots[i] > 0) bl += CloudedCore.Name(i) + " " + ruleLots[i] + ", ";
            bl += "| pin classes: " + CbTop(pinLots, 16) + "| sole blocker: " + CbTop(sole, 12);
            ShortcutLog(bl);
            foreach (string p in CloudedCore.DiagPieces(bl, CloudedCore.kDiagMax)) DiagLine(p);
            string ml = "cloudedborn: mark world " + GameUtils.GetCurrentWorld() + " lots " + added + " keep-lots " + sCbSumKeepLots + " proxy-lots " + sCbSumProxy + " vacant-later " + vacantOn + " no-count " + noCount + " ensure-only " + ensureOnly + " refused: " + mix;
            ShortcutLog(ml);
            foreach (string p in CloudedCore.DiagPieces(ml, CloudedCore.kDiagMax)) DiagLine(p);
            CbDiag(CloudedCore.MarkHomeLine(hhDeferred, hhHeld, markHh != null));   // §167 census/queue read-back
            Cb2Arm(markHh != null, epKeep);   // §187
            if (epKeep != null) CbDiag("cloudedborn: ep-venue mark world " + GameUtils.GetCurrentWorld() + " targets " + epKeep.Count + " kept-loaded " + epKept);   // separate line: the mark line regexes stay
            CbDiag("cloudedborn: npc-homes world " + GameUtils.GetCurrentWorld() + " marked " + sCbSumNpcHomes + " unloaddesim " + UdOn());   // NPC home rows (CloudedCore.VacantRow)
            FpMarkSum();   // docs/370 §145: the identity capture price of the mark pass
            sCbMarkedWorld = GameUtils.GetCurrentWorld().ToString();
        }

        // docs/370 §37: every clouded diag line goes out whole, split in "+ " pieces of at most 470 (DiagLine keeps 470)
        static int sFpProof;   // proof line cap (first 5 per session)
        static void CbDiag(string s) { foreach (string p in CloudedCore.DiagPieces(s, CloudedCore.kDiagMax)) DiagLine(p); }

        // docs/370 §167 household rule at the mark: home-capable lots stay loaded while the active household is unknown, travel-home
        // kinds always (TravelUtil.ChooseHomeLot base camp, owned kEP1_PlayerOwnable vacation home, SU dorm / apartment / empty
        // house via PlayFlowModel.PlayTravelHouseholdScreenMaskedFunc and TravelUtil.MoveIntoUniversityHousehold), and a lot holding
        // household Sims or household-owned objects never. Unknown scope counts as household.
        static int CbHomeGate(Lot lot, int r, Household hh, ref int deferred, ref int held)
        {
            if (r != CloudedCore.kCloudable) return r;
            int g;
            try
            {
                bool travelHome = CbTravelHome(lot);
                bool homeCapable = travelHome || lot.IsResidentialLot || lot.IsHouseboatLot();
                // household unknown: a lot any household holds a deed on (venue, vacation home, rabbit-hole share) is unknown scope = household (1219)
                bool hhLot = hh != null ? (lot.Household == hh || hh.LotHome == lot || HhDeedHolds(hh, lot.LotId)) : AnyHhDeedHolds(lot.LotId);
                int inhabited = lot.Household != null ? CloudedCore.kYes : CloudedCore.kNo;   // §216: only an empty home may be born
                g = CloudedHomesCore.MarkGate(r, Instantiator.kCloudedHomesAtLoad, hh != null, homeCapable, travelHome, hhLot, inhabited);
                if (g == CloudedCore.kCloudable) g = CloudedCore.HeldGate(g, CldHeld(lot, hh));
            }
            catch (Exception) { g = CloudedCore.kUnknownFact; }
            if (g == CloudedCore.kHomeUnknownHh) deferred++;
            if (g == CloudedCore.kHouseholdHeld) held++;
            return g;
        }

        // the lots a travelling household can be put on (static check, docs/370 §167): base camps (WA + future), WA owned vacation
        // homes, SU dorms (coed, fraternity, sorority) and apartments, and every residential lot on a travel world (SU empty houses)
        static bool CbTravelHome(Lot lot)
        {
            if (lot.IsBaseCampLotType || lot.IsDormitoryLot || lot.IsApartmentLot || lot.ResidentialLotSubType == ResidentialLotSubType.kEP1_PlayerOwnable) return true;
            WorldType t = GameUtils.GetCurrentWorldType();
            return lot.IsResidentialLot && t != WorldType.Base && t != WorldType.Downtown;
        }

        // §167 hard check: kYes when the lot holds a household (or unknown-scope) Sim, a Suitcase (SU arrival luggage), or a vehicle
        // owned by a household lot (the active household's, or any while it is unknown). Unknown on error.
        static int CldHeld(Lot lot, Household hh) { return CldHeld(lot, hh, true); }
        // things false: a take-out, which asks for household things itself, once (OhRefusal)
        static int CldHeld(Lot lot, Household hh, bool things)
        {
            try
            {
                bool sim = false, suitcase = false, car = false, owned = false, oh = things && OhOn();
                Dictionary<ulong, bool> spawned = null;
                foreach (Sim s in lot.GetObjects<Sim>()) if (s != null && IsPlayerSim(s)) sim = true;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || g is Sim) continue;
                    if (g is Sims3.Gameplay.Visa.Suitcase) suitcase = true;
                    else if (g is Sims3.Gameplay.Objects.Vehicles.Vehicle)
                    {
                        Lot o = g.GetOwnerLot();
                        if (o != null && o.Household != null && (hh == null || o.Household == hh)) car = true;
                    }
                    // docs/2016 cloudedownedhold: any household thing holds the lot. No owner lot is left to the take-out (RcObjectsRefusal):
                    // at the load mark an object may not have started, and EA sets the owner lot at its start
                    if (!oh || owned) continue;
                    List<GameObject> all = new List<GameObject>(); all.Add(g);
                    for (int i = 0; i < all.Count && i < 20000 && !owned; i++)
                    {
                        HmContents(all[i], all);
                        int who;
                        if (HmRecorded(all[i].ObjectId.Value) || ((CoOn() || all[i].GetOwnerLot() != null) && OhHousehold(all[i], lot, hh, ref spawned, out who) != CloudedCore.kOwnNone)) owned = true;
                    }
                }
                return CloudedCore.Held(sim, suitcase, car || owned);
            }
            catch (Exception) { return CloudedCore.kUnknown; }
        }

        // this session's totals for the end summary (reset with the mark, like sCbMarkClasses)
        static int sCbSumKept, sCbSumHidden, sCbSumTwins, sCbSumUnpaired, sCbSumKeepLots, sCbSumProxy, sCbSumNpcHomes;
        static readonly Dictionary<string, int> sCbSumClasses = new Dictionary<string, int>();
        static void CbSumDiff(List<string> mark, List<string> now)
        {
            foreach (KeyValuePair<string, int> p in CloudedCore.DiffTokens(mark, now)) { int n; sCbSumClasses.TryGetValue(p.Key, out n); sCbSumClasses[p.Key] = n + p.Value; }
        }

        static string CbTop(Dictionary<string, int> d, int max)
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(d);
            l.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key); });
            string r = "";
            for (int i = 0; i < l.Count && i < max; i++) r += l[i].Key + " " + l[i].Value + ", ";
            return r;
        }

        // every lot of the biggest EA world (Isla Paradiso 120): one line per refused lot, once per first visit (docs/370 §23)
        const int kCbRefusedLines = 160;

        // one compact line per refused lot (capped), every failing rule and every pin class; feeds the per-rule counts
        static void CbRefusedLot(Lot lot, CloudedCore.LotFacts f, bool vacantOn, int[] ruleLots, Dictionary<string, int> pinLots, Dictionary<string, int> sole, ref int lines)
        {
            List<int> all = CloudedCore.AllReasons(f, vacantOn, VnOn());
            string rs = "", ps = "";
            foreach (int x in all) { if (x >= 0 && x < ruleLots.Length) ruleLots[x]++; rs += (rs.Length > 0 ? "; " : "") + CloudedCore.Name(x); }
            if (f.Pins != null)
                foreach (string k in f.Pins) { int n; pinLots.TryGetValue(k, out n); pinLots[k] = n + 1; ps += (ps.Length > 0 ? "," : "") + k; }
            if (all.Count == 1)
            {
                string key = CloudedCore.Name(all[0]) + (all[0] == CloudedCore.kPinned ? " " + ps : "");
                int n; sole.TryGetValue(key, out n); sole[key] = n + 1;
            }
            if (lines < kCbRefusedLines)
            {
                lines++;
                string l = "cloudedborn: refused lot=0x" + lot.LotId.ToString("X16") + " objects=" + f.Objects + " rules: " + rs + (ps.Length > 0 ? " | pins: " + ps : "");
                ShortcutLog(l);
                CbDiag(l);
            }
        }

        // docs/370 §16: objects EA creates at random during a lot's load: what hangs on a plant (fruit). HarvestPlant grows a
        // Gaussian count between NumHarvestablesMin and Max with random quality, SoilAutoPlant starts its plant Mature or
        // Harvest by coin flip, so two vanilla loads differ (rerun8 -21 lots: one Ingredient fewer, worth 10 / 30 lower).
        // A mushroom SoilAutoPlant's plant is random too: EA's DoCreatePlantFromSeed picks MedatorName, +"1" or +"2" at random,
        // and the variants have different script classes (truffles: HarvestPlant / HarvestPlantFrostable; r1f mf-bornurn 12-08).
        static bool CbRandomObj(GameObject g) { return g.Parent is Sims3.Gameplay.Objects.Gardening.Plant || CbAutoShroom(g) || SwStock(g) || CbTransientObj(g) || CbLateObj(g); }   // §182-184 late station piece, loose Spirit, footprint; §165 A/D: spawner Spirit, social jig (origin-recorded only)   // docs/380 S21: pedestal stock
        static bool CbAutoShroom(GameObject g)
        {
            Sims3.Gameplay.Objects.Gardening.Plant p = g as Sims3.Gameplay.Objects.Gardening.Plant;
            return p != null && p.Parent is Sims3.Gameplay.Objects.Gardening.SoilAutoPlant && Sims3.Gameplay.Objects.Gardening.Plant.IsMushroom(p.Seed);
        }

        // the lot as the check compares it: native count, class census and worth without the random objects (Rand of them)
        // docs/370 §84: EA's load rule for one object (CloudedCore.HeldKind); the parent walk is bounded (slot chains are short)
        static int CbHeldKind(GameObject g) { return CbHeldKind(g, null); }
        // tips: CbTipPlayers of the lot (null = no tip-jar rule, diag callers)
        static int CbHeldKind(GameObject g, List<CloudedCore.TipPlayer> tips)
        {
            Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
            bool carried = false;
            Sims3.Gameplay.Interfaces.IGameObject p = g.Parent;
            for (int i = 0; p != null && i < 8 && !carried; i++) { carried = p is Sim; GameObject pg = p as GameObject; p = pg != null ? pg.Parent : null; }
            return CloudedCore.HeldKind(g.InInventory, inv != null && inv.Owner is Sim, carried || CloudedCore.TipJarHeld(g.ObjectId.Value, tips));
        }

        // docs/370 §220.6 / docs/51 §840: the tip containers the lot's Sims play for: the private jar field of the current interaction's
        // target (BandInstrument / DJTurntable.mTipJar, Violin.mTipsCase) or of the interaction itself (PerformerPerformForTips mTipJar /
        // mBoomBox). Census accounting only, no Sim touched; Exempt = HouseholdExempt (household, selected, unknown scope).
        static readonly string[] kCbTipFields = { "mTipJar", "mTipsCase", "mBoomBox" };
        static readonly Dictionary<Type, List<System.Reflection.FieldInfo>> sCbTipFields = new Dictionary<Type, List<System.Reflection.FieldInfo>>();
        static List<System.Reflection.FieldInfo> CbTipFieldsOf(Type t)
        {
            List<System.Reflection.FieldInfo> l;
            if (sCbTipFields.TryGetValue(t, out l)) return l;
            l = new List<System.Reflection.FieldInfo>();
            for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                foreach (string n in kCbTipFields)
                {
                    System.Reflection.FieldInfo f = b.GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly);
                    if (f != null) l.Add(f);
                }
            sCbTipFields[t] = l;
            return l;
        }
        static List<CloudedCore.TipPlayer> CbTipPlayers(Lot lot)
        {
            List<CloudedCore.TipPlayer> r = new List<CloudedCore.TipPlayer>();
            if (lot == null) return r;
            foreach (Sim s in lot.GetObjects<Sim>())
            {
                try
                {
                    Sims3.Gameplay.Interactions.InteractionInstance ii = s != null ? s.CurrentInteraction : null;
                    if (ii == null) continue;
                    object[] hosts = { ii.Target, ii };
                    foreach (object h in hosts)
                    {
                        if (h == null) continue;
                        foreach (System.Reflection.FieldInfo f in CbTipFieldsOf(h.GetType()))
                        {
                            GameObject jar = f.GetValue(h) as GameObject;
                            if (jar == null) continue;
                            CloudedCore.TipPlayer tp = new CloudedCore.TipPlayer();
                            tp.Jar = jar.ObjectId.Value; tp.OnLot = s.LotCurrent == lot; tp.Exempt = HouseholdExempt(s);
                            r.Add(tp);
                        }
                    }
                }
                catch (Exception) { }   // a Sim mid-reset: its jar stays lot content (today's rule)
            }
            return r;
        }

        class CbLotState { public List<string> LateObjs = new List<string>(); public int Late; public CloudedCore.IdLedger N; public int Gate, Count, Rand, Sims, Native, Held, SimHeld, SimHeldVec, SimHeldVal, Outside, Fx, Spawn, Raw, Foreign, CutOut; public List<string> Unlisted = new List<string>(); public List<string> SimHeldKeys = new List<string>(); public List<string> Odd = new List<string>(), NoScript = new List<string>();public uint Census, Worth, HeldCensus; public List<string> Inv = new List<string>(); public List<ulong> Ids = new List<ulong>(); public List<string> Classes = new List<string>(), Lv = new List<string>(); public List<string> Rt; public List<ulong> RtIds = new List<ulong>(), SimIds = new List<ulong>(); public List<ulong> NatIds = new List<ulong>(); public List<string> NatKeys = new List<string>(); public List<bool> NatPx = new List<bool>(); public List<ObjectGuid> Kept; public List<CloudedCore.ObjRec> Recs; public List<ulong> StrayIds = new List<ulong>(), OutIds = new List<ulong>(); }
        static CbLotState CbState(Lot lot, ulong id) { return CbState(lot, id, null, null); }
        static CbLotState CbState(Lot lot, ulong id, List<ObjectGuid> carried) { return CbState(lot, id, carried, null); }
        // carried: kept spawn ids of the save snap (§91): the same objects after the reload stay out, as they were at the save
        // carriedN: the save snap's ledger N rows (§188 / §193 -> docs/1000 §4, §219.1): CbWorldQuit clears sCbLedger, so the reload snap would count the page-in's native-only spawn (save 19, load 20)
        static CbLotState CbState(Lot lot, ulong id, List<ObjectGuid> carried, CloudedCore.IdLedger carriedN)
        {
            CbLotState s = new CbLotState();
            int randValue = 0, keptValue = 0, kept = 0, visible = 0, sims = 0, spiritOut = 0;
            List<string> rt = new List<string>();   // §83: the classes without inventory-held objects
            List<ObjectGuid> keep;
            sCbKept.TryGetValue(id, out keep);
            // docs/389 S3 row 18: the kept ids also as a set (List.Contains per lot object before); the list keeps its order
            Dictionary<ObjectGuid, bool> keepSet = null;
            if (keep != null) { keepSet = new Dictionary<ObjectGuid, bool>(); foreach (ObjectGuid o in keep) keepSet[o] = true; }
            if (carried != null && carried.Count > 0)
            {
                keep = keep == null ? new List<ObjectGuid>() : new List<ObjectGuid>(keep);
                if (keepSet == null) keepSet = new Dictionary<ObjectGuid, bool>();
                foreach (ObjectGuid o in carried) if (!keepSet.ContainsKey(o)) { keep.Add(o); keepSet[o] = true; }
            }
            if (keep != null) s.Kept = new List<ObjectGuid>(keep);
            Dictionary<ulong, bool> queried = new Dictionary<ulong, bool>();   // §170 diag: every id the lot query lists (unlisted vector entries)
            List<CloudedCore.TipPlayer> tips = CbTipPlayers(lot);   // §220.6 busker tip jars
            if (lot != null)
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null) continue;
                    queried[g.ObjectId.Value] = true;
                    if (g is Sim) { sims++; continue; }   // §59: a Sim in the lot vector is no lot content (gape3 bp park 70/69, census equal)
                    if (g is PlumbBob) continue;   // the selected Sim's global singleton (ICanExistNotOnLot, not in the native count): no lot content (c1205b: marked on a new-game lot, gone at the check)
                    visible++;
                    // script spawns kept beside the layer (docs/370 §17) are not lot content: out of count, census and worth
                    if (keepSet != null && keepSet.ContainsKey(g.ObjectId)) { kept++; keptValue += g.Value; if (!CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) s.CutOut++; }
                    else if (CbRandomObj(g)) { s.Rand++; randValue += g.Value; if (CbLateObj(g)) { s.Late++; if (s.LateObjs.Count < 4) s.LateObjs.Add(CbLateName(g)); } if (!CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) s.CutOut++; }   // §232: CutOut only counts (parts line cut-outside=), the rule is unchanged
                    else
                    {
                        int held = CbHeldKind(g, tips);
                        if (held == CloudedCore.kHeldSim)   // §84: Sim content (EA's load: native keeps it, script never lists it)
                        {
                            s.SimHeld++; s.SimIds.Add(g.ObjectId.Value);
                            if (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) { s.SimHeldVec++; s.SimHeldVal += g.Value; if (s.SimHeldKeys.Count < 8) s.SimHeldKeys.Add(g.GetType().Name); }
                            continue;
                        }
                        // §168: owned by another lot (an NPC's car parked here): no lot content at any end; out of count only when in the vector
                        if (held != CloudedCore.kHeldLot && CbForeignOwned(g, lot))
                        {
                            s.Foreign++;
                            if (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) { kept++; keptValue += g.Value; }   // §232: the worth holds it only when the lot's list does
                            continue;
                        }
                        s.Classes.Add(g.GetType().FullName); s.Lv.Add(g.GetType().FullName + "@L" + g.Level); s.Ids.Add(g.ObjectId.Value);
                        // §83: an inventory-held object (round trip compares it as inventory content). §85: Held counts only the ones in
                        // this lot's own vector (the native Count holds them); one in the global manager (inv-home, EA's load) is listed by
                        // the lot query's world-lot pass but never counted, so subtracting it made save 278-48 vs reload 278-0 (c1205c7)
                        if (held == CloudedCore.kHeldLot) { if (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) s.Held++; continue; }
                        rt.Add(g.GetType().FullName); s.RtIds.Add(g.ObjectId.Value);
                        // §94: listed by the lot query's world-lot pass (global manager, §85) but not in the native count; EA's load puts
                        // it in the lot's vector, so the reload's native count holds it. The round trip counts it at both ends.
                        if (!CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value))
                        {
                            s.Outside++; s.OutIds.Add(g.ObjectId.Value); s.Odd.Add(g.GetType().Name + "@global");
                            if (g.Parent == null && !(g is Sims3.Gameplay.Interfaces.ICanExistNotOnLot)) s.StrayIds.Add(g.ObjectId.Value);   // EA's CleanupObjectsNotOnLot rule (CloudedCore.StraysGone)
                        }
                        Inventory inv = g.Inventory;
                        if (inv != null)
                            foreach (InventoryStack st in inv.InventoryItems.Values)
                                if (st != null && st.List != null)
                                    foreach (InventoryItem it in st.List) s.Inv.Add(g.GetType().Name + ">" + (it == null || it.Object == null ? "<empty>" : it.Object.GetType().Name));
                    }
                }
            s.Census = CloudedCore.ClassCensus(s.Classes);
            s.HeldCensus = CloudedCore.ClassCensus(rt); s.Rt = rt;
            // §41.5: a kept spawn lot queries no longer return (moved by CbSettleKept) but still on this lot is still out of the count
            // docs/389 S3 row 18: one lot query for all kept ids (one per kept id before); the loop only reads, so each query
            // returned the same objects. Reference set: GameObject has no Equals override, as `v == g` compared.
            int keptOff = 0;
            if (keep != null && lot != null)
            {
                Dictionary<GameObject, bool> listed = null;
                foreach (ObjectGuid o in keep)
                {
                    GameObject g = GameObject.GetObject<GameObject>(o);
                    if (g == null || g.HasBeenDestroyed || g.LotCurrent != lot) continue;
                    if (listed == null) { listed = new Dictionary<GameObject, bool>(); foreach (GameObject v in lot.GetObjects<GameObject>()) if (v != null) listed[v] = true; }
                    if (!listed.ContainsKey(g)) { keptOff++; keptValue += g.Value; }
                }
            }
            CloudedCore.IdLedger nl = CbLedgerOf(id, carriedN); s.N = nl;   // native-only objects kept at the page-in (§22) as ledger N rows
            int nLeft = 0;
            // lot.GetObjects walks the same lot vector (docs/121), so a Sim script sees there is one native entry
            // §59 only for Sims in the native vector: a Sim the query lists through the global manager (residents at a load-time
            // venue arrival, c1207 fxjig 0x6C11001B1FD9D1B0 61/64, census and worth equal) is not in the count, so it is not subtracted
            int vn, vecSims = 0;
            ulong[] vids = CbLotIds(id, out vn);   // docs/389 S2: the loop below only reads (product key, proxy, lists)
            for (int i = 0; i < vn; i++)
            {
                ObjectGuid o = new ObjectGuid(vids[i]);
                string key; uint kt = 0;
                try { ResourceKey k = World.ObjectGetProductKey(o); kt = k.TypeId; key = k.ToString(); } catch (Exception x) { key = x.GetType().Name; }
                bool px = Simulator.GetProxy(o) != null, isN = nl != null && nl.Is(o.Value, CloudedCore.kRoleN);
                s.NatIds.Add(o.Value); s.NatKeys.Add(key); s.NatPx.Add(px);   // §110 diag: every vector entry by id (roundtrip-native lines)
                if (px)
                {
                    if (GameObject.GetObject<Sim>(o) != null) vecSims++;
                    else if (!queried.ContainsKey(o.Value))   // §170 diag: proxied, not a Sim, not listed by the lot query
                    {
                        GameObject u = GameObject.GetObject<GameObject>(o);
                        // §171: an unlisted, unparented Spirit is no lot content at any end (count and worth)
                        if (u != null && CloudedEpCensusCore.UnlistedSpiritOut(u is Sims3.Gameplay.Objects.Spawners.Spirit, u.Parent != null)) { spiritOut++; randValue += u.Value; } else if (CloudedCore.NRowLeft(isN, false, false)) nLeft++;
                        if (s.Unlisted.Count < 8) s.Unlisted.Add("0x" + o.Value.ToString("X16") + ":" + (u == null ? "none" : u.GetType().Name + " v=" + u.Value + " parent=" + (u.Parent == null ? "none" : u.Parent.GetType().Name)) + " key=" + key);
                    }
                    continue;
                }
                // §104 R1 (replaces §102's owner-less-only test): every native-only effect, slotted or not, is an owner's VisualEffect or a saved
                // copy of one, made again at each owner startup and freed by GC timing; out of the count at every end. Its owner still counts.
                if (CloudedCore.NativeOnlyOut(kt)) { s.Fx++; continue; }
                if (CloudedCore.NRowLeft(isN, false, false)) nLeft++;   // docs/1000 N row still on the lot (an effect never: ruled out above)
                if (CbTransientNative(o.Value)) continue;   // §165 A: a recorded spawner Spirit, out of the key list (count as before)
                if (Simulator.GetProxyPreInit(o) == null) s.Gate++;   // the ensure gate's count (CbEnsureNoScript): a queued start-up is not script-less
                s.NoScript.Add(key);   // §104 R3: all of them (the mark stores them, the page-in diffs them by key)
                if (s.Odd.Count < 16) s.Odd.Add("<no script> " + key);
            }
            int native = CloudedCore.NativeLessSims(vn, vecSims);
            s.Sims = sims; s.Native = native;
            // N rows as the lot holds them now, by id (§33 -> docs/1000 §4)
            s.Raw = CloudedCore.CountNow(native - s.Fx - spiritOut, s.Rand, kept, keptOff, nLeft);
            // §170: Sim content in this lot's vector (§84: out of census and classes) leaves the count too, at the mark, page-in and
            // round trip alike (replaces §143's page-in-only subtraction; the mark counted it, so a Sim there at the mark only read N+1)
            s.Count = CloudedEpCensusCore.LotCount(s.Raw, s.SimHeldVec);
            s.Worth = (uint)((int)CbWorth(id) - randValue - keptValue);
            return s;
        }

        // The household whose lots a page-in keeps its hands off: the active one, on a trip without one the last one (EA keeps it there when
        // the last Sim died or was taken away). A first visit without a base camp opens Edit Town while still travelling: the travelling one.
        // known = false: the world is still loading or a Sim is about to be selected, so wait.
        // Only for page-ins; every gate that lets a lot go reads Household.ActiveHousehold and refuses without one.
        static Household CbScopeHousehold(out bool known)
        {
            Household h = Household.ActiveHousehold;
            if (h == null && GameStates.IsOnVacation) h = GameStates.sOldActiveHousehold;
            if (h == null && GameStates.IsTravelling && GameStates.IsEditTownState) h = GameStates.TravelHousehold;
            known = CloudedCore.PageInScopeKnown(h != null, GameStates.IsPlayFlowState, GameStates.GetInWorldSubState() != null, GameStates.IsTravelling, GameStates.sNextSimToSelect != null);
            return h;
        }

        // mutant: ["a deferred lot with one object too many is not asked", "if (!spi && k.Defer && rc == -21) k.RowExtra", "if (false) k.RowExtra"]
        // mutant: ["what stood on the lot counts as too many", "k.RowExtra = SgRowExtra(id, pre);", "k.RowExtra = SgRowExtra(id, 0);"]
        // mutant: ["the world load retries a lot given up on", "foreach (ulong id in sSgPartial.Keys) SgBackoff(id);", ""]
        // mutant: ["without a household no other Sim's queue counts","if (!anySimIsPlayers) return false;","return false;"]
        // mutant: ["a placeholder in use by a Sim on the lot is destroyed","if (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0) return true;","if (false) return true;"]
        // mutant: ["a placeholder somebody walks to is destroyed","q.Target == g) return true;","q.Target == null) return true;"]
        // an EnsureLotObjects placeholder somebody needs. No household to tell the player's Sims by: every Sim in the world counts as one,
        // and what he is on his way to is in use too
        static bool CbInUse(GameObject g, bool anySimIsPlayers)
        {
            if (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0) return true;
            if (!anySimIsPlayers) return false;
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.InteractionQueue != null)
                    foreach (Sims3.Gameplay.Interactions.InteractionInstance q in s.InteractionQueue.InteractionList) if (q != null && q.Target == g) return true;
            return false;
        }

        // docs/370 §168: EA's owner lot (set once at the object's first lot, persisted) is another lot whose household is not exempt
        static bool CbForeignOwned(GameObject g, Lot lot)
        {
            Lot ol;
            try { ol = g.GetOwnerLot(); } catch (Exception) { return false; }   // unresolved: counted (strict)
            if (ol == null || lot == null) return false;
            bool known;
            Household ah = CbScopeHousehold(out known), oh = ol.Household;
            return CloudedCore.ForeignOwnedOut(true, ol != lot && !ol.IsWorldLot, oh != null && (oh == ah || !known));
        }

        // docs/370 §96: per-object detail for the object diff, numbers only (id, class ref, product key, tenth-unit position, parent / other owner lot, level).
        // Built at the save for every listed lot (its objects are gone by the reload compare), and on a lot whose check differs; never an equal lot at
        // the reload. The "<no script>" native entries of Odd follow as class-only keys.
        static List<CloudedCore.ObjRec> CbRecs(Lot lot, CbLotState s)
        {
            List<CloudedCore.ObjRec> l = new List<CloudedCore.ObjRec>(s.Ids.Count + 4);
            for (int i = 0; i < s.Ids.Count; i++)
            {
                CloudedCore.ObjRec r = new CloudedCore.ObjRec(); r.Id = s.Ids[i]; r.Class = i < s.Classes.Count ? s.Classes[i] : "";
                try
                {
                    GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(r.Id));
                    if (g != null)
                    {
                        ResourceKey rk = World.ObjectGetProductKey(g.ObjectId); r.HasKey = true; r.KT = rk.TypeId; r.KG = rk.GroupId; r.KI = rk.InstanceId;
                        Vector3 p = g.Position; r.HasPos = true; r.PX = (int)Math.Round(p.x * 10); r.PY = (int)Math.Round(p.y * 10); r.PZ = (int)Math.Round(p.z * 10);
                        r.Lv = g.Level;
                        Sims3.Gameplay.Interfaces.IGameObject par = g.Parent;
                        if (par != null) { r.OwnK = 1; r.OwnT = par.GetType().Name; r.OwnId = par.ObjectId.Value; }
                        else { Lot ol = g.GetOwnerLot(); if (ol != null && lot != null && ol != lot) { r.OwnK = 2; r.OwnId = ol.LotId; } }
                    }
                }
                catch (Exception) { }
                l.Add(r);
            }
            CloudedCore.AddNoScript(l, s.NoScript);   // §104 R3: every native-only key, not Odd's first 16
            return l;
        }

        // §96 caps: <= 20 differing lots logged per pass (0 = the save-vs-reload pass, 1 = page-in checks this world); the rest are counted
        const int kCbOdLots = 20;
        static readonly int[] sCbOdLogged = new int[2], sCbOdMore = new int[2];
        // b's records are built here, only for a lot that differs and is under the cap; none = the check fields that differ, for a lot with no object row
        static void CbObjDiff(Lot lot, ulong id, string via, List<CloudedCore.ObjRec> a, CbLotState b, string none)
        {
            int w = via == "pagein" ? 1 : 0;
            if (sCbOdLogged[w] >= kCbOdLots) { sCbOdMore[w]++; return; }
            sCbOdLogged[w]++;
            try
            {
                if (b.Recs == null) b.Recs = CbRecs(lot, b);
                foreach (string ln in CloudedCore.ObjDiff(id, via, a, b.Recs, 40, w == 1 ? "classcount" : "id", none)) CbDiag(ln);
            }
            catch (Exception x) { DiagLine("cloudedborn: objdiff lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }
        // one differing check field for the "objdiff ... none" line (now/mark), only when it differs; "-" while none does
        static string CbF(string acc, string name, string now, string mark, bool differs) { return differs ? (acc.Length > 0 ? acc + " " : "") + name + "=" + now + (mark != null ? "/" + mark : "") : acc; }
        static void CbObjDiffMore(int w)
        {
            if (sCbOdMore[w] > 0) CbDiag("cloudedborn: objdiff more-lots=" + sCbOdMore[w] + (w == 1 ? " via=pagein" : ""));
            sCbOdMore[w] = 0; if (w == 0) sCbOdLogged[0] = 0;
        }

        // each marked lot's classes (diag only: names what a differing page-in or round trip lacks); bounded by one world's marked
        // lots, kept for the session (the round trip after a reload reads them, docs/370 §35), cleared at the next mark
        static readonly Dictionary<ulong, List<string>> sCbMarkClasses = new Dictionary<ulong, List<string>>();
        static readonly Dictionary<ulong, List<ulong>> sCbMarkIds = new Dictionary<ulong, List<ulong>>();   // the same mark's ids (CbPageInTreeMerged)
        // §104 R3: each marked lot's native-only keys (all of them, effects excluded as R1 counts them), same lifetime as sCbMarkClasses
        static readonly Dictionary<ulong, List<string>> sCbMarkNoScript = new Dictionary<ulong, List<string>>();
        static readonly Dictionary<ulong, List<string>> sCbMarkLv = new Dictionary<ulong, List<string>>();   // the same with "@L<level>" (§37)
        // §99: the mark's Outside count (listed lot content in the global manager, not in the native count, §94); a pre-start page-in's
        // layer load puts those objects in the lot vector, so the check compares Count + Outside at both ends (absent: plain count)
        static readonly Dictionary<ulong, int> sCbMarkOut = new Dictionary<ulong, int>();

        static List<string> CbClasses(Lot lot)
        {
            List<string> names = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim) && !(g is PlumbBob)) names.Add(g.GetType().FullName);
            return names;
        }

        // script spawns kept on a born lot through its page-in (docs/370 §17), per lot for this world session (the check and the
        // round trip both leave them out, §22); bounded by the born lots, cleared at world load
        static readonly Dictionary<ulong, List<ObjectGuid>> sCbKept = new Dictionary<ulong, List<ObjectGuid>>();
        // docs/1000 §4 (docs/370 §219.1): one id ledger per born / re-clouded lot (roles W / S / N, aliases); cleared with the world
        static readonly Dictionary<ulong, CloudedCore.IdLedger> sCbLedger = new Dictionary<ulong, CloudedCore.IdLedger>();
        static CloudedCore.IdLedger CbLedger(ulong id) { CloudedCore.IdLedger l; if (!sCbLedger.TryGetValue(id, out l)) sCbLedger[id] = l = new CloudedCore.IdLedger(); return l; }
        static int CbLedgerN(ulong id) { CloudedCore.IdLedger l; return sCbLedger.TryGetValue(id, out l) ? l.Count(CloudedCore.kRoleN) : 0; }
        // this world's rows over a carried ledger (save snap after a reload); null when neither exists
        static CloudedCore.IdLedger CbLedgerOf(ulong id, CloudedCore.IdLedger carried)
        {
            CloudedCore.IdLedger l;
            if (!sCbLedger.TryGetValue(id, out l)) return carried;
            l.Under(carried);
            return l;
        }
        static readonly Dictionary<ulong, Dictionary<ObjectGuid, bool>> sCbReplayKept = new Dictionary<ulong, Dictionary<ObjectGuid, bool>>();   // §192 / §195: kept ids the tomb-treasure replay made (CbPairRemade); cleared with sCbKept
        // architecture objects (Stairs, Pool) the lot load's build managers made on a born lot before its page-in (docs/370 §31):
        // lot content, not spawns; the layer's copy at the same spot is dropped after the page-in. Bounded by the born lots.
        static readonly Dictionary<ulong, List<ObjectGuid>> sCbArch = new Dictionary<ulong, List<ObjectGuid>>();
        // docs/370 §41: by hook H1 REC (Stairs, Pool, Platform: the native build-manager helper kinds), not by class
        static bool CbArchObj(GameObject g) { return CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleRec); }

        // everything on the lot that is no EnsureLotObjects placeholder, pond or Sim: made by script after the load (WeatherStone)
        static List<GameObject> CbSpawns(Lot lot)
        {
            // docs/389 S3 row 19: one pass (three lot queries + List.Contains before). Same objects: an ensure object or pond of the
            // same query is exactly one whose hooks say so (CbEnsureObjects / CbPonds rules); those two only read, so the queries matched.
            List<GameObject> l = new List<GameObject>();
            bool keeps = (CloudedIc.Expect(Lo(lot.LotId), Hi(lot.LotId), 3) & CloudedCore.kFlagKeeps) != 0;   // §56.5: kept objects are lot content
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g is PlumbBob || g.HasBeenDestroyed) continue;   // PlumbBob: c1205b foreign lot (global singleton parked there)
                CloudedCore.HookResult h = CldHooksOf(g.GetType());
                bool kept = keeps && CloudedIc.IsKept(lot.LotId, g.ObjectId.Value);
                if (kept) PatchCounters()[6245]++;
                if (!CloudedCore.SpawnCandidate(CloudedCore.Has(h, CloudedCore.kRuleEnsure) || CloudedCore.Has(h, CloudedCore.kRuleEng), kept)) continue;
                l.Add(g);
            }
            return l;
        }

        // §56.5 assert (slot 6246, should stay 0): a kept object of the born keep load reached a spawn list or the kept-settle.
        // CbSpawns already holds them out, so a hit names a path that bypassed it; the object is left out of that list.
        static bool CbKeptIdAssert(ulong id, ObjectGuid o, string at)
        {
            if (!CloudedIc.IsKept(id, o.Value)) return false;
            PatchCounters()[6246]++;
            CbDiag("cloudedborn: keep-assert lot=0x" + id.ToString("X16") + " object=0x" + o.Value.ToString("X16") + " at=" + at + " (kept object taken for a spawn)");
            return true;
        }

        // docs/370 §219 (docs/413 §4, docs/1000 role W kept): the ids the native keep page-in found live (FindById at each off-list
        // record) are this row's kept originals. Built once per keep page-in from native's flat list; one dictionary per lot, reused.
        // shortcut: each id is one Expect call that scans native's list (O(n^2) over a row's kept ids, tens per lot); add a bulk icall if a row passes ~200
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sCbKeepLive = new Dictionary<ulong, Dictionary<ulong, bool>>();
        static Dictionary<ulong, bool> CbKeepLiveRead(ulong id)
        {
            long t0 = CbNowUs();
            Dictionary<ulong, bool> d;
            if (!sCbKeepLive.TryGetValue(id, out d)) sCbKeepLive[id] = d = new Dictionary<ulong, bool>();
            d.Clear();
            int n = (int)CloudedIc.Expect(Lo(id), Hi(id), 6);
            for (int i = 0; i < n; i++) d[CloudedIc.Expect(Lo(id), Hi(id), 0x100 + 2 * i) | (ulong)CloudedIc.Expect(Lo(id), Hi(id), 0x101 + 2 * i) << 32] = true;
            CbDiag("idledger: lot=0x" + id.ToString("X16") + " n=" + n + " us=" + (CbNowUs() - t0));
            return d;
        }
        // §209 / §219: rowFlags = the row's flags read before the page-in; on a §56 keep row the objects native found live at the
        // page-in are the row's kept originals (lot content), never kept spawns; exact in every session (no mark ids needed).
        // hidIds = the page-in's native-only ids (docs/1000 N rows); the kept spawns become S rows of the same ledger.
        // docs/370 §56.6: the door jigs the lot's rabbit holes own now, read per hole and door slot (RabbitHole.DeriveAndSetupDoors
        // makes one per slot at OnCreation / OnLoad; a combo piece's slots are on its proxy). A jig no hole owns stays a spawn.
        static Dictionary<ulong, bool> CbDoorJigs(ulong id)
        {
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return d;
            foreach (RabbitHole rh in lot.GetObjects<RabbitHole>())
            {
                RabbitHole px = rh == null || rh.HasBeenDestroyed ? null : rh.RabbitHoleProxy ?? rh;
                if (px == null || px.SlotToSlotInfo == null) continue;
                foreach (RabbitHole.SlotInfo si in px.SlotToSlotInfo.Values)
                    if (si.Footprint is Sims3.Gameplay.Abstracts.RabbitHoleDoorJig && !si.Footprint.HasBeenDestroyed) d[si.Footprint.ObjectId.Value] = true;
            }
            return d;
        }
        static void CbKeptNote(ulong id, List<GameObject> spKept, Dictionary<ulong, bool> hidIds, uint rowFlags, Dictionary<ulong, bool> live)
        {
            Dictionary<ulong, bool> jigs = CbDoorJigs(id);   // §56.6: EA remakes a hole's door jigs with new ids each load: lot content, as the mark counted them
            if (hidIds != null) foreach (ulong j in jigs.Keys) hidIds.Remove(j);
            spKept = spKept.FindAll(g => !jigs.ContainsKey(g.ObjectId.Value) && !CbKeptIdAssert(id, g.ObjectId, "note"));   // §56.5 identity first, then the §219 live-original split
            List<GameObject> spawns = new List<GameObject>();
            foreach (GameObject g in spKept) if (!CloudedCore.KeepLiveOriginal(rowFlags, live != null && live.ContainsKey(g.ObjectId.Value))) spawns.Add(g);
            if (spawns.Count < spKept.Count) CbDiag("cloudedborn: keep-row lot=0x" + id.ToString("X16") + " originals=" + (spKept.Count - spawns.Count) + " spawns=" + spawns.Count + " (lot content, not kept)");
            spKept = spawns;
            int hidden = hidIds != null ? hidIds.Count : 0;
            if (spKept.Count + hidden <= 0) return;
            List<ObjectGuid> keep = new List<ObjectGuid>();
            foreach (GameObject g in spKept) keep.Add(g.ObjectId);
            sCbKept[id] = keep;
            CloudedCore.IdLedger l = CbLedger(id);
            l.Drop(CloudedCore.kRoleN);
            if (hidIds != null) foreach (ulong h in hidIds.Keys) l.Set(h, CloudedCore.kRoleN);
            foreach (ObjectGuid o in keep) l.Set(o.Value, CloudedCore.kRoleS);
            sCbSumKept += keep.Count; sCbSumHidden += hidden;
            CbDiag("cloudedborn: kept lot=0x" + id.ToString("X16") + " spawns=" + keep.Count + " hidden=" + hidden + " classes " + CloudedCore.ClassList(CbClassesOf(spKept)));
        }

        // born-save rerun1 1208: a script spawn (WeatherStone) on a lot with no household, alone on it (native count = the non-arch
        // spawns): the Mark 5 hint lets the first page-in load beside it. The flagged-foreign row of a reload never reached
        // CbClearEnsure's hint. null = no hint (household or unknown, other objects, nothing on the lot)
        static List<GameObject> CbSpawnHint(ulong id)
        {
            Lot lot = LotManager.GetLot(id);
            if (lot == null || lot.Household != null) return null;
            List<GameObject> sp = new List<GameObject>();
            foreach (GameObject g in CbSpawns(lot)) if (!CbArchObj(g)) sp.Add(g);
            int hint = CloudedCore.KeptHint(sp.Count, CloudedIc.KeptOn(id), CloudedIc.LotCount(Lo(id), Hi(id)));   // §56.5: kept objects in the hint
            if (hint < 0) return null;
            CloudedIc.Mark(5, Lo(id), Hi(id), (uint)hint, 0, 0, 0);
            return sp;
        }

        static List<GameObject> CbPonds(Lot lot)
        {
            List<GameObject> l = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed && CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleEng)) l.Add(g);   // H1 ENG (LotPond)
            return l;
        }

        // the classes Lot.EnsureLotObjects creates when missing (docs/370 §13); the houseboat jig is left out (houseboat lots stay loaded)
        static List<GameObject> CbEnsureObjects(Lot lot)
        {
            List<GameObject> l = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
                if (g != null && CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleEnsure)) l.Add(g);   // H9 (docs/370 §41): the ensure interfaces + SeasonalLotMarker
            return l;
        }

        // native -7 (objects already on the born lot): when they are only EnsureLotObjects' placeholders on a lot with no household
        // and nobody uses them, destroy them and page in (the world file brings its own; EnsureLotObjects runs after). Terrain
        // ponds (LotPond) are lot content made outside the object layer: kept, and native told to load next to them (Mark 5). A destroy
        // that has not left the lot's native list yet keeps -7: the next try finds the lot empty. `lag` (docs/370 §58): 1 = the first
        // try saw fewer or more objects than the native list (script init pending), 2 = the placeholders were destroyed and are still
        // listed; CbPageIn retries those on a later frame without counting a failure (CloudedCore.SettleWait). 0 = a real refusal.
        // last: no later try follows (save-complete: the save writes the lot as it is now), so the §22 retry rule applies at once
        static int CbClearEnsure(ulong id, out int lag, bool last)
        {
            lag = 0;
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return -7;
            // household lots are never born; a move-in pages in first (CbLotHook), so a household here means that page-in failed and
            // the household now lives on a born lot (docs/370 §38 G10): never touched, logged once so a run shows it
            // NPC homes (VacantRow under unloaddesim) are born with a Household: they page in like a vacant home once the active
            // household is known (play flow: none yet; live: set). Unknown (still loading) stays -7 unlogged: the play flow / live retry pages it.
            // Edit Town, CAS, build mode and a town whose household is gone have none and never will by waiting: known (CbScopeHousehold).
            bool hhKnown;
            Household ah = CbScopeHousehold(out hhKnown);
            bool anySim = ah == null && !GameStates.IsPlayFlowState;
            if (lot.Household != null && !hhKnown) { lag = CloudedCore.kLagHousehold; return -7; }   // a wait, not a failure (no forced retry)
            // a half loaded lot: the rest of its own page comes in, also where the household lives by now
            bool half = sSgPartial.ContainsKey(id), hhLot = !CloudedCore.BornHouseholdPageIn(lot.Household != null, hhKnown, lot.Household == ah, lot == LotManager.ActiveLot);
            if (hhLot && !half) { if (!sCbHhBorn.ContainsKey(id)) { sCbHhBorn[id] = true; DiagLine("cloudedborn: household-born lot=0x" + id.ToString("X16") + " tries=" + (sCbFails.ContainsKey(id) ? sCbFails[id] : 0)); } return -7; }
            int n = CloudedIc.LotCount(Lo(id), Hi(id)), tries;
            sCbFails.TryGetValue(id, out tries);
            List<GameObject> e = CbEnsureObjects(lot), p = CbPonds(lot), sp = SgSpawns(id, CbSpawns(lot));
            if (half) e.RemoveAll(g => hhLot || SgOnPage(id, g.ObjectId.Value));   // the page's own (native skips them), and nothing of the household's lot is destroyed
            bool any = sSgLastTry == id;   // save guard's last try: a placeholder in use stays, and a destroyed one still listed is no reason to wait
            if (any) e.RemoveAll(g => CbInUse(g, anySim));
            int nk = CloudedCore.BesideKept(n, CloudedIc.KeptOn(id));   // §56.5: the lot's objects beside its kept ones (native count)
            if (!CloudedCore.KeepBeside(nk, e.Count, p.Count, sp.Count, tries > 0 || last))
            {
                // the first try may see a native object before its script init: only a refused retry is a real foreign lot (§22)
                if (tries == 0) lag = CloudedCore.kLagView;
                if (tries == 1) CbDiag("cloudedborn: foreign lot=0x" + id.ToString("X16") + " objects=" + n + " classes " + CloudedCore.ClassList(CbClasses(lot)));
                return -7;
            }
            int hidden = nk - e.Count - p.Count - sp.Count;   // native objects script does not see (retry only, §22): not layer content
            uint rowFlags = CloudedIc.Expect(Lo(id), Hi(id), 3);   // §209: read while the row is still listed
            foreach (GameObject g in e) if (CbInUse(g, anySim)) return -7;
            foreach (GameObject g in e) if (!g.HasBeenDestroyed) { CbDestroyGated(g); PatchCounters()[6012]++; }
            int stay = CloudedIc.LotCount(Lo(id), Hi(id));
            if (stay != n - e.Count && !any) { lag = CloudedCore.kLagDestroy; return -7; }
            // a half loaded lot's own objects can be among the ones just destroyed: their ids are loaded again, so the next tick first
            if (!any && RcDropPending(id)) { lag = CloudedCore.kLagDestroy; return -7; }
            // the terrain ponds stay (their pond ids tie them to the terrain); native loads the object layer next to exactly them,
            // and the check (vanilla count includes them) catches a layer that brought a second copy. Script spawns stay too (§17):
            // the check leaves them out, CbFinish re-places one the layer now overlaps and reads a twin of a layer class as differs.
            if (stay > 0) CloudedIc.Mark(5, Lo(id), Hi(id), (uint)stay, 0, 0, 0);
            List<ObjectGuid> arch = new List<ObjectGuid>();
            List<GameObject> spKept = new List<GameObject>(), spArch = new List<GameObject>();
            foreach (GameObject g in sp) if (CbArchObj(g)) { arch.Add(g.ObjectId); spArch.Add(g); } else spKept.Add(g);
            Dictionary<ulong, bool> hidIds = null;   // lever1c 1209: the hidden ones by id (CloudedCore.HiddenLeft), read before the layer loads
            if (hidden > 0 && !sSgPartial.ContainsKey(id))   // half loaded: its own page's objects, counted by the check
            {
                Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>(), ruled = new Dictionary<ulong, bool>();
                foreach (GameObject g in p) seen[g.ObjectId.Value] = true;
                foreach (GameObject g in sp) seen[g.ObjectId.Value] = true;
                int hn; ulong[] hv = CbLotIds(id, out hn);
                for (int i = 0; i < hn; i++)
                {
                    if (seen.ContainsKey(hv[i])) continue;
                    ObjectGuid o = new ObjectGuid(hv[i]);
                    uint kt = 0;
                    try { kt = World.ObjectGetProductKey(o).TypeId; } catch (Exception) { }
                    // the check's own rules for these (CbStateMk): effects leave as Fx, vector Sims through NativeLessSims
                    if (CloudedCore.NativeOnlyOut(kt) || (Simulator.GetProxy(o) != null && GameObject.GetObject<Sim>(o) != null)) ruled[hv[i]] = true;
                }
                hidIds = CloudedCore.HiddenIds(hv, hn, seen, ruled);   // docs/1000 N rows (exact ids; the count above only gates the read)
            }
            SgBesideNote(id);
            TsBefore(id);   // again: the placeholders are gone, and what stays may have moved since the refused try
            SgRepairSwitch(id);
            sCbKeepLive.Remove(id);   // an earlier page-in's keep row: this one reads its own
            int rc = CloudedIc.PageIn(Lo(id), Hi(id));
            try
            {
            if (rc == 0 || rc == -21)
            {
                // docs/370 §219: on a keep row the ids native found live at this page-in are kept originals (lot content), not hidden spawns
                Dictionary<ulong, bool> live = (rowFlags & CloudedCore.kFlagKeeps) != 0 ? CbKeepLiveRead(id) : null;
                if (live != null) { CloudedCore.IdLedger lw = CbLedger(id); foreach (ulong v in live.Keys) lw.Set(v, CloudedCore.kRoleW); }   // docs/1000 W rows: the keep row's live originals
                if (live != null && hidIds != null)
                {
                    int was = hidIds.Count;
                    foreach (ulong v in new List<ulong>(hidIds.Keys)) if (CloudedCore.KeepLiveOriginal(rowFlags, live.ContainsKey(v))) hidIds.Remove(v);
                    if (hidIds.Count < was) CbDiag("cloudedborn: keep-row lot=0x" + id.ToString("X16") + " hidden-originals=" + (was - hidIds.Count) + " hidden=" + hidIds.Count + " (lot content, not kept)");
                }
                CbKeptNote(id, spKept, hidIds, rowFlags, live);
            }
            if ((rc == 0 || rc == -21) && arch.Count > 0)
            {
                sCbArch[id] = arch;
                CbDiag("cloudedborn: arch lot=0x" + id.ToString("X16") + " objects=" + arch.Count + " classes " + CloudedCore.ClassList(CbClassesOf(spArch)));
            }
            }
            catch (Exception x) { rc = CloudedSaveGuardCore.Thrown(rc, false); SgThrew(id, "page-in notes rc=" + rc, x); }   // loaded, so not the caller's -7
            return rc;
        }

        // a script spawn placed on a born lot after its page-in but before its check (sv-smoke c1205c13 0x7D6F0014C9E07310: the
        // §63 stone path pages the drawn lot in, then places the stone on it; the check frames later read it as extra): kept like
        // one that was there before the page-in (§17), so check and round trip leave it out. Pending checks only (a finished
        // lot is plain world content, as in vanilla).
        static void CbKeepLate(GameObject g)
        {
            if (g == null || g.HasBeenDestroyed || g.LotCurrent == null) return;
            CbKeepLate(g, g.LotCurrent.LotId, false);
        }
        // §170: by lot id (a just-parented roll object may not have its LotCurrent yet); atCheck = called by the lot's own CbFinish
        // (its check already left sCbChecks), else only while the lot's check is queued (a finished lot keeps it as content, vanilla)
        static bool CbKeepLate(GameObject g, ulong id, bool atCheck, bool replay)
        {
            if (!CbKeepLate(g, id, atCheck)) return false;
            if (replay) { Dictionary<ObjectGuid, bool> rk; if (!sCbReplayKept.TryGetValue(id, out rk)) sCbReplayKept[id] = rk = new Dictionary<ObjectGuid, bool>(); rk[g.ObjectId] = true; }
            return true;
        }
        static bool CbKeepLate(GameObject g, ulong id, bool atCheck)
        {
            if (g == null || g.HasBeenDestroyed) return false;
            if (CbKeptIdAssert(id, g.ObjectId, "late")) return false;   // §56.5: a kept object is lot content, never a late spawn
            if (!atCheck && !sCbChecks.Exists(c => c.Id == id)) return false;
            List<ObjectGuid> keep;
            if (!sCbKept.TryGetValue(id, out keep)) sCbKept[id] = keep = new List<ObjectGuid>();
            if (keep.Contains(g.ObjectId)) return true;
            keep.Add(g.ObjectId);
            sCbSumKept++;
            CbLedger(id).Set(g.ObjectId.Value, CloudedCore.kRoleS);
            CbDiag("cloudedborn: kept lot=0x" + id.ToString("X16") + " spawns=" + keep.Count + " hidden=" + CbLedgerN(id) + " classes " + CloudedCore.ClassList(CbClassesOf(new List<GameObject> { g })) + (atCheck ? " check" : " late"));
            return true;
        }

        static List<string> CbClassesOf(List<GameObject> objs)
        {
            List<string> names = new List<string>();
            foreach (GameObject g in objs) names.Add(g.GetType().FullName);
            return names;
        }

        // after a page-in: the kept spawns were placed on an empty lot, so one the layer now overlaps is moved to the nearest
        // spot EA's FindGoodLocation accepts (its SamePosition pass tests the current spot first, so a free one stays put); a
        // spawn in use, slotted, a vehicle or no longer in the world is left. Returns the twins (docs/1000 spot rule, CbSpotTwins).
        // lotClasses: unused since §219.2; the call stays as the stone-pin lane's CbPageInStonePaired feeds it (merge by hand)
        static int CbSettleKept(Lot lot, ulong id, List<string> lotClasses, List<ulong> lotIds)
        {
            List<ObjectGuid> keep;
            if (!sCbKept.TryGetValue(id, out keep)) return 0;   // the entry stays: the round trip leaves the spawns out too (§22)
            List<GameObject> objs = new List<GameObject>();
            foreach (ObjectGuid o in keep) { GameObject g = GameObject.GetObject<GameObject>(o); if (g != null && !g.HasBeenDestroyed && !CbKeptIdAssert(id, o, "settle")) objs.Add(g); }
            int moved = 0, stuck = 0;
            foreach (GameObject g in objs)
            {
                // a vehicle may be a household's car: never moved (household untouched)
                // a rabbit hole's door jig stays at the door slot EA put it on (§56.6)
                if (g.Parent != null || !g.InWorld || g is Sims3.Gameplay.Abstracts.RabbitHoleDoorJig || g is Sims3.Gameplay.Objects.Vehicles.IOwnableVehicle || (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0)) continue;
                try
                {
                    Vector3 pos = g.Position, fwd = g.ForwardVector, was = pos;
                    if (!GlobalFunctions.FindGoodLocationNearby(g, new ObjectGuid[] { g.ObjectId }, ref pos, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.All, FindGoodLocationBooleans.None)) { stuck++; continue; }
                    if ((pos - was).Length() > 0.05f) { g.SetPosition(pos); g.SetForward(fwd); moved++; }
                }
                catch (Exception) { stuck++; }
            }
            int twins = lot != null ? CbSpotTwins(id, objs, lotIds) : 0;   // docs/1000 §4 one spot rule for every kept spawn (§17 class rule, §192 replay rule gone)
            sCbSumTwins += twins;
            if (moved + stuck + twins > 0)
                CbDiag("cloudedborn: kept-settle lot=0x" + id.ToString("X16") + " moved=" + moved + " stuck=" + stuck + " twins=" + twins);
            return twins;
        }

        // docs/1000 §4 twin rule on the kept spawns (S rows) against the lot (CloudedCore.SpotTwins); a lot object is read (key, level,
        // spot) only when its key is a kept key. A pair is an alias in the ledger (the layer id -> the kept spawn), diag only: the
        // check still reads differs (fails closed), nothing is destroyed here. Once per page-in, flat arrays.
        static int CbSpotTwins(ulong id, List<GameObject> kept, List<ulong> lotIds)
        {
            ulong[] pair = new ulong[kept.Count];
            int twins = CbSpotPair(kept, lotIds, pair);
            if (twins > 0) { CloudedCore.IdLedger led = CbLedger(id); for (int i = 0; i < kept.Count; i++) if (pair[i] != 0) led.Alias[pair[i]] = kept[i].ObjectId.Value; }
            return twins;
        }
        // pair[i] = the lot id kept[i] pairs with by the docs/1000 spot rule (key, level, spot), 0 none
        static int CbSpotPair(List<GameObject> kept, List<ulong> lotIds, ulong[] pair)
        {
            int n = kept.Count;
            if (n == 0) return 0;
            ulong[] sI = new ulong[n]; string[] sK = new string[n]; int[] sL = new int[n]; float[][] sP = new float[n][];
            Dictionary<string, bool> want = new Dictionary<string, bool>();
            for (int i = 0; i < n; i++) { GameObject g = kept[i]; sI[i] = g.ObjectId.Value; sK[i] = CbKeyOf(sI[i]); sL[i] = g.Level; Vector3 p = g.Position; sP[i] = new float[] { p.x, p.y, p.z }; if (sK[i] != null) want[sK[i]] = true; }
            int m = lotIds.Count;
            ulong[] lI = lotIds.ToArray(); string[] lK = new string[m]; int[] lL = new int[m]; float[][] lP = new float[m][];
            for (int j = 0; j < m; j++)
            {
                lK[j] = CbKeyOf(lI[j]);
                if (lK[j] == null || !want.ContainsKey(lK[j])) continue;
                GameObject l = null;
                try { l = GameObject.GetObject<GameObject>(new ObjectGuid(lI[j])); } catch (Exception) { }
                if (l != null && !l.HasBeenDestroyed) { lL[j] = l.Level; Vector3 p = l.Position; lP[j] = new float[] { p.x, p.y, p.z }; }
            }
            return CloudedCore.SpotTwins(sI, sK, sL, sP, lI, lK, lL, lP, pair);
        }

        // docs/370 §219.9: a keep-row twin EA's tail kept (France Alexis's Relics 0xB128002B8215A170: original 0x6C11002BB3E7A250 live,
        // its twin `tail=kept`, `differs .. extra DoorDoubleAsianGardenArch2x1`). The §219.2 spot rule on the row's live W originals:
        // a lot object that is no W row with the original's key, level and spot is the twin and is destroyed; the original stays.
        // Community keep rows only: a lot with a household, or of unknown scope (null), is never touched; a twin in use is left.
        static int sCbKeepTwinDrops;
        static void CbDropKeepTwins(Lot lot, ulong id, List<ObjectGuid> dropped)
        {
            Dictionary<ulong, bool> live;
            if (lot == null || lot.Household != null || !sCbKeepLive.TryGetValue(id, out live) || live.Count == 0) return;
            List<GameObject> w = new List<GameObject>();
            foreach (ulong o in live.Keys)
            {
                GameObject g = null;
                try { g = GameObject.GetObject<GameObject>(new ObjectGuid(o)); } catch (Exception) { }
                if (g != null && !g.HasBeenDestroyed && g.LotCurrent == lot) w.Add(g);
            }
            if (w.Count == 0) return;
            List<ulong> lotIds = new List<ulong>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed) lotIds.Add(g.ObjectId.Value);
            ulong[] pair = new ulong[w.Count];
            if (CbSpotPair(w, lotIds, pair) == 0) return;
            for (int i = 0; i < w.Count; i++)
            {
                if (pair[i] == 0) continue;
                GameObject tw = null;
                try { tw = GameObject.GetObject<GameObject>(new ObjectGuid(pair[i])); } catch (Exception) { }
                if (tw == null || tw.HasBeenDestroyed || (tw.ActorsUsingMe != null && tw.ActorsUsingMe.Count > 0)) continue;
                // the spot rule is loose: a copy that is held or holds things stays (a double at worst, never a lost object)
                if (tw.InInventory || (tw.Inventory != null && !tw.Inventory.IsEmpty)) continue;
                try { CbDestroyGated(tw); } catch (Exception) { continue; }
                sCiTwinDropped[pair[i]] = true;   // CiResPageIn: holders keep the original, never the destroyed copy
                dropped.Add(tw.ObjectId); sCbKeepTwinDrops++;
                CbDiag("cloudedborn: keep-twin drop lot=0x" + id.ToString("X16") + " kept=0x" + w[i].ObjectId.Value.ToString("X16") + " dropped=0x" + pair[i].ToString("X16") + " class " + tw.GetType().Name + " n=" + sCbKeepTwinDrops);
            }
        }
        static string CbKeyOf(ulong o) { try { return World.ObjectGetProductKey(new ObjectGuid(o)).ToString(); } catch (Exception) { return null; } }

        static int CbHoldAge(CbCheck k) { return CloudedSlicedCore.HoldAge(k.Passes, sCbStep - k.Step, k.PreStart || RcIsOut(k.Id)); }

        static int sHoldBits = -1;
        // [Clouded] UnboundHoldSteps through UserDiag op 7 (compaction.cpp), asked once; no answer = 60
        static int CbHoldCeiling(Lot lot)
        {
            if (sHoldBits < 0)
            {
                int bits = 0;
                try { for (int b = 0; b <= 12; b++) if (DiagSend(7, 0x20200u + (uint)b)) bits |= 1 << b; } catch (Exception) { bits = 0; }
                sHoldBits = bits;
                DiagLine("clouded: unbound-hold steps=" + CloudedCore.HoldCeiling(bits, true) + ((bits & 0x1000) == 0 ? " (no native answer, default)" : " (ini)"));
            }
            bool known;
            Household act = CbScopeHousehold(out known);
            return CloudedCore.HoldCeiling(sHoldBits, CloudedCore.BornHouseholdPageIn(lot.Household != null, known, lot.Household == act, lot == LotManager.ActiveLot));
        }

        // one line per check at its first replay, however the hold ended (ready, ceiling, a save, a re-cloud); lastbound -1 = no look saw the count drop
        static void CbHoldEnd(Lot lot, ulong id)
        {
            foreach (CbCheck k in sCbChecks)
            {
                if (k.Id != id || k.HoldLogged) continue;
                k.HoldLogged = true;
                int n, unbound = 0; string keys = "";
                foreach (ulong o in CbLotIds(id, out n))
                    if (CbEnsureNoScript(o) && unbound++ < 5) keys += (keys.Length == 0 ? "" : ",") + (CbKeyOf(o) ?? "?");
                DiagLine("clouded: hold end lot=0x" + id.ToString("X16") + " age=" + CbHoldAge(k) + " lastbound=" + k.LastBound + " unbound=" + unbound + " ceiling=" + CbHoldCeiling(lot) + " keys=" + keys);
                // a longer hold must not use up the waits after the replay (they count Passes)
                if (k.Passes > CloudedCore.kCheckMaxPasses) k.Passes = CloudedCore.kCheckMaxPasses;
            }
        }

        // docs/370 §31: for each architecture object that was on the born lot before its page-in (the build managers' own,
        // [inferred] the instance their records point to), the layer's copy of the same class at the same spot is destroyed, so the
        // lot holds one, as vanilla does. An unpaired layer copy stays (count + 1: the check reads differs, fails closed). Born lots
        // only; a lot a household moved into after its page-in included (§38 G9); one in use is left (differs).
        static List<ObjectGuid> CbDropArchTwins(Lot lot, ulong id)
        {
            SgReplayUnbound(lot, id);   // every replay starts here
            CbHoldEnd(lot, id);
            List<ObjectGuid> dropped = new List<ObjectGuid>(), ids;
            // a household that moved in after the page-in (Lot.MoveIn pre-hook pages in, the drop comes frames later) still gets the
            // drop: the layer copy is an extra object vanilla never has (docs/370 §38 G9); a copy in use stays (busy, differs)
            // §41.11: which pairing ran. defer = the native gates were written (Expect(id, 4) top bit) and the lot had no pre-existing
            // helper, so each record adopted its layer copy by id; position = pre-existing helpers paired by class + spot (fallback)
            uint bits = 0; try { bits = CloudedIc.Expect(Lo(id), Hi(id), 4); } catch (Exception) { }
            if (!sCbKeepLive.ContainsKey(id)) CiDropCollisionTwins(lot, id, dropped);   // §211 plain rows only; keep rows: §219 live-id rule never re-creates a live id
            else CbDropKeepTwins(lot, id, dropped);   // §219.9: a twin EA's tail kept
            if (!sCbArch.TryGetValue(id, out ids))
            {
                CbDiag("cloudedborn: pairing lot=0x" + id.ToString("X16") + " path=" + ((bits & 0x80000000u) != 0 ? "defer" : "none") + " defer=0x" + (bits & 0x7FFFFFFFu).ToString("X"));
                return dropped;
            }
            CbDiag("cloudedborn: pairing lot=0x" + id.ToString("X16") + " path=position defer=0x" + (bits & 0x7FFFFFFFu).ToString("X") + " gates=" + ((bits & 0x80000000u) != 0 ? 1 : 0));
            List<GameObject> arch = new List<GameObject>(), layer = new List<GameObject>();
            foreach (ObjectGuid o in ids) { GameObject g = GameObject.GetObject<GameObject>(o); if (g != null && !g.HasBeenDestroyed) arch.Add(g); }
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed && CbArchObj(g) && !ids.Contains(g.ObjectId)) layer.Add(g);
            string[] ac = new string[arch.Count], lc = new string[layer.Count];
            float[] ap = new float[3 * arch.Count], lp = new float[3 * layer.Count];
            int[] al = new int[arch.Count], ll = new int[layer.Count];
            for (int j = 0; j < arch.Count; j++) { GameObject g = arch[j]; Vector3 v = g.Position; ac[j] = g.GetType().FullName; ap[3 * j] = v.x; ap[3 * j + 1] = v.y; ap[3 * j + 2] = v.z; al[j] = g.Level; }
            for (int i = 0; i < layer.Count; i++) { GameObject g = layer[i]; Vector3 v = g.Position; lc[i] = g.GetType().FullName; lp[3 * i] = v.x; lp[3 * i + 1] = v.y; lp[3 * i + 2] = v.z; ll[i] = g.Level; }
            int[] pair = CloudedCore.ArchTwins(ac, ap, al, lc, lp, ll);
            int busy = 0, rekeyed = 0, wbdKept = 0;
            List<string> unpaired = new List<string>();   // diag (§35): which layer copies found no pre-existing twin
            for (int i = 0; i < layer.Count; i++)
            {
                if (pair[i] < 0) { unpaired.Add(lc[i] + "@L" + ll[i]); continue; }
                GameObject g = layer[i];
                if (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0) { busy++; continue; }
                // §38 G1: the layer copy's world-builder data (keyed by its world-file id) moves to the kept twin first
                int rk = CbRekeyWbd(lot, g.ObjectId, arch[pair[i]].ObjectId);
                if (rk < 0) { wbdKept++; continue; }
                rekeyed += rk;
                dropped.Add(g.ObjectId);
                try { CbDestroyGated(g); } catch (Exception) { }
            }
            sCbSumUnpaired += unpaired.Count;
            CbDiag("cloudedborn: arch-twins lot=0x" + id.ToString("X16") + " arch=" + arch.Count + " layer=" + layer.Count + " dropped=" + dropped.Count + " busy=" + busy
                + " wbd=" + rekeyed + (wbdKept > 0 ? " wbdkept=" + wbdKept : "") + (unpaired.Count > 0 ? " unpaired " + CloudedCore.ClassList(unpaired) : ""));
            return dropped;
        }

        static int CbStillOnLot(Lot lot, List<ObjectGuid> ids)
        {
            if (ids == null || ids.Count == 0) return 0;
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && ids.Contains(g.ObjectId)) n++;
            return n;
        }

        // docs/389 S2: every id of a lot's native vector (LotCount entries, an unreadable one 0, as LotObject) in one icall (ic version
        // >= 8); an older ts3native, or a count that moved between the two calls, reads per index as before. n = LotCount's answer.
        // Callers read the snapshot where nothing in their loop adds to or removes from the lot (CbStateMk, FpPageIn's census, RcFxOnList).
        static ulong[] CbLotIds(ulong id, out int n)
        {
            n = CloudedIc.LotCount(Lo(id), Hi(id));
            ulong[] a = new ulong[n > 0 ? n : 0];
            if (n <= 0) return a;
            if (CloudedIc.IcV8() && CloudedIc.LotObjects(Lo(id), Hi(id), a) == n) { CxAdd("lotids", n, 0, 2, 0); return a; }
            for (int i = 0; i < n; i++) a[i] = CloudedIc.LotObject(Lo(id), Hi(id), i);
            CxAdd("lotids", n, 0, n + 1, 0);
            return a;
        }

        static uint CbWorth(ulong id) { try { return (uint)World.GetLotWorth(id); } catch (Exception) { return 0; } }

        // docs/389 N1: one icall (native IndexOf, the same first-row answer) instead of Count + one Id per row; clouding off
        // (CbLive no) answers -1 with no icall, as the loop did; an older ts3native (ic version < 8) keeps the loop
        static int CbIndex(ulong id)
        {
            if (!CbLive()) return -1;
            if (CloudedIc.IcV8()) return CloudedIc.IndexOf(Lo(id), Hi(id));
            int n = CloudedIc.Count();
            for (int i = 0; i < n; i++) if (CloudedIc.Id(i) == id) return i;
            return -1;
        }

        // docs/370 §89: a lot whose page-in check is still queued (CbRunChecks has not run CbFinish: arch twins, replay, reload-in)
        // is not judged yet; the round trip, the id check and the re-cloud status count it pending (c13 rerun2 read its row early)
        static bool CbNotDone(ulong id) { return CbIndex(id) >= 0 || sCbChecks.Exists(c => c.Id == id); }

        // P6 Mailbox pin lift: the world-start prune EA's Mailbox.OnPostWorldLoad runs on every mailbox, for the mailboxes of a
        // lot paged in after it (destroyed or invalid objects leave the invisible list)
        static void CbMailboxFixup(Lot lot)
        {
            foreach (Mailbox m in lot.GetObjects<Mailbox>())
                if (m != null && m.InvisibleObjectList != null)
                    m.InvisibleObjectList.RemoveAll(delegate(Sims3.Gameplay.Interfaces.IGameObject o) { return o == null || o.HasBeenDestroyed || !Sims3.SimIFace.Objects.IsValid(o.ObjectId); });
        }

        // a paged-in lot waiting for its check (docs/370 §14): the lot load binds the objects' script proxies, but their init
        // (ScriptProxy.PostLoad: OnLoad, PlaceObjectOnLot, OnStartup) runs in the host's next simulate pass, so until then lot
        // queries see none of them. rerun6: census 811c9dc5 (empty class list) on every page-in, and EnsureLotObjects in the
        // same call found no mailbox / trash can and created a second pair (objects=4 vanilla=2).
        static bool sCbWorldStarted;   // docs/370 §146: EA's WorldBuilderData.StartupComplete ran in this world load
        static bool sCbWbHooked;       // §146: the StartupComplete hook went in (else sCbWorldStarted never turns true)
        class CbCheck { public long Turn, Step = sCbStep; public bool Defer, Older; public int RowLost, RowExtra, Unbound; public ulong Id; public int Rc, Passes, WbdLeft, Held, LateLooks; public long HeldT0; public uint N, C, W, Flags; public string Why; public double Ms; public bool Replayed, Replaying, PreStart, Parked; public int ReplayFail; public List<ObjectGuid> Dropped; public int HoldNs = -1, LastBound = -1; public bool HoldLogged; public PcRec Pc; public Dictionary<ObjectGuid, bool> WbdPre; public Dictionary<ulong, bool> SitPre; }
        static readonly List<CbCheck> sCbChecks = new List<CbCheck>();
        static long sCbTurn, sCbStep;
        // docs/370 §41.11: world-builder data objects first seen while a page-in waits for its replay (ours: vanilla destroyed them at
        // world start) and ones already in the world when a page-in starts with none pending (foreign: never swept)
        static readonly Dictionary<ObjectGuid, bool> sCbWbdOurs = new Dictionary<ObjectGuid, bool>(), sCbWbdForeign = new Dictionary<ObjectGuid, bool>();
        // §167: a born lot found holding household Sims / owned objects (or unknown) fails the census: logged once per lot, counted
        static readonly Dictionary<ulong, bool> sCbHeldBorn = new Dictionary<ulong, bool>();
        static void CbHeldBorn(ulong id, int r)
        {
            if (sCbHeldBorn.ContainsKey(id)) return;
            sCbHeldBorn[id] = true;
            DiagLine("cloudedborn: household-held-born lot=0x" + id.ToString("X16") + " why=" + CloudedCore.Name(r));
        }
        static readonly Dictionary<ulong, bool> sCbHhBorn = new Dictionary<ulong, bool>();   // §38 G10: household-born lots already logged
        // docs/370 §168: data objects in the world when a sliced page-in started (taken by its CbPageIn), and §141 re-cloud keeps
        static readonly Dictionary<ulong, Dictionary<ObjectGuid, bool>> sCbWbdPreAt = new Dictionary<ulong, Dictionary<ObjectGuid, bool>>();
        static readonly Dictionary<ObjectGuid, bool> sCbWbdKept = new Dictionary<ObjectGuid, bool>();
        static Dictionary<ObjectGuid, bool> CbWbdIds()
        {
            Dictionary<ObjectGuid, bool> r = new Dictionary<ObjectGuid, bool>();
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
                if (o != null) r[o.ObjectId] = true;
            return r;
        }

        // page one born lot in and queue its check against the mark. True when the lot is in (or was not born).
        static bool CbPageIn(ulong id, string why)
        {
            // docs/370 §114: a sliced drop in progress ends before its lot pages in (not counted as ours). The page-in waits
            // RecloudCore.kFlushSettleUs: loaded in the flush's own call it gave 0 objects (rc -21, row kept, left=1), the next scan 694, so
            // one lot got two checks and census=differs (spawngate-repro-sv-1207, SV Central Park). false = not in yet, no backoff.
            // docs/405 §3: inside EA's native lot / object event the page-in (and every flush it starts) waits for CbStep; a lot that is not
            // born and not mid-drop has nothing to flush: it answers as before (true), without finishing another lot's sliced page-in here
            if (sSaveBarrier && sSgFailIn) { DiagLine("save-guard: page-in refused by the harness lot=0x" + id.ToString("X16") + " why=" + why); return false; }   // test only
            if (sKoLot != 0 && id == sKoLot) { DiagLine("save-guard: page-in refused by keepout lot=0x" + id.ToString("X16") + " why=" + why); return false; }   // test only
            bool nev = NevDefers();
            if (nev && ((CbCount() > 0 && CbIndex(id) >= 0) || RcSlicing(id) || sSpiFlight == id) && NevDeferPageIn(id, why)) return false;
            bool nested = !nev && !SpiBeforeSync(id);   // docs/384: a sliced page-in in flight finishes first (one stream at a time)
            if (nested)   // asked for from inside another load: never a second one on the same buffers, CbStep runs it next
            {
                if (CbCount() <= 0 || CbIndex(id) < 0) return true;
                if (sCbAfterFlush.Defer(id, why)) DiagLine("cloudedborn: pagein-nested lot=0x" + id.ToString("X16") + " why=" + why + " waits for lot=0x" + (sCbNow != 0 ? sCbNow : sSpiFlight).ToString("X16"));
                return false;
            }
            int spiRc; double spiMs;
            bool spi = SpiTakeDone(id, out spiRc, out spiMs);   // its native part ran in slices: the rc, no second call
            bool flushed = false;
            if (!spi && !RecloudCore.PageInAfterFlush(flushed = RcSliceFlush(id, "pagein " + why), RcSinceFlushUs(id)))
            {
                int ph = RcPendHandles(id);
                if (sCbAfterFlush.Defer(id, why)) { DiagLine("cloudedborn: pagein-after-flush lot=0x" + id.ToString("X16") + " why=" + why + " deferred cause=" + RecloudCore.DeferCause(ph, flushed || RecloudCore.SinceFlushUs(id, sRcFlushedAt, CbNowUs()) < RecloudCore.kFlushSettleUs) + " handles=" + ph); }
                return false;
            }
            if (CbCount() <= 0 || CbIndex(id) < 0) { sCbAfterFlush.Done(id); SpiCancel(id); return true; }   // already whole: a queued entry is stale
            if (!spi && CslKeepLoaded(id, why)) return true;   // sec. 233: its saved objects are in and no reader is left: a load would be a second copy
            if (!spi && (SgHold(id) || SgWait(id))) { SpiCancel(id); return false; }   // save guard: a second load would double what is in
            int hbU = sHbPaging ? 0 : HbUnitBorn(id);
            if (hbU > 0) return HbPageUnit(id, hbU, why);   // docs/370 §44: a unit pages in whole, port lot first
            long t0 = CbNowUs();
            if (sSaveBarrier) try { SbPagedNote(id, why); SmmCost(id, why); } catch (Exception x) { SgThrew(id, "save note", x); }   // report lines only
            CbCheck k = new CbCheck();
            k.Id = id; k.Why = why;
            // §168: the origin record for CbWbdLateKill (sliced: taken at its start; missing = origin unknown, the strict count rule)
            if (spi) { if (sCbWbdPreAt.TryGetValue(id, out k.WbdPre)) sCbWbdPreAt.Remove(id); }
            else try { k.WbdPre = CbWbdIds(); } catch (Exception) { k.WbdPre = null; }
            if (spi) { if (sCbSitPreAt.TryGetValue(id, out k.SitPre)) sCbSitPreAt.Remove(id); }   // docs/handoff/gapa2-protest-lights2-1219: the protest's props at check start
            else k.SitPre = CbSitOwned(LotManager.GetLot(id));
            k.N = CloudedIc.Expect(Lo(id), Hi(id), 0); k.C = CloudedIc.Expect(Lo(id), Hi(id), 1); CbEnsureFromRow(id, CloudedIc.Expect(Lo(id), Hi(id), 5));
            k.W = CloudedIc.Expect(Lo(id), Hi(id), 2); k.Flags = CloudedIc.Expect(Lo(id), Hi(id), 3); k.Defer = CslDeferred(id);
            bool blind = !spi && k.Defer && sCslReader == null;   // before the load: the last page-in drops the reader
            int rc = -40, lag = 0;
            bool judged = false;   // SgLoaded gave its verdict: until then a throw never leaves the lot as loaded
            if (!spi && sCbChecks.TrueForAll(c => c.Replayed)) CbWbdNote(sCbWbdForeign, sCbWbdOurs);   // sliced: noted at its start
            sCdOwn++;   // §49: objects the page-in and its script init make are ours
            sCbNow = id;
            try
            {
                bool csl = !spi && CslDeferred(id);   // docs/370 §10.2: a save-load deferred row binds against the held reader (never sliced: SpiWantLot)
                if (csl && sCslReader == null) DiagLine("cloudedsaveload: ERROR deferred page-in without its reader lot=0x" + id.ToString("X16") + " why=" + why + " (its saved scripts cannot bind)");   // sec. 233: detection only
                if (csl) CslT0Note(id);   // docs/418 §4.1: its catch-up and day replay count from the save clock
                if (spi) rc = spiRc;
                else RcBeforePageIn(id);   // re-cloud: token counters start fresh, page rows counted
                CslBefore(csl);
                try
                {
                    List<GameObject> hint = spi || sSgPartial.ContainsKey(id) ? null : CbSpawnHint(id);   // half loaded: what is there is no spawn (SgSpawns)
                    if (!spi) SgRepairSwitch(id);
                    int pre = !spi && k.Defer ? CloudedIc.LotCount(Lo(id), Hi(id)) : -1;   // what stands on a deferred lot before its load (SgRowExtra)
                    sCbKeepLive.Remove(id);
                    if (!spi) rc = CloudedIc.PageIn(Lo(id), Hi(id));
                    if (!spi && k.Defer && rc == -21) k.RowExtra = SgRowExtra(id, pre);   // right after native's own count, before the post-loads
                    if (rc == -7) rc = CbClearEnsure(id, out lag, why == "savecomplete");   // its second native page-in binds too
                    else if (hint != null && (rc == 0 || rc == -21)) CbKeptNote(id, hint, null, k.Flags, (k.Flags & CloudedCore.kFlagKeeps) != 0 ? CbKeepLiveRead(id) : null);
                    else if (spi && (k.Flags & CloudedCore.kFlagKeeps) != 0 && (rc == 0 || rc == -21))   // docs/370 §219.4: a sliced keep page-in reads the live ids too (W rows as CbClearEnsure does)
                    {
                        CloudedCore.IdLedger lw = CbLedger(id);
                        foreach (ulong v in CbKeepLiveRead(id).Keys) lw.Set(v, CloudedCore.kRoleW);
                    }
                }
                finally { CslAfter(csl); }   // the bound objects post-load, the load statics parked again
                rc = SgLoaded(k, rc, spi); judged = true;   // fewer objects than the page holds: not in, the row and its page stay
                // docs/370 §64.5: held world-file script state bound as the world load would (kCloudedBornScriptState). -21 is a lot that is
                // in (count differs before script init) with its pairs recorded: §64.6, most born page-ins are -21 and were never bound
                if (rc == 0 || rc == -21) BsBind(id);
                RcLot rcl;   // §142 diag: VisualEffect fields as the page left them, before script init (OnStartup)
                if ((rc == 0 || rc == -21) && sRcLots.TryGetValue(id, out rcl)) try { RcFxDiag(id, rcl.Refs, "pre"); } catch (Exception x) { DiagLine("recloud fx-diag lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            }
            catch (Exception x) { rc = CloudedSaveGuardCore.Thrown(rc, judged); SgThrew(id, "page-in judged=" + (judged ? 1 : 0) + " rc=" + rc, x); }
            // native's census field is not the check any more (that comes after init): the managed pagein line is the result
            finally { sCdOwn--; sCbNow = 0; CloudedIc.Done(Lo(id), Hi(id), rc, 1); }
            try { CslAfterDone(); } catch (Exception x) { SgThrew(id, "saveload end", x); }   // the row may have ended: the check below must be queued
            // loaded 0 objects: native kept the row, so the lot is still out (this used to count as in and queue a check)
            if (rc == -21 && !sSgOff && CbIndex(id) >= 0) rc = -22;
            SgPageInEnd(k, rc);
            LrPageInEnd(id, rc, CloudedIc.LotCount(Lo(id), Hi(id)));
            try { CslBlindIn(id, blind, rc); } catch (Exception x) { SgThrew(id, "blind page-in", x); }   // sec. 233
            k.Rc = rc; k.Ms = spi ? spiMs : (CbNowUs() - t0) / 1000.0;
            // -21 = native's count right after the load, before script init and EnsureLotObjects: the lot is in, the check decides
            int[] st;
            sCbSettle.TryGetValue(id, out st);
            if (rc == 0 || rc == -21)
            {
                try   // the row has ended: whatever throws here, the check is queued below
                {
                int ff;
                if (st != null) DiagLine("cloudedborn: settled lot=0x" + id.ToString("X16") + " tries=" + st[0] + " lag=" + CloudedCore.LagName(st[1]) + " why=" + why);
                // the counted failure + backoff path is the ceiling; a page-in it lets through is never a first-try success (§58)
                if (sCbFails.TryGetValue(id, out ff) && ff > 0) DiagLine("cloudedborn: pagein-forced-retry lot=0x" + id.ToString("X16") + " failed=" + ff + " why=" + why);
                k.Pc = PcBegin(id, k.Ms);   // docs/384 §7 M0 (null unless kCloudedPageInCost)
                long sg0 = CbNowUs();
                SgPagedIn(id);   // docs/370 §106: spawns the gate blocked while clouded
                SgOlderSaid(id, rc);
                if (k.Pc != null) k.Pc.Sg = (CbNowUs() - sg0) / 1000.0;
                }
                catch (Exception x) { SgThrew(id, "page-in end", x); }
                sCbAfterFlush.Done(id);   // only now: a failed page-in stays queued
                sCbSettle.Remove(id); sCbFails.Remove(id); sCbBackoff.Remove(id); sCbChecks.Add(k);
                RtIn(id, why);   // docs/416 sec. 6: minimum live time
                try { FailMemoPageIn(id); } catch (Exception x) { SgThrew(id, "fail memo", x); }   // objfailmemo / poolfailmemo: the lot's objects are new
                SpiCancel(id);   // docs/370 stale queued entry: a unit partner / sync / any whole page-in leaves no sliced request behind (never the flight or a Loading lot)
                return true;
            }
            // docs/370 §58: a lag is no failure: tried again next frame, no backoff, no line (rc1i/rerun19: 14 vacant lots -7 at Play)
            // AW34: was silent; one line per settle run, and sCbLagId tells the sliced flight (SpiRequeueLag) that nobody else asks again
            if (CloudedCore.SettleWait(st == null ? 0 : st[0], lag))
            {
                if (st == null) { sCbSettle[id] = st = new int[] { 0, lag }; CbDiag(CloudedSlicedCore.LagLine(id, CloudedCore.LagName(lag), why, spi)); }
                st[0]++; sCbLagId = id; return false;
            }
            sCbSettle.Remove(id);
            // the wait for a household ended without one: the lot would stay empty for good (NEVER_LOG)
            if (lag == CloudedCore.kLagHousehold) DiagLine("cloudedborn: no-household refused lot=0x" + id.ToString("X16") + " why=" + why);
            int f; sCbFails.TryGetValue(id, out f); sCbFails[id] = ++f;
            if (f == 1) PatchCounters()[6005]++;   // lots, not retries (rerun8: failed 23 = 2 lots at -21 + 3 lots' -7 retries)
            sCbBackoff[id] = CbNowUs() + (long)Math.Min(300000000.0, 5000000.0 * Math.Pow(2, Math.Min(f - 1, 6)));   // 5 s doubling to 5 min
            SgBackoff(id);
            if (f == 1)
                CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + why + " rc=" + rc + " ms=" + k.Ms.ToString("F1") + " objects=-1 vanilla=" + k.N
                    + " worth=0 vanilla-worth=" + k.W + " census=none");
            // born-save b2 1208: later refusals were silent (a reloaded row is already foreign: no native line either), so a lot
            // retried after a reload read as never retried. One line per counted retry; the backoff doubles to 5 min, so it stays light.
            else CbDiag("cloudedborn: pagein-retry-refused lot=0x" + id.ToString("X16") + " why=" + why + " rc=" + rc + " tries=" + f + " next-s=" + ((sCbBackoff[id] - CbNowUs()) / 1000000));
            return false;
        }

        // once a frame: lots whose objects finished script init get EA's post-load step and the check against the mark
        // adds the world-builder data objects now in the world to into, except the ones other already holds
        static void CbWbdNote(Dictionary<ObjectGuid, bool> into, Dictionary<ObjectGuid, bool> other)
        {
            if (into == sCbWbdForeign) { sCbJn.Seq = -1; CloudedIc.LotJournal(1, 0); }   // docs/389 N2: a new window: arm the create node, the first note queries
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
                if (o != null && !other.ContainsKey(o.ObjectId)) into[o.ObjectId] = true;
        }

        // docs/370 §93: EA's StartupComplete destroys every world-builder data object; one that settled on a paged-in lot after its
        // replay (bp c1205c13: 11 lots wbd-pending left=1, objects = mark + 1) was saved, and the reload's StartupComplete found it
        // (HasData) and destroyed it: 11 of 14 round-trip diffs. §168: destroyed by origin (this lot's page-in made it: not in the
        // world when the page-in started), whatever the count (BP 1208k 99/99 left=1 was saved; HS 1208l 163/161 with 2 NPC cars
        // parked on the park kept it); origin unknown: only when it is exactly the lot's surplus over its mark (§93). Never a §141
        // re-cloud row's (it keeps them), never on a household lot. Returns how many went.
        static int CbWbdLateKill(Lot lot, CbCheck k)
        {
            // §99: an NPC home's leftover data object goes too (EA's StartupComplete destroys every one in the world, homes included;
            // bp c1205d2: 5 NPC homes wbd-pending left=1 objects +1). The active household's lot, or any household lot while the
            // active household is unknown outside Play Flow, stays untouched.
            bool known;
            Household ah = CbScopeHousehold(out known);
            if (lot.Household != null && (lot.Household == ah || !known)) return 0;
            if (!CloudedCore.WbdReplayDue(k.Flags)) return 0;
            List<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject> w = new List<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>();
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
                if (o != null && !o.HasBeenDestroyed) w.Add(o);
            if (w.Count == 0) return 0;
            bool origin = k.WbdPre != null;
            bool surplus = !origin && CbStateMk(lot, k.Id, null, null).Count - w.Count == (int)k.N;
            int n = 0, kept = 0;
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in w)
            {
                if (!CloudedCore.WbdLateKill(origin, origin && !k.WbdPre.ContainsKey(o.ObjectId) && !sCbWbdKept.ContainsKey(o.ObjectId), surplus)) { kept++; continue; }
                try { CbDestroyGated(o); n++; } catch (Exception) { }
            }
            if (n > 0 || (kept > 0 && k.Passes >= CloudedCore.kWbdMaxPasses)) CbDiag("cloudedborn: wbd-late lot=0x" + k.Id.ToString("X16") + " destroyed=" + n + " kept=" + kept + " basis=" + (origin ? "origin" : "count") + " passes=" + k.Passes);
            return n;
        }

        // every data object first seen between a page-in and its replay, destroyed (caller: no check waits for its replay)
        // true: everything the check still waits for is there for good (CbWbdLateKill would refuse it for ever): finish now, destroy
        // nothing. A destroyed object still leaving or a dropped twin is waited for. Unknown scope can still become known: waits.
        static bool CbWbdStays(Lot lot, CbCheck k)
        {
            if (CbStillOnLot(lot, k.Dropped) > 0) return false;
            bool known;
            Household ah = CbScopeHousehold(out known);
            bool hh = known && lot.Household != null && lot.Household == ah;
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
            {
                if (o == null || o.HasBeenDestroyed) return false;
                if (sCbWbdOurs.ContainsKey(o.ObjectId)) return false;   // the world-wide sweep still takes it
                bool made = k.WbdPre != null && !k.WbdPre.ContainsKey(o.ObjectId) && !sCbWbdKept.ContainsKey(o.ObjectId);
                if (!CloudedSlicedCore.WbdStays(k.PreStart && !sCbWorldStarted, hh, k.WbdPre != null, made)) return false;
            }
            return true;
        }

        static int CbWbdSweep()
        {
            CbWbdJCost(true);   // docs/389 N2: the window's cost line (none when nothing was noted)
            if (sCbWbdOurs.Count == 0) return 0;
            int swept = 0, kept = 0;
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                if (!sCbWbdOurs.ContainsKey(o.ObjectId)) { kept++; continue; }
                try { CbDestroyGated(o); swept++; } catch (Exception) { }
            }
            sCbWbdOurs.Clear();
            if (swept > 0 || kept > 0) CbDiag("cloudedborn: wbd-sweep destroyed=" + swept + " kept-foreign=" + kept + " checks=" + sCbChecks.Count);
            return swept;
        }

        // docs/370 §53 S3: prefix of EA's static save calls (LoadSaveManager.SaveGame / SaveTravel, every save path passes one, no
        // yield between it and the write). A page-in's arch twins and world-builder data objects go a few passes after it; a save
        // in between wrote them and the reload kept them. A normal save waits for the pending checks (frames, CbStep starts no new
        // page-in meanwhile); leftovers (travel, wait ceiling) get the replay and the sweep now, the rest of the check follows later.
        // docs/412 §3.2.2c: one settle pass's check drain (the barrier, CloudedSaveBarrier.cs, is frozen around it); returns the work
        // done (checks finished, forced, swept) so the barrier runs another pass. The first pass waits for every pending check; later
        // passes wait only for checks that have not had their replay (a forced check's tail does not hold the save again).
        static int CbSaveFlush(bool travel, bool first)
        {
            try { WalkHandSave(); } catch (Exception) { }  // docs/1016 §15: savestackmap's walk-style hand-over, before anything is written
            CiTreeWatchLog("save");   // docs/370 s118 diag
            sCbFreezeChecks = false;
            try { CtsTick(); } catch (Exception) { }   // §72: a changed statue holder pages in before the save (the reload takes the load's holders)
            if (sCbEnsureHeld.Count > 0) { sCdOwn++; try { CbEnsureLate("save", true); } catch (Exception) { } finally { sCdOwn--; } }   // sec. 233: a lot ready by now gets EA's step before the write; one that is not is written as it is (no second pair)
            if (sCbChecks.Count == 0 || !CbLive()) return 0;
            int pending = sCbChecks.Count, frames = 0, forced = 0, swept = 0, late = 0;
            long t0 = CbNowUs(), waited = 0;
            try
            {
                while (CloudedCore.SaveDrainMore(travel, first ? sCbChecks.Count : sCbChecks.FindAll(c => !c.Replayed).Count, frames)) { SbAlive(); SaveSleep(0); frames++; }
                waited = CbNowUs() - t0;
                if (sCbChecks.Count > 0)
                {
                    if (!GameStates.IsEditTownState) CbWbdNote(sCbWbdOurs, sCbWbdForeign);
                    // audit G1: a replay can yield, and CbStep then changes the list: walk a copy, and CbRunChecks leaves the one in replay
                    foreach (CbCheck k in new List<CbCheck>(sCbChecks))
                    {
                        if (!sCbChecks.Contains(k)) continue;
                        Lot lot = LotManager.GetLot(k.Id);
                        if (!CloudedCore.SaveForceReplay(lot != null, k.Replayed)) continue;
                        k.Replayed = k.Replaying = true;
                        try { k.Dropped = CbDropArchTwins(lot, k.Id); if (!k.PreStart) { k.ReplayFail = CbWorldStartReplay(lot, k.Flags); CwtReplay(lot); } }
                        catch (Sims3.SimIFace.ResetException) { throw; }
                        catch (Exception x) { k.ReplayFail++; ShortcutLog("cloudedborn: save replay threw " + x.GetType().Name); }   // this lot only: the other lots and the sweep still run
                        finally { k.Replaying = false; }
                        forced++;
                    }
                    // §168: a replayed lot's leftover data object this page-in made goes before the write (BP 1208k: one waiting at
                    // the ceiling was saved); origin known only, and never before EA's world start on a pre-start lot (§146)
                    foreach (CbCheck k in new List<CbCheck>(sCbChecks))
                    {
                        if (!sCbChecks.Contains(k) || !k.Replayed || k.WbdPre == null || (k.PreStart && !sCbWorldStarted)) continue;
                        Lot lot = LotManager.GetLot(k.Id);
                        if (lot != null) late += CbWbdLateKill(lot, k);
                    }
                    swept = CbWbdSweep();
                }
            }
            catch (Sims3.SimIFace.ResetException) { throw; }   // the save task was destroyed: nothing is written
            catch (Exception x) { ShortcutLog("cloudedborn: save flush threw " + x.GetType().Name); }   // never block a save
            CbDiag("cloudedborn: save-flush " + (travel ? "travel" : "game") + " pending=" + pending + " frames=" + frames + " left=" + sCbChecks.Count + " forced=" + forced + " swept=" + swept + (late > 0 ? " late=" + late : "") + (frames > 0 ? " wait-ms=" + (waited / 1000.0).ToString("F1") : ""));
            return pending - sCbChecks.Count + forced + swept + late;
        }

        static bool sCbSaveHooked;   // both EA save calls hooked (cloudedsaveload arms only then: its save step rides here)
        // docs/412 §3.1: EA's two static save forwarders; every game and travel save passes one. Both run the save barrier
        // (CloudedSaveBarrier.cs): freeze, settle, snapshot, EA's write, commit, thaw.
        public class CbSaveHook
        {
            public static uint SaveGameHook(LoadSaveFileInfo info, bool bIsTravelling)
            {
                // docs/370 §167: EA passes HasTravelData here, true for every save made on a travel world (SU); only a world change is
                // a travel save (SaveTravel has its own hook). Unknown counts as travel (the old, snapshot-less path).
                bool travel = bIsTravelling;
                try { travel = CloudedCore.TransitionSave(bIsTravelling, GameStates.IsTravelling, GameStates.MovingWorldName != null); } catch (Exception) { }
                CnSave(info);
                string wrote = sCnAsked;   // info.ID, the name this save writes
                return SgReplaced(SbRun(travel, travel ? "travel save" : SgSaveKind(), delegate
                {
                    uint r = SaveGameOrig(info, bIsTravelling);
                    SaveNamesLog("save");   // docs/1016 save names (v0.3.5)
                    // docs/2016: right after EA's write, as the clouded set's own list. OptionsModel.SaveGame only queues a task when it is
                    // not synchronous and returns before the file exists
                    if (r == 0 && !travel) try { PlayedSyncKey(); PlayedSeal(); HmSave(); } catch (Exception) { }
                    if (r == 0 && !travel) try { LsWrite(); } catch (Exception) { }
                    return r;
                }), travel, wrote);
            }
            // v0.3.5 body of SaveGameHook, kept for saves with a Sim asleep in it (SsRemap lands the frame here by IL checksum; docs/1021 §5)
            public static uint SaveGameHook_v035(LoadSaveFileInfo info, bool bIsTravelling)
            {
                long t0 = CbNowUs();
                List<ulong> sc = ScPageInAll();   // docs/370 §67 save-complete (off: empty, no-op)
                CbSaveFlush(bIsTravelling);
                double ms = (CbNowUs() - t0) / 1000.0;
                uint r = SaveGameOrig(info, bIsTravelling);
                SaveNamesLog("save");
                ScAfterSave(sc, bIsTravelling, r, ms);
                return r;
            }

            // CbSaveHook.SaveGameHook as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static uint SaveGameHook_v034(LoadSaveFileInfo info, bool bIsTravelling)
            {
                long t0 = CbNowUs();
                List<ulong> sc = ScPageInAll();   // docs/370 §67 save-complete (off: empty, no-op)
                CbSaveFlush(bIsTravelling);
                double ms = (CbNowUs() - t0) / 1000.0;
                uint r = SaveGameOrig(info, bIsTravelling);
                ScAfterSave(sc, bIsTravelling, r, ms);
                return r;
            }
            public static uint SaveGameOrig(LoadSaveFileInfo info, bool bIsTravelling) { return 0; } // LoadSaveManager.SaveGame
            // docs/370 §205: the travel save skips DisposeSaveHook; the barrier freezes here and stays frozen until World.OnWorldQuit
            public static uint SaveTravelHook()
            {
                return SbRun(true, "travel save", delegate { uint r = SaveTravelOrig(); SaveNamesLog("save"); return r; });
            }
            // v0.3.5 body of SaveTravelHook, kept for saves with a Sim asleep in it (SsRemap lands the frame here by IL checksum; docs/1021 §5)
            public static uint SaveTravelHook_v035() { long t0 = CbNowUs(); List<ulong> sc = ScPageInAll(); CbSaveFlush(true); double ms = (CbNowUs() - t0) / 1000.0; uint r = SaveTravelOrig(); SaveNamesLog("save"); ScAfterSave(sc, true, r, ms); return r; }

            // CbSaveHook.SaveTravelHook as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static uint SaveTravelHook_v034() { long t0 = CbNowUs(); List<ulong> sc = ScPageInAll(); CbSaveFlush(true); double ms = (CbNowUs() - t0) / 1000.0; uint r = SaveTravelOrig(); ScAfterSave(sc, true, r, ms); return r; }
            public static uint SaveTravelOrig() { return 0; } // LoadSaveManager.SaveTravel
        }

        // the v0.3.4 signatures the frozen SaveGameHook_v034 / SaveTravelHook_v034 bodies call (their IL stays as released);
        // both run the current save path: one settle pass of the save barrier's page-in and check drain
        static List<ulong> ScPageInAll() { List<ulong> done = new List<ulong>(); ScPageInAll(done); return done; }
        static void CbSaveFlush(bool travel) { CbSaveFlush(travel, true); }

        // docs/370 §231: how far a paged-in lot's script start-up is, over its own object list. nat = its objects that have a script or still
        // get one, the answer = those the lot query shows. Not counted: an object with no started and no queued script (an effect, a type
        // without a script; the load queues every start-up before it returns). Counted with them the two never met and the check ran to its
        // cap. The query also lists objects that are not in the list (a Sim on the lot): never an answer for one that has not started.
        static int CbStarted(Lot lot, ulong id, out int nat)
        {
            ulong[] ids = CbLotIds(id, out nat);
            Dictionary<ulong, bool> shown = new Dictionary<ulong, bool>();
            if (lot != null) try { foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null) shown[g.ObjectId.Value] = true; } catch (Exception) { }
            int vis = 0;
            foreach (ulong o in ids)
            {
                if (shown.ContainsKey(o)) { vis++; continue; }
                ObjectGuid g = new ObjectGuid(o);
                if (Simulator.GetProxy(g) == null && Simulator.GetProxyPreInit(g) == null) nat--;
            }
            return vis;
        }

        static void CbRunChecks()
        {
            sCbStep++;
            // docs/370 §41.9: EA's StartupComplete destroys every world-builder data object in the world. Our replay destroys the
            // ones whose LotCurrent is its lot; under play flow (many page-ins, then the replays) some settle on a lot later and stay
            // (gapbc IP 0x08F3005343EB3F30: 7 at the round trip). Once no queued page-in waits for its replay, every data object
            // left is one vanilla never has: destroy them all.
            // Only data objects first seen between a page-in and its replay are swept (that page-in's layer load made them); one already
            // in the world before (a library lot's, which vanilla keeps) or first seen in edit town is never touched (fail closed: left).
            // docs/389 S2 (row 7): the world-wide data-object note runs once in a frame where a check replays or leaves unreplayed (right
            // before it), not every frame: an object a page-in made is still in the world at its replay (only the replay destroys it), so
            // the note there sees what the per-frame notes saw; one that went earlier is not swept anyway (the sweep skips destroyed ones)
            bool wbdNote = sCbChecks.Exists(c => !c.Replayed);
            if (!wbdNote) CbWbdSweep();
            else if (GameStates.IsEditTownState) wbdNote = false;
            int wbdNotes = 0; long wbdT0 = CbNowUs();
            CbCheck pk = null; long pt = 0;   // docs/384 §7: per-check time of this pass
            long spiT0 = CbNowUs();
            long[] turns = new long[sCbChecks.Count];
            for (int j = 0; j < turns.Length; j++) turns[j] = sCbChecks[j].Turn;
            CbCheck[] listed = sCbChecks.ToArray();   // a copy: a check that joins during the walk waits for the next frame
            foreach (int j in CloudedSlicedCore.WalkOrder(turns))
            {
                PcChecks(pk, pt); pk = null;
                if (SpiOn() && !sSaveBarrier && CbNowUs() - spiT0 > (long)(CloudedSlicedCore.kMaxMs * 1000)) break;   // docs/384 P1: the managed tail stops after kMaxMs a frame
                CbCheck k = listed[j];
                int i = sCbChecks.IndexOf(k);
                if (i < 0 || k.Parked || k.Replaying) continue;   // docs/384 §13.2: loaded while paused, finishes at unpause (SpiRevealAtUnpause); audit G1: the save flush is replaying it
                k.Turn = ++sCbTurn;   // before any work: a check that throws does not keep its place at the front
                pk = k; pt = CbNowUs();
                // §146: after its twin drop, a pre-start check waits for EA's world start (passes not counted, so the ready test runs again after it)
                if (k.Replayed && k.PreStart && !sCbWorldStarted && k.Held == 0) k.HeldT0 = CbNowUs();
                if (k.Replayed && CloudedCore.PreStartHold(k.PreStart, sCbWorldStarted, sCbWbHooked, k.Held, CbNowUs() - k.HeldT0)) { k.Held++; continue; }
                k.Passes++;
                Lot lot = LotManager.GetLot(k.Id);
                int nat, vis = CbStarted(lot, k.Id, out nat);
                if (lot != null && !CloudedCore.CheckReady(k.Passes, vis, nat)) continue;
                // rc1219 C2: every object still proxy-less drops out of nat, so CheckReady passes before any script started (the
                // start-up's own objects, SoilAutoPlant's plant + seed, are not there yet): the replay waits for them up to the ceiling
                int ens;
                if (lot != null && !k.Replayed)
                {
                    int age = CbHoldAge(k), st = CbEnsureState(lot, k.Id, out ens);
                    k.LastBound = CloudedCore.LastBound(k.HoldNs, ens, age, k.LastBound); k.HoldNs = ens;
                    if (CloudedCore.CheckHoldUnbound(k.Replayed, age, st, age < CloudedCore.kCheckMaxPasses ? CloudedCore.kCheckMaxPasses : CbHoldCeiling(lot))) continue;
                }
                PcInitDone(k);   // docs/384 §7: no script proxy of the lot pending init any more
                // docs/370 §27: EA's world-start fixups for this lot's objects once they finished init; the check comes a pass
                // later, after the destroyed world-builder data objects left the lot
                // §31: the layer's copies of the pre-existing architecture objects go first, so the replay sees the lot as vanilla has it
                if (lot != null && !k.Replayed && wbdNote) { wbdNote = false; wbdNotes++; CbWbdNoteJ(); }   // docs/389 N2: the note from the create journal when on
                if (lot != null && !k.Replayed)
                {
                    k.Replayed = true;
                    try { k.Dropped = CbDropArchTwins(lot, k.Id); if (!k.PreStart) { k.ReplayFail = CbWorldStartReplay(lot, k.Flags); CwtReplay(lot); } }   // §92: EA's own world start ran on a pre-start lot
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { k.ReplayFail++; ShortcutLog("cloudedborn: replay threw " + x.GetType().Name); }
                    continue;
                }
                // §141: a re-cloud row keeps its data objects (no world-builder step), so only its dropped twins are waited for
                if (lot != null) k.WbdLeft = (CloudedCore.WbdReplayDue(k.Flags) ? lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>().Length : 0) + CbStillOnLot(lot, k.Dropped);

                // docs/370 §93: a live data object on the lot after its replay never leaves by itself, so one this page-in made goes at once
                // (as the save drain does); origin unknown waits for the ceiling, then one more cap for it to leave the lot
                if (lot != null && k.WbdLeft > 0 && CloudedSlicedCore.WbdKillDue(k.Passes, CloudedCore.kWbdMaxPasses, k.WbdPre != null, k.PreStart && !sCbWorldStarted) && CbWbdLateKill(lot, k) > 0)
                {
                    if (k.Passes >= CloudedCore.kWbdMaxPasses) k.Passes = CloudedCore.kWbdMaxPasses - CloudedCore.kCheckMaxPasses;
                    continue;
                }
                if (lot != null && !CloudedCore.CheckAfterReplay(k.Passes, k.WbdLeft) && !CbWbdStays(lot, k)) continue;   // stays: CbFinish logs wbd-pending
                if (SpiPark(k)) continue;   // docs/384 §13.2: a Loading lot done in a pause stays hidden until unpause
                if (!k.Replayed && wbdNote) { wbdNote = false; wbdNotes++; CbWbdNoteJ(); }   // docs/389 N2: the note from the create journal when on   // S2: leaves unreplayed (lot gone)
                sCbChecks.RemoveAt(i);
                PcChecks(pk, pt); pk = null;
                bool judged = true;   // rc1219 C2: false = CbEnsureLate judges it and queues these two then
                try { judged = CbFinish(k, lot); } catch (Exception x) { SgFinishThrew(k, x); }
                if (!judged) continue;
                MpQueue(k.Id, lot);   // docs/376 §11.12 GC-11: mods see the paged-in objects, spread over ticks (off unless kCloudedModPlaced)
                SmLateRun(k.Id, "finish");   // docs/370 sec. 200: M18 again once the lot's script objects exist (after MpQueue: cloudedmodplaced selftest pins CbFinish then MpQueue)
                MuDue();   // a mummy row of this lot can be given back now
            }
            PcChecks(pk, pt);
            CxAdd("checks-wbd", sCbChecks.Count, 0, 0, CbNowUs() - wbdT0);
            if (wbdNotes == 0 && sCbChecks.Exists(c => !c.Replayed)) CxSkip("checks-wbd-note");
            else if (wbdNotes > 0) CxAdd("checks-wbd-note", wbdNotes, 0, 0, 0);
        }

        // docs/370 §84: a page-in sets a container's lot after its OnStartup filled the inventory (ToyBox, Bookshelf) or after a
        // re-cloud reattached kept items, so GameObject.InternalOnSetLotCurrent -> Inventory.MoveItemsToManager(lot) moved the items
        // into the lot's object vector (lot +0x14, World_MoveObjectToObjectManager 0x789420). EA's load fills them with the lot
        // already set: the items stay in the global object manager. EA's own call moves them back there, so the vector, the census
        // and every mod reading lot objects see the vanilla state. Lot containers only (a Sim's inventory follows EA's Sim rules).
        static void CbHomeInventories(Lot lot, ulong id)
        {
            ulong global = World.GlobalObjectManagerId.Value;
            int moved = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g.HasBeenDestroyed || !g.InInventory) continue;
                Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
                if (inv == null || inv.Owner is Sim || g.Proxy == null) continue;
                World.MoveObjectToObjectManager(g.ObjectId, global);   // the per-item step of EA's Inventory.MoveItemsToManager
                moved++;
            }
            if (moved > 0) CbDiag("cloudedborn: inv-home lot=0x" + id.ToString("X16") + " moved=" + moved);
        }

        // docs/370 §85 (diag only): a differing lot's listed level-MaxInt objects that are not inventory-held (c1205c7 0x6C11001B51A4D8B0:
        // 32 toys, inv-home moved 0, Held 0): where each one hangs (inventory flag, owner, object manager, parent); 8 named per lot
        static void CbOowDiag(Lot lot, ulong id)
        {
            ulong global = World.GlobalObjectManagerId.Value;
            int n = 0;
            List<string> parts = new List<string>();
            List<CloudedCore.TipPlayer> tips = CbTipPlayers(lot);
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g.Level != int.MaxValue || CbHeldKind(g, tips) != CloudedCore.kLotContent) continue;
                n++;
                if (parts.Count >= 8) continue;
                Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
                parts.Add(g.GetType().Name + " inv=" + (g.InInventory ? 1 : 0) + " owner=" + (inv == null || inv.Owner == null ? "none" : inv.Owner.GetType().Name)
                    + " mgr=" + (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), global) ? "lot" : "global") + " parent=" + (g.Parent == null ? "none" : g.Parent.GetType().Name)
                    + " proxy=" + (g.Proxy != null ? 1 : 0));
            }
            if (n > 0) CbDiag("cloudedborn: oow lot=0x" + id.ToString("X16") + " n=" + n + " [" + string.Join("; ", parts.ToArray()) + "]");
        }

        // docs/370 §167 (SU De Anda Hall AdultBicycle in its BikeRack): a marked object that is alive but on no lot (a Sim rides or
        // carries it) left after the page-in, as live churn; it counts as still there. Scoped: on a lot, destroyed or never marked
        // stays a difference. Needs the mark ids (kCloudedBornIdentity) aligned with the mark classes.
        // docs/370 §220.4: per marked lot, its MovieSetPiece ids -> the MovieSet holding each in EA's containment slot (at the mark)
        static readonly Dictionary<ulong, Dictionary<ulong, ulong>> sCbMsPar = new Dictionary<ulong, Dictionary<ulong, ulong>>();
        static void CbMovieSetMark(ulong lot, List<ulong> ids, List<string> cls)
        {
            sCbMsPar.Remove(lot);
            if (ids == null || cls == null || ids.Count != cls.Count) return;
            Dictionary<ulong, ulong> par = null;
            for (int i = 0; i < ids.Count; i++)
            {
                if (cls[i] != CloudedCore.kMovieSetPiece) continue;
                try
                {
                    GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(ids[i]));
                    Sims3.Gameplay.Objects.RabbitHoles.MovieSet p = g != null ? g.Parent as Sims3.Gameplay.Objects.RabbitHoles.MovieSet : null;
                    if (p == null || Slots.GetContainedObject(p.ObjectId, CloudedCore.kMovieSetSlot) != g.ObjectId) continue;
                    if (par == null) par = new Dictionary<ulong, ulong>();
                    par[ids[i]] = p.ObjectId.Value;
                }
                catch (Exception) { }
            }
            if (par != null) sCbMsPar[lot] = par;
        }

        // §220.4 at a page-in: a marked piece EA's UpdateVisualState replaced is counted back with its mark class and level when the
        // replacement (a kept spawn) sits in the same set's slot; one movieset-paired line each. Anything else still reads differs.
        static int CbPageInMovieSetPaired(ulong id, CbLotState st)
        {
            Dictionary<ulong, ulong> par = null; List<ObjectGuid> keep = null; List<ulong> markIds; List<string> markLv;
            if (!sCbMsPar.TryGetValue(id, out par) || !sCbKept.TryGetValue(id, out keep) || keep.Count == 0)
            {   // 1212 diag (1208z-fixes: Plumbob Pictures piece missing, no movieset-paired line): which input was absent
                List<string> mc;
                if (par != null || (sCbMarkClasses.TryGetValue(id, out mc) && mc != null && mc.Contains(CloudedCore.kMovieSetPiece)))
                    CbDiag("cloudedborn: movieset-unpaired lot=0x" + id.ToString("X16") + " marked-pieces=" + (par == null ? -1 : par.Count) + " kept=" + (keep == null ? -1 : keep.Count));
                return 0;
            }
            sCbMarkIds.TryGetValue(id, out markIds); sCbMarkLv.TryGetValue(id, out markLv);
            ulong[] mI = new ulong[par.Count], mP = new ulong[par.Count]; bool[] mG = new bool[par.Count];
            int i = 0;
            foreach (KeyValuePair<ulong, ulong> e in par)
            {
                mI[i] = e.Key; mP[i] = e.Value;
                GameObject g = null;
                try { g = GameObject.GetObject<GameObject>(new ObjectGuid(e.Key)); } catch (Exception x) { CbMsThrew(id, "mark", e.Key, x); }
                mG[i] = g == null || g.HasBeenDestroyed;
                i++;
            }
            int n = keep.Count;
            ulong[] kI = new ulong[n], kP = new ulong[n]; string[] kC = new string[n]; bool[] kS = new bool[n];
            for (int j = 0; j < n; j++)
            {
                kI[j] = keep[j].Value;
                try
                {
                    GameObject g = GameObject.GetObject<GameObject>(keep[j]);
                    if (g == null || g.HasBeenDestroyed) continue;
                    kC[j] = g.GetType().FullName;
                    Sims3.Gameplay.Objects.RabbitHoles.MovieSet p = g.Parent as Sims3.Gameplay.Objects.RabbitHoles.MovieSet;
                    if (p == null) continue;
                    kP[j] = p.ObjectId.Value; kS[j] = Slots.GetContainedObject(p.ObjectId, CloudedCore.kMovieSetSlot) == g.ObjectId;
                    if (!kS[j] && CbMovieSetReslot(id, g, p)) kS[j] = true;
                }
                catch (Exception x) { CbMsThrew(id, "kept", kI[j], x); }
            }
            Dictionary<ulong, bool> now = new Dictionary<ulong, bool>(); foreach (ulong v in st.Ids) now[v] = true;
            int[] pair = CloudedCore.MovieSetPair(mI, mP, mG, now, kI, kC, kP, kS);
            int added = 0;
            for (i = 0; i < pair.Length; i++)
            {
                if (pair[i] < 0) continue;
                int at = markIds != null ? markIds.IndexOf(mI[i]) : -1;
                st.Ids.Add(mI[i]); st.Classes.Add(CloudedCore.kMovieSetPiece); st.Lv.Add(at >= 0 && markLv != null && at < markLv.Count ? markLv[at] : CloudedCore.kMovieSetPiece + "@L0"); st.Count++; added++;
                CbDiag(CloudedCore.MovieSetPairLine(id, mI[i], kI[pair[i]], mP[i]));
            }
            if (added > 0) st.Census = CloudedCore.ClassCensus(st.Classes);
            else
            {   // 1212 diag: per marked piece gone/alive and on/off the lot, per kept row its class, set and slot
                string d = "";
                for (i = 0; i < mI.Length; i++) d += " m=0x" + mI[i].ToString("X") + (mG[i] ? ":gone" : ":alive") + (now.ContainsKey(mI[i]) ? ":on" : ":off") + ":set=0x" + mP[i].ToString("X");
                for (int j = 0; j < n; j++) d += " k=0x" + kI[j].ToString("X") + ":" + (kC[j] == null ? "dead" : kC[j] == CloudedCore.kMovieSetPiece ? "piece" : "other") + ":set=0x" + kP[j].ToString("X") + (kS[j] ? ":slot" : ":noslot") + (now.ContainsKey(kI[j]) ? ":on" : ":off") + CbMovieSetSlotHas(kI[j], kP[j]);
                CbDiag("cloudedborn: movieset-unpaired lot=0x" + id.ToString("X16") + d);
            }
            return added;
        }

        // docs/370 §220.5b: the page-in loads the world file's own piece as a twin, EA's link resolver (0x95ABA0) puts it over the kept piece in
        // the set's slot, and the twin's destroy leaves the slot empty. EA's next theme change would then not find the kept piece and leave it
        // standing inside the new one. Unparent first: an attach to the slot it already reports returns early (0x95A3E8) and fills nothing.
        static bool CbMovieSetReslot(ulong lot, GameObject g, Sims3.Gameplay.Objects.RabbitHoles.MovieSet set)
        {
            bool bone = false;
            uint own = (uint)Slots.GetParentSlot(g.ObjectId, ref bone);
            if (!CloudedCore.MovieSetReslot(g.GetType().FullName, own, Slots.GetContainedObject(set.ObjectId, CloudedCore.kMovieSetSlot).Value)) return false;
            g.UnParent();
            bool ok = g.ParentToSlot(set, CloudedCore.kMovieSetSlot) && Slots.GetContainedObject(set.ObjectId, CloudedCore.kMovieSetSlot) == g.ObjectId;
            CbDiag("cloudedborn: movieset-reslot lot=0x" + lot.ToString("X16") + " kept=0x" + g.ObjectId.Value.ToString("X16") + " set=0x" + set.ObjectId.Value.ToString("X16") + " ok=" + ok);
            return ok;
        }

        static void CbMsThrew(ulong lot, string what, ulong o, Exception x) { CbDiag("cloudedborn: movieset lot=0x" + lot.ToString("X16") + " " + what + "=0x" + o.ToString("X16") + " threw " + x.GetType().Name + ": " + x.Message); }

        // §220.5 diag, read only: what the set's slot holds (0 = empty), and the slot the kept piece itself reports
        static string CbMovieSetSlotHas(ulong kept, ulong set)
        {
            if (set == 0) return "";
            try
            {
                ObjectGuid has = Slots.GetContainedObject(new ObjectGuid(set), CloudedCore.kMovieSetSlot);
                GameObject g = GameObject.GetObject<GameObject>(has);
                bool bone = false;
                Slot own = Slots.GetParentSlot(new ObjectGuid(kept), ref bone);
                return ":has=0x" + has.Value.ToString("X") + "/" + (g != null ? g.GetType().Name : "none") + ":own=0x" + ((uint)own).ToString("X") + (bone ? "/bone" : "");
            }
            catch (Exception x) { return ":has=threw-" + x.GetType().Name; }
        }

        // docs/handoff/gapa2-protest-lights2-1219 (protestpage MISMATCH): EA's ImprovedProtestSituation.StartImprovedProtest places its
        // podium, banner and barrels (StoreSetupObjects: mSetupJig, mObjects) on the lot while the check waits. They leave the compare
        // only when the lot's protest owns them now, did not at check start (SitPre) and the mark does not hold them; count, census
        // and worth by CbSpawnOut's rule. Returns their classes ("" = none).
        static readonly System.Reflection.FieldInfo sSitObjects = typeof(Sims3.Gameplay.Situations.ImprovedProtestSituation).GetField("mObjects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sCbSitPreAt = new Dictionary<ulong, Dictionary<ulong, bool>>();
        static Dictionary<ulong, bool> CbSitOwned(Lot lot)
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            try
            {
                Sims3.Gameplay.Situations.ImprovedProtestSituation p = lot != null ? Sims3.Gameplay.Situations.ImprovedProtestSituation.FindProtest(lot) : null;
                if (p == null) return r;
                if (p.SetupJig != null) r[p.SetupJig.ObjectId.Value] = true;
                List<Sims3.Gameplay.Interfaces.IGameObject> objs = sSitObjects != null ? sSitObjects.GetValue(p) as List<Sims3.Gameplay.Interfaces.IGameObject> : null;
                if (objs != null) foreach (Sims3.Gameplay.Interfaces.IGameObject o in objs) if (o != null) r[o.ObjectId.Value] = true;
            }
            catch (Exception x) { DiagLine("cloudedborn: situation-props threw " + x.GetType().Name); return null; }   // null: origin unknown, nothing leaves
            return r;
        }
        static string CbSitProps(Lot lot, CbCheck k, CbLotState st)
        {
            if (lot == null || k.SitPre == null) return "";
            List<ulong> mark; sCiMark.TryGetValue(k.Id, out mark);
            Dictionary<ulong, bool> drop = CloudedCore.SitPropsOut(st.Ids, CbSitOwned(lot), k.SitPre, mark);
            if (drop.Count == 0) return "";
            List<string> names = new List<string>();
            for (int i = 0; i < st.Ids.Count; i++) if (drop.ContainsKey(st.Ids[i])) names.Add(st.Classes[i]);
            int spawn = st.Spawn;
            CbSpawnOut(st, drop);
            st.Spawn = spawn;   // not a spawn: the left-out / parts lines stay as they were
            return string.Join(",", names.ToArray());
        }

        static void CbLeftDuringWait(ulong id, CbLotState st)
        {
            List<ulong> ids; List<string> cls, lv;
            if (!sCiMark.TryGetValue(id, out ids) || !sCbMarkClasses.TryGetValue(id, out cls) || cls.Count != ids.Count) return;
            sCbMarkLv.TryGetValue(id, out lv);
            Dictionary<ulong, bool> now = new Dictionary<ulong, bool>(); foreach (ulong v in st.Ids) now[v] = true;
            int n = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                if (now.ContainsKey(ids[i])) continue;
                GameObject g = null;
                try { g = GameObject.GetObject<GameObject>(new ObjectGuid(ids[i])); } catch (Exception) { }
                if (g == null || g.HasBeenDestroyed || (g.LotCurrent != null && !g.LotCurrent.IsWorldLot)) continue;
                st.Ids.Add(ids[i]); st.Classes.Add(cls[i]); st.Lv.Add(lv != null && lv.Count == ids.Count ? lv[i] : ""); st.Count++; n++;
                DiagLine("cloudedborn: left-during-wait lot=0x" + id.ToString("X16") + " id=0x" + ids[i].ToString("X16") + " class=" + cls[i]);
            }
            if (n > 0) st.Census = CloudedCore.ClassCensus(st.Classes);
        }

        // ensure gate mutants (docs/handoff/ensure-unbound-1214; check: node tools/selftest/bornensure/run.ts)
        // mutant: ["re-cloud base ignored (AW27: the NPC home held all session)","if (sCbEnsureBase.TryGetValue(id, out b)) { via","if (sCbEnsureBase.TryGetValue(id, out b) && false) { via"]
        // mutant: ["re-cloud base allows any","{ via = \"recloud\"; return b; }","{ via = \"recloud\"; return 99; }"]
        // mutant: ["no base allows any","via = \"none\"; return -1;","via = \"none\"; return 99;"]
        // mutant: ["page-out count by another rule","foreach (ulong o in ids) if (CbEnsureNoScript(o)) n++;","foreach (ulong o in ids) n++;"]
        // ---- docs/370 sec. 233: the ensure gate (this block runs on a model world in tools/selftest/bornensure) ----
        // lots whose EnsureLotObjects is held back, with the state at the last look. Session only, never saved.
        static readonly Dictionary<ulong, int> sCbEnsureHeld = new Dictionary<ulong, int>();
        static int sCbEnsureTick;
        static bool CbEnsureHeld(ulong id) { return sCbEnsureHeld.ContainsKey(id) || sCslNoReader.ContainsKey(id); }

        // the same marks' script-less count by the gate's rule (CbState.Gate: no queued start-ups); NoScript keeps the keys for the diff
        static readonly Dictionary<ulong, int> sCbMarkGate = new Dictionary<ulong, int>();

        // docs/handoff/ensure-unbound-1214: the script-less objects a lot may hold when it comes back. A born row: what its mark read. A lot
        // the re-cloud sent out (an inhabited NPC home has no born row, sec. 216, and leaves by the live re-cloud, sec. 217.5): what its
        // last page-out read by this gate's rule, kept objects included (newer than any mark). -1 = neither, none allowed. Session only.
        static readonly Dictionary<ulong, int> sCbEnsureBase = new Dictionary<ulong, int>();
        // the count its row carried when the page-in read it (native drops the row after the page-in)
        static readonly Dictionary<ulong, int> sCbEnsureList = new Dictionary<ulong, int>();
        static void CbEnsureFromRow(ulong id, uint ext) { int n = CloudedCore.EnsureRead(ext); if (n >= 0) sCbEnsureList[id] = n; else sCbEnsureList.Remove(id); }
        static int CbEnsureBase(ulong id, out string via)
        {
            int b;
            if (sCbEnsureBase.TryGetValue(id, out b)) { via = "recloud"; return b; }
            if (sCbEnsureList.TryGetValue(id, out b)) { via = "list"; return b; }
            if (sCbMarkGate.TryGetValue(id, out b)) { via = "mark"; return b; }
            via = "none"; return -1;
        }

        // after a re-cloud page-out. Own try: the row is written and the lot still loaded, so a throw must not skip the caller's drop (count = unknown)
        static void CbEnsureStore(ulong id, int n)
        {
            try { CloudedIc.PagedExt(Lo(id), Hi(id), CloudedCore.EnsurePack(CloudedIc.Expect(Lo(id), Hi(id), 5), n)); }   // kept beside the page for a later session
            catch (Exception x) { DiagLine("recloud: script-less count lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name + " (unknown)"); }
            sCbEnsureBase[id] = n;   // the row is written from here on: its page-in brings these back without script, as they left
        }

        // one entry of a lot's own list the gate counts: no started and no queued script, no effect, no recorded transient
        static bool CbEnsureNoScript(ulong o)
        {
            ObjectGuid g = new ObjectGuid(o);
            if (Simulator.GetProxy(g) != null || Simulator.GetProxyPreInit(g) != null) return false;
            uint kt = 0;
            try { kt = World.ObjectGetProductKey(g).TypeId; } catch (Exception) { }   // unreadable counts as script-less (no ensure)
            return !CloudedCore.NativeOnlyOut(kt) && !CbTransientNative(o);
        }
        // the re-cloud's page-out (RcOutIter): its native-only objects by the same rule
        static int CbEnsureCount(List<ulong> ids) { int n = 0; if (ids != null) foreach (ulong o in ids) if (CbEnsureNoScript(o)) n++; return n; }

        // ns = objects of the lot's own list with no started and no queued script that are no effect and no recorded transient
        static int CbEnsureState(Lot lot, ulong id, out int ns)
        {
            int nat, n, vis = CbStarted(lot, id, out nat);
            ns = 0;
            foreach (ulong o in CbLotIds(id, out n)) if (CbEnsureNoScript(o)) ns++;
            string via;
            return CloudedCore.EnsureState(vis, nat, ns, CbEnsureBase(id, out via));
        }

        // EA's post-load step for one lot, only when its objects are known ready. True = it ran. Else the lot is held: it stays
        // loaded (re-cloud refuses it) and CbEnsureLate asks again; nothing here waits for a simulate tick.
        static bool CbEnsure(Lot lot, ulong id, string at)
        {
            int ns, was, st = CbEnsureState(lot, id, out ns);
            bool held = sCbEnsureHeld.TryGetValue(id, out was);
            if (st != CloudedCore.kEnsureReady)
            {
                string via; int bse = CbEnsureBase(id, out via);
                if (!held || was != st) DiagLine("cloudedborn: ensure-held lot=0x" + id.ToString("X16") + " at=" + at + " state=" + CloudedCore.EnsureName(st) + " noscript=" + ns + " base=" + bse + " via=" + via);
                sCbEnsureHeld[id] = st;
                return false;
            }
            lot.EnsureLotObjects();
            if (held) { sCbEnsureHeld.Remove(id); DiagLine("cloudedborn: ensure-late lot=0x" + id.ToString("X16") + " at=" + at + " was=" + CloudedCore.EnsureName(was)); }
            return true;
        }

        // the held lots again: every kEnsureLateEvery steps (the task runs while paused too) and, now = true, before a save
        static void CbEnsureLate(string at, bool now)
        {
            if (sCbEnsureHeld.Count == 0 || (!now && ++sCbEnsureTick % CloudedCore.kEnsureLateEvery != 0)) return;
            foreach (ulong id in new List<ulong>(sCbEnsureHeld.Keys))
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null) { sCbEnsureHeld.Remove(id); sCbJudgeLate.Remove(id); continue; }   // gone with its world
                bool ready = false;
                try { if (ready = CbEnsure(lot, id, at)) { lot.UpdateCachedValues(true); lot.MakeLotMetricsDirty(); lot.RefreshObjectCaches(); } }
                catch (Exception x) { DiagLine("cloudedborn: ensure-late lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                CbCheck jk;   // rc1219 C2: its born judge waited for this
                if (sCbJudgeLate.TryGetValue(id, out jk) && CloudedCore.JudgeDue(ready, now, ++jk.LateLooks)) { sCbJudgeLate.Remove(id); CbJudgeLateRun(jk, lot); }
                if (ready) SgCeilingLate(id);
            }
        }
        // ---- end of the ensure gate ----

        // true = judged now (the caller queues the mods' look); false = CbEnsureLate judges it later (rc1219 C2)
        static bool CbFinish(CbCheck k, Lot lot)
        {
            ulong id = k.Id;
            long pf0 = CbNowUs();   // docs/384 §7: finish (EA's post-load step and ours) / census / catch-up split
            SpiActivate(id, "check");   // docs/384 §2.5: a frozen lot comes back in one tick, then the CbFinish order as before
            if (lot != null)
                try { CbHomeInventories(lot, id); }
                catch (Exception x) { DiagLine("cloudedborn: inv-home lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            if (lot != null)
                try { RcFxOnList(lot, id); }   // docs/370 §121.3: owner-slotted effects onto the owner's lot list, as vanilla ParentTo
                catch (Exception x) { DiagLine("recloud fx-onlist lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            if (lot != null)
            {
                // EA's post-load step (LotManager.PostLoadLot) after init, so the world file's own mailbox / trash can are seen
                try { CbEnsure(lot, id, "check"); lot.UpdateVirtualResidentialSlots();   // sec. 233: only on a lot known ready
                      // §143: EA's slots formula on every page-in (a pre-start page-in skips the replay's apartment step and its line)
                      if (sCbAptFlagLines < 40 && lot.IsResidentialLot && lot.GetObjects<Sims3.Gameplay.Objects.PublicRoomMarker>().Length > 0) { sCbAptFlagLines++; DiagLine("cloudedborn: apartment-flag lot=0x" + id.ToString("X16") + " flag=" + lot.HasVirtualResidentialSlots + " prestart=" + k.PreStart); }
                      lot.UpdateCachedValues(true); lot.MakeLotMetricsDirty(); lot.RefreshObjectCaches(); CbMailboxFixup(lot);
                      // §43.4 / §43.6 G5 / §60 B3: EA's world-load venue step ran on 0 objects (untagged lots' type and sub type, pet bowls):
                      // an untagged lot gets EA's count with the stored type checked first, then the venue step is redone (idempotent public-meta add)
                      if (lot.LotType != LotType.Residential && lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined) { CbVenueRecount(lot, k.Flags); }
                      CbVenueReplay(lot, id); }
                catch (Exception x) { DiagLine("cloudedborn: recompute lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            }
            // docs/370 §166: EA's master-change push again for dependents whose master reference came back equal (kCloudedMasterPush),
            // then their state against the mark / page-out; a difference fails this page-in's census (born and re-cloud both read ReplayFail)
            try { k.ReplayFail += MrpPageIn(lot, id); } catch (Exception x) { DiagLine("clouded-masterpush: lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); k.ReplayFail++; }
            long pf1 = CbNowUs();
            // a lot re-clouded this session: checked against its census at re-cloud, not the world-file mark (CloudedRecloud.cs)
            sCbJudgeLate.Remove(id);   // a newer check of this lot judges for itself
            if (RcIsOut(id)) { sCbKept.Remove(id); TsAfter(id); RcFinish(k, lot); long pfr = CbNowUs(); PcFinish(k, pf0, pf1, pfr, pfr); if (lot != null) Ft4Orphans(lot, "page-in"); return true; }   // re-cloud check = reattach + census, then the §54.3 catch-up from the page-out clock (RcFinish)
            // rc1219 C2: a lot EA's ensure still holds (its objects' scripts not started at the check ceiling) is judged by CbEnsureLate
            // once ready (or after kJudgeLateLooks looks, or at a save); judged now its census misses what the start-up creates
            if (!CloudedCore.JudgeDue(lot == null || !sCbEnsureHeld.ContainsKey(id), sSaveBarrier, 0))
            {
                sCbJudgeLate[id] = k;
                DiagLine("cloudedborn: judge-late lot=0x" + id.ToString("X16") + " passes=" + k.Passes);
                return false;
            }
            CbJudge(k, lot, pf0, pf1);
            return true;
        }

        // rc1219 C2: born page-ins whose judge waits for EA's ensure (CbFinish -> CbEnsureLate); session only
        static readonly Dictionary<ulong, CbCheck> sCbJudgeLate = new Dictionary<ulong, CbCheck>();
        static void CbJudgeLateRun(CbCheck k, Lot lot)
        {
            long t = CbNowUs();
            try { CbJudge(k, lot, t, t); } catch (Exception x) { SgFinishThrew(k, x); }
            MpQueue(k.Id, lot);
            SmLateRun(k.Id, "finish");
            MuDue();   // a mummy row of this lot can be given back now
        }

        // the born judge: census against the mark, save guard, then the catch-up (CbFinish now, or CbEnsureLate for a held lot)
        static void CbJudge(CbCheck k, Lot lot, long pf0, long pf1)
        {
            ulong id = k.Id;
            // without the random fruit, as the mark recorded it (docs/370 §16), and without the kept script spawns (§17)
            if (lot != null)
                try { CbTreasureCheck(lot, id); }   // §170: a spawn point's first roll this session (ours or EA's TravelComplete) is kept, not content
                catch (Exception x) { DiagLine("cloudedborn: treasure-check lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            CbLotState st = CbStateMk(lot, id, null, "pagein", CbCarryLedger(id));   // §104 R1 + R2, as the mark
            List<CloudedCore.FpRec> fpMark, fpNow = FpPageIn(lot, id, out fpMark);   // docs/370 §145: null unless kCloudedBornIdentity and a mark set
            if (fpMark != null && fpNow != null && sFpProof < 5) CbDiag("clouded-identity: kCloudedBornIdentity compared n=" + (++sFpProof) + " lot=0x" + id.ToString("X16") + " objects=" + fpNow.Count);
            CwtPassAdjust(id, st);   // §99: without what EA's dirty arrival pass did to the lot while its check waited
            CbPageInTreeMerged(id, st);   // §120 at a page-in (rerun-open-1209): EA's save-time tree merge ran while this check waited
            CbLeftDuringWait(id, st);   // §167: marked objects a Sim took off the lot while the check waited
            string sitProps = CbSitProps(lot, k, st);
            int twins = CbSettleKept(lot, id, st.Classes, st.Ids);
            int paired = CbPageInMovieSetPaired(id, st);   // §220.4: after the spot twin rule, so the paired mark id is no layer row there
            SgJudge(k, null, st, paired);   // save guard: judged once, here
            TsAfter(id);   // docs/370 §220.5d: after the set pieces are put back
            int count = st.Count;
            uint census = lot != null ? st.Census : 0, worth = st.Worth;
            bool refill = (k.Flags & 4) != 0;
            // §82: a re-cloud row of this session's save, reloaded: its row holds the native-vector count and RecloudCore census, not
            // the born formula (c1205c4 0x6C11001AFEEEF710 152/153 "diff none"): judged by its classes at the save
            bool rcRow = sRcSaved.ContainsKey(id);
            int markOut; if (!sCbMarkOut.TryGetValue(id, out markOut)) markOut = -1;
            // §143: a visiting Sim's inventory (its phone) sits in the lot vector, so the native count holds it while the mark (no Sim
            // there) did not; census and worth already leave it out (§84). r1c bp: 12 venue-arrival page-ins objects=N+1/N, diff none.
            // §170: the in-vector Sim content is out of st.Count at both ends (CbState), no page-in-only subtraction
            bool ok = k.ReplayFail == 0 && (refill || (rcRow ? RcReloadSame(id) && twins == 0 : CloudedCore.PageInCountSame(count, st.Outside, (int)k.N, markOut) && census == k.C && worth == k.W && twins == 0));
            if (sCbReloaded && sCbSaveBorn.Contains(id)) sCbReloadIn[id] = k.Rc == 0 || k.Rc == -21 ? ok : false;
            sCbPageIn[id] = k.Rc == 0 || k.Rc == -21 ? ok : false;   // §82.1: the no-reload round trip judges this check
            try { CslPageOneJudge(lot, id, sCbPageIn[id]); } catch (Exception x) { DiagLine("cloudedsaveload: pageone judge threw " + x.GetType().Name); }   // harness saveload-pageone: judged here, never in the call that started the page-in
            int rc = k.Rc == -21 && ok && !refill ? 0 : k.Rc;
            int[] c = PatchCounters();
            if (rc == 0) { c[6004]++; if (refill) c[6006]++; if (!ok) c[6010]++; }
            else c[6005]++;
            if (!ok && lot != null && k.WbdLeft > 0)   // §41.6: replayed data objects still leaving at the ceiling: not a verdict
                CbDiag("cloudedborn: wbd-pending lot=0x" + id.ToString("X16") + " left=" + k.WbdLeft + " passes=" + k.Passes + " objects=" + count + "/" + k.N);
            else if (!ok && lot != null)
            {
                List<string> mark, markLv;
                string diff = sCbMarkClasses.TryGetValue(id, out mark) ? CloudedCore.ClassDiff(mark, st.Classes) : "mark classes not in this session";
                string lvd = sCbMarkLv.TryGetValue(id, out markLv) ? CloudedCore.LevelDiff(markLv, st.Lv) : "mark classes not in this session";
                if (markLv != null) CbSumDiff(markLv, st.Lv);
                CbDiag("cloudedborn: differs lot=0x" + id.ToString("X16") + " rc=" + rc + (rcRow ? " rcrow" : "") + " objects=" + count + "/" + k.N + " outside=" + st.Outside + "/" + markOut + " census " + census.ToString("x8") + "/" + k.C.ToString("x8")
                    + " worth " + worth + "/" + k.W + (k.ReplayFail > 0 ? " replay-fail=" + k.ReplayFail : "") + " random=" + st.Rand + " simheld=" + st.SimHeld + "/" + st.SimHeldVec + " diff " + (diff.Length > 0 ? diff : "none") + " leveldiff " + (lvd.Length > 0 ? lvd : "none") + " classes " + CloudedCore.ClassList(st.Classes) + (sitProps.Length > 0 ? " situation-props=" + sitProps : ""));
                CbOowDiag(lot, id);
                // §145: identity diff of both sources (names every entry); classcount only when identity cannot be read
                string idl = null;
                bool capped = fpNow != null && sCbOdLogged[1] >= kCbOdLots;   // the §96 lot cap: counted in more-lots
                if (capped) sCbOdMore[1]++;
                else if (fpNow != null) { sCbOdLogged[1]++; try { idl = CloudedCore.IdentityDiff(id, "pagein", fpMark, fpNow, 24); } catch (Exception x) { DiagLine("cloudedborn: objdiff lot=0x" + id.ToString("X16") + " identity threw " + x.GetType().Name); } }
                if (capped) { }
                else if (idl != null) CbDiag(idl.Length > 0 ? idl : "cloudedborn: objdiff lot=0x" + id.ToString("X16") + " via=pagein none identity-equal basis=identity");
                else if (mark != null)
                {
                    List<CloudedCore.ObjRec> ma = new List<CloudedCore.ObjRec>();
                    foreach (string mc in mark) { CloudedCore.ObjRec mr = new CloudedCore.ObjRec(); mr.Class = mc; ma.Add(mr); }
                    List<string> mns; if (sCbMarkNoScript.TryGetValue(id, out mns)) CloudedCore.AddNoScript(ma, mns);   // §104 R3: native-only keys diff by key
                    CbObjDiff(lot, id, "pagein", ma, st, CbF(CbF(CbF(CbF(CbF("", "census", census.ToString("x8"), k.C.ToString("x8"), census != k.C), "worth", worth.ToString(), k.W.ToString(), worth != k.W), "level", lvd.Replace(' ', '_'), null, lvd.Length > 0), "random", st.Rand.ToString(), "0", st.Rand != 0), "objects", count.ToString(), k.N.ToString(), count != (int)k.N));   // §96: the mark holds classes only: counted by class, extras by id
                }
            }
            if (rc == 0 && ok && !refill) RcBornPassed(id);   // re-cloud D3 baseline: the census now equals the world file's
            CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + k.Why + " rc=" + rc + " ms=" + k.Ms.ToString("F1") + " passes=" + k.Passes + " objects=" + count
                + " vanilla=" + k.N + " random=" + st.Rand + (twins > 0 ? " twins=" + twins : "") + (k.ReplayFail > 0 ? " replay-fail=" + k.ReplayFail : "") + " worth=" + worth + " vanilla-worth=" + k.W + " census=" + (rc != 0 ? "none" : refill ? "refill" : ok ? "equal" : "differs") + (sitProps.Length > 0 ? " situation-props=" + sitProps : ""));
            if (k.Held > 0) CbDiag("cloudedborn: prestart-held lot=0x" + id.ToString("X16") + " held=" + k.Held + " started=" + sCbWorldStarted);   // §146
            long pf2 = CbNowUs();
            // §43.6 G6/G7: after the check (world-file state), what vanilla did to these objects while the lot was born
            if (rc == 0 && lot != null) CiPageIn(lot, id, st.Ids, st.Classes, "pagein");   // docs/370 sec. 65: ids against the mark, released holders reattached
            else if (lot != null) CiLotIn(id, k.Rc);   // the lot is in but its check differs (rc -21): released holders and parked urns go back all the same
            if (rc == 0 && lot != null) MgTombPageIn(id);   // docs/402 G2: ids destroyed in D go again (stable ids)   // docs/370 sec. 65: ids against the mark, released holders reattached
            // §54: then the objects' own missed alarms. §54.10 ordering: the time statues (§72, built as the last pass left them) and the
            // spawner catch-ups (docs/380 S5 / S9) add objects and alarms the replay must not see, so they wait for the run's end
            try { CphPageIn(lot, "pagein"); } catch (Exception x) { DiagLine("childplaceholder: page-in threw " + x.GetType().Name); }   // §4.4: a home the load left out (a parked alarm is live)
            CslAlarmBack(id, lot, rc == 0 && lot != null && CxOn());   // docs/418 §4.1: a save-load deferred lot's parked alarms, before its replay
            if (rc == 0 && lot != null) { CbDayReplay(lot, id); CxFail cf = delegate { CbCatchUpFailed(id, ok, refill); }; CxThen after = delegate { CtsReplay(lot, id); SwPageIn(lot); }; CxCatchUp(lot, id, cf, after); }
            PcFinish(k, pf0, pf1, pf2, CbNowUs());
            if (lot != null) Ft4Orphans(lot, "page-in");   // G1 belt (FarSimT4.cs), after every check of this page-in
        }

        static long CbNowUs() { uint u = SrcNowUs(); sCbClockUs += unchecked(u - sCbLastUs); sCbLastUs = u; return sCbClockUs; }

        static bool CbBackedOff(ulong id) { long t; return sCbBackoff.TryGetValue(id, out t) && CbNowUs() < t || Ga2Held(id); }   // sGa2Pin: test-only gapa2-pin (CloudedGapsA2.cs), 0 unless a repro armed it

        // every born lot (Edit Town) or every vacant one (Play Flow, move dialog, NPC pick), now
        static void CbPageAll(string why, bool vacantOnly, LotManager.LotPredicate structural)
        {
            if (CbCount() <= 0) return;
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) ids.Add(CloudedIc.Id(i));
            int ep = sCbEpoch;
            foreach (ulong id in ids)
            {
                if (ep != sCbEpoch) break;
                // docs/370 §44: port units page in with the vacant homes (the move dialog's port pick lists loaded gangways only)
                uint fl = CloudedIc.Expect(Lo(id), Hi(id), 3);
                if (vacantOnly && (fl & 2) == 0 && CloudedHouseboatsCore.UnitOf(CloudedIc.Expect(Lo(id), Hi(id), 5)) == 0) continue;
                Lot lot = LotManager.GetLot(id);
                if (structural != null && lot != null && !structural(lot)) continue;
                if (CbBackedOff(id) || CbIndex(id) < 0) continue;
                try { if (CbPageIn(id, why)) PatchCounters()[6007]++; }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { ShortcutLog("cloudedborn: " + why + " page-in lot 0x" + id.ToString("X16") + " threw " + x.GetType().Name); }   // the other lots still load
            }
        }

        // docs/370 §60 B4: page in every born lot EA's venue placement can target (CloudedCore.EpVenueTargets), before EA reads it.
        // Parse/Shutdown only when EA's own table is not loaded (EA parses again itself; a second Parse would double its rows).
        static readonly int[] sEpAlwaysMissing = { (int)CommercialLotSubType.kSmallPark, (int)CommercialLotSubType.kBigPark,
            (int)CommercialLotSubType.kEP2_ConsignmentStore, (int)CommercialLotSubType.kEP2_FireStation, (int)CommercialLotSubType.kEP2_Junkyard,
            (int)CommercialLotSubType.kEP2_Salon, (int)CommercialLotSubType.kEP3_DiveBarCriminal };
        static int sCbEpRuns, sCbEpBorn;   // harness check "venuetype"
        // EA's candidate lots (CloudedCore.EpVenueTargets) and its venue types; null = unknown (thrown)
        static List<ulong> CbEpTargetList(string why, out int rows, out int[] venueTypes)
        {
            List<ulong> targets = null;
            rows = 0; venueTypes = new int[0];
            bool own = InWorldSubState.AutoVenuPlacementData.sAutoVenuPlacementData == null;
            try
            {
                if (own) InWorldSubState.AutoVenuPlacementData.Parse();
                string w = World.GetWorldFileName();
                List<InWorldSubState.AutoVenuPlacementData> list;
                if (!InWorldSubState.AutoVenuPlacementData.GetPlacementDataListForWorldName(w, out list) || list == null) targets = new List<ulong>();
                else
                {
                    List<int> types = new List<int>(); List<ulong> lots = new List<ulong>();
                    foreach (InWorldSubState.AutoVenuPlacementData row in list)
                    {
                        if (types.Contains((int)row.VenuType)) continue;
                        InWorldSubState.AutoVenuPlacementData d = InWorldSubState.AutoVenuPlacementData.GetPlacementDataByWorldName(w, row.VenuType);   // EA's pick
                        if (d == null) continue;
                        types.Add((int)row.VenuType); lots.Add(d.LotId);
                    }
                    List<int> world = new List<int>();
                    foreach (object o in LotManager.AllLots) { Lot l = o as Lot; if (l != null && l.LotType == LotType.Commercial) world.Add((int)l.CommercialLotSubType); }
                    rows = types.Count; venueTypes = types.ToArray();
                    targets = CloudedCore.EpVenueTargets(venueTypes, lots.ToArray(), world.ToArray(), sEpAlwaysMissing);
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: " + why + " threw " + x.GetType().Name); targets = null; }
            finally { if (own) try { InWorldSubState.AutoVenuPlacementData.Shutdown(); } catch (Exception) { } }
            return targets;
        }
        static void CbEpVenues(string why)
        {
            if (CbCount() <= 0) return;
            sCbEpRuns++;
            int rows; int[] types;
            List<ulong> targets = CbEpTargetList(why, out rows, out types);
            if (targets != null && why == "ep venue placement") CiEpTargets(targets, types, GameStates.IsNewGame, sEpAlwaysMissing);   // ids op: EA rebuilds these lots
            if (targets == null) { CbDiag("cloudedborn: " + why + " targets unknown: page all"); CbPageAll(why, false, null); return; }
            int born = 0;
            // before the page-ins below: they must not count as "not born"
            List<ulong> unmarked = CloudedReentryCore.EpUnmarked(ShortcutOn("cloudedborn"), sEvrPlacing, GameStates.IsNewGame, why == "ep venue placement", targets, id => CbIndex(id) >= 0);
            if (unmarked != null) { sEvrKept.AddRange(unmarked); sEvrPlacing = true; }
            if (unmarked != null) CbDiag("cloudedborn: ep-venue unmarked new game targets=" + unmarked.Count);
            foreach (ulong id in targets) if (CbIndex(id) >= 0) { born++; CbFirst(LotManager.GetLot(id), why); }
            sCbEpBorn += born;
            CbDiag("cloudedborn: " + why + " rows=" + rows + " targets=" + targets.Count + " born=" + born);
        }

        // >>> docs/405 §9 kCloudedDestroyGate: our own destroy loops raise the native-event depth (CbPageIn / flush asks inside wait
        // for the next CbStep, NevDefers); the native destroy's only managed entry is event 0x13, gated at World.OnObjectPendingDestruction
        const int kDgDeferred = 6271, kEvrHanded = 6272, kEvrDone = 6273, kEvrRefused = 6274, kRcAnsKept = 9580, kEvrSaveCut = 9586;
        static string CbDestroyEnter() { return CloudedReentryCore.DestroyEnter(Instantiator.kCloudedDestroyGate, sCbNativeEv); }
        static void CbDestroyLeave(string t) { CloudedReentryCore.DestroyLeave(t, sCbNativeEv); }
        static void CbDestroyGated(GameObject g) { string t = CbDestroyEnter(); try { g.Destroy(); } finally { CbDestroyLeave(t); } }
        // <<< docs/405 §9

        // >>> docs/405 §10 kCloudedEpVenueRecloud: B4 targets kept loaded on a new game (CbMark, EpMarkKeep) re-cloud once EA's
        // PlaceRequiredEPVenues returned: queued in RequiredHook, handed to the re-cloud job (RcOut: household / selected / unknown-scope
        // refusals) one at a time from CbStep once the game is live. No timer: the trigger is EA's return; retries use the job's own gap.
        static readonly List<ulong> sEvrKept = new List<ulong>(), sEvrQueue = new List<ulong>();
        static ulong sEvrRunning;
        static bool sEvrPlacing;   // the mark ran on a load where EA places its required venues (new game, its own gate)
        static long sEvrFirst, sEvrDue, sEvrGiven, sEvrPageInT0;   // sEvrPageInT0: first try of a lot refused for a page-in, 0 = none
        // lotlimit-takeout-1220: also at world quit; CbMark runs only on a new game's first mark, so a save load kept the last world's
        // handed lot and its first-try time (queued-take-out lot=0x7D6F001A00D62480 ms=84234 on the first "in flight" answer after a reload)
        static void EvrReset() { sEvrKept.Clear(); sEvrQueue.Clear(); sEvrRunning = 0; sEvrDue = 0; sEvrFirst = 0; sEvrGiven = 0; sEvrPlacing = false; sEvrJob = null; sEvrLost = false; sEvrPageInT0 = 0; }
        static void EvrQueue()
        {
            if (!CloudedReentryCore.EpQueue(Instantiator.kCloudedEpVenueRecloud, sEvrPlacing, true, sEvrKept.Count)) return;
            sEvrQueue.AddRange(sEvrKept); sEvrKept.Clear();
            CbDiag("cloudedborn: ep-venue recloud queued=" + sEvrQueue.Count + " (EA placement returned)");
            CbEnsureTask();
        }
        static string sEvrJob;   // the op string we handed (another holder of sRcJob means ours ended)
        static bool sEvrLost;    // this lot's job already ended once without an answer (CloudedReentryCore.EpAfter)
        static int sEvrCuts;     // times a save cancelled this lot's re-cloud (CloudedReentryCore.EpSaveCut)
        // savematrix-slot4-1221: harness-only race test (off; the repro sets it by reflect_set): hold the read until another job has
        // the slot (CloudedReentryCore.EpRaceHold), and log slice-flush / second-pass feed waits (RcSliceFlush, Cb2FeedStep)
        public static bool sEvrRaceTest;
        static long sEvrEndSeen;
        static void EvrStep()
        {
            if (sEvrRunning != 0)
            {
                ulong id = sEvrRunning;
                bool ours = sRcJob == sEvrJob;
                if (!ours && CloudedReentryCore.EpRaceHold(sEvrRaceTest, sRcJob == null, sEvrEndSeen, CbNowUs()))
                {
                    if (sEvrEndSeen == 0) { sEvrEndSeen = CbNowUs(); DiagLine("cloudedborn: ep-venue race-test holds read lot=0x" + id.ToString("X16") + " until another job has the slot"); }
                    return;
                }
                string ans = ours ? null : RcAnswerOf(sEvrJob);
                if (sEvrRaceTest && !ours) DiagLine(CloudedReentryCore.EpRaceRead(id, sRcJob, ans));   // log only
                bool lost = ans == null;
                int a = CloudedReentryCore.EpAfter(ours, CbIndex(id) >= 0 || RcIsOut(id), !lost, sEvrLost, SaveAllCore.After(ans, sEvrFirst, CbNowUs()));
                if (a == 3) return;
                // a save cut restarts the lot's wait clock (the frozen slice and the save do not use up its 60 s take-out retry window)
                if (a == 1 && CloudedReentryCore.EpSaveCut(ans, sEvrCuts)) { a = 2; sEvrCuts++; sEvrFirst = CbNowUs(); PatchCounters()[kEvrSaveCut]++; DiagLine("cloudedborn: ep-venue recloud lot=0x" + id.ToString("X16") + " cut by the save, handed again after it"); }
                if (a != 3 && a != 0)
                {
                    long t0 = sEvrPageInT0 != 0 ? sEvrPageInT0 : sEvrFirst;
                    if (CloudedReentryCore.EpPageInAgain(ans, t0, CbNowUs())) { a = 2; sEvrPageInT0 = t0; sEvrFirst = CbNowUs(); }
                }
                sEvrRunning = 0; sEvrJob = null;
                if (a == 0) PatchCounters()[kEvrDone]++;
                else if (a == 2) { if (lost) sEvrLost = true; sEvrQueue.Insert(0, id); sEvrDue = CbNowUs() + (lost ? 1 : RecloudCore.RetryGapUs(CbNowUs() - sEvrFirst)); return; }
                else PatchCounters()[kEvrRefused]++;
                DiagLine("cloudedborn: ep-venue recloud lot=0x" + id.ToString("X16") + " " + (a == 0 ? "out" : "stays in: " + (lost ? "answer lost to " + (sRcJob ?? "none") : ans)));
                return;
            }
            if (sEvrQueue.Count == 0 || !CloudedReentryCore.EpHand(GameStates.IsLiveState, sRcJob == null, sSaveBarrier || SaveInProgress(), sEvrDue, CbNowUs())) return;
            if (CloudedReentryCore.EpPageInHold(sEvrPageInT0, sSpiFlight, CbNowUs())) return;
            ulong next = sEvrQueue[0]; sEvrQueue.RemoveAt(0);
            if (LotManager.GetLot(next) == null) { PatchCounters()[kEvrRefused]++; sEvrDue = 0; return; }   // the next lot is a fresh one
            if (sEvrDue == 0) { sEvrFirst = CbNowUs(); sEvrPageInT0 = 0; sEvrLost = false; sEvrGiven = 0; sEvrCuts = 0; }   // a fresh lot (not a retry)
            else { long back = CloudedReentryCore.GiveBack(sEvrDue, sEvrGiven, CbNowUs()); sEvrFirst += back; sEvrGiven += back; }
            sEvrDue = 0;
            sEvrRunning = next; sEvrEndSeen = 0; PatchCounters()[kEvrHanded]++;
            sEvrJob = "recloud:0x" + next.ToString("X16");
            RcHand(sEvrJob, sEvrFirst);   // AW33: the take-out wait counts from this lot's first try
        }
        // <<< docs/405 §10

        public class CbEpVenueHook
        {
            public void RequiredHook()
            {
                try { if (InWorldSubState.ShouldPlaceRequiredEPVenues()) CbEpVenues("ep venue placement"); }   // EA's own first gate
                catch (Exception x) { ShortcutLog("cloudedborn: ep venue placement threw " + x.GetType().Name); }
                RequiredOrig();
                try { EvrQueue(); } catch (Exception x) { ShortcutLog("cloudedborn: ep-venue recloud queue threw " + x.GetType().Name); }   // docs/405 §10: after EA's placement returned
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public void RequiredHook_v036()
            {
                try { if (InWorldSubState.ShouldPlaceRequiredEPVenues()) CbEpVenues("ep venue placement"); }   // EA's own first gate
                catch (Exception x) { ShortcutLog("cloudedborn: ep venue placement threw " + x.GetType().Name); }
                RequiredOrig();
            }
            public void RequiredOrig() { } // receives InWorldSubState.PlaceRequiredEPVenues's original body

            public void WizardHook()
            {
                try
                {
                    WorldType t = GameUtils.GetCurrentWorldType();   // EA's own first gate of PlaceLotWizardCheck
                    if (!GameStates.IsNewGame && (t == WorldType.Base || t == WorldType.Downtown) && GameStates.PrevInWorldStateId == InWorldState.SubState.None
                        && !GameStates.WorldMoveRequested) CbEpVenues("ep venue wizard");
                }
                catch (Exception x) { ShortcutLog("cloudedborn: ep venue wizard threw " + x.GetType().Name); }
                WizardOrig();
            }
            public void WizardOrig() { } // receives InWorldSubState.PlaceLotWizardCheck's original body
        }

        static void CbFirst(Lot lot, string why)
        {
            FpoFirst(lot, why);   // docs/399 sec. 10.2 O3-a: a lot in F is given back live before the reader changes it (F lots are not clouded: before the CbCount gate)
            if (lot != null) SpiActivate(lot.LotId, "sync");   // also for the last clouded lot: its row is gone, its objects are still hidden
            if (lot == null || CbCount() <= 0) return;
            SpiActivate(lot.LotId, "sync");   // docs/384: a reader that needs the lot now (move-in, real estate) sees it whole
            try { if (CbIndex(lot.LotId) >= 0 && CbPageIn(lot.LotId, why)) PatchCounters()[6007]++; }
            catch (Exception x) { ShortcutLog("cloudedborn: " + why + " threw " + x.GetType().Name); }
        }

        // the live must-load scan (once a second): lots whose live facts are not cloudable go to sCbMust
        // docs/1008: page-in requests of another module ([Clouded] PageInRequests, Apex lot streaming), drained once per scan;
        // a requested lot counts as camera-near this scan, so Decide's gates and the normal page-in decide. Older ts3native: none.
        static Dictionary<ulong, bool> sCbReq = new Dictionary<ulong, bool>();
        static bool sCbNoReq;
        static void CbDrainRequests()
        {
            sCbReq.Clear();
            if (sCbNoReq) return;
            try { for (int i = 0; i < 64; i++) { ulong r = CloudedIc.TakeRequest(); if (r == 0) break; sCbReq[r] = true; } }
            catch (Exception) { sCbNoReq = true; }
        }

        static void CbScan()
        {
            sCbMust.Clear();
            RkScanBegin();   // docs/1003: NPCs inside kept rabbit holes do not page their lot in
            try { CbScanBody(); } finally { sRkScan = null; }
        }

        // docs/1056 step 1 (TK-T2, lane T3): the 1 s scan's cost, as "clouded: cost scan" and "clouded: cost cleararea" 60 s summaries
        // (CxAdd: calls = scans, us = their total, so us / calls = us per scan; same 200-line cap as the other cost lines) and two
        // names-only max counters. cleararea = the scan's ClearArea calls (UdLive) of that scan, n = how many.
        static bool sCbInScan;
        static long sCbScanClearUs, sCbScanMaxUs, sCbScanClearMaxUs;
        static int sCbScanClears;
        static void CbScanTimed()
        {
            long scanT0 = CbNowUs(); sCbScanClearUs = 0; sCbScanClears = 0; sCbInScan = true;
            try { CbScan(); } finally { sCbInScan = false; CbScanCost(CbNowUs() - scanT0); }
        }
        static void CbScanCost(long us)
        {
            try
            {
                CxAdd("scan", CbCount(), 0, 0, us);
                CxAdd("cleararea", sCbScanClears, 0, 0, sCbScanClearUs);
                if (CostLinesCore.NewMax(sCbScanMaxUs, us)) { sCbScanMaxUs = us; CostCounter(CostLinesCore.kSlotScanMaxUs, us, true); }
                if (CostLinesCore.NewMax(sCbScanClearMaxUs, sCbScanClearUs)) { sCbScanClearMaxUs = sCbScanClearUs; CostCounter(CostLinesCore.kSlotClearAreaScanMaxUs, sCbScanClearUs, true); }
            }
            catch (Exception) { }   // a cost line never changes the scan's outcome
        }
        static void CbScanBody()
        {
            CbDrainRequests();
            SgRepairScan();
            CbCountPendingSituations();
            Household hh = Household.ActiveHousehold;
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool future = GameUtils.IsFutureWorld();
            HpScanBegin(sims);   // docs/376 �11.6: household routes + camera eye (no-op when kCloudedHouseholdPlan is off)
            CbImposterGate(sims, active);
            AcScanBegin();   // docs/370 sec. 159 (G4)
            int n = CloudedIc.Count();
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedIc.Id(i);
                Lot lot = LotManager.GetLot(id);
                int r;
                CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                try
                {
                    if (lot == null) continue;   // gone from the world: nothing to fill (native logs it)
                    CldFacts(f, lot, hh, active, cam, sims, refs, refsKnown, CloudedWorldTypes.FutureRefuses(future, CwtOn(), sCwtHooked, lot.IsResidentialLot, CwtLivePickServed(lot.LotId)));
                    if (sCbReq.ContainsKey(id)) f.CameraNear = CloudedCore.kYes;   // docs/1008: requested by another module
                    if (f.HouseholdKnown == CloudedCore.kYes) CldScriptFact(f, lot, scriptRefs, scriptKnown);
                    // the lot's contents were judged by the mark; live, only who is near it or needs it can change the answer
                    f.Objects = (int)CloudedIc.Expect(Lo(id), Hi(id), 0); f.ObjectsScanned = CloudedCore.kYes; f.PinnedObject = null;
                    // the venue type is a content fact too: the mark stored it in the row or pinned the lot (never born), and a re-cloud
                    // keeps the loaded type. Live, a born lot reads its sub type as kCommercialUndefined (sv-rhaway-sp-c1205c: all 4
                    // Sunset Valley rabbit-hole lots, Fort Gnome's kMisc_NoVisitors included, paged in at Play as "untagged venue type")
                    f.UntaggedVenue = CloudedCore.kNo;
                    bool vac = (CloudedIc.Expect(Lo(id), Hi(id), 3) & 2) != 0;
                    bool keeps = (CloudedIc.Expect(Lo(id), Hi(id), 3) & CloudedCore.kFlagKeeps) != 0;   // docs/370 sec. 56: kept objects in use = page in
                    if (f.StoneLot == CloudedCore.kYes) f.StoneLot = CloudedCore.StoneRowFact(f.StoneLot, keeps, StoneRowCalm(lot));   // docs/370 §215.8: the calm kept stone alone does not page its lot in
                    r = CloudedCore.Decide(f, vac, VnOn());
                    if (HbUnitBorn(id) > 0) r = HbLive(lot, f, vac, r);   // docs/370 §44 unit member (its NPC homes go through UdLive)
                    else if (r != CloudedCore.kCloudable && UdOn() && !keeps && (UnloadDesimCore.Lifts(r) || (r == CloudedCore.kTombOrShell && f.ApartmentUnit == CloudedCore.kYes))) r = UdLive(lot, f, vac, r);   // docs/370 §42; §48 B2: a vacant apartment unit
                    if (r == CloudedCore.kCloudable) r = CbSpecialMust(lot, id);   // docs/370 sec. 70
                    if (r == CloudedCore.kCloudable) r = CbProxyMust(lot, id);   // docs/370 sec. 52: row-driven due rules
                    if (r == CloudedCore.kCloudable) r = HpMust(lot, id);   // docs/376 �11.6: household route-through, camera fly-over
                    if (r == CloudedCore.kCloudable) r = AcMust(id);   // docs/370 sec. 159 (G4): active-career lot of a household / instantiated Sim
                    if (r == CloudedCore.kCloudable) { r = CloudedCore.HeldGate(r, CldHeld(lot, hh)); if (r != CloudedCore.kCloudable) CbHeldBorn(id, r); }   // §167 hard check
                }
                catch (Exception) { r = CloudedCore.kUnknownFact; }
                if (r != CloudedCore.kCloudable) sCbMust.Add(new KeyValuePair<ulong, int>(id, r));
            }
        }

        // docs/370 12.3 (O4): situations new since the last scan whose lot is still born (a pending lot reads empty to EA code).
        // The set keeps only live situations, so it cannot grow past the game's own list. Counter [6011].
        static Dictionary<Sims3.Gameplay.Autonomy.Situation, bool> sCbSeenSit = new Dictionary<Sims3.Gameplay.Autonomy.Situation, bool>();
        static void CbCountPendingSituations()
        {
            try
            {
                Dictionary<Sims3.Gameplay.Autonomy.Situation, bool> now = new Dictionary<Sims3.Gameplay.Autonomy.Situation, bool>();
                foreach (Sims3.Gameplay.Autonomy.Situation s in new List<Sims3.Gameplay.Autonomy.Situation>(Sims3.Gameplay.Autonomy.Situation.sAllSituations))
                {
                    if (s == null) continue;
                    now[s] = true;
                    if (sCbSeenSit.ContainsKey(s)) continue;
                    Lot l = s.Lot;
                    if (l != null && CbIndex(l.LotId) >= 0) PatchCounters()[6011]++;
                }
                sCbSeenSit = now;
            }
            catch (Exception) { }
        }

        static void CbStep(double tickMs)
        {
            try { RsFrame(CbNowUs()); } catch (Exception x) { ShortcutLog("recskip: tick threw " + x.GetType().Name + ": " + x.Message); }
            int n = CbCount();
            FpoDirtyPoll(); FpoSpawnReplay();   // docs/399 S5: Build/Buy / Edit Town marks the active lot dirty
            SpiModeGate();   // docs/384 §6: travel, CAS, Buy / Build: a loading lot finishes now
            if (GameStates.IsWorldShuttingDown || GameStates.IsGameShuttingDown) return;
            try { SbSweep(System.Environment.TickCount); } catch (Exception) { }   // audit F2; selftest-pure-ok: compiled out of the PURE check, cloudedlistowed cuts only the owed list block
            try { ThFallback(); } catch (Exception) { }   // CloudedTravelHoldTraveler.cs
            try { SbHeldStep(System.Environment.TickCount); SbOweStep(); } catch (Exception x) { ShortcutLog("save-barrier: owed save threw " + x.GetType().Name); } // selftest-pure-ok: compiled out of the PURE check, cloudedlistowed cuts only the owed list block
            if (GameStates.IsTravelling)
            {   // first visit without a base camp: Edit Town opens before the arrival ends. Page-ins only, their checks run after the arrival
                if (n > 0 && !sSaveBarrier && GameStates.IsEditTownState) { CbClock(); CbPageAll("edit town", false, null); }
                return;
            }
            MrpLaterStep();   // docs/370 §166: unknown-scope page-ins re-pushed once there is an active household
            EvrStep();   // docs/405 §10: EP-venue targets kept for EA's placement re-cloud (before ScStep / RcStep: hands its lot when the job is free)
            ScStep();   // docs/370 §67: the save-complete re-cloud hands its next lot to the re-cloud job
            BuSaveDetach();   // docs/370 §71.4: parked urns leave the groups again once the save is written
            long rt0 = sRtPending != 0 ? CbNowUs() : 0; long sc0 = ScCostT0();   // docs/1056 H1   // docs/416 §5: a triggered job's cost per step (counter 6280)
            RcStep();   // a queued harness re-cloud (docs/370 §29), before the fill: it needs no born lot left
            if (rt0 != 0) RtJobCost(CbNowUs() - rt0); ScCost(sc0);
            RtStep();   // docs/416: the in-play re-cloud trigger reads its ended job, else may queue the next one
            OsStep();   // docs/12392: the other Sims leave a far unseen lot (off: one bool)
            MuStep();   // tomb mummies waiting in a row come back; not under the other-Sims switch
            RvStep();   // docs/12387: visitor counter, read-only (off: one bool)
            if (sCiScan != null && RecloudCore.StepRuns(true, RcPaused(), sSaveBarrier || SaveInProgress())) CiStaticStep();   // triage 1209: the deferred static scan, 10 ms a step
            PcFrame(tickMs);   // docs/384 §7: frame times for the f0 window and the 10 frames after a finished page-in
            SpiRevealAtUnpause();   // docs/384 §13.2: lots loaded in a pause come back in the first unpaused frame
            if (sCbChecks.Count > 0 && !sCbFreezeChecks) { sCdOwn++; try { CbRunChecks(); } finally { sCdOwn--; } }   // also after the last born lot is in; replays are our own ops (§49)
            if (sCbEnsureHeld.Count > 0) { sCdOwn++; try { CbEnsureLate("step", false); } finally { sCdOwn--; } }   // sec. 233: held lots asked again (objects it makes are ours)
            long mt0 = CbNowUs();
            CxTick(mt0);   // docs/389 R2 summary lines
            CxPump();   // docs/370 §54.10: one slice of the oldest open catch-up run
            MtSweep();  // docs/370 sec. 62 map tags of lots paged in by any path reattach
            PcMt(mt0);
            RhTick();   // docs/370 sec. 52.5 held jobs rebound once their rabbit holes are in
            RhHhTick();   // docs/370 sec. 74 household commute log + late-wait record (no-op when off)
            FcL1LoadRepair();   // once per world, before UdTick's first detach (FarCareerL1.cs)
            UdTick();   // docs/370 §42 walk-offs in flight
            MpStep();   // docs/376 §11.12 GC-11 mod placed-in-lot replay (off unless kCloudedModPlaced)
            SgStep();   // docs/370 §106 spawn gate, class B creates (off unless kCloudedSpawnGate)
            Cb2Step();   // docs/370 §187 second mark pass once the household is known (off unless kCloudedSecondMark)
            HlStep();   // docs/370 §174: docked NPC houseboats to the unit re-cloud, after the second pass and its feed
            StRcStep();   // docs/370 §215.3 stone lot keep re-cloud, once per load after the §187 pass (kCloudedKeepWeatherStone)
            CdStep();   // docs/370 §49 create detector (off unless kCloudedCreateDetect)
            CiGhostTick();   // docs/370 §65.11 urn ghosts waiting to go off screen
            VnArrivalStep();   // docs/370 §203: H8 arrivals queued in EA's native lot event run here, before cloudedarrive's own waits
            CaStep();   // docs/391 MP-1 cloudedarrive: far takes and deferred page-ins of arrivals on clouded lots
            CtsTick();  // docs/370 §61 a held time-statue type changed holder: its lot pages in first
            // docs/384 §4 P4: the ring's last member paged in leaves no clouded row, so the PlStep below never ran again and the lot
            // stayed "requested" and held (preload-ring-sv-1207 c1207r2f: recloud in why=preload, done=0 for 10 min); with no row
            // PlStep only counts done and releases members (no join, empty seam queue)
            SpiPurgeStale();   // docs/370 stale queued entry: before the early return, so the pipeline clears with no clouded row left
            if (n <= 0 && !sSaveBarrier && GameStates.IsLiveState) PlStep(tickMs);
            if (n <= 0 || sSaveBarrier) return;   // §53 S3: a save waits for the pending checks; no new page-in starts meanwhile
            CbClock();
            if (GameStates.IsEditTownState) { CbPageAll("edit town", false, null); return; }
            if (GameStates.IsPlayFlowState) { CbPageAll("play flow", true, null); return; }
            if (!GameStates.IsLiveState) return;
            HbSplitCheck();   // docs/370 §44: once per session, a unit split at load pages in
            long now = CbNowUs();
            if (now >= sCbNextScan) { sCbNextScan = now + 1000000; CbScanTimed(); SmLateRun(0, "tick"); }   // docs/1056 step 1: CbScan, timed
            NevStep();   // docs/405 §3: flushes held back inside a native event
            if (CbAfterFlushStep()) return;   // one per frame, before the must-loads
            while (sCbMust.Count > 0)
            {
                ulong id = sCbMust[0].Key; int r = sCbMust[0].Value; sCbMust.RemoveAt(0);
                if (CbBackedOff(id) || CbIndex(id) < 0) continue;
                if (r == CloudedCore.kUnknownFact || r == CloudedCore.kNoHousehold) PatchCounters()[6009]++;   // unknown scope counts as household
                if (SpiOn() && !CslDeferred(id)) { SpiWantLot(id, CloudedSlicedCore.kPrioCamera, CbNowUs(), 0, false, "must-load: " + CloudedCore.Name(r)); continue; }   // docs/384: queued, deadline now
                CbPageIn(id, "must-load: " + CloudedCore.Name(r));
                return;   // one per frame
            }
            bool spiPaused = Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause;
            if (SpiAny() && (!spiPaused || SpiPlayerPaused()) && SpiStep(tickMs, spiPaused)) return;   // docs/384: one lot per frame; a player pause loads hidden (§13.2); §154: a floor lot with P1 off too
            if (CdPageOne()) return;   // §49: a lot an object was created on, fail-closed, one per frame
            if (PlStep(tickMs)) return;   // docs/384 §4 P4 preload ring (off unless kCloudedPreload): before the pause line, so gated time counts
            if (sCbHold || Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause) return;   // background fill: never while paused (or held)
            // docs/389 S2 (row 6): with the sliced queue busy the scan's answer was thrown away (SpiWantLot below only when it is
            // idle): skipped; the clock is read once for the scan (CbBackedOff read it per row)
            if (sSpiQueue.Count != 0 || sSpiFlight != 0) { CxSkip("fill"); return; }   // §154: with P1 off only a floor lot is in the pipeline: one at a time
            ulong best = 0; float bestD = float.MaxValue;
            Vector3 cam = CameraController.GetTarget();
            long fillNow = CbNowUs();
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedIc.Id(i);
                // a re-clouded lot comes back on a must-load, never by the fill; nor one whose sliced drop is still running (its row is
                // written before the last slice: preload-ring-sv-1207 c1207r2c, the fill flushed the drop and paged the lot straight back in)
                long bo; if ((sCbBackoff.TryGetValue(id, out bo) && fillNow < bo) || RcIsOut(id) || RcSlicing(id) || Ga2Held(id)) continue;
                Lot lot = LotManager.GetLot(id);
                float d = lot == null ? float.MaxValue - 1 : CldDist(cam, lot);
                if (d < bestD) { bestD = d; best = id; }
            }
            CxAdd("fill", n, n, n + 1, CbNowUs() - fillNow);
            if (best == 0) return;
            if (SpiOn() && !CslDeferred(best)) { if (sSpiQueue.Count == 0 && sSpiFlight == 0) SpiWantLot(best, CloudedSlicedCore.kPrioFill, long.MaxValue, bestD, true, "fill"); return; }   // docs/384: the fill is a preload
            double need = CloudedCore.EstimateMs((int)CloudedIc.Expect(Lo(best), Hi(best), 0));
            bool floor;
            if (!CloudedCore.SlackGo(ref sCbBank, ref sCbFillLastUs, tickMs, need, fillNow, SlackFloorLive(), out floor)) return;
            CxStart("fill", floor);
            if (floor) { SlackFloorNote("fill", fillNow); SpiFloorStart(best, "fill", "fill", tickMs, bestD); return; }   // docs/370 §154: sliced, never a whole lot in one frame
            long t0 = CbNowUs();
            CbPageIn(best, "fill");
            sCbBank -= (CbNowUs() - t0) / 1000.0;
        }

        // how many of these lots wait in sCbAfterFlush (harness recloud-in answer)
        static int CbAfterFlushCount(List<ulong> ids) { int n = 0; foreach (ulong id in ids) if (sCbAfterFlush.Has(id)) n++; return n; }

        // one line and one count for every limit of CloudedLimits; end: "finished", "rolled back" or "refused"
        static void LimitHit(string what, ulong id, long ms, long limitMs, string end)
        {
            PatchCounters()[CloudedLimits.kCtrLimit]++;
            DiagLine(CloudedLimits.Line(what, id, ms, limitMs, end));
        }

        // a deferred one-shot page-in (sCbAfterFlush) whose flush settle window is over pages in now. True = one was tried this frame.
        static bool CbAfterFlushStep()
        {
            ulong id; string why;   // RecloudCore.AfterFlush.Next: an entry paged in by another path meanwhile leaves
            if (!sCbAfterFlush.Next(delegate (ulong k) { return CbIndex(k) >= 0; }, RcSinceFlushUs,
                delegate (ulong k) { return CbBackedOff(k) || SgHold(k); }, out id, out why)) return false;   // a held lot (no second load allowed) stays queued and blocks nobody
            if (sNevPaged.Remove(id)) PatchCounters()[kNevRun]++;   // docs/405 §3: a page-in the native-event gate held back
            if (CbPageIn(id, why + " (after flush)")) { sCbAfterFlush.Done(id); return true; }
            int f;
            if (CbBackedOff(id) && sCbFails.TryGetValue(id, out f))
            {
                PatchCounters()[CloudedLimits.kCtrRequeued]++;
                DiagLine("cloudedborn: pagein-queued FAILED lot=0x" + id.ToString("X16") + " why=" + why + " failed=" + f + ", stays queued (" + sCbAfterFlush.Count + ")");
            }
            return true;
        }

        // real-time loop (Sleep(0): once a frame, also while paused); ends with the world
        class CbTask : Task
        {
            readonly int mEp;
            public CbTask(int ep) { mEp = ep; }
            public override void Simulate()
            {
                int ep = mEp;
                long last = CbNowUs();
                try
                {
                    while (RecloudCore.TaskRuns(ep, sCbEpoch, GameStates.IsWorldShuttingDown))
                    {
                        long now = CbNowUs();
                        double tickMs = (now - last) / 1000.0;
                        last = now;
                        CbListStep(now);
                        try { CbStep(tickMs); }
                        catch (Exception x) { ShortcutLog("cloudedborn: step threw " + x.GetType().Name + ": " + x.Message); }
                        SaveSleep(0);
                    }
                }
                finally { if (sCbTaskEp == ep) sCbTaskEp = -1; }
            }
        }

        // harness check (reflect_call Ts3Fixes.Fixes.CloudedBornCheck): "status" = born lots left; "npcpick" = EA's NPC
        // move-in pick (null predicate), which pages every vacant born lot in first
        // harness until: born lots left plus page-in checks still queued (-1 native off); frozen checks (pageinsave) wait for the save
        public static int CloudedBornLeft() { int n = CbCount(); return n < 0 ? n : n + (sCbFreezeChecks ? 0 : sCbChecks.Count); }

        public static string CloudedBornCheck(string op)
        {
            if (op == "catchuprecloud") op = "recloud:0x" + sCxPick.ToString("X16");   // docs/clouded-mutations-objtime.md §4 repro: re-cloud the catch-up pick
            if (op.StartsWith("walk-")) return WsCheck(op);
            if (op == "fading") return UdFadingCheck();
            if (op == "careers" || op == "careers-base") return CbCareersCheck(op == "careers-base");
            if (op == "rhsettle") return RhSettleCheck();   // docs/370 sec. 201 (CloudedCareersSettle.cs)
            if (op == "careers-picks") { CkNotePicks(sCbPickSeen); return "cloudedborn: careers picks seen " + sCbPickSeen.Count; }   // before a repro step changes a household job
            if (op == "rhhh" || op == "rhhhreaders" || op == "commute" || op == "commute-base") return RhHhCheck(op);   // docs/370 sec. 74 (CloudedRabbitHoleHousehold.cs)
            if (op == "rhlive" || op == "rhquery" || op == "rhjoblist" || op == "rhrecloud") return RhLiveCheck(op);
            if (op == "rhgate" || op == "rhactive" || op.StartsWith("rhgate-") || op.StartsWith("rhunseen") || op.StartsWith("rhjoin:")) return RhGateCheck(op);   // docs/370 sec. 159 (CloudedRhGate.cs)
            if (op == "secondpass") return Cb2Status();   // docs/370 sec. 187 (CloudedSecondMark.cs)
            if (op == "maptagstats") return MtStats();   // docs/370 sec. 62 (CloudedMapTag.cs)
            if (op == "maptagprobe") return MtProbe();
            if (op == "maptagreset" || op == "maptagpos" || op == "maptagpos-base") return MtCheck(op);
            if (op == "rhaway") return RhAwayStats();   // docs/370 sec. 77 (CloudedRhAway.cs)
            if (op == "prosports-join") return RhAwayProSportsJoin();
            if (op == "prosports-join-result") return RhAwayProSportsJoinResult();
            if (op == "rhqstats") return RhqStats();   // docs/370 sec. 69 (CloudedRhQuery.cs)   // docs/370 sec. 68 (CloudedRabbitHoleLive.cs)   // docs/370 sec. 52.5 (CloudedProxy.cs)
            if (op != null && (op.StartsWith("recloud-lottype") || op.StartsWith("recloud-melt:"))) return SmHarness(op);   // docs/370 sec. 161 (both arms run Born=1; reference = recloud-lottype-m18:off)
            if (op != null && op.StartsWith("edittown-lottype")) return FpoEtOp(op);   // docs/399 sec. 16 (CloudedFrozenPageOut.cs): Edit Town lot type through the UI entry
            if (op == "masterpush-setup") return MrpSetup();   // docs/370 §166.6 harness: stereo + broken wall speaker on a deferrable lot
            if (op != null && op.StartsWith("masterpush:")) return MrpOp(op);   // docs/370 §166 (CloudedMasterPush.cs; also with born off)
            if (op != null && op.StartsWith("festival-")) return FlHarness(op);   // docs/370 §164
            if (op != null && op.StartsWith("destroygate-probe:")) return DgProbe(op.Substring(18));   // docs/405 §26: test-only, switch dgprobetest
            if (op == "farcensus") return UhCensus();
            if (op == "farcbcensus") return FcbCensus();   // docs/1041 §16 census, read only, switch farcost (FarCbCensus.cs)   // far smoke: far share of the town and the reasons, read only (also with born off)
            if (op == "farcbtake") return FcbTakeState();   // docs/1041 §3-§4 take build: counters + armed Sims (FarChildBeeper.cs), read only
            if (op != null && op.StartsWith("farcbtake-arm:")) return FcbTakeArm(op.Substring(14));   // test only: far-take one NPC home with a child / a paged doctor or cop
            if (op != null && op.StartsWith("etctest-")) return EtcTestOp(op);   // test only (ErrorTrapCloud.cs), also at the main menu
            int n = CbCount();
            if (n < 0) return "cloudedborn: REFUSED native born not live";
            // re-cloud on demand (docs/370 §75, CloudedRecloud.cs): recloud[:<hex id>], recloud-in[:<hex id>], recloud-spawn, recloud-status
            if (op != null && op.StartsWith("recloud-lottype")) return SmHarness(op);   // docs/370 sec. 157 (both arms run Born=1; reference = recloud-lottype-m18:off)
            if (op != null && op.StartsWith("recloud")) return RcHarness(op) ?? "recloud: REFUSED unknown op " + op;
            if (op == "npcpick")
            {
                int before = PatchCounters()[6007];
                Lot l = LotManager.SelectRandomLotForNPCMoveIn(null);
                string r = "cloudedborn: npcpick lot " + (l == null ? "none" : "0x" + l.LotId.ToString("X16")) + " forced " + (PatchCounters()[6007] - before) + " left " + CbCount();
                DiagLine(r);   // the queue's logRequire reads ts3native.log, not the reflect answer (rerun9: 0 lines though the step ran)
                return r;
            }
            if (op.StartsWith("nevforce:")) return NevForce(op.Substring(9));   // docs/405 §7 native-event gate repro (CloudedVenues.cs)
            if (op == "jumplinks") return CbJumpLinks();   // J4 proof harness: read-only
            if (op.StartsWith("findclass:")) return CslFindClass(op.Substring(10));   // docs/370 §212 harness: where a class lives
            if (op == "stonesame") return StRcSame(); if (op == "stoneback") return StRcBackStatus(); if (op == "stonespawn") return StRcSpawn(); if (op == "stonerecloud") return StRcStatus();   // docs/370 §215.3 harness: the live stone vs the first one this session saw
            if (op == "roundtrip") return CbRoundTrip();
            if (op == "costflush") { sCxNext = 1; CxTick(CbNowUs()); return "cloudedborn: costflush left " + n; }   // harness: the 60 s cost summaries now (a short job ends before the window)
            if (op == "ids" || op == "idsrefs") return CiCheckOp(op == "idsrefs");   // docs/370 sec. 65 stable ids
            if (op == "urnbreak" || op == "urnmend") return BuTestOp(op == "urnbreak");
            if (op == "hhurnmark" || op == "hhurnref" || op == "hhurn") return BuHhUrnOp(op);
            if (op == "urns" || op == "urnsref") return BuUrnsOp(op == "urnsref");   // docs/370 §71.4 dead Sims' relationship / family-tree hash
            if (op == "script" || op == "scriptref") return BsCensusOp(op == "scriptref");   // docs/370 §64.5 per-object script-state hash
            if (op == "censusdump") return CslCensusDump();   // docs/370 §10.2 save-load born: vanilla census of every lot
            if (op == "saveload-roundtrip") return CslRoundTrip();   // docs/370 §10.2: deferred lots equal the vanilla census
            if (op.StartsWith("saveguard-")) return SgOp(op);   // test only
            if (op == "carry-touch" || op == "carry-touchcheck") return CarryTouchOp(op);   // docs/1001 §5 harness: touched lot pages in and keeps the change (queue d)
            if (op == "carry-held") return CarryHeldOp();   // docs/1001 §5 harness: carried lots page in, no object lost or reset
            if (op == "carry-t0") return CarryT0Op();   // docs/1001 §5 harness (queue c): T0 read-back of the deferred lots
            if (op == "saveload-hh") return CslHouseholdCheck();   // docs/370 §10.2: no household lot deferred
            if (op == "npc-digest-mark" || op == "npc-digest-check") return CslNpcDigest(op.Substring(11));   // docs/410 S6: NPC home data equal after save + load
            if (op == "saveload-pageone-result") return CslPageOneResult();   // the line once CbFinish judged the lot, "pending" before
            if (op == "saveload-pageone" || op == "saveload-pageone:alarms") return CslPageOne(op.EndsWith(":alarms"));   // docs/370 §10.3: one deferred lot in on demand, equal to the saved census
            if (op == "saveload-parked") return CslParkedCheck();   // docs/418 §4.1: nothing parked or 50 years out
            if (op != null && op.StartsWith("deadrel")) return CiDeadRelOp(op);   // docs/370 sec. 65: dead Sim relationships + family tree hash
            if (op == "ghostout" || op == "ghoststate" || op == "ghostspawn") return CiGhostOp(op);   // docs/370 sec. 65.11: ghost rule queue step
            // docs/370 §60 B3/B4: venue-type equality at the mark and at page-in (no = 0 expected), EA venue placement page-ins
            if (op == "venuetype")
            {
                string v = "cloudedborn: venuetype mark yes " + sCbVenueMarkYes + " no " + sCbVenueMarkNo + " page-in yes " + sCbVenuePageYes + " no " + sCbVenueMismatch
                    + " ep-venue runs " + sCbEpRuns + " born " + sCbEpBorn + " left " + n;
                DiagLine(v);
                return v;
            }
            if (op == "resort") return RzCheck();   // docs/415 §2
            if (op == "resort-daily") return RzDaily();
            if (op == "resort-staff") return RsfCheck();   // CloudedResortStaff.cs
            if (op == "resort-own") return RzOwn();
            if (op.StartsWith("resort-hire:") || op.StartsWith("resort-pass:") || op.StartsWith("resort-sell:") || op == "resort-out" || op == "resort-in") return RsfHarness(op);
            if (op.StartsWith("catchup")) return CxCheck(op);   // docs/370 §54 harness
            if (op == "firepick") return CxFireCheck(op);   // test-only (docs/handoff/proof-fireparty-1231)
            if (op == "venuenpc" || op == "venuehh") return VnVisitCheck(op == "venuehh");   // docs/370 §43 lever 1
            if (op.StartsWith("venuegate")) return VgHarness(op);   // R12 (CloudedVenueGate.cs): refusal at the test stage, then a save
            if (op == "arrive hh" || op == "arrive npc" || op == "arrive-poll") return CaHarness(op);   // docs/391 MP-1
            if (op == "hhdest") return CaHhDestCheck();   // docs/391 MP-2
            if (op == "hhdest-poll") return CaHhDestPoll();   // the vanilla answer on the whole lot
            if (op == "venuetele" || op == "venuetele-poll") return VnTeleCheck(op == "venuetele-poll");   // docs/370 §43.1 H8 teleport arrival
            if (op.StartsWith("gapa2-")) return GapsA2Check(op);   // test-only ops of clouding gaps A2 (CloudedGapsA2.cs)
            if (op.StartsWith("savecomplete-")) return ScHarness(op);   // docs/370 §67
            if (op == "desimhome" || op == "desimhomepos") return UdHomeCheck(op == "desimhomepos");   // docs/370 §42: a de-instantiated resident comes home (destination page-in)
            if (op == "desimrefs") return DhCensus();   // docs/handoff/desim-dead-refs-fix-1213.md: destroyed Sims still named by situations and wish timers
            if (op.StartsWith("visittest:")) return VstHarness(op.Substring(10));   // test only
            if (op == "desimreturn") return DrStatus();   // docs/handoff/desim-return-1212.md
            if (op == "desimstate") return UdState();   // docs/370 §42: fades by kind, inventory stashed / restored, beds released
            if (op == "farstate") return UhState();   // docs/385 far hand-off: offered / pending / held / refused / confirms / must0
            if (op == "farnpc") return UhPlaceNpc();   // docs/385 repro: an eligible NPC on the lot recloud-npc picks
            if (op == "farnpc-teen") return UhPlaceNpc(true);
            if (op == "farnpc-visit") return UhPlaceNpcVisit();
            if (op == "farview") return UhWakeView();
            if (op == "npchome-fartake" || op == "npchome-fartake-poll") return UhNpcHomeFar(op == "npchome-fartake-poll");   // save-mbx-npchome-sv: far-take every resident of one NPC home (test only)
            // harness (docs/370 §20): force the §17 script spawn on a still-born lot (EA's TrySpawnWeatherStone did not land on one in rerun12).
            // Same shape as EA's: an object made out of the world, placed with FindGoodLocation near a vacant community lot, added to the world.
            if (op == "spawn") { sCdOwn++; try { return CbForceSpawn(); } finally { sCdOwn--; } }   // the harness spawn is our own op (§49)
            // harness (docs/370 §53 S3): page one born lot in (one with architecture first: its twins are what a save mid-check
            // kept) and freeze its check until the next save starts, so the save lands inside the page-in window
            if (op == "pageinsave") return CbPageInForSave();
            if (op == "savedups") return CbSaveDups();
            // harness: keep born lots unfilled so a save lands mid-fill (rerun10: the fill was done in 1 s, no manifest was written)
            if (op == "hold") { sCbHold = true; DiagLine("cloudedborn: hold left " + n); return "cloudedborn: hold left " + n; }
            // harness: end the hold without a reload (a repro that drops the save/reload steps; a rewind snapshot keeps sCbHold)
            if (op == "unhold") { bool was = sCbHold; sCbHold = false; string u = "cloudedborn: unhold left " + n + " was " + (was ? "held" : "free"); DiagLine(u); return u; }
            // harness: did this world's first-visit mark run (a vacation world loads through travel, not a new game)? markforce runs
            // the same mark when the load asked for it (pending) but EA's StartupComplete hook never fired it; nothing else changes
            if (op == "markworld" || op == "markforce")
            {
                string cur = GameUtils.GetCurrentWorld().ToString();
                string how = "";
                if (op == "markforce" && sCbMarkedWorld != cur && sCbMarkPending)
                {
                    sCbMarkPending = false;
                    try { CbMark(); how = " forced=yes"; }
                    catch (Exception x) { how = " forced=threw-" + x.GetType().Name; }
                }
                string m = "cloudedborn: markworld world=" + cur + " marked=" + (sCbMarkedWorld == cur ? "yes" : "no") + " pending=" + (sCbMarkPending ? "yes" : "no")
                    + " born=" + n + " travelling=" + (GameStates.IsTravelling ? "yes" : "no") + " vacation=" + (GameUtils.IsOnVacation() ? "yes" : "no") + how;
                DiagLine(m);
                return m;
            }
            // harness: a repro's first game must be a first visit (the mark); a skip list from an earlier job would make it a born game
            if (op == "clean") return "cloudedborn: clean skip lists " + CloudedIc.Mark(4, 0, 0, 0, 0, 0, 0);
            int[] c = PatchCounters();
            return "cloudedborn: status left " + n + " marks " + c[6003] + " ok " + c[6004] + " failed " + c[6005] + " refills " + c[6006] + " forced " + c[6007]
                + " manifests " + c[6008] + " unknown " + c[6009] + " differs " + c[6010] + " sitpending " + c[6011] + " checks " + sCbChecks.Count
                + " deferred " + CslDeferCount() + " holds " + c[6074] + " heldpost " + c[6075] + " loadnow " + c[6076] + " savefail " + c[6077];   // docs/370 §10.2
        }

        static bool sCbFreezeChecks;   // harness pageinsave: checks wait until a save starts (CbSaveFlush clears it)
        static ulong sCbSaveProbe;     // harness: the lot pageinsave paged in; kept across the reload for savedups

        static string CbPageInForSave()
        {
            ulong pick = 0; bool arch = false;
            for (int i = 0; i < CbCount() && !arch; i++)
            {
                ulong id = CloudedIc.Id(i);
                Lot lot = LotManager.GetLot(id);
                if (lot == null || lot.Household != null || CbBackedOff(id)) continue;   // household lots are never forced
                bool a = false;
                foreach (GameObject g in CbSpawns(lot)) if (CbArchObj(g)) { a = true; break; }
                if (pick == 0 || a) { pick = id; arch = a; }
            }
            string r;
            if (pick == 0) r = "cloudedborn: pageinsave none";
            else
            {
                sCbFreezeChecks = true;
                bool ok = CbPageIn(pick, "harness pageinsave");
                if (ok) sCbSaveProbe = pick; else sCbFreezeChecks = false;
                r = "cloudedborn: pageinsave lot=0x" + pick.ToString("X16") + " arch=" + (arch ? 1 : 0) + " in=" + (ok ? 1 : 0) + " checks " + sCbChecks.Count;
            }
            DiagLine(r);
            return r;
        }

        // after the reload: the probe lot holds no architecture pair (same class at the same spot) and no world-builder data object
        static string CbSaveDups()
        {
            Lot lot = sCbSaveProbe == 0 ? null : LotManager.GetLot(sCbSaveProbe);
            string r;
            if (lot == null) r = "cloudedborn: savedups none";
            else
            {
                Dictionary<string, int> seen = new Dictionary<string, int>();
                int twins = 0, arch = 0;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || !CbArchObj(g)) continue;
                    arch++;
                    Vector3 p = g.Position;
                    string key = g.GetType().Name + "@" + Math.Round(p.x, 1) + "," + Math.Round(p.y, 1) + "," + Math.Round(p.z, 1);
                    int c; seen.TryGetValue(key, out c); seen[key] = c + 1;
                    if (c > 0) twins++;
                }
                int wbd = lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>().Length;
                r = "cloudedborn: savedups lot=0x" + sCbSaveProbe.ToString("X16") + " arch=" + arch + " twins=" + twins + " wbd=" + wbd;
            }
            DiagLine(r);
            return r;
        }

        static string CbForceSpawn()
        {
            int n = CbCount();
            List<string> skips = new List<string>();   // cb1f: the "none placed" answer names each lot's reason (repro polls, never a silent skip)
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedIc.Id(i);
                Lot lot = LotManager.GetLot(id);
                string skip = lot == null ? "no lot" : lot.Household != null ? "household" : null;   // household / unknown lots are never touched
                if (skip != null) { skips.Add(id.ToString("X16") + " " + skip); continue; }
                // rerun6: the only born lot already held a script spawn, so the kept path is exercised by that object (CbClearEnsure
                // keeps it and logs "kept lot= spawns=N"): answer with it, a real proof, not a refusal. Architecture (Stairs, Pool) is
                // lot content, not a spawn (§31): it does not count, a stone is placed beside it.
                GameObject have = null;
                foreach (GameObject g in CbSpawns(lot)) if (!CbArchObj(g)) { have = g; break; }
                if (have != null)
                {
                    string er = "cloudedborn: spawn lot=0x" + id.ToString("X16") + " class " + have.GetType().Name + " existing left " + CbCount();
                    DiagLine(er);
                    return er;
                }
                GameObject o = null; string cls = "WeatherStone";
                try { o = GlobalFunctions.CreateObjectOutOfWorld("WeatherStone", ProductVersion.EP8, null, null) as GameObject; } catch (Exception) { }
                if (o == null) { cls = "CarServiceSedan"; try { o = GlobalFunctions.CreateObjectOutOfWorld("CarServiceSedan", ProductVersion.BaseGame, null, null) as GameObject; } catch (Exception) { } }
                if (o == null) { skips.Add(id.ToString("X16") + " object not created"); continue; }
                bool placed = false;
                try { placed = GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(lot.Position), false); } catch (Exception) { }
                if (!placed || o.LotCurrent == null || o.LotCurrent.LotId != id) { try { o.Destroy(); } catch (Exception) { } skips.Add(id.ToString("X16") + " no free spot on lot"); continue; }
                // EA's PlaceAtGoodLocation only sets position and facing; TrySpawnWeatherStone adds the stone to the world after it.
                // rerun14: without this the saved stone was out of the world and NRaas ErrorTrap destroyed it on the reload (§22)
                try { o.AddToWorld(); } catch (Exception) { }
                if (!o.InWorld) { try { o.Destroy(); } catch (Exception) { } skips.Add(id.ToString("X16") + " not in world after add"); continue; }
                string r = "cloudedborn: spawn lot=0x" + id.ToString("X16") + " class " + cls + " left " + CbCount();
                DiagLine(r);
                return r;
            }
            string none = "cloudedborn: spawn none placed (born " + n + ") skips " + string.Join("; ", skips.ToArray());
            DiagLine(none);
            return none;
        }

        // docs/370 §82: the save round trip compares only what the save and the reload can change. A lot live at the save: its state
        // at the save against its state right after the reload (world start, before any sim time). A lot born at the save: its
        // page-in check after the reload. The world-file row only without a save in this session: live play on a paged-in lot
        // (cars driven away, social jigs, Sims' native objects; c1205c4 18 of 19 diffs) is EA churn, not the round trip.
        // §193 -> docs/1000 §4 (§219.1): the ledger of each lot at the save (live: its snap's N rows, born: its earlier page-in's), carried
        // into the page-in compare after the reload (rows by id, not a count); null before a reload
        static readonly Dictionary<ulong, CloudedCore.IdLedger> sCbSaveLedger = new Dictionary<ulong, CloudedCore.IdLedger>();
        static CloudedCore.IdLedger CbCarryLedger(ulong id) { CloudedCore.IdLedger l; return sCbReloaded && sCbSaveLedger.TryGetValue(id, out l) ? l : null; }
        static readonly Dictionary<ulong, CbLotState> sCbSaveSnap = new Dictionary<ulong, CbLotState>(), sCbLoadSnap = new Dictionary<ulong, CbLotState>();
        static readonly List<ulong> sCbSaveBorn = new List<ulong>();
        static readonly Dictionary<ulong, bool> sCbReloadIn = new Dictionary<ulong, bool>();
        // §82.1: every page-in check of this world (cleared at the mark). Without a reload a paged-in lot is judged by its page-in
        // check (same row: count, census, worth), not the row after live play (OL c1205c: 10 of 28 lots HoloPet / car / caregiver churn)
        static readonly Dictionary<ulong, bool> sCbPageIn = new Dictionary<ulong, bool>();
        static ulong sCbSaveGuid;
        static long sCbSaveTicks;   // Save As and later saves keep the guid: the clock names the save
        static bool sCbReloaded;

        static void CbSnapClear() { sCbSaveLedger.Clear(); sCbSaveSnap.Clear(); sCbLoadSnap.Clear(); sCbSaveBorn.Clear(); sCbReloadIn.Clear(); sCbReloaded = false; sCbSaveGuid = 0; }

        // a load of another save (another game, or an older save of this one) must not be checked against this snapshot
        static void CbSnapFor(ulong game, long ticks) { if (game == 0 || game != sCbSaveGuid || ticks != sCbSaveTicks) CbSnapClear(); }

        static void CbSaveSnapTake()
        {
            CbSnapClear();
            sCbSaveGuid = CbGameGuid();
            try { sCbSaveTicks = SimClock.CurrentTicks; } catch (Exception) { sCbSaveTicks = 0; }
            sRcSavedTicks = sCbSaveTicks;   // the re-cloud census of this save; a travel save takes no snapshot, a trip load goes by the game alone
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || CloudedIc.ListRow(Lo(lot.LotId), Hi(lot.LotId), 0) == uint.MaxValue) continue;
                if (CbIndex(lot.LotId) >= 0) { sCbSaveBorn.Add(lot.LotId); CloudedCore.IdLedger lb; if (sCbLedger.TryGetValue(lot.LotId, out lb)) sCbSaveLedger[lot.LotId] = lb; }
                else { CbLotState ss = CbState(lot, lot.LotId); ss.Recs = CbRecs(lot, ss); sCbSaveSnap[lot.LotId] = ss; if (ss.N != null) sCbSaveLedger[lot.LotId] = ss.N; }
            }
            CbDiag("cloudedborn: save-snap live " + sCbSaveSnap.Count + " born " + sCbSaveBorn.Count + " guid " + (sCbSaveGuid != 0 ? "set" : "none"));
        }

        static void CbLoadSnapTake()
        {
            if (sCbSaveSnap.Count == 0 && sCbSaveBorn.Count == 0) return;
            ulong g = 0;
            try { g = LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { }
            if (g == 0 || g != sCbSaveGuid) { CbSnapClear(); return; }   // another game: the row path
            sCbLoadSnap.Clear(); sCbReloadIn.Clear(); sCbReloaded = true;
            foreach (KeyValuePair<ulong, CbLotState> e in sCbSaveSnap)
            {
                Lot lot = LotManager.GetLot(e.Key);
                if (lot == null || CbIndex(e.Key) >= 0) continue;
                // §91: sCbKept starts empty each world load, so a spawn kept at the save (left out of the save snap) would count
                // as lot content now (sv-smoke c1205c13 0xF57B0023FE0B9190: kept-late WeatherStone, native 4/4, objects 4/3).
                // Matched by id only: a new object of the same class is not in the list and still differs.
                CbLotState b = CbState(lot, e.Key, e.Value.Kept, e.Value.N);
                sCbLoadSnap[e.Key] = b;
                if (e.Value.Kept != null && e.Value.Kept.Count > 0)
                {
                    int found = 0;
                    foreach (ObjectGuid o in e.Value.Kept) { GameObject k = GameObject.GetObject<GameObject>(o); if (k != null && !k.HasBeenDestroyed && k.LotCurrent == lot) found++; }
                    CbDiag("cloudedborn: load-snap kept-at-save lot=0x" + e.Key.ToString("X16") + " ids=" + e.Value.Kept.Count + " on-lot=" + found);
                }
            }
            CbDiag("cloudedborn: load-snap live " + sCbLoadSnap.Count + "/" + sCbSaveSnap.Count + " born " + sCbSaveBorn.Count);
        }

        // save round trip gate: every lot of the world file's skip list (vanilla first-visit count + class census) that is not born
        // now holds exactly its vanilla content; differing lots are named. Worth is not compared (bills and depreciation move it).
        static string CbRtIds(ulong lot, CbLotState a, CbLotState b)
        {
            List<ulong> mark; sCiMark.TryGetValue(lot, out mark);
            Dictionary<string, int> more = new Dictionary<string, int>();   // class -> save count minus reload count
            foreach (string c in a.Classes) { int n; more.TryGetValue(c, out n); more[c] = n + 1; }
            foreach (string c in b.Classes) { int n; more.TryGetValue(c, out n); more[c] = n - 1; }
            string r = "";
            for (int i = 0; i < a.Classes.Count && i < a.Ids.Count && r.Length < 400; i++)
            {
                if (more[a.Classes[i]] <= 0) continue;
                r += a.Classes[i].Substring(a.Classes[i].LastIndexOf('.') + 1) + ":" + a.Ids[i].ToString("X16") + (mark != null && mark.Contains(a.Ids[i]) ? " m" : "") + (b.Ids.Contains(a.Ids[i]) ? " r" : "") + ";";
            }
            return r;
        }

        static string CbRoundTrip()
        {
            int listed = 0, equal = 0, pending = 0, ruled = 0, viaSave = 0, viaIn = 0;
            sCbOdLogged[0] = 0; sCbOdMore[0] = 0;
            List<string> diff = new List<string>();
            Dictionary<ulong, bool> rtSp = null;   // §104 R2: read once, at the first listed lot
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                uint lo = Lo(lot.LotId), hi = Hi(lot.LotId), count = CloudedIc.ListRow(lo, hi, 0);
                // cost1208 1208j bp-treededupe: save-complete paged every born lot in, so no manifest was written and the reload
                // never named the world file (native ListRow: no row for any lot): "listed 0", nothing compared. A lot live at the
                // save has both snapshots and is compared via the save (RoundTripBase), list row or not.
                if (count == uint.MaxValue && !(sCbReloaded && sCbLoadSnap.ContainsKey(lot.LotId))) continue;
                listed++;
                if (CbNotDone(lot.LotId)) { pending++; continue; }
                CbLotState st = CbStateMk(lot, lot.LotId, rtSp ?? (rtSp = CbSpawned()), "roundtrip");   // without the random fruit and §104 R2 spawns, as marked
                CiPageIn(lot, lot.LotId, st.Ids, st.Classes, "roundtrip");   // docs/370 sec. 65
                int via = CloudedCore.RoundTripBase(sCbReloaded, sCbLoadSnap.ContainsKey(lot.LotId), sCbReloadIn.ContainsKey(lot.LotId), sCbPageIn.ContainsKey(lot.LotId));
                if (via == CloudedCore.kRtSave)
                {
                    viaSave++;
                    CbLotState a = sCbSaveSnap[lot.LotId], b = sCbLoadSnap[lot.LotId];
                    // §87: an object (same id) placed at one end and Sim-held at the other is Sim content on both (c1205c11 TrashPile)
                    int ma, mb;
                    uint ca = CloudedCore.CensusWithout(a.Rt, a.RtIds, b.SimIds, out ma), cb = CloudedCore.CensusWithout(b.Rt, b.RtIds, a.SimIds, out mb);
                    // §94: an object listed from the global manager at one end counts there too (same object set at both ends)
                    // §120: a tree EA's save-time merge destroyed, its kept twin alive after the reload (ts3native records, TreeDropDiag)
                    List<ulong> twins = new List<ulong>(), merged = CbTreeMerged(lot.LotId, a, b, twins);
                    // lever1c 1209: a world-lot stray at the save, destroyed by EA's CleanupObjectsNotOnLot at the reload (vanilla loses it too)
                    List<ulong> strays = CloudedCore.StraysGone(a.StrayIds, b.Ids);
                    if (merged.Count + strays.Count > 0) { List<ulong> gone = new List<ulong>(b.SimIds); gone.AddRange(merged); gone.AddRange(strays); int mt; ca = CloudedCore.CensusWithout(a.Rt, a.RtIds, gone, out mt); }
                    if (CloudedCore.RoundTripSame(a.Count - merged.Count + a.Outside - strays.Count, a.Held, ca, a.Inv, b.Count + b.Outside, b.Held, cb, b.Inv))
                    {
                        equal++;
                        if (strays.Count > 0) CbDiag("cloudedborn: left-out lot=0x" + lot.LotId.ToString("X16") + " via=ea-stray ids=" + strays.Count + " first=0x" + strays[0].ToString("X16") + " (world-lot object over this lot at the save, EA's CleanupObjectsNotOnLot at the reload)");
                        for (int t = 0; t < merged.Count; t++) CbDiag(CloudedCore.TreeLeftOutLine(lot.LotId, merged[t], twins[t]));
                        if (ma + mb > 0) CbDiag("cloudedborn: roundtrip simheld lot=0x" + lot.LotId.ToString("X16") + " placed at the save " + ma + " at the reload " + mb);
                        continue;
                    }
                    diff.Add("0x" + lot.LotId.ToString("X16") + " save objects " + (b.Count - b.Held) + "/" + (a.Count - a.Held) + " census " + b.HeldCensus.ToString("x8") + "/" + a.HeldCensus.ToString("x8") + " inv " + b.Inv.Count + "/" + a.Inv.Count);
                    string sd = CloudedCore.ClassDiff(a.Classes, b.Classes), sl = CloudedCore.LevelDiff(a.Lv, b.Lv), si = CloudedCore.ClassDiff(a.Inv, b.Inv);
                    CbDiag("cloudedborn: roundtrip-diff lot=0x" + lot.LotId.ToString("X16") + " via=save objects " + b.Count + "/" + a.Count + " held " + b.Held + "/" + a.Held + " native " + b.Native + "/" + a.Native + " sims " + b.Sims + "/" + a.Sims + " simheld " + b.SimHeld + "/" + a.SimHeld + " diff " + (sd.Length > 0 ? sd : "none") + " leveldiff " + (sl.Length > 0 ? sl : "none") + " invdiff " + (si.Length > 0 ? si : "none")
                        + " outside " + b.Outside + "/" + a.Outside + " fx " + b.Fx + "/" + a.Fx + " odd [" + string.Join(",", b.Odd.ToArray()) + "]/[" + string.Join(",", a.Odd.ToArray()) + "]");
                    // §94 diag: each save-side id of a class the reload lacks, m = in the world-file mark, r = alive after the reload
                    if (sd.Length > 0) CbDiag("cloudedborn: roundtrip-ids lot=0x" + lot.LotId.ToString("X16") + " " + CbRtIds(lot.LotId, a, b));
                    // §110: native vector at the save vs the reload by id: destroyed after the load (missing) or kept without a script proxy
                    foreach (string ln in CloudedCore.NativeIdLines("cloudedborn: roundtrip-native lot=0x" + lot.LotId.ToString("X16"), a.NatIds, a.NatKeys, a.NatPx, b.NatIds, b.NatKeys, b.NatPx, a.Ids, b.Ids, 16)) CbDiag(ln);
                    CbObjDiff(lot, lot.LotId, "save", a.Recs, b, CbF(CbF(CbF(CbF(CbF(CbF("", "census", b.HeldCensus.ToString("x8"), a.HeldCensus.ToString("x8"), b.HeldCensus != a.HeldCensus), "worth", b.Worth.ToString(), a.Worth.ToString(), b.Worth != a.Worth),
                        "level", sl.Replace(' ', '_'), null, sl.Length > 0), "random", b.Rand.ToString(), a.Rand.ToString(), b.Rand != a.Rand), "objects", b.Count.ToString(), a.Count.ToString(), b.Count != a.Count), "inv", b.Inv.Count.ToString(), a.Inv.Count.ToString(), si.Length > 0));   // docs/370 §96: which objects, by id
                    continue;
                }
                if (via == CloudedCore.kRtPageIn)
                {
                    viaIn++;
                    if (sCbReloaded ? sCbReloadIn[lot.LotId] : sCbPageIn[lot.LotId]) { equal++; continue; }
                    diff.Add("0x" + lot.LotId.ToString("X16") + " pagein differs (cloudedborn: differs line)");
                    CbDiag("cloudedborn: roundtrip-diff lot=0x" + lot.LotId.ToString("X16") + " via=pagein (" + (sCbReloaded ? "born at the save, its page-in check after the reload" : "its page-in check this world") + " failed: see its differs line)");
                    continue;
                }
                int now = st.Count;
                uint census = st.Census, want = CloudedIc.ListRow(lo, hi, 1);
                List<string> mk;
                if ((now != (int)count || census != want) && sCbMarkClasses.TryGetValue(lot.LotId, out mk))
                {
                    List<string> why = new List<string>();
                    now += CloudedCore.RuleRoundTrip(mk, st.Classes, st.Lv, CbSpawnedNow(lot), CbAwayVehicles(lot), why);
                    census = CloudedCore.ClassCensus(st.Classes);
                    if (why.Count > 0)
                    {
                        ruled++;
                        CbDiag("cloudedborn: roundtrip-ruled lot=0x" + lot.LotId.ToString("X16") + " " + string.Join(",", why.ToArray()) + " -> objects " + now + "/" + count + (now == (int)count && census == want ? " equal" : " still differs"));
                    }
                }
                if (now == (int)count && census == want) equal++;
                else
                {
                    diff.Add("0x" + lot.LotId.ToString("X16") + " objects " + now + "/" + count + " census " + census.ToString("x8") + "/" + want.ToString("x8"));
                    // names the differing classes (docs/370 §35: rerun6 ip 113/105 with no class named); one line per lot (470-char cap)
                    List<string> mark, markLv;
                    string cd = sCbMarkClasses.TryGetValue(lot.LotId, out mark) ? CloudedCore.ClassDiff(mark, st.Classes) : "mark classes not in this session";
                    string lvd = sCbMarkLv.TryGetValue(lot.LotId, out markLv) ? CloudedCore.LevelDiff(markLv, st.Lv) : "mark classes not in this session";
                    if (markLv != null) CbSumDiff(markLv, st.Lv);
                    CbDiag("cloudedborn: roundtrip-diff lot=0x" + lot.LotId.ToString("X16") + " objects " + now + "/" + count + " native " + st.Native + " sims " + st.Sims + " diff " + (cd.Length > 0 ? cd : "none") + " leveldiff " + (lvd.Length > 0 ? lvd : "none"));
                }
            }
            CbObjDiffMore(0); CbObjDiffMore(1);
            foreach (string g in RcGrew()) diff.Add(g + " (page-in created objects)");   // §83: fails the gate whatever the census says
            string r = "cloudedborn: roundtrip listed " + listed + " equal " + equal + " differs " + diff.Count + " pending " + pending + " ruled " + ruled
                + " via save " + viaSave + " pagein " + viaIn + " row " + (listed - pending - viaSave - viaIn);
            if (diff.Count > 0) r += " [" + string.Join("; ", diff.ToArray()) + "]";
            CbDiag(r);
            CbDiag(CloudedCore.Summary(GameUtils.GetCurrentWorld().ToString(), listed, equal, diff.Count, pending, sCbSumKept, sCbSumHidden, sCbSumTwins, sCbSumUnpaired, CloudedCore.TopTokens(sCbSumClasses, 12)));
            int[] cc = PatchCounters();
            DiagLine("cloudedborn: counters marks " + cc[6003] + " ok " + cc[6004] + " failed " + cc[6005] + " forced " + cc[6007] + " unknown " + cc[6009] + " differs " + cc[6010] + " sitpending " + cc[6011]);
            return r;
        }

        // docs/370 §120: the save-time tree merge records ts3native keeps (TreeDropDiag=1; none on an older build or with the diag off,
        // so nothing is left out and a lost tree stays a diff)
        static List<ulong> CbTreeMerged(ulong lot, CbLotState a, CbLotState b, List<ulong> twins) { return CbTreeMergedIds(lot, a.Ids, b.Ids, twins); }

        // docs/370 §120 at a page-in (rerun-open-1209, bp-treededupe 1209 0x6C11003475C24E60 TreeFirSmall 68/69, 0x6C1100342B1C14A0
        // TreePalmDate 98/99): a save-complete page-in's check waits out the world builder data objects past the save drain (180
        // frames), EA's save-time merge then destroys one tree of a same-model group, and the check compared the post-save lot with the
        // pre-save mark. A mark id the merge records name as removed, whose kept twin is alive now, is counted back with the twin's class
        // and level (vanilla's own save drops it the same way); one left-out line each. No records (old native, TreeCountLog=0): a diff.
        static int CbPageInTreeMerged(ulong id, CbLotState st)
        {
            List<ulong> mark;
            if (!sCbMarkIds.TryGetValue(id, out mark) || mark == null) return 0;
            List<ulong> twins = new List<ulong>(), merged = CbTreeMergedIds(id, mark, st.Ids, twins);
            int n = 0;
            for (int t = 0; t < merged.Count; t++)
            {
                int j = st.Ids.IndexOf(twins[t]);
                if (j < 0) continue;
                st.Classes.Add(st.Classes[j]); st.Lv.Add(st.Lv[j]); st.Ids.Add(merged[t]); st.Count++; n++;
                CbDiag(CloudedCore.TreeLeftOutLine(id, merged[t], twins[t]) + " at=pagein");
            }
            if (n > 0) st.Census = CloudedCore.ClassCensus(st.Classes);
            return n;
        }

        static List<ulong> CbTreeMergedIds(ulong lot, List<ulong> saved, List<ulong> now, List<ulong> twins)
        {
            int n = (int)CloudedIc.TreeMerge(-1, 0);
            List<ulong> rl = new List<ulong>(), rr = new List<ulong>(), rk = new List<ulong>();
            for (int i = 0; i < n; i++)
            {
                rr.Add(((ulong)CloudedIc.TreeMerge(i, 1) << 32) | CloudedIc.TreeMerge(i, 0));
                rk.Add(((ulong)CloudedIc.TreeMerge(i, 3) << 32) | CloudedIc.TreeMerge(i, 2));
                rl.Add(((ulong)CloudedIc.TreeMerge(i, 5) << 32) | CloudedIc.TreeMerge(i, 4));
            }
            return CloudedCore.TreeMergeLeftOut(lot, saved, now, rl, rr, rk, twins);
        }

        // round trip evidence (CloudedCore.RuleRoundTrip): EA spawner spirits on the lot now (InsectSpawner / RockGemMetalSpawner /
        // SeedSpawnerRarity call SpiritMaker.MakeSpiritFromSpawner(LotCurrent), 10 % day / 25 % night: live churn on a paged-in lot)
        static List<string> CbSpawnedNow(Lot lot)
        {
            List<string> l = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g is Sims3.Gameplay.Interfaces.ISpirit && !g.HasBeenDestroyed) l.Add(g.GetType().FullName);
            return l;
        }

        // the lot's vehicles alive elsewhere: owner lot is this lot, or a resident's preferred / reserved vehicle (driven or ridden away)
        static List<string> CbAwayVehicles(Lot lot)
        {
            List<string> l = new List<string>();
            List<Sims3.Gameplay.Interfaces.IGameObject> res = new List<Sims3.Gameplay.Interfaces.IGameObject>();
            if (lot.Household != null)
                foreach (SimDescription d in lot.Household.AllSimDescriptions)
                {
                    if (d == null) continue;
                    Sims3.Gameplay.Interfaces.IGameObject p = d.GetPreferredVehicle(); if (p != null) res.Add(p);
                    if (d.CreatedSim != null) { GameObject r = d.CreatedSim.GetReservedVehicle(); if (r != null) res.Add(r); }
                }
            foreach (Sims3.Gameplay.Objects.Vehicles.Vehicle v in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Vehicles.Vehicle>())
            {
                if (v == null || v.HasBeenDestroyed || v.LotCurrent == lot) continue;
                if (v.GetOwnerLot() == lot || res.Contains(v)) l.Add(v.GetType().FullName + "@L" + v.Level);
            }
            return l;
        }

        public class CbLotHook
        {
            public void MoveInHook(Household household, bool bOnLoad)
            {
                if (!bOnLoad) MgLot(ModGuardCore.kE10, (Lot)(object)this);   // docs/402 G1: F cancel / D flush (CbFirst below pages it in)
                if (!bOnLoad && HlOn()) HlPageSync((Lot)(object)this, "move-in", household);   // docs/370 sec. 216: whole, retried, logged if still born
                else if (!bOnLoad) CbFirst((Lot)(object)this, "move-in");   // before EA reads the lot (beds, bills, worth)
                if (!bOnLoad) RsMoveIn((Lot)(object)this);
                MoveInOrig(household, bOnLoad);
            }
            // Released v0.3.7 body, kept for saved frames (docs/1021). Do not change.
            public void MoveInHook_v037(Household household, bool bOnLoad)
            {
                if (!bOnLoad) CbFirst((Lot)(object)this, "move-in");   // before EA reads the lot (beds, bills, worth)
                MoveInOrig(household, bOnLoad);
            }
            public void MoveInOrig(Household household, bool bOnLoad) { } // receives Lot.MoveIn(Household,bool)'s original body
            // EA's MoveOut reads the mailbox, house parties and shared inventories on the lot: a born NPC home (desim stub,
            // descendant pick, story progression) pages in first. Household homes are never born (rules 3-5).
            public Household MoveOutHook(Household household)
            {
                MgLot(ModGuardCore.kE10, (Lot)(object)this);   // docs/402 G1
                CbFirst((Lot)(object)this, "move-out");
                return MoveOutOrig(household);
            }
            // Released v0.3.7 body, kept for saved frames (docs/1021). Do not change.
            public Household MoveOutHook_v037(Household household)
            {
                CbFirst((Lot)(object)this, "move-out");
                return MoveOutOrig(household);
            }
            public Household MoveOutOrig(Household household) { return null; } // receives Lot.MoveOut(Household)'s original body
        }

        // FoodTruckBase.OneShotRouteToLot and its IceCreamTruck override read mDestinationLot.GetObjects<(Wide)ParkingSpace>() after
        // DoRoute (the drive yields many passes), so a page-in at route start has its script init done before the read [inferred].
        // A null destination is picked inside EA's body (FindLotToEndService); that path never reads parking (the truck fades out).
        public abstract class CbTruckHook : Sims3.Gameplay.Objects.Vehicles.FoodTruckBase
        {
            void PageDest() { Lot l = mDestinationLot; if (l != null && l.IsCommunityLot) CbFirst(l, "food truck destination"); }
            public void RouteHook() { PageDest(); RouteOrig(); }
            public void RouteOrig() { } // receives FoodTruckBase.OneShotRouteToLot's original body
            public void IceHook() { PageDest(); IceOrig(); }
            public void IceOrig() { } // receives IceCreamTruck.OneShotRouteToLot's original body
        }

        public class CbPortHook
        {
            public void PortHook(Sims3.Gameplay.Objects.Island.Gangway gangway)
            {
                if (HsHullHook.DoubleBookRefused((Sims3.Gameplay.Objects.Island.Houseboat)(object)this, gangway)) return;   // docs/394 §3.2 EA fix, the one SetPortGangway swap
                // before world start only EA's world-builder docking binds a hull, the same one the mark saw (a bound gangway is never kept)
                try { if (CbKeepGwOn() && sCbWorldStarted && gangway != null && gangway.LotCurrent != null) CbFirst(gangway.LotCurrent, "hull to port"); }
                catch (Exception x) { ShortcutLog("cloudedborn: hull to port threw " + x.GetType().Name); }
                PortOrig(gangway);
            }
            public void PortOrig(Sims3.Gameplay.Objects.Island.Gangway gangway) { } // receives Houseboat.SetPortGangway(Gangway)'s original body
        }
        public class CbHooks
        {
            // EA's own structural filter of the pick, so only lots it could return load
            static bool NpcCandidate(Lot l) { return !l.IsWorldLot && !l.IsReservedForPlayer && !l.IsApartmentLot && !l.IsDormitoryLot; }

            public static Lot NpcPickHook(LotManager.LotPredicate predicate)
            {
                Lot loaded = OsRolePick(predicate);   // CloudedOtherSimsRole.cs: a role Sim that left a far lot starts on a lot that is in
                if (loaded != null) return loaded;
                try { CbPageAll("npc move-in pick", true, NpcCandidate); } catch (Exception x) { ShortcutLog("cloudedborn: npc pick threw " + x.GetType().Name); }
                Lot r = NpcPickOrig(predicate);
                CbFirst(r, "npc move-in lot");   // a null-predicate caller may get a born community lot
                return r;
            }
            // NpcPickHook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (docs/1021). Do not change.
            public static Lot NpcPickHook_v035(LotManager.LotPredicate predicate)
            {
                try { CbPageAll("npc move-in pick", true, NpcCandidate); } catch (Exception x) { ShortcutLog("cloudedborn: npc pick threw " + x.GetType().Name); }
                Lot r = NpcPickOrig(predicate);
                CbFirst(r, "npc move-in lot");   // a null-predicate caller may get a born community lot
                return r;
            }
            public static Lot NpcPickOrig(LotManager.LotPredicate predicate) { return null; } // receives the original body

            public static Lot ChooseLotHook(List<Lot> candidates, Sim sim, string confirmText, bool doFundsCheck)
            {
                if (candidates != null) foreach (Lot l in new List<Lot>(candidates)) CbFirst(l, "real estate");
                return ChooseLotOrig(candidates, sim, confirmText, doFundsCheck);
            }
            public static Lot ChooseLotOrig(List<Lot> candidates, Sim sim, string confirmText, bool doFundsCheck) { return null; } // receives the original body

            public static bool MovingShowHook(IMovingModel model)
            {
                try { CbPageAll("move dialog", true, null); } catch (Exception x) { ShortcutLog("cloudedborn: move dialog threw " + x.GetType().Name); }
                return CmiShown(MovingShowOrig(model), model);
            }
            // released body, for a Sim saved asleep in it (docs/1021)
            public static bool MovingShowHook_v035(IMovingModel model)
            {
                try { CbPageAll("move dialog", true, null); } catch (Exception x) { ShortcutLog("cloudedborn: move dialog threw " + x.GetType().Name); }
                return MovingShowOrig(model);
            }
            public static bool MovingShowOrig(IMovingModel model) { return false; } // receives the original body

            // docs/370 §27: EA's world-start step decides on HasData (any world-builder data object left) before it destroys them
            // all; the mark keeps that answer per lot (flag 8) so a page-in replays it the same way. Read only, then EA's body.
            public static void WbCompleteHook()
            {
                try { if (ShortcutOn("cloudedborn")) sCbWbData = Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.HasData ? 1 : 0; } catch (Exception) { sCbWbData = -1; }
                try { if (ShortcutOn("cloudedborn")) CbWbdSnapTake(); } catch (Exception) { sCbWbdSnap.Clear(); }   // §214 / §219.7: before EA's destroy
                WbCompleteOrig();
                sCbWorldStarted = true;
                try { HmFirstLook(); } catch (Exception) { }   // docs/2016: the household was not known at the load mark; no sim time has passed
                try { if (ShortcutOn("cloudedborn")) { CbActiveLotLine("world-start"); CbTombWorldStart(); CbAdvKeysSeed("world-start"); DiagLine("cloudedborn: venue-type set from list " + sCbVenueSet + " lots"); } } catch (Exception) { }
                CiTreeWatchLog("world-start");   // docs/370 s118 diag: after EA's post-world initializers (CleanupObjectsNotOnLot included)
                try { if (ShortcutOn("cloudedborn")) CbLoadSnapTake(); } catch (Exception) { }   // §82: the reloaded lots before any sim time
                try { CphWorldStart(); } catch (Exception x) { DiagLine("childplaceholder: world-start threw " + x.GetType().Name); }   // clouded-mutations-objtime §4.4: saves our earlier builds damaged
                try { UdReinstateArm(); } catch (Exception) { }   // docs/370 §42.4: de-simmed NPC residents of loaded homes, after the snapshot
                try { if (ShortcutOn("cloudedborn")) HlArrivalWorldStart(); } catch (Exception x) { ShortcutLog("cloudedborn: homes-at-load world-start threw " + x.GetType().Name); }   // §216
                // last post-world initializer done: the mark sees EA's whole world-start state, the one a page-in replay rebuilds
                if (!sCbMarkPending) return;
                sCbMarkPending = false;
                try { if (ShortcutOn("cloudedborn")) CbMark(); }
                catch (Exception x) { string t = "cloudedborn: mark threw " + x.GetType().Name + ": " + x.Message; ShortcutLog(t); DiagLine(t); }
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public static void WbCompleteHook_v036()
            {
                try { if (ShortcutOn("cloudedborn")) sCbWbData = Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.HasData ? 1 : 0; } catch (Exception) { sCbWbData = -1; }
                WbCompleteOrig();
                try { if (ShortcutOn("cloudedborn")) { CbActiveLotLine("world-start"); CbTombWorldStart(); CbAdvKeysSeed("world-start"); DiagLine("cloudedborn: venue-type set from list " + sCbVenueSet + " lots"); } } catch (Exception) { }
                // last post-world initializer done: the mark sees EA's whole world-start state, the one a page-in replay rebuilds
                if (!sCbMarkPending) return;
                sCbMarkPending = false;
                try { if (ShortcutOn("cloudedborn")) CbMark(); }
                catch (Exception x) { string t = "cloudedborn: mark threw " + x.GetType().Name + ": " + x.Message; ShortcutLog(t); DiagLine(t); }
            }
            public static void WbCompleteOrig() { } // receives the original body
        }
    }
}
