using System;
using System.Collections.Generic;
using System.Reflection;
using Ts3Fixes;
using Frame = Ts3Fixes.SaveStackMap.Frame;
using Reason = Ts3Fixes.SaveStackMap.Reason;
using Result = Ts3Fixes.SaveStackMap.Result;

// The core gets facts about frames; here they are derived from a model that knows the truth (Real), and the result is judged
// by that truth: Load is the game's check at load (method, checksum, depth, position, types, references).
static class SaveStackMapTest
{
    enum E8 : byte { A }
    enum E32 { A }
    struct V3 { public float X, Y, Z; }
    struct Mixed { public byte A; public long B; public short C; }
    struct Nested { public bool A; public V3 V; }
    struct Unknown { public DateTime D; }
    struct Empty { }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    struct Union { [System.Runtime.InteropServices.FieldOffset(0)] public int A; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
    struct Packed { public byte A; public int B; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = 32)]
    struct Sized { public int A; }

    class Sig
    {
        public static void S0() { }
        public void I0() { }
        public static void S1(int a) { }
        public void I1(object a) { }
        public static void S2(byte a, long b, int c) { }
        public void I2(string a, bool b, int c) { }
        public static void S3(ref int a, V3 b) { }
        public void I3(V3 a, E8 b) { }
        public static int S4(double a, short b) { return 0; }
        public void I4(int a, V3 b, int c) { }
        // the callers of the five larger frames (docs/1018): DoGroupTalk, RouteOutside and OutsideOrig, BeginSocialInteraction
        public void I5(object a, object b, bool c, bool d, bool e) { }
        public void I6(object a, object b, int c, bool d, bool e, bool f, bool g) { }
        public void I7(object a, bool b, bool c) { }
        public void I8(E8 a, E8 b, E8 c) { }
    }
    static readonly string[] kSigs = { "S0", "I0", "S1", "I1", "S2", "I2", "S3", "I3", "S4", "I4", "I5", "I6", "I7", "I8" };
    static readonly int[] kAreas = { 0, 0, 8, 8, 24, 16, 16, 16, 16, 24, 24, 32, 16, 16 };  // by hand, 32-bit layout

    class OurObject { }
    class Wrong { }

    class Meth
    {
        public int Id, Sum, Area, Hooks;
        public bool HasThis;
        public ParameterInfo[] Ps;
    }

    enum Kind { Plain, Top, Stub, Helper }

    class Real
    {
        public Kind Kind;
        public Meth M;                   // null for a helper of ours and for a frame of another mod put between
        public bool Foreign;
        public int Level, Group = -1;
        public object This;
        public object[] Args = new object[0], Locals = new object[0];
        public int Params;
        public bool HasThis, SameTypes = true, AreaUnknown, Reviewed = true, Held, Helpers = true;
        public long Depth, CodeDepth, Ret, ArgsAt;
        public List<Real> Refs = new List<Real>();  // null = points nowhere we know
        public bool Ours { get { return Kind == Kind.Helper || Kind == Kind.Stub; } }
    }

    class Saved { public Real R; public long Ret, Args; public List<int> Refs = new List<int>(); }

    static int sFail, sCases;

    static void Ok(bool ok, string what)
    {
        sCases++;
        if (ok) return;
        if (++sFail <= 20) Console.WriteLine("FAIL " + what);
    }

    static Type Plain(Type t) { return t.IsByRef ? t.GetElementType() : t; }

    static object Value(Type t)
    {
        t = Plain(t);
        return t == typeof(string) ? "s" : t == typeof(object) ? new object() : Activator.CreateInstance(t);
    }

    static bool Fits(Real r)
    {
        for (int i = 0; i < r.Args.Length; i++)
            if (r.Args[i] != null && !Plain(r.M.Ps[i].ParameterType).IsInstanceOfType(r.Args[i])) return false;
        return true;
    }

    static bool HasOurs(Real r)
    {
        foreach (object o in r.Locals) if (o is OurObject) return true;
        foreach (object o in r.Args) if (o is OurObject) return true;
        return false;
    }

    static List<Frame> Facts(List<Real> rs, Dictionary<int, int> sums)
    {
        Dictionary<Real, int> at = new Dictionary<Real, int>();
        for (int i = 0; i < rs.Count; i++) if (rs[i] != null) at[rs[i]] = i;
        List<Frame> fs = new List<Frame>();
        foreach (Real r in rs)
        {
            if (r == null) { fs.Add(null); continue; }
            Frame f = new Frame();
            f.Ours = r.Ours;
            f.Top = r.Kind == Kind.Top;
            f.Target = f.Top || r.Kind == Kind.Stub ? r.M.Id : 0;
            f.Level = r.Level;
            f.Reviewed = r.Reviewed;
            f.Held = r.Held;
            f.Helpers = r.Helpers;
            f.SameSignature = r.SameTypes;
            f.TypesFit = r.M == null || Fits(r);
            f.Twin = r.Kind == Kind.Stub && r.Level == 0 && sums[r.M.Sum] != 1;
            f.HasOurs = HasOurs(r);
            f.This = r.This;
            f.Params = r.Params;
            f.HasThis = r.HasThis;
            f.ArgArea = r.AreaUnknown || r.M == null ? -1 : SaveStackMap.ArgArea(r.M.Ps);
            f.Depth = r.Depth;
            f.Ret = r.Ret;
            f.Args = r.ArgsAt;
            if (r.Refs.Count > 0)
            {
                f.Refs = new int[r.Refs.Count];
                for (int i = 0; i < f.Refs.Length; i++) { int n; f.Refs[i] = r.Refs[i] != null && at.TryGetValue(r.Refs[i], out n) ? n : -1; }
            }
            fs.Add(f);
        }
        return fs;
    }

    static Dictionary<int, int> Sums(List<Meth> ms)
    {
        Dictionary<int, int> d = new Dictionary<int, int>();
        foreach (Meth m in ms) if (m.Hooks > 0) { int n; d.TryGetValue(m.Sum, out n); d[m.Sum] = n + 1; }
        return d;
    }

    // null = the game takes the stack without the mod and the mod finds its stubs again; else what it refuses.
    static string Load(List<Saved> s, Dictionary<int, int> sums)
    {
        for (int i = 0; i < s.Count; i++)
        {
            Real r = s[i].R;
            if (r.Kind == Kind.Helper || r.M == null && !r.Foreign) return i + " method";
            if (r.Kind == Kind.Top || r.Level != 0) return i + " checksum";
            if (!r.SameTypes || r.Params != r.M.Ps.Length || r.HasThis != r.M.HasThis) return i + " signature";
            if (r.Depth != r.CodeDepth) return i + " depth";
            long ret = 0, args = 0;
            if (i > 0)
            {
                Real c = s[i - 1].R;
                args = c.M.Area + 8 * c.Depth + (r.HasThis ? 8 : 0);
                ret = args + 8 * r.Params;
            }
            if (s[i].Ret != ret || s[i].Args != args) return i + " position";
            if (!Fits(r) || HasOurs(r)) return i + " types";
            if (r.HasThis != (r.This != null)) return i + " this";
            foreach (int to in s[i].Refs) if (to < 0 || to > i) return i + " reference";
            if (r.Kind == Kind.Stub && sums[r.M.Sum] != 1) return i + " twin";
        }
        return null;
    }

    static List<Saved> Write(List<Real> rs, Result r)
    {
        List<Saved> o = new List<Saved>();
        int n = r == null ? rs.Count : r.Kept.Length;
        for (int k = 0; k < n; k++)
        {
            Saved s = new Saved();
            s.R = rs[r == null ? k : r.Kept[k]];
            s.Ret = r == null ? s.R.Ret : r.Ret[k];
            s.Args = r == null ? s.R.ArgsAt : r.Args[k];
            foreach (Real to in s.R.Refs) { int at = rs.IndexOf(to); s.Refs.Add(r == null || at < 0 ? at : r.Written(at)); }
            o.Add(s);
        }
        return o;
    }

    static string Text(List<Saved> l)
    {
        System.Text.StringBuilder b = new System.Text.StringBuilder();
        foreach (Saved s in l)
        {
            b.Append(s.R.M == null ? "?" : s.R.M.Id + "").Append(' ').Append(s.R.Depth).Append(' ').Append(s.Ret).Append(' ').Append(s.Args).Append(" r");
            foreach (int to in s.Refs) b.Append(to).Append(',');
            b.Append(" this").Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s.R.This));
            foreach (object a in s.R.Args) b.Append(a == null ? " null" : " " + a.GetType().Name + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(a));
            b.Append('\n');
        }
        return b.ToString();
    }

    static string Snap(List<Frame> fs)
    {
        System.Text.StringBuilder b = new System.Text.StringBuilder();
        foreach (Frame f in fs)
        {
            if (f == null) { b.Append("null\n"); continue; }
            foreach (FieldInfo i in typeof(Frame).GetFields())
            {
                object v = i.GetValue(f);
                b.Append(i.Name == "This" ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v) + "" : v + "").Append(' ');
                if (v is int[]) foreach (int x in (int[])v) b.Append(x).Append(',');
            }
            b.Append('\n');
        }
        return b.ToString();
    }

    class Stack
    {
        public List<Meth> Ms = new List<Meth>();
        public List<Real> Rs = new List<Real>();
        public string Unmodded;  // what the game writes without the mod
        public int Groups;
    }

    static Meth NewMeth(Stack st, int sig, int hooks)
    {
        Meth m = new Meth();
        m.Id = st.Ms.Count + 1;
        m.Sum = 1000 + m.Id;
        m.Area = kAreas[sig];
        m.Hooks = hooks;
        MethodInfo mi = typeof(Sig).GetMethod(kSigs[sig]);
        m.HasThis = !mi.IsStatic;
        m.Ps = mi.GetParameters();
        st.Ms.Add(m);
        return m;
    }

    static Real Helper(Random rnd, int group)
    {
        Real r = new Real();
        r.Kind = Kind.Helper;
        r.Group = group;
        r.Depth = r.CodeDepth = rnd.Next(6);
        r.Ret = rnd.Next(1, 20) * 8;
        r.ArgsAt = rnd.Next(20) * 8;
        r.Locals = new object[] { new OurObject() };  // left out with the frame
        return r;
    }

    // hooks[k] = hooks on the method of frame k. The unmodded stack is built first; the mod's frames then go in around its bodies.
    static Stack Build(Random rnd, int[] hooks, int helpers)
    {
        Stack st = new Stack();
        List<Real> ea = new List<Real>();
        for (int k = 0; k < hooks.Length; k++)
        {
            Real r = new Real();
            r.M = NewMeth(st, rnd.Next(kSigs.Length), hooks[k]);
            r.Params = r.M.Ps.Length;
            r.HasThis = r.M.HasThis;
            r.This = r.HasThis ? new object() : null;
            r.Args = new object[r.Params];
            for (int i = 0; i < r.Params; i++) r.Args[i] = Plain(r.M.Ps[i].ParameterType).IsValueType || rnd.Next(3) > 0 ? Value(r.M.Ps[i].ParameterType) : null;
            r.Locals = new object[] { new object(), 1 };
            r.Depth = r.CodeDepth = rnd.Next(8);
            if (k > 0)
            {
                r.ArgsAt = ea[k - 1].M.Area + 8 * ea[k - 1].Depth + (r.HasThis ? 8 : 0);
                r.Ret = r.ArgsAt + 8 * r.Params;
            }
            ea.Add(r);
            for (int n = rnd.Next(3); n > 0; n--) r.Refs.Add(ea[rnd.Next(ea.Count)]);
        }
        st.Unmodded = Text(Write(ea, null));
        Ok(Load(Write(ea, null), Sums(st.Ms)) == null, "model refuses an unmodded stack");
        foreach (Real r in ea)
        {
            if (r.M.Hooks == 0) { st.Rs.Add(r); continue; }
            int g = st.Groups++;
            for (int level = r.M.Hooks; level >= 0; level--)
            {
                Real x = level == 0 ? r : new Real();
                if (level > 0)
                {
                    x.M = r.M; x.This = r.This; x.Args = r.Args; x.Params = r.Params; x.HasThis = r.HasThis;
                    x.Depth = x.CodeDepth = rnd.Next(8);
                    x.Locals = new object[] { new OurObject() };
                }
                x.Level = level;
                x.Group = g;
                x.Kind = level == r.M.Hooks ? Kind.Top : Kind.Stub;
                if (x.Kind == Kind.Top) { x.Ret = r.Ret; x.ArgsAt = r.ArgsAt; }
                else if (level > 0) { x.Ret = rnd.Next(1, 20) * 8; x.ArgsAt = rnd.Next(20) * 8; }
                st.Rs.Add(x);
                if (level > 0) for (int n = rnd.Next(helpers + 1); n > 0; n--) st.Rs.Add(Helper(rnd, g));
            }
            r.Ret = rnd.Next(1, 20) * 8 + 4;  // the body's own position is inside the hook: useless for the save
            r.ArgsAt = rnd.Next(20) * 8;
        }
        return st;
    }

    static int Find(List<Real> rs, Kind k, int group, int level)
    {
        for (int i = 0; i < rs.Count; i++) if (rs[i] != null && rs[i].Kind == k && rs[i].Group == group && (level < 0 || rs[i].Level == level)) return i;
        return -1;
    }

    // Puts one fault into a stack; Plain = does not apply here.
    static Reason Fault(Random rnd, Stack st, int which)
    {
        List<Real> rs = st.Rs;
        int g = st.Groups == 0 ? -1 : rnd.Next(st.Groups);
        int top = Find(rs, Kind.Top, g, -1), body = Find(rs, Kind.Stub, g, 0);
        if (which == 0)
        {
            int at = rs.Count;  // our code outside a hook: last, or before a frame that begins something
            for (int tries = 0; tries < 5; tries++) { int i = rnd.Next(rs.Count + 1); if (i == rs.Count || rs[i] != null && (rs[i].Kind == Kind.Plain || rs[i].Kind == Kind.Top)) { at = i; break; } }
            if (at == rs.Count && rs.Count > 0 && (rs[at - 1] == null || rs[at - 1].Kind == Kind.Top || rs[at - 1].Kind == Kind.Helper)) return Reason.Plain;
            rs.Insert(at, Helper(rnd, -1));
            return Reason.OwnCode;
        }
        if (which == 1) { int i = rnd.Next(rs.Count + 1); rs.Insert(i, null); return Reason.Error; }
        if (top < 0 || body < top) return Reason.Plain;
        switch (which)
        {
            case 2: { int i = rnd.Next(top + 1, body + 1); rs.RemoveRange(i, rs.Count - i); return Reason.Asleep; }
            case 3: { Real o = Helper(rnd, g); o.Kind = Kind.Plain; o.Foreign = true; o.Locals = new object[0]; rs.Insert(rnd.Next(top + 1, body + 1), o); return Reason.Other; }
            case 4: { int n = 1; while (rs[top + n] != null && rs[top + n].Kind == Kind.Helper) n++; rs.RemoveRange(top, n); return Reason.NoBody; }
            case 5: rs[top].Reviewed = false; return Reason.NotReviewed;
            case 6: rs[top].Held = true; return Reason.Held;
            case 7:
            {
                Real s = rs[Find(rs, Kind.Stub, g, rnd.Next(rs[body].M.Hooks))];
                if (rnd.Next(3) == 0) s.SameTypes = false; else if (rnd.Next(2) == 0) s.Params++; else s.HasThis = !s.HasThis;
                return Reason.Signature;
            }
            case 8: rs[Find(rs, Kind.Stub, g, rnd.Next(rs[body].M.Hooks))].This = new object(); return Reason.This;
            case 9:
                if (rs[body].Args.Length == 0) return Reason.Plain;
                for (int i = 0; i < rs[body].Args.Length; i++) if (rs[body].M.Ps[i].ParameterType != typeof(object))
                { rs[body].Args = (object[])rs[body].Args.Clone(); rs[body].Args[i] = new Wrong(); return Reason.Types; }
                return Reason.Plain;
            case 10: rs[body].Locals = new object[] { new OurObject() }; return Reason.OurObject;
            case 11: rs[body].Refs.Add(rnd.Next(3) == 0 ? null : rs[rnd.Next(top, body)]); return Reason.Reference;
            case 12: { Meth m = NewMeth(st, 0, 1); m.Sum = rs[body].M.Sum; return Reason.Twin; }
            case 13:
            {
                int by = rnd.Next(2) == 0 ? 8 : -4, what = rnd.Next(3);
                if (what != 0) rs[top].Ret += by;
                if (what != 1) rs[top].ArgsAt += by;
                return Reason.Depth;
            }
            case 14:
            {
                // F1 (BuRouteHook): a hook that may not have helpers, with one of ours between it and the body
                rs[top].Helpers = false;
                if (Find(rs, Kind.Helper, g, -1) < 0) rs.Insert(top + 1, Helper(rnd, g));
                return Reason.Helper;
            }
            default:
            {
                if (top == 0 || rs[top - 1] == null) return Reason.Plain;
                rs[top - 1].AreaUnknown = true;
                return Reason.NoCheck;
            }
        }
    }
    const int kFaults = 16;

    // The invariant: as it came in, or a stack the game takes. Returns the reason.
    static Reason Check(Stack st, string what)
    {
        Dictionary<int, int> sums = Sums(st.Ms);
        List<Frame> fs = Facts(st.Rs, sums);
        string before = Snap(fs);
        Reason why;
        Result r = SaveStackMap.Decide(fs, out why);
        Ok(Snap(fs) == before, what + ": input changed");
        Ok((r != null) == (why == Reason.Mapped), what + ": result and reason differ, " + why);
        if (r == null) return why;
        Ok(r.Ret.Length == r.Kept.Length && r.Args.Length == r.Kept.Length, what + ": lengths");
        List<Saved> w = Write(st.Rs, r);
        string bad = Load(w, sums);
        Ok(bad == null, what + ": game refuses frame " + bad);
        for (int i = 0; i < st.Rs.Count; i++) Ok(r.Written(i) >= 0 || st.Rs[i].Reviewed && !st.Rs[i].Held && (st.Rs[i].Ours || st.Rs[i].Kind == Kind.Top), what + ": left out frame " + i);
        for (int i = 0; i < st.Rs.Count; i++)
            if (r.Written(i) < 0 && st.Rs[i].Kind == Kind.Helper)
            {
                int top = Find(st.Rs, Kind.Top, st.Rs[i].Group, -1);
                Ok(top >= 0 && st.Rs[top].Helpers, what + ": helper " + i + " left out under a hook that may have none");
            }
        return why;
    }

    static void Same(Stack st, string what)
    {
        Reason why = Check(st, what);
        Ok(why == (st.Groups > 0 ? Reason.Mapped : Reason.Plain), what + ": " + why);
        if (why != Reason.Mapped) return;
        Result r = SaveStackMap.Plan(Facts(st.Rs, Sums(st.Ms)), out why);
        Ok(Text(Write(st.Rs, r)) == st.Unmodded, what + ": differs from the unmodded save");
    }

    static void Shapes(Random rnd)
    {
        int[][] shapes = { new int[0], new[] { 0 }, new[] { 1 }, new[] { 0, 1 }, new[] { 1, 0 }, new[] { 0, 1, 0 }, new[] { 0, 2, 0 }, new[] { 3 },
            new[] { 0, 1, 0, 1, 0 }, new[] { 1, 1 }, new[] { 0, 2, 3, 1, 0 } };
        for (int s = 0; s < shapes.Length; s++)
            for (int helpers = 0; helpers < 3; helpers += 2)
                for (int n = 0; n < 40; n++) Same(Build(rnd, shapes[s], helpers), "shape " + s + " helpers " + helpers);
        int[] deep = new int[3000];
        for (int i = 0; i < deep.Length; i++) deep[i] = i % 7 == 3 ? 1 + i % 3 : 0;
        Same(Build(rnd, deep, 2), "deep stack");
        Stack st = Build(rnd, deep, 0);
        st.Rs.Add(Helper(rnd, -1));
        Ok(Check(st, "deep, our code last") == Reason.OwnCode, "deep, our code last");
    }

    static Frame F(int target, int level, bool top)
    {
        Frame f = new Frame();
        f.Target = target; f.Level = level; f.Top = top; f.ArgArea = 0; f.Ours = target != 0 && !top;
        return f;
    }

    static Reason Why(params Frame[] fs) { Reason w; SaveStackMap.Plan(fs, out w); return w; }

    // Shapes the random stacks do not make.
    static void Directed()
    {
        Reason w;
        Ok(Why(F(1, 1, true), F(2, 0, false)) == Reason.Other, "body of another hooked method");
        Ok(Why(F(1, 1, true), F(1, 1, true), F(1, 0, false)) == Reason.Other, "hook calls the hooked method again");
        Ok(Why(F(1, 3, true), F(1, 1, false), F(1, 0, false)) == Reason.Other, "a level skipped");
        Ok(Why(F(1, 2, true), F(1, 1, false)) == Reason.Asleep, "sleeps in the inner hook");
        Ok(Why(F(1, 0, true), F(1, 0, false)) == Reason.Other, "hooked method without a hook");
        Ok(SaveStackMap.Decide(null, out w) == null && w == Reason.Error, "no list");
        Ok(Why(F(1, 1, true), F(1, 0, true)) == Reason.Other, "hooked method itself at the body's level");
        // F1: BuRouteHook's rules call the body from a helper, with a route of their own; the save would hand that walk's answer
        // to DoRoute's caller. A hook that may not have helpers refuses; one that may, maps.
        Frame ht = F(1, 1, true), hh = F(0, 0, false), hb = F(1, 0, false);
        hh.Ours = true;
        Ok(Why(ht, hh, hb) == Reason.Mapped, "helper between, allowed");
        ht.Helpers = false;
        Ok(Why(ht, hh, hb) == Reason.Helper, "helper between a hook that may have none and its body");
        Ok(Why(ht, hb) == Reason.Mapped, "no helper between a hook that may have none and its body");
        Frame h2 = F(1, 2, true), s1 = F(1, 1, false);
        h2.Helpers = false;
        Ok(Why(h2, s1, hh, hb) == Reason.Helper, "helper between two stubs of a hook that may have none");
        Frame a = F(0, 0, false), t = F(1, 1, true), b = F(1, 0, false), last = F(0, 0, false);
        a.Depth = 2; a.ArgArea = 16; t.Params = b.Params = 1; t.HasThis = b.HasThis = true; t.This = b.This = new object();
        t.Args = 40; t.Ret = 48;  // 16 + 2 * 8 + 8 for this; one argument
        last.Refs = new[] { 2 };
        Result r = SaveStackMap.Plan(new[] { a, t, b, last }, out w);
        Ok(w == Reason.Mapped && r.Kept.Length == 3 && r.Kept[1] == 2 && r.Ret[1] == 48 && r.Args[1] == 40, "numbers by hand: " + w);
        Ok(r != null && r.Written(0) == 0 && r.Written(1) == -1 && r.Written(2) == 1 && r.Written(3) == 2, "written numbers");
        last.Refs = new[] { 1 };
        Ok(Why(a, t, b, last) == Reason.Reference, "later frame points into the hook");
        last.Refs = new[] { -1 };
        Ok(Why(a, t, b, last) == Reason.Reference, "later frame points nowhere");
        last.Refs = null; last.HasOurs = true;
        Ok(Why(a, t, b, last) == Reason.OurObject, "object of ours in a later frame");
        last.HasOurs = false; b.ArgArea = -1;
        Ok(Why(a, t, b, last) == Reason.Mapped, "position of a plain frame is not ours to check");
        b.ArgArea = 0; a.HasOurs = true;
        Ok(Why(a, t, b, last) == Reason.OurObject, "object of ours in an earlier frame");
        Ok(Why(a, last) == Reason.Plain, "no hook: an object of ours stays");
        Frame t0 = F(1, 1, true), b0 = F(1, 0, false);
        t0.Ret = 8;
        Ok(Why(t0, b0) == Reason.Depth, "outermost with a return position");
        t0.Ret = 0; t0.Args = 8;
        Ok(Why(t0, b0) == Reason.Depth, "outermost with an argument position");
    }

    static void Layouts()
    {
        Type[] ts = { typeof(bool), typeof(sbyte), typeof(char), typeof(short), typeof(int), typeof(float), typeof(long), typeof(double), typeof(IntPtr), typeof(string), typeof(E8), typeof(E32),
            typeof(V3), typeof(Mixed), typeof(Nested), typeof(int).MakeByRefType(), typeof(long).MakePointerType(), typeof(Unknown), typeof(Empty), typeof(Union), typeof(Packed), typeof(Sized), typeof(DateTime) };
        int[] size = { 1, 1, 2, 2, 4, 4, 8, 8, 4, 4, 1, 4, 12, 24, 16, 4, 4, -1, -1, -1, -1, -1, -1 }, al = { 1, 1, 2, 2, 4, 4, 8, 8, 4, 4, 1, 4, 4, 8, 4, 4, 4, 0, 0, 0, 0, 0, 0 };
        for (int i = 0; i < ts.Length; i++)
        {
            int a, n = SaveStackMap.SizeOf(ts[i], out a);
            Ok(n == size[i] && (n < 0 || a == al[i]), "size of " + ts[i].Name + ": " + n + " align " + a);
        }
        // an empty struct without a size in its metadata, as other compilers make it
        Type none = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("e"), System.Reflection.Emit.AssemblyBuilderAccess.Run).DefineDynamicModule("e")
            .DefineType("E", TypeAttributes.Public | TypeAttributes.SequentialLayout | TypeAttributes.Sealed, typeof(ValueType)).CreateType();
        int al0;
        Ok(SaveStackMap.SizeOf(none, out al0) == -1, "empty struct without a size");
        for (int i = 0; i < kSigs.Length; i++)
        {
            int n = SaveStackMap.ArgArea(typeof(Sig).GetMethod(kSigs[i]).GetParameters());
            Ok(n == kAreas[i], "argument area of " + kSigs[i] + ": " + n);
        }
        Ok(SaveStackMap.ArgArea(typeof(DateTime).GetMethod("Compare").GetParameters()) == -1, "argument area with an unknown struct");
    }

    static void Log()
    {
        Array.Clear(SaveStackMap.Seen, 0, SaveStackMap.Seen.Length);
        Ok(SaveStackMap.Names.Length == (int)Reason.Count && SaveStackMap.Seen.Length == (int)Reason.Count, "a name per reason");
        Reason w;
        SaveStackMap.Decide(new[] { F(1, 1, true), F(1, 0, false) }, out w);
        SaveStackMap.Decide(new[] { F(1, 1, true), F(1, 0, false) }, out w);
        SaveStackMap.Decide(new[] { F(0, 0, false) }, out w);
        SaveStackMap.Decide(new[] { F(1, 1, true) }, out w);
        SaveStackMap.Decide(null, out w);
        SaveStackMap.Refused = 4;
        string s = SaveStackMap.Line();
        Ok(s == "savestackmap: written=5, mapped=2, no hook frame=1, left as today=2, our code sleeps=1, error=1, refused=4", s);
        SaveStackMap.Refused = 0;
    }

    static void Dump()
    {
        Frame a = F(0, 0, false), b = F(0, 0, false), c = F(0, 0, false), d = F(0, 0, false);
        a.Depth = 2; a.ArgArea = 16; b.HasThis = true; b.Params = 1; b.Args = 40; b.Ret = 48; b.Depth = 1; b.ArgArea = 8; c.Args = 16; c.Ret = 20; c.ArgArea = -1;
        Frame[] f = { a, b, c, d };
        string s = SaveStackMap.DumpFrame(f, 0, "A", "x") + "|" + SaveStackMap.DumpFrame(f, 1, "B", "y") + "|" + SaveStackMap.DumpFrame(f, 2, "C", "") + "|" + SaveStackMap.DumpFrame(f, 3, "D", "");
        Ok(s == "savestackdump: #0 fits, ret=0 args=0 depth=2 area=16 params=0 static A x|savestackdump: #1 fits, ret=48 args=40 depth=1 area=8 params=1 instance B y|"
            + "savestackdump: #2 OFF, wanted ret=16 args=16, ret=20 args=16 depth=0 area=-1 params=0 static C |savestackdump: #3 unknown, ret=0 args=0 depth=0 area=0 params=0 static D ", s);
        b.Args = 32;
        s = SaveStackMap.DumpFrame(f, 1, "B", "");
        Ok(s.StartsWith("savestackdump: #1 OFF, wanted ret=48 args=40,"), s);
        s = SaveStackMap.DumpFrame(f, 1, null, "");
        Ok(s.StartsWith("savestackdump: #1 unknown,") && s.Contains(" ? "), s);
        Ok(SaveStackMap.DumpFits == 2 && SaveStackMap.DumpOff == 2 && SaveStackMap.DumpUnknown == 2, "dump counts");
    }

    // docs/1016 item 5 (EA laptop, 2026-12-14): five frames whose real position is 8 or 16 bytes past the one the formula gives,
    // in both values (wanted ret,args / real ret,args). Such a frame under a hook must never be mapped: "wrong position".
    static void Sizes()
    {
        string[] name = { "PlayReaction", "GroupTalkStartListening", "OutsideOrig", "Sim.DoRouteWithFollowers", "BeginSocialInteraction" };
        long[][] wr = { new long[] { 48, 24, 56, 32 }, new long[] { 24, 24, 32, 32 }, new long[] { 80, 24, 96, 40 }, new long[] { 40, 24, 56, 40 }, new long[] { 48, 16, 56, 24 } };
        for (int i = 0; i < name.Length; i++)
        {
            long[] v = wr[i];
            Frame a = F(0, 0, false), t = F(1, 1, true), b = F(1, 0, false);
            a.ArgArea = 0; a.Depth = (v[1] - 8) / 8;  // instance call: this takes one cell
            t.Params = b.Params = (int)((v[0] - v[1]) / 8); t.HasThis = b.HasThis = true; t.This = b.This = new object();
            t.Ret = v[0]; t.Args = v[1];
            Reason w;
            Result r = SaveStackMap.Plan(new[] { a, t, b }, out w);
            Ok(w == Reason.Mapped && r != null, name[i] + ": the wanted size maps (" + w + ")");
            Ok(SaveStackMap.DumpFrame(new[] { a, t, b }, 1, name[i], "").StartsWith("savestackdump: #1 fits,"), name[i] + ": dump fits at the wanted size");
            for (int what = 0; what < 3; what++)
            {
                t.Ret = what == 1 ? v[0] : v[2]; t.Args = what == 0 ? v[1] : v[3];  // both grown as measured, or only one of them
                r = SaveStackMap.Plan(new[] { a, t, b }, out w);
                Ok(r == null && w == Reason.Depth && SaveStackMap.At == 1, name[i] + " " + what + ": a larger frame is mapped (" + w + ", at " + SaveStackMap.At + ")");
                r = SaveStackMap.Decide(new[] { F(0, 0, false), a, t, b, F(0, 0, false) }, out w);
                Ok(r == null && w == Reason.Depth, name[i] + " " + what + ": a larger frame inside a stack is mapped (" + w + ")");
            }
            t.Ret = v[2]; t.Args = v[3];
            Ok(SaveStackMap.DumpFrame(new[] { a, t, b }, 1, name[i], "").StartsWith("savestackdump: #1 OFF, wanted ret=" + v[0] + " args=" + v[1] + ", ret=" + v[2] + " args=" + v[3]), name[i] + ": dump line");
        }
    }

    // The log line per stack: which frame the reason belongs to, the cap, the text.
    static void Lines()
    {
        Reason w;
        Frame nr = F(1, 1, true); nr.Reviewed = false;
        Frame held = F(2, 1, true); held.Held = true;
        SaveStackMap.Plan(new[] { F(0, 0, false), nr, F(1, 0, false) }, out w);
        Ok(w == Reason.NotReviewed && SaveStackMap.At == 1, "at: not reviewed " + w + " " + SaveStackMap.At);
        SaveStackMap.Plan(new[] { F(1, 1, true), F(1, 0, false), F(0, 0, false), held, F(2, 0, false) }, out w);
        Ok(w == Reason.Held && SaveStackMap.At == 3, "at: held after a mapped hook " + w + " " + SaveStackMap.At);
        SaveStackMap.Plan(new[] { F(0, 0, false), F(1, 1, true), F(1, 0, false), F(2, 1, true), F(2, 0, false), F(0, 0, false) }, out w);
        Ok(w == Reason.Mapped && SaveStackMap.At == 3, "at: last mapped hook " + w + " " + SaveStackMap.At);
        SaveStackMap.Plan(new[] { F(0, 0, false), F(0, 0, false) }, out w);
        Ok(w == Reason.Plain && SaveStackMap.At == -1, "at: no hook frame " + SaveStackMap.At);
        SaveStackMap.Plan(new[] { F(0, 0, false), F(1, 0, false) }, out w);
        Ok(w == Reason.NoBody && SaveStackMap.At == 1, "at: body without its hook " + SaveStackMap.At);
        Frame mine = F(0, 0, false); mine.Ours = true;
        SaveStackMap.Plan(new[] { F(0, 0, false), mine }, out w);
        Ok(w == Reason.OwnCode && SaveStackMap.At == 1, "at: our code " + SaveStackMap.At);
        Frame ours = F(0, 0, false); ours.HasOurs = true;
        SaveStackMap.Plan(new[] { F(1, 1, true), F(1, 0, false), ours }, out w);
        Ok(w == Reason.OurObject && SaveStackMap.At == 2, "at: object of ours " + SaveStackMap.At);
        Frame refs = F(0, 0, false); refs.Refs = new[] { 0 };
        SaveStackMap.Plan(new[] { F(1, 1, true), F(1, 0, false), refs }, out w);
        Ok(w == Reason.Reference && SaveStackMap.At == 2, "at: reference into the hook " + SaveStackMap.At);
        SaveStackMap.StartSave();
        int shown = 0;
        for (int i = 0; i < SaveStackMap.kStackLines + 30; i++) if (SaveStackMap.StackWanted(i == SaveStackMap.kStackLines + 10)) shown++;
        Ok(shown == SaveStackMap.kStackLines + 1 && SaveStackMap.Stacks == SaveStackMap.kStackLines + 30 && SaveStackMap.StackMore == 29, "cap: household line past the cap " + shown + " " + SaveStackMap.StackMore);
        Ok(SaveStackMap.More() == "savestackmap stack: more=29", SaveStackMap.More());
        string l = SaveStackMap.StackLine("Bo SaveSm", "household", "Sim.DoRoute", "BuRouteHook,UfFinishActionHook", Reason.NotReviewed, "GoHomeHook");
        Ok(l == "savestackmap stack: n=430 sim=Bo SaveSm scope=household method=Sim.DoRoute hooks=BuRouteHook,UfFinishActionHook result=hook not reviewed by=GoHomeHook", l);
        SaveStackMap.StartSave();
        Ok(SaveStackMap.More() == null && SaveStackMap.StackWanted(false) && SaveStackMap.Stacks == 1, "start of a save");
        Ok(SaveStackMap.StackLine("?", "unknown", "?", "none", Reason.Plain, "none") == "savestackmap stack: n=1 sim=? scope=unknown method=? hooks=none result=no hook frame by=none", "plain line");
        SaveStackMap.StartSave();
    }

    static int[] Hooks(Random rnd)
    {
        int[] h = new int[rnd.Next(1, 13)];
        for (int i = 0; i < h.Length; i++) h[i] = rnd.Next(3) == 0 ? rnd.Next(1, 4) : 0;
        return h;
    }

    static int Main(string[] args)
    {
        int seeds = args.Length > 0 ? int.Parse(args[0]) : 20000;
        Directed();
        Layouts();
        Log();
        Dump();
        Sizes();
        Lines();
        Shapes(new Random(1));
        int[] hit = new int[(int)Reason.Count];
        int several = 0, through = 0;
        for (int seed = 0; seed < seeds; seed++)
        {
            Random rnd = new Random(seed);
            Stack st = Build(rnd, Hooks(rnd), 2);
            if (seed % 3 == 0) { Same(st, "seed " + seed); continue; }
            if (seed % 3 == 1)
            {
                Reason want = Fault(rnd, st, rnd.Next(kFaults));
                if (want == Reason.Plain) { Check(st, "seed " + seed); continue; }
                Reason got = Check(st, "seed " + seed + " " + want);
                Ok(got == want, "seed " + seed + ": wanted " + want + ", got " + got);
                hit[(int)want]++;
                continue;
            }
            for (int n = rnd.Next(2, 5); n > 0; n--) Fault(rnd, st, rnd.Next(kFaults));
            several++;
            if (Check(st, "seed " + seed + " several") == Reason.Mapped) through++;
        }
        for (int i = (int)Reason.Plain + 1; i < hit.Length; i++) Ok(hit[i] > 0, "reason never reached: " + (Reason)i);
        string line = "savestackmap: " + (sFail == 0 ? "PASS" : "FAIL " + sFail) + ", " + seeds + " seeds, " + sCases + " checks, several faults " + several + " (mapped " + through + ")";
        for (int i = (int)Reason.Plain + 1; i < hit.Length; i++) line += ", " + (Reason)i + " " + hit[i];
        Console.WriteLine(line);
        return sFail == 0 ? 0 : 1;
    }
}
