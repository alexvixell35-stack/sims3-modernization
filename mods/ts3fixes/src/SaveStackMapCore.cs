using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // Which frames of a sleeping task go into a save (docs/1016 §9). No game types here: tools/selftest/savestackmap compiles this
    // file alone. Frame 0 is the outermost, as in ScriptCore.TaskContext. A hook's frame, and plain helpers of ours under it,
    // are left out when the game's own body of the SAME call sleeps below them; that body takes the hook's return and argument
    // position. Everything else keeps the stack as it is: Plan then returns null and names the reason. A helper may only sit
    // between when every hook on the target is reviewed for it (Helpers): a helper can call the body with arguments of its own
    // (another route) or act on its answer, and the save would hand that answer to the hook's caller (docs/1016 §12).
    public static class SaveStackMap
    {
        public enum Reason
        {
            Mapped, Plain, OwnCode, Asleep, Other, NoBody, NotReviewed, Held, Signature, This, Types, OurObject, Reference, Twin, Depth, NoCheck, Error, Helper, Count
        }

        // Text of a reason in the log line, in the order of the enum.
        public static readonly string[] Names = { "mapped", "no hook frame", "our code in the stack", "our code sleeps", "another method between", "game body without its hook",
            "hook not reviewed", "hook holds a change", "signature differs", "other object", "argument type differs", "object of ours", "reference into a left-out frame",
            "same code twice", "wrong position", "position not checkable", "error", "our helper calls the body" };

        public class Frame
        {
            public bool Ours;          // our assembly
            public int Target;         // the hooked method this frame belongs to, 0 = none
            public int Level;          // hooked method itself: number of hooks on it; stub k: the body under hook k (0 = the game's)
            public bool Top;           // the hooked method itself (runs the newest hook's body)
            public bool Reviewed = true, Held;  // of the hooks on the target (Top only)
            public bool Helpers = true;         // Top only: every hook on the target may have a helper of ours between it and the body
            public bool SameSignature = true;   // stub and hook have the game's parameter and return types
            public bool TypesFit = true;        // every argument value fits its parameter
            public bool Twin;          // a load could not tell this body from another with the same code
            public bool HasOurs;       // a field or stack value is an object or callback of ours
            public object This;
            public int Params;         // without this
            public bool HasThis;
            public int ArgArea = -1;   // bytes before the evaluation stack in this frame's memory, -1 = not known
            public long Depth;         // cells on the evaluation stack
            public long Ret, Args;     // byte offsets in the memory of the frame above
            public int[] Refs;         // by-reference fields: frame each points into, -1 = not found
        }

        public class Result
        {
            public int[] Kept;         // written frame -> real frame
            public long[] Ret, Args;   // written frame -> its two offsets

            public int Written(int real)
            {
                for (int i = 0; i < Kept.Length; i++) if (Kept[i] == real) return i;
                return -1;
            }
        }

        const int kCell = 8;  // one evaluation stack cell of the game's interpreter (0xE536AC, Steam 1.67)

        // For the writer: Plan, counted; an error leaves the stack as it is.
        public static Result Decide(IList<Frame> f, out Reason why)
        {
            Result r = null;
            try { r = Plan(f, out why); }
            catch (Exception) { why = Reason.Error; }
            Seen[(int)why]++;
            return r;
        }

        // The frame the last Plan's reason belongs to, for the log line per stack (savestackmap stack:): the hooked method it
        // stopped at or mapped last, the hooked method whose body took a wrong position, or the frame that holds the fault;
        // -1 = none (no hook frame). Read right after Plan; nothing else depends on it.
        public static int At = -1;

        public static Result Plan(IList<Frame> f, out Reason why)
        {
            List<int> kept = new List<int>(), from = new List<int>();  // real frame, and the frame whose position it takes
            why = Reason.Plain;
            At = -1;
            bool mapped = false;
            for (int i = 0; i < f.Count; i++)
            {
                int at = i;
                if (f[i].Top)
                {
                    At = i;
                    at = Body(f, i, out why);
                    if (at < 0) return null;
                    mapped = true;
                }
                else if (f[i].Target != 0) { At = i; why = Reason.NoBody; return null; }
                else if (f[i].Ours) { At = i; why = Reason.OwnCode; return null; }
                kept.Add(at);
                from.Add(i);
                i = at;
            }
            if (!mapped) { why = Reason.Plain; return null; }
            Result r = new Result();
            r.Kept = kept.ToArray();
            r.Ret = new long[r.Kept.Length];
            r.Args = new long[r.Kept.Length];
            for (int k = 0; k < r.Kept.Length; k++)
            {
                Frame s = f[r.Kept[k]];
                r.Ret[k] = f[from[k]].Ret;
                r.Args[k] = f[from[k]].Args;
                if (s.HasOurs) { At = r.Kept[k]; why = Reason.OurObject; return null; }
                if (s.Refs != null) foreach (int to in s.Refs) if (to < 0 || r.Written(to) < 0) { At = r.Kept[k]; why = Reason.Reference; return null; }
                if (from[k] == r.Kept[k]) continue;
                // a frame size other than the one the call gives (wanted / real of the dump) is never mapped: "wrong position"
                why = Position(s, k == 0 ? null : f[r.Kept[k - 1]], r.Ret[k], r.Args[k]);
                if (why != Reason.Mapped) { At = from[k]; return null; }
            }
            why = Reason.Mapped;
            return r;
        }

        // The game's body under the hooked method at i: one stub per hook, newest first, with only plain helpers of ours between.
        static int Body(IList<Frame> f, int i, out Reason why)
        {
            Frame h = f[i];
            why = Reason.Mapped;
            if (!h.Reviewed) { why = Reason.NotReviewed; return -1; }
            if (h.Held) { why = Reason.Held; return -1; }
            int want = h.Level - 1;
            for (int j = i + 1; j < f.Count; j++)
            {
                Frame s = f[j];
                if (s.Target == 0 && s.Ours && !h.Helpers) { why = Reason.Helper; return -1; }
                if (s.Target == 0 && s.Ours) continue;
                if (s.Top || s.Target != h.Target || s.Level != want) { why = Reason.Other; return -1; }
                if (!s.SameSignature || s.Params != h.Params || s.HasThis != h.HasThis) { why = Reason.Signature; return -1; }
                if (!ReferenceEquals(s.This, h.This)) { why = Reason.This; return -1; }
                if (want-- > 0) continue;
                if (!s.TypesFit) { why = Reason.Types; return -1; }
                if (s.Twin) { why = Reason.Twin; return -1; }
                return j;
            }
            why = Reason.Asleep;
            return -1;
        }

        // Is (ret, args) where the caller's call put them? The interpreter takes the return slot first, then pops the arguments,
        // then this, and saves the caller's depth after that (0xE54801-0xE54838, 0xE53675-0xE536AC, Steam 1.67).
        static Reason Position(Frame body, Frame caller, long ret, long args)
        {
            long r, a;
            if (!Expect(body, caller, out r, out a)) return Reason.NoCheck;
            return ret == r && args == a ? Reason.Mapped : Reason.Depth;
        }

        // The position itself; false = the caller's argument area is not known.
        static bool Expect(Frame body, Frame caller, out long ret, out long args)
        {
            ret = args = 0;
            if (caller == null) return true;  // outermost: no memory above
            args = caller.ArgArea + kCell * caller.Depth + (body.HasThis ? kCell : 0);
            ret = args + kCell * body.Params;
            return caller.ArgArea >= 0;
        }

        // savestackdump: one frame of a real stack against Expect, nothing is changed. name null = method not known.
        public static int DumpFits, DumpOff, DumpUnknown;

        public static string DumpFrame(IList<Frame> f, int i, string name, string raw)
        {
            Frame s = f[i];
            long ret, args;
            bool known = Expect(s, i == 0 ? null : f[i - 1], out ret, out args) && name != null, fits = s.Ret == ret && s.Args == args;
            if (!known) DumpUnknown++; else if (fits) DumpFits++; else DumpOff++;
            return "savestackdump: #" + i + (!known ? " unknown" : fits ? " fits" : " OFF, wanted ret=" + ret + " args=" + args) + ", ret=" + s.Ret + " args=" + s.Args
                + " depth=" + s.Depth + " area=" + s.ArgArea + " params=" + s.Params + (s.HasThis ? " instance " : " static ") + (name ?? "?") + " " + raw;
        }

        // Bytes the interpreter reserves for a method's arguments, this not included (0xE64A12-0xE64A7D); -1 = not known.
        public static int ArgArea(ParameterInfo[] ps)
        {
            int at = 0;
            foreach (ParameterInfo p in ps)
            {
                int align, size = SizeOf(p.ParameterType, out align);
                if (size < 0) return -1;
                if (size < 4 && (p.ParameterType.IsPrimitive || p.ParameterType.IsEnum)) size = align = 4;  // measured, docs/1018: a bool takes 4 bytes here
                at = Up(at, align) + size;
            }
            return Up(at, 8);
        }

        static int Up(int n, int align) { return (n + align - 1) / align * align; }

        // Size of a value in frame memory. Structs: plain sequential layout only, as C# makes them.
        public static int SizeOf(Type t, out int align)
        {
            align = 4;
            if (!t.IsValueType) return 4;  // references, by-reference and pointer types
            if (t.IsEnum) t = Enum.GetUnderlyingType(t);
            if (t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte)) return align = 1;
            if (t == typeof(char) || t == typeof(short) || t == typeof(ushort)) return align = 2;
            if (t == typeof(int) || t == typeof(uint) || t == typeof(float) || t == typeof(IntPtr) || t == typeof(UIntPtr)) return 4;
            if (t == typeof(long) || t == typeof(ulong) || t == typeof(double)) return align = 8;
            if (t.IsPrimitive || !t.IsLayoutSequential || t.StructLayoutAttribute == null || t.StructLayoutAttribute.Size != 0 || t.StructLayoutAttribute.Pack != 8 && t.StructLayoutAttribute.Pack != 0) return -1;
            int at = 0, most = 1;
            foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                int a, n = SizeOf(f.FieldType, out a);
                if (n < 0) return -1;
                at = Up(at, a) + n;
                if (a > most) most = a;
            }
            align = most;
            return at == 0 ? -1 : Up(at, most);
        }

        // Stacks seen per reason in the last save; [Mapped] = written in the game's own form.
        public static readonly int[] Seen = new int[(int)Reason.Count];
        public static int Refused;  // hooks on the writer that did not go in: every stack is then written as before

        public static int Nested;   // saves started inside a save: written as before

        public static void StartSave() { Array.Clear(Seen, 0, Seen.Length); Nested = 0; Stacks = StackLines = StackMore = 0; }

        // One log line per stack of a save (savestackmap stack:). Household lines always (a handful), the others up to
        // kStackLines per save; the rest only counted, in the line More gives at the end. Ask first: strings only when wanted.
        public const int kStackLines = 400;
        public static int Stacks, StackLines, StackMore;

        public static bool StackWanted(bool household)
        {
            Stacks++;
            if (household || StackLines < kStackLines) { StackLines++; return true; }
            StackMore++;
            return false;
        }

        public static string StackLine(string sim, string scope, string method, string hooks, Reason why, string by)
        {
            return "savestackmap stack: n=" + Stacks + " sim=" + sim + " scope=" + scope + " method=" + method + " hooks=" + hooks
                + " result=" + Names[(int)why] + " by=" + by;
        }

        public static string More() { return StackMore == 0 ? null : "savestackmap stack: more=" + StackMore; }

        // The writer could not use or make a plan: counted says Decide had already counted the stack as mapped.
        public static void Failed(bool counted)
        {
            if (counted) Seen[(int)Reason.Mapped]--;
            Seen[(int)Reason.Error]++;
        }

        public static string Line()
        {
            int all = 0;
            for (int i = 0; i < Seen.Length; i++) all += Seen[i];
            string s = "savestackmap: written=" + all + ", mapped=" + Seen[(int)Reason.Mapped] + ", no hook frame=" + Seen[(int)Reason.Plain];
            int left = all - Seen[(int)Reason.Mapped] - Seen[(int)Reason.Plain];
            s += ", left as today=" + left;
            for (int i = (int)Reason.Plain + 1; i < Seen.Length; i++) if (Seen[i] != 0) s += ", " + Names[i] + "=" + Seen[i];
            if (Nested != 0) s += ", nested=" + Nested;
            return s + ", refused=" + Refused;
        }
    }
}
// mutant: ["hook body without its hook passes","else if (f[i].Target != 0) {","else if (false) {"]
// mutant: ["our code passes","else if (f[i].Ours) {","else if (false) {"]
// mutant: ["hook frame written","kept.Add(at);","kept.Add(i);"]
// mutant: ["position of the body kept","from.Add(i);","from.Add(at);"]
// mutant: ["body written twice","                i = at;","                i = at - 1;"]
// mutant: ["plain stack gets a plan","if (!mapped) {","if (false) {"]
// mutant: ["object of ours passes","if (s.HasOurs) {","if (false) {"]
// mutant: ["reference to nowhere passes","if (to < 0 || r.Written(to) < 0)","if (to >= 0 && r.Written(to) < 0)"]
// mutant: ["reference into a hook passes","if (to < 0 || r.Written(to) < 0)","if (to < 0)"]
// mutant: ["position not checked","if (why != Reason.Mapped) { At = from[k]; return null; }",""]
// mutant: ["a frame grown by the same bytes in both passes","return ret == r && args == a ?","return ret - args == r - a ?"]
// mutant: ["a larger frame passes","return ret == r && args == a ?","return ret <= r + 16 && args <= a + 16 && ret >= r && args >= a ?"]
// mutant: ["line: stopped hook not named","At = i;\n                    at = Body","at = Body"]
// mutant: ["line: wrong position named at the body","{ At = from[k]; return null; }","{ At = r.Kept[k]; return null; }"]
// mutant: ["line: old frame kept","            At = -1;\n",""]
// mutant: ["line: household capped","if (household || StackLines < kStackLines)","if (StackLines < kStackLines)"]
// mutant: ["line: no cap","if (household || StackLines < kStackLines)","if (true)"]
// mutant: ["line: cut lines not counted","StackMore++;\n            return false;","return false;"]
// mutant: ["line: count runs on","Stacks = StackLines = StackMore = 0;",""]
// mutant: ["line: stack not numbered","            Stacks++;\n",""]
// mutant: ["line: more always","return StackMore == 0 ? null :","return"]
// mutant: ["plain frames checked too","if (from[k] == r.Kept[k]) continue;",""]
// mutant: ["caller is the hook's caller frame number","f[r.Kept[k - 1]]","f[r.Kept[k] - 1]"]
// mutant: ["reviewed ignored","if (!h.Reviewed)","if (false)"]
// mutant: ["held ignored","if (h.Held)","if (false)"]
// mutant: ["level from the top","int want = h.Level - 1;","int want = h.Level;"]
// mutant: ["helper passes where the hook may have none","if (s.Target == 0 && s.Ours && !h.Helpers)","if (false)"]
// mutant: ["helper named as another method","why = Reason.Helper; return -1;","why = Reason.Other; return -1;"]
// mutant: ["helper between refused","if (s.Target == 0 && s.Ours) continue;",""]
// mutant: ["another mod's frame between passes","if (s.Target == 0 && s.Ours) continue;","if (s.Target == 0) continue;"]
// mutant: ["second call passes","if (s.Top || s.Target != h.Target","if (s.Target != h.Target"]
// mutant: ["another target passes","s.Target != h.Target || s.Level","s.Level"]
// mutant: ["level ignored","|| s.Level != want)",")"]
// mutant: ["types of the stub ignored","!s.SameSignature || ",""]
// mutant: ["parameter count ignored","s.Params != h.Params || ",""]
// mutant: ["static and instance mixed"," || s.HasThis != h.HasThis",""]
// mutant: ["other object passes","if (!ReferenceEquals(s.This, h.This))","if (false)"]
// mutant: ["outer body taken","if (want-- > 0) continue;",""]
// mutant: ["argument types ignored","if (!s.TypesFit)","if (false)"]
// mutant: ["twin passes","if (s.Twin)","if (false)"]
// mutant: ["asleep named wrong","why = Reason.Asleep;","why = Reason.Other;"]
// mutant: ["4 byte cells","const int kCell = 8;","const int kCell = 4;"]
// mutant: ["error gets out","catch (Exception) { why = Reason.Error; }","catch (ArithmeticException) { why = Reason.Error; }"]
// mutant: ["not counted","Seen[(int)why]++;",""]
// mutant: ["unknown struct has a size","if (size < 0) return -1;",""]
// mutant: ["unknown field has a size","if (n < 0) return -1;",""]
// mutant: ["argument not aligned","at = Up(at, align) + size;","at += size;"]
// mutant: ["area not rounded","return Up(at, 8);","return at;"]
// mutant: ["field not aligned","at = Up(at, a) + n;","at += n;"]
// mutant: ["struct not rounded","at == 0 ? -1 : Up(at, most)","at == 0 ? -1 : at"]
// mutant: ["empty struct has a size","at == 0 ? -1 : Up(at, most)","Up(at, most)"]
// mutant: ["struct alignment lost","align = most;",""]
// mutant: ["enum always 4","if (t.IsEnum) t = Enum.GetUnderlyingType(t);","if (t.IsEnum) return 4;"]
// mutant: ["any layout","!t.IsLayoutSequential || ",""]
// mutant: ["fixed size ignored","t.StructLayoutAttribute.Size != 0 || ",""]
// mutant: ["packing ignored"," || t.StructLayoutAttribute.Pack != 8 && t.StructLayoutAttribute.Pack != 0",""]
// mutant: ["mapped counted as left","all - Seen[(int)Reason.Mapped] - Seen[(int)Reason.Plain]","all - Seen[(int)Reason.Plain]"]
// mutant: ["refused not in the line","+ \", refused=\" + Refused",""]
// mutant: ["return position ignored","return ret == r && args == a ?","return args == a ?"]
// mutant: ["argument position ignored","return ret == r && args == a ?","return ret == r ?"]
// mutant: ["unknown area passes","return Reason.NoCheck;","return Reason.Mapped;"]
// mutant: ["small arguments packed","if (size < 4 && (p.ParameterType.IsPrimitive || p.ParameterType.IsEnum)) size = align = 4;",""]
// mutant: ["small enums packed","(p.ParameterType.IsPrimitive || p.ParameterType.IsEnum)","p.ParameterType.IsPrimitive"]
// mutant: ["unknown area not named","return caller.ArgArea >= 0;","return true;"]
// mutant: ["this not counted"," + (body.HasThis ? kCell : 0);",";"]
// mutant: ["argument area ignored","caller.ArgArea + kCell * caller.Depth","kCell * caller.Depth"]
// mutant: ["depth ignored","caller.ArgArea + kCell * caller.Depth","caller.ArgArea"]
// mutant: ["parameters not counted","ret = args + kCell * body.Params;","ret = args;"]
// mutant: ["outermost needs a caller","if (caller == null) return true;","if (caller == null) return false;"]
// mutant: ["dump: unknown method checked"," && name != null, fits",", fits"]
// mutant: ["dump: return ignored","fits = s.Ret == ret && s.Args == args","fits = s.Args == args"]
// mutant: ["dump: arguments ignored","fits = s.Ret == ret && s.Args == args","fits = s.Ret == ret"]
// mutant: ["dump: every frame outermost","i == 0 ? null : f[i - 1]","null"]
// mutant: ["dump: fits not counted","else if (fits) DumpFits++;","else if (fits) { }"]
// mutant: ["dump: off not counted","else DumpOff++;",""]
// mutant: ["dump: unknown not counted","if (!known) DumpUnknown++;","if (!known) { }"]
