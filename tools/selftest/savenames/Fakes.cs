using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.SimIFace;
using Ts3Fixes;

// Only what SaveNames.cs uses, with the object table rules of the game's reader (docs/1016 §5).
namespace Sims3.SimIFace
{
    public class FastStreamReader
    {
        readonly BinaryReader mR;
        public FastStreamReader(byte[] b) { mR = new BinaryReader(new MemoryStream(b)); }
        public int Position { get { return (int)mR.BaseStream.Position; } }
        public void Seek(int at, int origin) { mR.BaseStream.Position = at; }
        public byte ReadByte() { return mR.ReadByte(); }
        public int ReadInt32() { return mR.ReadInt32(); }
        public string ReadString() { return mR.ReadString(); }
    }
    public class FastStreamWriter
    {
        public readonly MemoryStream Mem = new MemoryStream();
        public readonly BinaryWriter W;
        public FastStreamWriter() { W = new BinaryWriter(Mem); }
    }
    public interface IPersistReader { object ReadReference(); object ReadReferenceForceLive(); }
    public interface IPersistWriter { bool WriteReference(object o); }
}

namespace Sims3.Gameplay.Actors { public class Sim { public void LoopIdle() { } public class MopBurntTiles { class Definition { public object GetMoppableLocations(ulong lotId) { return null; } } } } }
namespace Sims3.Gameplay.Interactions { public class InteractionInstance { public bool RunInteractionWithoutCleanup() { return true; } } }
namespace Sims3.Gameplay.ActorSystems { public class InteractionQueue { public void InsertInteraction() { } } }
namespace Sims3.Gameplay.Services { public class Service { public void CreateSituation() { } } public class ServiceSituation { public void DoRouteToLot() { } } }
namespace Sims3.Gameplay.UI { public class RealEstateModel { public void GetPropertiesForSale() { } } }
namespace Sims3.Gameplay.Careers { public class Gig { public void PrepareVenueForShow() { } } }
namespace Sims3.Gameplay.Routing { public class FollowSubPathRouteAction : global::Ea { public FollowSubPathRouteAction(int i) : base(i) { } public void PerformAction() { } } }  // an Ea: a saved target (code 3)
namespace Sims3.Gameplay.Abstracts { public class RabbitHole { public void RouteNearEntranceAndEnterRabbitHole() { } } }
namespace Sims3.Gameplay.DreamsAndPromises { public class ActiveTimerNode { public void RemoveListenerFromTracker() { } } }

namespace ScriptCore
{
    public static class Persist
    {
        public static int EaWrites;  // how often the game's own Write ran
        public static readonly Dictionary<string, Type> Names = new Dictionary<string, Type>();
        public static Type GetTypeByUnqualifiedName(string n) { Type t; return Names.TryGetValue(n, out t) ? t : null; }
        public static void WriteCompressedUint(FastStreamWriter w, uint v) { while (v >= 128) { w.W.Write((byte)(v | 128)); v >>= 7; } w.W.Write((byte)v); }
        public static uint ReadCompressedUint(FastStreamReader r) { uint v = 0; int s = 0; byte b; do { b = r.ReadByte(); v |= (uint)(b & 127) << s; s += 7; } while (b >= 128); return v; }
    }

    public class DelegateFormatter
    {
        public static void EaWrite(object obj, IPersistWriter pw) { Persist.EaWrites++; Delegate d = (Delegate)obj; pw.WriteReference(d.Target); pw.WriteReference(d.Method); }
        public static object Ea(FastStreamReader r, IPersistReader pr, Type type)
        {
            object target = pr.ReadReference(); MethodInfo m = (MethodInfo)pr.ReadReference();
            if (target == null || m == null) return null;
            try { return Delegate.CreateDelegate(type, target, m); } catch (Exception) { return null; }
        }
    }

    public class MulticastDelegateFormatter
    {
        public static void EaWrite(object obj, FastStreamWriter w, IPersistWriter pw)
        {
            Persist.EaWrites++;
            Delegate[] l = ((Delegate)obj).GetInvocationList();
            Persist.WriteCompressedUint(w, (uint)l.Length);
            foreach (Delegate d in l) { pw.WriteReference(d.Target); pw.WriteReference(d.Method); }
        }
        public static object Ea(FastStreamReader r, IPersistReader pr, Type type)
        {
            Delegate[] l = new Delegate[Persist.ReadCompressedUint(r)];
            for (int i = 0; i < l.Length; i++)
            {
                object target = pr.ReadReference(); MethodInfo m = (MethodInfo)pr.ReadReference();
                if (m == null || (target == null && !m.IsStatic)) continue;
                try { l[i] = Delegate.CreateDelegate(type, target, m); } catch (Exception) { }
            }
            return Delegate.Combine(l);
        }
    }

    public class PersistedClass
    {
        string mFullName;
        public Type T;
        public PersistedClass(string n, Type t) { mFullName = n; T = t; }
        public override string ToString() { return mFullName; }
    }

    // A delegate of an older save: any names, also of classes that are gone.
    public class Raw { public object Target; public MethodInfo Method; }

    // Object codes: 24 method and 26 type as in the game; here also 1 string, 2 Type[], 3 a target, 5 a delegate.
    public class PersistWriter : IPersistWriter
    {
        public readonly FastStreamWriter S = new FastStreamWriter();
        public readonly List<object> Objects = new List<object>();
        public readonly List<int> Offsets = new List<int>();
        public readonly List<string> Classes = new List<string>();
        public readonly Dictionary<int, int> DelegateEnd = new Dictionary<int, int>();
        readonly Dictionary<string, object> mNames = new Dictionary<string, object>();
        public bool Mod, One;

        public bool WriteReference(object o)
        {
            if (o == null) { S.W.Write(0); return true; }
            int i = Objects.FindIndex(delegate(object x) { return ReferenceEquals(x, o); });
            if (i < 0) { i = Objects.Count; Objects.Add(o); }
            S.W.Write(i + 1);
            return true;
        }

        public void Save(params object[] roots)
        {
            Objects.AddRange(roots);
            for (int i = 0; i < Objects.Count; i++)
            {
                Offsets.Add((int)S.Mem.Position);
                object o = Objects[i];
                if (o is MethodInfo)
                {
                    MethodInfo m = (MethodInfo)o;
                    string name = SaveNames.Written(m.Name);
                    if (!mNames.ContainsKey(name)) mNames[name] = name;
                    S.W.Write((byte)24);
                    WriteReference(m.DeclaringType);
                    WriteReference(mNames[name]);
                    WriteReference(SaveNames.TypesOf(m));
                    S.W.Write(0);
                }
                else if (o is Type)
                {
                    string n = ((Type)o).FullName;
                    if (n != null && !Classes.Contains(n)) Classes.Add(n);
                    S.W.Write((byte)26);
                    Persist.WriteCompressedUint(S, (uint)Classes.IndexOf(n) + 1);
                }
                else if (o is string) { S.W.Write((byte)1); S.W.Write((string)o); }
                else if (o is Type[]) { S.W.Write((byte)2); S.W.Write(((Type[])o).Length); foreach (Type t in (Type[])o) WriteReference(t); }
                else if (o is Delegate || o is Raw[])
                {
                    S.W.Write((byte)5);
                    Raw[] raw = o as Raw[];
                    if (raw != null) { if (!One) Persist.WriteCompressedUint(S, (uint)raw.Length); foreach (Raw x in raw) { WriteReference(x.Target); WriteReference(x.Method); } }
                    else if (!Mod) { if (One) DelegateFormatter.EaWrite(o, this); else MulticastDelegateFormatter.EaWrite(o, S, this); }
                    else if (One) new Fixes.SnOneHook().WriteHook(o, S, this);
                    else new Fixes.SnManyHook().WriteHook(o, S, this);
                    DelegateEnd[i] = (int)S.Mem.Position;
                }
                else { S.W.Write((byte)3); S.W.Write(((Ea)o).Id); }
            }
        }
    }

    public class PersistReader : IPersistReader
    {
        readonly int[][] mObjectOffsetTables;
        readonly PersistedClass[] mClasses;
        readonly object[] mObjects;
        readonly FastStreamReader mReader;
        readonly Game mGame;
        readonly PersistWriter mFrom;
        public bool ThrowLive;
        public Type DelegateType = typeof(Cb);  // the delegate type the reader makes (a no-argument method needs another one)

        public PersistReader(PersistWriter from, Game g)
        {
            mFrom = from; mGame = g; mReader = new FastStreamReader(from.S.Mem.ToArray());
            mObjects = new object[from.Objects.Count];
            mObjectOffsetTables = new int[(mObjects.Length >> 8) + 1][];
            for (int i = 0; i < mObjectOffsetTables.Length; i++) mObjectOffsetTables[i] = new int[256];
            for (int i = 0; i < mObjects.Length; i++) mObjectOffsetTables[i >> 8][i & 255] = from.Offsets[i];
            mClasses = new PersistedClass[from.Classes.Count];
            for (int i = 0; i < mClasses.Length; i++) mClasses[i] = new PersistedClass(from.Classes[i], g.Find(from.Classes[i]));
        }

        // As the game: a pass that creates every object, last index first, then a pass that fills them.
        public object[] Load()
        {
            for (int pass = 0; pass <= 2; pass += 2) for (int i = mObjects.Length - 1; i >= 0; i--) LoadObject(i, pass);
            return mObjects;
        }

        public object LoadFirst() { return LoadObject(0, 0); }

        public object ReadReference() { int i = mReader.ReadInt32(); return i == 0 ? null : LoadObject(i - 1, 0); }
        public object ReadReferenceForceLive()
        {
            if (ThrowLive) throw new InvalidOperationException("boom");
            int i = mReader.ReadInt32(); return i == 0 ? null : LoadObject(i - 1, 2);
        }

        object LoadObject(int i, int mode)
        {
            if (mode != 2 && mObjects[i] != null) return mObjects[i];
            int[] off = mObjectOffsetTables[i >> 8];
            if (off[i & 255] < 0) return mObjects[i];
            int back = mReader.Position;
            mReader.Seek(off[i & 255], 0);
            if (mode == 2) off[i & 255] = -1;
            byte code = mReader.ReadByte();
            if (code == 1) mObjects[i] = mReader.ReadString();
            else if (code == 2)
            {
                Type[] t = new Type[mReader.ReadInt32()];
                if (mObjects[i] == null) mObjects[i] = t; else t = (Type[])mObjects[i];
                if (mode == 2) for (int k = 0; k < t.Length; k++) t[k] = (Type)ReadReference();
            }
            else if (code == 3) mObjects[i] = Ea.All[mReader.ReadInt32()];
            else if (code == 26) { uint c = Persist.ReadCompressedUint(mReader); mObjects[i] = c == 0 ? null : mClasses[c - 1].T; }  // 0: no class
            else if (code == 24 && mode != 2)
            {
                Type c = (Type)ReadReference();
                if (c != null) { string n = (string)ReadReference(); mObjects[i] = mGame.Lookup(c, n, (Type[])ReadReferenceForceLive()); }
            }
            else if (code == 5 && mode != 2)
            {
                Type cb = DelegateType;
                mObjects[i] = !mGame.Mod ? (mFrom.One ? DelegateFormatter.Ea(mReader, this, cb) : MulticastDelegateFormatter.Ea(mReader, this, cb))
                    : mFrom.One ? new Fixes.SnOneHook().PrecreateHook(mReader, this, cb) : new Fixes.SnManyHook().PrecreateHook(mReader, this, cb);
                Test.Is(mFrom.DelegateEnd[i], mReader.Position, "stream ends after the delegate");
            }
            mReader.Seek(back, 0);
            return mObjects[i];
        }
    }

    // What a game finds by (class, name, parameter types).
    public class Game
    {
        class Row { public Type C; public string N; public Type[] T; public MethodInfo M; }
        readonly List<Row> mRows = new List<Row>();
        readonly Dictionary<string, Type> mTypes = new Dictionary<string, Type>();
        public bool Mod;
        public Game Know(params Type[] t) { foreach (Type x in t) mTypes[x.FullName] = x; return this; }
        public Game Has(Type c, string name, MethodInfo m, params Type[] t) { mRows.Add(new Row { C = c, N = name, T = t, M = m }); return Know(c); }
        public Type Find(string n) { Type t; return mTypes.TryGetValue(n, out t) ? t : null; }
        public MethodInfo Lookup(Type c, string n, Type[] t)
        {
            foreach (Row r in mRows) if (r.C == c && r.N == n && Text(r.T) == Text(t)) return r.M;
            return null;
        }
        static string Text(Type[] t) { return string.Join(",", Array.ConvertAll(t, delegate(Type x) { return x == null ? "?" : x.FullName; })); }
    }
}

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        public static bool On = true, ThrowOn, ThrowLog;
        public static string Refuse;  // a method whose swap is refused
        public static readonly List<string> Log = new List<string>(), Recent = new List<string>(), Patched = new List<string>();
        static bool ShortcutOn(string n) { if (ThrowOn) throw new InvalidOperationException("switch"); return n == "swapdelegates" && On; }
        static List<string> AppliedLog() { return Log; }
        static void ShortcutLog(string line) { if (ThrowLog) throw new InvalidOperationException("log"); Recent.Add(line); }
        static bool Patch(Type t, string method, Type[] args, Type hook, string body, string stub)
        {
            Patched.Add(t.Name + "." + method + "=" + hook.Name + "." + body + (stub == null ? "" : "/" + stub));
            return method != Refuse;
        }
        public static void Apply() { ApplySaveNames(); }
        public static bool NamesFind(MethodInfo m) { return SnNamesFind(m); }
        public static string ReadBack(IEnumerable<MethodInfo> ms, Func<MethodInfo, string> read) { return SnReadBack(ms, delegate(MethodInfo m) { return read(m); }); }
    }
}
