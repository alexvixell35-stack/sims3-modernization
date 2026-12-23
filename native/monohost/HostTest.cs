// Managed side of the monohost selftest (docs/119 §11): our own test code, compiled against the game's mscorlib and
// SimIFace by build.cmd (no EA code here). C# 2 only: Mono 1.2.3's interpreter, no generics or lambdas needed.
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Ts3Fixes;

namespace MonoHostTest
{
    public class Node
    {
        public Node Next;
        public Node[] Kids;
        public int Value;
        public string Tag;
    }

    public class Finalizable
    {
        public static int Finalized;
        public int Id;
        ~Finalizable() { Finalized++; }
    }

    // docs/139 MintBench: two receiver types behind one abstract base (monomorphic and alternating callvirt sites)
    public abstract class Shape
    {
        public int W;
        public abstract int Area();
        public virtual int Id() { return 1; }
    }
    public class Sq : Shape { public override int Area() { return W * W; } }
    public class Rect : Shape
    {
        public int H;
        public override int Area() { return W * H; }
        public override int Id() { return 2; }
    }

    public static class HostTest
    {
        // docs/537 §31: the M2 yield task (monohost-jit.cpp JitMotiveYieldTask)
        public static int JitMotiveYield(int n) { return JitAcc.MotiveYieldTask(n); }
        public static int JitMotiveStat(int k) { return JitAcc.MotiveStat(k); }
        // docs/537 §37: the clause yield body of the host (monohost-jit.cpp JitYbClauseTask, MONOHOST_JITYBC=1). One body with
        // catch and finally clauses: sleeps inside a try and inside a catch handler, throws out of compiled stretches (array bound,
        // null receiver, a callee, the throw opcode), an exception that passes a finally to an outer catch, leave across two
        // finallys (continue / break), a throw right after a resume, and a sleep in a finally (EA refuses it by a throw).
        public static int YbcThrown, YbcFinally, YbcSlept;
        static int YbcCallee(int i) { if ((i & 7) == 5) throw new InvalidOperationException("callee"); return i * 3 + 1; }
        public static int JitYbClauseBody(int n)
        {
            int h = 17;
            int[] arr = new int[5];
            for (int i = 0; i < n; i++)
            {
                try
                {
                    try
                    {
                        h = unchecked(h * 31 + i);
                        arr[i % 5] = h ^ i;
                        if (i % 4 == 1) { Simulator.Sleep(1); YbcSlept++; }
                        h = unchecked(h + arr[(i * 3) % 7]);
                        h = unchecked(h + YbcCallee(i));
                        if (i % 9 == 8) { string s = null; h += s.Length; }
                        if (i % 13 == 12) throw new ArgumentException("thrown");
                        try
                        {
                            h = unchecked(h * 3 + arr[i % 5]);
                            if (i % 6 == 4) continue;
                            if (i == n - 2) break;
                        }
                        finally { h = unchecked(h ^ 0x5A5A); YbcFinally++; }
                        h = unchecked(h + 11);
                    }
                    catch (IndexOutOfRangeException) { h = unchecked(h * 7 + 1); YbcThrown++; if (i % 2 == 0) { Simulator.Sleep(1); YbcSlept++; } }
                    catch (InvalidOperationException e) { h = unchecked(h * 13 + e.Message.Length); YbcThrown++; }
                    catch (NullReferenceException) { h = unchecked(h * 17 + 2); YbcThrown++; }
                    finally { h = unchecked(h * 5 + 4); YbcFinally++; }
                }
                catch (ArgumentException e) { h = unchecked(h * 37 + e.Message.Length); YbcThrown++; }
            }
            try
            {
                try { Simulator.Sleep(1); YbcSlept++; h = unchecked(h + arr[9]); }
                finally { h = unchecked(h + 7); YbcFinally++; }
            }
            catch (IndexOutOfRangeException) { h = unchecked(h * 23 + 5); YbcThrown++; }
            try
            {
                try { h++; }
                finally { YbcFinally++; Simulator.Sleep(1); h = unchecked(h + 1000000); }
            }
            catch (Exception e) { h = unchecked(h * 29 + e.GetType().Name.Length); YbcThrown++; }
            return h;
        }
        public static int JitYbClause(int n) { YbcThrown = YbcFinally = YbcSlept = 0; return JitYbClauseBody(n); }
        public static int JitYbClauseStat(int k) { return k == 0 ? YbcThrown : k == 1 ? YbcFinally : YbcSlept; }
        // ---- docs/139: interpreter workload for the mint dispatch A/B. The game's own mscorlib does the work
        // (List/Dictionary generics, struct and interface enumerators, boxed Enum.Equals, GetType), the shapes add
        // monomorphic and two-type callvirt sites. The result is a checksum: every dispatch variant must return the same.
        public static int MintBench(int n)
        {
            System.Collections.Generic.Dictionary<int, Shape> map = new System.Collections.Generic.Dictionary<int, Shape>();
            System.Collections.Generic.List<Shape> list = new System.Collections.Generic.List<Shape>();
            for (int i = 0; i < 256; i++)
            {
                Shape s;
                if (i % 3 == 0) { Rect r = new Rect(); r.H = i + 1; s = r; } else s = new Sq();
                s.W = i;
                map[i * 7] = s;
                list.Add(s);
            }
            int acc = 0;
            for (int r = 0; r < n; r++)
            {
                foreach (Shape s in list) acc += s.Area() + s.Id();
                for (int i = 0; i < 256; i++) { Shape s; if (map.TryGetValue(i * 7 + (r & 1), out s)) acc ^= s.W; }
                System.Collections.Generic.IEnumerable<Shape> e = list;
                foreach (Shape s in e) if (s is Sq) acc++;
                if (((object)DayOfWeek.Monday).Equals(r % 7 == 0 ? DayOfWeek.Monday : DayOfWeek.Friday)) acc += 5;
                if (list[r & 255].GetType() == typeof(Rect)) acc += 3;
            }
            return acc;
        }

        // ---- docs/207 P0: per-method loops for the method compiler (MONOHOST_JIT). Each case calls one compile candidate
        // (or a trivial twin pair for the switch cost) n times and returns a checksum that must not depend on the JIT.
        // JitId/JitOut/JitSum are on the compile list; their *Plain twins (same bodies) never are.
        public static int JitId(int x) { return x; }
        public static int JitPlain(int x) { return x; }
        public static int JitOut(int x) { return JitPlain(x) + 1; }
        public static int JitOutPlain(int x) { return JitPlain(x) + 1; }
        public static int JitSum(int[] a) { int s = 0; for (int i = 0; i < a.Length; i++) s += a[i] ^ i; return s; }
        public static int JitSumPlain(int[] a) { int s = 0; for (int i = 0; i < a.Length; i++) s += a[i] ^ i; return s; }
        // docs/207 §8 inlining: a compiled loop calling tiny instance methods (getter + arithmetic, Equals-style compare)
        public class IGet
        {
            public int V, W;
            public int Sum2(int x) { return V + x; }
            public bool Eq(int x) { return W == x; }
            public int Mix(int x, int y) { return (V ^ x) - y; }
        }
        static IGet s_ig = new IGet();
        public static int JitInl(IGet o, int n) { int acc = 0; for (int i = 0; i < n; i++) { acc += o.Sum2(i) + o.Mix(i, 3); if (o.Eq(i & 15)) acc++; } return acc; }
        public static int JitInlPlain(IGet o, int n) { int acc = 0; for (int i = 0; i < n; i++) { acc += o.Sum2(i) + o.Mix(i, 3); if (o.Eq(i & 15)) acc++; } return acc; }
        // docs/207 §12 lazy frames: a compiled loop with direct calls to compiled leaves (static call, non-virtual callvirt)
        public static int LzClamp(int x, int lo, int hi) { if (x < lo) return lo; if (x > hi) return hi; return x; }
        public class LzBox { public int V = 5; public int Get(int k) { if (k > 0) return V + k; return V - k; } }
        static LzBox s_lz = new LzBox();
        public static int JitLz(LzBox o, int n) { int acc = 0; for (int i = 0; i < n; i++) acc += LzClamp(i, 8, 40) + o.Get(i - 32); return acc; }
        public static int JitLzPlain(LzBox o, int n) { int acc = 0; for (int i = 0; i < n; i++) acc += LzClamp(i, 8, 40) + o.Get(i - 32); return acc; }
        // docs/537 §24 ClauseLazy bench: compiled callers of Array.Copy, 64 copies per call, game-like sizes (int[] 4..64, object[] 8..32);
        // the 5-arg Copy runs its lazy body only with MONOHOST_JITCLAUSELAZY=2; the 3-arg Copy (compiled) calls the 5-arg on every call
        static int[][] s_cpI, s_cpI2; static object[][] s_cpO, s_cpO2;
        public static int JitCp5I(int k) { int acc = 0; for (int i = 0; i < 64; i++) { int j = (k + i) & 15; int[] a = s_cpI[j], b = s_cpI2[j]; Array.Copy(a, 0, b, i & 3, a.Length - 3); acc += b[a.Length - 1]; } return acc; }
        public static int JitCp5O(int k) { int acc = 0; for (int i = 0; i < 64; i++) { int j = (k + i) & 15; object[] a = s_cpO[j], b = s_cpO2[j]; Array.Copy(a, 1, b, 0, a.Length - 1); if (b[0] == a[1]) acc++; } return acc; }
        public static int JitCp3M(int k) { int acc = 0; for (int i = 0; i < 64; i++) { int j = (k + i) & 15; if ((i & 1) == 0) { Array.Copy(s_cpI[j], s_cpI2[j], s_cpI[j].Length); acc += s_cpI2[j][0]; } else { Array.Copy(s_cpO[j], s_cpO2[j], s_cpO[j].Length); if (s_cpO2[j][1] != null) acc++; } } return acc; }
        // docs/207 §12.7 (v2): a lazy chain (LzMid makes the two lazy calls of JitLz) and a class-guarded callvirt of a virtual method
        public static int LzMid(LzBox o, int k) { int t = LzClamp(k, 8, 40); if (t > 1000) return t; return t + o.Get(k - 32); }
        public class LzShape { public virtual int Area(int k) { if (k > 0) return k; return -k; } }
        public class LzSq : LzShape { public int S = 3; public override int Area(int k) { if (k > 0) return S * k; return S - k; } }
        static LzShape s_sq = new LzSq();
        public static int JitLzChain(LzBox o, int n) { int acc = 0; for (int i = 0; i < n; i++) acc += LzMid(o, i); return acc; }
        public static int JitLzChainPlain(LzBox o, int n) { int acc = 0; for (int i = 0; i < n; i++) acc += LzMid(o, i); return acc; }
        public static int JitLzVirt(LzShape o, int n) { int acc = 0; for (int i = 0; i < n; i++) acc += o.Area(i - 32); return acc; }
        public static int JitLzVirtPlain(LzShape o, int n) { int acc = 0; for (int i = 0; i < n; i++) acc += o.Area(i - 32); return acc; }
        // docs/537 §20 A1: a lazy callee that exits at its first instruction on every call (newobj): CallExit writes its frame there
        public static int LzAlloc(int k) { LzBox b = new LzBox(); if (k > 1000) return 0; return b.V + k; }
        public static int JitLzAlloc(int n) { int acc = 0; for (int i = 0; i < n; i++) acc += LzAlloc(i); return acc; }
        public static int JitLzAllocPlain(int n) { int acc = 0; for (int i = 0; i < n; i++) acc += LzAlloc(i); return acc; }

        // ported 2026-11-15 from feature/jitbench-newvt / -ldsflda / -groups (their cases 35-39 renumbered 53-59: master took 35-52)
        // docs/537 §20 B2b NewVt: a compiled loop of value-type newobj (Vector3 3 floats, ObjectGuid 8 bytes: both ctors are in the game's hot list)
        public static int JitVt(int n) { int acc = 0; ObjectGuid g0 = new ObjectGuid(5UL); for (int i = 0; i < n; i++) { Vector3 v = new Vector3((float)i, (float)(i + 1), (float)(i & 7)); ObjectGuid g = new ObjectGuid((ulong)(i & 7)); if (g != g0) acc++; acc += (int)v.x + (int)v.y + (int)v.z; } return acc; }
        // docs/537 §20 C3 ([MonoJit] Ldsflda): static struct fields read and called through their address (game shape: a holder
        // class with a static ctor and static Vector3 / Rect style fields; ldsflda + ldfld, ldsflda + call on a struct method)
        public struct JitBV { public int X, Y, Z; public JitBV(int x) { X = x; Y = x * 3; Z = x ^ 5; } public int Dot(int k) { return X * k + Y - Z; } }
        public static class JitBLs { public static JitBV V; public static JitBV P; static JitBLs() { V = new JitBV(7); P = new JitBV(11); } }
        public static int JitLs(int k) { int a = 0; for (int i = 0; i < 64; i++) a += JitBLs.V.Dot(i + k) + JitBLs.V.X + JitBLs.P.Y; return a; }
        // Groups bench (docs/537 §10; template groups of MONOHOST_JITC2): one compiled loop of 64 per group family, shapes of the game's hot bodies
        // (Vector3-like float fields, static counters, int/float/object arrays, string length + chars, switch + unsigned div/rem, struct moves + initobj + isinst + float compares)
        public class GVec { public float X, Y, Z; public double D; public int Tag; }
        public struct GPair { public int A; public int B; public float F; }
        static int s_gCount; static float s_gScale = 1.5f; static int[] s_gI = new int[64]; static float[] s_gF = new float[64]; static object[] s_gO = new object[64];
        static GVec[] s_gV; static GPair[] s_gP; static string[] s_gS;
        static void GSetup()
        {
            if (s_gV != null) return;
            s_gV = new GVec[16]; s_gP = new GPair[16]; s_gS = new string[16];
            for (int i = 0; i < 16; i++) { s_gV[i] = new GVec(); s_gV[i].X = i * 0.5f; s_gV[i].Y = i + 0.25f; s_gV[i].D = i * 1.5; s_gP[i].A = i; s_gP[i].B = i * 3; s_gP[i].F = i * 0.125f; s_gS[i] = new string((char)('a' + i), 7 + i % 9) + i; }
            for (int i = 0; i < 64; i++) { s_gI[i] = i * 5; s_gF[i] = i * 0.75f; s_gO[i] = (i & 3) == 0 ? (object)("s" + i) : (i & 1) == 0 ? (object)new GVec() : (object)(i + 1); }
        }
        // 1 + 2: float and double fields, a static int and a static float
        public static int JitGFloat(int k) { int acc = 0; s_gCount = k; for (int i = 0; i < 64; i++) { GVec v = s_gV[(k + i) & 15]; v.Y = i * 0.25f; v.X = v.Y * s_gScale + 1f; v.Z = v.X - v.Y; v.D = v.Z + (double)k; v.Tag = i; s_gCount++; acc += (int)v.Z + (int)v.D + s_gCount; } return acc; }
        // 4: ldelem / stelem of int[], float[], object[]
        public static int JitGArr(int k) { int acc = 0; for (int i = 0; i < 64; i++) { s_gI[i] = i * 5 + k; s_gF[i] = i * 0.75f + k; s_gO[i] = (i & 3) == 0 ? s_gS[i & 15] : (object)s_gV[i & 15]; } for (int i = 0; i < 64; i++) { int j = (k + i) & 63; s_gI[j] = s_gI[(j + 1) & 63] + i; s_gF[j] = s_gF[(j + 3) & 63] * 0.5f + 1f; object o = s_gO[j]; s_gO[(j + 5) & 63] = o; acc += s_gI[j] + (int)s_gF[j]; } return acc; }
        // 16: cknull + string length + chars
        public static int JitGStr(int k) { int acc = 0; for (int i = 0; i < 64; i++) { string s = s_gS[(k + i) & 15]; acc += s.Length + s[(i & 3)] + s[s.Length - 1]; } return acc; }
        // 32 + 64: switch and unsigned div / rem
        public static int JitGSwitch(int k) { int acc = 0; for (int i = 0; i < 64; i++) { uint u = (uint)(k * 64 + i) * 2654435761u; switch ((int)(u % 6u)) { case 0: acc += 1; break; case 1: acc += 3; break; case 2: acc += (int)(u / 7u); break; case 3: acc -= 2; break; case 4: acc ^= 5; break; default: acc += 9; break; } } return acc; }
        // 8 + 128 + 256: struct copy in and out of an array, initobj, isinst, float compares
        public static int JitGVt(int k) { int acc = 0; for (int j = 0; j < 16; j++) { s_gP[j].A = j + k; s_gP[j].B = j * 3; s_gP[j].F = j * 0.125f; } for (int i = 0; i < 64; i++) { GPair p = s_gP[(k + i) & 15]; GPair q = new GPair(); q.A = p.B; q.B = p.A + i; q.F = p.F + 0.5f; s_gP[(i + 1) & 15] = q; GVec gv = ((i & 1) == 0 ? (object)s_gV[i & 15] : (object)s_gS[i & 15]) as GVec; if (gv != null) acc += 2; if (q.F > 3.0f) acc += 1; if (p.F < q.F && q.B >= p.A) acc += q.A; } return acc; }

        // docs/537 §27 RetTeardown bench (cases 45-48): a compiled callee returns into the INTERPRETED JitBench loop, the only place the ret block runs.
        // 35 getters (4 rets: int, int, long, int), 36 small void methods (4 ret.void), 37 ctor via newobj (1 ret.void: the block bails to EA), 38 mixed (1 ctor + 3 getters)
        public class RtBox
        {
            public int V;
            public RtBox(int v) { V = v; }
            public int GetV() { return V; }
            public int Prop { get { return V + 1; } }
            public long Wide(int x) { return ((long)V << 2) + x; }
            public void Set(int x) { V = x; }
            public void Add(int x) { V += x; }
        }
        public static int RtI(int a) { return a * 7 - 3; }
        public static void RtV(int[] a, int i) { a[i & 15] = i; }
        static RtBox s_rt = new RtBox(9);
        static int[] s_rtA = new int[16];
        static System.Collections.Generic.Dictionary<int, Shape> s_map;
        static System.Collections.Generic.Dictionary<ulong, int> s_mapU;
        static System.Collections.Generic.Dictionary<ObjectGuid, int> s_mapG;
        static System.Collections.Generic.List<Shape> s_list;
        static int[] s_arr;
        // cases 35-40 (VtOps target shapes, docs/data/jit-bench-howto.md): value-type collections as the game builds them
        static System.Collections.Generic.List<Vector3> s_lv3;
        static System.Collections.Generic.List<ObjectGuid> s_lgd;
        static System.Collections.Generic.Dictionary<ulong, Vector3> s_dv3;
        static System.Collections.Generic.Dictionary<ulong, int> s_mapU2;
        static void JitSetupVt()
        {
            if (s_lv3 != null) return;
            s_lgd = new System.Collections.Generic.List<ObjectGuid>();
            s_mapU2 = new System.Collections.Generic.Dictionary<ulong, int>();
            s_dv3 = new System.Collections.Generic.Dictionary<ulong, Vector3>();
            System.Collections.Generic.List<Vector3> l = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < 256; i++)
            {
                l.Add(new Vector3(i, i * 2 + 1, i * 3 + 2));
                s_lgd.Add(new ObjectGuid((ulong)i * 977UL));
                s_mapU2[(ulong)i * 977UL] = i;
                s_dv3[(ulong)i * 977UL] = new Vector3(i, i + 5, i + 7);
            }
            s_lv3 = l;
        }
        static string[] s_rA, s_rB; static System.Collections.Generic.Dictionary<string, int> s_dS;  // cases 49-51: 64 game-shaped keys (lowercase identifiers, lengths from the BP capture quantiles) in s_rA, partner s_rB: 40% equal other reference, 20% same reference, 20% differs in the last char, 20% longer by one
        static string[] s_strA, s_strB;  // case 31: lengths 7..15 as in the game capture (jit-capture-bp-c3g), even i equal, odd i differ in the last char
        static void JitSetup()
        {
            if (s_map != null) return;
            s_map = new System.Collections.Generic.Dictionary<int, Shape>();
            s_mapU = new System.Collections.Generic.Dictionary<ulong, int>();
            s_mapG = new System.Collections.Generic.Dictionary<ObjectGuid, int>();
            s_list = new System.Collections.Generic.List<Shape>();
            s_arr = new int[64];
            s_cpI = new int[16][]; s_cpI2 = new int[16][]; s_cpO = new object[16][]; s_cpO2 = new object[16][];
            for (int j = 0; j < 16; j++)
            {
                s_cpI[j] = new int[4 + 4 * j]; s_cpI2[j] = new int[4 + 4 * j]; s_cpO[j] = new object[8 + (j * 8) / 5]; s_cpO2[j] = new object[8 + (j * 8) / 5];
                for (int q = 0; q < s_cpI[j].Length; q++) s_cpI[j][q] = j * 100 + q;
                for (int q = 0; q < s_cpO[j].Length; q++) s_cpO[j][q] = (q & 1) == 0 ? (object)("o" + q) : (object)new Sq();
            }
            s_strA = new string[16]; s_strB = new string[16];
            for (int i = 0; i < 16; i++) { s_strA[i] = new string((char)('a' + i), 7 + i % 9) + i; s_strB[i] = new string((char)('a' + i), 7 + i % 9) + ((i & 1) == 0 ? i : i + 100); }
            {
                // cases 49-51 data: lengths follow jit-capture-bp-c3g string quantiles (p25 11, median 18, p75 39, p95 67); synthetic letters, 6 shared prefixes
                int[] lens = { 3, 5, 8, 11, 11, 14, 18, 18, 22, 30, 39, 45, 67, 90, 12, 16 };
                string[] pre = { "sim", "walk", "trait", "buff", "action", "skill" };
                s_rA = new string[64]; s_rB = new string[64]; s_dS = new System.Collections.Generic.Dictionary<string, int>();
                uint seed = 12345;
                for (int i = 0; i < 64; i++)
                {
                    int len = lens[(i * 7 + i / 16) % 16]; if (len < 3) len = 3;
                    System.Text.StringBuilder sb = new System.Text.StringBuilder(pre[i % 6]);
                    while (sb.Length < len) { seed = seed * 1103515245 + 12345; sb.Append((char)('a' + (int)((seed >> 16) % 26))); }
                    string ka = sb.ToString(0, len) + i; string a = ka; s_rA[i] = a; s_dS[a] = i;
                    int k = i % 5;
                    if (k == 0 || k == 1) s_rB[i] = new string(a.ToCharArray());
                    else if (k == 2) s_rB[i] = a;
                    else if (k == 3) s_rB[i] = a.Substring(0, a.Length - 1) + (a[a.Length - 1] == 'z' ? 'y' : 'z');
                    else s_rB[i] = a + "x";
                }
            }
            for (int i = 0; i < 256; i++)
            {
                Shape s;
                if (i % 3 == 0) { Rect r = new Rect(); r.H = i + 1; s = r; } else s = new Sq();
                s.W = i;
                s_map[i * 7] = s;
                s_mapU[(ulong)i * 0x100000001UL] = i;
                s_mapG[new ObjectGuid((ulong)i * 977UL)] = i;
                s_list.Add(s);
                if (i < 64) s_arr[i] = i * 3;
            }
        }

        // docs/258 option C: [EqualsFast] exactness corpus (EqCorpus.cs; MONOHOST_EQFAST=1); info 0 = types, 1 = skipped, 2 = managed-side mismatches, 3 = assemblies, 4 = structs with pointer fields left out
        public static int EqCorpusRun(int seed, int asm) { return EqCorpus.Run(seed, asm); }
        public static int EqCorpusInfo(int which) { return which == 0 ? EqCorpus.Types : which == 1 ? EqCorpus.Skipped : which == 2 ? EqCorpus.Bad : which == 3 ? EqCorpus.AsmCount : EqCorpus.PtrSkipped; }
        // B4 differential corpus (JitCorpus.cs, generated by tools/jit-corpus.ts), driven by monohost with MONOHOST_JITCORPUS=1
        public static int JitCorpusCount() { return JitCorpus.Count + JitCorpusGates.Count; }
        public static int JitCorpusRun(int c) { return c < JitCorpus.Count ? JitCorpus.Run(c) : JitCorpusGates.Run(c - JitCorpus.Count); }
        public static string JitCorpusTrail(int c) { return c < JitCorpus.Count ? JitCorpus.Trail(c) : ""; }

        public static int JitBench(int c, int n)
        {
            JitSetup();
            int acc = 0;
            Shape sh;
            int v;
            switch (c)
            {
                case 0: for (int r = 0; r < n; r++) if (s_map.TryGetValue((r & 255) * 7 + (r >> 8 & 1), out sh)) acc += sh.W; break;
                case 1: for (int r = 0; r < n; r++) if (s_mapU.TryGetValue((ulong)(r & 511) * 0x100000001UL, out v)) acc += v; break;
                case 2: for (int r = 0; r < n; r++) if (s_mapG.TryGetValue(new ObjectGuid((ulong)(r & 511) * 977UL), out v)) acc += v; break;
                case 3: for (int r = 0; r < n; r += 256) foreach (Shape s in s_list) acc += s.W; break;
                case 4: for (int r = 0; r < n; r++) acc += s_list[r & 255].W + s_list.Count; break;
                case 5:
                {
                    System.Collections.Generic.List<int> l = new System.Collections.Generic.List<int>();
                    for (int r = 0; r < n; r++) { if ((r & 127) == 0) l = new System.Collections.Generic.List<int>(); l.Add(r); acc += l.Count; }
                    break;
                }
                case 6: for (int r = 0; r < n; r++) { object d = (DayOfWeek)(r % 7); if (d.Equals(DayOfWeek.Monday)) acc += 5; acc += d.GetHashCode(); } break;
                case 7: for (int r = 0; r < n; r++) if (s_list[r & 255].GetType() == typeof(Rect)) acc += 3; break;
                case 8: { int[] a = new int[1]; for (int r = 0; r < n; r++) { if ((r & 63) == 0) a = new int[1]; Array.Resize(ref a, (r & 63) + 1); acc += a.Length; } break; }
                case 9: for (int r = 0; r < n; r++) acc += Array.IndexOf(s_arr, (r & 63) * 3); break;
                case 10: { ObjectGuid g0 = new ObjectGuid(5UL); for (int r = 0; r < n; r++) if (new ObjectGuid((ulong)(r & 7)) != g0) acc++; break; }
                case 11: for (int r = 0; r < n; r++) acc += (int)Sims3.SimIFace.CAS.CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags((Sims3.SimIFace.CAS.CASAgeGenderFlags)(1 << (r & 15))); break;
                case 12: for (int r = 0; r < n; r += 256) foreach (System.Collections.Generic.KeyValuePair<int, Shape> kv in s_map) acc += kv.Key; break;
                case 13: for (int r = 0; r < n; r++) { int k = (r & 255) * 7; if (s_map.ContainsKey(k)) { s_map[k] = s_list[r & 255]; acc++; } } break;
                case 14: for (int r = 0; r < n; r++) acc += JitId(r); break;
                case 15: for (int r = 0; r < n; r++) acc += JitPlain(r); break;
                case 16: for (int r = 0; r < n; r++) acc += JitOut(r); break;
                case 17: for (int r = 0; r < n; r++) acc += JitOutPlain(r); break;
                case 18: for (int r = 0; r < n; r += 64) acc += JitSum(s_arr); break;
                case 19: for (int r = 0; r < n; r += 64) acc += JitSumPlain(s_arr); break;
                case 20: for (int r = 0; r < n; r++) acc += r; break;  // loop alone (subtracted per call)
                case 21: for (int r = 0; r < n; r += 64) acc += JitInl(s_ig, 64); break;
                case 22: for (int r = 0; r < n; r += 64) acc += JitInlPlain(s_ig, 64); break;
                case 23: for (int r = 0; r < n; r += 64) acc += JitLz(s_lz, 64); break;
                case 24: for (int r = 0; r < n; r += 64) acc += JitLzPlain(s_lz, 64); break;
                case 25: for (int r = 0; r < n; r += 64) acc += JitLzChain(s_lz, 64); break;
                case 26: for (int r = 0; r < n; r += 64) acc += JitLzChainPlain(s_lz, 64); break;
                case 27: for (int r = 0; r < n; r += 64) acc += JitLzVirt(s_sq, 64); break;
                case 28: for (int r = 0; r < n; r += 64) acc += JitLzVirtPlain(s_sq, 64); break;
                case 29: for (int r = 0; r < n; r += 64) acc += JitLzAlloc(64); break;
                case 30: for (int r = 0; r < n; r += 64) acc += JitLzAllocPlain(64); break;
                case 52: acc = MintBench(n >> 10); break;  // docs/139 MintBench workload, n/1024 rounds (reported per n-iteration = 1/1024 round)
                case 31: { System.Collections.Generic.EqualityComparer<string> cmp = System.Collections.Generic.EqualityComparer<string>.Default; for (int r = 0; r < n; r++) { string a = s_strA[r & 15]; acc += cmp.GetHashCode(a) & 255; if (cmp.Equals(a, s_strB[r & 15])) acc += 3; } break; }
                case 32: for (int r = 0; r < n; r += 64) acc += JitCp5I(r >> 6); break;
                case 33: for (int r = 0; r < n; r += 64) acc += JitCp5O(r >> 6); break;
                case 34: for (int r = 0; r < n; r += 64) acc += JitCp3M(r >> 6); break;
                case 35: JitSetupVt(); for (int r = 0; r < n; r++) { Vector3 p = s_lv3[r & 255]; acc += (int)p.x + (int)p.z; } break;
                case 36:
                {
                    JitSetupVt();
                    System.Collections.Generic.List<Vector3> l = new System.Collections.Generic.List<Vector3>();
                    Vector3 p = new Vector3(1f, 2f, 3f);
                    for (int r = 0; r < n; r++) { if ((r & 127) == 0) l = new System.Collections.Generic.List<Vector3>(); l.Add(p); acc += l.Count; }
                    break;
                }
                case 37: JitSetupVt(); for (int r = 0; r < n; r += 256) foreach (Vector3 p in s_lv3) acc += (int)p.y; break;
                case 38: JitSetupVt(); for (int r = 0; r < n; r++) { ObjectGuid g = s_lgd[r & 255]; acc += (int)(g.Value & 0xFFFF); } break;
                case 39: { JitSetupVt(); Vector3 p; for (int r = 0; r < n; r++) if (s_dv3.TryGetValue((ulong)(r & 511) * 977UL, out p)) acc += (int)p.x; break; }
                case 40: { JitSetupVt(); Vector3 p = new Vector3(4f, 5f, 6f); for (int r = 0; r < n; r++) { s_dv3[(ulong)(r & 255) * 977UL] = p; acc += r & 1; } break; }
                case 41: JitAcc.BenchWideSetup(); for (int r = 0; r < n; r++) { float last = (float)(r & 7) * 1.5f; acc += (int)SimClock.ElapsedTimeInMinutes(ref last) + (int)last; } break;
                case 42: JitAcc.BenchWideSetup(); for (int r = 0; r < n; r++) acc += (int)(JitAcc.BenchCurve.GetYFromX((float)(r & 15) * 0.25f) * 100f); break;
                case 43: JitAcc.BenchWideSetup(); for (int r = 0; r < n; r++) if (JitAcc.BenchGc() != null) acc += 3; break;
                // case 1 with spread keys: its keys (r & 511) * 0x100000001 all hash to 0 (low ^ high word), so case 1 walks one 256-long chain
                case 44: JitSetupVt(); { int vv; for (int r = 0; r < n; r++) if (s_mapU2.TryGetValue((ulong)(r & 511) * 977UL, out vv)) acc += vv; break; }
                case 45: { RtBox o = s_rt; for (int r = 0; r < n; r++) { acc += o.GetV() + o.Prop; acc += (int)o.Wide(r) + RtI(r); } break; }
                case 46: { RtBox o = s_rt; int[] a = s_rtA; for (int r = 0; r < n; r++) { o.Set(r); o.Add(1); RtV(a, r); o.Add(r & 3); acc += o.V + a[r & 15]; } break; }
                case 47: for (int r = 0; r < n; r++) { RtBox b = new RtBox(r); acc += b.V; } break;
                case 48: { RtBox o = s_rt; for (int r = 0; r < n; r++) { RtBox b = new RtBox(r); acc += b.V + o.GetV() + o.Prop + RtI(r); } break; }
                case 49: for (int r = 0; r < n; r++) { string a = s_rA[r & 63], b = s_rB[r & 63]; if (string.Equals(a, b)) acc += 1; if (a == b) acc += 2; acc += a.GetHashCode() & 255; if (a.Equals(b)) acc += 4; } break;
                case 50: for (int r = 0; r < n; r++) { int sv; if (s_dS.TryGetValue(s_rB[r & 63], out sv)) acc += sv + 1; } break;
                case 51: { System.Collections.Generic.EqualityComparer<string> cmp = System.Collections.Generic.EqualityComparer<string>.Default; for (int r = 0; r < n; r++) { string a = s_rA[r & 63]; acc += cmp.GetHashCode(a) & 255; if (cmp.Equals(a, s_rB[r & 63])) acc += 3; } break; }
                case 53: for (int r = 0; r < n; r += 64) acc += JitVt(64); break;
                case 54: for (int r = 0; r < n; r += 64) acc += JitLs(r >> 6); break;
                case 55: GSetup(); for (int r = 0; r < n; r += 64) acc += JitGFloat(r >> 6); break;
                case 56: GSetup(); for (int r = 0; r < n; r += 64) acc += JitGArr(r >> 6); break;
                case 57: GSetup(); for (int r = 0; r < n; r += 64) acc += JitGStr(r >> 6); break;
                case 58: GSetup(); for (int r = 0; r < n; r += 64) acc += JitGSwitch(r >> 6); break;
                case 59: GSetup(); for (int r = 0; r < n; r += 64) acc += JitGVt(r >> 6); break;
                default: return -1;
            }
            return acc;
        }

        // ---- M1.4: a graph kept alive only through a GC handle ----
        static Node Build(int n, int seed)
        {
            Node root = new Node();
            root.Kids = new Node[n];
            Node prev = null;
            for (int i = 0; i < n; i++)
            {
                Node k = new Node();
                k.Value = seed * 31 + i;
                k.Tag = new string((char)('a' + i % 26), i % 7 + 1);
                k.Kids = new Node[i % 4];
                for (int j = 0; j < k.Kids.Length; j++) { k.Kids[j] = new Node(); k.Kids[j].Value = k.Value ^ j; }
                k.Next = prev;
                prev = k;
                root.Kids[i] = k;
            }
            root.Next = prev;
            return root;
        }

        static int Sum(Node root, int n, int seed)
        {
            if (root == null || root.Kids == null || root.Kids.Length != n) return -1;
            int bad = 0, chain = 0;
            for (int i = 0; i < n; i++)
            {
                Node k = root.Kids[i];
                if (k == null || k.Value != seed * 31 + i || k.Tag == null || k.Tag.Length != i % 7 + 1 || k.Tag[0] != (char)('a' + i % 26)) { bad++; continue; }
                if (k.Kids.Length != i % 4) bad++;
                for (int j = 0; j < k.Kids.Length; j++) if (k.Kids[j] == null || k.Kids[j].Value != (k.Value ^ j)) bad++;
            }
            for (Node c = root.Next; c != null; c = c.Next) chain++;
            if (chain != n) bad++;
            return bad;
        }

        public static IntPtr BuildGraph(int n, int seed) { return GCHandle.ToIntPtr(GCHandle.Alloc(Build(n, seed))); }
        public static IntPtr BuildWeak(int n, int seed) { return GCHandle.ToIntPtr(GCHandle.Alloc(Build(n, seed), GCHandleType.Weak)); }
        public static int CheckGraph(IntPtr h, int n, int seed) { return Sum((Node)GCHandle.FromIntPtr(h).Target, n, seed); }
        public static bool IsAlive(IntPtr h) { return GCHandle.FromIntPtr(h).Target != null; }
        public static void Free(IntPtr h) { GCHandle.FromIntPtr(h).Free(); }

        // garbage only: nothing outlives the call
        public static int Churn(int n)
        {
            int s = 0;
            for (int i = 0; i < n; i++)
            {
                Node x = new Node();
                x.Kids = new Node[8];
                x.Tag = new string('x', 16);
                s += x.Kids.Length + x.Tag.Length;
            }
            return s;
        }

        public static void MakeFinalizable(int n)
        {
            for (int i = 0; i < n; i++) { Finalizable f = new Finalizable(); f.Id = i; }
        }
        // docs/128 G-M4 / G-M5 under the game's Mono: resolve the generated closure list (mods/ts3fixes/src/AutShadowLists.cs)
        // in the loaded script assemblies, L3 each method, then the override census over non-game assemblies. monohost times it.
        public static int SweepFound, SweepForeign, SweepAsms, CensusTypes;
        static readonly string[] kGame = { "mscorlib", "System", "System.Xml", "ScriptCore", "SimIFace", "Sims3GameplaySystems",
            "Sims3GameplayObjects", "Sims3Metadata", "Sims3StoreObjects", "UI" };
        // docs/51 §646: ts3fixes UnseenService88.SvcRunBehavior's bind path (Fixes.BodyOn + Fixes.Bind, DelegateBind.cs) on
        // each service kind's real order type, under the game's Mono. k 0/1/2 = OrderConversation / OrderDrink / OrderFood.
        // 0 = the override bound and ran (its body throws on the blank instance); 1 BodyOn threw, 2 Bind threw, 3 the call
        // threw something else, 4 no throw, 5 BodyOn picked the wrong body, 6 type missing. SvcBindWhy: the exception.
        public delegate bool SvcRunFn();
        public static string SvcBindWhy = "";
        public static int SvcBind(int k)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            Type bar = Type.GetType("Sims3.Gameplay.Objects.Counters.BarAdvanced, Sims3GameplayObjects");
            Type t = bar == null ? null : bar.GetNestedType(k == 0 ? "OrderConversation" : k == 1 ? "OrderDrink" : "OrderFood", all);
            Type bi = bar == null ? null : bar.GetNestedType("BarInteraction", all);
            if (t == null || bi == null) return 6;
            System.Reflection.MethodInfo m = bi.GetMethod("RunBehavior", all, null, Type.EmptyTypes, null), o;
            try { o = Fixes.BodyOn(t, m); } catch (Exception e) { SvcBindWhy = e.GetType().Name + ": " + e.Message; return 1; }
            if (o.DeclaringType != t) { SvcBindWhy = o.DeclaringType.Name; return 5; }
            object target = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(t);
            SvcRunFn f;
            try { f = (SvcRunFn)Fixes.Bind(typeof(SvcRunFn), target, o); } catch (Exception e) { SvcBindWhy = e.GetType().Name + ": " + e.Message; return 2; }
            try { f(); } catch (NullReferenceException) { return 0; } catch (Exception e) { SvcBindWhy = e.GetType().Name + ": " + e.Message; return 3; }
            return 4;
        }
        public static int SvcBindWhyLen() { return SvcBindWhy.Length; }
        public static int SvcBindWhyChar(int i) { return SvcBindWhy[i]; }
        public static int GuardSweep()
        {
            System.Collections.Generic.List<System.Reflection.Assembly> game = new System.Collections.Generic.List<System.Reflection.Assembly>(), other = new System.Collections.Generic.List<System.Reflection.Assembly>();
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "MonoHostTest") continue;  // the host's own fixtures (FxCompA/B override ObjectComponent.get_BaseType) are not a foreign mod: G-M5 counted them and failed in every run
                else (Array.IndexOf(kGame, a.GetName().Name) >= 0 ? game : other).Add(a);
            SweepAsms = game.Count;
            System.Collections.Generic.Dictionary<string, System.Reflection.MethodBase> got = Ts3Fixes.AutShadowCore.Resolve(game.ToArray(), Ts3Fixes.AutShadowLists.Methods);
            int foreign = 0;
            foreach (System.Reflection.MethodBase m in got.Values)
                if (Marshal.ReadIntPtr(new IntPtr(m.MethodHandle.Value.ToInt32() + 8)) != Marshal.ReadIntPtr(m.DeclaringType.TypeHandle.Value)) foreign++;
            SweepFound = got.Count; SweepForeign = foreign;
            System.Collections.Generic.List<Type> types = new System.Collections.Generic.List<Type>();
            foreach (System.Reflection.Assembly a in other) types.AddRange(a.GetTypes());
            bool[] hit = new bool[Ts3Fixes.AutShadowLists.Slots.Length];
            CensusTypes = Ts3Fixes.AutShadowCore.OverrideCensus(types.ToArray(), delegate(Type t) { return t != null && other.Contains(t.Assembly); },
                Ts3Fixes.AutShadowLists.Slots, hit, null);
            return got.Count;
        }
        public static int GetSweep(int what) { return what == 0 ? SweepFound : what == 1 ? SweepForeign : what == 2 ? SweepAsms : what == 3 ? CensusTypes : Ts3Fixes.AutShadowLists.Methods.Length; }
        public static int FinalizedCount() { return Finalizable.Finalized; }
        public static int Collections() { return GC.CollectionCount(0); }

        // ---- M1.5: a task that yields through Simulator.Sleep ----
        public static int Steps;
        public static ulong[] SeenTask = new ulong[32];
        public static int GetSteps() { return Steps; }
        public static ulong GetSeenTask(int i) { return SeenTask[i]; }

        // Sleeps i + 1 ticks after step i; checks that a local graph and the loop state survive each yield (and the host's
        // collections between ticks). Returns Steps, or a negative error code.
        public static int SleepLoop(int n)
        {
            Node local = Build(50, 7);
            int acc = 0;
            for (int i = 0; i < n; i++)
            {
                Steps++;
                SeenTask[i] = Simulator.CurrentTask.Value;
                acc += i;
                Simulator.Sleep((uint)(i + 1));
                if (Sum(local, 50, 7) != 0) return -100 - i;
                Churn(200);
            }
            if (acc != n * (n - 1) / 2) return -2;
            Steps += 1000;
            return Steps;
        }

        // a yield from a .cctor frame is refused by the interpreter (0xE53550): the task gets NotSupportedException
        public static int SleepInCctor() { return CctorSleeper.X; }
        public static int SleepInCctor2() { return CctorSleeper2.X; }  // M5: the same exception task after the arena fix is in

        // ---- M5: jobs for the second managed thread (pure managed work, no internal calls of the game) ----
        public static int LastWorker;  // a static is a root: the host reads the worker's result from here, not from the boxed return
        public static int GetLastWorker() { return LastWorker; }
        public static string LastError = "";  // the worker entry drops managed exceptions; the jobs record theirs here
        public static string GetLastError() { return LastError; }
        // round 10 C4: a corpus case as a worker job (the compiled words stay patched: every entry takes JitEnter's other-thread path)
        public static int JitCorpusWorker(int c)
        {
            LastError = "";
            try { LastWorker = JitCorpusRun(c); }  // the dispatcher: cases from JitCorpus.Count on are JitCorpusGates
            catch (Exception e) { LastError = e.GetType().FullName + ": " + e.Message + " @ " + e.StackTrace; LastWorker = -1000000; }
            return LastWorker;
        }

        // A graph referenced only from this frame, i.e. the worker's stack, while both threads allocate and collect.
        public static int WorkerGraph(int rounds)
        {
            LastError = "";
            try { return WorkerGraphBody(rounds); }
            catch (Exception e) { LastError = e.GetType().FullName + ": " + e.Message + " @ " + e.StackTrace; LastWorker = -1000000; return LastWorker; }
        }
        static int WorkerGraphBody(int rounds)
        {
            Node mine = Build(400, 13);
            int bad = 0;
            for (int r = 0; r < rounds; r++)
            {
                Churn(300);
                if (Sum(mine, 400, 13) != 0) bad++;
                if ((r & 63) == 63) GC.Collect();  // the worker collects too: the main thread's stack then comes from P2
            }
            LastWorker = bad == 0 ? rounds : -bad;
            return LastWorker;
        }

        // Math.Min(float) asks Single.IsNaN through the interpreter's native-to-managed entry 0xD8A8E0 (docs/122 §12)
        public static int MinLoop(int n)
        {
            int bad = 0;
            for (int i = 0; i < n; i++)
            {
                float a = i, b = n - i;
                if (Math.Min(a, b) != (a < b ? a : b)) bad++;
            }
            return bad;
        }
        // F1 (docs/120 §9.4): host internal call that runs MinLoop(n) through ScriptHost_NativeToManaged 0xD8A8E0
        [MethodImpl(MethodImplOptions.InternalCall)]
        public static extern int N2mMinLoop(int n);
        public static int MainN2m(int n) { return N2mMinLoop(n); }
        public static int WorkerN2m(int n)
        {
            LastError = "";
            try { LastWorker = N2mMinLoop(n); }
            catch (Exception e) { LastError = e.GetType().FullName + ": " + e.Message + " @ " + e.StackTrace; LastWorker = -1000000; }
            return LastWorker;
        }
        public static int WorkerMin(int n)
        {
            LastError = "";
            try { LastWorker = MinLoop(n); }
            catch (Exception e) { LastError = e.GetType().FullName + ": " + e.Message + " @ " + e.StackTrace; LastWorker = -1000000; }
            return LastWorker;
        }
    }

    // ---- G-A2 (docs/122 §14.4): [AutShadow] part 2 on the M5 worker. The host registers ts3native's guard thunks for
    // these names; their bodies are host fakes with the game's IC layouts (Objects_GetPosition, World_GetLotLocationImpl,
    // Query_GetObjectsOnLot, World_GetSunriseTime, World_GetWorldNameKey, EAText_GetMoneyString, Random_NextDoubleImpl).
    public static class AsIc
    {
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern Vector3 Objects_GetPosition(ulong id);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong World_GetLotLocationImpl(Vector3 worldPos, ref LotLocation location, int roomDefinition);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern Array Query_GetObjectsOnLot(Type type, ulong lotId, int roomId);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern float World_GetSunriseTime();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern string World_GetWorldNameKey();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern string EAText_GetMoneyString(long amount);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern double Random_NextDoubleImpl();
        // host helpers (not guarded): the lot's object array and the world name key the fake bodies answer with
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void HostSetLotObjects(object[] objs);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void HostSetNameKey(string key);
    }

    // Synthetic shadow search: per meta object one score from IC answers (row, position-keyed lot, per-lot list, world
    // constants, a reference answer, a stub string), every 7th object also draws (the worker aborts 'rng'). The
    // sim-thread reference and the worker run the same code on the same cut; Finish compares them bit for bit (A0-A5).
    public static class AsDriver
    {
        public const int kObjects = 50;
        static ulong[] sReq;               // the request: meta object ids (rooted static, as ts3fixes sReq)
        static float[] sRef = new float[kObjects], sWork = new float[kObjects];
        static int[] sRefCode = new int[kObjects], sWorkCode = new int[kObjects];
        static object[] sLot;              // the lot's objects (also held here: the arrays the worker gets hold these)
        public static int A0, A1, A2, A3, A4, A5, Runs, Finished, Abandoned, Rng, OtherAborts, MainBad, LastStatus = -1;
        public static string Error = "";
        public static int Get(int what)
        {
            switch (what)
            {
                case 0: return A0; case 1: return A1; case 2: return A2; case 3: return A3; case 4: return A4; case 5: return A5;
                case 6: return Runs; case 7: return Finished; case 8: return Rng; case 9: return OtherAborts; case 10: return MainBad;
                case 11: return LastStatus; case 12: return Abandoned; default: return Error.Length;
            }
        }
        public static string GetError() { return Error; }
        public static void ResetCounts() { A0 = A1 = A2 = A3 = A4 = A5 = Runs = Finished = Abandoned = Rng = OtherAborts = MainBad = 0; Error = ""; }

        public static int Setup()
        {
            sLot = new object[12];
            for (int i = 0; i < sLot.Length; i++) { Node n = new Node(); n.Value = i; sLot[i] = n; }
            AsIc.HostSetLotObjects(sLot);
            AsIc.HostSetNameKey(new string('k', 3) + "WorldNameKey");  // only the host's masked copy and later the snapshot hold it
            // warm-up on this ("sim") thread: every method and IC signature the worker runs (docs/30 §5 step 6)
            Finish(); Reference(); Work();
            float[] s = new float[kObjects]; int[] c = new int[kObjects];
            ulong[] ids = new ulong[kObjects];
            for (int i = 0; i < kObjects; i++) ids[i] = 0x500000000UL + (ulong)(i + 1);
            Score(ids, s, c);
            AutShadowNative.SetRefs(string.Empty, new NullReferenceException());
            AutShadowNative.SetMethods(typeof(AsDriver).GetMethod("Finish").MethodHandle.Value,
                typeof(AsDriver).GetMethod("Reference").MethodHandle.Value, typeof(AsDriver).GetMethod("Work").MethodHandle.Value);
            return AutShadowNative.Version();
        }

        public static int Request(int id)
        {
            if (!AutShadowNative.Begin()) return 0;
            ulong[] ids = new ulong[kObjects];
            for (int i = 0; i < kObjects; i++) { ids[i] = 0x500000000UL + (ulong)(i + 1); AutShadowNative.AddRow(ids[i], 0); }
            sReq = ids;
            AutShadowNative.Post(id);
            return 1;
        }

        // docs/206 §7 (Satb proof): Score folds SatbWorld.Score in; the main thread mutates SatbWorld while the worker runs
        static bool sSatb;
        public static int SatbSetup() { SatbWorld.Setup(); sSatb = true; SatbWorld.Score(1); SatbWorld.Mutate(1); SatbWorld.Score(2); return SatbWorld.N; }
        public static int MainMutate(int seed) { SatbWorld.Mutate(seed); return SatbWorld.Mutations; }
        public static int SatbScoreNow(int salt) { return SatbWorld.Score(salt); }
        // more first-written words than the log holds (65,534): the sim must stop the worker and wait before going on
        static int[] sBig;
        public static int MainBig(int seed) { if (sBig == null) sBig = new int[70000]; for (int i = 0; i < sBig.Length; i++) sBig[i] = seed + i; return sBig.Length; }

        static bool sInRef;
        public static void Reference() { if (sReq == null) return; sInRef = true; try { Score(sReq, sRef, sRefCode); } finally { sInRef = false; } }
        public static void Work()
        {
            if (sReq == null) return;
            try { Score(sReq, sWork, sWorkCode); }
            catch (Exception e) { Error = e.GetType().FullName + ": " + e.Message; throw; }
        }

        // code: 0 pass, 3 + reason abort, 2 not reached (stop)
        static void Score(ulong[] ids, float[] score, int[] code)
        {
            for (int i = 0; i < ids.Length; i++) { score[i] = 0; code[i] = 2; }
            for (int i = 0; i < ids.Length; i++)
            {
                if (AutShadowNative.Stopped()) return;
                AutShadowNative.RngUnit(i);  // docs/125: each object draws from its own stream
                AutShadowNative.ResetAbort();
                float sc = 0;
                try
                {
                    Vector3 p = AsIc.Objects_GetPosition(ids[i]);
                    LotLocation loc = new LotLocation();
                    ulong lot = AsIc.World_GetLotLocationImpl(p, ref loc, 0);
                    Array a = AsIc.Query_GetObjectsOnLot(typeof(Node), lot, 0);
                    int sum = 0;
                    if (a != null) for (int j = 0; j < a.Length; j++) { Node n = a.GetValue(j) as Node; sum += n == null ? 1000 : n.Value; }
                    string key = AsIc.World_GetWorldNameKey();
                    string money = AsIc.EAText_GetMoneyString(i);
                    sc = p.x * 0.5f + p.z * 0.25f + AsIc.World_GetSunriseTime() + loc.mX + loc.mZ * 2 + loc.mRoom + (float)(lot & 0xFFFF)
                        + (a == null ? -1 : a.Length) + sum + (key == null ? -7 : key.Length * 3 + key[0]) + (money == null ? -3 : money.Length);
                    if (sSatb) sc += (float)(SatbWorld.Score(i) & 0x7FFF);
                    Node garbage = new Node(); garbage.Kids = new Node[3]; garbage.Tag = "g" + i;  // allocation on both threads
                    // docs/125 addendum §4.1: a reference-only draw (a hooked call) in a bracket leaves the unit stream alone
                    if (sInRef && i % 7 == 0) { AutShadowNative.RngPause(1); AsIc.Random_NextDoubleImpl(); AutShadowNative.RngPause(0); }
                    if (i % 7 == 0) sc += (float)AsIc.Random_NextDoubleImpl();
                }
                catch (Exception) { code[i] = 3 + 12; score[i] = 0; AutShadowNative.ResetAbort(); continue; }
                int ab = AutShadowNative.Aborted();
                code[i] = ab >= 0 ? 3 + ab : 0;
                score[i] = sc;
            }
        }

        public static void Finish()
        {
            if (sReq == null) return;
            LastStatus = AutShadowNative.LastRun();
            Finished++;
            if (LastStatus == 0)
            {
                Runs++;
                for (int i = 0; i < sReq.Length; i++)
                {
                    int w = sWorkCode[i], r = sRefCode[i];
                    if (w >= 3) { A4++; if (w == 3 + 3) Rng++; else OtherAborts++; continue; }
                    if (w == 2) { Abandoned++; continue; }
                    if (w != r) { A3++; continue; }
                    int bw = BitConverter.ToInt32(BitConverter.GetBytes(sWork[i]), 0), br = BitConverter.ToInt32(BitConverter.GetBytes(sRef[i]), 0);
                    if (bw == br) A0++;
                    else if (bw - br == 1 || br - bw == 1) A1++;
                    else { A2++; if (Error.Length == 0) Error = "A2 at " + i + ": ref " + sRef[i] + " work " + sWork[i]; }
                }
            }
            else A5++;
            sReq = null;
        }

        // the main ("sim") thread's own passes during the window: the same ICs pass through to the host bodies
        public static int MainPass()
        {
            float[] s = new float[kObjects]; int[] c = new int[kObjects];
            ulong[] ids = new ulong[kObjects];
            for (int i = 0; i < kObjects; i++) ids[i] = 0x500000000UL + (ulong)(i + 1);
            Score(ids, s, c);
            int bad = 0;
            for (int i = 0; i < kObjects; i++) if (c[i] != 0 || (i % 7 != 0 && s[i] != sRef[i])) bad++;  // i % 7: live RNG draws
            MainBad += bad;
            return bad;
        }
    }

    // docs/206 §7 (Satb offline proof): a managed world the worker's score reads with every heap load kind, and a mutator
    // the main ("sim") thread runs between the cut and the worker's end with every store kind and the runtime writers
    // (Array.Copy through List<T>, Array.Clear, Buffer.BlockCopy, Dictionary). With Satb the worker must score the cut.
    public struct SVec { public float x, y, z; public int tag; }
    public class SObj
    {
        public sbyte I1; public byte U1; public short I2; public ushort U2; public int I4; public long I8; public float R4; public double R8;
        public object O; public SVec V; public SObj Next; public string S; public bool B; public char C;
    }
    public class SRemote : MarshalByRefObject { public int X; public SVec V; }
    // docs/206 §10: written by Marshal.PtrToStructure(ptr, object) on the main thread (0.36.136 logs its fields)
    [StructLayout(LayoutKind.Sequential)] public class SPod { public int A; public double B; public short C; }
    public static class SatbWorld
    {
        public const int N = 64;
        public static SObj[] sObjs;
        public static int sI4; public static long sI8; public static double sR8; public static float sR4; public static object sObj;
        public static SVec sVec; public static string sStr; public static short sI2; public static byte sU1;
        public static int[] sInts; public static long[] sLongs; public static byte[] sBytes; public static short[] sShorts;
        public static float[] sFloats; public static double[] sDoubles; public static object[] sRefs; public static SVec[] sVecs;
        public static sbyte[] sSbytes; public static ushort[] sUshorts; public static char[] sChars;
        public static System.Collections.Generic.List<SObj> sList;
        public static System.Collections.Generic.Dictionary<int, int> sDict;
        public static SRemote sRemote;
        public static int Mutations;
        // docs/206 §10: reflection writes (MonoField.SetValueInternal: instance and static, int / long / struct / enum) and
        // PtrToStructure into an existing object, both on the main thread while the worker scores
        public enum SKind : byte { A = 1, B = 2, C = 200 }
        public static int sReflI4; public static SVec sReflV; public static SKind sReflE;
        public static SPod sPod;
        static IntPtr sPodMem;
        static System.Reflection.FieldInfo fI8, fV, fE, fsI4, fsV, fsE, fNext;

        public static void Setup()
        {
            sObjs = new SObj[N];
            for (int i = 0; i < N; i++) { SObj o = new SObj(); Fill(o, i); sObjs[i] = o; }
            for (int i = 0; i < N; i++) sObjs[i].Next = sObjs[(i + 1) % N];
            sInts = new int[N]; sLongs = new long[N]; sBytes = new byte[N * 4]; sShorts = new short[N]; sFloats = new float[N];
            sDoubles = new double[N]; sRefs = new object[N]; sVecs = new SVec[N]; sSbytes = new sbyte[N]; sUshorts = new ushort[N]; sChars = new char[N];
            for (int i = 0; i < N; i++)
            {
                sInts[i] = i * 3; sLongs[i] = (long)i << 33; sShorts[i] = (short)(i - 30); sFloats[i] = i * 0.5f; sDoubles[i] = i * 0.25;
                sRefs[i] = sObjs[i]; sVecs[i].x = i; sVecs[i].z = -i; sVecs[i].tag = i; sSbytes[i] = (sbyte)(-i); sUshorts[i] = (ushort)(i * 1000); sChars[i] = (char)('a' + i % 26);
            }
            for (int i = 0; i < sBytes.Length; i++) sBytes[i] = (byte)i;
            sList = new System.Collections.Generic.List<SObj>();
            for (int i = 0; i < 20; i++) sList.Add(sObjs[i]);
            sDict = new System.Collections.Generic.Dictionary<int, int>();
            for (int i = 0; i < 40; i++) sDict[i] = i * 7;
            sRemote = new SRemote(); sRemote.X = 11; sRemote.V.y = 2.5f;
            sI4 = 1; sI8 = 2; sR8 = 3.5; sR4 = 4.5f; sObj = sObjs[1]; sVec.y = 7; sStr = "abc"; sI2 = -5; sU1 = 200;
            sReflI4 = 3; sReflV.z = 9; sReflE = SKind.B;
            sPod = new SPod(); sPod.A = 1; sPod.B = 2.5; sPod.C = 3;
            sPodMem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(SPod)));
            Marshal.StructureToPtr(sPod, sPodMem, false);
            const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
            fI8 = typeof(SObj).GetField("I8", bf); fV = typeof(SObj).GetField("V", bf); fE = typeof(SatbWorld).GetField("sReflE", bf);
            fsI4 = typeof(SatbWorld).GetField("sReflI4", bf); fsV = typeof(SatbWorld).GetField("sReflV", bf); fsE = fE;
            fNext = typeof(SObj).GetField("Next", bf);
        }
        static void Fill(SObj o, int i)
        {
            o.I1 = (sbyte)(-i); o.U1 = (byte)(i + 100); o.I2 = (short)(-i * 100); o.U2 = (ushort)(i * 300); o.I4 = i * 11; o.I8 = (long)i * 0x100000001L;
            o.R4 = i * 1.25f; o.R8 = i * 2.5; o.O = i % 3 == 0 ? (object)("s" + i) : null; o.V.x = i; o.V.y = i * 2; o.V.z = i * 3; o.V.tag = i; o.S = "t" + i;
            o.B = (i & 1) != 0; o.C = (char)('A' + i % 26);
        }

        static int H(int h, int v) { return (h ^ v) * 16777619; }
        static int H(int h, long v) { return H(H(h, (int)v), (int)(v >> 32)); }
        static int H(int h, double v) { return H(h, BitConverter.DoubleToInt64Bits(v)); }
        // big locals: each frame takes ~0.5 KB of the arena, so a 50-deep path needs several chunks
        public struct SBig { public double a0, a1, a2, a3, a4, a5, a6, a7, a8, a9, b0, b1, b2, b3, b4, b5, b6, b7, b8, b9, c0, c1, c2, c3, c4, c5, c6, c7, c8, c9, d0, d1; }
        static int Deep(int d, int x)
        {
            SBig p = new SBig(), q = new SBig();
            p.a0 = x; p.d1 = d; q = p; q.b5 = p.a0 + p.d1;
            if (d <= 0) return x;
            return Deep(d - 1, (int)q.b5 + x) + 1;
        }
        static int ReadRefI4(ref int x) { return x; }
        static long ReadRefI8(ref long x) { return x; }
        static double ReadRefR8(ref double x) { return x; }
        static float ReadRefR4(ref float x) { return x; }
        static short ReadRefI2(ref short x) { return x; }
        static ushort ReadRefU2(ref ushort x) { return x; }
        static sbyte ReadRefI1(ref sbyte x) { return x; }
        static byte ReadRefU1(ref byte x) { return x; }
        static object ReadRefO(ref object x) { return x; }
        static SVec ReadRefV(ref SVec v) { SVec c = v; return c; }
        static int VecH(int h, SVec v) { return H(H(H(H(h, (double)v.x), (double)v.y), (double)v.z), v.tag); }

        // every heap load kind: ldfld.*, ldsfld*, ldelem.*, ldelem.any.vt, ldelema + ldind.*, ldobj, ldrmfld; collections
        public static int Score(int salt)
        {
            int h = salt;
            for (int k = 0; k < 8; k++)
            {
                SObj o = sObjs[(salt * 7 + k * 5) % N];
                h = H(h, o.I1); h = H(h, o.U1); h = H(h, o.I2); h = H(h, o.U2); h = H(h, o.I4); h = H(h, o.I8); h = H(h, (double)o.R4); h = H(h, o.R8);
                h = H(h, o.O == null ? 0 : o.O.GetHashCode()); h = VecH(h, o.V); h = H(h, o.V.tag); h = H(h, o.Next.I4); h = H(h, o.S == null ? 1 : o.S.Length);
                h = H(h, o.B ? 3 : 4); h = H(h, o.C);
                h = H(h, ReadRefI4(ref o.I4)); h = H(h, ReadRefI8(ref o.I8)); h = H(h, ReadRefR8(ref o.R8)); h = H(h, (double)ReadRefR4(ref o.R4));
                h = H(h, ReadRefI2(ref o.I2)); h = H(h, ReadRefU2(ref o.U2)); h = H(h, ReadRefI1(ref o.I1)); h = H(h, ReadRefU1(ref o.U1));
                h = H(h, ReadRefO(ref o.O) == null ? 5 : 6); h = VecH(h, ReadRefV(ref o.V));
            }
            int i = salt % N;
            h = H(h, sI4); h = H(h, sI8); h = H(h, sR8); h = H(h, (double)sR4); h = H(h, sObj == null ? 0 : ((SObj)sObj).I4); h = VecH(h, sVec);
            h = H(h, sStr.Length); h = H(h, sI2); h = H(h, sU1);
            h = H(h, ReadRefI4(ref sI4)); h = VecH(h, ReadRefV(ref sVec));
            h = H(h, sInts[i]); h = H(h, sLongs[i]); h = H(h, sBytes[i * 3]); h = H(h, sShorts[i]); h = H(h, (double)sFloats[i]); h = H(h, sDoubles[i]);
            h = H(h, sRefs[i] == null ? 0 : ((SObj)sRefs[i]).I2); h = VecH(h, sVecs[i]); h = H(h, sSbytes[i]); h = H(h, sUshorts[i]); h = H(h, sChars[i]);
            h = H(h, ReadRefI4(ref sInts[(i + 1) % N])); h = VecH(h, ReadRefV(ref sVecs[(i + 2) % N])); h = H(h, ReadRefI8(ref sLongs[(i + 3) % N]));
            h = H(h, sList.Count);
            for (int j = 0; j < sList.Count; j++) h = H(h, sList[j].I4);
            int dv;
            h = H(h, sDict.Count); if (sDict.TryGetValue(salt % 50, out dv)) h = H(h, dv);
            h = H(h, sRemote.X); h = H(h, (double)sRemote.V.y);
            h = H(h, sReflI4); h = VecH(h, sReflV); h = H(h, (int)sReflE); h = H(h, sPod.A); h = H(h, sPod.B); h = H(h, sPod.C);
            // docs/206 §12: reflection reads on the worker (MonoField.GetValue: instance long / struct / reference, static int / enum)
            SObj ro = sObjs[(salt + 10) % N];
            h = H(h, (long)fI8.GetValue(ro)); h = VecH(h, (SVec)fV.GetValue(sObjs[(salt + 11) % N])); h = H(h, ((SObj)fNext.GetValue(ro)).I4);
            h = H(h, (int)fsI4.GetValue(null)); h = H(h, (int)(SKind)fsE.GetValue(null));
            // docs/206 §13: deep call paths on the worker grow the frame arena again and again (same pool chunks)
            for (int r = 0; r < 2; r++) h = H(h, Deep(50, salt + r));  // the interpreter's depth limit is 63 (docs/130 §1)
            // worker-side native copies of shared arrays (Array.Copy through List<T>(IEnumerable) / CopyTo, Clone, BlockCopy)
            System.Collections.Generic.List<SObj> copy = new System.Collections.Generic.List<SObj>(sList);
            h = H(h, copy.Count); if (copy.Count > 0) h = H(h, copy[salt % copy.Count].I2);
            int[] ints = (int[])sInts.Clone(); h = H(h, ints[(salt + 5) % N]);
            double[] dbl = new double[4]; Array.Copy(sDoubles, salt % (N - 4), dbl, 0, 4); h = H(h, dbl[1]);
            byte[] bytes = new byte[16]; Buffer.BlockCopy(sLongs, 8 * (salt % (N - 2)), bytes, 0, 16); h = H(h, bytes[3] + bytes[11] * 256);
            return h;
        }

        // every store kind on shared objects, statics and arrays, plus the runtime writers behind List/Dictionary/Array
        public static void Mutate(int seed)
        {
            Mutations++;
            int i = seed % N;
            SObj o = sObjs[i];
            o.I1 = (sbyte)seed; o.U1 = (byte)seed; o.I2 = (short)seed; o.U2 = (ushort)seed; o.I4 = seed; o.I8 = (long)seed << 20; o.R4 = seed; o.R8 = seed * 0.5;
            o.O = (seed & 1) != 0 ? null : (object)o; o.V.x = seed; o.V = new SVec(); o.V.tag = seed; o.S = "m" + seed; o.B = !o.B; o.C = (char)seed;
            SObj fresh = new SObj(); Fill(fresh, seed % 97); o.Next = fresh; fresh.Next = sObjs[(i + 1) % N];
            WriteRefI4(ref sObjs[(i + 3) % N].I4, seed); WriteRefV(ref sObjs[(i + 4) % N].V, seed); WriteRefI8(ref sObjs[(i + 5) % N].I8, seed);
            WriteRefR8(ref sObjs[(i + 6) % N].R8, seed); WriteRefI2(ref sObjs[(i + 7) % N].I2, seed); WriteRefU1(ref sObjs[(i + 8) % N].U1, seed);
            sI4 = seed; sI8 = seed * 3L; sR8 = seed * 0.75; sR4 = seed; sObj = o; sVec.y = seed; sVec = new SVec(); sStr = "x" + seed; sI2 = (short)seed; sU1 = (byte)seed;
            WriteRefI4(ref sI4, seed + 1); WriteRefV(ref sVec, seed);
            sInts[i] = seed; sLongs[i] = seed; sBytes[(i * 3) % sBytes.Length] = (byte)seed; sShorts[i] = (short)seed; sFloats[i] = seed; sDoubles[i] = seed;
            sRefs[i] = fresh; sVecs[i] = new SVec(); sVecs[(i + 1) % N].tag = seed; sSbytes[i] = (sbyte)seed; sUshorts[i] = (ushort)seed; sChars[i] = (char)seed;
            WriteRefI4(ref sInts[(i + 1) % N], seed); WriteRefV(ref sVecs[(i + 2) % N], seed); WriteRefI8(ref sLongs[(i + 3) % N], seed);
            if ((seed & 3) == 0 && sList.Count > 4) sList.RemoveAt(seed % sList.Count); else sList.Insert(seed % (sList.Count + 1), o);
            if (sList.Count > 40) sList.RemoveRange(0, 10);
            sDict[seed % 50] = seed; if ((seed & 7) == 0) sDict.Remove((seed / 8) % 50);
            if ((seed & 15) == 0) Array.Clear(sInts, seed % (N - 8), 4);
            if ((seed & 15) == 5) Buffer.BlockCopy(sLongs, 8, sBytes, 0, 16);
            if ((seed & 15) == 9) Array.Copy(sDoubles, 1, sDoubles, 0, N - 1);
            sRemote.X = seed; sRemote.V.y = seed;
            // reflection (instance long and struct, static int / struct / enum) and PtrToStructure into the shared SPod
            SVec rv = new SVec(); rv.y = seed; rv.tag = seed + 1;
            fI8.SetValue(sObjs[(i + 10) % N], (long)seed * 7); fV.SetValue(sObjs[(i + 11) % N], rv);
            fsI4.SetValue(null, seed); fsV.SetValue(null, rv); fsE.SetValue(null, (SKind)(seed & 0xFF));
            Marshal.WriteInt32(sPodMem, 0, seed); Marshal.WriteInt64(sPodMem, 8, BitConverter.DoubleToInt64Bits(seed * 0.5)); Marshal.WriteInt16(sPodMem, 16, (short)seed);
            Marshal.PtrToStructure(sPodMem, sPod);
            o.I4 += sObjs[(i + 9) % N].I4;  // a read on the main thread after its own writes
        }
        static void WriteRefI4(ref int x, int v) { x = v; }
        static void WriteRefI8(ref long x, int v) { x = v; }
        static void WriteRefR8(ref double x, int v) { x = v; }
        static void WriteRefI2(ref short x, int v) { x = (short)v; }
        static void WriteRefU1(ref byte x, int v) { x = (byte)v; }
        static void WriteRefV(ref SVec x, int v) { SVec n = new SVec(); n.x = v; n.tag = -v; x = n; }
    }

    public class CctorSleeper
    {
        public static int X;
        static CctorSleeper() { Simulator.Sleep(1); X = 5; }
    }

    // ---- docs/139 §8: call/return fast path (MONOHOST_MINTCALL). Same results in every mode; CallBench times one call kind.
    public class CBase
    {
        public int V;
        public virtual int Get() { return V; }
        public int Plain() { return V; }
        public virtual long Wide(long x) { return x * 3 + V; }
    }
    public class CDer : CBase
    {
        public override int Get() { return V + 1; }
        public override long Wide(long x) { return x - V; }
    }
    public interface ICnt { int Next(int x); }
    public struct CVal : ICnt
    {
        public int A;
        public int Next(int x) { A += x; return A; }
        public override string ToString() { return "v" + A; }
    }
    public class CObj : ICnt
    {
        public int B;
        public CObj(int b) { B = Twice(b); }
        static int Twice(int b) { return b + b; }
        public int Next(int x) { B ^= x; return B; }
    }
    public struct CBig { public long P, Q; public double R; }
    // docs/293 SF-roundtrip: two callers with the same IL around a static field getter. The host transforms LayA with the
    // getter as it is (EA inlines it: ldsfld), gives the getter ChanceBig's body the way a ts3fixes swap does, then
    // transforms LayB (a call): the code after the site moves by one word.
    public static class LayoutCase
    {
        static float sChance = 50f;
        public static int Calls;
        public static float Chance { get { return sChance; } }
        public static float ChanceBig() { Calls++; return Calls > 3 ? 100f : sChance; }
        static bool Loop(int reason) { Calls += reason; return Calls > 0; }
        static void End(bool ok) { if (ok) Calls++; }
        public static bool LayA() { bool car = Chance > 10f; bool ok = Loop(car ? 7 : 3); End(ok); return ok; }
        public static bool LayB() { bool car = Chance > 10f; bool ok = Loop(car ? 7 : 3); End(ok); return ok; }
    }

    public static class CallTest
    {
        public static int Depth;
        static int Id(int x) { return x + 1; }
        static void Nop() { }
        static long L(long a, long b) { return a * 31 + b; }
        static double D(double a) { return a * 0.5 + 1.0; }
        static CBig Big(int i) { CBig b; b.P = i; b.Q = -i; b.R = i * 0.25; return b; }
        static int Rec(int n) { Depth++; return n <= 0 ? 0 : 1 + Rec(n - 1); }
        static int Thrower(int n, int at)
        {
            try { if (n == at) throw new InvalidOperationException("at " + n); return Thrower(n + 1, at) + 1; }
            finally { Depth += n; }
        }
        static int Catcher(int at)
        {
            try { return Thrower(0, at); }
            catch (InvalidOperationException e) { return e.Message.Length * 1000 + (e.StackTrace == null ? 0 : e.StackTrace.Length); }
        }
        static int NullCall(CBase o) { try { return o.Get(); } catch (NullReferenceException) { return -7; } }
        static int Overflow()
        {
            Depth = 0;
            try { return Rec(10000); } catch (Exception e) { return -1000 - e.GetType().Name.Length; }
        }

        // every call shape the fast path takes or bails on; returns a checksum (compare across MONOHOST_MINTCALL modes)
        public static int Run(int n)
        {
            int acc = 0;
            CBase[] objs = { new CBase(), new CDer(), new CBase(), new CDer() };
            for (int i = 0; i < objs.Length; i++) objs[i].V = i * 7;
            for (int r = 0; r < n; r++)
            {
                acc += Id(r);
                Nop();
                acc ^= (int)L(r, acc);
                acc += (int)D(r);
                CBig b = Big(r);
                acc += (int)(b.P - b.Q) + (int)b.R;
                CBase o = objs[r & 3];
                acc += o.Get() + o.Plain() + (int)o.Wide(r);  // the r & 3 site alternates types: cache misses
                acc += objs[1].Get();                         // monomorphic site
                CVal v = new CVal();
                acc += v.Next(r) + ((ICnt)v).Next(1) + v.ToString().Length;  // value-type receiver, boxed interface call
                ICnt c = new CObj(r);
                acc += c.Next(5);
                acc += Rec(r % 40);
                acc ^= Catcher(r % 9);
                acc += NullCall((r & 7) == 0 ? null : o);
            }
            acc += Overflow() + Depth;
            return acc;
        }

        public static int CallBench(int n, int kind)
        {
            CBase o = new CDer();
            o.V = 3;
            int acc = 0;
            if (kind == 0) for (int i = 0; i < n; i++) acc += i;
            else if (kind == 1) for (int i = 0; i < n; i++) acc += Id(i);
            else if (kind == 2) for (int i = 0; i < n; i++) { Nop(); acc += i; }
            else if (kind == 3) for (int i = 0; i < n; i++) acc += o.Get();
            else if (kind == 4) for (int i = 0; i < n; i++) acc += o.Plain();
            return acc;
        }

        // M1.5-style task: yields 5 frames deep, the frames between must come back intact after each resume
        static int Deep(int d, int i)
        {
            if (d == 0) { Simulator.Sleep((uint)(i + 1)); return i; }
            int x = d * 10;
            int r = Deep(d - 1, i);
            return r + x;
        }
        public static int SleepDeep(int n)
        {
            int acc = 0;
            for (int i = 0; i < n; i++) acc += Deep(5, i) + Id(i);
            return acc;  // sum(i + 150 + i + 1)
        }
    }

    public class CctorSleeper2
    {
        public static int X;
        static CctorSleeper2() { Simulator.Sleep(1); X = 6; }
    }
}

namespace Ts3Fixes
{
    // ts3native's [AutShadow] internal calls (registered at the first Simulate tick; docs/122 §14.2): the same contract as
    // mods/ts3fixes/src/AutShadow.cs, declared here so the host test runs the native side unchanged.
    public static class AutShadowNative
    {
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Version();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Config(int key);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern bool IsWorker();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Abort(int reason);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Aborted();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void ResetAbort();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern bool Stopped();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern bool Begin();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void AddRow(ulong objectId, int kind);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Post(int requestId);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int LastRun();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void SetMethods(IntPtr finish, IntPtr reference, IntPtr work);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void SetRefs(string empty, Exception fmtException);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Log(string jsonLine);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void RngUnit(int unit);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void RngPause(int on);
    }
}
